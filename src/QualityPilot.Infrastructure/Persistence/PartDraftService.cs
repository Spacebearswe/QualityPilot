using System.Data;
using Microsoft.EntityFrameworkCore;
using QualityPilot.Application.ProductParts;

namespace QualityPilot.Infrastructure.Persistence;

/// <summary>Saves and reads separate part drafts based on a submitted version.</summary>
/// <remarks>Not registered or exposed. Applying drafts and integration with existing mutation paths are not implemented.</remarks>
public sealed class PartDraftService(DbContextOptions<ApplicationDbContext> options)
{
    /// <summary>Reads a saved draft and its unchanged submitted baseline, including attachments.</summary>
    /// <param name="partId">The part whose draft should be read.</param>
    /// <param name="actorRoles">The roles obtained from a trusted caller.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The draft view, or null if no draft exists.</returns>
    public async Task<PartDraftView?> GetAsync(int partId, IEnumerable<string> actorRoles, CancellationToken cancellationToken)
    {
        if (partId <= 0) throw new ArgumentOutOfRangeException(nameof(partId));
        Authorize(actorRoles);

        await using var strategyContext = new ApplicationDbContext(options);
        var strategy = strategyContext.Database.CreateExecutionStrategy();
        return await strategy.ExecuteAsync(async () =>
        {
            await using var db = new ApplicationDbContext(options);
            await using var transaction = await db.Database.BeginTransactionAsync(IsolationLevel.Serializable, cancellationToken);
            var draft = await db.PartDrafts.AsNoTracking().SingleOrDefaultAsync(item => item.PartId == partId, cancellationToken);
            if (draft is null)
            {
                await transaction.CommitAsync(cancellationToken);
                return null;
            }
            var sequence = await db.ApprovalSequences.AsNoTracking()
                .SingleOrDefaultAsync(item => item.Id == draft.SubmissionId && item.PartId == partId, cancellationToken)
                ?? throw new InvalidOperationException("The draft's submitted approval sequence is missing.");
            var baseline = await db.PartSubmissionSnapshots.AsNoTracking().Include(item => item.Attachments)
                .SingleOrDefaultAsync(item => item.Id == draft.SubmissionId && item.PartId == partId, cancellationToken)
                ?? throw new InvalidOperationException("The draft's submitted snapshot is missing.");
            var additions = await db.PartDraftAttachments.AsNoTracking().Where(item => item.PartId == partId)
                .OrderBy(item => item.Id).ToListAsync(cancellationToken);
            var removals = await db.PartDraftAttachmentRemovals.AsNoTracking().Where(item => item.PartId == partId)
                .OrderBy(item => item.Kind).ThenBy(item => item.SourceId).ToListAsync(cancellationToken);
            var result = new PartDraftView(draft, sequence.IsCurrent, baseline, additions, removals);
            await transaction.CommitAsync(cancellationToken);
            return result;
        });
    }

