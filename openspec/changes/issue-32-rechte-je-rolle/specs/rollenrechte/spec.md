## ADDED Requirements

### Requirement: Rechtekatalog

Der Christbaum Manager kennt genau diese 17 Fachrechte in sieben Bereichen. Jedes Recht hat eine feste Kennung; Bezeichnung und Wirkung stehen so im Editor und im Profil.

| Kennung | Bezeichnung | Bereich | Wirkung |
| --- | --- | --- | --- |
| `abholungen.erfassen` | Abholungen erfassen | Abholungen | Neue Abholung samt Betrag anlegen. Auswahl aller Annahmestellen und Straßen, Tour in der Meldung, nur selbst Erfasstes dieser Sitzung. |
| `abholungen.lesen` | Abholungen suchen und lesen | Abholungen | Liste, Suche, Filter und Trefferzahl mit allen Feldern samt Telefon, E-Mail und Betrag; auf Start Bäume je Tag und Annahmestelle, zuletzt Erfasstes. |
| `abholungen.aendern` | Abholungen korrigieren | Abholungen | Abholung öffnen und jedes Feld samt Betrag ändern, auch über „Korrigieren“ im Tourdetail. |
| `abholungen.loeschen` | Abholungen löschen | Abholungen | Abholung endgültig löschen. Nötig auch, um eine Straße oder Annahmestelle mit Abholungen zu löschen. |
| `abholungen.exportieren` | Abholungen als Datei ausgeben | Abholungen | CSV und Excel der Abholungsliste mit allen 20 Spalten samt Telefon, E-Mail und Betrag. |
| `geld.kennzahlen` | Einnahmen und Spenden sehen | Geld | Auf Start die Summen „Einnahmen“ und „Spenden“ und ihr Verlauf je Tag. |
| `sammlung.lesen` | Sammeltouren lesen | Sammlung | Tourkarten auf Start, Tourliste, Tourdetail mit Suche. Bei zugeordneten Touren nur diese und ohne E-Mail. |
| `sammlung.ausdruck` | Tour als PDF ausdrucken | Sammlung | PDF des Tourdetails: Adresse, Name, Bäume, Kommentar, Summe; ohne Telefon und E-Mail. |
| `sammlung.exportieren` | Sammellisten als Datei ausgeben | Sammlung | CSV und Excel von Tourliste und Tourdetail samt Vorschau, mit Telefon und E-Mail; bei zugeordneten Touren ohne E-Mail. |
| `sammlung.pflegen` | Sammeltouren pflegen | Sammlung | Touren anlegen, Name, Team und Fahrzeug ändern, leere Touren löschen. Nur mit Umfang „Alle Touren“. |
| `zettel.lesen` | Zettelverteilung lesen und ausgeben | Zettelverteilung | Zetteltouren mit Straßen und Zettelzahl, Tourliste als CSV und Excel, Tourdetail als PDF. |
| `zettel.pflegen` | Zettelverteilung pflegen | Zettelverteilung | Zetteltouren anlegen, ändern und löschen. |
| `strassen.lesen` | Straßen lesen und ausgeben | Straßen | Straßenliste mit Touren, Position und Zettelzahl, als CSV und Excel; auf Start „Zu klären“. |
| `strassen.pflegen` | Straßen pflegen | Straßen | Straßen anlegen, ändern, Touren zuordnen und löschen; mit Abholungen nur zusammen mit „Abholungen löschen“. |
| `annahmestellen.lesen` | Annahmestellen lesen und ausgeben | Annahmestellen | Liste mit Name und Adresse, als CSV und Excel. |
| `annahmestellen.pflegen` | Annahmestellen pflegen | Annahmestellen | Annahmestellen anlegen, ändern und löschen; mit Abholungen nur zusammen mit „Abholungen löschen“. |
| `verwaltung.konten` | Benutzer, Rollen und Rechte verwalten | Verwaltung | Alle Konten sehen, anlegen, ändern, löschen; Rollen, Touren und Rechte vergeben, höchstens bis zu den eigenen Rechten. |

