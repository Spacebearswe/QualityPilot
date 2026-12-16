using System.Globalization;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using QualityPilot.Functions.Security;
using QualityPilot.Infrastructure.Persistence;

namespace QualityPilot.Functions;

/// <summary>Serves retained copy-and-relink audit outcomes to administrators.</summary>
public sealed class PartCorrectionCopyAuditFunction(PartCorrectionCopyAuditLookup lookup, PartCorrectionAuditSetting setting)
{
    /// <summary>Returns a bounded page of copy audit entries for a source part.</summary>
    /// <param name="request">HTTP request carrying a trusted platform principal.</param>
    /// <param name="sourcePartId">The original shared part identifier.</param>
    /// <param name="cancellationToken">Cancels the query.</param>
    /// <returns>The copy audit page or an HTTP error.</returns>
    public async Task<IActionResult> ListAsync(HttpRequest request, int sourcePartId, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        request.HttpContext.Response.Headers.CacheControl = "no-store";
        if (!setting.IsEnabled) return new NotFoundResult();
        if (!HttpMethods.IsGet(request.Method)) return new StatusCodeResult(StatusCodes.Status405MethodNotAllowed);
        var principal = ClientPrincipal.Parse(request.Headers[ClientPrincipal.HeaderName]);
        if (principal is null || string.IsNullOrWhiteSpace(principal.UserId) ||
            string.IsNullOrWhiteSpace(principal.IdentityProvider) || string.IsNullOrWhiteSpace(principal.UserDetails))
            return new UnauthorizedResult();
        if (!principal.Roles.Contains("admin", StringComparer.OrdinalIgnoreCase))
            return new ObjectResult(new { message = "Only administrators can read part correction copy audits." })
                { StatusCode = StatusCodes.Status403Forbidden };
        long? before = null;
        if (request.Query.TryGetValue("before", out var values))
        {
            if (values.Count != 1 || !long.TryParse(values[0], NumberStyles.None, CultureInfo.InvariantCulture, out var parsed) || parsed <= 0)
                return new BadRequestObjectResult(new { message = "The before cursor must be a positive integer." });
            before = parsed;
        }
        if (sourcePartId <= 0) return new BadRequestObjectResult(new { message = "A positive source part identifier is required." });
        var page = await lookup.ListAsync(sourcePartId, before, principal.Roles, cancellationToken);
        return new OkObjectResult(page);
    }
}
