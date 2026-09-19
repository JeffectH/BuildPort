using System.Net;
using System.Text;
using BuildPort.Core.Artifacts;
using BuildPort.Core.Diagnostics;
using BuildPort.Core.Manifest;
using BuildPort.Core.Processes;
using BuildPort.Core.Secrets;
using BuildPort.Core.Targets;
using BuildPort.Core.Tests.Fakes;
using BuildPort.Core.Tools;
using Xunit;

namespace BuildPort.Core.Tests.Targets;

public sealed class YandexDiskTargetTests : IDisposable
{
    private const string ApiBase = "https://cloud-api.yandex.net/v1/disk";
    private const string UploadHost = "https://fake-upload.example/put-here";

    private readonly string _artifactPath;
    private readonly SecretRef _tokenRef = new(SecretRefKind.Environment, "BUILDPORT_TEST_YANDEX_TOKEN");

    public YandexDiskTargetTests()
    {
        _artifactPath = Path.Combine(Path.GetTempPath(), $"buildport-yandex-test-{Guid.NewGuid():N}.zip");
        File.WriteAllText(_artifactPath, new string('x', 128));
    }

    public void Dispose()
    {
        if (File.Exists(_artifactPath))
        {
            File.Delete(_artifactPath);
        }
    }

    [Fact]
    public async Task PublishAsync_SuccessfulUpload_ReturnsSuccessWithNonEmptyDirectLink()
    {
        var handler = new RoutingHttpMessageHandler();
        RegisterSuccessfulUploadFlow(handler);

        var secrets = new FakeSecretResolver();
        secrets.Set(_tokenRef, "secret-token-abc123");

        var context = CreateContext(
            new() { ["token"] = "env:BUILDPORT_TEST_YANDEX_TOKEN", ["remote_path"] = "/BuildPort/TestGame" },
            secrets: secrets);

        var result = await new YandexDiskTarget(new HttpClient(handler)).PublishAsync(context, CancellationToken.None);

        Assert.Equal(TargetStatus.Succeeded, result.Status);
        Assert.False(string.IsNullOrEmpty(result.PublicUrl));
    }

    [Fact]
    public async Task PublishAsync_DryRun_MakesNoHttpRequestsAndReturnsSuccess()
    {
        var handler = new RoutingHttpMessageHandler();

        var context = CreateContext(
            new() { ["token"] = "env:BUILDPORT_TEST_YANDEX_TOKEN", ["remote_path"] = "/BuildPort/TestGame" },
            dryRun: true);

        var result = await new YandexDiskTarget(new HttpClient(handler)).PublishAsync(context, CancellationToken.None);

        Assert.Equal(TargetStatus.Succeeded, result.Status);
        Assert.Empty(handler.Requests);
    }

    [Fact]
    public async Task PreflightAsync_TokenSecretMissing_ReturnsErrorNotException()
    {
        var handler = new RoutingHttpMessageHandler();
        var context = CreateContext(
            new() { ["token"] = "env:BUILDPORT_TEST_YANDEX_TOKEN_MISSING", ["remote_path"] = "/BuildPort" });

        var result = await new YandexDiskTarget(new HttpClient(handler)).PreflightAsync(context, CancellationToken.None);

        Assert.False(result.Succeeded);
        Assert.Contains(result.Errors, e => e.Contains("BUILDPORT_TEST_YANDEX_TOKEN_MISSING"));
        Assert.Empty(handler.Requests);
    }

    [Fact]
    public async Task PreflightAsync_TokenSecretEmpty_ReturnsErrorNotException()
    {
        var handler = new RoutingHttpMessageHandler();
        var secrets = new FakeSecretResolver();
        secrets.Set(_tokenRef, "   ");

        var context = CreateContext(
            new() { ["token"] = "env:BUILDPORT_TEST_YANDEX_TOKEN", ["remote_path"] = "/BuildPort" },
            secrets: secrets);

        var result = await new YandexDiskTarget(new HttpClient(handler)).PreflightAsync(context, CancellationToken.None);

        Assert.False(result.Succeeded);
        Assert.Empty(handler.Requests);
    }

    [Fact]
    public async Task PreflightAsync_ApiReturnsUnauthorized_FailsWithMessageContainingStatusCode()
    {
        var handler = new RoutingHttpMessageHandler();
        handler.On(
            HttpMethod.Get,
            url => url.StartsWith($"{ApiBase}/?fields=", StringComparison.Ordinal),
            _ => JsonResponse(HttpStatusCode.Unauthorized, """{"error":"UnauthorizedError","description":"Invalid OAuth token"}"""));

        var secrets = new FakeSecretResolver();
        secrets.Set(_tokenRef, "bad-token");

        var context = CreateContext(
            new() { ["token"] = "env:BUILDPORT_TEST_YANDEX_TOKEN", ["remote_path"] = "/BuildPort" },
            secrets: secrets);

        var result = await new YandexDiskTarget(new HttpClient(handler)).PreflightAsync(context, CancellationToken.None);

        Assert.False(result.Succeeded);
        Assert.Contains(result.Errors, e => e.Contains("401", StringComparison.Ordinal));
    }

