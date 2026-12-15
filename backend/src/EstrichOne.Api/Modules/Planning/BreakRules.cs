namespace EstrichOne.Api.Modules.Planning;

/// <summary>Anwesenheit eines Tages: erster Beginn, letztes Ende, Pause und Arbeitszeit in Minuten.</summary>
internal readonly record struct BreakResult(TimeOnly Begin, TimeOnly End, int BreakMinutes, int WorkMinutes);

/// <summary>
/// Ruhepausen nach § 4 Arbeitszeitgesetz für die Planung: bei einer Arbeitszeit von mehr als sechs bis neun Stunden mindestens 30 Minuten,
/// bei mehr als neun Stunden mindestens 45 Minuten, bis sechs Stunden keine. Maßgeblich ist die Arbeitszeit, nicht die Anwesenheit: die
/// Pause verkürzt die Arbeitszeit, deshalb wird die kleinste Pause gesucht, mit der die Arbeitszeit die Grenze einhält (Anwesenheit 06:00 bis
/// 12:30 ergibt 0:30 Pause und 6:00 Stunden, 06:00 bis 15:45 ergibt 0:45 und 9:00). Pausen bestehen aus Abschnitten von mindestens
/// 15 Minuten; Lücken zwischen Einsätzen ab 15 Minuten zählen als Pause und werden angerechnet, kürzere Lücken zählen als Arbeitszeit.
/// Die Pause ist das Maximum aus den angerechneten Lücken und der gesetzlichen Mindestpause, die Arbeitszeit Ende minus Beginn minus Pause.
/// </summary>
internal static class BreakRules
{
    /// <summary>Arbeitszeit in Minuten, ab deren Überschreiten 30 Minuten Pause nötig sind.</summary>
    public const int ShortLimit = 6 * 60;

    /// <summary>Arbeitszeit in Minuten, ab deren Überschreiten 45 Minuten Pause nötig sind.</summary>
    public const int LongLimit = 9 * 60;

    public const int ShortBreak = 30;
    public const int LongBreak = 45;

    /// <summary>Kürzester Pausenabschnitt in Minuten.</summary>
    public const int MinimumBlock = 15;

    /// <summary>Gesetzliche Mindestpause für eine Arbeitszeit in Minuten.</summary>
    public static int Required(int workMinutes) => workMinutes > LongLimit ? LongBreak : workMinutes > ShortLimit ? ShortBreak : 0;

    /// <summary>
    /// Pause in Minuten für eine Anwesenheit (Ende minus Beginn) mit bereits angerechneten Lücken: die kleinste Pause ab den Lücken, die
    /// entweder 0 oder mindestens 15 Minuten lang ist und mit der die verbleibende Arbeitszeit keine längere Pause verlangt.
    /// </summary>
    public static int Break(int presenceMinutes, int creditedGapMinutes = 0)
    {
        var presence = Math.Max(0, presenceMinutes);
        var pause = Math.Clamp(creditedGapMinutes, 0, presence);
        while (pause < presence)
        {
            if (pause is > 0 and < MinimumBlock)
            {
                pause = Math.Min(MinimumBlock, presence);
                continue;
            }

            if (pause >= Required(presence - pause))
            {
                break;
            }

            pause++;
        }

        return pause;
    }

    /// <summary>Summe der Lücken ab 15 Minuten zwischen den (ggf. überlappenden) Zeiträumen eines Tages.</summary>
    public static int CreditedGaps(IEnumerable<(TimeOnly From, TimeOnly To)> spans)
    {
        var gaps = 0;
        TimeOnly? cursor = null;
        foreach (var (from, to) in spans.OrderBy(s => s.From))
        {
            if (cursor is { } end && from > end && (int)(from - end).TotalMinutes >= MinimumBlock)
            {
                gaps += (int)(from - end).TotalMinutes;
            }

            if (cursor is null || to > cursor)
            {
                cursor = to;
            }
        }

        return gaps;
    }

    /// <summary>Beginn, Ende, Pause und Arbeitszeit eines Tages aus seinen Einsätzen (ohne Einsätze null).</summary>
    public static BreakResult? Calculate(IReadOnlyCollection<(TimeOnly From, TimeOnly To)> spans)
    {
        if (spans.Count == 0)
        {
            return null;
        }

        var begin = spans.Min(s => s.From);
        var end = spans.Max(s => s.To);
        var presence = end > begin ? (int)(end - begin).TotalMinutes : 0;

        var pause = Break(presence, CreditedGaps(spans));
        return new(begin, end, pause, presence - pause);
    }
}
