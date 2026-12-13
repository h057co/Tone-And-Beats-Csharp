using System.IO;
using System.Text;

namespace AudioAnalyzer.Services;

/// <param name="Elevated">El script corre como administrador: la app se reabre a través del Explorador para no heredar esos permisos.</param>
public record UpdateInstallPlan(int AppProcessId, string SourceExe, string TargetExe, string SourceSha256, string LogPath, bool Elevated, int TimeoutSeconds = 60);

/// <summary>
/// Genera el script de PowerShell que sustituye el ejecutable cuando la app ya se ha cerrado.
/// </summary>
public static class UpdateInstaller
{
    // $pid es una variable de solo lectura de PowerShell: por eso se usa $appPid
    private const string Template = """
        $ErrorActionPreference = 'Stop'
        $appPid   = __PID__
        $source   = __SOURCE__
        $target   = __TARGET__
        $sha256   = __SHA256__
        $logPath  = __LOG__
        $elevated = __ELEVATED__
        $timeout  = __TIMEOUT__
        $staged   = "$target.new"
        $backup   = "$target.bak"

        function Write-Log($text) {
            try { Add-Content -LiteralPath $logPath -Value "[$(Get-Date -Format 'yyyy-MM-dd HH:mm:ss')] $text" -Encoding UTF8 } catch { }
        }

        # Un antivirus puede retener el archivo unos segundos
        function Invoke-WithRetry([scriptblock]$action) {
            for ($i = 1; ; $i++) {
                try { & $action; return } catch { if ($i -ge 20) { throw }; Start-Sleep -Milliseconds 500 }
            }
        }

        function Start-App {
            if ($elevated) { Start-Process -FilePath "$env:WINDIR\explorer.exe" -ArgumentList "`"$target`""; return }
            $info = New-Object System.Diagnostics.ProcessStartInfo $target
            $info.UseShellExecute = $false
            $info.WorkingDirectory = [System.IO.Path]::GetDirectoryName($target)
            [void][System.Diagnostics.Process]::Start($info)
        }

        $swapped = $false
        try {
            Write-Log "Actualizando $target"
            $deadline = (Get-Date).AddSeconds($timeout)
            while (Get-Process -Id $appPid -ErrorAction SilentlyContinue) {
                if ((Get-Date) -gt $deadline) { Write-Log "La aplicación no se cerró en $timeout s. No se cambió nada."; exit 1 }
                Start-Sleep -Milliseconds 200
            }

            # Se copia junto al destino y se verifica esa copia: el cambio final son dos renombrados
            Copy-Item -LiteralPath $source -Destination $staged -Force
            $stream = [System.IO.File]::OpenRead($staged)
            try { $actual = [BitConverter]::ToString([System.Security.Cryptography.SHA256]::Create().ComputeHash($stream)).Replace('-', '') } finally { $stream.Dispose() }
            if ($actual -ne $sha256) { throw 'La descarga cambió después de validarla.' }

            if (Test-Path -LiteralPath $backup) { Remove-Item -LiteralPath $backup -Force }
            Invoke-WithRetry { Move-Item -LiteralPath $target -Destination $backup }
            $swapped = $true
            Invoke-WithRetry { Move-Item -LiteralPath $staged -Destination $target }

            Start-App
            Write-Log 'Nueva versión iniciada.'
            Remove-Item -LiteralPath $source -Force -ErrorAction SilentlyContinue
        }
        catch {
            Write-Log "Error: $($_.Exception.Message)"
            try {
                if ($swapped) {
                    if (Test-Path -LiteralPath $target) { Invoke-WithRetry { Remove-Item -LiteralPath $target -Force } }
                    Invoke-WithRetry { Move-Item -LiteralPath $backup -Destination $target }
                }
                Remove-Item -LiteralPath $staged, $source -Force -ErrorAction SilentlyContinue
                Start-App
                Write-Log 'Versión anterior iniciada.'
            }
            catch { Write-Log "No se pudo recuperar la versión anterior: $($_.Exception.Message). Copia en $backup" }
            exit 1
        }
        finally { Remove-Item -LiteralPath $PSCommandPath -Force -ErrorAction SilentlyContinue }
        """;

    public static string BuildScript(UpdateInstallPlan plan) => Template
        .Replace("__PID__", plan.AppProcessId.ToString())
        .Replace("__TIMEOUT__", plan.TimeoutSeconds.ToString())
        .Replace("__ELEVATED__", plan.Elevated ? "$true" : "$false")
        .Replace("__SHA256__", Quote(plan.SourceSha256))
        .Replace("__SOURCE__", Quote(plan.SourceExe))
        .Replace("__TARGET__", Quote(plan.TargetExe))
        .Replace("__LOG__", Quote(plan.LogPath));

    /// <summary>Windows PowerShell solo lee bien las tildes de un script UTF-8 si lleva BOM.</summary>
    public static void WriteScript(string path, string script) => File.WriteAllText(path, script, new UTF8Encoding(true));

    /// <summary>Indica si se puede escribir en la carpeta sin permisos de administrador.</summary>
    public static bool CanWriteTo(string directory)
    {
        try
        {
            using var probe = new FileStream(Path.Combine(directory, $".{Guid.NewGuid():N}.tmp"),
                FileMode.CreateNew, FileAccess.Write, FileShare.None, 1, FileOptions.DeleteOnClose);
            return true;
        }
        catch (Exception ex) when (ex is UnauthorizedAccessException or IOException)
        {
            return false;
        }
    }

    // PowerShell también acepta las comillas tipográficas como delimitador
    private static string Quote(string value) =>
        "'" + System.Text.RegularExpressions.Regex.Replace(value, "['\u2018\u2019\u201A\u201B]", "$0$0") + "'";
}
