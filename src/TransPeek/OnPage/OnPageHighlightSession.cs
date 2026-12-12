// On-page highlight session (bước 2): the WPM timer that follows
// the voice across the paragraph being read. One word per tick — the
// sentence fill is drawn from the word pointer, so the highlight
// moves with the voice instead of sitting on the whole paragraph.
// The voice (segments) owns the truth: the timer is an estimate, and
// every SpeechEnded re-syncs it to the segment boundary (the pointer
// law — the timer never passes the segment being spoken, and a lag
// is at most one short segment before it self-corrects). Pause
// freezes the pointer; stop clears it. Created on the UI thread and
// only touched from it (the queue timer lives there).

using System.Drawing;
using Microsoft.UI.Dispatching;
using TransPeek.Core.ContinuousListen;
using TransPeek.Core.FastRead;

namespace TransPeek.OnPage;

public sealed class OnPageHighlightSession
{
    private readonly OnPageHighlightOverlay _overlay;
    // The word pointer's clock (this round: a queue timer bound to
    // the overlay window's queue — the old DispatcherTimer never
    // fired on the company machine, so the pointer only moved on
    // segment-boundary snaps and single-segment Word paragraphs
    // froze at word 0; log #361 shows no tick line in 26 sessions).
    private readonly DispatcherQueueTimer _timer;
    // First-tick + first-failure witnesses (this round): one line
    // each per session, so the next company log proves the timer
    // fires — or shows exactly where it dies.
    private bool _firstTickLogged;
    private bool _tickFailedLogged;
    private TokenIndexMap? _map;
    private WordProbeResult? _probe;
    // Probe word index where the spoken text starts (the probe walks
    // from the paragraph start, the spoken text can start mid-paragraph).
    private int _probeOffset;
    private int _wordIndex;
    // Exclusive end of the segment being spoken — the timer never
    // advances past it; the next segment's start moves it on.
    private int _segmentEnd = int.MaxValue;
    private int _pendingSegmentStart;
    private int _pendingSegmentEnd = int.MaxValue;
    private bool _hasPendingBoundary;
    private int _sentenceIndex = -1;
    private bool _started;
    // Last sentence index logged by UpdateHighlight (word-highlight
    // verification below — one line per sentence change, not per tick).
    private int _lastLoggedSentence = -1;
    // Whether the sentence/word drawing is live. The scroll fallback
    // (ShowBlockOnly) clears it: the timer keeps its pointer — the
    // voice reads on — but no stale frame from the pre-scroll probe
    // is drawn at the new window position. The next RealignProbe
    // restores it.
    private bool _framesValid = true;
    // Word-layer off reason (this round): "" while drawing, the guard
    // reason otherwise. Logged once per transition, so a word layer
    // that dies mid-session leaves a trace (company log #349: the
    // layer died after the log ended with no trace — UpdateHighlight
    // returned silently on its guards).
    private string _lastGuardReason = "";
    // Whether the pointer-past-probe line was already written for
    // the current out-of-range stretch (this round): the probe caps
    // at 60 words and shifts after a scroll, so the pointer can run
    // past the probed words — one line per stretch, not per tick.
    private bool _pointerPastProbeLogged;
    // The timer's pace in words per minute at the current speech
    // rate, and whether it is waiting at the segment end (both for
    // the drift logs below — the next log round calibrates the base
    // rate from them).
    private int _currentWpm;
    private bool _waitingAtEnd;
    // The paragraph's sentence clusters (bước 3): the group of
    // sentences around the current one, for the cluster fill and the
    // Line-follows-Paragraph bar. Computed once per paragraph.
    private IReadOnlyList<TokenRange>? _clusters;

    // Which unit the vertical bar follows (bước 5: read live from
    // Settings at draw time, so the picker takes effect at once —
    // "Sentence" / "Paragraph" / "Block", anything else falls back
    // to Sentence in the style helper).
    private string LineFollows => OnPageHighlightStyle.LineFollows;

    public OnPageHighlightSession(OnPageHighlightOverlay overlay)
    {
        _overlay = overlay;
        // Explicit queue binding (this round): the timer is created
        // from the overlay window's own DispatcherQueue, not from
        // whatever thread happens to construct the session — the
        // implicit thread capture of the old DispatcherTimer is
        // what the #361 diagnosis could not rule out.
        _timer = overlay.DispatcherQueue.CreateTimer();
        _timer.IsRepeating = true;
        _timer.Tick += (_, _) => OnTick();
    }

