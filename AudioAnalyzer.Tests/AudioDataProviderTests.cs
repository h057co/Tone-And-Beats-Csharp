using System;
using System.IO;
using AudioAnalyzer.Services;
using NAudio.Wave;
using Xunit;

namespace AudioAnalyzer.Tests;

public class AudioDataProviderTests
{
    private readonly AudioDataProvider _provider = new();

    private string CreateTestWavFile(int sampleRate, int channels, int durationSeconds)
    {
        var tempFile = Path.Combine(Path.GetTempPath(), $"test_{sampleRate}_{channels}ch_{Guid.NewGuid():N}.wav");
        var waveFormat = new WaveFormat(sampleRate, 16, channels);

        using (var writer = new WaveFileWriter(tempFile, waveFormat))
        {
            int totalSamplesPerChannel = sampleRate * durationSeconds;
            for (int i = 0; i < totalSamplesPerChannel; i++)
            {
                short sampleValue = (short)(Math.Sin(2 * Math.PI * 440.0 * i / sampleRate) * 16000);
                for (int c = 0; c < channels; c++)
                {
                    writer.WriteSample(sampleValue / 32768f);
                }
            }
        }

        return tempFile;
    }

    [Theory]
    [InlineData(22050, 1, 2)] // 22.05kHz Mono
    [InlineData(44100, 2, 3)] // 44.1kHz Stereo
    [InlineData(48000, 2, 2)] // 48kHz Stereo
    [InlineData(96000, 2, 1)] // 96kHz High-Res Stereo
    public void LoadMono_LoadsAccurateSampleCounts_AcrossBroadSampleRatesAndChannels(int sampleRate, int channels, int durationSeconds)
    {
        var filePath = CreateTestWavFile(sampleRate, channels, durationSeconds);

        try
        {
            var (monoSamples, reportedSampleRate) = _provider.LoadMono(filePath);

            Assert.Equal(sampleRate, reportedSampleRate);
            Assert.NotNull(monoSamples);

            // Total expected mono samples = sampleRate * durationSeconds
            int expectedCount = sampleRate * durationSeconds;
            // Tolerancia de 0.5% debido a padding/headers de WAV
            Assert.InRange(monoSamples.Length, expectedCount - 100, expectedCount + 100);

            // Verify non-silent samples
            Assert.Contains(monoSamples, s => Math.Abs(s) > 0.1f);
        }
        finally
        {
            if (File.Exists(filePath)) File.Delete(filePath);
        }
    }
}
