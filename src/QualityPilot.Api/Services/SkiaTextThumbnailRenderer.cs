using SkiaSharp;

namespace QualityPilot.Api.Services;

public sealed class SkiaTextThumbnailRenderer : ITextThumbnailRenderer
{
    private const int Width = 512;
    private const int Height = 512;
    private const int Margin = 24;

    public byte[] RenderPreviewPng(string textContent)
    {
        var previewText = string.IsNullOrWhiteSpace(textContent)
            ? "(empty text document)"
            : textContent.AsSpan(0, Math.Min(textContent.Length, 8192)).Trim().ToString();

        using var bitmap = new SKBitmap(Width, Height);
        using var canvas = new SKCanvas(bitmap);

        canvas.Clear(SKColors.White);

        using var titleTypeface = SKTypeface.FromFamilyName("Arial", SKFontStyle.Bold);
        using var titleFont = new SKFont(titleTypeface, 24);
        using var titlePaint = new SKPaint
        {
            Color = SKColors.Black,
            IsAntialias = true
        };

        using var bodyTypeface = SKTypeface.FromFamilyName("Arial", SKFontStyle.Normal);
        using var bodyFont = new SKFont(bodyTypeface, 18);
        using var bodyPaint = new SKPaint
        {
            Color = SKColors.DarkSlateGray,
            IsAntialias = true
        };

        canvas.DrawText("Text Document Preview", Margin, Margin + titleFont.Size, SKTextAlign.Left, titleFont, titlePaint);

        var lines = WrapText(previewText, bodyFont, bodyPaint, Width - (Margin * 2));
        var y = Margin + titleFont.Size + 24;
        var maxY = Height - Margin;

        foreach (var line in lines)
        {
            y += bodyFont.Size + 6;
            if (y > maxY)
                break;

            canvas.DrawText(line, Margin, y, SKTextAlign.Left, bodyFont, bodyPaint);
        }

        using var image = SKImage.FromBitmap(bitmap);
        using var data = image.Encode(SKEncodedImageFormat.Png, 90);
        return data.ToArray();
    }

    private static IReadOnlyList<string> WrapText(string text, SKFont font, SKPaint paint, int maxWidth)
    {
        var words = text.Replace("\r", string.Empty).Replace("\n", " ").Split(' ', StringSplitOptions.RemoveEmptyEntries);
        var lines = new List<string>();
        var current = string.Empty;

        foreach (var word in words)
        {
            var candidate = string.IsNullOrEmpty(current) ? word : $"{current} {word}";
            if (font.MeasureText(candidate, paint) <= maxWidth)
            {
                current = candidate;
                continue;
            }

            if (!string.IsNullOrEmpty(current))
                lines.Add(current);

            current = word;
        }

        if (!string.IsNullOrEmpty(current))
            lines.Add(current);

        return lines;
    }
}
