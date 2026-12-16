using System.Text.Json;
using System.Text.Json.Serialization;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using QualityPilot.Application.Approvals;
using QualityPilot.Application.ProductParts;
using QualityPilot.Functions.Security;
using QualityPilot.Infrastructure.Persistence;

namespace QualityPilot.Functions;

internal sealed record CorrectionCopyDetailsInput(
    [property: JsonRequired] string? Name,
    [property: JsonRequired] string? Description,
    [property: JsonRequired] string? Manufacturer,
    [property: JsonRequired] string? Designation,
    [property: JsonRequired] DateTime? ApplicationDate);

internal sealed record CorrectionCopyInput(
    [property: JsonRequired] CorrectionCopyDetailsInput? Details,
    [property: JsonRequired] string? ExpectedContentToken,
    [property: JsonRequired] Guid? ExpectedSubmissionId,
    [property: JsonRequired] byte[]? ExpectedRowVersion,
    [property: JsonRequired] int[]? ExpectedProductIds,
    [property: JsonRequired] string? Reason,
    [property: JsonRequired] bool AcknowledgeUnreviewedDetails);

/// <summary>Validates administrator copy requests and invokes the atomic copy service.</summary>
public sealed class PartCorrectionCopyHttp(PartCorrectionCopyService service, PartCorrectionWriteSetting setting)
{
    private const int MaxBodyBytes = 65536;
    private static readonly JsonSerializerOptions JsonOptions = new(JsonSerializerDefaults.Web)
    {
        UnmappedMemberHandling = JsonUnmappedMemberHandling.Disallow
    };

    /// <summary>Creates or identically replays a corrected copy for one linked product.</summary>
    /// <param name="request">HTTP request carrying a trusted platform principal.</param>
    /// <param name="sourcePartId">The source shared part identifier.</param>
    /// <param name="productId">The product to move to the copy.</param>
    /// <param name="operationId">The stable caller-generated operation identifier.</param>
    /// <param name="cancellationToken">Cancels the request.</param>
    /// <returns>The copy outcome or an HTTP error.</returns>
    public Task<IActionResult> PostAsync(HttpRequest request, int sourcePartId, int productId, Guid operationId,
        CancellationToken cancellationToken) =>
        HandleAsync(request, sourcePartId, productId, operationId, false, cancellationToken);

    /// <summary>Fences an uncertain copy operation or returns its committed result.</summary>
    /// <param name="request">HTTP request carrying the original body and trusted platform principal.</param>
    /// <param name="sourcePartId">The original shared part identifier.</param>
    /// <param name="productId">The originally selected product identifier.</param>
    /// <param name="operationId">The original caller-generated operation identifier.</param>
    /// <param name="cancellationToken">Cancels the request.</param>
    /// <returns>The committed or cancelled outcome, or an HTTP error.</returns>
    public Task<IActionResult> CancelAsync(HttpRequest request, int sourcePartId, int productId, Guid operationId,
        CancellationToken cancellationToken) =>
        HandleAsync(request, sourcePartId, productId, operationId, true, cancellationToken);

