using System.Data;
using Microsoft.EntityFrameworkCore;

namespace QualityPilot.Infrastructure.Persistence;

/// <summary>A point-in-time usability result for a part.</summary>
/// <param name="SubmissionId">The current submission, or null when the part has never been submitted.</param>
/// <param name="IsUsable">Whether the current submission has all required approvals.</param>
public sealed record PartUsability(Guid? SubmissionId, bool IsUsable);

/// <summary>Reads whether the current submitted part is usable.</summary>
/// <remarks>Not registered or exposed. This point-in-time result does not prevent subsequent changes; all mutation and consumption paths must enforce the workflow boundary.</remarks>
public sealed class PartUsabilityService(DbContextOptions<ApplicationDbContext> options, TimeProvider timeProvider,
    AuditedCorrectionVerification? corrections = null)
{
    /// <summary>Checks current approvals and verifies the live part against its submitted snapshot.</summary>
    /// <param name="partId">The part identifier.</param>
    /// <param name="actorRoles">The roles provided by a trusted caller.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The current submission and usability, or an unsubmitted, unusable result.</returns>
    public async Task<PartUsability> GetAsync(int partId, IEnumerable<string> actorRoles, CancellationToken cancellationToken)
    {
        if (partId <= 0) throw new ArgumentOutOfRangeException(nameof(partId));
        ArgumentNullException.ThrowIfNull(actorRoles);
        if (!actorRoles.Any(role => string.Equals(role, "reader", StringComparison.OrdinalIgnoreCase) ||
                                    string.Equals(role, "editor", StringComparison.OrdinalIgnoreCase) ||
                                    string.Equals(role, "approver", StringComparison.OrdinalIgnoreCase) ||
                                    string.Equals(role, "admin", StringComparison.OrdinalIgnoreCase)))
            throw new UnauthorizedAccessException("A permitted role is required to read part usability.");

        await using var strategyContext = new ApplicationDbContext(options);
        var strategy = strategyContext.Database.CreateExecutionStrategy();
        return await strategy.ExecuteAsync(async () =>
        {
            await using var db = new ApplicationDbContext(options);
            await using var transaction = await db.Database.BeginTransactionAsync(IsolationLevel.Serializable, cancellationToken);
            var part = await PartTransactionLock.AcquireAsync(db, partId, cancellationToken);
            var current = await db.ApprovalSequences.AsNoTracking()
                .SingleOrDefaultAsync(item => item.PartId == partId && item.IsCurrent, cancellationToken);
            if (current is null)
            {
                if (await db.ApprovalSequences.AnyAsync(item => item.PartId == partId, cancellationToken))
                    throw new InvalidOperationException("The part has submission history but no current submission.");
                await transaction.CommitAsync(cancellationToken);
                return new PartUsability(null, false);
            }
            var sequence = current.Restore();
            await PartSnapshotVerifier.VerifyAsync(db, partId, current.Id, part, timeProvider.GetUtcNow().UtcDateTime, cancellationToken, corrections);
            var result = new PartUsability(current.Id, sequence.IsUsable);
            await transaction.CommitAsync(cancellationToken);
            return result;
        });
    }
}
