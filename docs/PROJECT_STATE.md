# Project State — TransPeek-Windows

> Snapshot of where the project is right now — read this file and you know.
> Daily change log: `CHANGELOG.md`. Work in progress / waiting: `TASK_QUEUE.md`.
> Roadmap: `MASTER_PLAN.md`. Update on every big change.
> Last updated: **2026-12-11** (PR #11 merged; main synced into `feature/celebration-confetti`).

## 1. Overview (2026-12-11)

- **Version:** 0.1.4 (pre-release automatically on every code push — the `[build-app]` gate
  was removed 18/11). Stable 0.1.4 is created manually later.
- **Head on GitHub (main):** `61b292d3` (PR #11 merge — on-page highlight, 11/12).
- **Latest main build:** **#377 green** (merge `61b292d3`, PR #11 — on-page highlight),
  pre-release `v0.1.4.377`.
- **Branches (both kept, not deleted):**
  - `feature/celebration-confetti` — synced to main 11/12 (commit `7b65d2ca`), Build
    **#378 green**, pre-release `v0.1.4.378-branch` (now contains on-page highlight +
    speed work + workflow piped-jq fix).
  - `feature/onpage-highlight` — merged to main via PR #11 (merge `61b292d3`); branch kept
    for the Paragraph layer fix (deferred, see TASK_QUEUE).
- **What's New text for pre-release `v0.1.4.377` is still owed** (add by hand in the browser).

## 2. Open

- **Highlight on page (overlay): MERGED to main (PR #11, merge `61b292d3`, Build #377 green).**
  Steps 0–5 done: click-through overlay (`WS_EX_TRANSPARENT`), block wash + vertical line,
  LanguageSegmenter + WPM-timer sentence highlight (re-sync at `SpeechEnded`), word layer +
  underline + cluster fill, hide while scrolling, Settings "Highlight colors". Log #374
  (company): 30 highlight sessions, no merge blocker. Still owed: Paragraph layer fix
  (deferred — Paragraph is cluster fill, shows nothing for single-cluster paragraphs;
  Manh decides later, discuss on the branch) + `SpeakAsync` exception logging (bare catch
  swallows synthesis errors silently). See `docs/FEATURES/TTS_WORD_SYNC_HIGHLIGHT.md` §7.
- **Auto-switch Layer 2:** queued after on-page highlight, branch `feature/auto-switch`.
  Windows detection mechanism still unverified — spike first.
- **Panel focus — click 1 does not activate, click 2 does; accent border/shadow lost when
  the mouse leaves:** still unexplained, investigate later (test old build `v0.1.4.211`
  without auto-detect). Details: panel doc §11.7.
- **Pin still blurry** — the "removing the frame blurs the pin" theory was disproven
  (frame restored, pin still blurry); separate investigation, does not block merges.

## 3. Waiting on Manh

- Test main `v0.1.4.377` (on-page highlight + celebration, PR #11).
- Paragraph layer fix: Manh decides later (whole-paragraph wash vs keep cluster-only),
  discuss to continue on the branch after main + celebration branch.
- Dictionary links — Manh is collecting them, will send in one batch; only fix when Manh
  says "start fixing".
- Start order for 0.1.4: Velopack → Privacy Policy → SignPath → Store.
- Saved pre-release: `v0.1.4.354-saved` (celebration checkpoint) exists; a new `-saved` of
  main (with on-page + celebration) is created by renaming the main pre-release in the
  browser — parent's step, not this round.

## 4. Baseline

- **Panel:** #153 is the reference (see panel doc §1); speaker-cover bug fixed and verified
  (Manh test #250 OK 24/11 — frame 16x16, card visible exactly 218; fix on main:
  `FrameHeightDips` added to `ComputeMinPanelHeight`, `StripWindowFrame` removed).
- **Highlight word (reader):** merged PR #9, main #304.
- **Highlight on page (overlay):** merged PR #11, main #377.
- **Saved pre-releases:** `0.1.4.199-saved`, `0.1.4.200-saved`, `0.1.4.201-saved`
  (all with zip); `0.1.3.185-saved` empty, waiting for Manh to upload the zip;
  `v0.1.4.354-saved` (celebration checkpoint, with zip).

## Links

- [Change log](CHANGELOG.md)
- [Work in progress / waiting](TASK_QUEUE.md)
- [Roadmap](MASTER_PLAN.md)
- [Panel UX (LOCKED)](UI/UX_DESIGN/FLOAT_POPUP_PANEL_UX.md)
- [Working rules](AGENTS.md)