    private async Task<IActionResult> HandleAsync(HttpRequest request, int sourcePartId, int productId,
        Guid operationId, bool cancel, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        request.HttpContext.Response.Headers.CacheControl = "no-store";
        if (!setting.IsEnabled) return new NotFoundResult();
        if (!HttpMethods.IsPost(request.Method)) return new StatusCodeResult(StatusCodes.Status405MethodNotAllowed);
        var principal = ClientPrincipal.Parse(request.Headers[ClientPrincipal.HeaderName]);
        if (principal is null || string.IsNullOrWhiteSpace(principal.UserId) ||
            string.IsNullOrWhiteSpace(principal.IdentityProvider) || string.IsNullOrWhiteSpace(principal.UserDetails))
            return new UnauthorizedResult();
        if (!principal.Roles.Contains("admin", StringComparer.OrdinalIgnoreCase))
            return new ObjectResult(new { message = "Only administrators can create or cancel correction copies." }) { StatusCode = StatusCodes.Status403Forbidden };
        try
        {
            if (sourcePartId <= 0 || productId <= 0 || operationId == Guid.Empty)
                throw new ArgumentException("Positive source and product IDs and a non-empty operation ID are required.");
            var input = await ReadInputAsync(request, cancellationToken);
            if (!input.AcknowledgeUnreviewedDetails)
                throw new ArgumentException("Acknowledge that existing approvals do not review corrected details.");
            if (input.Details is null || input.Details.Name is null || input.Details.ApplicationDate is null ||
                input.ExpectedContentToken is null || input.ExpectedProductIds is null || input.Reason is null)
                throw new ArgumentException("Correction details, baseline, affected products and reason are required.");
            var details = new ProductPartDetails(input.Details.Name, input.Details.Description, input.Details.Manufacturer,
                input.Details.Designation, input.Details.ApplicationDate.Value);
            var actor = new ApprovalActor(principal.UserId, principal.IdentityProvider, principal.UserDetails);
            var copyPartId = cancel
                ? await service.CancelForProductAsync(operationId, sourcePartId, productId, details,
                    input.ExpectedContentToken, input.ExpectedSubmissionId, input.ExpectedRowVersion,
                    input.ExpectedProductIds, actor, principal.Roles, input.Reason, cancellationToken)
                : await service.CopyForProductAsync(operationId, sourcePartId, productId, details,
                    input.ExpectedContentToken, input.ExpectedSubmissionId, input.ExpectedRowVersion,
                    input.ExpectedProductIds, actor, principal.Roles, input.Reason, cancellationToken);
            if (cancel)
                return new OkObjectResult(new { sourcePartId, productId, partId = copyPartId,
                    operationId, status = copyPartId is null ? "cancelled" : "committed" });
            if (copyPartId is null)
                return new OkObjectResult(new { sourcePartId, productId, partId = (int?)null,
                    operationId, status = "cancelled" });
            return new OkObjectResult(new { sourcePartId, productId, partId = copyPartId.Value, operationId });
        }
        catch (JsonException)
        {
            return new BadRequestObjectResult(new { message = "Invalid correction copy JSON." });
        }
        catch (BadHttpRequestException exception)
        {
            return new ObjectResult(new { message = exception.Message }) { StatusCode = exception.StatusCode };
        }
        catch (ArgumentException exception)
        {
            return new BadRequestObjectResult(new { message = exception.Message });
        }
        catch (UnauthorizedAccessException exception)
        {
            return new ObjectResult(new { message = exception.Message }) { StatusCode = StatusCodes.Status403Forbidden };
        }
        catch (KeyNotFoundException)
        {
            return new NotFoundResult();
        }
        catch (DbUpdateConcurrencyException exception)
        {
            return new ConflictObjectResult(new { message = exception.Message });
        }
        catch (PartCorrectionConflictException exception)
        {
            return new ConflictObjectResult(new { message = exception.Message });
        }
    }

    private static async Task<CorrectionCopyInput> ReadInputAsync(HttpRequest request, CancellationToken cancellationToken)
    {
        if (!request.HasJsonContentType()) throw new ArgumentException("JSON content is required.");
        if (request.ContentLength > MaxBodyBytes)
            throw new BadHttpRequestException("Correction copy request is too large.", StatusCodes.Status413PayloadTooLarge);
        using var buffer = new MemoryStream();
        var chunk = new byte[4096];
        int count;
        while ((count = await request.Body.ReadAsync(chunk.AsMemory(), cancellationToken)) > 0)
        {
            if (buffer.Length + count > MaxBodyBytes)
                throw new BadHttpRequestException("Correction copy request is too large.", StatusCodes.Status413PayloadTooLarge);
            await buffer.WriteAsync(chunk.AsMemory(0, count), cancellationToken);
        }
        buffer.Position = 0;
        using var document = await JsonDocument.ParseAsync(buffer, cancellationToken: cancellationToken);
        ValidateUniqueProperties(document.RootElement);
        return document.RootElement.Deserialize<CorrectionCopyInput>(JsonOptions)
            ?? throw new JsonException("A correction copy object is required.");
    }

    private static void ValidateUniqueProperties(JsonElement element)
    {
        if (element.ValueKind != JsonValueKind.Object) return;
        var names = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (var property in element.EnumerateObject())
        {
            if (!names.Add(property.Name)) throw new JsonException("Duplicate correction property.");
            ValidateUniqueProperties(property.Value);
        }
    }
}
