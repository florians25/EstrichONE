using System.Collections.Concurrent;
using EstrichOne.Api.Modules.Bauakten;

namespace EstrichOne.Api.Tests.Support;

/// <summary>Platzhalter der Standortermittlung: liefert vorgegebene Ergebnisse je Straße und zählt die Anfragen.</summary>
public sealed class FakeGeocoder : IGeocoder
{
    private readonly ConcurrentDictionary<string, GeocodeResult> _results = new(StringComparer.OrdinalIgnoreCase);
    private readonly ConcurrentQueue<GeocodeQuery> _calls = new();

    /// <summary>Ergebnis für unbekannte Straßen (Standard: nicht gefunden).</summary>
    public GeocodeResult Fallback { get; set; } = GeocodeResult.NotFound;

    public IReadOnlyCollection<GeocodeQuery> Calls => _calls.ToArray();

    public string? LastServiceUrl { get; private set; }

    public void Found(string street, double latitude, double longitude) =>
        _results[street] = new GeocodeResult(GeocodeOutcome.Found, latitude, longitude);

    public void Fail(string street) => _results[street] = GeocodeResult.Failed("Dienst nicht erreichbar (Test).");

    public void Unknown(string street) => _results[street] = GeocodeResult.NotFound;

    public Task<GeocodeResult> GeocodeAsync(string serviceUrl, GeocodeQuery query, CancellationToken cancellationToken)
    {
        LastServiceUrl = serviceUrl;
        _calls.Enqueue(query);
        return Task.FromResult(query.Street is { } street && _results.TryGetValue(street, out var result) ? result : Fallback);
    }
}
