// Tests for the probe-word aligner (on-page highlight): the spoken
// text and the UIA probe split words differently, so matching must
// survive attached punctuation and UIA's empty space words.
// Pure logic — the session (WinUI) only calls it.

using TransPeek.Core.ContinuousListen;
using Xunit;

namespace TransPeek.Tests;

public sealed class ProbeWordAlignTests
{
    [Fact]
    public void BulletGluedToFirstWord_MatchesSplitSpokenWords()
    {
        // Word returns the bullet glued to the first word ("• Kiểm")
        // while the spoken text splits them ("•", "Kiểm"): the space
        // between marker and word must not break the run (company
        // log #349: bullet sessions failed to align at all).
        Assert.Equal(0, ProbeWordAlign.FindOffset(
            new[] { "•", "Kiểm", "tra" },
            new[] { "• Kiểm", "tra", "thiết" },
            take: 3, verify: 0));
    }

    [Fact]
    public void AttachedPunctuation_MatchesSplitProbeWords()
    {
        // Company log #331: spoken "Nhận ca:" vs probed "Nhận" "ca" ":".
        Assert.Equal(0, ProbeWordAlign.FindOffset(
            new[] { "Nhận", "ca:" },
            new[] { "Nhận", "ca", ":" },
            take: 2, verify: 0));
    }

    [Fact]
    public void AttachedComma_MatchesSplitProbeWords()
    {
        // Chrome dictionary page (#331): spoken "nghĩa," vs probed "nghĩa" ",".
        Assert.Equal(0, ProbeWordAlign.FindOffset(
            new[] { "NEW", "ý", "nghĩa," },
            new[] { "NEW", "ý", "nghĩa", "," },
            take: 3, verify: 0));
    }

    [Fact]
    public void AttachedPunctuationMidRun_StillMatches()
    {
        // The punctuation's probe token sits INSIDE the run: spoken
        // "ca:" is two probe words, and the words after it must still
        // line up ("-" is not the ":" left over from "ca:").
        Assert.Equal(0, ProbeWordAlign.FindOffset(
            new[] { "Nhận", "ca:", "-", "Nghe", "tổ" },
            new[] { "Nhận", "ca", ":", "-", "Nghe", "tổ" },
            take: 3, verify: 2));
    }

    [Fact]
    public void EmptyProbeWords_AreSkipped()
    {
        // UIA returns empty words for spaces/newlines between lines.
        Assert.Equal(1, ProbeWordAlign.FindOffset(
            new[] { "Nghe", "tổ", "trưởng" },
            new[] { "-", "Nghe", "", "tổ", "trưởng" },
            take: 3, verify: 0));
    }

    [Fact]
    public void MidParagraphStart_FindsOffset()
    {
        Assert.Equal(4, ProbeWordAlign.FindOffset(
            new[] { "Kiểm", "tra", "thiết" },
            new[] { "Nhận", "ca", ":", "-", "Kiểm", "tra", "thiết" },
            take: 3, verify: 0));
    }

    [Fact]
    public void DifferentParagraph_ReturnsMinusOne()
    {
        Assert.Equal(-1, ProbeWordAlign.FindOffset(
            new[] { "Kiểm", "tra", "thiết" },
            new[] { "Báo", "cáo", "tình", "hình" },
            take: 3, verify: 0));
    }

    [Fact]
    public void Verify_MustFollowTheFirstRun()
    {
        // The next spoken words must follow the first run, not match
        // a repeat later in the probe.
        Assert.Equal(-1, ProbeWordAlign.FindOffset(
            new[] { "A", "B", "C", "D", "E", "F" },
            new[] { "A", "B", "C", "X", "Y", "Z" },
            take: 3, verify: 3));
        Assert.Equal(0, ProbeWordAlign.FindOffset(
            new[] { "A", "B", "C", "D", "E", "F" },
            new[] { "A", "B", "C", "D", "E", "F" },
            take: 3, verify: 3));
    }

    [Fact]
    public void ChromeDictionaryPage_AlignsWithVerify()
    {
        // The full #331 Chrome case: attached comma inside the first
        // run AND inside the verify window.
        Assert.Equal(0, ProbeWordAlign.FindOffset(
            new[] { "NEW", "ý", "nghĩa,", "định", "nghĩa,", "NEW" },
            new[] { "NEW", "ý", "nghĩa", ",", "định", "nghĩa", ",", "NEW" },
            take: 3, verify: 3));
    }

    [Fact]
    public void StrongMatch_FindsRunAtPointer()
    {
        // The run at the currently spoken word is found first.
        Assert.Equal(2, ProbeWordAlign.FindStrongMatch(
            new[] { "Nhận", "ca", "Kiểm", "tra", "thiết", "bị", "hôm", "nay" },
            pointerWordIndex: 2,
            new[] { "Báo", "cáo", "Kiểm", "tra", "thiết", "bị", "hôm" }));
    }

    [Fact]
    public void StrongMatch_DifferentParagraphSharingCommonWords_ReturnsMinusOne()
    {
        // Company log #338: a different paragraph shares common words
        // ("các", "việc") with the spoken text but never the 5-word
        // run — the old SharesAnyWord gate passed it and washed the
        // wrong paragraph.
        Assert.Equal(-1, ProbeWordAlign.FindStrongMatch(
            new[] { "Nhận", "ca", "phổ", "biến", "các", "nội", "dung", "mới" },
            pointerWordIndex: 0,
            new[] { "Báo", "cáo", "các", "công", "việc", "nội", "bộ", "mới" }));
    }

    [Fact]
    public void StrongMatch_ScanFindsRunAwayFromPointer()
    {
        // The pointer run is not in the probe (degraded walk), but a
        // run later in the spoken text is — still the same paragraph.
        Assert.Equal(0, ProbeWordAlign.FindStrongMatch(
            new[] { "A", "B", "C", "D", "E", "F", "G", "H" },
            pointerWordIndex: 0,
            new[] { "D", "E", "F", "G", "H", "X", "Y" }));
    }

    [Fact]
    public void StrongMatch_ShortSpokenText_UsesWholeText()
    {
        Assert.Equal(1, ProbeWordAlign.FindStrongMatch(
            new[] { "Kiểm", "tra", "thiết" },
            pointerWordIndex: 0,
            new[] { "Nhận", "Kiểm", "tra", "thiết" }));
    }

    [Fact]
    public void StrongMatch_PunctuationSplit_Matches()
    {
        // Spoken "ca:" vs probed "ca" ":" inside the run.
        Assert.Equal(0, ProbeWordAlign.FindStrongMatch(
            new[] { "Nhận", "ca:", "Nghe", "tổ", "trưởng", "phổ", "biến" },
            pointerWordIndex: 0,
            new[] { "Nhận", "ca", ":", "Nghe", "tổ", "trưởng", "phổ" }));
    }

    [Fact]
    public void StrongMatch_TooShortSpokenText_ReturnsMinusOne()
    {
        // One word can never prove a paragraph — stay hidden.
        Assert.Equal(-1, ProbeWordAlign.FindStrongMatch(
            new[] { "Kiểm" },
            pointerWordIndex: 0,
            new[] { "Kiểm", "tra" }));
    }
}
