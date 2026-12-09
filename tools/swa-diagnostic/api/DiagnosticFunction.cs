using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Azure.Functions.Worker;

namespace QualityPilot.SwaDiagnostic;

/// <summary>Provides a database-free managed Functions deployment probe.</summary>
public sealed class DiagnosticFunction
{
    /// <summary>Returns a fixed response for the deployment probe.</summary>
    /// <param name="request">The incoming HTTP request.</param>
    /// <returns>A fixed diagnostic response.</returns>
    [Function("Diagnostic")]
    public IActionResult Get([HttpTrigger(AuthorizationLevel.Anonymous, "get", Route = "diagnostic")] HttpRequest request)
    {
        return new ContentResult
        {
            Content = "qualitypilot-swa-diagnostic-ok",
            ContentType = "text/plain",
            StatusCode = StatusCodes.Status200OK
        };
    }
}
