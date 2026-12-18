using SkyCD.SDK.Capabilities.Sources;

namespace SkyCD.Plugin.InternetSource.Smb.Configuration;

internal sealed class SmbSourceConfiguration : ILiveSourceConfigurationModel
{
    public bool IsEnabled { get; init; } = true;

    public string? Connection { get; init; }

    public bool InitialListingComplete { get; init; }
}
