using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Hosting.Server;
using Microsoft.AspNetCore.Hosting.Server.Features;
using Microsoft.Data.SqlClient;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using QualityPilot.Api.Endpoints;
using QualityPilot.Api.Requests;
using QualityPilot.Api.Services;
using QualityPilot.Application;
using QualityPilot.Application.Approvals;
using QualityPilot.Application.ProductParts;
using QualityPilot.Domain.Entities;
using QualityPilot.Infrastructure;
using QualityPilot.Infrastructure.Persistence;

namespace QualityPilot.Functions.Tests;

[Collection("SQL approval workflow")]
public sealed class ProductAttachmentGuardHttpTests
{
    [SqlApprovalWorkflowFact]
    public async Task HostDefaults_AppliedApproval_RejectsTextAndPictureChanges()
    {
        var connection = Environment.GetEnvironmentVariable("QUALITYPILOT_TEST_SQL_CONNECTION")!;
        var target = new SqlConnectionStringBuilder(connection);
        if (target.InitialCatalog != "QualityPilot_CopilotApprovalLock_20261214" ||
            !string.Equals(target.DataSource, "localhost", StringComparison.OrdinalIgnoreCase) || !target.IntegratedSecurity)
            throw new InvalidOperationException("SQL integration tests may only use the dedicated localhost approval-lock database with integrated authentication.");
        var options = new DbContextOptionsBuilder<ApplicationDbContext>().UseSqlServer(connection).Options;
        await using var db = new ApplicationDbContext(options);
        await db.Database.MigrateAsync();
        var product = new Product("Protected product", "", "", "", DateTime.UtcNow);
        var part = new ProductPart("Before", "Original", "Maker", "Model", DateTime.UtcNow);
        db.Products.Add(product);
        db.ProductParts.Add(part);
        await db.SaveChangesAsync();
        var actor = new ApprovalActor("tester", "test", "Tester");
        var submission = await new PartSubmissionService(options, TimeProvider.System).SubmitAsync(part.Id,
            [new ApprovalStepDefinition("applied", "Applied", ["approver"], true)], actor, ["editor"], null, default);
        var sequence = await db.ApprovalSequences.AsNoTracking().SingleAsync(item => item.Id == submission);
        await new ApprovalDecisionService(options, TimeProvider.System)
            .DecideAsync(submission, sequence.RowVersion, "applied", "Ok", actor, ["approver"], null, default);

        var builder = WebApplication.CreateBuilder();
        builder.WebHost.ConfigureKestrel(server => server.Listen(IPAddress.Loopback, 0));
        builder.Configuration.AddInMemoryCollection(new Dictionary<string, string?> { ["ConnectionStrings:DefaultConnection"] = connection });
        builder.Services.AddApplication();
        builder.Services.AddInfrastructure(builder.Configuration);
        builder.Services.AddSingleton<IPictureDataProcessor, PictureProcessor>();
        builder.Services.AddSingleton<IDocumentDataProcessor, DocumentProcessor>();
        await using var app = builder.Build();
        app.MapProductPartEndpoints();
        app.MapProductAttachmentEndpoints();
        await app.StartAsync();
        var address = Assert.Single(app.Services.GetRequiredService<IServer>().Features.Get<IServerAddressesFeature>()!.Addresses);
        using var client = new HttpClient { BaseAddress = new Uri(address) };
        using var text = await client.PutAsJsonAsync($"/api/product-parts/{part.Id}", new ProductPartDetails("Changed", "Changed", "Maker", "Model", part.ApplicationDate));
        Assert.Equal(HttpStatusCode.Conflict, text.StatusCode);
        using var content = CreateContent("base64", "blocked-picture", part.Id);
        using var picture = await client.PostAsync($"/api/products/{product.Id}/pictures/upload-base64", content);
        Assert.Equal(HttpStatusCode.Conflict, picture.StatusCode);
        Assert.Equal("Before", (await db.ProductParts.AsNoTracking().SingleAsync(item => item.Id == part.Id)).Name);
        Assert.False(await db.Pictures.AsNoTracking().AnyAsync(item => item.PartId == part.Id));
        await app.StopAsync();
    }

