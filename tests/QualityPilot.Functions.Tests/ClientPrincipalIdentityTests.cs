using System.Text;
using QualityPilot.Functions.Security;

namespace QualityPilot.Functions.Tests;

public class ClientPrincipalIdentityTests
{
    [Fact]
    public void Parse_ValidSwaPrincipal_ExtractsUserIdentityAndRoles()
    {
        var json = "{\"identityProvider\":\"aad\",\"userId\":\"user-1\",\"userDetails\":\"alice@example.com\",\"userRoles\":[\"authenticated\",\"approver\"]}";
        var header = Convert.ToBase64String(Encoding.UTF8.GetBytes(json));

        var principal = ClientPrincipal.Parse(header);

        Assert.NotNull(principal);
        Assert.Equal("aad", principal.IdentityProvider);
        Assert.Equal("user-1", principal.UserId);
        Assert.Equal("alice@example.com", principal.UserDetails);
        Assert.Contains("approver", principal.Roles);
    }
}
