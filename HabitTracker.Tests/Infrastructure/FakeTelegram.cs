using System.Net;
using System.Text;
using Newtonsoft.Json.Linq;

namespace HabitTracker.Tests.Infrastructure;

/// <summary>A request that the bot sent to Telegram.</summary>
public sealed record TelegramRequest(string Token, string Method, JObject Body, DateTimeOffset Time, bool Succeeded)
{
    public long? ChatId => (long?)Body["chat_id"];
    public int? MessageId => (int?)Body["message_id"];
    public string? Text => FakeTelegram.NormalizeLines((string?)Body["text"]);
}

public sealed record InlineButton(string Text, string Data);

/// <summary>A message of the bot as the chat's members see it now.</summary>
public sealed record BotMessage(int Id, long ChatId, string Text, int? ReplyTo, InlineButton[] Buttons, JToken? Markup, DateTimeOffset Date)
{
    public DateTimeOffset? EditDate { get; init; }
    public bool IsDeleted { get; init; }

    /// <summary>The rows of the reply keyboard that came with the message.</summary>
    public string[][]? Keyboard => Markup?["keyboard"]?.Select(row => row.Select(x => (string)x["text"]!).ToArray()).ToArray();
}

/// <summary>
/// Takes the place of the network under the bot's Telegram client. It keeps the chats in memory and answers
/// like the Bot API, including its errors.
/// </summary>
public sealed class FakeTelegram(TimeProvider clock) : HttpMessageHandler
{
    public const string Token = "1000001:FAKE-TOKEN-FOR-TESTS";
    public const string SecondToken = "1000002:FAKE-TOKEN-FOR-TESTS";
    public const string BotUsername = "HabitTestBot";
    private const long BotId = 1000001;

    /// <summary>Failures and holds do not apply to this chat, see <see cref="TestBot.WaitForQueueAsync"/>.</summary>
    public const long MarkerChat = -999;

    private readonly Lock _lock = new();
    private readonly List<TelegramRequest> _requests = [];
    private readonly List<BotMessage> _messages = [];
    private readonly List<(long ChatId, int MessageId)> _pinned = [];
    private readonly List<Failure> _failures = [];
    private readonly List<Hold> _holds = [];
    private int _lastMessageId = 100;

    public JObject WebhookInfo { get; set; } = new()
    {
        ["url"] = "https://bot.test/Bot/webHook",
        ["has_custom_certificate"] = false,
        ["pending_update_count"] = 0,
    };

    /// <summary>All requests, also the rejected ones, in the order of arrival.</summary>
    public TelegramRequest[] Requests(string method)
    {
        lock (_lock)
        {
            return _requests.Where(x => x.Method == method).ToArray();
        }
    }

    /// <summary>The bot's messages that were not deleted.</summary>
    public BotMessage[] Messages(long chatId)
    {
        lock (_lock)
        {
            return _messages.Where(x => x.ChatId == chatId && !x.IsDeleted).ToArray();
        }
    }

    public BotMessage Message(int id)
    {
        lock (_lock)
        {
            return _messages.Single(x => x.Id == id);
        }
    }

    /// <summary>The pinned messages, the last pinned one at the end.</summary>
    public BotMessage[] Pinned(long chatId)
    {
        lock (_lock)
        {
            return _pinned.Where(x => x.ChatId == chatId).Select(x => _messages.Single(m => m.Id == x.MessageId)).ToArray();
        }
    }

    /// <summary>Message ids grow in the order of the chat, as in Telegram.</summary>
    public int TakeMessageId()
    {
        lock (_lock)
        {
            return ++_lastMessageId;
        }
    }

    /// <summary>A member deletes the bot's message by hand.</summary>
    public void DeleteMessage(int id)
    {
        lock (_lock)
        {
            Replace(id, x => x with { IsDeleted = true });
            _pinned.RemoveAll(x => x.MessageId == id);
        }
    }

