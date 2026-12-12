using System;
using System.Collections.Generic;
using System.Collections.Concurrent;
using System.Globalization;
using System.Linq;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;
using Avalonia;
using Avalonia.Automation;
using Avalonia.Controls;
using SkyCD.Plugin.InternetSource.Smb.Sources;
using SkyCD.SDK.Capabilities.Catalog;
using SkyCD.SDK.Capabilities.Configuration;
using SkyCD.SDK.Capabilities.Sources;
using SkyCD.SDK.Capabilities.Sources.RemoteCatalog;
using SkyCD.SDK.Services;
using SkyCD.UI.Controls.Inputs;

namespace SkyCD.Plugin.InternetSource.Smb;

public sealed partial class SmbInternetSource
{
    private const string ConnectionProperty = "skycd.remote_connection";
    private const string InitialListingComplete = "skycd.remote_initial_listing_complete";
    private const string SyncEnabled = "skycd.remote_sync_enabled";
    private const string RemoteRecordId = "skycd.remote_record_id";
    private const string SourceFolderId = "skycd.remote_source_folder_id";
    private readonly ICatalogService? catalog;
    private readonly ConcurrentDictionary<string, RegisteredConnection> registered = new(StringComparer.Ordinal);

    public LiveSourceType Type => LiveSourceType.InternetSource;
    public IReadOnlyCollection<string> SupportedFolderTypes => Connectors.Select(connector => connector.Scheme).ToArray();
    public string[] SecretPropertiesNames => [ConnectionProperty];

    public Task<PluginConfigurationPage?> GetFormFieldsForCreateAsync(string folderType, string? catalogPath,
        string? catalogParentId, CancellationToken cancellationToken = default)
    {
        cancellationToken.ThrowIfCancellationRequested();
        if (Connectors.FirstOrDefault(connector => connector.Scheme == folderType) is not { } connector)
        {
            return Task.FromResult<PluginConfigurationPage?>(null);
        }

        var fields = new StackPanel();
        fields.Bind(StackPanel.SpacingProperty, fields.GetResourceObservable("SkySpaceSm"));
        var host = AddField(fields, "Host");
        var port = new SkyNumericUpDown { Minimum = 1, Maximum = 65535, Value = connector.DefaultPort, Watermark = "Port" };
        AutomationProperties.SetName(port, "Port");
        fields.Children.Add(port);
        var path = AddField(fields, "Share and folder", "/");
        var domain = AddField(fields, "Domain");
        var username = AddField(fields, "Username");
        var password = AddField(fields, "Password", secret: true);
        var anonymous = new CheckBox { Content = "Anonymous" };
        var sync = new CheckBox { Content = "Sync automatically", IsChecked = false };
        fields.Children.Add(anonymous);
        fields.Children.Add(sync);

        return Task.FromResult<PluginConfigurationPage?>(new(() => fields, async token =>
        {
            var server = host.Text?.Trim() ?? string.Empty;
            if (Uri.CheckHostName(server) == UriHostNameType.Unknown ||
                port.Value is not (>= 1 and <= 65535))
            {
                return new PluginConfigurationResult { Success = false, Error = "Enter a valid server host and port." };
            }

            var portNumber = (int)port.Value.Value;
            var location = new RemoteLocation(connector.Scheme, server, portNumber, connector.NormalizePath(path.Text),
                new UriBuilder(connector.Scheme, server, portNumber).Uri.AbsoluteUri, connector.DefaultTlsMode);
            var useAnonymous = anonymous.IsChecked == true;
            var credentials = new RemoteCredentials(useAnonymous ? null : username.Text, useAnonymous ? null : password.Text,
                useAnonymous, domain: useAnonymous ? null : domain.Text);
            if (!connector.CanConfirmCredentials(credentials))
            {
                return new PluginConfigurationResult { Success = false, Error = "Enter the credentials required by the server." };
            }

            try
            {
                await Task.Run(() =>
                {
                    using var session = connector.Connect(location, credentials, token);
                    session.ListDirectory(location.Path);
                }, token);
                return new PluginConfigurationResult
                {
                    Success = true,
                    Settings = new Dictionary<string, string?>
                    {
                        [ConnectionProperty] = JsonSerializer.Serialize(new ConnectionSettings(location, credentials)),
                        [SyncEnabled] = (sync.IsChecked == true).ToString()
                    }
                };
            }
            catch (Exception exception) when (exception is not OperationCanceledException)
            {
                return new PluginConfigurationResult { Success = false, Error = SecretSanitizer.Sanitize(exception.Message) };
            }
        }));
    }

    private static TextBox AddField(Panel fields, string label, string? value = null, bool secret = false)
    {
        var input = new TextBox
        {
            Text = value,
            PlaceholderText = label,
            Classes = { "source-field" },
            PasswordChar = secret ? '●' : '\0'
        };
        AutomationProperties.SetName(input, label);
        fields.Children.Add(input);
        return input;
    }