„Sammeltouren lesen“, „Tour als PDF ausdrucken“ und „Sammellisten als Datei ausgeben“ haben einen Umfang: „Alle Touren“ oder „Zugeordnete Touren“. Nur „Benutzer, Rollen und Rechte verwalten“ ist privilegiert.

Ohne Rolle hat jedes angemeldete Konto die Profilaktionen Eigenes Profil lesen (`konto.profil`), Eigenes Passwort ändern (`konto.passwort`) und Abmelden (`konto.abmelden`). Sie stehen nicht im Editor. Anmelden, „Passwort vergessen“ und Registrieren bleiben wie heute ohne Anmeldung erreichbar. Fremde Konten verwaltet nur, wer „Benutzer, Rollen und Rechte verwalten“ hat.

#### Scenario: Rechteseite zeigt den Katalog

- **GIVEN** Rollenrechte sind eingeschaltet; die Rolle Annahme hat „Abholungen erfassen“, „Abholungen suchen und lesen“ und „Abholungen korrigieren“; annahme@beispiel.de, leitung@beispiel.de und springer@beispiel.de haben die Rolle Annahme; orga@beispiel.de ist mit der Rolle Orga angemeldet
- **WHEN** orga@beispiel.de klickt in der Rollenliste bei Annahme auf „Rechte“
- **THEN** die Seite „Rechte der Rolle Annahme“ zeigt „Konten mit dieser Rolle: annahme@beispiel.de, leitung@beispiel.de, springer@beispiel.de.“
- **AND** sie zeigt sieben Gruppen mit allen 17 Rechten, je mit Bezeichnung, Wirkung und Kennung wie im Katalog, und genau drei Haken
- **AND** der Haken bei „Abholungen suchen und lesen“ ist gesperrt mit dem Hinweis „Wird für „Abholungen korrigieren“ gebraucht.“
- **AND** „Benutzer, Rollen und Rechte verwalten“ trägt die Marke „privilegiert“

### Requirement: Rechte einer Rolle bearbeiten

Im Konto-Menü unter „Rollen“ zeigt die Rollenliste je Rolle die Zahl der Benutzer und Rechte und den Knopf „Rechte“. Der Hinweis der Rollenseite lautet „Rollen bestimmen, was ihre Konten sehen und bearbeiten dürfen. Ein Konto hat die Rechte aller seiner Rollen. Neue Rollen haben noch kein Recht.“

Auf der Seite „Rechte der Rolle …“ vergibt ein Haken ein Recht, ein entfernter Haken entzieht es. Korrigieren, Löschen, Dateien und Pflegen brauchen das Leserecht ihres Bereichs; der Editor setzt es mit und sperrt es mit Hinweis, solange es gebraucht wird. Die Sammlungsrechte einer Rolle haben einen gemeinsamen Umfang; „Sammeltouren pflegen“ geht nur mit „Alle Touren“. Rechts fasst „Was Konten mit dieser Rolle können“ Erlaubtes und Gesperrtes zusammen.

„Speichern“ speichert die ganze Auswahl und führt zur Rollenliste mit der Meldung „Rechte gespeichert: <Rolle>, <Zahl> Rechte.“ Erneutes Öffnen zeigt genau die gespeicherte Auswahl. „Abbrechen“ verwirft alle nicht gespeicherten Haken. Lehnt der Server ab, steht seine Meldung oben, die Haken bleiben und nichts ist gespeichert. Eine neue Rolle hat kein Recht; ihre Rechteseite sagt „Noch kein Fachrecht. Konten sehen nur ihr Profil.“

Das Benutzerformular hat die Gruppe „Sammeltouren“ mit einem Haken je Sammeltour. Die Zuordnung wirkt nur beim Umfang „Zugeordnete Touren“ und entfällt, wenn die Tour gelöscht wird.

#### Scenario: Recht vergeben, speichern und erneut öffnen

