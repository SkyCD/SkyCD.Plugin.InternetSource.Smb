using System.Text.Json.Serialization;
using SkyCD.SDK.Capabilities.Sources;

namespace SkyCD.Plugin.InternetSource.Smb.Configuration;

internal sealed class SmbSourceConfiguration : ILiveSourceConfigurationModel
{
    [JsonPropertyName("skycd.remote_connection")]
    public string? Connection { get; init; }

    [JsonPropertyName("skycd.remote_initial_listing_complete")]
    public bool InitialListingComplete { get; init; }

    [JsonPropertyName("skycd.remote_sync_enabled")]
    public object? AutomaticRefresh { get; init; }
}
