using System.Text;
using QualityPilot.Functions.Security;

namespace QualityPilot.Functions.Tests;

public class ApiRolePolicyTests
{
    [Theory]
    [InlineData("GET", "/api/products", "reader", true)]
    [InlineData("HEAD", "/api/products", "reader", true)]
    [InlineData("GET", "/api/approvals", "approver", true)]
    [InlineData("GET", "/api/corrections/admin/products/3/audit", "admin", true)]
    [InlineData("GET", "/api/corrections/admin/parts/3/audit", "admin", true)]
    [InlineData("GET", "/api/corrections/admin/parts/3/copies/audit", "admin", true)]
    [InlineData("GET", "/api/corrections/admin/parts/3/copies/audit", "reader", false)]
    [InlineData("GET", "/api/corrections/admin/parts/3/audit", "reader", false)]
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
    [InlineData("POST", "/api/corrections/admin/parts/3/products/7/copies/00000000-0000-0000-0000-000000000001", "editor", false)]
    [InlineData("GET", "/API/CORRECTIONS/ADMIN/parts/3", "editor", false)]
    [InlineData("POST", "/api/corrections/admin/parts/3", "admin", true)]
    [InlineData("POST", "/api/corrections/admin/parts/3", "editor", false)]
    [InlineData("POST", "/api/corrections/admin", "approver", false)]
    [InlineData("POST", "/api/corrections/admin", "reader", false)]
    [InlineData("PATCH", "/api/corrections/admin/parts/3", "admin", false)]
    [InlineData("POST", "/api/products", "reader", false)]
    [InlineData("POST", "/api/products", "approver", false)]
    [InlineData("POST", "/api/products", "editor", true)]
    [InlineData("PUT", "/api/products/3", "admin", true)]
    [InlineData("DELETE", "/api/products/3/documents/1", "editor", true)]
    [InlineData("POST", "/api/products/3/documents/upload-multipart", "reader", false)]
    [InlineData("POST", "/api/approvals", "editor", false)]
    [InlineData("POST", "/api/approvals", "approver", true)]
    [InlineData("PUT", "/api/approvals/1", "approver", true)]
    [InlineData("DELETE", "/api/approval-types/1", "approver", true)]
    [InlineData("POST", "/api/approval-types", "editor", false)]
    [InlineData("POST", "/api/approvals", "admin", true)]
    [InlineData("POST", "/api/workflow/parts/3/submit", "editor", true)]
    [InlineData("POST", "/api/workflow/parts/3/submit", "reader", false)]
    [InlineData("PUT", "/api/workflow/parts/3/draft", "editor", true)]
    [InlineData("PUT", "/api/workflow/parts/3/draft", "reader", false)]
    [InlineData("POST", "/api/workflow/parts/3/draft/attachments", "editor", true)]
    [InlineData("POST", "/api/workflow/parts/3/draft/attachments", "approver", false)]
    [InlineData("POST", "/api/workflow/parts/3/draft/submit", "admin", true)]
    [InlineData("POST", "/api/workflow/parts/3/locked-change", "admin", true)]
    [InlineData("POST", "/api/workflow/parts/3/locked-change", "approver", false)]
    [InlineData("POST", "/api/workflow/parts/3/change-requests", "reader", true)]
    [InlineData("POST", "/api/workflow/parts/3/change-requests", "authenticated", false)]
    [InlineData("POST", "/api/workflow/change-requests/7/review", "approver", true)]
    [InlineData("POST", "/api/workflow/change-requests/7/review", "editor", false)]
    [InlineData("POST", "/api/workflow/change-requests/7/apply", "admin", true)]
    [InlineData("POST", "/api/workflow/change-requests/7/apply", "approver", false)]
    [InlineData("GET", "/api/workflow/parts/3/usable", "reader", true)]
    [InlineData("GET", "/api/workflow/parts/3/usable", "anonymous", false)]
    [InlineData("GET", "/api/workflow/products/3/part-creations/00000000-0000-0000-0000-000000000001", "editor", true)]
    [InlineData("HEAD", "/API/WORKFLOW/PRODUCTS/3/PART-CREATIONS/00000000-0000-0000-0000-000000000001", "admin", true)]
    [InlineData("GET", "/api/workflow/products/3/part-creations/00000000-0000-0000-0000-000000000001", "reader", false)]
    [InlineData("GET", "/api/workflow/products/3/part-creations/00000000-0000-0000-0000-000000000001", "approver", false)]
    [InlineData("PUT", "/api/workflow/products/3/part-creations/00000000-0000-0000-0000-000000000001", "editor", true)]
    [InlineData("POST", "/api/workflow/products/3/part-creations/00000000-0000-0000-0000-000000000001/cancel", "admin", true)]
    [InlineData("POST", "/api/workflow/products/3/part-creations/00000000-0000-0000-0000-000000000001/cancel", "approver", false)]
    [InlineData("GET", "/api/workflow/parts/3/upload-reservations", "editor", true)]
    [InlineData("GET", "/api/workflow/parts/3/upload-reservations", "admin", true)]
    [InlineData("GET", "/api/workflow/parts/3/upload-reservations", "reader", false)]
    [InlineData("GET", "/api/workflow/parts/3/upload-reservations", "approver", false)]
    [InlineData("GET", "/api/workflow/parts/3/upload-reservations", "authenticated", false)]
    [InlineData("GET", "/api/workflow/parts/3/upload-reservations", "anonymous", false)]
    [InlineData("GET", "/api/workflow/parts/3/upload-reservations/00000000-0000-0000-0000-000000000001", "editor", true)]
    [InlineData("HEAD", "/API/WORKFLOW/PARTS/3/UPLOAD-RESERVATIONS/00000000-0000-0000-0000-000000000001", "admin", true)]
    [InlineData("GET", "/api/workflow/parts/3/upload-reservations/00000000-0000-0000-0000-000000000001", "reader", false)]
    [InlineData("GET", "/api/workflow/parts/3/upload-reservations/00000000-0000-0000-0000-000000000001", "approver", false)]
    [InlineData("GET", "/api/workflow/parts/3/upload-reservations/00000000-0000-0000-0000-000000000001", "authenticated", false)]
    [InlineData("GET", "/api/workflow/parts/3/upload-reservations/00000000-0000-0000-0000-000000000001", "anonymous", false)]
    [InlineData("PUT", "/api/workflow/parts/3/upload-reservations/00000000-0000-0000-0000-000000000001/Document", "editor", true)]
    [InlineData("DELETE", "/api/workflow/parts/3/upload-reservations/00000000-0000-0000-0000-000000000001/Picture", "admin", true)]
    [InlineData("PUT", "/api/workflow/parts/3/upload-reservations/00000000-0000-0000-0000-000000000001/Document", "reader", false)]
    [InlineData("DELETE", "/api/workflow/parts/3/upload-reservations/00000000-0000-0000-0000-000000000001/Picture", "approver", false)]
    [InlineData("PUT", "/api/workflow/parts/3/upload-reservations/00000000-0000-0000-0000-000000000001/Document", "authenticated", false)]
    [InlineData("DELETE", "/api/workflow/parts/3/upload-reservations/00000000-0000-0000-0000-000000000001/Picture", "anonymous", false)]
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
    [InlineData("POST", "/api/workflow/submissions/00000000-0000-0000-0000-000000000001/decide", "approver", true)]
    [InlineData("POST", "/api/workflow/submissions/00000000-0000-0000-0000-000000000001/decide", "editor", false)]
    [InlineData("POST", "/api/workflow/submissions/00000000-0000-0000-0000-000000000001/correction", "admin", true)]
    [InlineData("POST", "/api/workflow/submissions/00000000-0000-0000-0000-000000000001/correction", "approver", false)]
    [InlineData("POST", "/API/Approvals", "editor", false)]
    [InlineData("GET", "/api/products", "anonymous", false)]
    [InlineData("GET", "/api/products", "authenticated", false)]
    [InlineData("GET", "/api/products", "reserved_no_api_access", false)]
    [InlineData("PATCH", "/api/products", "admin", false)]
    [InlineData("OPTIONS", "/api/products", "admin", false)]
    public void IsAllowed_FollowsRouteRules(string method, string path, string role, bool expected)
    {
        Assert.Equal(expected, ApiRolePolicy.IsAllowed(method, path, [role]));
    }

