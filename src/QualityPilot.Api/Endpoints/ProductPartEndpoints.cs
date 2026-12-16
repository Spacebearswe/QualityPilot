using QualityPilot.Application.ProductParts;
using QualityPilot.Infrastructure.Persistence;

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

        group.MapPut("/{id:int}", async (int id, ProductPartDetails details, LegacyPartMetadataService service, CancellationToken ct) =>
        {
            try
            {
                return await service.UpdateAsync(id, details, ct) switch
                {
                    LegacyPartMetadataResult.Updated => Results.NoContent(),
                    LegacyPartMetadataResult.NotFound => Results.NotFound(),
                    LegacyPartMetadataResult.Submitted => Results.Conflict(new { message = "Submitted part metadata cannot be changed through the legacy API." }),
                    LegacyPartMetadataResult.PendingUpload => Results.Conflict(new { message = "The part has an unresolved upload reservation." }),
                    _ => throw new InvalidOperationException("Unknown metadata update result.")
                };
            }
            catch (ArgumentException ex)
            {
                return Results.BadRequest(new { message = ex.Message });
            }
        });

        group.MapDelete("/{id:int}", async (int id, LegacyPartDeletionService service, CancellationToken ct) =>
            await service.DeleteAsync(id, ct) switch
            {
                LegacyPartDeletionResult.Deleted => Results.NoContent(),
                LegacyPartDeletionResult.NotFound => Results.NotFound(),
                LegacyPartDeletionResult.Submitted => Results.Conflict(new { message = "Submitted parts cannot be deleted through the legacy API." }),
                LegacyPartDeletionResult.PendingUpload => Results.Conflict(new { message = "The part has an unresolved upload reservation." }),
                _ => throw new InvalidOperationException("Unknown part deletion result.")
            });

        group.MapGet("/{id:int}/products", async (int id, ProductPartService service, CancellationToken ct) =>
            await service.GetProductsAsync(id, ct) is { } products ? Results.Ok(products) : Results.NotFound());

        group.MapPut("/{id:int}/products/{productId:int}", async (int id, int productId, LegacyPartProductLinkService service, CancellationToken ct) =>
            ToLinkResponse(await service.ChangeAsync(id, productId, true, ct)));

        group.MapDelete("/{id:int}/products/{productId:int}", async (int id, int productId, LegacyPartProductLinkService service, CancellationToken ct) =>
            ToLinkResponse(await service.ChangeAsync(id, productId, false, ct)));
    }

    private static IResult ToLinkResponse(LegacyPartProductLinkResult result) => result switch
    {
        LegacyPartProductLinkResult.Completed => Results.NoContent(),
        LegacyPartProductLinkResult.NotFound => Results.NotFound(),
        LegacyPartProductLinkResult.Submitted => Results.Conflict(new { message = "Submitted parts cannot be unlinked through the legacy API." }),
        LegacyPartProductLinkResult.SnapshotMismatch => Results.Conflict(new { message = "The current submitted content cannot be verified. Reconcile the part before reusing its approvals." }),
        LegacyPartProductLinkResult.PendingUpload => Results.Conflict(new { message = "The part has an unresolved upload reservation." }),
        _ => throw new InvalidOperationException("Unknown part-product link result.")
    };
}
