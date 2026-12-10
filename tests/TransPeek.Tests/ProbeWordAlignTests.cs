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
    public void SharesAnyWord_TrueWhenOneCoreOverlaps()
    {
        Assert.True(ProbeWordAlign.SharesAnyWord(
            new[] { "Nhận", "ca:" },
            new[] { "Nhận", "ca", ":" }));
        Assert.False(ProbeWordAlign.SharesAnyWord(
            new[] { "Kiểm", "tra" },
            new[] { "Báo", "cáo" }));
    }

    [Fact]
    public void PunctuationOnly_DoesNotCountAsSharedWord()
    {
        // A shared ":" proves nothing about the paragraph.
        Assert.False(ProbeWordAlign.SharesAnyWord(
            new[] { "Kiểm", ":" },
            new[] { "Báo", ":" }));
    }
}
