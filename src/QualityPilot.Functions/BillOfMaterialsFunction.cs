using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Azure.Functions.Worker;
using QualityPilot.Api.Services;

namespace QualityPilot.Functions;

/// <summary>Exposes the downloadable bill-of-materials report.</summary>
public sealed class BillOfMaterialsFunction(BillOfMaterialsReportService reports, BillOfMaterialsPdfRenderer renderer)
{
    /// <summary>Downloads a report containing point-in-time approval statuses.</summary>
    [Function("BillOfMaterialsPdf")]
    public async Task<IActionResult> DownloadAsync(
        [HttpTrigger(AuthorizationLevel.Anonymous, "get", Route = "products/{productId:int}/bill-of-materials.pdf")] HttpRequest request,
        int productId, CancellationToken cancellationToken)
    {
        request.HttpContext.Response.Headers.CacheControl = "no-store";
        var report = await reports.GetAsync(productId, cancellationToken);
        return report is null ? new NotFoundResult() : new FileContentResult(renderer.Render(report), "application/pdf")
        {
            FileDownloadName = $"bill-of-materials-{productId}.pdf"
        };
    }
}
