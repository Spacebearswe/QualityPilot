using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Azure.Functions.Worker;

namespace QualityPilot.Functions;

/// <summary>Exposes the opt-in administrator audit for shared-part copy corrections.</summary>
public sealed class PartCorrectionCopyAuditEndpoint(PartCorrectionCopyAuditFunction handler)
{
    /// <summary>Gets retained copy correction records for the original source part.</summary>
    [Function("PartCorrectionCopyAudit")]
    public Task<IActionResult> ListAsync(
        [HttpTrigger(AuthorizationLevel.Anonymous, "get", Route = "corrections/admin/parts/{sourcePartId:int}/copies/audit")] HttpRequest request,
        int sourcePartId, CancellationToken cancellationToken) => handler.ListAsync(request, sourcePartId, cancellationToken);
}
