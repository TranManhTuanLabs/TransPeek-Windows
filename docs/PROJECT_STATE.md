# Project State — TransPeek-Windows

> Snapshot of where the project is right now — read this file and you know.
> Daily change log: `CHANGELOG.md`. Work in progress / waiting: `TASK_QUEUE.md`.
> Roadmap: `MASTER_PLAN.md`. Update on every big change.
> Last updated: **2026-12-09** (was stale at 22/11, Build #238).

## 1. Overview (2026-12-09)

- **Version:** 0.1.4 (pre-release automatically on every code push — the `[build-app]` gate
  was removed 18/11). Stable 0.1.4 is created manually later.
- **Head on GitHub (main):** `ee2e3806` (docs: TASK_QUEUE plan — highlight merged, celebration
  #308 awaiting test, on-page spike started).
- **Latest main build:** **#304 green** (merge `343dbc33`, PR #9 — highlight word on reading
  surfaces), pre-release `v0.1.4.304`.
- **Branches awaiting Manh's live test (not merged):**
  - `feature/celebration-confetti` — Build **#308 green**, pre-release `v0.1.4.308-branch`
    (confetti + 6s auto-exit + rest reminder fireworks; code done 08/12 00:02).
  - `feature/onpage-highlight` — spike step 0 done, Build **#310 green** (run 47892912891,
    head `c7a44a1f`), pre-release `v0.1.4.310-branch`. Test on real Chrome first, then Word.
- **What's New text for pre-release `v0.1.4.304` is still owed** (add by hand in the browser).

## 2. Open

- **Highlight on page (overlay):** spike step 0 done (#310) — click-through overlay works
  (`WS_EX_TRANSPARENT`), word frames probed via UIA TextPattern, speak-gap logging added.
  Steps 1–5 after Manh tests the spike on Chrome/Word. See `docs/FEATURES/TTS_WORD_SYNC_HIGHLIGHT.md` §7.
- **Auto-switch Layer 2:** queued after on-page highlight, branch `feature/auto-switch`.
  Windows detection mechanism still unverified — spike first.
- **Panel focus — click 1 does not activate, click 2 does; accent border/shadow lost when
  the mouse leaves:** still unexplained, investigate later (test old build `v0.1.4.211`
  without auto-detect). Details: panel doc §11.7.
- **Pin still blurry** — the "removing the frame blurs the pin" theory was disproven
  (frame restored, pin still blurry); separate investigation, does not block merges.

## 3. Waiting on Manh

- Test main `v0.1.4.304` (highlight word on reader surfaces).
- Test branch #308 (confetti) first, then #310 (on-page spike, Chrome then Word) — then PR/merge.
- Dictionary links — Manh is collecting them, will send in one batch; only fix when Manh
  says "start fixing".
- Start order for 0.1.4: Velopack → Privacy Policy → SignPath → Store.
- Saved pre-release: wait until the panel is stable + Manh tests OK, then save that build
  as the baseline (tag `0.1.4.<run>-saved`).

## 4. Baseline

- **Panel:** #153 is the reference (see panel doc §1); speaker-cover bug fixed and verified
  (Manh test #250 OK 24/11 — frame 16x16, card visible exactly 218; fix on main:
  `FrameHeightDips` added to `ComputeMinPanelHeight`, `StripWindowFrame` removed).
- **Highlight word (reader):** merged PR #9, main #304.
- **Saved pre-releases:** `0.1.4.199-saved`, `0.1.4.200-saved`, `0.1.4.201-saved`
  (all with zip); `0.1.3.185-saved` empty, waiting for Manh to upload the zip.

## Links

- [Change log](CHANGELOG.md)
- [Work in progress / waiting](TASK_QUEUE.md)
- [Roadmap](MASTER_PLAN.md)
- [Panel UX (LOCKED)](UI/UX_DESIGN/FLOAT_POPUP_PANEL_UX.md)
- [Working rules](AGENTS.md)
