using QualityPilot.Domain.Entities;

namespace QualityPilot.Functions.Tests;

public class PartChangeRequestTests
{
    private static readonly DateTime RequestedAt = new(2026, 12, 14, 12, 0, 0, DateTimeKind.Utc);

    [Fact]
    public void Constructor_ValidRequest_StoresOpenRequestAndIdentity()
    {
        var request = new PartChangeRequest(3, "  Replace seal  ", "user-1", "aad", "Alice", RequestedAt);

        Assert.Equal(3, request.PartId);
        Assert.Equal("Replace seal", request.Message);
        Assert.Equal("Open", request.Status);
        Assert.Equal("user-1", request.RequestedById);
        Assert.Equal("aad", request.RequestedByProvider);
        Assert.Equal("Alice", request.RequestedByName);
        Assert.Equal(RequestedAt, request.RequestedAt);
        Assert.Null(request.ReviewedAt);
    }

    [Theory]
    [InlineData(true, "Accepted")]
    [InlineData(false, "Declined")]
    public void Review_OpenRequest_RecordsDecisionAndReviewer(bool accept, string expectedStatus)
    {
        var request = NewRequest();
        var reviewedAt = RequestedAt.AddMinutes(2);

        request.Review(accept, "user-2", "aad", "Bob", reviewedAt, "Reviewed");

        Assert.Equal(expectedStatus, request.Status);
        Assert.Equal("user-2", request.ReviewedById);
        Assert.Equal("aad", request.ReviewedByProvider);
        Assert.Equal("Bob", request.ReviewedByName);
        Assert.Equal(reviewedAt, request.ReviewedAt);
        Assert.Equal("Reviewed", request.Response);
    }

    [Fact]
    public void Review_AlreadyReviewed_RejectsSecondDecision()
    {
        var request = NewRequest();
        request.Review(true, "user-2", "aad", "Bob", RequestedAt.AddMinutes(1), null);

        Assert.Throws<InvalidOperationException>(() => request.Review(false, "user-3", "aad", "Cara", RequestedAt.AddMinutes(2), null));
        Assert.Equal("Accepted", request.Status);
        Assert.Equal("user-2", request.ReviewedById);
    }

    [Fact]
    public void MarkApplied_AcceptedRequest_RetainsSuccessorAndRejectsRepeat()
    {
        var request = NewRequest();
        request.Review(true, "user-2", "aad", "Bob", RequestedAt.AddMinutes(1), null);
        var submissionId = Guid.NewGuid();

        request.MarkApplied(submissionId);

        Assert.Equal("Applied", request.Status);
        Assert.Equal(submissionId, request.AppliedSubmissionId);
        Assert.Throws<InvalidOperationException>(() => request.MarkApplied(Guid.NewGuid()));
        Assert.Equal(submissionId, request.AppliedSubmissionId);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void MarkApplied_OpenOrDeclinedRequest_RejectsApplication(bool declined)
    {
        var request = NewRequest();
        if (declined)
            request.Review(false, "user-2", "aad", "Bob", RequestedAt.AddMinutes(1), null);

        Assert.Throws<InvalidOperationException>(() => request.MarkApplied(Guid.NewGuid()));
        Assert.Null(request.AppliedSubmissionId);
    }

    [Fact]
    public void MarkApplied_EmptySubmission_LeavesRequestAccepted()
    {
        var request = NewRequest();
        request.Review(true, "user-2", "aad", "Bob", RequestedAt.AddMinutes(1), null);

        Assert.Throws<ArgumentException>(() => request.MarkApplied(Guid.Empty));
        Assert.Equal("Accepted", request.Status);
        Assert.Null(request.AppliedSubmissionId);
    }

    [Fact]
    public void Constructor_BlankMessage_RejectsRequest() =>
        Assert.Throws<ArgumentException>(() => new PartChangeRequest(3, " ", "user-1", "aad", "Alice", RequestedAt));

    [Fact]
    public void Review_TimeBeforeRequest_RejectsDecisionWithoutMutatingRequest()
    {
        var request = NewRequest();

        Assert.Throws<ArgumentException>(() => request.Review(true, "user-2", "aad", "Bob", RequestedAt.AddSeconds(-1), null));
        Assert.Equal("Open", request.Status);
        Assert.Null(request.ReviewedAt);
    }

    private static PartChangeRequest NewRequest() => new(3, "Replace seal", "user-1", "aad", "Alice", RequestedAt);
}
