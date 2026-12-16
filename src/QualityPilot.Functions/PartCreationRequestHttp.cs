using System.Text.Json;
using System.Text.Json.Serialization;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using QualityPilot.Application.Approvals;
using QualityPilot.Application.ProductParts;
using QualityPilot.Functions.Security;
using QualityPilot.Infrastructure.Persistence;

namespace QualityPilot.Functions;

/// <summary>Controls the experimental part-creation recovery API.</summary>
public sealed class PartCreationApiSetting
{
    /// <summary>Parses the opt-in setting, defaulting to disabled.</summary>
    /// <param name="setting">The configured boolean value.</param>
    public PartCreationApiSetting(string? setting)
    {
        if (setting is null) IsEnabled = false;
        else if (bool.TryParse(setting, out var enabled)) IsEnabled = enabled;
        else throw new InvalidOperationException("Workflow:EnablePartCreationRecovery must be true or false.");
    }

    /// <summary>Whether the recovery API is enabled.</summary>
    public bool IsEnabled { get; }
}

/// <summary>A historical creation request result.</summary>
/// <param name="ProductId">The original product identifier.</param>
/// <param name="RequestId">The caller-generated request identifier.</param>
/// <param name="Status">Completed or Cancelled.</param>
/// <param name="Part">The historical creation snapshot, if completed.</param>
public sealed record PartCreationRequestView(int ProductId, Guid RequestId, string Status, ProductPartDto? Part);

internal sealed record PartCreationInput(string? Name, string? Description, string? Manufacturer, string? Designation, DateTime? ApplicationDate);

/// <summary>Translates authenticated part-creation recovery operations to persistence calls.</summary>
public sealed class PartCreationRequestHttp(PartCreationRequestService service, PartCreationApiSetting setting)
{
    private const int MaxBodyBytes = 65536;
    private static readonly JsonSerializerOptions JsonOptions = new(JsonSerializerDefaults.Web)
    {
        UnmappedMemberHandling = JsonUnmappedMemberHandling.Disallow
    };

    /// <summary>Gets, creates, or cancels an owner-scoped creation request.</summary>
    /// <param name="request">The HTTP request with its forwarded client principal.</param>
    /// <param name="productId">The original product identifier.</param>
    /// <param name="requestId">The caller-generated request identifier.</param>
    /// <param name="cancel">Whether the operation is cancellation.</param>
    /// <param name="cancellationToken">Cancels the operation.</param>
    /// <returns>The historical outcome or an HTTP error.</returns>
    public async Task<IActionResult> HandleAsync(HttpRequest request, int productId, Guid requestId, bool cancel,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        request.HttpContext.Response.Headers.CacheControl = "no-store";
        if (!setting.IsEnabled) return new NotFoundResult();
        if (cancel ? !HttpMethods.IsPost(request.Method) : !HttpMethods.IsGet(request.Method) && !HttpMethods.IsPut(request.Method))
            return new StatusCodeResult(StatusCodes.Status405MethodNotAllowed);
        var principal = ClientPrincipal.Parse(request.Headers[ClientPrincipal.HeaderName]);
        if (principal is null || string.IsNullOrWhiteSpace(principal.UserId) ||
            string.IsNullOrWhiteSpace(principal.IdentityProvider) || string.IsNullOrWhiteSpace(principal.UserDetails))
            return new UnauthorizedResult();
        if (!principal.Roles.Any(role => string.Equals(role, "editor", StringComparison.OrdinalIgnoreCase) ||
                                         string.Equals(role, "admin", StringComparison.OrdinalIgnoreCase)))
            return new ObjectResult(new { message = "Only editors and administrators can manage creation requests." }) { StatusCode = StatusCodes.Status403Forbidden };
        var actor = new ApprovalActor(principal.UserId, principal.IdentityProvider, principal.UserDetails);
        try
        {
            PartCreationOutcome? outcome;
            if (HttpMethods.IsGet(request.Method))
                outcome = await service.GetAsync(productId, requestId, actor, principal.Roles, cancellationToken);
            else
            {
                var details = await ReadDetailsAsync(request, cancellationToken);
                outcome = cancel
                    ? await service.CancelAsync(productId, requestId, details, actor, principal.Roles, cancellationToken)
                    : await service.CreateAsync(productId, requestId, details, actor, principal.Roles, cancellationToken);
            }
            return outcome is null ? new NotFoundResult() : new OkObjectResult(new PartCreationRequestView(productId, requestId,
                outcome.Part is null ? "Cancelled" : "Completed", outcome.Part));
        }
        catch (JsonException)
        {
            return new BadRequestObjectResult(new { message = "Invalid part creation JSON." });
        }
        catch (BadHttpRequestException ex)
        {
            return new ObjectResult(new { message = ex.Message }) { StatusCode = ex.StatusCode };
        }
        catch (UnauthorizedAccessException ex)
        {
            return new ObjectResult(new { message = ex.Message }) { StatusCode = StatusCodes.Status403Forbidden };
        }
        catch (ArgumentException ex)
        {
            return new BadRequestObjectResult(new { message = ex.Message });
        }
        catch (KeyNotFoundException)
        {
            return new NotFoundResult();
        }
        catch (PartCreationConflictException ex)
        {
            return new ConflictObjectResult(new { message = ex.Message });
        }
    }

    private static async Task<ProductPartDetails> ReadDetailsAsync(HttpRequest request, CancellationToken cancellationToken)
    {
        if (!request.HasJsonContentType()) throw new ArgumentException("JSON content is required.");
        if (request.ContentLength > MaxBodyBytes) throw new BadHttpRequestException("Part creation request is too large.", StatusCodes.Status413PayloadTooLarge);
        using var buffer = new MemoryStream();
        var chunk = new byte[4096];
        int count;
        while ((count = await request.Body.ReadAsync(chunk.AsMemory(), cancellationToken)) > 0)
        {
            if (buffer.Length + count > MaxBodyBytes) throw new BadHttpRequestException("Part creation request is too large.", StatusCodes.Status413PayloadTooLarge);
            await buffer.WriteAsync(chunk.AsMemory(0, count), cancellationToken);
        }
        buffer.Position = 0;
        var input = await JsonSerializer.DeserializeAsync<PartCreationInput>(buffer, JsonOptions, cancellationToken);
        if (input is null || input.Name is null || input.ApplicationDate is null)
            throw new ArgumentException("A name and application date are required.");
        return new ProductPartDetails(input.Name, input.Description, input.Manufacturer, input.Designation, input.ApplicationDate.Value);
    }
}
