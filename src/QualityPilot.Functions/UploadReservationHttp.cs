using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using QualityPilot.Application.Approvals;
using QualityPilot.Functions.Security;
using QualityPilot.Infrastructure.Persistence;

namespace QualityPilot.Functions;

/// <summary>Translates reservation and cancellation requests into workflow operations.</summary>
public sealed class UploadReservationHttp(PartUploadReservationService reservations)
{
    /// <summary>Reserves or cancels an upload identifier for the authenticated owner.</summary>
    /// <param name="request">The HTTP request, including the forwarded client principal.</param>
    /// <param name="partId">The saved part identifier.</param>
    /// <param name="reservationId">The caller-generated upload identifier.</param>
    /// <param name="kind">Document or Picture.</param>
    /// <param name="cancellationToken">Cancels the operation.</param>
    /// <returns>The resulting reservation state or an HTTP error.</returns>
    public async Task<IActionResult> ChangeAsync(HttpRequest request, int partId, Guid reservationId, string kind,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        request.HttpContext.Response.Headers.CacheControl = "no-store";
        if (!HttpMethods.IsPut(request.Method) && !HttpMethods.IsDelete(request.Method))
            return new StatusCodeResult(StatusCodes.Status405MethodNotAllowed);
        var principal = ClientPrincipal.Parse(request.Headers[ClientPrincipal.HeaderName]);
        if (principal is null || string.IsNullOrWhiteSpace(principal.UserId) ||
            string.IsNullOrWhiteSpace(principal.IdentityProvider) || string.IsNullOrWhiteSpace(principal.UserDetails))
            return new UnauthorizedResult();
        try
        {
            var actor = new ApprovalActor(principal.UserId, principal.IdentityProvider, principal.UserDetails);
            var cancelled = HttpMethods.IsDelete(request.Method)
                ? await reservations.CancelAsync(partId, reservationId, kind, actor, principal.Roles, cancellationToken)
                : await reservations.ReserveAsync(partId, reservationId, kind, actor, principal.Roles, cancellationToken);
            return new OkObjectResult(new PartUploadReservationView(partId, reservationId, kind,
                cancelled ? "Cancelled" : "Pending", null));
        }
        catch (UnauthorizedAccessException ex)
        {
            return new ObjectResult(new { message = ex.Message }) { StatusCode = StatusCodes.Status403Forbidden };
        }
        catch (ArgumentException ex)
        {
            return new BadRequestObjectResult(new { message = ex.Message });
        }
        catch (KeyNotFoundException ex)
        {
            return new NotFoundObjectResult(new { message = ex.Message });
        }
        catch (UploadReservationConflictException ex)
        {
            return new ConflictObjectResult(new { message = ex.Message });
        }
    }
}
