// Tests for the language segmenter (bước 2 on-page highlight).
// Pure logic — the word-level classification, the inheritance of
// unknown words, and the short-segment merge. The speech driving
// itself (one SpeakAsync per segment) is verified by the Windows CI
// build + live test, not on Linux CI.

using TransPeek.Core.ContinuousListen;
using TransPeek.Core.FastRead;
using Xunit;

namespace TransPeek.Tests;

public sealed class LanguageSegmenterTests
{
    [Fact]
    public void PureEnglish_IsOneSegment()
    {
        var result = LanguageSegmenter.Segment("Hello world, how are you today?", "en");
        Assert.Single(result.Segments);
        Assert.Equal("en", result.Segments[0].Language);
        Assert.Equal(0, result.Segments[0].StartWordIndex);
        Assert.Equal(6, result.Segments[0].WordCount);
    }

    [Fact]
    public void PureVietnamese_IsOneSegment()
    {
        var result = LanguageSegmenter.Segment("Xin chào các bạn, hôm nay thế nào?", "vi");
        Assert.Single(result.Segments);
        Assert.Equal("vi", result.Segments[0].Language);
        Assert.Equal(8, result.Segments[0].WordCount);
    }

    [Fact]
    public void MixedText_SplitsByLanguage()
    {
        var result = LanguageSegmenter.Segment("The cat ngồi trên the mat and sleeps.", "en");
        Assert.Equal(3, result.Segments.Count);
        Assert.Equal("en", result.Segments[0].Language);
        Assert.Equal("The cat", result.Segments[0].Text);
        Assert.Equal("vi", result.Segments[1].Language);
        Assert.Equal("ngồi trên", result.Segments[1].Text);
        Assert.Equal("en", result.Segments[2].Language);
        Assert.Equal("the mat and sleeps.", result.Segments[2].Text);
    }

    [Fact]
    public void UnknownWord_InheritsPreviousLanguage()
    {
        // "xyzabc" is in neither set: it takes the English around it
        // instead of switching the voice on its own.
        var result = LanguageSegmenter.Segment("Hello world xyzabc again today.", "en");
        Assert.Single(result.Segments);
        Assert.Equal("en", result.Segments[0].Language);
    }

    [Fact]
    public void UnknownWordAtStart_InheritsNextLanguage()
    {
        var result = LanguageSegmenter.Segment("Xyzabc xin chào các bạn.", "en");
        Assert.Single(result.Segments);
        Assert.Equal("vi", result.Segments[0].Language);
    }

    [Fact]
    public void ShortSegment_MergesIntoPrevious()
    {
        // Sequence-scored trial: "mat" is a real English content
        // word, so it switches even alone at the end (no blanket
        // minimum segment); only weak shared words inherit.
        var result = LanguageSegmenter.Segment("The cat ngồi trên mat", "en");
        Assert.Equal(3, result.Segments.Count);
        Assert.Equal("en", result.Segments[0].Language);
        Assert.Equal("The cat", result.Segments[0].Text);
        Assert.Equal("vi", result.Segments[1].Language);
        Assert.Equal("ngồi trên", result.Segments[1].Text);
        Assert.Equal("en", result.Segments[2].Language);
    }

    [Fact]
    public void StrongFirstWord_Switches()
    {
        // Sequence-scored trial (2026-12-12): no blanket minimum
        // segment — one strong English word switches on its own.
        var result = LanguageSegmenter.Segment("Hello xin chào các bạn.", "en",
            ["en", "vi"]);
        Assert.Equal(2, result.Segments.Count);
        Assert.Equal("en", result.Segments[0].Language);
        Assert.Equal("vi", result.Segments[1].Language);
    }

    [Fact]
    public void OpenSettingsInApp_IsOneEnglishRun()
    {
        var result = LanguageSegmenter.Segment(
            "Bạn hãy open settings in app rồi chọn nhé.", "vi", ["en", "vi"]);
        Assert.Contains(result.Segments,
            s => s.Language == "en" && s.Text == "open settings in app");
    }

