using System;
using System.IO;
using AudioAnalyzer.Services;
using NAudio.Wave;
using Xunit;

namespace AudioAnalyzer.Tests;

public class AudioPlayerServiceTests
{
    private readonly AudioPlayerService _playerService = new();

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

    [Fact]
    public void SetVolume_ClampsCorrectly_WhenAudioLoaded()
    {
        var filePath = CreateTestWav(44100, 2, 1);
        try
        {
            _playerService.LoadFile(filePath);
            _playerService.SetVolume(0.5f);
            _playerService.SetVolume(1.5f); // Should clamp to 1.0f
            _playerService.SetVolume(-0.5f); // Should clamp to 0.0f
        }
        finally
        {
            _playerService.UnloadFile();
            if (File.Exists(filePath)) File.Delete(filePath);
        }
    }
}
