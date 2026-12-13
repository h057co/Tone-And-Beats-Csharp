using System;
using System.Collections.Generic;
using System.IO;
using System.Threading;
using System.Threading.Tasks;
using AudioAnalyzer.Interfaces;
using AudioAnalyzer.Models;
using AudioAnalyzer.Services;
using NAudio.Wave;
using Xunit;

namespace AudioAnalyzer.Tests;

public class AudioAnalysisPipelineTests
{
    private string CreateTestWavFile(int sampleRate, int channels, int durationSeconds)
    {
        var tempFile = Path.Combine(Path.GetTempPath(), $"pipeline_test_{sampleRate}_{Guid.NewGuid():N}.wav");
        var waveFormat = new WaveFormat(sampleRate, 16, channels);

        using (var writer = new WaveFileWriter(tempFile, waveFormat))
        {
            int totalSamples = sampleRate * durationSeconds;
            for (int i = 0; i < totalSamples; i++)
            {
                short sample = (short)(Math.Sin(2 * Math.PI * 440.0 * i / sampleRate) * 16000);
                for (int c = 0; c < channels; c++)
                {
                    writer.WriteSample(sample / 32768f);
                }
            }
        }

        return tempFile;
    }

    private class FakeBpmDetector : IBpmDetectorService
    {
        public double ExpectedBpm { get; set; } = 124.0;
        public double ExpectedAltBpm { get; set; } = 62.0;
        public bool ShouldThrow { get; set; } = false;

        public Task<BpmAnalysisResult?> DetectFullAnalysisAsync(string filePath, IProgress<int>? progress = null, BpmRangeProfile profile = BpmRangeProfile.Auto, CancellationToken cancellationToken = default)
        {
            if (ShouldThrow) 
                return Task.FromException<BpmAnalysisResult?>(new InvalidOperationException("Simulated BPM detection failure"));
            progress?.Report(100);
            return Task.FromResult<BpmAnalysisResult?>(new BpmAnalysisResult
            {
                PrimaryBpm = ExpectedBpm,
                AlternateBpms = new List<double> { ExpectedAltBpm },
                Confidence = 0.95
            });
        }

        public Task<(double PrimaryBpm, double AlternativeBpm)> DetectBpmAsync(string filePath, IProgress<int>? progress = null, BpmRangeProfile profile = BpmRangeProfile.Auto)
        {
            return Task.FromResult((ExpectedBpm, ExpectedAltBpm));
        }

        public (double PrimaryBpm, double AlternativeBpm) DetectBpm(string filePath, IProgress<int>? progress = null, BpmRangeProfile profile = BpmRangeProfile.Auto)
        {
            return (ExpectedBpm, ExpectedAltBpm);
        }

        public Task<(double PrimaryBpm, double AlternativeBpm)> DetectBpmAsync(float[] monoSamples, int sampleRate, IProgress<int>? progress = null, BpmRangeProfile profile = BpmRangeProfile.Auto)
        {
            return Task.FromResult((ExpectedBpm, ExpectedAltBpm));
        }
    }

    private class FakeKeyDetector : IKeyDetector
    {
        public string ExpectedKey { get; set; } = "C minor";
        public string ExpectedAltKey { get; set; } = "Eb major";
        public double ExpectedConfidence { get; set; } = 0.88;
        public bool ShouldThrow { get; set; } = false;
        public int ReceivedSampleRate { get; private set; }
        public int ReceivedSampleCount { get; private set; }

        public Task<KeyDetectionResult> DetectKeyAsync(string filePath, IProgress<int>? progress = null)
        {
            return Task.FromResult(new KeyDetectionResult(ExpectedKey, ExpectedConfidence, 1.5, ExpectedAltKey));
        }

        public Task<KeyDetectionResult> DetectKeyAsync(float[] monoSamples, int sampleRate, IProgress<int>? progress = null, CancellationToken cancellationToken = default)
        {
            if (ShouldThrow) throw new InvalidOperationException("Simulated Key detection failure");
            ReceivedSampleRate = sampleRate;
            ReceivedSampleCount = monoSamples.Length;
            progress?.Report(100);

            return Task.FromResult(new KeyDetectionResult(
                Key: ExpectedKey,
                Confidence: ExpectedConfidence,
                TuningOffsetCents: 1.5,
                AlternativeKey: ExpectedAltKey
            ));
        }
    }

    private class FakeWaveformAnalyzer : IWaveformAnalyzerService
    {
        public bool ShouldThrow { get; set; } = false;
        public int ReceivedSampleRate { get; private set; }

        public Task<WaveformData> AnalyzeAsync(float[] monoSamples, int sampleRate, double? globalBpm = null, IProgress<int>? progress = null, CancellationToken cancellationToken = default)
        {
            if (ShouldThrow) throw new InvalidOperationException("Simulated Waveform analysis failure");
            ReceivedSampleRate = sampleRate;
            progress?.Report(100);

            return Task.FromResult(new WaveformData
            {
                WaveformPoints = new List<double[]> { new double[] { 0.1, 0.5, 0.9, 0.3 } },
                SampleRate = sampleRate,
                Duration = 1.0
            });
        }

        public Task<WaveformData> AnalyzeAsync(string filePath, double? globalBpm = null)
        {
            return Task.FromResult(new WaveformData { Duration = 1.0, SampleRate = 44100 });
        }

        public WaveformData Analyze(string filePath, double? globalBpm = null)
        {
            return new WaveformData { Duration = 1.0, SampleRate = 44100 };
        }
    }

