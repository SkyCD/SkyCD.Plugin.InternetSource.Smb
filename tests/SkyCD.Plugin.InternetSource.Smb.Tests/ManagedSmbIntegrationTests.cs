using System;
using System.IO;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using SkyCD.Plugin.InternetSource.Smb.Sources;
using SkyCD.SDK.Capabilities.Sources.RemoteCatalog;
using SkyCD.SDK.Capabilities.Sources.RemoteCatalog.Exceptions;
using Xunit;

namespace SkyCD.Plugin.InternetSource.Smb.Tests;

public sealed class ManagedSmbIntegrationTests
{
    private const string HostVariable = "SKYCD_TEST_SMB_HOST";

    [LiveSmbFact]
    public async Task ManagedSession_AuthenticatesListsNestedFolderAndReadsFile()
    {
        var location = new RemoteLocation("smb", Environment.GetEnvironmentVariable(HostVariable)!, 445,
            "/fixture", string.Empty, RemoteTlsMode.Off);

        var connector = new SmbCatalogConnector(RemoteCatalogTestSetup.Icons);

        Assert.Throws<RemoteAuthenticationException>(() =>
            connector.Connect(location, new RemoteCredentials("catalog-test", "wrong-password", anonymous: false),
                CancellationToken.None));

        using var session = Assert.IsAssignableFrom<IRemoteCatalogFileSession>(
            connector.Connect(location, new RemoteCredentials("catalog-test", "fixture-password", anonymous: false),
                CancellationToken.None));
        Assert.Contains(session.ListDirectory("/fixture"), entry => entry.Name == "nested" && entry.IsDirectory);

        Assert.Throws<RemoteDirectoryNotFoundException>(() => session.ListDirectory("/fixture/missing"));

        var file = Assert.Single(session.ListDirectory("/fixture/nested"));
        Assert.Equal("example.txt", file.Name);
        Assert.False(file.IsDirectory);
        Assert.Equal(5, file.Size);

        using var destination = new MemoryStream();
        await session.CopyFileToAsync("/fixture/nested/example.txt", destination, CancellationToken.None);
        Assert.Equal("skycd", Encoding.UTF8.GetString(destination.ToArray()));
    }

    private sealed class LiveSmbFactAttribute : FactAttribute
    {
        public LiveSmbFactAttribute()
        {
            if (!OperatingSystem.IsLinux() && !OperatingSystem.IsMacOS())
            {
                Skip = "The managed transport is exercised on Linux and macOS.";
            }
            else if (string.IsNullOrWhiteSpace(Environment.GetEnvironmentVariable(HostVariable)))
            {
                Skip = $"Set {HostVariable} to run against an SMB fixture.";
            }
        }
    }
}
