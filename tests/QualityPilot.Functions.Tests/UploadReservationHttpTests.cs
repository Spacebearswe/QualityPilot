using System.Data.Common;
using System.Text;
using System.Text.Json;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Data.SqlClient;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Diagnostics;
using QualityPilot.Application.Approvals;
using QualityPilot.Domain.Entities;
using QualityPilot.Functions;
using QualityPilot.Functions.Security;
using QualityPilot.Infrastructure.Persistence;

namespace QualityPilot.Functions.Tests;

[Collection("SQL approval workflow")]
public sealed class UploadReservationHttpTests
{
    [SqlApprovalWorkflowFact]
    public async Task ChangeAsync_ReserveCancelAndRetry_ReturnsDurableStates()
    {
        var options = CreateOptions();
        await using var db = new ApplicationDbContext(options);
        await db.Database.MigrateAsync();
        var part = new ProductPart("HTTP reservation", "", "", "", DateTime.UtcNow);
        db.ProductParts.Add(part);
        await db.SaveChangesAsync();
        var handler = new UploadReservationHttp(new PartUploadReservationService(options));
        var id = Guid.NewGuid();
        var put = Request("PUT", "editor", "owner");
        var response = Assert.IsType<OkObjectResult>(await handler.ChangeAsync(put, part.Id, id, "Document", default));
        Assert.Equal(new PartUploadReservationView(part.Id, id, "Document", "Pending", null), response.Value);
        Assert.Equal("no-store", put.HttpContext.Response.Headers.CacheControl.ToString());
        var repeat = Assert.IsType<OkObjectResult>(await handler.ChangeAsync(Request("PUT", "editor", "owner"), part.Id, id, "Document", default));
        Assert.Equal(response.Value, repeat.Value);
        var cancel = Assert.IsType<OkObjectResult>(await handler.ChangeAsync(Request("DELETE", "editor", "owner"), part.Id, id, "Document", default));
        Assert.Equal(new PartUploadReservationView(part.Id, id, "Document", "Cancelled", null), cancel.Value);
        var delayed = Assert.IsType<OkObjectResult>(await handler.ChangeAsync(Request("PUT", "editor", "owner"), part.Id, id, "Document", default));
        Assert.Equal(cancel.Value, delayed.Value);
        var stored = await db.PartUploadReservations.AsNoTracking().SingleAsync(item => item.Id == id);
        Assert.True(stored.IsCancelled);
        Assert.Null(stored.AttachmentId);

        var firstCancelId = Guid.NewGuid();
        var firstCancel = Assert.IsType<OkObjectResult>(await handler.ChangeAsync(Request("DELETE", "editor", "owner"), part.Id, firstCancelId, "Picture", default));
        Assert.Equal(new PartUploadReservationView(part.Id, firstCancelId, "Picture", "Cancelled", null), firstCancel.Value);
        var laterReserve = Assert.IsType<OkObjectResult>(await handler.ChangeAsync(Request("PUT", "editor", "owner"), part.Id, firstCancelId, "Picture", default));
        Assert.Equal(firstCancel.Value, laterReserve.Value);
    }

    [SqlApprovalWorkflowFact]
    public async Task ChangeAsync_InvalidIdentityAndRequests_RejectsWithoutMutation()
    {
        var options = CreateOptions();
        await using var db = new ApplicationDbContext(options);
        await db.Database.MigrateAsync();
        var part = new ProductPart("HTTP validation", "", "", "", DateTime.UtcNow);
        db.ProductParts.Add(part);
        await db.SaveChangesAsync();
        var id = Guid.NewGuid();
        var handler = new UploadReservationHttp(new PartUploadReservationService(options));
        var missing = new DefaultHttpContext().Request;
        missing.Method = "PUT";
        Assert.IsType<UnauthorizedResult>(await handler.ChangeAsync(missing, part.Id, id, "Document", default));
        Assert.Equal("no-store", missing.HttpContext.Response.Headers.CacheControl.ToString());
        var malformed = Request("PUT", "editor", "owner");
        malformed.Headers[ClientPrincipal.HeaderName] = "invalid-base64";
        Assert.IsType<UnauthorizedResult>(await handler.ChangeAsync(malformed, part.Id, id, "Document", default));
        var reader = Assert.IsType<ObjectResult>(await handler.ChangeAsync(Request("PUT", "reader", "owner"), part.Id, id, "Document", default));
        Assert.Equal(StatusCodes.Status403Forbidden, reader.StatusCode);
        Assert.IsType<BadRequestObjectResult>(await handler.ChangeAsync(Request("PUT", "editor", "owner"), part.Id, Guid.Empty, "Document", default));
        Assert.IsType<BadRequestObjectResult>(await handler.ChangeAsync(Request("PUT", "editor", "owner"), part.Id, id, "document", default));
        Assert.IsType<NotFoundObjectResult>(await handler.ChangeAsync(Request("PUT", "editor", "owner"), int.MaxValue, id, "Document", default));
        var method = Assert.IsType<StatusCodeResult>(await handler.ChangeAsync(Request("PATCH", "editor", "owner"), part.Id, id, "Document", default));
        Assert.Equal(StatusCodes.Status405MethodNotAllowed, method.StatusCode);
        Assert.False(await db.PartUploadReservations.AsNoTracking().AnyAsync(item => item.Id == id));
        Assert.IsType<OkObjectResult>(await handler.ChangeAsync(Request("PUT", "editor", "owner"), part.Id, id, "Document", default));
        Assert.IsType<ConflictObjectResult>(await handler.ChangeAsync(Request("DELETE", "admin", "different-user"), part.Id, id, "Document", default));
        Assert.IsType<ConflictObjectResult>(await handler.ChangeAsync(Request("DELETE", "editor", "owner"), part.Id, id, "Picture", default));
        var pending = await db.PartUploadReservations.AsNoTracking().SingleAsync(item => item.Id == id);
        Assert.False(pending.IsCancelled);
        var document = new Document("sheet.pdf", DateTime.UtcNow, "", part.Id);
        document.SetBlob(new DocumentBlob([1], [2], "application/pdf"));
        var actor = new ApprovalActor("owner", "test", "User");
        var attachmentId = await new PartReservedUploadService(options).CompleteDocumentAsync(part.Id, id, document, actor, ["editor"], default);
        Assert.IsType<ConflictObjectResult>(await handler.ChangeAsync(Request("DELETE", "editor", "owner"), part.Id, id, "Document", default));
        Assert.Equal(attachmentId, (await db.PartUploadReservations.AsNoTracking().SingleAsync(item => item.Id == id)).AttachmentId);
    }

