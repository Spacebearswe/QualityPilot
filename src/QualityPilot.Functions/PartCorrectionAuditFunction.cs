using System.Globalization;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using QualityPilot.Functions.Security;
using QualityPilot.Infrastructure.Persistence;

namespace QualityPilot.Functions;

/// <summary>Controls the read-only correction audit API independently of correction writes.</summary>
public sealed class PartCorrectionAuditSetting
{
    /// <summary>Parses the opt-in setting, defaulting to disabled.</summary>
    /// <param name="setting">The configured boolean value.</param>
    public PartCorrectionAuditSetting(string? setting)
    {
        if (setting is null) IsEnabled = false;
        else if (bool.TryParse(setting, out var enabled)) IsEnabled = enabled;
        else throw new InvalidOperationException("Workflow:EnablePartCorrectionAudit must be true or false.");
    }

    /// <summary>Whether correction audit reads are enabled.</summary>
    public bool IsEnabled { get; }
}

/// <summary>Serves retained part correction audits to administrators through the managed API.</summary>
public sealed class PartCorrectionAuditFunction(PartMetadataCorrectionAuditLookup lookup, PartCorrectionAuditSetting setting)
{
    /// <summary>Returns a page of retained correction audit entries.</summary>
    /// <param name="request">HTTP request carrying a trusted platform principal.</param>
    /// <param name="partId">The original part identifier.</param>
    /// <param name="cancellationToken">Cancels the query.</param>
    /// <returns>The correction page or an HTTP error.</returns>
    public async Task<IActionResult> ListAsync(HttpRequest request, int partId, CancellationToken cancellationToken)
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
            return new ObjectResult(new { message = "Only administrators can read part correction audits." }) { StatusCode = StatusCodes.Status403Forbidden };
        long? before = null;
        if (request.Query.TryGetValue("before", out var values))
        {
            if (values.Count != 1 || !long.TryParse(values[0], NumberStyles.None, CultureInfo.InvariantCulture, out var parsed) || parsed <= 0)
                return new BadRequestObjectResult(new { message = "The before cursor must be a positive integer." });
            before = parsed;
        }
        if (partId <= 0) return new BadRequestObjectResult(new { message = "A positive part identifier is required." });
        var page = await lookup.ListAsync(partId, before, principal.Roles, cancellationToken);
        return new OkObjectResult(page);
    }
}
