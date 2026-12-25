namespace EstrichOne.Hosting.Proxy;

/// <summary>Statische Wartungsseite (503) für gesperrte, angehaltene oder nicht erreichbare Instanzen.</summary>
public static class MaintenancePage
{
    public static string Build(string? logoDataUri) => $$"""
        <!doctype html>
        <html lang="de">
        <head>
        <meta charset="utf-8">
        <meta name="viewport" content="width=device-width, initial-scale=1">
        <meta name="robots" content="noindex">
        <meta http-equiv="refresh" content="20">
        <title>EstrichONE vorübergehend nicht erreichbar</title>
        <style>
          :root { color-scheme: light dark; --bg: #e9f0f9; --card: #fff; --text: #12233d; --muted: #4a5b73; --line: #d9e2ee; }
          @media (prefers-color-scheme: dark) { :root { --bg: #0d1726; --card: #16243a; --text: #eef3fa; --muted: #b9c6d8; --line: #33486a; } }
          * { box-sizing: border-box; }
          body { margin: 0; background: var(--bg); color: var(--text); font: 400 1rem/1.5 "IBM Plex Sans", "Segoe UI", system-ui, -apple-system, Roboto, sans-serif; }
          .bar { display: flex; align-items: center; gap: 12px; min-height: 48px; padding: 8px max(16px, calc((100% - 640px) / 2)); background: #0c1f3d; color: #fff; font-size: .875rem; font-weight: 600; }
          img { width: 32px; height: 32px; }
          main { max-width: 640px; margin: 64px auto 16px; background: var(--card); border-top: 3px solid #0f62fe; padding: 32px; }
          h1 { font-size: 2rem; line-height: 1.25; margin: 0 0 12px; font-weight: 400; }
          p { margin: 0 0 12px; }
          small { display: block; margin-top: 24px; padding-top: 16px; border-top: 1px solid var(--line); font-size: .875rem; color: var(--muted); }
          @media (max-width: 671px) { main { margin: 8px 0 0; padding: 24px 16px; } h1 { font-size: 1.625rem; } }
        </style>
        </head>
        <body>
        <div class="bar">{{(logoDataUri is null ? string.Empty : $"<img src=\"{logoDataUri}\" alt=\"\">")}}EstrichONE</div>
        <main>
          <h1>Vorübergehend nicht erreichbar</h1>
          <p>Diese EstrichONE-Instanz ist im Moment nicht verfügbar, wegen eines Updates, wegen Wartungsarbeiten oder auf Veranlassung des Betreibers.</p>
          <p>Ihre Daten sind sicher gespeichert. Bitte versuchen Sie es später erneut oder wenden Sie sich an Ihren Ansprechpartner.</p>
          <small>Die Seite prüft alle 20 Sekunden und lädt automatisch neu.<br>EstrichONE Hosting</small>
        </main>
        </body>
        </html>
        """;
}
