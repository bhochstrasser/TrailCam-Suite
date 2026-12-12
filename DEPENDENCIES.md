# Dependencies and third-party licenses

[Home](README.md) · [Installation](Documentation/Installation.md) · [Build](BUILD.md)

TrailCam Suite installs only its own applications and installer-related files. Install third-party tools separately from trusted sources; no automatic downloading is performed by Setup.

| Tool | Used by | Where to obtain it |
| --- | --- | --- |
| FFmpeg | TCO, TCE | [Official downloads](https://ffmpeg.org/download.html) (Windows builds linked there) |
| FFprobe | TCE | Included with a suitable FFmpeg distribution |
| Tesseract 5.x | TCO | [Tesseract installation guide](https://github.com/tesseract-ocr/tessdoc/blob/main/Installation.md), [UB Mannheim Windows builds](https://github.com/UB-Mannheim/tesseract/wiki) |
| VLC 3.x x64 | TCE | [VideoLAN Windows download](https://www.videolan.org/vlc/download-windows.html) |
| NVIDIA driver and GPU | TCE direct compilation | [NVIDIA video encode/decode support matrix](https://developer.nvidia.com/video-encode-and-decode-gpu-support-matrix-new), [drivers](https://www.nvidia.com/Download/index.aspx) |

TCE 1.0.3 adds persistent activity buffers and global compilation history without introducing any new external dependencies. TCO remains at version 1.0.0 in suite release 1.0.3.

## FFmpeg and FFprobe

Extract a trusted Windows x64 build to a folder of your choice, for example `C:\Tools\ffmpeg`. The executables are often in its `bin` subfolder. Keep `ffmpeg.exe` and `ffprobe.exe` together for TCE. Optionally add that folder to your user PATH and reopen the application.

Verify in PowerShell after adding PATH (or run the full executable paths):

```powershell
ffmpeg -version
ffprobe -version
ffmpeg -hide_banner -encoders | Select-String 'libx264|h264_nvenc|hevc_nvenc|av1_nvenc|aac'
```

TCO requires basic decoding, crop/gray/threshold filters and image output. TCE individual finalization needs `libx264` for CPU encoding and `h264_nvenc` for GPU encoding, plus AAC. Direct compilation requires the selected NVENC encoder and the FFmpeg video/audio filters and MP4/MOV muxers. Listing an encoder does **not** prove your hardware can run it. Test a short compilation before a large batch.

## Tesseract OCR

Install the Windows build and include the English language data (`eng`). The default location in TCO is `C:\Program Files\Tesseract-OCR\tesseract.exe`; browse to the actual executable if different. In TCO Settings choose **Test dependencies**; it runs version checks and confirms the `eng` language is available.

```powershell
& 'C:\Program Files\Tesseract-OCR\tesseract.exe' --version
& 'C:\Program Files\Tesseract-OCR\tesseract.exe' --list-langs
```

## VLC

Install 64-bit VLC **3.x**, not the 32-bit build or an incompatible major version. TCE loads the installed `libvlc.dll` dynamically; the directory must also have `libvlccore.dll` and `plugins`. TCE checks the version and initializes playback. Choose **VLC folder...** for a nonstandard installation. If changing a working VLC installation, restart TCE to apply the change.

![TCE About showing dependency versions and locations](Documentation/Screenshots/TCE-09-About-1.0.3.png)

## License information

| Dependency | License / terms | Integration |
| --- | --- | --- |
| FFmpeg and FFprobe | LGPL 2.1+ by default; GPL or other conditions depending on build. [FFmpeg legal information](https://ffmpeg.org/legal.html) | Separate executables |
| Tesseract | Apache 2.0; check accompanying language data and Windows distribution notices. [Upstream project](https://github.com/tesseract-ocr/tesseract) | Separate executable |
| VLC / LibVLC | VLC application generally GPL; LibVLC generally LGPL 2.1+; other components may differ. [VideoLAN legal information](https://www.videolan.org/legal.html) | Runtime-loaded installed DLLs |
| Inno Setup 7 | Separate Inno Setup license and commercial-use terms; [official site](https://jrsoftware.org/inno-setup), [commercial licenses](https://jrsoftware.org/inno-setup/purchase) | Build tool and generated installer engine |
| Microsoft MSVC runtime | Microsoft toolchain and redistribution terms | Intended static runtime in Release x64 |
| NVIDIA drivers / codec support | NVIDIA and applicable third-party terms | Used by FFmpeg; not bundled |

The [MIT license](LICENSE) applies to original TrailCam Suite software, not to third-party components. Review the licenses of the exact builds used, especially if redistributing third-party binaries or modifying the installer. Codec patent and licensing considerations may apply separately. This document is a dependency inventory, not a legal compliance certification.
