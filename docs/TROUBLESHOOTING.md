# Troubleshooting — TransPeek Windows

Lessons from hard bugs only, so the next AI does not repeat the same
investigation. This is not a bug log: a routine bug fixed in one try
gets a commit message and one `CHANGELOG.md` line, nothing here.
Raw test feedback and crash logs are never recorded in docs.

Add an entry only when a bug resisted 2–3 fix attempts, or the root
cause was non-obvious platform behaviour. Keep each entry short:
symptom, root cause, fix, evidence. Newest first.

## Entry format

```
## YYYY-MM-DD — Short symptom title

- **Symptom:** what was observed.
- **Root cause:** what actually caused it, with evidence.
- **Fix:** what resolved it (commit / PR if known).
- **Ruled out:** hypotheses already disproven, so they are not retried.
```

## 2026-12-11 — `gh api --jq` has no `--arg`; cleanup step silently never ran

- **Symptom:** 25 old `-branch` pre-releases piled up although the
  cleanup step was green on every run.
- **Root cause:** `gh api ... --jq` takes only a jq expression, no
  `--arg` flag; the command errored immediately and
  `continue-on-error: true` hid it, so the step showed green while
  deleting nothing.
- **Fix:** pipe to real jq: `gh api ... | jq --arg branch "..." '...'`.
- **Ruled out:** trusting a green cleanup/delete step — verify by
  the real remaining list, not by the step colour.

## 2026-12-02 — Confetti shapes do not render (ShapeVisual)

- **Symptom:** confetti burst crashed / drew nothing when the play
  triangle was a FontIcon glyph added and removed at runtime, and
  shape-based particles did not show.
- **Root cause:** adding/removing XAML children at runtime in the
  overlay host is crash-prone, and ShapeVisual shapes did not
  render in this host while plain rectangles did — proven by a
  diagnostic build drawing the known-good path and the suspect path
  side by side in one run.
- **Fix:** rebuild confetti natively with per-frame
  ExpressionAnimation motion and rectangle/ribbon elements, one
  burst owning the host, detach guarded; drop the glyph triangle.
- **Ruled out:** guessing from one path alone — when the trigger is
  proven and only the render is suspect, ship the side-by-side
  diagnostic build first.

## 2026-11-23 — Speaker/copy covered at panel bottom (frame formula)

- **Symptom:** speaker/copy at the bottom of the output card covered
  by ~8–14px, worst at minimum panel height with short text; long
  text looked fine. Resisted fixes #149–#164 (raising the card
  minimum repeatedly, 150→218, six rounds).
- **Root cause:** a units mismatch — minimum height was computed in
  client (visible) space but applied as outer window size, so the
  visible area was always one frame-height (16px) short and the
  card was squeezed below its 218 minimum. Long text hid it because
  the shortfall was absorbed by scrolling. Evidence: diagnostic log
  outer 420×554, client 404×538, frame 16×16.
- **Fix:** measure the frame live and add it to the minimum-height
  formula (outer = client need + frame, `FrameHeightDips` into
  `ComputeMinPanelHeight`); keep the native frame. Verified on
  hardware: outer 420×570, client 404×554, card exactly 218.
- **Ruled out:** stripping the window frame (frame only fell
  16→14px, speaker still covered, corners/shadow lost); raising
  card minimum 218→232 (only moved the shortfall); guessing numbers
  without a real-number log.

## 2026-11-21 — Local main missing PR files after browser merge

- **Symptom:** local main was missing exactly the 4 files of PR #3.
- **Root cause:** the PR merged via browser, bypassing snapshot
  push, so the local tree never received them.
- **Fix:** before working on main, compare the local file tree
  against main via API; restore missing/stale files from a pinned
  raw commit and hash-check files before editing.

## 2026-11-21 — Voice table hides itself; Space triggers focused button

- **Symptom:** voice table hid while choosing a voice and showing it
  shoved the bottom-bar layout; Space sometimes triggered a focused
  link/button instead of play/pause.
- **Root cause:** ComboBox dropdown is a Popup, so entering it fires
  `PointerExited` on the table; the table also sat in an
  Auto-height row, growing it ~250px. Key handler returned unhandled
  for focused Buttons, so Space fell through to button activation.
