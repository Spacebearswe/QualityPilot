using System.Data.Common;
using System.Text;
using System.Text.Json;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Data.SqlClient;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Diagnostics;
using QualityPilot.Domain.Entities;
using QualityPilot.Functions;
using QualityPilot.Functions.Security;
using QualityPilot.Infrastructure.Persistence;

namespace QualityPilot.Functions.Tests;

[Collection("SQL approval workflow")]
public sealed class PartCreationRequestHttpTests
{
    private const string Details = "{\"name\":\"Created\",\"description\":\"notes\",\"manufacturer\":\"\",\"designation\":\"\",\"applicationDate\":\"2026-01-02T03:04:05Z\"}";

    [Fact]
    public void Setting_InvalidValue_ThrowsAndMissingDefaultsOff()
    {
        Assert.False(new PartCreationApiSetting(null).IsEnabled);
        Assert.True(new PartCreationApiSetting("true").IsEnabled);
        Assert.Throws<InvalidOperationException>(() => new PartCreationApiSetting("invalid"));
    }

    [Fact]
    public async Task HandleAsync_DisabledOrUnauthenticated_RejectsWithoutDatabase()
    {
        var options = new DbContextOptionsBuilder<ApplicationDbContext>().UseSqlServer("Server=127.0.0.1,1;Database=unused;Integrated Security=true;Connect Timeout=1;TrustServerCertificate=true").Options;
        var disabled = new PartCreationRequestHttp(new PartCreationRequestService(options), new PartCreationApiSetting(null));
        var request = Request("PUT", "editor", "owner", Details);
        Assert.IsType<NotFoundResult>(await disabled.HandleAsync(request, 1, Guid.NewGuid(), false, default));
        Assert.Equal("no-store", request.HttpContext.Response.Headers.CacheControl.ToString());
        var handler = new PartCreationRequestHttp(new PartCreationRequestService(options), new PartCreationApiSetting("true"));
        request.Headers.Remove(ClientPrincipal.HeaderName);
        Assert.IsType<UnauthorizedResult>(await handler.HandleAsync(request, 1, Guid.NewGuid(), false, default));
        request.Headers[ClientPrincipal.HeaderName] = "invalid";
        Assert.IsType<UnauthorizedResult>(await handler.HandleAsync(request, 1, Guid.NewGuid(), false, default));
        var forbidden = Assert.IsType<ObjectResult>(await handler.HandleAsync(Request("PUT", "reader", "owner", Details), 1, Guid.NewGuid(), false, default));
        Assert.Equal(403, forbidden.StatusCode);
    }

    [Fact]
    public async Task HandleAsync_InvalidBodiesAndMethods_ReturnsClientErrorsWithoutDatabase()
    {
        var options = new DbContextOptionsBuilder<ApplicationDbContext>().UseSqlServer("Server=127.0.0.1,1;Database=unused;Integrated Security=true;Connect Timeout=1;TrustServerCertificate=true").Options;
        var handler = new PartCreationRequestHttp(new PartCreationRequestService(options), new PartCreationApiSetting("true"));
        foreach (var body in new[] { "{", "null", "{}", "{\"name\":\"name\"}", Details.Replace("\"name\":", "\"extra\":1,\"name\":") })
            Assert.IsType<BadRequestObjectResult>(await handler.HandleAsync(Request("PUT", "editor", "owner", body), 1, Guid.NewGuid(), false, default));
        var oversized = Request("PUT", "editor", "owner", new string('x', 65537));
        oversized.ContentLength = null;
        var tooLarge = Assert.IsType<ObjectResult>(await handler.HandleAsync(oversized, 1, Guid.NewGuid(), false, default));
        Assert.Equal(413, tooLarge.StatusCode);
        var noContentType = Request("PUT", "editor", "owner", Details);
        noContentType.ContentType = "text/plain";
        Assert.IsType<BadRequestObjectResult>(await handler.HandleAsync(noContentType, 1, Guid.NewGuid(), false, default));
        var invalidMethod = Assert.IsType<StatusCodeResult>(await handler.HandleAsync(Request("DELETE", "editor", "owner", Details), 1, Guid.NewGuid(), false, default));
        Assert.Equal(405, invalidMethod.StatusCode);
    }