    // Start following a paragraph: build its sentence map, align the
    // probe words to the spoken words, reset the pointer to word 0,
    // and draw the first sentence at once (no flash of the spike's
    // static drawing before the first tick). `paused` is the spike's
    // pause flag at start time — logged, so the next log round can
    // tell a session that began paused from one that froze later.
    public void Start(string spokenText, WordProbeResult probe, bool paused)
    {
        _map = RsvpEngine.BuildTokenMap(spokenText, App.Settings.RsvpWpm, 1);
        _probe = probe;
        // Bước 3: the paragraph's sentence clusters (for the cluster
        // fill and the Line-follows-Paragraph bar).
        _clusters = SentenceClusters.ClusterRanges(spokenText, _map);
        // No match (-1) means 0 here (assume aligned — a chain
        // paragraph speaks its whole text); TryAlignProbe keeps the
        // -1 (a re-probe that does not match is a different paragraph).
        _probeOffset = Math.Max(0, FindProbeOffset(_map.Words, probe.Words));
        _wordIndex = 0;
        _sentenceIndex = -1;
        _lastLoggedSentence = -1;
        _lastGuardReason = "";
        _pointerPastProbeLogged = false;
        _firstTickLogged = false;
        _tickFailedLogged = false;
        _segmentEnd = int.MaxValue;
        _started = true;
        _framesValid = true;
        _waitingAtEnd = false;
        if (_hasPendingBoundary)
        {
            _hasPendingBoundary = false;
            ApplyBoundary(_pendingSegmentStart, _pendingSegmentEnd);
        }
        // The timer follows the voice, so its pace comes from the
        // speech rate — not RsvpWpm. Step 2 used RsvpWpm (275
        // default, the RSVP reading speed) while the voice at 1.0x
        // speaks ~150 wpm, so the pointer ran ~1.8x ahead of the
        // voice inside a segment and the sentence fill jumped to the
        // next sentence before the voice got there (company log #331:
        // "highlight chạy vượt trước word đang đọc").
        _currentWpm = 0;
        RefreshInterval();
        OnPageSpikeLog.AppendLine($"[Spike] highlight session start session={OnPageSpikeLog.CurrentSessionId} speechRate={App.Settings.SpeechRate:F1} wpm={_currentWpm} words={_map.TotalWords} paused={paused}");
        LogHighlightStructure();
        _timer.Start();
        // Timer witness (this round): proves Start() actually left
        // the timer running — the #361 log showed IsRunning false
        // mid-session with no Stop in between.
        OnPageSpikeLog.AppendLine($"[Spike] highlight timer running={_timer.IsRunning} intervalMs={_timer.Interval.TotalMilliseconds}");
        _sentenceIndex = _map.TotalWords == 0 ? -1 : _map.SentenceIndexForWord(0);
        UpdateHighlight();
    }

    // Check whether a fresh probe is the same paragraph (bước 4):
    // the first 3 spoken words must match the probed words at some
    // offset, and the next 3 must match too (the first 3 alone could
    // coincide with another paragraph — a repeated heading). Returns
    // the probe offset, or -1 when the words do not match (a
    // different paragraph — the overlay stays hidden instead of
    // highlighting the wrong text).
    public int TryAlignProbe(WordProbeResult probe)
    {
        if (!_started || _map is null)
            return -1;
        var probeTexts = probe.Words.Select(w => w.Text).ToList();
        var take = Math.Min(3, _map.Words.Count);
        var verify = Math.Max(0, Math.Min(3, _map.Words.Count - 3));
        var offset = ProbeWordAlign.FindOffset(_map.Words, probeTexts, take, verify);
        if (offset < 0)
        {
            OnPageSpikeLog.AppendLine("[Spike] align no match, offset=0");
            return -1;
        }
        if (offset != 0)
            OnPageSpikeLog.AppendLine($"[Spike] align offset={offset}");
        return offset;
    }

