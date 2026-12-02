using EstrichOne.Api.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace EstrichOne.Api.Modules.Fuel;

public enum FuelType
{
    Diesel,
    Petrol,
    AdBlue,
    Other,
}

/// <summary>Wie bezahlt wurde: Tankkarte, Firmenkarte (Kreditkarte des Betriebs) oder privat ausgelegt (Erstattung).</summary>
public enum FuelPaymentMethod
{
    FuelCard,
    CompanyCard,
    Private,
}

/// <summary>Art einer Position auf dem Beleg: Kraftstoff, AdBlue, Fahrzeugwäsche oder Sonstiges.</summary>
public enum FuelItemKind
{
    Diesel,
    Petrol,
    AdBlue,

    /// <summary>Fahrzeugwäsche (ohne Liter).</summary>
    CarWash,
    Other,
}

/// <summary>Wofür getankt wurde: in den Tank des Fahrzeugs oder in Kanister (z. B. für Estrichpumpe, Kompressor, Maschinen).</summary>
public enum FuelItemUse
{
    Vehicle,
    Canister,
}

/// <summary>
/// Position eines Tankbelegs. Auf einem Beleg stehen oft mehrere Vorgänge: der Tank des Firmenwagens und zusätzlich Kanister
/// für Pumpe oder Maschine, AdBlue oder eine Wäsche. Der Literpreis wird berechnet; der Preis laut Beleg kann zur Kontrolle
/// erfasst werden.
/// </summary>
public sealed class FuelReceiptItem
{
    public const int MaxNoteLength = 200;

    public int Position { get; private set; }
    public FuelItemKind Kind { get; private set; }
    public FuelItemUse Use { get; private set; }

    /// <summary>Menge in Litern; bei Wäsche leer, bei übernommenen Altdaten gelegentlich unbekannt.</summary>
    public decimal? Liters { get; private set; }

    /// <summary>Betrag brutto in Euro.</summary>
    public decimal Amount { get; private set; }

    /// <summary>Literpreis laut Beleg bzw. Zapfsäule (optional, zur Plausibilitätsprüfung).</summary>
    public decimal? StatedPricePerLiter { get; private set; }
    public string? Note { get; private set; }

    private FuelReceiptItem()
    {
    }

    internal static FuelReceiptItem Create(int position, FuelReceiptItemInput input)
    {
        var item = new FuelReceiptItem { Position = position };
        item.Set(input);
        return item;
    }

    internal void Set(FuelReceiptItemInput input)
    {
        var label = $"Position {Position}: ";
        if (input.Amount is <= 0 or > 50_000)
        {
            throw new ArgumentException(label + "Bitte den Betrag brutto angeben (größer als 0).", nameof(input));
        }

        if (input.Kind == FuelItemKind.CarWash && input.Liters is not null)
        {
            throw new ArgumentException(label + "Bei einer Wäsche gibt es keine Liter.", nameof(input));
        }

        if (input.Liters is { } liters && liters is <= 0 or > 5000)
        {
            throw new ArgumentException(label + "Die Menge muss zwischen 0 und 5 000 Litern liegen.", nameof(input));
        }

        if (input.StatedPricePerLiter is { } price && (price is <= 0 or > 20 || input.Kind == FuelItemKind.CarWash))
        {
            throw new ArgumentException(label + "Der Literpreis laut Beleg ist nicht plausibel.", nameof(input));
        }

        var note = input.Note?.Trim();
        if (note is { Length: > MaxNoteLength })
        {
            throw new ArgumentException(label + $"Die Notiz darf höchstens {MaxNoteLength} Zeichen haben.", nameof(input));
        }

        Kind = input.Kind;
        Use = input.Kind is FuelItemKind.CarWash ? FuelItemUse.Vehicle : input.Use;
        Liters = input.Liters is { } l ? Math.Round(l, 2) : null;
        Amount = Math.Round(input.Amount, 2);
        StatedPricePerLiter = input.StatedPricePerLiter is { } p ? Math.Round(p, 3) : null;
        Note = string.IsNullOrEmpty(note) ? null : note;
    }

    /// <summary>Kraftstoff für einen Motor (Diesel, Benzin, Sonstiges mit Litern), nicht AdBlue und keine Wäsche.</summary>
    public bool IsFuel => Kind is FuelItemKind.Diesel or FuelItemKind.Petrol || (Kind == FuelItemKind.Other && Liters is not null);

    /// <summary>Berechneter Literpreis (drei Stellen, wie an der Zapfsäule).</summary>
    public decimal? PricePerLiter => Liters is > 0 ? Math.Round(Amount / Liters.Value, 3) : null;
}

/// <summary>Eingabe einer Position.</summary>
public sealed record FuelReceiptItemInput(FuelItemKind Kind, FuelItemUse Use, decimal? Liters, decimal Amount, decimal? StatedPricePerLiter = null,
    string? Note = null);

