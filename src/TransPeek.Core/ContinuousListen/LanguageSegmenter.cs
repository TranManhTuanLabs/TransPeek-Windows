// Language segmenter (bước 2 on-page highlight): split spoken text
// into runs of one language — one segment = one utterance = one
// voice. Lives in Core (not in the spike) because auto-switch Layer 2
// (TASK_QUEUE item 4) reuses it for the reader + the float icon.
// Classification is LanguageDetector's job (hybrid design, Manh
// 2026-12-12): script + diacritic signatures + common-word lists,
// constrained to the candidate languages; unknown words inherit the
// neighbouring language — never guessed on their own.
// Short-word rule (mac parity, Manh 2026-12-12): a common word of
// 3 letters or fewer is weak evidence — it only counts in a run of
// 2+ weak words of its language or next to a strong word of the
// same language; alone inside another language it inherits.

namespace TransPeek.Core.ContinuousListen;

/// <summary>One language run: its text (words joined with single
/// spaces), its language ("vi"/"en"/the default), and its word range
/// in the tokenized text (for the highlight timer's re-sync).</summary>
public sealed record LanguageSegment(string Text, string Language, int StartWordIndex, int WordCount);

/// <summary>The segmentation of a text: the word list (same split as
/// TokenIndexMap.Words) plus the language segments over it.</summary>
public sealed record Segmentation(IReadOnlyList<string> Words, IReadOnlyList<LanguageSegment> Segments);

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
    // A segment shorter than this is "too short to switch for"
    // (spec: a too-short segment keeps the current voice) — it folds
    // into its neighbour instead of costing a voice switch for one
    // word. Tunable; the value is a judgement call, not a measurement.
    private const int MinSegmentWords = 2;

    // Marker prefix for a weak-evidence word (short-word rule):
    // "?en" = weak English. Never a real language code — resolved
    // to its language or null before inheritance runs.
    private const string WeakPrefix = "?";

    // Split text into language segments. A text in one language is a
    // single segment (the whole paragraph) — identical behaviour to
    // the pre-step-2 chain. Empty text has no segments. When
    // allowedLanguages is given (the listening-languages setting),
    // only those languages may switch the voice; anything else is
    // treated as unknown and inherits. An empty allowed list means
    // no switching at all — one segment in the default language.
    public static Segmentation Segment(
        string? text, string defaultLanguage, IReadOnlyList<string>? allowedLanguages = null)
    {
        var tokens = TextTokenizer.Tokenize(text);
        var words = tokens.Select(t => t.Text).ToList();
        if (words.Count == 0)
            return new Segmentation(words, []);
        if (allowedLanguages is { Count: > 0 } && !allowedLanguages.Contains(defaultLanguage))
            defaultLanguage = allowedLanguages[0];
        // First pass: confident classification per word among the
        // candidate languages (null = unknown / neutral — numbers,
        // punctuation-only, ambiguous; "?xx" = weak evidence).
        var languages = new string?[words.Count];
        for (var i = 0; i < words.Count; i++)
        {
            languages[i] = LanguageDetector.ClassifyWord(words[i], allowedLanguages) is { } hit
                ? hit.Weak ? WeakPrefix + hit.Language : hit.Language
                : null;
        }
        ResolveWeakWords(languages);
        // Second pass: an unknown word takes the next word's language
        // (the voice about to speak — the segmenter sees the whole
        // paragraph, so an unknown word at a language boundary reads
        // in the voice coming next, e.g. "xin" in "Hello xin chào..."
        // is Vietnamese), else the previous word's, else the default
        // — it never switches the voice on its own.
        for (var i = 0; i < words.Count; i++)
        {
            if (languages[i] is not null)
                continue;
            languages[i] = NextResolved(languages, i)
                ?? PreviousResolved(languages, i)
                ?? defaultLanguage;
        }
        // Group consecutive same-language words into segments.
        var segments = new List<LanguageSegment>();
        var start = 0;
        for (var i = 1; i <= words.Count; i++)
        {
            if (i < words.Count && languages[i] == languages[start])
                continue;
            segments.Add(new LanguageSegment(
                string.Join(" ", words.GetRange(start, i - start)),
                languages[start]!,
                start,
                i - start));
            start = i;
        }
        return new Segmentation(words, MergeShortSegments(segments));
    }

    // Short-word rule: a weak word counts as its language only in
    // a run of 2+ weak words of that language ("the cat") or next
    // to a strong word of the same language ("I have"); alone
    // inside another language ("máy in mới") it is not evidence —
    // it inherits like an unknown word.
    private static void ResolveWeakWords(string?[] languages)
    {
        var i = 0;
        while (i < languages.Length)
        {
            if (languages[i] is not { } marker || !marker.StartsWith(WeakPrefix))
            {
                i++;
                continue;
            }
            var language = marker[WeakPrefix.Length..];
            var start = i;
            while (i < languages.Length && languages[i] == marker)
                i++;
            var runLength = i - start;
            var nextToStrong = (start > 0 && languages[start - 1] == language)
                || (i < languages.Length && languages[i] == language);
            var resolved = runLength >= 2 || nextToStrong ? language : null;
            for (var j = start; j < i; j++)
                languages[j] = resolved;
        }
    }

    // The nearest resolved language before index i (null when none).
    private static string? PreviousResolved(string?[] languages, int i)
    {
        for (var j = i - 1; j >= 0; j--)
        {
            if (languages[j] is not null)
                return languages[j];
        }
        return null;
    }

    // The nearest resolved language after index i (null when none).
    private static string? NextResolved(string?[] languages, int i)
    {
        for (var j = i + 1; j < languages.Length; j++)
        {
            if (languages[j] is not null)
                return languages[j];
        }
        return null;
    }

    // Fold too-short segments into a neighbour: a single-word segment
    // costs a full voice switch (synthesis + player restart) for one
    // word, so it keeps the neighbouring voice instead. A short
    // segment folds into the previous one, or into the next one when
    // it is first; a lone short segment (the whole text is one word)
    // stays as-is — there is nothing to fold into.
    private static IReadOnlyList<LanguageSegment> MergeShortSegments(List<LanguageSegment> segments)
    {
        var merged = new List<LanguageSegment>();
        foreach (var segment in segments)
        {
            if (segment.WordCount >= MinSegmentWords || merged.Count == 0)
            {
                merged.Add(segment);
                continue;
            }
            var previous = merged[^1];
            merged[^1] = previous with
            {
                Text = previous.Text + " " + segment.Text,
                WordCount = previous.WordCount + segment.WordCount,
            };
        }
        if (merged.Count > 1 && merged[0].WordCount < MinSegmentWords)
        {
            var first = merged[0];
            var next = merged[1];
            merged[1] = next with
            {
                Text = first.Text + " " + next.Text,
                StartWordIndex = first.StartWordIndex,
                WordCount = first.WordCount + next.WordCount,
            };
            merged.RemoveAt(0);
        }
        return merged;
    }
}
