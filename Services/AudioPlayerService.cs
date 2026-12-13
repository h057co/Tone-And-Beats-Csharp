using System.IO;
using NAudio.Wave;
using AudioAnalyzer.Interfaces;
using AudioAnalyzer.Models;
using MediaInfo;

namespace AudioAnalyzer.Services;

public class AudioPlayerService : IAudioPlayerService
{
    private IWavePlayer? _waveOut;
    private WaveStream? _audioFile;
    private bool _disposed;

    public event EventHandler<PlaybackState>? PlaybackStateChanged;

    public PlaybackState State => _waveOut?.PlaybackState ?? PlaybackState.Stopped;
    public TimeSpan Position => _audioFile?.CurrentTime ?? TimeSpan.Zero;
    public TimeSpan Duration => _audioFile?.TotalTime ?? TimeSpan.Zero;
    public string? CurrentFile { get; private set; }

    private void OnPlaybackStopped(object? sender, StoppedEventArgs e)
    {
        PlaybackStateChanged?.Invoke(this, PlaybackState.Stopped);
    }

    public void LoadFile(string filePath)
    {
        Stop();
        DisposeAudio();

        if (!System.IO.File.Exists(filePath))
            throw new System.IO.FileNotFoundException("Audio file not found", filePath);

        try
        {
            var (_, waveStream) = AudioReaderFactory.CreateReader(filePath);
            _audioFile = waveStream;

            IWavePlayer player;
            try
            {
                // Try modern WasapiOut in Shared mode first for ultra-low latency & clean digital output
                var wasapi = new WasapiOut(NAudio.CoreAudioApi.AudioClientShareMode.Shared, 100);
                wasapi.Init(_audioFile);
                player = wasapi;
                LoggerService.Log($"AudioPlayerService - Initialized WasapiOut (Shared, low latency) for: {filePath}");
            }
            catch (Exception wasapiEx)
            {
                // Fallback seamlessly to WaveOutEvent for legacy drivers, unusual sample rates, or exotic devices
                LoggerService.Log($"AudioPlayerService - WasapiOut fallback ({wasapiEx.Message}), using WaveOutEvent for broad compatibility");
                var waveOut = new WaveOutEvent();
                waveOut.Init(_audioFile);
                player = waveOut;
            }

            _waveOut = player;
            _waveOut.PlaybackStopped += OnPlaybackStopped;
            CurrentFile = filePath;
        }
        catch (Exception ex)
        {
            throw new InvalidOperationException($"Cannot load audio file: {ex.Message}", ex);
        }
    }

    public void Play()
    {
        _waveOut?.Play();
        PlaybackStateChanged?.Invoke(this, PlaybackState.Playing);
    }

    public void Pause()
    {
        _waveOut?.Pause();
        PlaybackStateChanged?.Invoke(this, PlaybackState.Paused);
    }

    public void Stop()
    {
        _waveOut?.Stop();
        PlaybackStateChanged?.Invoke(this, PlaybackState.Stopped);
    }

    public void UnloadFile()
    {
        Stop();
        DisposeAudio();
        CurrentFile = null;
    }

    public void Seek(TimeSpan position)
    {
        if (_audioFile != null)
        {
            _audioFile.CurrentTime = position;
        }
    }

    public void SetVolume(float volume)
    {
        if (_waveOut != null)
        {
            _waveOut.Volume = Math.Clamp(volume, 0f, 1f);
        }
    }

    public float GetSampleRate()
    {
        return _audioFile?.WaveFormat.SampleRate ?? 44100;
    }

    public int GetChannelCount()
    {
        return _audioFile?.WaveFormat.Channels ?? 2;
    }

    public AudioFileInfo? GetAudioFileInfo()
    {
        try
        {
            LoggerService.Log("GetAudioFileInfo() - Iniciando");

            if (_audioFile == null)
            {
                LoggerService.Log("GetAudioFileInfo() - _audioFile es NULL");
                return null;
            }

            var info = new AudioFileInfo();

            if (!string.IsNullOrEmpty(CurrentFile))
            {
                try
                {
                    var mediaInfo = new MediaInfoWrapper(CurrentFile);
                    if (mediaInfo.Success && mediaInfo.AudioStreams.Any())
                    {
                        var audioStream = mediaInfo.AudioStreams.First();
                        info.FileType = audioStream.Format;
                        info.SampleRate = (int)audioStream.SamplingRate;
                        info.BitDepth = audioStream.BitDepth;
                        // info.Channels se obtendrá del fallback de NAudio
                        
                        info.Bitrate = (int)(audioStream.Bitrate / 1000);
                        info.BitrateMode = audioStream.BitrateMode.ToString();
                        
                        LoggerService.Log($"GetAudioFileInfo() - MediaInfo extraído con éxito.");
                    }
                }
                catch (Exception ex)
                {
                    LoggerService.Log($"GetAudioFileInfo() - MediaInfo error: {ex.Message}");
                }
            }

            // Fallbacks si MediaInfo no pudo obtener los datos
            var format = _audioFile.WaveFormat;
            if (string.IsNullOrEmpty(info.FileType)) 
                info.FileType = Path.GetExtension(CurrentFile)?.ToUpper().TrimStart('.') ?? "Unknown";
            if (info.SampleRate == 0) info.SampleRate = format.SampleRate;
            if (info.BitDepth == 0) info.BitDepth = format.BitsPerSample;
            if (info.Channels == 0) info.Channels = format.Channels;

            // Fallback para bitrate si MediaInfo no lo detectó
            if (info.Bitrate == 0 && _audioFile.TotalTime.TotalSeconds > 0 && !string.IsNullOrEmpty(CurrentFile) && File.Exists(CurrentFile))
            {
                var fileBytes = new FileInfo(CurrentFile).Length;
                info.Bitrate = (int)Math.Round((fileBytes * 8.0) / (_audioFile.TotalTime.TotalSeconds * 1000.0));
            }

            LoggerService.Log($"GetAudioFileInfo() - Final Properties -> Type:{info.FileType}, SR:{info.SampleRate}, BD:{info.BitDepth}, Ch:{info.Channels}, Bitrate:{info.Bitrate}kbps");

            return info;
        }
        catch (Exception ex)
        {
            LoggerService.Log($"GetAudioFileInfo() - ERROR: {ex.Message}");
            return null;
        }
    }

    private void DisposeAudio()
    {
        if (_waveOut != null)
        {
            _waveOut.PlaybackStopped -= OnPlaybackStopped;
            _waveOut.Dispose();
            _waveOut = null;
        }
        
        _audioFile?.Dispose();
        _audioFile = null;
    }

    public void Dispose()
    {
        if (!_disposed)
        {
            DisposeAudio();
            _disposed = true;
        }
        GC.SuppressFinalize(this);
    }
}