    // Strong same-paragraph check for the block-only fallback: the
    // re-probed paragraph must hold the exact words being spoken
    // right now, in order (ProbeWordAlign.FindStrongMatch — 5
    // consecutive words, first at the timer pointer). A different
    // paragraph essentially never matches, so this never washes the
    // wrong text (the old SharesAnyWord gate passed on one shared
    // word; company log #338: 48x block-only vs 9x re-shown).
    public bool TryStrongMatch(WordProbeResult probe)
    {
        if (!_started || _map is null)
            return false;
        var probeTexts = probe.Words.Select(w => w.Text).ToList();
        var offset = ProbeWordAlign.FindStrongMatch(_map.Words, _wordIndex, probeTexts);
        if (offset < 0)
        {
            OnPageSpikeLog.AppendLine($"[Spike] re-probe strong match failed word={_wordIndex}, staying hidden");
            return false;
        }
        OnPageSpikeLog.AppendLine($"[Spike] re-probe strong match ok offset={offset} word={_wordIndex}");
        return true;
    }

    // Swap in fresh frames after the page scrolled/moved (bước 4):
    // the pointer keeps its place — the voice kept reading while the
    // overlay was hidden, so the highlight resumes from where the
    // timer is, not from the paragraph start. The caller verified the
    // probe is the same paragraph (TryAlignProbe) before calling.
    public void RealignProbe(WordProbeResult probe, int probeOffset)
    {
        if (!_started || _map is null)
            return;
        _probe = probe;
        _probeOffset = probeOffset;
        _framesValid = true;
        _lastGuardReason = "";
        _pointerPastProbeLogged = false;
        _sentenceIndex = _map.SentenceIndexForWord(_wordIndex);
        // The restore is logged with the pointer, so the next log
        // round can prove the word layer came back after a scroll
        // (company log #338: the word highlight never returned).
        OnPageSpikeLog.AppendLine($"[Spike] highlight realigned word={_wordIndex} sentence={_sentenceIndex}");
        UpdateHighlight();
    }

    // Show the block wash only (scroll fallback in OnPageSpike):
    // clear the sentence/word/cluster/line state and the blur region,
    // so the paragraph reads as one block with no tint and no stale
    // frames. The timer keeps its pointer — the voice reads on — and
    // the next RealignProbe restores the full highlight from it.
    public void ShowBlockOnly()
    {
        if (!_started || _map is null)
            return;
        // Log once per transition into block-only (the word layer
        // stays off until the next successful RealignProbe).
        if (_framesValid)
            OnPageSpikeLog.AppendLine("[Spike] highlight word layer off (block only)");
        _framesValid = false;
        // The guard log must not repeat this transition: record the
        // reason silently (this round) — UpdateHighlight's guard
        // would otherwise log "frames invalid" right after this line.
        _lastGuardReason = "frames invalid";
        _overlay.UpdateHighlight(new HighlightFrame([], Rectangle.Empty, Rectangle.Empty, Rectangle.Empty));
    }

    // A segment started speaking: the timer's boundary moves to it.
    // Can arrive before the probe result (the first segment speaks
    // before the probe returns) — then it is remembered and applied
    // when Start runs.
    public void SetSegmentBoundary(int startWord, int endWordExclusive)
    {
        if (!_started || _map is null)
        {
            _pendingSegmentStart = startWord;
            _pendingSegmentEnd = endWordExclusive;
            _hasPendingBoundary = true;
            return;
        }
        ApplyBoundary(startWord, endWordExclusive);
    }

    // Freeze the pointer (the voice paused) — the highlight stays
    // where the voice stopped, per the pause-keeps-highlight law.
    public void Pause() => _timer.Stop();

    // Resume the timer from the frozen pointer.
    public void Resume()
    {
        if (_started && !_timer.IsRunning)
            _timer.Start();
    }

    // End the session: stop the timer and drop the map/probe, so a
    // stray tick can never draw over the next session.
    public void Stop()
    {
        _started = false;
        _framesValid = true;
        _lastGuardReason = "";
        _pointerPastProbeLogged = false;
        _firstTickLogged = false;
        _tickFailedLogged = false;
        _timer.Stop();
        _map = null;
        _probe = null;
        _clusters = null;
        _sentenceIndex = -1;
        _lastLoggedSentence = -1;
        _segmentEnd = int.MaxValue;
        _hasPendingBoundary = false;
        _currentWpm = 0;
        _waitingAtEnd = false;
    }

