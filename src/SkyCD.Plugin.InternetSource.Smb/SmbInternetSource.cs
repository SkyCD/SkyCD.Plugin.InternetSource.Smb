using SkyCD.SDK.Localization;
using System;
using SkyCD.SDK.Database.Catalog;
using System.Collections.Generic;
using SkyCD.Plugin.InternetSource.Smb.Sources;
using SkyCD.SDK.UI;

namespace SkyCD.Plugin.InternetSource.Smb;

public sealed partial class SmbInternetSource : SkyCD.SDK.Sources.Live.IInternetSourceCapability, SkyCD.SDK.Database.Catalog.Properties.Security.IHasSecretProperties, IDisposable
{
    public SmbInternetSource(IPluginIconResolver iconResolver, ICatalogCollection? catalog = null, ITranslationService? translations = null)
    {
        translations?.RegisterCatalog(new EmbeddedTranslationCatalog(typeof(SmbInternetSource).Assembly, "SkyCD.Plugin.InternetSource.Smb.Translations."));
        ArgumentNullException.ThrowIfNull(iconResolver);
        this.catalog = catalog;
        Connectors =
        [
            new SmbCatalogConnector(iconResolver),
        ];
    }

    internal IReadOnlyList<SmbCatalogConnector> Connectors { get; }
}
