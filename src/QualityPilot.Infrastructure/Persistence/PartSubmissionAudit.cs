using QualityPilot.Application.Approvals;

namespace QualityPilot.Infrastructure.Persistence;

/// <summary>Retained identity and time of a part submission.</summary>
public sealed class PartSubmissionAudit
{
    private PartSubmissionAudit() { }

    /// <summary>Creates a submission event attributed to an authenticated actor.</summary>
    public PartSubmissionAudit(Guid submissionId, int partId, ApprovalActor actor, DateTime occurredAt, string? reason, Guid? previousSubmissionId = null)
    {
        ArgumentNullException.ThrowIfNull(actor);
        if (submissionId == Guid.Empty || partId <= 0)
        {
            throw new ArgumentException("A submission and an existing part are required.");
        }
        if (string.IsNullOrWhiteSpace(actor.UserId) || actor.UserId.Length > 200 ||
            string.IsNullOrWhiteSpace(actor.IdentityProvider) || actor.IdentityProvider.Length > 100 ||
            string.IsNullOrWhiteSpace(actor.UserDetails) || actor.UserDetails.Length > 200)
        {
            throw new ArgumentException("A valid authenticated user identity is required.", nameof(actor));
        }
        if (occurredAt == default || occurredAt.Kind != DateTimeKind.Utc)
        {
            throw new ArgumentException("A UTC submission time is required.", nameof(occurredAt));
        }
        if (reason?.Length > 2000)
        {
            throw new ArgumentException("Reason must be at most 2000 characters.", nameof(reason));
        }
        if (previousSubmissionId == Guid.Empty || previousSubmissionId == submissionId)
        {
            throw new ArgumentException("A previous submission must have a different non-empty identifier.", nameof(previousSubmissionId));
        }
        PreviousSubmissionId = previousSubmissionId;
        SubmissionId = submissionId;
        PartId = partId;
        UserId = actor.UserId;
        IdentityProvider = actor.IdentityProvider;
        UserDetails = actor.UserDetails;
        OccurredAt = occurredAt;
        Reason = reason;
    }

    /// <summary>The submitted sequence and snapshot identifier.</summary>
    public Guid SubmissionId { get; private set; }
    /// <summary>The superseded submission for a part-data change or draft submission, otherwise null.</summary>
    public Guid? PreviousSubmissionId { get; private set; }
    /// <summary>The part identifier retained for history.</summary>
    public int PartId { get; private set; }
    /// <summary>The authenticated user identifier.</summary>
    public string UserId { get; private set; } = string.Empty;
    /// <summary>The authenticated identity provider.</summary>
    public string IdentityProvider { get; private set; } = string.Empty;
    /// <summary>The authenticated user's display details.</summary>
    public string UserDetails { get; private set; } = string.Empty;
    /// <summary>The submission time in UTC.</summary>
    public DateTime OccurredAt { get; private set; }
    /// <summary>The optional submission reason.</summary>
    public string? Reason { get; private set; }
}
