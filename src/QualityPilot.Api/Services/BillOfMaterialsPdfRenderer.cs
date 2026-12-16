using System.Globalization;
using SkiaSharp;

namespace QualityPilot.Api.Services;

/// <summary>Renders bill-of-materials reports as paginated PDF documents.</summary>
public sealed class BillOfMaterialsPdfRenderer
{
    /// <summary>Renders the supplied report using the existing SkiaSharp PDF backend.</summary>
    /// <param name="report">The captured report data.</param>
    /// <returns>The generated PDF bytes.</returns>
    public byte[] Render(BillOfMaterialsReport report)
    {
        ArgumentNullException.ThrowIfNull(report);
        const float width = 595, height = 842, margin = 42, lineHeight = 16;
        using var stream = new MemoryStream();
        using var document = SKDocument.CreatePdf(stream) ?? throw new InvalidOperationException("Could not create the PDF document.");
        using var typeface = SKTypeface.FromFamilyName("Arial") ?? SKTypeface.Default;
        using var font = new SKFont(typeface, 10);
        using var titleFont = new SKFont(typeface, 16);
        using var paint = new SKPaint { Color = SKColors.Black, IsAntialias = true };
        SKCanvas? canvas = null;
        float y = 0;
        var page = 0;

        void StartPage()
        {
            if (canvas is not null) document.EndPage();
            canvas = document.BeginPage(width, height);
            page++;
            y = margin;
            canvas.DrawText("Bill of materials", margin, y, SKTextAlign.Left, titleFont, paint);
            canvas.DrawText($"Page {page}", width - margin, y, SKTextAlign.Right, font, paint);
            y += 24;
        }

        void WriteLine(string line)
        {
            if (y > height - margin) StartPage();
            canvas!.DrawText(line, margin, y, SKTextAlign.Left, font, paint);
            y += lineHeight;
        }

        void WriteWrapped(string text)
        {
            var remaining = text.Replace('\r', ' ').Replace('\n', ' ');
            var line = string.Empty;
            var elements = StringInfo.GetTextElementEnumerator(remaining);
            while (elements.MoveNext())
            {
                var element = elements.GetTextElement();
                if (line.Length > 0 && font.MeasureText(line + element, paint) > width - margin * 2)
                {
                    WriteLine(line);
                    line = string.Empty;
                }
                line += element;
            }
            WriteLine(line);
        }

        StartPage();
        WriteWrapped($"Product: {report.ProductName} (ID {report.ProductId})");
        WriteLine($"Captured (UTC): {report.CapturedAt.UtcDateTime:yyyy-MM-dd HH:mm:ss} UTC");
        WriteWrapped("Approval statuses are a point-in-time view. The report does not verify submitted content.");
        WriteLine(string.Empty);
        if (report.Parts.Count == 0) WriteLine("No parts linked to this product.");
        foreach (var part in report.Parts)
        {
            WriteWrapped($"Part: {part.Name} (ID {part.Id})");
            WriteWrapped($"Manufacturer: {part.Manufacturer}");
            WriteWrapped($"Designation: {part.Designation}");
            WriteWrapped($"Applied: {part.Applied} | Technical: {part.Technical} | Environment: {part.Environment}");
            WriteLine(string.Empty);
        }
        document.EndPage();
        document.Close();
        return stream.ToArray();
    }
}