- **GIVEN** die Rolle Annahme hat „Abholungen erfassen“, „Abholungen suchen und lesen“ und „Abholungen korrigieren“; orga@beispiel.de hat die Rechteseite von Annahme offen
- **WHEN** orga@beispiel.de setzt den Haken bei „Abholungen löschen“ und klickt „Speichern“
- **THEN** die Rollenliste zeigt „Rechte gespeichert: Annahme, 4 Rechte.“ und bei Annahme 4 Rechte
- **AND** die neu geöffnete Rechteseite von Annahme hat genau diese vier Haken

#### Scenario: Abbrechen verwirft die Auswahl

- **GIVEN** orga@beispiel.de hat die Rolle „Kasse“ gerade angelegt, die Rollenliste zeigt bei Kasse 0 Rechte; auf der Rechteseite von Kasse ist „Einnahmen und Spenden sehen“ angehakt, aber nicht gespeichert
- **WHEN** orga@beispiel.de klickt „Abbrechen“
- **THEN** die Rollenliste zeigt bei Kasse weiter 0 Rechte
- **AND** die neu geöffnete Rechteseite von Kasse hat keinen Haken und zeigt „Noch kein Fachrecht. Konten sehen nur ihr Profil.“
- **AND** im Speicher steht für Kasse kein Recht

### Requirement: Verwaltung ohne Selbstvergabe

Der Server prüft jede Änderung an Konten, Rollen, Rechten und Tourzuordnungen in einer Transaktion. Eine abgelehnte Änderung speichert nichts, auch nicht teilweise. Das gilt für die Seiten und für die Identity-Adressen gleich.

1. Konten, Rollen, Rechte und Tourzuordnungen ändert nur, wer „Benutzer, Rollen und Rechte verwalten“ hat. Sonst: „Ihrem Konto fehlt das Recht „Benutzer, Rollen und Rechte verwalten“.“
2. Das eigene Konto ist in der Benutzerverwaltung gesperrt: Rollen, Touren, E-Mail, Passwort, Löschen. Meldung: „Ihr eigenes Konto ändert ein anderes Konto mit Verwaltungsrecht.“ Das eigene Passwort ändert jede Person im Profil.
3. Vergeben geht nur bis zu den eigenen Rechten: Rechte einer Rolle, auch der eigenen, Rollen eines Kontos und Rollen eines neuen Kontos. „Alle Touren“ zählt mehr als „Zugeordnete Touren“. Meldung: „Sie können nur Rechte vergeben, die Sie selbst haben: <fehlende Rechte>.“ Entziehen geht ohne diese Grenze.
4. Passwort und E-Mail eines fremden Kontos ändert und ein fremdes Konto löscht nur, wer jedes seiner Rechte selbst hat. Passwort und E-Mail eines Kontos mit Verwaltungsrecht ändert nur die Person selbst oder „Passwort vergessen“.
5. Keine Änderung darf das letzte Konto mit Verwaltungsrecht und bestätigter E-Mail entfernen, weder über Rechte, Rolle, Zuordnung noch Löschen. Meldung: „Danach hätte kein Konto mehr das Recht „Benutzer, Rollen und Rechte verwalten“. Nichts wurde gespeichert.“

Selbst registrierte Konten haben keine Rolle.

#### Scenario: Vergabe über die eigenen Rechte hinaus

- **GIVEN** verwalter@beispiel.de hat nur die Rolle „Kontenpflege“ mit „Benutzer, Rollen und Rechte verwalten“
- **WHEN** verwalter@beispiel.de legt das Konto helfer@beispiel.de mit der Rolle Annahme an und speichert
- **THEN** die Meldung lautet „Sie können nur Rechte vergeben, die Sie selbst haben: Abholungen erfassen, Abholungen suchen und lesen, Abholungen korrigieren.“
- **AND** ein Konto helfer@beispiel.de gibt es danach nicht

#### Scenario: Eigenes Konto über die Identity-Adresse

