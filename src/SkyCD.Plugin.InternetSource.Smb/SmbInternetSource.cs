using System;
using System.Collections.Generic;
using SkyCD.Plugin.InternetSource.Smb.Sources;
using SkyCD.SDK.Capabilities.Sources;
using SkyCD.SDK.Capabilities.Sources.RemoteCatalog;
using SkyCD.SDK.Services;

namespace SkyCD.Plugin.InternetSource.Smb;

public sealed class SmbInternetSource : IRemoteCatalogConnectorProvider, IRemoteConnectionUiCapability
{
    public SmbInternetSource(IPluginIconResolver iconResolver)
    {
        ArgumentNullException.ThrowIfNull(iconResolver);
        Connectors =
        [
            new SmbCatalogConnector(iconResolver),
        ];
    }

    public IReadOnlyList<IRemoteCatalogConnector> Connectors { get; }

    public IReadOnlyCollection<string> Schemes { get; } = ["smb"];
}
