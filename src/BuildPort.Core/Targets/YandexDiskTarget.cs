using System.Net;
using System.Text.Json;
using BuildPort.Core.Artifacts;
using BuildPort.Core.Diagnostics;
using BuildPort.Core.Manifest;
using BuildPort.Core.Secrets;
using Stopwatch = System.Diagnostics.Stopwatch;

namespace BuildPort.Core.Targets;

/// <summary>
/// Publishes a single artifact file to Yandex.Disk over its REST API
/// (https://cloud-api.yandex.net/v1/disk) and, when <c>publish</c> is enabled, returns a direct
/// download link instead of the public web-page link the API hands out by default.
/// </summary>
public sealed class YandexDiskTarget : ITarget
{
    public const string TargetType = "yandex-disk";

    private const string ApiBase = "https://cloud-api.yandex.net/v1/disk";

    // Every scalar Yandex sends back is snake_case; mapping it onto PascalCase record properties
    // here means the wire format never has to leak into the rest of this file as attributes.
    private static readonly JsonSerializerOptions JsonOptions = new(JsonSerializerDefaults.Web)
    {
        PropertyNamingPolicy = JsonNamingPolicy.SnakeCaseLower,
    };

    private readonly HttpClient _httpClient;

    public YandexDiskTarget(HttpClient httpClient)
    {
        _httpClient = httpClient;
    }

    public string Type => TargetType;

    public async Task<PreflightResult> PreflightAsync(TargetContext context, CancellationToken cancellationToken)
    {
        var targetName = context.Definition.Name;
        var errors = new List<string>();
        var details = new List<string>();

        YandexDiskSettings settings;
        try
        {
            settings = ReadSettings(context.Definition);
        }
        catch (InvalidOperationException ex)
        {
            return PreflightResult.Failed(targetName, ex.Message);
        }

        if (context.Artifact is null)
        {
            return PreflightResult.Failed(
                targetName,
                $"Target '{targetName}' has no artifact configured. Add 'artifact: <name>' to this target.");
        }

        CheckArtifactIsSingleFile(context.Artifact, targetName, errors);

        var token = await context.Secrets.ResolveAsync(settings.Token, cancellationToken).ConfigureAwait(false);
        if (string.IsNullOrWhiteSpace(token))
        {
            errors.Add(
                $"Target '{targetName}': secret '{settings.Token}' for setting 'token' is not set. " +
                "Configure it with the secrets editor, or set the matching environment variable.");
        }

        // Config problems are cheap to find; stop here instead of spending a round trip on a
        // token we already know we can't use, or a file that doesn't exist.
        if (errors.Count > 0)
        {
            return new PreflightResult { TargetName = targetName, Errors = errors, Details = details };
        }

        try
        {
            var (totalSpace, usedSpace) = await GetDiskInfoAsync(token!, cancellationToken).ConfigureAwait(false);
            var freeSpace = totalSpace - usedSpace;

            details.Add($"Yandex.Disk free space: {FormatBytes(freeSpace)} of {FormatBytes(totalSpace)} total.");
            details.Add($"Artifact to upload: {FormatBytes(context.Artifact.SizeBytes)}.");

            if (context.Artifact.SizeBytes > freeSpace)
            {
                errors.Add(
                    $"Target '{targetName}': not enough free space on Yandex.Disk. Need " +
                    $"{FormatBytes(context.Artifact.SizeBytes)}, only {FormatBytes(freeSpace)} free.");
            }
        }
        catch (YandexApiException ex)
        {
            errors.Add($"Target '{targetName}': could not verify the Yandex.Disk token ({ex.Message}).");
        }

        return errors.Count == 0
            ? new PreflightResult { TargetName = targetName, Details = details }
            : new PreflightResult { TargetName = targetName, Errors = errors, Details = details };
    }

