# Documentación Técnica para Desarrolladores — Tone & Beats (`v1.3.0`)

**Producto:** Tone & Beats by Hostility  
**Ensamblado:** `ToneAndBeatsByHostility`  
**Stack principal:** .NET 8 (`net8.0-windows`), WPF, C#, NAudio, SkiaSharp, TagLibSharp, SoundTouch.Net, FFmpeg, Essentia  
**Repositorio:** `h057co/Tone-And-Beats-Csharp`

---

## 1. Visión General y Estructura de la Solución

La solución [AudioAnalyzer.sln](AudioAnalyzer.sln) agrupa tres proyectos:

1. **`AudioAnalyzer`** ([AudioAnalyzer.csproj](AudioAnalyzer.csproj)): Aplicación principal de escritorio WPF (`WinExe`, `net8.0-windows`).
2. **`AudioAnalyzer.Tests`** ([AudioAnalyzer.Tests.csproj](AudioAnalyzer.Tests/AudioAnalyzer.Tests.csproj)): Suite de pruebas unitarias con xUnit (`net8.0-windows`, `UseWPF=true`).
3. **`AudioAnalyzer.PerfTest`** ([AudioAnalyzer.PerfTest.csproj](AudioAnalyzer.PerfTest/AudioAnalyzer.PerfTest.csproj)): Consola de benchmark/auditoría para pruebas de precisión y rendimiento (ej. `KeyTestHarness`).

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

El punto de entrada de la aplicación es [App.xaml.cs](App.xaml.cs), que configura un contenedor `Microsoft.Extensions.DependencyInjection` en `ConfigureServices(IServiceCollection services)`.

### Registro de Servicios en `App.xaml.cs`

| Contrato / Tipo | Implementación | Ciclo de vida | Responsabilidad |
| :--- | :--- | :--- | :--- |
| `IHttpClientFactory` | `AddHttpClient()` | Framework | Gestión de clientes HTTP para updater y descarga de dependencias. |
| `IDependencyService` | `DependencyService` | Singleton | Localización y descarga automática de `ffmpeg.exe` y `essentia`. |
| `EssentiaWrapper` | `EssentiaWrapper` | Singleton | Ejecución del extractor de Essentia y parseo JSON de ritmo. |
| `ILoggerService` | `LoggerService` | Singleton | Logging thread-safe en archivo (`%LocalAppData%\ToneAndBeats\app.log`). |
| `StorageService` | `StorageService` | Singleton | Persistencia de análisis BPM y preferencias de actualización. Registrado, pero ningún servicio lo usa todavía; solo lo ejercitan las pruebas. |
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
| `IUpdateService` | `UpdateService` | Singleton | Comprobación, descarga, validación e instalación de releases de GitHub. |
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
   - Se inicializa `ThemeManager.Initialize()`, que aplica el tema guardado.
   - Se inicia un `DispatcherTimer` (`200 ms`) que invoca `viewModel.UpdatePosition()` para sincronizar el cabezal de reproducción.

---

## 3. Capa de Presentación (WPF, Controles y Temas)

### Ventanas y Controles
La interfaz sigue una arquitectura sin bordes con `CornerResizeBehavior` ([CornerResizeBehavior.cs](Infrastructure/CornerResizeBehavior.cs)) basado en hooks Win32 (`WM_NCHITTEST`) para redimensionado.

- [MainWindow.xaml](MainWindow.xaml) / [MainWindow.xaml.cs](MainWindow.xaml.cs): Ventana principal que enlaza `MainViewModel` y escucha cambios de `WaveformData` / `WaveformPosition` para actualizar `WaveformDisplay` (`WaveformControl`).
- [AboutWindow.xaml](AboutWindow.xaml) / [AboutWindow.xaml.cs](AboutWindow.xaml.cs): Ventana Acerca de con información de versión, donaciones (`qrdonaciones.png`) y acceso al actualizador (`IUpdateService`).
- **Controles modulares (`Controls/`)**:
  - `HeaderTitleBarControl`: Barra superior personalizada con logo adaptativo al tema, selector de tema y botones de ventana.
  - `AudioInfoPanelControl`: Metadatos técnicos del archivo (formato, sample rate, bit depth, canales, bitrate).
  - `WaveformControl`: Renderizado de forma de onda con SkiaSharp e interacción de *seek* (`SeekRequested`).
  - `AudioTransportControl`: Controles de transporte (Play, Pause, Stop, posición/duración).
  - `BpmKeyResultsControl`: Visualización de BPM primario/alternativo, tonalidad, confianza, perfil de BPM y botones de intercambio (*swap*).
  - `LoudnessMeterControl`: Medidores de Integrated LUFS, LRA y True Peak.
  - `KeyboardOverlayControl`: Teclado musical interactivo que resalta las notas de la escala detectada y permite reproducirla.
  - `AnalysisOverlayControl` y `DependencyOverlayControl`: Overlays de progreso de análisis y descarga de dependencias faltantes.

