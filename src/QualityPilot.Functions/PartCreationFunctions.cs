using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Azure.Functions.Worker;

namespace QualityPilot.Functions;

/// <summary>Exposes the experimental owner-scoped creation recovery operations.</summary>
public sealed class PartCreationFunctions(PartCreationRequestHttp handler)
{
    /// <summary>Gets or creates a retained part creation request.</summary>
    [Function("PartCreationRequest")]
    public Task<IActionResult> RequestAsync(
        [HttpTrigger(AuthorizationLevel.Anonymous, "get", "put", Route = "workflow/products/{productId:int}/part-creations/{requestId:guid}")] HttpRequest request,
        int productId, Guid requestId, CancellationToken cancellationToken) =>
        handler.HandleAsync(request, productId, requestId, false, cancellationToken);

    /// <summary>Cancels a retained part creation request.</summary>
    [Function("PartCreationRequestCancel")]
    public Task<IActionResult> CancelAsync(
        [HttpTrigger(AuthorizationLevel.Anonymous, "post", Route = "workflow/products/{productId:int}/part-creations/{requestId:guid}/cancel")] HttpRequest request,
        int productId, Guid requestId, CancellationToken cancellationToken) =>
        handler.HandleAsync(request, productId, requestId, true, cancellationToken);
}
