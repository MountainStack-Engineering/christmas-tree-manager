# rollenrechte Specification

## Purpose

TBD - created by archiving change issue-32-rechte-je-rolle. Update Purpose after archive.

## Requirements

### Requirement: Rechtekatalog

Der Christbaum Manager kennt genau diese 18 Fachrechte in sieben Bereichen. Jedes Recht hat eine feste Kennung; Bezeichnung und Wirkung stehen so im Editor.

| Kennung | Bezeichnung | Bereich | Wirkung |
| --- | --- | --- | --- |
| `abholungen.erfassen` | Abholungen erfassen | Abholungen | Neue Abholung samt Betrag anlegen. Auswahl aller Annahmestellen und Straßen, Tour in der Meldung, nur selbst Erfasstes dieser Sitzung. |
| `abholungen.lesen` | Abholungen suchen und lesen | Abholungen | Liste, Suche, Filter und Trefferzahl mit allen Feldern samt Telefon, E-Mail und Betrag; auf Start Bäume je Tag und Annahmestelle, zuletzt Erfasstes. |
| `abholungen.aendern` | Abholungen korrigieren | Abholungen | Abholung öffnen und jedes Feld samt Betrag ändern, auch über „Korrigieren“ im Tourdetail. |
| `abholungen.loeschen` | Abholungen löschen | Abholungen | Abholung endgültig löschen. Nötig auch, um eine Straße oder Annahmestelle mit Abholungen zu löschen. |
| `abholungen.exportieren` | Abholungen als Datei ausgeben | Abholungen | CSV und Excel der Abholungsliste mit allen 20 Spalten samt Telefon, E-Mail und Betrag. |
| `geld.paypal` | PayPal-Zahlungen importieren | Geld | Passende Zahlungseingänge abrufen, prüfen und als Abholungen übernehmen. Benötigt „Abholungen suchen und lesen“ und „Abholungen erfassen“. Der Live-Abruf setzt aktivierte Rollenrechte und ein berechtigtes Benutzerkonto voraus. |
| `geld.kennzahlen` | Einnahmen und Spenden sehen | Geld | Auf Start die Summen „Einnahmen“ und „Spenden“ und ihr Verlauf je Tag. Zusammen mit dem Abholungsleserecht auch die Aufteilung je Annahmestelle und bei aktivierten Rollenrechten die Jahresberichte. Für den Abschluss sind zusätzlich „Abholungen löschen“ und „Benutzer, Rollen und Rechte verwalten“ erforderlich. Zusammen mit dem PayPal-Importrecht und seinen Voraussetzungen außerdem die Zuordnung separater Spenden. |
| `sammlung.lesen` | Sammeltouren lesen | Sammlung | Tourkarten auf Start, Tourliste, Tourdetail mit Kopf und Suche. Bei zugeordneten Touren nur diese und ohne E-Mail. |
| `sammlung.ausdruck` | Tour als PDF ausdrucken | Sammlung | PDF des Tourdetails samt Vorschau: Kopf, Adresse, Name, Bäume, Kommentar, Summe; ohne Telefon und E-Mail. |
| `sammlung.exportieren` | Sammellisten als Datei ausgeben | Sammlung | CSV und Excel von Tourliste und Tourdetail samt Vorschau, mit Telefon und E-Mail; bei zugeordneten Touren ohne E-Mail. |
| `sammlung.einsatz` | Abholstatus im Einsatz ändern | Sammlung | Abholungen der freigegebenen Sammeltouren als abgeholt oder fehlend markieren und wieder öffnen. |
| `sammlung.pflegen` | Sammeltouren pflegen | Sammlung | Touren anlegen, Name, Team und Fahrzeug ändern, leere Touren löschen. Nur mit Umfang „Alle Touren“. |
| `zettel.lesen` | Zettelverteilung lesen und ausgeben | Zettelverteilung | Zetteltouren mit Straßen und Zettelzahl, Tourliste als PDF, CSV und Excel, Tourdetail als PDF. |
| `zettel.pflegen` | Zettelverteilung pflegen | Zettelverteilung | Zetteltouren anlegen, ändern und löschen. |
| `strassen.lesen` | Straßen lesen und ausgeben | Straßen | Straßenliste mit Touren, Position und Zettelzahl, als CSV und Excel; auf Start „Zu klären“. |
| `strassen.pflegen` | Straßen pflegen | Straßen | Straßen anlegen, ändern, Touren zuordnen und löschen; mit Abholungen nur zusammen mit „Abholungen löschen“. |
| `annahmestellen.lesen` | Annahmestellen lesen und ausgeben | Annahmestellen | Liste mit Name und Adresse, als CSV und Excel. |
| `annahmestellen.pflegen` | Annahmestellen pflegen | Annahmestellen | Annahmestellen anlegen, ändern und löschen; mit Abholungen nur zusammen mit „Abholungen löschen“. |
| `verwaltung.konten` | Benutzer, Rollen und Rechte verwalten | Verwaltung | Alle Konten sehen, anlegen, ändern, löschen; Rollen, Touren und Rechte vergeben, höchstens bis zu den eigenen Rechten. Auch die technischen Adressen für Berichte und Uploads. |