public enum FuelReceiptStatus
{
    /// <summary>Erfasst, noch nicht geprüft.</summary>
    New,

    /// <summary>Geprüft und freigegeben.</summary>
    Checked,

    /// <summary>Erstattet (privat ausgelegt) bzw. gebucht (Tank- oder Firmenkarte).</summary>
    Settled,

    /// <summary>Abgelehnt (mit Begründung); der Erfasser kann korrigieren.</summary>
    Rejected,
}

/// <summary>
/// Tankbeleg: in der App fotografiert und erfasst (offline über die Sync-Warteschlange) oder im Büro nachgetragen,
/// dann geprüft, freigegeben und erstattet bzw. gebucht. Die Belegnummer kommt aus dem Nummernkreis „Tankbelege“.
/// Gelöscht wird nur weich (Nachvollziehbarkeit); erstattete bzw. gebuchte Belege sind unveränderlich.
/// </summary>
public sealed class FuelReceipt : IVersionedEntity, ISoftDeletable
{
    public const int MaxStationLength = 200;
    public const int MaxNotesLength = 1000;
    public const int MaxItems = 10;

    public Guid Id { get; private set; }
    public string Number { get; private set; } = string.Empty;
    /// <summary>Fahrzeug aus „Geräte &amp; Fahrzeuge“; leer, wenn der Betrieb keine Fahrzeuge pflegt oder es nicht bekannt ist (z. B. Übernahme aus Excel).</summary>
    public Guid? VehicleId { get; private set; }

    /// <summary>Wer getankt hat (Erfasser; im Büro nachgetragen: die gewählte Person).</summary>
    public Guid UserId { get; private set; }
    public Guid CreatedByUserId { get; private set; }
    public DateOnly Date { get; private set; }

    /// <summary>Uhrzeit laut Beleg (optional).</summary>
    public TimeOnly? Time { get; private set; }
    public int? OdometerKm { get; private set; }
    /// <summary>Summe der Liter aller Positionen (Anzeige in älteren Apps).</summary>
    public decimal Liters { get; private set; }

    /// <summary>Summe brutto aller Positionen in Euro.</summary>
    public decimal AmountGross { get; private set; }

    /// <summary>Kraftstoff der ersten Kraftstoffposition (Anzeige in älteren Apps); ohne Kraftstoff „Sonstiges“.</summary>
    public FuelType FuelType { get; private set; }
    public FuelPaymentMethod PaymentMethod { get; private set; }
    public string? Station { get; private set; }
    public string? Notes { get; private set; }

    /// <summary>Belegfoto (Datei ohne Bauakte, eingeordnet als Tankbeleg für die Archivregel).</summary>
    public Guid? ImageFileId { get; private set; }
    public FuelReceiptStatus Status { get; private set; } = FuelReceiptStatus.New;
    public string? RejectionReason { get; private set; }
    public Guid? CheckedByUserId { get; private set; }
    public DateTimeOffset? CheckedAt { get; private set; }
    public Guid? SettledByUserId { get; private set; }
    public DateTimeOffset? SettledAt { get; private set; }

    /// <summary>Herkunft: ios, android, web oder import (Übernahme aus einer Excel-Tankliste).</summary>
    public string Source { get; private set; } = "web";

    /// <summary>Kennung der übernommenen Excel-Zeile: Ein erneuter Import derselben Liste legt nichts doppelt an.</summary>
    public string? ImportKey { get; private set; }

    /// <summary>Positionen des Belegs (mindestens eine).</summary>
    public List<FuelReceiptItem> Items { get; private set; } = [];

    public long Version { get; set; }
    public DateTimeOffset CreatedAt { get; set; }
    public DateTimeOffset UpdatedAt { get; set; }
    public DateTimeOffset? DeletedAt { get; private set; }

    private FuelReceipt()
    {
    }

    public static FuelReceipt Create(Guid id, string number, Guid userId, Guid createdByUserId, string source, string? importKey = null) => new()
    {
        Id = id, Number = number, UserId = userId, CreatedByUserId = createdByUserId,
        Source = source is "ios" or "android" or "import" ? source : "web",
        ImportKey = source == "import" ? importKey : null,
    };

    public bool IsFinal => Status == FuelReceiptStatus.Settled;

