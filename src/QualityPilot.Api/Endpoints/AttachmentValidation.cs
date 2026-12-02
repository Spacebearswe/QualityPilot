using Microsoft.EntityFrameworkCore;
using QualityPilot.Infrastructure.Persistence;

namespace QualityPilot.Api.Endpoints;

internal static class AttachmentValidation
{
    public static string? ValidateMetadata(string? name, string? notes)
    {
        if (string.IsNullOrWhiteSpace(name) || name.Length > 200)
        {
            return "Name is required and must be at most 200 characters.";
        }

        if (notes is null || notes.Length > 2000)
        {
            return "Notes must not be null and must be at most 2000 characters.";
        }

        return null;
    }

    public static async Task<string?> ValidateOwnersAsync(ApplicationDbContext db, int? productId, int? partId, CancellationToken cancellationToken)
    {
        if (productId.HasValue && !await db.Products.AnyAsync(product => product.Id == productId, cancellationToken))
        {
            return "The specified product does not exist.";
        }

        if (partId.HasValue && !await db.ProductParts.AnyAsync(part => part.Id == partId, cancellationToken))
        {
            return "The specified product part does not exist.";
        }

        return null;
    }
}
