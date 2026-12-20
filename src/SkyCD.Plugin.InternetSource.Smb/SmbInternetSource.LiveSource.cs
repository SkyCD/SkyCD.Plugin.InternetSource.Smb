using SkyCD.SDK.Properties;
using SkyCD.SDK.Collections;
using SkyCD.SDK.Models;
using SkyCD.Plugin.InternetSource.Smb.Configuration;
using System;
using System.Collections.Generic;
using System.Collections.Concurrent;
using System.Globalization;
using System.Linq;
using System.Security.Cryptography;
using System.Text;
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

    public Task<ILiveSourceConfigurationArea> CreateConfigurationAreaAsync(string folderType, string? catalogPath,
        string? catalogParentId, ILiveSourceConfigurationModel? initialConfiguration,
        CancellationToken cancellationToken = default)
    {
        cancellationToken.ThrowIfCancellationRequested();
        var connector = Connectors.FirstOrDefault(connector => connector.Scheme == folderType)
            ?? throw new ArgumentOutOfRangeException(nameof(folderType), folderType, "Unsupported source type.");
        return Task.FromResult<ILiveSourceConfigurationArea>(new ConfigurationArea(connector, initialConfiguration as SmbSourceConfiguration));
    }

    private sealed class ConfigurationArea : ILiveSourceConfigurationArea
    {
        private readonly SmbCatalogConnector connector;
        private readonly RemoteSourceSetupView fields = new();
        private readonly bool initialListingComplete;
        private readonly SmbSourceConfiguration original;
        private SmbSourceConfiguration validated;

        internal ConfigurationArea(SmbCatalogConnector connector, SmbSourceConfiguration? initial)
        {
            this.connector = connector;
            fields.Host.Text = initial?.Host;
            fields.Port.Value = initial?.Port is > 0 ? initial.Port : connector.DefaultPort;
            fields.Path.Text = initial?.Path ?? "/";
            fields.Username.Text = initial?.Username;
            fields.Password.Text = initial?.Password;
            fields.Domain.Text = initial?.Domain;
            fields.Anonymous.IsChecked = initial?.Anonymous ?? false;
            fields.Sync.IsChecked = initial?.IsEnabled ?? false;
            initialListingComplete = initial?.InitialListingComplete ?? false;
            original = Snapshot();
            validated = original;
        }

        public object Content => fields;
        public bool IsChanged => original != Snapshot();
        public ILiveSourceConfigurationModel Configuration => validated;
        public void Dispose() { }

        private SmbSourceConfiguration Snapshot() => new()
        {
            ConnectionType = connector.Scheme,
            Host = fields.Host.Text?.Trim() ?? string.Empty,
            Port = (int)(fields.Port.Value ?? 0),
            Path = fields.Path.Text,
            Username = fields.Anonymous.IsChecked == true ? null : fields.Username.Text,
            Password = fields.Anonymous.IsChecked == true ? null : fields.Password.Text,
            Domain = fields.Anonymous.IsChecked == true ? null : fields.Domain.Text,
            Anonymous = fields.Anonymous.IsChecked == true,
            IsEnabled = fields.Sync.IsChecked == true,
            InitialListingComplete = initialListingComplete
        };

        public async Task<bool> ValidateAsync(CancellationToken cancellationToken = default)
        {
            cancellationToken.ThrowIfCancellationRequested();
            Avalonia.Controls.DataValidationErrors.SetErrors(fields.Host, null);
            Avalonia.Controls.DataValidationErrors.SetErrors(fields.Username, null);
            var server = fields.Host.Text?.Trim() ?? string.Empty;
            if (Uri.CheckHostName(server) == UriHostNameType.Unknown || fields.Port.Value is not (>= 1 and <= 65535))
                return Error(fields.Host, "Enter a valid server host and port.");

            var portNumber = (int)fields.Port.Value.Value;
            var location = new RemoteLocation(connector.Scheme, server, portNumber, connector.NormalizePath(fields.Path.Text),
                new UriBuilder(connector.Scheme, server, portNumber).Uri.AbsoluteUri, connector.DefaultTlsMode);
            var useAnonymous = fields.Anonymous.IsChecked == true;
            var credentials = new RemoteCredentials(useAnonymous ? null : fields.Username.Text, useAnonymous ? null : fields.Password.Text,
                useAnonymous, domain: useAnonymous ? null : fields.Domain.Text);
            if (!connector.CanConfirmCredentials(credentials)) return Error(fields.Username, "Enter the credentials required by the server.");

            try
            {
                await Task.Run(() =>
                {
                    using var session = connector.Connect(location, credentials, cancellationToken);
                    session.ListDirectory(location.Path);
                }, cancellationToken);
                validated = Snapshot() with { Path = location.Path };
                return true;
            }
            catch (Exception exception) when (exception is not OperationCanceledException)
            {
                return Error(fields.Host, SecretSanitizer.Sanitize(exception.Message));
            }
        }

        private static bool Error(Avalonia.Controls.Control field, string message)
        {
            Avalonia.Controls.DataValidationErrors.SetErrors(field, new[] { message });
            return false;
        }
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

    public async Task RegisterAsync(CatalogItem folder, CancellationToken cancellationToken)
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
            registered[folder.Id] = new( transport, connection);
            return;
        }

        var records = await Task.Run(() => ReadRecords(transport, connection, folder.Id, cancellationToken), cancellationToken)
            .ConfigureAwait(false);
        using var repository = catalog.Active;
        foreach (var record in records.Values)
        {
            await repository.Items.UpsertAsync(record, cancellationToken).ConfigureAwait(false);
        }

        await foreach (var record in repository.Items.GetAll(cancellationToken).ConfigureAwait(false))
        {
            if (Equals(record.Properties.GetValueOrDefault(SourceFolderId), folder.Id) &&
                record.Properties.GetValueOrDefault(RemoteRecordId) is string id && !records.ContainsKey(id))
            {
                await repository.Items.DeleteAsync(record.Id, cancellationToken).ConfigureAwait(false);
            }
        }

        if (!listed)
        {
            await repository.Items.UpsertAsync(folder with
            {
                Properties = new SkyCD.SDK.Properties.PropertiesCollection
                {
                    [KnownPropertyKeys.LiveSourceConfiguration] = new Dictionary<string, object?> { [InitialListingComplete] = true }
                }
            }, cancellationToken).ConfigureAwait(false);
        }

        cancellationToken.ThrowIfCancellationRequested();
        registered[folder.Id] = new( transport, connection);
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
                properties[KnownPropertyKeys.LiveSourceRecordId] = transferPath;
                properties[SourceFolderId] = folderId;
                properties["RealPath"] = entry.DirectoryPath;
                if (entry.ModifiedUtc is { } modified)
                {
                    properties["FileDateTime"] = modified.ToString("O", CultureInfo.InvariantCulture);
                }

                const string pluginId = "SkyCD.Plugin.InternetSource.Smb";
                var identity = $"4:live{pluginId.Length}:{pluginId}{folderId.Length}:{folderId}{transferPath.Length}:{transferPath}";
                var itemId = "source-" + Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes(identity)));
                records[transferPath] = new CatalogItem(itemId, entry.Name, CatalogItemKind.File)
                {
                    ParentId = folderId,
                    Path = path,
                    Size = Math.Max(0, entry.Size),
                    Properties = new SkyCD.SDK.Properties.PropertiesCollection(properties)
                };
            }
        }

        return records;
    }

    public Task UnregisterAsync(string folderId, CancellationToken cancellationToken)
    {
        registered.TryRemove(folderId, out _);
        return Task.CompletedTask;
    }

    private sealed record RegisteredConnection( SmbCatalogConnector Transport, ConnectionSettings Settings);

}
