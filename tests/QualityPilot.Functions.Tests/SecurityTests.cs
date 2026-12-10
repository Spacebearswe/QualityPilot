using System.Text;
using QualityPilot.Functions.Security;

namespace QualityPilot.Functions.Tests;

public class ApiRolePolicyTests
{
    [Theory]
    [InlineData("GET", "/api/products", "reader", true)]
    [InlineData("HEAD", "/api/products", "reader", true)]
    [InlineData("GET", "/api/approvals", "approver", true)]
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
