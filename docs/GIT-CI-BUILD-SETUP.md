# Git, CI Test & Build Workflow Setup (TransPeek-Windows)

The complete setup and configuration of git, the CI test workflow, and the
app build workflow for this repo — plus the history of what was changed and
why, so a future maintainer (or another AI entering this repo) can
investigate a red run, fix a failure, or change the setup without
rediscovering everything.

> **Note on the name (Manh, 2026-12-02):** `GIT-CI-BUILD-SETUP.md` is
> the optimal name — every word earns its place: **GIT** — git setup,
> branches, push; **CI** — workflows and runner; **BUILD** — build
> pipeline, artifact, pre-release; **SETUP** — setup + intervention
> log. The title already says "Git, CI Test & Build Workflow Setup":
> the test step lives inside the build workflow, so "BUILD" here means
> the whole build pipeline, not just compiling.

Related docs:

- `BUILD_FROM_ZERO.md` — build the app from a blank machine.
- `WINDOWS-v0.1-TESTING.md` — build + live-test checklist.
- `ARCHITECTURE.md` — architecture overview.

## Maintenance rule — update this doc on EVERY workflow change

**Whenever `.github/workflows/build.yml` (or any workflow/config) changes,
update this doc in the same round** — same commit if possible, never
deferred to a later batch (Manh, 2026-11-17). A workflow change with no
doc update leaves the next investigator reading stale setup. The same
rule applies to the mac repo (its `GIT-CI-BUILD-SETUP.md`) and SeekZip.
(This used to be two docs — this setup doc plus a separate CI-detail doc;
they were merged into this single doc on 2026-12-02, see §4.)

## 1. Git setup

### Repo

- GitHub: `TranManhTuanLabs/TransPeek-Windows` (public).
- Default branch: `main`. Bigger features (e.g. Fast Read) are built on
  `feature/<name>` branches (see §3, branch standard) and merged via PR;
  small fixes land on `main` in batches; `main` stays clean and green.
- Local copies:
  - Manh's Windows PC (primary, live testing).
  - This VM: `~/workspace/projects/transpeek-windows/` (snapshot, no
    `.git` — sync record:
    `~/workspace/projects/transpeek-windows.muse-github-snapshot-sync.json`).

### Authentication

- Manh's PC: SSH with an ed25519 key. Verify with
  `ssh -T git@github.com` — it must print `Hi TranManhTuanLabs`. SSH is
  preferred over HTTPS.
- The Muse GitHub App (connector) does NOT have Workflows permission: any
  call touching `.github/workflows/*` returns 403. Stop after the first
  403; do not retry the same call. Edit workflow files from Manh's PC,
  or through the GitHub web editor (browser session) when Manh has
  explicitly allowed it. (Manh granted a fresh 7-day exception on
  2026-11-17, until ~2026-11-24, for TransPeek-Windows and the mac repo:
  Muse may push, edit workflows via the browser, and read CI logs via
  the browser without asking each time. Ask Manh again after it expires;
  it does not cover other repos. The previous exception expired
  ~2026-11-15.)
- The connector snapshot push (`push-files` with a paths file) only
  handles UTF-8 text files (max 2,000 files / 16 MiB total), no binary,
  and CANNOT delete files. Deleting a file needs the GitHub web UI
  (browser session) or local git.

### How pushes are done (and the rules)

- **Push related files in ONE commit.** Prepare everything locally first
  (all files written, diff re-read, names/parameters checked consistent),
  then push the whole change as one commit. Never push related files
  one-by-one through the browser web editor — each web edit is 1 commit,
  so the repo passes through intermediate states where the code does not
  fit together and CI goes red mid-batch.
- Approval cards for connector pushes expire after 30 minutes. An
  expired/denied card only blocks that push — the code is not lost;
  re-push and a new card appears.
- **Gate (milestone flow):** work locally → push one batch → CI green →
  Manh tests live on his Windows PC → ok / reports bugs → fix → only then
  move to the next milestone.
- **Always build (Manh 2026-11-18):** every code push builds the app
  artifact (see §3) — no more `[build-app]` commit-message gate. The gate
  was removed because the repo is public (Actions minutes are free) and
  forgetting the tag used to cost a whole second CI run. The `[build-app]`
  marker is now meaningless; do not add it to commit messages.
