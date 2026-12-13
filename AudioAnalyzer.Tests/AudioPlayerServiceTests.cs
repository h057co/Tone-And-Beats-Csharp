using System;
using System.IO;
using AudioAnalyzer.Services;
using NAudio.Wave;
using Xunit;

namespace AudioAnalyzer.Tests;

public class AudioPlayerServiceTests
{
    // Salida falsa: las pruebas nunca abren ni modifican el dispositivo de audio real
    private readonly FakeOutput _output = new();
    private readonly AudioPlayerService _playerService;

    public AudioPlayerServiceTests()
    {
        _playerService = new AudioPlayerService(source => { _output.Source = source; return _output; });
    }

    private string CreateTestWav(int sampleRate, int channels, int durationSeconds)
    {
        var tempFile = Path.Combine(Path.GetTempPath(), $"player_test_{sampleRate}_{channels}ch_{Guid.NewGuid():N}.wav");
        var waveFormat = new WaveFormat(sampleRate, 16, channels);

        using (var writer = new WaveFileWriter(tempFile, waveFormat))
        {
            int totalSamples = sampleRate * durationSeconds * channels;
            for (int i = 0; i < totalSamples; i++)
            {
                writer.WriteSample(0f);
            }
        }

        return tempFile;
    }

    [Theory]
    [InlineData(44100, 2)]
    [InlineData(48000, 2)]
    [InlineData(96000, 2)]
    public void LoadFile_SetsAccurateSampleRateAndDuration_AcrossSampleRates(int sampleRate, int channels)
    {
        var filePath = CreateTestWav(sampleRate, channels, 2);

        try
        {
            _playerService.LoadFile(filePath);

            Assert.Equal(sampleRate, (int)_playerService.GetSampleRate());
            Assert.Equal(channels, _playerService.GetChannelCount());
            Assert.InRange(_playerService.Duration.TotalSeconds, 1.9, 2.1);

            var info = _playerService.GetAudioFileInfo();
            Assert.NotNull(info);
            Assert.Equal(sampleRate, info.SampleRate);
            Assert.Equal(channels, info.Channels);
            Assert.True(info.Bitrate > 0, "Bitrate should be calculated/available");
        }
        finally
        {
            _playerService.UnloadFile();
            if (File.Exists(filePath)) File.Delete(filePath);
        }
    }

    private string CreateConstantWav(float value)
    {
        var path = Path.Combine(Path.GetTempPath(), $"player_gain_{Guid.NewGuid():N}.wav");
        using var writer = new WaveFileWriter(path, WaveFormat.CreateIeeeFloatWaveFormat(44100, 1));
        for (int i = 0; i < 44100; i++) writer.WriteSample(value);
        return path;
    }

    private void WithLoadedFile(Action<string> test)
    {
        var filePath = CreateConstantWav(0.8f);
        try
        {
            _playerService.LoadFile(filePath);
            test(filePath);
            Assert.False(_output.DeviceVolumeChanged, "se modificó el volumen del dispositivo");
        }
        finally
        {
            _playerService.UnloadFile();
            File.Delete(filePath);
        }
    }

    [Theory]
    [InlineData(1f, 0.8f)]
    [InlineData(0.25f, 0.2f)]
    [InlineData(0f, 0f)]      // silencio
    [InlineData(1.5f, 0.8f)]  // se limita a 1
    [InlineData(-0.5f, 0f)]   // se limita a 0
    public void SetVolume_EscalaLasMuestrasSinTocarElDispositivo(float volume, float expectedSample)
    {
        WithLoadedFile(_ =>
        {
            _playerService.SetVolume(volume);
            Assert.Equal(expectedSample, _output.ReadSample(), 4);
        });
    }

    [Fact]
    public void SetVolume_ConLaPistaSonando_SeAplicaAlMomento()
    {
        WithLoadedFile(_ =>
        {
            Assert.Equal(0.8f, _output.ReadSample(), 4);
            _playerService.SetVolume(0.5f);
            Assert.Equal(0.4f, _output.ReadSample(), 4);
            _playerService.SetVolume(1f);
            Assert.Equal(0.8f, _output.ReadSample(), 4);
        });
    }

    [Fact]
    public void CargarOtroArchivo_ConservaElVolumen()
    {
        WithLoadedFile(filePath =>
        {
            _playerService.SetVolume(0.5f);
            _playerService.LoadFile(filePath);
            Assert.Equal(0.4f, _output.ReadSample(), 4);
        });
    }

    private class FakeOutput : IWavePlayer
    {
        public ISampleProvider? Source { get; set; }
        public bool DeviceVolumeChanged { get; private set; }
        public float Volume { get => 1f; set => DeviceVolumeChanged = true; }
        public PlaybackState PlaybackState => PlaybackState.Stopped;
        public WaveFormat OutputWaveFormat => Source!.WaveFormat;
        public event EventHandler<StoppedEventArgs>? PlaybackStopped { add { } remove { } }
        public void Init(IWaveProvider waveProvider) { }
        public void Play() { }
        public void Pause() { }
        public void Stop() { }
        public void Dispose() { }

        public float ReadSample()
        {
            var buffer = new float[16];
            Assert.Equal(buffer.Length, Source!.Read(buffer, 0, buffer.Length));
            return buffer[^1];
        }
    }
}
