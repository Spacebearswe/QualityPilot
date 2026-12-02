namespace QualityPilot.Application.Approvals;

public record UseApprovalDto(
    int Id,
    int ApprovalTypeId,
    DateTime ApprovedAt,
    string ApprovedBy,
    string Notes,
    string DocumentReference);

public record UseApprovalDetails(
    int ApprovalTypeId,
    DateTime ApprovedAt,
    string ApprovedBy,
    string Notes,
    string DocumentReference);

public record ApprovalTypeDto(int Id, string ApprovalName, string Notes);

public record ApprovalTypeDetails(string ApprovalName, string Notes);
