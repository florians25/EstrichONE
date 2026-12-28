using System.Security.Cryptography;
using EstrichOne.Api.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace EstrichOne.Api.Modules.Planning;

/// <summary>
/// Standard-Arbeitsplan einer Person: wiederkehrende Einplanung auf einen internen Bereich, z. B. „montags und mittwochs von 09:00 bis
/// 15:00 Uhr in VERW“. Die Regel erzeugt keine gespeicherten Einträge: Planung, Cockpit, Druckpläne und Apps lösen sie beim Lesen in
/// Einträge auf (<see cref="StandardPlan.Expand"/>). Abwesenheiten, Feiertage, ein Einsatz auf einer Baustelle, eine eigene Einplanung zur
/// selben Zeit und Ausnahmen (<see cref="StandardPlanSkip"/>) unterdrücken den Eintrag an dem Tag.
/// </summary>
public sealed class StandardPlanRule : IVersionedEntity
{
    /// <summary>Alle Wochentage (Montag = Bit 0 bis Sonntag = Bit 6).</summary>
    public const int AllDays = 0b111_1111;

    public Guid Id { get; private set; }
    public Guid UserId { get; private set; }
    public Guid AreaId { get; private set; }

    /// <summary>Wochentage als Bitmaske: Montag = 1, Dienstag = 2, Mittwoch = 4 … Sonntag = 64.</summary>
    public int Weekdays { get; private set; }

    /// <summary>Beginn; leer = ganztägig.</summary>
    public TimeOnly? StartTime { get; private set; }
    public TimeOnly? EndTime { get; private set; }

    /// <summary>Gültig ab (leer = unbegrenzt).</summary>
    public DateOnly? ValidFrom { get; private set; }

    /// <summary>Gültig bis einschließlich (leer = unbegrenzt); „Regel beenden“ setzt den Vortag.</summary>
    public DateOnly? ValidTo { get; private set; }
    public string? Notes { get; private set; }

    public long Version { get; set; }
    public DateTimeOffset CreatedAt { get; set; }
    public DateTimeOffset UpdatedAt { get; set; }

    private StandardPlanRule()
    {
    }

    public static StandardPlanRule Create(Guid id, Guid userId) => new() { Id = id, UserId = userId };

    public void Update(Guid areaId, int weekdays, TimeOnly? startTime, TimeOnly? endTime, DateOnly? validFrom, DateOnly? validTo, string? notes)
    {
        if ((weekdays & AllDays) == 0)
        {
            throw new ArgumentException("Bitte mindestens einen Wochentag wählen.", nameof(weekdays));
        }

        if (startTime is null && endTime is not null)
        {
            throw new ArgumentException("Ein Ende braucht einen Beginn (ohne Uhrzeit gilt der ganze Tag).", nameof(endTime));
        }

        if (startTime is { } start && endTime is { } end && end <= start)
        {
            throw new ArgumentException("Das Ende muss nach dem Beginn liegen.", nameof(endTime));
        }

        if (validFrom is { } from && validTo is { } to && to < from)
        {
            throw new ArgumentException("„Gültig bis“ darf nicht vor „Gültig ab“ liegen.", nameof(validTo));
        }

        AreaId = areaId;
        Weekdays = weekdays & AllDays;
        StartTime = startTime;
        EndTime = endTime;
        ValidFrom = validFrom;
        ValidTo = validTo;
        Notes = PlanningText.Optional(notes, 500);
    }

    /// <summary>Regel ab einem Tag beenden (gilt bis zum Vortag).</summary>
    public void EndBefore(DateOnly day) => ValidTo = day.AddDays(-1);

    /// <summary>Gilt die Regel an diesem Tag (Wochentag und Gültigkeit)?</summary>
    public bool AppliesTo(DateOnly day) =>
        (ValidFrom is null || day >= ValidFrom) && (ValidTo is null || day <= ValidTo) && (Weekdays & StandardPlan.Bit(day.DayOfWeek)) != 0;

