using System.Text.Json;
using BuildPort.Core.Artifacts;
using BuildPort.Core.Diagnostics;
using BuildPort.Core.Manifest;
using BuildPort.Core.Secrets;
using Google;
using Google.Apis.Auth.OAuth2;
using Google.Apis.Drive.v3;
using Google.Apis.Services;
using Google.Apis.Upload;
using Stopwatch = System.Diagnostics.Stopwatch;
using DriveFile = Google.Apis.Drive.v3.Data.File;
using DrivePermission = Google.Apis.Drive.v3.Data.Permission;

namespace BuildPort.Core.Targets;

/// <summary>
/// Publishes a single artifact file to Google Drive via <c>Google.Apis.Drive.v3</c>, using a
/// resumable upload so a multi-gigabyte build never has to sit in memory, and, when
/// <c>publish</c> is enabled, shares it and returns its direct-download link
/// (<c>webContentLink</c>) rather than the "open in Drive" viewer link.
/// </summary>
public sealed class GoogleDriveTarget : ITarget
{
    public const string TargetType = "google-drive";

    private const string ServiceAccountCredentialType = "service_account";

    public string Type => TargetType;

    public async Task<PreflightResult> PreflightAsync(TargetContext context, CancellationToken cancellationToken)
    {
        var targetName = context.Definition.Name;
        var errors = new List<string>();
        var details = new List<string>();

        GoogleDriveSettings settings;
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
        details.Add($"Artifact to upload: {FormatBytes(context.Artifact.SizeBytes)}.");

        var credentialsJson = await context.Secrets.ResolveAsync(settings.Credentials, cancellationToken).ConfigureAwait(false);
        if (string.IsNullOrWhiteSpace(credentialsJson))
        {
            errors.Add(
                $"Target '{targetName}': secret '{settings.Credentials}' for setting 'credentials' is not set. " +
                "It must hold the full contents of a Google service-account key file (or OAuth client credentials).");
            return new PreflightResult { TargetName = targetName, Errors = errors, Details = details };
        }

        ParsedCredentials parsedCredentials;
        try
        {
            parsedCredentials = ParseCredentialsJson(credentialsJson, targetName);
        }
        catch (InvalidOperationException ex)
        {
            errors.Add(ex.Message);
            return new PreflightResult { TargetName = targetName, Errors = errors, Details = details };
        }

        details.Add($"Credentials type: '{parsedCredentials.Type}'" +
            (parsedCredentials.ClientEmail is null ? "." : $" ({parsedCredentials.ClientEmail})."));

        var quotaError = CheckServiceAccountQuota(parsedCredentials, settings, targetName);
        if (quotaError is not null)
        {
            errors.Add(quotaError);
        }

        if (errors.Count > 0)
        {
            return new PreflightResult { TargetName = targetName, Errors = errors, Details = details };
        }

        try
        {
            var driveService = BuildDriveService(credentialsJson, parsedCredentials, targetName);
            var getRequest = driveService.Files.Get(settings.FolderId);
            getRequest.Fields = "id,name,driveId";
            getRequest.SupportsAllDrives = true;
            var folder = await getRequest.ExecuteAsync(cancellationToken).ConfigureAwait(false);

            details.Add($"Google Drive destination folder '{folder.Name}' ({settings.FolderId}) is reachable.");

            if (settings.SharedDrive && string.IsNullOrEmpty(folder.DriveId))
            {
                errors.Add(
                    $"Target '{targetName}': 'shared_drive: true' is set, but folder '{settings.FolderId}' is not " +
                    "inside a Shared Drive. Point 'folder_id' at a folder that lives in one.");
            }
        }
        catch (GoogleApiException ex)
        {
            errors.Add($"Target '{targetName}': could not access Google Drive folder '{settings.FolderId}' ({FormatApiError(ex)}).");
        }

        return errors.Count == 0
            ? new PreflightResult { TargetName = targetName, Details = details }
            : new PreflightResult { TargetName = targetName, Errors = errors, Details = details };
    }

