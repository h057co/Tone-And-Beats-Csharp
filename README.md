# Tone & Beats

**Tone & Beats by Hostility** es una aplicación de escritorio para Windows que analiza archivos de audio: detecta el BPM y la tonalidad, mide la sonoridad y puede guardar el BPM y la tonalidad en los metadatos del archivo.

Versión actual: **v1.3.0**

## Funciones

- **BPM:** detección con Essentia, BPM alternativo, botones ÷2 y ×2, y rangos seleccionables entre 50 y 300 BPM. Si Essentia no está disponible, usa un motor propio.
- **Tonalidad:** tonalidad principal y alternativa, relativa mayor o menor, confianza y desviación de afinación en cents.
- **Escala:** teclado con las notas de la tonalidad detectada y reproducción de la escala al tempo de la pista.
- **Sonoridad:** LUFS integrado, rango de sonoridad (LRA), true peak y headroom.
- **Reproductor:** forma de onda en la que puedes hacer clic o arrastrar para saltar, volumen y silencio propios de la app.
- **Metadatos:** escribe BPM y tonalidad en el archivo, previa confirmación.
- **Temas:** Brutalist, Dark, Light, Blue, iOS Light e iOS Dark. La app recuerda el último que usaste.

Formatos admitidos: MP3, WAV, OGG, FLAC, M4A, AAC, AIFF y WMA.

## Descarga

Todavía no hay versiones publicadas. Cuando las haya, aparecerán en [Releases](https://github.com/h057co/Tone-And-Beats-Csharp/releases). Mientras tanto, puedes [compilarla](#compilar-desde-el-código).

La ventana **Acerca de** permite comprobar si hay una versión nueva en GitHub.

## Uso

1. Pulsa **Browse** o arrastra un archivo de audio a la ventana.
2. Si conoces el tempo aproximado, elige un rango en **BPM Range**. Si no, deja **Auto**.
3. Pulsa **ANALYZE AUDIO**. Puedes cancelar el análisis en cualquier momento.
4. Haz clic en el BPM para cambiar entre el detectado y el alternativo.
5. Pulsa **VER ESCALA** para ver y escuchar la escala.
6. Pulsa **WRITE METADATA** para guardar en el archivo el BPM y la tonalidad que ves en pantalla.

## Compilar desde el código

Necesitas Windows x64 y el [SDK de .NET 8](https://dotnet.microsoft.com/download/dotnet/8.0) o posterior. Ejecuta estos comandos en PowerShell:

```powershell
git clone https://github.com/h057co/Tone-And-Beats-Csharp.git
cd Tone-And-Beats-Csharp

# Descarga FFmpeg en dependencies\ffmpeg (Essentia ya viene en el repositorio)
powershell -ExecutionPolicy Bypass -File scripts\setup-ffmpeg.ps1

# Compilar y abrir la aplicación
dotnet run --project AudioAnalyzer.csproj

# Ejecutar las pruebas
dotnet test AudioAnalyzer.Tests\AudioAnalyzer.Tests.csproj
```

Para generar un ejecutable que no necesite .NET instalado:

```powershell
dotnet publish AudioAnalyzer.csproj -c Release -r win-x64 --self-contained true -p:PublishSingleFile=true -p:IncludeNativeLibrariesForSelfExtract=true -o ./publish
```

Distribuye la carpeta `publish` completa: las carpetas `ffmpeg` y `essentia` deben ir junto al ejecutable. El script `ToneAndBeats.iss` crea el instalador a partir de esa carpeta con [Inno Setup](https://jrsoftware.org/isinfo.php).

## Estructura del proyecto

| Carpeta | Contenido |
|---|---|
| `Services/` | Análisis de audio, reproducción, metadatos y actualizaciones |
| `Interfaces/`, `Models/` | Contratos de los servicios y datos |
| `ViewModels/`, `Commands/` | Lógica de la interfaz (MVVM) |
| `Controls/`, `Themes/` | Controles y temas de WPF |
| `Infrastructure/`, `Helpers/` | Conversores, diálogos y utilidades |
| `AudioAnalyzer.Tests/` | Pruebas unitarias (xUnit) |
| `AudioAnalyzer.PerfTest/` | Consola para medir precisión y rendimiento |
| `dependencies/` | FFmpeg y Essentia |

La arquitectura está explicada en [DEVELOPER_DOCUMENTATION.md](DEVELOPER_DOCUMENTATION.md).

La app guarda el tema y el registro (`app.log`) en `%LocalAppData%\ToneAndBeats`.

## Novedades de la v1.3.0

**Análisis**
- Cancelar detiene el análisis de verdad y cierra los procesos externos.
- Un análisis fallido se muestra como error, no como completado.
- Al cargar otro archivo se limpian los resultados del anterior.
- Un true peak de 0.0 ya no aparece vacío, y el headroom muestra el margen real.

**Audio y metadatos**
- El volumen y el silencio afectan solo a la app, no al volumen de Windows.
- La escala respeta el volumen elegido.
- Se guarda en los metadatos el BPM que se ve en pantalla.

**Interfaz**
- El título, los botones y los tooltips se leen bien en todos los temas.
- El tooltip del BPM describe lo que hace el clic.
- El indicador de tonalidad relativa se apaga al intercambiar la tonalidad.
- El cursor de la forma de onda usa el color del tema.

## Componentes de terceros

| Componente | Uso | Licencia |
|---|---|---|
| [Essentia](https://github.com/MTG/essentia) | Detección de BPM | AGPL-3.0 |
| [FFmpeg](https://ffmpeg.org) | Medición de sonoridad | GPL-3.0 / LGPL-2.1 |
| [NAudio](https://github.com/naudio/NAudio) y [NAudio.Vorbis](https://github.com/naudio/Vorbis) | Lectura y reproducción de audio | MIT |
| [SkiaSharp](https://github.com/mono/SkiaSharp) | Dibujo de la forma de onda | MIT |
| [TagLibSharp](https://github.com/mono/taglib-sharp) | Metadatos | LGPL-2.1 |
| [SoundTouch.Net](https://github.com/owoudenberg/soundtouch.net) | Motor de BPM propio | LGPL-2.1 |
| [MediaInfo](https://github.com/MediaArea/MediaInfoLib) | Datos técnicos del archivo | BSD-2-Clause |
| [FFMpegCore](https://github.com/rosenbjerg/FFMpegCore) | Paquete incluido; hoy el código no lo usa | MIT |

## Licencia

Copyright 2026 Hostility Music. Todos los derechos reservados. Consulta [LICENSE.txt](LICENSE.txt).

---
*Desarrollado por [Hostility](https://www.hostilitymusic.com).*
