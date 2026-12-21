using SkyCD.SDK.Sources.Live.Configuration;

namespace SkyCD.Plugin.InternetSource.Smb.Configuration;

internal sealed record SmbSourceConfiguration : ILiveSourceConfigurationModel
{
    public bool IsEnabled { get; init; } = true;

    public string? ConnectionType { get; init; }

    public string? Host { get; init; }

    public int Port { get; init; }

    public string? Path { get; init; }

    public string? Username { get; init; }

    public string? Password { get; init; }

    public bool Anonymous { get; init; }

    public string? Domain { get; init; }

    public bool InitialListingComplete { get; init; }
}