    [Fact]
    public void DieCasting_EnglishButLoneDieInherits()
    {
        var run = LanguageSegmenter.Segment(
            "Quy trình die casting rất phổ biến.", "vi", ["en", "vi", "de", "nl"]);
        Assert.Contains(run.Segments, s => s.Language == "en");
        var lone = LanguageSegmenter.Segment(
            "Cái die này dùng để dập khuôn nhé.", "vi", ["en", "vi", "de", "nl"]);
        Assert.DoesNotContain(lone.Segments, s => s.Language != "vi");
    }

    [Fact]
    public void HayTra_FollowVietnameseContext()
    {
        var result = LanguageSegmenter.Segment(
            "Bài này hay lắm, tra từ điển đi bạn.", "vi", ["en", "vi", "es"]);
        Assert.DoesNotContain(result.Segments, s => s.Language != "vi");
    }

    [Fact]
    public void MatchAtSentenceStart_FollowsNeighbours()
    {
        var result = LanguageSegmenter.Segment(
            "Match này hay lắm các bạn ơi.", "vi", ["en", "vi"]);
        Assert.DoesNotContain(result.Segments, s => s.Language != "vi");
    }

    [Fact]
    public void HonestlyAtSentenceStart_SwitchesToEnglish()
    {
        // Company log #405: lone "Honestly," between Vietnamese
        // sentences was skipped — its capital discount (2.7) lost
        // to the switch in/out cost (2.8).
        var result = LanguageSegmenter.Segment(
            "Câu này khó. Honestly, mình vẫn chưa hiểu rõ.", "vi",
            ["en", "vi"]);
        Assert.Contains(result.Segments,
            s => s.Language == "en" && s.Text == "Honestly,");
    }

    [Fact]
    public void ExtraLanguage_NeedsClearRun()
    {
        // French is extra (installed voice only): a clear run
        // switches, one shared short word does not.
        var run = LanguageSegmenter.Segment(
            "Xin chào bonjour merci beaucoup các bạn.", "vi",
            ["en", "vi", "fr"], ["en", "vi"]);
        Assert.Contains(run.Segments, s => s.Language == "fr");
        var lone = LanguageSegmenter.Segment(
            "Cái le này là gì vậy bạn.", "vi",
            ["en", "vi", "fr"], ["en", "vi"]);
        Assert.DoesNotContain(lone.Segments, s => s.Language == "fr");
    }

    [Fact]
    public void Numbers_AttachToCurrentLanguage()
    {
        var result = LanguageSegmenter.Segment("I have 3 apples and 2 oranges.", "en");
        Assert.Single(result.Segments);
        Assert.Equal("en", result.Segments[0].Language);
    }

    [Fact]
    public void EmptyText_HasNoSegments()
    {
        Assert.Empty(LanguageSegmenter.Segment("", "en").Segments);
        Assert.Empty(LanguageSegmenter.Segment("   ", "en").Segments);
        Assert.Empty(LanguageSegmenter.Segment(null, "en").Segments);
    }

    [Fact]
    public void SingleWord_StaysOneSegment()
    {
        var result = LanguageSegmenter.Segment("Hello", "en");
        Assert.Single(result.Segments);
        Assert.Equal("en", result.Segments[0].Language);
    }

    [Fact]
    public void SegmentWordRanges_PartitionTheText()
    {
        // Every word belongs to exactly one segment, in order.
        var result = LanguageSegmenter.Segment("The cat ngồi trên the mat and sleeps.", "en");
        var covered = 0;
        foreach (var segment in result.Segments)
        {
            Assert.Equal(covered, segment.StartWordIndex);
            covered += segment.WordCount;
        }
        Assert.Equal(result.Words.Count, covered);
    }

    [Fact]
    public void ShortEnglishWordInsideVietnamese_StaysVietnamese()
    {
        // "in" is a common English word but also Vietnamese (print):
        // alone inside Vietnamese it must not switch the voice
        // (short-word rule, mac parity).
        var result = LanguageSegmenter.Segment("Máy in mới rất nhanh.", "vi");
        Assert.Single(result.Segments);
        Assert.Equal("vi", result.Segments[0].Language);
    }

