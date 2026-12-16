using System.Data;
using Microsoft.EntityFrameworkCore;
using QualityPilot.Application.Approvals;
using QualityPilot.Domain.Entities;

namespace QualityPilot.Infrastructure.Persistence;

/// <summary>Creates a first part submission and its retained records in one SQL transaction.</summary>
/// <remarks>All part and attachment mutation paths and hosts must enforce the same workflow before this can protect submitted content.</remarks>
public sealed class PartSubmissionService(DbContextOptions<ApplicationDbContext> options, TimeProvider timeProvider,
    LegacyAttachmentProtection? attachmentProtection = null)
{
    /// <summary>Captures the current part, its attachments, a configured sequence and submission audit.</summary>
    /// <remarks>Only the first submission is supported; replacement and approved-part change handling require further integration.</remarks>
    /// <param name="partId">The part being submitted.</param>
    /// <param name="steps">The approval configuration.</param>
    /// <param name="actor">The authenticated submitter.</param>
    /// <param name="actorRoles">The authenticated submitter's roles.</param>
    /// <param name="reason">The optional submission reason.</param>
    /// <param name="cancellationToken">Cancels the operation.</param>
    /// <param name="requestId">An optional identifier reused only for retries of the same request.</param>
    /// <param name="expectedContentToken">An optional saved-content token to enforce on initial submission and replay.</param>
    /// <returns>The retained submission identifier.</returns>
    public async Task<Guid> SubmitAsync(int partId, IEnumerable<ApprovalStepDefinition> steps, ApprovalActor actor,
        IEnumerable<string> actorRoles, string? reason, CancellationToken cancellationToken, Guid? requestId = null,
        string? expectedContentToken = null)
    {
        if (partId <= 0)
        {
            throw new ArgumentOutOfRangeException(nameof(partId));
        }
        ArgumentNullException.ThrowIfNull(steps);
        ArgumentNullException.ThrowIfNull(actor);
        ArgumentNullException.ThrowIfNull(actorRoles);
        if (!actorRoles.Any(role => string.Equals(role, "editor", StringComparison.OrdinalIgnoreCase) ||
                                    string.Equals(role, "admin", StringComparison.OrdinalIgnoreCase)))
        {
            throw new UnauthorizedAccessException("Only editors and administrators can submit a part.");
        }
        var definitions = steps.ToArray();
        _ = new ApprovalSequence(definitions);
        if (!definitions.Any(step => step.LocksPartWhenApproved))
        {
            throw new ArgumentException("The approval sequence must contain a locking step.", nameof(steps));
        }
        if (requestId == Guid.Empty)
        {
            throw new ArgumentException("A request identifier must not be empty.", nameof(requestId));
        }
        if (expectedContentToken is not null &&
            (expectedContentToken.Length != 67 || !expectedContentToken.StartsWith("v1:", StringComparison.Ordinal) ||
             expectedContentToken.AsSpan(3).IndexOfAnyExcept("0123456789ABCDEF") >= 0))
        {
            throw new ArgumentException("A valid saved-content token is required.", nameof(expectedContentToken));
        }
        var submissionId = requestId ?? Guid.NewGuid();
        var occurredAt = timeProvider.GetUtcNow().UtcDateTime;
        _ = new PartSubmissionAudit(submissionId, partId, actor, occurredAt, reason);

        await using var strategyContext = new ApplicationDbContext(options);
        var strategy = strategyContext.Database.CreateExecutionStrategy();
        await strategy.ExecuteAsync(async () =>
        {
            await using var db = new ApplicationDbContext(options);
            await using var transaction = await db.Database.BeginTransactionAsync(IsolationLevel.Serializable, cancellationToken);
            var part = await PartTransactionLock.AcquireAsync(db, partId, cancellationToken);
            var existing = await db.ApprovalSequences.AsNoTracking()
                .Where(sequence => sequence.Id == submissionId)
                .Select(sequence => new { sequence.PartId, sequence.IsCurrent })
                .SingleOrDefaultAsync(cancellationToken);
            if (existing is not null)
            {
                var audit = await db.PartSubmissionAudits.AsNoTracking()
                    .SingleOrDefaultAsync(item => item.SubmissionId == submissionId && item.PartId == partId, cancellationToken);
                var complete = existing.PartId == partId && existing.IsCurrent && audit is not null &&
                    string.Equals(audit.UserId, actor.UserId, StringComparison.Ordinal) &&
                    string.Equals(audit.IdentityProvider, actor.IdentityProvider, StringComparison.Ordinal) &&
                    string.Equals(audit.Reason, reason, StringComparison.Ordinal) &&
                    await db.PartSubmissionSnapshots.AnyAsync(snapshot => snapshot.Id == submissionId && snapshot.PartId == partId, cancellationToken);
                if (!complete)
                {
                    throw new InvalidOperationException("The submission request conflicts with an existing or incomplete submission.");
                }
                if (expectedContentToken is not null)
                {
                    var snapshot = await db.PartSubmissionSnapshots.AsNoTracking().Include(item => item.Attachments)
                        .SingleAsync(item => item.Id == submissionId && item.PartId == partId, cancellationToken);
                    if (!string.Equals(snapshot.GetContentToken(), expectedContentToken, StringComparison.Ordinal))
                    {
                        throw new InvalidOperationException("The request token does not match the retained submission.");
                    }
                }
                await transaction.CommitAsync(cancellationToken);
                return;
            }

            if (await db.ApprovalSequences.AnyAsync(sequence => sequence.PartId == partId, cancellationToken))
            {
                throw new InvalidOperationException("This part already has a submission; resubmission is not yet supported.");
            }
            if (expectedContentToken is not null && attachmentProtection?.IsEnabled != true)
            {
                throw new InvalidOperationException("Token-checked submissions require legacy attachment protection on this host.");
            }
            if (expectedContentToken is not null &&
                await db.PartUploadReservations.AnyAsync(item => item.PartId == partId && !item.IsCancelled && item.AttachmentId == null, cancellationToken))
            {
                throw new InvalidOperationException("A reserved attachment upload is still unresolved.");
            }
            var documents = await db.Documents.AsNoTracking().Include(document => document.Blob)
                .Where(document => document.PartId == partId).ToListAsync(cancellationToken);
            var pictures = await db.Pictures.AsNoTracking().Include(picture => picture.Blob)
                .Where(picture => picture.PartId == partId).ToListAsync(cancellationToken);
            var prepared = new PreparedPartSubmission(submissionId, part, documents, pictures, definitions, actor, occurredAt, reason);
            if (expectedContentToken is not null &&
                !string.Equals(prepared.Snapshot.GetContentToken(), expectedContentToken, StringComparison.Ordinal))
            {
                throw new InvalidOperationException("The saved part or attachments changed. Reload them before applying for approval.");
            }
            prepared.AddTo(db);
            await db.SaveChangesAsync(cancellationToken);
            await transaction.CommitAsync(cancellationToken);
        });
        return submissionId;
    }
}
