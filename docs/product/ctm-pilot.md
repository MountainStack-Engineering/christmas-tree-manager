# Abholung erfassen, wiederfinden und auf der Sammlungstour sehen

Diese Seite beschreibt den Hauptweg des Christbaum Managers nach der Umstellung auf die neue Arbeitsoberfläche (Issue #16, erstes Paket der Spezifikation in `docs/specs/14`). Sie ersetzt die Beschreibung des Pilots aus Issue #9; dessen Prüfungen laufen weiter und sind unten zugeordnet. Dazu kommt die Verwaltung von [Benutzern und Rollen](#benutzer-und-rollen) (Issue #21, Paket P6).

Das Orga-Team erfasst eine Abholung über **Abholung erfassen**, findet sie in der Liste **Abholungen** wieder und sieht sie über den Link in der Meldung auf der Sammeltour, die der Straße zugeordnet ist. Der Ablauf läuft lokal mit synthetischen Daten in einer frischen SQLite-Datenbank.

Außerhalb dieses Stands liegen die Produktivumstellung, echte Daten, der PayPal-Import und die Datenmigration.

## Was sich geändert hat

### Rahmen und Menü

- **Am Bürorechner** steht das Menü links in zwei Gruppen: *Arbeit* mit Start, Abholungen, Sammlung und Zettelverteilung, *Stammdaten* mit Straßen und Annahmestellen. Darüber steht immer **Abholung erfassen**. Profil, Benutzer, Rollen und Abmelden liegen im Konto-Menü oben rechts.
- **Am Smartphone** liegt das Menü unten: Start, Abholungen, Touren und Mehr. Unter **Mehr** stehen Zettelverteilung, Straßen, Annahmestellen, Profil, Benutzer, Rollen und Abmelden. **Abholung erfassen** steht oben als Plus-Symbol.
- **Rückweg auf Unterseiten.** Jede Unterseite zeigt oben den Rückweg zu ihrer Übersicht: „Alle Abholungen“, „Alle Touren“, „Alle Zetteltouren“, „Alle Straßen“, „Alle Annahmestellen“, „Alle Benutzer“ oder „Alle Rollen“. Das gilt auch für die heutigen Seiten zum Anlegen und Bearbeiten, wenn man sie direkt über ihre Adresse öffnet, zum Beispiel `/street/add`.
- **Neue Namen:** „Abholungen“ statt „Anmeldungen“, „Zettelverteilung“ statt „Zettelaustragen“.
- **Der Schalter für die dunkle Darstellung entfällt.** Die App ist immer hell, auch wenn der Browser die frühere Wahl noch gespeichert hat.
- **Heutige Seiten bleiben erreichbar.** Start, Sammlung, Zettelverteilung, Straßen, Annahmestellen und Profil sehen innen aus wie bisher und stehen im neuen Rahmen. Sie werden in späteren Paketen neu gestaltet. Benutzer und Rollen sind schon neu gestaltet, siehe [Benutzer und Rollen](#benutzer-und-rollen).

### Abholung erfassen

**Abholung erfassen** öffnet eine eigene Seite statt eines Dialogs. Die Adresse ist `/registration/add`; man kann sie direkt aufrufen und neu laden.

- **Pflichtfelder** sind mit * markiert: Anmeldedatum, Annahmestelle, Name, Straße, Hausnummer, Anzahl Bäume, Betrag in Euro. Das Feld heißt jetzt **Annahmestelle**, nicht mehr „Anmeldestelle“. Gibt es nur eine Annahmestelle, ist sie vorgewählt. Das Anmeldedatum ist mit dem heutigen Tag vorbelegt.
- **Anzahl Bäume und Betrag sind vorbelegt: 1 Baum und 3 €.** Beim Öffnen steht `1` in *Anzahl Bäume* und `3` in *Betrag in Euro*. Beide Werte kann man überschreiben. Wer sie stehen lässt, speichert 1 Baum und 3 €. Der Betrag rechnet nicht mit der Anzahl mit: Bei `4` Bäumen steht weiter `3` im Betrag, den passenden Betrag trägt man selbst ein. Den Betrag schreibt man mit Komma, zum Beispiel `12,50`. Wer eines der beiden Felder leert, bekommt beim Speichern die Meldung aus der Tabelle unten.
- **Zusatz** zur Hausnummer hat ein eigenes beschriftetes Feld, zum Beispiel `b`.
- **Telefon, E-Mail und Kommentar** sind freiwillig und stehen im aufklappbaren Abschnitt darunter.
- **Tour unter der Straße.** Sobald eine Straße gewählt ist, steht darunter „Kommt auf Tour Nord“ oder der Hinweis, dass die Straße noch zu keiner Sammeltour gehört. Die Tour ergibt sich aus der Straße; eine Abholung bekommt keine eigene Tourwahl.

**Meldungen am Feld.** Fehlt eine Angabe, bleibt die Seite stehen. Oben fasst ein Hinweis zusammen, was fehlt, die Meldung steht unter dem Feld, und der Fokus springt ins erste fehlerhafte Feld. Alle Eingaben bleiben, es entsteht keine Abholung. Das gilt für **Speichern**, für **Speichern & neu** und für **Strg+Enter**.

| Feld | Meldung, wenn es leer ist oder geleert wurde |
| --- | --- |
| Anmeldedatum | Bitte Anmeldedatum angeben. |
| Annahmestelle | Bitte Annahmestelle auswählen. |
| Name | Bitte Namen angeben. |
| Straße | Bitte Straße auswählen. |
| Hausnummer | Bitte Hausnummer angeben. |
| Anzahl Bäume | Bitte Anzahl der Bäume angeben. |
| Betrag | Bitte Betrag angeben. |

Eingaben, die keine Zahl sind, bekommen eine eigene Meldung: „Bitte nur die Zahl angeben. Buchstaben wie „b“ gehören in „Zusatz“.“ bei der Hausnummer, „Bitte die Anzahl der Bäume als ganze Zahl angeben.“ und „Bitte den Betrag als Zahl angeben, zum Beispiel 12,50.“

**Speichern, Speichern & neu, Strg+Enter.**

- **Speichern** wechselt zur Liste *Abholungen*. Die neue Zeile ist markiert, und die Meldung nennt die Tour.
- **Speichern & neu** bleibt auf dem Formular. Datum und Annahmestelle sind übernommen, Anzahl Bäume steht wieder auf `1` und Betrag wieder auf `3`. Name, Straße, Hausnummer, Zusatz, Telefon, E-Mail und Kommentar sind leer, der Fokus steht im Namen. Rechts stehen unter „In dieser Sitzung erfasst“ die letzten fünf Abholungen mit ihrer Tour.
- **Strg+Enter löst jetzt „Speichern“ aus.** Bisher löste es „Speichern&Neu“ aus. Es speichert und wechselt wie **Speichern** zur Liste. Ein Folgeformular öffnet nur **Speichern & neu**. Das Kürzel wirkt in jedem Feld des Formulars, auch im Kommentar.
- **Abbrechen** führt ohne Speichern zur Liste.

**Meldung nach dem Speichern.** Sie steht oben auf der Seite und bleibt, bis man weiterarbeitet oder die Seite wechselt.

| Straße | Meldung | Link |
| --- | --- | --- |
| mit Sammeltour | Abholung gespeichert: Erika Beispiel, Ahornweg 7b. Sie steht auf Tour Nord. | **Tour Nord öffnen** führt zur Touransicht der Sammlung |
| ohne Sammeltour | Abholung gespeichert: Otto Ohnetour, Lindenstraße 4. Achtung: Lindenstraße gehört noch zu keiner Sammeltour. | **Straße einer Tour zuordnen** führt zur Seite *Straßen* |

Auf der Seite *Straßen* öffnet man die Straße wie bisher per Doppelklick und wählt die Sammlungstour. Lehnt die Datenbank das Speichern ab, etwa weil die Straße inzwischen gelöscht wurde, steht oben „Die Abholung konnte nicht gespeichert werden.“; die Eingaben bleiben für einen neuen Versuch stehen.

### Abholungen suchen

Die Liste *Abholungen* zeigt Name, Adresse, Bäume, Betrag, Tour und Annahmestelle mit Anmeldedatum. Am Smartphone wird jede Zeile zu einer Karte.

- **Suchen** durchsucht Name, Straße mit Hausnummer und Zusatz, Telefon und Kommentar. Mehrere Wörter müssen alle vorkommen, Groß- und Kleinschreibung spielt keine Rolle. `Ahornweg 7` findet „Ahornweg 7b“. Die Suche startet mit Enter oder **Suchen**.
- **Filter** für Annahmestelle und Tour, auch **Ohne Tour**, wirken sofort und lassen sich mit der Suche kombinieren.
- **Sortieren:** „Neueste zuerst“ nach Anmeldedatum, bei gleichem Tag die zuletzt erfasste zuerst; „Name A–Z“; „Straße und Hausnummer“ mit der Hausnummer als Zahl.
- **Trefferzahl** über der Liste: „3 Abholungen“ ohne Suche und Filter, sonst „1 von 3 Abholungen“. Bei Suche oder Filter steht daneben **Suche zurücksetzen**.
- **Leere Liste:** Zum Saisonstart steht „Noch keine Abholungen erfasst“ mit **Abholung erfassen**. Ohne Treffer steht „Keine Abholung gefunden“ mit **Suche zurücksetzen**; das leert Suchtext und beide Filter.

### Was bis zu den Folgetickets wie heute arbeitet

- **Bearbeiten** steht jetzt sichtbar in jeder Zeile, ein Doppelklick ist nicht mehr nötig. Es öffnet weiter den bisherigen Dialog, jetzt mit dem Titel „Abholung bearbeiten“. Nach dem Schließen steht der Fokus wieder auf „Bearbeiten“ der Zeile. Passt die Abholung nach der Korrektur nicht mehr zu Suche oder Filter, verschwindet sie aus den Treffern, und der Fokus steht auf der Überschrift „Abholungen“; Suche und Filter bleiben stehen. Die eigene Bearbeitungsseite und die Meldung beim Tourwechsel folgen.
- **Löschen** steht in jeder Zeile und fragt wie bisher nach. Die Rückfrage mit Name, Adresse und Tour folgt.
- **Alle Abholungen exportieren** liefert als CSV und Excel wie bisher alle Abholungen. Suche und Filter werden noch nicht in die Datei übernommen; das steht an der Aktion.
- **Start** zeigt die bisherige Übersicht im neuen Rahmen.

## Benutzer und Rollen

Die Orga verwaltet Konten und Rollen über **Benutzer** und **Rollen** im Konto-Menü oben rechts, am Smartphone unter **Mehr**. Beide Seiten haben die neue Gestaltung: Tabellen mit sichtbaren Aktionen, am Smartphone Karten, eigene Formularseiten statt Dialogen. Ein Doppelklick ist nirgends nötig.

**Rollen steuern heute keine Rechte.** Jedes angemeldete Konto sieht und bearbeitet alles, mit und ohne Rolle. Rollen ordnen die Konten nur. Das steht auch als Hinweis auf der Rollenseite.

### Benutzer

Die Liste *Benutzer* zeigt alle Konten nach E-Mail von A bis Z, je Konto seine Rollen oder „keine“. **Neuer Benutzer** und **Bearbeiten** in jeder Zeile öffnen das Formular als eigene Seite. Die Adressen bleiben `/application-users`, `/application-user/add` und `/application-user/{Id}/edit`.

Das Formular hat drei Gruppen:

- **Konto** mit der E-Mail. Die E-Mail ist zugleich der Anmeldename. **Neu:** Wer die E-Mail eines Kontos ändert, ändert damit seinen Anmeldenamen. Das Konto meldet sich danach mit der neuen Adresse und dem bisherigen Passwort an, mit der alten Adresse nicht mehr. Bisher blieb eine geänderte E-Mail ohne Wirkung.
- **Rollen** als Checkboxen, nach Namen von A bis Z. Haken setzen weist die Rolle zu, Haken entfernen entzieht sie. Ohne Rollen steht dort „Noch keine Rollen angelegt.“
- **Passwort** mit „Passwort“ und „Passwort wiederholen“. Beim Anlegen sind beide Pflicht. Beim Bearbeiten heißt die Gruppe „Neues Passwort setzen (freiwillig)“: Bleiben die Felder leer, bleibt das Passwort, wie es ist. Unter dem Feld steht die Regel: mindestens 6 Zeichen, mit Groß- und Kleinbuchstaben, Ziffer und Sonderzeichen.

**Speichern** wechselt zur Liste. Dort steht die Meldung, zum Beispiel „Benutzer gespeichert: team-west@beispiel.de (Orga).“ oder „Benutzer gespeichert: team-ost@beispiel.de, ohne Rolle.“ **Abbrechen** führt ohne Speichern zur Liste. Konto, Rollen und Passwort werden zusammen gespeichert oder gar nicht.

| Eingabe | Meldung am Feld |
| --- | --- |
| E-Mail leer | Bitte E-Mail angeben. |
| E-Mail ohne @ | Bitte eine gültige E-Mail angeben. |
| E-Mail gehört schon einem Konto | Diese E-Mail hat schon ein Konto. |
| Passwort beim Anlegen leer | Bitte Passwort angeben. |
| Passwort und Wiederholung verschieden | Die Passwörter stimmen nicht überein. |
| Passwort erfüllt die Regel nicht | Das Passwort ist zu schwach. Mindestens 6 Zeichen, mit Groß- und Kleinbuchstaben, Ziffer und Sonderzeichen. |

Bei einer Meldung bleibt die Seite stehen, oben fasst ein Hinweis zusammen, was fehlt, und der Fokus springt ins erste betroffene Feld. E-Mail und Rollenhaken bleiben, es wird nichts gespeichert.

**Löschen** steht im Formular eines bestehenden Kontos neben „Abbrechen“. Die Rückfrage „Benutzer löschen?“ nennt das Konto: „Das Konto „team-sued@beispiel.de“ wird gelöscht. Es kann sich danach nicht mehr anmelden. Das lässt sich nicht rückgängig machen.“ Nach **Benutzer löschen** steht die Liste da mit „Benutzer gelöscht: team-sued@beispiel.de.“ **Abbrechen** und Esc schließen die Rückfrage ohne Änderung. In der Liste selbst gibt es kein „Löschen“ mehr.

Eine Bearbeitungsadresse mit unbekannter Id zeigt „Benutzer nicht gefunden“ mit dem Link **Alle Benutzer**. Das Konto „SuperUser“, das die App beim ersten Start anlegt, steht mit in der Liste. Seine Kennung ist keine E-Mail-Adresse; sie bleibt, wie sie ist, solange man sie nicht ändert, und Rollen und Passwort lassen sich trotzdem speichern.

### Rollen

Die Seite *Rollen* zeigt die Rollen nach Namen von A bis Z und zählt je Rolle die Konten, die sie tatsächlich haben. Darunter steht das Formular **Neue Rolle** mit dem Feld „Name der Rolle“ und **Rolle anlegen**. Danach bleibt man auf der Seite, das Feld ist leer, die neue Zeile steht in der Liste, und die Meldung lautet zum Beispiel „Rolle angelegt: Fahrer.“ Dasselbe Formular gibt es weiter als eigene Seite unter `/application-role/add`; von dort führt das Anlegen zur Rollenliste mit derselben Meldung.

| Eingabe | Meldung am Feld |
| --- | --- |
| Name leer | Bitte Namen der Rolle angeben. |
| Name gibt es schon, auch in anderer Groß- und Kleinschreibung oder mit Leerzeichen davor und dahinter | Diese Rolle gibt es schon. |

**Löschen** in der Zeile fragt mit „Rolle löschen?“ nach und nennt die Konten, die die Rolle verlieren:

| Konten mit der Rolle | Rückfrage |
| --- | --- |
| keins | Die Rolle „Fahrer“ wird gelöscht. Kein Konto hat sie. Das lässt sich nicht rückgängig machen. |
| eins | Die Rolle „Annahme“ wird gelöscht und 1 Konto entzogen: annahme@beispiel.de. Die Konten bleiben bestehen und können sich weiter anmelden. Das lässt sich nicht rückgängig machen. |
| mehrere | Die Rolle „Orga“ wird gelöscht und 2 Konten entzogen: orga@beispiel.de, team-west@beispiel.de. Die Konten bleiben bestehen und können sich weiter anmelden. Das lässt sich nicht rückgängig machen. |

Nach **Rolle löschen** meldet die Seite „Rolle gelöscht: Annahme.“ Die Konten bleiben bestehen und verlieren nur die Rolle.

Gibt es ein Konto oder eine Rolle beim Bestätigen nicht mehr, etwa weil jemand anderes schneller war, steht in der Meldung „Dieses Konto gibt es nicht mehr.“ beziehungsweise „Diese Rolle gibt es nicht mehr.“

## Automatisierter Durchlauftest

Aufruf aus dem Wurzelverzeichnis des Repositorys:

```sh
dotnet run --file tests/ctm-pilot/RunPickupPilot.cs
```

Voraussetzungen: das .NET-10-SDK und Zugriff auf die NuGet-Quelle für die Wiederherstellung. Ein Browser, Docker oder eine laufende App werden nicht gebraucht.

**Der Test gehört zum Release-Build und damit zur CI.** Das Projekt `tests/ctm-pilot-build/CtmPilot.csproj` nimmt dieselbe Datei in die Projektmappe auf. Der Befehl der Prüfung `verify` übersetzt sie und führt den Test danach aus:

```sh
dotnet build src/ChristmasTreeManager.sln --configuration Release
```

Die Zeilen `PASS` und `FAIL` stehen dann im Build-Protokoll. Eine Abweichung oder eine ID ohne Prüfung lässt den Build scheitern. Ein Debug-Build führt den Test nicht aus; im Release-Build schaltet `-p:RunCtmPilot=false` ihn ab. Das Veröffentlichen der Projektmappe mit `dotnet publish` baut das Testprojekt nicht und führt den Test nicht aus.

Der Test arbeitet so:

- Jeder Abschnitt läuft auf einer eigenen, neuen SQLite-Datenbank im temporären Verzeichnis des Systems, die er am Ende wieder löscht. Der Pilot-Durchlauf läuft zweimal. Die Daten sind synthetisch: der Pilotbestand aus der Tabelle unten und der Testbestand der Spezifikation mit Annahmestelle Testhof, Tour Nord und Tour Süd, Ahornweg (ab Hausnummer 3) und Eichenstraße auf Tour Nord, Birkenallee und Kastanienweg auf Tour Süd und der Lindenstraße ohne Tour.
- Er rendert die echten Komponenten serverseitig: den gemeinsamen Rahmen mit den Seiten *Abholung erfassen*, *Abholungen* und *Mehr*, die Seite *Straßen* mit dem Dialog *Neue Straße*, die Touransicht der Sammlung und die Seiten für Benutzer und Rollen. Gespeichert wird über die echte EF-Core-Speicherung. Ersetzt sind nur die Browserdienste, also JavaScript-Interop und Navigation.
- Für Benutzer und Rollen startet der Lauf zusätzlich die App selbst im selben Prozess, an der Loopback-Adresse mit freiem Port und auf der SQLite-Datei des Abschnitts. Die Seiten sprechen wie im Betrieb über den `SecurityService` mit den Identity-Endpunkten der App. Der Testbestand hat die Konten orga@beispiel.de (Rolle Orga), annahme@beispiel.de (Rolle Annahme), team-nord@beispiel.de und team-sued@beispiel.de; ihre Passwörter erzeugt jeder Lauf neu. An- und Abmelden prüft der Test über den Anmeldeweg der App (`Account/Login`).
- Statt echtem E-Mail-Versand hat der Lauf ein Test-Postfach: einen kleinen Empfänger an der Loopback-Adresse, der Nachrichten nur sammelt. Die Mail-Einstellungen (`Smtp`) jedes Stores zeigen darauf. Zu Beginn sendet der Test eine Probenachricht mit denselben Einstellungen und demselben Client wie die App und findet sie im Test-Postfach. Am Ende prüft er, dass kein Ablauf eine E-Mail ausgelöst hat.
- Der Lauf stellt die Kultur des Rechners auf die invariante Kultur. Betrag, Datum und Sortierung müssen also aus der App selbst deutsch sein.
- Jede Prüfung steht als `PASS` oder `FAIL` mit ihrer ID in der Ausgabe. Am Anfang steht die verwendete Version von Radzen.Blazor, am Ende die Zahl der Prüfungen je ID. Exitcode `0` heißt alles grün, `1` heißt mindestens eine Abweichung oder eine ID ohne Prüfung.

### Beispiele des Pakets P1

Die Beispiele des Pakets P1 tragen im Lauf das Kennzeichen `P1-`. Bis Issue #21 liefen sie als E1 bis E7; die bloßen IDs E1 bis E6 gehören jetzt dem Paket P6 (siehe [Benutzer und Rollen im Test](#benutzer-und-rollen-im-test)).

| ID | Was der Test prüft |
| --- | --- |
| P1-E1 | Erika Beispiel, Ahornweg 7b, 12.12.2026, Testhof, 2 Bäume, Betrag 20 über **Speichern**: Die Statusausgabe auf der Liste zeigt „Abholung gespeichert: Erika Beispiel, Ahornweg 7b. Sie steht auf Tour Nord.“ mit dem Link „Tour Nord öffnen“ zur Touransicht, die Zeile ist markiert, und die Datenbank enthält genau diese eine Abholung. |
| P1-E2 | Dieselben Angaben ohne Straße über **Speichern**: Unter „Straße“ steht „Bitte Straße auswählen.“, das Feld ist als ungültig markiert und mit der Meldung verknüpft, alle anderen Eingaben stehen noch da, es gibt keine neue Abholung. |
| P1-E3 | Straße Ahornweg, leere Hausnummer, **Strg+Enter**: Unter „Hausnummer“ steht „Bitte Hausnummer angeben.“, die Eingaben bleiben, es gibt keine neue Abholung. |
| P1-E4 | Jonas Muster, Eichenstraße 12 mit den eingegebenen Werten 2 Bäume und Betrag 10 über **Speichern & neu**: Die Abholung ist mit diesen Werten gespeichert, das Formular bleibt offen mit Anmeldedatum 12.12.2026 und Annahmestelle Testhof, Name, Straße und Hausnummer sind leer, Anzahl Bäume steht auf 1 und Betrag auf 3, die Statusausgabe nennt die gespeicherte Abholung. |
| P1-E5 | Otto Ohnetour, Lindenstraße 4, 1 Baum, 10 Euro: Die Abholung ist gespeichert, die Statusausgabe warnt „… Achtung: Lindenstraße gehört noch zu keiner Sammeltour.“ mit dem Link „Straße einer Tour zuordnen“ nach `/streets`, und weder Tour Nord noch Tour Süd zeigt die Abholung. |
| P1-E6 | Im Bestand mit Lea Probe (Ahornweg 3), Erika Beispiel (Ahornweg 7b) und Karl Test (Birkenallee 21) zeigt die Suche nach „Ahornweg 7“ genau eine Zeile „Erika Beispiel“ mit „Bearbeiten“, darüber steht „1 von 3 Abholungen“. |
| P1-E7 | Im selben Bestand zeigt die Suche nach „Zypressenhain“ statt der Tabelle „Keine Abholung gefunden“ mit der Schaltfläche „Suche zurücksetzen“; danach stehen wieder alle drei Abholungen da. |

### Kriterien des Pakets

| ID | Was der Test prüft |
| --- | --- |
| P1-K1 | Menü links mit beiden Gruppen und Menü unten mit Start, Abholungen, Touren und Mehr; alle Einträge führen auf die heutigen Seiten. „Abholung erfassen“ steht im Rahmen jeder Seite. Der aktive Eintrag ist gekennzeichnet, auch auf Unterseiten. Jede Unterseite der App zeigt den Rückweg zu ihrer Übersicht, auch die Seiten zum Anlegen und Bearbeiten. Das Konto-Menü erscheint nur angemeldet; „Mehr“ enthält alle sechs Ziele und Abmelden. Jede Seite außer `/login` und `/unauthorized` verlangt die Anmeldung. Der Themenschalter und das Themen-Cookie sind entfallen. |
| P1-K2 | Alle sieben Pflichtfeldmeldungen an einem Formular, in dem auch die vorbelegten Felder ausdrücklich geleert sind, die Meldungen für Eingaben, die keine Zahl sind, Betrag `12,50` als 12,5, Tab-Reihenfolge ohne feste Positionen, Strg+Enter ohne Ausnahme für bestimmte Felder, Fokus im ersten fehlerhaften Feld. Zweimal „Speichern“ ergibt einen Datensatz. Lehnt die Datenbank ab, bleiben Seite und Eingaben stehen. **Vorbelegung** (`Capture.PrefillOnOpen`): Beim Öffnen stehen Anzahl Bäume auf 1 und Betrag auf 3; Name, Straße, Hausnummer, Zusatz, Telefon, E-Mail und Kommentar sind leer. Sind beide vorbelegten Felder geleert, stehen über **Speichern**, **Speichern & neu** und **Strg+Enter** jeweils „Bitte Anzahl der Bäume angeben.“ und „Bitte Betrag angeben.“ am Feld, die übrigen Eingaben bleiben, und es entsteht keine Abholung. **Unberührter Betrag und Strg+Enter im Erfolgsfall** (`Capture.CtrlEnterSavesWithUntouchedAmount`): In einer gültigen Erfassung wird nur die Anzahl auf 4 geändert, der Betrag bleibt auf 3 stehen. Strg+Enter ist die erste Speicheraktion: Die Datenbank enthält genau eine neue Abholung mit 4 Bäumen und Betrag 3, die Seite wechselt zur Liste mit Meldung und markierter Zeile, und es öffnet sich kein Folgeformular. Das Formularmodell liefert für das neue Formular und für das Folgeformular dieselben Startwerte 1 und 3. |
| P1-K3 | Tour unter der Straße, Meldung mit Tour oder Warnung, Wechsel zur Liste nur mit der ID in der Adresse, „In dieser Sitzung erfasst“ mit höchstens fünf Einträgen. Wird die Straße bei offenem Formular an anderer Stelle einer Tour zugeordnet, nennt die Meldung die Tour. |
| P1-K4 | Suche über alle vier Felder, kombinierte Filter, „Ohne Tour“, die drei Sortierungen samt Gleichstand, Trefferzahl und beide Leerzustände, einmal an der Auswahlregel direkt und einmal an der gerenderten Liste. Dort zeigt ein Bestand mit zwei Annahmestellen, dass die Suche über den Kommentar trifft, dass Suche, Tour und Annahmestelle zusammen weniger zeigen als jeder Filter allein und dass die Hausnummern 3, 7b und 12 einer Straße in dieser Reihenfolge stehen. Suchtext mit Anführungszeichen, Klammern und „or“ ergibt den Leerzustand. „Bearbeiten“ und „Löschen“ mit eindeutigem Namen je Zeile; nach dem Dialog bleiben Suche und Sortierung, auch wenn die korrigierte Abholung aus den Treffern fällt. Löschen direkt aus der frisch geöffneten Liste, ohne vorherigen Dialog, entfernt die Abholung und zeigt danach keine Fehlermeldung. Die Exportaktion nennt ihren Umfang und ruft die bisherigen Adressen ohne Suchparameter auf. |
| P1-K8 | Jedes Eingabefeld hat eine verknüpfte Beschriftung, die Fehlerliste meldet sich als Alarm, die Statusausgabe als Status. Das Stylesheet enthält den Fokusrahmen, mindestens 44 Pixel für alle verwendeten Schaltflächen samt den Textschaltflächen der Fehlerliste und „Suche zurücksetzen“, die Kartenansicht, die Speicherleiste über der unteren Navigation und den Abstand für die Navigation am Smartphone. Nach „Bearbeiten“ geht der Fokus zurück auf die Zeile oder, wenn sie aus den Treffern gefallen ist, auf die Überschrift der Liste. Die 20 Spalten des Exports der Abholungen sind unverändert. Die Testkonfiguration hat ein Test-Postfach statt echtem E-Mail-Versand. |

### Benutzer und Rollen im Test

Jeder Abschnitt hat einen frischen Bestand mit den vier Konten und den Rollen Orga und Annahme. Listen und Zähler liest der Test nach dem Speichern aus einer neu geöffneten Seite, nicht aus dem Formular. Der Lauf prüft am Ende, dass unter E1 bis E6 und P6-K1 bis P6-K4 nur Fälle dieses Pakets laufen.

| ID | Was der Test prüft |
| --- | --- |
| E1 | Mit den Rollen Orga und Annahme legt die Orga team-west@beispiel.de mit Rolle „Orga“ und Passwort an: Die Statusausgabe zeigt „Benutzer gespeichert: team-west@beispiel.de (Orga).“, und die Benutzerliste zeigt das Konto mit der Rolle „Orga“. |
| E2 | annahme@beispiel.de über **Bearbeiten** öffnen, Haken bei „Annahme“ weg, bei „Orga“ setzen, speichern: Die Statusausgabe zeigt „Benutzer gespeichert: annahme@beispiel.de (Orga).“, die Benutzerliste zeigt bei ihm nur „Orga“, die Rollenliste zählt bei „Annahme“ 0 Benutzer. |
| E3 | Bei team-sued@beispiel.de **Löschen** und bestätigen: Die Rückfrage nennt das Konto, danach fehlt es in der Liste, und die Anmeldung damit scheitert. |
| E4 | Unter „Neue Rolle“ den Namen „Fahrer“ eingeben und **Rolle anlegen**: Die Statusausgabe zeigt „Rolle angelegt: Fahrer.“, die Rollenliste zeigt Orga, Annahme und Fahrer, „Fahrer“ genau einmal und mit 0 Benutzern, und im Benutzerformular ist „Fahrer“ wählbar. |
| E5 | Noch einmal „Fahrer“: Am Feld steht „Diese Rolle gibt es schon.“, der Name bleibt im Feld, die Rollenliste zeigt „Fahrer“ weiter genau einmal. Dasselbe gilt für „fahrer“, „ Fahrer “ und „FAHRER“. |
| E6 | Bei der Rolle „Annahme“, die nur annahme@beispiel.de hat, **Löschen** und bestätigen: Die Rückfrage lautet wörtlich wie in der Tabelle oben, danach zeigt die Rollenliste nur „Orga“, die Benutzerliste bei annahme@beispiel.de „keine“, und das Konto meldet sich weiter an. |
| P6-K1 | Aufbau von Liste und Formular nach dem Entwurf. Jede Meldung des Formulars einmal, darunter ein zu schwaches Passwort und eine schon vergebene E-Mail, die der Server ablehnt: Meldung am Feld, Fehlerliste, Fokus, E-Mail und Rollenhaken bleiben, nichts gespeichert. E-Mail ändern: Der Anmeldename folgt, das Konto bleibt bestätigt, die Anmeldung gelingt mit der neuen Adresse und scheitert mit der alten. Das Konto „SuperUser“ bleibt mit unveränderter Kennung speicherbar. Ein beim Bearbeiten gesetztes Passwort gilt, ein leeres Feld lässt das Passwort. Rückfrage: Abbrechen und Esc ohne Änderung mit Fokus zurück auf „Löschen“; danach zeigt die neu geöffnete Benutzerliste das Konto weiter mit seiner Rolle und alle Konten wie vorher, und die Anmeldung mit dem bisherigen Passwort gelingt. Ein inzwischen gelöschtes Konto ergibt eine Fehlermeldung. Unbekannte Id, Meldung „ohne Rolle“, Leerzustand der Rollen. |
| P6-K2 | Hinweis, dass Rollen keine Rechte steuern, mit seinem Text. Leerer Name. Anlegen über die eigene Seite. Rollenliste nach Namen mit den tatsächlichen Zuordnungen. Rückfrage ohne Konto, mit einem und mit zwei Konten, Abbrechen und Esc, eine inzwischen gelöschte Rolle. Rollen mit den Namen `<b>Fahrer</b>` und „Müller & Söhne“ erscheinen in Liste, Statusausgabe, Checkbox und Rückfrage wörtlich als Text. Leerzustand „Noch keine Rollen“. |
| P6-K3 | Ohne Anmeldung weist jeder Identity-Endpunkt für Benutzer und Rollen ab, lesend wie schreibend, und der Bestand bleibt. Ein angemeldetes Konto ohne Rolle und eines mit Rolle sind an den Endpunkten gleich zugelassen: Benutzer und Rollen lesen, Rolle anlegen und löschen, Konto anlegen, ändern und löschen. **Seitenaufrufe über den Router der App** (`Access.Pages`): Als Gast leitet jede der fünf Verwaltungsadressen zur Anmeldeseite und liefert weder Seite noch Konto noch Rolle. Ein angemeldetes Konto ohne Rolle und eines mit Rolle bekommen dieselben fünf Seiten mit denselben Inhalten: Benutzerliste mit allen Konten, beide Benutzerformulare mit den Rollenhaken, Rollenliste und „Neue Rolle“. **Kontoänderungen mit beiden Konten** (`Access.Changes`): Jedes der beiden legt über die Seiten der Verwaltung eine Rolle und einen Benutzer mit Rolle an, ändert dessen Rollen und Passwort und löscht beide wieder, mit denselben Meldungen und demselben Ergebnis im Bestand und bei der Anmeldung. Seiten und Endpunkte behalten Adressen und Schutzattribut, ohne Rollenprüfung. Die Seiten arbeiten über den `SecurityService`. Keine neue Migration. Lehnt der Identity-Speicher einen Schritt ab, bleibt nichts halb gespeichert: weder Rollen noch Passwort beim Bearbeiten, kein Konto beim Anlegen. |
| P6-K4 | Die vier Seiten in der Prüfung der Schaltflächen-Klassen (mindestens 44 Pixel) und des tabindex. Jedes Feld und jede Checkbox hat eine verknüpfte Beschriftung, die Checkboxen stehen in der Gruppe „Rollen“, ihre Zeile ist mindestens 44 Pixel hoch. Beide Listen sind Tabellen mit Überschriftzeile, unsichtbarer Beschriftung und `data-label`; die Zahl der Benutzer steht in einer Zahlenspalte. Die Formulare nutzen die klebende Speicherleiste. Kein Datengitter, kein Zeilenklick, kein Doppelklick. Kein Ablauf löst eine E-Mail aus. |

### Prüfungen des Pilots aus Issue #9

Die Prüfungen des Pilots laufen einzeln weiter. Weil die Erfassung keine Dialogschleife mehr ist, heißen drei davon anders:

| Bisher | Jetzt |
| --- | --- |
| Dialog bleibt offen | Seite bleibt, keine Navigation |
| Kein weiterer Dialog öffnet sich | Kein Dialog öffnet sich |
| Dialog mit Ergebnis geschlossen, Erfolgsmeldung „Anmeldung gespeichert!“ | Wechsel zur Liste, Erfolgsmeldung in der Statusausgabe |

Die Pilotfälle tragen Baumanzahl und Betrag ausdrücklich ein. Sie hängen damit nicht von der Vorbelegung mit 1 Baum und 3 € ab.

| ID | Was der Test prüft |
| --- | --- |
| AC3 (Einrichtung) | Beide Straßen, über **Straßen → Add** mit Sammlungstour angelegt: Der Dialog schließt, und die gespeicherte Straße ist über einen neuen Datenkontext der gewählten Tour zugeordnet. |
| AC2 | Vier Fälle: fehlende Straße mit **Speichern**, fehlende Hausnummer mit **Speichern & neu**, fehlende Straße mit **Strg+Enter** und fehlende Hausnummer mit **Strg+Enter**. In jedem Fall: Die deutsche Meldung steht am leeren Feld, und dessen Beschriftung verweist auf dieses Feld. Annahmestelle, Name, Hausnummer oder Straße, Zusatz, Baumanzahl und Betrag bleiben erhalten. Die Seite bleibt stehen, es öffnet sich kein Dialog, und es erscheint kein Speicherfehler. Über einen neuen Datenkontext bleiben die Datenbank und beide Touren leer. |
| AC1 | Eine gültige Abholung *Ahornweg 7b* mit zwei Bäumen, über **Speichern** erfasst: kein Fehlerhinweis, die Seite wechselt zur Liste, und die Statusausgabe meldet die Abholung mit ihrer Tour. Nach erneutem Laden gibt es genau eine Abholung. Die Pilot-Tour Nord zeigt genau eine Zeile mit der Adresse `Musterstadt \| Ahornweg 7b` und der Anzahl `2`. |
| AC3 | Beide Touren werden getrennt über ihre IDs geöffnet. Die ID der gespeicherten Abholung steht genau einmal in der Pilot-Tour Nord und keinmal in der Pilot-Tour Süd, die auch keine Zeile mit der Adresse zeigt. Beide Durchläufe beginnen auf einem neuen, leeren Store und erzeugen je eine eigene Abholung. |

Grenzen des Tests:

- Er hat keinen Browser. Wie die Seiten am Bürorechner und am Smartphone aussehen und wie sie sich mit Tastatur und Touch bedienen lassen, prüft der Owner bei der Abnahme (siehe unten). Der Test prüft dafür Markup, Stylesheet und Handler.
- Strg+Enter löst der Test so aus, wie das Browser-Skript die .NET-Seite aufruft. Wohin der Fokus geht, liest er an den Aufrufen des Fokushelfers ab.
- Die Anmeldegrenze `[Authorize]` der Seiten prüft der Router der App. Für die Bedienung rendert der Test die Komponenten direkt und prüft, dass jede Seite das Attribut trägt. Für Benutzer und Rollen läuft die App mit: Dort meldet sich der Test über den Anmeldeweg an und ruft als Gast, als Konto ohne Rolle und als Konto mit Rolle die Identity-Endpunkte und die fünf Verwaltungsseiten auf. Die Seiten kommen dabei über den Router der App, so fertig aufgebaut, wie die App sie beim Aufruf der Adresse ausliefert. Die Kontoänderungen beider angemeldeten Konten laufen über die direkt gerenderten Seiten mit dem Anmelde-Cookie des jeweiligen Kontos; die Endpunkte der App entscheiden über den Zugriff. Für die übrigen Seiten der App bleibt es bei der Prüfung des Attributs. Die laufende Browser-Sitzung nach dem Seitenaufruf (die Verbindung für die Bedienung) gehört zur Abnahme.
- Er läuft gegen SQLite. Der Betrieb mit Postgres ist damit nicht geprüft.
- Die Radzen-Version ist im App-Projekt nicht festgelegt. Der Lauf nennt die verwendete Version in seiner ersten Zeile.

## Bedienbarer Stand lokal

Für die Abnahme startet man die App lokal mit einer eigenen, leeren SQLite-Datenbank. Die App lauscht dabei nur auf der Loopback-Adresse. Die Einstellungen `DatabaseProvider` und `ConnectionStrings:Application` gelten für beide Datenkontexte (Anwendung und Identität), deshalb setzt man sie vor dem Start explizit:

```sh
export ASPNETCORE_ENVIRONMENT=Development
export DatabaseProvider=Sqlite
export ConnectionStrings__Application="Data Source=$(mktemp -d)/ctm-pilot.db"
dotnet run --project src/ChristmasTreeManager --urls http://127.0.0.1:5000
```

Beim Start legt die App die Tabellen über die Migrationen an. Danach `http://127.0.0.1:5000` im Browser öffnen.

**Anmeldung.** Nur in der Umgebung `Development` nimmt die Anmeldeseite den lokalen Entwicklungszugang an: Benutzername `admin`, Kennwort `admin`. In jeder anderen Umgebung ist er abgeschaltet. Die App selbst prüft die Loopback-Adresse nicht. Dass nur der eigene Rechner zugreift, sorgt allein der Start mit `--urls http://127.0.0.1:5000`. Alle Seiten außer der Anmeldung bleiben ohne Anmeldung gesperrt.

### Stammdaten anlegen

Dieselben synthetischen Daten wie im Test über die Oberfläche anlegen. Auf diesen Seiten heißt die Schaltfläche für einen neuen Eintrag noch **Add**.

| Menü → Add | Eingaben |
| --- | --- |
| Annahmestellen | Name `Pilot-Annahmestelle Testhof`, Addresse `Testweg 1` |
| Sammlung | Name `Pilot-Tour Nord` |
| Sammlung | Name `Pilot-Tour Süd` |
| Straßen | Postleitzahl `99999`, Stadt `Musterstadt`, Ortsteil `Pilot`, Name `Ahornweg`, Sammlungstour `Pilot-Tour Nord` |
| Straßen | Postleitzahl `99999`, Stadt `Musterstadt`, Ortsteil `Pilot`, Name `Birkenallee`, Sammlungstour `Pilot-Tour Süd` |
| Straßen | Postleitzahl `99999`, Stadt `Musterstadt`, Ortsteil `Pilot`, Name `Lindenstraße`, ohne Sammlungstour |

### Ablauf prüfen

1. **Abholung erfassen** im Menü links wählen. Der Fokus steht im Namen, die Annahmestelle ist vorgewählt, in *Anzahl Bäume* steht `1` und in *Betrag in Euro* steht `3`.
2. Namen `Erika Pilot` eingeben, die Straße leer lassen, Hausnummer `7`, Zusatz `b`, Anzahl Bäume von `1` auf `2` und Betrag von `3` auf `20` ändern. Dann **Speichern** und anschließend **Strg+Enter** im Namensfeld. Unter *Straße* steht „Bitte Straße auswählen.“, oben steht der Hinweis, alle Eingaben bleiben stehen.
3. Straße `Ahornweg | Musterstadt` wählen. Darunter steht „Kommt auf Pilot-Tour Nord“. **Speichern.** Die Liste öffnet sich, die neue Zeile ist markiert, und oben steht „Abholung gespeichert: Erika Pilot, Ahornweg 7b. Sie steht auf Pilot-Tour Nord.“
4. **Pilot-Tour Nord öffnen** in der Meldung wählen. Die Touransicht zeigt genau eine Zeile mit der Adresse `Musterstadt | Ahornweg 7b` und der Anzahl `2`. Über „Alle Touren“ zurück und `Pilot-Tour Süd` öffnen: Diese Abholung erscheint dort nicht.
5. Wieder **Abholung erfassen**: `Otto Ohnetour`, `Lindenstraße`, Hausnummer `4`, die vorbelegte Anzahl `1` stehen lassen, Betrag `10`, dann **Speichern & neu**. Die Meldung warnt, dass die Lindenstraße noch zu keiner Sammeltour gehört, mit dem Link „Straße einer Tour zuordnen“. Das Formular behält Datum und Annahmestelle, Anzahl Bäume steht wieder auf `1` und Betrag wieder auf `3`, die übrigen Felder sind leer. Rechts steht die Abholung unter „In dieser Sitzung erfasst“ mit „keine Tour“.
6. Im offenen Formular `Vera Vorgabe`, `Birkenallee`, Hausnummer `5` eingeben, Anzahl und Betrag nicht anfassen, dann **Strg+Enter**. Die Liste öffnet sich, die neue Zeile ist markiert, zeigt 1 Baum und 3,00 € und steht auf Pilot-Tour Süd. Es öffnet sich kein weiteres Formular.
7. In der Liste nach `Ahornweg 7` suchen: eine Zeile, darüber „1 von 3 Abholungen“. Nach `Zypressenhain` suchen: „Keine Abholung gefunden“ mit **Suche zurücksetzen**. Den Tourfilter auf **Ohne Tour** stellen: nur Otto Ohnetour.
8. **Abholung erfassen** öffnen, `Lars Leerfeld`, `Birkenallee`, Hausnummer `6` eingeben, beide vorbelegten Felder leeren und **Speichern**. Unter *Anzahl Bäume* steht „Bitte Anzahl der Bäume angeben.“, unter *Betrag in Euro* steht „Bitte Betrag angeben.“. Es entsteht keine Abholung.

### Sicht und Bedienung, vom Owner zu prüfen

Diese Punkte kann der Test nicht zeigen. Sie gehören zur Abnahme am Bürorechner und am Smartphone oder in der Smartphone-Ansicht des Browsers.

- **Bürorechner:** Menü links, Konto oben rechts, Formular mit Seitenspalte, Tabelle mit sichtbarem „Bearbeiten“ und „Löschen“.
- **Smartphone:** Menü unten, „Abholung erfassen“ oben als Plus, „Mehr“ mit allen Einträgen. Die Liste zeigt Karten, „Bearbeiten“ und „Löschen“ stehen getrennt untereinander. Im Formular klebt die Leiste mit „Speichern“ über dem Menü, und der letzte Inhalt jeder Seite wird vom Menü nicht verdeckt.
- **Dialoge am Smartphone:** „Bearbeiten“ und die Rückfrage beim Löschen liegen über dem Menü unten.
- **Tastatur:** Mit Tab durch Menü, Formular und Liste gehen. Die Reihenfolge folgt der Seite, und ein blauer Rahmen zeigt immer, wo der Fokus steht. Das Konto-Menü schließt mit Esc.
- **Vorbelegte Felder:** Beim Öffnen von **Abholung erfassen** und nach **Speichern & neu** stehen `1` in *Anzahl Bäume* und `3` in *Betrag in Euro*, am Bürorechner und am Smartphone gut lesbar. Beide Werte lassen sich mit Tastatur und Touch markieren, überschreiben und leeren.
- **Strg+Enter ohne Feldwechsel:** Im Formular als Letztes den Betrag tippen und sofort Strg+Enter drücken. Die Abholung wird mit diesem Betrag gespeichert.
- **Direktaufruf:** `http://127.0.0.1:5000/registration/add` direkt öffnen und neu laden. Danach steht der Fokus im Namen, und Speichern und Strg+Enter arbeiten.
- **Rückweg:** `http://127.0.0.1:5000/street/add` und `http://127.0.0.1:5000/collection-tour/add` direkt öffnen. Oben steht „Alle Straßen“ beziehungsweise „Alle Touren“ und führt zur Übersicht.
- **Kleine Schaltflächen am Smartphone:** Im Formular ohne Angaben speichern und einen Eintrag der Fehlerliste antippen; in der Liste nach `Ahornweg` suchen und **Suche zurücksetzen** neben der Trefferzahl antippen. Beide lassen sich gut treffen.
- **Fokus nach der Korrektur:** In der Liste nach einem Namen suchen, die Zeile über **Bearbeiten** öffnen, den Namen ändern und speichern. Die Zeile verschwindet aus den Treffern, und der nächste Tab-Schritt beginnt oben in der Liste.
- **Helle Darstellung:** Wer früher die dunkle Darstellung gewählt hatte, sieht die App jetzt hell.
- **Heutige Seiten im neuen Rahmen:** Anmeldung, Start, Sammlung und Straßen ansehen, auch am Smartphone. Sie müssen lesbar und bedienbar sein.

Für **Benutzer und Rollen** kommen diese Punkte dazu. Mit dem lokalen Entwicklungszugang lassen sich Rollen und Konten anlegen, zum Beispiel die Rollen `Orga` und `Annahme` und das Konto `team-west@beispiel.de`.

- **Smartphone:** Benutzer- und Rollenliste erscheinen als Karten. Die Rollen-Checkboxen im Benutzerformular lassen sich gut treffen. „Speichern“ klebt über dem Menü unten. Beide Rückfragen („Benutzer löschen?“, „Rolle löschen?“) liegen über dem Menü.
- **Tastatur:** Mit Tab durch Liste und Formular gehen; die Reihenfolge folgt der Seite. An den Checkboxen ist der blaue Fokusrahmen sichtbar. Beide Rückfragen schließen mit Esc, danach steht der Fokus wieder auf „Löschen“.
- **Browser mit Passwortmanager:** Das Formular „Neuer Benutzer“ wird nicht mit den eigenen Zugangsdaten gefüllt.
