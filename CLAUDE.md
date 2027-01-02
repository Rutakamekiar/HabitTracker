# HabitTracker

@README.md

## Working in this repository

- Check a change with `dotnet build HabitTracker.sln` and `dotnet test HabitTracker.sln`. The tests need a running
  Docker, but no settings: they never use the real Telegram or the configured database.
- Do not run the app without checking the connection string: startup applies migrations to that database.
- Never print or commit `HabitTracker.Api/appsettings.json`; it holds the bot tokens.
- Keep all three `Messages*.resx` files in step when adding or renaming a key. The crude humour in the
  Ukrainian texts is intentional.
- Store and show emojis as sent (`GetOriginalText()`); compare them only through `Emoji.Normalize` on both sides.
- Update `README.md` when commands, endpoints, settings or the data model change.
- Never push directly to `main`. Work on a branch, push the branch, and merge it through a pull request.
