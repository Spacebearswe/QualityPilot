using Microsoft.AspNetCore.Http;
using Microsoft.Azure.Functions.Worker;
using Microsoft.Azure.Functions.Worker.Middleware;

namespace QualityPilot.Functions.Security;

/// <summary>
/// Second authorization layer. Every function is anonymous at the Functions level, so this middleware refuses
/// requests whose forwarded client principal does not carry a role allowed for the method and path.
/// The principal comes from the same platform as the route rules, so it narrows but cannot replace them.
/// </summary>
public sealed class ClientPrincipalAuthorizationMiddleware : IFunctionsWorkerMiddleware
{
    /// <inheritdoc />
    public async Task Invoke(FunctionContext context, FunctionExecutionDelegate next)
    {
        var httpContext = context.GetHttpContext();
        if (httpContext is null)
        {
            await next(context);
            return;
        }

        var request = httpContext.Request;
        var principal = ClientPrincipal.Parse(request.Headers[ClientPrincipal.HeaderName]);
        if (principal is null)
        {
            httpContext.Response.StatusCode = StatusCodes.Status401Unauthorized;
            return;
        }

        if (!ApiRolePolicy.IsAllowed(request.Method, request.Path.Value ?? string.Empty, principal.Roles))
        {
            httpContext.Response.StatusCode = StatusCodes.Status403Forbidden;
            return;
        }

        await next(context);
    }
}
