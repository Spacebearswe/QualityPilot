using System.Text.Json;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Azure.Functions.Worker;
using QualityPilot.Application.ProductParts;
using QualityPilot.Infrastructure.Persistence;

namespace QualityPilot.Functions;

/// <summary>HTTP functions for parts and their product links.</summary>
public sealed class PartFunctions(ProductPartService parts, LegacyPartMetadataService metadata, LegacyPartDeletionService deletion,
    LegacyPartProductLinkService links)
{
    /// <summary>Lists or creates parts.</summary>
    [Function("Parts")]
    public async Task<IActionResult> PartsAsync(
        [HttpTrigger(AuthorizationLevel.Anonymous, "get", "post", Route = "product-parts")] HttpRequest request,
        CancellationToken cancellationToken)
    {
        if (HttpMethods.IsGet(request.Method))
        {
            return new OkObjectResult(await parts.GetAllAsync(cancellationToken));
        }
        try
        {
            var details = await request.ReadFromJsonAsync<ProductPartDetails>(cancellationToken);
            if (details is null)
            {
                return new BadRequestObjectResult(new { message = "A part is required." });
            }
            var part = await parts.CreateAsync(details, cancellationToken);
            return new CreatedResult($"/api/product-parts/{part.Id}", part);
        }
        catch (JsonException)
        {
            return new BadRequestObjectResult(new { message = "Invalid part JSON." });
        }
        catch (ArgumentException ex)
        {
            return new BadRequestObjectResult(new { message = ex.Message });
        }
    }

    /// <summary>Gets, updates, or deletes a part.</summary>
    [Function("Part")]
    public async Task<IActionResult> PartAsync(
        [HttpTrigger(AuthorizationLevel.Anonymous, "get", "put", "delete", Route = "product-parts/{id:int}")] HttpRequest request,
        int id, CancellationToken cancellationToken)
    {
        if (HttpMethods.IsGet(request.Method))
        {
            var part = await parts.GetAsync(id, cancellationToken);
            return part is null ? new NotFoundResult() : new OkObjectResult(part);
        }
        if (HttpMethods.IsDelete(request.Method))
        {
            return await deletion.DeleteAsync(id, cancellationToken) switch
            {
                LegacyPartDeletionResult.Deleted => new NoContentResult(),
                LegacyPartDeletionResult.NotFound => new NotFoundResult(),
                LegacyPartDeletionResult.Submitted => new ConflictObjectResult(new { message = "Submitted parts cannot be deleted through the legacy API." }),
                LegacyPartDeletionResult.PendingUpload => new ConflictObjectResult(new { message = "The part has an unresolved upload reservation." }),
                _ => throw new InvalidOperationException("Unknown part deletion result.")
            };
        }
        try
        {
            var details = await request.ReadFromJsonAsync<ProductPartDetails>(cancellationToken);
            if (details is null)
            {
                return new BadRequestObjectResult(new { message = "A part is required." });
            }
            return await metadata.UpdateAsync(id, details, cancellationToken) switch
            {
                LegacyPartMetadataResult.Updated => new NoContentResult(),
                LegacyPartMetadataResult.NotFound => new NotFoundResult(),
                LegacyPartMetadataResult.Submitted => new ConflictObjectResult(new { message = "Submitted part metadata cannot be changed through the legacy API." }),
                LegacyPartMetadataResult.PendingUpload => new ConflictObjectResult(new { message = "The part has an unresolved upload reservation." }),
                _ => throw new InvalidOperationException("Unknown metadata update result.")
            };
        }
        catch (JsonException)
        {
            return new BadRequestObjectResult(new { message = "Invalid part JSON." });
        }
        catch (ArgumentException ex)
        {
            return new BadRequestObjectResult(new { message = ex.Message });
        }
    }

    /// <summary>Lists the products linked to a part.</summary>
    [Function("PartProducts")]
    public async Task<IActionResult> PartProductsAsync(
        [HttpTrigger(AuthorizationLevel.Anonymous, "get", Route = "product-parts/{id:int}/products")] HttpRequest request,
        int id, CancellationToken cancellationToken)
    {
        var result = await parts.GetProductsAsync(id, cancellationToken);
        return result is null ? new NotFoundResult() : new OkObjectResult(result);
    }

    /// <summary>Links or unlinks a part and a product.</summary>
    [Function("PartProduct")]
    public async Task<IActionResult> PartProductAsync(
        [HttpTrigger(AuthorizationLevel.Anonymous, "put", "delete", Route = "product-parts/{id:int}/products/{productId:int}")] HttpRequest request,
        int id, int productId, CancellationToken cancellationToken)
    {
        return await links.ChangeAsync(id, productId, HttpMethods.IsPut(request.Method), cancellationToken) switch
        {
            LegacyPartProductLinkResult.Completed => new NoContentResult(),
            LegacyPartProductLinkResult.NotFound => new NotFoundResult(),
            LegacyPartProductLinkResult.Submitted => new ConflictObjectResult(new { message = "Submitted parts cannot be unlinked through the legacy API." }),
            LegacyPartProductLinkResult.SnapshotMismatch => new ConflictObjectResult(new { message = "The current submitted content cannot be verified. Reconcile the part before reusing its approvals." }),
            LegacyPartProductLinkResult.PendingUpload => new ConflictObjectResult(new { message = "The part has an unresolved upload reservation." }),
            _ => throw new InvalidOperationException("Unknown part-product link result.")
        };
    }
}
