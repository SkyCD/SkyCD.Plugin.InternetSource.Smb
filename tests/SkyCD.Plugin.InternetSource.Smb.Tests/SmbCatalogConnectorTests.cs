using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading;
using SkyCD.Plugin.InternetSource.Smb.Sources;
using SkyCD.SDK.Capabilities.Sources.RemoteCatalog;
using SkyCD.SDK.Capabilities.Sources.RemoteCatalog.Exceptions;
using Xunit;

namespace SkyCD.Plugin.InternetSource.Smb.Tests;

public sealed class SmbCatalogConnectorTests
{
    private const string Host = "fileserver";
    private const string Username = "catalog-user";
    private const string Password = "s3cret-pass";

    private static RemoteLocation Location(string path = "/share/docs") =>
        new("smb", Host, 445, path, null, RemoteTlsMode.Off);

    private static RemoteCredentials Guest() => new(null, null, anonymous: true);

    private static string NameOf(string uncPath) => uncPath[(uncPath.LastIndexOf('\\') + 1)..];

    private static string ParentOf(string uncPath) => uncPath[..uncPath.LastIndexOf('\\')];

    private static ScanFileSystemEntry Entry(string uncPath, bool isDirectory, long length = 0) =>
        new(
            FullPath: uncPath,
            Name: NameOf(uncPath),
            IsDirectory: isDirectory,
            Length: length,
            Attributes: isDirectory ? FileAttributes.Directory : FileAttributes.Normal,
            CreationTime: DateTime.UtcNow,
            LastAccessTime: DateTime.UtcNow,
            LastWriteTime: DateTime.UtcNow,
            IsLinkOrReparsePoint: false,
            VisitedIdentity: uncPath);

    // ------------------------------------------------------------------ listings

    [Fact]
    public void Connect_GuestSession_ListsNestedEntries()
    {
        var fileSystem = new FakeScanFileSystem();
        fileSystem.AddDirectory($@"\\{Host}\share\docs");
        fileSystem.AddFile($@"\\{Host}\share\docs\file one.txt", length: 42);
        fileSystem.AddDirectory($@"\\{Host}\share\docs\sub");
        var connector = new SmbCatalogConnector(fileSystem, () => true, RemoteCatalogTestSetup.Icons);

        using var session = connector.Connect(Location(), Guest(), CancellationToken.None);
        var entries = session.ListDirectory("/share/docs");

        var file = Assert.Single(entries, entry => entry.Name == "file one.txt");
        Assert.False(file.IsDirectory);
        Assert.Equal(42, file.Size);
        Assert.Equal("/share/docs/file one.txt", file.FullName);

        var sub = Assert.Single(entries, entry => entry.Name == "sub");
        Assert.True(sub.IsDirectory);
    }

