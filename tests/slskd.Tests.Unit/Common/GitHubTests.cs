namespace slskd.Tests.Unit.Common;

using System;
using Xunit;

public class GitHubTests
{
    [Theory]
    [InlineData("desktop-v0.1.5", "0.1.5")]
    [InlineData("desktop-v1.20.3", "1.20.3")]
    public void Reads_The_Version_From_A_Release_Tag(string tag, string expected)
    {
        Assert.Equal(Version.Parse(expected), GitHub.ParseReleaseTag(tag));
    }

    [Theory]
    [InlineData("0.26.0")]
    [InlineData("desktop-v0.1.5-test")]
    [InlineData("desktop-v")]
    [InlineData("")]
    [InlineData(null)]
    public void Refuses_A_Tag_That_Is_Not_A_Release(string tag)
    {
        Assert.Throws<FormatException>(() => GitHub.ParseReleaseTag(tag));
    }
}
