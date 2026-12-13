using System;
using System.Diagnostics;
using System.IO;
using System.Security.Cryptography;
using System.Threading.Tasks;
using AudioAnalyzer.Services;
using Xunit;

namespace AudioAnalyzer.Tests;

/// <summary>
/// Ejecutan el script real con PowerShell, sobre programas de consola inofensivos copiados a una carpeta temporal.
/// </summary>
public class UpdateInstallerTests : IDisposable
{
    // Espacios, tilde y apóstrofo: los tres casos que rompen un script mal entrecomillado
    private readonly string _dir = Directory.CreateDirectory(
        Path.Combine(Path.GetTempPath(), $"Tone And Beats d'épica {Guid.NewGuid():N}")).FullName;
    private readonly string _target, _source, _log;
    private readonly byte[] _oldExe = File.ReadAllBytes(Path.Combine(Environment.SystemDirectory, "hostname.exe"));
    private readonly byte[] _newExe = File.ReadAllBytes(Path.Combine(Environment.SystemDirectory, "whoami.exe"));

    public UpdateInstallerTests()
    {
        _target = Path.Combine(_dir, "App.exe");
        _source = Path.Combine(_dir, "descarga.exe");
        _log = Path.Combine(_dir, "update.log");
        File.WriteAllBytes(_target, _oldExe);
        File.WriteAllBytes(_source, _newExe);
    }

    public void Dispose()
    {
        try { Directory.Delete(_dir, recursive: true); } catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { }
    }

    private Process StartScript(int appPid, string? sha256 = null, int timeoutSeconds = 20)
    {
        sha256 ??= Convert.ToHexString(SHA256.HashData(File.ReadAllBytes(_source)));
        var script = Path.Combine(_dir, "instalar.ps1");
        UpdateInstaller.WriteScript(script, UpdateInstaller.BuildScript(
            new UpdateInstallPlan(appPid, _source, _target, sha256, _log, Elevated: false, timeoutSeconds)));
        return Process.Start(new ProcessStartInfo("powershell.exe",
            $"-NoProfile -ExecutionPolicy Bypass -File \"{script}\"") { UseShellExecute = false, CreateNoWindow = true })!;
    }

    private static Process StartFakeApp(int seconds) => Process.Start(
        new ProcessStartInfo("ping.exe", $"-n {seconds + 1} 127.0.0.1") { UseShellExecute = false, CreateNoWindow = true })!;

    private async Task FinishAsync(Process script)
    {
        using (script)
        {
            var finished = await Task.Run(() => script.WaitForExit(30000));
            if (!finished) script.Kill(entireProcessTree: true);
            Assert.True(finished, "el script se quedó colgado");
        }
    }

    private string Log => File.Exists(_log) ? File.ReadAllText(_log) : "(sin registro)";

    [Fact]
    public async Task EsperaACerrarLaApp_ReemplazaYAbreLaNueva()
    {
        using var app = StartFakeApp(3);
        var script = StartScript(app.Id);
        await Task.Delay(1500);
        Assert.False(app.HasExited);
        Assert.Equal(_oldExe, File.ReadAllBytes(_target)); // no toca nada mientras la app sigue abierta

        await FinishAsync(script);
        Assert.Equal(_newExe, File.ReadAllBytes(_target));
        Assert.Equal(_oldExe, File.ReadAllBytes(_target + ".bak"));
        Assert.False(File.Exists(_source));
        Assert.Contains("Nueva versión iniciada", Log);
    }

    [Fact]
    public async Task EjecutableBloqueadoUnMomento_Reintenta()
    {
        var locked = new FileStream(_target, FileMode.Open, FileAccess.Read, FileShare.Read);
        var script = StartScript(appPid: int.MaxValue);
        await Task.Delay(2500);
        locked.Dispose();
        await FinishAsync(script);
        Assert.Equal(_newExe, File.ReadAllBytes(_target));
    }

    [Fact]
    public async Task DescargaAlteradaTrasValidarla_ConservaLaVersionActual()
    {
        await FinishAsync(StartScript(int.MaxValue, sha256: new string('0', 64)));
        Assert.Equal(_oldExe, File.ReadAllBytes(_target));
        Assert.Contains("Versión anterior iniciada", Log);
    }

    [Fact]
    public async Task LaNuevaVersionNoArranca_VuelveALaAnterior()
    {
        File.WriteAllText(_source, "esto no es un programa");
        await FinishAsync(StartScript(int.MaxValue));
        Assert.Equal(_oldExe, File.ReadAllBytes(_target));
        Assert.False(File.Exists(_source)); // la descarga fallida no se queda ocupando espacio
        Assert.Contains("Versión anterior iniciada", Log);
    }

    [Fact]
    public async Task LaAppNoSeCierra_AbandonaSinTocarNada()
    {
        using var app = StartFakeApp(30);
        try
        {
            await FinishAsync(StartScript(app.Id, timeoutSeconds: 2));
            Assert.Equal(_oldExe, File.ReadAllBytes(_target));
            Assert.False(File.Exists(_target + ".bak"));
            Assert.Contains("no se cerró", Log);
        }
        finally { app.Kill(); }
    }
}
