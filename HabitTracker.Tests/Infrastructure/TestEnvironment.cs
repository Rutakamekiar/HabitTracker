using System.Globalization;
using System.Net;
using System.Runtime.CompilerServices;

namespace HabitTracker.Tests.Infrastructure;

internal static class TestEnvironment
{
    [ModuleInitializer]
    internal static void Prepare()
    {
        // The bot talks to FakeTelegram. If new code creates its own client for the real Telegram, it gets a closed local port
        HttpClient.DefaultProxy = new WebProxy("http://127.0.0.1:1", BypassOnLocal: true);

        // The Docker image has no language, and the results must not depend on the language of this computer
        CultureInfo.DefaultThreadCurrentCulture = CultureInfo.InvariantCulture;
        CultureInfo.DefaultThreadCurrentUICulture = CultureInfo.InvariantCulture;
    }
}