    // Words per minute the voice actually speaks at SpeechRate 1.0x
    // (an estimate — the TTS rate, not the RSVP reading speed):
    // 175 wpm at 1.0x, scaled linearly (company log #394: the
    // Vietnamese voice at rate 1.2 measured 183-248 wpm per segment,
    // ~210 average = 175 base; the old 150 base lagged, resync
    // snaps up to +11 words). The
    // segment boundary caps any error to one segment; the resync /
    // waiting logs below calibrate this number on the next log round
    // (steady snaps mean raise it, steady waiting means lower it).
    private const double BaseWpmAtSpeechRate1 = 175;

    // The timer's pace at the current speech rate.
    // Sublinear rate scaling: the voice does not speed up linearly,
    // so at 2.5x a linear 438 wpm ran ahead and waited at segment
    // ends (log #405); rate^0.8 gives ~364 at 2.5x, ~202 at 1.2x.
    private static int SpeechWpm()
        => (int)Math.Round(BaseWpmAtSpeechRate1
            * Math.Pow(Math.Clamp(App.Settings.SpeechRate, 0.5, 4.0), 0.8));

    // Re-read the speech rate into the timer interval. Called at
    // Start, at every segment boundary, and on every tick, so a
    // speed change mid-session (the Speed slider) takes effect at
    // the next tick instead of waiting for the next segment. Logs
    // only a real change after Start (Start logs its own line with
    // the word count).
    private void RefreshInterval()
    {
        var wpm = SpeechWpm();
        _timer.Interval = PerWordDelay(wpm);
        if (_started && _currentWpm != 0 && wpm != _currentWpm)
            OnPageSpikeLog.AppendLine($"[Spike] highlight rate changed speechRate={App.Settings.SpeechRate:F1} wpm={wpm}");
        _currentWpm = wpm;
    }

    // Move the boundary to the new segment and snap the pointer to
    // its start when it lags behind (the voice moved on while the
    // timer was slow). The pointer never moves backwards.
    private void ApplyBoundary(int startWord, int endWordExclusive)
    {
        _segmentEnd = endWordExclusive;
        _waitingAtEnd = false;
        // RefreshInterval also runs on every tick now, so a
        // mid-session speed change no longer waits for this boundary.
        RefreshInterval();
        if (_map is null)
            return;
        if (_wordIndex < startWord)
        {
            var snapped = startWord - _wordIndex;
            _wordIndex = startWord;
            // Drift evidence for the next log round: the timer lagged
            // the voice by this many words in the last segment. Only
            // logged once the timer is running — the pending boundary
            // applied at Start is a start position, not a lag.
            if (_timer.IsRunning && snapped > 0)
                OnPageSpikeLog.AppendLine($"[Spike] highlight resync snap=+{snapped} words");
            var sentence = _map.SentenceIndexForWord(_wordIndex);
            if (sentence != _sentenceIndex)
            {
                _sentenceIndex = sentence;
                UpdateHighlight();
            }
        }
    }

    // One tick: advance one word, unless the pointer already sits at
    // the segment end — then wait here until the next segment starts
    // (its boundary moves the end on). The word fill + underline
    // follow the pointer, so redraw on every tick (bước 3); the
    // sentence index is the sentence holding the new word.
    private void OnTick()
    {
        // A tick that throws must leave a trace (this round): the old
        // timer died silently on the company machine, so a failure
        // here is logged once per session instead of vanishing.
        try
        {
            if (!_started || _map is null)
                return;
            // A speed change applies at the next tick (not the next
            // segment): re-read the rate so the timer pace follows
            // the voice immediately after the user moves the slider.
            RefreshInterval();
            // First tick (this round): proves the queue timer actually
            // fires — the old DispatcherTimer never did (log #361).
            if (!_firstTickLogged)
            {
                _firstTickLogged = true;
                OnPageSpikeLog.AppendLine($"[Spike] highlight first tick word={_wordIndex}");
            }
            if (_wordIndex + 1 >= _segmentEnd)
            {
                // The pointer reached the segment end before the voice
                // did — the timer is fast for this segment. Logged once
                // per segment (the flag clears at the next boundary), so
                // the next log round can tell fast from slow: steady
                // waiting means lower the base rate, steady snaps mean
                // raise it.
                if (!_waitingAtEnd)
                {
                    _waitingAtEnd = true;
                    OnPageSpikeLog.AppendLine("[Spike] highlight waiting at segment end");
                }
                return;
            }
            _waitingAtEnd = false;
            _wordIndex++;
            var sentence = _map.SentenceIndexForWord(_wordIndex);
            if (sentence != _sentenceIndex)
                _sentenceIndex = sentence;
            UpdateHighlight();
        }
        catch (Exception ex)
        {
            if (!_tickFailedLogged)
            {
                _tickFailedLogged = true;
                OnPageSpikeLog.AppendLine($"[Spike] highlight tick failed: {ex.GetType().Name} {ex.Message}");
            }
        }
    }

