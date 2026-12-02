namespace QualityPilot.Application.DTOs;

public record UseApprovalDto(
    int Id,
    int ApprovalType,
    DateTime ApprovedAt,
    string ApprovedBy,
    string Notes,
    string DocumentReference
);