- **Do NOT push a new commit while the previous run is
  still running.** Two runs racing each other make the Create/Delete
  pre-release steps delete the newer build (see §4, 2026-11-16).

## 2. CI test workflow (`build.yml`)

### At a glance

- File: `.github/workflows/build.yml`. Runner: `windows-latest`. One job
  (`build`), timeout 30 minutes.
- Triggers: push to `main` and `feature/**`, PRs to `main`,
  `workflow_dispatch`.
- `paths-ignore`: `docs/**`, `**.md`, `.github/workflows/**` (both push and PR) — a docs-only
  push runs NO CI at all.
- Concurrency group
  `build-${{ github.event.pull_request.number || github.ref }}` with
  `cancel-in-progress: true` — a new push cancels the run still going.
  A run cancelled this way is expected behaviour, not a failure — do not
  report it (see §4).
- Permissions: `contents: write`, `actions: write` (`contents: write` is
  needed to create/delete pre-releases; `actions: write` to delete old
  artifacts).
- Steps: Checkout → Setup .NET (`8.0.x`) → Cache NuGet packages →
  Restore → Build → Test →
  Publish → Download bundled Tesseract language data → Verify publish
  has WinUI resources → Upload artifact (name `TransPeek-Windows-v0.1`
  on main, `TransPeek-Windows-<run>-branch` on feature branches) →
  Delete older artifacts (main-only) → Zip published app → Create
  pre-release (main-only) → Delete older pre-releases (main-only) →
  Zip branch app → Create branch pre-release (feature pushes) →
  Delete older branch pre-releases (same branch only).