    /// <summary>Endet die Regel durch „Regel beenden“ vor dem Beginn, gilt sie nie.</summary>
    public bool IsEmpty => ValidFrom is { } from && ValidTo is { } to && to < from;
}

/// <summary>Ausnahme: an diesem Tag gilt die Regel nicht (Entplanen „Nur dieser Tag“ oder Ändern des Eintrags).</summary>
public sealed class StandardPlanSkip : IVersionedEntity
{
    public Guid Id { get; private set; }
    public Guid RuleId { get; private set; }
    public DateOnly Day { get; private set; }

    public long Version { get; set; }
    public DateTimeOffset CreatedAt { get; set; }
    public DateTimeOffset UpdatedAt { get; set; }

    private StandardPlanSkip()
    {
    }

    public static StandardPlanSkip Create(Guid ruleId, DateOnly day) => new() { Id = Guid.CreateVersion7(), RuleId = ruleId, Day = day };
}

/// <summary>Auflösen der Standard-Arbeitspläne in Einträge eines Zeitraums (beim Lesen, nichts wird gespeichert).</summary>
public static class StandardPlan
{
    public static int Bit(DayOfWeek day) => 1 << (((int)day + 6) % 7);

    /// <summary>
    /// Feste ID des Eintrags einer Regel an einem Tag: zwölf Bytes aus der Regel, vier Bytes Tag. Löschen oder Ändern über
    /// <c>/planning/internal/{id}</c> erkennt daran den Standardeintrag (Apps brauchen dafür nichts Besonderes).
    /// </summary>
    public static Guid VirtualId(Guid ruleId, DateOnly day)
    {
        var bytes = new byte[16];
        SHA256.HashData(ruleId.ToByteArray()).AsSpan(0, 12).CopyTo(bytes);
        BitConverter.TryWriteBytes(bytes.AsSpan(12), day.DayNumber);
        return new Guid(bytes);
    }

    /// <summary>Regel und Tag zu einer ID aus <see cref="VirtualId"/>; null, wenn keine Regel passt.</summary>
    public static (StandardPlanRule Rule, DateOnly Day)? Resolve(Guid id, IEnumerable<StandardPlanRule> rules)
    {
        var bytes = id.ToByteArray();
        var dayNumber = BitConverter.ToInt32(bytes, 12);
        if (dayNumber < DateOnly.MinValue.DayNumber || dayNumber > DateOnly.MaxValue.DayNumber)
        {
            return null;
        }

        var day = DateOnly.FromDayNumber(dayNumber);
        foreach (var rule in rules)
        {
            if (VirtualId(rule.Id, day) == id)
            {
                return (rule, day);
            }
        }

        return null;
    }

    /// <summary>Vorrang vor dem Standardeintrag einer Person an einem Tag.</summary>
    /// <param name="Absent">Abwesend (Urlaub, krank, Schule …; auch halbe Tage).</param>
    /// <param name="OnSite">Auf einer Baustelle eingeplant (der Tag gilt dann als Ausnahme).</param>
    /// <param name="Internal">Eigene Einplanungen auf interne Bereiche (Zeitraum) an dem Tag.</param>
    public sealed record DayFacts(bool Absent, bool OnSite, IReadOnlyList<(TimeOnly From, TimeOnly To)> Internal);

