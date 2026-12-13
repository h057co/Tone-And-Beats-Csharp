using System.IO;
using System.Linq;
using System.Windows;
using System.Windows.Input;
using AudioAnalyzer.Commands;
using AudioAnalyzer.Infrastructure;
using AudioAnalyzer.Interfaces;
using AudioAnalyzer.Models;
using AudioAnalyzer.Services;
using System.Reflection;
using AudioAnalyzer.Themes;

namespace AudioAnalyzer.ViewModels;

public class MainViewModel : ViewModelBase
{
    private readonly IPlaybackController _playbackController;
    private readonly IFilePickerService _filePickerService;
    private readonly IMessageBoxService _messageBoxService;
    private readonly IAnalysisOrchestrator _analysisOrchestrator;
    private readonly IToneGeneratorService _toneGeneratorService;
    private readonly IUpdateService _updateService;
    private readonly IKeyDisplayService _keyDisplayService;
    private readonly ILoggerService _logger;
    private readonly MetadataWriter _metadataWriter;

    private string _fileName = "No file selected";
    private bool _isFileSelected = false;
    private string _positionText = "00:00";
    private string _durationText = "00:00";
    private string _bpmText = "--";
    private string _alternativeBpmText = "";
    private string _keyText = "--";
    private string _modeText = "";
    private string _bpmConfidence = "";
    private string _keyConfidence = "";
    private string _tuningText = "";
    private string _statusText = "Ready";
    private string _statusState = "Normal";
    private double _analysisProgress;
    private bool _isAnalysisProgressVisible;
    private bool _arePlaybackControlsEnabled;
    private bool _isAnalyzeButtonEnabled;
    private bool _isSaveMetadataEnabled;
    private bool _isAnalyzingInProgress = false;
    private string? _pendingFilePath = null;
    private WaveformData? _waveformData;
    private RelayCommand? _browseCommand;
    private RelayCommand? _playCommand;
    private RelayCommand? _pauseCommand;
    private RelayCommand? _stopCommand;
    private RelayCommand? _saveMetadataCommand;
    private AsyncRelayCommand? _analyzeCommand;
    private RelayCommand? _cycleThemeCommand;
    private RelayCommand? _openUrlCommand;
    private double _originalBpm;
    private double _displayBpm;
    private BpmAnalysisResult? _bpmAnalysisResult;
    private RelayCommand? _swapBpmCommand;
    private double _originalAlternativeBpm;  // Almacena el BPM alternativo original detectado
    private bool _hasSwappedBpm;              // Tracking: true si el usuario ha intercambiado
    private BpmRangeProfile _selectedBpmProfile = BpmRangeProfile.Auto;
    private string _audioFileType = "";
    private string _sampleRateText = "";
    private string _bitDepthText = "";
    private string _channelsText = "";
    private string _bitrateText = "";
    private string _bitrateModeText = "";
    private AudioFileInfo? _currentAudioInfo;
    private int _keyIndex = -1;
    private string _alternativeKey = "";
    private string _alternativeMode = "";
    private string _originalKey = "";
    private string _originalMode = "";
    private bool _hasSwappedKey = false;
    private bool _showRelativeKey = false;
    private LoudnessResult? _loudnessResult;
    private bool _isLoudnessVisible = false;
    private double _keyConfidenceValue = 0;
    private bool _isTuningOff = false;
    private bool _isKeyboardOverlayVisible = false;
    private bool _isPlayingScale = false;
    private RelayCommand? _toggleKeyboardCommand;
    private RelayCommand? _playScaleCommand;
    private RelayCommand? _closeKeyboardCommand;
    private RelayCommand? _toggleKeyDisplayCommand;
    private RelayCommand? _swapKeyCommand;
    private readonly IDependencyService _dependencyService;

    // Dependency Properties
    private bool _isDownloading;
    public bool IsDownloading
    {
        get => _isDownloading;
        set => SetProperty(ref _isDownloading, value);
    }

    private double _downloadProgress;
    public double DownloadProgress
    {
        get => _downloadProgress;
        set => SetProperty(ref _downloadProgress, value);
    }

    private bool _isDependencyMissing;
    public bool IsDependencyMissing
    {
        get => _isDependencyMissing;
        set => SetProperty(ref _isDependencyMissing, value);
    }

    public string AppVersion { get; }

    public MainViewModel(
        IPlaybackController playbackController,
        IFilePickerService filePickerService,
        IMessageBoxService messageBoxService,
        IAnalysisOrchestrator analysisOrchestrator,
        IToneGeneratorService toneGeneratorService,
        IDependencyService dependencyService,
        IUpdateService updateService,
        IKeyDisplayService keyDisplayService,
        ILoggerService logger,
        MetadataWriter? metadataWriter = null)
    {
        _playbackController = playbackController;
        _filePickerService = filePickerService;
        _messageBoxService = messageBoxService;
        _analysisOrchestrator = analysisOrchestrator;
        _toneGeneratorService = toneGeneratorService;
        _dependencyService = dependencyService;
        _updateService = updateService;
        _keyDisplayService = keyDisplayService;
        _logger = logger;
        _metadataWriter = metadataWriter ?? new MetadataWriter();

        var version = Assembly.GetExecutingAssembly().GetName().Version;
        AppVersion = version != null ? $"v{version.Major}.{version.Minor}.{version.Build}" : "v1.3.0";

        ResolveDependenciesCommand = new AsyncRelayCommand(async () => await ResolveDependenciesAsync());

        // Check dependencies on startup
        if (!_dependencyService.IsFFmpegAvailable())
        {
            IsDependencyMissing = true;
        }

        _playbackController.StatusChanged += status => StatusText = status;
        _playbackController.PositionTextChanged += (pos, dur) => 
        {
            PositionText = pos;
            DurationText = dur;
            WaveformPosition = _playbackController.Position.TotalSeconds;
        };
        _playbackController.PlaybackStateChanged += OnPlaybackStateChanged;
        ThemeManager.ThemeChanged += (_, _) => OnPropertyChanged(nameof(CurrentThemeTooltip));
    }

