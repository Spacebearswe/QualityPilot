using System.Text;
using System.Text.Json;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Data.SqlClient;
using Microsoft.EntityFrameworkCore;
using QualityPilot.Application.Approvals;
using QualityPilot.Domain.Entities;
using QualityPilot.Functions;
using QualityPilot.Functions.Security;
using QualityPilot.Infrastructure.Persistence;

namespace QualityPilot.Functions.Tests;

[Collection("SQL approval workflow")]
public sealed class PartCorrectionWriteTests
{
    private static readonly JsonSerializerOptions JsonOptions = new(JsonSerializerDefaults.Web);

    [Fact]
    public void Setting_DisabledOrUnsafeConfiguration_FailsClosed()
    {
        Assert.False(new PartCorrectionWriteSetting(null, null).IsEnabled);
        Assert.False(new PartCorrectionWriteSetting("false", null).IsEnabled);
        Assert.True(new PartCorrectionWriteSetting("true", "true").IsEnabled);
        Assert.Throws<InvalidOperationException>(() => new PartCorrectionWriteSetting("true", null));
        Assert.Throws<InvalidOperationException>(() => new PartCorrectionWriteSetting("true", "false"));
        Assert.Throws<InvalidOperationException>(() => new PartCorrectionWriteSetting("yes", "true"));
    }

    [Fact]
    public async Task PutAsync_InvalidRequest_RejectsBeforeDatabaseAccess()
    {
        var options = new DbContextOptionsBuilder<ApplicationDbContext>().UseSqlServer("Server=localhost;Database=unused;Integrated Security=true").Options;
        var service = new PartMetadataCorrectionService(options, TimeProvider.System);
        var disabled = new PartCorrectionWriteHttp(service, new PartCorrectionWriteSetting(null, null));
        var request = Request("admin", "{}");
        Assert.IsType<NotFoundResult>(await disabled.PutAsync(request, 1, Guid.NewGuid(), default));
        Assert.Equal("no-store", request.HttpContext.Response.Headers.CacheControl.ToString());
        var handler = new PartCorrectionWriteHttp(service, new PartCorrectionWriteSetting("true", "true"));
        request.Headers.Remove(ClientPrincipal.HeaderName);
        Assert.IsType<UnauthorizedResult>(await handler.PutAsync(request, 1, Guid.NewGuid(), default));
        request.Headers[ClientPrincipal.HeaderName] = "bad";
        Assert.IsType<UnauthorizedResult>(await handler.PutAsync(request, 1, Guid.NewGuid(), default));
        Assert.Equal(403, Assert.IsType<ObjectResult>(await handler.PutAsync(Request("editor", "{}"), 1, Guid.NewGuid(), default)).StatusCode);
        var get = Request("admin", "{}");
        get.Method = "GET";
        Assert.Equal(405, Assert.IsType<StatusCodeResult>(await handler.PutAsync(get, 1, Guid.NewGuid(), default)).StatusCode);
        Assert.IsType<BadRequestObjectResult>(await handler.PutAsync(Request("admin", "{}"), 0, Guid.NewGuid(), default));
        Assert.IsType<BadRequestObjectResult>(await handler.PutAsync(Request("admin", "{}"), 1, Guid.Empty, default));
        foreach (var json in new[] { "{}", "null", "{invalid", "{\"details\":null,\"details\":null}", ValidBody(false), ValidBody(true).Replace("\"expectedSubmissionId\":null,", ""), ValidBody(true).Replace("\"reason\":\"Typo\"", "\"reason\":\"Typo\",\"unknown\":1") })
            Assert.IsType<BadRequestObjectResult>(await handler.PutAsync(Request("admin", json), 1, Guid.NewGuid(), default));
        var oversized = Request("admin", new string('x', 65537));
        oversized.ContentLength = null;
        Assert.Equal(413, Assert.IsType<ObjectResult>(await handler.PutAsync(oversized, 1, Guid.NewGuid(), default)).StatusCode);
        var nonJson = Request("admin", "{}");
        nonJson.ContentType = "text/plain";
        Assert.IsType<BadRequestObjectResult>(await handler.PutAsync(nonJson, 1, Guid.NewGuid(), default));
    }

