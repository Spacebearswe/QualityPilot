using QualityPilot.Api.Requests;
using SkiaSharp;

namespace QualityPilot.Api.Services;

public interface IPictureDataProcessor
{
    Task<ProcessedPictureData> ProcessMultipartAsync(UploadPictureMultipartRequest request, CancellationToken cancellationToken);
    ProcessedPictureData ProcessBase64(UploadPictureBase64Request request);
}

public sealed record ProcessedPictureData(byte[] OriginalBytes, byte[] ThumbnailBytes, string ContentType);

public sealed class PictureDataProcessor : IPictureDataProcessor
{
    private const int MaxFileSizeBytes = 10 * 1024 * 1024;
    private const int ThumbnailMaxPixels = 256;

    public async Task<ProcessedPictureData> ProcessMultipartAsync(UploadPictureMultipartRequest request, CancellationToken cancellationToken)
    {
        if (request is null)
            throw new ArgumentNullException(nameof(request));

        if (request.File is null || request.File.Length == 0)
            throw new ArgumentException("Picture file is required", nameof(request));

        if (request.File.Length > MaxFileSizeBytes)
            throw new ArgumentException("Picture file exceeds max size of 10 MB", nameof(request));

        var declaredType = NormalizeContentType(request.File.ContentType);

        await using var stream = request.File.OpenReadStream();
        using var memory = new MemoryStream();
        var buffer = new byte[81920];
        int read;

        while ((read = await stream.ReadAsync(buffer.AsMemory(), cancellationToken)) > 0)
        {
            if (memory.Length + read > MaxFileSizeBytes)
                throw new ArgumentException("Picture file exceeds max size of 10 MB", nameof(request));

            await memory.WriteAsync(buffer.AsMemory(0, read), cancellationToken);
        }

        var originalBytes = memory.ToArray();
        var contentType = ValidateAndDetectImage(originalBytes, declaredType);
        var thumbnailBytes = CreateThumbnail(originalBytes, contentType);

        return new ProcessedPictureData(originalBytes, thumbnailBytes, contentType);
    }

    public ProcessedPictureData ProcessBase64(UploadPictureBase64Request request)
    {
        if (request is null)
            throw new ArgumentNullException(nameof(request));

        var declaredType = NormalizeContentType(request.ContentType);
        var base64 = request.Base64Data;

        if (string.IsNullOrWhiteSpace(base64))
            throw new ArgumentException("Picture bytes are required", nameof(request));

        var commaIndex = base64.IndexOf(',');
        if (commaIndex >= 0)
        {
            var dataUri = base64[..commaIndex];
            if (!dataUri.StartsWith("data:", StringComparison.OrdinalIgnoreCase) || !dataUri.EndsWith(";base64", StringComparison.OrdinalIgnoreCase))
                throw new ArgumentException("Base64Data must be base64 or a base64 data URI.", nameof(request));

            var dataUriType = NormalizeContentType(dataUri[5..].Split(';', 2)[0]);
            if (declaredType != "application/octet-stream" && declaredType != dataUriType)
                throw new ArgumentException("Data URI content type does not match the declared content type.", nameof(request));
            declaredType = dataUriType;
            base64 = base64[(commaIndex + 1)..];
        }

        if (base64.Count(character => !char.IsWhiteSpace(character)) > ((MaxFileSizeBytes + 2) / 3) * 4)
            throw new ArgumentException("Picture file exceeds max size of 10 MB", nameof(request));

        byte[] originalBytes;

        try
        {
            originalBytes = Convert.FromBase64String(base64);
        }
        catch (FormatException ex)
        {
            throw new ArgumentException("Base64Data is not valid base64", nameof(request), ex);
        }

        if (originalBytes.Length == 0)
            throw new ArgumentException("Picture bytes are required", nameof(request));

        if (originalBytes.Length > MaxFileSizeBytes)
            throw new ArgumentException("Picture file exceeds max size of 10 MB", nameof(request));

        var contentType = ValidateAndDetectImage(originalBytes, declaredType);
        var thumbnailBytes = CreateThumbnail(originalBytes, contentType);

        return new ProcessedPictureData(originalBytes, thumbnailBytes, contentType);
    }

    private static byte[] CreateThumbnail(byte[] originalBytes, string contentType)
    {
        using var originalBitmap = SKBitmap.Decode(originalBytes)
            ?? throw new ArgumentException("Picture bytes are not a valid image", nameof(originalBytes));

        var scale = Math.Min(
            1.0,
            Math.Min(
                (double)ThumbnailMaxPixels / originalBitmap.Width,
                (double)ThumbnailMaxPixels / originalBitmap.Height));

        var targetWidth = Math.Max(1, (int)Math.Round(originalBitmap.Width * scale));
        var targetHeight = Math.Max(1, (int)Math.Round(originalBitmap.Height * scale));

        using var resizedBitmap = originalBitmap.Resize(
            new SKImageInfo(targetWidth, targetHeight),
            SKSamplingOptions.Default)
            ?? throw new ArgumentException("Unable to generate thumbnail for image", nameof(originalBytes));

        using var image = SKImage.FromBitmap(resizedBitmap);
        var encodedFormat = contentType == "image/png"
            ? SKEncodedImageFormat.Png
            : SKEncodedImageFormat.Jpeg;

        using var data = image.Encode(encodedFormat, 90)
            ?? throw new ArgumentException("Unable to encode thumbnail image", nameof(originalBytes));

        return data.ToArray();
    }

    private static string ValidateAndDetectImage(byte[] bytes, string declaredType)
    {
        var detectedType = DetectImageType(bytes);
        if (detectedType is null)
            throw new ArgumentException("Picture bytes are not a supported image format. Supported types: image/jpeg and image/png.", nameof(bytes));

        if (declaredType is not ("application/octet-stream" or "") && declaredType != detectedType)
            throw new ArgumentException($"Picture MIME type '{declaredType}' does not match detected type '{detectedType}'.", nameof(bytes));

        using var data = SKData.CreateCopy(bytes);
        using var codec = SKCodec.Create(data);
        if (codec is null || codec.Info.Width <= 0 || codec.Info.Height <= 0)
            throw new ArgumentException("Picture bytes are not a valid decodable image", nameof(bytes));
        if ((long)codec.Info.Width * codec.Info.Height > 40_000_000)
            throw new ArgumentException("Picture dimensions exceed the maximum of 40 megapixels.", nameof(bytes));

        return detectedType;
    }

    private static string? DetectImageType(byte[] bytes)
    {
        if (bytes.Length >= 8 && bytes.AsSpan(0, 8).SequenceEqual(new byte[] { 0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A }))
            return "image/png";

        if (bytes.Length >= 3 && bytes[0] == 0xFF && bytes[1] == 0xD8 && bytes[2] == 0xFF)
            return "image/jpeg";

        return null;
    }

    private static string NormalizeContentType(string? contentType)
    {
        if (string.IsNullOrWhiteSpace(contentType))
            return "application/octet-stream";

        var normalized = contentType.Split(';', 2)[0].Trim().ToLowerInvariant();

        return normalized switch
        {
            "image/jpg" or "image/pjpeg" => "image/jpeg",
            "image/x-png" => "image/png",
            "image/x-ms-bmp" => "image/bmp",
            _ => normalized
        };
    }
}