    public AsyncRelayCommand ResolveDependenciesCommand { get; }
    public IUpdateService UpdateService => _updateService;

    private async Task ResolveDependenciesAsync()
    {
        if (IsDownloading) return;

        try
        {
            IsDownloading = true;
            DownloadProgress = 0;
            
            var progress = new Progress<double>(p => DownloadProgress = p);
            await _dependencyService.DownloadFFmpegAsync(progress);
            
            IsDependencyMissing = false;
            _messageBoxService.ShowInfo("FFmpeg dependencies resolved successfully.", "Success");
        }
        catch (Exception ex)
        {
            _logger.Log("MainViewModel.ResolveDependenciesAsync - Error: " + ex.Message);
            _messageBoxService.ShowError("Failed to download FFmpeg: " + ex.Message, "Error");
        }
        finally
        {
            IsDownloading = false;
        }
    }

    public string FileName
    {
        get => _fileName;
        set => SetProperty(ref _fileName, value);
    }

    /// <summary>
    /// Semantic flag: true when a valid audio file is loaded.
    /// The View uses this with DataTrigger to switch FileNameForeground color.
    /// </summary>
    public bool IsFileSelected
    {
        get => _isFileSelected;
        set => SetProperty(ref _isFileSelected, value);
    }

    public bool IsRelativeModeActive
    {
        get => _showRelativeKey;
        set
        {
            if (_showRelativeKey != value)
            {
                _showRelativeKey = value;
                OnPropertyChanged(nameof(IsRelativeModeActive));
                OnPropertyChanged(nameof(KeyDisplayText));
                OnPropertyChanged(nameof(CurrentTonicIndex));
                OnPropertyChanged(nameof(ScaleNotes));
            }
        }
    }

    public string PositionText
    {
        get => _positionText;
        set => SetProperty(ref _positionText, value);
    }

    public string DurationText
    {
        get => _durationText;
        set => SetProperty(ref _durationText, value);
    }

    public string AudioFileType
    {
        get => _audioFileType;
        set => SetProperty(ref _audioFileType, value);
    }

    public string SampleRateText
    {
        get => _sampleRateText;
        set => SetProperty(ref _sampleRateText, value);
    }

    public string BitDepthText
    {
        get => _bitDepthText;
        set => SetProperty(ref _bitDepthText, value);
    }

    public string ChannelsText
    {
        get => _channelsText;
        set => SetProperty(ref _channelsText, value);
    }

    public string BitrateText
    {
        get => _bitrateText;
        set => SetProperty(ref _bitrateText, value);
    }

    public string BitrateModeText
    {
        get => _bitrateModeText;
        set => SetProperty(ref _bitrateModeText, value);
    }

    public string AudioInfoSummary => BuildAudioInfoSummary();

    private string BuildAudioInfoSummary()
    {
        if (_currentAudioInfo == null)
            return "No file loaded";

        var parts = new List<string>();

        parts.Add(_currentAudioInfo.FileType ?? "Unknown");

        if (_currentAudioInfo.SampleRate > 0)
            parts.Add($"{_currentAudioInfo.SampleRate} Hz");

        if (_currentAudioInfo.BitDepth > 0)
            parts.Add($"{_currentAudioInfo.BitDepth}-bit");

        if (_currentAudioInfo.Bitrate > 0)
        {
            var bitrateInfo = $"{_currentAudioInfo.Bitrate} kbps";
            if (!string.IsNullOrEmpty(_currentAudioInfo.BitrateMode))
                bitrateInfo += $" {_currentAudioInfo.BitrateMode}";
            parts.Add(bitrateInfo);
        }

        if (_currentAudioInfo.Channels > 0)
            parts.Add(_currentAudioInfo.ChannelsDisplay);

        return string.Join(" • ", parts);
    }

    public string FooterText => BuildFooterText();

    private string BuildFooterText()
    {
        if (_currentAudioInfo == null)
            return "READY TO ANALYZE";

        return $"SAMPLE RATE: {_currentAudioInfo.SampleRate} Hz | BIT DEPTH: {_currentAudioInfo.BitDepth}-bit | CHANNELS: {_currentAudioInfo.ChannelsDisplay}";
    }

    private string _headroomText = "--";
    public string HeadroomText
    {
        get => _headroomText;
        set => SetProperty(ref _headroomText, value);
    }

    public string BpmText
    {
        get => _bpmText;
        set
        {
            if (SetProperty(ref _bpmText, value))
                OnPropertyChanged(nameof(BpmDisplayText));
        }
    }

    public string BpmDisplayText
    {
        get
        {
            if (_displayBpm <= 0) return _bpmText;
            return _displayBpm.ToString("F1");
        }
    }

    public string AlternativeBpmText
    {
        get => _alternativeBpmText;
        set => SetProperty(ref _alternativeBpmText, value);
    }

    public Dictionary<BpmRangeProfile, string> AvailableBpmProfiles { get; } = new Dictionary<BpmRangeProfile, string>
    {
        { BpmRangeProfile.Auto, "Auto (Recomendado)" },
        { BpmRangeProfile.Low_50_100, "Low (50 - 100 BPM)" },
        { BpmRangeProfile.Mid_75_150, "Mid (75 - 150 BPM)" },
        { BpmRangeProfile.High_100_200, "High (100 - 200 BPM)" },
        { BpmRangeProfile.VeryHigh_150_300, "Very High (150 - 300 BPM)" }
    };

    public BpmRangeProfile SelectedBpmProfile
    {
        get => _selectedBpmProfile;
        set => SetProperty(ref _selectedBpmProfile, value);
    }

    /// <summary>
    /// Semantic flag: true when BPM has been swapped.
    /// The View uses this with DataTrigger to apply modified styling.
    /// </summary>
    public bool IsBpmModified => _hasSwappedBpm;

