namespace Synentra.Infrastructure.Configuration.Logging;

public sealed record FileLoggingConfiguration
{
    public bool Enabled { get; set; } = false;
    public string LogLevel { get; init; } = "Information";
    public string? LogPath { get; init; }
    public string? RollingInterval { get; init; }
    public int? RetainedFileCountLimit { get; init; }

    public static FileLoggingConfiguration Create()
    {
        return new FileLoggingConfiguration
        {
            LogLevel = "Information",
            LogPath = "logs/log-.txt",
            RollingInterval = "Day",
            RetainedFileCountLimit = 7
        };
    }
}