- **GIVEN** verwalter@beispiel.de hat nur die Rolle „Kontenpflege“; orga@beispiel.de hat die Rolle Orga
- **WHEN** verwalter@beispiel.de sendet für das eigene Konto einen PATCH an die Identity-Adresse mit der Rolle Orga
- **THEN** die Antwort ist eine Ablehnung mit „Ihr eigenes Konto ändert ein anderes Konto mit Verwaltungsrecht.“
- **AND** verwalter@beispiel.de hat weiter nur die Rolle Kontenpflege

#### Scenario: Letztes Verwaltungsrecht bleibt

- **GIVEN** nur orga@beispiel.de und leitung@beispiel.de haben die Rolle Orga; keine andere Rolle hat „Benutzer, Rollen und Rechte verwalten“
- **WHEN** orga@beispiel.de nimmt in der Rolle Orga den Haken bei „Benutzer, Rollen und Rechte verwalten“ weg und klickt „Speichern“
- **THEN** oben steht „Danach hätte kein Konto mehr das Recht „Benutzer, Rollen und Rechte verwalten“. Nichts wurde gespeichert.“ und die Haken bleiben
- **AND** die neu geöffnete Rechteseite von Orga zeigt alle 17 Rechte

### Requirement: Startbelegung

Beim Einschalten bekommen die Rollen Orga, Annahme und Tourteam genau diese Rechte. „Ja“ heißt erlaubt, „—“ gesperrt. Neue Rollen und Konten ohne Rolle haben kein Fachrecht.

| Recht | Orga | Annahme | Tourteam | Ohne Rolle, neue Rolle |
| --- | --- | --- | --- | --- |
| Abholungen erfassen | Ja | Ja | — | — |
| Abholungen suchen und lesen | Ja | Ja | — | — |
| Abholungen korrigieren | Ja | Ja | — | — |
| Abholungen löschen | Ja | — | — | — |
| Abholungen als Datei ausgeben | Ja | — | — | — |
| Einnahmen und Spenden sehen | Ja | — | — | — |
| Sammeltouren lesen | Alle Touren | — | Zugeordnete Touren | — |
| Tour als PDF ausdrucken | Alle Touren | — | Zugeordnete Touren | — |
| Sammellisten als Datei ausgeben | Alle Touren | — | — | — |
| Sammeltouren pflegen | Ja | — | — | — |
| Zettelverteilung lesen und ausgeben | Ja | — | — | — |
| Zettelverteilung pflegen | Ja | — | — | — |
| Straßen lesen und ausgeben | Ja | — | — | — |
| Straßen pflegen | Ja | — | — | — |
| Annahmestellen lesen und ausgeben | Ja | — | — | — |
| Annahmestellen pflegen | Ja | — | — | — |
| Benutzer, Rollen und Rechte verwalten | Ja | — | — | — |

Damit sieht die Orga alle Felder, alle Dateien und alle Konten. Die Annahme sieht alle Felder einer Abholung, weil sie sie aufnimmt und korrigiert, aber keine Dateien, Konten oder Summen. Das Tourteam sieht in seiner Tour Adresse, Name, Bäume, Kommentar und Telefon, im PDF kein Telefon, nirgends E-Mail oder Betrag.

#### Scenario: Einschalten schreibt die Startbelegung

- **GIVEN** eine bestehende Datenbank ohne Rollenrechte mit den Rollen Orga (orga@beispiel.de) und Annahme (annahme@beispiel.de), team-nord@beispiel.de ohne Rolle und dem Konto SuperUser; konfiguriert sind Verwaltungskonto orga@beispiel.de und die Rollen Orga, Annahme und Tourteam
- **WHEN** die App startet
- **THEN** das Log zeigt „Rollenrechte eingeschaltet: Orga 17 Rechte, Annahme 3 Rechte, Tourteam 2 Rechte.“
- **AND** die Rolle Tourteam ist neu, hat 0 Benutzer und „Sammeltouren lesen“ und „Tour als PDF ausdrucken“ mit „Zugeordnete Touren“
- **AND** alle Konten haben ihre bisherigen Rollen und melden sich mit dem bisherigen Passwort an; SuperUser hat keine Rolle und kein Recht

### Requirement: Übergang für bestehende Installationen

