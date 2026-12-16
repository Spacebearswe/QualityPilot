using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using QualityPilot.Functions.Security;
using QualityPilot.Infrastructure.Persistence;

namespace QualityPilot.Functions;

/// <summary>Controls the read-only correction preparation endpoint.</summary>
public sealed class PartCorrectionPreparationSetting
{
    /// <summary>Parses an opt-in setting; missing means disabled.</summary>
    /// <param name="setting">The configured boolean value.</param>
    public PartCorrectionPreparationSetting(string? setting)
    {
        if (setting is null) IsEnabled = false;
        else if (bool.TryParse(setting, out var enabled)) IsEnabled = enabled;
        else throw new InvalidOperationException("Workflow:EnablePartCorrectionPreparation must be true or false.");
    }

    /// <summary>Whether preparation reads are enabled.</summary>
    public bool IsEnabled { get; }
}

/// <summary>Handles administrator requests for a correction baseline.</summary>
public sealed class PartCorrectionPreparationHttp(PartCorrectionPreparationLookup lookup, PartCorrectionPreparationSetting setting)
{
    /// <summary>Returns a point-in-time baseline for a saved part.</summary>
    /// <param name="request">The request carrying a trusted platform principal.</param>
    /// <param name="partId">The saved part identifier.</param>
    /// <param name="cancellationToken">Cancels the query.</param>
    /// <returns>The baseline or an HTTP error.</returns>
    public async Task<IActionResult> GetAsync(HttpRequest request, int partId, CancellationToken cancellationToken)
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
            return new ObjectResult(new { message = "Only administrators can prepare part corrections." }) { StatusCode = StatusCodes.Status403Forbidden };
        if (partId <= 0) return new BadRequestObjectResult(new { message = "A positive part identifier is required." });
        var result = await lookup.GetAsync(partId, principal.Roles, cancellationToken);
        return result is null ? new NotFoundResult() : new OkObjectResult(result);
    }
}
