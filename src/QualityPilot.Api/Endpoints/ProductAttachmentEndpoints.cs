using QualityPilot.Api.Requests;
using QualityPilot.Api.Services;
using QualityPilot.Application.DTOs;
using QualityPilot.Domain.Entities;
using QualityPilot.Infrastructure.Persistence;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

/// <summary>Maps the product-owned picture and document endpoints.</summary>
public static class ProductAttachmentEndpoints
{
    /// <summary>Maps routes for creating and viewing attachments owned by a Product.</summary>
    /// <param name="routes">The endpoint route builder.</param>
    public static void MapProductAttachmentEndpoints(this IEndpointRouteBuilder routes)
    {
        MapAttachments(routes.MapGroup("/products/{productId:int}"));
        MapAttachments(routes.MapGroup("/api/products/{productId:int}"));
    }

    private static void MapAttachments(RouteGroupBuilder group)
    {
        // Product approvals are not mapped: UseApproval has no product association.

        group.MapGet("/pictures", async (int productId, ApplicationDbContext db, CancellationToken cancellationToken) =>
        {
            if (!await ProductExistsAsync(db, productId, cancellationToken))
                return Results.NotFound(new { message = $"Product {productId} was not found." });

            var pictures = await db.Pictures
                .AsNoTracking()
                .Where(picture => picture.ProductId == productId)
                .Select(picture => new PictureDto(
                    picture.Id,
                    picture.Name,
                    picture.Notes,
                    picture.ReplacePictureId,
                    picture.ReplacedByPictureId,
                    picture.CreatedAt,
                    picture.ProductId,
                    picture.PartId))
                .ToListAsync(cancellationToken);

            return Results.Ok(pictures);
        });

        group.MapGet("/pictures/{pictureId:int}", async (int productId, int pictureId, ApplicationDbContext db, CancellationToken cancellationToken) =>
        {
            var picture = await db.Pictures
                .AsNoTracking()
                .Where(picture => picture.Id == pictureId && picture.ProductId == productId)
                .Select(picture => new PictureDto(
                    picture.Id,
                    picture.Name,
                    picture.Notes,
                    picture.ReplacePictureId,
                    picture.ReplacedByPictureId,
                    picture.CreatedAt,
                    picture.ProductId,
                    picture.PartId))
                .FirstOrDefaultAsync(cancellationToken);

            return picture is null
                ? Results.NotFound(new { message = $"Picture {pictureId} was not found for Product {productId}." })
                : Results.Ok(picture);
        });

        group.MapGet("/pictures/{pictureId:int}/content", async (int productId, int pictureId, ApplicationDbContext db, CancellationToken cancellationToken) =>
        {
            var blob = await (from picture in db.Pictures.AsNoTracking()
                              join pictureBlob in db.PictureBlobs.AsNoTracking() on picture.Id equals pictureBlob.PictureId
                              where picture.Id == pictureId && picture.ProductId == productId
                              select pictureBlob)
                .FirstOrDefaultAsync(cancellationToken);

            return blob is null
                ? Results.NotFound(new { message = $"Picture {pictureId} was not found for Product {productId}." })
                : Results.File(blob.OriginalBytes, blob.ContentType, $"{pictureId}");
        });

        group.MapGet("/pictures/{pictureId:int}/thumbnail", async (int productId, int pictureId, ApplicationDbContext db, CancellationToken cancellationToken) =>
        {
            var blob = await (from picture in db.Pictures.AsNoTracking()
                              join pictureBlob in db.PictureBlobs.AsNoTracking() on picture.Id equals pictureBlob.PictureId
                              where picture.Id == pictureId && picture.ProductId == productId
                              select pictureBlob)
                .FirstOrDefaultAsync(cancellationToken);

            return blob is null
                ? Results.NotFound(new { message = $"Picture {pictureId} was not found for Product {productId}." })
                : Results.File(blob.ThumbnailBytes, blob.ContentType == "image/png" ? "image/png" : "image/jpeg", $"{pictureId}-thumbnail");
        });

        group.MapPost("/pictures/upload-base64", async (int productId, UploadProductPictureBase64Request request, ApplicationDbContext db, IPictureDataProcessor processor, LegacyAttachmentProtectionService attachments, CancellationToken cancellationToken) =>
        {
            if (!await ProductExistsAsync(db, productId, cancellationToken))
                return Results.NotFound(new { message = $"Product {productId} was not found." });

            if ((ValidateMetadata(request.Name, request.Notes) ?? ValidateBase64(request.Base64Data)) is { } validationError)
                return Results.BadRequest(new { message = validationError });

            if (request.PartId is <= 0)
                return Results.BadRequest(new { message = "PartId must be positive when supplied." });

            if (request.PartId is int partId && !await db.ProductParts.AnyAsync(part => part.Id == partId, cancellationToken))
                return Results.NotFound(new { message = $"Part {partId} was not found." });

            if (request.ReplacePictureId < 0 || request.ReplacedByPictureId < 0)
                return Results.BadRequest(new { message = "Picture replacement IDs cannot be negative." });

            cancellationToken.ThrowIfCancellationRequested();
            ProcessedPictureData processed;
            try
            {
                processed = processor.ProcessBase64(new UploadPictureBase64Request(
                    request.Name,
                    request.Notes,
                    request.ContentType,
                    request.Base64Data,
                    request.PartId,
                    request.ReplacePictureId,
                    request.ReplacedByPictureId,
                    productId));
            }
            catch (ArgumentException exception)
            {
                return Results.BadRequest(new { message = exception.Message });
            }

            var picture = new Picture(
                request.Name,
                DateTime.UtcNow,
                request.Notes,
                partId: request.PartId,
                replacePictureId: request.ReplacePictureId,
                replacedByPictureId: request.ReplacedByPictureId,
                productId: productId);
            picture.SetBlob(new PictureBlob(processed.OriginalBytes, processed.ThumbnailBytes, processed.ContentType));
            var result = await attachments.CreatePictureAsync(picture, cancellationToken);
            return PictureCreationResult(result, productId, picture);
        });

        group.MapPost("/pictures/upload-multipart", async (int productId, [FromForm] UploadProductPictureMultipartRequest request, ApplicationDbContext db, IPictureDataProcessor processor, LegacyAttachmentProtectionService attachments, CancellationToken cancellationToken) =>
        {
            if (!await ProductExistsAsync(db, productId, cancellationToken))
                return Results.NotFound(new { message = $"Product {productId} was not found." });

            if (ValidateMetadata(request.Name, request.Notes) is { } metadataError)
                return Results.BadRequest(new { message = metadataError });

            if (request.PartId is <= 0)
                return Results.BadRequest(new { message = "PartId must be positive when supplied." });

            if (request.PartId is int partId && !await db.ProductParts.AnyAsync(part => part.Id == partId, cancellationToken))
                return Results.NotFound(new { message = $"Part {partId} was not found." });

            if (request.ReplacePictureId < 0 || request.ReplacedByPictureId < 0)
                return Results.BadRequest(new { message = "Picture replacement IDs cannot be negative." });

            cancellationToken.ThrowIfCancellationRequested();
            ProcessedPictureData processed;
            try
            {
                processed = await processor.ProcessMultipartAsync(new UploadPictureMultipartRequest
                {
                    Name = request.Name,
                    Notes = request.Notes,
                    PartId = request.PartId,
                    ProductId = productId,
                    ReplacePictureId = request.ReplacePictureId,
                    ReplacedByPictureId = request.ReplacedByPictureId,
                    File = request.File
                }, cancellationToken);
            }
            catch (ArgumentException exception)
            {
                return Results.BadRequest(new { message = exception.Message });
            }

            var picture = new Picture(
                request.Name,
                DateTime.UtcNow,
                request.Notes,
                partId: request.PartId,
                replacePictureId: request.ReplacePictureId,
                replacedByPictureId: request.ReplacedByPictureId,
                productId: productId);
            picture.SetBlob(new PictureBlob(processed.OriginalBytes, processed.ThumbnailBytes, processed.ContentType));
            var result = await attachments.CreatePictureAsync(picture, cancellationToken);
            return PictureCreationResult(result, productId, picture);
        }).DisableAntiforgery();

        group.MapGet("/documents", async (int productId, ApplicationDbContext db, CancellationToken cancellationToken) =>
        {
            if (!await ProductExistsAsync(db, productId, cancellationToken))
                return Results.NotFound(new { message = $"Product {productId} was not found." });

            var documents = await db.Documents
                .AsNoTracking()
                .Where(document => document.ProductId == productId)
                .Select(document => new DocumentDto(
                    document.Id,
                    document.Name,
                    document.Notes,
                    document.ReplaceDocumentId,
                    document.ReplacedByDocumentId,
                    document.CreatedAt,
                    document.ProductId,
                    document.PartId))
                .ToListAsync(cancellationToken);

            return Results.Ok(documents);
        });

        group.MapGet("/documents/{documentId:int}", async (int productId, int documentId, ApplicationDbContext db, CancellationToken cancellationToken) =>
        {
            var document = await db.Documents
                .AsNoTracking()
                .Where(document => document.Id == documentId && document.ProductId == productId)
                .Select(document => new DocumentDto(
                    document.Id,
                    document.Name,
                    document.Notes,
                    document.ReplaceDocumentId,
                    document.ReplacedByDocumentId,
                    document.CreatedAt,
                    document.ProductId,
                    document.PartId))
                .FirstOrDefaultAsync(cancellationToken);

            return document is null
                ? Results.NotFound(new { message = $"Document {documentId} was not found for Product {productId}." })
                : Results.Ok(document);
        });

        group.MapGet("/documents/{documentId:int}/content", async (int productId, int documentId, ApplicationDbContext db, CancellationToken cancellationToken) =>
        {
            var blob = await (from document in db.Documents.AsNoTracking()
                              join documentBlob in db.DocumentBlobs.AsNoTracking() on document.Id equals documentBlob.DocumentId
                              where document.Id == documentId && document.ProductId == productId
                              select documentBlob)
                .FirstOrDefaultAsync(cancellationToken);

            return blob is null
                ? Results.NotFound(new { message = $"Document {documentId} was not found for Product {productId}." })
                : Results.File(blob.OriginalBytes, blob.ContentType, $"{documentId}");
        });

        group.MapGet("/documents/{documentId:int}/thumbnail", async (int productId, int documentId, ApplicationDbContext db, CancellationToken cancellationToken) =>
        {
            var blob = await (from document in db.Documents.AsNoTracking()
                              join documentBlob in db.DocumentBlobs.AsNoTracking() on document.Id equals documentBlob.DocumentId
                              where document.Id == documentId && document.ProductId == productId
                              select documentBlob)
                .FirstOrDefaultAsync(cancellationToken);

            return blob is null
                ? Results.NotFound(new { message = $"Document {documentId} was not found for Product {productId}." })
                : Results.File(blob.ThumbnailBytes, "image/png", $"{documentId}-thumbnail.png");
        });

        group.MapPost("/documents/upload-base64", async (int productId, UploadProductDocumentBase64Request request, ApplicationDbContext db, IDocumentDataProcessor processor, LegacyAttachmentProtectionService attachments, CancellationToken cancellationToken) =>
        {
            if (!await ProductExistsAsync(db, productId, cancellationToken))
                return Results.NotFound(new { message = $"Product {productId} was not found." });

            if ((ValidateMetadata(request.Name, request.Notes) ?? ValidateBase64(request.Base64Data)) is { } validationError)
                return Results.BadRequest(new { message = validationError });

            if (request.PartId is <= 0)
                return Results.BadRequest(new { message = "PartId must be positive when supplied." });

            if (request.PartId is int partId && !await db.ProductParts.AnyAsync(part => part.Id == partId, cancellationToken))
                return Results.NotFound(new { message = $"Part {partId} was not found." });

            if (request.ReplaceDocumentId < 0 || request.ReplacedByDocumentId < 0)
                return Results.BadRequest(new { message = "Document replacement IDs cannot be negative." });

            cancellationToken.ThrowIfCancellationRequested();
            ProcessedDocumentData processed;
            try
            {
                processed = processor.ProcessBase64(new UploadDocumentBase64Request(
                    request.Name,
                    request.Notes,
                    request.ContentType,
                    request.Base64Data,
                    request.PartId,
                    request.ReplaceDocumentId,
                    request.ReplacedByDocumentId,
                    productId));
            }
            catch (ArgumentException exception)
            {
                return Results.BadRequest(new { message = exception.Message });
            }

            var document = new Document(
                request.Name,
                DateTime.UtcNow,
                request.Notes,
                partId: request.PartId,
                replaceDocumentId: request.ReplaceDocumentId,
                replacedByDocumentId: request.ReplacedByDocumentId,
                productId: productId);
            document.SetBlob(new DocumentBlob(processed.OriginalBytes, processed.ThumbnailBytes, processed.ContentType));
            var result = await attachments.CreateDocumentAsync(document, cancellationToken);
            return DocumentCreationResult(result, productId, document);
        });

        group.MapPost("/documents/upload-multipart", async (int productId, [FromForm] UploadProductDocumentMultipartRequest request, ApplicationDbContext db, IDocumentDataProcessor processor, LegacyAttachmentProtectionService attachments, CancellationToken cancellationToken) =>
        {
            if (!await ProductExistsAsync(db, productId, cancellationToken))
                return Results.NotFound(new { message = $"Product {productId} was not found." });

            if (ValidateMetadata(request.Name, request.Notes) is { } metadataError)
                return Results.BadRequest(new { message = metadataError });

            if (request.PartId is <= 0)
                return Results.BadRequest(new { message = "PartId must be positive when supplied." });

            if (request.PartId is int partId && !await db.ProductParts.AnyAsync(part => part.Id == partId, cancellationToken))
                return Results.NotFound(new { message = $"Part {partId} was not found." });

            if (request.ReplaceDocumentId < 0 || request.ReplacedByDocumentId < 0)
                return Results.BadRequest(new { message = "Document replacement IDs cannot be negative." });

            cancellationToken.ThrowIfCancellationRequested();
            ProcessedDocumentData processed;
            try
            {
                processed = await processor.ProcessMultipartAsync(new UploadDocumentMultipartRequest
                {
                    Name = request.Name,
                    Notes = request.Notes,
                    PartId = request.PartId,
                    ProductId = productId,
                    ReplaceDocumentId = request.ReplaceDocumentId,
                    ReplacedByDocumentId = request.ReplacedByDocumentId,
                    File = request.File
                }, cancellationToken);
            }
            catch (ArgumentException exception)
            {
                return Results.BadRequest(new { message = exception.Message });
            }

            var document = new Document(
                request.Name,
                DateTime.UtcNow,
                request.Notes,
                partId: request.PartId,
                replaceDocumentId: request.ReplaceDocumentId,
                replacedByDocumentId: request.ReplacedByDocumentId,
                productId: productId);
            document.SetBlob(new DocumentBlob(processed.OriginalBytes, processed.ThumbnailBytes, processed.ContentType));
            var result = await attachments.CreateDocumentAsync(document, cancellationToken);
            return DocumentCreationResult(result, productId, document);
        }).DisableAntiforgery();
    }

