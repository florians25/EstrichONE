namespace EstrichOne.Api.Infrastructure.Persistence;

/// <summary>
/// Datenumstellung „Wunschtermin und Baustellenbedingungen“ (Migration BaustellenbedingungenFelder): Die neuen eingebauten Felder
/// des Formulars „bauakte“ (Wunschtermin, Zugang zum Gebäude, Mischplatz, Anlieferung mit Sattelzug, Ort von Wasser- und
/// Stromanschluss, Restsand) kommen in gespeicherte Formulare, jeweils neben ihre Nachbarn (fehlt die Gruppe, wird sie angelegt).
/// Vorhandene Felder, Gruppen und Reihenfolgen bleiben. Das SQL ist wiederholbar: Ein zweiter Lauf findet nichts mehr.
/// </summary>
public static class BauakteFormUpgrade
{
    /// <summary>Neue Felder wie im Formular-Designer gespeichert (eingebaute Felder des Moduls Stammdaten, siehe Test).</summary>
    public static readonly IReadOnlyDictionary<string, string> Fields = new Dictionary<string, string>
    {
        ["desiredDate"] = """{"key":"desiredDate","label":"Wunschtermin","type":"date","path":"project.desiredDate","list":null,"unit":null,"required":false,"help":"Wunsch des Kunden; die Ausführung ergibt sich aus der Planung","badge":false,"builtin":true,"photos":false,"target":null,"showIf":null}""",
        ["buildingAccess"] = """{"key":"buildingAccess","label":"Zugang zum Gebäude","type":"text","path":"project.buildingAccess","list":null,"unit":null,"required":false,"help":"z. B. Schlüssel beim Nachbarn, Zugang über Garage","badge":false,"builtin":true,"photos":false,"target":null,"showIf":null}""",
        ["mixingSite"] = """{"key":"mixingSite","label":"Mischplatz","type":"text","path":"project.mixingSite","list":null,"unit":null,"required":false,"help":"Lage und Beschreibung, Fotos möglich","badge":false,"builtin":true,"photos":true,"target":null,"showIf":null}""",
        ["semiTrailerAccess"] = """{"key":"semiTrailerAccess","label":"Anlieferung mit Sattelzug möglich","type":"boolean","path":"project.semiTrailerAccess","list":null,"unit":null,"required":false,"help":null,"badge":false,"builtin":true,"photos":false,"target":null,"showIf":null}""",
        ["semiTrailerNote"] = """{"key":"semiTrailerNote","label":"Hinweise zur Anlieferung","type":"text","path":"project.semiTrailerNote","list":null,"unit":null,"required":false,"help":"z. B. Zufahrt nur bis 7,5 t, Wendemöglichkeit","badge":false,"builtin":true,"photos":false,"target":null,"showIf":null}""",
        ["waterOnSiteLocation"] = """{"key":"waterOnSiteLocation","label":"Ort Wasseranschluss","type":"text","path":"project.waterOnSiteLocation","list":null,"unit":null,"required":false,"help":"Wo? z. B. Außenhahn an der Garage","badge":false,"builtin":true,"photos":false,"target":null,"showIf":"waterOnSite"}""",
        ["powerOnSiteLocation"] = """{"key":"powerOnSiteLocation","label":"Ort Stromanschluss","type":"text","path":"project.powerOnSiteLocation","list":null,"unit":null,"required":false,"help":"Wo? z. B. Baustromverteiler an der Einfahrt","badge":false,"builtin":true,"photos":false,"target":null,"showIf":"powerOnSite"}""",
        ["residualSand"] = """{"key":"residualSand","label":"Restsand","type":"select","path":"project.residualSand","list":"residualSand","unit":null,"required":false,"help":null,"badge":false,"builtin":true,"photos":false,"target":null,"showIf":null}""",
    };

    /// <summary>Reihenfolge der Einfügungen mit Ankern (vor oder nach einem vorhandenen Feld) und Ersatzgruppe.</summary>
    private static readonly (string Key, string[] Anchors, string Group, string GroupLabel)[] Plan =
    [
        ("desiredDate", ["plannedStart:before", "plannedEnd:before", "priority:before", "totalArea:after"], "bauvorhaben", "Bauvorhaben"),
        ("buildingAccess", ["waterOnSite:before", "powerOnSite:before"], "baustelle", "Baustelle"),
        ("mixingSite", ["buildingAccess:after"], "baustelle", "Baustelle"),
        ("semiTrailerAccess", ["mixingSite:after"], "baustelle", "Baustelle"),
        ("semiTrailerNote", ["semiTrailerAccess:after"], "baustelle", "Baustelle"),
        ("waterOnSiteLocation", ["waterOnSite:after"], "baustelle", "Baustelle"),
        ("powerOnSiteLocation", ["powerOnSite:after"], "baustelle", "Baustelle"),
        ("residualSand", ["powerOnSiteLocation:after", "waterOnSiteLocation:after"], "baustelle", "Baustelle"),
    ];

    /// <summary>
    /// Feld in die Definition einfügen: neben dem ersten vorhandenen Anker („schluessel:before“ oder „schluessel:after“), sonst ans Ende
    /// der Gruppe <c>group_key</c>, sonst in eine neue Gruppe. Ist das Feld schon vorhanden, bleibt alles unverändert.
    /// </summary>
    public static readonly string Sql = Build(Plan, Fields);

