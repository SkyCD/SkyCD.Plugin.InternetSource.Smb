using System;
using SkyCD.SDK.Collections;
using System.Collections.Generic;
using SkyCD.Plugin.InternetSource.Smb.Sources;
using SkyCD.SDK.Services;
using SkyCD.SDK.Capabilities.Sources.RemoteCatalog;

namespace SkyCD.Plugin.InternetSource.Smb;

public sealed partial class SmbInternetSource : SkyCD.SDK.Capabilities.Sources.ILiveSource, SkyCD.SDK.Capabilities.IHasSecretProperties, IRemoteCatalogFileSession
{
    public SmbInternetSource(IPluginIconResolver iconResolver, ICatalogCollection? catalog = null)
    {
        ArgumentNullException.ThrowIfNull(iconResolver);
        this.catalog = catalog;
        Connectors =
        [
            new SmbCatalogConnector(iconResolver),
        ];
    }

    internal IReadOnlyList<SmbCatalogConnector> Connectors { get; }
}