- **Fix:** track dropdown open/closed, start the 300ms hide only
  after close + pointer leave; move the table into a true overlay
  on the root grid. Handle reading keys in `PreviewKeyDown`
  (tunnelling) on all hosts.

## 2026-11-21 — Global Space tracker toggles reading while typing

- **Symptom:** wheel zoomed instead of scrolling in Full but worked
  in Lite; global Space polling toggled reading while typing spaces
  in other apps.
- **Root cause:** in Full the Basic view sat inside the Style 1
  wheel-zoom grid (Lite had it as a sibling); observing Space
  system-wide cannot distinguish "reading" from typing.
- **Fix:** early-return in the zoom handler for Style 2; abandon
  global key observation entirely — reading keys are focus-only.
- **Ruled out:** keeping the tracker but ignoring other apps —
  fragile and against platform convention.

## 2026-11-20 — Label edits in XAML do not appear (resw override)

- **Symptom:** label edits in XAML did not appear at runtime.
- **Root cause:** `.resw` values override XAML at runtime.
- **Fix:** every label change edits both XAML and `.resw`, and
  removes stale keys.

## 2026-11-19 — WinUI API names must be verified on Microsoft Learn

- **Symptom:** repeated one-shot CI failures — `ComboBox.TextChanged`
  (CS1061), `Microsoft.UI.Color` (CS0234), `Window.IsLoaded`
  (CS0103), `DispatcherTimer` namespace (CS0246), resize cursor
  `SizeWe` then `SizeEastWest` (CI #82–#84).
- **Root cause:** names carried over from WPF/memory or third-party
  sites. WinUI `ComboBox` has only `TextSubmitted`, so it cannot
  live-filter; `Color` is `Windows.UI.Color`; `IsLoaded` is on
  `FrameworkElement`, not `Window`; `DispatcherTimer` is in
  `Microsoft.UI.Xaml`; the cursor member is `SizeWestEast` (West
  before East); WinUI has no WPF-style `IsDefault`.
- **Fix:** searchable lists use native `AutoSuggestBox` (read
  `sender.Text` in `TextChanged`; `QueryText` exists only on the
  query-submitted args). Verify every API/enum/property name in the
  Microsoft Learn reference before writing it. WMC9999 alongside a
  C# error is a consequence, not a separate error.
- **Ruled out:** memory and third-party roundups for API names —
  they were wrong twice in a row on the cursor name.

## 2026-11-19 — Alt+click always opens Read; title-bar wheel dead

- **Symptom:** Alt+click always opened Read when Click=Read although
  the preview icon changed correctly; wheel over the title row
  never switched tabs.
- **Root cause:** click handler used OR (`altHeld || clickReads`)
  while preview used XOR; the title row is the native caption/drag
  region, so the system swallows `WM_MOUSEWHEEL` before XAML.
- **Fix:** one shared XOR formula for preview and action; handle
  `WM_MOUSEWHEEL` in the window subclass, hit-test the TitleBar
  rect, share the throttle.
- **Ruled out:** missing XAML handler on the title row — it existed
  but never fired.

## 2026-11-19 — No hand cursor property on WinUI buttons

- **Symptom:** no public way to set a hand cursor on WinUI buttons.
- **Root cause:** `UIElement.ProtectedCursor` is `protected` and can
  only be set inside a subclass, after the visual tree loads.
- **Fix:** small `HandCursorButton`/`HandCursorHyperlinkButton`
  subclasses setting the cursor on load; do not look for a XAML
  `Cursor` property.

## 2026-11-15 — DPI 150%: `MoveAndResize` takes physical pixels

- **Symptom:** at 150% scale the panel bottom and toast were cut
  off; 100% was fine. The float icon also clipped at scaled
  displays for the same reason.
- **Root cause:** `AppWindow.MoveAndResize` takes **physical**
  pixels but panel/toast/icon passed logical DIPs, making windows
  1.5× too small. 150% is Microsoft's recommended default for 14"
  1080p laptops, not an edge case.
- **Fix:** multiply every logical size/offset by
  `WindowHelpers.DpiScale` (`GetDpiForWindow`/96) first. No-op at
  100%, so it cannot break the working case. Mac is unaffected
  (AppKit is points throughout).

## 2026-11-15 — Float icon grey square when DWM blur fails

- **Symptom:** grey square around the white float-icon circle on a
  Lenovo T460S.
- **Root cause:** DWM blur-behind fails there (Transparency effects
  off / old Intel HD 520 driver), so the transparent window corners
  showed.
- **Fix:** cut the window into a circle with
  `SetWindowRgn`/`CreateEllipticRgn` (physical pixels, reapplied on
  every show; OS owns the region on success). No
  `AdvancedEffectsEnabled` check, no "turn on Transparency" prompt
  (Manh).

## 2026-11-15 — Setting Text Size resizes only one tab

- **Symptom:** Setting Text Size resized only the General tab; other
  tabs never changed, even after deferring the visual-tree walk
  with a dispatcher enqueue.
- **Root cause:** `ContentFrame.Navigated` fires before the new page
  is in the visual tree, and one enqueue can still run before the
  page's tree exists, so the walk found nothing.
- **Fix:** walk a page only once it is `Loaded`, via a one-time
  `Loaded` handler reading the live setting; set `FontSize` on both
  `NavView` and `ContentFrame` for inheritance.
- **Ruled out:** missing hooks or pages lacking sized controls;
  dispatcher-enqueue deferral as sufficient.

## 2026-11-15 — Esc dead on OCR capture screen

- **Symptom:** Esc did nothing on the capture screen while
  right-click exited.
- **Root cause:** a tool window may never get keyboard focus, so
  `KeyDown` is dead; pointer input needs no focus.
- **Fix:** shared low-level `WH_KEYBOARD_LL` hook
  (`EscapeKeyMonitor`), installed only while capture is open;
  `KeyDown` stays as backup. No `KeyboardAccelerator` — it drew
  the "Esc" key-tip pill.

## 2026-11-15 — Blank General tab: `ValueChanged` during `InitializeComponent`

- **Symptom:** General tab completely blank from the build that
  added the font slider; removing the resize handle did not fix it.
- **Root cause:** setting `Minimum=12` coerces `Value` 0→12 during
  `InitializeComponent`, firing `ValueChanged` before the
  value-label control exists; the `NullReferenceException` escaped
  the constructor and navigation failed. Without a null-check, the
  same firing overwrites the saved size with 12 on every page
  construction.
- **Fix:** a `ValueChanged`/`SelectionChanged` handler must never
  touch a named control later in the XAML — guard with a `_loading`
  flag initialised `true`; `OnNavigatedTo` sets value and label
  directly.
- **Ruled out:** the resize handle — a red herring.

## 2026-11-15 — Float icon missed selections behind Settings window

- **Symptom:** trigger icon often missed selections on first launch
  until Settings was closed/minimized.
- **Root cause:** the own-window rect guard cannot tell "behind"
  from "on top", and Settings opens as a large centred normal
  window, so selections in other apps inside that rect were
  swallowed.
- **Fix:** Settings is excluded from the guard; only
  topmost/fullscreen windows suppress the icon.
- **Ruled out:** a selection-recognition failure — it was the guard.

## 2026-11-15 — Release race deletes the newer pre-release

- **Symptom:** run #129 succeeded but no v0.1.3.129 pre-release
  existed; only the #128 release remained with its tag pointing at
  the #129 commit.
- **Root cause:** #129 was pushed while #128 was still running; the
  two runs' create/delete-older-pre-releases steps raced and the
  newer release was deleted.
- **Fix:** do not push a new build commit while the previous run is
  still in progress.
- **Ruled out:** a failed build — the run was green.

## 2026-11-14 — WinUI 3 has no transparent window background

- **Symptom:** float icon rendered as a white square with drop
  shadow despite "Transparent" background and tool-window styles.
- **Root cause:** "Transparent" XAML renders opaque (white in Light
  mode); shadow comes from frame bits left by
  `SetBorderAndTitleBar` plus the opaque background.
- **Fix:** `Interop/TransparentWindow.cs` recipe, all parts
  required: presenter first; WS_EX_TOOLWINDOW|WS_EX_NOACTIVATE;
  strip caption/border/dialog-frame/thick-frame bits;
  DWM corner preference DONOTROUND, border colour NONE;
  `DwmEnableBlurBehindWindow(true, null)`; transparent composition
  brush backdrop; native surface cleared to black via
  WM_ERASEBKGND subclass; brush and delegate rooted per-HWND.
  Colour via `Color.FromArgb(0,0,0,0)` with
  `using Color = Windows.UI.Color;`.
- **Ruled out:** `SWP_FRAMECHANGED` shadow fix — wrong, disproven.

## 2026-11-14 — Floating "Esc" pill is a WinUI key tip

- **Symptom:** floating white "Esc" pill above the panel and in the
  capture screen on mouse-move; no "Esc" element anywhere in code.
- **Root cause:** WinUI auto-generated key tip for a
  `KeyboardAccelerator { Key = Escape }` on the root element —
  framework renders a floating `PopupHost` window on hover. Found
  via the tray window-list diagnostic while the panel was pinned.
- **Fix:** remove the accelerator from both windows; it was only a
  backup needing a focused element, so nothing is lost. Esc closes
  via KeyDown + low-level hook.
- **Ruled out:** app-drawn pill, another app's overlay, old build
  still running.

## 2026-11-14 — Tray menu items do nothing (H.NotifyIcon Commands)

- **Symptom:** tray right-click menu opened but no item did
  anything; no Click was ever logged.
- **Root cause:** H.NotifyIcon's default ContextMenuMode builds a
  Win32 PopupMenu and calls items' **Commands** — Click handlers
  are never invoked.
- **Fix:** each MenuFlyoutItem carries a RelayCommand, deferred to
  the next dispatcher tick so showing a window is not swallowed
  while the flyout dismisses.
- **Ruled out:** Opening handler, dispatcher deferral alone, ghost
  icon of a crashed build. Panel drag likewise: `WM_NCLBUTTONDOWN`
  never engages the move loop for this no-activate window and
  manual `AppWindow.Move` is jerky — native caption region is the
  fix.

## 2026-11-14 — FailFast: callback on garbage-collected delegate

- **Symptom:** app "exits suddenly" switching OCR provider — in fact
  on any first Settings save after launch.
- **Root cause:** .NET FailFast, "callback made on a garbage
  collected delegate". The message-only window class registers once
  per process with the first service's WndProc pointer and is never
  unregistered; every Settings save recreates the service, the old
  one is collected, and Windows then calls the stale pointer.
- **Fix:** WndProc is **static**, forwarding via a static
  `ConcurrentDictionary<IntPtr, GlobalHotkeyService>` registered
  after CreateWindowEx and removed after DestroyWindow.
- **Ruled out:** OCR switching itself; provider exceptions (caught).
  Escape/click-outside monitors don't have this bug — `Stop()`
  unhooks before the instance can be dropped.

## 2026-11-14 — Enter inserts newline instead of re-translating

- **Symptom:** Enter in the panel input only inserted a newline.
- **Root cause:** with `AcceptsReturn=True`, TextBox swallows Enter
  in its own OnKeyDown before the app handler runs.
- **Fix:** `AcceptsReturn=False`; Shift+Enter manually inserts "\n"
  at the caret, plain Enter re-translates.

## 2026-11-12 — Panel activation swallows clicks; dictionary bar handlers dead

- **Symptom:** Settings gear dead in 3 of 4 panel paths; dictionary
  bar scroll/drag handlers never fired; gear showed Settings but
  did not hide the panel.
- **Root cause:** root `PointerPressed` activation ran between
  mouse-down and mouse-up, swallowing the Button's Click; later the
  release-activation ran after gear Click and re-showed the panel.
  Button marks press handled and ScrollViewer marks wheel handled,
  so plain `+=` on the parent never sees those events.
- **Fix:** activate on `PointerReleased` via
  `AddHandler(..., handledEventsToo: true)`, skipping activation
  when the panel is no longer visible. Same `handledEventsToo`
  pattern for dictionary-bar wheel/press/move, with no pointer
  capture (capture would steal release and break clicks); suppress
  link-open via a drag-moved check inside Button Click.

## 2026-11-12 — OCR capture photographs its own overlay (grey board)

- **Symptom:** OCR capture was a flat grey board; user picked
  regions blind. Panel also stuck visible with gear+Esc dead, and
  Esc dead in no-activate paths.
- **Root cause:** RegionSelectWindow renders opaque (semi-transparent
  dim just tints it grey) and `Finish()` completed the selection
  task before `Close()`, so capture photographed the overlay
  itself (diagnostic mean/stddev proved a flat overlay, not a
  broken capture pipeline). Panel stuck: a `_visible` guard made
  every later hide early-return. Esc dead: accelerator/KeyDown need
  focus the no-activate panel never gets.
- **Fix:** screenshot-background capture (see `DECISIONS.md`);
  always hide with no early return via `AppWindow.Hide()`;
  `EscapeKeyMonitor` low-level hook observes Esc regardless of
  focus and never swallows it. Drag handle needs
  `Background="Transparent"` — a StackPanel without background is
  hit-testable only on its text glyphs.

## 2026-11-12 — Tray/panel interaction traps

- **Symptom:** Quit left old builds running; tray menu actions
  swallowed; a stale hide killed a just-reopened panel; Ctrl+V dead
  in the panel while mouse paste worked.
- **Root cause:** `Application.Exit()` does not terminate this
  process; showing a window synchronously from `MenuFlyoutItem.Click`
  is swallowed while the flyout dismisses; a hide enqueued by the
  opening click ran after re-show; `WS_EX_NOACTIVATE` set permanently
  blocks keyboard shortcuts from the source box.
- **Fix:** dispose tray icon + `Environment.Exit(0)`; defer menu
  actions to the next dispatcher tick; capture a show-epoch at click
  time and hide only if unchanged; click into the panel clears
  NOACTIVATE and activates, while first appearance still does not
  steal focus.

## 2026-11-12 — Stowed-exception crash leaves no managed stack

- **Symptom:** build showed Settings then exited with no error;
  Event Viewer showed `Microsoft.UI.Xaml.dll`, exception
  `0xc000027b` (STATUS_STOWED_EXCEPTION), no .NET Runtime event, no
  stack trace.
- **Root cause:** a WinRT exception crossing the ABI boundary —
  the faulting module is WinUI itself, so the log alone does not
  name the throwing app call. The crash trap cannot catch
  fully-native failures; check whether `crash.log` exists at all.
- **Fix:** crash trap + crash log (see `DECISIONS.md`) so managed
  failures are recorded; treat a missing crash.log as evidence the
  failure was native.
- **Ruled out:** a managed exception with a message.

## 2026-11-11 — OCR overlay trap; Settings window destroyed on close

- **Symptom:** OCR overlay trapped the user fullscreen — Esc,
  right-click and Alt+F4 did not exit and the OCR flow hung.
  Settings would not reopen after closing.
- **Root cause:** Esc was only a `KeyboardAccelerator` on a root
  Grid that never takes focus; `Finish()` hid the window without
  completing the selection task. WinUI destroys the single
  SettingsWindow instance on close, so `Activate()` on the dead
  window silently does nothing.
- **Fix:** focusable grid focused on show, `KeyDown` handles Esc,
  `RightTapped` for right-click, `Closed` completes the task,
  `Finish()` closes exactly once. Drop the Settings reference on
  `Closed` and rebuild next time; restore if minimized and
  `SetForegroundWindow` before `Activate()`.

## 2026-11-11 — `ConfigureAwait(false)` moves UI work to thread pool

- **Symptom:** OCR flow would throw touching panel/toast/clipboard
  (found by audit before live test).
- **Root cause:** `ConfigureAwait(false)` on every await in
  `RunOcrAsync` moved continuations to thread-pool threads, but the
  flow touches UI/clipboard.
- **Fix:** no `ConfigureAwait(false)` anywhere in `RunOcrAsync`;
  heavy work already runs off-thread inside providers.

## Links

- [Decisions](DECISIONS.md)
- [Architecture](ARCHITECTURE.md)
- [Working rules](AGENTS.md)
- [Structure map](STRUCTURE_MAP.md)
