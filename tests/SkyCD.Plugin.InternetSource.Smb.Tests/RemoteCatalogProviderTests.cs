using System.Linq;
using Avalonia.Media;
using SkyCD.SDK.Services;
using SkyCD.Plugin.InternetSource.Smb.Sources;
using SkyCD.Presentation.Scanning;
using SkyCD.SDK.Capabilities.Sources.RemoteCatalog;
using Xunit;

namespace SkyCD.Plugin.InternetSource.Smb.Tests;

public sealed class RemoteCatalogProviderTests
{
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
    public void ProviderAdvertisesExpectedSchemesWithResolvedIcons()
    {
        var resolver = new RecordingIconResolver();
        var provider = new SmbInternetSource(resolver);
        var icons = provider.Connectors.Select(connector => connector.Icon).ToArray();
        Assert.All(icons, icon => Assert.Same(resolver.Image, icon));
        Assert.Equal(["🖥️"], resolver.Requests);
        Assert.Equal(["smb"], provider.Connectors.Select(connector => connector.Scheme));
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