### Sistema de Temas ([ThemeManager.cs](Themes/ThemeManager.cs))
Soporta 6 temas intercambiables en caliente mediante `ResourceDictionary` en `Application.Current.Resources.MergedDictionaries`:
- `Brutalist` (`Themes/BrutalistTheme.xaml`, tema por defecto / fallback)
- `Dark` (`Themes/DarkTheme.xaml`)
- `Light` (`Themes/LightTheme.xaml`)
- `Blue` (`Themes/BlueTheme.xaml`)
- `iOS Light` (`Themes/IosLightTheme.xaml`)
- `iOS Dark` (`Themes/IosDarkTheme.xaml`)

`App.xaml` declara `DarkTheme.xaml` solo como diccionario inicial, para que los recursos existan al crear la ventana. `ThemeManager.Initialize()` lo sustituye al arrancar por el tema guardado, o por `Brutalist` si no hay ninguno.

Los tooltips usan el estilo común de `CommonStyles.xaml`, con tres pinceles que cada tema debe definir: `ToolTipBackgroundBrush`, `ToolTipForegroundBrush` y `ToolTipBorderBrush`. `ThemeToolTipTests` lo comprueba en los 6 temas.

La preferencia se persiste en `%LocalAppData%\ToneAndBeats\theme.cfg`. `MainWindow.UpdateLogoForTheme()` intercambia automáticamente entre `HOST_NEGRO.png` (temas claros) y `HOST_BLANCO.png` (temas oscuros).

---

## 4. Capa ViewModel y Comandos

- [MainViewModel.cs](ViewModels/MainViewModel.cs) hereda de `ViewModelBase` y actúa como fachada de enlace para los controles XAML.
- Delega el estado de reproducción a `IPlaybackController`, el análisis a `IAnalysisOrchestrator`, el cálculo teórico de escalas a `IKeyDisplayService` y la escritura de etiquetas a `MetadataWriter`.
- Los comandos asíncronos (`AnalyzeCommand`, `ResolveDependenciesCommand`) usan `AsyncRelayCommand` para evitar `async void` y propagar excepciones de forma controlada.

---

## 5. Pipeline de Análisis de Audio

El corazón del análisis está en [AudioAnalysisPipeline.cs](Services/AudioAnalysisPipeline.cs) (contrato en [IAudioAnalysisPipeline.cs](Interfaces/IAudioAnalysisPipeline.cs)).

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

### Cancelación y Errores

- `CancelAnalysisCommand` cancela un `CancellationTokenSource` cuyo token llega, a través de `AnalysisOrchestrator` y `AudioAnalysisPipeline`, a todos los motores y a la carga de audio.
- Los procesos externos (FFmpeg y Essentia) se esperan con `WaitForExitOrKillAsync` ([ProcessExtensions.cs](Services/ProcessExtensions.cs)), que los termina al cancelar o al agotarse el tiempo.
- La cancelación se propaga como `OperationCanceledException`. Un motor nuevo debe aceptar el token y no convertir esa excepción en un resultado vacío.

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
   - [KeyDisplayService.cs](Services/KeyDisplayService.cs) calcula el mapa de 12 notas activas de la escala (`CalculateScaleNotes`), el índice de tónica (`GetCurrentTonicIndex`) y el texto formateado con soporte de relativo Mayor/Menor (`GetKeyDisplayText`).

4. **Medición de Loudness (`LoudnessAnalyzer`)**:
   - Invoca `ffmpeg.exe` con el filtro `-af "loudnorm=I=-23:print_format=json" -f null -` (timeout de 3 minutos) y parsea el bloque JSON para obtener `IntegratedLufs`, `LoudnessRange` (LRA) y `TruePeak`.