    /// <summary>The next requests of this method get an error. Status null breaks the connection instead.</summary>
    public void FailNext(string method, HttpStatusCode? status, string description = "", int? retryAfter = null, int times = 1, long? chatId = null)
    {
        lock (_lock)
        {
            for (var i = 0; i < times; i++)
            {
                _failures.Add(new Failure(method, status, description, retryAfter, chatId));
            }
        }
    }

    /// <summary>The next request of this method gets no answer until it is released.</summary>
    public Hold HoldNext(string method)
    {
        var hold = new Hold(method);
        lock (_lock)
        {
            _holds.Add(hold);
        }

        return hold;
    }

    /// <summary>The line breaks of multi-line texts in the code depend on how git checked the files out.</summary>
    public static string? NormalizeLines(string? text) => text?.ReplaceLineEndings("\n");

    protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
    {
        var path = request.RequestUri!.AbsolutePath.Trim('/').Split('/');
        var token = Uri.UnescapeDataString(path[0]["bot".Length..]);
        if (token is not (Token or SecondToken))
        {
            throw new InvalidOperationException("The bot uses a token that does not belong to the tests.");
        }

        var method = path[1];
        var content = request.Content == null ? "" : await request.Content.ReadAsStringAsync(cancellationToken);
        var body = content.Length == 0 ? new JObject() : JObject.Parse(content);
        var chatId = (long?)body["chat_id"];

        Hold? hold = null;
        Failure? failure = null;
        if (chatId != MarkerChat)
        {
            lock (_lock)
            {
                hold = _holds.Find(x => x.Method == method);
                if (hold != null)
                {
                    _holds.Remove(hold);
                }

                failure = _failures.Find(x => x.Method == method && (x.ChatId == null || x.ChatId == chatId));
                if (failure != null)
                {
                    _failures.Remove(failure);
                }
            }
        }

        if (hold != null)
        {
            await hold.WaitAsync(cancellationToken);
        }

        lock (_lock)
        {
            JToken? result = null;
            if (failure == null)
            {
                try
                {
                    result = Execute(method, body);
                }
                catch (BadRequestException e)
                {
                    failure = new Failure(method, HttpStatusCode.BadRequest, $"Bad Request: {e.Message}", null, null);
                }
            }

            _requests.Add(new TelegramRequest(token, method, body, clock.GetUtcNow(), failure == null));
            if (failure == null)
            {
                return CreateResponse(HttpStatusCode.OK, new JObject { ["ok"] = true, ["result"] = result });
            }

            if (failure.Status == null)
            {
                throw new HttpRequestException("The connection was broken by the test.");
            }

            var error = new JObject { ["ok"] = false, ["error_code"] = (int)failure.Status, ["description"] = failure.Description };
            if (failure.RetryAfter != null)
            {
                error["parameters"] = new JObject { ["retry_after"] = failure.RetryAfter };
            }

            return CreateResponse(failure.Status.Value, error);
        }
    }

    private JToken Execute(string method, JObject body)
    {
        switch (method)
        {
            case "getMe":
                return Bot();
            case "getWebhookInfo":
                return WebhookInfo;
            case "setMyCommands" or "setWebhook" or "answerCallbackQuery":
                return true;
            case "sendMessage":
            {
                var text = GetText(body);
                var message = new BotMessage(++_lastMessageId, ChatId(body), text, (int?)body["reply_to_message_id"], GetButtons(body), body["reply_markup"], clock.GetUtcNow());
                _messages.Add(message);
                return ToJson(message);
            }
            case "editMessageText":
                return Edit(body, GetText(body));
            case "editMessageReplyMarkup":
                return Edit(body, null);
            case "pinChatMessage":
            {
                var message = Find(body, "message to pin not found");
                _pinned.RemoveAll(x => x.MessageId == message.Id);
                _pinned.Add((message.ChatId, message.Id));
                return true;
            }
            case "unpinChatMessage":
                return _pinned.RemoveAll(x => x.MessageId == (int?)body["message_id"]) > 0
                    ? true
                    : throw new BadRequestException("message to unpin not found");
            case "getChat":
            {
                var chat = Chat(ChatId(body));
                var pinned = _pinned.Where(x => x.ChatId == ChatId(body)).ToArray();
                if (pinned.Length > 0)
                {
                    chat["pinned_message"] = ToJson(_messages.Single(x => x.Id == pinned[^1].MessageId));
                }

                return chat;
            }
            default:
                throw new NotSupportedException($"The fake Telegram does not know {method}.");
        }
    }

