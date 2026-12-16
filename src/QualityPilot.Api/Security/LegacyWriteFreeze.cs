using Microsoft.AspNetCore.Http;

namespace QualityPilot.Api.Security;

/// <summary>Optionally refuses HTTP writes while legacy mutation paths are not workflow-aware.</summary>
/// <remarks>This is an operational freeze, not authentication or a substitute for workflow enforcement.</remarks>
public sealed class LegacyWriteFreeze
{
    /// <summary>Parses the configured freeze setting, which defaults to false when absent.</summary>
    /// <param name="setting">The configured boolean value.</param>
    public LegacyWriteFreeze(string? setting)
    {
        if (setting is null)
        {
            IsEnabled = false;
        }
        else if (bool.TryParse(setting, out var enabled))
        {
            IsEnabled = enabled;
        }
        else
        {
            throw new InvalidOperationException("Workflow:FreezeLegacyWrites must be true or false.");
        }
    }

    /// <summary>Whether HTTP writes are frozen.</summary>
    public bool IsEnabled { get; }

    /// <summary>Responds with an error when the request is blocked by the freeze.</summary>
    /// <param name="context">The current HTTP request and response.</param>
    /// <returns>True when the request was blocked; false when processing may continue.</returns>
    public async Task<bool> TryRejectAsync(HttpContext context)
    {
        ArgumentNullException.ThrowIfNull(context);
        var method = context.Request.Method;
        if (!IsEnabled || HttpMethods.IsGet(method) || HttpMethods.IsHead(method) || HttpMethods.IsOptions(method))
        {
            return false;
        }
        context.Response.StatusCode = StatusCodes.Status503ServiceUnavailable;
        await context.Response.WriteAsJsonAsync(new { message = "Writes are temporarily disabled while the approval workflow is protected." }, context.RequestAborted);
        return true;
    }
}
