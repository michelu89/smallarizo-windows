# Smallarizo for Windows – Architecture

## Projects

| Project | Contents | References |
|---|---|---|
| **Smallarizo.Core** (`net11.0`, no Windows APIs) | Models (`Job`, `Goal`, `JobResult`, `ImageKind`), `FileIntake`, `JobScheduler`, `EngineRouter`, `QualityGuard` (SSIM), `PanelMachine`, `GoalSpec` (one table of what each goal means), `GoalOptions` (which goals fit a drop), `IntakeGate` (screenshots wait while a goal is chosen or a merge is set up; choosing new files replaces the ones that waited), `IntakePlanner` (one `DropPlan` per drop: duplicates and files already running are dropped, SVG-only drops become Auto, then the budget split), `ResultVerdict` (missed target, pass-through and whether an alternative is worth offering), `CommandLine` (parsing; the second instance makes relative paths absolute before handing over), `FormatPolicy` (output format and when the original is kept), `IPassThrough`, `ScreenshotInbox` (which new screenshots to offer, in bursts, retrying files still being written), `TempAreas` (every temp folder), pure decisions (`ResultDescription`, `TargetSizeChoice`, `MailSizePolicy`), `Formatting` | – |
| **Smallarizo.Imaging** | Decoding and encoding through WIC and the native codecs (`ImageCodec`, `Wic*`, `Native/SmzNative`), analysis and screenshot detection, palette quantisation (`PaletteQuantizer`, `IndexedPng`), target size search (each file decoded once; scaled candidates keep the print size), the encoder behind `IRasterCodec` (render, encode, PNG palette attempt, oxipng, SSIM measuring), `OriginalPassThrough` (keeps the original without private metadata), metadata sanitising, SVG engine | Core |
| **Smallarizo.Pdf** | `PdfEngine` (preflight, image recompression, qpdf through `QpdfSession`), `PdfTargetSearch` (orders the dpi/quality steps from the goal's `GoalSpec` values by size and binary-searches for the largest one that fits the budget, behind a `PdfOptimizer` seam), `PdfMerger` (PDF pages and images as single pages) | Imaging |
| **Smallarizo.Storage** | `ResultStore`, `InboxArea` (pasted and dragged-in copies, one folder per file, released one by one; `ImportAll` keeps all copies or none, `CopyInto` removes the folder of a copy that failed), `Cleanup`, `HistoryStore` (cached, written in the background, file checks outside the lock, flushed on quit and restart after pending saves), `SettingsFile` (JSON settings with batched writes and named changes), `OriginalWriter` (stage as a hidden file, verify with `ResultVerifier`, then move to a free name – originals are never touched), `DiskSpace`, `AppFolders`, `AppLog` | Pdf |
| **Smallarizo.Sessions** | `Session`: one panel session without window code – starting batches, applying job events, saving (`SaveMode`), history, passwords, “keep original format”, the better-quality alternative and merging. Each item keeps the job it came from, so unlocking, “keep original format” and the better-quality alternative re-run it with the same budget share and target. `PanelPresence` decides the idle timeout and drag sessions of the panel window without window code. `ThumbnailCache` keeps card pictures per lineage, so reruns and restored results keep theirs, and loads at most two at a time. `Session.Card` builds the `CardFacts` a result card shows (description, merge pages and notes, PDF/A note, saved place, store link). `MailHandoff` runs the mail flow (offer to shrink, compose after shrinking, fall back to sharing) behind `IMailComposer`. `PanelFlow` owns the `PanelMachine` and turns intents (drop, choose goal, cancel, clear, drag, idle, mail, merge) into panel phases and batches, including the idle timeout to use; its `Screen` and `Escape` say what the panel shows and what Escape does. Leaving the goal choice in any way discards the pasted copies that waited for it, and cancelling it returns to what was shown before (`PanelMachine.BeforeGoal`). `Session.Choose` is the one place a result becomes the chosen one (savings, saving first and only then removing the replaced copy, history); the session keeps one saved copy per lineage, so quick swaps, “keep original format” and its undo replace that copy instead of adding one, saved copies of lineages that are gone are forgotten, a result the session ended on during a rerun is not brought back, and a cancelled or failed rerun brings back the previous result. `Session.Offers` tells a result card what to show, with the swap total counted per batch, and `Session.RerunAll` reruns a whole session (mail shrink) through the same path. `ResultFiles` owns temporary files: results, alternatives and inbox copies are released by one policy (removing a card drops everything, ending a session keeps the chosen result for the history), through one `Drop`/`Abandon` path; results a rerun will replace are tracked by the session until the rerun ends, so clearing or removing during a rerun releases them, and quitting releases waiting files at once. A batch cancelled while its files are still being read adds nothing and discards its pasted copies; intake can be cancelled and does not follow linked folders. Merging is a cancellable session operation that writes into the session's `InboxArea` and cleans up after a failure or cancel. Reports `Changed`, `Idle`, `Saved` and typed `SessionNotice`s; outside services come in through `SessionServices`, so tests swap them | Storage |
| **Smallarizo.Shell** | Win32 building blocks through CsWin32: the edge handle (`EdgeHandle`), OLE drag and drop (`OleDropTarget`, `DataObjectReader`, `VirtualFile`), tray icon (`TrayHost`), screens, hotkey choices, MAPI mail (`MapiMail`), `ShellActions` | Core |
| **Smallarizo.App** (WinUI 3) | `App`, `AppState` (WinUI adapter over `PanelFlow` and `Session`: pickers, clipboard, sharing, mail, thumbnails and notice texts; partial files per area), `PanelWindow`/`PanelView`, `TrayWindow`, `SettingsWindow`, `LoupeWindow`, `LicensesWindow`, sharing, clipboard, file pickers, autostart, localisation (`L`) | Sessions, Shell |
| **native/** | `smznative`: a small C/C++ layer over libjpeg-turbo, libwebp, libavif with dav1d, libjxl, qpdf, zlib and oxipng, linked statically into the Native AOT executable | – |
| **Rust/oxipng-ffi** | C interface to oxipng | – |
| **tools/Smallarizo.Tools** | Generators: licence list, string resources, tray icons | – |

The native libraries are built by `native/build.ps1` from the pinned versions in `native/versions.env` into `artifacts/native/<arch>`. `native/SmzNative.targets` links them into the app.

## Folder layout

Each project groups its files by area. Namespaces stay one per project (`Smallarizo.Core`, `Smallarizo.Sessions`, …), so moving a file between folders never changes code; the folder says where a type belongs, the project says which layer it is in. Tests mirror the folders of the project they test.

| Project | Folders |
|---|---|
| **Core** | `Jobs` (jobs, events, scheduler, engine seams), `Goals` (goals, target sizes, output format), `Quality` (SSIM, levels, verdicts, descriptions), `Formats` (image kinds and traits), `Intake` (file intake, drop plans, screenshots, command line), `Panel` (panel state machine, positions, drag verdicts), `Common` (formatting, temp folders) |
| **Imaging** | `Codecs` (WIC and native codecs, pixels, PNG and palettes), `Engine` (image engine, target size search, pass-through), `Analysis` (analysis, geometry, probing, screenshot detection), `Metadata`, `Native`, `Svg` |
| **Pdf** | `Compression` (PDF engine, target search, preflight, qpdf), `Merge` |
| **Storage** | `Results` (result store, inbox, saving next to originals, cleanup), `History`, `Settings`, `Infrastructure` (app folders, log) |
| **Sessions** | `Session` (the session and its partial files, services, result files, saved copies), `Panel` (panel flow and presence), `Cards` (what a result card shows), `Mail`, `Merge`, `Diagnostics` |
| **Shell** | `DragDrop` (OLE drop and data objects), `Windows` (native windows, edge handle, screens), `Tray`, `Input` (hot keys), `Mail` (MAPI), `System` (shell actions) |
| **App** | `State` (`AppState` and settings), `Views/Panel`, `Views/Settings`, `Views/Tray`, `Views/Loupe`, `Views/Licenses`, `Services` (clipboard, sharing, pickers, screenshots, thumbnails), `Localization`, `UI` (shared controls and colours), `Diagnostics` (log, self-test); `App.xaml` and `Program.cs` stay at the root |

## Data flow

```
Drop on the handle / tray / Choose files / Choose folders / context menu / Open with / command line / screenshot / Ctrl+V
        │
        ▼
AppState.AskForGoal or AppState.ReceiveExternal ──► FileIntake (background) ──► IntakePlanner (DropPlan: dedupe, goal, budget split)
        │
        ▼
Session.Start ──► JobScheduler.Run(jobs) ──► EngineRouter ──► ImageEngine / PdfEngine / SVG ──► ResultStore (%TEMP%\Smallarizo\Results\<id>\)
        │  IAsyncEnumerable<JobEvent>
        ▼
Session applies each event ──► AppState ──► result cards, summary, save options, history
```

All entry points take the same path, so goals, saving and history behave identically however a file arrives.

## Panel state machine

`PanelMachine` (pure, tested in `PanelMachineTests`) has exactly one phase at a time:
`Hidden`, `DropZone`, `ChoosingGoal`, `Working`, `Results`, `MailOffer`, `AddingMore`, `MergeSetup`.
Events (`PanelEvent`) are fed in through `AppState.Send`; `PanelWindow` shows, hides and animates the window from the resulting phase. No other code sets visibility directly.

## Concurrency

- UI state lives on the UI thread; `AppState.Changed` tells the views to rebuild.
- `JobScheduler` runs jobs from one shared pool, limited by the core count and a memory budget based on the working set across all runs; better-quality jobs run in a background lane that yields to waiting batches. Progress comes through a channel.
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

- `dotnet test Smallarizo.slnx`: Core, Imaging, Pdf, Storage, Sessions, Shell and Release tests.
- Self test of a published build: `Smallarizo.exe --selftest <folder>` shrinks generated files through the real app state and checks that originals stay untouched.
- Diagnostics builds (Debug) can render every view offscreen: `--snapshots <folder>` and `--website-shots <folder>`.
- Formatting: `dotnet format Smallarizo.slnx` with the rules in `.editorconfig`.
