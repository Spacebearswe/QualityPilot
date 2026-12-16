using System.Text;
using System.Text.Json;
using Microsoft.AspNetCore.Http;
using QualityPilot.Api.Services;
using QualityPilot.Functions;
using SkiaSharp;

namespace QualityPilot.Functions.Tests;

public class DraftAttachmentInputTests
{
    private static readonly byte[] Thumbnail = [1, 2, 3];
    private static readonly PictureDataProcessor Pictures = new();
    private static readonly DocumentDataProcessor Documents = new(new PdfRenderer(), new TextRenderer(), new DocxRenderer());

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task ReadAsync_ClientSuppliedThumbnail_RejectsBothRequestContracts(bool addition)
    {
        var request = Request("{\"thumbnailBase64\":\"aW52YWxpZA==\"}");

        if (addition)
            await Assert.ThrowsAsync<JsonException>(() => DraftAttachmentInput.ReadAsync<DraftAttachmentAddInput>(request, default));
        else
            await Assert.ThrowsAsync<JsonException>(() => DraftAttachmentInput.ReadAsync<DraftAttachmentContentInput>(request, default));
    }

    [Fact]
    public async Task ReadAsync_ValidAddition_ParsesOriginalAndMetadata()
    {
        var request = Request("{\"submissionId\":\"00000000-0000-0000-0000-000000000001\",\"draftRowVersion\":\"AAAAAAAAAAA=\",\"kind\":\"Document\",\"name\":\"test\",\"notes\":\"note\",\"contentType\":\"text/plain\",\"originalBase64\":\"aGk=\"}");

        var input = await DraftAttachmentInput.ReadAsync<DraftAttachmentAddInput>(request, default);

        Assert.Equal("Document", input.Kind);
        Assert.Equal("aGk=", input.OriginalBase64);
        Assert.Equal("test", input.Name);
    }