    /// <summary>Saves a draft without modifying live part data, the submitted snapshot, approvals, or audit history.</summary>
    /// <param name="partId">The submitted part.</param>
    /// <param name="submissionId">The current submission on which the draft is based.</param>
    /// <param name="expectedDraftVersion">Null when creating a draft; otherwise the eight-byte draft rowversion.</param>
    /// <param name="details">The draft metadata.</param>
    /// <param name="actorRoles">The roles obtained from a trusted caller.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The new draft rowversion.</returns>
    public async Task<byte[]> SaveAsync(int partId, Guid submissionId, byte[]? expectedDraftVersion,
        ProductPartDetails details, IEnumerable<string> actorRoles, CancellationToken cancellationToken)
    {
        if (partId <= 0) throw new ArgumentOutOfRangeException(nameof(partId));
        if (submissionId == Guid.Empty) throw new ArgumentException("A submission identifier is required.", nameof(submissionId));
        if (expectedDraftVersion is not null && expectedDraftVersion.Length != 8)
            throw new ArgumentException("A SQL rowversion must contain eight bytes.", nameof(expectedDraftVersion));
        ArgumentNullException.ThrowIfNull(details);
        if (string.IsNullOrWhiteSpace(details.Name) || details.Name.Length > 200)
            throw new ArgumentException("Name is required and can be at most 200 characters.", nameof(details));
        Authorize(actorRoles);

        var version = expectedDraftVersion?.ToArray();
        var operationId = Guid.NewGuid();
        await using var strategyContext = new ApplicationDbContext(options);
        var strategy = strategyContext.Database.CreateExecutionStrategy();
        return await strategy.ExecuteAsync(async () =>
        {
            await using var db = new ApplicationDbContext(options);
            await using var transaction = await db.Database.BeginTransactionAsync(IsolationLevel.Serializable, cancellationToken);
            await PartTransactionLock.AcquireAsync(db, partId, cancellationToken);
            var draft = await db.PartDrafts.SingleOrDefaultAsync(item => item.PartId == partId, cancellationToken);
            if (draft is not null && draft.LastOperationId == operationId && draft.SubmissionId == submissionId)
            {
                await transaction.CommitAsync(cancellationToken);
                return draft.RowVersion.ToArray();
            }
            var current = await db.ApprovalSequences.AsNoTracking()
                .SingleOrDefaultAsync(item => item.Id == submissionId && item.PartId == partId && item.IsCurrent, cancellationToken)
                ?? throw new DbUpdateConcurrencyException("The submission is no longer current. Reload before saving a draft.");
            if (current.Restore().IsPartLocked)
                throw new InvalidOperationException("The part is locked; its separate draft cannot be changed.");
            if (!await db.PartSubmissionSnapshots.AnyAsync(item => item.Id == submissionId && item.PartId == partId, cancellationToken))
                throw new InvalidOperationException("The submitted snapshot is missing.");
            if (draft is null)
            {
                if (version is not null) throw new DbUpdateConcurrencyException("The draft no longer exists.");
                draft = new StoredPartDraft(partId, submissionId, details, operationId);
                db.PartDrafts.Add(draft);
            }
            else
            {
                if (draft.SubmissionId != submissionId || version is null || !draft.RowVersion.SequenceEqual(version))
                    throw new DbUpdateConcurrencyException("The draft or its submission changed. Reload before saving.");
                draft.Update(details, operationId);
            }
            await db.SaveChangesAsync(cancellationToken);
            var savedVersion = draft.RowVersion.ToArray();
            await transaction.CommitAsync(cancellationToken);
            return savedVersion;
        });
    }

    /// <summary>Adds a processed file to an existing draft without changing the submitted snapshot.</summary>
    /// <remarks>The trusted caller must validate and process the file before invoking this method.</remarks>
    /// <param name="partId">The submitted part.</param>
    /// <param name="submissionId">The current submission on which the draft is based.</param>
    /// <param name="expectedDraftVersion">The current eight-byte draft rowversion.</param>
    /// <param name="attachment">The processed draft attachment.</param>
    /// <param name="actorRoles">The roles obtained from a trusted caller.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The new shared draft rowversion.</returns>
    public async Task<byte[]> AddAttachmentAsync(int partId, Guid submissionId, byte[] expectedDraftVersion,
        StoredDraftAttachment attachment, IEnumerable<string> actorRoles, CancellationToken cancellationToken)
    {
        if (partId <= 0) throw new ArgumentOutOfRangeException(nameof(partId));
        if (submissionId == Guid.Empty) throw new ArgumentException("A submission identifier is required.", nameof(submissionId));
        ArgumentNullException.ThrowIfNull(expectedDraftVersion);
        if (expectedDraftVersion.Length != 8) throw new ArgumentException("A SQL rowversion must contain eight bytes.", nameof(expectedDraftVersion));
        ArgumentNullException.ThrowIfNull(attachment);
        Authorize(actorRoles);
        var version = expectedDraftVersion.ToArray();
        var addition = attachment.CopyForPart(partId);
        var operationId = Guid.NewGuid();
        await using var strategyContext = new ApplicationDbContext(options);
        var strategy = strategyContext.Database.CreateExecutionStrategy();
        return await strategy.ExecuteAsync(async () =>
        {
            await using var db = new ApplicationDbContext(options);
            await using var transaction = await db.Database.BeginTransactionAsync(IsolationLevel.Serializable, cancellationToken);
            await PartTransactionLock.AcquireAsync(db, partId, cancellationToken);
            var draft = await db.PartDrafts.SingleOrDefaultAsync(item => item.PartId == partId, cancellationToken)
                ?? throw new DbUpdateConcurrencyException("The draft no longer exists.");
            if (draft.LastOperationId == operationId && draft.SubmissionId == submissionId)
            {
                await transaction.CommitAsync(cancellationToken);
                return draft.RowVersion.ToArray();
            }
            await EnsureEditableAsync(db, draft, partId, submissionId, version, cancellationToken);
            if (await db.PartDraftAttachments.AnyAsync(item => item.PartId == partId && item.Id == addition.Id, cancellationToken))
                throw new InvalidOperationException("The draft already contains an attachment with this identifier.");
            db.PartDraftAttachments.Add(addition);
            draft.MarkOperation(operationId);
            await db.SaveChangesAsync(cancellationToken);
            var savedVersion = draft.RowVersion.ToArray();
            await transaction.CommitAsync(cancellationToken);
            return savedVersion;
        });
    }