    /// <summary>
    /// Retorna true cuando hay un BPM alternativo válido para intercambiar.
    /// </summary>
    public bool CanSwapBpm => _originalAlternativeBpm > 0 && _originalAlternativeBpm != _originalBpm;

    /// <summary>
    /// Retorna true cuando el usuario ha activado el intercambio BPM.
    /// La View usa esto para mostrar el botón ⇄ en estado "activo".
    /// </summary>
    public bool IsSwapped => _hasSwappedBpm;

    /// <summary>
    /// Retorna true cuando el BPM fue intercambiado (swap), distinto de ajuste ×2/÷2.
    /// La View usa esto para aplicar BpmSwappedBrush en lugar de BpmModifiedBrush.
    /// </summary>
    public bool IsBpmSwapped => _hasSwappedBpm;

    public string KeyText
    {
        get => _keyText;
        set => SetProperty(ref _keyText, value);
    }

    public string ModeText
    {
        get => _modeText;
        set => SetProperty(ref _modeText, value);
    }

    public string BpmConfidence
    {
        get => _bpmConfidence;
        set => SetProperty(ref _bpmConfidence, value);
    }

    public string KeyConfidence
    {
        get => _keyConfidence;
        set => SetProperty(ref _keyConfidence, value);
    }

    public string TuningText
    {
        get => _tuningText;
        set => SetProperty(ref _tuningText, value);
    }

    public LoudnessResult? LoudnessResult
    {
        get => _loudnessResult;
        set
        {
            SetProperty(ref _loudnessResult, value);
            OnPropertyChanged(nameof(LoudnessIntegratedDisplay));
            OnPropertyChanged(nameof(LoudnessLraDisplay));
            OnPropertyChanged(nameof(LoudnessTruePeakDisplay));
            OnPropertyChanged(nameof(LoudnessIntegratedLevel));
            OnPropertyChanged(nameof(LoudnessTruePeakLevel));
        }
    }

    public bool IsLoudnessVisible
    {
        get => _isLoudnessVisible;
        set => SetProperty(ref _isLoudnessVisible, value);
    }

    public string LoudnessIntegratedDisplay => _loudnessResult?.IntegratedDisplay ?? "--";
    public string LoudnessLraDisplay => _loudnessResult?.LraDisplay ?? "--";
    public string LoudnessTruePeakDisplay => _loudnessResult?.TruePeakDisplay ?? "--";

    /// <summary>
    /// Semantic level for LUFS Integrated: "Good", "Warning", "Danger", or "None".
    /// The View uses LevelToBrushConverter to map this to the appropriate color.
    /// </summary>
    public string LoudnessIntegratedLevel
    {
        get
        {
            if (_loudnessResult == null) return "None";
            if (_loudnessResult.HasError) return "Error";
            if (!_loudnessResult.IsValid) return "None";

            if (_loudnessResult.IntegratedLufs >= -12)
                return "Danger";   // Too loud

            if (_loudnessResult.IntegratedLufs >= -16)
                return "Warning";  // Caution

            return "Good";         // OK
        }
    }

    /// <summary>
    /// Semantic level for True Peak: "Good", "Warning", "Danger", or "None".
    /// The View uses LevelToBrushConverter to map this to the appropriate color.
    /// </summary>
    public string LoudnessTruePeakLevel
    {
        get
        {
            if (_loudnessResult == null) return "None";
            if (_loudnessResult.HasError) return "Error";
            if (!_loudnessResult.HasTruePeak) return "None";

            if (_loudnessResult.TruePeak >= 0)
                return "Danger";   // Clipping

            if (_loudnessResult.TruePeak > -1)
                return "Warning";  // Close to clipping

            return "Good";         // OK
        }
    }

    private static readonly string[] NoteNames = { "C", "C#", "D", "D#", "E", "F", "F#", "G", "G#", "A", "A#", "B" };

    public bool[] ScaleNotes => _keyDisplayService.CalculateScaleNotes(_keyIndex, _modeText, _showRelativeKey);

    public int CurrentTonicIndex => _keyDisplayService.GetCurrentTonicIndex(_keyIndex, _modeText, _showRelativeKey);

    public string KeyDisplayText => _keyDisplayService.GetKeyDisplayText(_keyText, _modeText, _keyIndex, _showRelativeKey);

    public void ToggleKeyDisplay()
    {
        if (string.IsNullOrEmpty(_keyText) || _keyText == "--") return;
        
        IsRelativeModeActive = !IsRelativeModeActive;

        if (IsPlayingScale)
        {
            StartScalePlayback(); // Restart to follow new tonic/scale
        }
    }

    public void SwapKeyValues()
    {
        if (string.IsNullOrEmpty(_alternativeKey)) return;

        if (_hasSwappedKey)
        {
            KeyText = _originalKey;
            ModeText = _originalMode;
            _hasSwappedKey = false;
        }
        else
        {
            KeyText = _alternativeKey;
            ModeText = _alternativeMode;
            _hasSwappedKey = true;
        }

        _keyIndex = Array.IndexOf(NoteNames, KeyText);
        IsRelativeModeActive = false; // Reset to absolute view
        OnPropertyChanged(nameof(KeyDisplayText));
        OnPropertyChanged(nameof(CurrentTonicIndex));
        OnPropertyChanged(nameof(ScaleNotes));
        
        if (IsPlayingScale)
        {
            StartScalePlayback(); // Restart with new Key
        }
    }

    public string StatusText
    {
        get => _statusText;
        set => SetProperty(ref _statusText, value);
    }

    /// <summary>
    /// Semantic state: "Normal", "Success", or "Error".
    /// The View uses DataTriggers to map these to StatusForegroundBrush, StatusSuccessBrush, StatusErrorBrush.
    /// </summary>
    public string StatusState
    {
        get => _statusState;
        set => SetProperty(ref _statusState, value);
    }

    public double AnalysisProgress
    {
        get => _analysisProgress;
        set => SetProperty(ref _analysisProgress, value);
    }