    [SqlApprovalWorkflowFact]
    public async Task ProductUploads_GuardAndOwnerCombinations_ReturnExpectedStatusAndPersistOnlyAllowedAttachments()
    {
        var connection = Environment.GetEnvironmentVariable("QUALITYPILOT_TEST_SQL_CONNECTION")!;
        var target = new SqlConnectionStringBuilder(connection);
        if (target.InitialCatalog != "QualityPilot_CopilotApprovalLock_20261214" ||
            !string.Equals(target.DataSource, "localhost", StringComparison.OrdinalIgnoreCase) || !target.IntegratedSecurity)
            throw new InvalidOperationException("SQL integration tests may only use the dedicated localhost approval-lock database with integrated authentication.");

        var options = new DbContextOptionsBuilder<ApplicationDbContext>().UseSqlServer(connection).Options;
        await using var db = new ApplicationDbContext(options);
        await db.Database.MigrateAsync();
        var product = new Product("Upload test", "", "", "", DateTime.UtcNow);
        var openPart = new ProductPart("Open", "", "", "", DateTime.UtcNow);
        var submittedPart = new ProductPart("Submitted", "", "", "", DateTime.UtcNow);
        db.Products.Add(product);
        db.ProductParts.AddRange(openPart, submittedPart);
        await db.SaveChangesAsync();
        await new PartSubmissionService(options, TimeProvider.System).SubmitAsync(submittedPart.Id,
            [new ApprovalStepDefinition("applied", "Applied", ["approver"], true)],
            new ApprovalActor("tester", "test", "Tester"), ["editor"], null, default);

        foreach (var enabled in new[] { true, false })
        {
            var builder = WebApplication.CreateBuilder();
            builder.WebHost.ConfigureKestrel(server => server.Listen(IPAddress.Loopback, 0));
            builder.Services.AddDbContext<ApplicationDbContext>(dbOptions => dbOptions.UseSqlServer(connection));
            builder.Services.AddSingleton(new LegacyAttachmentProtection(enabled ? "true" : "false"));
            builder.Services.AddScoped<LegacyAttachmentProtectionService>();
            builder.Services.AddSingleton<IPictureDataProcessor, PictureProcessor>();
            builder.Services.AddSingleton<IDocumentDataProcessor, DocumentProcessor>();
            await using var app = builder.Build();
            app.MapProductAttachmentEndpoints();
            await app.StartAsync();
            var address = Assert.Single(app.Services.GetRequiredService<IServer>().Features.Get<IServerAddressesFeature>()!.Addresses);
            using var client = new HttpClient { BaseAddress = new Uri(address) };
            foreach (var prefix in new[] { "", "/api" })
            foreach (var kind in new[] { "pictures", "documents" })
            foreach (var format in new[] { "base64", "multipart" })
            foreach (var partId in new int?[] { null, openPart.Id, submittedPart.Id })
            {
                var name = Guid.NewGuid().ToString("N");
                using var content = CreateContent(format, name, partId);
                using var response = await client.PostAsync($"{prefix}/products/{product.Id}/{kind}/upload-{format}", content);
                var blocked = enabled && partId == submittedPart.Id;
                Assert.Equal(blocked ? HttpStatusCode.Conflict : HttpStatusCode.Created, response.StatusCode);
                if (blocked)
                {
                    Assert.Contains("submitted", await response.Content.ReadAsStringAsync(), StringComparison.OrdinalIgnoreCase);
                }
                else
                {
                    using var body = JsonDocument.Parse(await response.Content.ReadAsStringAsync());
                    var id = body.RootElement.GetProperty("id").GetInt32();
                    Assert.Equal($"/products/{product.Id}/{kind}/{id}", response.Headers.Location?.OriginalString);
                }

                if (kind == "pictures")
                {
                    var saved = await db.Pictures.AsNoTracking().Where(item => item.Name == name).ToListAsync();
                    Assert.Equal(blocked ? 0 : 1, saved.Count);
                    if (!blocked)
                    {
                        Assert.Equal(product.Id, saved[0].ProductId);
                        Assert.Equal(partId, saved[0].PartId);
                        Assert.True(await db.PictureBlobs.AnyAsync(blob => blob.PictureId == saved[0].Id));
                    }
                }
                else
                {
                    var saved = await db.Documents.AsNoTracking().Where(item => item.Name == name).ToListAsync();
                    Assert.Equal(blocked ? 0 : 1, saved.Count);
                    if (!blocked)
                    {
                        Assert.Equal(product.Id, saved[0].ProductId);
                        Assert.Equal(partId, saved[0].PartId);
                        Assert.True(await db.DocumentBlobs.AnyAsync(blob => blob.DocumentId == saved[0].Id));
                    }
                }
            }
            await app.StopAsync();
        }
    }

