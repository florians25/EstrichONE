namespace EstrichOne.Api.Modules.Calls;

/// <summary>
/// Stil und Skript der Kundenseiten; beide werden mit der Einmalkennung der Seite ausgeliefert. Gestaltung nach den Regeln des offenen
/// Carbon Design System (Schrift IBM Plex aus web/public/fonts), Akzentfarbe und Name kommen vom Betrieb.
/// </summary>
internal static class InquiryPageAssets
{
    public const string Css = """
        @font-face{font-family:"IBM Plex Sans";font-weight:400;font-display:swap;src:url(/fonts/plex-sans-400.woff2) format("woff2")}
        @font-face{font-family:"IBM Plex Sans";font-weight:600;font-display:swap;src:url(/fonts/plex-sans-600.woff2) format("woff2")}
        *,:before,:after{box-sizing:border-box}
        html{-webkit-text-size-adjust:100%}
        body{margin:0;font:16px/1.5 "IBM Plex Sans",system-ui,-apple-system,"Segoe UI",Roboto,Arial,sans-serif;color:#12233d;background:#fff}
        .frei{background:#e9f0f9;min-height:100vh}
        .leiste{display:flex;align-items:center;min-height:48px;padding:8px 16px;background:#0c1f3d;color:#fff;font-size:14px;line-height:1.3}
        .leiste strong{font-weight:600}
        .leiste span{margin-left:12px;padding-left:12px;border-left:1px solid #5b7397;white-space:nowrap}
        main{max-width:720px;margin:0 auto}
        .frei main{background:#fff;padding:32px;margin:32px auto}
        .eingebettet main{padding:4px;max-width:none}
        .allein{background:#f2f4f7;min-height:100vh;display:grid;place-items:center;padding:24px 16px}
        .allein main{width:100%;max-width:520px;margin:0;padding:32px 40px 40px;background:#fff;border:1px solid #dce2ea}
        .allein h1{font-size:24px;font-weight:600}
        .betrieb{display:flex;align-items:center;justify-content:space-between;gap:16px;margin:0 -40px 32px;padding:0 40px 24px;border-bottom:1px solid #dce2ea;font-size:14px;line-height:1.4;overflow-wrap:anywhere}
        .betrieb strong{font-weight:600;font-size:16px}
        .betrieb span{color:#4a5b73;text-align:right}
        .betrieb .logo{margin:0;max-width:200px;max-height:48px}
        .angaben{margin-top:24px;border-bottom:1px solid #dce2ea}
        .angaben div{display:grid;grid-template-columns:120px minmax(0,1fr);gap:16px;align-items:baseline}
        .logo{display:block;max-height:56px;max-width:240px;margin:0 0 24px}
        h1{font-size:28px;font-weight:400;line-height:1.3;margin:0 0 12px}
        h2{font-size:20px;font-weight:400;line-height:1.4;margin:0 0 16px}
        p{margin:0 0 12px;overflow-wrap:anywhere}
        a{color:#0f62fe}
        fieldset{border:0;margin:0;padding:0;min-width:0}
        form:not([data-schritte]) fieldset+fieldset{margin-top:32px}
        legend{font-size:20px;padding:0;margin:32px 0 0;outline:none}
        .js [data-schritte] legend{margin:0}
        .felder{display:grid;grid-template-columns:repeat(6,1fr);gap:24px 16px;margin-top:20px}
        .feld{grid-column:1/-1;min-width:0}
        .halb{grid-column:span 3}
        .plz{grid-column:span 2}
        .ort{grid-column:span 4}
        .weg{position:absolute;left:-9999px;width:1px;height:1px;overflow:hidden}
        label,.titel{display:block;font-size:14px;color:#2f405a;margin-bottom:8px}
        .wahl{display:flex;gap:12px;align-items:flex-start;color:#12233d;margin:0}
        .wahl input{width:20px;height:20px;margin:1px 0 0;flex:none;accent-color:var(--haupt)}
        input:not([type=checkbox]):not([type=radio]),select,textarea{display:block;width:100%;min-height:48px;padding:11px 16px;font:inherit;color:inherit;background:#f0f5fb;border:0;border-bottom:1px solid #7f93ad;border-radius:0}
        input[type=date]{position:relative;-webkit-appearance:none;appearance:none;max-width:100%;text-align:left;cursor:pointer}
        ::-webkit-date-and-time-value{text-align:left;min-height:1.5em}
        @supports selector(::-webkit-calendar-picker-indicator){input[type=date]:not([type=checkbox]):not([type=radio]){background-image:url("data:image/svg+xml,%3Csvg xmlns='http://www.w3.org/2000/svg' viewBox='0 0 24 24' fill='none' stroke='%232f405a' stroke-width='1.6'%3E%3Cpath d='M4 6h16v14H4zM4 10h16M8 3v5M16 3v5'/%3E%3C/svg%3E");background-repeat:no-repeat;background-position:right 14px center;background-size:22px}}
        ::-webkit-calendar-picker-indicator{position:absolute;inset:0;width:100%;height:100%;margin:0;padding:0;opacity:0;cursor:pointer}
        ::placeholder{color:#66788f;opacity:1}
        textarea{resize:vertical}
        input:hover,select:hover,textarea:hover{background:#e2ebf6}
        input:focus-visible,select:focus-visible,textarea:focus-visible{outline:2px solid #0f62fe;outline-offset:-2px}
        a:focus-visible,.wahl input:focus-visible{outline:2px solid #0f62fe;outline-offset:2px}
        button:focus-visible,.knopf:focus-visible{outline:2px solid #0f62fe;outline-offset:-2px;box-shadow:inset 0 0 0 3px #fff}
        [aria-invalid=true]{outline:2px solid #da1e28;outline-offset:-2px}
        .fehler{color:#da1e28;font-size:14px;margin-top:6px}
        .pflicht{color:#da1e28}
        .klein{color:#4a5b73;font-size:14px}
        .hinweis{margin-top:8px}
        .kacheln{display:grid;grid-template-columns:1fr 1fr;gap:8px}
        .kacheln label{position:relative;margin:0;font-size:16px;color:#12233d;cursor:pointer}
        .kacheln input{position:absolute;inset:0;width:100%;height:100%;margin:0;opacity:0;cursor:pointer}
        .kacheln span{display:flex;align-items:center;justify-content:space-between;gap:12px;min-height:56px;height:100%;padding:12px 16px;border:1px solid transparent;background:#f0f5fb}
        .kacheln span:after{content:"";flex:none;width:18px;height:18px;border:1px solid #7f93ad;border-radius:50%}
        .kacheln label:hover span{background:#e2ebf6}
        .kacheln input:checked+span{border-color:var(--haupt);background:#e5effd}
        .kacheln input:checked+span:after{border:5px solid var(--haupt)}
        .kacheln input:focus-visible+span{outline:2px solid #0f62fe;outline-offset:-2px}
        .kacheln[aria-invalid=true]{outline-offset:4px}
        .ablagetext{display:none}
        .js .ablage{position:relative;display:flex;align-items:center;min-height:96px;padding:16px;border:1px dashed #7f93ad;background:#fff}
        .js .ablagetext{display:block}
        .js .ablagetext strong{color:#0f62fe;font-weight:400}
        .js .ablage input{position:absolute;inset:0;height:100%;opacity:0;cursor:pointer}
        .js .ablage:hover{background:#f0f5fb}
        .js .ablage:focus-within,.js .ablage.zieht{outline:2px solid #0f62fe;outline-offset:-2px}
        .js .ablage.zieht{background:#e5effd}
        .dateien{list-style:none;margin:0;padding:0}
        .dateien li{display:flex;align-items:center;gap:12px;margin-top:8px;padding:0 0 0 8px;background:#f0f5fb;min-height:64px}
        .bild{flex:none;width:48px;height:48px;object-fit:cover;background:#d9e2ee;display:flex;align-items:center;justify-content:center;font-size:12px;font-weight:600;color:#4a5b73}
        .dateiname{flex:1;min-width:0;overflow-wrap:anywhere;font-size:14px;padding:8px 0}
        #meldung:focus{outline:none}
        .hint,.alert,.ok{padding:14px 16px;margin:16px 0;border-left:3px solid #0043ce;background:#e5effd}
        .warnung{border-color:#b28600;background:#fcf4d6}
        .alert{border-color:#da1e28;background:#fff1f1}
        .ok{border-color:#198038;background:#defbe6}
        .fuss{display:flex;flex-wrap:wrap;align-items:center;gap:16px;margin-top:32px}
        button,.knopf{display:inline-flex;align-items:center;min-height:48px;padding:12px 64px 12px 16px;border:0;border-radius:0;background:var(--haupt);color:var(--schrift);font:inherit;text-align:left;text-decoration:none;cursor:pointer}
        button:hover,.knopf:hover{filter:brightness(.9)}
        button:disabled{opacity:.6;cursor:default}
        button.zweit{background:#fff;color:#12233d;border:1px solid #12233d;padding-right:40px}
        .dateien button.zweit{align-self:stretch;min-height:48px;padding:8px 16px;font-size:14px;border:0;background:transparent;color:#0f62fe}
        .dateien button.zweit:hover{background:#e2ebf6;filter:none}
        .fortschritt{margin:24px 0}
        .fortschritt div{display:flex;gap:2px;margin-top:8px}
        .fortschritt i{flex:1;height:2px;background:#c3d0e0}
        .fortschritt i.an{background:var(--haupt)}
        [hidden]{display:none!important}
        .laedt:before{content:"";width:16px;height:16px;margin-right:12px;border:2px solid currentColor;border-right-color:transparent;border-radius:50%;animation:dreh .8s linear infinite}
        @keyframes dreh{to{transform:rotate(1turn)}}
        .haken{width:48px;height:48px;margin:0 0 20px;border-radius:50%;background:#198038;position:relative}
        .haken:after{content:"";position:absolute;left:18px;top:11px;width:12px;height:21px;border:solid #fff;border-width:0 3px 3px 0;transform:rotate(45deg)}
        .kontakt{margin:32px 0 0;padding-top:16px;border-top:1px solid #d9e2ee}
        .frei main.portal{max-width:none;margin:0;padding:0;background:none}
        .portal,.leiste{--rand:max(16px,calc((100% - 1184px) / 2))}
        .zeichen{flex:none;width:24px;height:24px;fill:none;stroke:currentColor;stroke-width:1.6;stroke-linecap:round;stroke-linejoin:round}
        .kopf{background:#0c1f3d linear-gradient(115deg,#0c1f3d 0%,#123668 62%,#1b55a4 100%);color:#fff;padding:40px var(--rand) 72px}
        .kopf .klein{color:#c6d8f0}
        .kopf a{color:#a6c8ff}
        .kopf .hint a{color:#0f62fe}
        .kopf .hint{color:#12233d}
        .kopf .logo{padding:12px 16px;background:#fff;max-height:80px}
        .portal h2{display:flex;align-items:center;gap:12px}
        .portal h2 .zeichen{color:#0f62fe}
        .leiste{padding-left:var(--rand);padding-right:var(--rand)}
        .kopfzeile{display:flex;justify-content:space-between;align-items:flex-start;gap:32px}
        .kopfzeile .logo{margin:0;max-width:224px}
        .kopfzeile p:last-child{margin:0}
        .stand{display:inline-block;margin:0 0 12px;padding:2px 10px;border-radius:12px;background:#d0e2ff;font-size:14px}
        .stand.gut{background:#defbe6}
        .stand,.stand.gut{color:#12233d}
        .ende{max-width:720px;margin:0 auto 32px;padding:0 16px}
        .portal+.ende{max-width:1216px;margin:0 auto;padding:8px 16px 32px}
        .kopf h1{font-size:36px;font-weight:300;margin-top:4px}
        .schritte{list-style:none;display:flex;margin:36px 0 0;padding:0}
        .schritte li{flex:1;position:relative;padding:36px 12px 0 0;font-size:14px;color:#c6d8f0}
        .schritte li:before{content:"";position:absolute;left:0;right:0;top:11px;height:3px;background:#4c6a94}
        .schritte li:last-child:before{right:auto;width:24px}
        .schritte .an:not(.jetzt):before{background:#78a9ff}
        .schritte span{position:absolute;left:0;top:0;width:24px;height:24px;border:2px solid #7f9cc4;border-radius:50%;background:#123668}
        .schritte .an{color:#fff}
        .schritte .an span{background:#78a9ff;border-color:#78a9ff}
        .schritte .an:not(.jetzt) span:after{content:"";position:absolute;left:7px;top:3px;width:6px;height:11px;border:solid #0c1f3d;border-width:0 2px 2px 0;transform:rotate(45deg)}
        .schritte .jetzt span{background:#fff;border:7px solid #78a9ff;box-shadow:0 0 0 4px rgba(120,169,255,.35)}
        .schritte [aria-current]{font-weight:600}
        .raster{display:grid;grid-template-columns:minmax(0,1fr) 384px;gap:16px;padding:16px var(--rand);align-items:start}
        .kopf+.raster{margin-top:-56px}
        .seite{position:sticky;top:16px}
        .kachel{background:#fff;padding:24px;margin-bottom:16px}
        .liste li{display:flex;gap:12px;align-items:center}
        .art{flex:none;width:40px;padding:4px 0;background:#f0f5fb;font-size:12px;font-weight:600;color:#4a5b73;text-align:center}
        .seite .kachel:last-child{margin-bottom:0}
        dl{margin:0}
        dl div{padding:10px 0;border-top:1px solid #d9e2ee}
        dt{font-size:14px;color:#4a5b73}
        dd{margin:0;overflow-wrap:anywhere}
        .liste{list-style:none;margin:0;padding:0}
        .liste li{padding:10px 0;border-top:1px solid #d9e2ee;overflow-wrap:anywhere}
        .nachricht{padding:14px 16px;margin:0 64px 8px 0;background:#f0f5fb;border-left:3px solid #7f93ad}
        .nachricht p{margin:4px 0 0}
        .eigene{margin:0 0 8px 64px;background:#e5effd;border-color:var(--haupt)}
        .leiste nav{display:flex;align-items:stretch;gap:4px;margin:-8px -16px -8px auto}
        .leiste nav a,.leiste nav button{display:flex;align-items:center;min-height:48px;padding:8px 16px;background:none;color:#fff;font-size:14px;text-decoration:none}
        .leiste nav a:hover,.leiste nav button:hover{background:#1f3a66;filter:none}
        .leiste nav [aria-current]{box-shadow:inset 0 -3px #78a9ff}
        .leiste nav form{display:flex;margin:0}
        .fakten{display:grid;grid-auto-flow:column;grid-auto-columns:minmax(0,1fr);gap:1px;margin:-40px var(--rand) 0;background:#d9e2ee;box-shadow:0 4px 16px rgba(12,31,61,.14)}
        .fakten>*{display:flex;gap:14px;padding:20px;background:#fff;color:#12233d;text-decoration:none;min-width:0}
        .fakten a:hover{background:#f0f5fb}
        .fakten a:focus-visible{outline:2px solid #0f62fe;outline-offset:-2px}
        .fakten .zeichen{width:32px;height:32px;color:#0f62fe}
        .fakten span{display:block;min-width:0;overflow-wrap:anywhere}
        .fakten strong{display:block;font-weight:600}
        .blatt,.fakten .blatt{flex:none;display:flex;flex-direction:column;align-items:center;width:48px;height:52px;border:1px solid #c3d0e0;background:#fff;font-size:20px;font-weight:600;line-height:30px;color:#12233d}
        .blatt small{width:100%;background:#0f62fe;color:#fff;font-size:12px;line-height:18px;text-align:center}
        .vorbei{color:#4a5b73}
        .vorbei .blatt{color:#66788f}
        .vorbei .blatt small{background:#66788f}
        .liste.termine li{align-items:flex-start}
        .datei{position:relative}
        .datei div{flex:1;min-width:0}
        .datei a:after{content:"";position:absolute;inset:0}
        .datei a:focus-visible{outline:0}
        .datei:focus-within{outline:2px solid #0f62fe}
        .datei .zeichen{width:20px;height:20px;color:#0f62fe}
        .datei:hover{background:#f0f5fb}
        [id]{scroll-margin-top:16px}
        .kontaktkarte p{margin-bottom:8px}
        .weg-zeile{display:flex;align-items:center;gap:12px;min-height:44px;border-top:1px solid #d9e2ee;overflow-wrap:anywhere}
        .weg-zeile .zeichen{width:20px;height:20px;color:#4a5b73}
        .lichtbild{width:100vw;height:100vh;height:100dvh;max-width:none;max-height:none;margin:0;padding:0;border:0;background:#0a1629;color:#fff}
        .lichtbild img{position:absolute;inset:0;margin:auto;max-width:100%;max-height:calc(100% - 128px);object-fit:contain}
        .lichtbild p{position:absolute;left:0;right:0;bottom:12px;margin:0;text-align:center;font-size:14px}
        .lichtbild button{position:absolute;z-index:1;width:56px;height:56px;padding:0;background:rgba(10,22,41,.6);color:#fff}
        .lichtbild button:before{content:"";position:absolute;inset:0;margin:auto;width:14px;height:14px;border:solid #fff;border-width:0 0 2px 2px;transform:rotate(45deg)}
        .lichtbild .vorher{left:0;top:calc(50% - 28px)}
        .lichtbild .nachher{right:0;top:calc(50% - 28px)}
        .lichtbild .nachher:before{transform:rotate(225deg)}
        .lichtbild .schliessen{right:0;top:0}
        .lichtbild .schliessen:before,.lichtbild .schliessen:after{content:"";position:absolute;inset:0;margin:auto;width:24px;height:2px;border:0;background:#fff;transform:rotate(45deg)}
        .lichtbild .schliessen:after{transform:rotate(-45deg)}
        .paar{display:grid;grid-template-columns:1fr 1fr;gap:16px}
        .gespraech{position:static}
        .gespraech .nachricht{margin-right:24px}
        .gespraech .eigene{margin:0 0 8px 24px}
        #nachrichten{scroll-margin-top:16px}
        .mehr{margin-bottom:12px}
        .mehr summary{padding:10px 0;color:#0f62fe;font-size:14px;cursor:pointer}
        .neues{list-style:none;margin:0;padding:0}
        .neues li{position:relative;padding:0 0 20px 24px;border-left:1px solid #c3d0e0;margin-left:5px;overflow-wrap:anywhere}
        .neues li:last-child{padding-bottom:0}
        .neu{margin-top:6px}
        .neues li:before{content:"";position:absolute;left:-6px;top:4px;width:11px;height:11px;border-radius:50%;background:var(--haupt)}
        @media(max-width:640px){.leiste:has(nav){flex-wrap:wrap}.leiste nav{flex:1 0 100%;margin:8px -16px -8px;border-top:1px solid #33496c}}
        .baustellen{display:grid;gap:16px;grid-template-columns:repeat(auto-fill,minmax(280px,1fr));margin-bottom:16px}
        .baustelle{display:flex;flex-direction:column;background:#fff;color:inherit;text-decoration:none;border-bottom:3px solid transparent}
        .baustelle:hover{background:#f7faff;border-color:var(--haupt)}
        .baustelle:focus-visible{outline:2px solid #0f62fe;outline-offset:-2px}
        .baustelle h3{font-size:18px;font-weight:600;line-height:1.35;margin:0 0 4px;overflow-wrap:anywhere}
        .baustelle p{margin:0 0 4px}
        .baustelle .unten{margin-top:auto;padding-top:16px;font-size:14px}
        .baustelle .stand{align-self:flex-start}
        .inhalt{flex:1;display:flex;flex-direction:column;padding:20px 24px 24px}
        .titelbild{display:flex;align-items:center;justify-content:center;width:100%;height:160px;object-fit:cover;color:#a6c8ff;background:#123668 linear-gradient(135deg,#0c1f3d,#1b55a4)}
        .titelbild .zeichen{width:48px;height:48px;stroke-width:1.2}
        .balken{display:flex;gap:3px;margin-top:12px}
        .balken i{flex:1;height:4px;background:#d9e2ee}
        .balken .an{background:#0f62fe}
        .ungelesen{display:inline-block;margin-top:6px;color:#0043ce}
        .offen{border-left:3px solid var(--haupt)}
        .zeile{display:flex;flex-wrap:wrap;justify-content:space-between;gap:4px 16px;width:100%}
        .bilder{display:grid;grid-template-columns:repeat(auto-fill,minmax(180px,1fr));gap:8px}
        .bilder a:hover img{filter:brightness(1.06)}
        .bilder a{display:block;aspect-ratio:4/3;background:#e2ebf6}
        .bilder img{display:block;width:100%;height:100%;object-fit:cover}
        .bilder a:focus-visible{outline:2px solid #0f62fe;outline-offset:2px}
        .kachel form.schlicht{border:0;margin:0;padding:0}
        .kachel form{margin-top:24px;padding-top:4px;border-top:1px solid #d9e2ee}
        @media(max-width:900px){.fakten{grid-auto-flow:row;grid-template-columns:1fr 1fr}.fakten>:only-child{grid-column:1/-1}}
        @media(prefers-reduced-motion:reduce){.laedt:before{animation:none}}
        @media(max-width:1023px){.raster{grid-template-columns:minmax(0,1fr);gap:0}.seite{position:static}
            .raster:has(.gespraech){display:flex;flex-direction:column;align-items:stretch}.gespraech{display:contents}#nachrichten{order:-1}}
        @media(max-width:640px){.paar{grid-template-columns:minmax(0,1fr);gap:0}}
        @media(max-width:560px){.allein{padding:0;place-items:stretch;background:#fff}.allein main{border:0;padding:24px 16px}.betrieb{margin:0 -16px 24px;padding:0 16px 20px}.angaben div{grid-template-columns:88px minmax(0,1fr)}.allein h1{font-size:22px}.frei main{margin:0;padding:24px 16px}.halb{grid-column:1/-1}.kacheln:not(.eng){grid-template-columns:1fr}.ziehen{display:none}.fuss button{width:100%}.fuss{gap:8px}h1{font-size:24px}.kopf{padding:24px 16px 56px}.fakten{grid-template-columns:1fr 1fr;margin:-40px 16px 0}.fakten>*{padding:14px 12px;gap:10px}.fakten>:first-child{grid-column:1/-1}.fakten>:nth-child(4){grid-column:1/-1}.fakten .zeichen{width:24px;height:24px}.kopf+.raster{margin-top:-40px;padding-left:16px;padding-right:16px}.bilder{grid-template-columns:1fr 1fr}.inhalt{padding:16px}.kopfzeile{flex-direction:column-reverse;gap:16px}.kopf h1{font-size:26px}.raster{padding:8px 0 0}.kachel{padding:20px 16px}.kachel{margin-bottom:8px}.baustellen{gap:8px;margin-bottom:8px}.nachricht{margin-right:24px}.eigene{margin-right:0;margin-left:24px}.schritte li{padding:32px 4px 0 0;font-size:12px;line-height:1.3;overflow-wrap:anywhere;hyphens:auto}}
        """;

