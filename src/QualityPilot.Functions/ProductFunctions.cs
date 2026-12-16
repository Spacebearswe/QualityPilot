using System.Text.Json;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Azure.Functions.Worker;
using QualityPilot.Application.ProductParts;
using QualityPilot.Application.Products;
using QualityPilot.Infrastructure.Persistence;

namespace QualityPilot.Functions;

/// <summary>HTTP functions for products and their parts.</summary>
public sealed class ProductFunctions(ProductService products, ProductPartService parts, LegacyProductDeletionService productDeletion)
{
    /// <summary>Lists or creates products.</summary>
    [Function("Products")]
    public async Task<IActionResult> ProductsAsync(
        [HttpTrigger(AuthorizationLevel.Anonymous, "get", "post", Route = "products")] HttpRequest request,
        CancellationToken cancellationToken)
    {
        if (HttpMethods.IsGet(request.Method))
        {
            return new OkObjectResult(await products.GetAllAsync(cancellationToken));
        }

        try
        {
            var details = await request.ReadFromJsonAsync<ProductDetails>(cancellationToken);
            if (details is null)
            {
                return new BadRequestObjectResult(new { message = "A product is required." });
            }
            var product = await products.CreateAsync(details, cancellationToken);
            return new CreatedResult($"/api/products/{product.Id}", product);
        }
        catch (JsonException)
        {
            return new BadRequestObjectResult(new { message = "Invalid product JSON." });
        }
        catch (ArgumentException ex)
        {
            return new BadRequestObjectResult(new { message = ex.Message });
        }
    }

    /// <summary>Gets, updates, or deletes a product.</summary>
    [Function("Product")]
    public async Task<IActionResult> ProductAsync(
        [HttpTrigger(AuthorizationLevel.Anonymous, "get", "put", "delete", Route = "products/{id:int}")] HttpRequest request,
        int id, CancellationToken cancellationToken)
    {
        if (HttpMethods.IsGet(request.Method))
        {
            var product = await products.GetAsync(id, cancellationToken);
            return product is null ? new NotFoundResult() : new OkObjectResult(product);
        }
        if (HttpMethods.IsDelete(request.Method))
        {
            return await productDeletion.DeleteAsync(id, cancellationToken) switch
            {
                LegacyProductDeletionResult.Deleted => new NoContentResult(),
                LegacyProductDeletionResult.NotFound => new NotFoundResult(),
                LegacyProductDeletionResult.Submitted => new ConflictObjectResult(new { message = "Products affecting submitted parts cannot be deleted through the legacy API." }),
                LegacyProductDeletionResult.PendingUpload => new ConflictObjectResult(new { message = "The product affects a part with an unresolved upload reservation." }),
                _ => throw new InvalidOperationException("Unknown product deletion result.")
            };
        }
        try
        {
            var details = await request.ReadFromJsonAsync<ProductDetails>(cancellationToken);
            if (details is null)
            {
                return new BadRequestObjectResult(new { message = "A product is required." });
            }
            return await products.UpdateAsync(id, details, cancellationToken) ? new NoContentResult() : new NotFoundResult();
        }
        catch (JsonException)
        {
            return new BadRequestObjectResult(new { message = "Invalid product JSON." });
        }
        catch (ArgumentException ex)
        {
            return new BadRequestObjectResult(new { message = ex.Message });
        }
    }

    /// <summary>Lists or creates parts belonging to a product.</summary>
    [Function("ProductParts")]
    public async Task<IActionResult> ProductPartsAsync(
        [HttpTrigger(AuthorizationLevel.Anonymous, "get", "post", Route = "products/{productId:int}/parts")] HttpRequest request,
        int productId, CancellationToken cancellationToken)
    {
        if (HttpMethods.IsGet(request.Method))
        {
            var result = await parts.GetForProductAsync(productId, cancellationToken);
            return result is null ? new NotFoundResult() : new OkObjectResult(result);
        }
        try
        {
            var details = await request.ReadFromJsonAsync<ProductPartDetails>(cancellationToken);
            if (details is null)
            {
                return new BadRequestObjectResult(new { message = "A part is required." });
            }
            var part = await parts.CreateForProductAsync(productId, details, cancellationToken);
            return part is null ? new NotFoundResult() : new CreatedResult($"/api/product-parts/{part.Id}", part);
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
}
