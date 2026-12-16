using System.Text;
using System.Text.Json;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using QualityPilot.Functions;
using QualityPilot.Functions.Security;
using QualityPilot.Infrastructure.Persistence;

namespace QualityPilot.Functions.Tests;

public sealed class PartCorrectionCopyAuditTests
{
    [Fact]
    public async Task ListAsync_DisabledOrUnauthorizedCaller_RejectsBeforeDatabaseAccess()
    {
        var options = new DbContextOptionsBuilder<ApplicationDbContext>().UseSqlServer("Server=localhost;Database=unused;Integrated Security=true").Options;
        var lookup = new PartCorrectionCopyAuditLookup(options);
        var disabled = new PartCorrectionCopyAuditFunction(lookup, new PartCorrectionAuditSetting(null));
        var request = Request("GET", "admin");
        Assert.IsType<NotFoundResult>(await disabled.ListAsync(request, 1, default));
        Assert.Equal("no-store", request.HttpContext.Response.Headers["Cache-Control"].ToString());

        var handler = new PartCorrectionCopyAuditFunction(lookup, new PartCorrectionAuditSetting("true"));
        request.Headers.Remove(ClientPrincipal.HeaderName);
        Assert.IsType<UnauthorizedResult>(await handler.ListAsync(request, 1, default));
        var forbidden = Assert.IsType<ObjectResult>(await handler.ListAsync(Request("GET", "reader"), 1, default));
        Assert.Equal(403, forbidden.StatusCode);
        Assert.IsType<BadRequestObjectResult>(await handler.ListAsync(Request("GET", "admin"), 0, default));
        foreach (var query in new[] { "?before=0", "?before=-1", "?before=abc", "?before=1&before=2" })
        {
            var invalid = Request("GET", "admin");
            invalid.QueryString = new QueryString(query);
            Assert.IsType<BadRequestObjectResult>(await handler.ListAsync(invalid, 1, default));
        }
        var invalidMethod = Assert.IsType<StatusCodeResult>(await handler.ListAsync(Request("POST", "admin"), 1, default));
        Assert.Equal(405, invalidMethod.StatusCode);
        await Assert.ThrowsAsync<UnauthorizedAccessException>(() => lookup.ListAsync(1, null, ["reader"], default));
    }

    private static HttpRequest Request(string method, string role)
    {
        var request = new DefaultHttpContext().Request;
        request.Method = method;
        var json = JsonSerializer.Serialize(new { userId = "user", identityProvider = "aad", userDetails = "User", userRoles = new[] { role } });
        request.Headers[ClientPrincipal.HeaderName] = Convert.ToBase64String(Encoding.UTF8.GetBytes(json));
        return request;
    }
}