    public async Task RegisterAsync(CatalogRecord folder, ICatalogMediaToken token, CancellationToken cancellationToken)
    {
        if (catalog is null || folder.Properties.GetValueOrDefault(ConnectionProperty) is not string saved ||
            JsonSerializer.Deserialize<ConnectionSettings>(saved) is not { Location: { } location, Credentials: not null } connection ||
            Connectors.FirstOrDefault(connector => connector.Scheme == folder.SourceType &&
                connector.Scheme == location.Scheme) is not { } transport)
        {
            return;
        }

        var listed = Equals(folder.Properties.GetValueOrDefault(InitialListingComplete), true);
        if (listed && !string.Equals(folder.Properties.GetValueOrDefault(SyncEnabled) as string,
                bool.TrueString, StringComparison.OrdinalIgnoreCase))
        {
            registered[folder.Id] = new(token, transport, connection);
            return;
        }

        var records = await Task.Run(() => ReadRecords(transport, connection, folder.Id, cancellationToken), cancellationToken)
            .ConfigureAwait(false);
        foreach (var record in records.Values)
        {
            await catalog.UpsertAsync(token, record, cancellationToken).ConfigureAwait(false);
        }

        await foreach (var record in catalog.ReadDocumentsAsync(cancellationToken).ConfigureAwait(false))
        {
            if (Equals(record.Properties.GetValueOrDefault(SourceFolderId), folder.Id) &&
                record.Properties.GetValueOrDefault(RemoteRecordId) is string id && !records.ContainsKey(id))
            {
                await catalog.DeleteAsync(token, id, cancellationToken).ConfigureAwait(false);
            }
        }

        if (!listed)
        {
            await catalog.UpsertAsync(token, folder with
            {
                Properties = new Dictionary<string, object?> { [InitialListingComplete] = true }
            }, cancellationToken).ConfigureAwait(false);
        }

        cancellationToken.ThrowIfCancellationRequested();
        registered[folder.Id] = new(token, transport, connection);
    }

    private sealed record ConnectionSettings(RemoteLocation Location, RemoteCredentials Credentials);

    private static Dictionary<string, CatalogRecord> ReadRecords(SmbCatalogConnector transport,
        ConnectionSettings connection, string folderId, CancellationToken cancellationToken)
    {
        var records = new Dictionary<string, CatalogRecord>(transport.PathComparer);
        var pending = new Stack<(string Directory, string Prefix)>();
        var visited = new HashSet<string>(transport.PathComparer) { connection.Location.Path };
        pending.Push((connection.Location.Path, string.Empty));
        using var session = transport.Connect(connection.Location, connection.Credentials, cancellationToken);
        while (pending.TryPop(out var folder))
        {
            cancellationToken.ThrowIfCancellationRequested();
            foreach (var entry in session.ListDirectory(folder.Directory))
            {
                cancellationToken.ThrowIfCancellationRequested();
                if (string.IsNullOrEmpty(entry.Name) || entry.Name is "." or ".." || entry.Name.Contains('/') ||
                    entry.Name.Any(char.IsControl))
                {
                    continue;
                }

                var path = folder.Prefix + entry.Name;
                if (entry.IsDirectory)
                {
                    if (visited.Add(entry.VisitedIdentity ?? entry.FullName))
                    {
                        pending.Push((entry.FullName, path + "/"));
                    }
                    continue;
                }

                var properties = entry.Properties is { } sourceProperties
                    ? new Dictionary<string, object?>(sourceProperties) : new Dictionary<string, object?>();
                var transferPath = "/" + folderId + connection.Location.Path.TrimEnd('/') + "/" + path;
                properties[RemoteRecordId] = transferPath;
                properties[SourceFolderId] = folderId;
                properties["RealPath"] = entry.DirectoryPath;
                if (entry.ModifiedUtc is { } modified)
                {
                    properties["FileDateTime"] = modified.ToString("O", CultureInfo.InvariantCulture);
                }

                records[transferPath] = new CatalogRecord(transferPath, entry.Name, CatalogRecordKind.File)
                {
                    Path = path,
                    Size = Math.Max(0, entry.Size),
                    Properties = properties
                };
            }
        }

        return records;
    }

    public Task UnregisterAsync(ICatalogMediaToken token, CancellationToken cancellationToken)
    {
        foreach (var registration in registered)
        {
            if (ReferenceEquals(registration.Value.Token, token))
            {
                registered.TryRemove(registration);
            }
        }

        return Task.CompletedTask;
    }

    private sealed record RegisteredConnection(ICatalogMediaToken Token, SmbCatalogConnector Transport, ConnectionSettings Settings);

}
