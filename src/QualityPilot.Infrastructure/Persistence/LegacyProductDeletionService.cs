using System.Data;
using Microsoft.EntityFrameworkCore;
using QualityPilot.Application.Products;

namespace QualityPilot.Infrastructure.Persistence;

/// <summary>Controls the optional legacy product-deletion safeguard.</summary>
public sealed class LegacyProductDeletionProtection
{
    /// <summary>Parses the opt-in setting, defaulting to disabled.</summary>
    /// <param name="setting">The configured boolean value.</param>
    public LegacyProductDeletionProtection(string? setting)
    {
        if (setting is null)
        {
            IsEnabled = false;
        }
        else if (bool.TryParse(setting, out var enabled))
        {
            IsEnabled = enabled;
        }
        else
        {
            throw new InvalidOperationException("Workflow:ProtectLegacyProductDeletion must be true or false.");
        }
    }

    /// <summary>Whether the deletion safeguard is enabled.</summary>
    public bool IsEnabled { get; }
}

/// <summary>Outcome of a legacy product-deletion request.</summary>
public enum LegacyProductDeletionResult
{
    /// <summary>The product was deleted.</summary>
    Deleted,
    /// <summary>The product was not found.</summary>
    NotFound,
    /// <summary>Deletion would affect a submitted part.</summary>
    Submitted,
    /// <summary>Deletion would affect a part with an unresolved upload reservation.</summary>
    PendingUpload
}

/// <summary>Optionally guards product deletion against changes to submitted parts and pending uploads.</summary>
public sealed class LegacyProductDeletionService(
    DbContextOptions<ApplicationDbContext> options,
    ProductService products,
    LegacyProductDeletionProtection protection,
    UploadReservationCoordination? coordination = null)
{
    /// <summary>Deletes a product unless an enabled workflow safeguard prevents deletion.</summary>
    /// <param name="productId">The product identifier.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The deletion outcome.</returns>
    public async Task<LegacyProductDeletionResult> DeleteAsync(int productId, CancellationToken cancellationToken)
    {
        if (!protection.IsEnabled && coordination?.IsEnabled != true)
        {
            return await products.DeleteAsync(productId, cancellationToken)
                ? LegacyProductDeletionResult.Deleted : LegacyProductDeletionResult.NotFound;
        }

        var deletionAttempted = false;
        await using var strategyContext = new ApplicationDbContext(options);
        var strategy = strategyContext.Database.CreateExecutionStrategy();
        return await strategy.ExecuteAsync(async () =>
        {
            await using var db = new ApplicationDbContext(options);
            await using var transaction = await db.Database.BeginTransactionAsync(IsolationLevel.Serializable, cancellationToken);
            var product = await db.Products.SingleOrDefaultAsync(item => item.Id == productId, cancellationToken);
            if (product is null)
            {
                if (deletionAttempted)
                {
                    throw new InvalidOperationException("The deletion outcome is uncertain after a database retry. Reload the product before retrying.");
                }
                await transaction.CommitAsync(cancellationToken);
                return LegacyProductDeletionResult.NotFound;
            }

            // Serializable reads hold relationship and attachment ranges until deletion commits.
            var linkedParts = await db.ProductParts.Where(part => part.Products.Any(item => item.Id == productId))
                .Select(part => part.Id).ToListAsync(cancellationToken);
            var pictureParts = await db.Pictures.Where(item => item.ProductId == productId && item.PartId != null)
                .Select(item => item.PartId!.Value).ToListAsync(cancellationToken);
            var documentParts = await db.Documents.Where(item => item.ProductId == productId && item.PartId != null)
                .Select(item => item.PartId!.Value).ToListAsync(cancellationToken);
            var partIds = linkedParts.Concat(pictureParts).Concat(documentParts).Distinct().OrderBy(id => id);
            foreach (var partId in partIds)
            {
                if (await PartTransactionLock.TryAcquireAsync(db, partId, cancellationToken) is null)
                {
                    throw new InvalidOperationException("A product association refers to a missing part.");
                }
                if (protection.IsEnabled && await db.ApprovalSequences.AnyAsync(sequence => sequence.PartId == partId, cancellationToken))
                {
                    await transaction.CommitAsync(cancellationToken);
                    return LegacyProductDeletionResult.Submitted;
                }
                if (coordination?.IsEnabled == true && await db.PartUploadReservations.AnyAsync(
                    item => item.PartId == partId && !item.IsCancelled && item.AttachmentId == null, cancellationToken))
                {
                    await transaction.CommitAsync(cancellationToken);
                    return LegacyProductDeletionResult.PendingUpload;
                }
            }

            db.Products.Remove(product);
            deletionAttempted = true;
            await db.SaveChangesAsync(cancellationToken);
            await transaction.CommitAsync(cancellationToken);
            return LegacyProductDeletionResult.Deleted;
        });
    }
}