    [SqlApprovalWorkflowFact]
    public async Task HandleAsync_CreateStatusCancelAndRetry_ReturnsOwnerScopedHistoricalOutcome()
    {
        var options = CreateOptions();
        await using var db = new ApplicationDbContext(options);
        await db.Database.MigrateAsync();
        var product = new Product("HTTP creation", "", "", "", DateTime.UtcNow);
        db.Products.Add(product);
        await db.SaveChangesAsync();
        var handler = new PartCreationRequestHttp(new PartCreationRequestService(options), new PartCreationApiSetting("true"));
        var id = Guid.NewGuid();
        Assert.IsType<NotFoundResult>(await handler.HandleAsync(Request("GET", "editor", "owner"), product.Id, id, false, default));
        var put = Request("PUT", "editor", "owner", Details);
        var first = Assert.IsType<PartCreationRequestView>(Assert.IsType<OkObjectResult>(await handler.HandleAsync(put, product.Id, id, false, default)).Value);
        Assert.Equal("Completed", first.Status);
        Assert.NotNull(first.Part);
        Assert.Equal("no-store", put.HttpContext.Response.Headers.CacheControl.ToString());
        var repeat = Assert.IsType<OkObjectResult>(await handler.HandleAsync(Request("PUT", "editor", "owner", Details), product.Id, id, false, default));
        Assert.Equal(first, repeat.Value);
        var status = Assert.IsType<OkObjectResult>(await handler.HandleAsync(Request("GET", "admin", "owner"), product.Id, id, false, default));
        Assert.Equal(first, status.Value);
        Assert.IsType<NotFoundResult>(await handler.HandleAsync(Request("GET", "admin", "other"), product.Id, id, false, default));
        Assert.IsType<ConflictObjectResult>(await handler.HandleAsync(Request("PUT", "editor", "other", Details), product.Id, id, false, default));
        Assert.IsType<ConflictObjectResult>(await handler.HandleAsync(Request("POST", "editor", "owner", Details.Replace("Created", "Changed")), product.Id, id, true, default));
        var cancel = Assert.IsType<OkObjectResult>(await handler.HandleAsync(Request("POST", "editor", "owner", Details), product.Id, id, true, default));
        Assert.Equal(first, cancel.Value);
        var next = Guid.NewGuid();
        var cancelled = Assert.IsType<PartCreationRequestView>(Assert.IsType<OkObjectResult>(await handler.HandleAsync(Request("POST", "editor", "owner", Details), product.Id, next, true, default)).Value);
        Assert.Equal("Cancelled", cancelled.Status);
        Assert.Null(cancelled.Part);
        Assert.Equal(cancelled, Assert.IsType<OkObjectResult>(await handler.HandleAsync(Request("PUT", "editor", "owner", Details), product.Id, next, false, default)).Value);
        Assert.Equal(1, await db.ProductParts.CountAsync(item => item.Products.Any(owner => owner.Id == product.Id)));
        Assert.IsType<NotFoundResult>(await handler.HandleAsync(Request("PUT", "editor", "owner", Details), int.MaxValue, Guid.NewGuid(), false, default));
        Assert.IsType<BadRequestObjectResult>(await handler.HandleAsync(Request("PUT", "editor", "owner", Details), product.Id, Guid.Empty, false, default));
    }

    [SqlApprovalWorkflowFact]
    public async Task HandleAsync_UnexpectedDatabaseFailure_Propagates()
    {
        await using var db = new ApplicationDbContext(CreateOptions());
        await db.Database.MigrateAsync();
        var handler = new PartCreationRequestHttp(new PartCreationRequestService(CreateOptions(new FailLock())), new PartCreationApiSetting("true"));
        var error = await Assert.ThrowsAsync<InvalidOperationException>(() => handler.HandleAsync(Request("PUT", "editor", "owner", Details), 1, Guid.NewGuid(), false, default));
        Assert.Equal("Injected database failure.", error.Message);
    }

    private static HttpRequest Request(string method, string role, string user, string body = "")
    {
        var context = new DefaultHttpContext();
        context.Request.Method = method;
        context.Request.ContentType = "application/json";
        context.Request.Body = new MemoryStream(Encoding.UTF8.GetBytes(body));
        var principal = JsonSerializer.Serialize(new { userId = user, identityProvider = "test", userDetails = "User", userRoles = new[] { role } });
        context.Request.Headers[ClientPrincipal.HeaderName] = Convert.ToBase64String(Encoding.UTF8.GetBytes(principal));
        return context.Request;
    }

    private static DbContextOptions<ApplicationDbContext> CreateOptions(DbCommandInterceptor? interceptor = null)
    {
        var connection = Environment.GetEnvironmentVariable("QUALITYPILOT_TEST_SQL_CONNECTION")!;
        var target = new SqlConnectionStringBuilder(connection);
        if (target.InitialCatalog != "QualityPilot_CopilotApprovalLock_20261214" ||
            !string.Equals(target.DataSource, "localhost", StringComparison.OrdinalIgnoreCase) || !target.IntegratedSecurity)
            throw new InvalidOperationException("SQL integration tests require the dedicated localhost approval-lock database.");
        var builder = new DbContextOptionsBuilder<ApplicationDbContext>().UseSqlServer(connection);
        if (interceptor is not null) builder.AddInterceptors(interceptor);
        return builder.Options;
    }

    private sealed class FailLock : DbCommandInterceptor
    {
        public override ValueTask<InterceptionResult<DbDataReader>> ReaderExecutingAsync(DbCommand command,
            CommandEventData eventData, InterceptionResult<DbDataReader> result, CancellationToken cancellationToken = default)
        {
            if (command.CommandText.Contains("UPDLOCK", StringComparison.Ordinal)) throw new InvalidOperationException("Injected database failure.");
            return base.ReaderExecutingAsync(command, eventData, result, cancellationToken);
        }
    }
}
