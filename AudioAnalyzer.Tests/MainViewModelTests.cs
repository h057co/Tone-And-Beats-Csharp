using System;
using System.Collections.Generic;
using System.IO;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using AudioAnalyzer.Interfaces;
using AudioAnalyzer.Models;
using AudioAnalyzer.Services;
using AudioAnalyzer.ViewModels;
using NAudio.Wave;
using Xunit;

namespace AudioAnalyzer.Tests;

public class MainViewModelTests : IDisposable
{
    private readonly string _wav = Path.Combine(Path.GetTempPath(), $"vm_test_{Guid.NewGuid():N}.wav");
    private readonly FakeOrchestrator _orchestrator = new();
    private readonly FakeMessageBox _messageBox = new();
    private readonly FakePlayback _playback = new();
    private readonly FakeToneGenerator _tone = new();
    private readonly MainViewModel _vm;

    public MainViewModelTests()
    {
        using (var writer = new WaveFileWriter(_wav, new WaveFormat(44100, 16, 1)))
        {
            for (int i = 0; i < 4410; i++) writer.WriteSample(0.1f);
        }

        _vm = new MainViewModel(_playback, new FakeFilePicker(), _messageBox, _orchestrator,
            _tone, new FakeDependencies(), new FakeUpdates(), new KeyDisplayService(), new FakeLogger());
    }

    public void Dispose() => File.Delete(_wav);

    private static AudioAnalysisReport FullReport() => new()
    {
        Bpm = 120, AlternativeBpm = 180,
        Key = "C", Mode = "Major", AlternativeKey = "G", AlternativeMode = "Major",
        KeyConfidence = 0.8, TuningOffset = 15,
        Waveform = new WaveformData(),
        Loudness = new LoudnessResult { IntegratedLufs = -14, LoudnessRange = 6, TruePeak = -3.1 }
    };

    private async Task AnalyzeAsync()
    {
        _vm.AnalyzeCommand.Execute(null);
        await WaitUntilIdleAsync();
    }

    private async Task WaitUntilIdleAsync()
    {
        for (int i = 0; i < 200 && _vm.IsAnalyzingInProgress; i++) await Task.Delay(10);
        Assert.False(_vm.IsAnalyzingInProgress);
        await Task.Delay(20); // el comando se libera justo después
    }

    private async Task LoadAndAnalyzeAsync()
    {
        _orchestrator.Result = () => FullReport();
        _vm.LoadAudioFile(_wav);
        await AnalyzeAsync();
        Assert.True(_vm.HasAnalysisResults);
    }

    [Fact]
    public async Task GuardarMetadata_EscribeElBpmIntercambiadoQueSeVe()
    {
        await LoadAndAnalyzeAsync();
        _vm.SwapBpmValues();
        Assert.Equal(180.0.ToString("F1"), _vm.BpmDisplayText);

        _messageBox.Confirm = true;
        _vm.SaveMetadataCommand.Execute(null);

        Assert.Contains("BPM: 180", _messageBox.LastMessage);
        Assert.Equal("180.00", new MetadataWriter().GetCurrentMetadata(_wav).CurrentBpm);
    }

    [Fact]
    public async Task GuardarMetadata_SinIntercambio_EscribeElBpmOriginal()
    {
        await LoadAndAnalyzeAsync();
        _vm.SaveMetadataCommand.Execute(null);
        Assert.Contains("BPM: 120", _messageBox.LastMessage);
    }

    private void AssertSinResultados()
    {
        Assert.Null(_vm.LoudnessResult);
        Assert.Equal("--", _vm.LoudnessIntegratedDisplay);
        Assert.Equal("--", _vm.HeadroomText);
        Assert.Equal("--", _vm.BpmDisplayText);
        Assert.Equal("--", _vm.KeyDisplayText);
        Assert.Equal("", _vm.AlternativeBpmText);
        Assert.Equal("", _vm.TuningText);
        Assert.False(_vm.IsTuningOff);
        Assert.Equal(0, _vm.KeyConfidenceValue);
        Assert.False(_vm.CanSwapBpm);
        Assert.False(_vm.IsSaveMetadataEnabled);
        Assert.False(_vm.HasAnalysisResults);

        _vm.SwapKeyValues(); // la tonalidad alternativa anterior no debe reaparecer
        Assert.Equal("--", _vm.KeyDisplayText);
    }

