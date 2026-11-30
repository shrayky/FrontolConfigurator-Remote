using Domain.RemoteDesktop;
using Xunit;

namespace Domain.Tests;

public class TextInputGuardTests
{
    [Fact]
    public void IsAllowed_false_для_пустого()
    {
        Assert.False(TextInputGuard.IsAllowed(null));
        Assert.False(TextInputGuard.IsAllowed(""));
    }

    [Fact]
    public void IsAllowed_true_для_текста_в_лимите()
    {
        Assert.True(TextInputGuard.IsAllowed("касса"));
        Assert.True(TextInputGuard.IsAllowed(new string('a', TextInputGuard.MaxChars)));
    }

    [Fact]
    public void IsAllowed_false_длиннее_1024()
    {
        Assert.Equal(1024, TextInputGuard.MaxChars);
        Assert.False(TextInputGuard.IsAllowed(new string('a', TextInputGuard.MaxChars + 1)));
    }
}
