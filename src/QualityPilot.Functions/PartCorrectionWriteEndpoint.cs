using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Azure.Functions.Worker;

namespace QualityPilot.Functions;

/// <summary>Exposes the experimental administrator correction operation.</summary>
public sealed class PartCorrectionWriteEndpoint(PartCorrectionWriteHttp handler)
{
    /// <summary>Applies or identically replays an audited part correction.</summary>
    [Function("PartCorrectionWrite")]
    public Task<IActionResult> PutAsync(
        [HttpTrigger(AuthorizationLevel.Anonymous, "put", Route = "corrections/admin/parts/{partId:int}/operations/{operationId:guid}")] HttpRequest request,
        int partId, Guid operationId, CancellationToken cancellationToken) => handler.PutAsync(request, partId, operationId, cancellationToken);

    /// <summary>Fences an uncertain correction or reports its committed outcome.</summary>
    [Function("PartCorrectionCancel")]
    public Task<IActionResult> CancelAsync(
        [HttpTrigger(AuthorizationLevel.Anonymous, "post", Route = "corrections/admin/parts/{partId:int}/operations/{operationId:guid}/cancel")] HttpRequest request,
        int partId, Guid operationId, CancellationToken cancellationToken) => handler.CancelAsync(request, partId, operationId, cancellationToken);
}
