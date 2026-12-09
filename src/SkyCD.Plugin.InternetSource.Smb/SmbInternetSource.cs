using System;
using System.Collections.Generic;
using SkyCD.Plugin.InternetSource.Smb.Sources;
using SkyCD.SDK.Capabilities.Sources.RemoteCatalog;
using SkyCD.SDK.Services;

namespace SkyCD.Plugin.InternetSource.Smb;

public sealed partial class SmbInternetSource : IRemoteCatalogConnectorProvider, SkyCD.SDK.Capabilities.Sources.ILiveSource, SkyCD.SDK.Capabilities.IHasSecretProperties
{
    public SmbInternetSource(IPluginIconResolver iconResolver, ICatalogService? catalog = null)
    {
        ArgumentNullException.ThrowIfNull(iconResolver);
        this.catalog = catalog;
        Connectors =
        [
            new SmbCatalogConnector(iconResolver),
        ];
    }

    public IReadOnlyList<IRemoteCatalogConnector> Connectors { get; }
}