„Sammeltouren lesen“, „Tour als PDF ausdrucken“, „Abholstatus im Einsatz ändern“ und „Sammellisten als Datei ausgeben“ haben einen Umfang: „Alle Touren“ oder „Zugeordnete Touren“. Nur „Benutzer, Rollen und Rechte verwalten“ ist privilegiert.

Jedes angemeldete Konto hat ohne Rolle die drei Profilaktionen der heutigen Profilseite: Eigenes Profil lesen (`konto.profil`), Eigenes Passwort ändern (`konto.passwort`) und Abmelden (`konto.abmelden`). Sie stehen nicht im Editor. Die Profilseite bleibt, wie sie ist. Anmelden, „Passwort vergessen“ und Registrieren bleiben wie heute erreichbar.

Das eigene Konto liest jedes Konto über `odata/Identity/ApplicationUsers('<Id>')`, auch mit `$expand=Roles`, wie es die Anmeldung und die Profilseite heute tun. Die Antwort enthält nur Id, UserName, Email, EmailConfirmed und die Rollen mit Id und Name. Fremde Konten und die Benutzerliste `odata/Identity/ApplicationUsers` liest nur, wer „Benutzer, Rollen und Rechte verwalten“ hat; er sieht je Konto dazu die Sperre (LockoutEnd) und die zugeordneten Sammeltouren. Passwort-Hash und Sicherheitsstempel liefert keine Adresse. Andere Erweiterungen oder Felder in `$expand` oder `$select` antworten 400. Das gilt für die Liste und für die Schreibweise mit Klammern und mit Schrägstrich gleich.

Ein Konto ohne Fachrecht sieht auf Start nur „Ihr Konto hat noch keine Fachrechte. Bitte wenden Sie sich an die Orga.“ und im Menü nur „Profil“ und „Abmelden“.

#### Scenario: Konto ohne Fachrecht hat nur die Profilaktionen

- **GIVEN** Rollenrechte sind eingeschaltet; neu@beispiel.de hat sich selbst registriert und hat keine Rolle; orga@beispiel.de hat die Rolle Orga
- **WHEN** neu@beispiel.de meldet sich an und öffnet Start
- **THEN** Start zeigt nur „Ihr Konto hat noch keine Fachrechte. Bitte wenden Sie sich an die Orga.“, das Menü nur „Profil“ und „Abmelden“, und das Profil ändert das Passwort wie heute
- **AND** GET /odata/Identity/ApplicationUsers('<Id von neu@beispiel.de>')?$expand=Roles liefert 200 nur mit Id, UserName, Email, EmailConfirmed und einer leeren Rollenliste
- **AND** für orga@beispiel.de liefert die Adresse 403, für das eigene Konto mit $select=SecurityStamp 400

### Requirement: Rechte einer Rolle bearbeiten

Im Konto-Menü unter „Rollen“ zeigt die Rollenliste je Rolle die Zahl der Benutzer und Rechte und den Knopf „Rechte“. Der Hinweis der Rollenseite lautet „Rollen bestimmen, was ihre Konten sehen und bearbeiten dürfen. Ein Konto hat die Rechte aller seiner Rollen. Neue Rollen haben noch kein Recht.“

Auf der Seite „Rechte der Rolle …“ vergibt ein Haken ein Recht, ein entfernter Haken entzieht es. Korrigieren, Löschen, Dateien, PDF, Einsatz und Pflegen brauchen das Leserecht ihres Bereichs. Der Editor setzt dieses Leserecht beim Anhaken mit und sperrt seinen Haken mit dem Hinweis „Wird für „<Recht>“ gebraucht.“, solange es gebraucht wird. Ein Haken vergibt also nie mehr als sein Recht und dieses Leserecht. Die Sammlungsrechte einer Rolle haben einen gemeinsamen Umfang; „Sammeltouren pflegen“ geht nur mit „Alle Touren“. Rechts fasst „Was Konten mit dieser Rolle können“ Erlaubtes und Gesperrtes zusammen.

