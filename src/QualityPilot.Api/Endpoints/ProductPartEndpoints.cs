using QualityPilot.Application.ProductParts;

namespace QualityPilot.Api.Endpoints;

/// <summary>Maps product part and product-part relationship endpoints.</summary>
public static class ProductPartEndpoints
{
    /// <summary>Registers the product part endpoints.</summary>
    public static void MapProductPartEndpoints(this IEndpointRouteBuilder routes)
    {
        var group = routes.MapGroup("/api/product-parts");

        group.MapGet("/", async (ProductPartService service, CancellationToken ct) =>
            Results.Ok(await service.GetAllAsync(ct)));

        group.MapGet("/{id:int}", async (int id, ProductPartService service, CancellationToken ct) =>
            await service.GetAsync(id, ct) is { } part ? Results.Ok(part) : Results.NotFound());

        group.MapPost("/", async (ProductPartDetails details, ProductPartService service, CancellationToken ct) =>
        {
            try
            {
                var part = await service.CreateAsync(details, ct);
                return Results.Created($"/api/product-parts/{part.Id}", part);
            }
            catch (ArgumentException ex)
            {
                return Results.BadRequest(new { message = ex.Message });
            }
        });

        group.MapPut("/{id:int}", async (int id, ProductPartDetails details, ProductPartService service, CancellationToken ct) =>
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

        group.MapDelete("/{id:int}", async (int id, ProductPartService service, CancellationToken ct) =>
            await service.DeleteAsync(id, ct) ? Results.NoContent() : Results.NotFound());

        group.MapGet("/{id:int}/products", async (int id, ProductPartService service, CancellationToken ct) =>
            await service.GetProductsAsync(id, ct) is { } products ? Results.Ok(products) : Results.NotFound());

        group.MapPut("/{id:int}/products/{productId:int}", async (int id, int productId, ProductPartService service, CancellationToken ct) =>
            await service.LinkProductAsync(id, productId, ct) ? Results.NoContent() : Results.NotFound());

        group.MapDelete("/{id:int}/products/{productId:int}", async (int id, int productId, ProductPartService service, CancellationToken ct) =>
            await service.UnlinkProductAsync(id, productId, ct) ? Results.NoContent() : Results.NotFound());
    }
}
