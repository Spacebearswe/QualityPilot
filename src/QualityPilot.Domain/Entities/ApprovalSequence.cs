using System.Collections.ObjectModel;

namespace QualityPilot.Domain.Entities;

/// <summary>Defines one ordered, required step in an approval sequence.</summary>
public sealed class ApprovalStepDefinition
{
    /// <summary>Creates a step definition with the roles allowed to review it.</summary>
    public ApprovalStepDefinition(string key, string name, IEnumerable<string> reviewerRoles, bool locksPartWhenApproved)
    {
        if (string.IsNullOrWhiteSpace(key) || key.Length > 100)
        {
            throw new ArgumentException("A step key of at most 100 characters is required.", nameof(key));
        }
        if (string.IsNullOrWhiteSpace(name) || name.Length > 200)
        {
            throw new ArgumentException("A step name of at most 200 characters is required.", nameof(name));
        }
        ArgumentNullException.ThrowIfNull(reviewerRoles);
        var roles = reviewerRoles.Select(role => role?.Trim()).ToArray();
        if (roles.Length == 0 || roles.Any(role => string.IsNullOrWhiteSpace(role) || role.Length > 100))
        {
            throw new ArgumentException("At least one valid reviewer role is required.", nameof(reviewerRoles));
        }

        Key = key.Trim();
        Name = name.Trim();
        ReviewerRoles = Array.AsReadOnly(roles.Select(role => role!).Distinct(StringComparer.OrdinalIgnoreCase).ToArray());
        LocksPartWhenApproved = locksPartWhenApproved;
    }

    /// <summary>Stable step identifier, independent of the display name.</summary>
    public string Key { get; }
    /// <summary>Name captured when the sequence was created.</summary>
    public string Name { get; }
    /// <summary>Roles permitted to make a decision.</summary>
    public IReadOnlyList<string> ReviewerRoles { get; }
    /// <summary>Whether passing this step permanently locks the part to administrators.</summary>
    public bool LocksPartWhenApproved { get; }
}

/// <summary>One status transition to persist in the audit trail.</summary>
public sealed record ApprovalStepChange(string StepKey, string PreviousStatus, string NewStatus);

/// <summary>A captured step and its current status for persistence.</summary>
public sealed record ApprovalStepState(string Key, string Name, string[] ReviewerRoles, bool LocksPartWhenApproved, string Status);

/// <summary>The persisted sequence state, including the permanent lock.</summary>
public sealed record ApprovalSequenceState(bool IsPartLocked, ApprovalStepState[] Steps);

/// <summary>A submitted sequence whose ordered steps and reviewer roles are fixed for that submission.</summary>
public sealed class ApprovalSequence
{
    private readonly List<Step> steps;

    /// <summary>Creates a pending sequence from an ordered configuration.</summary>
    public ApprovalSequence(IEnumerable<ApprovalStepDefinition> definitions)
    {
        ArgumentNullException.ThrowIfNull(definitions);
        var configuredSteps = definitions.ToArray();
        if (configuredSteps.Length == 0 || configuredSteps.Any(step => step is null))
        {
            throw new ArgumentException("At least one approval step is required.", nameof(definitions));
        }
        if (configuredSteps.Select(step => step.Key).Distinct(StringComparer.OrdinalIgnoreCase).Count() != configuredSteps.Length)
        {
            throw new ArgumentException("Approval step keys must be unique.", nameof(definitions));
        }

        steps = configuredSteps.Select(step => new Step(step)).ToList();
    }

    /// <summary>Whether a locking step has ever been approved in this sequence.</summary>
    public bool IsPartLocked { get; private set; }

    /// <summary>Whether all required steps are currently approved.</summary>
    public bool IsUsable => steps.All(step => step.Status == UseApprovalStatuses.Ok);

    /// <summary>Returns the captured definitions and current statuses in review order.</summary>
    public IReadOnlyList<(ApprovalStepDefinition Definition, string Status)> Steps =>
        new ReadOnlyCollection<(ApprovalStepDefinition, string)>(steps.Select(step => (step.Definition, step.Status)).ToList());

    /// <summary>Captures an independent copy of the sequence for persistence.</summary>
    public ApprovalSequenceState Capture() => new(IsPartLocked, steps.Select(step => new ApprovalStepState(
        step.Definition.Key, step.Definition.Name, step.Definition.ReviewerRoles.ToArray(),
        step.Definition.LocksPartWhenApproved, step.Status)).ToArray());

    /// <summary>Restores a sequence, rejecting invalid or inconsistent persisted state.</summary>
    public static ApprovalSequence Restore(ApprovalSequenceState state)
    {
        ArgumentNullException.ThrowIfNull(state);
        ArgumentNullException.ThrowIfNull(state.Steps);
        if (state.Steps.Any(step => step is null))
        {
            throw new ArgumentException("A stored step is missing.", nameof(state));
        }
        var sequence = new ApprovalSequence(state.Steps.Select(step =>
            new ApprovalStepDefinition(step.Key, step.Name, step.ReviewerRoles, step.LocksPartWhenApproved)));
        for (var index = 0; index < state.Steps.Length; index++)
        {
            var status = UseApprovalStatuses.Normalize(state.Steps[index].Status);
            if (status == UseApprovalStatuses.Ok && state.Steps[index].LocksPartWhenApproved && !state.IsPartLocked)
            {
                throw new ArgumentException("An approved locking step requires the permanent lock.", nameof(state));
            }
            sequence.steps[index].Status = status;
        }
        sequence.IsPartLocked = state.IsPartLocked;
        return sequence;
    }

