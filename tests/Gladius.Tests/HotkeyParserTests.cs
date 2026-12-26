using Gladius.Core.Services;
using Xunit;

namespace Gladius.Tests;

public sealed class HotkeyParserTests
{
    [Theory]
    [InlineData("alt+w", "Alt+W")]
    [InlineData("Shift+Ctrl+Alt+p", "Ctrl+Alt+Shift+P")]
    [InlineData("f9", "F9")]
    [InlineData("win+space", "Win+Space")]
    public void ValidHotkeys_NormalizeCanonically(string raw, string expected)
    {
        ParsedHotkey? parsed = HotkeyParser.Parse(raw);
        Assert.NotNull(parsed);
        Assert.Equal(expected, parsed!.Canonical);
    }

    [Theory]
    [InlineData("w")]
    [InlineData("Shift+A")]
    [InlineData("off")]
    [InlineData("")]
    [InlineData("Alt+W+E")]
    public void InvalidOrOffHotkeys_ReturnNull(string raw)
    {
        Assert.Null(HotkeyParser.Parse(raw));
    }
}
