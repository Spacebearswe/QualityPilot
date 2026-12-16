using System.Text.Json;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Azure.Functions.Worker;
using Microsoft.EntityFrameworkCore;
using QualityPilot.Api.Endpoints;
using QualityPilot.Application.DTOs;
using QualityPilot.Infrastructure.Persistence;

namespace QualityPilot.Functions;

/// <summary>Reads, updates, and deletes standalone pictures and documents.</summary>
public sealed class StandaloneAttachmentFunctions(ApplicationDbContext db, LegacyAttachmentProtectionService attachments)
{
    /// <summary>Lists all pictures.</summary>
    [Function("Pictures")]
    public async Task<IActionResult> PicturesAsync(
        [HttpTrigger(AuthorizationLevel.Anonymous, "get", Route = "pictures")] HttpRequest request,
        CancellationToken cancellationToken)
    {
        var result = await db.Pictures.AsNoTracking().Select(p => new PictureDto(p.Id, p.Name, p.Notes, p.ReplacePictureId, p.ReplacedByPictureId, p.CreatedAt, p.ProductId, p.PartId)).ToListAsync(cancellationToken);
        return new OkObjectResult(result);
    }

    /// <summary>Lists all documents.</summary>
    [Function("Documents")]
    public async Task<IActionResult> DocumentsAsync(
        [HttpTrigger(AuthorizationLevel.Anonymous, "get", Route = "documents")] HttpRequest request,
        CancellationToken cancellationToken)
    {
        var result = await db.Documents.AsNoTracking().Select(d => new DocumentDto(d.Id, d.Name, d.Notes, d.ReplaceDocumentId, d.ReplacedByDocumentId, d.CreatedAt, d.ProductId, d.PartId)).ToListAsync(cancellationToken);
        return new OkObjectResult(result);
    }

    /// <summary>Gets, updates, or deletes a picture.</summary>
    [Function("Picture")]
    public async Task<IActionResult> PictureAsync(
        [HttpTrigger(AuthorizationLevel.Anonymous, "get", "put", "delete", Route = "pictures/{id:int}")] HttpRequest request,
        int id, CancellationToken cancellationToken)
    {
        if (HttpMethods.IsGet(request.Method))
        {
            var result = await db.Pictures.AsNoTracking().Where(p => p.Id == id).Select(p => new PictureDto(p.Id, p.Name, p.Notes, p.ReplacePictureId, p.ReplacedByPictureId, p.CreatedAt, p.ProductId, p.PartId)).FirstOrDefaultAsync(cancellationToken);
            return result is null ? new NotFoundResult() : new OkObjectResult(result);
        }
        var entity = await db.Pictures.AsNoTracking().FirstOrDefaultAsync(picture => picture.Id == id, cancellationToken);
        if (entity is null) return new NotFoundResult();
        if (HttpMethods.IsDelete(request.Method))
        {
            return await ToPictureResult(await attachments.DeletePictureAsync(id, entity.PartId, cancellationToken));
        }
        var (details, error) = await ReadDetailsAsync(request, cancellationToken);
        if (error is not null) return error;
        var validation = await ValidateAsync(details!, cancellationToken);
        if (validation is not null) return validation;
        return await ToPictureResult(await attachments.UpdatePictureAsync(id, details!.Name, details.Notes,
            entity.PartId, details.PartId, details.ProductId, cancellationToken));
    }

    /// <summary>Gets, updates, or deletes a document.</summary>
    [Function("Document")]
    public async Task<IActionResult> DocumentAsync(
        [HttpTrigger(AuthorizationLevel.Anonymous, "get", "put", "delete", Route = "documents/{id:int}")] HttpRequest request,
        int id, CancellationToken cancellationToken)
    {
        if (HttpMethods.IsGet(request.Method))
        {
            var result = await db.Documents.AsNoTracking().Where(d => d.Id == id).Select(d => new DocumentDto(d.Id, d.Name, d.Notes, d.ReplaceDocumentId, d.ReplacedByDocumentId, d.CreatedAt, d.ProductId, d.PartId)).FirstOrDefaultAsync(cancellationToken);
            return result is null ? new NotFoundResult() : new OkObjectResult(result);
        }
        var entity = await db.Documents.AsNoTracking().FirstOrDefaultAsync(document => document.Id == id, cancellationToken);
        if (entity is null) return new NotFoundResult();
        if (HttpMethods.IsDelete(request.Method))
        {
            return await ToDocumentResult(await attachments.DeleteDocumentAsync(id, entity.PartId, cancellationToken));
        }
        var (details, error) = await ReadDetailsAsync(request, cancellationToken);
        if (error is not null) return error;
        var validation = await ValidateAsync(details!, cancellationToken);
        if (validation is not null) return validation;
        return await ToDocumentResult(await attachments.UpdateDocumentAsync(id, details!.Name, details.Notes,
            entity.PartId, details.PartId, details.ProductId, cancellationToken));
    }

