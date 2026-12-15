namespace EstrichOne.Api.Modules.Planning;

/// <summary>Einstellungen des Kalenders (<c>EstrichOne:Calendar</c>).</summary>
public sealed class CalendarOptions
{
    public const string SectionName = "EstrichOne:Calendar";

    /// <summary>Erinnerungen als Push (Tests schalten den Hintergrunddienst ab und stoßen Läufe selbst an).</summary>
    public bool ReminderWorker { get; set; } = true;

    /// <summary>
    /// Import über eine Adresse: auch Server im eigenen Netz (localhost, private Adressen) abrufen. Ab Werk aus, damit die
    /// Funktion nicht zum Abtasten interner Dienste taugt; nur für Tests und abgeschottete Installationen.
    /// </summary>
    public bool ImportAllowPrivateNetworks { get; set; }

    /// <summary>Abonnement: Termine ab so vielen Monaten in der Vergangenheit.</summary>
    public int FeedMonthsBack { get; set; } = 3;

    /// <summary>Abonnement: Termine bis so viele Monate in der Zukunft.</summary>
    public int FeedMonthsAhead { get; set; } = 12;

    /// <summary>Abonnement: Abrufe je Adresse und Minute (Kalender-Apps fragen meist stündlich).</summary>
    public int FeedRequestsPerMinute { get; set; } = 30;
}