    [Fact]
    public void ListDirectory_MissingFolder_FailsWithTypedDirectoryError()
    {
        var fileSystem = new FakeScanFileSystem();
        fileSystem.AddDirectory($@"\\{Host}\share\docs");
        var connector = new SmbCatalogConnector(fileSystem, () => true, RemoteCatalogTestSetup.Icons);

        using var session = connector.Connect(Location(), Guest(), CancellationToken.None);
        var exception = Assert.Throws<RemoteDirectoryNotFoundException>(() =>
            session.ListDirectory("/share/docs/missing"));

        Assert.Contains("/share/docs/missing", exception.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void NormalizePath_FoldsBackslashesAndParentSegments()
    {
        var connector = new SmbCatalogConnector(new FakeScanFileSystem(), () => true, RemoteCatalogTestSetup.Icons);

        Assert.Equal("/share/docs", connector.NormalizePath(@"\share\docs\..\docs\"));
        Assert.Equal("/", connector.NormalizePath(null));
    }

    // ------------------------------------------------------------------ authentication and platform

    [Fact]
    public void ResolveCredentials_AnonymousUsesTheLogonSession()
    {
        var connector = new SmbCatalogConnector(new FakeScanFileSystem(), () => true, RemoteCatalogTestSetup.Icons);

        Assert.Equal((string.Empty, string.Empty), connector.ResolveCredentials(Guest()));
        Assert.Equal(
            ("alice", "secret"),
            connector.ResolveCredentials(new RemoteCredentials(" alice ", "secret", anonymous: false, domain: "CORP")));
    }

    [Fact]
    public void ResolveCredentials_IncompleteAccount_FailsWithTypedAuthenticationError()
    {
        var connector = new SmbCatalogConnector(new FakeScanFileSystem(), () => true, RemoteCatalogTestSetup.Icons);

        Assert.Throws<RemoteAuthenticationException>(() =>
            connector.ResolveCredentials(new RemoteCredentials("alice", "", anonymous: false)));
        Assert.Throws<RemoteAuthenticationException>(() =>
            connector.ResolveCredentials(new RemoteCredentials("", "secret", anonymous: false)));
    }

    [Fact]
    public void Connect_UnsupportedPlatform_FailsWithTypedPlatformError()
    {
        var connector = new SmbCatalogConnector(new FakeScanFileSystem(), () => false, RemoteCatalogTestSetup.Icons);

        Assert.Throws<RemotePlatformNotSupportedException>(() =>
            connector.Connect(Location(), Guest(), CancellationToken.None));
    }

    [Fact]
    public void Connect_CancelledToken_ThrowsOperationCanceled()
    {
        var connector = new SmbCatalogConnector(new FakeScanFileSystem(), () => true, RemoteCatalogTestSetup.Icons);
        using var cancelled = new CancellationTokenSource();
        cancelled.Cancel();

        Assert.ThrowsAny<OperationCanceledException>(() =>
            connector.Connect(Location(), Guest(), cancelled.Token));
    }

    // ------------------------------------------------------------------ translation matrix

    [Theory]
    [InlineData(unchecked((int)0x80070005), typeof(RemoteAuthenticationException))]
    [InlineData(unchecked((int)0x8007052E), typeof(RemoteAuthenticationException))]
    [InlineData(unchecked((int)0x80070035), typeof(RemoteConnectionException))]
    [InlineData(unchecked((int)0x80070043), typeof(RemoteConnectionException))]
    [InlineData(unchecked((int)0x8007274C), typeof(RemoteConnectionException))]
    public void TranslateException_MapsWin32Failures(int hresult, Type expected)
    {
        var translated = SmbCatalogConnector.TranslateException(
            new IOException("boom", hresult), $@"\\{Host}\share", Location(), isListing: false);

        Assert.IsType(expected, translated);
    }

    [Theory]
    [InlineData(null, "user", "user")]
    [InlineData("", "user", "user")]
    [InlineData("CORP", "user", @"CORP\user")]
    [InlineData("CORP", @"other\user", @"other\user")]
    public void FormatUser_BuildsTheWindowsAccountName(string? domain, string username, string expected)
    {
        Assert.Equal(expected, SmbNetworkConnection.FormatUser(domain, username));
    }

    private sealed class FakeScanFileSystem : IScanFileSystem
    {
        private readonly Dictionary<string, List<ScanFileSystemEntry>> directories = new(StringComparer.OrdinalIgnoreCase);

        public void AddDirectory(string uncPath)
        {
            Ensure(uncPath);
            var separator = uncPath.LastIndexOf('\\');
            if (separator <= 2)
            {
                return;
            }

            var parent = Ensure(uncPath[..separator]);
            if (!parent.Any(entry => string.Equals(entry.FullPath, uncPath, StringComparison.OrdinalIgnoreCase)))
            {
                parent.Add(Entry(uncPath, isDirectory: true));
            }
        }

        public void AddFile(string uncPath, long length) => Ensure(ParentOf(uncPath))
            .Add(Entry(uncPath, isDirectory: false, length: length));

        private List<ScanFileSystemEntry> Ensure(string uncPath)
        {
            if (!directories.TryGetValue(uncPath, out var entries))
            {
                entries = [];
                directories[uncPath] = entries;
            }

            return entries;
        }

        public bool DirectoryExists(string path) => directories.ContainsKey(path);

        public ScanFileSystemEntry GetDirectoryEntry(string path) => Entry(path, isDirectory: true);

        public IEnumerable<ScanFileSystemEntry> EnumerateFiles(string path) =>
            Children(path).Where(entry => !entry.IsDirectory);

        public IEnumerable<ScanFileSystemEntry> EnumerateDirectories(string path) =>
            Children(path).Where(entry => entry.IsDirectory);

        private IEnumerable<ScanFileSystemEntry> Children(string path) =>
            directories.TryGetValue(path, out var entries)
                ? entries
                : throw new DirectoryNotFoundException($"Could not find a part of the path '{path}'.");
    }
}
