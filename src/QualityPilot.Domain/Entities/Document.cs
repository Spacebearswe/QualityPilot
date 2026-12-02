namespace QualityPilot.Domain.Entities;

/// <summary>A document that may be associated with a product, a product part, or both.</summary>
public class Document
{
    public int Id { get; private set; }
    public string Name { get; private set; }
    public string Notes { get; private set; }
    public int? PartId { get; private set; }
    public int? ProductId { get; private set; }
    public int ReplaceDocumentId { get; private set; }
    public int ReplacedByDocumentId { get; private set; }
    public DateTime CreatedAt { get; private set; }
    public DocumentBlob? Blob { get; private set; }

    public Document(string name, DateTime createdAt, string notes, int? partId = null, int replaceDocumentId = 0, int replacedByDocumentId = 0, int? productId = null)
    {
        Name = name;
        Notes = notes;
        CreatedAt = createdAt;
        PartId = partId;
        ProductId = productId;
        ReplaceDocumentId = replaceDocumentId;
        ReplacedByDocumentId = replacedByDocumentId;
    }

    public void UpdateName(string name) => Name = name;
    public void UpdateNotes(string notes) => Notes = notes;
    public void AssignToPart(int? partId) => PartId = partId;
    public void AssignToProduct(int? productId) => ProductId = productId;
    public void SetBlob(DocumentBlob blob) => Blob = blob ?? throw new ArgumentNullException(nameof(blob));
}
