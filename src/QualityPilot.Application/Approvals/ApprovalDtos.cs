namespace QualityPilot.Application.Approvals;

public record UseApprovalDto(
    int Id,
    int? PartId,
    int ApprovalTypeId,
    string Status,
    DateTime CreatedAt,
    DateTime ApprovedAt,
    string ApprovedBy,
    string Notes,
    string DocumentReference);

public record CreateUseApprovalDetails(
    int PartId,
    int ApprovalTypeId,
    string Notes,
    string DocumentReference,
    string? Reason);

public record UpdateUseApprovalDetails(
    int ApprovalTypeId,
    string Status,
    string Notes,
    string DocumentReference,
    string? Reason);

public record ApprovalActor(string UserId, string IdentityProvider, string UserDetails);

public record ApprovalHistoryDto(
    long Id,
    Guid ApprovalAuditId,
    int ApprovalTypeId,
    string EventType,
    string? PreviousStatus,
    string NewStatus,
    DateTime OccurredAt,
    string UserId,
    string IdentityProvider,
    string UserDetails,
    string? Reason);

public record ApprovalTypeDto(int Id, string ApprovalName, string Notes);

public record ApprovalTypeDetails(string ApprovalName, string Notes);
