using Microsoft.AspNetCore.Http;

namespace QualityPilot.Api.Requests;

public class UploadDocumentMultipartRequest
{
    public string Name { get; set; } = string.Empty;
    public string Notes { get; set; } = string.Empty;
    public int? PartId { get; set; }
    public int? ProductId { get; set; }
    public int ReplaceDocumentId { get; set; }
    public int ReplacedByDocumentId { get; set; }
    public IFormFile File { get; set; } = default!;
}
