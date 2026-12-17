using System;
using System.Collections.Generic;
using System.IO;
using System.Threading;
using System.Threading.Tasks;
using SkyCD.SDK.Capabilities.Sources.RemoteCatalog;
using SkyCD.SDK.Capabilities.Sources.RemoteCatalog.Exceptions;
using SMBLibrary;
using SMBLibrary.Client;
using SmbAttributes = SMBLibrary.FileAttributes;

namespace SkyCD.Plugin.InternetSource.Smb.Sources;

internal sealed class ManagedSmbSession(
    SMB2Client client,
    ISMBFileStore store,
    RemoteLocation location,
    string sharePath,
    CancellationToken scanCancellation) : IRemoteCatalogFileSession
{
    internal static ManagedSmbSession Connect(RemoteLocation location, string? domain, string username,
        string password, CancellationToken cancellationToken)
    {
        var path = FtpPath.Normalize(location.Path);
        var endOfShare = path.IndexOf('/', 1);
        var sharePath = endOfShare < 0 ? path : path[..endOfShare];
        if (sharePath.Length <= 1)
        {
            throw new RemoteDirectoryNotFoundException(path);
        }

        var client = new SMB2Client(enableSMB311Support: true);
        ISMBFileStore? store = null;
        try
        {
            if (!client.Connect(location.Host, SMBTransportType.DirectTCPTransport))
            {
                throw new RemoteConnectionException(location.Scheme, SmbPath.ToUnc(location, path));
            }

            cancellationToken.ThrowIfCancellationRequested();
            var login = client.Login(domain ?? string.Empty, username, password);
            cancellationToken.ThrowIfCancellationRequested();
            if (login == NTStatus.STATUS_IO_TIMEOUT)
            {
                throw ConnectionFailed(location, sharePath, login);
            }

            if (login != NTStatus.STATUS_SUCCESS)
            {
                throw new RemoteAuthenticationException(location.Scheme);
            }

            store = client.TreeConnect(sharePath[1..], out var status);
            cancellationToken.ThrowIfCancellationRequested();
            if (status == NTStatus.STATUS_ACCESS_DENIED)
            {
                throw new RemoteAuthenticationException(location.Scheme);
            }

            if (status != NTStatus.STATUS_SUCCESS)
            {
                throw ConnectionFailed(location, sharePath, status);
            }

            return new ManagedSmbSession(client, store!, location, sharePath, cancellationToken);
        }
        catch (Exception exception)
        {
            CloseSession(client, store);
            throw SmbCatalogConnector.TranslateException(exception, SmbPath.ToUnc(location, path), location, isListing: false);
        }
    }

    public IReadOnlyList<RemoteEntry> ListDirectory(string path)
    {
        scanCancellation.ThrowIfCancellationRequested();
        var normalized = FtpPath.Normalize(path);
        var handle = Open(normalized, isDirectory: true);
        try
        {
            var status = store.QueryDirectory(out var entries, handle, "*", FileInformationClass.FileDirectoryInformation);
            scanCancellation.ThrowIfCancellationRequested();
            if (status is not (NTStatus.STATUS_SUCCESS or NTStatus.STATUS_NO_MORE_FILES or NTStatus.STATUS_NO_SUCH_FILE))
            {
                throw OperationFailed(normalized, status, isListing: true);
            }

            var mapped = new List<RemoteEntry>();
            foreach (var entry in entries)
            {
                scanCancellation.ThrowIfCancellationRequested();
                if (entry is not FileDirectoryInformation file)
                {
                    continue;
                }

                var attributes = file.FileAttributes;
                var directory = attributes.HasFlag(SmbAttributes.Directory);
                // The listing supplies no resolved target identity. Following directory reparse
                // points here could send the recursive scanner back into an ancestor.
                if (directory && attributes.HasFlag(SmbAttributes.ReparsePoint))
                {
                    continue;
                }

                var item = SmbRemoteListingMapper.MapItem(
                    new ScanFileSystemEntry(string.Empty, file.FileName, directory, file.EndOfFile,
                        (System.IO.FileAttributes)attributes, file.CreationTime, file.LastAccessTime,
                        file.LastWriteTime, attributes.HasFlag(SmbAttributes.ReparsePoint), string.Empty),
                    normalized, location.Host);
                if (item is not null)
                {
                    mapped.Add(item);
                }
            }

            return mapped;
        }
        finally
        {
            store.CloseFile(handle);
        }
    }

    public async Task CopyFileToAsync(string path, Stream destination, CancellationToken cancellationToken)
    {
        scanCancellation.ThrowIfCancellationRequested();
        cancellationToken.ThrowIfCancellationRequested();
        var normalized = FtpPath.Normalize(path);
        var handle = Open(normalized, isDirectory: false);
        try
        {
            long offset = 0;
            while (true)
            {
                scanCancellation.ThrowIfCancellationRequested();
                cancellationToken.ThrowIfCancellationRequested();
                var status = store.ReadFile(out var data, handle, offset, (int)Math.Min(client.MaxReadSize, 64 * 1024));
                if (status == NTStatus.STATUS_END_OF_FILE)
                {
                    return;
                }

                if (status != NTStatus.STATUS_SUCCESS)
                {
                    throw OperationFailed(normalized, status, isListing: false);
                }

                if (data.Length == 0)
                {
                    return;
                }

                await destination.WriteAsync(data.AsMemory(), cancellationToken).ConfigureAwait(false);
                offset += data.Length;
            }
        }
        finally
        {
            store.CloseFile(handle);
        }
    }

    public void Dispose() => CloseSession(client, store);

    private object Open(string path, bool isDirectory)
    {
        string relativePath;
        if (path.Equals(sharePath, StringComparison.OrdinalIgnoreCase))
        {
            relativePath = string.Empty;
        }
        else if (path.StartsWith(sharePath + "/", StringComparison.OrdinalIgnoreCase))
        {
            relativePath = path[(sharePath.Length + 1)..].Replace('/', '\\');
        }
        else
        {
            throw new RemoteDirectoryNotFoundException(path);
        }

        var status = store.CreateFile(out var handle, out _, relativePath, AccessMask.GENERIC_READ,
            isDirectory ? SmbAttributes.Directory : SmbAttributes.Normal,
            ShareAccess.Read | ShareAccess.Write | ShareAccess.Delete, CreateDisposition.FILE_OPEN,
            isDirectory ? CreateOptions.FILE_DIRECTORY_FILE : CreateOptions.FILE_NON_DIRECTORY_FILE, null);
        return status == NTStatus.STATUS_SUCCESS ? handle : throw OperationFailed(path, status, isDirectory);
    }

    private Exception OperationFailed(string path, NTStatus status, bool isListing) => status switch
    {
        NTStatus.STATUS_ACCESS_DENIED when isListing =>
            new RemoteListingNotSupportedException(path, "list-directory", location.Scheme),
        NTStatus.STATUS_NO_SUCH_FILE or NTStatus.STATUS_OBJECT_NAME_NOT_FOUND or
            NTStatus.STATUS_OBJECT_PATH_NOT_FOUND or NTStatus.STATUS_NOT_A_DIRECTORY when isListing =>
            new RemoteDirectoryNotFoundException(path),
        _ => ConnectionFailed(location, path, status),
    };

    private static RemoteConnectionException ConnectionFailed(RemoteLocation location, string path, NTStatus status) =>
        new(location.Scheme, SmbPath.ToUnc(location, path), null, $" ({status})");

    private static void CloseSession(SMB2Client client, ISMBFileStore? store)
    {
        try
        {
            store?.Disconnect();
        }
        finally
        {
            client.Disconnect();
        }
    }
}
