using System.Data;
using Microsoft.EntityFrameworkCore;
using QualityPilot.Application.Approvals;
using QualityPilot.Domain.Entities;

namespace QualityPilot.Infrastructure.Persistence;

/// <summary>Records a decision against an existing submitted approval sequence.</summary>
/// <remarks>Not exposed by an API. Trusted identity, part locking and snapshot coordination must be enforced before use.</remarks>
public sealed class ApprovalDecisionService(DbContextOptions<ApplicationDbContext> options, TimeProvider timeProvider,
    AuditedCorrectionVerification? corrections = null)
{
    /// <summary>Applies an authorized decision and records all resulting transitions atomically.</summary>
    /// <param name="submissionId">The submitted version being reviewed.</param>
    /// <param name="expectedRowVersion">The eight-byte SQL rowversion read with that version.</param>
    /// <param name="stepKey">The step being reviewed.</param>
    /// <param name="status">The requested status.</param>
    /// <param name="actor">Identity obtained by the trusted API boundary.</param>
    /// <param name="actorRoles">Roles obtained by the trusted API boundary.</param>
    /// <param name="reason">Optional reason for this decision.</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    /// <returns>True when a status changed; false for a no-op.</returns>
    public Task<bool> DecideAsync(Guid submissionId, byte[] expectedRowVersion, string stepKey, string status,
        ApprovalActor actor, IEnumerable<string> actorRoles, string? reason, CancellationToken cancellationToken) =>
        ChangeAsync(submissionId, expectedRowVersion, stepKey, status, actor, actorRoles, reason, false, cancellationToken);

    /// <summary>Corrects a single approval status as an administrator and records the correction.</summary>
    public Task<bool> CorrectAsync(Guid submissionId, byte[] expectedRowVersion, string stepKey, string status,
        ApprovalActor actor, IEnumerable<string> actorRoles, string? reason, CancellationToken cancellationToken) =>
        ChangeAsync(submissionId, expectedRowVersion, stepKey, status, actor, actorRoles, reason, true, cancellationToken);

    private async Task<bool> ChangeAsync(Guid submissionId, byte[] expectedRowVersion, string stepKey, string status,
        ApprovalActor actor, IEnumerable<string> actorRoles, string? reason, bool isCorrection, CancellationToken cancellationToken)
    {
        if (submissionId == Guid.Empty) throw new ArgumentException("A submission identifier is required.", nameof(submissionId));
        ArgumentNullException.ThrowIfNull(expectedRowVersion);
        if (expectedRowVersion.Length != 8) throw new ArgumentException("A SQL rowversion must contain eight bytes.", nameof(expectedRowVersion));
        if (string.IsNullOrWhiteSpace(stepKey) || stepKey.Length > 100) throw new ArgumentException("A valid step key is required.", nameof(stepKey));
        var normalizedStatus = UseApprovalStatuses.Normalize(status);
        ArgumentNullException.ThrowIfNull(actor);
        ArgumentNullException.ThrowIfNull(actorRoles);
        if (string.IsNullOrWhiteSpace(actor.UserId) || actor.UserId.Length > 200 ||
            string.IsNullOrWhiteSpace(actor.IdentityProvider) || actor.IdentityProvider.Length > 100 ||
            string.IsNullOrWhiteSpace(actor.UserDetails) || actor.UserDetails.Length > 200 || reason?.Length > 2000)
        {
            throw new ArgumentException("A valid authenticated actor and reason are required.");
        }
        var roles = actorRoles.ToArray();
        if (isCorrection && !roles.Contains("admin", StringComparer.OrdinalIgnoreCase))
        {
            throw new UnauthorizedAccessException("Only an administrator can correct an approval status.");
        }
        var version = expectedRowVersion.ToArray();
        var operationId = Guid.NewGuid();
        var occurredAt = timeProvider.GetUtcNow().UtcDateTime;
        await using var strategyContext = new ApplicationDbContext(options);
        var strategy = strategyContext.Database.CreateExecutionStrategy();
        return await strategy.ExecuteAsync(async () =>
        {
            await using var db = new ApplicationDbContext(options);
            var partId = await db.ApprovalSequences.AsNoTracking()
                .Where(item => item.Id == submissionId)
                .Select(item => (int?)item.PartId)
                .SingleOrDefaultAsync(cancellationToken)
                ?? throw new KeyNotFoundException("The submission does not exist.");
            await using var transaction = await db.Database.BeginTransactionAsync(IsolationLevel.Serializable, cancellationToken);
            var part = await PartTransactionLock.AcquireAsync(db, partId, cancellationToken);
            if (await db.ApprovalDecisionAudits.AnyAsync(audit => audit.OperationId == operationId, cancellationToken))
            {
                await transaction.CommitAsync(cancellationToken);
                return true;
            }
            var stored = await db.ApprovalSequences.SingleOrDefaultAsync(item => item.Id == submissionId && item.PartId == partId, cancellationToken)
                ?? throw new KeyNotFoundException("The submission does not exist for this part.");
            if (!stored.IsCurrent || !stored.RowVersion.SequenceEqual(version))
            {
                throw new DbUpdateConcurrencyException("The submission is no longer current or has changed. Reload it before reviewing.");
            }
            var sequence = stored.Restore();
            var changes = isCorrection
                ? sequence.Correct(stepKey, normalizedStatus, roles)
                : sequence.Decide(stepKey, normalizedStatus, roles);
            if (!isCorrection && normalizedStatus == UseApprovalStatuses.Ok)
            {
                await PartSnapshotVerifier.VerifyAsync(db, partId, submissionId, part, occurredAt, cancellationToken, corrections);
            }
            if (changes.Count == 0)
            {
                await transaction.CommitAsync(cancellationToken);
                return false;
            }
            stored.Update(sequence);
            db.ApprovalDecisionAudits.AddRange(changes.Select(change =>
                new ApprovalDecisionAudit(operationId, submissionId, stored.PartId, change, actor, occurredAt, reason, isCorrection)));
            await db.SaveChangesAsync(cancellationToken);
            await transaction.CommitAsync(cancellationToken);
            return true;
        });
    }
}
