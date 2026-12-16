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
public sealed class PartCorrectionPreparationTests
{
    [Theory]
    [InlineData(null, false)]
    [InlineData("false", false)]
    [InlineData("true", true)]
    public void Setting_ValidValue_ReturnsConfiguredState(string? input, bool expected) =>
        Assert.Equal(expected, new PartCorrectionPreparationSetting(input).IsEnabled);

    [Fact]
    public void Setting_InvalidValue_Throws() => Assert.Throws<InvalidOperationException>(() => new PartCorrectionPreparationSetting("yes"));

    [Fact]
    public async Task GetAsync_InvalidRequest_RejectsWithoutDatabaseAccess()
    {
        var options = new DbContextOptionsBuilder<ApplicationDbContext>().UseSqlServer("Server=localhost;Database=unused;Integrated Security=true").Options;
        var lookup = new PartCorrectionPreparationLookup(options, TimeProvider.System);
        var disabled = new PartCorrectionPreparationHttp(lookup, new PartCorrectionPreparationSetting(null));
        var request = Request("GET", "admin");
        Assert.IsType<NotFoundResult>(await disabled.GetAsync(request, 1, default));
        Assert.Equal("no-store", request.HttpContext.Response.Headers.CacheControl.ToString());
        var handler = new PartCorrectionPreparationHttp(lookup, new PartCorrectionPreparationSetting("true"));
        request.Headers.Remove(ClientPrincipal.HeaderName);
        Assert.IsType<UnauthorizedResult>(await handler.GetAsync(request, 1, default));
        request.Headers[ClientPrincipal.HeaderName] = "invalid";
        Assert.IsType<UnauthorizedResult>(await handler.GetAsync(request, 1, default));
        var forbidden = Assert.IsType<ObjectResult>(await handler.GetAsync(Request("GET", "editor"), 1, default));
        Assert.Equal(403, forbidden.StatusCode);
        Assert.IsType<BadRequestObjectResult>(await handler.GetAsync(Request("GET", "admin"), 0, default));
        Assert.Equal(405, Assert.IsType<StatusCodeResult>(await handler.GetAsync(Request("POST", "admin"), 1, default)).StatusCode);
        await Assert.ThrowsAsync<UnauthorizedAccessException>(() => lookup.GetAsync(1, ["reader"], default));
    }

