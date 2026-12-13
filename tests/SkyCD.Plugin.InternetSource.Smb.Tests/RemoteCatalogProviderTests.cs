using System.Threading.Tasks;
using Avalonia.Controls;
using SkyCD.SDK.Capabilities.Configuration;
using SkyCD.SDK.Capabilities.Sources;
using System.Linq;
using Avalonia.Media;
using SkyCD.Plugin.InternetSource.Smb.Sources;
using SkyCD.SDK.Services;
using Xunit;

namespace SkyCD.Plugin.InternetSource.Smb.Tests;

public sealed class RemoteCatalogProviderTests
{
    [Fact]
    public async Task LiveSourceCreatesSetupWithAutomaticSyncDisabled()
    {
        var source = new SmbInternetSource(new RecordingIconResolver());
        Assert.Equal(LiveSourceType.InternetSource, Assert.IsAssignableFrom<ILiveSource>(source).Type);
        Assert.Contains("smb", source.SupportedFolderTypes);
        using var page = Assert.IsType<PluginConfigurationPage>(await source.GetFormFieldsForCreateAsync(
            "smb", "/catalog.skycd", null));
        var setup = Assert.IsAssignableFrom<StackPanel>(page.Content);
        var sync = Assert.Single(setup.Children.OfType<CheckBox>(), option => Equals(option.Content, "Sync automatically"));
        Assert.False(sync.IsChecked);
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