    // Why the word layer is off (this round), "" while drawing: one
    // reason per guard, so the transition log names the cause.
    private string GuardReason()
    {
        if (!_started)
            return "not started";
        if (_map is null)
            return "no map";
        if (_probe is null)
            return "no probe";
        if (_sentenceIndex < 0)
            return "no sentence";
        if (!_framesValid)
            return "frames invalid";
        return "";
    }

    // Draw the current sentence + word + cluster + vertical bar from
    // the pointer. The sentence's frames are the probed word frames
    // in its range (shifted by the alignment offset); the probe caps
    // at 60 words, so a sentence past the probed words has no frames
    // — the overlay then clears the sentence/word fill and only the
    // block fill + line stay. The current word (bước 3: the pointer's
    // word, one word per tick) is skipped when its frame is degraded
    // — the sentence fill still shows, the word just has no
    // single-word frame.
    private void UpdateHighlight()
    {
        // Guard reason (this round): one line per transition into a
        // stopped word layer, so the next log round can prove whether
        // the layer died — and why — instead of going silent
        // (company log #349: the layer died after the log ended, no
        // trace). A return to drawing logs nothing (the "realigned"
        // line already proves the restore).
        var reason = GuardReason();
        if (reason != _lastGuardReason)
        {
            _lastGuardReason = reason;
            if (reason.Length > 0)
                OnPageSpikeLog.AppendLine($"[Spike] highlight word layer off ({reason})");
        }
        if (reason.Length > 0)
            return;
        // Pointer past the probed words (this round): one line per
        // stretch — the probe caps at 60 words, or shifted after a
        // scroll, so the pointer can run past the probed words and
        // the word frame goes missing while the sentence fill still
        // draws.
        var probeIndex = _probeOffset + _wordIndex;
        if (probeIndex < 0 || probeIndex >= _probe!.Words.Count)
        {
            if (!_pointerPastProbeLogged)
            {
                _pointerPastProbeLogged = true;
                OnPageSpikeLog.AppendLine($"[Spike] highlight word pointer outside probe words word={_wordIndex} probeOffset={_probeOffset} probeWords={_probe.Words.Count}");
            }
        }
        else
        {
            _pointerPastProbeLogged = false;
        }
        var range = _map!.SentenceRange(_sentenceIndex);
        var sentenceFrames = FramesForRange(range);
        var sentenceRect = UnionOfFrames(sentenceFrames);
        // Bước 3: the word fill follows the timer pointer, and the
        // cluster fill is the group of sentences around the current
        // one (only when the paragraph holds more than one cluster).
        var wordRect = WordRectFor(_wordIndex);
        var clusterRect = ClusterRectFor(range);
        var lineRect = FollowedLineRect(sentenceRect, clusterRect);
        // Word-highlight verification (this round): one line per
        // sentence change with the pointer and whether the word
        // frame was actually drawn — the next log round can prove
        // the word highlight runs instead of only the sentence
        // fill (company log #338 had no per-word paint lines).
        if (_sentenceIndex != _lastLoggedSentence)
        {
            _lastLoggedSentence = _sentenceIndex;
            var cluster = ClusterContaining(range);
            OnPageSpikeLog.AppendLine(
                $"[Highlight] session={OnPageSpikeLog.CurrentSessionId} word={_wordIndex} sentence={_sentenceIndex}/{_map.Sentences.Count} words={range.StartWordIndex}-{range.StartWordIndex + range.WordCount - 1} \"{Preview(range)}\" cluster={cluster} sentenceFrames={sentenceFrames.Count} wordRect={RectText(wordRect)} sentenceRect={RectText(sentenceRect)} clusterRect={RectText(clusterRect)}");
        }
        _overlay.UpdateHighlight(new HighlightFrame(sentenceFrames, wordRect, clusterRect, lineRect));
    }

