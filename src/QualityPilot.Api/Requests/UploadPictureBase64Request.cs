namespace QualityPilot.Api.Requests;

public record UploadPictureBase64Request(
    string Name,
    string Notes,
    string ContentType,
    string Base64Data,
    int? PartId,
    int ReplacePictureId,
    int ReplacedByPictureId,
    int? ProductId = null
);