    [SqlApprovalWorkflowFact]
    public async Task ChangeAsync_DatabaseFailure_PropagatesInsteadOfReturningConflict()
    {
        await using var db = new ApplicationDbContext(CreateOptions());
        await db.Database.MigrateAsync();
        var options = CreateOptions(new FailLockInterceptor());
        var handler = new UploadReservationHttp(new PartUploadReservationService(options));
        var error = await Assert.ThrowsAsync<InvalidOperationException>(() =>
            handler.ChangeAsync(Request("PUT", "editor", "owner"), 1, Guid.NewGuid(), "Document", default));
        Assert.Equal("Injected database failure.", error.Message);
    }

    [SqlApprovalWorkflowFact]
    public async Task ChangeAsync_AnotherReservationPending_ReturnsConflictAndCanFenceRejectedId()
    {
        var options = CreateOptions();
        await using var db = new ApplicationDbContext(options);
        await db.Database.MigrateAsync();
        var part = new ProductPart("HTTP coordination", "", "", "", DateTime.UtcNow);
        db.ProductParts.Add(part);
        await db.SaveChangesAsync();
        var handler = new UploadReservationHttp(new PartUploadReservationService(options, new UploadReservationCoordination("true")));
        var first = Guid.NewGuid();
        var rejected = Guid.NewGuid();
        Assert.IsType<OkObjectResult>(await handler.ChangeAsync(Request("PUT", "editor", "owner"), part.Id, first, "Document", default));
        var request = Request("PUT", "editor", "other");
        Assert.IsType<ConflictObjectResult>(await handler.ChangeAsync(request, part.Id, rejected, "Picture", default));
        Assert.Equal("no-store", request.HttpContext.Response.Headers.CacheControl.ToString());
        Assert.IsType<OkObjectResult>(await handler.ChangeAsync(Request("DELETE", "editor", "other"), part.Id, rejected, "Picture", default));
        var delayed = Assert.IsType<OkObjectResult>(await handler.ChangeAsync(Request("PUT", "editor", "other"), part.Id, rejected, "Picture", default));
        Assert.Equal("Cancelled", Assert.IsType<PartUploadReservationView>(delayed.Value).Status);
    }

    private static HttpRequest Request(string method, string role, string user)
    {
        var context = new DefaultHttpContext();
        context.Request.Method = method;
        var json = JsonSerializer.Serialize(new { userId = user, identityProvider = "test", userDetails = "User", userRoles = new[] { role } });
        context.Request.Headers[ClientPrincipal.HeaderName] = Convert.ToBase64String(Encoding.UTF8.GetBytes(json));
        return context.Request;
    }

    private static DbContextOptions<ApplicationDbContext> CreateOptions(DbCommandInterceptor? interceptor = null)
    {
        var connection = Environment.GetEnvironmentVariable("QUALITYPILOT_TEST_SQL_CONNECTION")!;
        var target = new SqlConnectionStringBuilder(connection);
        if (target.InitialCatalog != "QualityPilot_CopilotApprovalLock_20261214" ||
            !string.Equals(target.DataSource, "localhost", StringComparison.OrdinalIgnoreCase) || !target.IntegratedSecurity)
            throw new InvalidOperationException("SQL integration tests may only use the dedicated localhost approval-lock database with integrated authentication.");
        var builder = new DbContextOptionsBuilder<ApplicationDbContext>().UseSqlServer(connection);
        if (interceptor is not null) builder.AddInterceptors(interceptor);
        return builder.Options;
    }

    private sealed class FailLockInterceptor : DbCommandInterceptor
    {
        public override ValueTask<InterceptionResult<DbDataReader>> ReaderExecutingAsync(DbCommand command,
            CommandEventData eventData, InterceptionResult<DbDataReader> result, CancellationToken cancellationToken = default)
        {
            if (command.CommandText.Contains("UPDLOCK", StringComparison.Ordinal))
                throw new InvalidOperationException("Injected database failure.");
            return base.ReaderExecutingAsync(command, eventData, result, cancellationToken);
        }
    }
}
