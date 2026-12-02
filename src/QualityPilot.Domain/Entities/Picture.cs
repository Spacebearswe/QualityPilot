namespace QualityPilot.Domain.Entities;

/// <summary>A picture that may be associated with a product, a product part, or both.</summary>
public class Picture
{
    public int Id { get; private set; }
    public string Name { get; private set; }
    public string Notes { get; private set; }
    public int? PartId { get; private set; }
    public int? ProductId { get; private set; }
    public int ReplacePictureId { get; private set; }
    public int ReplacedByPictureId { get; private set; }
    public DateTime CreatedAt { get; private set; }
    public PictureBlob? Blob { get; private set; }

    public Picture(string name, DateTime createdAt, string notes, int? partId = null, int replacePictureId = 0, int replacedByPictureId = 0, int? productId = null)
    {
        Name = name;
        Notes = notes;
        CreatedAt = createdAt;
        PartId = partId;
        ProductId = productId;
        ReplacePictureId = replacePictureId;
        ReplacedByPictureId = replacedByPictureId;
    }

    public void UpdateName(string name) => Name = name;
    public void UpdateNotes(string notes) => Notes = notes;
    public void AssignToPart(int? partId) => PartId = partId;
    public void AssignToProduct(int? productId) => ProductId = productId;
    public void SetBlob(PictureBlob blob) => Blob = blob ?? throw new ArgumentNullException(nameof(blob));
}
