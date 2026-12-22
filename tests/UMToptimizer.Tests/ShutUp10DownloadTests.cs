using System.IO;
using System.Net;
using System.Net.Http;
using UMToptimizer.Core;
using Xunit;

namespace UMToptimizer.Tests;

public sealed class ShutUp10DownloadTests
{
    // O&O 14.12.2026'da 75,8 MB'lık bir sürüm yayımladı; eski 32 MB sınırı her indirmeyi "internet yok" diye reddediyordu.
    private const long RealisticSize = 76L * 1024 * 1024;

    [Fact]
    public async Task CurrentSizedRelease_IsDownloadedCompletely()
    {
        var dir = Directory.CreateTempSubdirectory("umt-oosu-").FullName;
        try
        {
            var file = Path.Combine(dir, "OOSU10.exe");
            var reports = new List<double>();
            await ShutUp10.DownloadToAsync(file, new InlineProgress(reports.Add), default, new Serve(RealisticSize, declare: true));
            Assert.Equal(RealisticSize, new FileInfo(file).Length);
            Assert.Equal(1, reports[^1], 3);
        }
        finally { Directory.Delete(dir, true); }
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task OversizedFile_IsReportedAsTooLarge_NotAsAConnectionProblem(bool declare)
    {
        var dir = Directory.CreateTempSubdirectory("umt-oosu-").FullName;
        try
        {
            var e = await Assert.ThrowsAsync<UserException>(() =>
                ShutUp10.DownloadAsync(null, null, default, new Serve(ShutUp10.MaxBytes + 1, declare), Path.Combine(dir, "OOSU10.exe")));
            Assert.Contains("beklenenden büyük", e.Message);
            Assert.DoesNotContain("İnternet", e.Message);
            Assert.Empty(Directory.EnumerateFiles(dir, ".OOSU10-*"));
        }
        finally { Directory.Delete(dir, true); }
    }

    [Fact]
    public async Task AdbDownload_StallsOut_AndReportsOversizeSeparately()
    {
        var dir = Directory.CreateTempSubdirectory("umt-adb-").FullName;
        try
        {
            var zip = Path.Combine(dir, "p.zip");
            var run = Adb.DownloadAsync(zip, null, default, new Stall(), TimeSpan.FromMilliseconds(300));
            Assert.Same(run, await Task.WhenAny(run, Task.Delay(TimeSpan.FromSeconds(15))));
            Assert.Contains("İnternet bağlantını", (await Assert.ThrowsAsync<UserException>(() => run)).Message);
            var big = await Assert.ThrowsAsync<UserException>(() => Adb.DownloadAsync(zip, null, default, new Serve(201L * 1024 * 1024, declare: false)));
            Assert.Contains("beklenenden büyük", big.Message);
        }
        finally { Directory.Delete(dir, true); }
    }

    [Fact]
    public async Task StalledDownload_StopsInsteadOfHangingForever()
    {
        var dir = Directory.CreateTempSubdirectory("umt-oosu-").FullName;
        try
        {
            var run = ShutUp10.DownloadAsync(null, null, default, new Stall(), Path.Combine(dir, "OOSU10.exe"), TimeSpan.FromMilliseconds(300));
            var first = await Task.WhenAny(run, Task.Delay(TimeSpan.FromSeconds(15)));
            Assert.Same(run, first);
            var e = await Assert.ThrowsAsync<UserException>(() => run);
            Assert.Contains("İnternet bağlantını", e.Message);
        }
        finally { Directory.Delete(dir, true); }
    }

    [Fact]
    public async Task NetworkFailure_StillSaysCheckTheConnection()
    {
        var dir = Directory.CreateTempSubdirectory("umt-oosu-").FullName;
        try
        {
            var e = await Assert.ThrowsAsync<UserException>(() =>
                ShutUp10.DownloadAsync(null, null, default, new Fail(), Path.Combine(dir, "OOSU10.exe")));
            Assert.Contains("İnternet bağlantını", e.Message);
        }
        finally { Directory.Delete(dir, true); }
    }

    /// <summary>
    /// Gerçek ağ üzerinden uçtan uca elle doğrulama: UMT_REAL_DOWNLOAD=1 ise uygulamanın indirme kodu resmî adresten
    /// indirir ve imzayı doğrular (program çalıştırılmaz). Ayarlı değilse hiçbir şey yapmaz; CI ağa bağımlı olmaz.
    /// </summary>
    [Fact]
    public async Task RealDownload_FromTheOfficialAddress_IsAcceptedAndVerified()
    {
        if (Environment.GetEnvironmentVariable("UMT_REAL_DOWNLOAD") != "1") return;
        var dir = Directory.CreateTempSubdirectory("umt-oosu-real-").FullName;
        try
        {
            var log = new List<string>();
            var exe = await ShutUp10.DownloadAsync(null, log.Add, default, null, Path.Combine(dir, "OOSU10.exe"));
            Assert.True(new FileInfo(exe).Length > 32L * 1024 * 1024);
            Assert.Contains(log, l => l.Contains("İmza doğrulandı"));
        }
        finally { Directory.Delete(dir, true); }
    }

    /// <summary>
    /// Gerçek dosyayla elle doğrulama: UMT_OOSU10_FILE ortam değişkeni indirilmiş OOSU10.exe'yi gösterirse imzası
    /// uygulamanın kendi denetimiyle (makine kök deposu dahil) doğrulanır. Ayarlı değilse hiçbir şey yapmaz.
    /// </summary>
    [Fact]
    public void RealDownloadedFile_PassesTheAppsOwnSignatureCheck()
    {
        var file = Environment.GetEnvironmentVariable("UMT_OOSU10_FILE");
        if (string.IsNullOrEmpty(file)) return;
        Assert.True(Authenticode.IsSignedBy(file, ShutUp10.Publisher));
    }

    private sealed class InlineProgress(Action<double> report) : IProgress<double>
    {
        public void Report(double value) => report(value);
    }

    private sealed class Serve(long size, bool declare) : HttpMessageHandler
    {
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken ct)
        {
            var content = new StreamContent(new Zeros(size));
            if (declare) content.Headers.ContentLength = size;
            return Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK) { Content = content, RequestMessage = request });
        }
    }

    /// <summary>Başlıkları ve ilk baytları gönderip sonra hiç yanıt vermeyen sunucu.</summary>
    private sealed class Stall : HttpMessageHandler
    {
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken ct)
        {
            var content = new StreamContent(new StallingStream());
            content.Headers.ContentLength = 1024 * 1024;
            return Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK) { Content = content, RequestMessage = request });
        }

        private sealed class StallingStream : MemoryStream
        {
            private bool _sent;
            public override async ValueTask<int> ReadAsync(Memory<byte> buffer, CancellationToken ct)
            {
                if (!_sent) { _sent = true; return 16; }
                await Task.Delay(Timeout.Infinite, ct);
                return 0;
            }
            public override Task<int> ReadAsync(byte[] buffer, int offset, int count, CancellationToken ct) =>
                ReadAsync(buffer.AsMemory(offset, count), ct).AsTask();
        }
    }

    private sealed class Fail : HttpMessageHandler
    {
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken ct) =>
            throw new HttpRequestException("bağlantı yok");
    }

    /// <summary>Belleğe almadan istenen uzunlukta sıfır üreten akış; uzunluğu bildirilmez (parçalı yanıt gibi).</summary>
    private sealed class Zeros(long size) : Stream
    {
        private long _left = size;
        public override bool CanRead => true;
        public override bool CanSeek => false;
        public override bool CanWrite => false;
        public override long Length => throw new NotSupportedException();
        public override long Position { get => throw new NotSupportedException(); set => throw new NotSupportedException(); }
        public override void Flush() { }
        public override int Read(byte[] buffer, int offset, int count)
        {
            var n = (int)Math.Min(count, _left);
            Array.Clear(buffer, offset, n);
            _left -= n;
            return n;
        }
        public override long Seek(long offset, SeekOrigin origin) => throw new NotSupportedException();
        public override void SetLength(long value) => throw new NotSupportedException();
        public override void Write(byte[] buffer, int offset, int count) => throw new NotSupportedException();
    }
}
