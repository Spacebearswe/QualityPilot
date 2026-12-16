namespace QualityPilot.Infrastructure.Persistence;

/// <summary>A new attachment saved separately from the submitted snapshot.</summary>
public sealed class StoredDraftAttachment
{
    private byte[] originalBytes = [];
    private byte[] thumbnailBytes = [];

    private StoredDraftAttachment() { }

    /// <summary>Creates a draft attachment from already processed file content.</summary>
    /// <param name="id">A unique identifier for this draft attachment.</param>
    /// <param name="kind">Either Document or Picture.</param>
    /// <param name="name">The attachment name, at most 200 characters.</param>
    /// <param name="notes">The attachment notes, at most 2000 characters.</param>
    /// <param name="contentType">The processed content type, at most 200 characters.</param>
    /// <param name="original">The processed original bytes, up to 10 MiB.</param>
    /// <param name="thumbnail">The processed thumbnail bytes, up to 10 MiB.</param>
    public StoredDraftAttachment(Guid id, string kind, string name, string notes, string contentType, byte[] original, byte[] thumbnail)
    {
        if (id == Guid.Empty) throw new ArgumentException("An attachment identifier is required.", nameof(id));
        if (kind is not ("Document" or "Picture")) throw new ArgumentException("The attachment kind must be Document or Picture.", nameof(kind));
        ValidateMetadata(name, notes);
        ValidateContent(contentType, original, thumbnail);
        Id = id;
        Kind = kind;
        Name = name;
        Notes = notes;
        ContentType = contentType;
        originalBytes = original.ToArray();
        thumbnailBytes = thumbnail.ToArray();
    }

    /// <summary>The draft part identifier.</summary>
    public int PartId { get; private set; }
    /// <summary>The attachment identifier.</summary>
    public Guid Id { get; private set; }
    /// <summary>Document or Picture.</summary>
    public string Kind { get; private set; } = string.Empty;
    /// <summary>The attachment name.</summary>
    public string Name { get; private set; } = string.Empty;
    /// <summary>The attachment notes.</summary>
    public string Notes { get; private set; } = string.Empty;
    /// <summary>The processed content type.</summary>
    public string ContentType { get; private set; } = string.Empty;
    /// <summary>Returns a copy of the saved original bytes.</summary>
    public byte[] GetOriginalBytes() => originalBytes.ToArray();
    /// <summary>Returns a copy of the saved thumbnail bytes.</summary>
    public byte[] GetThumbnailBytes() => thumbnailBytes.ToArray();

    internal StoredDraftAttachment CopyForPart(int partId) =>
        new(Id, Kind, Name, Notes, ContentType, originalBytes, thumbnailBytes) { PartId = partId };

    internal static void ValidateMetadata(string name, string notes)
    {
        if (string.IsNullOrWhiteSpace(name) || name.Length > 200) throw new ArgumentException("An attachment name of at most 200 characters is required.", nameof(name));
        ArgumentNullException.ThrowIfNull(notes);
        if (notes.Length > 2000) throw new ArgumentException("Notes can be at most 2000 characters.", nameof(notes));
    }

    internal void UpdateMetadata(string name, string notes)
    {
        ValidateMetadata(name, notes);
        Name = name;
        Notes = notes;
    }

    internal static void ValidateContent(string contentType, byte[] original, byte[] thumbnail)
    {
        if (string.IsNullOrWhiteSpace(contentType) || contentType.Length > 200) throw new ArgumentException("A content type of at most 200 characters is required.", nameof(contentType));
        ArgumentNullException.ThrowIfNull(original);
        ArgumentNullException.ThrowIfNull(thumbnail);
        if (original.Length is 0 or > 10 * 1024 * 1024) throw new ArgumentException("The original must contain at most 10 MiB.", nameof(original));
        if (thumbnail.Length is 0 or > 10 * 1024 * 1024) throw new ArgumentException("The thumbnail must contain at most 10 MiB.", nameof(thumbnail));
    }

    internal void UpdateContent(string contentType, byte[] original, byte[] thumbnail)
    {
        ValidateContent(contentType, original, thumbnail);
        ContentType = contentType;
        originalBytes = original.ToArray();
        thumbnailBytes = thumbnail.ToArray();
    }
}