    [Fact]
    public async Task PublishAsync_ApiReturnsInsufficientStorage_FailsWithMessageContainingStatusCode()
    {
        var handler = new RoutingHttpMessageHandler();
        handler.On(
            HttpMethod.Put,
            url => url.StartsWith($"{ApiBase}/resources?path=", StringComparison.Ordinal),
            _ => JsonResponse(
                HttpStatusCode.InsufficientStorage,
                """{"error":"DiskSpaceExhaustedError","description":"No space left on the disk"}"""));

        var secrets = new FakeSecretResolver();
        secrets.Set(_tokenRef, "secret-token-abc123");

        var context = CreateContext(
            new() { ["token"] = "env:BUILDPORT_TEST_YANDEX_TOKEN", ["remote_path"] = "/BuildPort" },
            secrets: secrets);

        var result = await new YandexDiskTarget(new HttpClient(handler)).PublishAsync(context, CancellationToken.None);

        Assert.Equal(TargetStatus.Failed, result.Status);
        Assert.Contains("507", result.Message);
    }

    [Fact]
    public async Task PublishAsync_TokenNeverAppearsInLog()
    {
        var handler = new RoutingHttpMessageHandler();
        RegisterSuccessfulUploadFlow(handler);

        const string token = "s3cr3t-yandex-token-value";
        var secrets = new FakeSecretResolver();
        secrets.Set(_tokenRef, token);

        var redactor = new SecretRedactor();
        redactor.Register(token);
        var logger = new RecordingLogger(redactor);

        var context = CreateContext(
            new() { ["token"] = "env:BUILDPORT_TEST_YANDEX_TOKEN", ["remote_path"] = "/BuildPort/TestGame" },
            secrets: secrets,
            logger: logger);

        var result = await new YandexDiskTarget(new HttpClient(handler)).PublishAsync(context, CancellationToken.None);

        Assert.Equal(TargetStatus.Succeeded, result.Status);
        Assert.DoesNotContain(token, logger.AllText, StringComparison.Ordinal);
        Assert.False(redactor.ContainsSecret(logger.AllText));
    }

    [Fact]
    public async Task PublishAsync_NestedRemoteDirectory_CreatesEachSegmentSeparately()
    {
        var handler = new RoutingHttpMessageHandler();
        RegisterSuccessfulUploadFlow(handler);

        var secrets = new FakeSecretResolver();
        secrets.Set(_tokenRef, "secret-token-abc123");

        var context = CreateContext(
            new() { ["token"] = "env:BUILDPORT_TEST_YANDEX_TOKEN", ["remote_path"] = "/A/B/C" },
            secrets: secrets);

        var result = await new YandexDiskTarget(new HttpClient(handler)).PublishAsync(context, CancellationToken.None);

        Assert.Equal(TargetStatus.Succeeded, result.Status);

        var folderRequests = handler.Requests
            .Where(r => r.Method == HttpMethod.Put && r.Url.StartsWith($"{ApiBase}/resources?path=", StringComparison.Ordinal))
            .Select(r => r.Url)
            .ToList();

        Assert.Equal(
            [
                $"{ApiBase}/resources?path={Uri.EscapeDataString("/A")}",
                $"{ApiBase}/resources?path={Uri.EscapeDataString("/A/B")}",
                $"{ApiBase}/resources?path={Uri.EscapeDataString("/A/B/C")}",
            ],
            folderRequests);
    }

    [Fact]
    public async Task PublishAsync_PublishDisabled_NeverRequestsPublicLink()
    {
        var handler = new RoutingHttpMessageHandler();
        RegisterSuccessfulUploadFlow(handler);

        var secrets = new FakeSecretResolver();
        secrets.Set(_tokenRef, "secret-token-abc123");

        var context = CreateContext(
            new()
            {
                ["token"] = "env:BUILDPORT_TEST_YANDEX_TOKEN",
                ["remote_path"] = "/BuildPort/TestGame",
                ["publish"] = "false",
            },
            secrets: secrets);

        var result = await new YandexDiskTarget(new HttpClient(handler)).PublishAsync(context, CancellationToken.None);

        Assert.Equal(TargetStatus.Succeeded, result.Status);
        Assert.Null(result.PublicUrl);
        Assert.DoesNotContain(
            handler.Requests,
            r => r.Url.StartsWith($"{ApiBase}/resources/publish", StringComparison.Ordinal)
                 || r.Url.StartsWith($"{ApiBase}/public/resources/download", StringComparison.Ordinal)
                 || r.Url.Contains("public_key", StringComparison.Ordinal));
    }