„Speichern“ speichert die ganze Auswahl und führt zur Rollenliste mit der Meldung „Rechte gespeichert: <Rolle>, <Zahl> Rechte.“ Erneutes Öffnen zeigt genau die gespeicherte Auswahl. „Abbrechen“ verwirft alle nicht gespeicherten Haken. Lehnt der Server ab, steht seine Meldung oben, die Haken bleiben und nichts ist gespeichert. Eine neue Rolle hat kein Recht; ihre Rechteseite sagt „Noch kein Fachrecht. Konten sehen nur ihr Profil.“

Das Benutzerformular hat die Gruppe „Sammeltouren“ mit einem Haken je Sammeltour. Die Zuordnung wirkt nur beim Umfang „Zugeordnete Touren“ und entfällt, wenn die Tour gelöscht wird.

#### Scenario: Abbrechen verwirft, Speichern bleibt

- **GIVEN** die Rolle Annahme hat „Abholungen erfassen“, „Abholungen suchen und lesen“ und „Abholungen korrigieren“; annahme@beispiel.de, leitung@beispiel.de und springer@beispiel.de haben die Rolle Annahme; orga@beispiel.de hat ihre Rechteseite offen
- **WHEN** orga@beispiel.de hakt „Abholungen löschen“ an und klickt „Abbrechen“, öffnet die Rechteseite erneut, hakt „Tour als PDF ausdrucken“ an und klickt „Speichern“
- **THEN** die Rollenliste zeigt „Rechte gespeichert: Annahme, 5 Rechte.“
- **AND** die neu geöffnete Rechteseite zeigt „Konten mit dieser Rolle: annahme@beispiel.de, leitung@beispiel.de, springer@beispiel.de.“, alle 19 Rechte in sieben Gruppen und genau fünf Haken, keinen bei „Abholungen löschen“
- **AND** „Sammeltouren lesen“ ist angehakt und gesperrt mit „Wird für „Tour als PDF ausdrucken“ gebraucht.“; die Verwaltung trägt „privilegiert“

### Requirement: Verwaltung ohne Selbstvergabe

Der Server prüft jede Änderung an Konten, Rollen, Rechten und Tourzuordnungen in einer Transaktion. Eine abgelehnte Änderung speichert nichts, auch nicht teilweise. Das gilt für die Seiten und für die Identity-Adressen in beiden Schreibweisen gleich; diese antworten bei einer Ablehnung mit 403 und der Meldung.

1. Konten, Rollen, Rechte und Tourzuordnungen ändert nur, wer „Benutzer, Rollen und Rechte verwalten“ hat. Sonst: „Ihrem Konto fehlt das Recht „Benutzer, Rollen und Rechte verwalten“.“
2. Das eigene Konto ist in der Benutzerverwaltung gesperrt: Rollen, Touren, E-Mail, Passwort, Löschen. Meldung: „Ihr eigenes Konto ändert ein anderes Konto mit Verwaltungsrecht.“ Das eigene Passwort ändert jede Person im Profil.
3. Vergeben geht nur bis zu den eigenen Rechten. Maßgeblich ist, was jedes betroffene Konto danach tatsächlich erreicht: jedes Recht und bei Sammlungsrechten jede Tour, die es vorher nicht erreichte. Das prüft der Server bei Rechten einer Rolle, auch der eigenen, bei Rollen eines Kontos, bei Rollen eines neuen Kontos und bei Tourzuordnungen. „Alle Touren“ deckt jede Tour, „Zugeordnete Touren“ nur die eigenen Touren. Meldung: „Sie können nur Rechte vergeben, die Sie selbst haben: <fehlende Rechte und Touren>.“ Entziehen geht ohne diese Grenze.
4. Passwort und E-Mail eines fremden Kontos ändert und ein fremdes Konto löscht nur, wer jedes seiner Rechte selbst hat. Passwort und E-Mail eines Kontos mit Verwaltungsrecht ändert nur die Person selbst oder „Passwort vergessen“.
5. Nach jeder Änderung muss mindestens ein nutzbares Konto „Benutzer, Rollen und Rechte verwalten“ haben. Nutzbar ist ein Konto mit bestätigter E-Mail und Passwort, ohne laufende Sperre und nicht „SuperUser“. Sonst scheitert die ganze Änderung, ob über Rechte, Rolle, Zuordnung oder Löschen. Meldung: „Danach hätte kein nutzbares Konto mehr das Recht „Benutzer, Rollen und Rechte verwalten“. Nichts wurde gespeichert.“

