using System.Collections.Generic;
using SkyCD.Plugin.InternetSource.Smb.Sources;
using SkyCD.SDK.Capabilities.Sources;
using SkyCD.SDK.Services;
using SkyCD.SDK.Capabilities.Sources.RemoteCatalog;

namespace SkyCD.Plugin.InternetSource.Smb;

public sealed class SmbInternetSource : IRemoteCatalogConnectorProvider, IRemoteConnectionUiCapability
{
    public SmbInternetSource() : this(null)
    {
    }

    public SmbInternetSource(IPluginIconResolver? iconResolver)
    {
        Connectors =
        [
            new SmbCatalogConnector() { IconResolver = iconResolver },
        ];
    }

    public IReadOnlyList<IRemoteCatalogConnector> Connectors { get; }

    public IReadOnlyCollection<string> Schemes { get; } = ["smb"];
}
