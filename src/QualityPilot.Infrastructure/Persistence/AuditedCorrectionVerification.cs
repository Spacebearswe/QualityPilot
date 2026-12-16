namespace QualityPilot.Infrastructure.Persistence;

/// <summary>Controls whether workflow checks recognize audited part metadata corrections.</summary>
public sealed class AuditedCorrectionVerification
{
    /// <summary>Parses the opt-in setting; missing means disabled.</summary>
    /// <param name="setting">The configured boolean value.</param>
    public AuditedCorrectionVerification(string? setting)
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
            throw new InvalidOperationException("Workflow:RecognizeAuditedPartCorrections must be true or false.");
        }
    }

    /// <summary>Whether the latest audited correction is accepted by snapshot checks.</summary>
    public bool IsEnabled { get; }
}