    /// <summary>Updates the name and notes of an attachment added to a draft.</summary>
    /// <param name="partId">The submitted part.</param>
    /// <param name="submissionId">The current submission on which the draft is based.</param>
    /// <param name="expectedDraftVersion">The current eight-byte draft rowversion.</param>
    /// <param name="attachmentId">The identifier of the draft addition.</param>
    /// <param name="name">The new attachment name.</param>
    /// <param name="notes">The new attachment notes.</param>
    /// <param name="actorRoles">The roles obtained from a trusted caller.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The new shared draft rowversion.</returns>
    public async Task<byte[]> UpdateAttachmentMetadataAsync(int partId, Guid submissionId, byte[] expectedDraftVersion,
        Guid attachmentId, string name, string notes, IEnumerable<string> actorRoles, CancellationToken cancellationToken)
    {
        if (partId <= 0) throw new ArgumentOutOfRangeException(nameof(partId));
        if (submissionId == Guid.Empty) throw new ArgumentException("A submission identifier is required.", nameof(submissionId));
        ArgumentNullException.ThrowIfNull(expectedDraftVersion);
        if (expectedDraftVersion.Length != 8) throw new ArgumentException("A SQL rowversion must contain eight bytes.", nameof(expectedDraftVersion));
        if (attachmentId == Guid.Empty) throw new ArgumentException("An attachment identifier is required.", nameof(attachmentId));
        StoredDraftAttachment.ValidateMetadata(name, notes);
        Authorize(actorRoles);
        var version = expectedDraftVersion.ToArray();
        var operationId = Guid.NewGuid();
        await using var strategyContext = new ApplicationDbContext(options);
        var strategy = strategyContext.Database.CreateExecutionStrategy();
        return await strategy.ExecuteAsync(async () =>
        {
            await using var db = new ApplicationDbContext(options);
            await using var transaction = await db.Database.BeginTransactionAsync(IsolationLevel.Serializable, cancellationToken);
            await PartTransactionLock.AcquireAsync(db, partId, cancellationToken);
            var draft = await db.PartDrafts.SingleOrDefaultAsync(item => item.PartId == partId, cancellationToken)
                ?? throw new DbUpdateConcurrencyException("The draft no longer exists.");
            if (draft.LastOperationId == operationId && draft.SubmissionId == submissionId)
            {
                await transaction.CommitAsync(cancellationToken);
                return draft.RowVersion.ToArray();
            }
            await EnsureEditableAsync(db, draft, partId, submissionId, version, cancellationToken);
            var attachment = await db.PartDraftAttachments.SingleOrDefaultAsync(item => item.PartId == partId && item.Id == attachmentId, cancellationToken)
                ?? throw new DbUpdateConcurrencyException("The draft attachment no longer exists. Reload before saving.");
            attachment.UpdateMetadata(name, notes);
            draft.MarkOperation(operationId);
            await db.SaveChangesAsync(cancellationToken);
            var savedVersion = draft.RowVersion.ToArray();
            await transaction.CommitAsync(cancellationToken);
            return savedVersion;
        });
    }

