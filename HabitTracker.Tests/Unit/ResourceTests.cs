using System.Xml.Linq;

namespace HabitTracker.Tests.Unit;

public class ResourceTests
{
    private static readonly Dictionary<string, string> Fallback = Read("Messages.resx");

    [Theory]
    [InlineData("Messages.uk.resx")]
    [InlineData("Messages.en.resx")]
    public void Languages_have_the_same_keys(string file)
    {
        var texts = Read(file);

        Assert.NotEmpty(texts);
        Assert.Equal(Fallback.Keys.Order(StringComparer.Ordinal), texts.Keys.Order(StringComparer.Ordinal));
        Assert.All(texts, x => Assert.False(string.IsNullOrWhiteSpace(x.Value)));
    }

    private static Dictionary<string, string> Read(string file) =>
        XDocument.Load(Path.Combine(AppContext.BaseDirectory, "Resources", file)).Root!
                 .Elements("data")
                 .ToDictionary(x => x.Attribute("name")!.Value, x => x.Element("value")!.Value);
}
