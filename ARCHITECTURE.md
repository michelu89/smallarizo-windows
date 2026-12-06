# Smallarizo for Windows – Architecture

## Projects

| Project | Contents | References |
|---|---|---|
| **Smallarizo.Core** (`net11.0`, no Windows APIs) | Models (`Job`, `Goal`, `JobResult`, `ImageKind`), `FileIntake`, `JobScheduler`, `EngineRouter`, `QualityGuard` (SSIM), `PanelMachine`, pure decisions (`ResultDescription`, `TargetSizeChoice`, `ScreenshotWatchPolicy`, `BurstBatcher`, `MailSizePolicy`), `Formatting` | – |
| **Smallarizo.Imaging** | Decoding and encoding through WIC and the native codecs (`ImageCodec`, `Wic*`, `Native/SmzNative`), analysis and screenshot detection, palette quantisation (`PaletteQuantizer`, `IndexedPng`), target size search, metadata sanitising, SVG engine | Core |
| **Smallarizo.Pdf** | `PdfEngine` (preflight, image recompression, qpdf through `QpdfSession`), `PdfMerger` (PDF pages and images as single pages) | Imaging |
| **Smallarizo.Storage** | `ResultStore`, `Cleanup`, `HistoryStore`, `OriginalWriter` (stage as a hidden file, verify with `ResultVerifier`, then move to a free name – originals are never touched), `DiskSpace`, `AppFolders`, `AppLog` | Pdf |
| **Smallarizo.Shell** | Win32 building blocks through CsWin32: the edge handle (`EdgeHandle`), OLE drag and drop (`OleDropTarget`, `DataObjectReader`, `VirtualFile`), tray icon (`TrayHost`), screens, hotkey choices, MAPI mail (`MapiMail`), `ShellActions` | Core |
| **Smallarizo.App** (WinUI 3) | `App`, `AppState` (partial files per area), `PanelWindow`/`PanelView`, `TrayWindow`, `SettingsWindow`, `LoupeWindow`, `LicensesWindow`, sharing, clipboard, file pickers, command line, autostart, localisation (`L`) | Storage, Shell |
| **native/** | `smznative`: a small C/C++ layer over libjpeg-turbo, libwebp, libavif with dav1d, libjxl, qpdf, zlib and oxipng, linked statically into the Native AOT executable | – |
| **Rust/oxipng-ffi** | C interface to oxipng | – |
| **tools/Smallarizo.Tools** | Generators: licence list, string resources, tray icons | – |

The native libraries are built by `native/build.ps1` from the pinned versions in `native/versions.env` into `artifacts/native/<arch>`. `native/SmzNative.targets` links them into the app.

## Data flow

```
Drop on the handle / tray / Choose files / Choose folders / context menu / Open with / command line / screenshot / Ctrl+V
        │
        ▼
AppState.AskForGoal or AppState.ReceiveExternal ──► FileIntake (background) ──► Job batch (budget split)
        │
        ▼
JobScheduler.Run(jobs) ──► EngineRouter ──► ImageEngine / PdfEngine / SVG ──► ResultStore (%TEMP%\Smallarizo\Results\<id>\)
        │  IAsyncEnumerable<JobEvent>
        ▼
AppState applies each event ──► result cards, summary, save options, history
```

All entry points take the same path, so goals, saving and history behave identically however a file arrives.

## Panel state machine

`PanelMachine` (pure, tested in `PanelMachineTests`) has exactly one phase at a time:
`Hidden`, `DropZone`, `ChoosingGoal`, `Working`, `Results`, `MailOffer`, `AddingMore`, `MergeSetup`.
Events (`PanelEvent`) are fed in through `AppState.Send`; `PanelWindow` shows, hides and animates the window from the resulting phase. No other code sets visibility directly.

## Concurrency

- UI state lives on the UI thread; `AppState.Changed` tells the views to rebuild.
- `JobScheduler` runs jobs in parallel, limited by the core count and a memory budget based on the working set, and reports progress through a channel.
- Native codecs and qpdf run on background threads; cancellation is passed on through `CancellationToken`.

## Errors and diagnostics

- Engine errors are typed (`CompressionError`); user-facing texts live in one place (`ResultDescription`, the panel views).
- `AppLog` writes to `%LOCALAPPDATA%\Smallarizo\Logs\Smallarizo.log`, never file contents.

## Localization

- English is the source language, German a full translation, both in `src/Smallarizo.App/Strings/<lang>/Resources.resw`.
- The texts are generated from the Mac string catalogues plus `tools/strings.windows.json` for Windows-only texts (`tools/Smallarizo.Tools strings`).
- The app language can be chosen in Settings → General; numbers and the output suffix (“-small”/“-klein”) follow it.

## Offline by construction

- No project references a networking API. The release tests read the import tables of every shipped binary and fail on networking libraries; the MSIX requests only `runFullTrust`.
- Third-party code is limited to permissive licences; a test fails if a linked library is missing from `ThirdPartyLicenses.json`, if a copyleft licence appears, or if `ThirdParty/` no longer matches the list.

## Quality assurance

- `dotnet test Smallarizo.slnx`: Core, Imaging, Pdf, Storage, Shell and Release tests.
- Self test of a published build: `Smallarizo.exe --selftest <folder>` shrinks generated files through the real app state and checks that originals stay untouched.
- Diagnostics builds (Debug) can render every view offscreen: `--snapshots <folder>` and `--website-shots <folder>`.
- Formatting: `dotnet format Smallarizo.slnx` with the rules in `.editorconfig`.