    public async Task<TargetResult> PublishAsync(TargetContext context, CancellationToken cancellationToken)
    {
        var targetName = context.Definition.Name;
        var stopwatch = Stopwatch.StartNew();

        YandexDiskSettings settings;
        try
        {
            settings = ReadSettings(context.Definition);
        }
        catch (InvalidOperationException ex)
        {
            return TargetResult.Failure(targetName, ex.Message);
        }

        if (context.Artifact is null)
        {
            return TargetResult.Failure(
                targetName, $"Target '{targetName}' has no artifact configured. Add 'artifact: <name>' to this target.");
        }

        var artifactErrors = new List<string>();
        CheckArtifactIsSingleFile(context.Artifact, targetName, artifactErrors);
        if (artifactErrors.Count > 0)
        {
            return TargetResult.Failure(targetName, string.Join(" ", artifactErrors));
        }

        var artifact = context.Artifact;
        var fileName = Path.GetFileName(artifact.Path);
        var remoteFilePath = CombinePath(settings.RemoteDirectory, fileName);

        if (context.DryRun)
        {
            context.Logger.Info(
                $"[dry-run] Target '{targetName}': would upload '{artifact.Path}' " +
                $"({FormatBytes(artifact.SizeBytes)}) to Yandex.Disk path '{remoteFilePath}'" +
                (settings.Publish
                    ? ", then publish it and resolve a direct download link."
                    : " (not published)."));
            return TargetResult.Success(targetName, "Dry run: nothing was uploaded.") with { Duration = stopwatch.Elapsed };
        }

        var token = await context.Secrets.ResolveAsync(settings.Token, cancellationToken).ConfigureAwait(false);
        if (string.IsNullOrWhiteSpace(token))
        {
            return TargetResult.Failure(
                targetName,
                $"Target '{targetName}': secret '{settings.Token}' for setting 'token' is not set.");
        }

        try
        {
            await EnsureFolderTreeExistsAsync(token, settings.RemoteDirectory, cancellationToken).ConfigureAwait(false);

            var uploadUrl = await GetUploadUrlAsync(token, remoteFilePath, settings.Overwrite, cancellationToken)
                .ConfigureAwait(false);

            context.Logger.Info(
                $"Target '{targetName}': uploading '{artifact.Path}' ({FormatBytes(artifact.SizeBytes)}) " +
                $"to Yandex.Disk path '{remoteFilePath}'.");
            await UploadFileAsync(uploadUrl, artifact.Path, artifact.SizeBytes, context.Logger, targetName, cancellationToken)
                .ConfigureAwait(false);

            string? publicUrl = null;
            if (settings.Publish)
            {
                await PublishResourceAsync(token, remoteFilePath, cancellationToken).ConfigureAwait(false);
                var publicKey = await GetPublicKeyAsync(token, remoteFilePath, cancellationToken).ConfigureAwait(false);
                publicUrl = await GetDirectDownloadLinkAsync(token, publicKey, cancellationToken).ConfigureAwait(false);
            }

            stopwatch.Stop();
            return new TargetResult
            {
                TargetName = targetName,
                Status = TargetStatus.Succeeded,
                Message = settings.Publish
                    ? $"Uploaded to Yandex.Disk at '{remoteFilePath}' and published a direct download link."
                    : $"Uploaded to Yandex.Disk at '{remoteFilePath}'.",
                PublicUrl = publicUrl,
                Duration = stopwatch.Elapsed,
            };
        }
        catch (YandexApiException ex)
        {
            return TargetResult.Failure(targetName, ex.Message) with { Duration = stopwatch.Elapsed };
        }
        catch (HttpRequestException ex)
        {
            return TargetResult.Failure(targetName, $"Network error talking to Yandex.Disk: {ex.Message}")
                with { Duration = stopwatch.Elapsed };
        }
    }

    private static void CheckArtifactIsSingleFile(
        ResolvedArtifact artifact, string targetName, List<string> errors)
    {
        if (artifact.Kind == ArtifactKind.Directory)
        {
            errors.Add(
                $"Target '{targetName}': artifact '{artifact.Name}' is a directory. The Yandex.Disk target " +
                "uploads a single file - point 'artifact' at a 'file' or 'zip' artifact instead.");
        }
        else if (!File.Exists(artifact.Path))
        {
            errors.Add($"Target '{targetName}': artifact file '{artifact.Path}' does not exist.");
        }
    }

    private static YandexDiskSettings ReadSettings(TargetDefinition definition)
    {
        var settings = new TargetSettings(definition);
        var token = settings.GetRequiredSecretRef("token");

        var remoteDirectory = settings.GetRequiredString("remote_path");
        if (!remoteDirectory.StartsWith('/'))
        {
            remoteDirectory = "/" + remoteDirectory;
        }

        remoteDirectory = remoteDirectory.TrimEnd('/');
        if (remoteDirectory.Length == 0)
        {
            remoteDirectory = "/";
        }

        var publish = settings.GetBoolean("publish", defaultValue: true);
        var overwrite = settings.GetBoolean("overwrite", defaultValue: true);

        return new YandexDiskSettings(token, remoteDirectory, publish, overwrite);
    }

    private static string CombinePath(string directory, string fileName)
        => directory == "/" ? "/" + fileName : directory + "/" + fileName;

