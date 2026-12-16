using System.Text;
using System.Text.Json;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Data.SqlClient;
using Microsoft.EntityFrameworkCore;
using QualityPilot.Application.Approvals;
using QualityPilot.Application.ProductParts;
using QualityPilot.Domain.Entities;
using QualityPilot.Functions;
using QualityPilot.Functions.Security;
using QualityPilot.Infrastructure.Persistence;

namespace QualityPilot.Functions.Tests;

[Collection("SQL approval workflow")]
public sealed class PartCorrectionAuditTests
{
    [Theory]
    [InlineData(null, false)]
    [InlineData("false", false)]
    [InlineData("true", true)]
    public void Setting_ValidValue_ReturnsConfiguredState(string? input, bool expected) =>
        Assert.Equal(expected, new PartCorrectionAuditSetting(input).IsEnabled);

    [Fact]
    public void Setting_InvalidValue_Throws() => Assert.Throws<InvalidOperationException>(() => new PartCorrectionAuditSetting("yes"));

    [Fact]
    public async Task ListAsync_InvalidIdentityOrInput_RejectsBeforeDatabaseAccess()
    {
        var options = new DbContextOptionsBuilder<ApplicationDbContext>().UseSqlServer("Server=localhost;Database=unused;Integrated Security=true").Options;
        var lookup = new PartMetadataCorrectionAuditLookup(options);
        var disabled = new PartCorrectionAuditFunction(lookup, new PartCorrectionAuditSetting(null));
        var request = Request("GET", "admin");
        Assert.IsType<NotFoundResult>(await disabled.ListAsync(request, 1, default));
        Assert.Equal("no-store", request.HttpContext.Response.Headers.CacheControl.ToString());
        var handler = new PartCorrectionAuditFunction(lookup, new PartCorrectionAuditSetting("true"));
        request.Headers.Remove(ClientPrincipal.HeaderName);
        Assert.IsType<UnauthorizedResult>(await handler.ListAsync(request, 1, default));
        request.Headers[ClientPrincipal.HeaderName] = "invalid";
        Assert.IsType<UnauthorizedResult>(await handler.ListAsync(request, 1, default));
        var forbidden = Assert.IsType<ObjectResult>(await handler.ListAsync(Request("GET", "editor"), 1, default));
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

    [SqlApprovalWorkflowFact]
    public async Task ListAsync_RetainedCorrections_ReturnsPagedHistoryForOnlyRequestedPart()
    {
        var connection = Environment.GetEnvironmentVariable("QUALITYPILOT_TEST_SQL_CONNECTION")!;
        var target = new SqlConnectionStringBuilder(connection);
        if (target.InitialCatalog != "QualityPilot_CopilotApprovalLock_20261214" ||
            !string.Equals(target.DataSource, "localhost", StringComparison.OrdinalIgnoreCase) || !target.IntegratedSecurity)
            throw new InvalidOperationException("SQL integration tests require the dedicated local approval-lock database.");
        var options = new DbContextOptionsBuilder<ApplicationDbContext>().UseSqlServer(connection).Options;
        await using var db = new ApplicationDbContext(options);
        await db.Database.MigrateAsync();
        var part = new ProductPart("Initial", "Before", "Maker", "Model", DateTime.UtcNow);
        var other = new ProductPart("Other", "", "", "", DateTime.UtcNow);
        var product = new Product("Linked product", "", "", "", DateTime.UtcNow);
        other.Products.Add(product);
        db.ProductParts.AddRange(part, other);
        await db.SaveChangesAsync();
        var actor = new ApprovalActor("admin-id", "aad", "Administrator");
        var service = new PartMetadataCorrectionService(options, TimeProvider.System);
        var tokens = new PartContentTokenLookup(options, TimeProvider.System);
        var ids = new List<Guid>();
        for (var index = 1; index <= 52; index++)
        {
            var token = (await tokens.GetAsync(part.Id, default))!;
            var id = Guid.NewGuid();
            ids.Add(id);
            await service.CorrectAsync(id, part.Id, new ProductPartDetails($"Name {index}", "Before", "Maker", "Model", part.ApplicationDate),
                token, null, null, [], actor, ["admin"], $"Reason {index}", default);
        }
        var submission = await new PartSubmissionService(options, TimeProvider.System).SubmitAsync(other.Id,
            [new ApprovalStepDefinition("applied", "Applied", ["approver"], true),
             new ApprovalStepDefinition("technical", "Technical", ["approver"], false)], actor, ["editor"], null, default);
        var approval = await db.ApprovalSequences.AsNoTracking().SingleAsync(item => item.Id == submission);
        var otherToken = (await tokens.GetAsync(other.Id, default))!;
        var otherId = Guid.NewGuid();
        await service.CorrectAsync(otherId, other.Id, new ProductPartDetails("Other changed", "", "", "", other.ApplicationDate),
            otherToken, submission, approval.RowVersion, [product.Id], actor, ["admin"], "Other", default);
        var lookup = new PartMetadataCorrectionAuditLookup(options);
        var handler = new PartCorrectionAuditFunction(lookup, new PartCorrectionAuditSetting("true"));
        var request = Request("GET", "admin");
        var first = Assert.IsType<PartMetadataCorrectionAuditPage>(Assert.IsType<OkObjectResult>(await handler.ListAsync(request, part.Id, default)).Value);
        Assert.Equal("no-store", request.HttpContext.Response.Headers.CacheControl.ToString());
        Assert.Equal(50, first.Items.Count);
        Assert.Equal(ids[51], first.Items[0].Id);
        Assert.Equal("Name 51", first.Items[0].Before.Name);
        Assert.Equal("Name 52", first.Items[0].After.Name);
        Assert.Equal("Reason 52", first.Items[0].Reason);
        Assert.Equal("admin-id", first.Items[0].UserId);
        Assert.Equal(DateTimeKind.Utc, first.Items[0].OccurredAt.Kind);
        Assert.Empty(first.Items[0].ProductIds);
        Assert.NotNull(first.NextBefore);
        var nextRequest = Request("GET", "admin");
        nextRequest.QueryString = new QueryString($"?before={first.NextBefore}");
        var next = Assert.IsType<PartMetadataCorrectionAuditPage>(Assert.IsType<OkObjectResult>(await handler.ListAsync(nextRequest, part.Id, default)).Value);
        Assert.Equal(new[] { ids[1], ids[0] }, next.Items.Select(item => item.Id));
        Assert.Null(next.NextBefore);
        var otherEntry = Assert.Single((await lookup.ListAsync(other.Id, null, ["admin"], default)).Items);
        Assert.Equal(otherId, otherEntry.Id);
        Assert.Equal(submission, otherEntry.SubmissionId);
        Assert.Equal(new[] { product.Id }, otherEntry.ProductIds);
        var approvalAfterRead = await db.ApprovalSequences.AsNoTracking().SingleAsync(item => item.Id == submission);
        Assert.Equal(approval.RowVersion, approvalAfterRead.RowVersion);
        Assert.Equal(approval.StateJson, approvalAfterRead.StateJson);
        Assert.Equal("Other", (await db.PartSubmissionSnapshots.AsNoTracking().SingleAsync(item => item.Id == submission)).Name);
        Assert.Equal("Other", otherEntry.Before.Name);
        Assert.Equal("Other changed", otherEntry.After.Name);
        Assert.Equal("aad", otherEntry.IdentityProvider);
        Assert.Equal("Administrator", otherEntry.UserDetails);
        var serialized = JsonSerializer.Serialize(otherEntry);
        Assert.DoesNotContain("Token", serialized, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain("Fingerprint", serialized, StringComparison.OrdinalIgnoreCase);
        Assert.Empty((await lookup.ListAsync(int.MaxValue, null, ["admin"], default)).Items);
        db.ProductParts.Remove(part);
        await db.SaveChangesAsync();
        Assert.Equal(50, (await lookup.ListAsync(part.Id, null, ["admin"], default)).Items.Count);

        foreach (var corrupt in new[] { "{}", "null" })
        {
            await db.PartMetadataCorrections.Where(item => item.Id == otherId)
                .ExecuteUpdateAsync(setters => setters.SetProperty(item => item.BeforeJson, corrupt));
            await Assert.ThrowsAsync<InvalidOperationException>(() => lookup.ListAsync(other.Id, null, ["admin"], default));
        }
        await db.PartMetadataCorrections.Where(item => item.Id == otherId)
            .ExecuteUpdateAsync(setters => setters.SetProperty(item => item.BeforeJson, "{invalid"));
        await Assert.ThrowsAnyAsync<JsonException>(() => lookup.ListAsync(other.Id, null, ["admin"], default));
        var validJson = JsonSerializer.Serialize(otherEntry.Before);
        await db.PartMetadataCorrections.Where(item => item.Id == otherId)
            .ExecuteUpdateAsync(setters => setters.SetProperty(item => item.BeforeJson, validJson).SetProperty(item => item.ProductIdsJson, "[0]"));
        await Assert.ThrowsAsync<InvalidOperationException>(() => lookup.ListAsync(other.Id, null, ["admin"], default));
        var master = new SqlConnectionStringBuilder(connection) { InitialCatalog = "master" };
        var missingSchemaOptions = new DbContextOptionsBuilder<ApplicationDbContext>().UseSqlServer(master.ConnectionString).Options;
        await Assert.ThrowsAsync<SqlException>(() => new PartMetadataCorrectionAuditLookup(missingSchemaOptions).ListAsync(other.Id, null, ["admin"], default));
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
