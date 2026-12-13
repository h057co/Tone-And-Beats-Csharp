namespace AudioAnalyzer.Models;

public class LoudnessResult
{
    // LUFS values
    /// <summary>
    /// Integrated LUFS (Loudness Units relative to Full Scale) - negative value, e.g., -10.0
    /// </summary>
    public double IntegratedLufs { get; set; }
    
    /// <summary>
    /// LRA (Loudness Range) - positive value representing the range between 10th and 90th percentiles, e.g., 5.4
    /// This is extracted from FFmpeg's 'input_lra' field
    /// </summary>
    public double LoudnessRange { get; set; }
    
    /// <summary>
    /// True Peak in dBFS (Digital Full Scale) - can be positive (clipping) or negative (within range)
    /// </summary>
    public double TruePeak { get; set; }
    
    // Backward compatibility property (deprecated, use LoudnessRange instead)
    public double ShortTermLufs 
    { 
        get => LoudnessRange;
        set => LoudnessRange = value;
    }
    
    public bool HasError { get; set; }
    public string ErrorMessage { get; set; } = string.Empty;

    public bool IsValid => !HasError && IntegratedLufs < 0 && IntegratedLufs > -70;

    public string IntegratedDisplay => IsValid ? $"{IntegratedLufs:F1}" : (HasError ? "ERR" : "--");

    /// <summary>
    /// Display format for LRA (Loudness Range) in Loudness Units
    /// </summary>
    public string LraDisplay => !HasError && LoudnessRange > 0 && LoudnessRange < 50 ? $"{LoudnessRange:F1} LU" : (HasError ? "ERR" : "--");

    /// <summary>
    /// 0.0 dBFS es una medida real; solo cuenta como "sin medir" si tampoco hay LUFS válido.
    /// </summary>
    public bool HasTruePeak => !HasError && (TruePeak != 0 || IsValid);

    // La unidad (dBFS) ya está en la etiqueta de la vista
    public string TruePeakDisplay => HasTruePeak ? $"{Normalize(TruePeak):F1}" : (HasError ? "ERR" : "--");

    /// <summary>
    /// Margen hasta 0 dBFS: el opuesto del true peak (negativo si hay clipping).
    /// </summary>
    public string HeadroomDisplay => HasTruePeak ? $"{Normalize(-TruePeak):F1} dB" : "--";

    // Redondea y evita mostrar "-0.0"
    private static double Normalize(double value) => Math.Round(value, 1) + 0.0;
}