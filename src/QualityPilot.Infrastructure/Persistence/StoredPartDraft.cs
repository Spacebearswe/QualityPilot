using QualityPilot.Application.ProductParts;

namespace QualityPilot.Infrastructure.Persistence;

/// <summary>Separate, editable part metadata based on one submitted version.</summary>
/// <remarks>Attachment additions are stored separately. The draft must not be used as a submission or live part.</remarks>
public sealed class StoredPartDraft
{
    private StoredPartDraft() { }

    internal StoredPartDraft(int partId, Guid submissionId, ProductPartDetails details, Guid operationId)
    {
        PartId = partId;
        SubmissionId = submissionId;
        Update(details, operationId);
    }

    /// <summary>The part whose draft is stored.</summary>
    public int PartId { get; private set; }
    /// <summary>The submission from which this draft was created.</summary>
    public Guid SubmissionId { get; private set; }
    /// <summary>The draft part name.</summary>
    public string Name { get; private set; } = string.Empty;
    /// <summary>The draft description.</summary>
    public string Description { get; private set; } = string.Empty;
    /// <summary>The draft manufacturer.</summary>
    public string Manufacturer { get; private set; } = string.Empty;
    /// <summary>The draft designation.</summary>
    public string Designation { get; private set; } = string.Empty;
    /// <summary>The draft application date.</summary>
    public DateTime ApplicationDate { get; private set; }
    /// <summary>The SQL concurrency token for this draft.</summary>
    public byte[] RowVersion { get; private set; } = [];
    /// <summary>The last save operation, used to identify a retried commit.</summary>
    public Guid LastOperationId { get; private set; }

    internal void Update(ProductPartDetails details, Guid operationId)
    {
        Name = details.Name;
        Description = details.Description?.Trim() ?? string.Empty;
        Manufacturer = details.Manufacturer?.Trim() ?? string.Empty;
        Designation = details.Designation?.Trim() ?? string.Empty;
        ApplicationDate = details.ApplicationDate;
        LastOperationId = operationId;
    }

    internal void MarkOperation(Guid operationId) => LastOperationId = operationId;
}
