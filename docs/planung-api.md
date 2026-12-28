# Planungs-API: Disponenten-Cockpit und Schnelldisposition

Gemeinsame Endpunkte für das Web-Cockpit (`/planung/cockpit`) und die Schnelldisposition in den Apps.
Basis `/api/v1/planning`. Lesen braucht `planning.read`, alles Ändernde `planning.manage` (sonst 403).
`{day}` ist `JJJJ-MM-TT`, `heute` oder `morgen`. Fehler kommen als Problem-JSON mit `code`
(`VALIDATION_FAILED` 422, `NOT_FOUND`/`BAUAKTE_NOT_FOUND` 404, `INVALID_DAY`/`INVALID_RANGE` 400).
Vertrag: `contracts/openapi/` (Operation-IDs in Klammern).

## Lesen

| Methode | Pfad | Zweck |
|---|---|---|
| GET | `/day/{day}` (`GetDayPlan`) | **Wer fährt wohin je Kolonne**: `crews[]` mit `members[]` (inkl. `absenceNote`), `vehicles[]`, `rosterChanged`, `isMine`, `stops[]` in Fahrtreihenfolge (`order`, `startTime`, `endTime`, `activity`, `title`, `address`, `latitude/longitude`, `siteContactName/Phone`, `navigationUrl`, `notes`, `people`, `warnings`, `change` = `new`/`changed`/leer, `version`); dazu `withoutCrew[]`, `absent[]`, `free[]`, `myCrewIds`, `canPlan`, `holiday`, `release` |
| GET | `/cockpit?from&to` (`GetPlanningCockpit`) | Kolonnen × Tage (≤ 62 Tage): je Zelle Besetzung, Fahrzeuge, `assignmentIds` (sortiert), `plannedMinutes`/`capacityMinutes` (8 h), `availableMembers`, `warnings` (Doppelbelegung, Abwesenheit, Gerät bei anderer Kolonne, Wochenende/Feiertag); `days[]` mit `isWorkday`, `holiday`, `release`; `assignments[]` wie `/range` (+ `sequence`, `change`) |
| GET | `/backlog` | Vorrat ungeplanter Bauvorhaben (bestehend) |
| GET | `/today?day=` (`GetToday`) | **Heute** (Web, iOS, Android): `mine[]` (eigene Einsätze aus der Tagesbesetzung, je Einsatz Uhrzeit, Baustelle, `address`, `navigationUrl`, `people[]`, `resources[]`, `crewName`, `conflicts[]`), `upcoming[]` (eigene Einsätze der nächsten 14 Tage, höchstens 10), `myAbsence`, `holiday`, `released`, `canPlan`; mit `planning.manage` zusätzlich `overview` (alle Einsätze des Tages mit Besetzung, `unstaffed`, `withConflicts`, `absent[]`, `free[]`) |

`release` (je Tag): `releasedAt`, `releasedByName`, `note`, `changedCount` (neu + geändert + entfernt seit Freigabe), `removed[]` (`assignmentId`, `title`, `crewName`, `activity`). `null` = Tag noch nicht freigegeben (Entwurf).

## Ändern

| Methode | Pfad | Body | Antwort |
|---|---|---|---|
| POST | `/batch` (`ApplyPlanBatch`) | `{ operations: [...], dryRun }` | `{ assignments[], deletedIds[], warnings[], dryRun }` |
| POST | `/check?id=` (`CheckAssignment`) | wie `PUT /assignments/{id}` | `{ warnings[] }` – nichts gespeichert |
| POST | `/assignments/{id}/next-free-day` | `{}` | `AssignmentView` am nächsten freien Arbeitstag der Kolonne |
| PUT | `/crews/{crewId}/days/{day}/order` (`OrderCrewStops`) | `{ assignmentIds: [...], startTimes?: ["06:30:00", null, ...] }` | `DayPlan` |
| PUT | `/crews/{crewId}/days/{day}/roster` (`SaveCrewRoster`) | `{ memberUserIds, resourceIds, note }` | Zelle (`CockpitCell`) |
| DELETE | `/crews/{crewId}/days/{day}/roster` | – | 204, Vorbesetzung des Tages entfernt (Einsätze behalten ihre Besetzung) |
| POST | `/staffing/copy` (`CopyStaffing`) | `{ sourceFrom, targetFrom, days = 1 (1 bis 14), overwrite = false }` | `{ assignments, rosters, skipped }` |
| POST | `/crews/{crewId}/days/{day}/swap` (`SwapCrewRoster`) | `{ fromUserId?, toUserId?, fromResourceId?, toResourceId?, exchange = true }` | `DayPlan` |
| POST | `/days/{day}/swap-crews` (`SwapCrews`) | `{ crewA, crewB }` | `DayPlan` |
| POST | `/releases` (`ReleasePlan`) | `{ from, to, note? }` | `PlanReleaseInfo[]` |
| DELETE | `/releases/{day}` | – | 204 |

