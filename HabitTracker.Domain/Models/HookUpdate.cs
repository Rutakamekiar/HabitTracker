using Newtonsoft.Json;

namespace HabitTracker.Domain.Models;

public class HookUpdate
{
    public HookMessage Message { get; set; } = new();

    [JsonProperty(PropertyName = "callback_query")]
    public HookCallbackQuery? CallbackQuery { get; set; }
}

/// <summary>A click on an inline button under one of the bot's messages.</summary>
public class HookCallbackQuery
{
    public string Id { get; set; } = string.Empty;

    public HookFrom From { get; set; } = new();

    /// <summary>The bot's message that holds the button.</summary>
    public HookMessage? Message { get; set; }

    public string? Data { get; set; }
}

public class HookMessage
{
    [JsonProperty(Required = Required.Always, PropertyName = "message_id")]
    public int Id { get; set; }
    
    public HookChat? Chat { get; set; }

    public HookFrom? From { get; set; }

    [JsonProperty(Required = Required.Always, PropertyName = "date")]
    public long UnixTimestamp { get; set; }

    public string? Text { private get; set; }
    
    public HookSticker? Sticker { private get; set; }
    public HookDice? Dice { private get; set; }
    
    [JsonProperty(PropertyName = "reply_to_message")]
    public HookMessage? ReplyToMessage { get; set; }

    public DateTime GetDate()
    {
        var epoch = new DateTime(1970,
                                 1,
                                 1,
                                 0,
                                 0,
                                 0,
                                 DateTimeKind.Utc);
        return DateTime.SpecifyKind(epoch.AddSeconds(UnixTimestamp), DateTimeKind.Utc);
    }
    
    public static long GetUnixTimestamp(DateTime date)
    {
        var epoch = new DateTime(1970, 1, 1, 0, 0, 0, DateTimeKind.Utc);
        return (long)(date.ToUniversalTime() - epoch).TotalSeconds;
    }


    /// <summary>The text to compare with commands and categories, without the invisible emoji characters.</summary>
    public string GetText() => Emoji.Normalize(GetOriginalText());

    /// <summary>The text as it was sent. Use it to store or show an emoji.</summary>
    public string GetOriginalText()
    {
        if (!string.IsNullOrEmpty(Sticker?.Emoji))
        {
            return Sticker.Emoji;
        }
        
        if (!string.IsNullOrEmpty(Dice?.Emoji))
        {
            return Dice.Emoji;
        }

        return Text ?? string.Empty;
    }
}

public class HookChat
{
    public long Id { get; set; }
}

public class HookFrom
{
    [JsonProperty(Required = Required.Always, PropertyName = "id")]
    public long Id { get; set; }

    [JsonProperty(PropertyName = "username")]
    public string? Username { get; set; } = default!;

    [JsonProperty(PropertyName = "is_bot")]
    public bool IsBot { get; set; }
    
    public string GetUsername() => Username ?? Id.ToString();
}

public class HookSticker
{
    [JsonProperty(PropertyName = "emoji")]
    public string Emoji { get; set; } = string.Empty;
}

public class HookDice
{
    [JsonProperty(PropertyName = "emoji")]
    public string Emoji { get; set; } = string.Empty;
}