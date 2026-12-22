# zugriffsschutz Specification

## Purpose

TBD - created by archiving change issue-32-rechte-je-rolle. Update Purpose after archive.

## Requirements

### Requirement: Rechte aus allen Rollen

Ein Konto hat die Summe der Rechte aller seiner Rollen. Ein Recht gilt, solange mindestens eine Rolle des Kontos es gewährt. Bei der Sammlung gilt der größere Umfang: „Alle Touren“ schlägt „Zugeordnete Touren“. Beim Umfang „Zugeordnete Touren“ zählen die Sammeltouren, die die Orga dem Konto im Benutzerformular zugeordnet hat. Ohne passendes Recht ist die Fachaktion gesperrt.

#### Scenario: Entzug einer von zwei Rollen

- **GIVEN** leitung@beispiel.de hat die Rollen Orga und Annahme, bleibt angemeldet und hat die Seite „Abholungen“ offen; orga@beispiel.de hat die Rolle Orga
- **WHEN** orga@beispiel.de nimmt leitung@beispiel.de im Benutzerformular die Rolle Orga und speichert
- **THEN** die nächste Suche von leitung@beispiel.de nach „Ahorn“ in der offenen Seite zeigt Anna Ahorn
- **AND** GET /export/registrations/csv mit dem bisherigen Cookie liefert 403 ohne Datei, und Start zeigt „Einnahmen“ und „Spenden“ nicht mehr

### Requirement: Entzug wirkt ab der nächsten Fachaktion

Der Server liest Rollen, Rechte und Tourzuordnungen bei jeder Fachaktion frisch aus dem Identity-Speicher, nicht aus dem Anmelde-Cookie. Fachaktionen sind Seite öffnen, suchen, filtern, speichern, löschen und Datei abrufen.

Zeitgrenze: Jede Fachaktion prüft ihr Recht neu, wenn sie beim Server ankommt. Steht dem Konto nach einem gespeicherten Entzug das Recht dieser Aktion aus keiner Rolle mehr zu, wird sie abgewiesen. Eine weiterhin erlaubte Aktion gelingt weiter. Das gilt auch bei weiter gültigem Cookie und in einer schon offenen Seite. Eine bereits laufende Aktion endet normal. Was schon auf dem Bildschirm steht, bleibt dort bis zur nächsten Aktion. Ein nicht gespeicherter Haken im Editor wirkt nicht.

| Konto | gespeicherte Änderung | nächste Aktion |
| --- | --- | --- |
| theke@beispiel.de mit Erfassung und Kasse | Erfassung verliert „Abholungen suchen und lesen“ | Suche gelingt über Kasse |
| theke@beispiel.de danach | Kasse verliert „Abholungen suchen und lesen“ | Suche zeigt „Kein Zugriff“; Erfassen und Einnahmen gelingen |
| leitung@beispiel.de mit Orga und Annahme | verliert die Rolle Orga | Suche gelingt über Annahme; Abholungsexport liefert 403 und keine Datei |
| team-nord@beispiel.de, Tour Nord offen | Tourteam verliert „Sammeltouren lesen“ | Suche in der Tour zeigt „Kein Zugriff“ und keine Zeilen |
| annahme@beispiel.de | Annahme bekommt „Abholungen löschen“ | Löschen gelingt; der Knopf erscheint beim nächsten Laden |

#### Scenario: Erster und letzter Entzug eines doppelt vergebenen Rechts

- **GIVEN** theke@beispiel.de hat die Rollen „Erfassung“ mit „Abholungen erfassen“ und „Abholungen suchen und lesen“ und „Kasse“ mit „Abholungen suchen und lesen“ und „Einnahmen und Spenden sehen“; theke@beispiel.de bleibt angemeldet und hat die Seite „Abholungen“ offen
- **WHEN** orga@beispiel.de nimmt „Abholungen suchen und lesen“ erst in Erfassung, dann in Kasse weg und speichert jeweils; theke@beispiel.de sucht nach jedem Speichern in der offenen Seite nach „Ahorn“
- **THEN** die erste Suche zeigt Anna Ahorn; die zweite und GET /registrations mit dem bisherigen Cookie zeigen „Kein Zugriff. Ihrem Konto fehlt das Recht „Abholungen suchen und lesen“. Bitte wenden Sie sich an die Orga.“ und keine Zeile
- **AND** danach bleibt „Abholung erfassen“ nach dem Speichern offen mit „Abholung gespeichert: Clara Ceder, Ahornweg 7. Sie steht auf Tour Nord.“ ohne Link zur Tour, und Start zeigt „Einnahmen“ und „Spenden“