Bestehend und weiter gültig: `PUT /assignments/{id}` (anlegen/ändern), `POST /assignments/{id}/move`,
`DELETE /assignments/{id}`, `GET/POST /dispatch/{day}` („Wer fährt wohin“ nach Baustellen, Ziehen von Personen/Fahrzeugen).

### Interne Bereiche (VERW, LAGER, SCHULUNG)

Interne Planbereiche sind Stammdaten je Mandant (`internal_areas`: `code` bis 6 Zeichen, Großbuchstaben und Ziffern,
eindeutig; `name`, `color`, `isActive`, `sortOrder`). Ab Werk legt die Migration **VERW Verwaltung** an
(`01a20000-0000-7000-8000-000000000001`). Einplanungen darauf liegen getrennt von den Einsätzen in
`internal_assignments` (ein Eintrag je Bereich, Tag und Zeit mit `userIds[]`), damit ältere App-Versionen, die eine
Bauakte je Einsatz erwarten, unverändert weiterlaufen.

| Methode | Pfad | Recht | Zweck |
|---|---|---|---|
| GET | `/areas?all=` (`ListInternalAreas`) | `planning.read` | aktive Bereiche (mit `all=true` auch inaktive), sortiert |
| PUT | `/areas/{id}` (`SaveInternalArea`) | `settings.manage` | anlegen oder ändern `{ code, name, color?, isActive, sortOrder }`; 409 `AREA_CODE_TAKEN` |
| DELETE | `/areas/{id}` | `settings.manage` | 204; 409 `AREA_IN_USE`, solange Einplanungen bestehen (dann deaktivieren) |
| GET | `/internal?from&to` | `planning.read` | Einplanungen im Zeitraum (≤ 62 Tage) |
| POST | `/internal` (`PlanInternal`) | `planning.manage` | `{ areaId, userIds[], days[], startTime?, endTime?, notes?, dryRun, ids? }`: je Tag ein Eintrag, gleicher Bereich und gleiche Zeit werden ergänzt; Antwort `{ items[], warnings[], dryRun }`; 404 `AREA_NOT_FOUND` |
| PUT | `/internal/{id}` (`SaveInternalAssignment`) | `planning.manage` | Eintrag anlegen oder ersetzen `{ areaId, day, startTime, endTime, userIds, notes }` (Person herausnehmen, Rückgängig) |
| DELETE | `/internal/{id}` (`DeleteInternalAssignment`) | `planning.manage` | 204 |

`InternalAssignmentView`: `id`, `areaId`, `areaCode`, `areaName`, `areaColor`, `day`, `startTime`/`endTime` (leer =
ganztags), `people[]`, `notes`, `warnings[]`, `conflicts[]` (wie bei Einsätzen: `double` mit Baustelle oder anderem
Bereich zur selben Zeit, `absence`, `appointment`), `version`. Die Einträge stehen zusätzlich in `/range` und `/mine`
(`internal[]`, für `/mine` nur die eigenen), `/cockpit` (`internal[]`, `areas[]`), `/day/{day}` (`internal[]`),
`/today` (`mineInternal[]`, `upcomingInternal[]`, `overview.internal[]`; Personen auf einem Bereich zählen nicht als
frei) und in der Kalenderebene `planning` (`kind = "internal"`, ohne Bauakte, nicht verschiebbar). Einsätze melden
eine Doppelbelegung mit einem Bereich als Konflikt `double` („… ist zur selben Zeit für VERW eingeplant.“). Alle
Planausdrucke zeigen die Bereiche (Wochenplan als eigenes Kästchen mit Kürzel, Plantafel als Zeile bzw. Karte,
Tageseinteilung als Zeile). Stundenzettel übernehmen sie nicht.

### Standard-Arbeitsplan

Wiederkehrende Einplanungen einzelner Personen auf einen internen Bereich, z. B. „montags und mittwochs 09:00 bis
15:00 Uhr in VERW“. Gespeichert werden nur die Regeln (`standard_plan_rules`: `userId`, `areaId`, `weekdays` als
Bitmaske Mo = 1 bis So = 64, `startTime`/`endTime` oder ganztags, `validFrom`/`validTo`, `notes`) und Ausnahmen je Tag
(`standard_plan_skips`, eindeutig je Regel und Tag). Die Einträge entstehen erst beim Lesen in `PlanningService.RangeAsync`
und stehen damit ohne Speichern überall, wo interne Einträge stehen (`/range`, `/mine`, `/cockpit`, `/day/{day}`,
`/today`, `/internal`, Kalenderebene, Wochenplan, Plantafel, Tageseinteilung, Apps). Sie tragen `standardRuleId` und eine
feste Kennung je Regel und Tag (12 Byte SHA-256 der Regel plus Tagesnummer), damit Apps und Web sie wie gewöhnliche
Einträge behandeln können.

