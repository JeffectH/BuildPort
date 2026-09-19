using System.Net.Sockets;
using System.Text;
using BuildPort.Core.Artifacts;
using BuildPort.Core.Diagnostics;
using BuildPort.Core.Manifest;
using BuildPort.Core.Secrets;
using Renci.SshNet;
using Renci.SshNet.Common;

namespace BuildPort.Core.Targets;

/// <summary>
/// Publishes a single file to a server over SFTP, replicating the manual drill this target
/// replaces (download to a temp name, then rename into place) so a reader can never observe a
/// half-written file at the destination.
/// </summary>
public sealed class SftpTarget : ITarget
{
    private const int ProgressLogThresholdPercent = 5;

    public string Type => "sftp";

    public async Task<PreflightResult> PreflightAsync(TargetContext context, CancellationToken cancellationToken)
    {
        var name = context.Definition.Name;

        SftpSettings settings;
        try
        {
            settings = SftpSettings.Parse(context);
        }
        catch (InvalidOperationException ex)
        {
            return PreflightResult.Failed(name, ex.Message);
        }

        if (context.Artifact is null)
        {
            return PreflightResult.Failed(name, MissingArtifactMessage(name));
        }

        if (context.Artifact.Kind == ArtifactKind.Directory)
        {
            return PreflightResult.Failed(name, DirectoryArtifactMessage(name, context.Artifact.Name));
        }

        if (!File.Exists(context.Artifact.Path))
        {
            return PreflightResult.Failed(name, $"Artifact file '{context.Artifact.Path}' does not exist.");
        }

        var (credentials, credentialError) = await ResolveCredentialsAsync(context, settings, cancellationToken).ConfigureAwait(false);
        if (credentialError is not null)
        {
            return PreflightResult.Failed(name, credentialError);
        }

        var targetPath = settings.ResolveTargetPath(context.Artifact.Path);

        if (context.DryRun)
        {
            return PreflightResult.Ok(
                name,
                $"host: {settings.Username}@{settings.Host}:{settings.Port}",
                $"target path: {targetPath}",
                $"artifact size: {context.Artifact.SizeBytes} bytes",
                "dry run: connectivity was not checked");
        }

        var (client, connectError) = await ConnectAsync(settings, credentials, context.Logger, name, cancellationToken).ConfigureAwait(false);
        if (connectError is not null)
        {
            return PreflightResult.Failed(name, connectError);
        }

        // The tuple return cannot express "client is non-null when connectError is null",
        // so bind it to a non-nullable local once, right after that check.
        var connection = client!;
        using (connection)
        {
            try
            {
                var remoteDir = SftpSettings.RemoteDirectoryOf(targetPath);
                var (probeError, probeDetail) = await ProbeWriteAccessAsync(connection, remoteDir, cancellationToken).ConfigureAwait(false);

                return probeError is not null
                    ? PreflightResult.Failed(name, probeError)
                    : PreflightResult.Ok(
                        name,
                        $"host: {settings.Username}@{settings.Host}:{settings.Port}",
                        $"target path: {targetPath}",
                        $"artifact size: {context.Artifact.SizeBytes} bytes",
                        probeDetail!);
            }
            catch (Exception ex) when (IsExpectedSftpFailure(ex))
            {
                return PreflightResult.Failed(name, $"SFTP check against '{settings.Host}' failed: {ex.Message}");
            }
        }
    }

