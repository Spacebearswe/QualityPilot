namespace QualityPilot.Functions.Security;

/// <summary>
/// Role policy for the managed API. Static Web Apps restricts workflow writes to application roles;
/// this policy enforces the narrower operation-specific roles the platform's wildcard rules cannot express.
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
            (true, _) when IsAdminCorrectionPath(path) => ["admin"],
            (_, true) when IsAdminCorrectionPath(path) => ["admin"],
            (true, _) when IsWorkflowCreationPath(path) => WriteRoles,
            (_, true) when IsWorkflowCreationPath(path) => WriteRoles,
            (true, _) when IsWorkflowUploadReservationPath(path) => WriteRoles,
            (_, true) when IsWorkflowUploadReservationPath(path) => WriteRoles,
            (_, true) when IsWorkflowChangeRequestReviewPath(path) => path.EndsWith("/apply", StringComparison.OrdinalIgnoreCase)
                ? ["admin"] : ApprovalWriteRoles,
            (_, true) when IsWorkflowChangeRequestCreatePath(path) => ReadRoles,
            (_, true) when IsWorkflowLockedChangePath(path) => ["admin"],
            (_, true) when IsWorkflowDraftPath(path) => ["editor", "admin"],
            (_, true) when IsWorkflowDecisionPath(path) => path.EndsWith("/correction", StringComparison.OrdinalIgnoreCase)
                ? ["admin"] : ApprovalWriteRoles,
            (_, true) when IsWorkflowSubmissionPath(path) => ["editor", "admin"],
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

    private static bool IsAdminCorrectionPath(string path) =>
        path.Equals("/api/corrections/admin", StringComparison.OrdinalIgnoreCase) ||
        path.StartsWith("/api/corrections/admin/", StringComparison.OrdinalIgnoreCase);

    private static bool IsWorkflowLockedChangePath(string path) =>
        path.StartsWith("/api/workflow/parts/", StringComparison.OrdinalIgnoreCase) &&
        path.EndsWith("/locked-change", StringComparison.OrdinalIgnoreCase);

    private static bool IsWorkflowCreationPath(string path) =>
        path.StartsWith("/api/workflow/products/", StringComparison.OrdinalIgnoreCase) &&
        path.Contains("/part-creations/", StringComparison.OrdinalIgnoreCase);

    private static bool IsWorkflowUploadReservationPath(string path) =>
        path.StartsWith("/api/workflow/parts/", StringComparison.OrdinalIgnoreCase) &&
        (path.EndsWith("/upload-reservations", StringComparison.OrdinalIgnoreCase) ||
         path.Contains("/upload-reservations/", StringComparison.OrdinalIgnoreCase));

    private static bool IsWorkflowChangeRequestCreatePath(string path) =>
        path.StartsWith("/api/workflow/parts/", StringComparison.OrdinalIgnoreCase) &&
        path.EndsWith("/change-requests", StringComparison.OrdinalIgnoreCase);

    private static bool IsWorkflowChangeRequestReviewPath(string path) =>
        path.StartsWith("/api/workflow/change-requests/", StringComparison.OrdinalIgnoreCase);

    private static bool IsWorkflowDraftPath(string path) =>
        path.StartsWith("/api/workflow/parts/", StringComparison.OrdinalIgnoreCase) &&
        path.Contains("/draft", StringComparison.OrdinalIgnoreCase);

    private static bool IsWorkflowSubmissionPath(string path) =>
        path.StartsWith("/api/workflow/parts/", StringComparison.OrdinalIgnoreCase) &&
        path.EndsWith("/submit", StringComparison.OrdinalIgnoreCase);

    private static bool IsWorkflowDecisionPath(string path) =>
        path.StartsWith("/api/workflow/submissions/", StringComparison.OrdinalIgnoreCase) &&
        (path.EndsWith("/decide", StringComparison.OrdinalIgnoreCase) ||
         path.EndsWith("/correction", StringComparison.OrdinalIgnoreCase));

    private static bool IsApprovalPath(string path) =>
        ApprovalPaths.Any(prefix =>
            path.Equals(prefix, StringComparison.OrdinalIgnoreCase) ||
            path.StartsWith(prefix + "/", StringComparison.OrdinalIgnoreCase));
}