    [Fact]
    public void IsAllowed_AllowsWhenAnyRoleMatches()
    {
        Assert.True(ApiRolePolicy.IsAllowed("POST", "/api/approvals", ["authenticated", "editor", "approver"]));
    }

    [Fact]
    public void IsAllowed_DeniesWithoutRoles()
    {
        Assert.False(ApiRolePolicy.IsAllowed("GET", "/api/products", []));
    }

    [Fact]
    public void IsAllowed_DoesNotTreatSimilarPathAsApprovalPath()
    {
        Assert.False(ApiRolePolicy.IsAllowed("POST", "/api/approvalsx", ["approver"]));
    }

    [Fact]
    public void IsAllowed_AllowsWorkflowReadToEveryApplicationRole()
    {
        Assert.True(ApiRolePolicy.IsAllowed("GET", "/api/workflow/submissions/00000000-0000-0000-0000-000000000001", ["reader"]));
        Assert.True(ApiRolePolicy.IsAllowed("GET", "/api/workflow/submissions/00000000-0000-0000-0000-000000000001", ["admin"]));
    }
}

public class ClientPrincipalTests
{
    private static string Encode(string json) => Convert.ToBase64String(Encoding.UTF8.GetBytes(json));

    [Fact]
    public void Parse_ReadsRoles()
    {
        var header = Encode("""{"identityProvider":"aad","userId":"u","userRoles":["editor","anonymous","authenticated"]}""");

        var principal = ClientPrincipal.Parse(header);

        Assert.NotNull(principal);
        Assert.Equal(["editor", "anonymous", "authenticated"], principal.Roles);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("   ")]
    [InlineData("not base64!")]
    public void Parse_ReturnsNullForMissingOrMalformedHeader(string? header)
    {
        Assert.Null(ClientPrincipal.Parse(header));
    }

    [Fact]
    public void Parse_ReturnsNullForInvalidJson()
    {
        Assert.Null(ClientPrincipal.Parse(Encode("not json")));
    }

    [Fact]
    public void Roles_IsEmptyWhenNoRolesWereSent()
    {
        var principal = ClientPrincipal.Parse(Encode("""{"identityProvider":"aad"}"""));

        Assert.NotNull(principal);
        Assert.Empty(principal.Roles);
    }
}
