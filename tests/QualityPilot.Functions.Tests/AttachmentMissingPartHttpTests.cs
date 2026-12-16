using System.Net;
using System.Net.Http.Json;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Hosting.Server;
using Microsoft.AspNetCore.Hosting.Server.Features;
using Microsoft.Data.SqlClient;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using QualityPilot.Api.Requests;
using QualityPilot.Api.Services;
using QualityPilot.Domain.Entities;
using QualityPilot.Infrastructure.Persistence;

namespace QualityPilot.Functions.Tests;

[Collection("SQL approval workflow")]
public sealed class AttachmentMissingPartHttpTests
{
    [SqlApprovalWorkflowFact]
    public async Task Upload_PartDeletedAfterValidation_ReturnsNotFoundWithoutSaving()
    {
        var connection = Environment.GetEnvironmentVariable("QUALITYPILOT_TEST_SQL_CONNECTION")!;
        var target = new SqlConnectionStringBuilder(connection);
        if (target.InitialCatalog != "QualityPilot_CopilotApprovalLock_20261214" ||
            !string.Equals(target.DataSource, "localhost", StringComparison.OrdinalIgnoreCase) || !target.IntegratedSecurity)
            throw new InvalidOperationException("SQL integration tests may only use the dedicated localhost approval-lock database with integrated authentication.");
        var options = new DbContextOptionsBuilder<ApplicationDbContext>().UseSqlServer(connection).Options;
        await using var db = new ApplicationDbContext(options);
        await db.Database.MigrateAsync();
        var product = new Product("Upload race", "", "", "", DateTime.UtcNow);
        db.Products.Add(product);
        await db.SaveChangesAsync();
        var processor = new DeletingProcessor(options);
        var builder = WebApplication.CreateBuilder();
        builder.WebHost.ConfigureKestrel(server => server.Listen(IPAddress.Loopback, 0));
        builder.Services.AddDbContext<ApplicationDbContext>(dbOptions => dbOptions.UseSqlServer(connection));
        builder.Services.AddSingleton(new LegacyAttachmentProtection("true"));
        builder.Services.AddScoped<LegacyAttachmentProtectionService>();
        builder.Services.AddSingleton<IPictureDataProcessor>(processor);
        builder.Services.AddSingleton<IDocumentDataProcessor>(processor);
        await using var app = builder.Build();
        app.MapProductAttachmentEndpoints();
        app.MapPictureEndpoints();
        app.MapDocumentEndpoints();
        await app.StartAsync();
        var address = Assert.Single(app.Services.GetRequiredService<IServer>().Features.Get<IServerAddressesFeature>()!.Addresses);
        using var client = new HttpClient { BaseAddress = new Uri(address) };
        foreach (var route in new[] { "", $"/products/{product.Id}", $"/api/products/{product.Id}" })
        foreach (var kind in new[] { "pictures", "documents" })
        foreach (var format in new[] { "base64", "multipart" })
        {
            var part = new ProductPart("Race", "", "", "", DateTime.UtcNow);
            db.ProductParts.Add(part);
            await db.SaveChangesAsync();
            processor.PartId = part.Id;
            var name = Guid.NewGuid().ToString("N");
            using var content = CreateContent(format, name, part.Id);
            using var response = await client.PostAsync($"{route}/{kind}/upload-{format}", content);
            Assert.Equal(HttpStatusCode.NotFound, response.StatusCode);
            Assert.False(await db.ProductParts.AsNoTracking().AnyAsync(item => item.Id == part.Id));
            Assert.False(await db.Pictures.AsNoTracking().AnyAsync(item => item.Name == name));
            Assert.False(await db.Documents.AsNoTracking().AnyAsync(item => item.Name == name));
        }
        await app.StopAsync();
    }

    private static HttpContent CreateContent(string format, string name, int partId)
    {
        if (format == "base64")
            return JsonContent.Create(new { name, notes = "test", contentType = "application/octet-stream", base64Data = "AQ==", partId });
        return new MultipartFormDataContent
        {
            { new StringContent(name), "Name" },
            { new StringContent("test"), "Notes" },
            { new StringContent(partId.ToString(System.Globalization.CultureInfo.InvariantCulture)), "PartId" },
            { new ByteArrayContent([1]), "File", "test.bin" }
        };
    }

    private sealed class DeletingProcessor(DbContextOptions<ApplicationDbContext> options) : IPictureDataProcessor, IDocumentDataProcessor
    {
        public int PartId { get; set; }

        private void DeletePart()
        {
            using var db = new ApplicationDbContext(options);
            if (db.ProductParts.Where(part => part.Id == PartId).ExecuteDelete() != 1)
                throw new InvalidOperationException("The test part was not deleted.");
        }

        ProcessedPictureData IPictureDataProcessor.ProcessBase64(UploadPictureBase64Request request)
        {
            DeletePart();
            return new([1], [2], "image/png");
        }

        Task<ProcessedPictureData> IPictureDataProcessor.ProcessMultipartAsync(UploadPictureMultipartRequest request, CancellationToken cancellationToken)
        {
            DeletePart();
            return Task.FromResult(new ProcessedPictureData([1], [2], "image/png"));
        }

        ProcessedDocumentData IDocumentDataProcessor.ProcessBase64(UploadDocumentBase64Request request)
        {
            DeletePart();
            return new([1], [2], "application/pdf");
        }

        Task<ProcessedDocumentData> IDocumentDataProcessor.ProcessMultipartAsync(UploadDocumentMultipartRequest request, CancellationToken cancellationToken)
        {
            DeletePart();
            return Task.FromResult(new ProcessedDocumentData([1], [2], "application/pdf"));
        }
    }
}
