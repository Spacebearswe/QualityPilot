namespace QualityPilot.Domain.Entities;

/// <summary>Defines the currently supported use-approval statuses.</summary>
public static class UseApprovalStatuses
{
    /// <summary>The approval is stopped.</summary>
    public const string Stop = "Stop";

    /// <summary>The approval is awaiting confirmation.</summary>
    public const string Pending = "Pending";

    /// <summary>The approval has been confirmed.</summary>
    public const string Ok = "Ok";

    /// <summary>Returns the canonical status value or throws when the value is unsupported.</summary>
    public static string Normalize(string status)
    {
        if (string.IsNullOrWhiteSpace(status))
        {
            throw new ArgumentException("A status is required.", nameof(status));
        }

        return status.Trim().ToUpperInvariant() switch
        {
            "STOP" => Stop,
            "PENDING" => Pending,
            "OK" => Ok,
            _ => throw new ArgumentException("Status must be Stop, Pending, or Ok.", nameof(status))
        };
    }
}

/// <summary>Tracks the status and latest confirmation details for an approval.</summary>
public class UseApproval
{
    private UseApproval()
    {
        Status = UseApprovalStatuses.Pending;
        ApprovedBy = string.Empty;
        Notes = string.Empty;
        DocumentReference = string.Empty;
    }

    public int Id { get; private set; }
    public Guid AuditId { get; private set; } = Guid.NewGuid();
    public int? PartId { get; private set; }
    public byte[] RowVersion { get; private set; } = [];
    public int ApprovalTypeId { get; private set; }
    public string Status { get; private set; }
    public DateTime CreatedAt { get; private set; }
    public DateTime ApprovedAt { get; private set; }
    public string ApprovedBy { get; private set; }
    public string Notes { get; private set; }
    public string DocumentReference { get; private set; }

    /// <summary>Creates a pending approval whose initial approval timestamp equals its creation time.</summary>
    public UseApproval(int partId, int approvalTypeId, string notes, string documentReference, DateTime createdAt)
    {
        if (partId <= 0)
        {
            throw new ArgumentException("A part is required.", nameof(partId));
        }
        if (createdAt == default)
        {
            throw new ArgumentException("Creation time is required.", nameof(createdAt));
        }

        PartId = partId;
        ApprovalTypeId = approvalTypeId;
        Status = UseApprovalStatuses.Pending;
        CreatedAt = createdAt;
        ApprovedAt = createdAt;
        ApprovedBy = string.Empty;
        Notes = notes;
        DocumentReference = documentReference;
    }

    /// <summary>Updates editable approval details and records a new confirmation when entering Ok.</summary>
    public void Update(int approvalTypeId, string status, string? approvedBy, string notes, string documentReference, DateTime changedAt)
    {
        var normalizedStatus = UseApprovalStatuses.Normalize(status);
        if (approvalTypeId != ApprovalTypeId)
        {
            throw new ArgumentException("An approval's type cannot be changed.", nameof(approvalTypeId));
        }
        if (changedAt == default)
        {
            throw new ArgumentException("Change time is required.", nameof(changedAt));
        }

        if (normalizedStatus == UseApprovalStatuses.Ok && Status != UseApprovalStatuses.Ok)
        {
            if (string.IsNullOrWhiteSpace(approvedBy) || approvedBy.Length > 200)
            {
                throw new ArgumentException("An approver is required and must be at most 200 characters when confirming an approval.", nameof(approvedBy));
            }

            ApprovedBy = approvedBy;
            ApprovedAt = changedAt;
        }

        ApprovalTypeId = approvalTypeId;
        Status = normalizedStatus;
        Notes = notes;
        DocumentReference = documentReference;
    }
}