    public bool IsAnalysisProgressVisible
    {
        get => _isAnalysisProgressVisible;
        set => SetProperty(ref _isAnalysisProgressVisible, value);
    }

    public bool ArePlaybackControlsEnabled
    {
        get => _arePlaybackControlsEnabled;
        set
        {
            if (SetProperty(ref _arePlaybackControlsEnabled, value))
            {
                PlayCommand.RaiseCanExecuteChanged();
                PauseCommand.RaiseCanExecuteChanged();
                StopCommand.RaiseCanExecuteChanged();
            }
        }
    }

    public bool IsKeyboardOverlayVisible
    {
        get => _isKeyboardOverlayVisible;
        set 
        {
            if (SetProperty(ref _isKeyboardOverlayVisible, value))
            {
                // If closing overlay, stop scale playback
                if (!value && IsPlayingScale)
                {
                    IsPlayingScale = false;
                }
            }
        }
    }

    public bool IsPlayingScale
    {
        get => _isPlayingScale;
        set 
        {
            if (SetProperty(ref _isPlayingScale, value))
            {
                if (_isPlayingScale)
                {
                    StartScalePlayback();
                }
                else
                {
                    StopScalePlayback();
                }
            }
        }
    }

    private void StartScalePlayback()
    {
        if (_displayBpm <= 0 || _keyIndex < 0)
        {
            IsPlayingScale = false;
            return;
        }

        ApplyPlaybackVolume();

        _toneGeneratorService.StartScalePlayback(_displayBpm, ScaleNotes, CurrentTonicIndex);
    }

    private void StopScalePlayback()
    {
        _toneGeneratorService.StopScalePlayback();

        ApplyPlaybackVolume();
    }

    /// <summary>
    /// Aplica a la pista y al tono de la escala el volumen elegido por el usuario (0 en silencio).
    /// Mientras suena la escala, la pista baja a la mitad (-6 dB).
    /// </summary>
    private void ApplyPlaybackVolume()
    {
        float volume = _isMuted ? 0f : _playbackVolume;
        _playbackController.SetVolume(_isPlayingScale ? volume * 0.5f : volume);
        _toneGeneratorService.SetVolume(volume * ScaleToneLevel);
    }

    public RelayCommand ToggleKeyboardCommand => _toggleKeyboardCommand ??= new RelayCommand(() => IsKeyboardOverlayVisible = !IsKeyboardOverlayVisible);
    public RelayCommand CloseKeyboardCommand => _closeKeyboardCommand ??= new RelayCommand(() => IsKeyboardOverlayVisible = false);
    public RelayCommand PlayScaleCommand => _playScaleCommand ??= new RelayCommand(() => IsPlayingScale = !IsPlayingScale);
    public RelayCommand ToggleKeyDisplayCommand => _toggleKeyDisplayCommand ??= new RelayCommand(ToggleKeyDisplay);
    public RelayCommand SwapKeyCommand => _swapKeyCommand ??= new RelayCommand(SwapKeyValues);

    public bool IsAnalyzeButtonEnabled
    {
        get => _isAnalyzeButtonEnabled;
        set => SetProperty(ref _isAnalyzeButtonEnabled, value);
    }

    private double _waveformPosition;
    public double WaveformPosition
    {
        get => _waveformPosition;
        set => SetProperty(ref _waveformPosition, value);
    }

    public WaveformData? WaveformData
    {
        get => _waveformData;
        set => SetProperty(ref _waveformData, value);
    }

    public double KeyConfidenceValue
    {
        get => _keyConfidenceValue;
        set => SetProperty(ref _keyConfidenceValue, value);
    }

    public bool IsTuningOff
    {
        get => _isTuningOff;
        set => SetProperty(ref _isTuningOff, value);
    }

    private bool _hasAnalysisResults;
    public bool HasAnalysisResults
    {
        get => _hasAnalysisResults;
        set => SetProperty(ref _hasAnalysisResults, value);
    }

    public string? FilePath { get; private set; }

    public RelayCommand BrowseCommand
    {
        get => _browseCommand ??= new RelayCommand(ExecuteBrowse, () => true);
        private set => _browseCommand = value;
    }
    public RelayCommand PlayCommand
    {
        get => _playCommand ??= new RelayCommand(ExecutePlay, 
            () => ArePlaybackControlsEnabled && CurrentPlaybackState != NAudio.Wave.PlaybackState.Playing);
        private set => _playCommand = value;
    }
    public RelayCommand PauseCommand
    {
        get => _pauseCommand ??= new RelayCommand(ExecutePause, 
            () => ArePlaybackControlsEnabled && CurrentPlaybackState == NAudio.Wave.PlaybackState.Playing);
        private set => _pauseCommand = value;
    }
    public RelayCommand StopCommand
    {
        get => _stopCommand ??= new RelayCommand(ExecuteStop, 
            () => ArePlaybackControlsEnabled && CurrentPlaybackState != NAudio.Wave.PlaybackState.Stopped);
        private set => _stopCommand = value;
    }
    public AsyncRelayCommand AnalyzeCommand 
    {
        get => _analyzeCommand ??= new AsyncRelayCommand(
            async () => { if (!string.IsNullOrEmpty(FilePath)) await ExecuteAnalyzeAsync(); },
            () => !string.IsNullOrEmpty(FilePath) && !_isAnalyzingInProgress);
        private set => _analyzeCommand = value;
    }

    public RelayCommand CycleThemeCommand
    {
        get => _cycleThemeCommand ??= new RelayCommand(() => ThemeManager.CycleTheme());
        private set => _cycleThemeCommand = value;
    }

