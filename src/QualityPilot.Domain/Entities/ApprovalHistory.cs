namespace QualityPilot.Domain.Entities;

/// <summary>An append-only record of an approval's creation or status change.</summary>
public sealed class ApprovalHistory
{
    private ApprovalHistory() { }

    public ApprovalHistory(Guid approvalAuditId, int partId, int approvalTypeId, string eventType,
        string? previousStatus, string newStatus, DateTime occurredAt, string userId,
        string identityProvider, string userDetails, string? reason)
    {
        ApprovalAuditId = approvalAuditId;
        PartId = partId;
        ApprovalTypeId = approvalTypeId;
        EventType = eventType;
        PreviousStatus = previousStatus;
        NewStatus = newStatus;
        OccurredAt = occurredAt;
        UserId = userId;
        IdentityProvider = identityProvider;
        UserDetails = userDetails;
        Reason = reason;
    }

    public long Id { get; private set; }
    public Guid ApprovalAuditId { get; private set; }
    public int PartId { get; private set; }
    public int ApprovalTypeId { get; private set; }
    public string EventType { get; private set; } = string.Empty;
    public string? PreviousStatus { get; private set; }
    public string NewStatus { get; private set; } = string.Empty;
    public DateTime OccurredAt { get; private set; }
    public string UserId { get; private set; } = string.Empty;
    public string IdentityProvider { get; private set; } = string.Empty;
    public string UserDetails { get; private set; } = string.Empty;
    public string? Reason { get; private set; }
}