    /// <summary>Replaces processed content of an attachment added to a draft.</summary>
    /// <remarks>The trusted caller must validate and process the replacement for the expected kind before invoking this method.</remarks>
    /// <param name="partId">The submitted part.</param>
    /// <param name="submissionId">The current submission on which the draft is based.</param>
    /// <param name="expectedDraftVersion">The current eight-byte draft rowversion.</param>
    /// <param name="attachmentId">The identifier of the draft addition.</param>
    /// <param name="expectedKind">Document or Picture, matching the processed replacement.</param>
    /// <param name="contentType">The processed content type.</param>
    /// <param name="original">The processed original bytes.</param>
    /// <param name="thumbnail">The processed thumbnail bytes.</param>
    /// <param name="actorRoles">The roles obtained from a trusted caller.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The new shared draft rowversion.</returns>
    public async Task<byte[]> ReplaceAttachmentContentAsync(int partId, Guid submissionId, byte[] expectedDraftVersion,
        Guid attachmentId, string expectedKind, string contentType, byte[] original, byte[] thumbnail,
        IEnumerable<string> actorRoles, CancellationToken cancellationToken)
    {
        if (partId <= 0) throw new ArgumentOutOfRangeException(nameof(partId));
        if (submissionId == Guid.Empty) throw new ArgumentException("A submission identifier is required.", nameof(submissionId));
        ArgumentNullException.ThrowIfNull(expectedDraftVersion);
        if (expectedDraftVersion.Length != 8) throw new ArgumentException("A SQL rowversion must contain eight bytes.", nameof(expectedDraftVersion));
        if (attachmentId == Guid.Empty) throw new ArgumentException("An attachment identifier is required.", nameof(attachmentId));
        if (expectedKind is not ("Document" or "Picture")) throw new ArgumentException("The attachment kind must be Document or Picture.", nameof(expectedKind));
        StoredDraftAttachment.ValidateContent(contentType, original, thumbnail);
        Authorize(actorRoles);
        var version = expectedDraftVersion.ToArray();
        var originalCopy = original.ToArray();
        var thumbnailCopy = thumbnail.ToArray();
        var operationId = Guid.NewGuid();
        await using var strategyContext = new ApplicationDbContext(options);
        var strategy = strategyContext.Database.CreateExecutionStrategy();
        return await strategy.ExecuteAsync(async () =>
        {
            await using var db = new ApplicationDbContext(options);
            await using var transaction = await db.Database.BeginTransactionAsync(IsolationLevel.Serializable, cancellationToken);
            await PartTransactionLock.AcquireAsync(db, partId, cancellationToken);
            var draft = await db.PartDrafts.SingleOrDefaultAsync(item => item.PartId == partId, cancellationToken)
                ?? throw new DbUpdateConcurrencyException("The draft no longer exists.");
            if (draft.LastOperationId == operationId && draft.SubmissionId == submissionId)
            {
                await transaction.CommitAsync(cancellationToken);
                return draft.RowVersion.ToArray();
            }
            await EnsureEditableAsync(db, draft, partId, submissionId, version, cancellationToken);
            var attachment = await db.PartDraftAttachments.SingleOrDefaultAsync(item => item.PartId == partId && item.Id == attachmentId, cancellationToken)
                ?? throw new DbUpdateConcurrencyException("The draft attachment no longer exists. Reload before saving.");
            if (attachment.Kind != expectedKind) throw new InvalidOperationException("The replacement was processed for a different attachment kind.");
            attachment.UpdateContent(contentType, originalCopy, thumbnailCopy);
            draft.MarkOperation(operationId);
            await db.SaveChangesAsync(cancellationToken);
            var savedVersion = draft.RowVersion.ToArray();
            await transaction.CommitAsync(cancellationToken);
            return savedVersion;
        });
    }

