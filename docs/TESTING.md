# Testing Smallarizo for Windows by hand

The automated tests cover the compression, the routing, the panel state machine, the storage rules and the release checks. This list covers what they cannot: real drags between apps, the shell integration and everyday behaviour. Tick off what works and note anything odd, ideally with a screenshot.

## 0. Preparation

1. Build once: `./native/build.ps1 -Arch x64`, then `dotnet publish src/Smallarizo.App -c Release -r win-x64 -o artifacts/publish/win-x64`.
2. Start `artifacts/publish/win-x64/Smallarizo.exe`. The tray icon appears (it may be in the overflow area). There is no taskbar button.
3. For the MSIX checks (section 10), sign the package with a test certificate you trust, or wait for a signed release.

## 1. Handle, drop area and tray window

- [ ] A thin handle sits at the right edge of the screen, centred, outside the taskbar.
- [ ] Drag an **image, PDF or folder** from Explorer onto the handle: the drop area slides out.
- [ ] Drag a **text file, ZIP or music file** onto the handle: the drop area does **not** open; the handle flashes briefly.
- [ ] Hover over “Automatic” while dragging: the tile is highlighted, the text says “Release to shrink”, the other tiles are dimmed slightly.
- [ ] Let go *without* dropping: the drop area slides back in.
- [ ] After dropping, the drop area stays open and shows the result card(s): thumbnail, name, “3.4 MB → 820 kB −76 %” and a sentence about what happened.
- [ ] Below the results: **Share**, **Email**, **Copy**, **Show in Explorer**, **Done**. Each card can be dragged out.
- [ ] **X** on a card removes exactly that file; the close button at the top only hides the drop area (the list stays); **Done** ends the session and clears the list.
- [ ] **Collecting:** with a result shown, dragging another file keeps the cards and shows **“Add more”** (last used goal first). New files appear at the top.
- [ ] Share / Email / Copy / Show in Explorer apply to **all** cards; the summary at the top can be dragged out (all files at once).
- [ ] While work is still running, more files can be dropped and finished cards removed.
- [ ] After sharing, an email or a successful drag-out, the drop area slides in. If the pointer is on it, it stays; otherwise it closes after about 2 minutes.
- [ ] Left-click on the tray icon: window above the icon with **“Choose files…”** and **“Choose folders…”**, the current result, history, “… saved”, “Settings…”, “Quit”. Esc or a click elsewhere closes it.
- [ ] Right-click on the tray icon: menu with Choose files…, Choose folders…, Settings…, Quit.
- [ ] “Choose files…” → choose files → “Choose a goal” appears at the handle.
- [ ] “Choose folders…” (panel, tray window, tray menu) → choose one or several folders → all supported files inside, subfolders included, hidden files skipped → “Choose a goal” appears; unsupported files are counted as skipped.
- [ ] Keyboard shortcut **Ctrl+Alt+Shift+K**: the drop area opens at the handle; pressing it again closes it.
- [ ] Start a fullscreen game or video: the handle hides; it comes back when you leave fullscreen.

## 2. Dragging in – sources

Drag one image from each source onto **Automatic**:

- [ ] Explorer (single image, several images, a folder with subfolders)
- [ ] Desktop
- [ ] Edge and Chrome: an image from a web page
- [ ] Photos app
- [ ] Snipping Tool: drag the screenshot from its window
- [ ] OneDrive file that is only online (cloud icon): the card shows “Downloading from the cloud”, then continues normally
- [ ] Outlook attachment dragged straight from a mail (virtual file): note what happens; virtual files are not supported yet
- [ ] A damaged file (a text file renamed to `.jpg`): shown as failed, the app keeps running
- [ ] An animated GIF: “Animated – left unchanged”
- [ ] Clicking a tile opens the file picker

## 3. Goals and email

With one large HEIC photo from a phone, one PNG screenshot and one WebP:

- [ ] **Automatic** – clearly smaller, no visible difference
- [ ] **Fit to size** – 1 MB / 2 MB / 5 MB / custom; sentence “Now fits in 2 MB”
- [ ] **Tiny** – even smaller, quality still acceptable
- [ ] HEIC results are JPEG files
- [ ] Without the HEIF Image Extensions installed: the HEIC card says the extension is needed and “Get it in the Microsoft Store” opens the Store page
- [ ] An already very small JPEG: “Already optimal”
- [ ] Several large photos, then **Email**: over 5 MB together → “Shrink to 5 MB for email” / “Attach as they are”
- [ ] With classic Outlook or Thunderbird as default mail app: **Email** opens a new message with the attachments and the recipient from the settings
- [ ] With the new Outlook or no mail app: **Email** opens the Windows share dialog; Settings shows the note that no suitable mail app was found
- [ ] Progress ring on the thumbnail; **Esc** / “Cancel” stops a large batch

## 4. PDF

- [ ] A scanned PDF with large images on **Automatic**: clearly smaller, text still selectable
- [ ] While working, “Page X of Y” is shown
- [ ] Password-protected PDF: password field in the card; wrong password → “Wrong password”; correct → the result opens with the same password
- [ ] Signed PDF: “Signed PDF – left unchanged”
- [ ] PDF with form fields: the fields still work afterwards
- [ ] **Alt+click** on the PDF result: comparison with two synchronised page columns

## 5. Dragging out and sharing

Drag the result summary (“14.2 MB → 3.1 MB −78 %”) into each target:

- [ ] Outlook / Thunderbird: new mail → the attachment is the *compressed* file
- [ ] Edge and Chrome: an upload field on a web page
- [ ] Teams or Slack: a message
- [ ] Explorer: onto the desktop → the file is copied, the original stays unchanged
- [ ] After a successful drop, the drop area slides in
- [ ] **Ctrl+C** in the drop area, then **Ctrl+V** in Explorer: copies the result files
- [ ] **Space** on a result: before/after view opens; Space or Esc closes it

## 6. No purchase, no tip

- [ ] Nowhere in the app is there any hint of a purchase, donation or tip

## 7. All features available

- [ ] Click a result → before/after window with a divider; **Alt+click** → loupe with 100 % / 200 %
- [ ] Tray window → “History (24 hours)” is always there (also empty, with a hint), expands, entries can be dragged out, “Clear history” works
- [ ] Settings → Saving → next to the original: `Name-small.jpg` (German: `Name-klein.jpg`) appears next to the original
- [ ] Command line: `Smallarizo.exe --goal tiny photo.jpg` and `Smallarizo.exe --mb 0.5 photo.jpg` (with the app already running, the files go to the running instance)

## 8. Settings (three pages)

- [ ] **General:** turn off “Show drop zone while dragging” → dragging onto the handle does nothing; turn it back on
- [ ] **General:** try all 8 positions and both screen options; with two screens, “screen last used” follows the pointer
- [ ] **General:** turn the handle off → nothing visible at the edge, but dragging onto the edge still opens the drop area
- [ ] **General:** language English/German → “Restart now” restarts in the other language
- [ ] **General:** “Open at login” on → sign out and in → the app runs, nothing is shown; off again. The ZIP version uses the Run key, the MSIX version the Startup task; if it is turned off in Windows Settings → Apps → Startup, Smallarizo says so
- [ ] **General:** another keyboard shortcut works immediately; a shortcut taken by another app shows a hint
- [ ] **General:** email recipient is used by MAPI mail apps
- [ ] **Saving:** custom target size appears in the size choice of the drop area
- [ ] **Saving:** “Delete results now”
- [ ] **About:** version, licence “GPL-3.0”, “Open-source licences” (search, each entry with full text)
- [ ] “… saved” survives a restart

## 9. Robustness and accessibility

- [ ] 200+ photos at once: the app stays responsive; Task Manager shows well under 1 GB
- [ ] Narrator: tiles are read as buttons with name and hint, progress as a percentage, results are announced
- [ ] Sleep during a batch: everything continues afterwards
- [ ] Dark and light mode: the windows follow. Buttons, selection, drop-hover and links use the Smallarizo indigo, also when the Windows accent colour is red or another colour; only high-contrast themes use the system colours (handle included)
- [ ] Display scale 100 %, 150 %, 200 % and a second screen with a different scale: handle and drop area are sharp and correctly placed
- [ ] Taskbar on another edge or auto-hide: handle and drop area stay inside the work area

## 10. Explorer integration (MSIX only)

- [ ] Right-click on images/PDFs → “Show more options” → **“Shrink with Smallarizo”** → “Choose a goal” appears
- [ ] Several files selected → one panel with all files
- [ ] “Open with” → Smallarizo → “Choose a goal”
- [ ] Smallarizo does **not** become the default app for images or PDFs
- [ ] Uninstall via Settings → Apps: nothing is left running

## 11. New screenshots (optional, off by default)

- [ ] Settings → General → turn on “New screenshots: offer at the edge” → choose the folder (Pictures\Screenshots is suggested)
- [ ] Win+PrtScn → after a second the result slides in at the edge and disappears after about 12 seconds (it stays while the pointer is on it)
- [ ] Three screenshots quickly → **one** result with three cards
- [ ] Older screenshots are never processed; the original stays unchanged
- [ ] Rename or delete the folder → the setting turns itself off with a hint
- [ ] The clipboard is **never** read automatically

## 12. Window transitions

- [ ] Move slowly from tile to tile while dragging → the highlight moves without flashing
- [ ] Drop → “Shrinking…” → result: the panel grows and shrinks with its content, nothing jumps
- [ ] Windows Settings → Accessibility → Visual effects → Animation effects off → only fades, no sliding
- [ ] Clicks next to the drop area reach the window behind it
- [ ] The drop area never steals focus from the app you are typing in, except when you click into it

## 13. Paste with Ctrl+V

- [ ] Win+Shift+S → snip → click the handle → Ctrl+V → “Choose a goal” with 1 file → result “Pasted image … .png”
- [ ] Files copied in Explorer (Ctrl+C) → drop area → Ctrl+V → same as dropping
- [ ] Only text copied → Ctrl+V → hint “The clipboard contains no image and no file.”
- [ ] Without Ctrl+V, Smallarizo never reads the clipboard

## 14. Honest quality

- [ ] Below the goals a short line says what happens (“Looks like the original”, “As good as possible up to 2 MB”, “Much smaller, visibly softer”)
- [ ] Each result card shows a coloured dot: Lossless, No visible difference (green), Slightly visible (yellow), Clearly visible (orange)
- [ ] Large photo with a small custom size (0.2 MB): yellow/orange label, “Use better quality (… MB)”; clicking it switches the card, “Use smaller version” undoes it, the total adjusts

## 15. Originals and files

- [ ] After every test above, the originals have the same size, date and content as before
- [ ] A result next to the original never overwrites an existing file; a second run creates “Name-small 2.jpg”
- [ ] A downloaded image (with the “This file came from another computer” mark) keeps that mark on the result (file properties)