    private class FakeLoudnessAnalyzer : ILoudnessAnalyzerService
    {
        public bool ShouldThrow { get; set; } = false;
        public double ExpectedLufs { get; set; } = -14.2;

        public Task<LoudnessResult> AnalyzeAsync(string filePath, IProgress<int>? progress = null, CancellationToken cancellationToken = default)
        {
            if (ShouldThrow) 
                return Task.FromException<LoudnessResult>(new InvalidOperationException("Simulated Loudness analysis failure"));
            progress?.Report(100);

            return Task.FromResult(new LoudnessResult
            {
                IntegratedLufs = ExpectedLufs,
                LoudnessRange = 6.5,
                TruePeak = -1.1,
                HasError = false
            });
        }
    }

    [Fact]
    public async Task AnalyzeAudioAsync_WithSyntheticWavFile_ExecutesPipelineAndAssemblesReport()
    {
        var filePath = CreateTestWavFile(44100, 2, 1);
        var bpmFake = new FakeBpmDetector();
        var keyFake = new FakeKeyDetector();
        var waveFake = new FakeWaveformAnalyzer();
        var loudFake = new FakeLoudnessAnalyzer();
        var audioProvider = new AudioDataProvider();

        var pipeline = new AudioAnalysisPipeline(bpmFake, keyFake, waveFake, loudFake, audioProvider);

        var reportedProgress = new List<int>();
        var progress = new Progress<int>(reportedProgress.Add);

        try
        {
            var report = await pipeline.AnalyzeAudioAsync(filePath, progress);

            Assert.NotNull(report);
            Assert.Equal(124.0, report.Bpm);
            Assert.Equal(62.0, report.AlternativeBpm);
            Assert.Equal("C", report.Key);
            Assert.Equal("minor", report.Mode);
            Assert.Equal("Eb", report.AlternativeKey);
            Assert.Equal("major", report.AlternativeMode);
            Assert.Equal(0.88, report.KeyConfidence, precision: 2);
            Assert.Equal(-14.2, report.Loudness.IntegratedLufs);
            Assert.NotNull(report.Waveform);

            // Verify progress reached completion range
            Assert.Contains(reportedProgress, p => p >= 90);
        }
        finally
        {
            if (File.Exists(filePath)) File.Delete(filePath);
        }
    }

    [Fact]
    public async Task AnalyzeAudioAsync_WhenAnalyzerFails_ContinuesResilientlyWithoutCrashing()
    {
        var filePath = CreateTestWavFile(44100, 1, 1);
        var bpmFake = new FakeBpmDetector { ShouldThrow = true }; // Simulate failure in BPM
        var keyFake = new FakeKeyDetector();
        var waveFake = new FakeWaveformAnalyzer();
        var loudFake = new FakeLoudnessAnalyzer { ShouldThrow = true }; // Simulate failure in Loudness
        var audioProvider = new AudioDataProvider();

        var pipeline = new AudioAnalysisPipeline(bpmFake, keyFake, waveFake, loudFake, audioProvider);

        try
        {
            var report = await pipeline.AnalyzeAudioAsync(filePath);

            Assert.NotNull(report);
            // Key and Waveform should still have succeeded
            Assert.Equal("C", report.Key);
            Assert.Equal("minor", report.Mode);
            Assert.NotNull(report.Waveform);
            // BPM and Loudness were resilient to errors
            Assert.Equal(0, report.Bpm);
            Assert.False(report.Loudness.IsValid);
        }
        finally
        {
            if (File.Exists(filePath)) File.Delete(filePath);
        }
    }

    [Fact]
    public async Task AnalyzeAudioAsync_HighResSampleRate96k_LoadsAndProcessesSuccessfully()
    {
        var filePath = CreateTestWavFile(96000, 2, 1);
        var bpmFake = new FakeBpmDetector();
        var keyFake = new FakeKeyDetector();
        var waveFake = new FakeWaveformAnalyzer();
        var loudFake = new FakeLoudnessAnalyzer();
        var audioProvider = new AudioDataProvider();

        var pipeline = new AudioAnalysisPipeline(bpmFake, keyFake, waveFake, loudFake, audioProvider);

        try
        {
            var report = await pipeline.AnalyzeAudioAsync(filePath);

            Assert.NotNull(report);
            Assert.Equal(96000, keyFake.ReceivedSampleRate);
            Assert.Equal(96000, waveFake.ReceivedSampleRate);
            Assert.InRange(keyFake.ReceivedSampleCount, 95900, 96100);
        }
        finally
        {
            if (File.Exists(filePath)) File.Delete(filePath);
        }
    }

    [Fact]
    public async Task AnalysisOrchestrator_WhenCanceled_ThrowsOperationCanceledException()
    {
        var filePath = CreateTestWavFile(44100, 2, 1);
        var bpmFake = new FakeBpmDetector();
        var keyFake = new FakeKeyDetector();
        var waveFake = new FakeWaveformAnalyzer();
        var loudFake = new FakeLoudnessAnalyzer();
        var audioProvider = new AudioDataProvider();
        var pipeline = new AudioAnalysisPipeline(bpmFake, keyFake, waveFake, loudFake, audioProvider);
        var orchestrator = new AnalysisOrchestrator(pipeline);

        using var cts = new System.Threading.CancellationTokenSource();
        cts.Cancel();

        try
        {
            await Assert.ThrowsAnyAsync<OperationCanceledException>(async () =>
            {
                await orchestrator.RunAnalysisAsync(filePath, BpmRangeProfile.Auto, (_, _) => { }, cts.Token);
            });
        }
        finally
        {
            if (File.Exists(filePath)) File.Delete(filePath);
        }
    }
}
