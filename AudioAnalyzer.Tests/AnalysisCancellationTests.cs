using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Threading;
using System.Threading.Tasks;
using AudioAnalyzer.Interfaces;
using AudioAnalyzer.Models;
using AudioAnalyzer.Services;
using NAudio.Wave;
using Xunit;

namespace AudioAnalyzer.Tests;

public class AnalysisCancellationTests : IDisposable
{
    private readonly string _dir = Directory.CreateDirectory(
        Path.Combine(Path.GetTempPath(), $"cancel_test_{Guid.NewGuid():N}")).FullName;
    private readonly string _wav;

    public AnalysisCancellationTests()
    {
        _wav = Path.Combine(_dir, "audio.wav");
        using var writer = new WaveFileWriter(_wav, new WaveFormat(8000, 16, 1));
        for (int i = 0; i < 8000; i++) writer.WriteSample(0.1f);
    }

    public void Dispose()
    {
        try { Directory.Delete(_dir, recursive: true); } catch (IOException) { }
    }

    /// <summary>
    /// Programa que tarda 30 s en un proceso hijo. Mientras el hijo vive, alive.txt no se puede borrar.
    /// </summary>
    private (FakeTools Tools, string AliveFile) SlowTool()
    {
        var alive = Path.Combine(_dir, "alive.txt");
        var cmd = Path.Combine(_dir, "lento.cmd");
        File.WriteAllText(cmd, $"@echo off\r\nping -n 30 127.0.0.1 > \"{alive}\"\r\n");
        return (new FakeTools(cmd), alive);
    }

    private static async Task WaitForFileAsync(string path)
    {
        for (int i = 0; i < 200 && !File.Exists(path); i++) await Task.Delay(25);
        Assert.True(File.Exists(path), "el proceso externo no llegó a arrancar");
    }

