using System.Text.Json;
using QualityPilot.Domain.Entities;

namespace QualityPilot.Infrastructure.Persistence;

/// <summary>Persists one submission's sequence independently of mutable configuration.</summary>
public sealed class StoredApprovalSequence
{
    private StoredApprovalSequence() { }

    /// <summary>Creates stored state for a part and submission.</summary>
    public StoredApprovalSequence(Guid id, int partId, ApprovalSequence sequence)
    {
        if (id == Guid.Empty)
        {
            throw new ArgumentException("A submission identifier is required.", nameof(id));
        }
        if (partId <= 0)
        {
            throw new ArgumentOutOfRangeException(nameof(partId));
        }
        Id = id;
        PartId = partId;
        Update(sequence);
    }

    /// <summary>The submission identifier.</summary>
    public Guid Id { get; private set; }
    /// <summary>The part whose submission is represented.</summary>
    public int PartId { get; private set; }
    /// <summary>Whether this is the current submission for the part.</summary>
    public bool IsCurrent { get; private set; } = true;
    /// <summary>Optimistic concurrency token assigned by SQL Server.</summary>
    public byte[] RowVersion { get; private set; } = [];
    /// <summary>The serialized, versioned state.</summary>
    public string StateJson { get; private set; } = string.Empty;

    /// <summary>Replaces the serialized state; saving is controlled by the unit of work.</summary>
    public void Update(ApprovalSequence sequence)
    {
        ArgumentNullException.ThrowIfNull(sequence);
        if (!IsCurrent)
        {
            throw new InvalidOperationException("A historical submission cannot be changed.");
        }
        var next = sequence.Capture();
        if (StateJson.Length > 0)
        {
            var previous = Restore().Capture();
            if (previous.IsPartLocked && !next.IsPartLocked)
            {
                throw new InvalidOperationException("A previously locked part cannot be unlocked.");
            }
            if (previous.Steps.Length != next.Steps.Length || previous.Steps.Zip(next.Steps).Any(pair =>
                pair.First.Key != pair.Second.Key || pair.First.Name != pair.Second.Name ||
                pair.First.LocksPartWhenApproved != pair.Second.LocksPartWhenApproved ||
                !pair.First.ReviewerRoles.SequenceEqual(pair.Second.ReviewerRoles)))
            {
                throw new InvalidOperationException("A submission's approval configuration cannot be changed.");
            }
        }
        StateJson = JsonSerializer.Serialize(new Envelope(1, next));
    }

    /// <summary>Creates a pending, still-locked successor after an administrator changes a locked part.</summary>
    /// <remarks>The caller must hold the part transaction lock and atomically persist both versions, the changed part, a snapshot and an audit record. This method does not save changes.</remarks>
    public StoredApprovalSequence CreateSuccessorForLockedChange(Guid successorId, IEnumerable<string> actorRoles)
    {
        if (!IsCurrent)
        {
            throw new InvalidOperationException("Only the current submission can be superseded.");
        }
        if (successorId == Id)
        {
            throw new ArgumentException("The successor must have a different identifier.", nameof(successorId));
        }
        var sequence = Restore();
        sequence.ResetForPartChange(actorRoles);
        var successor = new StoredApprovalSequence(successorId, PartId, sequence);
        IsCurrent = false;
        return successor;
    }

    /// <summary>Creates a pending successor for a draft submitted before the part locks.</summary>
    /// <remarks>The caller must hold the part transaction lock, check both concurrency tokens and atomically persist both versions, the applied draft, a snapshot and an audit record. This method does not save changes.</remarks>
    /// <param name="successorId">The new submission identifier.</param>
    /// <param name="definitions">The approval configuration for the new submission.</param>
    /// <param name="actorRoles">The roles of the user submitting the draft.</param>
    /// <returns>The new current sequence, not yet persisted.</returns>
    public StoredApprovalSequence CreateSuccessorForDraftSubmission(Guid successorId,
        IEnumerable<ApprovalStepDefinition> definitions, IEnumerable<string> actorRoles)
    {
        if (!IsCurrent)
        {
            throw new InvalidOperationException("Only the current submission can be superseded.");
        }
        if (successorId == Guid.Empty || successorId == Id)
        {
            throw new ArgumentException("The successor must have a different non-empty identifier.", nameof(successorId));
        }
        var sequence = Restore().CreateForDraftSubmission(definitions, actorRoles);
        var successor = new StoredApprovalSequence(successorId, PartId, sequence);
        IsCurrent = false;
        return successor;
    }

    /// <summary>Loads and validates the stored state without modifying the record.</summary>
    public ApprovalSequence Restore()
    {
        var envelope = JsonSerializer.Deserialize<Envelope>(StateJson)
            ?? throw new InvalidOperationException("Stored approval sequence is missing.");
        if (envelope.Version != 1 || envelope.State is null)
        {
            throw new InvalidOperationException("Stored approval sequence has an unsupported version or missing state.");
        }
        return ApprovalSequence.Restore(envelope.State);
    }

    private sealed record Envelope(int Version, ApprovalSequenceState State);
}
