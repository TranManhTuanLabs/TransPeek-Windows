// Regression tests for TokenIndexMap (SwiftRead, step 4 — branch
// feature/wordplayer-tokenize): the unified map must agree 1-1 with
// the old scattered maps (slides / phrases / lines) and partition
// every word exactly once into each unit kind. If any of these fail,
// the WordPlayer step must NOT migrate call sites onto the map yet.

using TransPeek.Core.FastRead;
using Xunit;

namespace TransPeek.Tests;

public sealed class TokenIndexMapTests
{
    // Two paragraphs: a 3-word sentence, a 21-word sentence (hits the
    // 20-word phrase cap mid-sentence), and a 14-word question.
    private const string Sample =
        "Alpha beta gamma. Delta epsilon zeta eta theta iota kappa lambda mu nu xi omicron pi rho sigma tau upsilon phi chi psi omega.\n\nSecond one two three four five six seven eight nine ten eleven twelve thirteen?";

    [Fact]
    public void MapMatchesExistingBuilders()
    {
        var map = RsvpEngine.BuildTokenMap(Sample, 275, 1);
        var document = RsvpEngine.Build(Sample, 275, 1);

        Assert.Equal(38, map.TotalWords);
        Assert.Equal(document.Words, map.Words);
        // Slides: one 1-word slide per word (chunk 1).
        Assert.Equal(
            document.Slides.Select(s => new TokenRange(s.StartWordIndex, s.Words.Count)).ToList(),
            map.Slides);
        // Phrases: the 21-word sentence splits at the 20-word cap.
        Assert.Equal(
            RsvpEngine.BuildPhrases(Sample).Select(p => new TokenRange(p.StartWordIndex, p.WordCount)).ToList(),
            map.Phrases);
        Assert.Equal(
            new[] { new TokenRange(0, 3), new TokenRange(3, 20), new TokenRange(23, 1), new TokenRange(24, 14) },
            map.Phrases);
        // Sentences: the cap does NOT split a sentence.
        Assert.Equal(
            new[] { new TokenRange(0, 3), new TokenRange(3, 21), new TokenRange(24, 14) },
            map.Sentences);
        // Lines: 12 words per line, per paragraph.
        Assert.Equal(
            new[] { new TokenRange(0, 12), new TokenRange(12, 12), new TokenRange(24, 12), new TokenRange(36, 2) },
            map.Lines);
        // The line texts from the map's ranges are BuildLines' texts.
        Assert.Equal(
            RsvpEngine.BuildLines(Sample),
            map.Lines.Select(r => string.Join(" ", map.Words.Skip(r.StartWordIndex).Take(r.WordCount))).ToList());
        // Every word's lookups agree with the old slide lookup.
        for (var i = 0; i < map.TotalWords; i++)
            Assert.Equal(RsvpEngine.SlideIndexForWord(document, i), map.SlideIndexForWord(i));
        Assert.Equal(1, map.PhraseIndexForWord(10));
        Assert.Equal(2, map.PhraseIndexForWord(23));
        Assert.Equal(3, map.PhraseIndexForWord(37));
        Assert.Equal(1, map.SentenceIndexForWord(10));
        Assert.Equal(2, map.SentenceIndexForWord(37));
        Assert.Equal(1, map.LineIndexForWord(20));
        Assert.Equal(3, map.LineIndexForWord(37));
        // Reverse lookups.
        Assert.Equal(new TokenRange(3, 20), map.PhraseRange(1));
        Assert.Equal(new TokenRange(3, 21), map.SentenceRange(1));
        Assert.Equal(new TokenRange(36, 2), map.LineRange(3));
        Assert.Equal(new TokenRange(23, 1), map.SlideRange(23));
    }

    [Fact]
    public void RangesCoverEveryWordOnce()
    {
        var map = RsvpEngine.BuildTokenMap(Sample, 275, 1);
        foreach (var units in new[] { map.Slides, map.Phrases, map.Lines, map.Sentences })
        {
            Assert.True(units.Count > 0);
            Assert.Equal(0, units[0].StartWordIndex);
            Assert.Equal(map.TotalWords, units.Sum(u => u.WordCount));
            for (var i = 1; i < units.Count; i++)
                Assert.Equal(units[i - 1].StartWordIndex + units[i - 1].WordCount, units[i].StartWordIndex);
        }
    }

    [Fact]
    public void PhraseCapSplitsLongSentenceButNotItsSentence()
    {
        // 25 plain words, no punctuation: the phrase cap (20) splits,
        // the sentence stays whole until the paragraph end.
        var text = "one two three four five six seven eight nine ten eleven twelve thirteen fourteen fifteen sixteen seventeen eighteen nineteen twenty twenty-one twenty-two twenty-three twenty-four twenty-five";
        var map = RsvpEngine.BuildTokenMap(text, 275, 1);

        Assert.Equal(25, map.TotalWords);
        Assert.Equal(new[] { new TokenRange(0, 20), new TokenRange(20, 5) }, map.Phrases);
        Assert.Equal(new[] { new TokenRange(0, 25) }, map.Sentences);
        Assert.Equal(new[] { new TokenRange(0, 12), new TokenRange(12, 12), new TokenRange(24, 1) }, map.Lines);
    }

    [Fact]
    public void SentenceEndsAtParagraphEndWithoutPunctuation()
    {
        var map = RsvpEngine.BuildTokenMap("Heading one\n\nBody text here.", 275, 1);

        Assert.Equal(5, map.TotalWords);
        // The unpunctuated paragraph is its own sentence — never
        // merged into the next paragraph's sentence.
        Assert.Equal(new[] { new TokenRange(0, 2), new TokenRange(2, 3) }, map.Sentences);
        Assert.Equal(new[] { new TokenRange(0, 2), new TokenRange(2, 3) }, map.Phrases);
        Assert.Equal(new[] { new TokenRange(0, 2), new TokenRange(2, 3) }, map.Lines);
    }

    [Fact]
    public void EmptyAndSingleWord()
    {
        var empty = RsvpEngine.BuildTokenMap("", 275, 1);
        Assert.Equal(0, empty.TotalWords);
        Assert.Empty(empty.Slides);
        Assert.Empty(empty.Phrases);
        Assert.Empty(empty.Lines);
        Assert.Empty(empty.Sentences);
        Assert.Equal(0, empty.SlideIndexForWord(0));
        Assert.Equal(new TokenRange(0, 0), empty.PhraseRange(0));

        var one = RsvpEngine.BuildTokenMap("Hello", 275, 1);
        Assert.Equal(1, one.TotalWords);
        Assert.Equal(new[] { new TokenRange(0, 1) }, one.Slides);
        Assert.Equal(new[] { new TokenRange(0, 1) }, one.Phrases);
        Assert.Equal(new[] { new TokenRange(0, 1) }, one.Lines);
        Assert.Equal(new[] { new TokenRange(0, 1) }, one.Sentences);
    }
}
