using SkyCD.Plugin.InternetSource.Smb.Sources;
using SkyCD.SDK.Capabilities.Sources.RemoteCatalog;
using Xunit;

namespace SkyCD.Plugin.InternetSource.Smb.Tests;

public sealed class SmbPathTests
{
    private static RemoteLocation Location() =>
        new("smb", "fileserver", 445, "/share/docs", null, RemoteTlsMode.Off);

    [Theory]
    [InlineData("/", @"\\fileserver")]
    [InlineData("/share", @"\\fileserver\share")]
    [InlineData("/share/docs", @"\\fileserver\share\docs")]
    [InlineData("share//docs/../other", @"\\fileserver\share\other")]
    public void ToUnc_BuildsTheWindowsPath(string path, string expected)
    {
        Assert.Equal(expected, SmbPath.ToUnc(Location(), path));
    }

    [Theory]
    [InlineData(@"\\fileserver\share\docs", "/share/docs")]
    [InlineData(@"\\FILESERVER\share", "/share")]
    [InlineData(@"\\other\share\target", "//other/share/target")]
    [InlineData(@"C:\local\path", "/C:/local/path")]
    public void ToRemotePath_FollowsTheSharedIdentityModel(string uncPath, string expected)
    {
        Assert.Equal(expected, SmbPath.ToRemotePath(uncPath, "fileserver"));
    }
}
