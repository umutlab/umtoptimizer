using System.IO;
using System.Net;
using System.Net.Http;
using System.Text;
using UMToptimizer.Core;
using Xunit;

namespace UMToptimizer.Tests;

public sealed class UpdateTests
{
    private const string Page = "https://github.com/umutlab/umtoptimizer/releases/tag/v4.3.0";

    private static string Release(string tag = "v4.3.0", string url = Page, bool draft = false, bool prerelease = false) =>
        $$"""{"tag_name":"{{tag}}","html_url":"{{url}}","draft":{{(draft ? "true" : "false")}},"prerelease":{{(prerelease ? "true" : "false")}},"name":"x"}""";

    [Fact]
    public void Parse_ReadsVersionAndReleasePage()
    {
        var r = Updates.Parse(Release())!;
        Assert.Equal(new Version(4, 3, 0), r.Version);
        Assert.Equal(new Uri(Page), r.Page);
    }

    [Theory]
    [InlineData("https://evil.example/umutlab/umtoptimizer/releases/tag/v4.3.0")]
    [InlineData("http://github.com/umutlab/umtoptimizer/releases/tag/v4.3.0")]
    [InlineData("https://github.com/baskasi/umtoptimizer/releases/tag/v4.3.0")]
    [InlineData("https://github.com.evil.example/umutlab/umtoptimizer/releases/tag/v4.3.0")]
    [InlineData("javascript:alert(1)")]
    public void Parse_RejectsPagesOutsideTheProjectReleases(string url) => Assert.Null(Updates.Parse(Release(url: url)));

    [Theory]
    [InlineData("4.3")]
    [InlineData("v4.3.0-beta")]
    [InlineData("latest")]
    [InlineData("v4.3.0\nx")]
    [InlineData("v\u0664.\u0663.\u0660")]
    public void Parse_RejectsMalformedTags(string tag) => Assert.Null(Updates.Parse(Release(tag: tag.Replace("\n", "\\n"))));

    [Fact]
    public void Parse_IgnoresDraftsAndPrereleases()
    {
        Assert.Null(Updates.Parse(Release(draft: true)));
        Assert.Null(Updates.Parse(Release(prerelease: true)));
    }

    [Theory]
    [InlineData("{")]
    [InlineData("[]")]
    [InlineData("{}")]
    public void Parse_ReturnsNull_ForBrokenJson(string json) => Assert.Null(Updates.Parse(json));

    [Theory]
    [InlineData("4.3.0", "4.2.0", null, true)]
    [InlineData("4.2.0", "4.2.0", null, false)]
    [InlineData("4.1.9", "4.2.0", null, false)]
    [InlineData("4.10.0", "4.9.0", null, true)]
    [InlineData("4.3.0", "4.2.0", "4.3.0", false)]
    [InlineData("4.4.0", "4.2.0", "4.3.0", true)]
    public void ShouldOffer_ComparesVersionsNumerically_AndHonoursSkip(string latest, string current, string? skipped, bool expected) =>
        Assert.Equal(expected, Updates.ShouldOffer(new ReleaseInfo(Version.Parse(latest), new Uri(Page)), Version.Parse(current), skipped));

    [Fact]
    public void Current_IsTheThreePartAppVersion() => Assert.Equal(3, Updates.Current.ToString().Split('.').Length);

    [Fact]
    public async Task LatestAsync_SendsUserAgent_AndParsesTheReply()
    {
        var handler = new Stub(HttpStatusCode.OK, Release());
        var r = await Updates.LatestAsync(handler);
        Assert.Equal(new Version(4, 3, 0), r!.Version);
        Assert.Equal(Updates.LatestUrl, handler.Seen!.RequestUri!.ToString());
        Assert.Contains("UMToptimizer", handler.Seen.Headers.UserAgent.ToString());
    }

    [Fact]
    public async Task LatestAsync_NoReleaseYet_ReturnsNull() => Assert.Null(await Updates.LatestAsync(new Stub(HttpStatusCode.NotFound, "{}")));

    [Fact]
    public async Task LatestAsync_ServerError_IsAUserError() =>
        await Assert.ThrowsAsync<UserException>(() => Updates.LatestAsync(new Stub(HttpStatusCode.InternalServerError, "")));

