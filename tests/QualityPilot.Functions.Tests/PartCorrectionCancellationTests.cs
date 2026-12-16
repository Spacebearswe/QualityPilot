using System.Text;
using System.Text.Json;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Data.SqlClient;
using Microsoft.EntityFrameworkCore;
using QualityPilot.Domain.Entities;
using QualityPilot.Functions;
using QualityPilot.Functions.Security;
using QualityPilot.Infrastructure.Persistence;

namespace QualityPilot.Functions.Tests;

[Collection("SQL approval workflow")]
public sealed class PartCorrectionCancellationTests
{
    [Fact]
    public async Task CancelAsync_DisabledOrUnauthorized_RejectsBeforeDatabaseAccess()
    {
        var options = new DbContextOptionsBuilder<ApplicationDbContext>().UseSqlServer("Server=localhost;Database=unused;Integrated Security=true").Options;
        var service = new PartMetadataCorrectionService(options, TimeProvider.System);
        var disabled = new PartCorrectionWriteHttp(service, new PartCorrectionWriteSetting(null, null));
        var request = Request("admin", "{}");
        Assert.IsType<NotFoundResult>(await disabled.CancelAsync(request, 1, Guid.NewGuid(), default));
        Assert.Equal("no-store", request.HttpContext.Response.Headers.CacheControl.ToString());
        var handler = new PartCorrectionWriteHttp(service, new PartCorrectionWriteSetting("true", "true"));
        request.Headers.Remove(ClientPrincipal.HeaderName);
        Assert.IsType<UnauthorizedResult>(await handler.CancelAsync(request, 1, Guid.NewGuid(), default));
        Assert.Equal(403, Assert.IsType<ObjectResult>(await handler.CancelAsync(Request("editor", "{}"), 1, Guid.NewGuid(), default)).StatusCode);
        Assert.IsType<BadRequestObjectResult>(await handler.CancelAsync(Request("admin", "{}"), 1, Guid.NewGuid(), default));
        request = Request("admin", "{}");
        request.Method = "GET";
        Assert.Equal(405, Assert.IsType<StatusCodeResult>(await handler.CancelAsync(request, 1, Guid.NewGuid(), default)).StatusCode);
    }

    [SqlApprovalWorkflowFact]
    public async Task CancelAsync_RacingOrCompletedCorrection_RetainsDefinitiveOutcome()
    {
        var connection = Environment.GetEnvironmentVariable("QUALITYPILOT_TEST_SQL_CONNECTION")!;
        var target = new SqlConnectionStringBuilder(connection);
        if (target.InitialCatalog != "QualityPilot_CopilotApprovalLock_20261214" ||
            !string.Equals(target.DataSource, "localhost", StringComparison.OrdinalIgnoreCase) || !target.IntegratedSecurity)
            throw new InvalidOperationException("SQL integration tests require the dedicated local approval-lock database.");
        var options = new DbContextOptionsBuilder<ApplicationDbContext>().UseSqlServer(connection).Options;
        await using var db = new ApplicationDbContext(options);
        await db.Database.MigrateAsync();
        var handler = new PartCorrectionWriteHttp(new PartMetadataCorrectionService(options, TimeProvider.System), new PartCorrectionWriteSetting("true", "true"));
        for (var iteration = 0; iteration < 4; iteration++)
        {
            var part = new ProductPart("Before", "Old", "Maker", "Model", DateTime.UtcNow);
            db.ProductParts.Add(part);
            await db.SaveChangesAsync();
            var baseline = (await new PartCorrectionPreparationLookup(options, TimeProvider.System).GetAsync(part.Id, ["admin"], default))!;
            var body = JsonSerializer.Serialize(new
            {
                details = baseline.Details with { Name = "After" }, expectedContentToken = baseline.ContentToken,
                expectedSubmissionId = baseline.SubmissionId, expectedRowVersion = baseline.RowVersion,
                expectedProductIds = baseline.Products.Select(item => item.Id), reason = "Typo", acknowledgeUnreviewedDetails = true
            }, new JsonSerializerOptions(JsonSerializerDefaults.Web));
            var operation = Guid.NewGuid();
            IActionResult cancellation;
            IActionResult? write = null;
            if (iteration == 0)
                cancellation = await handler.CancelAsync(Request("admin", body), part.Id, operation, default);
            else if (iteration == 1)
            {
                write = await handler.PutAsync(Request("admin", body, "PUT"), part.Id, operation, default);
                cancellation = await handler.CancelAsync(Request("admin", body), part.Id, operation, default);
            }
            else
            {
                var both = await Task.WhenAll(handler.CancelAsync(Request("admin", body), part.Id, operation, default),
                    handler.PutAsync(Request("admin", body, "PUT"), part.Id, operation, default));
                cancellation = both[0];
                write = both[1];
            }
            var result = JsonSerializer.SerializeToElement(Assert.IsType<OkObjectResult>(cancellation).Value);
            var status = result.GetProperty("status").GetString();
            Assert.Equal(part.Id, result.GetProperty("partId").GetInt32());
            Assert.Equal(operation, result.GetProperty("operationId").GetGuid());
            Assert.Contains(status, new[] { "cancelled", "committed" });
            if (iteration == 0) Assert.Equal("cancelled", status);
            if (iteration == 1) Assert.Equal("committed", status);
            if (write is not null)
            {
                if (status == "committed") Assert.IsType<OkObjectResult>(write);
                else Assert.IsType<ConflictObjectResult>(write);
            }
            var replay = await handler.PutAsync(Request("admin", body, "PUT"), part.Id, operation, default);
            if (status == "committed") Assert.IsType<OkObjectResult>(replay);
            else Assert.IsType<ConflictObjectResult>(replay);
            var repeat = JsonSerializer.SerializeToElement(Assert.IsType<OkObjectResult>(await handler.CancelAsync(Request("admin", body), part.Id, operation, default)).Value);
            Assert.Equal(status, repeat.GetProperty("status").GetString());
            Assert.IsType<ConflictObjectResult>(await handler.CancelAsync(Request("admin", body.Replace("\"reason\":\"Typo\"", "\"reason\":\"Other\"")), part.Id, operation, default));
            Assert.IsType<ConflictObjectResult>(await handler.CancelAsync(Request("admin", body, userId: "other"), part.Id, operation, default));
            Assert.IsType<ConflictObjectResult>(await handler.CancelAsync(Request("admin", body), part.Id + 1, operation, default));
            Assert.Equal(status == "committed" ? "After" : "Before", (await db.ProductParts.AsNoTracking().SingleAsync(item => item.Id == part.Id)).Name);
            Assert.Equal(status == "committed" ? 1 : 0, await db.PartMetadataCorrections.CountAsync(item => item.Id == operation));
            Assert.Equal(status == "cancelled" ? 1 : 0, await db.PartCorrectionCancellations.CountAsync(item => item.Id == operation));
        }
    }

    private static HttpRequest Request(string role, string body, string method = "POST", string userId = "user")
    {
        var request = new DefaultHttpContext().Request;
        request.Method = method;
        request.ContentType = "application/json";
        request.Body = new MemoryStream(Encoding.UTF8.GetBytes(body));
        var json = JsonSerializer.Serialize(new { userId, identityProvider = "aad", userDetails = "User", userRoles = new[] { role } });
        request.Headers[ClientPrincipal.HeaderName] = Convert.ToBase64String(Encoding.UTF8.GetBytes(json));
        return request;
    }
}