    [SqlApprovalWorkflowFact]
    public async Task AttachmentEndpoints_PendingReservation_ReturnConflictUntilCancelled()
    {
        var connection = Environment.GetEnvironmentVariable("QUALITYPILOT_TEST_SQL_CONNECTION")!;
        var target = new SqlConnectionStringBuilder(connection);
        if (target.InitialCatalog != "QualityPilot_CopilotApprovalLock_20261214" ||
            !string.Equals(target.DataSource, "localhost", StringComparison.OrdinalIgnoreCase) || !target.IntegratedSecurity)
            throw new InvalidOperationException("SQL integration tests may only use the dedicated localhost approval-lock database with integrated authentication.");
        var options = new DbContextOptionsBuilder<ApplicationDbContext>().UseSqlServer(connection).Options;
        await using var db = new ApplicationDbContext(options);
        await db.Database.MigrateAsync();
        var product = new Product("HTTP product", "", "", "", DateTime.UtcNow);
        var part = new ProductPart("HTTP part", "", "", "", DateTime.UtcNow);
        var picture = new Picture("existing.png", DateTime.UtcNow, "", null);
        var document = new Document("existing.pdf", DateTime.UtcNow, "", null);
        picture.SetBlob(new PictureBlob([1], [2], "image/png"));
        document.SetBlob(new DocumentBlob([1], [2], "application/pdf"));
        db.Products.Add(product);
        db.ProductParts.Add(part);
        db.Pictures.Add(picture);
        db.Documents.Add(document);
        await db.SaveChangesAsync();
        var ownedPicture = new Picture("owned.png", DateTime.UtcNow, "", part.Id);
        var ownedDocument = new Document("owned.pdf", DateTime.UtcNow, "", part.Id);
        ownedPicture.SetBlob(new PictureBlob([1], [2], "image/png"));
        ownedDocument.SetBlob(new DocumentBlob([1], [2], "application/pdf"));
        db.Pictures.Add(ownedPicture);
        db.Documents.Add(ownedDocument);
        await db.SaveChangesAsync();
        var actor = new ApprovalActor("owner", "test", "Owner");
        var id = Guid.NewGuid();
        var reservations = new PartUploadReservationService(options);
        await reservations.ReserveAsync(part.Id, id, "Document", actor, ["editor"], default);
        var builder = WebApplication.CreateBuilder();
        builder.WebHost.ConfigureKestrel(server => server.Listen(IPAddress.Loopback, 0));
        builder.Services.AddDbContext<ApplicationDbContext>(dbOptions => dbOptions.UseSqlServer(connection));
        builder.Services.AddSingleton(new LegacyAttachmentProtection("false"));
        builder.Services.AddSingleton(new UploadReservationCoordination("true"));
        builder.Services.AddScoped<LegacyAttachmentProtectionService>();
        builder.Services.AddSingleton<IPictureDataProcessor, PictureProcessor>();
        builder.Services.AddSingleton<IDocumentDataProcessor, DocumentProcessor>();
        await using var app = builder.Build();
        app.MapProductAttachmentEndpoints();
        app.MapPictureEndpoints();
        app.MapDocumentEndpoints();
        await app.StartAsync();
        var address = Assert.Single(app.Services.GetRequiredService<IServer>().Features.Get<IServerAddressesFeature>()!.Addresses);
        using var client = new HttpClient { BaseAddress = new Uri(address) };
        foreach (var kind in new[] { "pictures", "documents" })
        foreach (var format in new[] { "base64", "multipart" })
        foreach (var prefix in new[] { "", $"/products/{product.Id}" })
        {
            using var content = CreateContent(format, "blocked", part.Id);
            using var response = await client.PostAsync($"{prefix}/{kind}/upload-{format}", content);
            Assert.Equal(HttpStatusCode.Conflict, response.StatusCode);
            Assert.Contains("unresolved upload reservation", await response.Content.ReadAsStringAsync());
        }
        foreach (var item in new[] { (Kind: "pictures", Id: picture.Id), (Kind: "documents", Id: document.Id) })
        {
            using var response = await client.PutAsJsonAsync($"/{item.Kind}/{item.Id}", new { name = "changed", notes = "", partId = part.Id, createdAt = DateTime.UtcNow });
            Assert.Equal(HttpStatusCode.Conflict, response.StatusCode);
            Assert.Contains("unresolved upload reservation", await response.Content.ReadAsStringAsync());
        }
        foreach (var item in new[] { (Kind: "pictures", Id: ownedPicture.Id), (Kind: "documents", Id: ownedDocument.Id) })
        {
            using var response = await client.DeleteAsync($"/{item.Kind}/{item.Id}");
            Assert.Equal(HttpStatusCode.Conflict, response.StatusCode);
            Assert.Contains("unresolved upload reservation", await response.Content.ReadAsStringAsync());
        }
        Assert.True(await db.Pictures.AsNoTracking().AnyAsync(item => item.Id == ownedPicture.Id));
        Assert.True(await db.Documents.AsNoTracking().AnyAsync(item => item.Id == ownedDocument.Id));
        Assert.Null((await db.Pictures.AsNoTracking().SingleAsync(item => item.Id == picture.Id)).PartId);
        Assert.Null((await db.Documents.AsNoTracking().SingleAsync(item => item.Id == document.Id)).PartId);
        Assert.True(await reservations.CancelAsync(part.Id, id, "Document", actor, ["editor"], default));
        using var allowed = await client.PutAsJsonAsync($"/documents/{document.Id}", new { name = "changed", notes = "", partId = part.Id, createdAt = DateTime.UtcNow });
        Assert.Equal(HttpStatusCode.NoContent, allowed.StatusCode);
        Assert.Equal(part.Id, (await db.Documents.AsNoTracking().SingleAsync(item => item.Id == document.Id)).PartId);
        await app.StopAsync();
    }

