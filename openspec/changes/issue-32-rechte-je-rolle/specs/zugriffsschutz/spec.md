## ADDED Requirements

### Requirement: Rechte aus allen Rollen

Ein Konto hat die Summe der Rechte aller seiner Rollen. Bei der Sammlung gilt der größere Umfang: „Alle Touren“ schlägt „Zugeordnete Touren“. Beim Umfang „Zugeordnete Touren“ zählen die Sammeltouren, die die Orga dem Konto im Benutzerformular zugeordnet hat. Ohne passendes Recht ist die Fachaktion gesperrt. Gilt ein Recht nur für zugeordnete Touren, fehlt die E-Mail in Tourdetail, Suche, Trefferzahl und Datei.

#### Scenario: Mehrfachrolle mit zugeordneter Tour

- **GIVEN** springer@beispiel.de hat die Rollen Annahme und Tourteam und ist Tour Süd zugeordnet; Tour Süd hat Berta Birke, Birkenallee 5, Telefon 0151 0000003, E-Mail berta@beispiel.de, und Kurt Kastanie, Kastanienweg 8
- **WHEN** springer@beispiel.de öffnet das Tourdetail von Tour Süd
- **THEN** das Tourdetail zeigt beide Abholungen mit Adresse, Name, Bäumen, Kommentar und Telefon, aber weder Spalte noch Wert „E-Mail“
- **AND** eine Suche dort nach „berta@beispiel.de“ zeigt 0 Treffer
- **AND** das Menü zeigt „Abholung erfassen“, „Abholungen“ und „Sammlung“, nicht „Straßen“, und das Tourdetail von Tour Nord zeigt „Kein Zugriff“

### Requirement: Entzug wirkt ab der nächsten Fachaktion

Der Server liest Rollen, Rechte und Tourzuordnungen bei jeder Fachaktion frisch aus dem Identity-Speicher, nicht aus dem Anmelde-Cookie. Fachaktionen sind Seite öffnen, suchen, filtern, speichern, löschen und Datei abrufen.

Zeitgrenze: Eine Fachaktion, die nach dem Speichern eines Entzugs beim Server ankommt, wird abgewiesen. Das gilt auch bei weiter gültigem Cookie und in einer schon offenen Seite. Eine bereits laufende Aktion endet normal. Was schon auf dem Bildschirm steht, bleibt dort bis zur nächsten Aktion. Ein nicht gespeicherter Haken im Editor wirkt nicht.

| Konto | gespeicherte Änderung | nächste Aktion |
| --- | --- | --- |
| team-nord@beispiel.de, Tour Nord offen | Tourteam verliert „Sammeltouren lesen“ | Suche in der Tour zeigt „Kein Zugriff“ und keine Zeilen |
| leitung@beispiel.de mit Orga und Annahme | verliert die Rolle Orga | Suche in Abholungen gelingt über Annahme; Abholungsexport liefert 403 und keine Datei |
| springer@beispiel.de mit Annahme und Tourteam, Tour Süd | keine | Erfassen gelingt; Tour Süd ohne E-Mail; Tour Nord zeigt „Kein Zugriff“ |
| annahme@beispiel.de | Annahme bekommt „Abholungen löschen“ | Löschen gelingt; der Knopf erscheint beim nächsten Laden |

#### Scenario: Entzug einer von zwei Rollen

- **GIVEN** leitung@beispiel.de hat die Rollen Orga und Annahme und hat die Seite „Abholungen“ offen
- **WHEN** orga@beispiel.de entzieht leitung@beispiel.de im Benutzerformular die Rolle Orga und speichert
- **THEN** die nächste Suche von leitung@beispiel.de in der offenen Seite nach „Ahorn“ zeigt Anna Ahorn
- **AND** GET /export/registrations/csv mit dem bisherigen Cookie von leitung@beispiel.de liefert 403 und keine Datei
- **AND** /application-users zeigt leitung@beispiel.de „Kein Zugriff“

#### Scenario: Entzug eines Rechts bei offener Seite

- **GIVEN** team-nord@beispiel.de hat das Tourdetail von Tour Nord offen und sieht Anna Ahorn und Erik Eiche
- **WHEN** orga@beispiel.de nimmt in der Rolle Tourteam die Haken bei „Tour als PDF ausdrucken“ und „Sammeltouren lesen“ weg und speichert
- **THEN** die nächste Suche von team-nord@beispiel.de in der offenen Seite nach „Ahorn“ zeigt „Kein Zugriff. Ihrem Konto fehlt das Recht „Sammeltouren lesen“. Bitte wenden Sie sich an die Orga.“ und keine Zeile
- **AND** der PDF-Export von Tour Nord mit dem bisherigen Cookie liefert 403

### Requirement: Serverprüfung bei jedem Zugriff

Die Oberfläche blendet Menüpunkte, Knöpfe, Formate und Startabschnitte ohne Recht aus. Schutz ist erst die Serverprüfung: Blazor-Seiten rufen den Fachdienst direkt auf, also prüft der Fachdienst selbst vor jedem Lesen und Schreiben, ebenso jeder HTTP-Weg. Seiten, Fachdienst, Exporte, Vorschau und Identity-Adressen fragen denselben Entscheider.