    private static IResult PictureCreationResult(LegacyAttachmentResult result, int productId, Picture picture) => result switch
    {
        LegacyAttachmentResult.Completed => Results.Created($"/products/{productId}/pictures/{picture.Id}", ToDto(picture)),
        LegacyAttachmentResult.Submitted => Results.Conflict(new { message = "Attachments cannot be added to submitted parts through the legacy API." }),
        LegacyAttachmentResult.PendingUpload => Results.Conflict(new { message = "A part has an unresolved upload reservation." }),
        LegacyAttachmentResult.NotFound => Results.NotFound(),
        _ => throw new InvalidOperationException("Unexpected attachment creation result.")
    };

    private static IResult DocumentCreationResult(LegacyAttachmentResult result, int productId, Document document) => result switch
    {
        LegacyAttachmentResult.Completed => Results.Created($"/products/{productId}/documents/{document.Id}", ToDto(document)),
        LegacyAttachmentResult.Submitted => Results.Conflict(new { message = "Attachments cannot be added to submitted parts through the legacy API." }),
        LegacyAttachmentResult.PendingUpload => Results.Conflict(new { message = "A part has an unresolved upload reservation." }),
        LegacyAttachmentResult.NotFound => Results.NotFound(),
        _ => throw new InvalidOperationException("Unexpected attachment creation result.")
    };

