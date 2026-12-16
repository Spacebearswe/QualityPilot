using System.Globalization;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using QualityPilot.Application.Approvals;
using QualityPilot.Functions.Security;
using QualityPilot.Infrastructure.Persistence;

namespace QualityPilot.Functions;

/// <summary>Translates owner-scoped reservation list requests into workflow reads.</summary>
public sealed class UploadReservationListHttp(PartUploadReservationLookup lookup)
{
    /// <summary>Lists one bounded page of the caller's reservations for a part.</summary>
    /// <param name="request">The request with the forwarded client principal and optional offset.</param>
    /// <param name="partId">The saved part identifier.</param>
    /// <param name="cancellationToken">Cancels the database operation.</param>
    /// <returns>The page or an HTTP error.</returns>
    public async Task<IActionResult> ListAsync(HttpRequest request, int partId, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        request.HttpContext.Response.Headers.CacheControl = "no-store";
        if (!HttpMethods.IsGet(request.Method)) return new StatusCodeResult(StatusCodes.Status405MethodNotAllowed);
        var principal = ClientPrincipal.Parse(request.Headers[ClientPrincipal.HeaderName]);
        if (principal is null || string.IsNullOrWhiteSpace(principal.UserId) ||
            string.IsNullOrWhiteSpace(principal.IdentityProvider) || string.IsNullOrWhiteSpace(principal.UserDetails))
            return new UnauthorizedResult();
        var offset = 0;
        if (request.Query.TryGetValue("offset", out var values) &&
            (values.Count != 1 || !int.TryParse(values[0], NumberStyles.None, CultureInfo.InvariantCulture, out offset)))
            return new BadRequestObjectResult(new { message = "Offset must be a non-negative integer." });
        try
        {
            var actor = new ApprovalActor(principal.UserId, principal.IdentityProvider, principal.UserDetails);
            return new OkObjectResult(await lookup.ListAsync(partId, offset, actor, principal.Roles, cancellationToken));
        }
        catch (UnauthorizedAccessException ex)
        {
            return new ObjectResult(new { message = ex.Message }) { StatusCode = StatusCodes.Status403Forbidden };
        }
        catch (ArgumentException ex)
        {
            return new BadRequestObjectResult(new { message = ex.Message });
        }
    }
}