    // Highlight structure log (Manh 2026-12-12): the paragraph's
    // sentences and clusters with word ranges and previews, plus
    // which layers are shown — so a sent log shows exactly what
    // each layer should paint, no eyeballing needed.
    private void LogHighlightStructure()
    {
        if (_map is null)
            return;
        var s = App.Settings;
        OnPageSpikeLog.AppendLine(
            $"[Highlight] paragraph words={_map.TotalWords} sentences={_map.Sentences.Count} clusters={_clusters?.Count ?? 0} layers: underline={s.HighlightUnderlineShown} line={s.HighlightLineShown} word={s.HighlightWordShown} sentence={s.HighlightSentenceShown} paragraph={s.HighlightParagraphShown} block={s.HighlightBlockShown}");
        for (var i = 0; i < _map.Sentences.Count; i++)
        {
            var range = _map.Sentences[i];
            OnPageSpikeLog.AppendLine(
                $"[Highlight] sentence {i} words={range.StartWordIndex}-{range.StartWordIndex + range.WordCount - 1} \"{Preview(range)}\"");
        }
        if (_clusters is not null)
        {
            for (var i = 0; i < _clusters.Count; i++)
            {
                var range = _clusters[i];
                OnPageSpikeLog.AppendLine(
                    $"[Highlight] cluster {i} words={range.StartWordIndex}-{range.StartWordIndex + range.WordCount - 1} \"{Preview(range)}\"");
            }
        }
    }

    // Which cluster (index + word range) holds a sentence range,
    // for the sentence-change log line.
    private string ClusterContaining(TokenRange sentence)
    {
        if (_clusters is null)
            return "none";
        for (var i = 0; i < _clusters.Count; i++)
        {
            var cluster = _clusters[i];
            if (sentence.StartWordIndex >= cluster.StartWordIndex
                && sentence.StartWordIndex < cluster.StartWordIndex + cluster.WordCount)
                return $"{i}/{_clusters.Count} words={cluster.StartWordIndex}-{cluster.StartWordIndex + cluster.WordCount - 1} \"{Preview(cluster)}\"";
        }
        return "none";
    }

    // Compact rect for log lines: empty vs position/size tells a
    // missing frame from a misplaced one.
    private static string RectText(Rectangle rect) =>
        rect.IsEmpty ? "empty" : $"({rect.X},{rect.Y} {rect.Width}x{rect.Height})";

    // Short text preview of a word range for log lines.
    private string Preview(TokenRange range)
    {
        if (_map is null)
            return "";
        var text = string.Join(" ", _map.Words
            .Skip(range.StartWordIndex).Take(range.WordCount));
        return text.Length <= 60 ? text : text[..60] + "…";
    }

    // The probed frames of a word range (physical px), skipping empty
    // and degraded frames (a degraded frame is a guess, never a
    // highlight).
    private List<Rectangle> FramesForRange(TokenRange range)
    {
        var frames = new List<Rectangle>();
        if (_probe is null)
            return frames;
        for (var i = 0; i < range.WordCount; i++)
        {
            var probeIndex = _probeOffset + range.StartWordIndex + i;
            if (probeIndex < 0 || probeIndex >= _probe.Words.Count)
                continue;
            var frame = _probe.Words[probeIndex];
            if (!frame.Degraded && !frame.Rect.IsEmpty)
                frames.Add(frame.Rect);
        }
        return frames;
    }

    // The probed frame of one word (physical px), or Empty when its
    // frame is degraded / missing.
    private Rectangle WordRectFor(int wordIndex)
    {
        if (_probe is null)
            return Rectangle.Empty;
        var probeIndex = _probeOffset + wordIndex;
        if (probeIndex < 0 || probeIndex >= _probe.Words.Count)
            return Rectangle.Empty;
        var frame = _probe.Words[probeIndex];
        return frame.Degraded || frame.Rect.IsEmpty ? Rectangle.Empty : frame.Rect;
    }

