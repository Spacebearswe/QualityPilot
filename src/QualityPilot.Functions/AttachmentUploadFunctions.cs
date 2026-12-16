using System.Globalization;
using System.Text.Json;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Azure.Functions.Worker;
using Microsoft.EntityFrameworkCore;
using QualityPilot.Api.Endpoints;
using QualityPilot.Api.Requests;
using QualityPilot.Api.Services;
using QualityPilot.Application.DTOs;
using QualityPilot.Domain.Entities;
using QualityPilot.Infrastructure.Persistence;

namespace QualityPilot.Functions;

/// <summary>Uploads product-owned and standalone attachments.</summary>
public sealed class AttachmentUploadFunctions(
    ApplicationDbContext db,
    IPictureDataProcessor pictureProcessor,
    IDocumentDataProcessor documentProcessor,
    LegacyAttachmentProtectionService attachments)
{
    /// <summary>Uploads a standalone picture.</summary>
    [Function("UploadPicture")]
    public Task<IActionResult> UploadPictureAsync(
        [HttpTrigger(AuthorizationLevel.Anonymous, "post", Route = "pictures/{format}")] HttpRequest request,
        string format, CancellationToken cancellationToken) => UploadAsync(request, format, true, null, cancellationToken);

    /// <summary>Uploads a standalone document.</summary>
    [Function("UploadDocument")]
    public Task<IActionResult> UploadDocumentAsync(
        [HttpTrigger(AuthorizationLevel.Anonymous, "post", Route = "documents/{format}")] HttpRequest request,
        string format, CancellationToken cancellationToken) => UploadAsync(request, format, false, null, cancellationToken);

    /// <summary>Uploads a picture owned by a product.</summary>
    [Function("UploadProductPicture")]
    public Task<IActionResult> UploadProductPictureAsync(
        [HttpTrigger(AuthorizationLevel.Anonymous, "post", Route = "products/{productId:int}/pictures/{format}")] HttpRequest request,
        int productId, string format, CancellationToken cancellationToken) => UploadAsync(request, format, true, productId, cancellationToken);

    /// <summary>Uploads a document owned by a product.</summary>
    [Function("UploadProductDocument")]
    public Task<IActionResult> UploadProductDocumentAsync(
        [HttpTrigger(AuthorizationLevel.Anonymous, "post", Route = "products/{productId:int}/documents/{format}")] HttpRequest request,
        int productId, string format, CancellationToken cancellationToken) => UploadAsync(request, format, false, productId, cancellationToken);

    private async Task<IActionResult> UploadAsync(HttpRequest request, string format, bool picture, int? productId, CancellationToken cancellationToken)
    {
        if (format is not ("upload-base64" or "upload-multipart")) return new NotFoundResult();
        if (productId is int owner && !await db.Products.AnyAsync(p => p.Id == owner, cancellationToken))
        {
            return new NotFoundObjectResult(new { message = $"Product {owner} was not found." });
        }

        UploadData data;
        try
        {
            data = format == "upload-base64"
                ? await ReadBase64Async(request, picture, productId, cancellationToken)
                : await ReadMultipartAsync(request, picture, productId, cancellationToken);
        }
        catch (JsonException)
        {
            return new BadRequestObjectResult(new { message = "Invalid attachment JSON." });
        }
        catch (BadHttpRequestException ex)
        {
            return new BadRequestObjectResult(new { message = ex.Message });
        }
        catch (InvalidDataException ex)
        {
            return new BadRequestObjectResult(new { message = ex.Message });
        }
        catch (ArgumentException ex)
        {
            return new BadRequestObjectResult(new { message = ex.Message });
        }

        if (AttachmentValidation.ValidateMetadata(data.Name, data.Notes) is { } metadataError)
            return new BadRequestObjectResult(new { message = metadataError });
        if (productId.HasValue && data.PartId is <= 0)
            return new BadRequestObjectResult(new { message = "PartId must be positive when supplied." });
        if (productId.HasValue && (data.ReplaceId < 0 || data.ReplacedById < 0))
            return new BadRequestObjectResult(new { message = "Replacement IDs cannot be negative." });
        if (productId.HasValue && data.PartId is int part && !await db.ProductParts.AnyAsync(p => p.Id == part, cancellationToken))
            return new NotFoundObjectResult(new { message = $"Part {part} was not found." });
        if (!productId.HasValue && await AttachmentValidation.ValidateOwnersAsync(db, data.ProductId, data.PartId, cancellationToken) is { } ownerError)
            return new BadRequestObjectResult(new { message = ownerError });

        try
        {
            if (picture)
            {
                var processed = data.File is null
                    ? pictureProcessor.ProcessBase64(new UploadPictureBase64Request(data.Name, data.Notes, data.ContentType!, data.Base64Data!, data.PartId, data.ReplaceId, data.ReplacedById, data.ProductId))
                    : await pictureProcessor.ProcessMultipartAsync(new UploadPictureMultipartRequest { Name = data.Name, Notes = data.Notes, PartId = data.PartId, ProductId = data.ProductId, ReplacePictureId = data.ReplaceId, ReplacedByPictureId = data.ReplacedById, File = data.File }, cancellationToken);
                var entity = new Picture(data.Name, DateTime.UtcNow, data.Notes, data.PartId, data.ReplaceId, data.ReplacedById, data.ProductId);
                entity.SetBlob(new PictureBlob(processed.OriginalBytes, processed.ThumbnailBytes, processed.ContentType));
                var result = await attachments.CreatePictureAsync(entity, cancellationToken);
                if (result is LegacyAttachmentResult.Submitted)
                    return new ConflictObjectResult(new { message = "Attachments cannot be added to submitted parts through the legacy API." });
                if (result is LegacyAttachmentResult.PendingUpload)
                    return new ConflictObjectResult(new { message = "A part has an unresolved upload reservation." });
                if (result is LegacyAttachmentResult.NotFound)
                    return new NotFoundObjectResult(new { message = "The attachment part was not found." });
                if (result is not LegacyAttachmentResult.Completed)
                    throw new InvalidOperationException("Unexpected attachment creation result.");
                var location = productId.HasValue ? $"/api/products/{productId}/pictures/{entity.Id}" : $"/api/pictures/{entity.Id}";
                return new CreatedResult(location, new PictureDto(entity.Id, entity.Name, entity.Notes, entity.ReplacePictureId, entity.ReplacedByPictureId, entity.CreatedAt, entity.ProductId, entity.PartId));
            }
            else
            {
                var processed = data.File is null
                    ? documentProcessor.ProcessBase64(new UploadDocumentBase64Request(data.Name, data.Notes, data.ContentType!, data.Base64Data!, data.PartId, data.ReplaceId, data.ReplacedById, data.ProductId))
                    : await documentProcessor.ProcessMultipartAsync(new UploadDocumentMultipartRequest { Name = data.Name, Notes = data.Notes, PartId = data.PartId, ProductId = data.ProductId, ReplaceDocumentId = data.ReplaceId, ReplacedByDocumentId = data.ReplacedById, File = data.File }, cancellationToken);
                var entity = new Document(data.Name, DateTime.UtcNow, data.Notes, data.PartId, data.ReplaceId, data.ReplacedById, data.ProductId);
                entity.SetBlob(new DocumentBlob(processed.OriginalBytes, processed.ThumbnailBytes, processed.ContentType));
                var result = await attachments.CreateDocumentAsync(entity, cancellationToken);
                if (result is LegacyAttachmentResult.Submitted)
                    return new ConflictObjectResult(new { message = "Attachments cannot be added to submitted parts through the legacy API." });
                if (result is LegacyAttachmentResult.PendingUpload)
                    return new ConflictObjectResult(new { message = "A part has an unresolved upload reservation." });
                if (result is LegacyAttachmentResult.NotFound)
                    return new NotFoundObjectResult(new { message = "The attachment part was not found." });
                if (result is not LegacyAttachmentResult.Completed)
                    throw new InvalidOperationException("Unexpected attachment creation result.");
                var location = productId.HasValue ? $"/api/products/{productId}/documents/{entity.Id}" : $"/api/documents/{entity.Id}";
                return new CreatedResult(location, new DocumentDto(entity.Id, entity.Name, entity.Notes, entity.ReplaceDocumentId, entity.ReplacedByDocumentId, entity.CreatedAt, entity.ProductId, entity.PartId));
            }
        }
        catch (ArgumentException ex)
        {
            return new BadRequestObjectResult(new { message = ex.Message });
        }
    }

    private static async Task<UploadData> ReadBase64Async(HttpRequest request, bool picture, int? productId, CancellationToken cancellationToken)
    {
        if (!request.HasJsonContentType()) throw new ArgumentException("JSON content is required.");
        if (picture && productId.HasValue)
        {
            var value = await request.ReadFromJsonAsync<UploadProductPictureBase64Request>(cancellationToken) ?? throw new ArgumentException("An attachment is required.");
            return new(value.Name, value.Notes, productId, value.PartId, value.ReplacePictureId, value.ReplacedByPictureId, value.ContentType, value.Base64Data, null);
        }
        if (!picture && productId.HasValue)
        {
            var value = await request.ReadFromJsonAsync<UploadProductDocumentBase64Request>(cancellationToken) ?? throw new ArgumentException("An attachment is required.");
            return new(value.Name, value.Notes, productId, value.PartId, value.ReplaceDocumentId, value.ReplacedByDocumentId, value.ContentType, value.Base64Data, null);
        }
        if (picture)
        {
            var value = await request.ReadFromJsonAsync<UploadPictureBase64Request>(cancellationToken) ?? throw new ArgumentException("An attachment is required.");
            return new(value.Name, value.Notes, value.ProductId, value.PartId, value.ReplacePictureId, value.ReplacedByPictureId, value.ContentType, value.Base64Data, null);
        }
        else
        {
            var value = await request.ReadFromJsonAsync<UploadDocumentBase64Request>(cancellationToken) ?? throw new ArgumentException("An attachment is required.");
            return new(value.Name, value.Notes, value.ProductId, value.PartId, value.ReplaceDocumentId, value.ReplacedByDocumentId, value.ContentType, value.Base64Data, null);
        }
    }

    private static async Task<UploadData> ReadMultipartAsync(HttpRequest request, bool picture, int? productId, CancellationToken cancellationToken)
    {
        if (!request.HasFormContentType) throw new ArgumentException("Multipart form data is required.");
        var form = await request.ReadFormAsync(cancellationToken);
        var replacement = picture ? "ReplacePictureId" : "ReplaceDocumentId";
        var replacedBy = picture ? "ReplacedByPictureId" : "ReplacedByDocumentId";
        var file = form.Files.GetFile("File") ?? throw new ArgumentException("An attachment file is required.");
        return new(form["Name"].ToString(), form["Notes"].ToString(), productId ?? ParseInt(form, "ProductId"), ParseInt(form, "PartId"), ParseInt(form, replacement) ?? 0, ParseInt(form, replacedBy) ?? 0, null, null, file);
    }

    private static int? ParseInt(IFormCollection form, string name)
    {
        var value = form[name].ToString();
        if (string.IsNullOrWhiteSpace(value)) return null;
        return int.TryParse(value, NumberStyles.Integer, CultureInfo.InvariantCulture, out var result)
            ? result : throw new ArgumentException($"{name} must be an integer.");
    }

    private sealed record UploadData(string Name, string Notes, int? ProductId, int? PartId, int ReplaceId, int ReplacedById, string? ContentType, string? Base64Data, IFormFile? File);
}
