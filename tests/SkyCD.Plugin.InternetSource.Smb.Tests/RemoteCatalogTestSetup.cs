using SkyCD.SDK.Services;
using SkyCD.SDK.Services.Exceptions;

namespace SkyCD.Plugin.InternetSource.Smb.Tests;

internal static class RemoteCatalogTestSetup
{
    internal static IPluginIconResolver Icons { get; } = new HeadlessIconResolver();

    private sealed class HeadlessIconResolver : IPluginIconResolver
    {
        public object ResolveEmoji(string emoji) => throw new PluginIconResolutionException(emoji);

        public object ResolveImage(byte[] encodedImage) => throw new PluginIconResolutionException("encoded artwork");
    }
}