    [Fact]
    public void ShortEnglishRun_SwitchesToEnglish()
    {
        // Two short English words in a row are real English.
        var result = LanguageSegmenter.Segment("Xin chào các bạn the cat đang ngủ.", "vi");
        Assert.Equal(3, result.Segments.Count);
        Assert.Equal("vi", result.Segments[0].Language);
        Assert.Equal("en", result.Segments[1].Language);
        Assert.Equal("the cat", result.Segments[1].Text);
        Assert.Equal("vi", result.Segments[2].Language);
    }

    [Fact]
    public void AllowedLanguages_ConstrainSwitching()
    {
        // Vietnamese not chosen: Vietnamese words never switch the
        // voice away from English.
        var result = LanguageSegmenter.Segment(
            "Hello world xin chào các bạn.", "en", ["en"]);
        Assert.Single(result.Segments);
        Assert.Equal("en", result.Segments[0].Language);
    }

    [Fact]
    public void AllowedLanguages_Empty_MeansNoSwitching()
    {
        var result = LanguageSegmenter.Segment(
            "Hello world xin chào các bạn.", "vi", []);
        Assert.Single(result.Segments);
        Assert.Equal("vi", result.Segments[0].Language);
    }

    [Fact]
    public void FrenchAndEnglish_SwitchByCommonWords()
    {
        // Hybrid detector: a French user (candidates fr+en) gets
        // switching without any Vietnamese hardcoding.
        var result = LanguageSegmenter.Segment(
            "Bonjour tout le monde hello my friend merci beaucoup.", "fr", ["fr", "en"]);
        Assert.Contains(result.Segments, s => s.Language == "fr");
        Assert.Contains(result.Segments, s => s.Language == "en");
    }

    [Fact]
    public void JapaneseScript_SwitchesFromEnglish()
    {
        // Script evidence: kana/kanji words are Japanese.
        var result = LanguageSegmenter.Segment(
            "Hello my friend こんにちは 世界 thank you very much.", "en", ["en", "ja"]);
        Assert.Contains(result.Segments, s => s.Language == "ja");
        Assert.Contains(result.Segments, s => s.Language == "en");
    }

    [Fact]
    public void RussianScript_SwitchesFromEnglish()
    {
        var result = LanguageSegmenter.Segment(
            "Hello my friend привет мир thank you very much.", "en", ["en", "ru"]);
        Assert.Contains(result.Segments, s => s.Language == "ru");
    }

    [Fact]
    public void SharedWordsInEnglishRun_StillSwitch()
    {
        // With many candidate languages (installed voices), shared
        // words like "in" must not make English invisible: in a run
        // they count as weak English and resolve.
        var result = LanguageSegmenter.Segment(
            "Xin chào các bạn in the house and the water đang chảy.", "vi",
            ["vi", "en", "de", "fr", "nl"]);
        Assert.Contains(result.Segments, s => s.Language == "en");
    }

    [Fact]
    public void UnknownAsciiRun_SwitchesToEnglish()
    {
        // Company log #394: English words outside the common list
        // ("stay focused and trust the process") were read with the
        // Vietnamese voice. An unknown ASCII run is weak English.
        var result = LanguageSegmenter.Segment(
            "Hôm nay mình họp stay focused and trust the process nhé.", "vi",
            ["en", "vi"]);
        Assert.Contains(result.Segments, s => s.Language == "en");
    }

    [Fact]
    public void DetectDominant_PicksStrongWordMajority()
    {
        Assert.Equal("fr", LanguageDetector.DetectDominant(
            "Bonjour tout le monde merci beaucoup.", ["fr", "en"]));
        Assert.Null(LanguageDetector.DetectDominant("12345 !!!", ["fr", "en"]));
    }

    [Fact]
    public void Tokenization_MatchesTokenIndexMap()
    {
        // The segmenter's word list and the sentence map's word list
        // must be the same words — the highlight timer maps segment
        // boundaries (segmenter indices) onto sentences (map indices).
        const string text = "The cat ngồi trên the mat.\n\nSecond paragraph here!";
        var map = RsvpEngine.BuildTokenMap(text, 275, 1);
        var segmentation = LanguageSegmenter.Segment(text, "en");
        Assert.Equal(map.Words, segmentation.Words);
    }
}
