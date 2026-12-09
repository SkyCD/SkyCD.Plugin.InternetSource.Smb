using System;
using System.Collections.Generic;
using SkyCD.Plugin.InternetSource.Smb.Sources;
using SkyCD.SDK.Capabilities.Sources.RemoteCatalog;
using SkyCD.SDK.Services;

namespace SkyCD.Plugin.InternetSource.Smb;

public sealed class SmbInternetSource : IRemoteCatalogConnectorProvider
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
}
