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
public sealed class UploadReservationListTests
{
    private static readonly ApprovalActor Owner = new("user", "aad", "User");

    [SqlApprovalWorkflowFact]
    public async Task ListAsync_MixedOwnersAndMultiplePages_ReturnsOnlyExactOwnerAndPart()
    {
        var options = CreateOptions();
        await using var db = new ApplicationDbContext(options);
        await db.Database.MigrateAsync();
        var part = new ProductPart("List owner", "", "", "", DateTime.UtcNow);
        var otherPart = new ProductPart("List other part", "", "", "", DateTime.UtcNow);
        db.ProductParts.AddRange(part, otherPart);
        await db.SaveChangesAsync();
        var service = new PartUploadReservationService(options);
        var ids = Enumerable.Range(0, 52).Select(_ => Guid.NewGuid()).ToArray();
        foreach (var id in ids) await service.ReserveAsync(part.Id, id, "Document", Owner, ["editor"], default);
        await service.CancelAsync(part.Id, ids[0], "Document", Owner, ["editor"], default);
        var doc = new Document("sheet", DateTime.UtcNow, "", part.Id);
        doc.SetBlob(new DocumentBlob([1], [2], "text/plain"));
        var attachmentId = await new PartReservedUploadService(options).CompleteDocumentAsync(part.Id, ids[1], doc, Owner, ["editor"], default);
        foreach (var other in new[] { new ApprovalActor("User", "aad", "Other"), new ApprovalActor("user ", "aad", "Other"), new ApprovalActor("user", "AAD", "Other"), new ApprovalActor("user", "aad ", "Other") })
            await service.ReserveAsync(part.Id, Guid.NewGuid(), "Picture", other, ["editor"], default);
        await service.ReserveAsync(otherPart.Id, Guid.NewGuid(), "Picture", Owner, ["editor"], default);
        var unicodeOwner = new ApprovalActor("\u00e9\ud83d\ude00", "aad", "Other");
        var unicodeId = Guid.NewGuid();
        await service.ReserveAsync(part.Id, unicodeId, "Picture", unicodeOwner, ["editor"], default);
        await service.ReserveAsync(part.Id, Guid.NewGuid(), "Picture", new ApprovalActor("e\u0301\ud83d\ude00", "aad", "Other"), ["editor"], default);
        var lookup = new PartUploadReservationLookup(options);
        var unicodePage = await lookup.ListAsync(part.Id, 0, unicodeOwner, ["editor"], default);
        Assert.Equal(unicodeId, Assert.Single(unicodePage.Items).ReservationId);
        var first = await lookup.ListAsync(part.Id, 0, Owner, ["editor"], default);
        var second = await lookup.ListAsync(part.Id, first.NextOffset!.Value, Owner, ["admin"], default);
        Assert.Equal(50, first.Items.Count);
        Assert.Equal(50, first.NextOffset);
        Assert.Equal(2, second.Items.Count);
        Assert.Null(second.NextOffset);
        var all = first.Items.Concat(second.Items).ToArray();
        Assert.Equal(ids.Order(), all.Select(item => item.ReservationId).Order());
        Assert.Equal("Cancelled", all.Single(item => item.ReservationId == ids[0]).Status);
        Assert.Equal(attachmentId, all.Single(item => item.ReservationId == ids[1]).AttachmentId);
        Assert.Equal("Completed", all.Single(item => item.ReservationId == ids[1]).Status);
        Assert.All(all.Where(item => item.ReservationId != ids[0] && item.ReservationId != ids[1]), item => Assert.Equal("Pending", item.Status));
        Assert.Empty((await lookup.ListAsync(part.Id, 0, new ApprovalActor("other", "aad", "Other"), ["admin"], default)).Items);
        Assert.Empty((await lookup.ListAsync(int.MaxValue, 0, Owner, ["editor"], default)).Items);
        await Assert.ThrowsAsync<UnauthorizedAccessException>(() => lookup.ListAsync(part.Id, 0, Owner, ["reader"], default));
        await Assert.ThrowsAsync<ArgumentOutOfRangeException>(() => lookup.ListAsync(part.Id, -1, Owner, ["editor"], default));
    }

    [SqlApprovalWorkflowFact]
    public async Task ListAsync_HttpValidation_EnforcesIdentityRoleAndOffset()
    {
        var options = CreateOptions();
        await using var db = new ApplicationDbContext(options);
        await db.Database.MigrateAsync();
        var handler = new UploadReservationListHttp(new PartUploadReservationLookup(options));
        var request = Request("GET", "editor");
        var result = Assert.IsType<OkObjectResult>(await handler.ListAsync(request, int.MaxValue, default));
        Assert.Empty(Assert.IsType<PartUploadReservationPage>(result.Value).Items);
        Assert.Equal("no-store", request.HttpContext.Response.Headers.CacheControl.ToString());
        var missing = Request("GET", "editor");
        missing.Headers.Remove(ClientPrincipal.HeaderName);
        Assert.IsType<UnauthorizedResult>(await handler.ListAsync(missing, 1, default));
        missing.Headers[ClientPrincipal.HeaderName] = "not-base64";
        Assert.IsType<UnauthorizedResult>(await handler.ListAsync(missing, 1, default));
        var reader = Assert.IsType<ObjectResult>(await handler.ListAsync(Request("GET", "reader"), 1, default));
        Assert.Equal(StatusCodes.Status403Forbidden, reader.StatusCode);
        var invalid = Request("GET", "editor");
        invalid.QueryString = new QueryString("?offset=abc");
        Assert.IsType<BadRequestObjectResult>(await handler.ListAsync(invalid, 1, default));
        invalid.QueryString = new QueryString("?offset=1&offset=2");
        Assert.IsType<BadRequestObjectResult>(await handler.ListAsync(invalid, 1, default));
        invalid.QueryString = new QueryString("?offset=1000001");
        Assert.IsType<BadRequestObjectResult>(await handler.ListAsync(invalid, 1, default));
        var method = Assert.IsType<StatusCodeResult>(await handler.ListAsync(Request("POST", "editor"), 1, default));
        Assert.Equal(StatusCodes.Status405MethodNotAllowed, method.StatusCode);
    }

    private static HttpRequest Request(string method, string role)
    {
        var request = new DefaultHttpContext().Request;
        request.Method = method;
        var json = JsonSerializer.Serialize(new { userId = "user", identityProvider = "aad", userDetails = "User", userRoles = new[] { role } });
        request.Headers[ClientPrincipal.HeaderName] = Convert.ToBase64String(Encoding.UTF8.GetBytes(json));
        return request;
    }

    private static DbContextOptions<ApplicationDbContext> CreateOptions()
    {
        var connection = Environment.GetEnvironmentVariable("QUALITYPILOT_TEST_SQL_CONNECTION")!;
        var target = new SqlConnectionStringBuilder(connection);
        if (target.InitialCatalog != "QualityPilot_CopilotApprovalLock_20261214" ||
            !string.Equals(target.DataSource, "localhost", StringComparison.OrdinalIgnoreCase) || !target.IntegratedSecurity)
            throw new InvalidOperationException("SQL integration tests may only use the dedicated localhost approval-lock database with integrated authentication.");
        return new DbContextOptionsBuilder<ApplicationDbContext>().UseSqlServer(connection).Options;
    }
}