    /// <summary>
    /// Schritte, Prüfung am Feld, Dateiliste, Höhe für die einbettende Website. Ohne Skript bleibt das Formular vollständig nutzbar; maßgeblich
    /// ist immer die Prüfung auf dem Server.
    /// </summary>
    public const string Script = """
        (function(){
        'use strict';
        var K=__FORMULAR__,MAXN=5,MB=1048576,MAXF=10*MB,MAXT=25*MB;
        document.body.classList.add('js');
        function hoehe(){if(K&&parent!==window)parent.postMessage({estrichoneFormular:K,hoehe:Math.ceil(document.documentElement.getBoundingClientRect().height)},'*')}
        hoehe();addEventListener('load',hoehe);if(window.ResizeObserver)new ResizeObserver(hoehe).observe(document.body);
        addEventListener('pageshow',function(e){if(e.persisted)location.reload()});
        if(K&&parent!==window){var tippt=false,warte;
        function eingabe(an){if(an!==tippt){tippt=an;parent.postMessage({estrichoneFormular:K,eingabe:an,hoehe:Math.ceil(document.documentElement.getBoundingClientRect().height)},'*')}}
        addEventListener('focusin',function(e){if(/^(INPUT|TEXTAREA|SELECT)$/.test(e.target.tagName)&&!/^(checkbox|radio|file)$/.test(e.target.type)){clearTimeout(warte);eingabe(true)}});
        addEventListener('focusout',function(){clearTimeout(warte);warte=setTimeout(function(){eingabe(false)},250)})}
        galerie();
        var meldung=document.getElementById('meldung');
        if(meldung){meldung.focus();meldung.scrollIntoView({block:'center'})}
        var f=document.querySelector('main form');if(!f)return;
        var vorschau=f.hasAttribute('data-vorschau'),senden=f.querySelector('button[type=submit]');
        function alle(sel,in_){return Array.prototype.slice.call((in_||f).querySelectorAll(sel))}
        function neu(tag,klasse,text){var e=document.createElement(tag);if(klasse)e.className=klasse;if(text)e.textContent=text;return e}

        // Fotos groß ansehen und blättern; ohne Skript öffnet der Link das Foto
        function galerie(){
        var links=Array.prototype.slice.call(document.querySelectorAll('[data-galerie] a')),d=document.createElement('dialog');if(!links.length||!d.showModal)return;
        function k(name,text,tun){var x=document.createElement('button');x.type='button';x.className=name;x.setAttribute('aria-label',text);x.onclick=tun;d.appendChild(x);return x}
        var bild=document.createElement('img'),zahl=document.createElement('p'),n=0;d.className='lichtbild';d.setAttribute('aria-label','Fotos');d.appendChild(bild);d.appendChild(zahl);
        function zeige(i){n=(i+links.length)%links.length;bild.src=links[n].href;bild.alt=links[n].firstElementChild.alt;zahl.textContent=bild.alt+', '+(n+1)+' von '+links.length}
        k('schliessen','Schließen',function(){d.close()});
        if(links.length>1){k('vorher','Vorheriges Foto',function(){zeige(n-1)});k('nachher','Nächstes Foto',function(){zeige(n+1)});
        d.addEventListener('keydown',function(e){if(e.key==='ArrowLeft')zeige(n-1);if(e.key==='ArrowRight')zeige(n+1)});
        var x0=null;d.addEventListener('touchstart',function(e){x0=e.touches.length===1?e.touches[0].clientX:null},{passive:true});
        d.addEventListener('touchend',function(e){if(x0===null)return;var w=e.changedTouches[0].clientX-x0;if(Math.abs(w)>50)zeige(n+(w<0?1:-1))})}
        d.addEventListener('click',function(e){if(e.target===d)d.close()});document.body.appendChild(d);
        links.forEach(function(a,i){a.addEventListener('click',function(e){if(e.ctrlKey||e.metaKey||e.shiftKey)return;e.preventDefault();zeige(i);d.showModal()})})}

        // Meldung direkt am Feld
        function ziel(box){return box.querySelector('[role=radiogroup]')||box.querySelector('input,select,textarea')}
        function fehler(box,text){
        var c=ziel(box),e=box.querySelector('.fehler'),id=c.id+'-e';
        var rest=(c.getAttribute('aria-describedby')||'').split(' ').filter(function(x){return x&&x!==id});
        if(text){if(!e){e=neu('div','fehler');e.id=id;box.appendChild(e)}e.textContent=text;c.setAttribute('aria-invalid','true');rest.push(id)}
        else{if(e)e.remove();c.removeAttribute('aria-invalid')}
        if(rest.length)c.setAttribute('aria-describedby',rest.join(' '));else c.removeAttribute('aria-describedby')}
        function pruefe(box){
        var c=box.querySelector('input,select,textarea'),v=(c.value||'').trim();
        if(c.type==='file')return c.required&&!c.files.length?'Bitte mindestens eine Datei auswählen.':'';
        if(c.type==='radio')return c.required&&!box.querySelector('input:checked')?'Bitte auswählen.':'';
        if(c.type==='checkbox')return c.required&&!c.checked?(c.name==='_einwilligung'?'Bitte bestätigen, damit wir Ihre Anfrage bearbeiten dürfen.':'Bitte bestätigen.'):'';
        if(c.type==='date'&&c.validity.badInput)return 'Bitte ein gültiges Datum angeben.';
        var oder=c.getAttribute('data-oder');if(oder&&!v&&!document.getElementById(oder).value)return 'Bitte eine Nachricht eingeben oder einen Wunschtermin wählen.';
        if(c.type==='date'&&v&&c.min&&v<c.min)return 'Bitte ein Datum ab heute wählen.';
        if(!v)return c.required?(c.tagName==='SELECT'?'Bitte auswählen.':'Bitte ausfüllen.'):'';
        if(c.type==='email'&&!/^[^\s@]+@[^\s@]+\.[^\s@]{2,}$/.test(v))return 'Bitte eine gültige E-Mail-Adresse angeben.';
        if(c.type==='tel'&&v.replace(/\D/g,'').length<5)return 'Bitte eine vollständige Telefonnummer angeben.';
        if(c.hasAttribute('data-zahl')&&!/^[\d., ]*\d[\d., ]*$/.test(v))return 'Bitte eine Zahl angeben, zum Beispiel 120,5.';
        return ''}
        function pruefeBereich(bereich){
        var erster=null;
        alle('.feld',bereich).forEach(function(box){var t=pruefe(box);fehler(box,t);if(t&&!erster)erster=box});
        var wege=alle('.kontaktweg');
        if(!erster&&wege.length&&bereich.contains(wege[wege.length-1])&&!wege.some(function(w){return w.querySelector('input').value.trim()})){
        erster=bereich.contains(wege[0])?wege[0]:wege[wege.length-1];fehler(erster,'Bitte E-Mail oder Telefon angeben, damit wir antworten können.')}
        return erster}
        function hin(box){var c=ziel(box),x=c.getAttribute('role')?c.querySelector('input'):c;x.focus({preventScroll:true});box.scrollIntoView({block:'center'})}
        f.addEventListener('focusout',function(e){var box=e.target.closest('.feld');if(!box||e.target.type==='file'||e.target.type==='radio')return;
        if((e.target.value||'').trim()&&e.target.type!=='checkbox'||ziel(box).getAttribute('aria-invalid'))fehler(box,pruefe(box))});
        f.addEventListener('input',function(e){var box=e.target.closest('.feld');if(!box||e.target.type==='file')return;
        if(ziel(box).getAttribute('aria-invalid')&&!pruefe(box))fehler(box,'');
        if(box.classList.contains('kontaktweg')&&e.target.value.trim())alle('.kontaktweg').forEach(function(w){if(!pruefe(w))fehler(w,'')});
        if(e.target.tagName==='TEXTAREA'){e.target.style.height='auto';e.target.style.height=Math.min(e.target.scrollHeight+2,480)+'px'}});
        // Freiwillige Auswahl lässt sich durch erneutes Antippen wieder aufheben
        alle('.kacheln input:not([required])').forEach(function(r){var an=false;
        r.parentNode.addEventListener('pointerdown',function(){an=r.checked});r.addEventListener('click',function(){if(an){r.checked=false;an=false}})});
        alle('[data-ab-heute]').forEach(function(d){var t=new Date();d.min=new Date(t-t.getTimezoneOffset()*60000).toISOString().slice(0,10)});

        // Dateien: sammeln, Vorschau, entfernen; große Fotos vor dem Senden verkleinern
        var arbeit=[];
        function klein(d){
        if(!/^image\/(jpeg|png|webp)$/.test(d.type)||d.size<1.5*MB||!window.createImageBitmap)return Promise.resolve(d);
        return createImageBitmap(d).then(function(b){
        var q=Math.min(1,2560/Math.max(b.width,b.height)),c=neu('canvas');c.width=Math.round(b.width*q);c.height=Math.round(b.height*q);
        var g=c.getContext('2d');g.fillStyle='#fff';g.fillRect(0,0,c.width,c.height);g.drawImage(b,0,0,c.width,c.height);if(b.close)b.close();
        return new Promise(function(ok){c.toBlob(function(x){ok(x&&x.size<d.size?new File([x],d.name.replace(/\.[^.]+$/,'')+'.jpg',{type:'image/jpeg'}):d)},'image/jpeg',.86)})
        }).catch(function(){return d})}
        alle('.ablage input').forEach(function(ein){
        var box=ein.closest('.feld'),zone=ein.parentNode,ul=box.querySelector('.dateien'),liste=[];
        try{new DataTransfer()}catch(x){document.body.classList.remove('js');return}
        function setze(){var t=new DataTransfer();liste.forEach(function(d){t.items.add(d)});ein.files=t.files}
        function groesse(n){return n>=MB?(n/MB).toFixed(1).replace('.',',')+' MB':Math.max(1,Math.round(n/1024))+' KB'}
        function zeige(){
        alle('img',ul).forEach(function(i){URL.revokeObjectURL(i.src)});ul.textContent='';
        liste.forEach(function(d){
        var li=neu('li'),b=neu('span','bild',/pdf$/i.test(d.type||d.name)?'PDF':'Foto');
        if(/^image\//.test(d.type)){var i=neu('img','bild');i.alt='';i.onerror=function(){i.replaceWith(b)};i.src=URL.createObjectURL(d);li.appendChild(i)}else li.appendChild(b);
        var n=neu('span','dateiname',d.name);n.appendChild(neu('br'));n.appendChild(neu('span','klein',groesse(d.size)));li.appendChild(n);
        var w=neu('button','zweit','Entfernen');w.type='button';w.setAttribute('aria-label',d.name+' entfernen');
        w.onclick=function(){liste.splice(liste.indexOf(d),1);setze();zeige();fehler(box,'');ein.focus()};li.appendChild(w);ul.appendChild(li)})}
        ein.addEventListener('change',function(){
        var dazu=Array.prototype.slice.call(ein.files);setze();
        var p=Promise.all(dazu.map(klein)).then(function(d){
        var text='';
        d.forEach(function(x){
        if(!/^(image\/(jpeg|png|webp|heic|heif)|application\/pdf)$/.test(x.type)&&!/\.(jpe?g|png|webp|hei[cf]|pdf)$/i.test(x.name))text='Bitte nur Fotos (JPEG, PNG, WebP, HEIC) oder PDF-Dateien auswählen.';
        else if(x.size>MAXF)text='„'+x.name+'“ ist größer als 10 MB.';
        else if(liste.some(function(y){return y.name===x.name&&y.size===x.size}))return;
        else if(liste.length>=MAXN)text='Es sind höchstens '+MAXN+' Dateien möglich.';
        else if(liste.reduce(function(s,y){return s+y.size},x.size)>MAXT)text='Alle Dateien zusammen dürfen höchstens 25 MB groß sein.';
        else liste.push(x)});
        setze();zeige();fehler(box,text)}).then(function(){arbeit.splice(arbeit.indexOf(p),1)});
        arbeit.push(p)});
        ['dragenter','dragover'].forEach(function(n){zone.addEventListener(n,function(){zone.classList.add('zieht')})});
        ['dragleave','drop'].forEach(function(n){zone.addEventListener(n,function(){zone.classList.remove('zieht')})})});

        // Schritte
        var teile=alle('.abschnitt'),schritt=0,schritte=f.hasAttribute('data-schritte')&&teile.length>1,leiste,stand,zurueck,weiter,intro=document.querySelector('.intro');
        function zeigeSchritt(n,springen){
        schritt=n;teile.forEach(function(t,i){t.hidden=i!==n});if(intro)intro.hidden=n>0;
        stand.textContent='Schritt '+(n+1)+' von '+teile.length;alle('i',leiste).forEach(function(i,x){i.className=x<=n?'an':''});
        zurueck.hidden=n===0;weiter.hidden=n===teile.length-1;senden.hidden=n<teile.length-1;
        if(springen){leiste.scrollIntoView({block:'nearest'});var l=teile[n].querySelector('legend');if(l)l.focus({preventScroll:true})}}
        function vor(){var x=pruefeBereich(teile[schritt]);if(x)hin(x);else zeigeSchritt(schritt+1,true)}
        if(schritte){
        leiste=neu('div','fortschritt');stand=neu('span','klein');stand.setAttribute('aria-live','polite');leiste.appendChild(stand);
        var balken=neu('div');balken.setAttribute('aria-hidden','true');teile.forEach(function(){balken.appendChild(neu('i'))});leiste.appendChild(balken);f.insertBefore(leiste,f.firstChild);
        weiter=neu('button','','Weiter');weiter.type='button';weiter.onclick=vor;zurueck=neu('button','zweit','Zurück');zurueck.type='button';zurueck.onclick=function(){zeigeSchritt(schritt-1,true)};
        senden.parentNode.insertBefore(weiter,senden);senden.parentNode.insertBefore(zurueck,senden.nextSibling);
        var falsch=f.querySelector('[aria-invalid]');zeigeSchritt(falsch?teile.findIndex(function(t){return t.contains(falsch)}):0,false)}

        var fertig=false;
        f.addEventListener('submit',function(e){
        if(fertig){e.preventDefault();return}
        if(schritte&&schritt<teile.length-1){e.preventDefault();vor();return}
        var x=null,wo=0;(teile.length?teile:[f]).forEach(function(t,i){var y=pruefeBereich(t);if(y&&!x){x=y;wo=i}});
        if(x){e.preventDefault();if(schritte)zeigeSchritt(wo,false);hin(x);return}
        if(vorschau){e.preventDefault();return}
        if(arbeit.length){e.preventDefault();senden.disabled=true;Promise.all(arbeit).then(function(){senden.disabled=false;senden.click()});return}
        fertig=true;senden.textContent='Wird gesendet';senden.classList.add('laedt');setTimeout(function(){senden.disabled=true},0)});
        })();
        """;
}