    private static string FormatBytes(long bytes)
    {
        double value = bytes;
        string[] units = ["B", "KB", "MB", "GB", "TB"];
        var unitIndex = 0;
        while (value >= 1024 && unitIndex < units.Length - 1)
        {
            value /= 1024;
            unitIndex++;
        }

        return $"{value:0.##} {units[unitIndex]}";
    }

    private void AddAuthorization(HttpRequestMessage request, string token)
        => request.Headers.TryAddWithoutValidation("Authorization", $"OAuth {token}");

    private async Task<(long TotalSpace, long UsedSpace)> GetDiskInfoAsync(string token, CancellationToken cancellationToken)
    {
        using var request = new HttpRequestMessage(HttpMethod.Get, $"{ApiBase}/?fields=total_space,used_space");
        AddAuthorization(request, token);

        using var response = await _httpClient.SendAsync(request, cancellationToken).ConfigureAwait(false);
        if (!response.IsSuccessStatusCode)
        {
            throw await BuildExceptionAsync(response, cancellationToken).ConfigureAwait(false);
        }

        var body = await response.Content.ReadAsStringAsync(cancellationToken).ConfigureAwait(false);
        var info = Deserialize<DiskInfoResponse>(body)
            ?? throw new YandexApiException(response.StatusCode, null, "Yandex.Disk returned an empty response for disk info.");
        return (info.TotalSpace, info.UsedSpace);
    }

    /// <summary>
    /// Creates every missing segment of <paramref name="directoryPath"/>, one level at a time -
    /// the API's own folder-creation call only ever creates the final segment of the path it is
    /// given, so a nested "/BuildPort/game/1.0" needs three calls, not one.
    /// </summary>
    private async Task EnsureFolderTreeExistsAsync(string token, string directoryPath, CancellationToken cancellationToken)
    {
        var segments = directoryPath.Trim('/').Split('/', StringSplitOptions.RemoveEmptyEntries);
        var current = string.Empty;
        foreach (var segment in segments)
        {
            current += "/" + segment;
            await EnsureFolderExistsAsync(token, current, cancellationToken).ConfigureAwait(false);
        }
    }

    private async Task EnsureFolderExistsAsync(string token, string path, CancellationToken cancellationToken)
    {
        using var request = new HttpRequestMessage(
            HttpMethod.Put, $"{ApiBase}/resources?path={Uri.EscapeDataString(path)}");
        AddAuthorization(request, token);

        using var response = await _httpClient.SendAsync(request, cancellationToken).ConfigureAwait(false);
        if (response.StatusCode == HttpStatusCode.Created)
        {
            return;
        }

        var error = await ReadErrorBodyAsync(response, cancellationToken).ConfigureAwait(false);

        // A 409 here almost always means this folder already exists, which is the normal state
        // for every release after the first one to this path - not a real failure.
        if (response.StatusCode == HttpStatusCode.Conflict && LooksLikeAlreadyExists(error))
        {
            return;
        }

        throw BuildException(response, error);
    }

    private async Task<Uri> GetUploadUrlAsync(
        string token, string remotePath, bool overwrite, CancellationToken cancellationToken)
    {
        var overwriteText = overwrite ? "true" : "false";
        using var request = new HttpRequestMessage(
            HttpMethod.Get,
            $"{ApiBase}/resources/upload?path={Uri.EscapeDataString(remotePath)}&overwrite={overwriteText}");
        AddAuthorization(request, token);

        using var response = await _httpClient.SendAsync(request, cancellationToken).ConfigureAwait(false);
        if (response.StatusCode != HttpStatusCode.Created)
        {
            throw await BuildExceptionAsync(response, cancellationToken).ConfigureAwait(false);
        }

        var body = await response.Content.ReadAsStringAsync(cancellationToken).ConfigureAwait(false);
        var link = Deserialize<LinkResponse>(body)
            ?? throw new YandexApiException(response.StatusCode, null, "Yandex.Disk returned an empty upload-link response.");
        if (string.IsNullOrEmpty(link.Href))
        {
            throw new YandexApiException(response.StatusCode, null, "Yandex.Disk returned an upload link with no href.");
        }

        return new Uri(link.Href);
    }

