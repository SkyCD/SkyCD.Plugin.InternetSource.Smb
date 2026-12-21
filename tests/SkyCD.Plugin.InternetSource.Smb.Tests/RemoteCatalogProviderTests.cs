using SkyCD.Plugin.InternetSource.Smb.Sources;
using System.Threading.Tasks;
using Avalonia.Controls;
using SkyCD.SDK.UI.Configuration;
using SkyCD.SDK.Sources.Live;
using SkyCD.SDK.Sources.Live.Configuration;
using System.Linq;
using Avalonia.Media;
using SkyCD.SDK.UI;
using Xunit;

namespace SkyCD.Plugin.InternetSource.Smb.Tests;

public sealed class RemoteCatalogProviderTests
{
    [Fact]
    public void SetupSavesConnectionFieldsAndDeclaresCredentialsSecret()
    {
        var source = new SmbInternetSource(new RecordingIconResolver());
        var location = new RemoteLocation("smb", "example.com", 445, "/share", "smb://example.com/share");
        var settings = SmbInternetSource.CreateSettings(location, new RemoteCredentials("alice", "secret", false, domain: "WORK"), syncEnabled: true);
        Assert.Equal("smb", settings["connectionType"]);
        Assert.Equal("example.com", settings["host"]);
        Assert.Equal("445", settings["port"]);
        Assert.Equal("/share", settings["path"]);
        Assert.Equal("alice", settings["username"]);
        Assert.Equal("secret", settings["password"]);
        Assert.Equal("WORK", settings["domain"]);
        Assert.Contains("skycd.live_source_configuration.username", source.SecretPropertiesNames);
        Assert.Contains("skycd.live_source_configuration.password", source.SecretPropertiesNames);
    }

    [Fact]
    public async Task LiveSourceCreatesSetupWithAutomaticSyncDisabled()
    {
        var source = new SmbInternetSource(new RecordingIconResolver());
        Assert.IsAssignableFrom<IInternetSourceCapability>(source);
        Assert.Contains("smb", source.SupportedFolderTypes);
        using var page = Assert.IsAssignableFrom<ILiveSourceConfigurationArea>(await source.CreateConfigurationAreaAsync(
            "smb", "/catalog.skycd", null, null));
        var setup = Assert.IsAssignableFrom<StackPanel>(page.Content);
        var sync = Assert.Single(setup.Children.OfType<CheckBox>(), option => Equals(option.Content, "Sync automatically"));
        Assert.False(sync.IsChecked);
    }

    [Fact]
    public async Task ExistenceCheckRejectsAnUnregisteredItemAndHonorsCancellation()
    {
        var source = new SmbInternetSource(new RecordingIconResolver());
        var file = new SkyCD.SDK.Database.Catalog.Items.CatalogItem("stale", "report.txt", SkyCD.SDK.Database.Catalog.Items.CatalogItemKind.File)
        {
            Properties = new() { [SkyCD.SDK.Database.Catalog.Properties.KnownPropertyKeys.LiveSourceRecordId] = "/missing/share/report.txt" }
        };
        Assert.False(await source.ExistsAsync(file));
        await Assert.ThrowsAnyAsync<System.OperationCanceledException>(() => source.ExistsAsync(file, new System.Threading.CancellationToken(true)));
    }

    [Fact]
    public void ProviderAdvertisesExpectedSchemesWithResolvedIcons()
    {
        var resolver = new RecordingIconResolver();
        var provider = new SmbInternetSource(resolver);
        var icons = provider.Connectors.Select(connector => connector.Icon).ToArray();
        Assert.All(icons, icon => Assert.Same(resolver.Image, icon));
        Assert.All(provider.Connectors, connector => Assert.IsType<SmbCatalogConnector>(connector));
        Assert.Equal(["🖥️"], resolver.Requests);
        Assert.Equal(["smb"], provider.Connectors.Select(connector => connector.Scheme));
        Assert.Equal(445, Assert.Single(provider.Connectors).DefaultPort);
    }

    [Fact]
    public void SourceRequiresAnIconResolver()
    {
        Assert.Single(typeof(SmbInternetSource).GetConstructors());
        Assert.Throws<System.ArgumentNullException>(() => new SmbInternetSource(null!));
    }

    private sealed class RecordingIconResolver : IPluginIconResolver
    {
        public DrawingImage Image { get; } = new();

        public System.Collections.Generic.List<string> Requests { get; } = [];

        public object ResolveEmoji(string emoji)
        {
            Requests.Add(emoji);
            return Image;
        }

        public object ResolveImage(byte[] encodedImage) => throw new System.NotSupportedException();
    }

}
