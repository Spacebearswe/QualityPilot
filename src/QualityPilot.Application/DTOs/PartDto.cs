namespace QualityPilot.Application.DTOs;

public record PartDto(
    int Id,
    string Name,    
    string Description,
    string Manufacturer,
    string Designation,
    DateTime ApplicationDate,
    List<UseApprovalDto> UseApprovals
);
