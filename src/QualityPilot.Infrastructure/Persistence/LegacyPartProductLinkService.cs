using System.Data;
using Microsoft.EntityFrameworkCore;
using QualityPilot.Application.ProductParts;

namespace QualityPilot.Infrastructure.Persistence;

/// <summary>Controls the optional direct part-product link safeguard.</summary>
public sealed class LegacyPartProductLinkProtection
{
    /// <summary>Parses the opt-in setting, which defaults to disabled.</summary>
    /// <param name="setting">The configured boolean value.</param>
    public LegacyPartProductLinkProtection(string? setting)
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
            throw new InvalidOperationException("Workflow:ProtectLegacyPartProductLinks must be true or false.");
        }
    }

    /// <summary>Whether direct link changes are guarded.</summary>
    public bool IsEnabled { get; }
}

/// <summary>Outcome of a direct link or unlink operation.</summary>
public enum LegacyPartProductLinkResult
{
    /// <summary>The requested association state was reached.</summary>
    Completed,
    /// <summary>The part or product does not exist.</summary>
    NotFound,
    /// <summary>A submitted part cannot be unlinked.</summary>
    Submitted,
    /// <summary>The submitted content cannot be verified against its current snapshot.</summary>
    SnapshotMismatch,
    /// <summary>The part has an unresolved upload reservation.</summary>
    PendingUpload
}

/// <summary>Optionally guards direct part-product association requests.</summary>
/// <remarks>Product deletion has a separate opt-in guard; other service callers and direct SQL do not use this guard.</remarks>
public sealed class LegacyPartProductLinkService(
    DbContextOptions<ApplicationDbContext> options,
    ProductPartService parts,
    LegacyPartProductLinkProtection protection,
    UploadReservationCoordination? coordination = null,
    AuditedCorrectionVerification? corrections = null)
{
    /// <summary>Links or unlinks a part, holding the shared part lock when a safeguard is enabled.</summary>
    /// <param name="partId">The part identifier.</param>
    /// <param name="productId">The product identifier.</param>
    /// <param name="link">True to link; false to unlink.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The association outcome.</returns>
    public async Task<LegacyPartProductLinkResult> ChangeAsync(int partId, int productId, bool link, CancellationToken cancellationToken)
    {
        if (!protection.IsEnabled && coordination?.IsEnabled != true)
        {
            var found = link
                ? await parts.LinkProductAsync(partId, productId, cancellationToken)
                : await parts.UnlinkProductAsync(partId, productId, cancellationToken);
            return found ? LegacyPartProductLinkResult.Completed : LegacyPartProductLinkResult.NotFound;
        }

        await using var strategyContext = new ApplicationDbContext(options);
        var strategy = strategyContext.Database.CreateExecutionStrategy();
        return await strategy.ExecuteAsync(async () =>
        {
            await using var db = new ApplicationDbContext(options);
            await using var transaction = await db.Database.BeginTransactionAsync(IsolationLevel.Serializable, cancellationToken);
            var part = await PartTransactionLock.TryAcquireAsync(db, partId, cancellationToken);
            if (part is null)
            {
                await transaction.CommitAsync(cancellationToken);
                return LegacyPartProductLinkResult.NotFound;
            }
            var product = await db.Products.SingleOrDefaultAsync(item => item.Id == productId, cancellationToken);
            if (product is null)
            {
                await transaction.CommitAsync(cancellationToken);
                return LegacyPartProductLinkResult.NotFound;
            }
            if (protection.IsEnabled)
            {
                var submissions = await db.ApprovalSequences.AsNoTracking()
                    .Where(sequence => sequence.PartId == partId)
                    .Select(sequence => new { sequence.Id, sequence.IsCurrent }).ToListAsync(cancellationToken);
                if (submissions.Count > 0)
                {
                    if (!link) return LegacyPartProductLinkResult.Submitted;
                    var current = submissions.Where(sequence => sequence.IsCurrent).ToList();
                    if (current.Count != 1 ||
                        !await PartSnapshotVerifier.MatchesAsync(db, partId, current[0].Id, part, cancellationToken, corrections))
                        return LegacyPartProductLinkResult.SnapshotMismatch;
                }
            }
            if (coordination?.IsEnabled == true && await db.PartUploadReservations.AnyAsync(
                item => item.PartId == partId && !item.IsCancelled && item.AttachmentId == null, cancellationToken))
            {
                await transaction.CommitAsync(cancellationToken);
                return LegacyPartProductLinkResult.PendingUpload;
            }

            db.ProductParts.Attach(part);
            await db.Entry(part).Collection(item => item.Products).LoadAsync(cancellationToken);
            var existing = part.Products.FirstOrDefault(item => item.Id == productId);
            if (link && existing is null)
            {
                part.Products.Add(product);
            }
            else if (!link && existing is not null)
            {
                part.Products.Remove(existing);
            }
            await db.SaveChangesAsync(cancellationToken);
            await transaction.CommitAsync(cancellationToken);
            return LegacyPartProductLinkResult.Completed;
        });
    }
}