    /// <summary>Angaben setzen; eine Korrektur nach der Ablehnung legt den Beleg wieder zur Prüfung vor.</summary>
    public void Update(Guid? vehicleId, DateOnly date, TimeOnly? time, int? odometerKm, IReadOnlyList<FuelReceiptItemInput> items,
        FuelPaymentMethod paymentMethod, string? station, string? notes, Guid? imageFileId, DateOnly today)
    {
        if (IsFinal)
        {
            throw new InvalidOperationException("Erstattete bzw. gebuchte Tankbelege können nicht mehr geändert werden.");
        }

        if (vehicleId == Guid.Empty)
        {
            vehicleId = null;
        }

        if (date > today.AddDays(1) || date < today.AddYears(-3))
        {
            throw new ArgumentException("Das Datum des Belegs ist nicht plausibel.", nameof(date));
        }

        if (odometerKm is < 0 or > 5_000_000)
        {
            throw new ArgumentException("Der Kilometerstand muss zwischen 0 und 5 000 000 liegen.", nameof(odometerKm));
        }

        if (items.Count == 0)
        {
            throw new ArgumentException("Bitte mindestens eine Position mit Betrag angeben.", nameof(items));
        }

        if (items.Count > MaxItems)
        {
            throw new ArgumentException($"Höchstens {MaxItems} Positionen je Beleg.", nameof(items));
        }

        // Erst alle Positionen prüfen, dann übernehmen (bei einem Fehler bleibt der Beleg unverändert).
        var prepared = items.Select((input, index) => FuelReceiptItem.Create(index + 1, input)).ToList();
        if (prepared.Sum(i => i.Amount) > 50_000)
        {
            throw new ArgumentException("Die Summe des Belegs ist nicht plausibel (höchstens 50 000 €).", nameof(items));
        }

        for (var index = 0; index < prepared.Count; index++)
        {
            if (index < Items.Count)
            {
                Items[index].Set(items[index]);
            }
            else
            {
                Items.Add(prepared[index]);
            }
        }

        if (Items.Count > prepared.Count)
        {
            Items.RemoveRange(prepared.Count, Items.Count - prepared.Count);
        }

        VehicleId = vehicleId;
        Date = date;
        Time = time is { } t ? new TimeOnly(t.Hour, t.Minute) : null;
        OdometerKm = odometerKm;
        Liters = Items.Sum(i => i.Liters ?? 0);
        AmountGross = Items.Sum(i => i.Amount);
        FuelType = Items.Select(i => i.Kind switch
        {
            FuelItemKind.Diesel => (FuelType?)FuelType.Diesel,
            FuelItemKind.Petrol => FuelType.Petrol,
            FuelItemKind.AdBlue => FuelType.AdBlue,
            _ => null,
        }).FirstOrDefault(k => k is not null) ?? FuelType.Other;
        PaymentMethod = paymentMethod;
        Station = Text(station, MaxStationLength);
        Notes = Text(notes, MaxNotesLength);
        ImageFileId = imageFileId;
        if (Status == FuelReceiptStatus.Rejected)
        {
            Status = FuelReceiptStatus.New;
        }
    }

    /// <summary>Eine Position aus den Angaben älterer Apps (Liter, Betrag, Kraftstoff): in den Tank des Fahrzeugs.</summary>
    public static FuelReceiptItemInput LegacyItem(decimal liters, decimal amountGross, FuelType fuelType)
    {
        if (liters is <= 0 or > 5000)
        {
            throw new ArgumentException("Bitte die getankte Menge in Litern angeben (größer als 0).", nameof(liters));
        }

        if (amountGross is <= 0 or > 50_000)
        {
            throw new ArgumentException("Bitte den Betrag brutto angeben (größer als 0).", nameof(amountGross));
        }

        return new FuelReceiptItemInput(fuelType switch
        {
            FuelType.Diesel => FuelItemKind.Diesel,
            FuelType.Petrol => FuelItemKind.Petrol,
            FuelType.AdBlue => FuelItemKind.AdBlue,
            _ => FuelItemKind.Other,
        }, FuelItemUse.Vehicle, liters, amountGross);
    }

    public void ChangeUser(Guid userId) => UserId = userId;

    /// <summary>Prüfen und freigeben (aus Neu oder Abgelehnt).</summary>
    public void Check(Guid by, DateTimeOffset at)
    {
        if (Status is not (FuelReceiptStatus.New or FuelReceiptStatus.Rejected))
        {
            throw new InvalidOperationException("Nur neue oder abgelehnte Belege können freigegeben werden.");
        }

        Status = FuelReceiptStatus.Checked;
        RejectionReason = null;
        CheckedByUserId = by;
        CheckedAt = at;
    }

    public void Reject(Guid by, DateTimeOffset at, string? reason)
    {
        if (Status is not (FuelReceiptStatus.New or FuelReceiptStatus.Checked))
        {
            throw new InvalidOperationException("Nur neue oder freigegebene Belege können abgelehnt werden.");
        }

        RejectionReason = Text(reason, 500) ?? throw new ArgumentException("Bitte kurz begründen, warum der Beleg abgelehnt wird.", nameof(reason));
        Status = FuelReceiptStatus.Rejected;
        CheckedByUserId = by;
        CheckedAt = at;
    }

