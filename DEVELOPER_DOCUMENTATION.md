# Documentación Técnica para Desarrolladores — Tone & Beats (`v1.3.0`)

**Producto:** Tone & Beats by Hostility  
**Ensamblado:** `ToneAndBeatsByHostility`  
**Stack principal:** .NET 8 (`net8.0-windows`), WPF, C#, NAudio, SkiaSharp, TagLibSharp, SoundTouch.Net, FFmpeg, Essentia  
**Repositorio:** `h057co/Tone-And-Beats-Csharp`

---

## 1. Visión General y Estructura de la Solución

La solución [AudioAnalyzer.sln](file:///o:/Desarrollos/Tone%20And%20Beats%20Csharp/AudioAnalyzer.sln) agrupa tres proyectos:

1. **`AudioAnalyzer`** ([AudioAnalyzer.csproj](file:///o:/Desarrollos/Tone%20And%20Beats%20Csharp/AudioAnalyzer.csproj)): Aplicación principal de escritorio WPF (`WinExe`, `net8.0-windows`).
2. **`AudioAnalyzer.Tests`** ([AudioAnalyzer.Tests.csproj](file:///o:/Desarrollos/Tone%20And%20Beats%20Csharp/AudioAnalyzer.Tests/AudioAnalyzer.Tests.csproj)): Suite de pruebas unitarias con xUnit (`net8.0-windows`, `UseWPF=true`).
3. **`AudioAnalyzer.PerfTest`** ([AudioAnalyzer.PerfTest.csproj](file:///o:/Desarrollos/Tone%20And%20Beats%20Csharp/AudioAnalyzer.PerfTest/AudioAnalyzer.PerfTest.csproj)): Consola de benchmark/auditoría para pruebas de precisión y rendimiento (ej. `KeyTestHarness`).

### Organización de Carpetas (`AudioAnalyzer`)

| Carpeta | Propósito |
| :--- | :--- |
| `Interfaces/` | Contratos de servicios (`IAudioAnalysisPipeline`, `IBpmDetectorService`, `ILoggerService`, etc.). |
| `Models/` | DTOs y modelos de dominio (`AudioFileInfo`, `BpmAnalysisResult`, `LoudnessResult`, `WaveformData`, `ScaleMap`, `UpdateInfo`, `DependencyInfo`). |
| `Services/` | Implementaciones de negocio, motores DSP, controladores, wrappers de CLI y utilidades. |
| `ViewModels/` | `MainViewModel` (fachada MVVM para la vista principal). |
| `Commands/` | Implementaciones de `ICommand` (`RelayCommand`, `AsyncRelayCommand`). |
| `Controls/` | `UserControl`s modulares XAML para el layout principal y overlays. |
| `Themes/` | `ThemeManager` y 6 `ResourceDictionary` de temas + `CommonStyles.xaml`. |
| `Infrastructure/` | Converters XAML, `ViewModelBase`, `CornerResizeBehavior`, `FilePickerService`, `MessageBoxService`. |
| `Helpers/` | `EmbeddedResourceHelper` para cargar imágenes incrustadas. |
| `Assets/` | Íconos e imágenes (`HOSTBLANCO.ico`, `HOST_BLANCO.png`, `HOST_NEGRO.png`, `qrdonaciones.png`). |
| `dependencies/` | Binarios externos locales (`ffmpeg/ffmpeg.exe`, `Essentia/essentia_streaming_extractor_music.exe`). |

---

## 2. Arquitectura e Inyección de Dependencias (DI)

El punto de entrada de la aplicación es [App.xaml.cs](file:///o:/Desarrollos/Tone%20And%20Beats%20Csharp/App.xaml.cs), que configura un contenedor `Microsoft.Extensions.DependencyInjection` en `ConfigureServices(IServiceCollection services)`.

### Registro de Servicios en `App.xaml.cs`

| Contrato / Tipo | Implementación | Ciclo de vida | Responsabilidad |
| :--- | :--- | :--- | :--- |
| `IHttpClientFactory` | `AddHttpClient()` | Framework | Gestión de clientes HTTP para updater y descarga de dependencias. |
| `IDependencyService` | `DependencyService` | Singleton | Localización y descarga automática de `ffmpeg.exe` y `essentia`. |
| `EssentiaWrapper` | `EssentiaWrapper` | Singleton | Ejecución del extractor de Essentia y parseo JSON de ritmo. |
| `ILoggerService` | `LoggerService` | Singleton | Logging thread-safe en archivo (`%LocalAppData%\ToneAndBeats\app.log`). |
| `StorageService` | `StorageService` | Singleton | Caché/persistencia de análisis BPM y preferencias de actualización. |
| `AudioDataProvider` | `AudioDataProvider` | Singleton | Carga única de audio a `float[]` mono reutilizando buffers (`ArrayPool<float>`). |
| `MetadataWriter` | `MetadataWriter` | Singleton | Escritura de tags BPM/Key con TagLibSharp. |
| `IAudioPlayerService` | `AudioPlayerService` | Singleton | Reproducción de audio con NAudio (`WasapiOut` + fallback `WaveOutEvent`). |
| `IBpmDetectorService` | `BpmDetector` | Singleton | Motor híbrido de detección de BPM (Essentia + BIH + heurísticas + fallback). |
| `IKeyDetector` | `KeyDetector` | Singleton | Detección tonal (Chroma/PCP + Krumhansl-Schmuckler / Temperley). |
| `IWaveformAnalyzerService` | `WaveformAnalyzer` | Singleton | Extracción de picos/energía de forma de onda. |
| `IFilePickerService` | `FilePickerService` | Singleton | Diálogo nativo de selección de archivos. |
| `IMessageBoxService` | `MessageBoxService` | Singleton | Diálogos de mensajes desacoplados del ViewModel. |
| `ILoudnessAnalyzerService` | `LoudnessAnalyzer` | Singleton | Medición LUFS / LRA / True Peak mediante `ffmpeg` (`loudnorm`). |
| `IToneGeneratorService` | `ToneGeneratorService` | Singleton | Sintetizador sinusoidal y secuenciador de escalas sample-accurate. |
| `IUpdateService` | `UpdateService` | Singleton | Verificación y descarga de releases desde GitHub. |
| `IAudioAnalysisPipeline` | `AudioAnalysisPipeline` | Singleton | Orquestación paralela de BPM, Loudness, Key y Waveform. |
| `IKeyDisplayService` | `KeyDisplayService` | Singleton | Cálculo de escalas, tónica y relativos mayor/menor. |
| `IAnalysisOrchestrator` | `AnalysisOrchestrator` | Singleton | Adaptador de progreso y cancelación sobre `IAudioAnalysisPipeline`. |
| `IPlaybackController` | `PlaybackController` | Singleton | Control de reproducción, formato de tiempo y eventos de estado hacia la UI. |
| `MainViewModel` | `MainViewModel` | Singleton | Estado de la UI, comandos y coordinación de servicios. |
| `MainWindow` | `MainWindow` | Transient | Ventana principal WPF (`DataContext` asignado al arrancar). |

### Ciclo de Arranque y Manejo de Errores (`App.xaml.cs`)
1. Se registran manejadores globales: `DispatcherUnhandledException`, `AppDomain.CurrentDomain.UnhandledException` y `TaskScheduler.UnobservedTaskException`.
2. Se configura `AppDomain.CurrentDomain.AssemblyResolve` para resolver referencias al ensamblado `ToneAndBeatsByHostility` en escenarios single-file.
3. En `Application_Startup`:
   - Se asigna `LoggerService.Instance` desde el contenedor DI (mantiene compatibilidad con llamadas estáticas legacy `LoggerService.Log(...)`).
   - Se resuelven `MainViewModel` y `MainWindow` y se muestra la ventana.
   - Se lanza en segundo plano (`Task.Run`) la comprobación de actualizaciones con `IUpdateService.CheckForUpdatesAsync()`.
   - Se inicializa `ThemeManager.Initialize()`.
   - Se inicia un `DispatcherTimer` (`200 ms`) que invoca `viewModel.UpdatePosition()` para sincronizar el cabezal de reproducción.

---

## 3. Capa de Presentación (WPF, Controles y Temas)

### Ventanas y Controles
La interfaz sigue una arquitectura sin bordes con `CornerResizeBehavior` ([CornerResizeBehavior.cs](file:///o:/Desarrollos/Tone%20And%20Beats%20Csharp/Infrastructure/CornerResizeBehavior.cs)) basado en hooks Win32 (`WM_NCHITTEST`) para redimensionado.

- [MainWindow.xaml](file:///o:/Desarrollos/Tone%20And%20Beats%20Csharp/MainWindow.xaml) / [MainWindow.xaml.cs](file:///o:/Desarrollos/Tone%20And%20Beats%20Csharp/MainWindow.xaml.cs): Ventana principal que enlaza `MainViewModel` y escucha cambios de `WaveformData` / `WaveformPosition` para actualizar `WaveformDisplay` (`WaveformControl`).
- [AboutWindow.xaml](file:///o:/Desarrollos/Tone%20And%20Beats%20Csharp/AboutWindow.xaml) / [AboutWindow.xaml.cs](file:///o:/Desarrollos/Tone%20And%20Beats%20Csharp/AboutWindow.xaml.cs): Ventana Acerca de con información de versión, donaciones (`qrdonaciones.png`) y acceso al actualizador (`IUpdateService`).
- **Controles modulares (`Controls/`)**:
  - `HeaderTitleBarControl`: Barra superior personalizada con logo adaptativo al tema, selector de tema y botones de ventana.
  - `AudioInfoPanelControl`: Metadatos técnicos del archivo (formato, sample rate, bit depth, canales, bitrate).
  - `WaveformControl`: Renderizado de forma de onda con SkiaSharp e interacción de *seek* (`SeekRequested`).
  - `AudioTransportControl`: Controles de transporte (Play, Pause, Stop, posición/duración).
  - `BpmKeyResultsControl`: Visualización de BPM primario/alternativo, tonalidad, confianza, perfil de BPM y botones de intercambio (*swap*).
  - `LoudnessMeterControl`: Medidores de Integrated LUFS, LRA y True Peak.
  - `KeyboardOverlayControl`: Teclado musical interactivo que resalta las notas de la escala detectada y permite reproducirla.
  - `AnalysisOverlayControl` y `DependencyOverlayControl`: Overlays de progreso de análisis y descarga de dependencias faltantes.

### Sistema de Temas ([ThemeManager.cs](file:///o:/Desarrollos/Tone%20And%20Beats%20Csharp/Themes/ThemeManager.cs))
Soporta 6 temas intercambiables en caliente mediante `ResourceDictionary` en `Application.Current.Resources.MergedDictionaries`:
- `Brutalist` (`Themes/BrutalistTheme.xaml`, tema por defecto / fallback)
- `Dark` (`Themes/DarkTheme.xaml`)
- `Light` (`Themes/LightTheme.xaml`)
- `Blue` (`Themes/BlueTheme.xaml`)
- `iOS Light` (`Themes/IosLightTheme.xaml`)
- `iOS Dark` (`Themes/IosDarkTheme.xaml`)

La preferencia se persiste en `%LocalAppData%\ToneAndBeats\theme.cfg`. `MainWindow.UpdateLogoForTheme()` intercambia automáticamente entre `HOST_NEGRO.png` (temas claros) y `HOST_BLANCO.png` (temas oscuros).

---

## 4. Capa ViewModel y Comandos

- [MainViewModel.cs](file:///o:/Desarrollos/Tone%20And%20Beats%20Csharp/ViewModels/MainViewModel.cs) hereda de `ViewModelBase` y actúa como fachada de enlace para los controles XAML.
- Delega el estado de reproducción a `IPlaybackController`, el análisis a `IAnalysisOrchestrator`, el cálculo teórico de escalas a `IKeyDisplayService` y la escritura de etiquetas a `MetadataWriter`.
- Los comandos asíncronos (`AnalyzeCommand`, `ResolveDependenciesCommand`) usan `AsyncRelayCommand` para evitar `async void` y propagar excepciones de forma controlada.

---

## 5. Pipeline de Análisis de Audio

El corazón del análisis está en [AudioAnalysisPipeline.cs](file:///o:/Desarrollos/Tone%20And%20Beats%20Csharp/Services/AudioAnalysisPipeline.cs) (contrato en [IAudioAnalysisPipeline.cs](file:///o:/Desarrollos/Tone%20And%20Beats%20Csharp/Interfaces/IAudioAnalysisPipeline.cs)).

```mermaid
flowchart TD
    A["MainViewModel -> AnalysisOrchestrator.RunAnalysisAsync"] --> B["AudioAnalysisPipeline.AnalyzeAudioAsync"]
    B --> C["BpmDetector.DetectFullAnalysisAsync (filePath)"]
    B --> D["LoudnessAnalyzer.AnalyzeAsync (filePath)"]
    B --> E["AudioDataProvider.LoadMono (filePath)"]
    E --> F["KeyDetector.DetectKeyAsync (monoSamples, sampleRate)"]
    B --> G["WaveformAnalyzer.AnalyzeAsync (monoSamples, sampleRate)"]
    C --> H["AudioAnalysisReport"]
    D --> H
    F --> H
    G --> H
```

### Detalle de los Motores

1. **Carga única (`AudioDataProvider`)**:
   - Usa `AudioReaderFactory.CreateReader(filePath)` y `ArrayPool<float>.Shared.Rent(65536)` para decodificar una sola vez a muestras mono `float[]`, soportando mono, estéreo y multicanal.
   - Evita I/O redundante entre `KeyDetector` y `WaveformAnalyzer`.

2. **Detección de BPM (`BpmDetector`)**:
   - **Preprocesamiento (`AudioPreprocessor`)**: Genera un segmento temporal mono a 44.1 kHz optimizado para Essentia y lo limpia tras el análisis.
   - **Extractor primario (`EssentiaWrapper`)**: Ejecuta `essentia_streaming_extractor_music.exe` sobre el archivo y parsea el JSON resultante (`rhythm`, `beats_confidence`, `beats_position`, histograma).
   - **Verificación y Arbitraje (`BeatIntervalVerifier` + `UrbanStrategyHeuristic`)**: Valida los intervalos entre *beats* (BIH), arbitra contra los picos del histograma y aplica heurísticas para géneros urbanos y perfiles de rango (`BpmRangeProfile`).
   - **Fallback (`DetectLegacyAsync`)**: Si Essentia no está disponible o falla, recurre a análisis interno con SoundTouch / transientes.

3. **Detección Tonal (`KeyDetector`) y Visualización (`KeyDisplayService`)**:
   - Estima el *tuning offset* (desviación respecto a A440 en cents) sobre hasta 30 s centrales.
   - Calcula un *Pitch Class Profile* (PCP / Chroma de 12 bins) promediando 5 segmentos distribuidos de 6 s (`20%`, `35%`, `50%`, `65%`, `80%`) cuando la pista es suficientemente larga.
   - Correlaciona contra perfiles **Krumhansl-Schmuckler** y **Temperley** (Mayor/Menor) y devuelve clave primaria, clave alternativa, confianza y `TuningOffsetCents`.
   - [KeyDisplayService.cs](file:///o:/Desarrollos/Tone%20And%20Beats%20Csharp/Services/KeyDisplayService.cs) calcula el mapa de 12 notas activas de la escala (`CalculateScaleNotes`), el índice de tónica (`GetCurrentTonicIndex`) y el texto formateado con soporte de relativo Mayor/Menor (`GetKeyDisplayText`).

4. **Medición de Loudness (`LoudnessAnalyzer`)**:
   - Invoca `ffmpeg.exe` con el filtro `-af "loudnorm=I=-23:print_format=json" -f null -` (timeout de 3 minutos) y parsea el bloque JSON para obtener `IntegratedLufs`, `LoudnessRange` (LRA) y `TruePeak`.

5. **Forma de Onda (`WaveformAnalyzer`)**:
   - Procesa las muestras mono en memoria para generar `WaveformData` consumido por `WaveformControl` (SkiaSharp).

---

## 6. Reproducción, Generador de Tonos y Metadatos

- **Reproducción (`PlaybackController` + `AudioPlayerService`)**:
  - [AudioPlayerService.cs](file:///o:/Desarrollos/Tone%20And%20Beats%20Csharp/Services/AudioPlayerService.cs) intenta inicializar `WasapiOut` en modo `Shared` (100 ms) para baja latencia; si falla por compatibilidad de driver/dispositivo, hace fallback automático a `WaveOutEvent`.
  - [PlaybackController.cs](file:///o:/Desarrollos/Tone%20And%20Beats%20Csharp/Services/PlaybackController.cs) encapsula estado, *seek*, volumen (usado también para *ducking* a `0.5f` durante la reproducción de escalas) y despacho seguro de eventos al hilo de UI (`Dispatcher.BeginInvoke`).

- **Secuenciador de Escalas ([ToneGeneratorService.cs](file:///o:/Desarrollos/Tone%20And%20Beats%20Csharp/Services/ToneGeneratorService.cs))**:
  - Implementa `SineWaveSampleProvider` y `ScaleSequencerProvider` (`ISampleProvider` a 44.1 kHz mono).
  - La temporización de cada nota (85% nota con ataque/liberación coseno de `441` muestras = 10 ms, y 15% silencio) se calcula por conteo exacto de muestras en el hilo de audio, evitando *jitter* de `DispatcherTimer`.

- **Escritura de Metadatos ([MetadataWriter.cs](file:///o:/Desarrollos/Tone%20And%20Beats%20Csharp/Services/MetadataWriter.cs))**:
  - Usa `TagLibSharp` para escribir `BeatsPerMinute`, frames ID3v2 (`TKEY`, `TBPM`), VorbisComment (`INITIALKEY`, `BPM`) y AppleTag (`com.apple.iTunes:initialkey` / `bpm`).

---

## 7. Dependencias Externas, Auto-Updater y Persistencia

- **`DependencyService` ([DependencyService.cs](file:///o:/Desarrollos/Tone%20And%20Beats%20Csharp/Services/DependencyService.cs))**:
  - Busca `ffmpeg.exe` y `essentia_streaming_extractor_music.exe` / `streaming_extractor_music.exe` en rutas relativas al ejecutable (`ffmpeg/`, `essentia/`), directorio de desarrollo (`dependencies/`) y `PATH`.
  - Si faltan, permite descargarlos bajo demanda desde sus fuentes oficiales (`gyan.dev` y `essentia.upf.edu`) usando `IHttpClientFactory`.

- **`UpdateService` ([UpdateService.cs](file:///o:/Desarrollos/Tone%20And%20Beats%20Csharp/Services/UpdateService.cs))**:
  - Consulta `https://api.github.com/repos/h057co/Tone-And-Beats-Csharp/releases/latest`.
  - Compara versiones semánticas y prioriza el ejecutable standalone `ToneAndBeatsByHostility.exe` sobre paquetes instaladores (`Setup` / `Install`).

- **Rutas de datos locales (`%LocalAppData%\ToneAndBeats\`)**:
  - `app.log`: Logs de aplicación (`LoggerService`).
  - `theme.cfg`: Último tema seleccionado (`ThemeManager`).
  - `Analysis\`: Caché JSON de análisis BPM y preferencias de actualización (`StorageService`).

---

## 8. Compilación, Pruebas y Despliegue

### Requisitos de Entorno
- Windows x64 con **.NET 8 SDK** (el proyecto apunta a `net8.0-windows`).
- Binarios requeridos para compilar (validados por el target MSBuild `ValidateCriticalAssets` en `AudioAnalyzer.csproj`):
  - `Assets\qrdonaciones.png`, `Assets\HOST_BLANCO.png`, `Assets\HOST_NEGRO.png`
  - `dependencies\ffmpeg\ffmpeg.exe`
  - `dependencies\Essentia\essentia_streaming_extractor_music.exe`
  *(Para descargarlos localmente en desarrollo existe el script [scripts/setup-ffmpeg.ps1](file:///o:/Desarrollos/Tone%20And%20Beats%20Csharp/scripts/setup-ffmpeg.ps1)).*

### Comandos Útiles

```powershell
# Compilar la solución principal
dotnet build AudioAnalyzer.csproj

# Ejecutar la aplicación
dotnet run --project AudioAnalyzer.csproj

# Ejecutar la suite de pruebas unitarias
dotnet test AudioAnalyzer.Tests/AudioAnalyzer.Tests.csproj

# Publicar ejecutable standalone (win-x64, SingleFile)
dotnet publish AudioAnalyzer.csproj -c Release -r win-x64 --self-contained true -p:PublishSingleFile=true -p:IncludeNativeLibrariesForSelfExtract=true -o ./publish
```

### Estado Actual de Pruebas
La suite en `AudioAnalyzer.Tests/` incluye pruebas para:
- `AudioAnalysisPipelineTests`
- `AudioDataProviderTests`
- `AudioPlayerServiceTests`
- `FilePickerServiceTests`
- `KeyDisplayServiceTests`
- `StorageServiceTests`

Ejecución verificada con `dotnet test AudioAnalyzer.Tests/AudioAnalyzer.Tests.csproj --no-restore`: **37 pruebas superadas, 0 fallidas, 0 omitidas**.

### CI/CD e Instalador Windows
- **GitHub Actions ([.github/workflows/release.yml](file:///o:/Desarrollos/Tone%20And%20Beats%20Csharp/.github/workflows/release.yml))**: Se dispara al hacer push de tags `v*`. Descarga FFmpeg y Essentia, compila en `Release`, publica `ToneAndBeatsByHostility.exe` en single-file y crea el GitHub Release automáticamente.
- **Inno Setup ([ToneAndBeats.iss](file:///o:/Desarrollos/Tone%20And%20Beats%20Csharp/ToneAndBeats.iss))**: Empaqueta `publish\ToneAndBeatsByHostility.exe` junto a `publish\ffmpeg\*` y `publish\essentia\*` en `installer\ToneAndBeats_Setup_v1.3.0.exe` (soporte español/inglés).

---

## 9. Guía Rápida para Nuevas Funcionalidades

1. **Agregar un nuevo servicio:** Crear interfaz en `Interfaces/`, implementación en `Services/` y registrarlo en `App.ConfigureServices`. Evitar instanciación directa con `new` dentro de ViewModels o pipelines.
2. **Extender el pipeline de análisis:** Inyectar el nuevo analizador en `AudioAnalysisPipeline`. Si requiere muestras PCM, reutilizar `(monoSamples, sampleRate)` ya cargados por `AudioDataProvider.LoadMono` en lugar de reabrir el archivo.
3. **Logging:** Preferir inyección de `ILoggerService` en nuevos servicios para facilitar el mocking en `AudioAnalyzer.Tests`.
4. **Cuidado con `AudioAnalyzer.csproj`:** El archivo principal excluye explícitamente `scratch\**`, `specs\**`, `AudioAnalyzer.Tests\**` y `AudioAnalyzer.PerfTest\**` de la compilación WPF; si agregas un proyecto nuevo dentro de la raíz, recuerda excluirlo allí también.
