using System.Net;
using EstrichOne.Api.Infrastructure.Peers;
using EstrichOne.Api.Modules.Documentation.Exports;
using Microsoft.AspNetCore.DataProtection;

namespace EstrichOne.Api.Modules.Archive;

/// <summary>
/// Originale ausgelagerter Akten auf Anforderung vom Archivserver holen (<c>GET /api/v1/objects/{id}</c>). Die Prüfung gegen
/// die SHA-256 und der Zwischenspeicher liegen im Modul Dokumentation (<c>OriginalFiles</c>).
/// </summary>
internal sealed class ArchiveRetrieval(ArchiveService archive, IDataProtectionProvider protection) : IArchiveRetrieval
{
    public const string NotConnected =
        "Die Datei liegt im Archiv, es ist aber kein Archivserver gekoppelt. Bitte wenden Sie sich an die Verwaltung.";

    public const string Unreachable =
        "Die Datei liegt im Archiv. Der Archivserver ist gerade nicht erreichbar. Es gehen keine Daten verloren. Bitte versuchen Sie es später erneut.";

    public async Task<ArchiveDownload> ConnectAsync(CancellationToken cancellationToken)
    {
        var connection = await archive.ConnectionAsync(cancellationToken) ?? throw new ArchiveUnavailableException(NotConnected);
        var address = new Uri(connection.Address);
        var ca = connection.CaCertificatePem;
        var token = protection.CreateProtector(ArchiveService.ProtectorPurpose).Unprotect(connection.ProtectedToken);
        return async (fileId, target, ct) =>
        {
            try
            {
                using var http = PeerClient.CreateClient(address, ca, token, TimeSpan.FromMinutes(30));
                using var response = await http.GetAsync(new Uri($"/api/v1/objects/{fileId}", UriKind.Relative),
                    HttpCompletionOption.ResponseHeadersRead, ct);
                if (response.StatusCode == HttpStatusCode.NotFound)
                {
                    throw new ArchiveUnavailableException("Die Datei wurde im Archiv nicht gefunden. Bitte wenden Sie sich an die Verwaltung.", notFound: true);
                }

                if (!response.IsSuccessStatusCode)
                {
                    throw new ArchiveUnavailableException($"{Unreachable} (Archivserver meldet HTTP {(int)response.StatusCode}.)");
                }

                await using var stream = await response.Content.ReadAsStreamAsync(ct);
                await stream.CopyToAsync(target, ct);
            }
            catch (Exception exception) when (exception is HttpRequestException or TaskCanceledException or IOException
                && !ct.IsCancellationRequested)
            {
                throw new ArchiveUnavailableException(Unreachable, inner: exception);
            }
        };
    }
}
