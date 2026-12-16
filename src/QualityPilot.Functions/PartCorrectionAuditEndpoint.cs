using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Azure.Functions.Worker;

namespace QualityPilot.Functions;

/// <summary>Exposes the opt-in administrator correction audit endpoint.</summary>
public sealed class PartCorrectionAuditEndpoint(PartCorrectionAuditFunction handler)
{
    /// <summary>Gets retained part correction records.</summary>
    [Function("PartCorrectionAudit")]
    public Task<IActionResult> ListAsync(
        [HttpTrigger(AuthorizationLevel.Anonymous, "get", Route = "corrections/admin/parts/{partId:int}/audit")] HttpRequest request,
        int partId, CancellationToken cancellationToken) => handler.ListAsync(request, partId, cancellationToken);
}
