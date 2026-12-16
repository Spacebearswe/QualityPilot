using System.Security.Cryptography;
using System.Text;
using QualityPilot.Domain.Entities;

namespace QualityPilot.Infrastructure.Persistence;

/// <summary>Retained part details and independent file copies for one submission.</summary>
public sealed class StoredPartSnapshot
{
    private readonly List<StoredSnapshotAttachment> attachments = [];

    private StoredPartSnapshot() { }

    /// <summary>Captures a part and its loaded attachments for an existing submission identifier.</summary>
    /// <remarks>The caller must load every attachment and its blob consistently with the part; this constructor cannot detect omitted attachments.</remarks>
    public StoredPartSnapshot(Guid submissionId, ProductPart part, IEnumerable<Document> documents, IEnumerable<Picture> pictures, DateTime capturedAt)
    {
        ArgumentNullException.ThrowIfNull(part);
        ArgumentNullException.ThrowIfNull(documents);
        ArgumentNullException.ThrowIfNull(pictures);
        if (submissionId == Guid.Empty || part.Id <= 0)
        {
            throw new ArgumentException("A submission and an existing part are required.");
        }
        if (capturedAt == default || capturedAt.Kind != DateTimeKind.Utc)
        {
            throw new ArgumentException("A UTC capture time is required.", nameof(capturedAt));
        }

        Id = submissionId;
        PartId = part.Id;
        Name = part.Name;
        Description = part.Description;
        Manufacturer = part.Manufacturer;
        Designation = part.Designation;
        ApplicationDate = part.ApplicationDate;
        CapturedAt = capturedAt;
        foreach (var document in documents)
        {
            if (document.PartId != part.Id || document.Blob is null)
            {
                throw new ArgumentException("Every document must belong to the part and have loaded content.", nameof(documents));
            }
            attachments.Add(new StoredSnapshotAttachment(Id, "Document", document.Id, document.Name, document.Notes,
                document.ProductId, document.ReplaceDocumentId, document.ReplacedByDocumentId, document.CreatedAt,
                document.Blob.ContentType, document.Blob.OriginalBytes, document.Blob.ThumbnailBytes));
        }
        foreach (var picture in pictures)
        {
            if (picture.PartId != part.Id || picture.Blob is null)
            {
                throw new ArgumentException("Every picture must belong to the part and have loaded content.", nameof(pictures));
            }
            attachments.Add(new StoredSnapshotAttachment(Id, "Picture", picture.Id, picture.Name, picture.Notes,
                picture.ProductId, picture.ReplacePictureId, picture.ReplacedByPictureId, picture.CreatedAt,
                picture.Blob.ContentType, picture.Blob.OriginalBytes, picture.Blob.ThumbnailBytes));
        }
        if (attachments.GroupBy(item => (item.Kind, item.SourceId)).Any(group => group.Count() > 1))
        {
            throw new ArgumentException("An attachment cannot be captured more than once.");
        }
    }

    /// <summary>The submission and approval-sequence identifier.</summary>
    public Guid Id { get; private set; }
    /// <summary>The original part identifier, retained even if the part is deleted.</summary>
    public int PartId { get; private set; }
    /// <summary>The captured part name.</summary>
    public string Name { get; private set; } = string.Empty;
    /// <summary>The captured description.</summary>
    public string Description { get; private set; } = string.Empty;
    /// <summary>The captured manufacturer.</summary>
    public string Manufacturer { get; private set; } = string.Empty;
    /// <summary>The captured designation.</summary>
    public string Designation { get; private set; } = string.Empty;
    /// <summary>The captured application date.</summary>
    public DateTime ApplicationDate { get; private set; }
    /// <summary>The UTC snapshot capture time.</summary>
    public DateTime CapturedAt { get; private set; }
    /// <summary>Independent captured attachments.</summary>
    public IReadOnlyCollection<StoredSnapshotAttachment> Attachments => attachments.AsReadOnly();

