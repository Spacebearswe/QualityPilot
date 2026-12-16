using System.Text.Json;
using System.Text.Json.Serialization;

namespace QualityPilot.Functions.Security;

/// <summary>The signed-in user that Azure Static Web Apps forwards in the <c>x-ms-client-principal</c> header.</summary>
/// <param name="UserRoles">The roles assigned to the user, including the built-in anonymous and authenticated roles.</param>
public sealed record ClientPrincipal(
    [property: JsonPropertyName("userRoles")] IReadOnlyList<string>? UserRoles,
    [property: JsonPropertyName("userId")] string? UserId = null,
    [property: JsonPropertyName("identityProvider")] string? IdentityProvider = null,
    [property: JsonPropertyName("userDetails")] string? UserDetails = null)
{
    /// <summary>The header that carries the base64-encoded principal.</summary>
    public const string HeaderName = "x-ms-client-principal";

    /// <summary>Decodes the header value, returning <see langword="null"/> if it is missing or malformed.</summary>
    /// <param name="headerValue">The raw base64 header value.</param>
    public static ClientPrincipal? Parse(string? headerValue)
    {
        if (string.IsNullOrWhiteSpace(headerValue))
        {
            return null;
        }

        try
        {
            var json = Convert.FromBase64String(headerValue);
            return JsonSerializer.Deserialize<ClientPrincipal>(json);
        }
        catch (Exception ex) when (ex is FormatException or JsonException)
        {
            return null;
        }
    }

    /// <summary>The user's roles, or an empty sequence if the header carried none.</summary>
    public IEnumerable<string> Roles => UserRoles ?? [];
}
