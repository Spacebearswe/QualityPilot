using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Azure.Functions.Worker;
using Microsoft.EntityFrameworkCore;
using QualityPilot.Application.DTOs;
using QualityPilot.Infrastructure.Persistence;

namespace QualityPilot.Functions;

/// <summary>HTTP functions for listing a part's attachments.</summary>
public sealed class PartAttachmentFunctions(ApplicationDbContext db)
{
    /// <summary>Lists documents for a part.</summary>
    [Function("PartDocuments")]
    public async Task<IActionResult> DocumentsAsync(
        [HttpTrigger(AuthorizationLevel.Anonymous, "get", Route = "product-parts/{partId:int}/documents")] HttpRequest request,
        int partId, CancellationToken cancellationToken)
    {
        if (!await db.ProductParts.AnyAsync(part => part.Id == partId, cancellationToken))
        {
            return new NotFoundResult();
        }
        var documents = await db.Documents.AsNoTracking()
            .Where(document => document.PartId == partId)
            .Select(document => new DocumentDto(document.Id, document.Name, document.Notes,
                document.ReplaceDocumentId, document.ReplacedByDocumentId, document.CreatedAt,
                document.ProductId, document.PartId))
            .ToListAsync(cancellationToken);
        return new OkObjectResult(documents);
    }

    /// <summary>Lists pictures for a part.</summary>
    [Function("PartPictures")]
    public async Task<IActionResult> PicturesAsync(
        [HttpTrigger(AuthorizationLevel.Anonymous, "get", Route = "product-parts/{partId:int}/pictures")] HttpRequest request,
        int partId, CancellationToken cancellationToken)
    {
        if (!await db.ProductParts.AnyAsync(part => part.Id == partId, cancellationToken))
        {
            return new NotFoundResult();
        }
        var pictures = await db.Pictures.AsNoTracking()
            .Where(picture => picture.PartId == partId)
            .Select(picture => new PictureDto(picture.Id, picture.Name, picture.Notes,
                picture.ReplacePictureId, picture.ReplacedByPictureId, picture.CreatedAt,
                picture.ProductId, picture.PartId))
            .ToListAsync(cancellationToken);
        return new OkObjectResult(pictures);
    }
}