    public RelayCommand OpenUrlCommand
    {
        get => _openUrlCommand ??= new RelayCommand(urlObj => 
        {
            if (urlObj is string url && !string.IsNullOrEmpty(url))
            {
                try
                {
                    System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo
                    {
                        FileName = url,
                        UseShellExecute = true
                    });
                }
                catch (Exception ex)
                {
                    _logger.Log($"OpenUrlCommand failed: {ex.Message}");
                }
            }
        });
        private set => _openUrlCommand = value;
    }

    public RelayCommand SwapBpmCommand => _swapBpmCommand ??= new RelayCommand(SwapBpmValues, () => CanSwapBpm);

    // ==========================================
    // GUI / UX: Theme Tooltip
    // ==========================================
    public string CurrentThemeTooltip => $"Tema actual: {ThemeManager.CurrentTheme} (Click para cambiar)";

    // ==========================================
    // GUI / UX: Playback Volume Control & Mute
    // ==========================================
    private const float ScaleToneLevel = 0.25f; // nivel del tono con el volumen al 100 %
    private float _playbackVolume = 1.0f;
    private bool _isMuted = false;
    private float _preMuteVolume = 1.0f;
    private RelayCommand? _toggleMuteCommand;

    public float PlaybackVolume
    {
        get => _playbackVolume;
        set
        {
            if (SetProperty(ref _playbackVolume, Math.Clamp(value, 0f, 1f)))
            {
                if (_isMuted && _playbackVolume > 0f)
                {
                    _isMuted = false;
                    OnPropertyChanged(nameof(IsMuted));
                }
                ApplyPlaybackVolume();
                OnPropertyChanged(nameof(MuteIcon));
                OnPropertyChanged(nameof(VolumePercentText));
            }
        }
    }

    public bool IsMuted
    {
        get => _isMuted;
        set
        {
            if (SetProperty(ref _isMuted, value))
            {
                ApplyPlaybackVolume();
                OnPropertyChanged(nameof(MuteIcon));
                OnPropertyChanged(nameof(VolumePercentText));
            }
        }
    }

    public string MuteIcon => _isMuted || _playbackVolume == 0f ? "🔇" : (_playbackVolume < 0.5f ? "🔉" : "🔊");
    public string VolumePercentText => _isMuted ? "MUTED" : $"{(int)(_playbackVolume * 100)}%";

    public RelayCommand ToggleMuteCommand => _toggleMuteCommand ??= new RelayCommand(() =>
    {
        if (IsMuted)
        {
            IsMuted = false;
            if (PlaybackVolume == 0f)
                PlaybackVolume = _preMuteVolume > 0f ? _preMuteVolume : 0.8f;
        }
        else
        {
            _preMuteVolume = PlaybackVolume;
            IsMuted = true;
        }
    });

    // ==========================================
    // GUI / UX: Analysis Cancellation
    // ==========================================
    private CancellationTokenSource? _analysisCts;
    private RelayCommand? _cancelAnalysisCommand;

    public RelayCommand CancelAnalysisCommand => _cancelAnalysisCommand ??= new RelayCommand(() =>
    {
        if (IsAnalyzingInProgress && _analysisCts != null)
        {
            StatusText = "Cancelando análisis...";
            AnalysisStageText = ">_ CANCELANDO ANÁLISIS...";
            StatusState = "Normal";
            _logger.Log("MainViewModel.CancelAnalysisCommand - Cancel requested by user.");
            _analysisCts.Cancel(); // al final: el análisis puede cerrarse aquí mismo y escribir el estado definitivo
        }
    });

    // ==========================================
    // GUI / UX: Drag & Drop Visual Overlay
    // ==========================================
    private bool _isDragOver;
    public bool IsDragOver
    {
        get => _isDragOver;
        set => SetProperty(ref _isDragOver, value);
    }

    // ==========================================
    // GUI / UX: BPM Multipliers (Discoverable)
    // ==========================================
    private RelayCommand? _doubleBpmCommand;
    private RelayCommand? _halfBpmCommand;
    private RelayCommand? _resetBpmMultiplierCommand;

    public RelayCommand DoubleBpmCommand => _doubleBpmCommand ??= new RelayCommand(() =>
    {
        if (_originalBpm > 0)
        {
            _displayBpm = _originalBpm * 2.0;
            BpmText = _displayBpm.ToString("F1");
            OnPropertyChanged(nameof(BpmDisplayText));
            OnPropertyChanged(nameof(IsBpmModified));
        }
    }, () => HasAnalysisResults && _originalBpm > 0);

    public RelayCommand HalfBpmCommand => _halfBpmCommand ??= new RelayCommand(() =>
    {
        if (_originalBpm > 0)
        {
            _displayBpm = _originalBpm / 2.0;
            BpmText = _displayBpm.ToString("F1");
            OnPropertyChanged(nameof(BpmDisplayText));
            OnPropertyChanged(nameof(IsBpmModified));
        }
    }, () => HasAnalysisResults && _originalBpm > 0);

    public RelayCommand ResetBpmMultiplierCommand => _resetBpmMultiplierCommand ??= new RelayCommand(() =>
    {
        if (_originalBpm > 0)
        {
            _displayBpm = _originalBpm;
            BpmText = _displayBpm.ToString("F1");
            OnPropertyChanged(nameof(BpmDisplayText));
            OnPropertyChanged(nameof(IsBpmModified));
        }
    }, () => HasAnalysisResults && _originalBpm > 0);

    public bool IsAnalyzingInProgress
    {
        get => _isAnalyzingInProgress;
        private set
        {
            if (SetProperty(ref _isAnalyzingInProgress, value))
            {
                OnPropertyChanged(nameof(IsAnalyzingInProgress));
                UpdateTransportCommands();
            }
        }
    }

    private NAudio.Wave.PlaybackState _currentPlaybackState = NAudio.Wave.PlaybackState.Stopped;
    public NAudio.Wave.PlaybackState CurrentPlaybackState
    {
        get => _currentPlaybackState;
        private set
        {
            if (SetProperty(ref _currentPlaybackState, value))
            {
                UpdateTransportCommands();
            }
        }
    }

    private void UpdateTransportCommands()
    {
        PlayCommand.RaiseCanExecuteChanged();
        PauseCommand.RaiseCanExecuteChanged();
        StopCommand.RaiseCanExecuteChanged();
    }

    private string _analysisStageText = "";
    public string AnalysisStageText
    {
        get => _analysisStageText;
        set => SetProperty(ref _analysisStageText, value);
    }

    public bool IsSaveMetadataEnabled
    {
        get => _isSaveMetadataEnabled;
        set
        {
            if (SetProperty(ref _isSaveMetadataEnabled, value))
            {
                SaveMetadataCommand.RaiseCanExecuteChanged();
            }
        }
    }

    public RelayCommand SaveMetadataCommand
    {
        get => _saveMetadataCommand ??= new RelayCommand(ExecuteSaveMetadata, () => IsSaveMetadataEnabled);
        private set => _saveMetadataCommand = value;
    }

    private void ExecuteBrowse()
    {
        var filter = "Audio Files|*.mp3;*.wav;*.ogg;*.flac;*.m4a;*.aac;*.aiff;*.aif;*.wma";
        var filePath = _filePickerService.OpenFile(filter, "Select Audio File");

        if (!string.IsNullOrEmpty(filePath))
        {
            LoadAudioFile(filePath);
        }
    }

    public void LoadAudioFile(string filePath)
    {
        try
        {
            if (!_filePickerService.ValidateAudioFile(filePath))
            {
                _messageBoxService.ShowError("Archivo no válido. Seleccione un archivo de audio válido (MP3, WAV, OGG, FLAC, M4A, AAC, AIFF, WMA).");
                StatusText = "Archivo no válido.";
                return;
            }

            if (_isAnalyzingInProgress)
            {
                if (_pendingFilePath != null)
                {
                    StatusText = "Ya hay archivo en cola. Solo se permite uno.";
                    return;
                }
                
                _pendingFilePath = filePath;
                
                try
                {
                    _playbackController.Stop();
                }
                catch (Exception ex)
                {
                    _logger.Log($"Warning: AudioPlayer Stop failed during file queue - {ex.Message}");
                }
                
                try
                {
                    _playbackController.UnloadFile();
                }
                catch (Exception ex)
                {
                    _logger.Log($"Warning: AudioPlayer Unload failed during file queue - {ex.Message}");
                }
                
                FilePath = null;
                FileName = "Archivo en cola";
                IsFileSelected = false;
                
                StatusText = "Análisis en proceso. Archivo en cola.";
                return;
            }

            // Antes de abrir el archivo: si la carga falla tampoco deben quedar datos del anterior
            ResetAnalysisResults();
            FilePath = filePath;
            _playbackController.LoadFile(filePath);
            ApplyPlaybackVolume();

            FileName = Path.GetFileName(filePath);
            IsFileSelected = true;

            ArePlaybackControlsEnabled = true;
            IsAnalyzeButtonEnabled = true;

            var audioInfo = _playbackController.GetAudioFileInfo();
            _logger.Log($"LoadAudioFile() - audioInfo es null: {audioInfo == null}");
            
            if (audioInfo != null)
            {
                _logger.Log($"LoadAudioFile() - Asignando: Type={audioInfo.FileType}, SR={audioInfo.SampleRate}, BD={audioInfo.BitDepth}, Ch={audioInfo.Channels}, BR={audioInfo.Bitrate}, BRM={audioInfo.BitrateMode}");

                _currentAudioInfo = audioInfo;
                AudioFileType = audioInfo.FileType;
                SampleRateText = audioInfo.SampleRateDisplay;
                BitDepthText = audioInfo.BitDepthDisplay;
                ChannelsText = audioInfo.ChannelsDisplay;
                BitrateText = audioInfo.BitrateDisplay;
                BitrateModeText = audioInfo.BitrateModeDisplay;

                // SetProperty ya notifica - solo AudioInfoSummary necesita notificación manual (es calculated)
                OnPropertyChanged(nameof(AudioInfoSummary));

                StatusText = $"Audio: {audioInfo.FileType} | {audioInfo.SampleRateDisplay} | {audioInfo.BitDepthDisplay} | {audioInfo.BitrateDisplay} | {audioInfo.BitrateModeDisplay} | {audioInfo.ChannelsDisplay}";
            }
            else
            {
                _logger.Log("LoadAudioFile() - audioInfo es null, asignando valores vacios");

                _currentAudioInfo = null;
                AudioFileType = "";
                SampleRateText = "";
                BitDepthText = "";
                ChannelsText = "";
                BitrateText = "";
                BitrateModeText = "";

                OnPropertyChanged(nameof(AudioInfoSummary));
            }

            WaveformPosition = 0;
            CurrentPlaybackState = NAudio.Wave.PlaybackState.Stopped;
            StatusText = "Archivo cargado. Listo para analizar.";
            StatusState = "Normal";
        }
        catch (Exception ex)
        {
            _messageBoxService.ShowError($"Error al cargar archivo: {ex.Message}");
            StatusText = "Error al cargar archivo.";
            StatusState = "Error";
        }
    }

    /// <summary>
    /// Deja todos los resultados de análisis en su estado inicial.
    /// </summary>
    private void ResetAnalysisResults()
    {
        _originalBpm = 0;
        _displayBpm = 0;
        _bpmAnalysisResult = null;
        _originalAlternativeBpm = 0;
        _hasSwappedBpm = false;
        _keyIndex = -1;
        _originalKey = "";
        _originalMode = "";
        _alternativeKey = "";
        _alternativeMode = "";
        _hasSwappedKey = false;
        IsRelativeModeActive = false;

        BpmText = "--";
        AlternativeBpmText = "";
        BpmConfidence = "";
        KeyText = "--";
        ModeText = "";
        KeyConfidence = "";
        KeyConfidenceValue = 0;
        TuningText = "";
        IsTuningOff = false;
        LoudnessResult = null;
        HeadroomText = "--";
        WaveformData = null;
        HasAnalysisResults = false;
        IsSaveMetadataEnabled = false;

        OnPropertyChanged(nameof(BpmDisplayText));
        OnPropertyChanged(nameof(IsBpmModified));
        OnPropertyChanged(nameof(IsSwapped));
        OnPropertyChanged(nameof(IsBpmSwapped));
        OnPropertyChanged(nameof(CanSwapBpm));
        OnPropertyChanged(nameof(KeyDisplayText));
        OnPropertyChanged(nameof(CurrentTonicIndex));
        OnPropertyChanged(nameof(ScaleNotes));
    }

    private void ExecutePlay()
    {
        _playbackController.Play();
        CurrentPlaybackState = _playbackController.State;
    }

    private void ExecutePause()
    {
        _playbackController.Pause();
        CurrentPlaybackState = _playbackController.State;
    }

    private void ExecuteStop()
    {
        _playbackController.Stop();
        CurrentPlaybackState = _playbackController.State;
        WaveformPosition = 0;
    }

    private async Task ExecuteAnalyzeAsync()
    {
        if (string.IsNullOrEmpty(FilePath)) return;

        try
        {
            _playbackController.Stop();
        }
        catch (Exception ex)
        {
            _logger.Log($"Warning: AudioPlayer Stop failed before analysis - {ex.Message}");
        }

        IsAnalyzingInProgress = true;
        AnalysisStageText = ">_ INITIALIZING AUDIO ENGINE...";
        IsAnalyzeButtonEnabled = false;
        IsAnalysisProgressVisible = true;
        AnalysisProgress = 0;

        BpmText = "...";
        KeyText = "...";
        ModeText = "";
        StatusText = "Analizando audio...";
        StatusState = "Normal";

        _analysisCts?.Dispose();
        _analysisCts = new CancellationTokenSource();

        try
        {
            AnalysisProgress = 10;
            AnalysisStageText = ">_ DECODING AUDIO STREAM...";
            StatusText = "Analizando audio...";
            
            // Perform full pipeline analysis via orchestrator with cancellation support
            var report = await _analysisOrchestrator.RunAnalysisAsync(FilePath, SelectedBpmProfile, (p, stage) => 
            {
                AnalysisProgress = p;
                AnalysisStageText = stage;
            }, _analysisCts.Token);

            // El pipeline captura sus errores y devuelve un informe vacío: no es un análisis completo
            if (report.Bpm <= 0 && report.Key == "Unknown" && !(report.Waveform?.Duration > 0))
                throw new InvalidDataException("no se pudo leer audio del archivo.");

            _bpmAnalysisResult = report.BpmResult;
            
            if (_bpmAnalysisResult != null)
            {
                _logger.Log($"ExecuteAnalyze - Essentia BPM: {report.Bpm} (Reinterpreted: {_bpmAnalysisResult.IsReinterpreted})");
            }

            BpmText = report.Bpm > 0 ? report.Bpm.ToString("F1") : "--";
            AlternativeBpmText = report.AlternativeBpm > 0 && report.AlternativeBpm != report.Bpm ? $"Alt: {report.AlternativeBpm:F0} BPM" : "";
            BpmConfidence = report.Bpm > 0 ? "Detected" : "";
            if (report.Bpm > 0)
            {
                _originalBpm = report.Bpm;
                _displayBpm = report.Bpm;
                _originalAlternativeBpm = report.AlternativeBpm;
                _hasSwappedBpm = false;
                OnPropertyChanged(nameof(BpmDisplayText));
                OnPropertyChanged(nameof(IsBpmModified));
                OnPropertyChanged(nameof(CanSwapBpm));
                SwapBpmCommand.RaiseCanExecuteChanged();
            }

            KeyText = report.Key != "Unknown" ? report.Key : "--";
            ModeText = report.Mode != "" ? report.Mode : "";
            _originalKey = report.Key;
            _originalMode = report.Mode;
            _alternativeKey = report.AlternativeKey;
            _alternativeMode = report.AlternativeMode;
            _hasSwappedKey = false;
            
            KeyConfidence = report.KeyConfidence > 0 ? $"Confidence: {report.KeyConfidence:P0}" : "";
            KeyConfidenceValue = report.KeyConfidence * 100;
            TuningText = report.Key != "Unknown" ? $"Tuning: {report.TuningOffset:+0.0;-0.0;0} cents" : "";
            IsTuningOff = report.Key != "Unknown" && Math.Abs(report.TuningOffset) > 10;

            if (report.Key != "Unknown")
            {
                _keyIndex = Array.IndexOf(NoteNames, report.Key);
                IsRelativeModeActive = false;
                OnPropertyChanged(nameof(KeyDisplayText));
                OnPropertyChanged(nameof(ScaleNotes));
            }

            LoudnessResult = report.Loudness;
            IsLoudnessVisible = true;
            WaveformData = report.Waveform;

            AnalysisProgress = 100;
            AnalysisStageText = ">_ ANALYSIS COMPLETE";
            HasAnalysisResults = true;
            HeadroomText = report.Loudness.HeadroomDisplay;
            StatusText = "¡Análisis completo!";
            _logger.Log("ExecuteAnalyze - Analisis completo");
        }
        catch (OperationCanceledException)
        {
            ResetAnalysisResults();
            AnalysisProgress = 0;
            StatusText = "Análisis cancelado.";
            StatusState = "Normal";
            _logger.Log("ExecuteAnalyze - Análisis cancelado por el usuario.");
        }
        catch (Exception ex)
        {
            ResetAnalysisResults();
            StatusText = $"Error en análisis: {ex.Message}";
            StatusState = "Error";
            _logger.Log($"ExecuteAnalyze - Error: {ex.Message}");
        }
        finally
        {
            _analysisCts?.Dispose();
            _analysisCts = null;
            IsAnalyzeButtonEnabled = true;
            IsAnalysisProgressVisible = false;
            
            bool hasResults = BpmText != "..." && BpmText != "--" && 
                             KeyText != "..." && KeyText != "--";
            IsSaveMetadataEnabled = hasResults && !string.IsNullOrEmpty(FilePath);

            IsAnalyzingInProgress = false;
            AnalysisStageText = "";

            if (!string.IsNullOrEmpty(_pendingFilePath))
            {
                var nextFile = _pendingFilePath;
                _pendingFilePath = null;
                LoadAudioFile(nextFile);
                await ExecuteAnalyzeAsync();
            }
        }
    }

    private void ExecuteSaveMetadata()
    {
        if (string.IsNullOrEmpty(FilePath)) return;
        
        // Guardar el BPM que el usuario ve (puede estar intercambiado o multiplicado)
        if (_displayBpm <= 0) return;
        double bpm = Math.Round(_displayBpm, 1);
        if (string.IsNullOrEmpty(KeyText) || KeyText == "--") return;
        
        var (hasMetadata, currentBpm, currentKey) = _metadataWriter.GetCurrentMetadata(FilePath);
        
        string message;
        if (hasMetadata)
        {
            message = $"El archivo ya tiene metadata:\nBPM actual: {currentBpm}\nKey actual: {currentKey}\n\n¿Deseas sobrescribir los valores?";
        }
        else
        {
            message = $"¿Guardar metadata en el archivo?\n\nBPM: {bpm}\nKey: {KeyText} {ModeText}";
        }
        
        var result = _messageBoxService.ShowConfirmation(message, "Guardar Metadata");
        
        if (result)
        {
            _playbackController.Stop();
            _playbackController.UnloadFile();
            
            var (success, msg) = _metadataWriter.WriteMetadata(FilePath, bpm, KeyText, ModeText);
            StatusText = msg;
            
            if (success && !string.IsNullOrEmpty(FilePath))
            {
                _playbackController.LoadFile(FilePath);
                StatusText = msg + " (Archivo recargado)";
            }
        }
        else
        {
            StatusText = "Guardado de metadata cancelado.";
        }
    }

    private void OnPlaybackStateChanged(object? sender, NAudio.Wave.PlaybackState state)
    {
        System.Windows.Application.Current?.Dispatcher.BeginInvoke(() =>
        {
            CurrentPlaybackState = state;
            switch (state)
            {
                case NAudio.Wave.PlaybackState.Playing:
                    StatusText = "Reproduciendo...";
                    break;
                case NAudio.Wave.PlaybackState.Stopped:
                    StatusText = "Detenido.";
                    break;
                case NAudio.Wave.PlaybackState.Paused:
                    StatusText = "En pausa.";
                    break;
            }
        });
    }

    public void UpdatePosition()
    {
        if (_playbackController.State == NAudio.Wave.PlaybackState.Playing)
        {
            _playbackController.UpdatePosition();
            WaveformPosition = _playbackController.Position.TotalSeconds;
        }
    }

    public void ExecuteAnalyzeCommand()
    {
        AnalyzeCommand.Execute(null);
    }

    public void SeekToPosition(double positionInSeconds)
    {
        if (_playbackController != null && _playbackController.Duration.TotalSeconds > 0)
        {
            _playbackController.Seek(positionInSeconds);
            WaveformPosition = positionInSeconds;
        }
    }

    public void HandleDragEnter(DragEventArgs e)
    {
        if (e.Data.GetDataPresent(DataFormats.FileDrop))
        {
            var files = (string[]?)e.Data.GetData(DataFormats.FileDrop);
            if (files?.Length > 0 && _filePickerService.ValidateAudioFile(files[0]))
            {
                e.Effects = DragDropEffects.Copy;
                IsDragOver = true;
                StatusText = "Suelta el archivo de audio aquí";
                StatusState = "Success";
                return;
            }
        }
        e.Effects = DragDropEffects.None;
        IsDragOver = false;
        StatusText = "Formato no válido - Solo archivos de audio";
        StatusState = "Error";
    }

    public void HandleDragLeave()
    {
        IsDragOver = false;
        StatusText = "Listo";
        StatusState = "Normal";
    }

    public void HandleDrop(DragEventArgs e)
    {
        IsDragOver = false;
        StatusText = "Listo";
        StatusState = "Normal";

        if (e.Data.GetDataPresent(DataFormats.FileDrop))
        {
            var files = (string[]?)e.Data.GetData(DataFormats.FileDrop);
            if (files?.Length > 0 && _filePickerService.ValidateAudioFile(files[0]))
            {
                LoadAudioFile(files[0]);
            }
            else
            {
                StatusText = "Formato no válido - Solo archivos de audio";
                StatusState = "Error";
            }
        }
    }

    /// <summary>
    /// Intercambia el BPM principal con el BPM alternativo.
    /// Primer click: muestra el alternativo como principal.
    /// Segundo click: restaura el valor original.
    /// </summary>
    public void SwapBpmValues()
    {
        if (!CanSwapBpm) return;
 
        if (_hasSwappedBpm)
        {
            // Segundo click: restaurar al BPM original detectado
            _displayBpm = _originalBpm;
            _hasSwappedBpm = false;
            _alternativeBpmText = $"Alt: {_originalAlternativeBpm:F0} BPM";
        }
        else
        {
            // Primer click: mostrar el BPM alternativo como principal
            _displayBpm = _originalAlternativeBpm;
            _hasSwappedBpm = true;
            _alternativeBpmText = $"Original: {_originalBpm:F0} BPM";
        }
 
        OnPropertyChanged(nameof(BpmDisplayText));
        OnPropertyChanged(nameof(AlternativeBpmText));
        OnPropertyChanged(nameof(IsBpmModified));
        OnPropertyChanged(nameof(IsSwapped));
        OnPropertyChanged(nameof(IsBpmSwapped));
 
        if (IsPlayingScale)
        {
            StartScalePlayback(); // Restart with new BPM
        }
    }

    public void Cleanup()
    {
        _isPlayingScale = false;
        StopScalePlayback();
        _playbackController.PlaybackStateChanged -= OnPlaybackStateChanged;
        _playbackController.Cleanup();
        _toneGeneratorService.Dispose();
    }
}