    [SqlApprovalWorkflowFact]
    public async Task PutAsync_SubmittedSharedPart_CommitsOnceAndPreservesApproval()
    {
        var connection = Environment.GetEnvironmentVariable("QUALITYPILOT_TEST_SQL_CONNECTION")!;
        var target = new SqlConnectionStringBuilder(connection);
        if (target.InitialCatalog != "QualityPilot_CopilotApprovalLock_20261214" ||
            !string.Equals(target.DataSource, "localhost", StringComparison.OrdinalIgnoreCase) || !target.IntegratedSecurity)
            throw new InvalidOperationException("SQL integration tests require the dedicated local approval-lock database.");
        var options = new DbContextOptionsBuilder<ApplicationDbContext>().UseSqlServer(connection).Options;
        await using var db = new ApplicationDbContext(options);
        await db.Database.MigrateAsync();
        var product = new Product("Product", "", "", "", DateTime.UtcNow);
        var part = new ProductPart("Before", "Old", "Maker", "Model", DateTime.UtcNow);
        part.Products.Add(product);
        db.ProductParts.Add(part);
        await db.SaveChangesAsync();
        var actor = new ApprovalActor("admin-id", "aad", "Administrator");
        var submission = await new PartSubmissionService(options, TimeProvider.System).SubmitAsync(part.Id,
            [new ApprovalStepDefinition("applied", "Applied", ["approver"], true)], actor, ["editor"], null, default);
        var sequence = await db.ApprovalSequences.AsNoTracking().SingleAsync(item => item.Id == submission);
        await new ApprovalDecisionService(options, TimeProvider.System).DecideAsync(submission, sequence.RowVersion, "applied", "Ok", actor, ["approver"], null, default);
        var baseline = (await new PartCorrectionPreparationLookup(options, TimeProvider.System).GetAsync(part.Id, ["admin"], default))!;
        var body = JsonSerializer.Serialize(new
        {
            details = baseline.Details with { Name = "After" }, expectedContentToken = baseline.ContentToken,
            expectedSubmissionId = baseline.SubmissionId, expectedRowVersion = baseline.RowVersion,
            expectedProductIds = baseline.Products.Select(item => item.Id), reason = "Typo", acknowledgeUnreviewedDetails = true
        }, JsonOptions);
        var handler = new PartCorrectionWriteHttp(new PartMetadataCorrectionService(options, TimeProvider.System), new PartCorrectionWriteSetting("true", "true"));
        var cancelledOperation = Guid.NewGuid();
        var cancel = Request("admin", body);
        cancel.Method = "POST";
        Assert.IsType<OkObjectResult>(await handler.CancelAsync(cancel, part.Id, cancelledOperation, default));
        Assert.IsType<ConflictObjectResult>(await handler.PutAsync(Request("admin", body), part.Id, cancelledOperation, default));
        Assert.Equal(baseline.RowVersion, (await db.ApprovalSequences.AsNoTracking().SingleAsync(item => item.Id == submission)).RowVersion);
        Assert.Equal("Before", (await db.ProductParts.AsNoTracking().SingleAsync(item => item.Id == part.Id)).Name);
        var operation = Guid.NewGuid();
        var request = Request("admin", body);
        var concurrent = await Task.WhenAll(handler.PutAsync(request, part.Id, operation, default),
            handler.PutAsync(Request("admin", body), part.Id, operation, default));
        Assert.All(concurrent, result => Assert.IsType<OkObjectResult>(result));
        Assert.Equal("no-store", request.HttpContext.Response.Headers.CacheControl.ToString());
        Assert.IsType<OkObjectResult>(await handler.PutAsync(Request("admin", body), part.Id, operation, default));
        var differentActor = Request("admin", body);
        differentActor.Headers[ClientPrincipal.HeaderName] = Convert.ToBase64String(Encoding.UTF8.GetBytes("{\"userId\":\"other\",\"identityProvider\":\"aad\",\"userDetails\":\"Other\",\"userRoles\":[\"admin\"]}"));
        Assert.IsType<ConflictObjectResult>(await handler.PutAsync(differentActor, part.Id, operation, default));
        Assert.IsType<ConflictObjectResult>(await handler.PutAsync(Request("admin", body.Replace("\"reason\":\"Typo\"", "\"reason\":\"Other\"")), part.Id, operation, default));
        Assert.IsType<ConflictObjectResult>(await handler.PutAsync(Request("admin", body), part.Id, Guid.NewGuid(), default));
        var after = await db.ApprovalSequences.AsNoTracking().SingleAsync(item => item.Id == submission);
        Assert.Equal(baseline.RowVersion, after.RowVersion);
        Assert.Equal("Ok", after.Restore().Steps.Single().Status);
        Assert.Equal("Before", (await db.PartSubmissionSnapshots.AsNoTracking().SingleAsync(item => item.Id == submission)).Name);
        Assert.Equal("After", (await db.ProductParts.AsNoTracking().SingleAsync(item => item.Id == part.Id)).Name);
        var audit = await db.PartMetadataCorrections.AsNoTracking().SingleAsync(item => item.PartId == part.Id);
        Assert.Equal(operation, audit.Id);
        Assert.Equal("user", audit.UserId);
        Assert.Equal("Typo", audit.Reason);
    }

    private static string ValidBody(bool acknowledge) => JsonSerializer.Serialize(new
    {
        details = new { name = "New", description = "", manufacturer = "", designation = "", applicationDate = DateTime.UtcNow },
        expectedContentToken = "v1:" + new string('A', 64), expectedSubmissionId = (Guid?)null,
        expectedRowVersion = (byte[]?)null, expectedProductIds = Array.Empty<int>(), reason = "Typo", acknowledgeUnreviewedDetails = acknowledge
    }, JsonOptions);

    private static HttpRequest Request(string role, string body)
    {
        var request = new DefaultHttpContext().Request;
        request.Method = "PUT";
        request.ContentType = "application/json";
        request.Body = new MemoryStream(Encoding.UTF8.GetBytes(body));
        var json = JsonSerializer.Serialize(new { userId = "user", identityProvider = "aad", userDetails = "User", userRoles = new[] { role } });
        request.Headers[ClientPrincipal.HeaderName] = Convert.ToBase64String(Encoding.UTF8.GetBytes(json));
        return request;
    }
}
