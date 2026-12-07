using System.Collections.Generic;
using System;
using SkyCD.Plugin.InternetSource.Smb.Sources;
using SkyCD.SDK.Capabilities.Sources;
using SkyCD.SDK.Services;
using SkyCD.SDK.Capabilities.Sources.RemoteCatalog;

namespace SkyCD.Plugin.InternetSource.Smb;

public sealed class SmbInternetSource : IRemoteCatalogConnectorProvider, IRemoteConnectionUiCapability
{
    public SmbInternetSource() : this(IconUnavailable)
    {
    }

    public SmbInternetSource(IPluginIconResolver iconResolver)
        : this((iconResolver ?? throw new ArgumentNullException(nameof(iconResolver))).ResolveEmoji)
    {
    }

    private SmbInternetSource(Func<string, object> resolveEmoji)
    {
        Connectors =
        [
            new SmbCatalogConnector(resolveEmoji),
        ];
    }

    internal static object IconUnavailable(string emoji) => throw new PluginIconResolutionException(emoji);

    public IReadOnlyList<IRemoteCatalogConnector> Connectors { get; }

    public IReadOnlyCollection<string> Schemes { get; } = ["smb"];
}