    /// <summary>Creates a pending sequence for a new submission while this part is still unlocked.</summary>
    /// <param name="definitions">The approval configuration captured for the new submission.</param>
    /// <param name="actorRoles">The roles of the user submitting the draft.</param>
    /// <returns>A new unlocked sequence; this sequence is unchanged.</returns>
    public ApprovalSequence CreateForDraftSubmission(IEnumerable<ApprovalStepDefinition> definitions, IEnumerable<string> actorRoles)
    {
        ArgumentNullException.ThrowIfNull(actorRoles);
        if (!actorRoles.Any(role => string.Equals(role, "editor", StringComparison.OrdinalIgnoreCase) ||
                                    string.Equals(role, "admin", StringComparison.OrdinalIgnoreCase)))
        {
            throw new UnauthorizedAccessException("Only editors and administrators can submit a draft.");
        }
        if (IsPartLocked)
        {
            throw new InvalidOperationException("A draft cannot be submitted after the part is locked.");
        }
        var successor = new ApprovalSequence(definitions);
        if (!successor.steps.Any(step => step.Definition.LocksPartWhenApproved))
        {
            throw new ArgumentException("The approval sequence must contain a locking step.", nameof(definitions));
        }
        return successor;
    }

    /// <summary>Changes one step and resets later decisions when a preceding approval is withdrawn.</summary>
    public IReadOnlyList<ApprovalStepChange> Decide(string stepKey, string status, IEnumerable<string> actorRoles)
    {
        ArgumentNullException.ThrowIfNull(actorRoles);
        var normalizedStatus = UseApprovalStatuses.Normalize(status);
        var index = steps.FindIndex(step => string.Equals(step.Definition.Key, stepKey, StringComparison.OrdinalIgnoreCase));
        if (index < 0)
        {
            throw new ArgumentException("The approval step does not exist in this sequence.", nameof(stepKey));
        }
        var step = steps[index];
        if (!actorRoles.Any(role => step.Definition.ReviewerRoles.Contains(role, StringComparer.OrdinalIgnoreCase)))
        {
            throw new UnauthorizedAccessException("The user cannot review this approval step.");
        }
        return ChangeStep(index, normalizedStatus);
    }

    private IReadOnlyList<ApprovalStepChange> ChangeStep(int index, string normalizedStatus)
    {
        if (steps.Take(index).Any(previous => previous.Status != UseApprovalStatuses.Ok))
        {
            throw new InvalidOperationException("Earlier approval steps must be Ok first.");
        }
        var step = steps[index];
        var changes = new List<ApprovalStepChange>();
        SetStatus(step, normalizedStatus, changes);
        if (normalizedStatus == UseApprovalStatuses.Ok && step.Definition.LocksPartWhenApproved)
        {
            IsPartLocked = true;
        }
        if (normalizedStatus != UseApprovalStatuses.Ok)
        {
            foreach (var laterStep in steps.Skip(index + 1))
            {
                SetStatus(laterStep, UseApprovalStatuses.Pending, changes);
            }
        }
        return changes.AsReadOnly();
    }

    /// <summary>Corrects only the selected status as an administrator, regardless of step order.</summary>
    public IReadOnlyList<ApprovalStepChange> Correct(string stepKey, string status, IEnumerable<string> actorRoles)
    {
        ArgumentNullException.ThrowIfNull(actorRoles);
        if (!actorRoles.Contains("admin", StringComparer.OrdinalIgnoreCase))
        {
            throw new UnauthorizedAccessException("Only an administrator can correct an approval status.");
        }
        var normalizedStatus = UseApprovalStatuses.Normalize(status);
        var step = steps.Find(item => string.Equals(item.Definition.Key, stepKey, StringComparison.OrdinalIgnoreCase))
            ?? throw new ArgumentException("The approval step does not exist in this sequence.", nameof(stepKey));
        var changes = new List<ApprovalStepChange>();
        SetStatus(step, normalizedStatus, changes);
        if (normalizedStatus == UseApprovalStatuses.Ok && step.Definition.LocksPartWhenApproved)
        {
            IsPartLocked = true;
        }
        return changes.AsReadOnly();
    }

    /// <summary>Returns every step to pending after an administrator changes a previously locked part.</summary>
    public IReadOnlyList<ApprovalStepChange> ResetForPartChange(IEnumerable<string> actorRoles)
    {
        ArgumentNullException.ThrowIfNull(actorRoles);
        if (!actorRoles.Contains("admin", StringComparer.OrdinalIgnoreCase))
        {
            throw new UnauthorizedAccessException("Only an administrator can change a locked part.");
        }
        if (!IsPartLocked)
        {
            throw new InvalidOperationException("The part has not been locked by an approval.");
        }

        var changes = new List<ApprovalStepChange>();
        foreach (var step in steps)
        {
            SetStatus(step, UseApprovalStatuses.Pending, changes);
        }
        return changes.AsReadOnly();
    }

    private static void SetStatus(Step step, string status, List<ApprovalStepChange> changes)
    {
        if (step.Status != status)
        {
            changes.Add(new ApprovalStepChange(step.Definition.Key, step.Status, status));
            step.Status = status;
        }
    }

    private sealed class Step(ApprovalStepDefinition definition)
    {
        public ApprovalStepDefinition Definition { get; } = definition;
        public string Status { get; set; } = UseApprovalStatuses.Pending;
    }
}
