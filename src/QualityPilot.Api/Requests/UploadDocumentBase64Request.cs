namespace QualityPilot.Api.Requests;

public record UploadDocumentBase64Request(
    string Name,
    string Notes,
    string ContentType,
    string Base64Data,
    int? PartId,
    int ReplaceDocumentId,
    int ReplacedByDocumentId,
    int? ProductId = null
);
