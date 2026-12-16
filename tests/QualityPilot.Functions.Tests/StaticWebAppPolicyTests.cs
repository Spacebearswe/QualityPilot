using System.Text.Json;
using QualityPilot.Functions.Security;

namespace QualityPilot.Functions.Tests;

public class StaticWebAppPolicyTests
{
    [Fact]
    public void Routes_WildcardsInApiPatterns_AppearOnlyAtTheEnd()
    {
        using var config = LoadConfig();
        foreach (var route in config.RootElement.GetProperty("routes").EnumerateArray())
        {
            var pattern = route.GetProperty("route").GetString()!;
            if (!pattern.StartsWith("/api", StringComparison.OrdinalIgnoreCase))
                continue;

            var wildcard = pattern.IndexOf('*');
            Assert.True(wildcard < 0 || wildcard == pattern.Length - 1, $"Unsupported API route: {pattern}");
        }
    }

    [Theory]
    [InlineData("GET", "/api/corrections/admin/products/3/audit", "admin", true)]
    [InlineData("GET", "/api/corrections/admin/products/3/audit", "reader", false)]
    [InlineData("GET", "/api/corrections/admin/parts/3/audit", "admin", true)]
    [InlineData("GET", "/api/corrections/admin/parts/3/copies/audit", "admin", true)]
    [InlineData("GET", "/api/corrections/admin/parts/3/copies/audit", "reader", false)]
    [InlineData("GET", "/api/corrections/admin/parts/3/copies/audit", "editor", false)]
    [InlineData("GET", "/api/corrections/admin/parts/3/copies/audit", "approver", false)]
    [InlineData("GET", "/api/corrections/admin/parts/3/audit", "editor", false)]
    [InlineData("GET", "/api/corrections/admin/parts/3/audit", "approver", false)]
    [InlineData("GET", "/api/corrections/admin/parts/3/preparation", "admin", true)]
    [InlineData("GET", "/api/corrections/admin/parts/3/preparation", "reader", false)]
    [InlineData("GET", "/api/corrections/admin/parts/3/preparation", "editor", false)]
    [InlineData("GET", "/api/corrections/admin/parts/3/preparation", "approver", false)]
    [InlineData("PUT", "/api/corrections/admin/parts/3/operations/00000000-0000-0000-0000-000000000001", "admin", true)]
    [InlineData("PUT", "/api/corrections/admin/parts/3/operations/00000000-0000-0000-0000-000000000001", "editor", false)]
    [InlineData("PUT", "/api/corrections/admin/parts/3/operations/00000000-0000-0000-0000-000000000001", "approver", false)]
    [InlineData("POST", "/api/corrections/admin/parts/3/operations/00000000-0000-0000-0000-000000000001/cancel", "admin", true)]
    [InlineData("POST", "/api/corrections/admin/parts/3/operations/00000000-0000-0000-0000-000000000001/cancel", "reader", false)]
    [InlineData("POST", "/api/corrections/admin/parts/3/operations/00000000-0000-0000-0000-000000000001/cancel", "editor", false)]
    [InlineData("POST", "/api/corrections/admin/parts/3/operations/00000000-0000-0000-0000-000000000001/cancel", "approver", false)]
    [InlineData("POST", "/api/corrections/admin/parts/3/products/7/copies/00000000-0000-0000-0000-000000000001", "admin", true)]
    [InlineData("POST", "/api/corrections/admin/parts/3/products/7/copies/00000000-0000-0000-0000-000000000001", "reader", false)]
    [InlineData("POST", "/api/corrections/admin/parts/3/products/7/copies/00000000-0000-0000-0000-000000000001", "editor", false)]
    [InlineData("POST", "/api/corrections/admin/parts/3/products/7/copies/00000000-0000-0000-0000-000000000001", "approver", false)]
    [InlineData("POST", "/api/corrections/admin/parts/3/products/7/copies/00000000-0000-0000-0000-000000000001/cancel", "admin", true)]
    [InlineData("POST", "/api/corrections/admin/parts/3/products/7/copies/00000000-0000-0000-0000-000000000001/cancel", "reader", false)]
    [InlineData("POST", "/api/corrections/admin/parts/3", "admin", true)]
    [InlineData("POST", "/api/corrections/admin/parts/3", "editor", false)]
    [InlineData("POST", "/api/corrections/admin", "approver", false)]
    [InlineData("PATCH", "/api/corrections/admin/parts/3", "admin", false)]
    [InlineData("POST", "/api/workflow/parts/3/change-requests", "reader", true)]
    [InlineData("POST", "/api/workflow/parts/3/submit", "reader", false)]
    [InlineData("POST", "/api/workflow/parts/3/submit", "editor", true)]
    [InlineData("POST", "/api/workflow/change-requests/7/review", "approver", true)]
    [InlineData("POST", "/api/workflow/change-requests/7/apply", "approver", false)]
    [InlineData("POST", "/api/workflow/change-requests/7/apply", "admin", true)]
    [InlineData("POST", "/api/workflow/submissions/1/decide", "approver", true)]
    [InlineData("POST", "/api/workflow/submissions/1/correction", "approver", false)]
    [InlineData("POST", "/api/workflow/submissions/1/correction", "admin", true)]
    [InlineData("PUT", "/api/workflow/parts/3/draft", "editor", true)]
    [InlineData("PUT", "/api/workflow/parts/3/draft", "approver", false)]
    [InlineData("GET", "/api/workflow/parts/3/usable", "reader", true)]
    [InlineData("GET", "/api/workflow/products/3/part-creations/00000000-0000-0000-0000-000000000001", "reader", false)]
    [InlineData("GET", "/api/workflow/products/3/part-creations/00000000-0000-0000-0000-000000000001", "approver", false)]
    [InlineData("GET", "/api/workflow/products/3/part-creations/00000000-0000-0000-0000-000000000001", "editor", true)]
    [InlineData("PUT", "/api/workflow/products/3/part-creations/00000000-0000-0000-0000-000000000001", "editor", true)]
    [InlineData("POST", "/api/workflow/products/3/part-creations/00000000-0000-0000-0000-000000000001/cancel", "admin", true)]
    [InlineData("POST", "/api/workflow/products/3/part-creations/00000000-0000-0000-0000-000000000001/cancel", "approver", false)]
    [InlineData("GET", "/api/workflow/parts/3/upload-reservations", "editor", true)]
    [InlineData("GET", "/api/workflow/parts/3/upload-reservations", "admin", true)]
    [InlineData("GET", "/api/workflow/parts/3/upload-reservations", "reader", false)]
    [InlineData("GET", "/api/workflow/parts/3/upload-reservations", "approver", false)]
    [InlineData("GET", "/api/workflow/parts/3/upload-reservations", "authenticated", false)]
    [InlineData("GET", "/api/workflow/parts/3/upload-reservations", "anonymous", false)]
    [InlineData("GET", "/api/workflow/parts/3/upload-reservations/00000000-0000-0000-0000-000000000001", "reader", false)]
    [InlineData("GET", "/api/workflow/parts/3/upload-reservations/00000000-0000-0000-0000-000000000001", "approver", false)]
    [InlineData("GET", "/api/workflow/parts/3/upload-reservations/00000000-0000-0000-0000-000000000001", "editor", true)]
    [InlineData("GET", "/api/workflow/parts/3/upload-reservations/00000000-0000-0000-0000-000000000001", "admin", true)]
    [InlineData("GET", "/api/workflow/parts/3/upload-reservations/00000000-0000-0000-0000-000000000001", "authenticated", false)]
    [InlineData("GET", "/api/workflow/parts/3/upload-reservations/00000000-0000-0000-0000-000000000001", "anonymous", false)]
    [InlineData("PUT", "/api/workflow/parts/3/upload-reservations/00000000-0000-0000-0000-000000000001/Document", "editor", true)]
    [InlineData("DELETE", "/api/workflow/parts/3/upload-reservations/00000000-0000-0000-0000-000000000001/Picture", "admin", true)]
    [InlineData("PUT", "/api/workflow/parts/3/upload-reservations/00000000-0000-0000-0000-000000000001/Document", "reader", false)]
    [InlineData("DELETE", "/api/workflow/parts/3/upload-reservations/00000000-0000-0000-0000-000000000001/Picture", "approver", false)]
    [InlineData("PUT", "/api/workflow/parts/3/upload-reservations/00000000-0000-0000-0000-000000000001/Document", "anonymous", false)]
    [InlineData("POST", "/api/workflow/parts/3/upload-reservations/00000000-0000-0000-0000-000000000001/Document/complete", "editor", true)]
    [InlineData("POST", "/api/workflow/parts/3/upload-reservations/00000000-0000-0000-0000-000000000001/Picture/complete", "admin", true)]
    [InlineData("POST", "/api/workflow/parts/3/upload-reservations/00000000-0000-0000-0000-000000000001/Document/complete", "approver", false)]
    [InlineData("POST", "/api/workflow/parts/3/upload-reservations/00000000-0000-0000-0000-000000000001/Document/complete", "reader", false)]
    [InlineData("GET", "/api/workflow/parts/3/content-token", "reader", true)]
    [InlineData("GET", "/api/workflow/parts/3/content-token", "editor", true)]
    [InlineData("GET", "/api/workflow/parts/3/content-token", "approver", true)]
    [InlineData("GET", "/api/workflow/parts/3/content-token", "admin", true)]
    [InlineData("GET", "/api/workflow/parts/3/content-token", "authenticated", false)]
    [InlineData("GET", "/api/workflow/parts/3/content-token", "anonymous", false)]
    [InlineData("GET", "/api/workflow/parts/3/audit", "reader", true)]
    [InlineData("GET", "/api/workflow/parts/3/audit", "editor", true)]
    [InlineData("GET", "/api/workflow/parts/3/audit", "approver", true)]
    [InlineData("GET", "/api/workflow/parts/3/audit", "admin", true)]
    [InlineData("GET", "/api/workflow/parts/3/audit", "authenticated", false)]
    [InlineData("GET", "/api/workflow/parts/3/audit", "anonymous", false)]
    [InlineData("GET", "/api/workflow/parts/3/submission", "reader", true)]
    [InlineData("GET", "/api/workflow/parts/3/submission", "editor", true)]
    [InlineData("GET", "/api/workflow/parts/3/submission", "approver", true)]
    [InlineData("GET", "/api/workflow/parts/3/submission", "admin", true)]
    [InlineData("GET", "/api/workflow/parts/3/submission", "authenticated", false)]
    [InlineData("GET", "/api/workflow/parts/3/submission", "anonymous", false)]
    [InlineData("POST", "/api/workflow/parts/3/change-requests", "authenticated", false)]
    [InlineData("POST", "/api/workflow/parts/3/change-requests", "anonymous", false)]
    [InlineData("PATCH", "/api/workflow/parts/3/draft", "admin", false)]
    public void CombinedPolicy_WorkflowRequest_EnforcesExpectedRoles(string method, string path, string role, bool expected)
    {
        using var config = LoadConfig();
        var platformAllows = PlatformAllows(config.RootElement, method, path, role);

        Assert.Equal(expected, platformAllows && ApiRolePolicy.IsAllowed(method, path, [role]));
        if (ApiRolePolicy.IsAllowed(method, path, [role]))
            Assert.True(platformAllows, $"Platform unexpectedly blocks {role} on {method} {path}.");
    }