    [SqlApprovalWorkflowFact]
    public async Task GetAsync_SharedSubmittedPart_ReturnsBaselineAndRejectsStaleCorrection()
    {
        var connection = Environment.GetEnvironmentVariable("QUALITYPILOT_TEST_SQL_CONNECTION")!;
        var target = new SqlConnectionStringBuilder(connection);
        if (target.InitialCatalog != "QualityPilot_CopilotApprovalLock_20261214" ||
            !string.Equals(target.DataSource, "localhost", StringComparison.OrdinalIgnoreCase) || !target.IntegratedSecurity)
            throw new InvalidOperationException("SQL integration tests require the dedicated local approval-lock database.");
        var options = new DbContextOptionsBuilder<ApplicationDbContext>().UseSqlServer(connection).Options;
        await using var db = new ApplicationDbContext(options);
        await db.Database.MigrateAsync();
        var first = new Product("First", "", "", "", DateTime.UtcNow);
        var second = new Product("Second", "", "", "", DateTime.UtcNow);
        var part = new ProductPart("Before", "Old description", "Maker", "Model", DateTime.UtcNow);
        part.Products.Add(first);
        part.Products.Add(second);
        db.ProductParts.Add(part);
        await db.SaveChangesAsync();
        var lookup = new PartCorrectionPreparationLookup(options, TimeProvider.System);
        var handler = new PartCorrectionPreparationHttp(lookup, new PartCorrectionPreparationSetting("true"));
        Assert.IsType<NotFoundResult>(await handler.GetAsync(Request("GET", "admin"), int.MaxValue, default));
        var request = Request("GET", "admin");
        var initial = Assert.IsType<PartCorrectionPreparation>(Assert.IsType<OkObjectResult>(await handler.GetAsync(request, part.Id, default)).Value);
        Assert.Equal("no-store", request.HttpContext.Response.Headers.CacheControl.ToString());
        Assert.Equal(part.Id, initial.PartId);
        Assert.Equal(new ProductPartDetails("Before", "Old description", "Maker", "Model", part.ApplicationDate), initial.Details);
        Assert.Equal(new[] { first.Id, second.Id }.Order(), initial.Products.Select(item => item.Id));
        Assert.Contains(initial.Products, product => product.Id == first.Id && product.Name == "First");
        Assert.Contains(initial.Products, product => product.Id == second.Id && product.Name == "Second");
        Assert.Equal(await new PartContentTokenLookup(options, TimeProvider.System).GetAsync(part.Id, default), initial.ContentToken);
        Assert.Null(initial.SubmissionId);
        Assert.Null(initial.RowVersion);
        var actor = new ApprovalActor("admin-id", "aad", "Administrator");
        var submission = await new PartSubmissionService(options, TimeProvider.System).SubmitAsync(part.Id,
            [new ApprovalStepDefinition("applied", "Applied", ["approver"], true)], actor, ["editor"], null, default);
        var prepared = (await lookup.GetAsync(part.Id, ["admin"], default))!;
        Assert.Equal(submission, prepared.SubmissionId);
        Assert.NotNull(prepared.RowVersion);
        var stored = await db.ApprovalSequences.AsNoTracking().SingleAsync(item => item.Id == submission);
        Assert.Equal(stored.RowVersion, prepared.RowVersion);
        var service = new PartMetadataCorrectionService(options, TimeProvider.System);
        var desired = prepared.Details with { Name = "After" };
        await Assert.ThrowsAsync<DbUpdateConcurrencyException>(() => service.CorrectAsync(Guid.NewGuid(), part.Id, desired,
            initial.ContentToken, initial.SubmissionId, initial.RowVersion, initial.Products.Select(item => item.Id).ToArray(), actor, ["admin"], "Typo", default));
        await new ApprovalDecisionService(options, TimeProvider.System).DecideAsync(submission, prepared.RowVersion!, "applied", "Ok", actor, ["approver"], null, default);
        await Assert.ThrowsAsync<DbUpdateConcurrencyException>(() => service.CorrectAsync(Guid.NewGuid(), part.Id, desired,
            prepared.ContentToken, prepared.SubmissionId, prepared.RowVersion, prepared.Products.Select(item => item.Id).ToArray(), actor, ["admin"], "Typo", default));
        var latest = (await lookup.GetAsync(part.Id, ["admin"], default))!;
        Assert.NotEqual(prepared.RowVersion, latest.RowVersion);
        Assert.Equal("Before", (await db.ProductParts.AsNoTracking().SingleAsync(item => item.Id == part.Id)).Name);
        Assert.False(await db.PartMetadataCorrections.AnyAsync(item => item.PartId == part.Id));

        part.Products.Remove(second);
        await db.SaveChangesAsync();
        await Assert.ThrowsAsync<DbUpdateConcurrencyException>(() => service.CorrectAsync(Guid.NewGuid(), part.Id, desired,
            latest.ContentToken, latest.SubmissionId, latest.RowVersion, latest.Products.Select(item => item.Id).ToArray(), actor, ["admin"], "Typo", default));
        part.Products.Add(second);
        await db.SaveChangesAsync();
        await db.ProductParts.Where(item => item.Id == part.Id).ExecuteUpdateAsync(setters => setters.SetProperty(item => item.Name, "Drift"));
        await Assert.ThrowsAsync<DbUpdateConcurrencyException>(() => service.CorrectAsync(Guid.NewGuid(), part.Id, desired,
            latest.ContentToken, latest.SubmissionId, latest.RowVersion, latest.Products.Select(item => item.Id).ToArray(), actor, ["admin"], "Typo", default));
        await db.ProductParts.Where(item => item.Id == part.Id).ExecuteUpdateAsync(setters => setters.SetProperty(item => item.Name, "Before"));
        var operation = Guid.NewGuid();
        await service.CorrectAsync(operation, part.Id, desired, latest.ContentToken, latest.SubmissionId, latest.RowVersion,
            latest.Products.Select(item => item.Id).ToArray(), actor, ["admin"], "Typo", default);
        var after = await db.ApprovalSequences.AsNoTracking().SingleAsync(item => item.Id == submission);
        Assert.Equal(latest.RowVersion, after.RowVersion);
        Assert.Equal("Ok", after.Restore().Steps.Single().Status);
        Assert.Equal("Before", (await db.PartSubmissionSnapshots.AsNoTracking().SingleAsync(item => item.Id == submission)).Name);
        Assert.Equal(operation, (await db.PartMetadataCorrections.AsNoTracking().SingleAsync(item => item.PartId == part.Id)).Id);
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
