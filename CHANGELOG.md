# Changelog

## 0.3.1-preview.1 — 2026-12-27

Drag and drop that starts at once with readable file names, and optional fine adjustment of a selection.

- **Drag:** dragged files are named like `SlipShot_2026-12-25_20-24-53.png` instead of `.leftshot-drag-<id>.png`; the PNG is encoded in the background when the preview appears, so dragging starts without a pause; when the temporary folder is full the oldest files are removed instead of refusing the drag (limit raised from 256 MiB to 1 GiB, still 1024 files and about 24 hours); releasing the button before a drag is ready no longer drops the image; swapped (left-handed) mouse buttons no longer cancel a held drag.
- **Capture:** optional “Adjust the selection before capturing” setting (off by default) keeps the selection open with resize handles and pixel-by-pixel arrow keys until Enter or a double-click.
- **Capture:** a maximized editor returns correctly after a capture, and a window that cannot be restored no longer blocks later captures.

Synthetic suite: 274 passing tests. Dragging into other apps was checked by hand; the selection-adjustment gestures remain an attended acceptance check.

## 0.3.0-preview.1 — 2026-12-10

Faster capture-to-result workflow, informed by a comparison with ShareX, Snipaste, CleanShot X, Snipping Tool, Greenshot and Flameshot.

- **Capture:** hover-to-snap window capture (click-through overlays ignored); magnifier with pixel coordinates and hex color; arrow-key crosshair; Enter/F for the whole monitor; Repeat last region and Capture after delay (3/5/10 s) in the tray.
- **After capture:** keyboard intents in the overlay (Ctrl+C copy, Ctrl+S save, Ctrl+E edit, Ctrl+P pin; Ctrl/Shift on release); up to three stacked preview cards; saved file name shown and selected in Explorer; no tray balloon for successful copy/save.
- **Editor:** zoom toward the pointer, Shift+wheel horizontal scroll; Shift constrains shapes, 45° lines and axis moves; text typed in place with one undo step; move cursor over annotations; right-click Delete, Duplicate (Ctrl+D), Bring to front, Send to back; steps renumber after deletion.
- **Pins:** natural size, borderless, drag to move, Ctrl+wheel zoom, wheel opacity, double-click reset, context menu.
- **Settings and tray:** press a shortcut to record it; Browse for the save folder; Enter saves; hotkey shown in the tray; unavailable items disabled; Open captures folder.
- **Reliability:** unexpected UI exceptions keep editors alive and write a bounded local `data/crash.log`; sign-out is blocked while edits are unsaved; captures refuse to hide open dialogs; a failed startup hotkey is retried on Settings save; second launch explains the app is already in the tray; corrupt settings are kept as a backup; the default capture folder follows the portable drive; stale temporary exports are cleaned; all-black frames are accepted; preview cards re-anchor after DPI changes.

Synthetic suite: 253 passing tests. Native desktop interaction for the new overlay, snapping, stacking, pins and editor gestures remains an attended acceptance check.

## 0.2.9-preview.1 — 2026-11-01

Fixed premature deletion of drag PNGs and disposal of PNG streams when a receiving app takes the payload but reports no Copy effect. Actual payload reads now preserve the handoff; format queries alone still permit cancellation cleanup. Increased the retained-file count limit from 32 to 1024 while keeping the 256-MiB byte cap and 24-hour expiry. Added opt-in bounded local diagnostics and native COM/lifetime regressions. Synthetic native OLE tests reproduce the shipped failure and verify corrected delayed reads. Real Discord/ChatGPT upload outcomes remain a separate acceptance check. See [RCA](docs/DRAG_DROP_RCA.md).

## 0.2.8-preview.1 — 2026-10-31

Selected Frame-S throughout the app, with orange-on-dark and dark-on-light header variants. Completed shared light/dark controls, menus, tooltips, annotation selection and scrollbars; added theme-aware tray rendering and Windows 11 title-bar preference. Refined settings sections and inline validation. Corrected primary hover/pressed/focus contrast and live editor theme updates. Serial synthetic suite: 134 passing tests; 36 software-rendered UI fixtures, including a pixel-matched live theme switch. Native desktop checks remain separate.

## 0.2.7-preview.1 — 2026-10-31

