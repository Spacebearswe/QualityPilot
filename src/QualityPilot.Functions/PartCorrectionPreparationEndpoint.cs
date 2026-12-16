using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Azure.Functions.Worker;

namespace QualityPilot.Functions;

/// <summary>Exposes the opt-in administrator part correction baseline.</summary>
public sealed class PartCorrectionPreparationEndpoint(PartCorrectionPreparationHttp handler)
{
    /// <summary>Gets the current part correction baseline.</summary>
    [Function("PartCorrectionPreparation")]
    public Task<IActionResult> GetAsync(
        [HttpTrigger(AuthorizationLevel.Anonymous, "get", Route = "corrections/admin/parts/{partId:int}/preparation")] HttpRequest request,
        int partId, CancellationToken cancellationToken) => handler.GetAsync(request, partId, cancellationToken);
}