    // The cluster holding a sentence (physical px): the union of its
    // sentences' frames. Always painted, even when the block is a
    // single cluster (direction A, mac parity — Manh 2026-12-12);
    // empty only when no frame exists.
    private Rectangle ClusterRectFor(TokenRange sentence)
    {
        if (_clusters is null)
            return Rectangle.Empty;
        foreach (var cluster in _clusters)
        {
            if (sentence.StartWordIndex >= cluster.StartWordIndex
                && sentence.StartWordIndex < cluster.StartWordIndex + cluster.WordCount)
                return UnionOfFrames(FramesForRange(cluster));
        }
        return Rectangle.Empty;
    }

    // The vertical bar's rect (physical px): it follows the chosen
    // unit (Line follows), falling back unit -> sentence -> cluster,
    // never block (spec §4). The block rect is only used when the
    // picker explicitly says Block. Empty when no unit has a frame
    // (no bar is drawn).
    private Rectangle FollowedLineRect(Rectangle sentenceRect, Rectangle clusterRect)
    {
        if (_probe is null)
            return Rectangle.Empty;
        var tried = new HashSet<string>(StringComparer.Ordinal);
        foreach (var unit in new[] { LineFollows, "Sentence", "Paragraph" })
        {
            if (!tried.Add(unit))
                continue;
            var unitRect = unit switch
            {
                "Block" => _probe.ParagraphRect,
                "Paragraph" => clusterRect,
                _ => sentenceRect,
            };
            if (!unitRect.IsEmpty)
                return LineRectFor(unitRect);
        }
        return Rectangle.Empty;
    }

    // A unit's rect as a vertical bar in the gutter left of the
    // block: 1.75pt wide, its right edge 2pt left of the text,
    // spanning the unit's height. (Step 1 drew 1.75 DIPs; the spec is
    // 1.75pt — the difference is a fraction of a pixel at 100% DPI,
    // corrected here.)
    private Rectangle LineRectFor(Rectangle unitRect)
    {
        var scale = _overlay.DpiScale;
        var widthPx = Math.Max(1, (int)Math.Round(1.75 * 4.0 / 3.0 * scale));
        var gapPx = (int)Math.Round(2.0 * 4.0 / 3.0 * scale);
        var paraLeft = _probe!.ParagraphRect.Left;
        return new Rectangle(paraLeft - gapPx - widthPx, unitRect.Y, widthPx, unitRect.Height);
    }

    // The bounding box of a list of frames, or Empty when there is none.
    private static Rectangle UnionOfFrames(IReadOnlyList<Rectangle> frames)
    {
        if (frames.Count == 0)
            return Rectangle.Empty;
        var left = frames[0].Left;
        var top = frames[0].Top;
        var right = frames[0].Right;
        var bottom = frames[0].Bottom;
        foreach (var frame in frames)
        {
            left = Math.Min(left, frame.Left);
            top = Math.Min(top, frame.Top);
            right = Math.Max(right, frame.Right);
            bottom = Math.Max(bottom, frame.Bottom);
        }
        return new Rectangle(left, top, right - left, bottom - top);
    }

    // The probe walks from the paragraph start, but the spoken text
    // can start mid-paragraph (a selection): find where the spoken
    // words begin in the probed words by matching the first 3 spoken
    // words through ProbeWordAlign (word cores, not exact text — the
    // spoken text keeps punctuation attached while UIA splits it off,
    // and UIA returns empty space words between lines). No match: -1
    // (the caller decides — Start assumes 0, TryAlignProbe treats it
    // as a different paragraph).
    private static int FindProbeOffset(IReadOnlyList<string> spokenWords, IReadOnlyList<WordFrame> probeWords)
    {
        if (spokenWords.Count == 0 || probeWords.Count == 0)
            return -1;
        var probeTexts = probeWords.Select(w => w.Text).ToList();
        var take = Math.Min(3, spokenWords.Count);
        var start = ProbeWordAlign.FindOffset(spokenWords, probeTexts, take, verify: 0);
        if (start < 0)
        {
            OnPageSpikeLog.AppendLine("[Spike] align no match, offset=0");
            return -1;
        }
        if (start != 0)
            OnPageSpikeLog.AppendLine($"[Spike] align offset={start}");
        return start;
    }

    // One word at the reader's WPM — the same formula as the Style 2
    // line delay (words * 60000 / WPM, floored at 10 ms), for one word.
    private static TimeSpan PerWordDelay(int wpm)
        => TimeSpan.FromMilliseconds(Math.Max(RsvpEngine.MinSlideMs, 60000.0 / Math.Max(1, wpm)));
}
