using System.Globalization;
using Microsoft.Extensions.Time.Testing;

namespace EstrichOne.Api.Tests.Support;

/// <summary>
/// Feste Tageszeit für Tests, deren Ablauf von der Uhrzeit abhängt (z. B. der nächtliche Lexware-Abgleich um 02:30
/// Europe/Berlin). Die Testuhr startet mit der echten Zeit und lässt sich nur vorstellen.
/// </summary>
public static class ClockExtensions
{
    /// <summary>Uhr auf das nächste Vorkommen der Uhrzeit (UTC) vorstellen; steht sie genau darauf, bleibt sie stehen.</summary>
    public static DateTimeOffset AdvanceToUtc(this FakeTimeProvider clock, TimeOnly utc)
    {
        var now = clock.GetUtcNow();
        var target = new DateTimeOffset(DateOnly.FromDateTime(now.UtcDateTime).ToDateTime(utc, DateTimeKind.Utc));
        if (target < now)
        {
            target = target.AddDays(1);
        }

        clock.Advance(target - now);
        return target;
    }

    /// <summary>„HH:mm“ als Uhrzeit (für InlineData).</summary>
    public static TimeOnly Utc(string text) => TimeOnly.ParseExact(text, "HH:mm", CultureInfo.InvariantCulture);
}
