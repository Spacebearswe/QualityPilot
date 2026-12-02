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
        group.MapPost("/upload-base64", async (UploadDocumentBase64Request request, ApplicationDbContext db, IDocumentDataProcessor processor, CancellationToken cancellationToken) =>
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
            db.Documents.Add(entity);
            await db.SaveChangesAsync(cancellationToken);

            return Results.Created($"/documents/{entity.Id}", new DocumentDto(entity.Id, entity.Name, entity.Notes, entity.ReplaceDocumentId, entity.ReplacedByDocumentId, entity.CreatedAt, entity.ProductId, entity.PartId));
        });

        // CREATE document from multipart/form-data payload
        group.MapPost("/upload-multipart", async ([FromForm] UploadDocumentMultipartRequest request, ApplicationDbContext db, IDocumentDataProcessor processor, CancellationToken cancellationToken) =>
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
            db.Documents.Add(entity);
            await db.SaveChangesAsync(cancellationToken);

            return Results.Created($"/documents/{entity.Id}", new DocumentDto(entity.Id, entity.Name, entity.Notes, entity.ReplaceDocumentId, entity.ReplacedByDocumentId, entity.CreatedAt, entity.ProductId, entity.PartId));
        }).DisableAntiforgery();
 

        // UPDATE document metadata and associations
        group.MapPut("/{id:int}", async (int id, UpdateDocumentRequest request, ApplicationDbContext db, CancellationToken cancellationToken) =>
        {
            var entity = await db.Documents.FindAsync([id], cancellationToken);
            if (entity is null) return Results.NotFound();

            var error = AttachmentValidation.ValidateMetadata(request.Name, request.Notes) ??
                await AttachmentValidation.ValidateOwnersAsync(db, request.ProductId, request.PartId, cancellationToken);
            if (error is not null) return Results.BadRequest(new { message = error });

            entity.UpdateName(request.Name);
            entity.UpdateNotes(request.Notes);
            entity.AssignToPart(request.PartId);
            entity.AssignToProduct(request.ProductId);

            await db.SaveChangesAsync(cancellationToken);
            return Results.NoContent();
        });

        // DELETE document
        group.MapDelete("/{id:int}", async (int id, ApplicationDbContext  db) =>
        {
            var entity = await db.Documents.FindAsync(id);
            if (entity is null) return Results.NotFound();

            db.Documents.Remove(entity);
            await db.SaveChangesAsync();
            return Results.NoContent();
        });
    }
}

public record CreateDocumentRequest(string Name, string Notes, int? PartId, int ReplaceDocumentId, int ReplacedByDocumentId, DateTime CreatedAt);
public record UpdateDocumentRequest(string Name, string Notes, int? PartId, int ReplaceDocumentId, int ReplacedByDocumentId, DateTime CreatedAt, int? ProductId = null);
