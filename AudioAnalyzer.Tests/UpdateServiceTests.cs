using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Net;
using System.Net.Http;
using System.Security.Cryptography;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;
using AudioAnalyzer.Services;
using Xunit;

namespace AudioAnalyzer.Tests;

public class UpdateServiceTests
{
    private const string AppExe = "ToneAndBeatsByHostility.exe";
    private static readonly byte[] ValidExe = "MZ contenido de prueba"u8.ToArray();

    private static string Release(string tag, string? digest = null, params string[] assets) => JsonSerializer.Serialize(new
    {
        tag_name = tag,
        body = "notas",
        html_url = "https://example.test/release",
        published_at = "2026-12-13T00:00:00Z",
        assets = assets.Select(name => new { name, browser_download_url = $"https://example.test/{name}", digest })
    });

    [Fact]
    public void ParseRelease_EligeElEjecutableYNoElInstalador()
    {
        var update = UpdateService.ParseRelease(Release("v1.4.0", "sha256:ABCD", "ToneAndBeats_Setup_v1.4.0.exe", AppExe), "1.3.0");
        Assert.NotNull(update);
        Assert.Equal("1.4.0", update.Version);
        Assert.EndsWith(AppExe, update.DownloadUrl);
        Assert.Equal("ABCD", update.Sha256);
    }

    [Fact]
    public void ParseRelease_SoloInstalador_NoLoOfreceComoReemplazoDeLaApp()
    {
        Assert.Null(UpdateService.ParseRelease(Release("v1.4.0", null, "ToneAndBeats_Setup_v1.4.0.exe"), "1.3.0"));
    }

    [Theory]
    [InlineData("v1.3.0")]
    [InlineData("v1.2.9")]
    [InlineData("beta")]
    public void ParseRelease_VersionNoPosterior_NoOfreceNada(string tag)
    {
        Assert.Null(UpdateService.ParseRelease(Release(tag, null, AppExe), "1.3.0"));
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)] // versiones antiguas de GitHub sin hash
    public async Task Descarga_Correcta_DevuelveElArchivo(bool withDigest)
    {
        var digest = withDigest ? "sha256:" + Convert.ToHexString(SHA256.HashData(ValidExe)).ToLowerInvariant() : null;
        var path = await new UpdateService(new FakeGitHub(digest, ValidExe)).DownloadUpdateAsync(new Progress<double>());
        try { Assert.Equal(ValidExe, File.ReadAllBytes(path)); }
        finally { File.Delete(path); }
    }

    public static IEnumerable<object?[]> BadDownloads()
    {
        yield return new object?[] { "hash distinto", "sha256:" + new string('0', 64), ValidExe };
        yield return new object?[] { "vacío", null, Array.Empty<byte>() };
        yield return new object?[] { "no es un programa", null, "<html>error</html>"u8.ToArray() };
    }

    [Theory]
    [MemberData(nameof(BadDownloads))]
    public async Task Descarga_Danada_SeRechaza(string _, string? digest, byte[] content)
    {
        await Assert.ThrowsAsync<InvalidDataException>(
            () => new UpdateService(new FakeGitHub(digest, content)).DownloadUpdateAsync(new Progress<double>()));
    }

    private class FakeGitHub(string? digest, byte[] content) : HttpMessageHandler, IHttpClientFactory
    {
        public HttpClient CreateClient(string name) => new(this, disposeHandler: false);

        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
            => Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK)
            {
                Content = request.RequestUri!.Host == "api.github.com"
                    ? new StringContent(Release("v99.0.0", digest, AppExe))
                    : new ByteArrayContent(content)
            });
    }
}
