using System.Text.Json;
using System.Text.Json.Serialization;
using Microsoft.AspNetCore.Http;
using QualityPilot.Api.Requests;
using QualityPilot.Api.Services;

namespace QualityPilot.Functions;

internal sealed record DraftAttachmentAddInput(Guid SubmissionId, string DraftRowVersion, string Kind,
    string Name, string Notes, string ContentType, string OriginalBase64);

internal sealed record DraftAttachmentContentInput(Guid SubmissionId, string DraftRowVersion,
    string Kind, string ContentType, string OriginalBase64);

internal static class DraftAttachmentInput
{
    private const int MaxBodyBytes = ((10 * 1024 * 1024 + 2) / 3) * 4 + 65536;
    private static readonly JsonSerializerOptions JsonOptions = new(JsonSerializerDefaults.Web)
    {
        UnmappedMemberHandling = JsonUnmappedMemberHandling.Disallow
    };

    internal static async Task<T> ReadAsync<T>(HttpRequest request, CancellationToken cancellationToken)
    {
        if (!request.HasJsonContentType())
            throw new ArgumentException("JSON content is required.");
        if (request.ContentLength > MaxBodyBytes)
            throw new BadHttpRequestException("Attachment request is too large.", StatusCodes.Status413PayloadTooLarge);

        using var buffer = new MemoryStream();
        var chunk = new byte[81920];
        int count;
        while ((count = await request.Body.ReadAsync(chunk.AsMemory(), cancellationToken)) > 0)
        {
            if (buffer.Length + count > MaxBodyBytes)
                throw new BadHttpRequestException("Attachment request is too large.", StatusCodes.Status413PayloadTooLarge);
            await buffer.WriteAsync(chunk.AsMemory(0, count), cancellationToken);
        }

        buffer.Position = 0;
        return await JsonSerializer.DeserializeAsync<T>(buffer, JsonOptions, cancellationToken)
            ?? throw new ArgumentException("An attachment is required.");
    }

    internal static ProcessedDocumentData Process(string kind, string contentType, string originalBase64,
        IPictureDataProcessor pictureProcessor, IDocumentDataProcessor documentProcessor)
    {
        if (kind == "Picture")
        {
            var picture = pictureProcessor.ProcessBase64(new UploadPictureBase64Request(
                string.Empty, string.Empty, contentType, originalBase64, null, 0, 0));
            return new ProcessedDocumentData(picture.OriginalBytes, picture.ThumbnailBytes, picture.ContentType);
        }
        if (kind == "Document")
        {
            return documentProcessor.ProcessBase64(new UploadDocumentBase64Request(
                string.Empty, string.Empty, contentType, originalBase64, null, 0, 0));
        }
        throw new ArgumentException("The attachment kind must be Document or Picture.", nameof(kind));
    }
}
