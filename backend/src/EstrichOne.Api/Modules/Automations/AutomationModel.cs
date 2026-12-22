using System.Text.Json;
using EstrichOne.Api.Infrastructure.Persistence;
using EstrichOne.Api.Modules.Bauakten.Exports;
using EstrichOne.Api.Modules.Identity.Exports;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.ChangeTracking;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace EstrichOne.Api.Modules.Automations;

/// <summary>Auslöser einer Regel. Ereignisse stammen aus dem Protokoll der Bauakte, Zeitpunkte prüft der Server stündlich.</summary>
public enum AutomationTrigger
{
    BauakteCreated,
    StatusChanged,
    DefectCreated,
    AcceptanceCompleted,
    ConfirmationConfirmed,
    ConfirmationRejected,
    MaterialRequested,
    MeasurementFinalized,
    SubcontractorFeedback,
    MailFailed,

    /// <summary>So viele Tage vor dem geplanten Ausführungsbeginn.</summary>
    DaysBeforeStart,

    /// <summary>Seit so vielen Tagen im selben Status.</summary>
    DaysInStatus,

    /// <summary>Seit so vielen Tagen keine Änderung an der Bauakte.</summary>
    DaysWithoutChange,
}

public enum AutomationActionKind
{
    CreateTask,
    Notify,
    ChangeStatus,
    MailCustomer,
}

public enum AutomationOutcome
{
    Done,

    /// <summary>Bewusst nicht ausgeführt, z. B. automatische E-Mails ausgeschaltet.</summary>
    Skipped,
    Failed,
}

/// <summary>Eine Aktion; je Art sind nur die passenden Angaben gefüllt. Texte dürfen Platzhalter enthalten.</summary>
/// <param name="Title">Aufgabe: Titel; Benachrichtigung: Überschrift; E-Mail: Betreff.</param>
/// <param name="Text">Aufgabe: Beschreibung; Benachrichtigung und E-Mail: Text.</param>
/// <param name="ToResponsible">Aufgabe und Benachrichtigung: an die zuständige Person der Bauakte.</param>
/// <param name="UserId">Aufgabe und Benachrichtigung: an diese Person.</param>
/// <param name="RoleId">Benachrichtigung: an alle Personen dieser Rolle.</param>
/// <param name="DueInDays">Aufgabe: Frist in Tagen ab Ausführung.</param>
/// <param name="Phase">Statuswechsel: neuer Status (nur vorwärts).</param>
public sealed record AutomationAction(AutomationActionKind Kind, string? Title = null, string? Text = null, bool ToResponsible = false, Guid? UserId = null,
    Guid? RoleId = null, int? DueInDays = null, BauaktePhase? Phase = null);

/// <summary>Regel: Auslöser, Bedingung (Status der Bauakte) und bis zu fünf Aktionen. Neue Regeln sind ausgeschaltet.</summary>
public sealed class AutomationRule : IAuditedEntity
{
    public const int MaxActions = 5;

    public Guid Id { get; private set; }
    public string Name { get; private set; } = string.Empty;
    public bool Enabled { get; private set; }
    public AutomationTrigger Trigger { get; private set; }
    public int? Days { get; private set; }

    /// <summary>Nur Bauakten in diesem Status (beim Statuswechsel: der neue Status); leer = alle.</summary>
    public List<BauaktePhase> Phases { get; private set; } = [];
    public List<AutomationAction> Actions { get; private set; } = [];

    /// <summary>Eingeschaltet seit: Früheres wird nicht nachgeholt.</summary>
    public DateTimeOffset? ActiveSince { get; private set; }

    /// <summary>Ereignisse bis hierhin sind geprüft.</summary>
    public DateTimeOffset? CheckedUntil { get; private set; }

    /// <summary>Verantwortlich für die Regel; unter diesem Namen entstehen Aufgaben.</summary>
    public Guid UpdatedByUserId { get; private set; }
    public DateTimeOffset CreatedAt { get; set; }
    public DateTimeOffset UpdatedAt { get; set; }

    private AutomationRule()
    {
    }

    public AutomationRule(Guid id) => Id = id;

    public bool IsTimed => Trigger is AutomationTrigger.DaysBeforeStart or AutomationTrigger.DaysInStatus or AutomationTrigger.DaysWithoutChange;

