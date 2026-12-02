namespace QualityPilot.Api.Requests;

public record AddUseApprovalRequest(
    DateTime ApprovedAt,
    string ApprovedBy,
    string Notes
);
