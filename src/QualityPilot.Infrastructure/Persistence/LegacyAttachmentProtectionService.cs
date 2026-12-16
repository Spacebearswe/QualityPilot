using System.Data;
using Microsoft.EntityFrameworkCore;
using QualityPilot.Domain.Entities;

namespace QualityPilot.Infrastructure.Persistence;

/// <summary>Controls the optional legacy attachment mutation safeguard.</summary>
public sealed class LegacyAttachmentProtection
{
    /// <summary>Parses the opt-in setting, defaulting to disabled.</summary>
    /// <param name="setting">The configured boolean value.</param>
    public LegacyAttachmentProtection(string? setting)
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
            throw new InvalidOperationException("Workflow:ProtectLegacyAttachments must be true or false.");
        }
    }

    /// <summary>Whether attachment mutations are guarded.</summary>
    public bool IsEnabled { get; }
}

/// <summary>Outcome of a legacy attachment mutation.</summary>
public enum LegacyAttachmentResult
{
    /// <summary>The mutation was completed or no mutation was needed.</summary>
    Completed,
    /// <summary>The attachment or owner was not found.</summary>
    NotFound,
    /// <summary>The current or target part has a submission.</summary>
    Submitted,
    /// <summary>The attachment owner changed after the caller read it.</summary>
    OwnerChanged,
    /// <summary>A current or target part has an unresolved upload reservation.</summary>
    PendingUpload
}

