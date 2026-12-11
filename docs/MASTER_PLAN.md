# Master Plan — TransPeek-Windows

> Status: **maintained** — the overall roadmap, updated as Manh decides each step.
> Last updated: **2026-12-09** (was a stale Vietnamese draft — see §5).

## 1. Version

- Current: **0.1.4** (single source of truth: `<Version>` in `src/TransPeek/TransPeek.csproj`).
  Pre-release automatically on every code push (the `[build-app]` gate was removed 18/11;
  every code push builds the app + publishes a pre-release). Branch builds publish their
  own pre-release (`v0.1.4.<run>-branch`; the branch-preview toggle is ON on Windows).
- Latest main: **Build #304 green** (merge `343dbc33`, PR #9 — highlight word), pre-release
  `v0.1.4.304`.
- **Stable 0.1.4: not yet created** (manual, when the baseline is reached — TTS is done).
- Velopack requires SemVer 2 (`0.1.4`).

## 2. Roadmap 0.1.4 (order already decided)

1. **Velopack + SemVer tag `0.1.4` + CI**, keep ZIP portable — NOT STARTED.
2. **System-voice speaker button** — DONE (TTS Speech tab, #135–#140).
3. **Privacy Policy** — NOT STARTED (draft → Manh approves → host → Expander in About
   → URL into Partner Center). Required because the app sends text to Google Translate.
4. **Apply to SignPath Foundation** in parallel ($0, Sectigo OV cert) — NOT STARTED.
5. **Register free Store account + first manual submission + wire MSIX job** — NOT STARTED
   (Store live from 0.1.5, or 0.1.4 if in time; upgrade SDK 1.8 → 2.x first).

## 3. Release: 2 directions, one git flow

- **1 codebase, 1 bump, 1 tag → CI produces Velopack Setup.exe (GitHub Release) +
  `.msixupload` in the same release.** The binary adapts at runtime (packaged → the Store
  owns updates; unpackaged → Velopack). Store submission: first time BY HAND on Partner
  Center; afterwards automatic via the Store Submission API.
- SignPath signing applies only to the GitHub build.

## 4. Status by feature — what is done (updated 2026-12-09)

| Feature | Status | Evidence |
|---|---|---|
| Highlight | **Shipped on reader** (main #304); on-page in progress | Reader word layer via native `TextHighlighter` (PR #9, merge `343dbc33`, 07/12). 6-layer spec in `docs/UI/UX_DESIGN/HIGHLIGHT_COLORS_UX_SPEC.md` (Word done; Sentence/Paragraph/Block/Underline/Vertical line + Settings "Highlight colors" still to do). On-page overlay: spike step 0 done on branch `feature/onpage-highlight` (Build #310 green, pre-release `v0.1.4.310-branch`), awaiting Manh's live test on Chrome/Word. |
| Word-sync | **Shipped** (main) | `WordPlayer` + `TokenIndexMap` (PR #8, merge `36107795`, 29/11); timer driver + speaker driver, resume from the exact stopped word. On-page uses the two-layer design (speak by language segment, highlight by WPM timer, forward-only re-sync). |
| OCR | **Shipped** (main) | Tesseract (vie + eng bundled, ~150 MB; 123 more languages downloadable in-app) + Windows OCR (not bundled, user installs via Settings). |
| TTS | **Shipped** (main) | System voices only (`Windows.Media.SpeechSynthesis`); no SAPI, no Edge, no Azure for 0.1.4. Speaker law (one voice at a time, both directions) + separate speaker indicator + Read speaker (PR #4, #8). |
| Auto-switch voice | **Layer 1 done; Layer 2 not started** | Layer 1 (source voice for source text, target voice for translation) is in the panel. Layer 2 (per-segment detection) is queued after on-page highlight, on branch `feature/auto-switch`. Windows detection mechanism still unverified — spike first (Microsoft Learn, do not guess API names). |
| RSVP / Fast Read | **Shipped** (main) | Style 1 (RSVP Focus 1), Style 2 (Basic Reading), Focus 2 (PR #4, #7, #8); Full window + Lite panel + rest window; scrub, tap-to-select, drag-to-resize font. Celebration confetti (read-complete screen) is code-done on branch `feature/celebration-confetti` (Build #308 green), awaiting Manh's live test — not merged. |

Mac status for the same features lives in the TransPeek repo, `docs/MASTER_PLAN.md` (§3 "Status by feature"). Windows follows mac on idea/design/logic, implemented in native Windows tech.

## 5. Open items (details in `TASK_QUEUE.md`)

- Highlight on page (overlay): spike step 0 done (#310), steps 1–5 after Manh's test.
- Celebration confetti branch (#308): awaiting Manh's test, then PR/merge.
- Auto-switch Layer 2 (after on-page highlight).
- Dictionary in-panel (planned UX spec, mac repo `docs/RESEARCH/dictionary-in-panel/report.md`): build only when Manh says so, mac first.
- Fullscreen Translator + Circle to Search (planned, spec only, mac repo `docs/RESEARCH/screenshot-capture/report.md` §7): frozen one-shot is free; live scroll & re-translate is Pro (flag-gated, one-time purchase). Build only when Manh says so.
- Grammar checker (researched): Harper engine, English only; Manh has not decided.
- QR/barcode scan (researched): Manh has not decided.
- 0.1.4 release chain: Velopack → Privacy Policy → SignPath → Store.
- What's New text for pre-release `v0.1.4.304` is still owed (add by hand in the browser).

Note: this file was rewritten from a stale Vietnamese draft (09/12/2026) that still said
the speaker bug was open (#149→#159, fixed and verified 24/11) and listed the 0.1.4
roadmap with no shipped status. The per-item truth lives in `TASK_QUEUE.md`.

## Links

- [Work in progress / waiting](TASK_QUEUE.md)
- [Project state](PROJECT_STATE.md)
- [Architecture](ARCHITECTURE.md)
- [UX index](UI_DESIGN.md)
