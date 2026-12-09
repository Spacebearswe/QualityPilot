using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Azure.Functions.Worker;
using Microsoft.EntityFrameworkCore;
using QualityPilot.Application.DTOs;
using QualityPilot.Infrastructure.Persistence;

namespace QualityPilot.Functions;

/// <summary>Reads product-owned attachments.</summary>
public sealed class ProductAttachmentReadFunctions(ApplicationDbContext db)
{
    /// <summary>Lists the pictures owned by a product.</summary>
    [Function("ProductPictures")]
    public async Task<IActionResult> PicturesAsync(
        [HttpTrigger(AuthorizationLevel.Anonymous, "get", Route = "products/{productId:int}/pictures")] HttpRequest request,
        int productId, CancellationToken cancellationToken)
    {
        if (!await db.Products.AnyAsync(p => p.Id == productId, cancellationToken))
        {
            return new NotFoundObjectResult(new { message = $"Product {productId} was not found." });
        }
        var pictures = await db.Pictures.AsNoTracking().Where(p => p.ProductId == productId)
            .Select(p => new PictureDto(p.Id, p.Name, p.Notes, p.ReplacePictureId, p.ReplacedByPictureId, p.CreatedAt, p.ProductId, p.PartId))
            .ToListAsync(cancellationToken);
        return new OkObjectResult(pictures);
    }

    /// <summary>Gets a picture owned by a product.</summary>
    [Function("ProductPicture")]
    public async Task<IActionResult> PictureAsync(
        [HttpTrigger(AuthorizationLevel.Anonymous, "get", Route = "products/{productId:int}/pictures/{pictureId:int}")] HttpRequest request,
        int productId, int pictureId, CancellationToken cancellationToken)
    {
        var picture = await db.Pictures.AsNoTracking().Where(p => p.ProductId == productId && p.Id == pictureId)
            .Select(p => new PictureDto(p.Id, p.Name, p.Notes, p.ReplacePictureId, p.ReplacedByPictureId, p.CreatedAt, p.ProductId, p.PartId))
            .FirstOrDefaultAsync(cancellationToken);
        return picture is null ? new NotFoundObjectResult(new { message = $"Picture {pictureId} was not found for Product {productId}." }) : new OkObjectResult(picture);
    }

    /// <summary>Gets the original picture or thumbnail.</summary>
    [Function("ProductPictureFile")]
    public async Task<IActionResult> PictureFileAsync(
        [HttpTrigger(AuthorizationLevel.Anonymous, "get", Route = "products/{productId:int}/pictures/{pictureId:int}/{variant}")] HttpRequest request,
        int productId, int pictureId, string variant, CancellationToken cancellationToken)
    {
        if (variant is not ("content" or "thumbnail")) return new NotFoundResult();
        var blob = await (from picture in db.Pictures.AsNoTracking()
                          join data in db.PictureBlobs.AsNoTracking() on picture.Id equals data.PictureId
                          where picture.Id == pictureId && picture.ProductId == productId
                          select data).FirstOrDefaultAsync(cancellationToken);
        if (blob is null) return new NotFoundObjectResult(new { message = $"Picture {pictureId} was not found for Product {productId}." });
        return variant == "content"
            ? new FileContentResult(blob.OriginalBytes, blob.ContentType) { FileDownloadName = $"{pictureId}" }
            : new FileContentResult(blob.ThumbnailBytes, blob.ContentType == "image/png" ? "image/png" : "image/jpeg") { FileDownloadName = $"{pictureId}-thumbnail" };
    }

    /// <summary>Lists the documents owned by a product.</summary>
    [Function("ProductDocuments")]
    public async Task<IActionResult> DocumentsAsync(
        [HttpTrigger(AuthorizationLevel.Anonymous, "get", Route = "products/{productId:int}/documents")] HttpRequest request,
        int productId, CancellationToken cancellationToken)
    {
        if (!await db.Products.AnyAsync(p => p.Id == productId, cancellationToken))
        {
            return new NotFoundObjectResult(new { message = $"Product {productId} was not found." });
        }
        var documents = await db.Documents.AsNoTracking().Where(d => d.ProductId == productId)
            .Select(d => new DocumentDto(d.Id, d.Name, d.Notes, d.ReplaceDocumentId, d.ReplacedByDocumentId, d.CreatedAt, d.ProductId, d.PartId))
            .ToListAsync(cancellationToken);
        return new OkObjectResult(documents);
    }

    /// <summary>Gets a document owned by a product.</summary>
    [Function("ProductDocument")]
    public async Task<IActionResult> DocumentAsync(
        [HttpTrigger(AuthorizationLevel.Anonymous, "get", Route = "products/{productId:int}/documents/{documentId:int}")] HttpRequest request,
        int productId, int documentId, CancellationToken cancellationToken)
    {
        var document = await db.Documents.AsNoTracking().Where(d => d.ProductId == productId && d.Id == documentId)
            .Select(d => new DocumentDto(d.Id, d.Name, d.Notes, d.ReplaceDocumentId, d.ReplacedByDocumentId, d.CreatedAt, d.ProductId, d.PartId))
            .FirstOrDefaultAsync(cancellationToken);
        return document is null ? new NotFoundObjectResult(new { message = $"Document {documentId} was not found for Product {productId}." }) : new OkObjectResult(document);
    }

    /// <summary>Gets the original document or thumbnail.</summary>
    [Function("ProductDocumentFile")]
    public async Task<IActionResult> DocumentFileAsync(
        [HttpTrigger(AuthorizationLevel.Anonymous, "get", Route = "products/{productId:int}/documents/{documentId:int}/{variant}")] HttpRequest request,
        int productId, int documentId, string variant, CancellationToken cancellationToken)
    {
        if (variant is not ("content" or "thumbnail")) return new NotFoundResult();
        var blob = await (from document in db.Documents.AsNoTracking()
                          join data in db.DocumentBlobs.AsNoTracking() on document.Id equals data.DocumentId
                          where document.Id == documentId && document.ProductId == productId
                          select data).FirstOrDefaultAsync(cancellationToken);
        if (blob is null) return new NotFoundObjectResult(new { message = $"Document {documentId} was not found for Product {productId}." });
        return variant == "content"
            ? new FileContentResult(blob.OriginalBytes, blob.ContentType) { FileDownloadName = $"{documentId}" }
            : new FileContentResult(blob.ThumbnailBytes, "image/png") { FileDownloadName = $"{documentId}-thumbnail.png" };
    }
}