    /// <summary>
    /// Einträge der Regeln im Zeitraum. Vorrang haben Ausnahmen, Feiertage, Abwesenheiten, Baustellen und eigene Einplanungen zur selben
    /// Zeit. Überschneiden sich zwei Regeln einer Person im selben Bereich, gilt die zuletzt geänderte. Je Regel und Tag ein Eintrag mit der
    /// Person (<see cref="VirtualId"/>).
    /// </summary>
    public static List<(InternalAssignment Entry, Guid RuleId)> Expand(IEnumerable<StandardPlanRule> rules, IEnumerable<StandardPlanSkip> skips,
        DateOnly from, DateOnly to, IReadOnlySet<DateOnly> holidays, Func<Guid, DateOnly, DayFacts> facts)
    {
        var skipped = skips.Select(s => (s.RuleId, s.Day)).ToHashSet();
        var result = new List<(InternalAssignment, Guid)>();
        var taken = new Dictionary<(Guid User, Guid Area, DateOnly Day), List<(TimeOnly From, TimeOnly To)>>();
        foreach (var rule in rules.Where(r => !r.IsEmpty).OrderByDescending(r => r.UpdatedAt).ThenByDescending(r => r.Id))
        {
            var start = rule.ValidFrom is { } vf && vf > from ? vf : from;
            var end = rule.ValidTo is { } vt && vt < to ? vt : to;
            for (var day = start; day <= end; day = day.AddDays(1))
            {
                if (!rule.AppliesTo(day) || holidays.Contains(day) || skipped.Contains((rule.Id, day)))
                {
                    continue;
                }

                var f = facts(rule.UserId, day);
                var span = rule.StartTime is { } s ? (s, rule.EndTime ?? TimeOnly.MaxValue) : (TimeOnly.MinValue, TimeOnly.MaxValue);
                if (f.Absent || f.OnSite || f.Internal.Any(i => PlanningService.SpansOverlap(i, span)))
                {
                    continue;
                }

                var key = (rule.UserId, rule.AreaId, day);
                if (!taken.TryGetValue(key, out var spans))
                {
                    taken[key] = spans = [];
                }

                if (spans.Any(other => PlanningService.SpansOverlap(other, span)))
                {
                    continue;
                }

                spans.Add(span);
                var entry = InternalAssignment.Create(VirtualId(rule.Id, day));
                entry.Update(rule.AreaId, day, rule.StartTime, rule.EndTime, [rule.UserId], rule.Notes);
                result.Add((entry, rule.Id));
            }
        }

        return result;
    }
}

/// <summary>Regel des Standard-Arbeitsplans für Pflege und Anzeige.</summary>
/// <param name="Weekdays">Bitmaske (Montag = 1 … Sonntag = 64).</param>
public sealed record StandardPlanRuleView(
    Guid Id, Guid UserId, string UserName, Guid AreaId, string AreaCode, string AreaName, string? AreaColor, int Weekdays, TimeOnly? StartTime,
    TimeOnly? EndTime, DateOnly? ValidFrom, DateOnly? ValidTo, string? Notes, string Summary, long Version);

internal sealed class StandardPlanRuleConfiguration : IEntityTypeConfiguration<StandardPlanRule>
{
    public void Configure(EntityTypeBuilder<StandardPlanRule> builder)
    {
        builder.ToTable("standard_plan_rules", table =>
        {
            table.HasCheckConstraint("ck_standard_plan_rules_end", "end_time IS NULL OR start_time IS NOT NULL");
            table.HasCheckConstraint("ck_standard_plan_rules_weekdays", "weekdays BETWEEN 1 AND 127");
        });
        builder.ConfigureVersioned();
        builder.Property(r => r.Id).ValueGeneratedNever();
        builder.Property(r => r.Notes).HasMaxLength(500);
        builder.HasOne<InternalArea>().WithMany().HasForeignKey(r => r.AreaId).OnDelete(DeleteBehavior.Restrict);
        builder.HasIndex(r => r.UserId);
    }
}

internal sealed class StandardPlanSkipConfiguration : IEntityTypeConfiguration<StandardPlanSkip>
{
    public void Configure(EntityTypeBuilder<StandardPlanSkip> builder)
    {
        builder.ToTable("standard_plan_skips");
        builder.ConfigureVersioned();
        builder.Property(s => s.Id).ValueGeneratedNever();
        builder.HasOne<StandardPlanRule>().WithMany().HasForeignKey(s => s.RuleId).OnDelete(DeleteBehavior.Cascade);
        builder.HasIndex(s => new { s.RuleId, s.Day }).IsUnique();
    }
}
