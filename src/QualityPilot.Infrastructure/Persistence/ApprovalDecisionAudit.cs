using QualityPilot.Application.Approvals;
using QualityPilot.Domain.Entities;

namespace QualityPilot.Infrastructure.Persistence;

/// <summary>One retained step transition produced by a review decision.</summary>
public sealed class ApprovalDecisionAudit
{
    private ApprovalDecisionAudit() { }

    /// <summary>Captures a transition and the identity that caused it.</summary>
    public ApprovalDecisionAudit(Guid operationId, Guid submissionId, int partId, ApprovalStepChange change,
        ApprovalActor actor, DateTime occurredAt, string? reason, bool isCorrection = false)
    {
        ArgumentNullException.ThrowIfNull(change);
        ArgumentNullException.ThrowIfNull(actor);
        if (operationId == Guid.Empty || submissionId == Guid.Empty || partId <= 0)
        {
            throw new ArgumentException("Operation, submission, and part identifiers are required.");
        }
        if (string.IsNullOrWhiteSpace(change.StepKey) || change.StepKey.Length > 100 ||
            UseApprovalStatuses.Normalize(change.PreviousStatus) == UseApprovalStatuses.Normalize(change.NewStatus))
        {
            throw new ArgumentException("A valid status transition is required.", nameof(change));
        }
        if (string.IsNullOrWhiteSpace(actor.UserId) || actor.UserId.Length > 200 ||
            string.IsNullOrWhiteSpace(actor.IdentityProvider) || actor.IdentityProvider.Length > 100 ||
            string.IsNullOrWhiteSpace(actor.UserDetails) || actor.UserDetails.Length > 200)
        {
            throw new ArgumentException("A valid authenticated user identity is required.", nameof(actor));
        }
        if (occurredAt == default || occurredAt.Kind != DateTimeKind.Utc)
        {
            throw new ArgumentException("A UTC decision time is required.", nameof(occurredAt));
        }
        if (reason?.Length > 2000)
        {
            throw new ArgumentException("Reason must be at most 2000 characters.", nameof(reason));
        }
        OperationId = operationId;
        SubmissionId = submissionId;
        PartId = partId;
        StepKey = change.StepKey;
        PreviousStatus = UseApprovalStatuses.Normalize(change.PreviousStatus);
        NewStatus = UseApprovalStatuses.Normalize(change.NewStatus);
        UserId = actor.UserId;
        IdentityProvider = actor.IdentityProvider;
        UserDetails = actor.UserDetails;
        OccurredAt = occurredAt;
        Reason = reason;
        IsCorrection = isCorrection;
    }

    /// <summary>Identifier shared by the transitions from one decision.</summary>
    public Guid OperationId { get; private set; }
    /// <summary>The reviewed submission.</summary>
    public Guid SubmissionId { get; private set; }
    /// <summary>The part whose submission was reviewed.</summary>
    public int PartId { get; private set; }
    /// <summary>The affected step's stable key.</summary>
    public string StepKey { get; private set; } = string.Empty;
    /// <summary>The status before the decision.</summary>
    public string PreviousStatus { get; private set; } = string.Empty;
    /// <summary>The resulting status.</summary>
    public string NewStatus { get; private set; } = string.Empty;
    /// <summary>The authenticated reviewer identifier.</summary>
    public string UserId { get; private set; } = string.Empty;
    /// <summary>The authenticated identity provider.</summary>
    public string IdentityProvider { get; private set; } = string.Empty;
    /// <summary>The authenticated reviewer's displayed identity.</summary>
    public string UserDetails { get; private set; } = string.Empty;
    /// <summary>The UTC decision time.</summary>
    public DateTime OccurredAt { get; private set; }
    /// <summary>Whether this transition was an administrator correction.</summary>
    public bool IsCorrection { get; private set; }
    /// <summary>The optional reason for the decision.</summary>
    public string? Reason { get; private set; }
}