Das eingebaute Konto „SuperUser“ hat nie ein Fachrecht, auch wenn ihm eine Rolle zugeordnet ist. Selbst registrierte Konten haben keine Rolle.

#### Scenario: Keine Vergabe über die eigenen Rechte

- **GIVEN** verwalter@beispiel.de hat die Rollen „Kontenpflege“ mit nur „Benutzer, Rollen und Rechte verwalten“ und Tourteam und ist Tour Nord zugeordnet; helfer@beispiel.de hat die Rolle Tourteam und keine Tour
- **WHEN** verwalter@beispiel.de sendet PATCH /odata/Identity/ApplicationUsers('<Id von helfer@beispiel.de>') mit den Rollen Tourteam und Annahme und der Sammeltour Tour Süd
- **THEN** die Antwort lehnt ab mit „Sie können nur Rechte vergeben, die Sie selbst haben: Abholungen erfassen, Abholungen suchen und lesen, Abholungen korrigieren, Sammeltour Tour Süd.“
- **AND** helfer@beispiel.de hat weiter nur die Rolle Tourteam und keine Tour, und sein Tourdetail von Tour Süd zeigt „Kein Zugriff“

#### Scenario: Eigenes Konto über die Identity-Adresse

- **GIVEN** verwalter@beispiel.de hat nur die Rolle „Kontenpflege“ mit „Benutzer, Rollen und Rechte verwalten“; orga@beispiel.de hat die Rolle Orga
- **WHEN** verwalter@beispiel.de sendet PATCH /odata/Identity/ApplicationUsers('<Id von verwalter@beispiel.de>') mit den Rollen Kontenpflege und Orga
- **THEN** die Antwort ist 403 mit „Ihr eigenes Konto ändert ein anderes Konto mit Verwaltungsrecht.“
- **AND** GET /odata/Identity/ApplicationUsers?$expand=Roles zeigt verwalter@beispiel.de weiter nur mit Kontenpflege, je Konto nur Id, UserName, Email, EmailConfirmed, LockoutEnd, Rollen und Sammeltouren
- **AND** dieselbe Liste mit $select=SecurityStamp antwortet 400

#### Scenario: Letzter nutzbarer Verwaltungszugang bleibt

- **GIVEN** orga@beispiel.de hat die Rolle Orga; alt@beispiel.de hat die Rolle „Kontenpflege“ mit „Benutzer, Rollen und Rechte verwalten“, ist aber gesperrt; SuperUser hat die Rolle Orga; sonst hat kein Konto dieses Recht
- **WHEN** orga@beispiel.de nimmt in der Rolle Orga den Haken bei „Benutzer, Rollen und Rechte verwalten“ weg und klickt „Speichern“
- **THEN** oben steht „Danach hätte kein nutzbares Konto mehr das Recht „Benutzer, Rollen und Rechte verwalten“. Nichts wurde gespeichert.“ und die Haken bleiben
- **AND** die neu geöffnete Rechteseite von Orga zeigt alle 19 Rechte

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
| Abholstatus im Einsatz ändern | Alle Touren | — | Zugeordnete Touren | — |
| Sammeltouren pflegen | Ja | — | — | — |
| Zettelverteilung lesen und ausgeben | Ja | — | — | — |
| Zettelverteilung pflegen | Ja | — | — | — |
| Straßen lesen und ausgeben | Ja | — | — | — |
| Straßen pflegen | Ja | — | — | — |
| Annahmestellen lesen und ausgeben | Ja | — | — | — |
| Annahmestellen pflegen | Ja | — | — | — |
| Benutzer, Rollen und Rechte verwalten | Ja | — | — | — |

Damit sieht die Orga alle Felder, alle Dateien und alle Konten. Die Annahme sieht alle Felder einer Abholung, weil sie sie aufnimmt und korrigiert, aber keine Dateien, Konten oder Summen. Das Tourteam sieht in seiner Tour den Kopf mit Fahrzeug und Team sowie Adresse, Name, Bäume, Kommentar und Telefon, im PDF kein Telefon, nirgends E-Mail oder Betrag.

#### Scenario: Einschalten schreibt die Startbelegung

