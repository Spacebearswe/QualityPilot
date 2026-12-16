using System.Data;
using Microsoft.EntityFrameworkCore;
using QualityPilot.Domain.Entities;

namespace QualityPilot.Infrastructure.Persistence;

/// <summary>Creates an independent, unsubmitted copy of a part and its current attachments.</summary>
public sealed class PartCopyService(DbContextOptions<ApplicationDbContext> options, TimeProvider timeProvider)
{
    /// <summary>Copies a part to a product atomically without copying approvals or historical attachments.</summary>
    /// <param name="sourcePartId">The source part identifier.</param>
    /// <param name="productId">The destination product identifier.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The new part, or null if the source or product does not exist.</returns>
    public async Task<ProductPart?> CopyAsync(int sourcePartId, int productId, CancellationToken cancellationToken)
    {
        var attempted = false;
        await using var strategyContext = new ApplicationDbContext(options);
        var strategy = strategyContext.Database.CreateExecutionStrategy();
        return await strategy.ExecuteAsync(async () =>
        {
            if (attempted)
                throw new InvalidOperationException("The copy outcome is uncertain. Refresh and inspect the product's parts before trying again; the earlier request may still have succeeded.");
            await using var db = new ApplicationDbContext(options);
            await using var transaction = await db.Database.BeginTransactionAsync(IsolationLevel.Serializable, cancellationToken);
            var source = await PartTransactionLock.TryAcquireAsync(db, sourcePartId, cancellationToken);
            var product = await db.Products.SingleOrDefaultAsync(item => item.Id == productId, cancellationToken);
            if (source is null || product is null) return null;
            var documents = await db.Documents.AsNoTracking().Include(item => item.Blob)
                .Where(item => item.PartId == sourcePartId && item.ReplacedByDocumentId == 0).ToListAsync(cancellationToken);
            var pictures = await db.Pictures.AsNoTracking().Include(item => item.Blob)
                .Where(item => item.PartId == sourcePartId && item.ReplacedByPictureId == 0).ToListAsync(cancellationToken);
            if (documents.Any(item => item.Blob is null) || pictures.Any(item => item.Blob is null))
                throw new InvalidOperationException("A source attachment has no content and cannot be copied.");
            var copy = new ProductPart(source.Name, source.Description, source.Manufacturer, source.Designation, source.ApplicationDate);
            copy.Products.Add(product);
            db.ProductParts.Add(copy);
            attempted = true;
            await db.SaveChangesAsync(cancellationToken);
            var createdAt = timeProvider.GetUtcNow().UtcDateTime;
            foreach (var sourceDocument in documents)
            {
                var blob = sourceDocument.Blob!;
                var document = new Document(sourceDocument.Name, createdAt, sourceDocument.Notes, copy.Id, productId: productId);
                document.SetBlob(new DocumentBlob(blob.OriginalBytes.ToArray(), blob.ThumbnailBytes.ToArray(), blob.ContentType));
                db.Documents.Add(document);
            }
            foreach (var sourcePicture in pictures)
            {
                var blob = sourcePicture.Blob!;
                var picture = new Picture(sourcePicture.Name, createdAt, sourcePicture.Notes, copy.Id, productId: productId);
                picture.SetBlob(new PictureBlob(blob.OriginalBytes.ToArray(), blob.ThumbnailBytes.ToArray(), blob.ContentType));
                db.Pictures.Add(picture);
            }
            await db.SaveChangesAsync(cancellationToken);
            await transaction.CommitAsync(cancellationToken);
            return copy;
        });
    }
}