    private async Task UploadFileAsync(
        Uri uploadUrl, string filePath, long sizeBytes, IBuildPortLogger logger, string targetName,
        CancellationToken cancellationToken)
    {
        var reporter = new UploadProgressReporter(logger, targetName, sizeBytes);
        using var request = new HttpRequestMessage(HttpMethod.Put, uploadUrl)
        {
            // No Authorization header: the upload URL from GetUploadUrlAsync is itself the
            // credential and expires after 30 minutes, per the Yandex.Disk upload documentation.
            Content = new ProgressFileContent(filePath, sizeBytes, reporter.Report),
        };

        using var response = await _httpClient.SendAsync(request, HttpCompletionOption.ResponseHeadersRead, cancellationToken)
            .ConfigureAwait(false);
        if (response.StatusCode is not (HttpStatusCode.Created or HttpStatusCode.Accepted))
        {
            throw await BuildExceptionAsync(response, cancellationToken).ConfigureAwait(false);
        }
    }

    private async Task PublishResourceAsync(string token, string remotePath, CancellationToken cancellationToken)
    {
        using var request = new HttpRequestMessage(
            HttpMethod.Put, $"{ApiBase}/resources/publish?path={Uri.EscapeDataString(remotePath)}");
        AddAuthorization(request, token);

        using var response = await _httpClient.SendAsync(request, cancellationToken).ConfigureAwait(false);
        if (!response.IsSuccessStatusCode)
        {
            throw await BuildExceptionAsync(response, cancellationToken).ConfigureAwait(false);
        }
    }

    private async Task<string> GetPublicKeyAsync(string token, string remotePath, CancellationToken cancellationToken)
    {
        using var request = new HttpRequestMessage(
            HttpMethod.Get, $"{ApiBase}/resources?path={Uri.EscapeDataString(remotePath)}&fields=public_key,public_url");
        AddAuthorization(request, token);

        using var response = await _httpClient.SendAsync(request, cancellationToken).ConfigureAwait(false);
        if (!response.IsSuccessStatusCode)
        {
            throw await BuildExceptionAsync(response, cancellationToken).ConfigureAwait(false);
        }

        var body = await response.Content.ReadAsStringAsync(cancellationToken).ConfigureAwait(false);
        var meta = Deserialize<ResourceMetaResponse>(body)
            ?? throw new YandexApiException(response.StatusCode, null, "Yandex.Disk returned no metadata after publishing.");
        if (string.IsNullOrEmpty(meta.PublicKey))
        {
            throw new YandexApiException(
                response.StatusCode, null, "The resource was published but has no public_key to resolve a direct link from.");
        }

        return meta.PublicKey;
    }

    private async Task<string> GetDirectDownloadLinkAsync(string token, string publicKey, CancellationToken cancellationToken)
    {
        using var request = new HttpRequestMessage(
            HttpMethod.Get, $"{ApiBase}/public/resources/download?public_key={Uri.EscapeDataString(publicKey)}");
        AddAuthorization(request, token);

        using var response = await _httpClient.SendAsync(request, cancellationToken).ConfigureAwait(false);
        if (!response.IsSuccessStatusCode)
        {
            throw await BuildExceptionAsync(response, cancellationToken).ConfigureAwait(false);
        }

        var body = await response.Content.ReadAsStringAsync(cancellationToken).ConfigureAwait(false);
        var link = Deserialize<LinkResponse>(body)
            ?? throw new YandexApiException(response.StatusCode, null, "Yandex.Disk returned no direct-download link.");
        return link.Href
            ?? throw new YandexApiException(response.StatusCode, null, "The direct-download response has no href.");
    }

    private static bool LooksLikeAlreadyExists(ErrorResponse? error)
        => (error?.Error?.Contains("Exist", StringComparison.OrdinalIgnoreCase) ?? false)
           || (error?.Description?.Contains("already exists", StringComparison.OrdinalIgnoreCase) ?? false);

    private static async Task<ErrorResponse?> ReadErrorBodyAsync(HttpResponseMessage response, CancellationToken cancellationToken)
    {
        var body = await response.Content.ReadAsStringAsync(cancellationToken).ConfigureAwait(false);
        if (string.IsNullOrWhiteSpace(body))
        {
            return null;
        }

        try
        {
            return Deserialize<ErrorResponse>(body);
        }
        catch (JsonException)
        {
            // Not every error path returns the documented {error, description} shape (a proxy
            // or an outage page might return HTML) - fall back to the raw body as the message
            // rather than losing the failure entirely.
            return new ErrorResponse(null, body, null);
        }
    }

    private static async Task<YandexApiException> BuildExceptionAsync(
        HttpResponseMessage response, CancellationToken cancellationToken)
        => BuildException(response, await ReadErrorBodyAsync(response, cancellationToken).ConfigureAwait(false));

