using System.Data.Common;
using Microsoft.EntityFrameworkCore.Diagnostics;

namespace HabitTracker.Tests.Infrastructure;

/// <summary>Remembers how many rows the bot read from the database with its largest query.</summary>
public sealed class ReadCounter : DbCommandInterceptor
{
    private int _largest;

    /// <summary>The attempt to read after the last row counts too.</summary>
    public int Largest => _largest;

    public override InterceptionResult DataReaderDisposing(DbCommand command, DataReaderDisposingEventData eventData, InterceptionResult result)
    {
        int largest;
        while (eventData.ReadCount > (largest = _largest))
        {
            Interlocked.CompareExchange(ref _largest, eventData.ReadCount, largest);
        }

        return result;
    }
}
