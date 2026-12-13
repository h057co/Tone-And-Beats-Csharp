using System.Diagnostics;

namespace AudioAnalyzer.Services;

internal static class ProcessExtensions
{
    /// <summary>
    /// Espera a que el proceso termine. Si se cancela o vence el plazo, lo mata junto con sus hijos.
    /// Devuelve false si venció el plazo y lanza <see cref="OperationCanceledException"/> si se canceló.
    /// </summary>
    public static async Task<bool> WaitForExitOrKillAsync(this Process process, TimeSpan timeout, CancellationToken cancellationToken)
    {
        using var cts = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        cts.CancelAfter(timeout);

        try
        {
            await process.WaitForExitAsync(cts.Token);
            return true;
        }
        catch (OperationCanceledException)
        {
            try
            {
                process.Kill(entireProcessTree: true);
                process.WaitForExit(5000); // hasta que muere, el archivo de audio sigue abierto
            }
            catch (Exception ex)
            {
                LoggerService.Log($"ProcessExtensions - No se pudo terminar el proceso: {ex.Message}");
            }

            cancellationToken.ThrowIfCancellationRequested();
            return false;
        }
    }
}
