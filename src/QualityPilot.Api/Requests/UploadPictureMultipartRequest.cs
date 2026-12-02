using Microsoft.AspNetCore.Http;

namespace QualityPilot.Api.Requests;

public class UploadPictureMultipartRequest
{
    public string Name { get; set; } = string.Empty;
    public string Notes { get; set; } = string.Empty;
    public int? PartId { get; set; }
    public int? ProductId { get; set; }
    public int ReplacePictureId { get; set; }
    public int ReplacedByPictureId { get; set; }
    public IFormFile File { get; set; } = default!;
}