    /// <summary>Erstattet (privat) bzw. gebucht (Karte) – nur freigegebene Belege.</summary>
    public void Settle(Guid by, DateTimeOffset at)
    {
        if (Status != FuelReceiptStatus.Checked)
        {
            throw new InvalidOperationException("Nur freigegebene Belege können als erstattet bzw. gebucht markiert werden.");
        }

        Status = FuelReceiptStatus.Settled;
        SettledByUserId = by;
        SettledAt = at;
    }

    /// <summary>Freigabe oder Ablehnung zurücknehmen (wieder „Neu“).</summary>
    public void Reopen()
    {
        if (Status is not (FuelReceiptStatus.Checked or FuelReceiptStatus.Rejected))
        {
            throw new InvalidOperationException("Nur freigegebene oder abgelehnte Belege können wieder geöffnet werden.");
        }

        Status = FuelReceiptStatus.New;
        RejectionReason = null;
        CheckedByUserId = null;
        CheckedAt = null;
    }

    public void Delete(DateTimeOffset at)
    {
        if (IsFinal)
        {
            throw new InvalidOperationException("Erstattete bzw. gebuchte Tankbelege können nicht gelöscht werden.");
        }

        DeletedAt ??= at;
    }

    /// <summary>Preis je Liter der ersten Position mit Litern (gerundet auf drei Stellen, wie an der Zapfsäule).</summary>
    public decimal PricePerLiter => Items.Select(i => i.PricePerLiter).FirstOrDefault(p => p is not null)
        ?? (Liters > 0 ? Math.Round(AmountGross / Liters, 3) : 0);

    /// <summary>Liter Kraftstoff in den Tank des Fahrzeugs (Grundlage für den Verbrauch).</summary>
    public decimal TankLiters => Items.Where(i => i.IsFuel && i.Use == FuelItemUse.Vehicle).Sum(i => i.Liters ?? 0);

    private static string? Text(string? value, int max)
    {
        var trimmed = value?.Trim();
        if (string.IsNullOrEmpty(trimmed))
        {
            return null;
        }

        return trimmed.Length <= max ? trimmed : throw new ArgumentException($"Höchstens {max} Zeichen.", nameof(value));
    }
}

internal sealed class FuelReceiptConfiguration : IEntityTypeConfiguration<FuelReceipt>
{
    public void Configure(EntityTypeBuilder<FuelReceipt> builder)
    {
        builder.ToTable("fuel_receipts");
        builder.ConfigureVersioned();
        builder.Property(r => r.Id).ValueGeneratedNever();
        builder.Property(r => r.Number).HasMaxLength(30);
        builder.HasIndex(r => r.Number).IsUnique();
        builder.Property(r => r.Liters).HasPrecision(9, 2);
        builder.Property(r => r.AmountGross).HasPrecision(10, 2);
        builder.Property(r => r.FuelType).HasConversion<string>().HasMaxLength(20);
        builder.Property(r => r.PaymentMethod).HasConversion<string>().HasMaxLength(20);
        builder.Property(r => r.Status).HasConversion<string>().HasMaxLength(20);
        builder.Property(r => r.Station).HasMaxLength(FuelReceipt.MaxStationLength);
        builder.Property(r => r.Notes).HasMaxLength(FuelReceipt.MaxNotesLength);
        builder.Property(r => r.RejectionReason).HasMaxLength(500);
        builder.Property(r => r.Source).HasMaxLength(20);
        builder.HasIndex(r => new { r.VehicleId, r.Date });
        builder.HasIndex(r => new { r.UserId, r.Date });
        builder.HasIndex(r => r.Status);
        builder.HasIndex(r => r.ImageFileId);
        builder.Property(r => r.ImportKey).HasMaxLength(80);
        builder.HasIndex(r => r.ImportKey);
        builder.HasIndex(r => r.Station);
        builder.OwnsMany(r => r.Items, item =>
        {
            item.ToTable("fuel_receipt_items");
            item.WithOwner().HasForeignKey("ReceiptId");
            item.Property<Guid>("ReceiptId");
            item.HasKey("ReceiptId", nameof(FuelReceiptItem.Position));
            item.Property(i => i.Position).ValueGeneratedNever();
            item.Property(i => i.Kind).HasConversion<string>().HasMaxLength(20);
            item.Property(i => i.Use).HasConversion<string>().HasMaxLength(20);
            item.Property(i => i.Liters).HasPrecision(9, 2);
            item.Property(i => i.Amount).HasPrecision(10, 2);
            item.Property(i => i.StatedPricePerLiter).HasPrecision(7, 3);
            item.Property(i => i.Note).HasMaxLength(FuelReceiptItem.MaxNoteLength);
        });
        builder.Navigation(r => r.Items).AutoInclude();
    }
}
