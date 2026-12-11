// Language segmenter: split spoken text into runs of one language —
// one segment = one utterance = one voice. Sequence-scored
// auto-switch (Manh approved trial 2026-12-12, mac doc
// TTS_WORD_SYNC_HIGHLIGHT.md §7 "Experimental direction"): every
// word scores evidence for every candidate language
// (LanguageDetector.ScoreWord) and a Viterbi path picks the best
// whole-sequence language assignment — word evidence + core prior,
// minus a switch cost per voice change. Neighbours pull ambiguous
// short words into the right run ("máy in mới" stays Vietnamese,
// "open settings in app" is one English run). No blanket minimum
// segment: a strong lone word switches, a weak shared word does
// not. The previous per-word rules are the rollback baseline if
// live logs prove this worse.

namespace TransPeek.Core.ContinuousListen;

/// <summary>One language run: its text (words joined with single
/// spaces), its language ("vi"/"en"/the default), and its word range
/// in the tokenized text (for the highlight timer's re-sync).</summary>
public sealed record LanguageSegment(string Text, string Language, int StartWordIndex, int WordCount);

/// <summary>The segmentation of a text: the word list (same split as
/// TokenIndexMap.Words) plus the language segments over it, and the
/// diagnostic evidence (candidate tiers, per-word top scores, score
/// margin) the auto-switch log prints.</summary>
public sealed record Segmentation(
    IReadOnlyList<string> Words,
    IReadOnlyList<LanguageSegment> Segments,
    IReadOnlyList<string> CoreLanguages,
    IReadOnlyList<string> WordEvidence,
    double Margin);

/// <summary>Which silence the next SpeakAsync measures for the gap
/// probe: none (a session start), a chain continuation (first segment
/// of a new paragraph), or a segment continuation (later segments of
/// the same paragraph).</summary>
public enum SegmentGapKind
{
    None,
    Chain,
    Segment
}

public static class LanguageSegmenter
{
    // Path scoring constants (tuned from labelled examples + live
    // logs, not by ear): a core language earns a small prior per
    // word; changing voice costs SwitchCost, entering an extra
    // (installed-voice-only) language costs more, so an extra needs
    // a clear run while a core language may switch on one strong
    // word. No start cost: the core prior already prefers the
    // default, and a start cost made an unknown first word open
    // in the default voice instead of following its neighbours.
    private const double CorePrior = 0.55;
    private const double SwitchCost = 1.8;
    private const double ExtraEntryCost = 1.2;
    private const double StartCost = 0;

    // Split text into language segments. allowedLanguages is the
    // candidate set (hybrid: formula ∪ installed-voice languages,
    // or the user's explicit restriction; empty = no switching).
    // coreLanguages (source/target/system/English/fallback) get the
    // prior bonus; the default and the paragraph-dominant language
    // are always core.
    public static Segmentation Segment(
        string? text, string defaultLanguage,
        IReadOnlyList<string>? allowedLanguages = null,
        IReadOnlyList<string>? coreLanguages = null)
    {
        var tokens = TextTokenizer.Tokenize(text);
        var words = tokens.Select(t => t.Text).ToList();
        if (words.Count == 0)
            return new Segmentation(words, [], [], [], 0);
        var candidates = allowedLanguages is null
            ? new List<string> { defaultLanguage, "en", "vi" }.Distinct().ToList()
            : allowedLanguages.Count > 0
                ? allowedLanguages.ToList()
                : [defaultLanguage];
        if (!candidates.Contains(defaultLanguage))
            defaultLanguage = candidates[0];

        var core = new HashSet<string> { defaultLanguage, "en" };
        if (coreLanguages is not null)
            core.UnionWith(coreLanguages.Where(candidates.Contains));
        var dominant = LanguageDetector.DetectDominant(text, candidates);
        if (dominant is not null)
            core.Add(dominant);
        core.IntersectWith(candidates);

        // Per-word evidence; a word after sentence-ending
        // punctuation (or the first) is a sentence start.
        var evidence = new Dictionary<string, double>[words.Count];
        var sentenceStart = true;
        for (var i = 0; i < words.Count; i++)
        {
            evidence[i] = LanguageDetector.ScoreWord(words[i], candidates, sentenceStart);
            sentenceStart = words[i].TrimEnd('"', '\'', ')', ']', '}', '”')
                .EndsWith('.') || words[i].EndsWith('!') || words[i].EndsWith('?');
        }

        var (path, margin) = BestPath(words.Count, candidates, core, defaultLanguage, evidence);

        var segments = new List<LanguageSegment>();
        var start = 0;
        for (var i = 1; i <= words.Count; i++)
        {
            if (i < words.Count && path[i] == path[start])
                continue;
            segments.Add(new LanguageSegment(
                string.Join(" ", words.GetRange(start, i - start)),
                path[start], start, i - start));
            start = i;
        }

        var wordEvidence = words.Select((word, i) =>
        {
            var top = evidence[i].OrderByDescending(pair => pair.Value).Take(2)
                .Select(pair => $"{pair.Key}:{pair.Value:F1}");
            return $"{word}[{string.Join(",", top)}->{path[i]}]";
        }).ToList();
        return new Segmentation(words, segments, core.ToList(), wordEvidence, margin);
    }

    // Viterbi best language path + margin over the runner-up final
    // state (small margin = ambiguous, the log shows it).
    private static (string[] Path, double Margin) BestPath(
        int wordCount, List<string> candidates, HashSet<string> core,
        string defaultLanguage, Dictionary<string, double>[] evidence)
    {
        var states = candidates.Count;
        var score = new double[states];
        var back = new int[wordCount, states];
        for (var s = 0; s < states; s++)
        {
            score[s] = WordScore(0, candidates[s])
                - (candidates[s] == defaultLanguage ? 0 : StartCost);
        }
        for (var i = 1; i < wordCount; i++)
        {
            var next = new double[states];
            for (var s = 0; s < states; s++)
            {
                var best = double.NegativeInfinity;
                var bestFrom = s;
                for (var from = 0; from < states; from++)
                {
                    var value = score[from];
                    if (from != s)
                    {
                        value -= SwitchCost;
                        if (!core.Contains(candidates[s]))
                            value -= ExtraEntryCost;
                    }
                    if (value > best)
                    {
                        best = value;
                        bestFrom = from;
                    }
                }
                next[s] = best + WordScore(i, candidates[s]);
                back[i, s] = bestFrom;
            }
            score = next;
        }
        var ranked = score.Select((value, s) => (value, s))
            .OrderByDescending(pair => pair.value).ToList();
        var margin = ranked.Count > 1 ? ranked[0].value - ranked[1].value : ranked[0].value;
        var path = new string[wordCount];
        var state = ranked[0].s;
        for (var i = wordCount - 1; i >= 0; i--)
        {
            path[i] = candidates[state];
            state = back[i, state];
        }
        return (path, margin);

        double WordScore(int i, string lang) =>
            evidence[i].GetValueOrDefault(lang) + (core.Contains(lang) ? CorePrior : 0);
    }
}
