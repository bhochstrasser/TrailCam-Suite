# Dependencies — TrailCam Suite 2.0.0

[Home](README.md) · [Installation](Documentation/Installation.md) · [Build](BUILD.md)

Both applications are native Windows x64 .NET 11 desktop applications using WPF. The installer publishes them self-contained and shares a single copy of applicable media tools. No Python or separate .NET runtime installation is required for the published apps.

## Runtime components

| Component | Used by | Production package |
| --- | --- | --- |
| FFmpeg and FFprobe | Both applications (media inspection/processing; OCR frame extraction, recovery, exports and compilation) | Gyan Windows x64 full build 9.1 |
| VLC/LibVLC | TCE embedded playback | VideoLAN portable Windows x64 3.0.24 |
| Tesseract OCR | TCO on-screen timestamp recognition | Tested x64 runtime staged on the build machine, with English `eng.traineddata`; exact version in runtime manifest |
| .NET runtime | Both WPF applications | Included in each self-contained publish output |
| NVIDIA GPU/driver | Optional TCE hardware encoding/decoding/verification | Provided by the Windows system, not installed by the suite |

TCO can use embedded or filesystem timestamp modes without OCR for those files; individual features still require their applicable tools. TCE's LibVLC preview requires a compatible 64-bit VLC 3.x folder with DLLs and plugins. H.264/HEVC/AV1 encoding support depends on the FFmpeg build and selected CPU or GPU encoder. NVIDIA NVENC is optional; not every NVIDIA card supports every codec. CUDA decode/verification has CPU fallback; CPU encoding is selectable separately.

## Installed folders

The default installation root is `C:\Program Files\TrailCam Suite`. Relative to that root:

```text
TrailCam Organizer\TCO.exe
TrailCam Editor\TCE.exe
Tools\FFmpeg\bin\ffmpeg.exe
Tools\FFmpeg\bin\ffprobe.exe
Tools\Tesseract\tesseract.exe
Tools\Tesseract\tessdata\eng.traineddata
Tools\VLC\libvlc.dll
Tools\VLC\libvlccore.dll
Tools\VLC\plugins\...
```

Only selected components are installed. In each app, open Settings and use **Test dependencies**. Choose **Use bundled tools** to select the installed set, if complete, or use the Browse fields for existing compatible installations. Save to apply. Explicit saved paths are preserved; bundled tools can be restored when changing machines. FFprobe should be paired with FFmpeg. The OCR runtime uses adjacent English tessdata when available.

Setup does not modify PATH, install VLC globally, or execute independent third-party installers. Its optional `.tce` shell association registers only the suite's Editor. The online package verifies the pinned media archive hashes before installation; the offline variant verifies the same embedded archives.

## Upstream projects and licensing

TrailCam Suite source: [MIT License](LICENSE). The media tools and runtime are separate components with their own licenses. This project does not relicense third-party code.

- FFmpeg/FFprobe: [FFmpeg project](https://ffmpeg.org/) and [Gyan Windows builds](https://www.gyan.dev/ffmpeg/builds/). The production Full archive is associated with GPLv3; refer to its exact accompanying notices and source information.
- VLC/LibVLC: [VideoLAN](https://www.videolan.org/vlc/), [upstream source](https://code.videolan.org/videolan/vlc). The engine is LGPL-licensed; the complete portable application includes additional components with their own licenses.
- Tesseract and language data: [Tesseract](https://github.com/tesseract-ocr/tesseract), [tessdata](https://github.com/tesseract-ocr/tessdata). The Windows runtime can include separately licensed DLLs; consult its exact manifest and notices.
- .NET: [Microsoft .NET](https://dotnet.microsoft.com/) and the runtime license/third-party notices supplied with the published output.

[Installer third-party notices](Installer/THIRD-PARTY-NOTICES.txt) records provider versions, sources and the pinned media checksums. For builds intended for public redistribution, review the exact binary distributions, required license/notice materials and applicable corresponding-source obligations before publishing. See the [installer build guide](Installer/README.md) for the public-release workflow. The settings and verification described here do not certify redistribution compliance.
