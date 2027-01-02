using HabitTracker.Domain.Models;

namespace HabitTracker.Tests.Unit;

public class EmojiTests
{
    [Theory]
    [InlineData("⚽", "⚽")]
    [InlineData("\u2764\uFE0F", "\u2764")]
    [InlineData("\U0001F468\u200D\U0001F4BB", "\U0001F468\U0001F4BB")]
    [InlineData(" \u2764\uFE0F 5 ", "\u2764 5")]
    [InlineData("", "")]
    public void Invisible_characters_and_outer_spaces_are_removed(string text, string expected) =>
        Assert.Equal(expected, Emoji.Normalize(text));

    [Fact]
    public void Skin_tones_stay_different() =>
        Assert.NotEqual(Emoji.Normalize("\U0001F44D\U0001F3FB"), Emoji.Normalize("\U0001F44D\U0001F3FF"));
}