    [Theory]
    [InlineData("GET", "/api/workflow/parts/3/usable")]
    [InlineData("POST", "/api/workflow/parts/3/change-requests")]
    [InlineData("PUT", "/api/workflow/parts/3/draft")]
    [InlineData("DELETE", "/api/workflow/parts/3/draft/attachments/1")]
    [InlineData("PATCH", "/api/workflow/parts/3/draft")]
    public void PlatformPolicy_WorkflowRequest_DeniesAnonymous(string method, string path)
    {
        using var config = LoadConfig();

        Assert.False(PlatformAllows(config.RootElement, method, path, "anonymous"));
    }

    private static JsonDocument LoadConfig() =>
        JsonDocument.Parse(File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "staticwebapp.config.json")));

    private static bool PlatformAllows(JsonElement config, string method, string path, string role)
    {
        foreach (var rule in config.GetProperty("routes").EnumerateArray())
        {
            var pattern = rule.GetProperty("route").GetString()!;
            var matchesPath = pattern.EndsWith('*')
                ? path.StartsWith(pattern[..^1], StringComparison.OrdinalIgnoreCase)
                : path.Equals(pattern, StringComparison.OrdinalIgnoreCase);
            var matchesMethod = !rule.TryGetProperty("methods", out var methods) ||
                methods.EnumerateArray().Any(item => string.Equals(item.GetString(), method, StringComparison.OrdinalIgnoreCase));
            if (!matchesPath || !matchesMethod)
                continue;

            return !rule.TryGetProperty("allowedRoles", out var roles) ||
                roles.EnumerateArray().Any(item => string.Equals(item.GetString(), role, StringComparison.OrdinalIgnoreCase));
        }

        return true;
    }
}
