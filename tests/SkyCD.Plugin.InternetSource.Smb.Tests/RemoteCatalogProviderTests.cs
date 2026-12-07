using Avalonia.Media;
using System.Linq;
using SkyCD.Plugin.Runtime.Factories;
using SkyCD.Plugin.InternetSource.Smb.Sources;
using SkyCD.Presentation.Scanning;
using SkyCD.SDK.Capabilities.Sources;
using SkyCD.SDK.Capabilities.Sources.RemoteCatalog;
using Xunit;

namespace SkyCD.Plugin.InternetSource.Smb.Tests;

public sealed class RemoteCatalogProviderTests
{
    static RemoteCatalogProviderTests() =>
        RemoteCatalogProviderRegistry.SetEnabledProviders([new SmbInternetSource()]);

    [Theory]
    [InlineData(@"\\server\share\path", "/share/path")]
    [InlineData("smb://server/share/path", "/share/path")]
    [InlineData(@"\\server\share\report%20final", "/share/report%20final")]
    [InlineData("smb://server/share/report%2520final", "/share/report%20final")]
    [InlineData(@"\\server\share\a#b", "/share/a#b")]
    [InlineData("smb://server/share/a%23b", "/share/a#b")]
    public void Parse_UncAndSmbAddresses_ResolveToOneLocationModel(string address, string expectedPath)
    {
        var location = RemoteLocationParser.Parse(address);
        Assert.Equal("smb", location.Scheme);
        Assert.Equal("server", location.Host);
        Assert.Equal(445, location.Port);
        Assert.Equal(expectedPath, location.Path);
    }

    [Fact]
    public void Registry_SmbScheme_ResolvesToTheSmbConnector()
    {
        Assert.IsType<SmbCatalogConnector>(RemoteCatalogProviderRegistry.Default.Get("smb"));
        Assert.Equal(445, RemoteCatalogProviderRegistry.Default.Get("smb").DefaultPort);
    }

    [Fact]
    public void PluginDiscoveryAdvertisesExpectedSchemes()
    {
        var plugin = new DiscoveredPluginFactory().BuildFromAssembly(typeof(SmbInternetSource).Assembly);
        Assert.Equal("SkyCD.Plugin.InternetSource.Smb", plugin.Id);
        var provider = Assert.Single(plugin.Capabilities.OfType<IRemoteCatalogConnectorProvider>());
        var icons = provider.Connectors.Select(connector => Assert.IsAssignableFrom<IImage>(connector.Icon)).ToArray();
        Assert.All(icons, icon => Assert.True(icon.Size.Width > 0 && icon.Size.Height > 0));
        Assert.Equal(icons.Length, icons.Distinct().Count());
        Assert.Equal(["smb"], provider.Connectors.Select(connector => connector.Scheme));
    }
}
