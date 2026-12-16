namespace QualityPilot.Infrastructure.Persistence;

/// <summary>Indicates that a correction cannot be applied to the current workflow state.</summary>
public sealed class PartCorrectionConflictException(string message) : InvalidOperationException(message);
