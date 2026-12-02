using QualityPilot.Api.Requests;

namespace QualityPilot.Api.Services;

public interface IDocumentDataProcessor
{
    Task<ProcessedDocumentData> ProcessMultipartAsync(UploadDocumentMultipartRequest request, CancellationToken cancellationToken);
    ProcessedDocumentData ProcessBase64(UploadDocumentBase64Request request);
}
