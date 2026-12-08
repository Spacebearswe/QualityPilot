using System.Text.Json;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Azure.Functions.Worker;
using QualityPilot.Application.ProductParts;

namespace QualityPilot.Functions;

/// <summary>HTTP functions for parts and their product links.</summary>
public sealed class PartFunctions(ProductPartService parts)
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
            return await parts.DeleteAsync(id, cancellationToken) ? new NoContentResult() : new NotFoundResult();
        }
        try
        {
            var details = await request.ReadFromJsonAsync<ProductPartDetails>(cancellationToken);
            if (details is null)
            {
                return new BadRequestObjectResult(new { message = "A part is required." });
            }
            return await parts.UpdateAsync(id, details, cancellationToken) ? new NoContentResult() : new NotFoundResult();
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
        var result = HttpMethods.IsPut(request.Method)
            ? await parts.LinkProductAsync(id, productId, cancellationToken)
            : await parts.UnlinkProductAsync(id, productId, cancellationToken);
        return result ? new NoContentResult() : new NotFoundResult();
    }
}
