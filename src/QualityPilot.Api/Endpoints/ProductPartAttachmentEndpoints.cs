using Microsoft.EntityFrameworkCore;
using QualityPilot.Application.DTOs;
using QualityPilot.Infrastructure.Persistence;

namespace QualityPilot.Api.Endpoints;

/// <summary>Maps product part document and picture listing endpoints.</summary>
public static class ProductPartAttachmentEndpoints
{
    /// <summary>Registers the attachment listing routes for a product part.</summary>
    public static void MapProductPartAttachmentEndpoints(this IEndpointRouteBuilder routes)
    {
        var group = routes.MapGroup("/api/product-parts/{partId:int}");

        group.MapGet("/documents", async (int partId, ApplicationDbContext db, CancellationToken cancellationToken) =>
        {
            if (!await db.ProductParts.AnyAsync(part => part.Id == partId, cancellationToken))
                return Results.NotFound();

            var documents = await db.Documents.AsNoTracking()
                .Where(document => document.PartId == partId)
                .Select(document => new DocumentDto(document.Id, document.Name, document.Notes,
                    document.ReplaceDocumentId, document.ReplacedByDocumentId, document.CreatedAt,
                    document.ProductId, document.PartId))
                .ToListAsync(cancellationToken);
            return Results.Ok(documents);
        });

        group.MapGet("/pictures", async (int partId, ApplicationDbContext db, CancellationToken cancellationToken) =>
        {
            if (!await db.ProductParts.AnyAsync(part => part.Id == partId, cancellationToken))
                return Results.NotFound();

            var pictures = await db.Pictures.AsNoTracking()
                .Where(picture => picture.PartId == partId)
                .Select(picture => new PictureDto(picture.Id, picture.Name, picture.Notes,
                    picture.ReplacePictureId, picture.ReplacedByPictureId, picture.CreatedAt,
                    picture.ProductId, picture.PartId))
                .ToListAsync(cancellationToken);
            return Results.Ok(pictures);
        });
    }
}
