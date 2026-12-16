using System.Net;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Hosting.Server;
using Microsoft.AspNetCore.Hosting.Server.Features;
using Microsoft.Data.SqlClient;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using QualityPilot.Api.Endpoints;
using QualityPilot.Application;
using QualityPilot.Application.Approvals;
using QualityPilot.Domain.Entities;
using QualityPilot.Infrastructure;
using QualityPilot.Infrastructure.Persistence;

namespace QualityPilot.Functions.Tests;

[Collection("SQL approval workflow")]
public sealed class PendingUploadPartDeletionHttpTests
{
    [SqlApprovalWorkflowFact]
    public async Task DeleteAsync_PendingReservation_ReturnsConflictUntilCancelled()
    {
        var connection = Environment.GetEnvironmentVariable("QUALITYPILOT_TEST_SQL_CONNECTION")!;
        var target = new SqlConnectionStringBuilder(connection);
        if (target.InitialCatalog != "QualityPilot_CopilotApprovalLock_20261214" ||
            !string.Equals(target.DataSource, "localhost", StringComparison.OrdinalIgnoreCase) || !target.IntegratedSecurity)
            throw new InvalidOperationException("SQL integration tests may only use the dedicated localhost approval-lock database with integrated authentication.");
        var options = new DbContextOptionsBuilder<ApplicationDbContext>().UseSqlServer(connection).Options;
        await using var db = new ApplicationDbContext(options);
        await db.Database.MigrateAsync();
        var part = new ProductPart("HTTP pending upload", "", "", "", DateTime.UtcNow);
        db.ProductParts.Add(part);
        await db.SaveChangesAsync();
        var actor = new ApprovalActor("owner", "test", "Owner");
        var id = Guid.NewGuid();
        var reservations = new PartUploadReservationService(options);
        await reservations.ReserveAsync(part.Id, id, "Document", actor, ["editor"], default);
        var builder = WebApplication.CreateBuilder();
        builder.WebHost.ConfigureKestrel(server => server.Listen(IPAddress.Loopback, 0));
        builder.Configuration.AddInMemoryCollection(new Dictionary<string, string?>
        {
            ["ConnectionStrings:DefaultConnection"] = connection,
            ["Workflow:SinglePendingUploadReservation"] = "true"
        });
        builder.Services.AddApplication();
        builder.Services.AddInfrastructure(builder.Configuration);
        await using var app = builder.Build();
        app.MapProductPartEndpoints();
        await app.StartAsync();
        var address = Assert.Single(app.Services.GetRequiredService<IServer>().Features.Get<IServerAddressesFeature>()!.Addresses);
        using var client = new HttpClient { BaseAddress = new Uri(address) };
        using var blocked = await client.DeleteAsync($"/api/product-parts/{part.Id}");
        Assert.Equal(HttpStatusCode.Conflict, blocked.StatusCode);
        Assert.Contains("unresolved upload reservation", await blocked.Content.ReadAsStringAsync());
        Assert.True(await db.ProductParts.AsNoTracking().AnyAsync(item => item.Id == part.Id));
        Assert.True(await reservations.CancelAsync(part.Id, id, "Document", actor, ["editor"], default));
        using var deleted = await client.DeleteAsync($"/api/product-parts/{part.Id}");
        Assert.Equal(HttpStatusCode.NoContent, deleted.StatusCode);
        Assert.False(await db.ProductParts.AsNoTracking().AnyAsync(item => item.Id == part.Id));
        await app.StopAsync();
    }

    [SqlApprovalWorkflowFact]
    public async Task ChangeProductLinkAsync_PendingReservation_ReturnsConflictUntilCancelled()
    {
        var connection = Environment.GetEnvironmentVariable("QUALITYPILOT_TEST_SQL_CONNECTION")!;
        var target = new SqlConnectionStringBuilder(connection);
        if (target.InitialCatalog != "QualityPilot_CopilotApprovalLock_20261214" ||
            !string.Equals(target.DataSource, "localhost", StringComparison.OrdinalIgnoreCase) || !target.IntegratedSecurity)
            throw new InvalidOperationException("SQL integration tests may only use the dedicated localhost approval-lock database with integrated authentication.");
        var options = new DbContextOptionsBuilder<ApplicationDbContext>().UseSqlServer(connection).Options;
        await using var db = new ApplicationDbContext(options);
        await db.Database.MigrateAsync();
        var part = new ProductPart("HTTP pending link", "", "", "", DateTime.UtcNow);
        var linked = new Product("Linked", "", "", "", DateTime.UtcNow);
        var other = new Product("Other", "", "", "", DateTime.UtcNow);
        part.Products.Add(linked);
        db.ProductParts.Add(part);
        db.Products.Add(other);
        await db.SaveChangesAsync();
        var actor = new ApprovalActor("owner", "test", "Owner");
        var id = Guid.NewGuid();
        var reservations = new PartUploadReservationService(options);
        await reservations.ReserveAsync(part.Id, id, "Document", actor, ["editor"], default);
        var builder = WebApplication.CreateBuilder();
        builder.WebHost.ConfigureKestrel(server => server.Listen(IPAddress.Loopback, 0));
        builder.Configuration.AddInMemoryCollection(new Dictionary<string, string?>
        {
            ["ConnectionStrings:DefaultConnection"] = connection,
            ["Workflow:SinglePendingUploadReservation"] = "true"
        });
        builder.Services.AddApplication();
        builder.Services.AddInfrastructure(builder.Configuration);
        await using var app = builder.Build();
        app.MapProductPartEndpoints();
        await app.StartAsync();
        var address = Assert.Single(app.Services.GetRequiredService<IServer>().Features.Get<IServerAddressesFeature>()!.Addresses);
        using var client = new HttpClient { BaseAddress = new Uri(address) };
        using var put = await client.PutAsync($"/api/product-parts/{part.Id}/products/{other.Id}", null);
        using var delete = await client.DeleteAsync($"/api/product-parts/{part.Id}/products/{linked.Id}");
        Assert.Equal(HttpStatusCode.Conflict, put.StatusCode);
        Assert.Equal(HttpStatusCode.Conflict, delete.StatusCode);
        Assert.Contains("unresolved upload reservation", await put.Content.ReadAsStringAsync());
        Assert.Contains("unresolved upload reservation", await delete.Content.ReadAsStringAsync());
        Assert.True(await db.ProductParts.AsNoTracking().AnyAsync(item => item.Id == part.Id && item.Products.Any(p => p.Id == linked.Id)));
        Assert.False(await db.ProductParts.AsNoTracking().AnyAsync(item => item.Id == part.Id && item.Products.Any(p => p.Id == other.Id)));
        Assert.True(await reservations.CancelAsync(part.Id, id, "Document", actor, ["editor"], default));
        using var linkedResponse = await client.PutAsync($"/api/product-parts/{part.Id}/products/{other.Id}", null);
        using var unlinkedResponse = await client.DeleteAsync($"/api/product-parts/{part.Id}/products/{linked.Id}");
        Assert.Equal(HttpStatusCode.NoContent, linkedResponse.StatusCode);
        Assert.Equal(HttpStatusCode.NoContent, unlinkedResponse.StatusCode);
        await app.StopAsync();
    }
}