    /// <summary>Removes an attachment added to a draft without changing submitted or live attachments.</summary>
    /// <param name="partId">The submitted part.</param>
    /// <param name="submissionId">The current submission on which the draft is based.</param>
    /// <param name="expectedDraftVersion">The current eight-byte draft rowversion.</param>
    /// <param name="attachmentId">The identifier of the draft addition to remove.</param>
    /// <param name="actorRoles">The roles obtained from a trusted caller.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The new shared draft rowversion.</returns>
    public async Task<byte[]> RemoveAttachmentAsync(int partId, Guid submissionId, byte[] expectedDraftVersion,
        Guid attachmentId, IEnumerable<string> actorRoles, CancellationToken cancellationToken)
    {
        if (partId <= 0) throw new ArgumentOutOfRangeException(nameof(partId));
        if (submissionId == Guid.Empty) throw new ArgumentException("A submission identifier is required.", nameof(submissionId));
        ArgumentNullException.ThrowIfNull(expectedDraftVersion);
        if (expectedDraftVersion.Length != 8) throw new ArgumentException("A SQL rowversion must contain eight bytes.", nameof(expectedDraftVersion));
        if (attachmentId == Guid.Empty) throw new ArgumentException("An attachment identifier is required.", nameof(attachmentId));
        Authorize(actorRoles);
        var version = expectedDraftVersion.ToArray();
        var operationId = Guid.NewGuid();
        await using var strategyContext = new ApplicationDbContext(options);
        var strategy = strategyContext.Database.CreateExecutionStrategy();
        return await strategy.ExecuteAsync(async () =>
        {
            await using var db = new ApplicationDbContext(options);
            await using var transaction = await db.Database.BeginTransactionAsync(IsolationLevel.Serializable, cancellationToken);
            await PartTransactionLock.AcquireAsync(db, partId, cancellationToken);
            var draft = await db.PartDrafts.SingleOrDefaultAsync(item => item.PartId == partId, cancellationToken)
                ?? throw new DbUpdateConcurrencyException("The draft no longer exists.");
            if (draft.LastOperationId == operationId && draft.SubmissionId == submissionId)
            {
                await transaction.CommitAsync(cancellationToken);
                return draft.RowVersion.ToArray();
            }
            await EnsureEditableAsync(db, draft, partId, submissionId, version, cancellationToken);
            var deleted = await db.PartDraftAttachments.Where(item => item.PartId == partId && item.Id == attachmentId)
                .ExecuteDeleteAsync(cancellationToken);
            if (deleted != 1) throw new DbUpdateConcurrencyException("The draft attachment no longer exists. Reload before saving.");
            draft.MarkOperation(operationId);
            await db.SaveChangesAsync(cancellationToken);
            var savedVersion = draft.RowVersion.ToArray();
            await transaction.CommitAsync(cancellationToken);
            return savedVersion;
        });
    }

