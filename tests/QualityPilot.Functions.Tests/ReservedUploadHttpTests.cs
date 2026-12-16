using System.Text;
using System.Text.Json;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Data.SqlClient;
using Microsoft.EntityFrameworkCore;
using QualityPilot.Api.Requests;
using QualityPilot.Api.Services;
using QualityPilot.Application.Approvals;
using QualityPilot.Domain.Entities;
using QualityPilot.Functions;
using QualityPilot.Functions.Security;
using QualityPilot.Infrastructure.Persistence;
using SkiaSharp;

namespace QualityPilot.Functions.Tests;

[Collection("SQL approval workflow")]
public sealed class ReservedUploadHttpTests
{
    private static readonly ApprovalActor Owner = new("owner", "test", "User");

    [SqlApprovalWorkflowFact]
    public async Task CompleteAsync_DocumentAndPictureRetries_ReturnRetainedIds()
    {
        var options = CreateOptions();
        await using var db = new ApplicationDbContext(options);
        await db.Database.MigrateAsync();
        var part = new ProductPart("Reserved HTTP uploads", "", "", "", DateTime.UtcNow);
        db.ProductParts.Add(part);
        await db.SaveChangesAsync();
        var reservations = new PartUploadReservationService(options);
        var handler = CreateHandler(options);
        foreach (var kind in new[] { "Document", "Picture" })
        {
            var id = Guid.NewGuid();
            await reservations.ReserveAsync(part.Id, id, kind, Owner, ["editor"], default);
            var request = Request();
            var first = Assert.IsType<OkObjectResult>(await handler.CompleteAsync(request, part.Id, id, kind, default));
            var view = Assert.IsType<PartUploadReservationView>(first.Value);
            Assert.Equal("Completed", view.Status);
            Assert.True(view.AttachmentId > 0);
            Assert.Equal("no-store", request.HttpContext.Response.Headers.CacheControl.ToString());
            var replay = Assert.IsType<OkObjectResult>(await handler.CompleteAsync(Request(), part.Id, id, kind, default));
            Assert.Equal(view, replay.Value);
            Assert.IsType<ConflictObjectResult>(await handler.CompleteAsync(Request(content: "different"), part.Id, id, kind, default));
            var stored = await db.PartUploadReservations.AsNoTracking().SingleAsync(item => item.Id == id);
            Assert.Equal(view.AttachmentId, stored.AttachmentId);
            if (kind == "Document")
                Assert.Single(await db.Documents.AsNoTracking().Where(item => item.PartId == part.Id).ToListAsync());
            else
                Assert.Single(await db.Pictures.AsNoTracking().Where(item => item.PartId == part.Id).ToListAsync());
        }
    }

    [SqlApprovalWorkflowFact]
    public async Task CompleteAsync_InvalidOrCancelledRequests_DoNotCreateAttachments()
    {
        var options = CreateOptions();
        await using var db = new ApplicationDbContext(options);
        await db.Database.MigrateAsync();
        var part = new ProductPart("Reserved HTTP validation", "", "", "", DateTime.UtcNow);
        db.ProductParts.Add(part);
        await db.SaveChangesAsync();
        var reservations = new PartUploadReservationService(options);
        var id = Guid.NewGuid();
        await reservations.ReserveAsync(part.Id, id, "Document", Owner, ["editor"], default);
        var handler = CreateHandler(options);
        var missingPrincipal = Request();
        missingPrincipal.Headers.Remove(ClientPrincipal.HeaderName);
        Assert.IsType<UnauthorizedResult>(await handler.CompleteAsync(missingPrincipal, part.Id, id, "Document", default));
        var reader = Assert.IsType<ObjectResult>(await handler.CompleteAsync(Request(role: "reader"), part.Id, id, "Document", default));
        Assert.Equal(403, reader.StatusCode);
        Assert.IsType<NotFoundResult>(await handler.CompleteAsync(Request(user: "other"), part.Id, id, "Document", default));
        Assert.IsType<NotFoundResult>(await handler.CompleteAsync(Request(), part.Id, Guid.NewGuid(), "Document", default));
        Assert.IsType<ConflictObjectResult>(await handler.CompleteAsync(Request(), part.Id, id, "Picture", default));
        Assert.IsType<BadRequestObjectResult>(await handler.CompleteAsync(Request(), part.Id, id, "document", default));
        var invalidJson = Request();
        invalidJson.Body = new MemoryStream(Encoding.UTF8.GetBytes("{"));
        Assert.IsType<BadRequestObjectResult>(await handler.CompleteAsync(invalidJson, part.Id, id, "Document", default));
        var oversized = Request();
        oversized.ContentLength = 20 * 1024 * 1024;
        Assert.Equal(413, Assert.IsType<ObjectResult>(await handler.CompleteAsync(oversized, part.Id, id, "Document", default)).StatusCode);
        await reservations.CancelAsync(part.Id, id, "Document", Owner, ["editor"], default);
        Assert.IsType<ConflictObjectResult>(await handler.CompleteAsync(Request(), part.Id, id, "Document", default));
        Assert.False(await db.Documents.AsNoTracking().AnyAsync(item => item.PartId == part.Id));
        Assert.False(await db.Pictures.AsNoTracking().AnyAsync(item => item.PartId == part.Id));
    }

