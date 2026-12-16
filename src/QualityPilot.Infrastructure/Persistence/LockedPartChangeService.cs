using System.Data;
using Microsoft.EntityFrameworkCore;
using QualityPilot.Application.Approvals;
using QualityPilot.Application.ProductParts;

namespace QualityPilot.Infrastructure.Persistence;

/// <summary>Atomically changes locked part data and creates a retained pending approval version.</summary>
/// <remarks>Not exposed by an API. All part and attachment mutation paths must participate in the workflow before this service can protect a part.</remarks>
public sealed class LockedPartChangeService(DbContextOptions<ApplicationDbContext> options, TimeProvider timeProvider,
    AuditedCorrectionVerification? corrections = null)
{
    /// <summary>Changes part data as an administrator, returning the successor submission identifier, or null when nothing changes.</summary>
    /// <param name="partId">The locked part identifier.</param>
    /// <param name="submissionId">The current submission identifier read by the caller.</param>
    /// <param name="expectedRowVersion">The current sequence's SQL rowversion.</param>
    /// <param name="details">The desired part data.</param>
    /// <param name="actor">An authenticated identity supplied by a trusted boundary.</param>
    /// <param name="actorRoles">The actor's trusted roles.</param>
    /// <param name="reason">An optional change reason.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    public Task<Guid?> ChangeAsync(int partId, Guid submissionId, byte[] expectedRowVersion, ProductPartDetails details,
        ApprovalActor actor, IEnumerable<string> actorRoles, string? reason, CancellationToken cancellationToken) =>
        ChangeCoreAsync(partId, submissionId, expectedRowVersion, details, actor, actorRoles, reason, null, cancellationToken);

    internal Task<Guid?> ChangeForRequestAsync(int partId, int requestId, Guid submissionId, byte[] expectedRowVersion,
        ProductPartDetails details, ApprovalActor actor, IEnumerable<string> actorRoles, string? reason, CancellationToken cancellationToken) =>
        ChangeCoreAsync(partId, submissionId, expectedRowVersion, details, actor, actorRoles, reason, requestId, cancellationToken);

    private async Task<Guid?> ChangeCoreAsync(int partId, Guid submissionId, byte[] expectedRowVersion, ProductPartDetails details,
        ApprovalActor actor, IEnumerable<string> actorRoles, string? reason, int? requestId, CancellationToken cancellationToken)
    {
        if (partId <= 0) throw new ArgumentOutOfRangeException(nameof(partId));
        if (submissionId == Guid.Empty) throw new ArgumentException("A submission identifier is required.", nameof(submissionId));
        ArgumentNullException.ThrowIfNull(expectedRowVersion);
        if (expectedRowVersion.Length != 8) throw new ArgumentException("A SQL rowversion must contain eight bytes.", nameof(expectedRowVersion));
        ArgumentNullException.ThrowIfNull(details);
        if (string.IsNullOrWhiteSpace(details.Name) || details.Name.Length > 200)
        {
            throw new ArgumentException("Name is required and can be at most 200 characters.", nameof(details));
        }
        ArgumentNullException.ThrowIfNull(actorRoles);
        var roles = actorRoles.ToArray();
        if (!roles.Contains("admin", StringComparer.OrdinalIgnoreCase))
        {
            throw new UnauthorizedAccessException("Only an administrator can change a locked part.");
        }
        var successorId = Guid.NewGuid();
        var occurredAt = timeProvider.GetUtcNow().UtcDateTime;
        var audit = new PartSubmissionAudit(successorId, partId, actor, occurredAt, reason, submissionId);
        var version = expectedRowVersion.ToArray();
        var description = details.Description?.Trim() ?? string.Empty;
        var manufacturer = details.Manufacturer?.Trim() ?? string.Empty;
        var designation = details.Designation?.Trim() ?? string.Empty;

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
                    !await db.PartSubmissionSnapshots.AnyAsync(item => item.Id == successorId && item.PartId == partId, cancellationToken) ||
                    (requestId.HasValue && !await db.PartChangeRequests.AnyAsync(item => item.Id == requestId.Value &&
                        item.PartId == partId && item.Status == "Applied" && item.AppliedSubmissionId == successorId, cancellationToken)))
                {
                    throw new InvalidOperationException("The previous change attempt is incomplete or inconsistent.");
                }
                await transaction.CommitAsync(cancellationToken);
                return (Guid?)successorId;
            }
            var changeRequest = requestId.HasValue
                ? await db.PartChangeRequests.SingleOrDefaultAsync(item => item.Id == requestId.Value && item.PartId == partId, cancellationToken)
                    ?? throw new KeyNotFoundException("The change request does not exist for this part.")
                : null;
            if (changeRequest is not null && (changeRequest.Status != "Accepted" || changeRequest.AppliedSubmissionId is not null))
                throw new InvalidOperationException("Only an unapplied accepted change request can be applied.");
            var current = await db.ApprovalSequences.SingleOrDefaultAsync(item => item.Id == submissionId && item.PartId == partId, cancellationToken)
                ?? throw new KeyNotFoundException("The submission does not exist for this part.");
            if (!current.IsCurrent || !current.RowVersion.SequenceEqual(version))
            {
                throw new DbUpdateConcurrencyException("The submission is no longer current or has changed. Reload before editing.");
            }
            if (!current.Restore().IsPartLocked)
            {
                throw new InvalidOperationException("The part is not locked.");
            }
            var (documents, pictures) = await PartSnapshotVerifier.VerifyAsync(db, partId, submissionId, part, occurredAt, cancellationToken, corrections);
            if (part.Name == details.Name && part.Description == description && part.Manufacturer == manufacturer &&
                part.Designation == designation && part.ApplicationDate == details.ApplicationDate)
            {
                await transaction.CommitAsync(cancellationToken);
                return null;
            }

            var successor = current.CreateSuccessorForLockedChange(successorId, roles);
            await db.SaveChangesAsync(cancellationToken);
            db.ProductParts.Attach(part);
            part.Update(details.Name, description, manufacturer, designation, details.ApplicationDate);
            db.ApprovalSequences.Add(successor);
            db.PartSubmissionSnapshots.Add(new StoredPartSnapshot(successorId, part, documents, pictures, occurredAt));
            db.PartSubmissionAudits.Add(audit);
            changeRequest?.MarkApplied(successorId);
            await db.SaveChangesAsync(cancellationToken);
            await transaction.CommitAsync(cancellationToken);
            return (Guid?)successorId;
        });
    }
}
