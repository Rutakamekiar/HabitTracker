# HabitTracker

A Telegram bot for tracking habits in a group chat. Each habit is an emoji category. Members tap an
emoji, the bot records it and keeps a leaderboard in the chat's pinned message.

## How it looks in Telegram

The reply keyboard shows the chat's emoji categories, five per row. After a layout change, someone has to
send `/start` for the chat to get the new keyboard. Commands are in Telegram's `/` menu, which
`CommandMenuRegistrar` publishes at startup.

1. A member sends a category emoji (as text, a sticker or an animated dice emoji). An emoji and a number,
   such as `⚽ 5`, counts several times at once, up to 20.
2. The bot saves the records and replies "Зараховано!" with the buttons `-1`, `+1` and `+5`. The author can
   change the count with them; at zero the records are deleted. The buttons disappear after two minutes
   without clicks. The emoji message stays, so `/redo` can count it again.
3. The bot edits its leaderboard message. If that message was deleted, the bot sends and pins a new one; after a
   temporary error it waits for the next update. If someone unpins the leaderboard, pin it again by hand or
   delete it. The leaderboard shows the count per user in each category for one calendar year, Kyiv time. The first
   update of a new year sends and pins a new message; the old one keeps its last counts and stays pinned.

On the first day of each month at 10:00, Kyiv time, `MonthlySummary` posts the top three of each category for the past
month and the biggest growth of one user in one category. If the bot is down at that time, it posts when it starts.
Render can stop the free service at any time (see [Known issues](#known-issues)), so the post can be late.

Any other text is ignored, although its author is still saved as a user.

| Command | What it does |
| --- | --- |
| `/start` | Shows the keyboard |
| `/help` | Lists the commands |
| `/rules` | Shows the club rules |
| `/stats` | Shows your counts for the current month, Kyiv time; `/stats 2026` for that year. Sent as a reply, shows the counts of that message's author |
| `/top` | The same for everyone in the chat: `/top` or `/top 2026` |
| `/add_category <emoji>` | Adds a category to this chat and refreshes the keyboard. For an existing category whose emoji falls apart, replaces it with the full one |
| `/delete_category <emoji>` | Hides a category; only its owner can. Its records are kept, and `/add_category` brings it back |
| `/cancel` | Sent as a reply to your own emoji message: deletes its records; the message stays |
| `/redo` | Sent as a reply to an emoji message that was not recorded: processes it again |

In groups Telegram sends `/start@BotName`. `CommandProcessor` removes this bot's name and ignores
commands meant for other bots.

## Architecture

.NET 10, ASP.NET Core, EF Core with PostgreSQL, Telegram.Bot 19.

| Project | Contents |
| --- | --- |
| `HabitTracker.Api` | Controllers, bot commands, localized messages, startup |
| `HabitTracker.Application` | `RecordService` (records, statistics), `TelegramUserService` |
| `HabitTracker.Infrastructure` | `ApplicationDbContext`, entities, repositories, unit of work, migrations |
| `HabitTracker.Domain` | Models, including the Telegram webhook payload (`HookUpdate.cs`) |
| `HabitTracker.Tests` | Automated tests, see [Tests](#tests) |

References go Api → Application → Infrastructure → Domain.

An update travels like this:

1. Telegram calls `POST /Bot/webHook` (`BotController`).
2. The controller puts the message in `MessageQueue` and answers. The queue processes messages one by one. It lives in
   memory, and a normal restart finishes it first. Commands and category emojis are also saved in `PendingMessages` before
   the answer, so a crash does not lose them (see [Messages after a crash](#messages-after-a-crash)).
3. `HookMessage.GetText()` takes the sticker, dice or text value and normalizes the emoji.
4. `CommandProcessor` runs the first `ICommand` whose `MatchesCommand` returns true.
5. If none matches, `DefaultCommand` treats the text as a category emoji with an optional number.

Button clicks arrive at the same webhook as `callback_query` and go to `CountButtons`, not to the queue. A
click changes the number in memory and shows it in a popup; two seconds after the last click the database
and the reply are updated once. The leaderboard waits two seconds in the same way (`Debouncer`).
Telegram allows about 20 messages a minute in a group; `RateLimitHandler` waits and repeats what it rejects.

If the webhook was registered with `allowed_updates` that leave it out, `WebhookUpdater` adds it at startup.

### Messages after a crash

`MessageQueue` saves a message before the webhook answers Telegram. If that fails, the webhook answers with an error and
Telegram sends the update again. The row is deleted after processing, also when processing failed and the chat got the
error message. At startup the rows that are left go first, oldest first.

- **Two instances.** During a deploy the old and the new instance run together. Each one locks the row while it processes
  the message (`PendingMessageRepository.TakeAsync`). The other one waits and then finds the row gone. PostgreSQL
  releases the lock when a killed app loses its connection.
- **Attempts.** They are counted before processing. After three, the message is deleted with an error in the log.
- **Repeated work.** After a crash between processing and deleting the row, the message is processed again. Emoji messages
  are safe, because `DefaultCommand` skips a message that already has records, but the "Зараховано!" reply can be missing.
  A command can answer twice.
- **Not covered.** An emoji sent before its `/add_category` was processed is not saved. If the old instance is killed
  during a deploy, or the database fails while a message is processed, its rows wait for the next start.

### Data

- `Categories`: an emoji that belongs to one chat, stored as it was sent. Devices send the same emoji with
  different invisible characters, so compare emojis only with `FindByIconAsync` or `Emoji.Normalize`.
  `OwnerId` is the user who added it. Never delete a row: the database would delete its records too. Set
  `IsDeleted` instead.
- `Records`: one count, linked to a user and a category; `⚽ 5` is five records with the same `MessageId`.
  `MessageId` is used to find duplicates and to change the count. The database counts the records for the leaderboard,
  `/stats`, `/top` and the monthly summary (`GetStatisticsByChatIdAsync`), and the bot loads only the totals. Of equal
  counts, the one with the earlier first record in the period goes first.
- `LeaderboardMessages`: the id of each chat's current leaderboard message and the year it shows.
- `MonthlySummaries`: the last month that each chat got a summary for, so that a restart does not repeat it.
- `PendingMessages`: commands and category emojis that are not processed yet; usually empty. `Content` is the message as
  JSON, only with the data that processing needs. Never store the chat's ordinary texts there, also not from a reply.
- `TelegramUsers`: id and username (the id is used when there is no username).

### HTTP endpoints

| Endpoint | Purpose |
| --- | --- |
| `POST /Bot/webHook` | Telegram webhook |
| `GET /Bot/SendMessage?message=` | Sends a short message to a hardcoded chat |
| `POST /Bot/SendMessage` | The same for a long text: the body is the message (`text/plain`, up to 4096 characters). `?test=true` sends it to the test chat |
| `GET` or `HEAD /Bot` | Health check |
| `POST /api/Notifications` | Body `{ "message": "..." }`; sends to a hardcoded chat through the second bot, "Zvychajna" |
| `/swagger` | Swagger UI, enabled in every environment |

No endpoint has authentication.

## Running locally

You need the .NET 10 SDK, PostgreSQL and a bot token from @BotFather.

Create `HabitTracker.Api/appsettings.json`. It is git-ignored; never commit it.

```json
{
  "ConnectionStrings": {
    "Postgres": "Host=localhost;Database=habittracker;Username=<user>;Password=<password>"
  },
  "TelegramToken": "<main bot token>",
  "ZvychajnaTelegramToken": "<second bot token, only for /api/Notifications>"
}
```

Environment variables work too: `ConnectionStrings__Postgres`, `TelegramToken`,
`ZvychajnaTelegramToken`.

```shell
dotnet run --project HabitTracker.Api --launch-profile http
```

The API listens on `http://localhost:5031`. **Pending migrations are applied at startup**, so check
which database the connection string points to.

The app does not register its webhook. Point the bot at a public HTTPS address once with Telegram's
[`setWebhook`](https://core.telegram.org/bots/api#setwebhook) method: `https://<host>/Bot/webHook`.

### Tests

```shell
dotnet test HabitTracker.sln
```

Docker must be running: the tests start a disposable PostgreSQL container and give every test its own database. They need
no settings and ignore `appsettings.json` and the environment variables.

- `Scenarios` starts the real app in memory, sends updates to `POST /Bot/webHook` and checks what reaches the chat and
  the database. `FakeTelegram` takes the place of the network under the Telegram client, so the real Telegram is never called.
- `Unit` checks logic that needs neither.

The app takes the time from `TimeProvider`, and a test moves it with `Bot.Clock`, so nothing waits for real minutes.
A test also fails if the bot logs an error that the test did not announce with `Bot.Errors.Expect`. A skipped test
describes a known bug.

### Docker

The .NET 10 image listens on port 8080 by default, although the Dockerfile says `EXPOSE 80`.
Put the settings in an env file outside the repository, because `.env` is not git-ignored.

```shell
docker build -t habittracker .
docker run -p 8080:8080 --env-file <path-to-env-file> habittracker
```

## Common changes

**Add a command:** add a constant to `Constants/Commands.cs`, implement `ICommand` in
`CommandActions/`, register it in `Program.cs`, add it to
`CommandMenuRegistrar` to show it in the menu, and add its texts to the resource files, including a line in
`HelpCommand`, which lists every command. Add a test to `HabitTracker.Tests/Scenarios`.

**Change a text:** edit `HabitTracker.Api/Resources/`. `Messages.uk.resx` is Ukrainian, the default
language; `Messages.en.resx` is English; `Messages.resx` is the fallback.

**Add a migration** (needs the `dotnet-ef` tool):

```shell
dotnet ef migrations add <Name> --project HabitTracker.Infrastructure --startup-project HabitTracker.Api
```

## Known issues

- A category whose name ends in a digit, such as `123`, cannot be counted with a number (`123 5`).
- If the bot stops within two seconds after a click on `-1`, `+1` or `+5`, the count is saved, but the reply changes to
  English ("Counted ×6"). An empty leaderboard updated at that moment gets an English text too. See the skipped test in `CountButtonsTests`.
- Render can stop the free service and not start it again. On 31 December 2026 the bot was down for 13 hours, although
  UptimeRobot sends `HEAD /Bot` every five minutes; it started when someone opened the address in a browser.
  The cause is not known. If this repeats, add a second monitor that sends `GET`, or move to a paid plan.
- After a crash a command can be answered twice, see [Messages after a crash](#messages-after-a-crash).