    private static async Task AssertCancelledWithProcessTreeKilledAsync(Task analysis, CancellationTokenSource cts, string aliveFile)
    {
        await WaitForFileAsync(aliveFile);
        var watch = Stopwatch.StartNew();
        cts.Cancel();

        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => analysis);
        Assert.True(watch.Elapsed < TimeSpan.FromSeconds(10), $"tardó {watch.Elapsed.TotalSeconds:F1} s en cancelar");
        File.Delete(aliveFile); // lanza IOException si el proceso hijo sigue vivo
    }

    [Fact]
    public async Task Loudness_AlCancelar_TerminaFfmpegYSusHijos()
    {
        var (tools, alive) = SlowTool();
        using var cts = new CancellationTokenSource();
        var analysis = new LoudnessAnalyzer(tools).AnalyzeAsync(_wav, null, cts.Token);
        await AssertCancelledWithProcessTreeKilledAsync(analysis, cts, alive);
    }

    [Fact]
    public async Task Bpm_AlCancelar_TerminaEssentiaYSusHijos()
    {
        var (tools, alive) = SlowTool();
        using var cts = new CancellationTokenSource();
        var analysis = new BpmDetector(new EssentiaWrapper(tools))
            .DetectFullAnalysisAsync(_wav, null, BpmRangeProfile.Auto, cts.Token);
        await AssertCancelledWithProcessTreeKilledAsync(analysis, cts, alive);
    }

    [Fact]
    public void LoadMono_Cancelado_Lanza()
    {
        Assert.ThrowsAny<OperationCanceledException>(
            () => new AudioDataProvider().LoadMono(_wav, new CancellationToken(true)));
    }

    /// <summary>Cancela al recibir el primer avance, es decir, con el cálculo ya empezado.</summary>
    private class CancelOnProgress(CancellationTokenSource cts) : IProgress<int>
    {
        public void Report(int value) => cts.Cancel();
    }

    [Fact]
    public async Task Key_CanceladaAMitad_LanzaEnVezDeDevolverError()
    {
        using var cts = new CancellationTokenSource();
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => new KeyDetector()
            .DetectKeyAsync(new float[44100 * 20], 44100, new CancelOnProgress(cts), cts.Token));
    }

    [Fact]
    public async Task Bpm_MotorPropio_CanceladoAMitad_Lanza()
    {
        // Sin Essentia se usa el motor propio, que primero decodifica y después calcula
        var longWav = Path.Combine(_dir, "largo.wav");
        using (var writer = new WaveFileWriter(longWav, new WaveFormat(8000, 16, 1)))
            for (int i = 0; i < 8000 * 12; i++) writer.WriteSample(MathF.Sin(i * 0.3f) * (i % 4000 < 400 ? 0.9f : 0.05f));

        using var cts = new CancellationTokenSource();
        var stages = new List<int>();
        var progress = new SyncProgress(p => { stages.Add(p); if (p == 15) cts.Cancel(); }); // 15 = cálculo empezado
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => new BpmDetector(new EssentiaWrapper(new FakeTools(null)))
            .DetectFullAnalysisAsync(longWav, progress, BpmRangeProfile.Auto, cts.Token));
        Assert.DoesNotContain(stages, p => p > 35);
    }

    private class SyncProgress(Action<int> onReport) : IProgress<int>
    {
        public void Report(int value) => onReport(value);
    }

    [Fact]
    public async Task Waveform_Cancelada_Lanza()
    {
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => new WaveformAnalyzer()
            .AnalyzeAsync(new float[44100], 44100, null, null, new CancellationToken(true)));
    }

    [Fact]
    public async Task Pipeline_CanceladoDuranteElAnalisis_AvisaATodasLasEtapasYLanza()
    {
        var stages = new BlockingStages(expected: 4);
        var orchestrator = new AnalysisOrchestrator(new AudioAnalysisPipeline(stages, stages, stages, stages));
        using var cts = new CancellationTokenSource();

        var analysis = orchestrator.RunAnalysisAsync(_wav, BpmRangeProfile.Auto, (_, _) => { }, cts.Token);
        await stages.AllStarted.WaitAsync(TimeSpan.FromSeconds(10));
        cts.Cancel();

        try
        {
            await Assert.ThrowsAnyAsync<OperationCanceledException>(() => analysis.WaitAsync(TimeSpan.FromSeconds(5)));
            Assert.Equal(4, stages.Cancelled); // ninguna etapa sigue trabajando al devolver el control
        }
        finally { stages.Release(); }
    }

    [Fact]
    public async Task Pipeline_YaCancelado_NoArrancaNingunaEtapa()
    {
        var stages = new BlockingStages(expected: 4);
        stages.Release();
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => new AudioAnalysisPipeline(stages, stages, stages, stages)
            .AnalyzeAudioAsync(_wav, null, BpmRangeProfile.Auto, new CancellationToken(true)));
        Assert.Equal(0, stages.Started);
    }

    private class FakeTools(string? path) : IDependencyService
    {
        public bool IsFFmpegAvailable() => path != null;
        public Task DownloadFFmpegAsync(IProgress<double> progress) => Task.CompletedTask;
        public string GetFFmpegPath() => path ?? "";
        public bool IsEssentiaAvailable() => path != null;
        public Task DownloadEssentiaAsync(IProgress<double> progress) => Task.CompletedTask;
        public string GetEssentiaPath() => path ?? "";
    }

    /// <summary>Las cuatro etapas del análisis; cada una espera hasta que la cancelan o la liberan.</summary>
    private class BlockingStages(int expected) : IBpmDetectorService, IKeyDetector, IWaveformAnalyzerService, ILoudnessAnalyzerService
    {
        private readonly TaskCompletionSource _allStarted = new(TaskCreationOptions.RunContinuationsAsynchronously);
        private readonly TaskCompletionSource _release = new(TaskCreationOptions.RunContinuationsAsynchronously);
        private int _started, _cancelled;

        public Task AllStarted => _allStarted.Task;
        public int Started => _started;
        public int Cancelled => _cancelled;
        public void Release() => _release.TrySetResult();

        private async Task<T> BlockAsync<T>(T result, CancellationToken token)
        {
            if (Interlocked.Increment(ref _started) == expected) _allStarted.TrySetResult();
            try { await _release.Task.WaitAsync(token); }
            catch (OperationCanceledException) { Interlocked.Increment(ref _cancelled); throw; }
            return result;
        }

        public Task<BpmAnalysisResult?> DetectFullAnalysisAsync(string filePath, IProgress<int>? progress = null, BpmRangeProfile profile = BpmRangeProfile.Auto, CancellationToken cancellationToken = default)
            => BlockAsync<BpmAnalysisResult?>(null, cancellationToken);
        public Task<LoudnessResult> AnalyzeAsync(string filePath, IProgress<int>? progress = null, CancellationToken cancellationToken = default)
            => BlockAsync(new LoudnessResult(), cancellationToken);
        public Task<KeyDetectionResult> DetectKeyAsync(float[] monoSamples, int sampleRate, IProgress<int>? progress = null, CancellationToken cancellationToken = default)
            => BlockAsync(new KeyDetectionResult("C Major", 1, 0), cancellationToken);
        public Task<WaveformData> AnalyzeAsync(float[] monoSamples, int sampleRate, double? globalBpm = null, IProgress<int>? progress = null, CancellationToken cancellationToken = default)
            => BlockAsync(new WaveformData(), cancellationToken);

        public Task<(double PrimaryBpm, double AlternativeBpm)> DetectBpmAsync(string filePath, IProgress<int>? progress = null, BpmRangeProfile profile = BpmRangeProfile.Auto) => throw new NotSupportedException();
        public (double PrimaryBpm, double AlternativeBpm) DetectBpm(string filePath, IProgress<int>? progress = null, BpmRangeProfile profile = BpmRangeProfile.Auto) => throw new NotSupportedException();
        public Task<(double PrimaryBpm, double AlternativeBpm)> DetectBpmAsync(float[] monoSamples, int sampleRate, IProgress<int>? progress = null, BpmRangeProfile profile = BpmRangeProfile.Auto) => throw new NotSupportedException();
        public Task<KeyDetectionResult> DetectKeyAsync(string filePath, IProgress<int>? progress = null) => throw new NotSupportedException();
        public Task<WaveformData> AnalyzeAsync(string filePath, double? globalBpm = null) => throw new NotSupportedException();
        public WaveformData Analyze(string filePath, double? globalBpm = null) => throw new NotSupportedException();
    }
}
