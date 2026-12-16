using Docnet.Core;
using Docnet.Core.Models;
using Microsoft.EntityFrameworkCore;
using QualityPilot.Api.Services;
using QualityPilot.Application.Approvals;
using QualityPilot.Domain.Entities;
using QualityPilot.Infrastructure.Persistence;

namespace QualityPilot.Functions.Tests;

[Collection("SQL approval workflow")]
public sealed class BillOfMaterialsReportTests
{
    [Fact]
    public void Render_ManyParts_IncludesEveryPartAndApprovalAcrossPages()
    {
        var parts = Enumerable.Range(1, 100).Select(id => new BillOfMaterialsReportPart(id,
            $"Part {id:D3}", "Maker", $"Model {id:D3}", "Ok", "Pending", "Stop")).ToArray();
        var pdf = new BillOfMaterialsPdfRenderer().Render(new BillOfMaterialsReport(7, "Valve",
            new DateTimeOffset(2026, 12, 16, 12, 30, 0, TimeSpan.Zero), parts));
        Assert.StartsWith("%PDF-", System.Text.Encoding.ASCII.GetString(pdf, 0, 5));
        using var reader = DocLib.Instance.GetDocReader(pdf, new PageDimensions(1024, 1024));
        Assert.True(reader.GetPageCount() > 1);
        var pages = new List<string>();
        for (var index = 0; index < reader.GetPageCount(); index++)
        {
            using var page = reader.GetPageReader(index);
            pages.Add(page.GetText());
        }
        var text = string.Join(" ", pages);
        Assert.Contains("Valve", text);
        Assert.Contains("2026-12-16 12:30:00 UTC", text);
        Assert.Contains("does not verify submitted content", text);
        Assert.Contains("Applied: Ok", text);
        Assert.Contains("Technical: Pending", text);
        Assert.Contains("Environment: Stop", text);
        foreach (var part in parts) Assert.Contains(part.Name, text);
    }

    [Fact]
    public void Render_UnicodeAndLongText_PreservesNames()
    {
        var name = "Räksmörgås " + new string('A', 200) + " slut";
        var pdf = new BillOfMaterialsPdfRenderer().Render(new BillOfMaterialsReport(1, "Lädersoffa", DateTimeOffset.UtcNow,
            [new BillOfMaterialsReportPart(1, name, "Ångström", "Övrigt", "Not submitted", "Not submitted", "Not submitted")]));
        using var reader = DocLib.Instance.GetDocReader(pdf, new PageDimensions(1024, 1024));
        using var page = reader.GetPageReader(0);
        var text = page.GetText();
        Assert.Contains("Lädersoffa", text);
        Assert.Contains("Räksmörgås", text);
        Assert.Contains("Ångström", text);
        Assert.Contains("Övrigt", text);
        Assert.Contains("slut", text);
        Assert.Contains(new string('A', 200), new string(text.Where(character => !char.IsWhiteSpace(character)).ToArray()));
    }

    [Fact]
    public void Render_EmptyProduct_ShowsEmptyMessage()
    {
        var pdf = new BillOfMaterialsPdfRenderer().Render(new BillOfMaterialsReport(3, "Empty", DateTimeOffset.UtcNow, []));
        using var reader = DocLib.Instance.GetDocReader(pdf, new PageDimensions(1024, 1024));
        Assert.Equal(1, reader.GetPageCount());
        using var page = reader.GetPageReader(0);
        Assert.Contains("No parts linked to this product", page.GetText());
    }

    [SqlApprovalWorkflowFact]
    public async Task GetAsync_LinkedParts_ReturnsCurrentApprovalsAndExcludesOtherProducts()
    {
        var connection = Environment.GetEnvironmentVariable("QUALITYPILOT_TEST_SQL_CONNECTION")!;
        var options = new DbContextOptionsBuilder<ApplicationDbContext>().UseSqlServer(connection, sql => sql.EnableRetryOnFailure()).Options;
        await using var db = new ApplicationDbContext(options);
        await db.Database.MigrateAsync();
        var product = new Product("Valve", "", "", "", DateTime.UtcNow);
        var otherProduct = new Product("Other", "", "", "", DateTime.UtcNow);
        var submitted = new ProductPart("Submitted", "", "Acme", "S1", DateTime.UtcNow);
        var fresh = new ProductPart("Fresh", "", "", "", DateTime.UtcNow);
        var other = new ProductPart("Other part", "", "", "", DateTime.UtcNow);
        submitted.Products.Add(product);
        fresh.Products.Add(product);
        other.Products.Add(otherProduct);
        db.ProductParts.AddRange(submitted, fresh, other);
        await db.SaveChangesAsync();
        var actor = new ApprovalActor("tester", "test", "Tester");
        var submission = await new PartSubmissionService(options, TimeProvider.System).SubmitAsync(submitted.Id,
            [new ApprovalStepDefinition("applied", "Applied", ["approver"], true),
             new ApprovalStepDefinition("technical", "Technical", ["approver"], false),
             new ApprovalStepDefinition("environmental", "Environment", ["approver"], false)], actor, ["editor"], null, default);
        var stored = await db.ApprovalSequences.AsNoTracking().SingleAsync(item => item.Id == submission);
        await new ApprovalDecisionService(options, TimeProvider.System).DecideAsync(submission, stored.RowVersion,
            "applied", "Ok", actor, ["approver"], null, default);
        var service = new BillOfMaterialsReportService(options, TimeProvider.System);
        Assert.Null(await service.GetAsync(int.MaxValue, default));
        var report = Assert.IsType<BillOfMaterialsReport>(await service.GetAsync(product.Id, default));
        Assert.Equal("Valve", report.ProductName);
        Assert.Equal(2, report.Parts.Count);
        var submittedRow = Assert.Single(report.Parts, item => item.Id == submitted.Id);
        Assert.Equal("Ok", submittedRow.Applied);
        Assert.Equal("Pending", submittedRow.Technical);
        Assert.Equal("Pending", submittedRow.Environment);
        Assert.Equal("Not submitted", Assert.Single(report.Parts, item => item.Id == fresh.Id).Applied);
        Assert.DoesNotContain(report.Parts, item => item.Id == other.Id);
    }
}
