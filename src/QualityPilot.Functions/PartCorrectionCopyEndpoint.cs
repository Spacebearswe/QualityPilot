using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Azure.Functions.Worker;

namespace QualityPilot.Functions;

/// <summary>Exposes the experimental administrator copy-and-relink correction operation.</summary>
public sealed class PartCorrectionCopyEndpoint(PartCorrectionCopyHttp handler)
{
    /// <summary>Creates or identically replays a corrected copy for the selected product.</summary>
    [Function("PartCorrectionCopy")]
    public Task<IActionResult> PostAsync(
        [HttpTrigger(AuthorizationLevel.Anonymous, "post", Route = "corrections/admin/parts/{sourcePartId:int}/products/{productId:int}/copies/{operationId:guid}")] HttpRequest request,
        int sourcePartId, int productId, Guid operationId, CancellationToken cancellationToken) =>
        handler.PostAsync(request, sourcePartId, productId, operationId, cancellationToken);

    /// <summary>Fences a copy operation or reports the already committed copy.</summary>
    [Function("PartCorrectionCopyCancel")]
    public Task<IActionResult> CancelAsync(
        [HttpTrigger(AuthorizationLevel.Anonymous, "post", Route = "corrections/admin/parts/{sourcePartId:int}/products/{productId:int}/copies/{operationId:guid}/cancel")] HttpRequest request,
        int sourcePartId, int productId, Guid operationId, CancellationToken cancellationToken) =>
        handler.CancelAsync(request, sourcePartId, productId, operationId, cancellationToken);
}
