# AI Context — TransPeek-Windows

> Context for an AI working in this repo. Working rules: `AGENTS.md`.
> Current state: `PROJECT_STATE.md`. Docs map: `STRUCTURE_MAP.md`.
> Last updated: **2026-12-12** (doc roles: DECISIONS decisions only, TROUBLESHOOTING hard-bug lessons).

## 1. What the app is

- **TransPeek-Windows**: translator / word lookup / listening (TTS) / OCR app for Windows 11,
  the native Windows build of TransPeek (forked from MoePeek, macOS).
- **Direction (Manh decided):** (1) translation/lookup first, OCR supports it; (2) TTS is
  a main feature for LISTENING to text instead of reading it. Both share one float icon:
  **HOVER → translate; CLICK → listen**.
- Repo: `TranManhTuanLabs/TransPeek-Windows`, branch `main`, public.
- Current version: **0.1.4** (pre-release automatically on every code push). Stable 0.1.4
  is created manually later. Latest main: Build **#377 green**, pre-release `v0.1.4.377`
  (PR #11 — on-page highlight merged, merge `61b292d3`; main synced to
  `feature/celebration-confetti`, commit `7b65d2ca`).

## 2. Stack

- **WinUI 3 + C#, Windows App SDK 1.8.12 (.NET 8)**, target
  `net8.0-windows10.0.22000.0`, unpackaged, self-contained, publish `win-x64`.
- `src/TransPeek/` (app), `src/TransPeek.Core/` (pure logic),
  `tests/TransPeek.Tests/` (Core logic tests only).
- UI language is English first; Vietnamese comes later, when the app is finished.

## 3. Big decisions already made (details: `DECISIONS.md`)

- **Translate:** Google Translate; retry 429 up to 3 times (backoff 1s/2s/4s),
  NO fallback provider.
- **TTS:** system voices only for 0.1.4 (`Windows.Media.SpeechSynthesis`).
  NO SAPI, NO Edge, NO Azure at this stage. Speaker law (one voice at a time, both
  directions) + separate speaker indicator + Read speaker — shipped.
- **OCR:** Tesseract (vie + eng bundled, zip ~150 MB; 123 more languages downloadable
  in-app) + Windows OCR (not bundled/downloadable in-app, only opens Settings for the
  user to install).
- **Panel:** see the locked spec `UI/UX_DESIGN/FLOAT_POPUP_PANEL_UX.md` — default open
  420×450, min 400×450, max width 600 / height 800, output cap 260, min card 218,
  auto-fit + snap-back, back to default on every open. Speaker-cover bug: fixed and
  verified (Manh test #250 OK 24/11).
- **Release:** 1 git flow, 1 version → Velopack (GitHub) + MSIX (Store); Privacy Policy
  required; SignPath Foundation ($0) to sign the GitHub build.
- **CI:** every code push builds the app (the `[build-app]` gate was removed 18/11);
  docs-only changes do not trigger CI; pre-release automatically, only the newest kept;
  branch builds publish their own pre-release (`v0.1.4.<run>-branch`, toggle ON);
  stable 0.1.4 is created manually.

## 4. Key files

- Panel: `src/TransPeek/Views/TranslatePanelWindow.xaml(.cs)` (size constants ~lines 50–121).
- Settings: `src/TransPeek.Core/Settings/AppSettings.cs` (`PanelWidth=420`,
  `PanelHeight=450`, migration `SettingsVersion`).
- TTS: `src/TransPeek/Services/SystemSpeechService.cs`.
- OCR: `src/TransPeek.Core/Ocr/TesseractLanguageCatalog.cs`.
- CI: `.github/workflows/build.yml`.

## 5. Paths on Manh's machine

- Crash log `%LOCALAPPDATA%\TransPeek\crash.log`, windows log
  `%LOCALAPPDATA%\TransPeek\windows.log`, settings
  `%LOCALAPPDATA%\TransPeek\settings.json`, tessdata
  `%LOCALAPPDATA%\TransPeek\tessdata`, OCR image
  `%LOCALAPPDATA%\TransPeek\ocr-capture.png`.
- Kill the app: `taskkill /F /IM TransPeek.exe`. Remind Manh to fully quit the old build
  before opening a new one (avoid testing the old build still running in the tray).

## 6. The user

- **Manh**: speaks Vietnamese; not from an IT background, learning, vibecoding with AI.
  Wants the AI to teach gradually while working, and to correct a wrong technical term
  the moment he says it. Decides fast, wants end-to-end work, batches 2–3 fixes into
  1 commit + 1 test round.

## 7. Why this file was rewritten (2026-12-09)

- It went stale at v0.1.3 and still said "build only with `[build-app]`" — wrong since
  18/11 (the gate was removed; every code push builds). A stale context file makes every
  new AI session start from wrong facts. Rule added in `AGENTS.md` §10 (09/12/2026):
  status docs (`AI_CONTEXT.md` included) are updated in the same round as the work
  they describe.

## Links

- [Working rules](AGENTS.md)
- [Project state](PROJECT_STATE.md)
- [Docs map](STRUCTURE_MAP.md)
- [Architecture](ARCHITECTURE.md)
- [Decisions made](DECISIONS.md)
- [Troubleshooting](TROUBLESHOOTING.md)