/// <summary>Guards legacy picture and document mutations using the shared part-row lock.</summary>
/// <remarks>This does not replace the workflow's future attachment draft or snapshot model.</remarks>
public sealed class LegacyAttachmentProtectionService(
    DbContextOptions<ApplicationDbContext> options,
    LegacyAttachmentProtection protection,
    UploadReservationCoordination? coordination = null)
{
    private bool UseGuard => protection.IsEnabled || coordination?.IsEnabled == true;

    /// <summary>Creates a picture in an unsubmitted or standalone owner context.</summary>
    public async Task<LegacyAttachmentResult> CreatePictureAsync(Picture picture, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(picture);
        if (!UseGuard)
        {
            await using var db = new ApplicationDbContext(options);
            db.Pictures.Add(picture);
            await db.SaveChangesAsync(cancellationToken);
            return LegacyAttachmentResult.Completed;
        }
        return await MutateAsync(picture.PartId, null, async db =>
        {
            db.Pictures.Add(picture);
            await db.SaveChangesAsync(cancellationToken);
        }, cancellationToken);
    }

    /// <summary>Creates a document in an unsubmitted or standalone owner context.</summary>
    public async Task<LegacyAttachmentResult> CreateDocumentAsync(Document document, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(document);
        if (!UseGuard)
        {
            await using var db = new ApplicationDbContext(options);
            db.Documents.Add(document);
            await db.SaveChangesAsync(cancellationToken);
            return LegacyAttachmentResult.Completed;
        }
        return await MutateAsync(document.PartId, null, async db =>
        {
            db.Documents.Add(document);
            await db.SaveChangesAsync(cancellationToken);
        }, cancellationToken);
    }

    /// <summary>Updates a picture, including reassociation, while preserving submitted state.</summary>
    public async Task<LegacyAttachmentResult> UpdatePictureAsync(int id, string name, string notes,
        int? currentPartId, int? targetPartId, int? productId, CancellationToken cancellationToken)
    {
        if (!UseGuard)
        {
            await using var db = new ApplicationDbContext(options);
            var picture = await db.Pictures.FindAsync([id], cancellationToken);
            if (picture is null) return LegacyAttachmentResult.NotFound;
            picture.UpdateName(name);
            picture.UpdateNotes(notes);
            picture.AssignToPart(targetPartId);
            picture.AssignToProduct(productId);
            await db.SaveChangesAsync(cancellationToken);
            return LegacyAttachmentResult.Completed;
        }
        return await MutateAsync(currentPartId, targetPartId, async db =>
        {
            var picture = await db.Pictures.FindAsync([id], cancellationToken);
            if (picture is null)
            {
                throw new AttachmentNotFoundException();
            }
            if (picture.PartId != currentPartId)
                throw new AttachmentOwnerChangedException();
            picture.UpdateName(name);
            picture.UpdateNotes(notes);
            picture.AssignToPart(targetPartId);
            picture.AssignToProduct(productId);
            await db.SaveChangesAsync(cancellationToken);
        }, cancellationToken);
    }

    /// <summary>Updates a document, including reassociation, while preserving submitted state.</summary>
    public async Task<LegacyAttachmentResult> UpdateDocumentAsync(int id, string name, string notes,
        int? currentPartId, int? targetPartId, int? productId, CancellationToken cancellationToken)
    {
        if (!UseGuard)
        {
            await using var db = new ApplicationDbContext(options);
            var document = await db.Documents.FindAsync([id], cancellationToken);
            if (document is null) return LegacyAttachmentResult.NotFound;
            document.UpdateName(name);
            document.UpdateNotes(notes);
            document.AssignToPart(targetPartId);
            document.AssignToProduct(productId);
            await db.SaveChangesAsync(cancellationToken);
            return LegacyAttachmentResult.Completed;
        }
        return await MutateAsync(currentPartId, targetPartId, async db =>
        {
            var document = await db.Documents.FindAsync([id], cancellationToken);
            if (document is null)
            {
                throw new AttachmentNotFoundException();
            }
            if (document.PartId != currentPartId)
                throw new AttachmentOwnerChangedException();
            document.UpdateName(name);
            document.UpdateNotes(notes);
            document.AssignToPart(targetPartId);
            document.AssignToProduct(productId);
            await db.SaveChangesAsync(cancellationToken);
        }, cancellationToken);
    }

    /// <summary>Deletes a picture attached to a part, or a standalone picture.</summary>
    public async Task<LegacyAttachmentResult> DeletePictureAsync(int id, int? partId, CancellationToken cancellationToken)
    {
        if (!UseGuard)
        {
            await using var db = new ApplicationDbContext(options);
            var picture = await db.Pictures.FindAsync([id], cancellationToken);
            if (picture is null) return LegacyAttachmentResult.NotFound;
            db.Pictures.Remove(picture);
            await db.SaveChangesAsync(cancellationToken);
            return LegacyAttachmentResult.Completed;
        }
        return await MutateAsync(partId, null, async db =>
        {
            var picture = await db.Pictures.FindAsync([id], cancellationToken);
            if (picture is null)
            {
                throw new AttachmentNotFoundException();
            }
            if (picture.PartId != partId)
                throw new AttachmentOwnerChangedException();
            db.Pictures.Remove(picture);
            await db.SaveChangesAsync(cancellationToken);
        }, cancellationToken);
    }

    /// <summary>Deletes a document attached to a part, or a standalone document.</summary>
    public async Task<LegacyAttachmentResult> DeleteDocumentAsync(int id, int? partId, CancellationToken cancellationToken)
    {
        if (!UseGuard)
        {
            await using var db = new ApplicationDbContext(options);
            var document = await db.Documents.FindAsync([id], cancellationToken);
            if (document is null) return LegacyAttachmentResult.NotFound;
            db.Documents.Remove(document);
            await db.SaveChangesAsync(cancellationToken);
            return LegacyAttachmentResult.Completed;
        }
        return await MutateAsync(partId, null, async db =>
        {
            var document = await db.Documents.FindAsync([id], cancellationToken);
            if (document is null)
            {
                throw new AttachmentNotFoundException();
            }
            if (document.PartId != partId)
                throw new AttachmentOwnerChangedException();
            db.Documents.Remove(document);
            await db.SaveChangesAsync(cancellationToken);
        }, cancellationToken);
    }

    private async Task<LegacyAttachmentResult> MutateAsync(int? currentPartId, int? targetPartId,
        Func<ApplicationDbContext, Task> mutation, CancellationToken cancellationToken)
    {
        await using var strategyContext = new ApplicationDbContext(options);
        var strategy = strategyContext.Database.CreateExecutionStrategy();
        try
        {
            return await strategy.ExecuteAsync(async () =>
            {
                await using var db = new ApplicationDbContext(options);
                await using var transaction = await db.Database.BeginTransactionAsync(IsolationLevel.Serializable, cancellationToken);
                foreach (var partId in new[] { currentPartId, targetPartId }.Where(id => id.HasValue).Select(id => id!.Value).Distinct().OrderBy(id => id))
                {
                    if (await PartTransactionLock.TryAcquireAsync(db, partId, cancellationToken) is null)
                    {
                        await transaction.CommitAsync(cancellationToken);
                        return LegacyAttachmentResult.NotFound;
                    }
                    if (protection.IsEnabled && await db.ApprovalSequences.AnyAsync(sequence => sequence.PartId == partId, cancellationToken))
                    {
                        await transaction.CommitAsync(cancellationToken);
                        return LegacyAttachmentResult.Submitted;
                    }
                    if (coordination?.IsEnabled == true && await db.PartUploadReservations.AnyAsync(
                        item => item.PartId == partId && !item.IsCancelled && item.AttachmentId == null, cancellationToken))
                    {
                        await transaction.CommitAsync(cancellationToken);
                        return LegacyAttachmentResult.PendingUpload;
                    }
                }
                try
                {
                    await mutation(db);
                }
                catch (AttachmentNotFoundException)
                {
                    await transaction.CommitAsync(cancellationToken);
                    return LegacyAttachmentResult.NotFound;
                }
                catch (AttachmentOwnerChangedException)
                {
                    await transaction.RollbackAsync(cancellationToken);
                    return LegacyAttachmentResult.OwnerChanged;
                }
                await transaction.CommitAsync(cancellationToken);
                return LegacyAttachmentResult.Completed;
            });
        }
        catch (DbUpdateException exception) when (exception.InnerException is not null)
        {
            throw new InvalidOperationException("The attachment mutation failed before commit.", exception);
        }
    }

    private sealed class AttachmentNotFoundException : Exception;
    private sealed class AttachmentOwnerChangedException : Exception;
}