5. **Forma de Onda (`WaveformAnalyzer`)**:
   - Procesa las muestras mono en memoria para generar `WaveformData` consumido por `WaveformControl` (SkiaSharp).

---

## 6. Reproducción, Generador de Tonos y Metadatos

- **Reproducción (`PlaybackController` + `AudioPlayerService`)**:
  - [AudioPlayerService.cs](Services/AudioPlayerService.cs) intenta inicializar `WasapiOut` en modo `Shared` (100 ms) para baja latencia; si falla por compatibilidad de driver/dispositivo, hace fallback automático a `WaveOutEvent`.
  - [PlaybackController.cs](Services/PlaybackController.cs) encapsula estado, *seek*, volumen y despacho seguro de eventos al hilo de UI (`Dispatcher.BeginInvoke`).
  - **Volumen:** se aplica como ganancia dentro de la app con `VolumeSampleProvider`. No uses `IWavePlayer.Volume`: en `WasapiOut` cambia el volumen maestro de Windows.
  - `MainViewModel.ApplyPlaybackVolume()` es el único punto que reparte el volumen entre la pista y el tono de la escala. Respeta el silencio y baja la pista a la mitad (-6 dB) mientras suena la escala.

- **Secuenciador de Escalas ([ToneGeneratorService.cs](Services/ToneGeneratorService.cs))**:
  - Implementa `SineWaveSampleProvider` y `ScaleSequencerProvider` (`ISampleProvider` a 44.1 kHz mono).
  - La temporización de cada nota (85% nota con ataque/liberación coseno de `441` muestras = 10 ms, y 15% silencio) se calcula por conteo exacto de muestras en el hilo de audio, evitando *jitter* de `DispatcherTimer`.

- **Escritura de Metadatos ([MetadataWriter.cs](Services/MetadataWriter.cs))**:
  - Usa `TagLibSharp` para escribir `BeatsPerMinute`, frames ID3v2 (`TKEY`, `TBPM`), VorbisComment (`INITIALKEY`, `BPM`) y AppleTag (`com.apple.iTunes:initialkey` / `bpm`).

---

## 7. Dependencias Externas, Auto-Updater y Persistencia

- **`DependencyService` ([DependencyService.cs](Services/DependencyService.cs))**:
  - Busca `ffmpeg.exe` y `essentia_streaming_extractor_music.exe` / `streaming_extractor_music.exe` en rutas relativas al ejecutable (`ffmpeg/`, `essentia/`), directorio de desarrollo (`dependencies/`) y `PATH`.
  - Si faltan, permite descargarlos bajo demanda desde sus fuentes oficiales (`gyan.dev` y `essentia.upf.edu`) usando `IHttpClientFactory`.

- **`UpdateService` ([UpdateService.cs](Services/UpdateService.cs))**:
  - Consulta `https://api.github.com/repos/h057co/Tone-And-Beats-Csharp/releases/latest`.
  - Compara la versión del tag con la del ensamblado. Solo ofrece la actualización si el release incluye `ToneAndBeatsByHostility.exe`; nunca usa un instalador.
  - Al arrancar, la comprobación solo deja constancia en el log. La descarga y la instalación se inician desde la ventana Acerca de.
  - Tras descargar, comprueba que el archivo sea un ejecutable y que su SHA-256 coincida con el que publica GitHub (`digest`), si está disponible.

- **`UpdateInstaller` ([UpdateInstaller.cs](Services/UpdateInstaller.cs))** genera el script de PowerShell que instala la actualización con la app cerrada:
  1. Espera hasta 60 s a que termine el proceso. Si no termina, no cambia nada.
  2. Copia la descarga junto al ejecutable y vuelve a verificar su SHA-256.
  3. Renombra el ejecutable actual a `.bak` y coloca el nuevo, con reintentos por si el archivo está bloqueado.
  4. Abre la nueva versión. Si algo falla o Windows no puede iniciarla, restaura la anterior y la abre.
  - Solo pide permisos de administrador si la carpeta de la app no admite escritura (por ejemplo, `Archivos de programa`). En ese caso reabre la app mediante el Explorador, para que no herede esos permisos.
  - **Límites:** no detecta una versión que arranca y falla después; para ese caso queda la copia `.bak`. Solo se reemplaza el ejecutable: FFmpeg y Essentia no se actualizan.

