# Decisions — TransPeek Windows

Every locked decision, with the reason. New decisions append here;
nothing is removed, only superseded (note the date). This file holds
decisions only: hard-bug lessons live in `TROUBLESHOOTING.md`, what
changed lives in `CHANGELOG.md` (1–2 lines per entry), and open work
lives in `TASK_QUEUE.md`. Raw test feedback and crash logs are not
recorded in docs (Manh, 2026-12-12). Architecture as it currently
stands: `ARCHITECTURE.md`.

## Stack

- **WinUI 3 + C#, Windows App SDK 1.8.12 (.NET 8)** — native Windows
  UI with direct UI Automation / Windows.Media.Ocr / SpeechSynthesis
  access, ~10–20 MB app. Rejected: Electron (~150 MB), Flutter (weak
  UIA/hotkey plugins), Python (packaging pain), Tauri (Rust+JS
  maintenance, weaker panel/accessibility). WPF + C# is the fallback
  if WinUI 3 blocks packaging.
- **No Rust rewrite, no Rust core (Manh, 2026-12-12):** (1) Rust
  bridge libraries for the OS APIs this app lives on (UI Automation,
  Windows.Media.Ocr, SpeechSynthesis; macOS Accessibility, Vision
  OCR, AVSpeechSynthesizer) are incomplete, stale, or unmaintained —
  when Microsoft or Apple updates an API, the bridge breaks with it,
  and this app would own the repair; (2) C# calling Microsoft APIs
  (Swift calling Apple APIs on mac) is the official path, with full
  documentation and errors that are easy to look up, while routing
  through Rust only adds a fragile layer in the middle. Even a hybrid
  Rust core (pure logic only, native UI + OS calls) still adds an FFI
  bridge to maintain, and the heavy part of TransPeek is OS
  integration, not shared computation. Revisit only if the shared
  pure logic grows large and the two native implementations start
  diverging badly.
- **Windows App SDK 1.8.x, not 2.x (2026-11-08):** 2.x refactors
  packaging (metapackage); upgrade is a deliberate follow-up before
  Store submission, not a silent bump.
- **Target `net8.0-windows10.0.22000.0`**, unpackaged, self-contained,
  publish `win-x64` (raised from the original 19041 target).
- **Direction:** translation/lookup first, OCR supports it; TTS is
  the other main feature. One float icon: hover → translate,
  click → listen. Mac leads on idea/design/feature/logic; Windows
  follows in native Windows terms. UI language English first,
  Vietnamese later when the app is finished (see UI language below).

## Packaging, release, updates

- **Unpackaged (no MSIX) for v0.1 (2026-11-08):** Manh runs the exe
  directly to test; self-contained Windows App SDK runtime ships
  with the app. Trade-off: no Store, no auto-update, no package
  identity (system toasts unreliable). Packaged/MSIX at release time.
- **Binary assets cannot be pushed via the GitHub connector** — they
  go up via the browser in their own commit before the code commit
  referencing them, so CI never references a missing file
  (DonateCard.png, TransPeek.ico). The tray icon remains an embedded
  base64 PNG (`Assets/EmbeddedIcon.cs`); the exe carries
  `Assets/TransPeek.ico` via `<ApplicationIcon>`.
- **Update check is a simple check only (Manh, 2026-11-08):** "Check
  for Updates" calls the GitHub Releases API, compares tag vs running
  version, shows a link; the user downloads/installs by hand. No
  updater library, no auto-download, no auto-install. No network →
  gentle error, never a crash. Velopack deferred to release time.
- **Pre-release zip name `TransPeek-Windows-<run>.zip`**
  (2026-11-13, mirrors mac): instantly distinct from a future stable
  zip; version still shows on the release page and in About.
- **Release notes rule (2026-11-21):** every release/pre-release
  description carries a `## What's new` section in English listing
  headline features, added manually after each green main CI.
- **Crash trap + crash log:** `Application.UnhandledException` writes
  to `%LOCALAPPDATA%\TransPeek\crash.log` and marks handled, plus
  log-only `AppDomain`/`TaskScheduler` handlers. The app previously
  died silently with no handler.

## Architecture

- **`TransPeek.Core` (`net8.0`, platform-neutral)** — providers,
  coordinator, dictionary links, favicons, OCR interfaces +
  Tesseract, settings, update check; no WinUI/WinRT, so it
  builds/tests anywhere. **`TransPeek` app** — windows, tray,
  hotkeys, UIA, capture, Windows OCR. **`TransPeek.Tests`** — Core
  logic only.