Vorrang (der Eintrag entfällt an diesem Tag): Ausnahme, Feiertag des Bundeslandes, jede Abwesenheit (auch halbtags), ein
Einsatz auf einer Baustelle mit der Person, ein eigener Eintrag der Person auf einem Bereich zur überlappenden Zeit.
Überschneiden sich zwei Regeln einer Person im selben Bereich, gilt die zuletzt geänderte. Inaktive Benutzer und Bereiche
erzeugen keine Einträge. `POST /internal` mit Uhrzeit ersetzt überlappende Einträge derselben Personen im Bereich.
Die Druckpläne (`print.pdf`, `work-plan.pdf`, `timeline.pdf`) tragen `Cache-Control: private, no-store`.

| Methode | Pfad (`/api/v1/planning/standard`) | Recht | Zweck |
|---|---|---|---|
| GET | `?userId&all` | `planning.read` | Regeln (ohne `all` nur noch gültige), mit `summary` wie „Mo, Mi 09:00 bis 15:00 Uhr, VERW“ |
| PUT | `/{id}` (`SaveStandardPlanRule`) | `planning.manage` | Regel anlegen oder ändern; `replaceExisting` ersetzt eigene Einträge der Person im Bereich ab heute (geänderte Tage der Regel, überlappende Zeiten), `replacesRuleId` löst eine bisherige Regel ab `validFrom` ab (sie endet am Vortag, ihre Ausnahmen gehen über); 404 `AREA_NOT_FOUND`, 422 bei ungültigen Angaben oder Wechsel der Person |
| DELETE | `/{id}` | `planning.manage` | Regel samt Ausnahmen löschen |
| POST | `/{id}/skip` `{ day }` | `planning.manage` | Ausnahme: an diesem Tag nicht |
| DELETE | `/{id}/skip/{day}` | `planning.manage` | Ausnahme aufheben (Rückgängig) |
| POST | `/{id}/end` `{ day }` | `planning.manage` | Regel endet am Vortag von `day` |

Bestehende Endpunkte verstehen die festen Kennungen: `DELETE /internal/{id}` legt die Ausnahme an, `PUT /internal/{id}`
legt die Ausnahme an und speichert einen gewöhnlichen Eintrag unter derselben Kennung (Ändern nur dieses Tages). Ein
Bereich mit Regeln lässt sich nicht löschen (409).

### Tagesarbeitszeit

`GET/PUT /api/v1/settings` enthält `planning { dayStart, dayEnd, breakRule }` (Vorgabe 06:30 bis 15:00 Uhr, auf
5 Minuten gerundet, `breakRule = "law"`: gesetzliches Minimum nach § 4 ArbZG). Neue Einsätze ohne Uhrzeit bekommen diese
Zeiten: Schnelldisposition (`/dispatch/...` ohne `startTime`), Web (Cockpit, Kolonnenplanung, Einsatzdialog) und Apps
(lesen die Einstellung beim Abgleich und speichern sie für den Offline-Betrieb).

### Entplanen und Benachrichtigung

Entplanen ist im Web eine gewöhnliche Änderung: `move` mit `staffUserIds` ohne die Person (Batch), bei der Vorbesetzung
`PUT /crews/{crewId}/days/{day}/roster`, bei Bereichen `PUT` bzw. `DELETE /internal/{id}`; Rückgängig stellt den vorigen
Stand mit denselben Aufrufen wieder her. Die Freigabe (`POST /releases`) merkt sich je Einsatz die Besetzung (`people`
im Stand); wer seit der letzten Freigabe aus einem Einsatz genommen wurde, erhält bei der nächsten Freigabe die
Benachrichtigung **Nicht mehr eingeplant** (Kategorie Planung, Push und Postfach).

### Datenschutz in Ausdrucken

Alle Plan-PDFs (Plantafel, Wochenplan, Tageseinteilung, Arbeitsplan, „Wer fährt wohin“) und die Druckansicht der
Tagesübersicht nennen bei Abwesenheiten nur neutral **Abwesend** (Kürzel „A“, einheitlich grau), nie die Art, auch
nicht für Berechtigte; Termine bleiben „Termin“. Die Bildschirmansichten zeigen die Art weiter nach Recht
(`absence.reasons`).

### Batch-Operationen (alles oder nichts)