- **Rutas de datos locales (`%LocalAppData%\ToneAndBeats\`)**:
  - `app.log`: Logs de aplicación (`LoggerService`).
  - `update.log`: Resultado de cada instalación de una actualización (`UpdateInstaller`).
  - `theme.cfg`: Último tema seleccionado (`ThemeManager`).
  - `Analysis\`: Datos de `StorageService`. Hoy solo escriben aquí las pruebas.

---

## 8. Compilación, Pruebas y Despliegue

### Requisitos de Entorno
- Windows x64 con **.NET 8 SDK** (el proyecto apunta a `net8.0-windows`).
- Binarios requeridos para compilar (validados por el target MSBuild `ValidateCriticalAssets` en `AudioAnalyzer.csproj`):
  - `Assets\qrdonaciones.png`, `Assets\HOST_BLANCO.png`, `Assets\HOST_NEGRO.png`
  - `dependencies\ffmpeg\ffmpeg.exe`
  - `dependencies\Essentia\essentia_streaming_extractor_music.exe`

  Essentia está en el repositorio. FFmpeg no: descárgalo con [scripts/setup-ffmpeg.ps1](scripts/setup-ffmpeg.ps1).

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
| Clase | Qué cubre |
| :--- | :--- |
| `AnalysisCancellationTests` | Cancelación del pipeline y cierre de procesos externos |
| `AudioAnalysisPipelineTests` | Orquestación del análisis |
| `AudioDataProviderTests` | Carga de audio a mono |
| `AudioPlayerServiceTests` | Reproducción y volumen, con una salida de audio simulada |
| `FilePickerServiceTests` | Selección de archivos |
| `KeyDisplayServiceTests` | Escalas, tónica y relativas |
| `MainViewModelTests` | Estado de la interfaz, metadatos, errores, cancelación y volumen |
| `StorageServiceTests` | Persistencia de análisis |
| `ThemeToolTipTests` | Contraste de los tooltips en los 6 temas |
| `UpdateInstallerTests` | Script de actualización, ejecutado con PowerShell sobre archivos temporales |
| `UpdateServiceTests` | Elección del archivo del release y validación de la descarga |

Resultado con `dotnet test AudioAnalyzer.Tests/AudioAnalyzer.Tests.csproj`: **95 pruebas superadas, 0 fallidas, 0 omitidas**.

### CI/CD e Instalador Windows
- **GitHub Actions ([.github/workflows/release.yml](.github/workflows/release.yml))**: Se dispara al hacer push de tags `v*`. Descarga FFmpeg y Essentia, compila en `Release`, publica `ToneAndBeatsByHostility.exe` en single-file y crea el GitHub Release automáticamente. Solo adjunta el ejecutable: FFmpeg y Essentia no van incluidos en el release.
- **Inno Setup ([ToneAndBeats.iss](ToneAndBeats.iss))**: Empaqueta `publish\ToneAndBeatsByHostility.exe` junto a `publish\ffmpeg\*` y `publish\essentia\*` en `installer\ToneAndBeats_Setup_v1.3.0.exe` (soporte español/inglés).

---

## 9. Guía Rápida para Nuevas Funcionalidades

1. **Agregar un nuevo servicio:** Crear interfaz en `Interfaces/`, implementación en `Services/` y registrarlo en `App.ConfigureServices`. Evitar instanciación directa con `new` dentro de ViewModels o pipelines.
2. **Extender el pipeline de análisis:** Inyectar el nuevo analizador en `AudioAnalysisPipeline`. Si requiere muestras PCM, reutilizar `(monoSamples, sampleRate)` ya cargados por `AudioDataProvider.LoadMono` en lugar de reabrir el archivo.
3. **Logging:** Preferir inyección de `ILoggerService` en nuevos servicios para facilitar el mocking en `AudioAnalyzer.Tests`.
4. **Cuidado con `AudioAnalyzer.csproj`:** El archivo principal excluye explícitamente `scratch\**`, `specs\**`, `AudioAnalyzer.Tests\**` y `AudioAnalyzer.PerfTest\**` de la compilación WPF; si agregas un proyecto nuevo dentro de la raíz, recuerda excluirlo allí también.