    public async Task<TargetResult> PublishAsync(TargetContext context, CancellationToken cancellationToken)
    {
        var targetName = context.Definition.Name;
        var stopwatch = Stopwatch.StartNew();

        GoogleDriveSettings settings;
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

        if (context.DryRun)
        {
            context.Logger.Info(
                $"[dry-run] Target '{targetName}': would upload '{artifact.Path}' ({FormatBytes(artifact.SizeBytes)}) " +
                $"to Google Drive folder '{settings.FolderId}' as '{settings.FileName}'" +
                (settings.Publish
                    ? ", then share it and resolve a direct download link."
                    : " (not published)."));
            return TargetResult.Success(targetName, "Dry run: nothing was uploaded.") with { Duration = stopwatch.Elapsed };
        }

        var credentialsJson = await context.Secrets.ResolveAsync(settings.Credentials, cancellationToken).ConfigureAwait(false);
        if (string.IsNullOrWhiteSpace(credentialsJson))
        {
            return TargetResult.Failure(
                targetName, $"Target '{targetName}': secret '{settings.Credentials}' for setting 'credentials' is not set.");
        }

        ParsedCredentials parsedCredentials;
        try
        {
            parsedCredentials = ParseCredentialsJson(credentialsJson, targetName);
        }
        catch (InvalidOperationException ex)
        {
            return TargetResult.Failure(targetName, ex.Message);
        }

        // Preflight should have already caught this, but PublishAsync must not depend on
        // preflight having run first - a service account against 'My Drive' fails on quota
        // mid-upload, which is a far worse place to discover this than right here.
        var quotaError = CheckServiceAccountQuota(parsedCredentials, settings, targetName);
        if (quotaError is not null)
        {
            return TargetResult.Failure(targetName, quotaError);
        }

        try
        {
            var driveService = BuildDriveService(credentialsJson, parsedCredentials, targetName);

            var fileMetadata = new DriveFile
            {
                Name = settings.FileName,
                Parents = [settings.FolderId],
            };

            await using var fileStream = new FileStream(
                artifact.Path, FileMode.Open, FileAccess.Read, FileShare.Read,
                bufferSize: 81920, FileOptions.Asynchronous | FileOptions.SequentialScan);

            var createRequest = driveService.Files.Create(fileMetadata, fileStream, GetContentType(artifact.Path));
            createRequest.SupportsAllDrives = settings.SharedDrive;
            createRequest.Fields = "id";

            var reporter = new UploadProgressReporter(context.Logger, targetName, artifact.SizeBytes);
            createRequest.ProgressChanged += progress => reporter.Report(progress);

            context.Logger.Info(
                $"Target '{targetName}': uploading '{artifact.Path}' ({FormatBytes(artifact.SizeBytes)}) " +
                $"to Google Drive folder '{settings.FolderId}' as '{settings.FileName}'.");

            var uploadProgress = await createRequest.UploadAsync(cancellationToken).ConfigureAwait(false);
            if (uploadProgress.Status != UploadStatus.Completed)
            {
                var reason = uploadProgress.Exception?.Message ?? $"upload ended with status '{uploadProgress.Status}'.";
                return TargetResult.Failure(targetName, $"Target '{targetName}': Google Drive upload failed: {reason}")
                    with { Duration = stopwatch.Elapsed };
            }

            var uploadedFile = createRequest.ResponseBody
                ?? throw new InvalidOperationException(
                    $"Target '{targetName}': Google Drive reported the upload as complete but returned no file metadata.");

            string? publicUrl = null;
            if (settings.Publish)
            {
                var permission = new DrivePermission { Type = "anyone", Role = "reader" };
                var permissionRequest = driveService.Permissions.Create(permission, uploadedFile.Id);
                permissionRequest.SupportsAllDrives = settings.SharedDrive;
                await permissionRequest.ExecuteAsync(cancellationToken).ConfigureAwait(false);

                var getRequest = driveService.Files.Get(uploadedFile.Id);
                getRequest.Fields = "webContentLink";
                getRequest.SupportsAllDrives = settings.SharedDrive;
                var published = await getRequest.ExecuteAsync(cancellationToken).ConfigureAwait(false);

                publicUrl = published.WebContentLink ?? throw new InvalidOperationException(
                    $"Target '{targetName}': the file was shared but Google Drive returned no webContentLink for it.");
            }

            stopwatch.Stop();
            return new TargetResult
            {
                TargetName = targetName,
                Status = TargetStatus.Succeeded,
                Message = settings.Publish
                    ? $"Uploaded '{settings.FileName}' to Google Drive folder '{settings.FolderId}' and shared it for direct download."
                    : $"Uploaded '{settings.FileName}' to Google Drive folder '{settings.FolderId}'.",
                PublicUrl = publicUrl,
                Duration = stopwatch.Elapsed,
            };
        }
        catch (GoogleApiException ex)
        {
            return TargetResult.Failure(targetName, $"Target '{targetName}': {FormatApiError(ex)}") with { Duration = stopwatch.Elapsed };
        }
    }

