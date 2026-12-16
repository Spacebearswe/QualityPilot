using System.Data;
using Microsoft.EntityFrameworkCore;
using QualityPilot.Application.ProductParts;

namespace QualityPilot.Infrastructure.Persistence;

/// <summary>Controls whether the legacy metadata endpoint checks submitted workflow state.</summary>
public sealed class LegacyPartMetadataProtection
{
    /// <summary>Parses the opt-in setting, which defaults to false when absent.</summary>
    /// <param name="setting">The configured boolean value.</param>
    public LegacyPartMetadataProtection(string? setting)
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
            throw new InvalidOperationException("Workflow:ProtectLegacyPartMetadata must be true or false.");
        }
    }

    /// <summary>Whether the guarded endpoint path is enabled.</summary>
    public bool IsEnabled { get; }
}

/// <summary>The outcome of an attempted legacy metadata update.</summary>
public enum LegacyPartMetadataResult
{
    /// <summary>The metadata was updated.</summary>
    Updated,
    /// <summary>The part does not exist.</summary>
    NotFound,
    /// <summary>The part has a submission and cannot be changed through this endpoint.</summary>
    Submitted,
    /// <summary>The part has an unresolved upload reservation.</summary>
    PendingUpload
}

/// <summary>Optionally guards legacy part metadata updates against submitted state and pending uploads.</summary>
/// <remarks>This protects only callers using this service, not attachments, deletion, product links or direct database writes.</remarks>
public sealed class LegacyPartMetadataService(
    DbContextOptions<ApplicationDbContext> options,
    ProductPartService parts,
    LegacyPartMetadataProtection protection,
    UploadReservationCoordination? coordination = null)
{
    /// <summary>Updates part metadata under the shared part lock when a safeguard is enabled.</summary>
    /// <param name="partId">The part identifier.</param>
    /// <param name="details">The proposed part metadata.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The update outcome.</returns>
    public async Task<LegacyPartMetadataResult> UpdateAsync(int partId, ProductPartDetails details, CancellationToken cancellationToken)
    {
        ProductPartService.Validate(details);
        if (!protection.IsEnabled && coordination?.IsEnabled != true)
        {
            return await parts.UpdateAsync(partId, details, cancellationToken)
                ? LegacyPartMetadataResult.Updated : LegacyPartMetadataResult.NotFound;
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
                return LegacyPartMetadataResult.NotFound;
            }
            if (protection.IsEnabled && await db.ApprovalSequences.AnyAsync(sequence => sequence.PartId == partId, cancellationToken))
            {
                await transaction.CommitAsync(cancellationToken);
                return LegacyPartMetadataResult.Submitted;
            }
            if (coordination?.IsEnabled == true && await db.PartUploadReservations.AnyAsync(
                item => item.PartId == partId && !item.IsCancelled && item.AttachmentId == null, cancellationToken))
            {
                await transaction.CommitAsync(cancellationToken);
                return LegacyPartMetadataResult.PendingUpload;
            }

            db.ProductParts.Attach(part);
            ProductPartService.ApplyMetadata(part, details);
            await db.SaveChangesAsync(cancellationToken);
            await transaction.CommitAsync(cancellationToken);
            return LegacyPartMetadataResult.Updated;
        });
    }
}
