using System.Data;
using System.Security.Cryptography;
using System.Text;
using Microsoft.EntityFrameworkCore;
using QualityPilot.Application.Approvals;
using QualityPilot.Domain.Entities;

namespace QualityPilot.Infrastructure.Persistence;

/// <summary>Atomically stores a reserved part attachment and its completion record.</summary>
/// <remarks>Internal workflow foundation; legacy upload endpoints do not use this service. Creation timestamps are assigned by the caller and excluded from replay identity.</remarks>
public sealed class PartReservedUploadService(DbContextOptions<ApplicationDbContext> options)
{
    /// <summary>Stores a reserved document or returns the identifier of an identical completed upload.</summary>
    /// <param name="partId">The saved part identifier.</param>
    /// <param name="id">The reservation identifier.</param>
    /// <param name="document">The processed document and blob.</param>
    /// <param name="actor">The authenticated reservation owner.</param>
    /// <param name="roles">The authenticated user's roles.</param>
    /// <param name="cancellationToken">Cancels the database operation.</param>
    /// <returns>The created document identifier, including on an identical replay.</returns>
    public Task<int> CompleteDocumentAsync(int partId, Guid id, Document document, ApprovalActor actor,
        IEnumerable<string> roles, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(document);
        PartUploadReservationService.ValidateRequest(partId, id, "Document", actor, roles);
        var blob = document.Blob ?? throw new ArgumentException("Document content is required.", nameof(document));
        var content = new UploadContent("Document", document.Id, document.PartId, document.ProductId, document.Name, document.Notes,
            document.ReplaceDocumentId, document.ReplacedByDocumentId, document.CreatedAt, blob.ContentType, blob.OriginalBytes, blob.ThumbnailBytes);
        return CompleteAsync(partId, id, content, actor, cancellationToken);
    }

    /// <summary>Stores a reserved picture or returns the identifier of an identical completed upload.</summary>
    /// <param name="partId">The saved part identifier.</param>
    /// <param name="id">The reservation identifier.</param>
    /// <param name="picture">The processed picture and blob.</param>
    /// <param name="actor">The authenticated reservation owner.</param>
    /// <param name="roles">The authenticated user's roles.</param>
    /// <param name="cancellationToken">Cancels the database operation.</param>
    /// <returns>The created picture identifier, including on an identical replay.</returns>
    public Task<int> CompletePictureAsync(int partId, Guid id, Picture picture, ApprovalActor actor,
        IEnumerable<string> roles, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(picture);
        PartUploadReservationService.ValidateRequest(partId, id, "Picture", actor, roles);
        var blob = picture.Blob ?? throw new ArgumentException("Picture content is required.", nameof(picture));
        var content = new UploadContent("Picture", picture.Id, picture.PartId, picture.ProductId, picture.Name, picture.Notes,
            picture.ReplacePictureId, picture.ReplacedByPictureId, picture.CreatedAt, blob.ContentType, blob.OriginalBytes, blob.ThumbnailBytes);
        return CompleteAsync(partId, id, content, actor, cancellationToken);
    }

    private async Task<int> CompleteAsync(int partId, Guid id, UploadContent content, ApprovalActor actor, CancellationToken cancellationToken)
    {
        content.Validate(partId);
        var fingerprint = content.Fingerprint();
        await using var strategyContext = new ApplicationDbContext(options);
        var strategy = strategyContext.Database.CreateExecutionStrategy();
        return await strategy.ExecuteAsync(async () =>
        {
            await using var db = new ApplicationDbContext(options);
            await using var transaction = await db.Database.BeginTransactionAsync(IsolationLevel.Serializable, cancellationToken);
            await PartTransactionLock.AcquireAsync(db, partId, cancellationToken);
            var reservation = await db.PartUploadReservations.SingleOrDefaultAsync(item => item.Id == id, cancellationToken)
                ?? throw new KeyNotFoundException("The upload reservation does not exist.");
            PartUploadReservationService.ValidateOwner(reservation, partId, content.Kind, actor);
            if (reservation.IsCancelled) throw new UploadReservationConflictException("The upload reservation was cancelled.");
            if (reservation.AttachmentId is int existingId)
            {
                if (!string.Equals(reservation.ContentFingerprint, fingerprint, StringComparison.Ordinal))
                    throw new UploadReservationConflictException("The upload content conflicts with the completed reservation.");
                await transaction.CommitAsync(cancellationToken);
                return existingId;
            }
            if (await db.ApprovalSequences.AnyAsync(item => item.PartId == partId, cancellationToken))
                throw new UploadReservationConflictException("Attachments cannot be added to submitted parts.");

            var attachmentId = await content.AddAsync(db, cancellationToken);
            reservation.Complete(attachmentId, fingerprint);
            await db.SaveChangesAsync(cancellationToken);
            await transaction.CommitAsync(cancellationToken);
            return attachmentId;
        });
    }