    private static void CheckArtifactIsSingleFile(ResolvedArtifact artifact, string targetName, List<string> errors)
    {
        if (artifact.Kind == ArtifactKind.Directory)
        {
            errors.Add(
                $"Target '{targetName}': artifact '{artifact.Name}' is a directory. The Google Drive target " +
                "uploads a single file - point 'artifact' at a 'file' or 'zip' artifact instead.");
        }
        else if (!File.Exists(artifact.Path))
        {
            errors.Add($"Target '{targetName}': artifact file '{artifact.Path}' does not exist.");
        }
    }

    private static GoogleDriveSettings ReadSettings(TargetDefinition definition)
    {
        var settings = new TargetSettings(definition);
        var credentials = settings.GetRequiredSecretRef("credentials");
        var folderId = settings.GetRequiredString("folder_id");
        var fileName = settings.GetRequiredString("file_name");
        var publish = settings.GetBoolean("publish", defaultValue: true);
        var sharedDrive = settings.GetBoolean("shared_drive", defaultValue: false);

        return new GoogleDriveSettings(credentials, folderId, fileName, publish, sharedDrive);
    }

    /// <summary>
    /// Reads only the two fields BuildPort needs to know before touching the network: the
    /// credential kind (service account vs. everything else) and, for logging, who it belongs
    /// to. Anything not shaped like a Google credentials JSON file is rejected here rather than
    /// deep inside <see cref="GoogleCredential.FromJson(string)"/>'s own error message.
    /// </summary>
    private static ParsedCredentials ParseCredentialsJson(string json, string targetName)
    {
        try
        {
            using var document = JsonDocument.Parse(json);
            var root = document.RootElement;
            var type = root.TryGetProperty("type", out var typeProperty) ? typeProperty.GetString() : null;
            var clientEmail = root.TryGetProperty("client_email", out var emailProperty) ? emailProperty.GetString() : null;

            if (string.IsNullOrEmpty(type))
            {
                throw new InvalidOperationException(
                    $"Target '{targetName}': the 'credentials' secret does not look like a Google credentials JSON " +
                    "file - it has no 'type' field. Paste the full contents of the downloaded key file.");
            }

            return new ParsedCredentials(type, clientEmail);
        }
        catch (JsonException ex)
        {
            throw new InvalidOperationException(
                $"Target '{targetName}': the 'credentials' secret is not valid JSON ({ex.Message}). It must hold " +
                "the full contents of a Google service-account key file, not a path to one.",
                ex);
        }
    }