    public async Task<TargetResult> PublishAsync(TargetContext context, CancellationToken cancellationToken)
    {
        var name = context.Definition.Name;

        SftpSettings settings;
        try
        {
            settings = SftpSettings.Parse(context);
        }
        catch (InvalidOperationException ex)
        {
            return TargetResult.Failure(name, ex.Message);
        }

        if (context.Artifact is null)
        {
            return TargetResult.Failure(name, MissingArtifactMessage(name));
        }

        if (context.Artifact.Kind == ArtifactKind.Directory)
        {
            return TargetResult.Failure(name, DirectoryArtifactMessage(name, context.Artifact.Name));
        }

        var localPath = context.Artifact.Path;
        if (!File.Exists(localPath))
        {
            return TargetResult.Failure(name, $"Artifact file '{localPath}' does not exist.");
        }

        var localSize = new FileInfo(localPath).Length;
        var targetPath = settings.ResolveTargetPath(localPath);
        var tempPath = SftpSettings.BuildTempPath(targetPath);

        if (context.DryRun)
        {
            context.Logger.Info(
                $"[dry run] sftp '{name}': connect to {settings.Username}@{settings.Host}:{settings.Port}, " +
                $"upload '{localPath}' ({localSize} bytes) to temporary '{tempPath}', verify its size against " +
                $"the local file, then atomically rename it onto '{targetPath}'.");
            return TargetResult.Success(name, $"Dry run: would publish '{targetPath}' ({localSize} bytes).");
        }

        var (credentials, credentialError) = await ResolveCredentialsAsync(context, settings, cancellationToken).ConfigureAwait(false);
        if (credentialError is not null)
        {
            return TargetResult.Failure(name, credentialError);
        }

        var (client, connectError) = await ConnectAsync(settings, credentials, context.Logger, name, cancellationToken).ConfigureAwait(false);
        if (connectError is not null)
        {
            return TargetResult.Failure(name, connectError);
        }

        // The tuple return cannot express "client is non-null when connectError is null",
        // so bind it to a non-nullable local once, right after that check.
        var connection = client!;
        using (connection)
        {
            try
            {
                var remoteDir = SftpSettings.RemoteDirectoryOf(targetPath);
                await EnsureRemoteDirectoryAsync(connection, remoteDir, cancellationToken).ConfigureAwait(false);

                await using (var localStream = new FileStream(
                    localPath, FileMode.Open, FileAccess.Read, FileShare.Read, bufferSize: 81920, useAsync: true))
                {
                    var progress = new UploadProgressLogger(localSize, name, context.Logger);
                    await connection.UploadFileAsync(localStream, tempPath, canOverride: true, progress, cancellationToken)
                        .ConfigureAwait(false);
                }

                var remoteAttributes = await connection.GetAttributesAsync(tempPath, cancellationToken).ConfigureAwait(false);
                if (remoteAttributes.Size != localSize)
                {
                    await TryDeleteRemoteFileAsync(connection, tempPath, context.Logger, name).ConfigureAwait(false);
                    return TargetResult.Failure(
                        name,
                        $"Upload verification failed for '{targetPath}': remote temp file is " +
                        $"{remoteAttributes.Size} bytes, expected {localSize}. Deleted the incomplete upload; " +
                        $"'{targetPath}' itself was never touched.");
                }

                await ReplaceAtomicallyAsync(connection, tempPath, targetPath, cancellationToken).ConfigureAwait(false);

                context.Logger.Info($"sftp '{name}': published '{targetPath}' ({localSize} bytes).");

                var publicUrl = BuildPublicUrl(settings, context, targetPath);
                return TargetResult.Success(name, $"Uploaded to '{targetPath}'.", publicUrl);
            }
            catch (OperationCanceledException)
            {
                // Best-effort: remove whatever partial bytes made it to the temp path so a
                // cancelled run leaves no garbage behind on the server. Uses CancellationToken.None
                // deliberately - the token that just fired cancellation must not also abort this
                // cleanup call, or the temp file leaks.
                await TryDeleteRemoteFileAsync(connection, tempPath, context.Logger, name).ConfigureAwait(false);
                throw;
            }
            catch (Exception ex) when (IsExpectedSftpFailure(ex))
            {
                await TryDeleteRemoteFileAsync(connection, tempPath, context.Logger, name).ConfigureAwait(false);
                return TargetResult.Failure(name, $"SFTP upload to '{targetPath}' failed: {ex.Message}");
            }
        }
    }

    private static string MissingArtifactMessage(string targetName)
        => $"Target '{targetName}' needs an artifact, but none is configured. Add 'artifact: <name>' to this target.";

    private static string DirectoryArtifactMessage(string targetName, string artifactName)
        => $"Target '{targetName}' uploads a single file over SFTP, but artifact '{artifactName}' is a directory. " +
           "Point it at a 'file' or 'zip' artifact instead.";

    private static bool IsExpectedConnectionFailure(Exception ex)
        => ex is SshException or SocketException or ProxyException or TimeoutException;

    private static bool IsExpectedSftpFailure(Exception ex)
        => ex is SshException or IOException or TimeoutException;

    private readonly record struct SftpCredentials(string? Password, string? PrivateKey, string? Passphrase);