    /// <summary>Computes the version-one content token independent of capture time and submission ID.</summary>
    /// <returns>A version-prefixed SHA-256 token for part metadata and all captured attachment metadata and bytes.</returns>
    public string GetContentToken()
    {
        using var hash = SHA256.Create();
        using var stream = new CryptoStream(Stream.Null, hash, CryptoStreamMode.Write);
        using var writer = new BinaryWriter(stream, Encoding.UTF8, leaveOpen: true);
        writer.Write("QualityPilot.PartContent.v1");
        writer.Write(PartId);
        writer.Write(Name);
        writer.Write(Description);
        writer.Write(Manufacturer);
        writer.Write(Designation);
        writer.Write(ApplicationDate.Ticks);
        writer.Write(attachments.Count);
        foreach (var item in attachments.OrderBy(item => item.Kind, StringComparer.Ordinal).ThenBy(item => item.SourceId))
        {
            writer.Write(item.Kind);
            writer.Write(item.SourceId);
            writer.Write(item.Name);
            writer.Write(item.Notes);
            writer.Write(item.ProductId.HasValue);
            if (item.ProductId.HasValue) writer.Write(item.ProductId.Value);
            writer.Write(item.ReplaceId);
            writer.Write(item.ReplacedById);
            writer.Write(item.CreatedAt.Ticks);
            writer.Write(item.ContentType);
            var original = item.GetOriginalBytes();
            var thumbnail = item.GetThumbnailBytes();
            writer.Write(original.Length);
            writer.Write(original);
            writer.Write(thumbnail.Length);
            writer.Write(thumbnail);
        }
        writer.Flush();
        stream.FlushFinalBlock();
        return "v1:" + Convert.ToHexString(hash.Hash!);
    }

    internal bool HasSameContent(StoredPartSnapshot other)
    {
        if (PartId != other.PartId || Name != other.Name || Description != other.Description ||
            Manufacturer != other.Manufacturer || Designation != other.Designation || ApplicationDate != other.ApplicationDate ||
            attachments.Count != other.attachments.Count)
        {
            return false;
        }
        var indexed = other.attachments.ToDictionary(item => (item.Kind, item.SourceId));
        return attachments.All(item => indexed.TryGetValue((item.Kind, item.SourceId), out var candidate) && item.HasSameContent(candidate));
    }
}

/// <summary>A retained attachment's metadata and copied content.</summary>
public sealed class StoredSnapshotAttachment
{
    private byte[] originalBytes = [];
    private byte[] thumbnailBytes = [];

    private StoredSnapshotAttachment() { }

    internal StoredSnapshotAttachment(Guid snapshotId, string kind, int sourceId, string name, string notes,
        int? productId, int replaceId, int replacedById, DateTime createdAt, string contentType,
        byte[] original, byte[] thumbnail)
    {
        if (sourceId <= 0 || string.IsNullOrWhiteSpace(name) || notes is null || string.IsNullOrWhiteSpace(contentType) ||
            original.Length == 0 || thumbnail.Length == 0)
        {
            throw new ArgumentException("A saved attachment with metadata and content is required.");
        }
        SnapshotId = snapshotId;
        Kind = kind;
        SourceId = sourceId;
        Name = name;
        Notes = notes;
        ProductId = productId;
        ReplaceId = replaceId;
        ReplacedById = replacedById;
        CreatedAt = createdAt;
        ContentType = contentType;
        originalBytes = original.ToArray();
        thumbnailBytes = thumbnail.ToArray();
    }

    /// <summary>The submission snapshot identifier.</summary>
    public Guid SnapshotId { get; private set; }
    /// <summary>Document or picture.</summary>
    public string Kind { get; private set; } = string.Empty;
    /// <summary>The original attachment identifier.</summary>
    public int SourceId { get; private set; }
    /// <summary>The captured attachment name.</summary>
    public string Name { get; private set; } = string.Empty;
    /// <summary>The captured notes.</summary>
    public string Notes { get; private set; } = string.Empty;
    /// <summary>The original associated product, when any.</summary>
    public int? ProductId { get; private set; }
    /// <summary>The original replacement reference.</summary>
    public int ReplaceId { get; private set; }
    /// <summary>The original replaced-by reference.</summary>
    public int ReplacedById { get; private set; }
    /// <summary>The original creation time.</summary>
    public DateTime CreatedAt { get; private set; }
    /// <summary>The original content type.</summary>
    public string ContentType { get; private set; } = string.Empty;
    /// <summary>Returns a copy of the captured original content.</summary>
    public byte[] GetOriginalBytes() => originalBytes.ToArray();
    /// <summary>Returns a copy of the captured thumbnail.</summary>
    public byte[] GetThumbnailBytes() => thumbnailBytes.ToArray();

    internal bool HasSameContent(StoredSnapshotAttachment other) =>
        Kind == other.Kind && SourceId == other.SourceId && Name == other.Name && Notes == other.Notes &&
        ProductId == other.ProductId && ReplaceId == other.ReplaceId && ReplacedById == other.ReplacedById &&
        CreatedAt == other.CreatedAt && ContentType == other.ContentType &&
        originalBytes.AsSpan().SequenceEqual(other.originalBytes) && thumbnailBytes.AsSpan().SequenceEqual(other.thumbnailBytes);
}