    [Fact]
    public async Task CargarOtroArchivo_LimpiaLosResultadosAnteriores()
    {
        await LoadAndAnalyzeAsync();
        _vm.LoadAudioFile(_wav);
        AssertSinResultados();
    }

    [Fact]
    public async Task CargarArchivoDanado_NoConservaResultadosDelAnterior()
    {
        await LoadAndAnalyzeAsync();
        _playback.FailOnLoad = true;
        _vm.LoadAudioFile(_wav);
        AssertSinResultados();
        Assert.Equal("Error", _vm.StatusState);
    }

    [Fact]
    public async Task AnalisisConExcepcion_LimpiaYMarcaError()
    {
        await LoadAndAnalyzeAsync();
        _orchestrator.Result = () => throw new InvalidOperationException("fallo simulado");
        await AnalyzeAsync();
        AssertSinResultados();
        Assert.Equal("Error", _vm.StatusState);
        Assert.Contains("fallo simulado", _vm.StatusText);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)] // archivo con cabecera válida pero 0 muestras: waveform vacío, no nulo
    public async Task AnalisisSinNingunResultado_NoSeAnunciaComoCompleto(bool waveformVacio)
    {
        _orchestrator.Result = () => new AudioAnalysisReport { Waveform = waveformVacio ? new WaveformData() : null };
        // El pipeline captura sus errores y devuelve un informe vacío en lugar de lanzar
        _vm.LoadAudioFile(_wav);
        await AnalyzeAsync();
        AssertSinResultados();
        Assert.Equal("Error", _vm.StatusState);
    }

    [Fact]
    public async Task AnalisisCancelado_NoDejaPuntosSuspensivos()
    {
        _vm.LoadAudioFile(_wav);
        _orchestrator.Result = () => throw new OperationCanceledException();
        await AnalyzeAsync();
        AssertSinResultados();
        Assert.Equal("Normal", _vm.StatusState);
        Assert.Equal("Análisis cancelado.", _vm.StatusText);
    }

    [Fact]
    public async Task CancelarDuranteElAnalisis_AvisaYVuelveAEstadoLimpio()
    {
        await LoadAndAnalyzeAsync();
        _orchestrator.BlockUntilCancelled = true;
        _vm.AnalyzeCommand.Execute(null);
        Assert.True(_vm.IsAnalyzingInProgress);

        var stages = new List<string>();
        _vm.PropertyChanged += (_, e) => { if (e.PropertyName == nameof(MainViewModel.AnalysisStageText)) stages.Add(_vm.AnalysisStageText); };
        _vm.CancelAnalysisCommand.Execute(null);
        await WaitUntilIdleAsync();

        Assert.Contains(stages, s => s.Contains("CANCELANDO"));
        AssertSinResultados();
        Assert.Equal("Análisis cancelado.", _vm.StatusText);
        Assert.Equal("Normal", _vm.StatusState);
        Assert.Equal(0, _vm.AnalysisProgress);
        Assert.Equal("", _vm.AnalysisStageText);
        Assert.True(_vm.IsAnalyzeButtonEnabled);
        Assert.False(_vm.IsAnalysisProgressVisible);

        // y se puede volver a analizar el mismo archivo
        _orchestrator.BlockUntilCancelled = false;
        await AnalyzeAsync();
        Assert.True(_vm.HasAnalysisResults);
    }

    [Fact]
    public async Task CancelarConArchivoEnCola_AnalizaElSiguiente()
    {
        _orchestrator.Result = () => FullReport();
        _orchestrator.BlockUntilCancelled = true;
        _vm.LoadAudioFile(_wav);
        _vm.AnalyzeCommand.Execute(null);
        var enCola = Path.Combine(Path.GetTempPath(), "en-cola.wav");
        _vm.LoadAudioFile(enCola);

        _orchestrator.BlockUntilCancelled = false; // solo se bloquea el análisis en curso
        _vm.CancelAnalysisCommand.Execute(null);
        await WaitUntilIdleAsync();

        Assert.Equal(new[] { _wav, enCola }, _orchestrator.Analyzed);
        Assert.Equal(enCola, _vm.FilePath);
        Assert.True(_vm.HasAnalysisResults);
        Assert.Equal("¡Análisis completo!", _vm.StatusText);
    }

    [Fact]
    public async Task AnalisisCorrectoTrasUnError_VuelveAEstadoNormal()
    {
        _vm.LoadAudioFile(_wav);
        await AnalyzeAsync();
        _orchestrator.Result = () => FullReport();
        await AnalyzeAsync();
        Assert.True(_vm.HasAnalysisResults);
        Assert.Equal("Normal", _vm.StatusState);
    }

    [Fact]
    public async Task IntercambiarTonalidad_NotificaLaSalidaDelModoRelativo()
    {
        await LoadAndAnalyzeAsync();
        _vm.ToggleKeyDisplay();
        Assert.True(_vm.IsRelativeModeActive);

        var notified = new List<string?>();
        _vm.PropertyChanged += (_, e) => notified.Add(e.PropertyName);
        _vm.SwapKeyValues();

        Assert.False(_vm.IsRelativeModeActive);
        Assert.Contains(nameof(MainViewModel.IsRelativeModeActive), notified);
    }

    [Theory]
    [InlineData(0.0, "Danger", 0.0)]
    [InlineData(-3.1, "Good", 3.1)]
    [InlineData(0.5, "Danger", -0.5)]
    public async Task PicoYHeadroom_SeMuestranConSuValorReal(double truePeak, string level, double headroom)
    {
        _orchestrator.Result = () =>
        {
            var report = FullReport();
            report.Loudness.TruePeak = truePeak;
            return report;
        };
        _vm.LoadAudioFile(_wav);
        await AnalyzeAsync();

        Assert.Equal(truePeak.ToString("F1"), _vm.LoudnessTruePeakDisplay);
        Assert.Equal(level, _vm.LoudnessTruePeakLevel);
        Assert.Equal($"{headroom:F1} dB", _vm.HeadroomText);
    }

    [Theory]
    [InlineData("boton")]
    [InlineData("cerrar")]
    [InlineData("limpieza")]
    public async Task PararLaEscala_DevuelveElVolumenDelUsuario(string como)
    {
        await LoadAndAnalyzeAsync();
        _vm.PlaybackVolume = 0.3f;
        _vm.IsKeyboardOverlayVisible = true;

        _vm.PlayScaleCommand.Execute(null);
        Assert.True(_vm.IsPlayingScale);
        Assert.Equal(0.15f, _playback.Volume, 3); // atenuado respecto al volumen del usuario

        if (como == "boton") _vm.PlayScaleCommand.Execute(null);
        else if (como == "cerrar") _vm.CloseKeyboardCommand.Execute(null);
        else _vm.Cleanup();

        Assert.Equal(0.3f, _playback.Volume, 3);
        Assert.Equal(0.3f, _vm.PlaybackVolume, 3);
    }

    [Fact]
    public async Task ElVolumenDeLaApp_TambienAfectaAlTonoDeLaEscala()
    {
        await LoadAndAnalyzeAsync();
        _vm.PlayScaleCommand.Execute(null);
        Assert.Equal(0.25f, _tone.Volume, 3); // al 100 %, el nivel propio del tono, sin atenuar

        _vm.PlaybackVolume = 0.4f;
        Assert.Equal(0.1f, _tone.Volume, 3);
        _vm.ToggleMuteCommand.Execute(null);
        Assert.Equal(0f, _tone.Volume);
        _vm.ToggleMuteCommand.Execute(null);
        Assert.Equal(0.1f, _tone.Volume, 3);
    }

    [Fact]
    public async Task EscalaEnSilencio_SigueEnSilencio()
    {
        await LoadAndAnalyzeAsync();
        _vm.ToggleMuteCommand.Execute(null);

        _vm.PlayScaleCommand.Execute(null);
        Assert.Equal(0f, _playback.Volume);
        _vm.PlayScaleCommand.Execute(null);
        Assert.Equal(0f, _playback.Volume);
        Assert.True(_vm.IsMuted);
    }

    [Fact]
    public async Task IntercambiosConLaEscalaSonando_NoAcumulanNiPierdenElVolumen()
    {
        await LoadAndAnalyzeAsync();
        _vm.PlaybackVolume = 0.6f;
        _vm.PlayScaleCommand.Execute(null);

        _vm.SwapKeyValues();
        _vm.SwapBpmValues();
        _vm.ToggleKeyDisplay();
        Assert.Equal(0.3f, _playback.Volume, 3);

        _vm.PlayScaleCommand.Execute(null);
        Assert.Equal(0.6f, _playback.Volume, 3);
    }

    [Fact]
    public async Task CambiarElVolumenConLaEscalaSonando_SeRespetaAlParar()
    {
        await LoadAndAnalyzeAsync();
        _vm.PlayScaleCommand.Execute(null);

        _vm.PlaybackVolume = 0.4f;
        Assert.Equal(0.2f, _playback.Volume, 3);
        _vm.PlayScaleCommand.Execute(null);
        Assert.Equal(0.4f, _playback.Volume, 3);
    }

    [Fact]
    public void Loudness_SinMedicion_SigueMostrandoGuiones()
    {
        var sinMedir = new LoudnessResult();
        Assert.Equal("--", sinMedir.TruePeakDisplay);
        Assert.Equal("--", sinMedir.HeadroomDisplay);
        Assert.Equal("ERR", new LoudnessResult { HasError = true }.TruePeakDisplay);
    }

    private class FakeOrchestrator : IAnalysisOrchestrator
    {
        public Func<AudioAnalysisReport> Result { get; set; } = () => new AudioAnalysisReport();
        public bool BlockUntilCancelled { get; set; }
        public List<string> Analyzed { get; } = new();
        public async Task<AudioAnalysisReport> RunAnalysisAsync(string filePath, BpmRangeProfile bpmProfile,
            Action<double, string> progressCallback, CancellationToken cancellationToken = default)
        {
            Analyzed.Add(filePath);
            if (BlockUntilCancelled) await Task.Delay(Timeout.Infinite, cancellationToken);
            return Result();
        }
    }

    private class FakeMessageBox : IMessageBoxService
    {
        public bool Confirm { get; set; }
        public string LastMessage { get; private set; } = "";
        public void ShowError(string message, string title = "Error") => LastMessage = message;
        public void ShowInfo(string message, string title = "Information") => LastMessage = message;
        public MessageBoxResult ShowQuestion(string message, string title = "Question") => MessageBoxResult.No;
        public bool ShowConfirmation(string message, string title = "Confirm") { LastMessage = message; return Confirm; }
    }

    private class FakePlayback : IPlaybackController
    {
        public bool FailOnLoad { get; set; }
        public TimeSpan Duration => TimeSpan.Zero;
        public TimeSpan Position => TimeSpan.Zero;
        public PlaybackState State => PlaybackState.Stopped;
        public event Action<string>? StatusChanged { add { } remove { } }
        public event Action<string, string>? PositionTextChanged { add { } remove { } }
        public event EventHandler<PlaybackState>? PlaybackStateChanged { add { } remove { } }
        public void LoadFile(string filePath) { if (FailOnLoad) throw new InvalidDataException("archivo dañado"); }
        public void UnloadFile() { }
        public void Play() { }
        public void Pause() { }
        public void Stop() { }
        public void Seek(double positionInSeconds) { }
        public float Volume { get; private set; } = 1f;
        public void SetVolume(float volume) => Volume = volume;
        public void UpdatePosition() { }
        public AudioFileInfo? GetAudioFileInfo() => null;
        public void Cleanup() { }
    }

    private class FakeFilePicker : IFilePickerService
    {
        public string? OpenFile(string filter, string title) => null;
        public bool ValidateAudioFile(string filePath) => true;
    }

    private class FakeToneGenerator : IToneGeneratorService
    {
        public void Start(double frequency) { }
        public void Stop() { }
        public void SetFrequency(double frequency) { }
        public float Volume { get; private set; } = 0.25f;
        public void SetVolume(float volume) => Volume = volume;
        public void StartScalePlayback(double bpm, bool[] scaleNotes, int tonicIndex) { }
        public void UpdateBpm(double bpm) { }
        public void StopScalePlayback() { }
        public void Dispose() { }
    }

    private class FakeDependencies : IDependencyService
    {
        public bool IsFFmpegAvailable() => true;
        public Task DownloadFFmpegAsync(IProgress<double> progress) => Task.CompletedTask;
        public string GetFFmpegPath() => "";
        public bool IsEssentiaAvailable() => true;
        public Task DownloadEssentiaAsync(IProgress<double> progress) => Task.CompletedTask;
        public string GetEssentiaPath() => "";
    }

    private class FakeUpdates : IUpdateService
    {
        public Task<UpdateInfo?> CheckForUpdatesAsync() => Task.FromResult<UpdateInfo?>(null);
        public Task<string> DownloadUpdateAsync(IProgress<double> progress) => Task.FromResult("");
        public void ApplyUpdateAndRestart(string downloadedFilePath) { }
    }

    private class FakeLogger : ILoggerService
    {
        public void Log(string message) { }
        public void ClearLog() { }
    }
}
