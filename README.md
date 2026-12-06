# Smallarizo for Windows

> Looking for the Mac version? **Smallarizo for macOS:** [github.com/michelu89/smallarizo-mac](https://github.com/michelu89/smallarizo-mac)

Smallarizo is a small tray app that makes images and PDFs smaller – completely offline, on your PC.
Drag files to the handle at the edge of the screen, pick a goal, and drag the smaller copies wherever you need them.

This is the Windows version of [Smallarizo for macOS](https://github.com/michelu89/smallarizo-mac). The compression logic, the goals, the texts and the behaviour are the same; the look follows Windows 11 (WinUI 3, Mica and Acrylic).

## Features

- **Handle at the screen edge** (8 positions, main screen or the screen you last used). When you drag images, PDFs or folders onto it, the drop area slides out. Other files don't open it.
- **Goals:** *Automatic* (looks like the original), *Fit to size* (1 MB, 2 MB, 5 MB or your own size) and *Tiny*.
- **Honest quality:** every result shows whether a difference is visible, with an option to take the better-quality version.
- **Formats:** JPEG, PNG, HEIC, WebP, TIFF, BMP, GIF, AVIF, JPEG XL, SVG and PDF; optional WebP output.
- **Merge into one PDF**, share, email, copy or drag the results out; paste images with Ctrl+V.
- **Explorer integration** (MSIX version): “Shrink with Smallarizo” in the context menu (under “Show more options”) and “Open with”.
- **Command line:** `Smallarizo.exe [--goal auto|email-5mb|portal-2mb|messenger|tiny|size] [--mb N] FILES…`
- **Optional, off by default:** new screenshots from a folder you choose can be offered at the screen edge. Smallarizo only reads the clipboard when you press Ctrl+V in its window.
- **Originals are never changed, moved or deleted.** Results are new files (temporary, next to the original with `-small`/`-klein`, or in a folder); existing files are never overwritten.
- **Private by design:** no network code and no telemetry. The CI checks that the EXE imports no networking library, and the MSIX asks for no internet capability. Windows does not technically stop desktop apps from using the network, so this is a promise kept by the code and checked by the build, not a sandbox.
- English and German (Settings → General).

### Differences from the Mac version

1. The drop area opens when a drag reaches the handle, not as soon as a file is picked up anywhere.
2. With the handle turned off, an invisible 2 px strip at the edge still catches drags.
3. HEIC results are always JPEG. Reading HEIC needs the free “HEIF Image Extensions” from the Microsoft Store; without it, Smallarizo says so and links to the Store.
4. The Shortcuts action becomes the command line above.
5. Space opens Smallarizo’s own before/after view instead of Quick Look.
6. “Email” fills in the recipient only with MAPI mail apps (classic Outlook, Thunderbird). Other mail apps get the files through the Windows share dialog.

## Requirements

- Windows 11 24H2 or later, x64 or ARM64

To build:

- Visual Studio 2026 Build Tools with “Desktop development with C++” (MSVC x64 and ARM64) and the Windows SDK 10.0.26100
- .NET SDK 11.0.100 (pinned in `global.json`)
- CMake, Ninja, NASM, Meson (`pip install meson`), Git
- Rust 1.99.1 with the targets `x86_64-pc-windows-msvc` and `aarch64-pc-windows-msvc` (pinned in `rust-toolchain.toml`)

## Building

```powershell
./native/build.ps1 -Arch x64
dotnet test Smallarizo.slnx
dotnet publish src/Smallarizo.App -c Release -r win-x64 -o artifacts/publish/win-x64
```

`native/build.ps1` downloads the pinned versions from `native/versions.env` and builds libjpeg-turbo, libwebp, libavif with dav1d, libjxl, qpdf, zlib and oxipng into `artifacts/native/<arch>`. The release build is a single Native AOT EXE with these libraries linked in statically. Use `-Arch arm64` and `-r win-arm64` for ARM64.

Smoke test of a published build (no window is shown; exit code 0 means everything passed):

```powershell
Start-Process artifacts/publish/win-x64/Smallarizo.exe -ArgumentList '--selftest', "$env:TEMP\smz-selftest" -Wait -PassThru
```

Packages (unsigned MSIX per architecture, an MSIX bundle, portable ZIPs and `SHA256SUMS.txt` in `artifacts/packages`):

```powershell
./packaging/Build-Packages.ps1 -Version 1.0.0
```

The third-party licence list is generated, not written by hand:

```powershell
dotnet run --project tools/Smallarizo.Tools -- licenses . src/Smallarizo.App/Assets/ThirdPartyLicenses.json
```

UI texts come from the Mac catalogues plus `tools/strings.windows.json` for the Windows-only texts:

```powershell
dotnet run --project tools/Smallarizo.Tools -- strings <path-to-mac-repo> tools/strings.windows.json src/Smallarizo.App/Strings
```

Manual test checklist: [docs/TESTING.md](docs/TESTING.md). How the code is organised: [ARCHITECTURE.md](ARCHITECTURE.md). Contributing: [CONTRIBUTING.md](CONTRIBUTING.md).

## Releases

`.github/workflows/windows-ci.yml` builds the libraries, runs all tests, publishes both architectures, runs the self test on x64 and ARM64 runners and checks the imports and licences. `.github/workflows/windows-release.yml` (started by hand with a version number) builds the MSIX bundle and ZIPs and creates a draft pre-release with SHA-256 sums. Details: [docs/RELEASE.md](docs/RELEASE.md).

The packages are unsigned. Windows installs an MSIX only when it is signed with a certificate it trusts, and an unsigned ZIP shows the SmartScreen warning. Sign the files (for example with a Certum open-source code-signing certificate) and replace them in the draft before publishing. The `Publisher` in `packaging/AppxManifest.xml` must match the certificate subject.

## Third-party libraries

Smallarizo for Windows bundles libjpeg-turbo (IJG, BSD-3-Clause, zlib), libwebp (BSD-3-Clause), libavif (BSD-2-Clause), dav1d (BSD-2-Clause), libjxl (BSD-3-Clause) with Highway, Brotli and skcms, qpdf (Apache-2.0), zlib, oxipng (MIT) with its Rust crates, and the .NET runtime, C#/WinRT, CsWin32 and the Windows App SDK. All licence texts are shown in the app under Settings → About → Open-source licences. A test fails if a linked library is missing from that list or if a copyleft licence shows up. These libraries keep their own licenses.

## License

Smallarizo is licensed under the GNU General Public License v3.0 (GPL-3.0). See [LICENSE](LICENSE).

Copyright © 2026 michelu89. The bundled third-party libraries keep their own licenses.
