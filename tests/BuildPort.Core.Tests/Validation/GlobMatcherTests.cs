using BuildPort.Core.Validation;
using Xunit;

namespace BuildPort.Core.Tests.Validation;

public sealed class GlobMatcherTests
{
    [Theory]
    [InlineData("**/*.pdb", "a.pdb")]
    [InlineData("**/*.pdb", "sub/a.pdb")]
    [InlineData("**/*.pdb", "sub/dir/deep/a.pdb")]
    [InlineData("a/**/z", "a/z")]
    [InlineData("a/**/z", "a/b/c/z")]
    public void IsMatch_DoubleStarMatchesAcrossMultipleLevelsIncludingZero(string pattern, string path)
    {
        Assert.True(GlobMatcher.IsMatch(pattern, path));
    }

    [Theory]
    [InlineData("*.exe", "sub/game.exe")]
    [InlineData("*.pdb", "a/b.pdb")]
    public void IsMatch_SingleStarDoesNotCrossSegmentBoundary(string pattern, string path)
    {
        Assert.False(GlobMatcher.IsMatch(pattern, path));
    }

    [Fact]
    public void IsMatch_SingleStarMatchesWithinOneSegment()
    {
        Assert.True(GlobMatcher.IsMatch("*.exe", "Game.exe"));
        Assert.True(GlobMatcher.IsMatch("Game.*", "Game.exe"));
    }

    [Theory]
    [InlineData("Game?.exe", "Game1.exe", true)]
    [InlineData("Game?.exe", "Game12.exe", false)]
    [InlineData("Game?.exe", "Game.exe", false)]
    public void IsMatch_QuestionMarkMatchesExactlyOneCharacter(string pattern, string path, bool expected)
    {
        Assert.Equal(expected, GlobMatcher.IsMatch(pattern, path));
    }

    [Fact]
    public void IsMatch_QuestionMarkDoesNotMatchPathSeparator()
    {
        Assert.False(GlobMatcher.IsMatch("a?b", "a/b"));
    }

    [Fact]
    public void IsMatch_IsCaseInsensitive()
    {
        Assert.True(GlobMatcher.IsMatch("**/*.PDB", "sub/a.pdb"));
        Assert.True(GlobMatcher.IsMatch("STEAM_APPID.TXT", "steam_appid.txt"));
    }

    [Fact]
    public void IsMatch_BackslashesInPatternOrCandidateAreNormalized()
    {
        Assert.True(GlobMatcher.IsMatch(@"**\*.pdb", "sub/dir/a.pdb"));
        Assert.True(GlobMatcher.IsMatch("**/*.pdb", @"sub\dir\a.pdb"));
    }

    [Fact]
    public void IsMatch_NoMatchWhenPatternDoesNotFit()
    {
        Assert.False(GlobMatcher.IsMatch("*.pdb", "a.exe"));
    }
}
