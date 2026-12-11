// Language segmenter (bước 2 on-page highlight): split spoken text
// into runs of one language — one segment = one utterance = one
// voice. Lives in Core (not in the spike) because auto-switch Layer 2
// (TASK_QUEUE item 4) reuses it for the reader + the float icon.
// V1 classifier (approved plan): Vietnamese diacritics → vi, a
// common-English-words list → en, everything else inherits the
// neighbouring language — never guessed on its own (names and short
// words without diacritics, like "con"/"tra"/"bro", are ambiguous).
// Short-word rule (mac parity, Manh 2026-12-12): a common English
// word of 3 letters or fewer is weak evidence — it only counts as
// English in a run of 2+ weak words or next to a strong English
// word; alone inside Vietnamese it keeps the Vietnamese voice.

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

    // Marker for a short common English word (weak evidence, see the
    // short-word rule in the file header). Never a real language
    // code — resolved to "en" or null before inheritance runs.
    private const string WeakEnglish = "?en";

    // Vietnamese diacritics — base letters + every tone-marked form,
    // including the combined marks (circumflex/breve/horn + tone:
    // ồ, ế, ầ...) the first version missed, so words like "ngồi"
    // and "thế" classify as Vietnamese. The same set
    // SystemSpeechService.DetectLanguage uses; keep the two in sync.
    private const string VietnameseLetters =
        "ăâêôơưđàáảãạằắẳẵặầấẩẫậèéẻẽẹềếểễệìíỉĩịòóỏõọồốổỗộờớởỡợùúủũụừứửữựỳýỷỹỵĂÂÊÔƠƯĐÀÁẢÃẠẰẮẲẴẶẦẤẨẪẬÈÉẺẼẸỀẾỂỄỆÌÍỈĨỊÒÓỎÕỌỒỐỔỖỘỜỚỞỠỢÙÚỦŨỤỪỨỬỮỰỲÝỶỸỴ";

    // The most common English words (frequency order). A plain ASCII
    // word in this list is English with confidence; one outside it
    // (a name, slang, a rare word) is unknown, not English by default.
    private static readonly HashSet<string> CommonEnglishWords = new(StringComparer.OrdinalIgnoreCase)
    {
        "the", "be", "to", "of", "and", "a", "in", "that", "it", "was", "for", "on", "are", "as",
        "with", "his", "they", "i", "at", "this", "have", "from", "or", "one", "had", "by",
        "word", "but", "not", "what", "all", "were", "we", "when", "your", "can", "said", "there",
        "use", "an", "each", "which", "she", "do", "how", "their", "if", "will", "up", "other",
        "about", "out", "many", "then", "them", "these", "so", "some", "her", "would", "make",
        "like", "him", "into", "time", "has", "look", "two", "more", "write", "go", "see", "number",
        "no", "way", "could", "people", "my", "than", "first", "water", "been", "call", "who",
        "oil", "its", "now", "find", "long", "down", "day", "did", "get", "come", "made", "may",
        "part", "over", "new", "sound", "take", "only", "little", "work", "know", "place", "year",
        "live", "me", "back", "give", "most", "very", "after", "thing", "our", "just", "name",
        "good", "sentence", "man", "think", "say", "great", "where", "help", "through", "much",
        "before", "line", "right", "too", "mean", "old", "any", "same", "tell", "boy", "follow",
        "came", "want", "show", "also", "around", "form", "three", "small", "set", "put", "end",
        "does", "another", "well", "large", "must", "big", "even", "such", "because", "turn",
        "here", "why", "ask", "went", "men", "read", "need", "land", "different", "home", "us",
        "move", "try", "kind", "hand", "picture", "again", "change", "off", "play", "spell",
        "air", "away", "animal", "house", "point", "page", "letter", "mother", "answer", "found",
        "study", "still", "learn", "should", "world", "high", "every", "near", "add", "food",
        "between", "own", "below", "country", "plant", "last", "school", "father", "keep", "tree",
        "never", "start", "city", "earth", "eye", "light", "thought", "head", "under", "story",
        "saw", "left", "few", "while", "along", "might", "close", "something", "seem", "next",
        "hard", "open", "example", "begin", "life", "always", "those", "both", "paper", "together",
        "got", "group", "often", "run", "hello", "yes", "please", "thanks", "thank", "you", "he",
        "is", "am", "were", "has", "had", "does", "did", "would", "could", "should", "may", "might",
        "must", "shall", "today", "yesterday", "tomorrow", "morning", "night", "week", "month",
        "woman", "child", "children", "friend", "friends", "book", "books", "car", "room", "door",
        "window", "table", "chair", "money", "love", "leave", "feel", "become", "let", "talk",
        "hear", "believe", "bring", "happen", "sit", "stand", "lose", "pay", "meet", "include",
        "continue", "lead", "understand", "watch", "stop", "create", "speak", "spend", "grow",
        "walk", "win", "offer", "remember", "consider", "appear", "buy", "wait", "serve", "die",
        "send", "expect", "build", "stay", "fall", "cut", "reach", "kill", "remain", "suggest",
        "raise", "pass", "sell", "require", "report", "decide", "pull", "break", "receive",
        "agree", "support", "hit", "produce", "eat", "cover", "catch", "draw", "choose", "cause",
        "provide", "things", "ways", "cat", "mat",
    };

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
        // First pass: confident classification per word (null =
        // unknown / neutral — numbers, punctuation-only, ambiguous;
        // WeakEnglish = a short common English word, weak evidence).
        var languages = new string?[words.Count];
        for (var i = 0; i < words.Count; i++)
            languages[i] = ClassifyWord(words[i]);
        // Listening-languages constraint: a confident language the
        // user did not choose never switches the voice.
        if (allowedLanguages is not null)
        {
            for (var i = 0; i < words.Count; i++)
            {
                if (languages[i] is not null and not WeakEnglish
                    && !allowedLanguages.Contains(languages[i]!))
                    languages[i] = null;
            }
        }
        ResolveWeakEnglish(languages, allowedLanguages);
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

    // A confident word: Vietnamese diacritics → vi; a common English
    // word of 4+ letters → en; a common English word of 3 or fewer
    // letters → weak (short-word rule). Anything else (digits,
    // punctuation-only, a word in neither set) is null — resolved by
    // its neighbours, not guessed.
    private static string? ClassifyWord(string word)
    {
        var stripped = word.Trim().TrimStart('\'', '"', '(', '[', '{').TrimEnd('\'', '"', ')', ']', '}', '.', ',', ';', ':', '!', '?');
        if (stripped.Length == 0)
            return null;
        foreach (var c in stripped)
        {
            if (VietnameseLetters.Contains(c))
                return "vi";
        }
        if (stripped.All(char.IsDigit))
            return null;
        if (CommonEnglishWords.Contains(stripped))
            return stripped.Length <= 3 ? WeakEnglish : "en";
        return null;
    }

    // Short-word rule: a weak English word counts as English only in
    // a run of 2+ weak words ("the cat") or next to a strong English
    // word ("I have"); alone inside Vietnamese ("máy in mới") it is
    // not evidence — it inherits like an unknown word.
    private static void ResolveWeakEnglish(string?[] languages, IReadOnlyList<string>? allowedLanguages)
    {
        var englishAllowed = allowedLanguages is null || allowedLanguages.Contains("en");
        var i = 0;
        while (i < languages.Length)
        {
            if (languages[i] != WeakEnglish)
            {
                i++;
                continue;
            }
            var start = i;
            while (i < languages.Length && languages[i] == WeakEnglish)
                i++;
            var runLength = i - start;
            var nextToStrong = (start > 0 && languages[start - 1] == "en")
                || (i < languages.Length && languages[i] == "en");
            var resolved = englishAllowed && (runLength >= 2 || nextToStrong) ? "en" : null;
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
