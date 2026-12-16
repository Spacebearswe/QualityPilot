using System.Data;
using Microsoft.EntityFrameworkCore;
using QualityPilot.Application.ProductParts;

namespace QualityPilot.Infrastructure.Persistence;

/// <summary>Controls the optional legacy part-deletion safeguard.</summary>
public sealed class LegacyPartDeletionProtection
{
    /// <summary>Parses the opt-in setting, defaulting to disabled.</summary>
    /// <param name="setting">The configured boolean value.</param>
    public LegacyPartDeletionProtection(string? setting)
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
            throw new InvalidOperationException("Workflow:ProtectLegacyPartDeletion must be true or false.");
        }
    }

    /// <summary>Whether the deletion safeguard is enabled.</summary>
    public bool IsEnabled { get; }
}

/// <summary>Outcome of a legacy part-deletion request.</summary>
public enum LegacyPartDeletionResult
{
    /// <summary>The part was deleted.</summary>
    Deleted,
    /// <summary>The part did not exist.</summary>
    NotFound,
    /// <summary>The part has at least one submission.</summary>
    Submitted,
    /// <summary>The part has an unresolved upload reservation.</summary>
    PendingUpload
}

/// <summary>Optionally guards legacy part deletion against submissions and pending uploads.</summary>
/// <remarks>This service does not guard attachment, association or direct database changes.</remarks>
public sealed class LegacyPartDeletionService(
    DbContextOptions<ApplicationDbContext> options,
    ProductPartService parts,
    LegacyPartDeletionProtection protection,
    UploadReservationCoordination? coordination = null)
{
    /// <summary>Deletes a part unless an enabled workflow safeguard prevents deletion.</summary>
    /// <param name="partId">The part identifier.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The deletion outcome.</returns>
    public async Task<LegacyPartDeletionResult> DeleteAsync(int partId, CancellationToken cancellationToken)
    {
        if (!protection.IsEnabled && coordination?.IsEnabled != true)
        {
            return await parts.DeleteAsync(partId, cancellationToken)
                ? LegacyPartDeletionResult.Deleted : LegacyPartDeletionResult.NotFound;
        }

        var deletionAttempted = false;
        await using var strategyContext = new ApplicationDbContext(options);
        var strategy = strategyContext.Database.CreateExecutionStrategy();
        return await strategy.ExecuteAsync(async () =>
        {
            await using var db = new ApplicationDbContext(options);
            await using var transaction = await db.Database.BeginTransactionAsync(IsolationLevel.Serializable, cancellationToken);
            var part = await PartTransactionLock.TryAcquireAsync(db, partId, cancellationToken);
            if (part is null)
            {
                if (deletionAttempted)
                {
                    throw new InvalidOperationException("The deletion outcome is uncertain after a database retry. Reload the part before retrying.");
                }
                await transaction.CommitAsync(cancellationToken);
                return LegacyPartDeletionResult.NotFound;
            }
            if (protection.IsEnabled && await db.ApprovalSequences.AnyAsync(sequence => sequence.PartId == partId, cancellationToken))
            {
                await transaction.CommitAsync(cancellationToken);
                return LegacyPartDeletionResult.Submitted;
            }
            if (coordination?.IsEnabled == true && await db.PartUploadReservations.AnyAsync(
                item => item.PartId == partId && !item.IsCancelled && item.AttachmentId == null, cancellationToken))
            {
                await transaction.CommitAsync(cancellationToken);
                return LegacyPartDeletionResult.PendingUpload;
            }

            db.ProductParts.Remove(part);
            deletionAttempted = true;
            await db.SaveChangesAsync(cancellationToken);
            await transaction.CommitAsync(cancellationToken);
            return LegacyPartDeletionResult.Deleted;
        });
    }
}