    private static async Task<(SftpCredentials Credentials, string? Error)> ResolveCredentialsAsync(
        TargetContext context, SftpSettings settings, CancellationToken cancellationToken)
    {
        string? password = null;
        string? privateKey = null;
        string? passphrase = null;

        if (settings.PrivateKeyRef is not null)
        {
            privateKey = await context.Secrets.ResolveAsync(settings.PrivateKeyRef, cancellationToken).ConfigureAwait(false);
            if (privateKey is null)
            {
                return (default, MissingSecretMessage(context.Definition.Name, "private_key", settings.PrivateKeyRef));
            }
        }
        else if (settings.PasswordRef is not null)
        {
            password = await context.Secrets.ResolveAsync(settings.PasswordRef, cancellationToken).ConfigureAwait(false);
            if (password is null)
            {
                return (default, MissingSecretMessage(context.Definition.Name, "password", settings.PasswordRef));
            }
        }

        if (settings.PassphraseRef is not null)
        {
            passphrase = await context.Secrets.ResolveAsync(settings.PassphraseRef, cancellationToken).ConfigureAwait(false);
            if (passphrase is null)
            {
                return (default, MissingSecretMessage(context.Definition.Name, "passphrase", settings.PassphraseRef));
            }
        }

        return (new SftpCredentials(password, privateKey, passphrase), null);
    }

    private static string MissingSecretMessage(string targetName, string settingName, SecretRef secretRef)
        => $"Target '{targetName}': secret '{secretRef}' for '{settingName}' is not set. Configure it in the " +
           "OS keystore or the referenced environment variable.";

    /// <summary>
    /// Opens and authenticates a connection, wiring up host key verification first so it applies
    /// to this very connection attempt. Returns a null client with an actionable message for any
    /// expected failure (bad credentials, unreachable host, rejected host key) instead of throwing,
    /// so both <see cref="PreflightAsync"/> and <see cref="PublishAsync"/> can report it as a plain
    /// result rather than crash.
    /// </summary>
    private static async Task<(SftpClient? Client, string? Error)> ConnectAsync(
        SftpSettings settings, SftpCredentials credentials, IBuildPortLogger logger, string targetName, CancellationToken cancellationToken)
    {
        SftpClient client;
        try
        {
            client = new SftpClient(BuildConnectionInfo(settings, credentials));
        }
        catch (Exception ex) when (IsExpectedConnectionFailure(ex))
        {
            return (null, $"Target '{targetName}': could not prepare SFTP credentials: {ex.Message}");
        }

        HookHostKeyVerification(client, settings, logger, targetName);

        try
        {
            await client.ConnectAsync(cancellationToken).ConfigureAwait(false);
        }
        catch (Exception ex) when (IsExpectedConnectionFailure(ex))
        {
            client.Dispose();
            return (null, $"Target '{targetName}': could not connect to '{settings.Host}:{settings.Port}': {ex.Message}");
        }

        return (client, null);
    }

    private static ConnectionInfo BuildConnectionInfo(SftpSettings settings, SftpCredentials credentials)
    {
        AuthenticationMethod authenticationMethod;

        if (credentials.PrivateKey is not null)
        {
            using var keyStream = new MemoryStream(Encoding.UTF8.GetBytes(credentials.PrivateKey));
            var keyFile = credentials.Passphrase is null
                ? new PrivateKeyFile(keyStream)
                : new PrivateKeyFile(keyStream, credentials.Passphrase);
            authenticationMethod = new PrivateKeyAuthenticationMethod(settings.Username, [keyFile]);
        }
        else
        {
            authenticationMethod = new PasswordAuthenticationMethod(settings.Username, credentials.Password!);
        }

        return new ConnectionInfo(settings.Host, settings.Port, settings.Username, [authenticationMethod]);
    }