    /// <summary>Excludes or restores a submitted attachment in the separate draft.</summary>
    /// <param name="partId">The submitted part.</param>
    /// <param name="submissionId">The current submission on which the draft is based.</param>
    /// <param name="expectedDraftVersion">The current eight-byte draft rowversion.</param>
    /// <param name="kind">Document or Picture.</param>
    /// <param name="sourceId">The original attachment identifier within the specified kind.</param>
    /// <param name="removed">True to exclude the attachment; false to restore it.</param>
    /// <param name="actorRoles">The roles obtained from a trusted caller.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The new shared draft rowversion.</returns>
    public async Task<byte[]> SetBaselineAttachmentRemovedAsync(int partId, Guid submissionId, byte[] expectedDraftVersion,
        string kind, int sourceId, bool removed, IEnumerable<string> actorRoles, CancellationToken cancellationToken)
    {
        if (partId <= 0) throw new ArgumentOutOfRangeException(nameof(partId));
        if (submissionId == Guid.Empty) throw new ArgumentException("A submission identifier is required.", nameof(submissionId));
        ArgumentNullException.ThrowIfNull(expectedDraftVersion);
        if (expectedDraftVersion.Length != 8) throw new ArgumentException("A SQL rowversion must contain eight bytes.", nameof(expectedDraftVersion));
        if (kind is not ("Document" or "Picture")) throw new ArgumentException("The attachment kind must be Document or Picture.", nameof(kind));
        if (sourceId <= 0) throw new ArgumentOutOfRangeException(nameof(sourceId));
        Authorize(actorRoles);
        var version = expectedDraftVersion.ToArray();
        var operationId = Guid.NewGuid();
        await using var strategyContext = new ApplicationDbContext(options);
        var strategy = strategyContext.Database.CreateExecutionStrategy();
        return await strategy.ExecuteAsync(async () =>
        {
            await using var db = new ApplicationDbContext(options);
            await using var transaction = await db.Database.BeginTransactionAsync(IsolationLevel.Serializable, cancellationToken);
            await PartTransactionLock.AcquireAsync(db, partId, cancellationToken);
            var draft = await db.PartDrafts.SingleOrDefaultAsync(item => item.PartId == partId, cancellationToken)
                ?? throw new DbUpdateConcurrencyException("The draft no longer exists.");
            if (draft.LastOperationId == operationId && draft.SubmissionId == submissionId)
            {
                await transaction.CommitAsync(cancellationToken);
                return draft.RowVersion.ToArray();
            }
            await EnsureEditableAsync(db, draft, partId, submissionId, version, cancellationToken);
            if (!await db.Set<StoredSnapshotAttachment>().AnyAsync(item => item.SnapshotId == submissionId && item.Kind == kind && item.SourceId == sourceId, cancellationToken))
                throw new KeyNotFoundException("The attachment is not in the draft's submitted snapshot.");
            var marker = await db.PartDraftAttachmentRemovals.SingleOrDefaultAsync(
                item => item.PartId == partId && item.Kind == kind && item.SourceId == sourceId, cancellationToken);
            if (removed == (marker is not null))
                throw new DbUpdateConcurrencyException("The draft attachment removal state changed. Reload before saving.");
            if (removed) db.PartDraftAttachmentRemovals.Add(new StoredDraftAttachmentRemoval(partId, submissionId, kind, sourceId));
            else db.PartDraftAttachmentRemovals.Remove(marker!);
            draft.MarkOperation(operationId);
            await db.SaveChangesAsync(cancellationToken);
            var savedVersion = draft.RowVersion.ToArray();
            await transaction.CommitAsync(cancellationToken);
            return savedVersion;
        });
    }

    private static async Task EnsureEditableAsync(ApplicationDbContext db, StoredPartDraft draft, int partId,
        Guid submissionId, byte[] version, CancellationToken cancellationToken)
    {
        var current = await db.ApprovalSequences.AsNoTracking()
            .SingleOrDefaultAsync(item => item.Id == submissionId && item.PartId == partId && item.IsCurrent, cancellationToken)
            ?? throw new DbUpdateConcurrencyException("The submission is no longer current. Reload before saving a draft.");
        if (current.Restore().IsPartLocked) throw new InvalidOperationException("The part is locked; its separate draft cannot be changed.");
        if (draft.SubmissionId != submissionId || !draft.RowVersion.SequenceEqual(version))
            throw new DbUpdateConcurrencyException("The draft or its submission changed. Reload before saving.");
        if (!await db.PartSubmissionSnapshots.AnyAsync(item => item.Id == submissionId && item.PartId == partId, cancellationToken))
            throw new InvalidOperationException("The submitted snapshot is missing.");
    }

    private static void Authorize(IEnumerable<string> actorRoles)
    {
        ArgumentNullException.ThrowIfNull(actorRoles);
        if (!actorRoles.Any(role => string.Equals(role, "editor", StringComparison.OrdinalIgnoreCase) ||
                                    string.Equals(role, "admin", StringComparison.OrdinalIgnoreCase)))
            throw new UnauthorizedAccessException("Only editors and administrators can access a draft.");
    }
}