| Bereich | Oberfläche | Server prüft |
| --- | --- | --- |
| Abholungen | Menü, „Abholung erfassen“, „Bearbeiten“, „Löschen“, „Exportieren“, „Korrigieren“ | Seiten `/registrations`, `/registration/…`; Fachdienst lesen, anlegen, ändern, löschen; `/export/registrations/…` |
| Geld | „Einnahmen“ und „Spenden“ auf Start | Summen im Fachdienst für Start |
| Sammlung | Menü, Tourkarten, „Team bearbeiten“, erlaubte Formate samt Vorschau | `/collection-tours…`, `/collection-tour/…`, `/export/collectiontours/…` |
| Zettelverteilung | Menü, Tourdetail, Exporte | `/distribution-tour…`, `/export/distributiontours/…`; CSV und Excel des Tourdetails über `/export/streets/…` mit Straßenrecht |
| Straßen | Menü, „Zu klären“, „Straßen zuordnen“ | `/streets`, `/street/…`, `/export/streets/…` |
| Annahmestellen | Menü, Formular, Exporte | `/registration-point…`, `/export/registrationpoints/…` |
| Verwaltung | „Benutzer“, „Rollen“ | `/application-user…`, `/application-role…`, `odata/Identity/…` |
| Profil | „Profil“, „Abmelden“ | `/profile`, `Account/…`, eigenes Konto unter `odata/Identity/…` |
| entfällt | – | `/__ssrsreport`, `/ssrsproxy/…`, `/upload/…` |

Die Zuordnung jeder Seite, Adresse und Fachdienstmethode steht im Entwurf unter „Rechtekatalog“.

- Seite ohne Recht: „Kein Zugriff. Ihrem Konto fehlt das Recht „<Recht>“. Bitte wenden Sie sich an die Orga.“ Ohne Anmeldung geht es wie heute zur Anmeldung, eine Adresse antwortet 401.
- Datei ohne Recht: Status 403, keine Datei. Das gilt für jede Adressvariante, auch mit Dateinamen und Abfrageparametern. Parameter erweitern nie Umfang oder Spalten; ein Filter auf ein nicht erlaubtes Feld antwortet 400.
- Eine abgewiesene Änderung ändert nichts in der Datenbank.
- Nicht erlaubte Felder fehlen auch in Suche, Trefferzahl, Summen, Vorschau und Datei.
- Auswahllisten in Formularen liefern nur, was das Formular braucht: Id und Name, bei Straßen dazu Ort, Hausnummernbereich und Tour.
- Die ungenutzten technischen Adressen `/__ssrsreport`, `/ssrsproxy/…` und `/upload/…` antworten 404, auch für die Orga.

#### Scenario: Direkte Dateiadressen für das Tourteam

- **GIVEN** team-nord@beispiel.de hat die Rolle Tourteam, ist Tour Nord zugeordnet und gültig angemeldet
- **WHEN** ein Test ruft als team-nord@beispiel.de die Exportadressen direkt auf
- **THEN** das PDF von Tour Nord kommt mit Status 200 und enthält Anna Ahorn und Erik Eiche ohne Telefon und E-Mail, auch unter der Adresse mit Dateinamen
- **AND** CSV und Excel von Tour Nord, das PDF von Tour Süd, /export/registrations/csv und /export/streets/csv(fileName='Strassen') liefern 403 ohne Dateiinhalt
- **AND** das PDF von Tour Nord mit dem Filter „Mail ne null“ liefert 400

#### Scenario: Abgewiesenes Löschen ändert nichts

- **GIVEN** annahme@beispiel.de hat die Rolle Annahme; der Bestand hat vier Abholungen mit 6 Bäumen und 58 Euro
- **WHEN** ein Test ruft als annahme@beispiel.de das Löschen von Anna Ahorn direkt im Fachdienst auf, ohne Oberfläche
- **THEN** der Aufruf wird mit „Ihrem Konto fehlt das Recht „Abholungen löschen“.“ abgelehnt
- **AND** die Datenbank hat weiter vier Abholungen mit 6 Bäumen und 58 Euro
- **AND** die Abholungsliste zeigt annahme@beispiel.de keinen Knopf „Löschen“

### Requirement: Löschen mit Folgen

Wer eine Straße oder Annahmestelle löscht, an der Abholungen hängen, löscht diese mit. Das braucht zusätzlich „Abholungen löschen“. Fehlt es, zeigt die Rückfrage ohne Namen nur die Zahl der Abholungen, den fehlenden Rechtenamen und „Schließen“, und nichts wird gelöscht. Sammeltouren lassen sich wie heute nur leer löschen.

#### Scenario: Straße mit Abholung ohne Löschrecht für Abholungen

- **GIVEN** stamm@beispiel.de hat nur die Rolle „Stammdaten“ mit „Straßen lesen und ausgeben“ und „Straßen pflegen“; am Ahornweg hängt die Abholung von Anna Ahorn
- **WHEN** stamm@beispiel.de klickt beim Ahornweg „Löschen“
- **THEN** der Dialog zeigt nur „Diese Straße hat 1 Abholung. Zum Löschen fehlt Ihnen das Recht „Abholungen löschen“. Nichts wurde gelöscht.“ und „Schließen“, ohne Namen
- **AND** Ahornweg und Anna Ahorn bestehen weiter, und derselbe Aufruf direkt im Fachdienst wird ebenso abgelehnt