    [Fact]
    public async Task ReadAsync_ValidReplacement_ParsesOriginalAndConcurrencyToken()
    {
        var request = Request("{\"submissionId\":\"00000000-0000-0000-0000-000000000001\",\"draftRowVersion\":\"AAAAAAAAAAA=\",\"kind\":\"Picture\",\"contentType\":\"image/png\",\"originalBase64\":\"aGk=\"}");

        var input = await DraftAttachmentInput.ReadAsync<DraftAttachmentContentInput>(request, default);

        Assert.Equal(Guid.Parse("00000000-0000-0000-0000-000000000001"), input.SubmissionId);
        Assert.Equal("AAAAAAAAAAA=", input.DraftRowVersion);
        Assert.Equal("Picture", input.Kind);
        Assert.Equal("aGk=", input.OriginalBase64);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task ReadAsync_OversizedBody_ReturnsPayloadTooLarge(bool contentLengthPresent)
    {
        var request = Request(new string(' ', 14 * 1024 * 1024));
        if (!contentLengthPresent)
            request.ContentLength = null;

        var error = await Assert.ThrowsAsync<BadHttpRequestException>(
            () => DraftAttachmentInput.ReadAsync<DraftAttachmentContentInput>(request, default));

        Assert.Equal(StatusCodes.Status413PayloadTooLarge, error.StatusCode);
    }

    [Fact]
    public async Task ReadAsync_NonJsonRequest_RejectsContentType()
    {
        var request = Request("{}");
        request.ContentType = "text/plain";

        await Assert.ThrowsAsync<ArgumentException>(() => DraftAttachmentInput.ReadAsync<DraftAttachmentAddInput>(request, default));
    }

    [Fact]
    public void Process_TextDocument_GeneratesThumbnailFromOriginal()
    {
        var original = Encoding.UTF8.GetBytes("example document");

        var result = DraftAttachmentInput.Process("Document", "text/plain", Convert.ToBase64String(original), Pictures, Documents);

        Assert.Equal(original, result.OriginalBytes);
        Assert.Equal(Thumbnail, result.ThumbnailBytes);
        Assert.Equal("text/plain", result.ContentType);
    }

    [Fact]
    public void Process_Picture_GeneratesValidThumbnail()
    {
        using var bitmap = new SKBitmap(2, 2);
        bitmap.Erase(SKColors.Red);
        using var image = SKImage.FromBitmap(bitmap);
        using var encoded = image.Encode(SKEncodedImageFormat.Png, 100);
        var original = encoded.ToArray();

        var result = DraftAttachmentInput.Process("Picture", "image/png", Convert.ToBase64String(original), Pictures, Documents);

        Assert.Equal(original, result.OriginalBytes);
        Assert.Equal("image/png", result.ContentType);
        using var thumbnail = SKBitmap.Decode(result.ThumbnailBytes);
        Assert.NotNull(thumbnail);
        Assert.Equal(2, thumbnail.Width);
        Assert.Equal(2, thumbnail.Height);
    }

    [Fact]
    public async Task ReadAndProcess_TenMiBOriginal_AcceptsLimit()
    {
        var original = Encoding.UTF8.GetBytes(new string('a', 10 * 1024 * 1024));
        var request = Request($"{{\"kind\":\"Document\",\"contentType\":\"text/plain\",\"originalBase64\":\"{Convert.ToBase64String(original)}\"}}");
        var processor = new DocumentDataProcessor(new PdfRenderer(), new SizeCheckingRenderer(), new DocxRenderer());

        var input = await DraftAttachmentInput.ReadAsync<DraftAttachmentContentInput>(request, default);
        var result = DraftAttachmentInput.Process(input.Kind, input.ContentType, input.OriginalBase64, Pictures, processor);

        Assert.Equal(original, result.OriginalBytes);
        Assert.Equal(Thumbnail, result.ThumbnailBytes);
    }

    [Theory]
    [InlineData("Document", "application/pdf", "aGk=")]
    [InlineData("Document", "text/plain", "not-base64!")]
    [InlineData("Picture", "image/png", "aGk=")]
    [InlineData("Other", "text/plain", "aGk=")]
    public void Process_InvalidOriginalOrKind_RejectsInput(string kind, string contentType, string original)
    {
        Assert.Throws<ArgumentException>(() => DraftAttachmentInput.Process(kind, contentType, original, Pictures, Documents));
    }

    [Fact]
    public void Process_OversizedOriginal_RejectsBeforeRendering()
    {
        var original = Convert.ToBase64String(new byte[10 * 1024 * 1024 + 1]);

        Assert.Throws<ArgumentException>(() => DraftAttachmentInput.Process("Document", "text/plain", original, Pictures, Documents));
    }

    private static HttpRequest Request(string json)
    {
        var request = new DefaultHttpContext().Request;
        var bytes = Encoding.UTF8.GetBytes(json);
        request.ContentType = "application/json";
        request.ContentLength = bytes.Length;
        request.Body = new MemoryStream(bytes);
        return request;
    }

    private sealed class TextRenderer : ITextThumbnailRenderer
    {
        public byte[] RenderPreviewPng(string textContent)
        {
            Assert.Equal("example document", textContent);
            return Thumbnail;
        }
    }

    private sealed class SizeCheckingRenderer : ITextThumbnailRenderer
    {
        public byte[] RenderPreviewPng(string textContent)
        {
            Assert.Equal(10 * 1024 * 1024, textContent.Length);
            return Thumbnail;
        }
    }

    private sealed class PdfRenderer : IPdfThumbnailRenderer
    {
        public byte[] RenderFirstPagePng(byte[] pdfBytes) => throw new InvalidOperationException("Unexpected PDF rendering.");
    }

    private sealed class DocxRenderer : IDocxThumbnailRenderer
    {
        public byte[] RenderPreviewPng(byte[] docxBytes) => throw new InvalidOperationException("Unexpected DOCX rendering.");
    }
}
