using Microsoft.AspNetCore.Http;

namespace QualityPilot.Api.Requests;

/// <summary>Fields used to create an approval owned by a Product.</summary>
public sealed record CreateProductUseApprovalRequest(
    int ApprovalType,
    DateTime ApprovedAt,
    string ApprovedBy,
    string Notes,
    string DocumentReference);

/// <summary>Metadata and base64 content for a Product-owned picture.</summary>
public sealed record UploadProductPictureBase64Request(
    string Name,
    string Notes,
    string ContentType,
    string Base64Data,
    int ReplacePictureId,
    int ReplacedByPictureId,
    int? PartId = null);

/// <summary>Multipart metadata and file for a Product-owned picture.</summary>
public sealed class UploadProductPictureMultipartRequest
{
    /// <summary>Gets or sets the picture name.</summary>
    public string Name { get; set; } = string.Empty;

    /// <summary>Gets or sets the picture notes.</summary>
    public string Notes { get; set; } = string.Empty;

    /// <summary>Gets or sets the optional associated part identifier.</summary>
    public int? PartId { get; set; }

    /// <summary>Gets or sets the picture being replaced, if any.</summary>
    public int ReplacePictureId { get; set; }

    /// <summary>Gets or sets the picture replacing this one, if any.</summary>
    public int ReplacedByPictureId { get; set; }

    /// <summary>Gets or sets the uploaded picture file.</summary>
    public IFormFile File { get; set; } = default!;
}

/// <summary>Metadata and base64 content for a Product-owned document.</summary>
public sealed record UploadProductDocumentBase64Request(
    string Name,
    string Notes,
    string ContentType,
    string Base64Data,
    int ReplaceDocumentId,
    int ReplacedByDocumentId,
    int? PartId = null);

/// <summary>Multipart metadata and file for a Product-owned document.</summary>
public sealed class UploadProductDocumentMultipartRequest
{
    /// <summary>Gets or sets the document name.</summary>
    public string Name { get; set; } = string.Empty;

    /// <summary>Gets or sets the document notes.</summary>
    public string Notes { get; set; } = string.Empty;

    /// <summary>Gets or sets the optional associated part identifier.</summary>
    public int? PartId { get; set; }

    /// <summary>Gets or sets the document being replaced, if any.</summary>
    public int ReplaceDocumentId { get; set; }

    /// <summary>Gets or sets the document replacing this one, if any.</summary>
    public int ReplacedByDocumentId { get; set; }

    /// <summary>Gets or sets the uploaded document file.</summary>
    public IFormFile File { get; set; } = default!;
}