    /// <summary>
    /// A service account has no storage quota of its own on Google Drive - writes against its
    /// personal 'My Drive' are accepted by the API and then fail with a quota error once the
    /// upload actually starts moving bytes. Catching that here means the user finds out before
    /// a multi-gigabyte upload, not partway through one.
    /// </summary>
    private static string? CheckServiceAccountQuota(ParsedCredentials credentials, GoogleDriveSettings settings, string targetName)
    {
        if (credentials.Type != ServiceAccountCredentialType || settings.SharedDrive)
        {
            return null;
        }

        return $"Target '{targetName}': credentials are for a service account" +
               (credentials.ClientEmail is null ? string.Empty : $" ({credentials.ClientEmail})") +
               ", which has no storage quota of its own on Google Drive - uploading to its 'My Drive' will fail " +
               "with a quota error once the upload starts, not at the start. Either set 'shared_drive: true' and " +
               "point 'folder_id' at a folder inside a Shared Drive the service account has access to, or use " +
               "OAuth user credentials instead of a service account.";
    }

    private static DriveService BuildDriveService(string credentialsJson, ParsedCredentials parsedCredentials, string targetName)
    {
        // GoogleCredential.FromJson(string) is obsolete as of Google.Apis.Auth 1.76: the
        // library now wants the concrete credential type resolved through CredentialFactory
        // first (IGoogleCredential, the type the old API dispatched through internally, is not
        // public), then converted back with .ToGoogleCredential() for
        // BaseClientService.Initializer.HttpClientInitializer. Which concrete type to ask for
        // depends on the credential kind already read out of the JSON in ParseCredentialsJson.
        GoogleCredential credential = parsedCredentials.Type switch
        {
            ServiceAccountCredentialType => WithDriveScope(CredentialFactory.FromJson<ServiceAccountCredential>(credentialsJson)),

            // An authorized_user (OAuth) credential already carries its granted scopes from the
            // consent screen - there is nothing to add on top of it here.
            "authorized_user" => CredentialFactory.FromJson<UserCredential>(credentialsJson).ToGoogleCredential(),

            _ => throw new InvalidOperationException(
                $"Target '{targetName}': unsupported Google credentials type '{parsedCredentials.Type}'. " +
                "BuildPort supports 'service_account' and 'authorized_user' credential JSON."),
        };

        return new DriveService(new BaseClientService.Initializer
        {
            HttpClientInitializer = credential,
            ApplicationName = "BuildPort",
        });
    }

    private static GoogleCredential WithDriveScope(ServiceAccountCredential credential)
    {
        credential.Scopes = [DriveService.ScopeConstants.Drive];
        return credential.ToGoogleCredential();
    }

    private static string GetContentType(string filePath)
        => Path.GetExtension(filePath).Equals(".zip", StringComparison.OrdinalIgnoreCase)
            ? "application/zip"
            : "application/octet-stream";

    private static string FormatApiError(GoogleApiException ex)
    {
        var message = ex.Error?.Message ?? ex.Message;
        return $"Google Drive API error {(int)ex.HttpStatusCode}: {message}";
    }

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

    private sealed record GoogleDriveSettings(
        SecretRef Credentials, string FolderId, string FileName, bool Publish, bool SharedDrive);

    private sealed record ParsedCredentials(string Type, string? ClientEmail);

    /// <summary>
    /// Logs upload progress by threshold rather than on every chunk, so a multi-gigabyte
    /// resumable upload produces a handful of log lines instead of hundreds: whichever comes
    /// first of a 5% jump or five seconds elapsed.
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

        public void Report(IUploadProgress progress)
        {
            if (_totalBytes <= 0)
            {
                return;
            }

            if (progress.Status == UploadStatus.Failed)
            {
                _logger.Warning($"Target '{_targetName}': Google Drive upload reported a failure ({progress.Exception?.Message}).");
                return;
            }

            var fraction = (double)progress.BytesSent / _totalBytes;
            var isDone = progress.Status == UploadStatus.Completed || progress.BytesSent >= _totalBytes;

            if (!isDone && fraction - _lastReportedFraction < MinFractionStep && _stopwatch.Elapsed < MinInterval)
            {
                return;
            }

            _lastReportedFraction = fraction;
            _stopwatch.Restart();
            _logger.Info(
                $"Target '{_targetName}': uploaded {FormatBytes(progress.BytesSent)} / {FormatBytes(_totalBytes)} ({fraction:P0}).");
        }
    }
}
