namespace QualityPilot.Application.ProductParts;

/// <summary>A product part returned by the API.</summary>
public record ProductPartDto(int Id, string Name, string Description, string Manufacturer, string Designation, DateTime ApplicationDate);

/// <summary>The fields used to create or update a product part.</summary>
public record ProductPartDetails(string Name, string? Description, string? Manufacturer, string? Designation, DateTime ApplicationDate);