    /// <summary>
    /// Verifies the server's host key against the configured fingerprint before trusting the
    /// connection. Silently trusting an unknown host would defeat the whole point of pinning one -
    /// so when no fingerprint is configured, this logs the actual one as a warning (so the user can
    /// pin it) rather than staying quiet about it.
    /// </summary>
    private static void HookHostKeyVerification(SftpClient client, SftpSettings settings, IBuildPortLogger logger, string targetName)
    {
        client.HostKeyReceived += (_, e) =>
        {
            if (settings.HostKeyFingerprint is null)
            {
                logger.Warning(
                    $"sftp '{targetName}': host key fingerprint for '{settings.Host}' is SHA256:{e.FingerPrintSHA256} " +
                    $"(MD5 {e.FingerPrintMD5}). Not verified - set 'host_key_fingerprint' in the manifest to pin it " +
                    "and detect a swapped server key on future runs.");
                e.CanTrust = true;
                return;
            }

            e.CanTrust = FingerprintMatches(settings.HostKeyFingerprint, e);
            if (!e.CanTrust)
            {
                logger.Error(
                    $"sftp '{targetName}': host key fingerprint mismatch for '{settings.Host}'. Configured " +
                    $"'{settings.HostKeyFingerprint}', server presented SHA256:{e.FingerPrintSHA256} " +
                    $"(MD5 {e.FingerPrintMD5}). Refusing to connect - this can mean the server's key was " +
                    "legitimately rotated, or something is intercepting the connection. Verify out-of-band, then " +
                    "update 'host_key_fingerprint' if the rotation is expected.");
            }
        };
    }

    private static bool FingerprintMatches(string configured, HostKeyEventArgs actual)
    {
        var value = configured.Trim();

        // SHA256 form, e.g. "SHA256:ohD8VZ..." - base64, so compared case-sensitively.
        var sha256Candidate = StripPrefix(value, "SHA256:");
        if (string.Equals(sha256Candidate, actual.FingerPrintSHA256, StringComparison.Ordinal))
        {
            return true;
        }

        // MD5 form, e.g. "MD5:97:70:33:..." or a bare "97:70:33:...' - colons and case carry no meaning.
        var md5Candidate = StripPrefix(value, "MD5:").Replace(":", string.Empty);
        var actualMd5 = actual.FingerPrintMD5.Replace(":", string.Empty);
        return string.Equals(md5Candidate, actualMd5, StringComparison.OrdinalIgnoreCase);
    }

    private static string StripPrefix(string value, string prefix)
        => value.StartsWith(prefix, StringComparison.OrdinalIgnoreCase) ? value[prefix.Length..].Trim() : value;

    private static async Task EnsureRemoteDirectoryAsync(SftpClient client, string remoteDir, CancellationToken cancellationToken)
    {
        if (remoteDir is "" or "/")
        {
            return;
        }

        var segments = remoteDir.Split('/', StringSplitOptions.RemoveEmptyEntries);
        var current = string.Empty;
        foreach (var segment in segments)
        {
            cancellationToken.ThrowIfCancellationRequested();
            current += "/" + segment;
            if (!await client.ExistsAsync(current, cancellationToken).ConfigureAwait(false))
            {
                await client.CreateDirectoryAsync(current, cancellationToken).ConfigureAwait(false);
            }
        }
    }

    /// <summary>
    /// Checks write access without leaving anything behind: creates a tiny probe file and deletes
    /// it in the same call. Preflight must not mutate remote state, so it never creates the target
    /// directory itself here - if it does not exist yet, the nearest existing ancestor is probed
    /// instead and the gap is reported as a detail, not an error.
    /// </summary>
    private static async Task<(string? Error, string? Detail)> ProbeWriteAccessAsync(
        SftpClient client, string remoteDir, CancellationToken cancellationToken)
    {
        var existingDir = await FindNearestExistingDirectoryAsync(client, remoteDir, cancellationToken).ConfigureAwait(false);
        var probePath = SftpSettings.CombineRemotePath(existingDir, $".buildport-write-probe-{Guid.NewGuid():N}");

        try
        {
            await using var probeStream = new MemoryStream([0]);
            await client.UploadFileAsync(probeStream, probePath, cancellationToken).ConfigureAwait(false);
        }
        catch (Exception ex) when (IsExpectedSftpFailure(ex))
        {
            return ($"No write access to '{existingDir}' (checked while probing '{remoteDir}'): {ex.Message}", null);
        }

        try
        {
            await client.DeleteFileAsync(probePath, cancellationToken).ConfigureAwait(false);
        }
        catch (Exception ex) when (IsExpectedSftpFailure(ex))
        {
            return (null, $"write access to '{existingDir}' confirmed, but the probe file '{probePath}' could not " +
                           $"be cleaned up automatically: {ex.Message}");
        }

        var detail = existingDir == remoteDir
            ? $"write access confirmed on '{remoteDir}'"
            : $"target directory '{remoteDir}' does not exist yet (created on publish); write access confirmed " +
              $"on existing parent '{existingDir}'";

        return (null, detail);
    }

