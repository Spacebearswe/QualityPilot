namespace QualityPilot.Functions.Security;

/// <summary>
/// Role policy for the managed API. It mirrors the route rules in <c>staticwebapp.config.json</c> so that
/// the API still refuses a caller if the platform's route evaluation lets a request through by mistake.
/// </summary>
public static class ApiRolePolicy
{
    private static readonly string[] ReadRoles = ["reader", "editor", "approver", "admin"];
    private static readonly string[] WriteRoles = ["editor", "admin"];
    private static readonly string[] ApprovalWriteRoles = ["approver", "admin"];

    private static readonly string[] ApprovalPaths = ["/api/approvals", "/api/approval-types"];

    /// <summary>Returns the roles that may call the method on the path, or an empty array if none may.</summary>
    /// <param name="method">The HTTP method.</param>
    /// <param name="path">The request path, for example <c>/api/products</c>.</param>
    public static IReadOnlyList<string> AllowedRoles(string method, string path)
    {
        var isWrite = method.ToUpperInvariant() is "POST" or "PUT" or "DELETE";
        var isRead = method.ToUpperInvariant() is "GET" or "HEAD";

        return (isRead, isWrite) switch
        {
            (_, true) when IsApprovalPath(path) => ApprovalWriteRoles,
            (true, _) => ReadRoles,
            (_, true) => WriteRoles,
            _ => []
        };
    }

    /// <summary>Checks whether any of the caller's roles may call the method on the path.</summary>
    /// <param name="method">The HTTP method.</param>
    /// <param name="path">The request path.</param>
    /// <param name="userRoles">The roles taken from the client principal.</param>
    public static bool IsAllowed(string method, string path, IEnumerable<string> userRoles)
    {
        var allowed = AllowedRoles(method, path);
        return userRoles.Any(role => allowed.Contains(role, StringComparer.OrdinalIgnoreCase));
    }

    private static bool IsApprovalPath(string path) =>
        ApprovalPaths.Any(prefix =>
            path.Equals(prefix, StringComparison.OrdinalIgnoreCase) ||
            path.StartsWith(prefix + "/", StringComparison.OrdinalIgnoreCase));
}
