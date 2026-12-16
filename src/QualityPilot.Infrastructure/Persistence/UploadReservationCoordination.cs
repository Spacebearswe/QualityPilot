namespace QualityPilot.Infrastructure.Persistence;

/// <summary>Controls optional upload reservation coordination for participating hosts.</summary>
public sealed class UploadReservationCoordination
{
    /// <summary>Parses the opt-in setting, defaulting to disabled.</summary>
    /// <param name="setting">The configured boolean value.</param>
    public UploadReservationCoordination(string? setting)
    {
        if (setting is null)
        {
            IsEnabled = false;
        }
        else if (bool.TryParse(setting, out var enabled))
        {
            IsEnabled = enabled;
        }
        else
        {
            throw new InvalidOperationException("Workflow:SinglePendingUploadReservation must be true or false.");
        }
    }

    /// <summary>Whether participating mutations check for pending reservations.</summary>
    public bool IsEnabled { get; }
}
