namespace QualityPilot.Application.DTOs;

public record DocumentDto(
    int Id,
    string Name,
    string Notes,
    int ReplaceDocumentId,
    int ReplacedByDocumentId,
    DateTime CreatedAt,
    int? ProductId = null,
    int? PartId = null
);