    public void Update(string name, bool enabled, AutomationTrigger trigger, int? days, IEnumerable<BauaktePhase> phases, IEnumerable<AutomationAction> actions,
        Guid userId, DateTimeOffset now)
    {
        // Anderer Auslöser oder neu eingeschaltet: ab jetzt zählen, nichts Altes nachholen.
        if (enabled && (!Enabled || trigger != Trigger))
        {
            ActiveSince = now;
            CheckedUntil = now;
        }
        else if (!enabled)
        {
            ActiveSince = null;
            CheckedUntil = null;
        }

        Name = name.Trim();
        Enabled = enabled;
        Trigger = trigger;
        Days = IsTimed ? days : null;
        Phases = phases.Distinct().ToList();
        Actions = actions.ToList();
        UpdatedByUserId = userId;
    }

    public void Checked(DateTimeOffset until) => CheckedUntil = until;
}

/// <summary>Protokoll: eine Ausführung je Regel, Bauakte und Anlass (<see cref="Key"/> verhindert doppelte Ausführung).</summary>
public sealed class AutomationRun
{
    public Guid Id { get; private set; }
    public Guid RuleId { get; private set; }
    public Guid BauakteId { get; private set; }
    public string Key { get; private set; } = string.Empty;
    public DateTimeOffset At { get; private set; }
    public AutomationOutcome Outcome { get; private set; }
    public string Message { get; private set; } = string.Empty;

    private AutomationRun()
    {
    }

    /// <summary>Vor der Ausführung gespeichert: Bricht der Server dabei ab, wird nichts wiederholt, das Protokoll zeigt die Unterbrechung.</summary>
    public AutomationRun(Guid ruleId, Guid bauakteId, string key, DateTimeOffset at)
    {
        Id = Guid.CreateVersion7(at);
        RuleId = ruleId;
        BauakteId = bauakteId;
        Key = key;
        At = at;
        Outcome = AutomationOutcome.Failed;
        Message = "Unterbrochen";
    }

    public void Finish(AutomationOutcome outcome, string message)
    {
        Outcome = outcome;
        Message = message.Length > 1000 ? message[..1000] : message;
    }
}

internal sealed class AutomationRuleConfiguration : IEntityTypeConfiguration<AutomationRule>
{
    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web) { Converters = { new System.Text.Json.Serialization.JsonStringEnumConverter(JsonNamingPolicy.CamelCase) } };

    public void Configure(EntityTypeBuilder<AutomationRule> builder)
    {
        builder.ToTable("automation_rules");
        builder.Property(r => r.Id).ValueGeneratedNever();
        builder.Property(r => r.Name).HasMaxLength(100);
        builder.Property(r => r.Trigger).HasConversion<string>().HasMaxLength(40);
        builder.Ignore(r => r.IsTimed);
        builder.Property(r => r.Phases).HasColumnType("jsonb").HasConversion(v => JsonSerializer.Serialize(v, Json), v => JsonSerializer.Deserialize<List<BauaktePhase>>(v, Json)!,
            Comparer<BauaktePhase>());
        builder.Property(r => r.Actions).HasColumnType("jsonb").HasConversion(v => JsonSerializer.Serialize(v, Json), v => JsonSerializer.Deserialize<List<AutomationAction>>(v, Json)!,
            Comparer<AutomationAction>());
        builder.HasOne<User>().WithMany().HasForeignKey(r => r.UpdatedByUserId).OnDelete(DeleteBehavior.Restrict);
    }

    private static ValueComparer<List<T>> Comparer<T>() =>
        new((a, b) => a!.SequenceEqual(b!), v => v.Aggregate(0, (hash, item) => HashCode.Combine(hash, item)), v => v.ToList());
}

internal sealed class AutomationRunConfiguration : IEntityTypeConfiguration<AutomationRun>
{
    public void Configure(EntityTypeBuilder<AutomationRun> builder)
    {
        builder.ToTable("automation_runs");
        builder.Property(r => r.Id).ValueGeneratedNever();
        builder.Property(r => r.Key).HasMaxLength(120);
        builder.Property(r => r.Outcome).HasConversion<string>().HasMaxLength(20);
        builder.Property(r => r.Message).HasMaxLength(1000);
        builder.HasOne<AutomationRule>().WithMany().HasForeignKey(r => r.RuleId).OnDelete(DeleteBehavior.Cascade);
        builder.HasOne<Bauakte>().WithMany().HasForeignKey(r => r.BauakteId).OnDelete(DeleteBehavior.Cascade);
        builder.HasIndex(r => new { r.RuleId, r.BauakteId, r.Key }).IsUnique();
        builder.HasIndex(r => r.At);
    }
}