```json
{ "operations": [
  { "op": "upsert", "id": "<neue uuid>", "assignment": { "bauakteId": "…", "day": "2026-11-04", "crewId": "…",
    "startTime": "07:00:00", "endTime": null, "activity": "Estrich einbringen", "kind": "screed" }, "sequence": 1 },
  { "op": "move", "id": "…", "day": "2026-11-05", "changeCrew": true, "crewId": "…", "setTime": true,
    "startTime": "10:00:00", "endTime": "14:00:00", "sequence": 2 },
  { "op": "delete", "id": "…" }
], "dryRun": false }
```

- `move` ändert nur, was angegeben ist (`day`, Kolonne nur mit `changeCrew`, Uhrzeit nur mit `setTime`, `sequence`).
- `dryRun: true` liefert die Einsätze mit Konflikthinweisen, ohne zu speichern (Vorschau beim Ziehen).
- Ein Fehler in einem Schritt (404/422) nimmt alle Schritte zurück.
- Rückgängig: Client schickt die Gegenoperationen (z. B. `upsert` mit dem alten Stand, `delete` des neu angelegten).

### Tagesbesetzung

Personen sind nicht fest einer Kolonne zugeordnet. Jeder Einsatz trägt seine vollständige Tagesbesetzung in `people`
(gespeichert in `userIds`); sie allein bestimmt Konfliktprüfung, „Meine Einsätze“ (`/mine`, `/today`), Sichtbarkeit der
Bauakte, Benachrichtigungen und die Vorbelegung der Stundenzettel. Die Mitglieder einer Kolonne sind nur noch
**Stammbesetzung** (Vorschlag), der Kolonnenführer heißt in der Oberfläche **Verantwortlich**; beides ist optional.

- `PUT /assignments/{id}` mit `staffUserIds` setzt die Tagesbesetzung vollständig (aktuelle Clients). Ohne `staffUserIds`
  (ältere Clients) gilt: ein bestehender Einsatz derselben Kolonne am selben Tag behält seine Besetzung plus `userIds`,
  ohne `excludedUserIds`; sonst der Vorschlag der Kolonne (Vorbesetzung des Tages, Besetzung anderer Einsätze der
  Kolonne am Tag, sonst Stammbesetzung) ohne `excludedUserIds` plus `userIds`. `excludedUserIds` ist veraltet und immer leer.
- Batch-`move` nimmt optional `staffUserIds` (vollständige Besetzung) an.
- `roster` (Vorbesetzung) hält die Besetzung einer Kolonne für einen Tag fest, auch ohne Einsatz, und überträgt sie auf
  alle Einsätze der Kolonne an dem Tag. `swap` ändert sie; ist der Neue an dem Tag bei einer anderen Kolonne eingeteilt,
  wechselt er von dort, und mit `exchange` geht der Bisherige im Gegenzug dorthin.
- `staffing/copy` übernimmt die Besetzung vom Vortag bzw. aus der Vorwoche; ohne `overwrite` bleiben besetzte Einsätze
  unverändert (`skipped`).
- Konflikte stehen strukturiert in `conflicts[]` (`userId`, `kind` = `double`/`absence`/`appointment`, `text`,
  `otherAssignmentId`) und wie bisher als Text in `warnings`. Einsätze derselben Kolonne am Tag (Tour) gelten nicht als
  Doppelbelegung; ein Einsatz einer Kolonne ohne Personen meldet „Noch niemand eingeteilt.“
- Migration `TagesbesetzungImEinsatz`: Die bisher wirksame Besetzung (Vorbesetzung bzw. Kolonnenmitglieder ohne
  Ausnahmen, plus Zusatzpersonen) wurde in alle bestehenden Einsätze übernommen; die Mitglieder bleiben als Stammbesetzung.

### Freigabe

`POST /releases` hält den Stand der Einsätze je Tag fest. Danach geänderte oder neue Einsätze tragen `change`, entfernte stehen in
`release.removed`. Erneutes Freigeben setzt den Stand neu. Der Plan bleibt für Mitarbeiter auch vor der Freigabe sichtbar
(als Entwurf zu kennzeichnen: `release == null`); Push-Benachrichtigungen gibt es noch nicht – Apps zeigen `changedCount` an.

### Wochenende im Web-Cockpit

Das Cockpit lädt immer den vollen Zeitraum (Mo–So bzw. den ganzen Monat), zeigt Sa/So aber standardmäßig nicht an
(Umschalter „Darstellung → Wochenende anzeigen“, Taste W; gemerkt je Benutzer im Browser unter `eo.cockpit.weekend.<userId>`).
Samstage und Sonntage mit Einsätzen bleiben trotzdem sichtbar und sind im Tageskopf als „Wochenende“ markiert; die
Tagesansicht blättert ohne Wochenende von Freitag auf Montag, „einen Tag später“ verschiebt entsprechend. Der Wochenplan-PDF
(`/print.pdf?weekend=`) folgt der Einstellung.
