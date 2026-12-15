namespace EstrichOne.Api.Infrastructure.Persistence;

/// <summary>
/// Datenumstellung „Art der Fußbodenheizung“ (Migration ArtDerFussbodenheizung) für gespeicherte Formulare:
/// <list type="bullet">
/// <item>„bauakte“: Das eingebaute Feld „heatingType“ erscheint nur bei Fußbodenheizung „ja“ (showIf, fest wie Typ und Ablage) und steht
/// direkt unter „Fußbodenheizung“. Die Beschriftung wechselt nur, wenn sie noch der früheren Vorgabe „Art der Heizung“ entspricht; eine
/// eigene Beschriftung bleibt. Fehlt das Feld (im Designer entfernt), bleibt es weg.</item>
/// <item>„erstbegehung“: Unter dem Ja/Nein-Feld zur Fußbodenheizung (Ziel <c>project.underfloorHeating</c>) kommt die Auswahl
/// „Art der Fußbodenheizung“ mit Ziel <c>project.heatingType</c> dazu, sofern das Formular noch keine Angabe dazu hat.</item>
/// </list>
/// Das SQL ist wiederholbar: Ein zweiter Lauf findet nichts mehr.
/// </summary>
public static class HeatingTypeFormUpgrade
{
    public const string Label = "Art der Fußbodenheizung";

    /// <summary>Neues Feld der Erstbegehung wie im Formular-Designer gespeichert (siehe Test); showIf setzt das SQL auf den Schlüssel des Ja/Nein-Feldes.</summary>
    public const string InspectionField = """{"key":"heatingType","label":"Art der Fußbodenheizung","type":"select","path":null,"list":"heatingType","unit":null,"required":false,"help":null,"badge":false,"builtin":false,"photos":false,"target":"project.heatingType","showIf":"underfloorHeating"}""";

    public static readonly string Sql = """
        CREATE OR REPLACE FUNCTION pg_temp.eo_field_pos(def jsonb, by_key text, by_target text) RETURNS int[]
        LANGUAGE sql AS $fn$
            SELECT ARRAY[(g.o - 1)::int, (f.o - 1)::int]
            FROM jsonb_array_elements(def) WITH ORDINALITY g(v, o),
                 jsonb_array_elements(CASE WHEN jsonb_typeof(g.v -> 'fields') = 'array' THEN g.v -> 'fields' ELSE '[]'::jsonb END) WITH ORDINALITY f(v, o)
            WHERE (by_key IS NOT NULL AND f.v ->> 'key' = by_key) OR (by_target IS NOT NULL AND f.v ->> 'target' = by_target)
            ORDER BY g.o, f.o LIMIT 1
        $fn$;

        CREATE OR REPLACE FUNCTION pg_temp.eo_heating_bauakte(def jsonb) RETURNS jsonb
        LANGUAGE plpgsql AS $fn$
        DECLARE
            pos int[];
            owner int[];
            field jsonb;
            moved jsonb;
        BEGIN
            IF jsonb_typeof(def) IS DISTINCT FROM 'array' THEN
                RETURN def;
            END IF;
            pos := pg_temp.eo_field_pos(def, 'heatingType', NULL);
            IF pos IS NULL THEN
                RETURN def;
            END IF;
            field := def -> pos[1] -> 'fields' -> pos[2];
            field := jsonb_set(field, '{showIf}', '"underfloorHeating"'::jsonb, true);
            IF field ->> 'label' = 'Art der Heizung' THEN
                field := jsonb_set(field, '{label}', to_jsonb('Art der Fußbodenheizung'::text), true);
            END IF;
            owner := pg_temp.eo_field_pos(def, 'underfloorHeating', NULL);
            IF owner IS NULL OR (owner[1] = pos[1] AND owner[2] + 1 = pos[2]) THEN
                RETURN jsonb_set(def, ARRAY[pos[1]::text, 'fields', pos[2]::text], field);
            END IF;
            moved := def #- ARRAY[pos[1]::text, 'fields', pos[2]::text];
            owner := pg_temp.eo_field_pos(moved, 'underfloorHeating', NULL);
            RETURN jsonb_insert(moved, ARRAY[owner[1]::text, 'fields', owner[2]::text], field, true);
        END
        $fn$;

        CREATE OR REPLACE FUNCTION pg_temp.eo_heating_inspection(def jsonb, field jsonb) RETURNS jsonb
        LANGUAGE plpgsql AS $fn$
        DECLARE
            owner int[];
        BEGIN
            IF jsonb_typeof(def) IS DISTINCT FROM 'array' OR pg_temp.eo_field_pos(def, 'heatingType', 'project.heatingType') IS NOT NULL THEN
                RETURN def;
            END IF;
            owner := pg_temp.eo_field_pos(def, NULL, 'project.underfloorHeating');
            IF owner IS NULL OR def -> owner[1] -> 'fields' -> owner[2] ->> 'type' IS DISTINCT FROM 'boolean' THEN
                RETURN def;
            END IF;
            field := jsonb_set(field, '{showIf}', to_jsonb(def -> owner[1] -> 'fields' -> owner[2] ->> 'key'), true);
            RETURN jsonb_insert(def, ARRAY[owner[1]::text, 'fields', owner[2]::text], field, true);
        END
        $fn$;

        DO $do$
        DECLARE
            r record;
            d jsonb;
        BEGIN
            FOR r IN SELECT id, key, definition FROM form_schemas WHERE key IN ('bauakte', 'erstbegehung') AND jsonb_typeof(definition) = 'array' LOOP
                IF r.key = 'bauakte' THEN
                    d := pg_temp.eo_heating_bauakte(r.definition);
                ELSE
                    d := pg_temp.eo_heating_inspection(r.definition, '__FIELD__'::jsonb);
                END IF;
                IF d IS DISTINCT FROM r.definition THEN
                    UPDATE form_schemas SET definition = d, version = version + 1, updated_at = now() WHERE id = r.id;
                END IF;
            END LOOP;
        END
        $do$;

        DROP FUNCTION pg_temp.eo_heating_inspection(jsonb, jsonb);
        DROP FUNCTION pg_temp.eo_heating_bauakte(jsonb);
        DROP FUNCTION pg_temp.eo_field_pos(jsonb, text, text);
        """.Replace("__FIELD__", InspectionField.Replace("'", "''", StringComparison.Ordinal), StringComparison.Ordinal);
}
