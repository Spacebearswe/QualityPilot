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

/// <summary>Controls the experimental administrator correction write API.</summary>
public sealed class PartCorrectionWriteSetting
{
    /// <summary>Parses the opt-in setting and requires correction recognition on this host.</summary>
    /// <param name="setting">The write feature setting.</param>
    /// <param name="recognition">The audited-correction recognition setting.</param>
    public PartCorrectionWriteSetting(string? setting, string? recognition)
    {
        if (setting is null) IsEnabled = false;
        else if (bool.TryParse(setting, out var enabled)) IsEnabled = enabled;
        else throw new InvalidOperationException("Workflow:EnablePartCorrectionWrites must be true or false.");
        if (IsEnabled && !new AuditedCorrectionVerification(recognition).IsEnabled)
            throw new InvalidOperationException("Correction writes require Workflow:RecognizeAuditedPartCorrections on this host.");
    }

    /// <summary>Whether correction writes are enabled on this host.</summary>
    public bool IsEnabled { get; }
}

internal sealed record CorrectionDetailsInput(
    [property: JsonRequired] string? Name,
    [property: JsonRequired] string? Description,
    [property: JsonRequired] string? Manufacturer,
    [property: JsonRequired] string? Designation,
    [property: JsonRequired] DateTime? ApplicationDate);

internal sealed record CorrectionWriteInput(
    [property: JsonRequired] CorrectionDetailsInput? Details,
    [property: JsonRequired] string? ExpectedContentToken,
    [property: JsonRequired] Guid? ExpectedSubmissionId,
    [property: JsonRequired] byte[]? ExpectedRowVersion,
    [property: JsonRequired] int[]? ExpectedProductIds,
    [property: JsonRequired] string? Reason,
    [property: JsonRequired] bool AcknowledgeUnreviewedDetails);

/// <summary>Validates an administrator correction request and invokes the atomic correction service.</summary>
public sealed class PartCorrectionWriteHttp(PartMetadataCorrectionService service, PartCorrectionWriteSetting setting)
{
    private const int MaxBodyBytes = 65536;
    private static readonly JsonSerializerOptions JsonOptions = new(JsonSerializerDefaults.Web)
    {
        UnmappedMemberHandling = JsonUnmappedMemberHandling.Disallow
    };

    /// <summary>Applies or identically replays an audited part correction.</summary>
    /// <param name="request">HTTP request carrying a trusted platform principal.</param>
    /// <param name="partId">The saved part identifier.</param>
    /// <param name="operationId">The stable caller-generated correction identifier.</param>
    /// <param name="cancellationToken">Cancels the request.</param>
    /// <returns>The committed operation ID or an HTTP error.</returns>
    public Task<IActionResult> PutAsync(HttpRequest request, int partId, Guid operationId, CancellationToken cancellationToken) =>
        HandleAsync(request, partId, operationId, false, cancellationToken);

    /// <summary>Fences an uncertain correction or returns its committed outcome.</summary>
    /// <param name="request">HTTP request containing the original correction body and principal.</param>
    /// <param name="partId">The original part identifier.</param>
    /// <param name="operationId">The original operation identifier.</param>
    /// <param name="cancellationToken">Cancels the request.</param>
    /// <returns>The committed or cancelled outcome, or an HTTP error.</returns>
    public Task<IActionResult> CancelAsync(HttpRequest request, int partId, Guid operationId, CancellationToken cancellationToken) =>
        HandleAsync(request, partId, operationId, true, cancellationToken);

