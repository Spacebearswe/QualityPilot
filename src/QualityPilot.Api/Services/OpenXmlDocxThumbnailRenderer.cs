using DocumentFormat.OpenXml.Packaging;

namespace QualityPilot.Api.Services;

public sealed class OpenXmlDocxThumbnailRenderer : IDocxThumbnailRenderer
{
    private readonly ITextThumbnailRenderer _textThumbnailRenderer;

    public OpenXmlDocxThumbnailRenderer(ITextThumbnailRenderer textThumbnailRenderer)
    {
        _textThumbnailRenderer = textThumbnailRenderer;
    }

    public byte[] RenderPreviewPng(byte[] docxBytes)
    {
        if (docxBytes is null || docxBytes.Length == 0)
            throw new ArgumentException("DOCX bytes are required", nameof(docxBytes));

        using var stream = new MemoryStream(docxBytes);
        using var document = WordprocessingDocument.Open(stream, false);

        var textContent = document.MainDocumentPart?.Document?.Body?.InnerText;
        if (string.IsNullOrWhiteSpace(textContent))
            textContent = "(DOCX document with no extractable text)";

        return _textThumbnailRenderer.RenderPreviewPng($"DOCX Preview\n\n{textContent}");
    }
}
