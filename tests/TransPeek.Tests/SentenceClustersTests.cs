// Tests for SentenceClusters (bước 3): a paragraph's sentences
// group into clusters by paragraph breaks — a blank line, a single
// line break, or an indented next sentence. One space between
// sentences is ordinary spacing, not a boundary.

using TransPeek.Core.ContinuousListen;
using TransPeek.Core.FastRead;
using Xunit;

namespace TransPeek.Tests;

public sealed class SentenceClustersTests
{
    [Fact]
    public void NoBoundary_YieldsOneClusterCoveringAllWords()
    {
        var (map, clusters) = Cluster("One sentence here. And another one follows.");
        Assert.Single(clusters);
        Assert.Equal(new TokenRange(0, map.Words.Count), clusters[0]);
    }

    [Fact]
    public void BlankLine_StartsNewCluster()
    {
        var (_, clusters) = Cluster("First paragraph here.\n\nSecond paragraph here.");
        Assert.Equal(2, clusters.Count);
        Assert.Equal(new TokenRange(0, 3), clusters[0]);
        Assert.Equal(new TokenRange(3, 3), clusters[1]);
    }

    [Fact]
    public void SingleLineBreak_StartsNewCluster()
    {
        var (_, clusters) = Cluster("First line here.\nSecond line here.");
        Assert.Equal(2, clusters.Count);
        Assert.Equal(new TokenRange(0, 3), clusters[0]);
        Assert.Equal(new TokenRange(3, 3), clusters[1]);
    }

    [Fact]
    public void TabBetweenSentences_StartsNewCluster()
    {
        var (_, clusters) = Cluster("First sentence here.\tSecond sentence here.");
        Assert.Equal(2, clusters.Count);
        Assert.Equal(new TokenRange(0, 3), clusters[0]);
        Assert.Equal(new TokenRange(3, 3), clusters[1]);
    }

    [Fact]
    public void TwoSpacesBetweenSentences_StartsNewCluster()
    {
        var (_, clusters) = Cluster("First sentence here.  Second sentence here.");
        Assert.Equal(2, clusters.Count);
        Assert.Equal(new TokenRange(0, 3), clusters[0]);
        Assert.Equal(new TokenRange(3, 3), clusters[1]);
    }

    [Fact]
    public void OneSpaceBetweenSentences_IsNotABoundary()
    {
        var (_, clusters) = Cluster("First sentence here. Second sentence here.");
        Assert.Single(clusters);
    }

    [Fact]
    public void Clusters_PartitionAllWordsExactlyOnce()
    {
        var text = "Alpha one two. Beta three four.\n\nGamma five six. Delta seven eight.";
        var (map, clusters) = Cluster(text);
        Assert.Equal(2, clusters.Count);
        var covered = new List<int>();
        foreach (var cluster in clusters)
            for (var i = 0; i < cluster.WordCount; i++)
                covered.Add(cluster.StartWordIndex + i);
        Assert.Equal(Enumerable.Range(0, map.Words.Count), covered);
    }

    // Build the map and the clusters from the same text, the way the
    // highlight session does (the tokenizer and the map must agree).
    private static (TokenIndexMap Map, IReadOnlyList<TokenRange> Clusters) Cluster(string text)
    {
        var map = RsvpEngine.BuildTokenMap(text, 275, 1);
        return (map, SentenceClusters.ClusterRanges(text, map));
    }
}
