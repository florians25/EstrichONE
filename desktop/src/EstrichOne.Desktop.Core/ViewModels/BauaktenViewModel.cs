using System.Collections.ObjectModel;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using EstrichOne.Client;

namespace EstrichOne.Desktop.ViewModels;

/// <summary>Zeile der Bauaktenliste – fertig formatiert für die Tabelle.</summary>
public sealed record BauakteRow(Guid Id, string Number, string Title, BauakteStatus Status, string StatusLabel, string Address, string Responsible,
    string Updated, BauaktePhase Phase = BauaktePhase.Ordered);

/// <summary>Filter der Liste: alle oder eine Phase (der grobe Status bleibt für ältere Aufrufer).</summary>
public sealed record StatusOption(BauakteStatus? Status, string Label, BauaktePhase? Phase = null)
{
    public override string ToString() => Label;
}

/// <summary>Bauaktensuche mit Statusfilter und seitenweisem Nachladen (Cursor).</summary>
public sealed partial class BauaktenViewModel(AppSession session) : PageViewModel
{
    private string? _cursor;
    private Dictionary<Guid, string> _people = [];

    /// <summary>„Alle“ und die aktivierten Status (Statuskonfiguration), beim Öffnen der Seite nach der Anmeldung berechnet.</summary>
    public static IReadOnlyList<StatusOption> StatusOptions =>
    [
        new(null, "Alle"), .. Enum.GetValues<BauaktePhase>().Where(Labels.IsEnabled).Select(p => new StatusOption(null, Labels.Of(p), p)),
    ];

    public ObservableCollection<BauakteRow> Items { get; } = [];

    [ObservableProperty]
    public partial string Search { get; set; } = string.Empty;

    [ObservableProperty]
    public partial StatusOption Status { get; set; } = AllOption;

    private static readonly StatusOption AllOption = new(null, "Alle");

    [ObservableProperty]
    [NotifyCanExecuteChangedFor(nameof(LoadMoreCommand))]
    public partial bool HasMore { get; set; }

    [ObservableProperty]
    public partial string Summary { get; set; } = string.Empty;

    partial void OnStatusChanged(StatusOption value) => LoadCommand.Execute(null);

    [RelayCommand]
    private async Task LoadAsync()
    {
        var search = string.IsNullOrWhiteSpace(Search) ? null : Search.Trim();
        var status = Status.Status;
        var phase = Status.Phase;
        await LoadLatestAsync(async () =>
        {
            if (_people.Count == 0)
            {
                _people = (await session.Client.GetDirectoryAsync()).ToDictionary(p => p.Id, p => p.DisplayName);
            }

            return await session.Client.ListBauaktenAsync(search, status, phase: phase);
        }, page =>
        {
            Items.Clear();
            Append(page);
        });
    }

    [RelayCommand(CanExecute = nameof(HasMore))]
    private async Task LoadMoreAsync()
    {
        await RunAsync(async () => Append(await session.Client.ListBauaktenAsync(string.IsNullOrWhiteSpace(Search) ? null : Search.Trim(),
            Status.Status, _cursor, phase: Status.Phase)));
    }

    private void Append(BauaktePage page)
    {
        foreach (var b in page.Items)
        {
            Items.Add(new BauakteRow(b.Id, b.Number ?? "neu", b.Title, b.Status, Labels.Of(b.CurrentPhase), Labels.Address(b.Street, b.PostalCode, b.City),
                b.ResponsibleUserId is { } r ? _people.GetValueOrDefault(r, "–") : "–", Labels.DateTime(b.UpdatedAt), b.CurrentPhase));
        }

        _cursor = page.NextCursor;
        HasMore = page.NextCursor is not null;
        Summary = HasMore ? $"{Items.Count} Bauakten geladen, weitere vorhanden" : $"{Items.Count} Bauakten";
    }
}