    private static async Task<string> FindNearestExistingDirectoryAsync(
        SftpClient client, string remoteDir, CancellationToken cancellationToken)
    {
        var candidate = remoteDir;
        while (candidate != "/" && candidate.Length > 0)
        {
            cancellationToken.ThrowIfCancellationRequested();
            if (await client.ExistsAsync(candidate, cancellationToken).ConfigureAwait(false))
            {
                return candidate;
            }

            var lastSlash = candidate.LastIndexOf('/');
            candidate = lastSlash <= 0 ? "/" : candidate[..lastSlash];
        }

        return "/";
    }

    /// <summary>
    /// Moves the fully-uploaded temp file onto the target path, replacing whatever is already
    /// there. Plain SFTP rename (SSH_FXP_RENAME) is specified to fail when the destination already
    /// exists, so it cannot do this in one step. Deleting the target first and renaming second
    /// would work on any server, but reopens exactly the gap this target exists to close: a reader
    /// hitting the moment between the delete and the rename would see no file at all. The
    /// 'posix-rename@openssh.com' extension - SSH.NET's <c>isPosix</c> overload - performs the
    /// equivalent of POSIX rename(2), an atomic replace with no such gap, and OpenSSH's sftp-server
    /// (the large majority of real deployments) has supported it since 2007. So it is used here,
    /// and a server that lacks it is a hard failure rather than a silent fallback to delete+rename -
    /// a silent fallback would quietly drop the one guarantee this target promises.
    /// </summary>
    private static Task ReplaceAtomicallyAsync(SftpClient client, string tempPath, string targetPath, CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();

        // SSH.NET has no async overload of the posix-rename request; it is a single metadata
        // round-trip, not a data transfer, so running it on the thread pool is an acceptable way
        // to keep this method awaitable without blocking the caller.
        return Task.Run(() => client.RenameFile(tempPath, targetPath, isPosix: true), cancellationToken);
    }

    private static async Task TryDeleteRemoteFileAsync(SftpClient client, string path, IBuildPortLogger logger, string targetName)
    {
        try
        {
            // CancellationToken.None: this runs precisely when the caller's token has already
            // fired, and an already-cancelled token would make the delete itself throw immediately.
            await client.DeleteFileAsync(path, CancellationToken.None).ConfigureAwait(false);
        }
        catch (SftpPathNotFoundException)
        {
            // Nothing was uploaded yet (e.g. cancelled before the first byte) - nothing to clean up.
        }
        catch (Exception ex) when (IsExpectedSftpFailure(ex))
        {
            logger.Warning($"sftp '{targetName}': could not clean up temporary remote file '{path}': {ex.Message}. Remove it manually.");
        }
    }

    private static string? BuildPublicUrl(SftpSettings settings, TargetContext context, string targetPath)
    {
        if (settings.PublicUrlTemplate is null)
        {
            return null;
        }

        var renderer = TemplateRenderer.ForTarget(
            context.Manifest.Version,
            context.Manifest.Game,
            context.Definition.Name,
            new Dictionary<string, string> { ["remote_path"] = targetPath });

        return renderer.Render(settings.PublicUrlTemplate);
    }

    /// <summary>Reports upload progress to the log every <see cref="ProgressLogThresholdPercent"/>, not per block.</summary>
    private sealed class UploadProgressLogger(long totalBytes, string targetName, IBuildPortLogger logger) : IProgress<UploadFileProgressReport>
    {
        private int _lastLoggedPercent = -1;

        public void Report(UploadFileProgressReport value)
        {
            if (totalBytes <= 0)
            {
                return;
            }

            var percent = (int)((long)value.TotalBytesUploaded * 100 / totalBytes);
            var bucket = percent / ProgressLogThresholdPercent * ProgressLogThresholdPercent;

            var previous = Interlocked.Exchange(ref _lastLoggedPercent, bucket);
            if (bucket > previous)
            {
                logger.Info($"sftp '{targetName}': uploaded {bucket}% ({value.TotalBytesUploaded}/{totalBytes} bytes).");
            }
            else
            {
                // Another thread already advanced (or matched) this bucket first; put the value back
                // so a later, larger bucket from this call is not lost to the race.
                Interlocked.CompareExchange(ref _lastLoggedPercent, previous, bucket);
            }
        }
    }

