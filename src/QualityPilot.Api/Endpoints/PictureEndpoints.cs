using Microsoft.EntityFrameworkCore;
using Microsoft.AspNetCore.Mvc;
using QualityPilot.Api.Endpoints;
using QualityPilot.Api.Requests;
using QualityPilot.Api.Services;
using QualityPilot.Application.DTOs;
using QualityPilot.Domain.Entities;
using QualityPilot.Infrastructure.Persistence;

public static class PictureEndpoints
{
    public static void MapPictureEndpoints(this IEndpointRouteBuilder routes)
    {
        var group = routes.MapGroup("/pictures");

        // GET all pictures
        group.MapGet("/", async (ApplicationDbContext  db) =>
            await db.Pictures.AsNoTracking()
                .Select(p => new PictureDto(
                    p.Id,
                    p.Name,
                    p.Notes,
                    p.ReplacePictureId,
                    p.ReplacedByPictureId,
                    p.CreatedAt,
                    p.ProductId,
                    p.PartId))
                .ToListAsync());

        // GET picture by ID
        group.MapGet("/{id:int}", async (int id, ApplicationDbContext  db) =>
            await db.Pictures.AsNoTracking()
                .Where(p => p.Id == id)
                .Select(p => new PictureDto(
                    p.Id,
                    p.Name,
                    p.Notes,
                    p.ReplacePictureId,
                    p.ReplacedByPictureId,
                    p.CreatedAt,
                    p.ProductId,
                    p.PartId))
                .FirstOrDefaultAsync()
                is PictureDto dto
                    ? Results.Ok(dto)
                    : Results.NotFound());

        // GET picture original binary
        group.MapGet("/{id:int}/content", async (int id, ApplicationDbContext  db) =>
        {
            var blob = await db.PictureBlobs
                .AsNoTracking()
                .FirstOrDefaultAsync(b => b.PictureId == id);

            if (blob is null)
                return Results.NotFound();

            return Results.File(blob.OriginalBytes, blob.ContentType, $"{id}");
        });

        // GET picture thumbnail binary
        group.MapGet("/{id:int}/thumbnail", async (int id, ApplicationDbContext  db) =>
        {
            var blob = await db.PictureBlobs
                .AsNoTracking()
                .FirstOrDefaultAsync(b => b.PictureId == id);

            if (blob is null)
                return Results.NotFound();

            return Results.File(blob.ThumbnailBytes, blob.ContentType, $"{id}-thumbnail");
        });

        // CREATE picture from Base64 payload
        group.MapPost("/upload-base64", async (UploadPictureBase64Request request, ApplicationDbContext db, IPictureDataProcessor processor, CancellationToken cancellationToken) =>
        {
            var error = AttachmentValidation.ValidateMetadata(request.Name, request.Notes) ??
                await AttachmentValidation.ValidateOwnersAsync(db, request.ProductId, request.PartId, cancellationToken);
            if (error is not null) return Results.BadRequest(new { message = error });

            ProcessedPictureData processed;

            try
            {
                processed = processor.ProcessBase64(request);
            }
            catch (ArgumentException ex)
            {
                return Results.BadRequest(new { message = ex.Message });
            }

            var entity = new Picture(request.Name, DateTime.UtcNow, request.Notes, request.PartId, request.ReplacePictureId, request.ReplacedByPictureId, request.ProductId);
            entity.SetBlob(new PictureBlob(processed.OriginalBytes, processed.ThumbnailBytes, processed.ContentType));
            db.Pictures.Add(entity);
            await db.SaveChangesAsync(cancellationToken);

            return Results.Created($"/pictures/{entity.Id}", new PictureDto(entity.Id, entity.Name, entity.Notes, entity.ReplacePictureId, entity.ReplacedByPictureId, entity.CreatedAt, entity.ProductId, entity.PartId));
        });

        // CREATE picture from multipart/form-data payload
        group.MapPost("/upload-multipart", async ([FromForm] UploadPictureMultipartRequest request, ApplicationDbContext db, IPictureDataProcessor processor, CancellationToken cancellationToken) =>
        {
            var error = AttachmentValidation.ValidateMetadata(request.Name, request.Notes) ??
                await AttachmentValidation.ValidateOwnersAsync(db, request.ProductId, request.PartId, cancellationToken);
            if (error is not null) return Results.BadRequest(new { message = error });

            ProcessedPictureData processed;

            try
            {
                processed = await processor.ProcessMultipartAsync(request, cancellationToken);
            }
            catch (ArgumentException ex)
            {
                return Results.BadRequest(new { message = ex.Message });
            }

            var entity = new Picture(request.Name, DateTime.UtcNow, request.Notes, request.PartId, request.ReplacePictureId, request.ReplacedByPictureId, request.ProductId);
            entity.SetBlob(new PictureBlob(processed.OriginalBytes, processed.ThumbnailBytes, processed.ContentType));
            db.Pictures.Add(entity);
            await db.SaveChangesAsync(cancellationToken);

            return Results.Created($"/pictures/{entity.Id}", new PictureDto(entity.Id, entity.Name, entity.Notes, entity.ReplacePictureId, entity.ReplacedByPictureId, entity.CreatedAt, entity.ProductId, entity.PartId));
        }).DisableAntiforgery();
 

        // UPDATE picture metadata and associations
        group.MapPut("/{id:int}", async (int id, UpdatePictureRequest request, ApplicationDbContext db, CancellationToken cancellationToken) =>
        {
            var entity = await db.Pictures.FindAsync([id], cancellationToken);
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

        // DELETE picture
        group.MapDelete("/{id:int}", async (int id, ApplicationDbContext  db) =>
        {
            var entity = await db.Pictures.FindAsync(id);
            if (entity is null) return Results.NotFound();

            db.Pictures.Remove(entity);
            await db.SaveChangesAsync();
            return Results.NoContent();
        });
    }
}

public record CreatePictureRequest(string Name, string Notes, int? PartId, int ReplacePictureId, int ReplacedByPictureId, DateTime CreatedAt);
public record UpdatePictureRequest(string Name, string Notes, int? PartId, int ReplacePictureId, int ReplacedByPictureId, DateTime CreatedAt, int? ProductId = null);
