namespace OpenPulse.Infrastructure.Configuration;

/// <summary>
/// Database connectivity configuration resolved from standard connection strings
/// or individual PostgreSQL environment variables.
/// </summary>
public sealed class DatabaseOptions
{
    public const string SectionName = "Database";

    public string ConnectionString { get; set; } = string.Empty;
}
