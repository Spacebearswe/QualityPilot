using QualityPilot.Api.Services;
using QualityPilot.Application.ProductParts;
using QualityPilot.Application.Products;
using QualityPilot.Infrastructure.Persistence;

namespace QualityPilot.Api.Endpoints;

public static class ProductEndpoints
{
    public static void MapProductEndpoints(this IEndpointRouteBuilder routes)
    {
        var group = routes.MapGroup("/api/products");

        group.MapGet("/", async (ProductService service, CancellationToken ct) =>
            Results.Ok(await service.GetAllAsync(ct)));

        group.MapGet("/{id:int}", async (int id, ProductService service, CancellationToken ct) =>
            await service.GetAsync(id, ct) is { } product ? Results.Ok(product) : Results.NotFound());

        group.MapPost("/", async (ProductDetails details, ProductService service, CancellationToken ct) =>
        {
            try
            {
                var product = await service.CreateAsync(details, ct);
                return Results.Created($"/api/products/{product.Id}", product);
            }
            catch (ArgumentException ex)
            {
                return Results.BadRequest(new { message = ex.Message });
            }
        });

        group.MapPut("/{id:int}", async (int id, ProductDetails details, ProductService service, CancellationToken ct) =>
        {
            try
            {
                return await service.UpdateAsync(id, details, ct) ? Results.NoContent() : Results.NotFound();
            }
            catch (ArgumentException ex)
            {
                return Results.BadRequest(new { message = ex.Message });
            }
        });

        group.MapDelete("/{id:int}", async (int id, LegacyProductDeletionService service, CancellationToken ct) =>
            await service.DeleteAsync(id, ct) switch
            {
                LegacyProductDeletionResult.Deleted => Results.NoContent(),
                LegacyProductDeletionResult.NotFound => Results.NotFound(),
                LegacyProductDeletionResult.Submitted => Results.Conflict(new { message = "Products affecting submitted parts cannot be deleted through the legacy API." }),
                LegacyProductDeletionResult.PendingUpload => Results.Conflict(new { message = "The product affects a part with an unresolved upload reservation." }),
                _ => throw new InvalidOperationException("Unknown product deletion result.")
            });

        group.MapGet("/{productId:int}/parts", async (int productId, ProductPartService service, CancellationToken ct) =>
            await service.GetForProductAsync(productId, ct) is { } parts ? Results.Ok(parts) : Results.NotFound());

        group.MapGet("/{productId:int}/bill-of-materials.pdf", async (int productId, HttpContext context, BillOfMaterialsReportService reports, BillOfMaterialsPdfRenderer renderer, CancellationToken ct) =>
        {
            context.Response.Headers.CacheControl = "no-store";
            var report = await reports.GetAsync(productId, ct);
            return report is null ? Results.NotFound() : Results.File(renderer.Render(report), "application/pdf", $"bill-of-materials-{productId}.pdf");
        });

        group.MapPost("/{productId:int}/parts", async (int productId, ProductPartDetails details, ProductPartService service, CancellationToken ct) =>
        {
            try
            {
                var part = await service.CreateForProductAsync(productId, details, ct);
                return part is null ? Results.NotFound() : Results.Created($"/api/product-parts/{part.Id}", part);
            }
            catch (ArgumentException ex)
            {
                return Results.BadRequest(new { message = ex.Message });
            }
        });
    }
}
