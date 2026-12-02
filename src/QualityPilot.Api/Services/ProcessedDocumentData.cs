namespace QualityPilot.Api.Services;

public sealed record ProcessedDocumentData(byte[] OriginalBytes, byte[] ThumbnailBytes, string ContentType);