    /// <summary>Datenumstellung „Projektart“ (Migration Projektart): neues eingebautes Feld vor der Objektart.</summary>
    public static readonly IReadOnlyDictionary<string, string> ProjectTypeFields = new Dictionary<string, string>
    {
        ["projectType"] = """{"key":"projectType","label":"Projektart","type":"select","path":"project.projectType","list":"projectType","unit":null,"required":false,"help":null,"badge":true,"builtin":true,"photos":false,"target":null,"showIf":null}""",
    };

    public static readonly string ProjectTypeSql = Build([("projectType", ["objectType:before", "floors:before", "totalArea:before"], "bauvorhaben", "Bauvorhaben")],
        ProjectTypeFields);

    /// <summary>Datenumstellung „Ausgleich Bodenplatte“ (Migration AusgleichBodenplatte): neues eingebautes Feld unter der Estrichart.</summary>
    public static readonly IReadOnlyDictionary<string, string> BaseLevelingFields = new Dictionary<string, string>
    {
        ["baseLeveling"] = """{"key":"baseLeveling","label":"Ausgleich Bodenplatte","type":"select","path":"project.baseLeveling","list":"baseLeveling","unit":null,"required":false,"help":null,"badge":true,"builtin":true,"photos":false,"target":null,"showIf":null}""",
    };

    public static readonly string BaseLevelingSql = Build([("baseLeveling", ["screedType:after", "construction:before", "nominalThicknessMm:before"], "estrich", "Estrich")],
        BaseLevelingFields);

    private static string Build(IEnumerable<(string Key, string[] Anchors, string Group, string GroupLabel)> plan, IReadOnlyDictionary<string, string> fields) => string.Format(System.Globalization.CultureInfo.InvariantCulture, """
        CREATE OR REPLACE FUNCTION pg_temp.eo_add_field(def jsonb, field jsonb, anchors text[], group_key text, group_label text) RETURNS jsonb
        LANGUAGE plpgsql AS $fn$
        DECLARE
            anchor text;
            gi int;
            fi int;
        BEGIN
            IF jsonb_typeof(def) IS DISTINCT FROM 'array' THEN
                RETURN def;
            END IF;
            IF EXISTS (
                SELECT 1 FROM jsonb_array_elements(def) g(v), jsonb_array_elements(CASE WHEN jsonb_typeof(g.v -> 'fields') = 'array' THEN g.v -> 'fields' ELSE '[]'::jsonb END) f(v)
                WHERE f.v ->> 'key' = field ->> 'key') THEN
                RETURN def;
            END IF;
            FOREACH anchor IN ARRAY anchors LOOP
                gi := NULL;
                SELECT g.o - 1, f.o - 1 INTO gi, fi
                FROM jsonb_array_elements(def) WITH ORDINALITY g(v, o),
                     jsonb_array_elements(CASE WHEN jsonb_typeof(g.v -> 'fields') = 'array' THEN g.v -> 'fields' ELSE '[]'::jsonb END) WITH ORDINALITY f(v, o)
                WHERE f.v ->> 'key' = split_part(anchor, ':', 1)
                ORDER BY g.o, f.o LIMIT 1;
                IF gi IS NOT NULL THEN
                    RETURN jsonb_insert(def, ARRAY[gi::text, 'fields', fi::text], field, split_part(anchor, ':', 2) = 'after');
                END IF;
            END LOOP;
            gi := NULL;
            SELECT g.o - 1 INTO gi FROM jsonb_array_elements(def) WITH ORDINALITY g(v, o) WHERE g.v ->> 'key' = group_key ORDER BY g.o LIMIT 1;
            IF gi IS NULL THEN
                RETURN def || jsonb_build_array(jsonb_build_object('key', group_key, 'label', group_label, 'fields', jsonb_build_array(field)));
            END IF;
            IF jsonb_typeof(def -> gi -> 'fields') IS DISTINCT FROM 'array' THEN
                RETURN jsonb_set(def, ARRAY[gi::text, 'fields'], jsonb_build_array(field));
            END IF;
            RETURN jsonb_set(def, ARRAY[gi::text, 'fields'], (def -> gi -> 'fields') || jsonb_build_array(field));
        END
        $fn$;

        DO $do$
        DECLARE
            r record;
            d jsonb;
        BEGIN
            FOR r IN SELECT id, definition FROM form_schemas WHERE key = 'bauakte' AND jsonb_typeof(definition) = 'array' LOOP
                d := r.definition;
        {0}
                IF d IS DISTINCT FROM r.definition THEN
                    UPDATE form_schemas SET definition = d, version = version + 1, updated_at = now() WHERE id = r.id;
                END IF;
            END LOOP;
        END
        $do$;

        DROP FUNCTION pg_temp.eo_add_field(jsonb, jsonb, text[], text, text);
        """, string.Join("\n        ", plan.Select(p =>
            $"d := pg_temp.eo_add_field(d, '{fields[p.Key].Replace("'", "''", StringComparison.Ordinal)}'::jsonb, "
            + $"ARRAY[{string.Join(", ", p.Anchors.Select(a => $"'{a}'"))}], '{p.Group}', '{p.GroupLabel}');")));
}
