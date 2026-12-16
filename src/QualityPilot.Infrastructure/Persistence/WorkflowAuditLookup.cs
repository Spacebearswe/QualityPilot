using Microsoft.EntityFrameworkCore;

namespace QualityPilot.Infrastructure.Persistence;

/// <summary>Reads retained workflow submission and decision history for a part.</summary>
public sealed class WorkflowAuditLookup(ApplicationDbContext db)
{
    /// <summary>Returns all workflow audit entries, including superseded submissions.</summary>
    /// <param name="partId">The saved part identifier.</param>
    /// <param name="cancellationToken">Cancels the database queries.</param>
    /// <returns>Null for a missing part; otherwise its workflow audit entries.</returns>
    public async Task<IReadOnlyList<WorkflowAuditEntry>?> GetAsync(int partId, CancellationToken cancellationToken)
    {
        if (!await db.ProductParts.AsNoTracking().AnyAsync(part => part.Id == partId, cancellationToken))
        {
            return null;
        }

        var submissions = await db.PartSubmissionAudits.AsNoTracking()
            .Where(item => item.PartId == partId)
            .Select(item => new WorkflowAuditEntry(item.SubmissionId, item.SubmissionId, "Submission", null,
                null, null, item.UserDetails, item.OccurredAt, item.Reason))
            .ToListAsync(cancellationToken);
        var decisions = await db.ApprovalDecisionAudits.AsNoTracking()
            .Where(item => item.PartId == partId)
            .Select(item => new WorkflowAuditEntry(item.OperationId, item.SubmissionId,
                item.IsCorrection ? "Correction" : "Decision", item.StepKey, item.PreviousStatus,
                item.NewStatus, item.UserDetails, item.OccurredAt, item.Reason))
            .ToListAsync(cancellationToken);

        return submissions.Concat(decisions)
            .Select(item => item with { OccurredAt = DateTime.SpecifyKind(item.OccurredAt, DateTimeKind.Utc) })
            .OrderByDescending(item => item.OccurredAt)
            .ThenBy(item => item.EventType, StringComparer.Ordinal)
            .ThenBy(item => item.EventId)
            .ThenBy(item => item.StepKey, StringComparer.Ordinal)
            .ToArray();
    }
}

/// <summary>A retained workflow submission or status transition.</summary>
/// <param name="EventId">Submission or decision operation identifier.</param>
/// <param name="SubmissionId">The version to which the event belongs.</param>
/// <param name="EventType">Submission, Decision, or Correction.</param>
/// <param name="StepKey">The affected step, if this is a decision.</param>
/// <param name="PreviousStatus">Status before a decision.</param>
/// <param name="NewStatus">Status after a decision.</param>
/// <param name="UserDetails">The authenticated user's display details.</param>
/// <param name="OccurredAt">The event time in UTC.</param>
/// <param name="Reason">The optional reason.</param>
public sealed record WorkflowAuditEntry(Guid EventId, Guid SubmissionId, string EventType, string? StepKey,
    string? PreviousStatus, string? NewStatus, string UserDetails, DateTime OccurredAt, string? Reason);
