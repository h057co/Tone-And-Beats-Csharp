using System;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Net.Http;
using System.Net.Http.Headers;
using System.Reflection;
using System.Security.Cryptography;
using System.Text.Json;
using System.Threading.Tasks;
using AudioAnalyzer.Interfaces;
using AudioAnalyzer.Models;

namespace AudioAnalyzer.Services
{
    public class UpdateService : IUpdateService
    {
        private const string RepoOwner = "h057co";
        private const string RepoName = "Tone-And-Beats-Csharp";
        private const string ExecutableName = "ToneAndBeatsByHostility.exe";
        private const string GitHubApiUrl = $"https://api.github.com/repos/{RepoOwner}/{RepoName}/releases/latest";
        
        private readonly HttpClient _httpClient;

        public UpdateService(IHttpClientFactory? httpClientFactory = null)
        {
            _httpClient = httpClientFactory?.CreateClient("GitHubUpdates") ?? new HttpClient();
            var version = Assembly.GetExecutingAssembly().GetName().Version?.ToString(3) ?? "1.3.0";
            if (!_httpClient.DefaultRequestHeaders.UserAgent.Any())
            {
                _httpClient.DefaultRequestHeaders.UserAgent.Add(new ProductInfoHeaderValue("ToneAndBeats", version));
            }
        }

        public async Task<UpdateInfo?> CheckForUpdatesAsync()
        {
            try
            {
                var response = await _httpClient.GetStringAsync(GitHubApiUrl);
                return ParseRelease(response, Assembly.GetExecutingAssembly().GetName().Version?.ToString(3));
            }
            catch (Exception ex)
            {
                Debug.WriteLine($"Update check failed: {ex.Message}");
            }

            return null;
        }

        public static UpdateInfo? ParseRelease(string json, string? currentVersion)
        {
            using var doc = JsonDocument.Parse(json);
            var root = doc.RootElement;

            var tagName = root.GetProperty("tag_name").GetString()?.TrimStart('v');
            if (string.IsNullOrEmpty(tagName) || !IsNewerVersion(tagName, currentVersion)) return null;

            // Solo el ejecutable suelto: un instalador no puede sustituir al archivo de la app
            var exeAsset = root.GetProperty("assets").EnumerateArray().FirstOrDefault(a =>
                string.Equals(a.GetProperty("name").GetString(), ExecutableName, StringComparison.OrdinalIgnoreCase));
            if (exeAsset.ValueKind == JsonValueKind.Undefined)
            {
                LoggerService.Log($"UpdateService - La versión {tagName} no incluye {ExecutableName}");
                return null;
            }

            // GitHub publica el hash como "sha256:..." (las versiones antiguas no lo tienen)
            var digest = exeAsset.TryGetProperty("digest", out var d) ? d.GetString() : null;

            return new UpdateInfo(
                Version: tagName,
                ReleaseNotes: root.GetProperty("body").GetString() ?? "",
                DownloadUrl: exeAsset.GetProperty("browser_download_url").GetString() ?? "",
                HtmlUrl: root.GetProperty("html_url").GetString() ?? "",
                PublishedAt: root.GetProperty("published_at").GetDateTime(),
                Sha256: digest?.StartsWith("sha256:", StringComparison.OrdinalIgnoreCase) == true ? digest[7..] : null
            );
        }

        public async Task<string> DownloadUpdateAsync(IProgress<double> progress)
        {
            var updateInfo = await CheckForUpdatesAsync();
            if (updateInfo == null) throw new InvalidOperationException("No update available to download.");

            var tempFilePath = Path.Combine(Path.GetTempPath(), $"ToneAndBeats_Update_{updateInfo.Version}_{Guid.NewGuid():N}.exe");

            try
            {
                using (var response = await _httpClient.GetAsync(updateInfo.DownloadUrl, HttpCompletionOption.ResponseHeadersRead))
                {
                    response.EnsureSuccessStatusCode();

                    var totalBytes = response.Content.Headers.ContentLength ?? -1L;
                    using var contentStream = await response.Content.ReadAsStreamAsync();
                    using var fileStream = new FileStream(tempFilePath, FileMode.Create, FileAccess.Write, FileShare.None, 8192, true);

                    var buffer = new byte[81920];
                    var totalRead = 0L;
                    int read;

                    while ((read = await contentStream.ReadAsync(buffer, 0, buffer.Length)) > 0)
                    {
                        await fileStream.WriteAsync(buffer, 0, read);
                        totalRead += read;

                        if (totalBytes > 0)
                        {
                            progress.Report((double)totalRead / totalBytes * 100);
                        }
                    }
                }

                await Task.Run(() => ValidateDownload(tempFilePath, updateInfo.Sha256));
                return tempFilePath;
            }
            catch
            {
                try { File.Delete(tempFilePath); } catch (IOException) { }
                throw;
            }
        }

        private static void ValidateDownload(string path, string? expectedSha256)
        {
            using (var stream = File.OpenRead(path))
            {
                if (stream.ReadByte() != 'M' || stream.ReadByte() != 'Z')
                    throw new InvalidDataException("La descarga está vacía o no es un programa de Windows.");
            }

            if (expectedSha256 != null && !string.Equals(ComputeSha256(path), expectedSha256, StringComparison.OrdinalIgnoreCase))
                throw new InvalidDataException("La descarga no coincide con la publicada en GitHub.");
        }

        private static string ComputeSha256(string path)
        {
            using var stream = File.OpenRead(path);
            return Convert.ToHexString(SHA256.HashData(stream));
        }

        public void ApplyUpdateAndRestart(string downloadedFilePath)
        {
            var currentExe = Environment.ProcessPath ?? throw new InvalidOperationException("No se encontró el ejecutable de la aplicación.");
            var dataDir = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "ToneAndBeats");
            Directory.CreateDirectory(dataDir);

            // Solo se piden permisos de administrador si la carpeta de la app los necesita (p. ej. Archivos de programa)
            var elevated = !UpdateInstaller.CanWriteTo(Path.GetDirectoryName(currentExe)!);

            var scriptPath = Path.Combine(Path.GetTempPath(), $"ToneAndBeats_Update_{Guid.NewGuid():N}.ps1");
            UpdateInstaller.WriteScript(scriptPath, UpdateInstaller.BuildScript(new UpdateInstallPlan(
                Environment.ProcessId, downloadedFilePath, currentExe, ComputeSha256(downloadedFilePath),
                Path.Combine(dataDir, "update.log"), elevated)));

            LoggerService.Log($"UpdateService - Instalando {downloadedFilePath} (administrador: {elevated})");

            // Si el usuario rechaza el permiso, Start lanza una excepción y la app sigue abierta
            Process.Start(new ProcessStartInfo
            {
                FileName = "powershell.exe",
                Arguments = $"-NoProfile -ExecutionPolicy Bypass -WindowStyle Hidden -File \"{scriptPath}\"",
                UseShellExecute = true,
                Verb = elevated ? "runas" : "",
                WindowStyle = ProcessWindowStyle.Hidden
            });

            Environment.Exit(0);
        }

        private static bool IsNewerVersion(string latestVersion, string? currentVersion)
        {
            if (string.IsNullOrEmpty(currentVersion)) return true;
            if (Version.TryParse(latestVersion, out var latest) && Version.TryParse(currentVersion, out var current))
            {
                return latest > current;
            }
            return false;
        }
    }
}