### Requirement: Serverprüfung bei jedem Zugriff

Die Oberfläche blendet Menüpunkte, Knöpfe, Formate und Startabschnitte ohne Recht aus. Schutz ist erst die Serverprüfung: Blazor-Seiten rufen den Fachdienst direkt auf, also prüft jede Methode des Fachdienstes selbst vor jedem Lesen und Schreiben, ebenso jeder HTTP-Weg. Ruft eine Methode intern eine andere auf, gilt die Prüfung der äußeren Methode, und sie gibt nur die Felder zurück, die ihr Recht erlaubt; direkt aufgerufen prüft jede Methode selbst. Seiten, Fachdienst, Exporte, Vorschau und Identity-Adressen fragen denselben Entscheider.

| Bereich | Oberfläche | Server prüft |
| --- | --- | --- |
| Abholungen | Menü, „Abholung erfassen“, „Bearbeiten“, „Löschen“, „Exportieren“, „Korrigieren“ | Seiten `/registrations`, `/registration/…`; Fachdienst lesen, anlegen, ändern, löschen; `/export/registrations/…` |
| Geld | „Einnahmen“ und „Spenden“ auf Start | Summen im Fachdienst für Start |
| Sammlung | Menü, Tourkarten, Tourdetail, „Team bearbeiten“, erlaubte Formate samt Vorschau | `/collection-tours…`, `/collection-tour/…`, `/export/collectiontours/…` |
| Zettelverteilung | Menü, Tourdetail, Exporte | `/distribution-tour…`, `/export/distributiontours/…` einschließlich Sammeldruck unter `/export/distributiontours/pdf`; CSV und Excel des Tourdetails über `/export/streets/…` und die Anzahl nicht zugeordneter Straßen in der Sammelvorschau mit Straßenrecht |
| Straßen | Menü, „Zu klären“, „Straßen zuordnen“ | `/streets`, `/street/…`, `/export/streets/…` |
| Annahmestellen | Menü, Formular, Exporte | `/registration-point…`, `/export/registrationpoints/…` |
| Verwaltung | „Benutzer“, „Rollen“ | `/application-user…`, `/application-role…`, `odata/Identity/…` in beiden Schreibweisen |
| Profil | „Profil“, „Abmelden“ | `/profile`, `Account/…`, eigenes Konto unter `odata/Identity/…` |
| Technik | – | `/__ssrsreport`, `/ssrsproxy/…`, `/upload/…` |

Die Zuordnung jeder Seite, Adresse und Fachdienstmethode steht im Entwurf unter „Rechtekatalog“. Das Tourdetail und die Tourausgabe lesen den Tourkopf mit „Sammeltouren lesen“; das Bearbeitungsformular braucht zusätzlich „Sammeltouren pflegen“.

Felder je Tourausgabe:

| Ausgabe | Alle Touren | Zugeordnete Touren |
| --- | --- | --- |
| Tourdetail mit Suche | Kopf, Zähler; je Abholung Adresse, Name, Bäume, Kommentar, Telefon, E-Mail | wie links ohne E-Mail |
| PDF und seine Vorschau | Kopf, Anzahl; je Abholung Adresse, Name, Bäume, Kommentar; Summe Bäume | gleich |
| CSV und Excel einer Tour samt Vorschau | Id, Address, Customer, TreeCount, Comment, Phone, Mail | ohne Mail |
| CSV und Excel der Tourliste samt Vorschau | heutige Spalten der Tourliste | nur zugeordnete Touren |

Der Kopf besteht aus Sammeltour, Fahrzeug, Fahrer, Teamleiter und Team. Den Betrag enthält keine Tourausgabe. Vorschau und Datei zeigen für dasselbe Konto dieselben Felder.

