using System.Data;
using Microsoft.EntityFrameworkCore;
using QualityPilot.Application.Approvals;
using QualityPilot.Domain.Entities;

namespace QualityPilot.Infrastructure.Persistence;

/// <summary>Atomically submits a draft as a new approval version.</summary>
/// <remarks>Not exposed by an API. Draft files must be validated and processed by a trusted caller. Existing mutation paths must also participate in the workflow boundary.</remarks>
public sealed class PartDraftSubmissionService(DbContextOptions<ApplicationDbContext> options, TimeProvider timeProvider,
    AuditedCorrectionVerification? corrections = null)
{
    /// <summary>Applies an unlocked draft and retains both submission versions.</summary>
    /// <param name="partId">The submitted part.</param>
    /// <param name="submissionId">The current submission on which the draft is based.</param>
    /// <param name="expectedSequenceVersion">The current sequence's eight-byte SQL rowversion.</param>
    /// <param name="expectedDraftVersion">The current draft's eight-byte SQL rowversion.</param>
    /// <param name="steps">Approval settings from a trusted source for the new submission.</param>
    /// <param name="actor">The authenticated user from a trusted source.</param>
    /// <param name="actorRoles">The user's trusted roles.</param>
    /// <param name="reason">An optional submission reason.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The new submission identifier.</returns>
    public async Task<Guid> SubmitAsync(int partId, Guid submissionId, byte[] expectedSequenceVersion, byte[] expectedDraftVersion,
        IEnumerable<ApprovalStepDefinition> steps, ApprovalActor actor, IEnumerable<string> actorRoles, string? reason,
        CancellationToken cancellationToken)
    {
        if (partId <= 0) throw new ArgumentOutOfRangeException(nameof(partId));
        if (submissionId == Guid.Empty) throw new ArgumentException("A submission identifier is required.", nameof(submissionId));
        ArgumentNullException.ThrowIfNull(expectedSequenceVersion);
        ArgumentNullException.ThrowIfNull(expectedDraftVersion);
        if (expectedSequenceVersion.Length != 8) throw new ArgumentException("A SQL rowversion must contain eight bytes.", nameof(expectedSequenceVersion));
        if (expectedDraftVersion.Length != 8) throw new ArgumentException("A SQL rowversion must contain eight bytes.", nameof(expectedDraftVersion));
        ArgumentNullException.ThrowIfNull(steps);
        ArgumentNullException.ThrowIfNull(actorRoles);
        var roles = actorRoles.ToArray();
        if (!roles.Any(role => string.Equals(role, "editor", StringComparison.OrdinalIgnoreCase) ||
                               string.Equals(role, "admin", StringComparison.OrdinalIgnoreCase)))
            throw new UnauthorizedAccessException("Only editors and administrators can submit a draft.");
        var definitions = steps.ToArray();
        var sequence = new ApprovalSequence(definitions);
        if (!sequence.Steps.Any(step => step.Definition.LocksPartWhenApproved))
            throw new ArgumentException("The approval sequence must contain a locking step.", nameof(steps));
        var sequenceVersion = expectedSequenceVersion.ToArray();
        var draftVersion = expectedDraftVersion.ToArray();
        var successorId = Guid.NewGuid();
        var occurredAt = timeProvider.GetUtcNow().UtcDateTime;
        var audit = new PartSubmissionAudit(successorId, partId, actor, occurredAt, reason, submissionId);

        await using var strategyContext = new ApplicationDbContext(options);
        var strategy = strategyContext.Database.CreateExecutionStrategy();
        return await strategy.ExecuteAsync(async () =>
        {
            await using var db = new ApplicationDbContext(options);
            await using var transaction = await db.Database.BeginTransactionAsync(IsolationLevel.Serializable, cancellationToken);
            var part = await PartTransactionLock.AcquireAsync(db, partId, cancellationToken);
            var completed = await db.PartSubmissionAudits.AsNoTracking().SingleOrDefaultAsync(item => item.SubmissionId == successorId, cancellationToken);
            if (completed is not null)
            {
                if (completed.PartId != partId || completed.PreviousSubmissionId != submissionId ||
                    !await db.ApprovalSequences.AnyAsync(item => item.Id == successorId && item.PartId == partId, cancellationToken) ||
                    !await db.PartSubmissionSnapshots.AnyAsync(item => item.Id == successorId && item.PartId == partId, cancellationToken))
                    throw new InvalidOperationException("The previous draft submission attempt is incomplete or inconsistent.");
                await transaction.CommitAsync(cancellationToken);
                return successorId;
            }
            var current = await db.ApprovalSequences.SingleOrDefaultAsync(item => item.Id == submissionId && item.PartId == partId, cancellationToken)
                ?? throw new DbUpdateConcurrencyException("The submission no longer exists. Reload before submitting.");
            if (!current.IsCurrent || !current.RowVersion.SequenceEqual(sequenceVersion))
                throw new DbUpdateConcurrencyException("The submission changed. Reload before submitting.");
            var draft = await db.PartDrafts.SingleOrDefaultAsync(item => item.PartId == partId, cancellationToken)
                ?? throw new DbUpdateConcurrencyException("The draft no longer exists. Reload before submitting.");
            if (draft.SubmissionId != submissionId || !draft.RowVersion.SequenceEqual(draftVersion))
                throw new DbUpdateConcurrencyException("The draft changed. Reload before submitting.");
            if (current.Restore().IsPartLocked)
                throw new InvalidOperationException("The part is locked; the separate draft cannot be submitted.");
            var additions = await db.PartDraftAttachments.AsNoTracking().Where(item => item.PartId == partId).ToListAsync(cancellationToken);
            var removals = await db.PartDraftAttachmentRemovals.AsNoTracking().Where(item => item.PartId == partId).ToListAsync(cancellationToken);
            var (documents, pictures) = await PartSnapshotVerifier.VerifyAsync(db, partId, submissionId, part, occurredAt, cancellationToken, corrections);
            var successor = current.CreateSuccessorForDraftSubmission(successorId, definitions, roles);
            await db.SaveChangesAsync(cancellationToken);
            db.ProductParts.Attach(part);
            part.Update(draft.Name, draft.Description, draft.Manufacturer, draft.Designation, draft.ApplicationDate);
            foreach (var removal in removals)
            {
                if (removal.SubmissionId != submissionId)
                    throw new InvalidOperationException("A draft exclusion refers to a different submission.");
                if (removal.Kind == "Document")
                {
                    var document = documents.SingleOrDefault(item => item.Id == removal.SourceId)
                        ?? throw new InvalidOperationException("An excluded document is missing from the submitted part.");
                    db.Documents.Attach(document);
                    document.AssignToPart(null);
                    documents.Remove(document);
                }
                else if (removal.Kind == "Picture")
                {
                    var picture = pictures.SingleOrDefault(item => item.Id == removal.SourceId)
                        ?? throw new InvalidOperationException("An excluded picture is missing from the submitted part.");
                    db.Pictures.Attach(picture);
                    picture.AssignToPart(null);
                    pictures.Remove(picture);
                }
                else throw new InvalidOperationException("A draft exclusion has an unsupported attachment kind.");
            }
            foreach (var addition in additions)
            {
                if (addition.Kind == "Document")
                {
                    var document = new Document(addition.Name, occurredAt, addition.Notes, partId);
                    document.SetBlob(new DocumentBlob(addition.GetOriginalBytes(), addition.GetThumbnailBytes(), addition.ContentType));
                    db.Documents.Add(document);
                    documents.Add(document);
                }
                else if (addition.Kind == "Picture")
                {
                    var picture = new Picture(addition.Name, occurredAt, addition.Notes, partId);
                    picture.SetBlob(new PictureBlob(addition.GetOriginalBytes(), addition.GetThumbnailBytes(), addition.ContentType));
                    db.Pictures.Add(picture);
                    pictures.Add(picture);
                }
                else throw new InvalidOperationException("A draft addition has an unsupported attachment kind.");
            }
            await db.SaveChangesAsync(cancellationToken);
            await db.PartDraftAttachmentRemovals.Where(item => item.PartId == partId).ExecuteDeleteAsync(cancellationToken);
            await db.PartDraftAttachments.Where(item => item.PartId == partId).ExecuteDeleteAsync(cancellationToken);
            db.ApprovalSequences.Add(successor);
            db.PartSubmissionSnapshots.Add(new StoredPartSnapshot(successorId, part, documents, pictures, occurredAt));
            db.PartSubmissionAudits.Add(audit);
            db.PartDrafts.Remove(draft);
            await db.SaveChangesAsync(cancellationToken);
            await transaction.CommitAsync(cancellationToken);
            return successorId;
        });
    }
}