Bis zum Einschalten gilt die Gleichbehandlung von heute, ohne Rechte-Editor. Eingeschaltet ist, sobald ein Rollenrecht gespeichert ist.

Beim Start prüft die App: Ist schon ein Rollenrecht gespeichert, tut sie nichts. Sonst braucht sie ein eingetragenes Verwaltungskonto, das existiert, eine bestätigte E-Mail und ein Passwort hat, nicht gesperrt ist, nicht „SuperUser“ heißt und die als Orga eingetragene Rolle hat. Jede Vorlage braucht eine eigene Rolle. Fehlt etwas, bricht sie ab, schreibt nichts und meldet im Log und auf der Rollenseite „Rollenrechte sind nicht eingeschaltet: <Grund>“. Sonst schreibt sie in einer Transaktion die Startbelegung auf die eingetragenen Rollen und legt fehlende davon ohne Konten an.

Eingetragen werden in der Konfiguration des Containers das Verwaltungskonto (`Rechte__Verwaltungskonto`) und je Vorlage der Rollenname (`Rechte__Rollen__Orga`, `Rechte__Rollen__Annahme`, `Rechte__Rollen__Tourteam`). Nach dem Einschalten wirkt diese Konfiguration nicht mehr. Konten, Passwörter und Rollenzuordnungen bleiben unverändert; andere Rollen bekommen kein Recht. Die Entwickleranmeldung „admin“ hat wie heute nur in der Entwicklungsumgebung alle Rechte.

#### Scenario: Zweiter Start ändert nichts

- **GIVEN** Rollenrechte sind eingeschaltet; orga@beispiel.de hat danach der Rolle Annahme „Abholungen löschen“ gegeben; in der Konfiguration steht jetzt Annahme für die Vorlage Orga
- **WHEN** die App erneut startet
- **THEN** Annahme hat weiter 4 Rechte und Orga 17 Rechte
- **AND** das Log zeigt „Rollenrechte sind schon eingeschaltet. Nichts wurde geändert.“

#### Scenario: Ohne gültiges Verwaltungskonto bleibt alles wie heute

- **GIVEN** eine bestehende Datenbank ohne Rollenrechte; als Verwaltungskonto ist SuperUser eingetragen
- **WHEN** die App startet
- **THEN** das Log und die Rollenseite zeigen „Rollenrechte sind nicht eingeschaltet: Das Konto „SuperUser“ kann nicht Verwaltungskonto sein.“
- **AND** keine Rolle hat ein Recht, Konten und Rollen sind unverändert, und annahme@beispiel.de kann wie heute die Abholungsliste als CSV ausgeben

### Requirement: Eigenes Profil ohne Fachrolle

Jedes angemeldete Konto öffnet das eigene Profil mit E-Mail, Rollen, Rechten und zugeordneten Sammeltouren, ändert dort das eigene Passwort und meldet sich ab. Über die Identity-Adresse ist das eigene Konto lesbar, ein fremdes nur mit „Benutzer, Rollen und Rechte verwalten“. Ein Konto ohne Fachrecht sieht auf Start nur „Ihr Konto hat noch keine Fachrechte. Bitte wenden Sie sich an die Orga.“ und im Menü nur „Profil“ und „Abmelden“.

#### Scenario: Konto ohne Rolle sieht nur das eigene Profil

- **GIVEN** Rollenrechte sind eingeschaltet; neu@beispiel.de hat sich selbst registriert und hat keine Rolle
- **WHEN** neu@beispiel.de meldet sich an und öffnet Start
- **THEN** Start zeigt nur „Ihr Konto hat noch keine Fachrechte. Bitte wenden Sie sich an die Orga.“ und das Menü nur „Profil“ und „Abmelden“
- **AND** das Profil zeigt neu@beispiel.de, keine Rolle, die Rechte „Eigenes Profil lesen“, „Eigenes Passwort ändern“ und „Abmelden“ und den Knopf „Passwort ändern“
- **AND** die Identity-Adresse liefert das eigene Konto mit 200 und das Konto von orga@beispiel.de mit 403