    /// <summary>Wires every endpoint a full upload-then-publish run touches, in the order it touches them.</summary>
    private static void RegisterSuccessfulUploadFlow(RoutingHttpMessageHandler handler)
    {
        handler.On(
            HttpMethod.Put,
            url => url.StartsWith($"{ApiBase}/resources?path=", StringComparison.Ordinal),
            _ => new HttpResponseMessage(HttpStatusCode.Created));

        handler.On(
            HttpMethod.Get,
            url => url.StartsWith($"{ApiBase}/resources/upload?path=", StringComparison.Ordinal),
            _ => JsonResponse(HttpStatusCode.Created, $$"""{"href":"{{UploadHost}}","method":"PUT","templated":false}"""));

        handler.On(
            HttpMethod.Put,
            url => url.StartsWith(UploadHost, StringComparison.Ordinal),
            _ => new HttpResponseMessage(HttpStatusCode.Created));

        handler.On(
            HttpMethod.Put,
            url => url.StartsWith($"{ApiBase}/resources/publish?path=", StringComparison.Ordinal),
            _ => new HttpResponseMessage(HttpStatusCode.OK));

        handler.On(
            HttpMethod.Get,
            url => url.StartsWith($"{ApiBase}/resources?path=", StringComparison.Ordinal) && url.Contains("public_key", StringComparison.Ordinal),
            _ => JsonResponse(
                HttpStatusCode.OK,
                """{"public_key":"pubkey123","public_url":"https://disk.yandex.ru/d/pubkey123"}"""));

        handler.On(
            HttpMethod.Get,
            url => url.StartsWith($"{ApiBase}/public/resources/download?public_key=", StringComparison.Ordinal),
            _ => JsonResponse(
                HttpStatusCode.OK,
                """{"href":"https://downloader.disk.yandex.ru/direct-link","method":"GET","templated":false}"""));
    }

    private static HttpResponseMessage JsonResponse(HttpStatusCode statusCode, string json)
        => new(statusCode) { Content = new StringContent(json, Encoding.UTF8, "application/json") };

    private TargetContext CreateContext(
        Dictionary<string, object?> settings,
        RecordingLogger? logger = null,
        bool dryRun = false,
        FakeSecretResolver? secrets = null)
    {
        var manifest = new ReleaseManifest
        {
            Version = "1.2.3",
            Game = "TestGame",
            Artifacts = new Dictionary<string, ArtifactDefinition>(),
            Targets = [],
        };

        var definition = new TargetDefinition { Type = "yandex-disk", Name = "yandex-target", Settings = settings };

        var artifact = new ResolvedArtifact
        {
            Name = "release-zip",
            Kind = ArtifactKind.Zip,
            Path = _artifactPath,
            SizeBytes = new FileInfo(_artifactPath).Length,
        };

        return new TargetContext
        {
            Manifest = manifest,
            Definition = definition,
            Artifact = artifact,
            Secrets = secrets ?? new FakeSecretResolver(),
            Processes = new NullProcessRunner(),
            Tools = new NullToolProvider(),
            Logger = logger ?? new RecordingLogger(),
            WorkDirectory = Path.GetTempPath(),
            DryRun = dryRun,
            PublishedUrls = new Dictionary<string, string>(),
        };
    }

    private sealed class NullToolProvider : IToolProvider
    {
        public Task<string> GetToolPathAsync(string toolId, CancellationToken cancellationToken)
            => throw new NotSupportedException("YandexDiskTarget does not use IToolProvider.");

        public Task<bool> IsInstalledAsync(string toolId, CancellationToken cancellationToken)
            => throw new NotSupportedException("YandexDiskTarget does not use IToolProvider.");
    }

    private sealed class NullProcessRunner : IProcessRunner
    {
        public Task<ProcessResult> RunAsync(
            ProcessSpec spec, Func<string, CancellationToken, Task<string?>>? onLine, CancellationToken cancellationToken)
            => throw new NotSupportedException("YandexDiskTarget does not use IProcessRunner.");
    }

    /// <summary>
    /// Routes requests by method and URL predicate, in registration order, and records every
    /// request that came through it. The shared FakeHttpMessageHandler only serves canned bytes
    /// keyed by exact URL and can't distinguish GET from PUT or report per-request status codes,
    /// both of which the Yandex.Disk target's multi-call flow needs.
    /// </summary>
    private sealed class RoutingHttpMessageHandler : HttpMessageHandler
    {
        private readonly List<(HttpMethod Method, Func<string, bool> Predicate, Func<HttpRequestMessage, HttpResponseMessage> Respond)> _routes = [];

        public List<(HttpMethod Method, string Url)> Requests { get; } = [];

        public void On(HttpMethod method, Func<string, bool> urlPredicate, Func<HttpRequestMessage, HttpResponseMessage> respond)
            => _routes.Add((method, urlPredicate, respond));

        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            var url = request.RequestUri!.ToString();
            Requests.Add((request.Method, url));

            foreach (var (method, predicate, respond) in _routes)
            {
                if (request.Method == method && predicate(url))
                {
                    return Task.FromResult(respond(request));
                }
            }

            throw new InvalidOperationException($"No fake route configured for {request.Method} {url}.");
        }
    }
}
