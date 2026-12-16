using System.Text.Json;
using Microsoft.AspNetCore.Http;
using QualityPilot.Api.Security;

namespace QualityPilot.Functions.Tests;

public sealed class LegacyWriteFreezeTests
{
    [Theory]
    [InlineData("POST", "/api/product-parts")]
    [InlineData("PUT", "/api/product-parts/1")]
    [InlineData("PUT", "/api/workflow/products/3/part-creations/00000000-0000-0000-0000-000000000001")]
    [InlineData("POST", "/api/workflow/products/3/part-creations/00000000-0000-0000-0000-000000000001/cancel")]
    [InlineData("DELETE", "/api/documents/1")]
    [InlineData("PATCH", "/api/approvals/1")]
    [InlineData("CUSTOM", "/api/products")]
    public async Task TryRejectAsync_EnabledForWrite_ReturnsServiceUnavailable(string method, string path)
    {
        var context = new DefaultHttpContext();
        context.Request.Method = method;
        context.Request.Path = path;
        context.Response.Body = new MemoryStream();

        var blocked = await new LegacyWriteFreeze("true").TryRejectAsync(context);

        Assert.True(blocked);
        Assert.Equal(StatusCodes.Status503ServiceUnavailable, context.Response.StatusCode);
        context.Response.Body.Position = 0;
        using var body = await JsonDocument.ParseAsync(context.Response.Body);
        Assert.Contains("Writes are temporarily disabled", body.RootElement.GetProperty("message").GetString());
    }

    [Theory]
    [InlineData("GET")]
    [InlineData("HEAD")]
    [InlineData("OPTIONS")]
    public async Task TryRejectAsync_EnabledForReadOrPreflight_AllowsRequest(string method)
    {
        var context = new DefaultHttpContext();
        context.Request.Method = method;

        Assert.False(await new LegacyWriteFreeze("TRUE").TryRejectAsync(context));
        Assert.Equal(StatusCodes.Status200OK, context.Response.StatusCode);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("false")]
    public async Task TryRejectAsync_Disabled_AllowsWrite(string? setting)
    {
        var context = new DefaultHttpContext();
        context.Request.Method = "DELETE";

        Assert.False(await new LegacyWriteFreeze(setting).TryRejectAsync(context));
        Assert.Equal(StatusCodes.Status200OK, context.Response.StatusCode);
    }

    [Theory]
    [InlineData("")]
    [InlineData("yes")]
    [InlineData("1")]
    public void Constructor_InvalidSetting_RejectsConfiguration(string setting)
    {
        Assert.Throws<InvalidOperationException>(() => new LegacyWriteFreeze(setting));
    }

    [Fact]
    public async Task TryRejectAsync_NullContext_RejectsArgument()
    {
        await Assert.ThrowsAsync<ArgumentNullException>(() => new LegacyWriteFreeze("true").TryRejectAsync(null!));
    }
}