- **OCR interface takes PNG bytes**, so Tesseract lives in Core and
  only the Windows.Media.Ocr provider needs WinRT.
- **One folder/module per feature (2026-11-17):** new features
  (Fast Read/RSVP, BreakTimer, Shortcuts, …) live in their own
  folder with UI + logic together, never stuffed into the
  translate code. Same structure on mac + Windows; not split too
  small. The tab frame stays thin; only thin joints touch shared
  code; truly shared things stay shared, never duplicated.
- **Native first, custom later:** check the native control/API
  first; build custom only when native is missing or not good
  enough, and tell Manh before building the workaround. Working,
  well-tested code stays untouched — connect a separate path and
  reuse its behaviour through callbacks.

## Selection, float icon, panel

- **UIA `TextPattern.GetSelection` (FlaUI.UIA3) is the primary
  selection source**, polled ~300 ms. **Clipboard Ctrl+C is
  fallback, user-initiated only** (hotkey/tray), restoring prior
  clipboard content afterwards — simulating Ctrl+C unprompted would
  clobber the clipboard.
- **Click-outside-to-dismiss via low-level mouse hook
  (WH_MOUSE_LL)**; **toast is a custom in-app window**, not
  AppNotifications (unpackaged apps have no app identity).
- **Float icon interaction (mac model): click = listen, hover =
  translate panel.** Click cancels the hover timer and switches the
  mark to speaker without opening the panel; hover past the delay
  opens the panel; while speaking, hover is blocked. Click/Alt+click
  routing is XOR (`altHeld != clickReads`) with the preview glyph
  using the identical formula. The resting icon is always the plain
  blue "A" (`#0078D4`, regular weight, translate-first) regardless of
  the Click setting; A+ (Fast Read) is bold turmeric. Speaker glyph
  is E767 "Volume" (with waves — the no-waves cone renders
  off-centre in the circle). Keep letter "A", drop 文.
- **Float icon sizes are user settings (2026-11-22):** selection
  icon and auto-show icon pickers in Settings > General, both
  default 24pt; glyphs scale with the circle; size is read live on
  each show. Already-chosen sizes are never overwritten by a new
  default.
- **Trigger icon never shows over own windows:** own-process
  selection is skipped by process id, and a second guard suppresses
  the icon when the selection point lies inside a visible own
  topmost window (panel, trigger icon, capture overlay). Settings
  is excluded from that guard — only topmost/fullscreen windows
  suppress the icon.
- **Block-text hover (2026-11-21):** resting the mouse on a text
  block shows the float icon for that block — Model A single-point
  hit-test (`FromPoint`), never a UIA tree scan. Default ON, no
  word-count filter, selection always beats hover, hover text uses
  the same action path as selection. Dwell is its own setting
  ("Hover text delay", default 0.4s), separate from the
  hover-icon-to-open-panel delay. Known limits: elevated apps are
  unreadable from a normal-integrity process (UIPI);
  scroll-following deliberately deferred.
- **Alternative icon in Fast Read (2026-11-22):** selecting text
  while reading shows a separate icon (hover translates, click
  listens via its own speech service), no Read action, no
  right-click menu, ignores "Click icon for:", separate module path
  — the working float-icon logic is not modified. Windows polls UIA
  selection (~300ms, own process only), which also catches keyboard
  selection.
- **Panel drag is the native caption region**
  (`InputNonClientPointerSource.SetRegionRects(Caption)`, physical
  pixels scaled by DPI); the title bar holds only text so the whole
  row is the region. Panel title block is three centred lines:
  "TransPeek" / "Translate anywhere, Peek instantly!" / "Hover icon
  to translate, Click to listen" — only the first word of each
  clause capitalised, never Title Case; gap below the block is
  exactly one line, scaling with the top-bar font.
- **Panel layout (mac parity):** output is one card per provider
  (provider name heads the card, selectable read-only text);
  language pickers sit above the output; "via Google Translate"
  sits below the pickers. Capture OCR is at the right of the
  language row; each side has Speak + Copy together on the right;
  the Actions row keeps Pin + Settings. Input speaker sits inside
  the input box, bottom-right, like the output speaker. Panel has
  no Close (X) — Esc and click-outside close it. Pin (footer, next
  to gear) blocks click-outside/Esc auto-hide while pinned.
