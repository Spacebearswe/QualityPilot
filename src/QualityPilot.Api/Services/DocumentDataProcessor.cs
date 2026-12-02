using QualityPilot.Api.Requests;
using Microsoft.AspNetCore.Http;

namespace QualityPilot.Api.Services;

public sealed class DocumentDataProcessor : IDocumentDataProcessor
{
    private const int MaxFileSizeBytes = 10 * 1024 * 1024;
    private const string PdfContentType = "application/pdf";
    private const string TextContentType = "text/plain";
    private const string DocxContentType = "application/vnd.openxmlformats-officedocument.wordprocessingml.document";

    private readonly IPdfThumbnailRenderer _pdfThumbnailRenderer;
    private readonly ITextThumbnailRenderer _textThumbnailRenderer;
    private readonly IDocxThumbnailRenderer _docxThumbnailRenderer;

    public DocumentDataProcessor(
        IPdfThumbnailRenderer pdfThumbnailRenderer,
        ITextThumbnailRenderer textThumbnailRenderer,
        IDocxThumbnailRenderer docxThumbnailRenderer)
    {
        _pdfThumbnailRenderer = pdfThumbnailRenderer;
        _textThumbnailRenderer = textThumbnailRenderer;
        _docxThumbnailRenderer = docxThumbnailRenderer;
    }

    public async Task<ProcessedDocumentData> ProcessMultipartAsync(UploadDocumentMultipartRequest request, CancellationToken cancellationToken)
    {
        if (request is null)
            throw new ArgumentNullException(nameof(request));

        if (request.File is null || request.File.Length == 0)
            throw new ArgumentException("Document file is required", nameof(request));

        if (request.File.Length > MaxFileSizeBytes)
            throw new ArgumentException("Document file exceeds max size of 10 MB", nameof(request));

        var contentType = NormalizeContentType(request.File.ContentType);

        await using var stream = request.File.OpenReadStream();
        using var memory = new MemoryStream();
        var buffer = new byte[81920];
        int read;

        while ((read = await stream.ReadAsync(buffer.AsMemory(), cancellationToken)) > 0)
        {
            if (memory.Length + read > MaxFileSizeBytes)
                throw new ArgumentException("Document file exceeds max size of 10 MB", nameof(request));

            await memory.WriteAsync(buffer.AsMemory(0, read), cancellationToken);
        }

        var originalBytes = memory.ToArray();
        if (originalBytes.Length == 0)
            throw new ArgumentException("Document bytes are required", nameof(request));
        ValidateAndDetectDocument(originalBytes, contentType);
        var thumbnailBytes = CreateThumbnailBytes(originalBytes, contentType);

        return new ProcessedDocumentData(originalBytes, thumbnailBytes, contentType);
    }

    public ProcessedDocumentData ProcessBase64(UploadDocumentBase64Request request)
    {
        if (request is null)
            throw new ArgumentNullException(nameof(request));

        var contentType = NormalizeContentType(request.ContentType);

        var base64 = request.Base64Data;
        if (string.IsNullOrWhiteSpace(base64))
            throw new ArgumentException("Document bytes are required", nameof(request));

        var commaIndex = base64.IndexOf(',');
        if (commaIndex >= 0)
        {
            var dataUri = base64[..commaIndex];
            if (!dataUri.StartsWith("data:", StringComparison.OrdinalIgnoreCase) || !dataUri.EndsWith(";base64", StringComparison.OrdinalIgnoreCase))
                throw new ArgumentException("Base64Data must be base64 or a base64 data URI.", nameof(request));

            var dataUriType = NormalizeContentType(dataUri[5..].Split(';', 2)[0]);
            if (contentType != dataUriType)
                throw new ArgumentException("Data URI content type does not match the declared content type.", nameof(request));
            base64 = base64[(commaIndex + 1)..];
        }

        if (base64.Count(character => !char.IsWhiteSpace(character)) > ((MaxFileSizeBytes + 2) / 3) * 4)
            throw new ArgumentException("Document file exceeds max size of 10 MB", nameof(request));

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
            throw new ArgumentException("Document bytes are required", nameof(request));

        if (originalBytes.Length > MaxFileSizeBytes)
            throw new ArgumentException("Document file exceeds max size of 10 MB", nameof(request));

        ValidateAndDetectDocument(originalBytes, contentType);
        var thumbnailBytes = CreateThumbnailBytes(originalBytes, contentType);

        return new ProcessedDocumentData(originalBytes, thumbnailBytes, contentType);
    }