- **GIVEN** eine bestehende Datenbank ohne Rollenrechte mit der Rolle Orga (orga@beispiel.de und SuperUser), der Rolle Annahme (annahme@beispiel.de) und team-nord@beispiel.de ohne Rolle; eingetragen sind Verwaltungskonto orga@beispiel.de und die Rollen Orga, Annahme und Tourteam
- **WHEN** die App startet
- **THEN** das Log zeigt „Rollenrechte eingeschaltet: Orga 19 Rechte, Annahme 3 Rechte, Tourteam 3 Rechte.“
- **AND** die Rolle Tourteam ist neu, hat 0 Benutzer und „Sammeltouren lesen“, „Abholstatus im Einsatz ändern“ und „Tour als PDF ausdrucken“ mit „Zugeordnete Touren“
- **AND** alle Konten haben ihre bisherigen Rollen und melden sich mit dem bisherigen Passwort an; SuperUser bleibt der Rolle Orga zugeordnet, hat aber kein Fachrecht

### Requirement: Übergang für bestehende Installationen

Bis zum Einschalten gilt für angemeldete Konten die Gleichbehandlung von heute, ohne Rechte-Editor. Ausgenommen sind die technischen Adressen für Berichte und Uploads: Sie brauchen das Verwaltungsrecht, das vor dem Einschalten niemand hat, und antworten deshalb jedem Konto mit 403. Eingeschaltet ist, sobald ein Rollenrecht gespeichert ist.

Beim Start prüft die App: Ist schon ein Rollenrecht gespeichert, tut sie nichts. Sonst braucht sie ein eingetragenes, nutzbares Verwaltungskonto mit der als Orga eingetragenen Rolle und für jede der drei Vorlagen Orga, Annahme und Tourteam eine eigene eingetragene Rolle. Fehlt etwas, bricht sie ab, schreibt nichts und meldet im Log und auf der Rollenseite „Rollenrechte sind nicht eingeschaltet: <Gründe>“ mit allen Gründen. Gründe sind: kein Verwaltungskonto eingetragen, das Konto gibt es nicht, es ist „SuperUser“, es hat keine bestätigte E-Mail, kein Passwort oder eine laufende Sperre, es hat die Orga-Rolle nicht, für eine Vorlage ist keine Rolle eingetragen, eine Rolle steht bei mehreren Vorlagen. Sonst schreibt sie in einer Transaktion die Startbelegung auf die eingetragenen Rollen. Eine eingetragene Rolle, die es noch nicht gibt, legt sie ohne Konten an.

Eingetragen werden in der Konfiguration des Containers das Verwaltungskonto (`Rechte__Verwaltungskonto`) und je Vorlage der Rollenname (`Rechte__Rollen__Orga`, `Rechte__Rollen__Annahme`, `Rechte__Rollen__Tourteam`). Nach dem Einschalten wirkt diese Konfiguration nicht mehr. Konten, Passwörter und Rollenzuordnungen bleiben unverändert; andere Rollen bekommen kein Recht. Die Entwickleranmeldung „admin“ hat wie heute nur in der Entwicklungsumgebung alle Rechte.

Die Dateiadressen verlangen ab der neuen Version immer eine Anmeldung, auch vor dem Einschalten und nach einem Abbruch.

#### Scenario: Unvollständige Einrichtung bricht ab

- **GIVEN** eine bestehende Datenbank ohne Rollenrechte mit den Rollen Orga (orga@beispiel.de, nutzbar) und Annahme (annahme@beispiel.de); eingetragen sind Verwaltungskonto orga@beispiel.de und die Rollen Orga und Tourteam, für Annahme nichts
- **WHEN** die App startet; danach wird Annahme für die Vorlage Annahme eingetragen, orga@beispiel.de gesperrt und die App erneut gestartet
- **THEN** Start 1 meldet „Rollenrechte sind nicht eingeschaltet: Für die Vorlage Annahme ist keine Rolle eingetragen.“, Start 2 nur „Rollenrechte sind nicht eingeschaltet: Das Verwaltungskonto orga@beispiel.de ist gesperrt.“
- **AND** keine Rolle hat ein Recht, Tourteam fehlt, sonst ist bis auf die Sperre nichts geändert
- **AND** annahme@beispiel.de lädt die Abholungsliste als CSV und bekommt für POST /upload/image 403; ohne Anmeldung liefert /export/registrations/csv 401

#### Scenario: Zweiter Start ändert nichts

- **GIVEN** Rollenrechte sind eingeschaltet; orga@beispiel.de hat danach der Rolle Annahme „Abholungen löschen“ gegeben; in der Konfiguration steht jetzt Annahme für die Vorlage Orga
- **WHEN** die App erneut startet
- **THEN** Annahme hat weiter 4 Rechte und Orga 19 Rechte
- **AND** das Log zeigt „Rollenrechte sind schon eingeschaltet. Nichts wurde geändert.“
