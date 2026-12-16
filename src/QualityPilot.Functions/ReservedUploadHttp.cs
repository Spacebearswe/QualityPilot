using System.Text.Json;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using QualityPilot.Api.Services;
using QualityPilot.Application.Approvals;
using QualityPilot.Domain.Entities;
using QualityPilot.Functions.Security;
using QualityPilot.Infrastructure.Persistence;

namespace QualityPilot.Functions;

internal sealed record ReservedUploadInput(string Name, string Notes, string ContentType, string OriginalBase64);

/// <summary>Processes and completes a part-owned reserved upload.</summary>
public sealed class ReservedUploadHttp(PartUploadReservationLookup lookup, PartReservedUploadService uploads,
    IPictureDataProcessor pictureProcessor, IDocumentDataProcessor documentProcessor, TimeProvider timeProvider)
{
    /// <summary>Completes a reservation or returns the identifier from an identical replay.</summary>
    /// <param name="request">The request containing the principal and JSON attachment.</param>
    /// <param name="partId">The saved part identifier.</param>
    /// <param name="reservationId">The upload reservation identifier.</param>
    /// <param name="kind">Document or Picture.</param>
    /// <param name="cancellationToken">Cancels processing and persistence.</param>
    /// <returns>The completed reservation or an HTTP error.</returns>
    public async Task<IActionResult> CompleteAsync(HttpRequest request, int partId, Guid reservationId, string kind,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        request.HttpContext.Response.Headers.CacheControl = "no-store";
        if (!HttpMethods.IsPost(request.Method)) return new StatusCodeResult(StatusCodes.Status405MethodNotAllowed);
        var principal = ClientPrincipal.Parse(request.Headers[ClientPrincipal.HeaderName]);
        if (principal is null || string.IsNullOrWhiteSpace(principal.UserId) ||
            string.IsNullOrWhiteSpace(principal.IdentityProvider) || string.IsNullOrWhiteSpace(principal.UserDetails))
            return new UnauthorizedResult();
        try
        {
            var actor = new ApprovalActor(principal.UserId, principal.IdentityProvider, principal.UserDetails);
            var existing = await lookup.GetAsync(partId, reservationId, actor, principal.Roles, cancellationToken);
            if (existing is null) return new NotFoundResult();
            if (kind is not ("Document" or "Picture")) throw new ArgumentException("The attachment kind must be Document or Picture.");
            if (!string.Equals(kind, existing.Kind, StringComparison.Ordinal))
                throw new UploadReservationConflictException("The upload identifier belongs to a different reservation.");
            if (existing.Status == "Cancelled")
                throw new UploadReservationConflictException("The upload reservation was cancelled.");

            var input = await DraftAttachmentInput.ReadAsync<ReservedUploadInput>(request, cancellationToken);
            if (string.IsNullOrWhiteSpace(input.Name) || input.Name.Length > 200 || input.Notes is null || input.Notes.Length > 2000)
                throw new ArgumentException("A name of at most 200 characters and notes of at most 2000 characters are required.");
            var processed = DraftAttachmentInput.Process(kind, input.ContentType, input.OriginalBase64, pictureProcessor, documentProcessor);
            var createdAt = timeProvider.GetUtcNow().UtcDateTime;
            int attachmentId;
            if (kind == "Document")
            {
                var document = new Document(input.Name, createdAt, input.Notes, partId);
                document.SetBlob(new DocumentBlob(processed.OriginalBytes, processed.ThumbnailBytes, processed.ContentType));
                attachmentId = await uploads.CompleteDocumentAsync(partId, reservationId, document, actor, principal.Roles, cancellationToken);
            }
            else
            {
                var picture = new Picture(input.Name, createdAt, input.Notes, partId);
                picture.SetBlob(new PictureBlob(processed.OriginalBytes, processed.ThumbnailBytes, processed.ContentType));
                attachmentId = await uploads.CompletePictureAsync(partId, reservationId, picture, actor, principal.Roles, cancellationToken);
            }
            return new OkObjectResult(new PartUploadReservationView(partId, reservationId, kind, "Completed", attachmentId));
        }
        catch (UnauthorizedAccessException ex)
        {
            return new ObjectResult(new { message = ex.Message }) { StatusCode = StatusCodes.Status403Forbidden };
        }
        catch (BadHttpRequestException ex)
        {
            return new ObjectResult(new { message = ex.Message }) { StatusCode = ex.StatusCode };
        }
        catch (JsonException)
        {
            return new BadRequestObjectResult(new { message = "Invalid attachment JSON." });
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