    private byte[] CreateThumbnailBytes(byte[] originalBytes, string contentType)
    {
        try
        {
            return contentType switch
            {
                PdfContentType => _pdfThumbnailRenderer.RenderFirstPagePng(originalBytes),
                TextContentType => _textThumbnailRenderer.RenderPreviewPng(GetUtf8Text(originalBytes)),
                DocxContentType => _docxThumbnailRenderer.RenderPreviewPng(originalBytes),
                _ => throw new ArgumentException($"Unsupported content type '{contentType}'")
            };
        }
        catch (Exception ex) when (ex is Docnet.Core.Exceptions.DocnetException or DocumentFormat.OpenXml.Packaging.OpenXmlPackageException or InvalidDataException or System.Xml.XmlException)
        {
            throw new ArgumentException($"Failed to generate thumbnail for content type '{contentType}'.", nameof(originalBytes), ex);
        }
    }

    private static string NormalizeContentType(string? contentType)
    {
        if (string.IsNullOrWhiteSpace(contentType))
            return "application/octet-stream";

        var normalized = contentType.Split(';', 2)[0].Trim().ToLowerInvariant();

        return normalized switch
        {
            "text/plain" or "application/pdf" or DocxContentType => normalized,
            "application/octet-stream" => normalized,
            _ => normalized
        };
    }

    private static void ValidateAndDetectDocument(byte[] bytes, string contentType)
    {
        ValidateSupportedContentType(contentType);

        var matches = contentType switch
        {
            PdfContentType => bytes.Length >= 5 && bytes.AsSpan(0, 5).SequenceEqual("%PDF-"u8),
            TextContentType => IsUtf8Text(bytes),
            DocxContentType => bytes.Length >= 4 && bytes[0] == 0x50 && bytes[1] == 0x4B && bytes[2] == 0x03 && bytes[3] == 0x04,
            _ => false
        };

        if (!matches)
            throw new ArgumentException($"Document bytes do not match declared content type '{contentType}'.", nameof(bytes));

        if (contentType == DocxContentType)
        {
            try
            {
                using var stream = new MemoryStream(bytes, writable: false);
                using var archive = new System.IO.Compression.ZipArchive(stream, System.IO.Compression.ZipArchiveMode.Read);
                const long maxUncompressedBytes = 50L * 1024 * 1024;
                if (archive.Entries.Count > 1000 || archive.Entries.Any(entry => entry.Length > maxUncompressedBytes) ||
                    archive.Entries.Sum(entry => entry.Length) > maxUncompressedBytes)
                    throw new ArgumentException("DOCX content exceeds the permitted uncompressed size.", nameof(bytes));
            }
            catch (InvalidDataException ex)
            {
                throw new ArgumentException("DOCX archive is invalid.", nameof(bytes), ex);
            }
        }
    }

    private static bool IsUtf8Text(byte[] bytes)
    {
        try
        {
            var text = new System.Text.UTF8Encoding(false, true).GetString(bytes);
            return !text.Contains('\0');
        }
        catch (System.Text.DecoderFallbackException)
        {
            return false;
        }
    }

    private static void ValidateSupportedContentType(string contentType)
    {
        if (contentType is not PdfContentType and not TextContentType and not DocxContentType)
            throw new ArgumentException($"Unsupported content type '{contentType}'. Allowed types: {PdfContentType}, {TextContentType}, {DocxContentType}.");
    }

    private static string GetUtf8Text(byte[] bytes)
    {
        if (bytes.Length == 0)
            return string.Empty;

        return System.Text.Encoding.UTF8.GetString(bytes);
    }
}