    [SqlApprovalWorkflowFact]
    public async Task CompleteAsync_RealPictureProcessing_ValidatesAndPersistsOriginalAndThumbnail()
    {
        var options = CreateOptions();
        await using var db = new ApplicationDbContext(options);
        await db.Database.MigrateAsync();
        var part = new ProductPart("Reserved real picture", "", "", "", DateTime.UtcNow);
        db.ProductParts.Add(part);
        await db.SaveChangesAsync();
        var id = Guid.NewGuid();
        await new PartUploadReservationService(options).ReserveAsync(part.Id, id, "Picture", Owner, ["editor"], default);
        var handler = new ReservedUploadHttp(new PartUploadReservationLookup(options), new PartReservedUploadService(options),
            new PictureDataProcessor(), new FakeDocumentProcessor(), TimeProvider.System);
        Assert.IsType<BadRequestObjectResult>(await handler.CompleteAsync(Request(content: "bad", contentType: "image/png"), part.Id, id, "Picture", default));
        using var bitmap = new SKBitmap(2, 2);
        bitmap.Erase(SKColors.Red);
        using var image = SKImage.FromBitmap(bitmap);
        using var encoded = image.Encode(SKEncodedImageFormat.Png, 100);
        var original = encoded.ToArray();
        var base64 = Convert.ToBase64String(original);
        var result = Assert.IsType<OkObjectResult>(await handler.CompleteAsync(Request(content: base64, contentType: "image/png"), part.Id, id, "Picture", default));
        var view = Assert.IsType<PartUploadReservationView>(result.Value);
        var replay = Assert.IsType<OkObjectResult>(await handler.CompleteAsync(Request(content: base64, contentType: "image/png"), part.Id, id, "Picture", default));
        Assert.Equal(view, replay.Value);
        var picture = await db.Pictures.AsNoTracking().Include(item => item.Blob).SingleAsync(item => item.Id == view.AttachmentId);
        Assert.Equal(original, picture.Blob!.OriginalBytes);
        using var thumbnail = SKBitmap.Decode(picture.Blob.ThumbnailBytes);
        Assert.NotNull(thumbnail);
        Assert.Equal(2, thumbnail.Width);
        Assert.Equal(2, thumbnail.Height);
    }

    private static ReservedUploadHttp CreateHandler(DbContextOptions<ApplicationDbContext> options) =>
        new(new PartUploadReservationLookup(options), new PartReservedUploadService(options), new FakePictureProcessor(), new FakeDocumentProcessor(), TimeProvider.System);

    private static HttpRequest Request(string role = "editor", string user = "owner", string content = "content", string contentType = "test/type")
    {
        var context = new DefaultHttpContext();
        context.Request.Method = "POST";
        context.Request.ContentType = "application/json";
        var principal = JsonSerializer.Serialize(new { userId = user, identityProvider = "test", userDetails = "User", userRoles = new[] { role } });
        context.Request.Headers[ClientPrincipal.HeaderName] = Convert.ToBase64String(Encoding.UTF8.GetBytes(principal));
        var body = JsonSerializer.Serialize(new { name = "attachment", notes = "notes", contentType, originalBase64 = content });
        context.Request.Body = new MemoryStream(Encoding.UTF8.GetBytes(body));
        return context.Request;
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

    private sealed class FakeDocumentProcessor : IDocumentDataProcessor
    {
        public ProcessedDocumentData ProcessBase64(UploadDocumentBase64Request request) =>
            new(Encoding.UTF8.GetBytes(request.Base64Data), [42], request.ContentType);
        public Task<ProcessedDocumentData> ProcessMultipartAsync(UploadDocumentMultipartRequest request, CancellationToken cancellationToken) =>
            throw new NotSupportedException();
    }

    private sealed class FakePictureProcessor : IPictureDataProcessor
    {
        public ProcessedPictureData ProcessBase64(UploadPictureBase64Request request) =>
            new(Encoding.UTF8.GetBytes(request.Base64Data), [42], request.ContentType);
        public Task<ProcessedPictureData> ProcessMultipartAsync(UploadPictureMultipartRequest request, CancellationToken cancellationToken) =>
            throw new NotSupportedException();
    }
}
