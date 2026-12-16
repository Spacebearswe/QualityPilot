namespace QualityPilot.Infrastructure.Persistence;

/// <summary>Indicates that a requested upload reservation transition conflicts with retained state.</summary>
public sealed class UploadReservationConflictException : InvalidOperationException
{
    /// <summary>Creates a reservation conflict with a descriptive message.</summary>
    /// <param name="message">The conflict description.</param>
    public UploadReservationConflictException(string message) : base(message) { }
}