    private JToken Edit(JObject body, string? text)
    {
        var old = Find(body, "message to edit not found");
        var edited = old with { Text = text ?? old.Text, Buttons = GetButtons(body), EditDate = clock.GetUtcNow() };
        if (edited.Text == old.Text && edited.Buttons.SequenceEqual(old.Buttons))
        {
            throw new BadRequestException("message is not modified: specified new message content and reply markup are exactly the same");
        }

        Replace(old.Id, _ => edited);
        return ToJson(edited);
    }

    private BotMessage Find(JObject body, string error) =>
        _messages.Find(x => x.Id == (int?)body["message_id"] && x.ChatId == ChatId(body) && !x.IsDeleted) ?? throw new BadRequestException(error);

    private void Replace(int id, Func<BotMessage, BotMessage> change)
    {
        var index = _messages.FindIndex(x => x.Id == id);
        _messages[index] = change(_messages[index]);
    }

    private static long ChatId(JObject body) => (long)body["chat_id"]!;

    private static string GetText(JObject body)
    {
        var text = NormalizeLines((string?)body["text"]);
        return string.IsNullOrWhiteSpace(text) ? throw new BadRequestException("message text is empty")
            : text.Length > 4096 ? throw new BadRequestException("message is too long")
            : text;
    }

    private static InlineButton[] GetButtons(JObject body) =>
        body.SelectTokens("reply_markup.inline_keyboard[*][*]").Select(x => new InlineButton((string)x["text"]!, (string)x["callback_data"]!)).ToArray();

    private static JObject ToJson(BotMessage message)
    {
        var json = new JObject
        {
            ["message_id"] = message.Id,
            ["from"] = Bot(),
            ["chat"] = Chat(message.ChatId),
            ["date"] = message.Date.ToUnixTimeSeconds(),
            ["text"] = message.Text,
        };
        if (message.EditDate != null)
        {
            json["edit_date"] = message.EditDate.Value.ToUnixTimeSeconds();
        }

        return json;
    }

    private static JObject Bot() => new() { ["id"] = BotId, ["is_bot"] = true, ["first_name"] = "Test", ["username"] = BotUsername };

    private static JObject Chat(long id) => new() { ["id"] = id, ["type"] = "supergroup", ["title"] = "Test" };

    private static HttpResponseMessage CreateResponse(HttpStatusCode status, JObject body) =>
        new(status) { Content = new StringContent(body.ToString(), Encoding.UTF8, "application/json") };

    private sealed class BadRequestException(string message) : Exception(message);

    private sealed record Failure(string Method, HttpStatusCode? Status, string Description, int? RetryAfter, long? ChatId);

    public sealed class Hold(string method)
    {
        private readonly TaskCompletionSource _reached = new(TaskCreationOptions.RunContinuationsAsynchronously);
        private readonly TaskCompletionSource _released = new(TaskCreationOptions.RunContinuationsAsynchronously);

        public string Method { get; } = method;

        /// <summary>Ends when the bot has sent the request.</summary>
        public Task Reached => _reached.Task.WaitAsync(TimeSpan.FromSeconds(20));

        public void Release() => _released.TrySetResult();

        internal Task WaitAsync(CancellationToken cancellationToken)
        {
            _reached.TrySetResult();
            return _released.Task.WaitAsync(cancellationToken);
        }
    }
}