    [Fact]
    public async Task LatestAsync_NetworkFailure_IsAUserError() =>
        await Assert.ThrowsAsync<UserException>(() => Updates.LatestAsync(new Stub(new HttpRequestException("yok"))));

    [Fact]
    public async Task LatestAsync_ConnectionDropsMidBody_IsAUserError() =>
        await Assert.ThrowsAsync<UserException>(() => Updates.LatestAsync(new BrokenBody()));

    private sealed class BrokenBody : HttpMessageHandler
    {
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken ct) =>
            Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK) { Content = new StreamContent(new Broken()), RequestMessage = request });

        private sealed class Broken : MemoryStream
        {
            public override ValueTask<int> ReadAsync(Memory<byte> buffer, CancellationToken ct) => throw new IOException("bağlantı koptu");
            public override Task<int> ReadAsync(byte[] buffer, int offset, int count, CancellationToken ct) => throw new IOException("bağlantı koptu");
        }
    }

    [Fact]
    public async Task LatestAsync_StalledBody_TimesOutAsAUserError()
    {
        var clock = System.Diagnostics.Stopwatch.StartNew();
        await Assert.ThrowsAsync<UserException>(() => Updates.LatestAsync(new StallingBody(), timeout: TimeSpan.FromMilliseconds(500)));
        Assert.True(clock.Elapsed < TimeSpan.FromSeconds(10), clock.Elapsed.ToString());
    }

    [Fact]
    public async Task LatestAsync_OversizedChunkedReply_IsRejected() =>
        await Assert.ThrowsAsync<UserException>(() => Updates.LatestAsync(new Stub(HttpStatusCode.OK, Release() + new string(' ', 2 * 1024 * 1024), chunked: true)));

    private sealed class StallingBody : HttpMessageHandler
    {
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken ct) =>
            Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK) { Content = new StreamContent(new Stall()), RequestMessage = request });

        private sealed class Stall : Stream
        {
            public override async ValueTask<int> ReadAsync(Memory<byte> buffer, CancellationToken ct) { await Task.Delay(Timeout.Infinite, ct); return 0; }
            public override Task<int> ReadAsync(byte[] buffer, int offset, int count, CancellationToken ct) => ReadAsync(buffer.AsMemory(offset, count), ct).AsTask();
            public override int Read(byte[] buffer, int offset, int count) => throw new NotSupportedException();
            public override bool CanRead => true;
            public override bool CanSeek => false;
            public override bool CanWrite => false;
            public override long Length => throw new NotSupportedException();
            public override long Position { get => 0; set => throw new NotSupportedException(); }
            public override void Flush() { }
            public override long Seek(long offset, SeekOrigin origin) => throw new NotSupportedException();
            public override void SetLength(long value) => throw new NotSupportedException();
            public override void Write(byte[] buffer, int offset, int count) => throw new NotSupportedException();
        }
    }

    [Fact]
    public void Settings_RoundTrip_AndDefaultToAutomaticChecks()
    {
        var file = Path.Combine(AppPaths.Root, "ayar-" + Guid.NewGuid().ToString("N") + ".json");
        Assert.True(AppSettings.Load(file).AutoCheckUpdates);
        AppSettings.Save(file, new AppSettings { AutoCheckUpdates = false, SkippedVersion = "4.3.0" });
        var back = AppSettings.Load(file);
        Assert.False(back.AutoCheckUpdates);
        Assert.Equal("4.3.0", back.SkippedVersion);
    }

    private sealed class Stub : HttpMessageHandler
    {
        private readonly HttpStatusCode _status;
        private readonly string _body = "";
        private readonly Exception? _error;
        private readonly bool _chunked;
        public HttpRequestMessage? Seen;

        public Stub(HttpStatusCode status, string body, bool chunked = false) { _status = status; _body = body; _chunked = chunked; }
        public Stub(Exception error) => _error = error;

        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken ct)
        {
            Seen = request;
            if (_error is not null) throw _error;
            HttpContent content = _chunked ? new StreamContent(new MemoryStream(Encoding.UTF8.GetBytes(_body))) : new StringContent(_body, Encoding.UTF8, "application/json");
            if (_chunked) content.Headers.ContentLength = null; // uzunluğu bildirilmeyen (chunked) yanıt
            return Task.FromResult(new HttpResponseMessage(_status) { Content = content, RequestMessage = request });
        }
    }
}
