using Docnet.Core;
using Docnet.Core.Models;
using SkiaSharp;
using System.Runtime.InteropServices;

namespace QualityPilot.Api.Services;

public sealed class PdfiumPdfThumbnailRenderer : IPdfThumbnailRenderer
{
    private const int MaxRenderWidth = 1024;

    public byte[] RenderFirstPagePng(byte[] pdfBytes)
    {
        if (pdfBytes is null || pdfBytes.Length == 0)
            throw new ArgumentException("PDF bytes are required", nameof(pdfBytes));

        using var docReader = DocLib.Instance.GetDocReader(pdfBytes, new PageDimensions(MaxRenderWidth, MaxRenderWidth));
        if (docReader.GetPageCount() == 0)
            throw new ArgumentException("PDF has no pages", nameof(pdfBytes));

        using var pageReader = docReader.GetPageReader(0);

        var width = pageReader.GetPageWidth();
        var height = pageReader.GetPageHeight();
        var rawBytes = pageReader.GetImage();

        var info = new SKImageInfo(width, height, SKColorType.Bgra8888, SKAlphaType.Premul);
        using var bitmap = new SKBitmap(info);
        Marshal.Copy(rawBytes, 0, bitmap.GetPixels(), rawBytes.Length);

        using var image = SKImage.FromBitmap(bitmap);
        using var data = image.Encode(SKEncodedImageFormat.Png, 90);

        return data.ToArray();
    }
}