- Seite ohne Recht: „Kein Zugriff. Ihrem Konto fehlt das Recht „<Recht>“. Bitte wenden Sie sich an die Orga.“ Ohne Anmeldung geht es wie heute zur Anmeldung, eine Adresse antwortet 401.
- Tour außerhalb des Umfangs: „Kein Zugriff. Diese Tour ist Ihrem Konto nicht zugeordnet. Bitte wenden Sie sich an die Orga.“ und keine Abholung.
- Datei ohne Recht: Status 403, keine Datei. Das gilt für jede Adressvariante, auch mit Dateinamen und Abfrageparametern. Parameter erweitern nie Umfang oder Spalten: Ein Filter, eine Sortierung oder Auswahl auf ein Feld, das die Ausgabe für dieses Konto nicht enthält, antwortet 400.
- Eine abgewiesene Änderung ändert nichts in der Datenbank.
- Nicht erlaubte Felder fehlen auch in Suche, Trefferzahl, Summen, Vorschau und Datei. Die Suche durchsucht nur angezeigte Felder.
- Auswahllisten in Formularen liefern nur, was das Formular braucht: Id und Name, bei Straßen dazu Ort, Hausnummernbereich und Tour.
- Ohne „Abholungen suchen und lesen“ wirkt „Speichern“ beim Erfassen wie „Speichern & neu“: Das Formular bleibt offen und meldet die gespeicherte Abholung. Verweise in Meldungen erscheinen nur mit passendem Recht.
- Die technischen Adressen `/__ssrsreport`, `/ssrsproxy/…` und `/upload/…` nutzt die CTM-Oberfläche nicht. Sie erreichen keine CTM-Daten an der Prüfung vorbei: Die Weiterleitung schickt Anfragen nur mit dem Cookie des Aufrufers, und Uploads legen Dateien im Webordner ab. Weil sie heute ohne Anmeldung an beliebige Adressen weiterleiten oder Dateien ablegen, brauchen sie künftig Anmeldung und „Benutzer, Rollen und Rechte verwalten“. Vor dem Einschalten und nach einem Abbruch hat niemand dieses Recht; dann antworten sie jedem Konto 403. Sie bleiben sonst unverändert.

#### Scenario: Tourteam öffnet und druckt die eigene Tour

- **GIVEN** team-nord@beispiel.de hat die Rolle Tourteam und ist Tour Nord zugeordnet; Tour Nord hat Fahrzeug „Pritsche 1“ und die Abholungen Anna Ahorn, Ahornweg 3, 2 Bäume, Telefon 0151 0000001, E-Mail anna@beispiel.de, 20 Euro, Kommentar „Baum liegt am Tor“, und Erik Eiche, Eichenstraße 12, 1 Baum, 10 Euro
- **WHEN** team-nord@beispiel.de öffnet Tour Nord und dort die Ausgabe, danach den Link von Tour Süd und /export/registrations/csv
- **THEN** Tour Nord zeigt „Pritsche 1“ und Adresse, Name, Bäume, Kommentar, Telefon, ohne E-Mail, Betrag, „Team bearbeiten“
- **AND** nur PDF ist wählbar, CSV, Excel: 403; Vorschau und PDF: Kopf, Adresse, Name, Bäume, Kommentar, „Summe Bäume: 3“; Filter auf Mail, Phone oder Donation: 400
- **AND** Tour Süd zeigt „Kein Zugriff. Diese Tour ist Ihrem Konto nicht zugeordnet. Bitte wenden Sie sich an die Orga.“ ohne Abholung; ihr PDF, /export/registrations/csv: 403 ohne Datei

### Requirement: Löschen mit Folgen

Wer eine Straße oder Annahmestelle löscht, an der Abholungen hängen, löscht diese mit. Das braucht zusätzlich „Abholungen löschen“. Fehlt es, zeigt die Rückfrage ohne Namen nur die Zahl der Abholungen, den fehlenden Rechtenamen und „Schließen“, und nichts wird gelöscht. Sammeltouren lassen sich wie heute nur leer löschen.

#### Scenario: Abgewiesenes Löschen ändert nichts

- **GIVEN** stamm@beispiel.de hat nur die Rolle „Stammdaten“ mit „Straßen lesen und ausgeben“ und „Straßen pflegen“; am Ahornweg hängt die Abholung von Anna Ahorn; der Bestand hat vier Abholungen mit 6 Bäumen und 58 Euro
- **WHEN** stamm@beispiel.de klickt beim Ahornweg „Löschen“
- **THEN** der Dialog zeigt nur „Diese Straße hat 1 Abholung. Zum Löschen fehlt Ihnen das Recht „Abholungen löschen“. Nichts wurde gelöscht.“ und „Schließen“, ohne Namen
- **AND** derselbe Aufruf direkt im Fachdienst wird mit derselben Meldung abgelehnt
- **AND** die Datenbank hat weiter den Ahornweg und vier Abholungen mit 6 Bäumen und 58 Euro