- NuGet cache (Manh 2026-12-02, commit `d3d820f0`): `actions/cache@v4`
  on `~/.nuget/packages`, key `nuget-<OS>-<hash of all *.csproj>`,
  restore-keys fallback `nuget-<OS>-`. Runners are ephemeral, so without
  it `dotnet restore` re-downloaded every package on every run (51s in
  Build #295, ~30% of the job). The Actions cache is 10 GB per repo,
  separate from the 500 MB artifact/Packages quota. `setup-dotnet`'s
  built-in `cache: true` was NOT used — it requires `packages.lock.json`,
  which the repo does not have (it throws an error without one). The
  first run after adding the cache is a MISS (still downloads, saves at
  the end of the job); later runs hit the cache.

### How tests run

- `dotnet test tests/TransPeek.Tests/TransPeek.Tests.csproj -c Release
  --no-build` — tests only the pure Core logic on `net8.0` (no Windows
  UI). UI/Windows-only behaviour is verified by CI build + live test on
  Manh's PC.
- Typical run time: ~3–3.5 minutes per run.

### Diagnostics: what reaches the CI log and what does NOT

- **Reading CI status via the GitHub API is allowed** — poll sparsely
  (5–10 minutes apart, only while a run is running, then stop). The
  list-runs response key is `workflow_runs`, NOT `runs`.
- **Reading CI logs via the API is blocked (403)** — do NOT poll it; use
  the browser to read a run's log when diagnosis is needed. Re-check
  once a week whether the API block is gone.
- **Rate limit (unauthenticated API, 60 requests/hour on the VM's shared
  egress IP) only affects this VM, NOT Manh's GitHub account.** A
  rate-limited response is a tiny (~280 byte) JSON message, not the real
  data — if a `curl` result looks empty or ~280 bytes, it is rate
  limited, not missing data.
- **Verify a pre-release asset without the API:** `HEAD` the expected
  download URL
  (`https://github.com/TranManhTuanLabs/TransPeek-Windows/releases/download/<tag>/TransPeek-Windows-<run>.zip`)
  — HTTP 200 + `Content-Length` ~150 MB confirms the zip is attached.
  The release page text does not list assets.

### Reading a red run

1. Open the run, job `build`, and read the failing STEP — the step name
   tells you where it broke (Restore / Build / Test / Publish /
   Tesseract download / Verify WinUI resources / pre-release).
2. **A run cancelled by a newer push is not a failure.** The concurrency
   group cancels the older run; that is expected. Only a step that
   actually failed is a real red run.
3. **A red "Download bundled Tesseract language data" step** usually
   means the download was < 1 MB (network flake or a bad file from
   `tessdata_best`) — re-run before touching code.
4. **A red "Verify publish has WinUI resources" step** means the publish
   output is missing `TransPeek.pri`/`resources.pri` or has fewer than
   12 `.xbf` files — the build itself is broken, not the check.
5. **A red "Build" step with a compiler error** — read the error text
   first; the common self-inflicted ones are in "Known gotchas" below.
6. If the web viewer hangs on a huge log, download the log archive
   ("Download log archive") instead of fighting the viewer. Do NOT read
   CI logs via the GitHub API — it is blocked (403); use the browser.

### Known gotchas (learned the hard way)

- **A local function parameter must NOT use `_` twice** — it causes
  CS0100 (CI #113/#114 went red). A lambda `(_, _)` for an event
  handler is fine; a named local function with two `_` parameters is
  not.
- **Removing a `using`? Grep every remaining use first.** A leftover
  reference to the removed namespace goes red (CI #138/#139).
- **Check API/enum/glyph/URI names against Microsoft Learn FIRST**
  (WinUI, Windows App SDK, .NET, Segoe Fluent Icons, `ms-settings`) —
  never from memory (WPF/UWP names differ) and never from a third-party
  page. The horizontal resize cursor cost three red runs (#82–#84):
  `SizeWe` (memory, wrong — that is WPF) → `SizeEastWest`
  (third-party page, wrong) → `SizeWestEast` (Microsoft Learn, correct).
- **A local function name must not collide with a type/property in the
  same scope** — the compiler error points at the call site, not the
  declaration; check the declaration first.
- **The GitHub API is rate-limited (60/hr, unauthenticated, shared VM
  egress IP).** A tiny (~280 byte) JSON response means rate limited,
  not "no data". The list-runs key is `workflow_runs`, not `runs`.
  Poll CI status sparsely (5–10 min, only while a run is running).
- **Tests only cover Core logic on `net8.0`.** A green Test step says
  nothing about the WinUI panel, the tray icon, or OCR on a real
  machine — those need a CI build + Manh's live test.
- **The browser cannot upload a 150 MB zip, and the connector cannot
  create releases.** A saved pre-release needs Manh to take over the
  browser to pick the file and press Publish.
- **A feature branch only builds if the branch contains the new
  `build.yml`.** The workflow runs from the file in the pushed branch —
  create the branch from latest `main` after the workflow change, or
  the branch push runs nothing (or the old setup).
- **Version "0.1.4" in `build.yml` is the marketing version.** Bump it
  in the workflow when the app version bumps, or the stamp lies.

## 3. Build workflow (app artifact + pre-release)

### Build steps (always run on every code push)

- **Build:** `dotnet build TransPeek.sln -c Release --no-restore
  -p:Version=0.1.4.${{ github.run_number }}`. The run number becomes the
  version shown in About as "Release 0.1.4 (Build CI #N)". The "0.1.4"
  in the version is the current marketing version — update it in
  `build.yml` when the app version bumps.
- **Publish:** `dotnet publish src/TransPeek/TransPeek.csproj -c Release
  -r win-x64 --self-contained -o publish -p:Version=0.1.4.${{
  github.run_number }}`. Self-contained, so the zip runs on a Windows
  10/11 machine with nothing installed.
- **Download bundled Tesseract language data (eng+vie):** downloads
  `eng.traineddata` (~15 MB) and `vie.traineddata` (~12 MB) from
  `tesseract-ocr/tessdata_best` into `publish/tessdata` (PowerShell).
  **Fails the build if either file is < 1 MB.** eng+vie ship with the
  app (Manh, 2026-11-15) so OCR works out of the box — that is why the
  zip is ~150 MB.
- **Verify publish has WinUI resources:** fails the build if
  `TransPeek.pri`/`resources.pri` is missing or there are fewer than 12
  `.xbf` files (one per XAML file).
- **Upload artifact:** name `TransPeek-Windows-v0.1` on main,
  `TransPeek-Windows-<run>-branch` on feature branches (the name decides
  the downloaded file: `TransPeek-Windows-<run>-branch.zip`), 7-day
  retention.
- **Delete older artifacts:** keeps only the newest
  `TransPeek-Windows-v0.1` artifact (`continue-on-error: true`) — main
  only.
- **Zip published app:** `Compress-Archive` to
  `TransPeek-Windows-<run>.zip`.
- **Create pre-release:** tag `v0.1.4.<run number>`, prerelease, title
  `TransPeek Windows 0.1.4 (CI#<run>) (preview)`, notes "Preview build
  from CI run <run>. Not a stable release." If the tag already exists
  (a re-run), uploads the zip to it with `--clobber` instead of
  creating a new release — main only.
- **Delete older pre-releases:** deletes every pre-release whose tag
  matches `^v0\.1\.4\.[0-9]+$` except the newest (`continue-on-error:
  true`). The regex only matches the 4-part preview tags, never the
  stable `v0.1.4` later — main only.
- **Zip branch app:** same zip as `TransPeek-Windows-<run>-branch.zip`
  — feature-branch pushes only.
- **Create branch pre-release:** tag `v0.1.4.<run number>-branch`,
  prerelease, title `TransPeek Windows 0.1.4 (CI#<run>) (branch
  preview)`, created with `--target <branch>` so the release points at
  the branch (the default would point at main). Re-run safe like main
  (`--clobber` if the tag exists) — feature-branch pushes only.
- **Delete older branch pre-releases:** deletes every pre-release whose
  tag matches `^v0\.1\.4\.[0-9]+-branch$` AND whose target branch is
  the branch that just built (read from the releases API,
  `target_commitish`), except the newest of that branch
  (`continue-on-error: true`). A build never deletes main's previews,
  another branch's, or a `-saved` tag — feature-branch pushes only.
  (2026-12-11 fix: this step used to call `gh api ... --jq --arg
  branch ...`, but `gh api` has no `--arg` flag, so the call failed at
  once, the tag list came out empty, and `continue-on-error: true` hid
  the failure — old branch previews piled up while the step still
  reported success. The list is now filtered by piping `gh api` output
  to real `jq`, which does have `--arg`. `jq` is preinstalled on the
  `windows-latest` runner image.)

### Feature branches (branch standard, Manh 2026-11-17)

- A `feature/**` push runs the same Build + Test steps. It also
  publishes and uploads an artifact AND creates a pre-release
  (`v0.1.4.<run>-branch`, the direct download link on the Releases
  page) and deletes older pre-releases of that same branch only. It
  never deletes older artifacts (that step stays main-only), so a
  branch build cannot delete main's newest pre-release or artifact.
  On/off switch: `PUBLISH_BRANCH_PREVIEW` env in `build.yml`, default
  `'true'` on Windows (ON); set to `'false'` to turn branch
  pre-releases off (artifact only).
- The branch artifact is named `TransPeek-Windows-<run>-branch`
  (downloaded as `TransPeek-Windows-<run>-branch.zip`); main's artifact
  stays `TransPeek-Windows-v0.1`. The run number in the branch name
  keeps branch builds distinct.
- The workflow runs from the file in the branch being pushed — a branch
  only builds with the new setup if it contains the new `build.yml`.
  Create the branch from latest `main` after the workflow change (or
  edit the workflow on the branch).
- This standard applies to the current branch
  (`feature/highlight-word`) AND every future feature branch. Verify it
  with one push on the branch: CI runs, the `-branch` pre-release
  appears on the Releases page, and nothing of main's is deleted.

### No signing in CI

- `build.yml` has NO signing step — the CI app is unsigned. SmartScreen
  warns on first launch ("unidentified developer"); Manh's flow is
  "More info" → "Run anyway". Signing for 0.1.4 is planned separately:
  SignPath Foundation ($0, certificate in SignPath's name) for the
  GitHub build, Microsoft Store signing for the Store build — see
  `RESEARCH/transpeek-windows-packaging-signing/report.md`.
  (Do not confuse this with the mac repo, whose CI signs with a
  self-signed certificate.)

### Artifact ≠ Release

- The `TransPeek-Windows-v0.1` artifact is a CI build artefact (7-day
  retention, only the newest kept, no user notification). The
  pre-release `v0.1.4.<run>` is the direct download link (Releases
  page); a feature branch gets the same via `v0.1.4.<run>-branch`.
  A real stable release (0.1.4) is created manually later —
  there is no `release.yml` in this repo yet.
- **Saved pre-release (baseline):** a known-good build is saved as a
  separate pre-release whose tag has NO "v" — `0.1.4.<run>-saved`
  (e.g. `0.1.3.132-saved`), title "TransPeek Windows 0.1.4 (CI#<run>)
  (saved preview)". The missing "v" keeps it out of the auto-delete
  regex. A saved pre-release is only made AFTER Manh tests that build
  OK. Saving needs Manh to take over the browser (the browser cannot
  upload a 150 MB zip; the connector cannot create releases; `gh` is
  not logged in).

## 4. Intervention log (what was changed, when, why)

Chronological, so a future investigator can see the cause and the fix for
each recurring problem. Code bugs are NOT logged here — only workflow/CI
setup changes.

- **2026-11-08 — `[build-app]` gating + docs `paths-ignore`.**
  Problem: every push built the app (wasting runners) and docs-only
  pushes ran CI. Fix: publish/zip/upload/delete/pre-release steps gated
  on `[build-app]` in the commit message; `paths-ignore` for `docs/**`
  + `**.md` on push and PR. Same pattern as the mac repo (`test.yml`)
  and SeekZip (`ci.yml`). Rule going forward: only add `[build-app]`
  when Manh explicitly says so.
- **2026-11-11 — Debug rule (Manh).** When a new log arrives,
  investigate the cause from the log FIRST; if investigation finds
  nothing, try the next fix, one per run, no jumping ahead. While the
  app is unstable, build on every fix (commit with `[build-app]`).
- **2026-11-15 — Tesseract eng+vie bundled in the publish output.**
  OCR now works out of the box (no in-app download for eng/vie); the
  step fails the build if a downloaded file is < 1 MB, so a broken
  download cannot ship silently. This is why the zip is ~150 MB.
- **2026-11-16 — CI tracking rules (Manh).** CI status via the GitHub
  API is allowed (sparse polling, 5–10 min, only while a run is
  running); CI log reads via the API are blocked (403) — use the
  browser. A run cancelled by a newer push (concurrency) is NOT
  reported; only report CI green (with download link) or a real red
  run. Report fast when a run concludes — do not make Manh ask "why is
  the build taking so long".
- **2026-11-16 — Do not stack `[build-app]` runs.** Two runs overlapping
  race in the Create/Delete pre-release steps and the newer build can be
  deleted (one green run had no download because of this). Never push a
  new `[build-app]` commit while the previous run is still running.
- **2026-11-16 — Saved pre-release convention (Manh).** Tag has NO "v"
  (`0.1.4.<run>-saved`); title uses "(saved preview)", never "— saved
  copy".
- **2026-11-17 — Workflow docs created + sync rule (Manh).** This doc
  created (following the mac template). **Rule: update this doc on
  EVERY workflow change, in the same round — never deferred.**
- **2026-11-17 — Feature branches can build + `-branch` artifact names
  (Manh 09:40/11:25/11:29).** `build.yml` (commit `f1d595b`, via browser
  — the connector cannot edit workflows): push trigger `[main,
  'feature/**']` (PR trigger unchanged); Delete older artifacts /
  Create pre-release / Delete older pre-releases now also require
  `github.ref == 'refs/heads/main'`; Upload artifact name is
  `TransPeek-Windows-v0.1` on main, `TransPeek-Windows-<run>-branch` on
  feature branches. Branch standard: applies to the current branch
  (`feature/fast-read-rsvp`) and all future branches; a branch must
  contain the new `build.yml` (create from latest `main`); verify with
  one `[build-app]` push on the branch. The edit itself triggered a
  test-only run (#168, no `[build-app]`).

- **2026-11-18 — `[build-app]` gate REMOVED, always build (Manh;
  `build.yml` commit `55ab3b2` + indent fix `12ae47a`, same change in
  TransPeek mac `test.yml` `1932a47` and SeekZip `ci.yml` `280a386`).**
  Manh noticed the mac CI #228 took only 4m53s including the full app
  build and asked why every commit doesn't just build: the repo is
  public (Actions minutes are free), the build adds only a couple of
  minutes to a run that already happens, and forgetting the tag used to
  cost a whole second run. The `[build-app]` condition was removed from
  all 8 steps in `build.yml`; the three main-only steps keep
  `if: github.ref == 'refs/heads/main'`. Every code push now builds +
  uploads an artifact (branch: `-branch` suffix; main: plain name +
  pre-release, keep-newest). The `[build-app]` marker is now meaningless
  — do not add it to commit messages. Lesson: browser YAML edits can
  silently break indentation (the Publish step got 18 spaces instead
  of 6, which made the YAML invalid — fixed in `12ae47a`) — ALWAYS
  verify a browser-edited workflow by fetching the file via the API and
  parsing the YAML before calling it done. This supersedes the
  2026-11-08 `[build-app]` gating entry above.

- **2026-11-18 — Branch runs can go GREEN with NO app if the branch
  carries a stale workflow (learned from TransPeek mac, run #233).**
  TransPeek's `feature/fast-read-feedback` was created before the
  always-build change, so it still had the old `test.yml` with the
  `[build-app]` gate; a commit without `[build-app]` passed tests but
  skipped Build/Sign/Zip/Upload, uploading only test results — no
  artifact to test. The same trap applies here: a Windows feature branch
  created before `build.yml` commit `55ab3b2` still has the old
  `build.yml` with the steps gated on `[build-app]`, so its runs will
  pass tests but never build the app (this includes the current
  `feature/fast-read-rsvp` branch — sync main's `build.yml` into it
  before relying on its runs). The fix on TransPeek was syncing main's
  `test.yml` into the branch (commit `338fd5c`) plus a code change to
  trigger a run. Lesson: when a workflow changes on main, sync the
  workflow file into existing feature branches before relying on their
  runs — a green run does NOT guarantee an app artifact. Always check
  the run's steps/artifacts, not just its conclusion. A workflow-only
  push does not trigger a run (`paths-ignore`), so include a code change
  (or dispatch manually) after syncing.

- **2026-12-02 — CI docs merged into ONE (Manh 23:01).** The separate
  CI-detail doc was merged into this doc — its "Reading a red run" and
  "Known gotchas" sections now live in §2, and everything else it said
  was already in §2/§3. The old workflow-docs folder was deleted; this
  doc moved to `docs/GIT-CI-BUILD-SETUP.md` at the top level of `docs/`. Same shape
  as SeeLess (and mac): one CI doc per repo. The maintenance rule is
  now one doc: update `GIT-CI-BUILD-SETUP.md` on every workflow change,
  in the same round. All links pointing at the old folder/detail doc
  were updated in the same commit (`STRUCTURE_MAP.md`, `AGENTS.md`,
  `BUILD_FROM_ZERO.md`, `WINDOWS-v0.1-TESTING.md`,
  `FEATURES/FAST_READ.md`).

- **2026-12-04 — Feature branches publish a pre-release too (Manh).**
  A green `feature/**` build now publishes a pre-release tagged
  `v0.1.4.<run>-branch` (zip `TransPeek-Windows-<run>-branch.zip`,
  created with `--target <branch>` so the release points at the
  branch), so a branch build is downloadable from the Releases page
  without a manual upload. Cleanup deletes only older `-branch`
  pre-releases whose target branch is the branch that just built
  (releases API + `target_commitish` filter) — never main's, never
  another branch's, never `-saved`. Same pattern as the Android repo
  (SeeLess) and the mac repo, approved by Manh 2026-12-04. On/off
  switch added 2026-12-05 (`PUBLISH_BRANCH_PREVIEW` env in `build.yml`,
  default `'true'` on Windows).

## Liên kết

- [Build từ máy trắng](BUILD_FROM_ZERO.md)
- [Checklist build + test live](WINDOWS-v0.1-TESTING.md)
- [Quy tắc làm việc](AGENTS.md)
- [Bản đồ docs](STRUCTURE_MAP.md)