Moved folder access to a compact footer box beside Latest in tray; restored one primary Edit/Copy/Save/Pin row. Added three ChatGPT-generated identity concepts, exact-color original SVG masters and an audited Frame-S Windows icon at9sizes. Executable/window/tray icon resources now present; UI orange/charcoal palette uses verified brand reference colors with contrast-safe text/focus.125tests pass. Existing screenshots and user data remain untouched.

## 0.2.6-preview.1 — 2026-10-31

Added Open file location beside Edit in the left preview. It opens the configured captures folder in Windows Explorer, creating an empty folder if needed; it never saves an image. Errors stay inline. Preview actions use two compact rows. Existing app/tray icon is unchanged; image/logo generation awaits explicit user approval.

## 0.2.5-preview.2 — 2026-10-31

Save now remembers successful exports per capture snapshot. Unchanged repeat saves are no-ops; buttons become disabled Saved. Capture previews and reopened editors share save receipts but keep independent edits. Undo/redo recognizes already-exported snapshots. Failed/deleted exports remain recoverable, and confirmed Save As overwrites invalidate stale receipts. Separate copies require the explicitly named Save a copy as action. Default GitHub branch becomes main; older master history remains.

## 0.2.4-preview.1 — 2026-10-30

Save and Ctrl+S now write a uniquely named PNG directly to the configured SlipShot folder, without a location dialog. Default for this F-drive install is F:/SlipShot Captures; missing folders are created on explicit Save. Save As remains in the editor arrow menu and Ctrl+Shift+S for other paths/JPEG. Folder errors do not silently redirect or mark the document saved. No automatic saving on capture added.

## 0.2.3-preview.1 — 2026-10-30

- Default preview timeout10seconds; passive hover/focus grace capped at twice the configured duration. Real hold/drag/copy remains protected. Native pointer/foreground validation and missed-release recovery prevent stale WPF flags pinning the card indefinitely.
- Timer-driven closure remains effective if the fade never completes. New capture replaces the old card; no FIFO resurfacing or preview publication during selection. Retired cards cannot clear newer ownership.
- Copy provides persistent PNG and bitmap formats with metadata stripped, shows success/error feedback, and supersedes older pending copy retries. Optional auto-copy errors no longer misreport capture failure. Auto-copy remains opt-in.

## 0.2.2-preview.1 — 2026-10-30

Renamed the application to **SlipShot**: UI/tray labels, generated image filenames, executable/assembly/project/namespace names, build scripts, current docs and synthetic demo images. Private GitHub repository renamed to adityashelke04/SlipShot. Shortcut remains Ctrl+Alt+S. Historical releases/audit records retain their original identity. Kept the legacy single-instance mutex and drag-file prefix to coexist safely with earlier builds and retained transfers.

## 0.2.1-preview.1 — 2026-10-30

Default capture shortcut is now **Ctrl+Alt+S**, with no function key. Settings accept modified letter keys as well as function keys, reject numeric enum aliases and unmodified keys, and retain native conflict detection. Existing custom settings remain user-controlled. Includes new parser/mapping regression tests.

## 0.2.0-preview.1 — 2026-10-30

- Real preview drag-and-drop with PNG file, bitmap and PNG-stream payloads, click/drag threshold distinction and dismissal pause through the entire gesture.
- Explicit-drag temporary files retained for late consumers, canceled-file cleanup and bounded ownership-aware retention. No automatic files on capture.
- Redesigned preview/editor: compact header, labeled tool rail, contextual properties, optional annotation inspector, filled primary actions and crisp physical-pixel zoom.
- Private GitHub repository connected with origin/upstream, plus a publishing preflight. No public conversion or binary upload.
- Additional synthetic gesture, transfer and DPI tests; native IDE/terminal drop acceptance still requires manual verification.

## 0.1.0-preview.1 — 2026-10-30

Initial independent native WPF implementation: region selection, left preview, tray/hotkey/settings, all core annotation tools, bounded undo/redo, opaque redaction, PNG/JPEG export, clipboard retry handling and pinned references.

Includes synthetic NUnit tests, six offscreen editor layouts, three source audits and a documented manual acceptance matrix. Built using a small official compiler fallback because the SDK was absent. Unsigned, x64, framework-dependent. Public-release readiness, native desktop interaction and SDK publish remain unverified.
