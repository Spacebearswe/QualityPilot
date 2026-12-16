namespace QualityPilot.Domain.Entities;

/// <summary>A request to change an approved part and its review decision.</summary>
public sealed class PartChangeRequest
{
    private PartChangeRequest() { }

    /// <summary>Creates an open request for a part.</summary>
    public PartChangeRequest(int partId, string message, string requestedById, string requestedByProvider, string requestedByName, DateTime requestedAt)
    {
        if (partId <= 0) throw new ArgumentOutOfRangeException(nameof(partId));
        ValidateRequired(message, 2000, nameof(message));
        ValidateRequired(requestedById, 200, nameof(requestedById));
        ValidateRequired(requestedByProvider, 100, nameof(requestedByProvider));
        ValidateRequired(requestedByName, 200, nameof(requestedByName));
        if (requestedAt == default || requestedAt.Kind != DateTimeKind.Utc)
            throw new ArgumentException("A UTC request time is required.", nameof(requestedAt));

        PartId = partId;
        Message = message.Trim();
        RequestedById = requestedById;
        RequestedByProvider = requestedByProvider;
        RequestedByName = requestedByName;
        RequestedAt = requestedAt;
    }

    public int Id { get; private set; }
    public int PartId { get; private set; }
    public string Message { get; private set; } = string.Empty;
    public string Status { get; private set; } = "Open";
    public string RequestedById { get; private set; } = string.Empty;
    public string RequestedByProvider { get; private set; } = string.Empty;
    public string RequestedByName { get; private set; } = string.Empty;
    public DateTime RequestedAt { get; private set; }
    public string? ReviewedById { get; private set; }
    public string? ReviewedByProvider { get; private set; }
    public string? ReviewedByName { get; private set; }
    public DateTime? ReviewedAt { get; private set; }
    public string? Response { get; private set; }
    /// <summary>The successor submission and audit created by applying this request, if any.</summary>
    public Guid? AppliedSubmissionId { get; private set; }

    /// <summary>Accepts or declines an open request once, retaining the reviewer and optional response.</summary>
    public void Review(bool accept, string reviewerId, string reviewerProvider, string reviewerName, DateTime reviewedAt, string? response)
    {
        if (Status != "Open") throw new InvalidOperationException("The change request has already been reviewed.");
        ValidateRequired(reviewerId, 200, nameof(reviewerId));
        ValidateRequired(reviewerProvider, 100, nameof(reviewerProvider));
        ValidateRequired(reviewerName, 200, nameof(reviewerName));
        if (reviewedAt == default || reviewedAt.Kind != DateTimeKind.Utc || reviewedAt < RequestedAt)
            throw new ArgumentException("A UTC review time after the request is required.", nameof(reviewedAt));
        if (response?.Length > 2000) throw new ArgumentException("Response must be at most 2000 characters.", nameof(response));

        Status = accept ? "Accepted" : "Declined";
        ReviewedById = reviewerId;
        ReviewedByProvider = reviewerProvider;
        ReviewedByName = reviewerName;
        ReviewedAt = reviewedAt;
        Response = response;
    }

    /// <summary>Marks an accepted request as applied to an audited successor submission.</summary>
    /// <param name="submissionId">The successor submission identifier.</param>
    public void MarkApplied(Guid submissionId)
    {
        if (Status != "Accepted" || AppliedSubmissionId is not null)
            throw new InvalidOperationException("Only an unapplied accepted change request can be applied.");
        if (submissionId == Guid.Empty)
            throw new ArgumentException("A successor submission identifier is required.", nameof(submissionId));
        Status = "Applied";
        AppliedSubmissionId = submissionId;
    }

    private static void ValidateRequired(string value, int maxLength, string parameterName)
    {
        if (string.IsNullOrWhiteSpace(value) || value.Length > maxLength)
            throw new ArgumentException($"A non-empty value of at most {maxLength} characters is required.", parameterName);
    }
}