    /// <summary>Gets the original picture or thumbnail.</summary>
    [Function("PictureFile")]
    public async Task<IActionResult> PictureFileAsync(
        [HttpTrigger(AuthorizationLevel.Anonymous, "get", Route = "pictures/{id:int}/{variant}")] HttpRequest request,
        int id, string variant, CancellationToken cancellationToken)
    {
        if (variant is not ("content" or "thumbnail")) return new NotFoundResult();
        var blob = await db.PictureBlobs.AsNoTracking().FirstOrDefaultAsync(b => b.PictureId == id, cancellationToken);
        if (blob is null) return new NotFoundResult();
        return variant == "content"
            ? new FileContentResult(blob.OriginalBytes, blob.ContentType) { FileDownloadName = $"{id}" }
            : new FileContentResult(blob.ThumbnailBytes, blob.ContentType) { FileDownloadName = $"{id}-thumbnail" };
    }

    /// <summary>Gets the original document or thumbnail.</summary>
    [Function("DocumentFile")]
    public async Task<IActionResult> DocumentFileAsync(
        [HttpTrigger(AuthorizationLevel.Anonymous, "get", Route = "documents/{id:int}/{variant}")] HttpRequest request,
        int id, string variant, CancellationToken cancellationToken)
    {
        if (variant is not ("content" or "thumbnail")) return new NotFoundResult();
        var blob = await db.DocumentBlobs.AsNoTracking().FirstOrDefaultAsync(b => b.DocumentId == id, cancellationToken);
        if (blob is null) return new NotFoundResult();
        return variant == "content"
            ? new FileContentResult(blob.OriginalBytes, blob.ContentType) { FileDownloadName = $"{id}" }
            : new FileContentResult(blob.ThumbnailBytes, "image/png") { FileDownloadName = $"{id}-thumbnail.png" };
    }

    private static async Task<(AttachmentDetails? Details, IActionResult? Error)> ReadDetailsAsync(HttpRequest request, CancellationToken cancellationToken)
    {
        if (!request.HasJsonContentType()) return (null, new BadRequestObjectResult(new { message = "JSON content is required." }));
        try
        {
            var details = await request.ReadFromJsonAsync<AttachmentDetails>(cancellationToken);
            return details is null ? (null, new BadRequestObjectResult(new { message = "Attachment metadata is required." })) : (details, null);
        }
        catch (JsonException)
        {
            return (null, new BadRequestObjectResult(new { message = "Invalid attachment JSON." }));
        }
        catch (BadHttpRequestException ex)
        {
            return (null, new BadRequestObjectResult(new { message = ex.Message }));
        }
    }

    private async Task<IActionResult?> ValidateAsync(AttachmentDetails details, CancellationToken cancellationToken)
    {
        var error = AttachmentValidation.ValidateMetadata(details.Name, details.Notes) ??
            await AttachmentValidation.ValidateOwnersAsync(db, details.ProductId, details.PartId, cancellationToken);
        return error is null ? null : new BadRequestObjectResult(new { message = error });
    }

    private static Task<IActionResult> ToPictureResult(LegacyAttachmentResult result) => Task.FromResult<IActionResult>(result switch
    {
        LegacyAttachmentResult.Completed => new NoContentResult(),
        LegacyAttachmentResult.NotFound => new NotFoundResult(),
        LegacyAttachmentResult.PendingUpload => new ConflictObjectResult(new { message = "A part has an unresolved upload reservation." }),
        LegacyAttachmentResult.Submitted => new ConflictObjectResult(new { message = "Attachments for submitted parts cannot be changed through the legacy API." }),
        LegacyAttachmentResult.OwnerChanged => new ConflictObjectResult(new { message = "The attachment owner changed. Reload and retry." }),
        _ => throw new InvalidOperationException("Unknown attachment mutation result.")
    });

    private static Task<IActionResult> ToDocumentResult(LegacyAttachmentResult result) => Task.FromResult<IActionResult>(result switch
    {
        LegacyAttachmentResult.Completed => new NoContentResult(),
        LegacyAttachmentResult.NotFound => new NotFoundResult(),
        LegacyAttachmentResult.PendingUpload => new ConflictObjectResult(new { message = "A part has an unresolved upload reservation." }),
        LegacyAttachmentResult.Submitted => new ConflictObjectResult(new { message = "Attachments for submitted parts cannot be changed through the legacy API." }),
        LegacyAttachmentResult.OwnerChanged => new ConflictObjectResult(new { message = "The attachment owner changed. Reload and retry." }),
        _ => throw new InvalidOperationException("Unknown attachment mutation result.")
    });

    private sealed record AttachmentDetails(string Name, string Notes, int? PartId, int? ProductId);
}
