namespace QualityPilot.Application.DTOs;

public record ProductDto(
    int Id,
    string Name,
    string Description,
    string Manufacturer,
    string Designation,
    DateTime ApplicationDate,
    List<PartDto> Parts);
