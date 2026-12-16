using Microsoft.EntityFrameworkCore;
using Microsoft.AspNetCore.Mvc;
using QualityPilot.Api.Endpoints;
using QualityPilot.Api.Requests;
using QualityPilot.Api.Services;
using QualityPilot.Application.DTOs;
using QualityPilot.Domain.Entities;
using QualityPilot.Infrastructure.Persistence;

public static class DocumentEndpoints
{
    public static void MapDocumentEndpoints(this IEndpointRouteBuilder routes)
    {
        var group = routes.MapGroup("/documents");

        // GET all documents
        group.MapGet("/", async (ApplicationDbContext  db) =>
            await db.Documents.AsNoTracking()
                .Select(d => new DocumentDto(
                    d.Id,
                    d.Name,
                    d.Notes,
                    d.ReplaceDocumentId,
                    d.ReplacedByDocumentId,
                    d.CreatedAt,
                    d.ProductId,
                    d.PartId))
                .ToListAsync());

        // GET document by ID
        group.MapGet("/{id:int}", async (int id, ApplicationDbContext  db) =>
            await db.Documents.AsNoTracking()
                .Where(d => d.Id == id)
                .Select(d => new DocumentDto(
                    d.Id,
                    d.Name,
                    d.Notes,
                    d.ReplaceDocumentId,
                    d.ReplacedByDocumentId,
                    d.CreatedAt,
                    d.ProductId,
                    d.PartId))
                .FirstOrDefaultAsync()
                is DocumentDto dto
                    ? Results.Ok(dto)
                    : Results.NotFound());

        // GET document original binary
        group.MapGet("/{id:int}/content", async (int id, ApplicationDbContext  db) =>
        {
            var blob = await db.DocumentBlobs
                .AsNoTracking()
                .FirstOrDefaultAsync(b => b.DocumentId == id);

            if (blob is null)
                return Results.NotFound();

            return Results.File(blob.OriginalBytes, blob.ContentType, $"{id}");
        });

        // GET document thumbnail binary
        group.MapGet("/{id:int}/thumbnail", async (int id, ApplicationDbContext  db) =>
        {
            var blob = await db.DocumentBlobs
                .AsNoTracking()
                .FirstOrDefaultAsync(b => b.DocumentId == id);

            if (blob is null)
                return Results.NotFound();

            return Results.File(blob.ThumbnailBytes, "image/png", $"{id}-thumbnail.png");
        });

        // CREATE document from Base64 payload
        group.MapPost("/upload-base64", async (UploadDocumentBase64Request request, ApplicationDbContext db, IDocumentDataProcessor processor, LegacyAttachmentProtectionService attachments, CancellationToken cancellationToken) =>
        {
            var error = AttachmentValidation.ValidateMetadata(request.Name, request.Notes) ??
                await AttachmentValidation.ValidateOwnersAsync(db, request.ProductId, request.PartId, cancellationToken);
            if (error is not null) return Results.BadRequest(new { message = error });

            ProcessedDocumentData processed;

            try
            {
                processed = processor.ProcessBase64(request);
            }
            catch (ArgumentException ex)
            {
                return Results.BadRequest(new { message = ex.Message });
            }

            var entity = new Document(request.Name, DateTime.UtcNow, request.Notes, request.PartId, request.ReplaceDocumentId, request.ReplacedByDocumentId, request.ProductId);
            entity.SetBlob(new DocumentBlob(processed.OriginalBytes, processed.ThumbnailBytes, processed.ContentType));
            var result = await attachments.CreateDocumentAsync(entity, cancellationToken);
            return DocumentCreationResult(result, entity);
        });

        // CREATE document from multipart/form-data payload
        group.MapPost("/upload-multipart", async ([FromForm] UploadDocumentMultipartRequest request, ApplicationDbContext db, IDocumentDataProcessor processor, LegacyAttachmentProtectionService attachments, CancellationToken cancellationToken) =>
        {
            var error = AttachmentValidation.ValidateMetadata(request.Name, request.Notes) ??
                await AttachmentValidation.ValidateOwnersAsync(db, request.ProductId, request.PartId, cancellationToken);
            if (error is not null) return Results.BadRequest(new { message = error });

            ProcessedDocumentData processed;

            try
            {
                processed = await processor.ProcessMultipartAsync(request, cancellationToken);
            }
            catch (ArgumentException ex)
            {
                return Results.BadRequest(new { message = ex.Message });
            }

            var entity = new Document(request.Name, DateTime.UtcNow, request.Notes, request.PartId, request.ReplaceDocumentId, request.ReplacedByDocumentId, request.ProductId);
            entity.SetBlob(new DocumentBlob(processed.OriginalBytes, processed.ThumbnailBytes, processed.ContentType));
            var result = await attachments.CreateDocumentAsync(entity, cancellationToken);
            return DocumentCreationResult(result, entity);
        }).DisableAntiforgery();


        // UPDATE document metadata and associations
        group.MapPut("/{id:int}", async (int id, UpdateDocumentRequest request, ApplicationDbContext db, LegacyAttachmentProtectionService attachments, CancellationToken cancellationToken) =>
        {
            var entity = await db.Documents.FindAsync([id], cancellationToken);
            if (entity is null) return Results.NotFound();

            var error = AttachmentValidation.ValidateMetadata(request.Name, request.Notes) ??
                await AttachmentValidation.ValidateOwnersAsync(db, request.ProductId, request.PartId, cancellationToken);
            if (error is not null) return Results.BadRequest(new { message = error });

            var result = await attachments.UpdateDocumentAsync(id, request.Name, request.Notes,
                entity.PartId, request.PartId, request.ProductId, cancellationToken);
            return result switch
            {
                LegacyAttachmentResult.Completed => Results.NoContent(),
                LegacyAttachmentResult.NotFound => Results.NotFound(),
                LegacyAttachmentResult.PendingUpload => Results.Conflict(new { message = "A part has an unresolved upload reservation." }),
                LegacyAttachmentResult.Submitted => Results.Conflict(new { message = "Attachments for submitted parts cannot be changed through the legacy API." }),
                LegacyAttachmentResult.OwnerChanged => Results.Conflict(new { message = "The attachment owner changed. Reload and retry." }),
                _ => throw new InvalidOperationException("Unknown attachment mutation result.")
            };
        });

        // DELETE document
        group.MapDelete("/{id:int}", async (int id, ApplicationDbContext db, LegacyAttachmentProtectionService attachments, CancellationToken cancellationToken) =>
        {
            var entity = await db.Documents.AsNoTracking().FirstOrDefaultAsync(document => document.Id == id, cancellationToken);
            if (entity is null) return Results.NotFound();

            return await attachments.DeleteDocumentAsync(id, entity.PartId, cancellationToken) switch
            {
                LegacyAttachmentResult.Completed => Results.NoContent(),
                LegacyAttachmentResult.NotFound => Results.NotFound(),
                LegacyAttachmentResult.PendingUpload => Results.Conflict(new { message = "A part has an unresolved upload reservation." }),
                LegacyAttachmentResult.Submitted => Results.Conflict(new { message = "Attachments for submitted parts cannot be changed through the legacy API." }),
                LegacyAttachmentResult.OwnerChanged => Results.Conflict(new { message = "The attachment owner changed. Reload and retry." }),
                _ => throw new InvalidOperationException("Unknown attachment mutation result.")
            };
        });
    }

    private static IResult DocumentCreationResult(LegacyAttachmentResult result, Document entity) => result switch
    {
        LegacyAttachmentResult.Completed => Results.Created($"/documents/{entity.Id}", new DocumentDto(entity.Id, entity.Name, entity.Notes, entity.ReplaceDocumentId, entity.ReplacedByDocumentId, entity.CreatedAt, entity.ProductId, entity.PartId)),
        LegacyAttachmentResult.NotFound => Results.NotFound(new { message = "The attachment part was not found." }),
        LegacyAttachmentResult.PendingUpload => Results.Conflict(new { message = "A part has an unresolved upload reservation." }),
        LegacyAttachmentResult.Submitted => Results.Conflict(new { message = "Attachments cannot be added to submitted parts through the legacy API." }),
        _ => throw new InvalidOperationException("Unexpected attachment creation result.")
    };
}

public record CreateDocumentRequest(string Name, string Notes, int? PartId, int ReplaceDocumentId, int ReplacedByDocumentId, DateTime CreatedAt);
public record UpdateDocumentRequest(string Name, string Notes, int? PartId, int ReplaceDocumentId, int ReplacedByDocumentId, DateTime CreatedAt, int? ProductId = null);
