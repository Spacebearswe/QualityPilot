namespace QualityPilot.Domain.Entities;

/// <summary>Original picture content and its thumbnail.</summary>
public class PictureBlob
{
    public int PictureId { get; private set; }
    public byte[] OriginalBytes { get; private set; }
    public byte[] ThumbnailBytes { get; private set; }
    public string ContentType { get; private set; }
    public int OriginalByteLength { get; private set; }
    public int ThumbnailByteLength { get; private set; }
    public DateTime CreatedAt { get; private set; }

    public PictureBlob(byte[] originalBytes, byte[] thumbnailBytes, string contentType)
    {
        ArgumentNullException.ThrowIfNull(originalBytes);
        ArgumentNullException.ThrowIfNull(thumbnailBytes);
        if (originalBytes.Length == 0 || thumbnailBytes.Length == 0 || string.IsNullOrWhiteSpace(contentType))
        {
            throw new ArgumentException("Picture content, thumbnail, and content type are required.");
        }

        OriginalBytes = originalBytes;
        ThumbnailBytes = thumbnailBytes;
        ContentType = contentType;
        OriginalByteLength = originalBytes.Length;
        ThumbnailByteLength = thumbnailBytes.Length;
        CreatedAt = DateTime.UtcNow;
    }
}