    private static HttpContent CreateContent(string format, string name, int? partId)
    {
        if (format == "base64")
            return JsonContent.Create(new { name, notes = "test", contentType = "application/octet-stream", base64Data = "AQ==", partId });
        var form = new MultipartFormDataContent
        {
            { new StringContent(name), "Name" },
            { new StringContent("test"), "Notes" },
            { new ByteArrayContent([1]), "File", "test.bin" }
        };
        if (partId.HasValue)
            form.Add(new StringContent(partId.Value.ToString(System.Globalization.CultureInfo.InvariantCulture)), "PartId");
        return form;
    }

    private sealed class PictureProcessor : IPictureDataProcessor
    {
        public ProcessedPictureData ProcessBase64(UploadPictureBase64Request request) => new([1], [2], "image/png");
        public Task<ProcessedPictureData> ProcessMultipartAsync(UploadPictureMultipartRequest request, CancellationToken cancellationToken) => Task.FromResult(new ProcessedPictureData([1], [2], "image/png"));
    }

    private sealed class DocumentProcessor : IDocumentDataProcessor
    {
        public ProcessedDocumentData ProcessBase64(UploadDocumentBase64Request request) => new([1], [2], "application/pdf");
        public Task<ProcessedDocumentData> ProcessMultipartAsync(UploadDocumentMultipartRequest request, CancellationToken cancellationToken) => Task.FromResult(new ProcessedDocumentData([1], [2], "application/pdf"));
    }
}