- **Panel size:** locked spec in `UI/UX_DESIGN/FLOAT_POPUP_PANEL_UX.md`
  (default open 420×450, min 400×450, max 600×800, output cap 260,
  min card 218, auto-fit + snap-back, back to default on every
  open). The panel is user-resizable by native borders; short text
  snaps back on release, long text grows the output past its cap.
  **Minimum height includes the live-measured window frame**
  (outer = client need + frame) and the panel keeps its native
  frame — see `TROUBLESHOOTING.md` for the speaker-cover bug.
  Resize indicator is three diagonal lines flush against the
  corner, decorative only; footer build text is tight to the right
  edge.
- **Panel tabs:** fade-in 0.15s on tab switch (skipped before first
  load); panel-left is one shared scroll area; no ←/→ keyboard tab
  switching — chevrons remain the non-swipe fallback. Centre-panel
  Capture OCR / Fast Read buttons carry 1px coloured borders.
- **No font-size controls in the panel** — sizes are adjusted only
  in Settings → Appearance (in-panel A−/A+ buttons were added then
  removed at Manh's instruction).

## Translation and dictionary

- **Google Translate (free GTX endpoint) is the default**, plus
  custom OpenAI-compatible endpoints (user key/endpoint, BYOK).
  Fallback order: primary → fallback → other enabled → Google free
  safety net last; when all fail, report the first provider's
  error. API keys in plain text in `settings.json` are a v0.1 debt
  (Credential Locker is the post-v0.1 fix).
- **Google languages (2026-11-19):** all 249 Google languages for
  source and target, plus legacy `pt` as a 250th entry; 20
  most-used pinned first, then A–Z. Codes pass unchanged except
  `zh-Hans`→`zh-CN` and `zh-Hant`→`zh-TW`; never truncate at `-`.
  The searchable picker is a native `AutoSuggestBox` with one shared
  helper; leaving without a pick restores the saved language.
- **Google 429 (2026-11-15):** retry the same provider up to 3
  times with 1s→2s→4s backoff, then a clear rate-limit message.
  **No fallback to the next provider on 429** (Manh).
- **Dictionary mirrors mac Phase 1:** same 5 defaults (Oxford /
  Cambridge / Cambridge Vi / Google Dictionary / YouGlish), same
  `{word}`/`{text}` templates and validation, Icon+Text / Icon-only.
  Default Google link is `{text}+meaning`, not `define+{text}`.
  Dictionary bar: horizontal scroll, wheel scrolls, drag pans,
  plain click opens, hidden with no lookup text. Favicon chain
  `<host>/favicon.ico` → Google s2 → DuckDuckGo with disk cache and
  magic-byte check, never blocking the panel.
- **Share row** (6 platforms) in Settings > About and at the end of
  panel-left content, one shared implementation; Facebook/LinkedIn
  share link only.

## OCR and capture

- **Tesseract is the default for Vietnamese** (tessdata_best;
  `eng`+`vie` bundled with the app so OCR works out of the box, CI
  fails if either bundled file is <1 MB; extra languages download
  on demand and auto-add their BCP 47 code to `OcrLanguages`).
  **Windows.Media.Ocr is the fallback**, retried once on Tesseract
  failure. TransPeek does not write its own OCR engine. README
  states the numbers: translation 249 languages, Tesseract 123.
- **Screenshot-background region capture** for all region flows:
  capture the display before showing the overlay, show that
  screenshot as the overlay background, crop from the same
  screenshot; live capture only as fallback. Capture itself:
  Windows.Graphics.Capture first, GDI BitBlt fallback. Region
  picker covers the display containing the cursor.
- **Capture screen UI:** no dim (over an opaque surface it reads as
  a flat fill and the user picks blind), crosshair cursor, hint
  chip hit-test-invisible, **no floating Cancel button** — exits
  are Esc (low-level hook, since a tool window may never get
  keyboard focus), right-click, Alt+F4. No Esc
  `KeyboardAccelerator` anywhere — it renders a floating "Esc" key
  tip (see `TROUBLESHOOTING.md`).
- **Screenshot Copy: app capture primary, system Snipping Tool
  fallback only on capture failure** — `ms-screenclip:` gives no
  completion signal, so the app can never know when to step in if
  it goes first. Fallback is Screenshot Copy only; OCR flows need
  PNG bytes inside the app.

## TTS, reading, speaker

- **System voices only for 0.1.4** (`Windows.Media.SpeechSynthesis`).
  No SAPI / external-engine auto-detection (Manh, 2026-11-16), no
  Edge, no Azure at this stage.
- **Speaker law:** one voice at a time, both directions; separate
  speaker indicator where the user clicked; Read speaker is its own
  control. **One shared remembered speaker state** across Full,
  Lite and Rest window (persisted, default OFF); toggling anywhere
  is remembered everywhere, no live sync between open surfaces.
  Each reading surface owns its own speech service.
- **Two reading styles by name:** "RSVP Focus" (default) and "Basic
  Reading" (scrolling full page), chosen in both Full and Lite.
  Context Style 1 (default, book-page) / Style 2 (scrolling
  paragraph) is a separate setting; its picker was removed from the
  Full flyout as duplication. Window Read settled style is locked
  in `FEATURES/FAST_READ.md`.
- **Phrase speech (2026-11-21):** with sound on, text splits into
  sentence/clause phrases, each one utterance chained via
  `SpeechEnded`; focus/highlight advance per phrase (WinRT speech
  has no per-word callback). Pause stops speech, resume restarts at
  the current phrase, speech failure falls back to the timer. A
  `ProGate.WordSyncEnabled` flag gates this routing at one check.
- **Multi-word chunk pivot:** the middle word carries the pivot
  character — highlight must never disappear when Words > 1.
- **Reading keys are focus-only (2026-11-22):** Space/←/→/↑/↓ act
  only when the reading surface is focused; no global key capture,
  ever. Space replays a finished read (Rest-window countdown
  excepted); Enter confirms Done whenever it is visible. Wheel
  over focus text changes focus size; wheel over context scrolls
  it; vertical drag on context changes Context size %; Basic
  Reading font size is click-drag, wheel scrolls the page.
- **WordPlayer:** one shared word pointer, two drivers (timer /
  speech), pause keeps the exact word, resume continues from it.
  On-page highlight is two separate layers sharing that pointer:
  speak by language segment, highlight by WPM timer with
  forward-only re-sync (merged PR #11, 2026-12-11). Branches still
  being developed are kept after merging to main; delete only when
  Manh says so.
- **Focus-Rest:** one shared `RsvpReaderViewModel` for Full and
  panel Lite; defaults Focus repeat ON, rest-eyes OFF; a reminder
  never steals the screen while reading (banner + orange dot, waits
  until reading stops); no system toast for now. Tray "Reading"
  section holds Fast Read + Focus & Rest. "Read in:" reads this
  text now (Lite in panel / Full window); "Run FastRead in:" is the
  default for future opens; reminder destination is named
  "FastRead Lite Window" because reminders never open Full.
- **Completion:** reading time counts actual playing time;
  congratulation + share row on finish; Lite reminder reads end in
  a countdown screen like the Rest window. Confetti is drawn
  natively (no extra package) — see `TROUBLESHOOTING.md` for the
  ShapeVisual lesson.

## Tray, hotkeys, Settings

- **Tray menu mirrors the mac menubar design**, full features except
  Check for Updates and Smart Translation (deferred). No Permissions
  Guide — Windows never asks for macOS-style grants. Tray header
  shows the CI build number, "TransPeek 0.1.4 (36)"; About version
  line is "Release 0.1.4 (Build CI #N)" linking to the Releases
  page. Tray items carry RelayCommands, never bare Click handlers
  (H.NotifyIcon invokes Commands only).
- **Naming is verb-first and identical in tray and Settings:**
  "Translate Selection", "Translate Clipboard", "OCR Screen
  Translate", "OCR to Clipboard" (singular), "OCR to Clipboard -
  Translated". Hotkey labels are exactly the tray names, no prefix,
  no examples.
- **Hotkeys:** one global hotkey per tray action, changeable in
  Settings > General, recorded by pressing the combination in the
  box (modifier required, Esc cancels); duplicate chords rejected
  in Settings because Win32 silently drops duplicate registration.
  No hotkey for Quit. Settings order follows the tray menu;
  defaults include OCR-to-Clipboard-Translated Ctrl+Alt+R and
  Translate Clipboard Ctrl+Alt+L.
- **Launch at login via registry Run key** (HKCU, no admin rights).
  General page: Keyboard shortcuts at the top, Launch with Windows
  first in the behaviour group. Hover delay default 0.5s, Auto-hide
  default 5s, both stated in labels and shown in seconds.
- **Settings window:** native nav pane only — the custom
  drag-resize handle was removed after repeated trouble; fixed pane
  width 250 with built-in expand/collapse. Appearance is a section
  inside General, not a tab. Three font sliders (Source &
  Translation 14, App name & Slogan 17 with slogan −1, Setting Text
  Size 15 with description −1), each header showing current and
  default size on the same line, applied live. Settings opens
  centred on launch with a startup toast, because a tray-only app
  whose icon Windows hides looks like it never started.
- **Restart TransPeek** stays in tray + About as a recovery path;
  remove only if Manh says so. Tray Diagnose submenu (open log
  files) is permanent.

## UI language, About, donate, license

- **English is the base UI language; Vietnamese later, then
  zh-Hans/ko if needed (Manh, 2026-11-11).** Strings live in
  `Strings/en-US/Resources.resw`; XAML via `x:Uid` with English
  literal fallback, code via `AppStrings.Get(key, fallback)`; a
  lookup never shows blank. Adding a language = one new `.resw`,
  no code change. Translate only once the app is final. Core stays
  English-only literals. Label changes must edit both XAML and
  `.resw` — resw values override XAML at runtime.
- **Standing text rule (Manh, 2026-11-15):** correct Manh's
  spelling/capitalisation when putting text into the app; the
  slogan "Translate anywhere, Peek instantly!" keeps only T and P
  capitalised, deliberately.
- **Donate (author's own account, mirrors mac): BIDV — 2600786466 —
  TRAN MANH TUAN**, full official VietQR card behind a "Show QR
  Code" button in About > Support, standard EN+VI template ending
  "!", `AppInfo.DonateAccountBlock` is the single source.
- **License AGPL-3.0, same as mac** (fork of MoePeek), attribution
  to cosZone/MoePeek in README. Windows edition rewritten from
  scratch in C# — mirrors design/behaviour, copies no Swift code.

## Documentation

- **Doc roles, no dumping grounds (Manh, 2026-12-12):**
  `DECISIONS.md` (this file) records locked decisions and reasons,
  separate from `ARCHITECTURE.md`, which describes the system as it
  currently stands. `TROUBLESHOOTING.md` holds hard-bug lessons
  only. `CHANGELOG.md` records only what changed, 1–2 lines per
  entry. `TASK_QUEUE.md` holds only open work, items waiting on
  Manh, and deferred work — closed items are removed, not archived
  there. Raw test feedback and crash logs are not recorded in docs.
  One `DECISIONS.md` for all three repos; no parallel ADR files
  while the project is small (SeeLess keeps `docs/ADR/` only as a
  pointer/reference for larger-project practice).

## Auto-switch voice — sequence-scored (2026-12-12)

Settled after company logs #402/#405: auto-switch scores every
candidate language for every word (script, diacritics, dictionary,
character patterns, capitalization) and picks the best whole-sequence
path (Viterbi) with a switch cost; core languages (source, target,
system, English, paragraph-dominant) are preferred over extra
installed-voice languages. No minimum segment length: a strong lone
technical word switches, a weak shared word inherits its neighbours.
Candidate set is hybrid: formula set plus every installed-voice
language; Listening languages only restricts or disables. This
replaced per-word guessing, which missed lone English words and
misread short shared words. Design home: Mac repo
`docs/FEATURES/TTS_WORD_SYNC_HIGHLIGHT.md`, experimental-direction
section; Windows proved it first, Mac ports after. Merged to main in
PR #12 (merge `4b1e95a`), pin icon vector excluded and kept on
`feature/onpage-highlight` for further testing. Known follow-up:
highlight timer scales linearly with speech rate, so at 2.5x it runs
ahead of the voice and waits at segment ends; make it sublinear.

## Links

- [Troubleshooting](TROUBLESHOOTING.md)
- [Architecture](ARCHITECTURE.md)
- [AI context](AI_CONTEXT.md)
- [Working rules](AGENTS.md)
- [Structure map](STRUCTURE_MAP.md)
- [Panel UX (locked)](UI/UX_DESIGN/FLOAT_POPUP_PANEL_UX.md)