    private sealed class UploadContent
    {
        private readonly int sourceId;
        private readonly int? partId;
        private readonly int? productId;
        private readonly string name;
        private readonly string notes;
        private readonly int replaceId;
        private readonly int replacedById;
        private readonly DateTime createdAt;
        private readonly string contentType;
        private readonly byte[] original;
        private readonly byte[] thumbnail;

        internal UploadContent(string kind, int sourceId, int? partId, int? productId, string name, string notes,
            int replaceId, int replacedById, DateTime createdAt, string contentType, byte[] original, byte[] thumbnail)
        {
            Kind = kind;
            this.sourceId = sourceId;
            this.partId = partId;
            this.productId = productId;
            this.name = name;
            this.notes = notes;
            this.replaceId = replaceId;
            this.replacedById = replacedById;
            this.createdAt = createdAt;
            this.contentType = contentType;
            this.original = original.ToArray();
            this.thumbnail = thumbnail.ToArray();
        }

        internal string Kind { get; }

        internal void Validate(int expectedPartId)
        {
            if (sourceId != 0 || partId != expectedPartId || productId is <= 0 || replaceId < 0 || replacedById < 0 ||
                string.IsNullOrWhiteSpace(name) || name.Length > 200 || notes is null || notes.Length > 2000 ||
                string.IsNullOrWhiteSpace(contentType) || contentType.Length > 200 || original.Length == 0 || thumbnail.Length == 0)
                throw new ArgumentException("The processed attachment is invalid or does not belong to the reserved part.");
        }

        internal string Fingerprint()
        {
            using var hash = SHA256.Create();
            using var stream = new CryptoStream(Stream.Null, hash, CryptoStreamMode.Write);
            using var writer = new BinaryWriter(stream, Encoding.UTF8, leaveOpen: true);
            writer.Write("part-upload-v1");
            writer.Write(Kind);
            writer.Write(partId!.Value);
            writer.Write(productId.HasValue);
            if (productId.HasValue) writer.Write(productId.Value);
            writer.Write(name);
            writer.Write(notes);
            writer.Write(replaceId);
            writer.Write(replacedById);
            writer.Write(contentType);
            writer.Write(original.Length);
            writer.Write(original);
            writer.Write(thumbnail.Length);
            writer.Write(thumbnail);
            writer.Flush();
            stream.FlushFinalBlock();
            return "v1:" + Convert.ToHexString(hash.Hash!);
        }

        internal async Task<int> AddAsync(ApplicationDbContext db, CancellationToken cancellationToken)
        {
            if (Kind == "Document")
            {
                var document = new Document(name, createdAt, notes, partId, replaceId, replacedById, productId);
                document.SetBlob(new DocumentBlob(original, thumbnail, contentType));
                db.Documents.Add(document);
                await db.SaveChangesAsync(cancellationToken);
                return document.Id;
            }
            var picture = new Picture(name, createdAt, notes, partId, replaceId, replacedById, productId);
            picture.SetBlob(new PictureBlob(original, thumbnail, contentType));
            db.Pictures.Add(picture);
            await db.SaveChangesAsync(cancellationToken);
            return picture.Id;
        }
    }
}