    // The original product-approval routes are retained but excluded: the current
    // UseApproval model has no product association or Product.AddUseApproval method.
#if false
    private static void MapProductApprovalEndpoints(RouteGroupBuilder group)
    {
        group.MapGet("/approvals", async (int productId, ApplicationDbContext db, CancellationToken cancellationToken) =>
        {
            if (!await ProductExistsAsync(db, productId, cancellationToken))
                return Results.NotFound(new { message = $"Product {productId} was not found." });

            var approvals = await db.UseApprovals
                .AsNoTracking()
                .Where(approval => EF.Property<int?>(approval, "ProductId") == productId)
                .Select(approval => new UseApprovalDto(
                    approval.Id,
                    approval.ApprovalType,
                    approval.ApprovedAt,
                    approval.ApprovedBy,
                    approval.Notes,
                    approval.DocumentReference))
                .ToListAsync(cancellationToken);

            return Results.Ok(approvals);
        });

        group.MapGet("/approvals/{approvalId:int}", async (int productId, int approvalId, ApplicationDbContext db, CancellationToken cancellationToken) =>
        {
            var approval = await db.UseApprovals
                .AsNoTracking()
                .Where(candidate => candidate.Id == approvalId && EF.Property<int?>(candidate, "ProductId") == productId)
                .Select(candidate => new UseApprovalDto(
                    candidate.Id,
                    candidate.ApprovalType,
                    candidate.ApprovedAt,
                    candidate.ApprovedBy,
                    candidate.Notes,
                    candidate.DocumentReference))
                .FirstOrDefaultAsync(cancellationToken);

            return approval is null
                ? Results.NotFound(new { message = $"Approval {approvalId} was not found for Product {productId}." })
                : Results.Ok(approval);
        });

        group.MapPost("/approvals", async (int productId, CreateProductUseApprovalRequest request, ApplicationDbContext db, CancellationToken cancellationToken) =>
        {
            if (request is null
                || string.IsNullOrWhiteSpace(request.ApprovedBy)
                || request.ApprovedBy.Length > 200
                || request.Notes is null
                || request.Notes.Length > 2000
                || request.DocumentReference is null
                || request.ApprovedAt == default)
            {
                return Results.BadRequest(new { message = "ApprovedBy (max 200 characters, not blank), ApprovedAt, Notes (max 2000 characters) and DocumentReference are required." });
            }

            var product = await db.Set<Product>().FirstOrDefaultAsync(p => p.Id == productId, cancellationToken);
            if (product is null)
                return Results.NotFound(new { message = $"Product {productId} was not found." });

            var approval = new UseApproval(
                0,
                request.ApprovalType,
                request.ApprovedAt,
                request.ApprovedBy,
                request.Notes,
                request.DocumentReference);

            product.AddUseApproval(approval);
            await db.SaveChangesAsync(cancellationToken);

            return Results.Created($"/products/{productId}/approvals/{approval.Id}", ToDto(approval));
        });
    }

