using SkyCD.SDK.Properties;
using SkyCD.SDK.Collections;
using SkyCD.SDK.Models;
using SkyCD.Plugin.InternetSource.Smb.Configuration;
using System;
using System.Collections.Generic;
using System.Collections.Concurrent;
using System.Globalization;
using System.Linq;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;
using SkyCD.Plugin.InternetSource.Smb.Sources;
using SkyCD.Plugin.InternetSource.Smb.Views;
using SkyCD.SDK.Capabilities.Catalog;
using SkyCD.SDK.Capabilities.Configuration;
using SkyCD.SDK.Capabilities.Sources;
using SkyCD.SDK.Capabilities.Sources.RemoteCatalog;
using SkyCD.SDK.Services;

namespace SkyCD.Plugin.InternetSource.Smb;

public sealed partial class SmbInternetSource
{
    private static readonly string InitialListingComplete = JsonNamingPolicy.CamelCase.ConvertName(nameof(SmbSourceConfiguration.InitialListingComplete));
    private const string RemoteRecordId = "skycd.remote_record_id";
    private const string SourceFolderId = "skycd.remote_source_folder_id";
    private readonly ICatalogCollection? catalog;
    private readonly ConcurrentDictionary<string, RegisteredConnection> registered = new(StringComparer.Ordinal);

    public LiveSourceType Type => LiveSourceType.InternetSource;
    public System.Type ConfigurationModelType => typeof(SmbSourceConfiguration);

    public IReadOnlyCollection<string> SupportedFolderTypes => Connectors.Select(connector => connector.Scheme).ToArray();
    public string[] SecretPropertiesNames =>
    [
        $"{KnownPropertyKeys.LiveSourceConfiguration}.username",
        $"{KnownPropertyKeys.LiveSourceConfiguration}.password",
        $"{KnownPropertyKeys.LiveSourceConfiguration}.domain",
    ];

    public Task<PluginConfigurationPage?> GetFormFieldsForCreateAsync(string folderType, string? catalogPath,
        string? catalogParentId, CancellationToken cancellationToken = default)
    {
        cancellationToken.ThrowIfCancellationRequested();
        if (Connectors.FirstOrDefault(connector => connector.Scheme == folderType) is not { } connector)
        {
            return Task.FromResult<PluginConfigurationPage?>(null);
        }

        var fields = new RemoteSourceSetupView();
        fields.Port.Value = connector.DefaultPort;
        return Task.FromResult<PluginConfigurationPage?>(new(() => fields, async token =>
        {
            var server = fields.Host.Text?.Trim() ?? string.Empty;
            if (Uri.CheckHostName(server) == UriHostNameType.Unknown ||
                fields.Port.Value is not (>= 1 and <= 65535))
            {
                return new PluginConfigurationResult { Success = false, Error = "Enter a valid server host and port." };
            }

            var portNumber = (int)fields.Port.Value.Value;
            var location = new RemoteLocation(connector.Scheme, server, portNumber, connector.NormalizePath(fields.Path.Text),
                new UriBuilder(connector.Scheme, server, portNumber).Uri.AbsoluteUri, connector.DefaultTlsMode);
            var useAnonymous = fields.Anonymous.IsChecked == true;
            var credentials = new RemoteCredentials(useAnonymous ? null : fields.Username.Text, useAnonymous ? null : fields.Password.Text,
                useAnonymous, domain: useAnonymous ? null : fields.Domain.Text);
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
                    Settings = CreateSettings(location, credentials, fields.Sync.IsChecked == true)
                };
            }
            catch (Exception exception) when (exception is not OperationCanceledException)
            {
                return new PluginConfigurationResult { Success = false, Error = SecretSanitizer.Sanitize(exception.Message) };
            }
        }));
    }

    internal static IReadOnlyDictionary<string, string?> CreateSettings(RemoteLocation location, RemoteCredentials credentials,
        bool syncEnabled) => new Dictionary<string, string?>
        {
            ["connectionType"] = location.Scheme,
            ["host"] = location.Host,
            ["port"] = location.Port.ToString(CultureInfo.InvariantCulture),
            ["path"] = location.Path,
            ["username"] = credentials.Anonymous ? null : credentials.Username,
            ["password"] = credentials.Anonymous ? null : credentials.Password,
            ["anonymous"] = credentials.Anonymous.ToString(),
            ["domain"] = credentials.Anonymous ? null : credentials.Domain,
            ["isEnabled"] = syncEnabled.ToString(),
        };

    public async Task RegisterAsync(CatalogItem folder, ICatalogMediaToken token, CancellationToken cancellationToken)
    {
        var configuration = folder.Properties.GetValue<SmbSourceConfiguration>(KnownPropertyKeys.LiveSourceConfiguration);
        if (catalog is null || configuration is null ||
            configuration.Host is not { } host || Uri.CheckHostName(host) == UriHostNameType.Unknown ||
            configuration.Port is < 1 or > 65535 || configuration.Path is not { } path ||
            Connectors.FirstOrDefault(connector => connector.Scheme == folder.SourceType &&
                connector.Scheme == configuration.ConnectionType) is not { } transport)
        {
            return;
        }

        var location = new RemoteLocation(transport.Scheme, host, configuration.Port, transport.NormalizePath(path),
            new UriBuilder(transport.Scheme, host, configuration.Port).Uri.AbsoluteUri, transport.DefaultTlsMode);
        var credentials = new RemoteCredentials(configuration.Username, configuration.Password, configuration.Anonymous, domain: configuration.Domain);
        var connection = new ConnectionSettings(location, credentials);

        var listed = configuration.InitialListingComplete;
        if (listed && !configuration.IsEnabled)
        {
            registered[folder.Id] = new(token, transport, connection);
            return;
        }

        var records = await Task.Run(() => ReadRecords(transport, connection, folder.Id, cancellationToken), cancellationToken)
            .ConfigureAwait(false);
        using var repository = catalog.Active;
        foreach (var record in records.Values)
        {
            await repository.Items.UpsertAsync(token, record, cancellationToken).ConfigureAwait(false);
        }

        await foreach (var record in repository.Items.GetAll(cancellationToken).ConfigureAwait(false))
        {
            if (Equals(record.Properties.GetValueOrDefault(SourceFolderId), folder.Id) &&
                record.Properties.GetValueOrDefault(RemoteRecordId) is string id && !records.ContainsKey(id))
            {
                await repository.Items.DeleteAsync(token, id, cancellationToken).ConfigureAwait(false);
            }
        }

        if (!listed)
        {
            await repository.Items.UpsertAsync(token, folder with
            {
                Properties = new SkyCD.SDK.Properties.PropertiesCollection
                {
                    [KnownPropertyKeys.LiveSourceConfiguration] = new Dictionary<string, object?> { [InitialListingComplete] = true }
                }
            }, cancellationToken).ConfigureAwait(false);
        }

        cancellationToken.ThrowIfCancellationRequested();
        registered[folder.Id] = new(token, transport, connection);
    }

    private sealed record ConnectionSettings(RemoteLocation Location, RemoteCredentials Credentials);

    private static Dictionary<string, CatalogItem> ReadRecords(SmbCatalogConnector transport,
        ConnectionSettings connection, string folderId, CancellationToken cancellationToken)
    {
        var records = new Dictionary<string, CatalogItem>(transport.PathComparer);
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

                records[transferPath] = new CatalogItem(transferPath, entry.Name, CatalogItemKind.File)
                {
                    Path = path,
                    Size = Math.Max(0, entry.Size),
                    Properties = new SkyCD.SDK.Properties.PropertiesCollection(properties)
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