    private async Task<IActionResult> HandleAsync(HttpRequest request, int partId, Guid operationId, bool cancel, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        request.HttpContext.Response.Headers.CacheControl = "no-store";
        if (!setting.IsEnabled) return new NotFoundResult();
        if (cancel ? !HttpMethods.IsPost(request.Method) : !HttpMethods.IsPut(request.Method))
            return new StatusCodeResult(StatusCodes.Status405MethodNotAllowed);
        var principal = ClientPrincipal.Parse(request.Headers[ClientPrincipal.HeaderName]);
        if (principal is null || string.IsNullOrWhiteSpace(principal.UserId) ||
            string.IsNullOrWhiteSpace(principal.IdentityProvider) || string.IsNullOrWhiteSpace(principal.UserDetails))
            return new UnauthorizedResult();
        if (!principal.Roles.Contains("admin", StringComparer.OrdinalIgnoreCase))
            return new ObjectResult(new { message = "Only administrators can correct part metadata." }) { StatusCode = StatusCodes.Status403Forbidden };
        try
        {
            if (partId <= 0 || operationId == Guid.Empty) throw new ArgumentException("A positive part ID and non-empty operation ID are required.");
            var input = await ReadInputAsync(request, cancellationToken);
            if (!input.AcknowledgeUnreviewedDetails)
                throw new ArgumentException("Acknowledge that existing approvals do not review corrected details.");
            if (input.Details is null || input.Details.Name is null || input.Details.ApplicationDate is null ||
                input.ExpectedContentToken is null || input.ExpectedProductIds is null || input.Reason is null)
                throw new ArgumentException("The correction details, baseline, affected products and reason are required.");
            var details = new ProductPartDetails(input.Details.Name, input.Details.Description, input.Details.Manufacturer,
                input.Details.Designation, input.Details.ApplicationDate.Value);
            var actor = new ApprovalActor(principal.UserId, principal.IdentityProvider, principal.UserDetails);
            if (cancel)
            {
                var committed = await service.CancelAsync(operationId, partId, details, input.ExpectedContentToken,
                    input.ExpectedSubmissionId, input.ExpectedRowVersion, input.ExpectedProductIds, actor, principal.Roles, input.Reason, cancellationToken);
                return new OkObjectResult(new { partId, operationId, status = committed ? "committed" : "cancelled" });
            }
            var id = await service.CorrectAsync(operationId, partId, details, input.ExpectedContentToken,
                input.ExpectedSubmissionId, input.ExpectedRowVersion, input.ExpectedProductIds, actor, principal.Roles, input.Reason, cancellationToken);
            return new OkObjectResult(new { partId, operationId = id });
        }
        catch (JsonException)
        {
            return new BadRequestObjectResult(new { message = "Invalid correction JSON." });
        }
        catch (BadHttpRequestException ex)
        {
            return new ObjectResult(new { message = ex.Message }) { StatusCode = ex.StatusCode };
        }
        catch (ArgumentException ex)
        {
            return new BadRequestObjectResult(new { message = ex.Message });
        }
        catch (UnauthorizedAccessException ex)
        {
            return new ObjectResult(new { message = ex.Message }) { StatusCode = StatusCodes.Status403Forbidden };
        }
        catch (KeyNotFoundException)
        {
            return new NotFoundResult();
        }
        catch (DbUpdateConcurrencyException ex)
        {
            return new ConflictObjectResult(new { message = ex.Message });
        }
        catch (PartCorrectionConflictException ex)
        {
            return new ConflictObjectResult(new { message = ex.Message });
        }
    }

    private static async Task<CorrectionWriteInput> ReadInputAsync(HttpRequest request, CancellationToken cancellationToken)
    {
        if (!request.HasJsonContentType()) throw new ArgumentException("JSON content is required.");
        if (request.ContentLength > MaxBodyBytes) throw new BadHttpRequestException("Correction request is too large.", StatusCodes.Status413PayloadTooLarge);
        using var buffer = new MemoryStream();
        var chunk = new byte[4096];
        int count;
        while ((count = await request.Body.ReadAsync(chunk.AsMemory(), cancellationToken)) > 0)
        {
            if (buffer.Length + count > MaxBodyBytes) throw new BadHttpRequestException("Correction request is too large.", StatusCodes.Status413PayloadTooLarge);
            await buffer.WriteAsync(chunk.AsMemory(0, count), cancellationToken);
        }
        buffer.Position = 0;
        using var document = await JsonDocument.ParseAsync(buffer, cancellationToken: cancellationToken);
        ValidateUniqueProperties(document.RootElement);
        return document.RootElement.Deserialize<CorrectionWriteInput>(JsonOptions) ?? throw new JsonException("A correction object is required.");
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