    private static UseApprovalDto ToDto(UseApproval approval) => new(
        approval.Id,
        approval.ApprovalType,
        approval.ApprovedAt,
        approval.ApprovedBy,
        approval.Notes,
        approval.DocumentReference);
#endif
    private static string? ValidateMetadata(string? name, string? notes)
    {
        if (string.IsNullOrWhiteSpace(name) || name.Length > 200)
            return "Name is required and must be at most 200 characters.";

        if (notes is null || notes.Length > 2000)
            return "Notes must not be null and must be at most 2000 characters.";

        return null;
    }

    private static string? ValidateBase64(string? base64Data) =>
        string.IsNullOrWhiteSpace(base64Data) ? "Base64Data is required." : null;

    private static Task<bool> ProductExistsAsync(ApplicationDbContext db, int productId, CancellationToken cancellationToken) =>
        db.Set<Product>().AnyAsync(product => product.Id == productId, cancellationToken);

    private static PictureDto ToDto(Picture picture) => new(
        picture.Id,
        picture.Name,
        picture.Notes,
        picture.ReplacePictureId,
        picture.ReplacedByPictureId,
        picture.CreatedAt,
        picture.ProductId,
        picture.PartId);

    private static DocumentDto ToDto(Document document) => new(
        document.Id,
        document.Name,
        document.Notes,
        document.ReplaceDocumentId,
        document.ReplacedByDocumentId,
        document.CreatedAt,
        document.ProductId,
        document.PartId);
}
