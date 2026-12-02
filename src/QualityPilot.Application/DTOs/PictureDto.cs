namespace QualityPilot.Application.DTOs;

public record PictureDto(
    int Id,
    string Name,
    string Notes,
    int ReplacePictureId,
    int ReplacedByPictureId,
    DateTime CreatedAt,
    int? ProductId = null,
    int? PartId = null
);