    private static YandexApiException BuildException(HttpResponseMessage response, ErrorResponse? error)
    {
        var detail = error?.Description ?? error?.Message ?? response.ReasonPhrase ?? "Unknown error.";
        var idPart = string.IsNullOrEmpty(error?.Error) ? string.Empty : $" ({error!.Error})";
        return new YandexApiException(
            response.StatusCode, error?.Error, $"Yandex.Disk API error {(int)response.StatusCode}{idPart}: {detail}");
    }

    private static T? Deserialize<T>(string json) => JsonSerializer.Deserialize<T>(json, JsonOptions);

    private sealed record YandexDiskSettings(SecretRef Token, string RemoteDirectory, bool Publish, bool Overwrite);

    private sealed record DiskInfoResponse(long TotalSpace, long UsedSpace);

    private sealed record LinkResponse(string? Href, string? Method, bool Templated);

    private sealed record ResourceMetaResponse(string? PublicKey, string? PublicUrl);

    private sealed record ErrorResponse(string? Error, string? Description, string? Message);

    /// <summary>Carries the API's own status code and error id so callers never see a bare "500".</summary>
    private sealed class YandexApiException : Exception
    {
        public YandexApiException(HttpStatusCode statusCode, string? errorId, string message)
            : base(message)
        {
            StatusCode = statusCode;
            ErrorId = errorId;
        }

        public HttpStatusCode StatusCode { get; }

        public string? ErrorId { get; }
    }

    /// <summary>
    /// Streams a file straight into the HTTP request body without ever loading it into memory -
    /// a release build here is routinely gigabytes in size. Progress is reported through the
    /// caller-supplied callback as bytes are written, not read into a buffer up front.
    /// </summary>
    private sealed class ProgressFileContent : HttpContent
    {
        private readonly string _filePath;
        private readonly long _length;
        private readonly Action<long> _onProgress;

        public ProgressFileContent(string filePath, long length, Action<long> onProgress)
        {
            _filePath = filePath;
            _length = length;
            _onProgress = onProgress;
            Headers.ContentLength = length;
        }

        protected override async Task SerializeToStreamAsync(Stream stream, TransportContext? context)
            => await SerializeToStreamAsync(stream, context, CancellationToken.None).ConfigureAwait(false);

        protected override async Task SerializeToStreamAsync(
            Stream stream, TransportContext? context, CancellationToken cancellationToken)
        {
            const int bufferSize = 81920;
            var buffer = new byte[bufferSize];

            await using var fileStream = new FileStream(
                _filePath, FileMode.Open, FileAccess.Read, FileShare.Read, bufferSize, FileOptions.Asynchronous | FileOptions.SequentialScan);

            long totalRead = 0;
            int read;
            while ((read = await fileStream.ReadAsync(buffer, cancellationToken).ConfigureAwait(false)) > 0)
            {
                await stream.WriteAsync(buffer.AsMemory(0, read), cancellationToken).ConfigureAwait(false);
                totalRead += read;
                _onProgress(totalRead);
            }
        }

        protected override bool TryComputeLength(out long length)
        {
            length = _length;
            return true;
        }
    }

    /// <summary>
    /// Logs upload progress by threshold rather than by byte, so a multi-gigabyte upload
    /// produces a handful of log lines instead of thousands: whichever comes first of a 5%
    /// jump or five seconds elapsed.
    /// </summary>
    private sealed class UploadProgressReporter
    {
        private static readonly TimeSpan MinInterval = TimeSpan.FromSeconds(5);
        private const double MinFractionStep = 0.05;

        private readonly IBuildPortLogger _logger;
        private readonly string _targetName;
        private readonly long _totalBytes;
        private readonly Stopwatch _stopwatch = Stopwatch.StartNew();
        private double _lastReportedFraction;

        public UploadProgressReporter(IBuildPortLogger logger, string targetName, long totalBytes)
        {
            _logger = logger;
            _targetName = targetName;
            _totalBytes = totalBytes;
        }

        public void Report(long bytesSent)
        {
            if (_totalBytes <= 0)
            {
                return;
            }

            var fraction = (double)bytesSent / _totalBytes;
            var isDone = bytesSent >= _totalBytes;

            if (!isDone && fraction - _lastReportedFraction < MinFractionStep && _stopwatch.Elapsed < MinInterval)
            {
                return;
            }

            _lastReportedFraction = fraction;
            _stopwatch.Restart();
            _logger.Info(
                $"Target '{_targetName}': uploaded {FormatBytes(bytesSent)} / {FormatBytes(_totalBytes)} ({fraction:P0}).");
        }
    }
}