    /// <summary>Typed, validated view of an "sftp" target's settings.</summary>
    private sealed record SftpSettings
    {
        public required string Host { get; init; }

        public required int Port { get; init; }

        public required string Username { get; init; }

        public SecretRef? PrivateKeyRef { get; init; }

        public SecretRef? PasswordRef { get; init; }

        public SecretRef? PassphraseRef { get; init; }

        public string? HostKeyFingerprint { get; init; }

        public string? RemotePathTemplate { get; init; }

        public string? RemoteDirTemplate { get; init; }

        public string? PublicUrlTemplate { get; init; }

        public static SftpSettings Parse(TargetContext context)
        {
            var definition = context.Definition;
            var settings = new TargetSettings(definition);
            var renderer = TemplateRenderer.ForTarget(context.Manifest.Version, context.Manifest.Game, definition.Name);

            var host = settings.GetRequiredString("host");
            var port = settings.GetInt32("port", 22);
            var username = settings.GetRequiredString("username");

            var privateKeyRef = settings.GetSecretRefOrDefault("private_key");
            var passwordRef = settings.GetSecretRefOrDefault("password");
            if (privateKeyRef is null && passwordRef is null)
            {
                throw new InvalidOperationException(
                    $"Target '{definition.Name}' needs either 'private_key' or 'password' to authenticate. Add " +
                    "one as a secret reference, e.g. \"keystore:buildport/sftp/deploy-key\".");
            }

            if (privateKeyRef is not null && passwordRef is not null)
            {
                throw new InvalidOperationException(
                    $"Target '{definition.Name}' has both 'private_key' and 'password' set. Configure only one " +
                    "authentication method.");
            }

            var passphraseRef = settings.GetSecretRefOrDefault("passphrase");

            var remotePath = settings.GetStringOrDefault("remote_path");
            var remoteDir = settings.GetStringOrDefault("remote_dir");
            if (remotePath is null && remoteDir is null)
            {
                throw new InvalidOperationException(
                    $"Target '{definition.Name}' needs either 'remote_path' (the full destination file path) or " +
                    "'remote_dir' (destination folder; the artifact's own file name is appended) configured.");
            }

            if (remotePath is not null && remoteDir is not null)
            {
                throw new InvalidOperationException(
                    $"Target '{definition.Name}' has both 'remote_path' and 'remote_dir' set. Configure only one - " +
                    "'remote_path' names the destination file directly, 'remote_dir' names its folder.");
            }

            return new SftpSettings
            {
                Host = host,
                Port = port,
                Username = username,
                PrivateKeyRef = privateKeyRef,
                PasswordRef = passwordRef,
                PassphraseRef = passphraseRef,
                HostKeyFingerprint = settings.GetStringOrDefault("host_key_fingerprint"),
                RemotePathTemplate = remotePath is null ? null : renderer.Render(remotePath),
                RemoteDirTemplate = remoteDir is null ? null : renderer.Render(remoteDir),
                PublicUrlTemplate = settings.GetStringOrDefault("public_url_template"),
            };
        }

        public string ResolveTargetPath(string localArtifactPath)
        {
            if (RemotePathTemplate is not null)
            {
                return RemotePathTemplate;
            }

            var fileName = Path.GetFileName(localArtifactPath);
            return CombineRemotePath(RemoteDirTemplate!, fileName);
        }

        public static string RemoteDirectoryOf(string targetPath)
        {
            var lastSlash = targetPath.LastIndexOf('/');
            return lastSlash <= 0 ? "/" : targetPath[..lastSlash];
        }

        public static string CombineRemotePath(string directory, string fileName)
        {
            var trimmed = directory.TrimEnd('/');
            return trimmed.Length == 0 ? $"/{fileName}" : $"{trimmed}/{fileName}";
        }

        /// <summary>
        /// A hidden dotfile name next to the target, so a directory listing of the drop folder
        /// does not show it mid-upload, and it sorts away from the real files it is about to replace.
        /// </summary>
        public static string BuildTempPath(string targetPath)
        {
            var lastSlash = targetPath.LastIndexOf('/');
            var directory = lastSlash <= 0 ? "/" : targetPath[..lastSlash];
            var fileName = targetPath[(lastSlash + 1)..];
            return CombineRemotePath(directory, $".{fileName}.buildport-tmp-{Guid.NewGuid():N}");
        }
    }
}
