# Spezifikation 14: Christbaum Manager neu gestalten

## Kurz gesagt

Der Christbaum Manager bekommt eine neue Oberfläche, die sich nach den Aufgaben richtet. Die Orga steuert die Aktion am Bürorechner. Annahmestellen erfassen und korrigieren Abholungen. Sammelteams finden am Smartphone ihre Tour mit allen Adressen. Daten, Abläufe und Zugriffsrechte bleiben wie heute. Neu sind Navigation, Seiten, Texte und Gestaltung. Ein klickbarer Entwurf zeigt alles im Browser.

Umgesetzt wird in drei Schritten mit sechs kleineren Änderungen:

- Start und Abholungen, danach die Sammlung mit Tourdetail und Ausdrucken.
- Straßen und Annahmestellen, danach die Zettelverteilung.
- Anmeldung und Profil, danach Benutzer und Rollen.

Nicht dabei: Zahlungen, neue Rechte, Datenübernahme, Wechsel von Anmeldeverfahren oder Hosting, kostenpflichtige Dienste.

Das sollten Sie wissen:

- „Anmeldungen“ heißen künftig „Abholungen“, denn „Anmelden“ meint auch das Einloggen.
- Erfassen und Bearbeiten öffnen eine eigene Seite statt eines Dialogs.
- Nach dem Speichern nennt die Meldung die Tour. Hat die Straße keine Tour, warnt sie.
- Die Startseite behält „Einnahmen“ und „Spenden“ mit der heutigen Berechnung.
- Exportdateien behalten ihre heutigen Spalten. Neu: In CSV-Dateien verrutschen keine Spalten mehr, Excel im Zetteltourdetail funktioniert.
- Wer eine Straße oder Annahmestelle löscht, löscht wie heute alle ihre Abholungen mit. Die Rückfrage nennt diese Abholungen künftig vorher. Eine Tour mit Straßen lässt sich nicht löschen.
- Der Schalter für die dunkle Darstellung entfällt.

Risiken und offene Punkte:

- Die Exportdateien lassen sich heute laut Quelltext ohne Anmeldung abrufen, mit Namen, Adressen und Telefonnummern. Der Entwurf ändert das nicht; dafür empfehle ich ein eigenes kleines Issue.
- Die neuen Tests laufen erst bei jeder Änderung automatisch, wenn jemand sie in die bestehende Prüfung einträgt.
- Darstellung am Smartphone und Bedienung mit Tastatur und Touch prüfen Sie selbst am Entwurf.

Ich empfehle die Freigabe. Der erste Schritt bringt den größten Nutzen und ist mit dem bestehenden Pilottest abgesichert.

## Ziel und Nutzer

Ein neuer Nutzer findet Erfassung, Korrektur, Suche und Tourarbeit ohne Einweisung. Ein Sammelteam liest seine Tour unterwegs am Smartphone.

| Nutzer | Gerät | Hauptaufgaben |
| --- | --- | --- |
| Orga | Bürorechner | Kennzahlen lesen, Touren und Stammdaten pflegen, Listen ausgeben, Konten verwalten |
| Annahmestelle | Bürorechner oder Tablet | Abholungen in Serie erfassen, suchen, korrigieren |
| Sammelteam | Smartphone, draußen | eigene Tour öffnen, Adressen in Fahrreihenfolge, Kommentar und Telefon lesen |

Die Gruppen beschreiben Aufgaben, keine Rechte. Heute sieht jedes angemeldete Konto alles, und das bleibt so.

> Nachtrag: Diese Gleichbehandlung galt bis zur Spezifikation #32 (Rechte je Rolle). Seit Issue #36 gilt sie nur noch, bis Rollenrechte beim Start eingeschaltet sind; danach bestimmen die Rechte der Rollen, was ein Konto sieht und tut. Siehe [Rollenrechte](../../product/ctm-pilot.md#rollenrechte).

Betrieb laut README und Hosting-Dateien: Container-Web-App hinter einem HTTPS-Proxy mit der bestehenden Anmeldung. Instanz und Nutzerzahl sind nicht belegt; ich plane für eine Organisation, einen saisonalen Einsatz und wenige gleichzeitige Nutzer. Das Beispiel mit einem Orga-Platz, einer Annahmestelle und zwei Sammelteams begrenzt die Nutzung nicht.

## Umfang

Im Umfang sind alle heutigen Bereiche: Start und Übersicht, Abholungen mit Suche und Bearbeitung, Annahmestellen, Straßen mit Tourzuordnung, Zettelverteilung und Sammlung mit Tourdetail, die Exporte an ihrem Ort sowie Anmeldung, Profil, Benutzer und Rollen.

Nicht im Umfang:

- PayPal-Import, echter Zahlungsfluss und Haushaltsportal (Issue 8)
- Wahl oder Wechsel von Anmelde- und Hostinganbietern, Datenmigration, Produktionsumstellung, kostenpflichtige Dienste
- neue Berechtigungen, etwa eine Ansicht nur für die eigene Tour, und der Schutz der Exportadressen
- neue Spalten, deutsche Spaltenköpfe oder andere Inhalte in den Exportdateien
- neue Löschregeln, Rückgängig nach dem Löschen, dunkle Darstellung, Offline-Betrieb
- die betriebliche Bedeutung des Abzugs bei „Spenden“ und die Architekturvorschläge der Projektanalyse

## Ablauf

### Navigation

```text
Büro, Desktop                          Smartphone
+--------------+-------------------+   +----------------------+
| [+ Abholung] | Konto-Menü     ▾  |   | ‹ Zurück      Konto  |
| Arbeit       +-------------------+   +----------------------+
|  Start       |                   |   |                      |
|  Abholungen  |  Inhalt           |   |  Inhalt              |
|  Sammlung    |                   |   |                      |
|  Zettel      |                   |   |  [Speichern] klebt   |
| Stammdaten   |                   |   +----------------------+
|  Straßen     |                   |   | Start Abholungen     |
|  Annahme-    |                   |   | Touren Mehr          |
|  stellen     |                   |   +----------------------+
+--------------+-------------------+
```

Am Desktop steht links das Menü in zwei Gruppen, darüber immer „Abholung erfassen“. Profil, Benutzer, Rollen und Abmelden liegen im Konto-Menü oben rechts. Am Smartphone liegen unten Start, Abholungen, Touren und Mehr; unter „Mehr“ stehen Stammdaten und Konto. Unterseiten haben oben „Zurück“.

### Bereiche

| Bereich | Einstieg | Hauptaktion | Ergebnis | Rückweg | Paket |
| --- | --- | --- | --- | --- | --- |
| Start und Übersicht | nach der Anmeldung, Menü | Aufgabe wählen | Sprung in Erfassung, Suche, Tour | Menü | P1 |
| Abholung erfassen | Knopf oben, Start, Liste | Speichern, Speichern & neu | Meldung mit Tour | Abbrechen | P1 |
| Abholungen suchen und korrigieren | Menü, Start | suchen, sortieren, bearbeiten, löschen | gefilterte Liste, Änderung | Menü, Zurück | P1 |
| Export Abholungen | „Exportieren“ in der Liste | Format wählen | Datei wie die Liste | Schließen | P1 |
| Sammlung mit Tourdetail | Menü, Tourkarten auf Start | Tour anlegen, öffnen, Team pflegen | Adressen in Fahrreihenfolge | „Alle Touren“ | P2 |
| Exporte Sammlung | „Exportieren“ in Tourliste und Tour | Format wählen | Tourliste oder Ausdruck | Schließen | P2 |
| Straßen und Tourzuordnung | Menü, Start „Zu klären“ | anlegen, Touren zuordnen | Abholungen auf der richtigen Tour | Menü, Zurück | P3 |
| Annahmestellen | Menü | anlegen, bearbeiten, löschen | Auswahl in der Erfassung | Menü, Zurück | P3 |
| Exporte Stammdaten | „Exportieren“ in den Listen | Format wählen | Datei wie die Liste | Schließen | P3 |
| Zettelverteilung mit Tourdetail | Menü, Reiter bei Touren | Tour anlegen, öffnen | Straßen mit Zettelsumme | „Alle Zetteltouren“ | P4 |
| Exporte Zettelverteilung | „Exportieren“ in Tourliste und Tour | Format wählen | Tourliste, Straßen, Ausdruck | Schließen | P4 |
| Anmeldung, Passwort vergessen, Registrieren | jede geschützte Seite | Anmelden | gewünschte Seite | Links zur Anmeldung | P5 |
| Profil und Passwort | Konto-Menü, „Mehr“ | Passwort ändern, Abmelden | Meldung | Menü | P5 |
| Benutzer | Konto-Menü, „Mehr“ | anlegen, bearbeiten, Rollen zuweisen, löschen | Liste mit Rollen | Zurück | P6 |
| Rollen | Konto-Menü, „Mehr“ | anlegen, löschen | Rollenliste | Menü | P6 |

Sammeltouren ergeben sich aus der Straße. Eine Abholung bekommt keine eigene Tourwahl.

Solange ein späteres Paket fehlt, führen seine Menüpunkte auf die heutigen Seiten. Das gilt auch für die beiden Links „Straßen zuordnen“ auf dem Start, bei Straßen ohne Sammeltour und ohne Zetteltour, und für „Straße einer Tour zuordnen“ in der Warnung nach dem Speichern: Bis P3 öffnen alle drei die heutige Straßenseite. Dort öffnet die Orga die Straße wie heute im Dialog und wählt Sammel- oder Zetteltour. Ab P3 öffnen die Startlinks die Straßenliste mit dem Filter „Ohne Sammeltour“ beziehungsweise „Ohne Zetteltour“ und die Warnung das Formular der Straße.

### Hauptweg: von der Erfassung zur Tour

```text
Start --> Abholung erfassen --> Speichern
                 |   Fehler: Meldung am Feld, Eingaben bleiben
                 v
  "Abholung gespeichert ... Sie steht auf Tour Nord."
                 |  Link "Tour Nord öffnen"
                 v
  Tourdetail in Fahrreihenfolge --> Exportieren --> Vorschau
                 |                                   --> Datei
                 +--> Korrigieren --> Abholung bearbeiten
```

- **Erfassen.** Pflichtfelder wie heute: Anmeldedatum, Annahmestelle, Name, Straße, Hausnummer, Anzahl Bäume, Betrag. Telefon, E-Mail und Kommentar sind aufklappbar. Unter der Straße steht sofort, auf welche Tour die Abholung kommt. Beim Öffnen sind Anzahl Bäume mit 1 und Betrag mit 3 € vorbelegt; beide Werte lassen sich ändern.
- **Fehler.** Die deutschen Meldungen aus dem Pilot stehen am Feld. Oben fasst ein Hinweis zusammen, was fehlt, und der Fokus springt ins erste fehlerhafte Feld. Alle Eingaben bleiben, nichts wird gespeichert. Das gilt für Speichern, Speichern & neu und Strg+Enter.
- **Speichern.** Die Liste öffnet sich, die neue Zeile ist markiert, und die Meldung nennt Name, Adresse und Tour mit Link. Ohne Tour warnt sie.
- **Speichern & neu.** Das Formular leert sich bis auf Datum und Annahmestelle; Anzahl Bäume steht wieder auf 1 und Betrag auf 3 €. Der Fokus steht im Namen, daneben die Abholungen dieser Sitzung.
- **Suchen.** Ein Feld durchsucht Name, Straße mit Hausnummer, Telefon und Kommentar. Dazu kommen Filter für Annahmestelle und Tour, auch „Ohne Tour“, und die Sortierung „Neueste zuerst“, „Name A–Z“ oder „Straße und Hausnummer“. Die Trefferzahl steht über der Liste. Ohne Treffer gibt es einen Hinweis mit „Suche zurücksetzen“.
- **Korrigieren.** „Bearbeiten“ in jeder Zeile, „Korrigieren“ im Tourdetail, kein Doppelklick nötig. Wechselt die Tour, sagt die Meldung von wo nach wo.
- **Tourdetail.** Teamangaben und Zähler oben. Die Abholungen stehen nach Straße gruppiert in der heutigen Reihenfolge: Position der Straße, Straßenname, Hausnummer. Eine Tour ohne Straßen und eine Tour ohne Abholungen erklären jeweils den nächsten Schritt.
- **Start.** Drei Aufgaben, Kennzahlen, „Zu klären“ für Straßen ohne Tour, Tourkarten, Bäume je Tag und je Annahmestelle, zuletzt Erfasstes.
- **Anmeldung.** Wie heute, mit deutschen Texten; die versendeten E-Mails bleiben unverändert.

### Exporte

Jede Liste und jedes Tourdetail hat „Exportieren“. Der Dialog nennt Umfang, Reihenfolge und Zeilenzahl und zeigt die ersten Zeilen. Die Dateien behalten Spalten und Werte der heutigen App, die Kopfzeile also die Eigenschaftsnamen wie „Customer“. Auch der Straßenname zeigt den Hausnummernbereich wie heute, etwa „Ahornweg 3-ꝏ | Musterstadt“ für ab Hausnummer 3; Vorschau und Datei sind gleich. Die genauen Kopfzeilen stehen in den Paketbeispielen.

| Ansicht | Formate | Inhalt | Zeilen und Reihenfolge |
| --- | --- | --- | --- |
| Abholungen | CSV, Excel | 20 Spalten der Abholung | Suche, Filter und Sortierung der Liste |
| Sammeltouren | CSV, Excel | 10 Spalten der Tour mit Team | alle, nach Namen |
| Sammeltourdetail | CSV, Excel | Id, Adresse, Name, Bäume, Kommentar, Telefon, E-Mail | Reihenfolge der Tour |
| Sammeltourdetail | PDF | Kopf mit Tour und Team, je Abholung Adresse, Name, Bäume, Kommentar, „Summe Bäume“; ohne Telefon und E-Mail | Reihenfolge der Tour |
| Zetteltouren | CSV, Excel | 7 Spalten der Tour | alle, nach Namen |
| Zetteltourdetail | CSV, Excel | 16 Spalten der Straße | Straßen der Tour nach Namen |
| Zetteltourdetail | PDF | Kopf mit Tour und Team, je Straße Ort, Straße, Zettel zweimal nebeneinander, zweimal „Summe Zettel“ | nach Straßennamen |
| Straßen | CSV, Excel | 16 Spalten der Straße | Suche, Filter und Sortierung der Liste |
| Annahmestellen | CSV, Excel | 7 Spalten | alle, nach Namen |

Neu sind nur drei Dinge. CSV setzt Felder mit Komma, Anführungszeichen oder Zeilenumbruch in Anführungszeichen. Excel im Zetteltourdetail liefert eine Datei; heute passiert dort nichts. Die Dateinamen folgen dem Entwurf, etwa „sammeltour-tour-nord.pdf“. Eine leere Auswahl ergibt nur die Kopfzeile, ein leerer Ausdruck nur Kopf, Team und Summe 0. Der Export eines Tourdetails folgt immer der Tour, nicht einer Suche.

### Löschen

Löschen bleibt endgültig und folgt den Regeln der Datenbank von heute. Neu ist, dass die Rückfrage die Folgen vorher nennt.

- **Abholung:** Die Rückfrage nennt Name, Adresse und Tour.
- **Straße oder Annahmestelle:** Ihre Abholungen werden mitgelöscht. Die Rückfrage nennt deren Zahl und die ersten drei, der Knopf heißt etwa „Straße und 1 Abholung löschen“. Ohne Abholungen genügt eine einfache Rückfrage.
- **Sammel- oder Zetteltour:** Hat sie noch Straßen, lässt sie sich nicht löschen; der Dialog nennt die Straßen und bietet nur „Schließen“. Die Datenbank hat heute keine Regel für Straßen einer gelöschten Tour.
- **Benutzer und Rollen:** Die Rückfrage nennt das Konto beziehungsweise die Konten, die eine Rolle verlieren. Die Konten bleiben bestehen.

### Büro und Smartphone

- **Desktop** für Erfassung und Pflege: Menü links, Tabellen mit sichtbarem „Bearbeiten“, Formular mit Seitenspalte.
- **Smartphone** für die Sammlung: Menü unten, Tabellen werden Karten, im Tourdetail steht die Adresse groß und die Baumzahl rechts. Die Speichern-Leiste klebt über dem Menü.
- **Beide:** Alle Schaltflächen, Links in Knopfform und Felder sind mindestens 44 Pixel hoch, auch die kleinen Knöpfe wie „Korrigieren“. Systemschrift in 16 Pixel, gleich breite Ziffern. Jedes Feld hat eine verknüpfte Beschriftung. Ein blauer Fokusrahmen ist immer sichtbar. Meldungen kommen in einer Statusausgabe, Fehlerlisten als Alarm. Dialoge schließen mit Esc und geben den Fokus zurück.
- **Gestaltung:** helle, ruhige Flächen, dunkles Tannengrün für Aktionen, Orange nur für Warnungen. Feuerwehrfarben, Wappen und das alte Layout sind kein Vorbild.

### Verdrahtung in der App

Die App behält ihre Adressen, Dienste und Datenmodelle. Neu sind Layout, Seiten und Stylesheet. Radzen bleibt die Komponentenbibliothek und bekommt ein eigenes Thema.

| Entwurf | heutige Ansichten | Dienst |
| --- | --- | --- |
| Start | `Index` | `ApplicationDbService` |
| Abholungen, Erfassen | `Registrations`, `AddRegistration`, `EditRegistration` | `ApplicationDbService` |
| Sammlung | `CollectionTours`, `Add/EditCollectionTour`, `RegistrationsForCollectionTour` | `ApplicationDbService` |
| Zettelverteilung | `DistributionTours`, `Add/EditDistributionTour`, `StreetsForDistributionTour` | `ApplicationDbService` |
| Straßen, Annahmestellen | `Streets`, `Add/EditStreet`, `RegistrationPoints`, `Add/EditRegistrationPoint` | `ApplicationDbService` |
| Exporte | Exportmenüs der Listen | `ExportController`, `ExportService` |
| Anmeldung, Profil | `Login`, `ResetPassword`, `RegisterApplicationUser`, `Profile` | `SecurityService`, `AccountController` |
| Benutzer, Rollen | `ApplicationUsers`, `Add/EditApplicationUser`, `ApplicationRoles`, `AddApplicationRole` | `SecurityService` |
| Rahmen | `MainLayout`, `LoginLayout`, `site.css` | – |

Die Löschsperre für Touren ist eine Prüfung vor dem Löschdienst, keine Datenmodelländerung. Der Entwurf simuliert Anmeldung und Dateien im Browser, ohne Netzwerkaufrufe und fremde Dateien.

## Abnahmekriterien

### Entwurf

| ID | Kriterium | Nachweis |
| --- | --- | --- |
| AC1 | Neue Informationsarchitektur erlebbar, verständliche Einstiege, Paket je Bereich sichtbar | „Pakete zeigen“, Seite „Über den Entwurf“; Prüfskript gleicht Einstiege, Bereiche, Routen und Pakete ab |
| AC2 | Erfassung, Fehler, Speichern, Suche, Korrektur, Tour und Export an Beispielen durchspielbar; leere Listen, fehlende Angaben und Meldungen gestaltet | Prüfskript spielt die Fälle mit den Zustandsfunktionen des Entwurfs durch |
| AC3 | Bewusstes Layout für Büro und Smartphone, Tastatur und Touch, sichtbarer Fokus, klare Beschriftungen | Prüfskript prüft Markup aller Ansichten, die Höhe jeder verwendeten Knopfklasse und die CSS-Regeln; Sicht und Bedienung prüft der Owner am Entwurf |
| AC4 | Entwurf, Spezifikation und Pakete im Spec-Ordner, Autor und Review nachvollziehbar | Prüfskript prüft Dateien, Eigenständigkeit, JSON und Pakete und gleicht die zitierten Meldungen, Kopfzeilen und Reihenfolgen der Paketbeispiele mit dem Entwurf ab; Abschnitt „Übergabe“ |

Das Prüfskript läuft ohne Browser und ohne Netz: `node openspec/changes/archive/2026-12-09-issue-14-neugestaltung/mockup-check.mjs`. Es gibt je Fall `PASS` oder `FAIL` mit der Kriteriums-ID aus.

### Umsetzung

Diese Kriterien gelten für die späteren Pakete und sind getrennt von denen des Entwurfs. Jedes Paket hat in `work-packages.json` eigene Kriterien und Beispiele; die Beispiele werden zu automatischen Tests. Für alle Pakete gilt:

- **G1 Bedienung.** Die Regeln aus „Büro und Smartphone“; alles geht per Tastatur, ohne Doppelklick.
- **G2 Daten und Rechte.** Adressen, Dienste, Datenmodell und Berechtigungen bleiben. Keine Migration.
- **G3 Exporte.** Die Regeln aus „Exporte“.
- **G4 Löschen.** Die Regeln aus „Löschen“.
- **G5 Tests.** Die Tests rendern die echten Komponenten ohne Browser wie der Pilottest. Sie laufen gegen eine frische SQLite-Datenbank mit dem Testbestand und ein Test-Postfach statt echtem E-Mail-Versand. Der Pilottest aus Issue 9 bleibt grün.

Der Testbestand entspricht dem Entwurf: Annahmestelle Testhof; Tour Nord und Tour Süd mit Teams; Zettel West und Zettel Ost; Ahornweg und Eichenstraße auf Tour Nord, Birkenallee und Kastanienweg auf Tour Süd, die Lindenstraße ohne Tour; vier Abholungen mit 6 Bäumen und 58 Euro; die Konten orga@beispiel.de, annahme@beispiel.de, team-nord@beispiel.de und team-sued@beispiel.de.

## Entscheidungen

### Getroffen

Navigation, Seiten, Exporte und Löschen sind oben unter „Ablauf“ festgelegt. Dazu kommen:

- Neue Namen: „Abholungen“ statt „Anmeldungen“, „Zettelverteilung“ statt „Zettelaustragen“, „Neue …“ statt „Add“.
- „Einnahmen“ und „Spenden“ behalten die heutige Berechnung, wie für die Geldsummen entschieden. Eine kleine Zeile nennt die Rechnung, nicht ihre Bedeutung.
- Tourlisten und Annahmestellen bekommen keine Suche, weil es nur wenige Einträge gibt.

### Offen

- **Zahlungen aus Issue 8.** Die Abhängigkeit liegt am Erfassungseingang. Eine bestätigte Abholzahlung muss eindeutig einer Adresse und einer Baumanzahl zugeordnet werden können und sich von einer separaten Spende unterscheiden. Welche Angaben der vorhandene Zahlungsweg liefert, klärt erst der spätere Integrationsentwurf. Dann bekommt die Erfassung womöglich eine Zahlungsangabe. Die Pakete hier brauchen Issue 8 nicht.
- **Geldsummen.** Bedeutung und Höhe des Abzugs bei „Spenden“ klärt der Owner getrennt.
- **Ungeschützte Exportadressen.** Laut Quelltext fehlt der Anmeldeschutz an den Exportadressen. Das gehört in ein eigenes Issue.
- **Löschen sperren statt mitlöschen.** Falls Sie das Mitlöschen von Abholungen lieber verbieten wollen, wäre das eine eigene Entscheidung. Die Rückfrage im Entwurf macht die Folgen bis dahin sichtbar.
- **CI.** Die CI baut heute nur. Ob sie die neuen Tests ausführt, entscheidet der Owner; die Factory ändert keine Workflows.

## Arbeitspakete

Alle Pakete beginnen erst nach der Designfreigabe. Die drei Schritte aus dem Plan bleiben, jeder ist in zwei Pakete geteilt. Grund: Jedes Paket hat höchstens zwölf prüfbare Beispiele. Mit je einem Beispiel pro Ausgabe und Format sowie für Anlegen, Ändern, Löschen und die wichtigen Fehlerfälle passt kein Schritt in ein Paket. Kleinere Pakete sind auch schneller geprüft.

- **P1 · Arbeitsoberfläche, Start und Abholungen (Stufe L).** Das Paket baut den gemeinsamen Rahmen mit Layout, Thema, Formular- und Meldungsmustern zusammen mit dem meistgenutzten Ablauf. Getrennt wäre keins von beiden für Nutzer prüfbar, und alle anderen Pakete bauen darauf auf. Prüfung: Pilottest und Beispiele E1 bis E12.
- **P2 · Sammlung mit Tourdetail und Sammelausgaben (Stufe M),** nach P1.
- **P3 · Straßen und Annahmestellen (Stufe M),** nach P1; liefert die gefilterten Einstiege vom Start.
- **P4 · Zettelverteilung (Stufe M),** nach P1 und P3, weil die Zuordnung im Straßenformular geschieht.
- **P5 · Anmeldung und Profil (Stufe M),** nach P1; die Berechtigungslogik bleibt.
- **P6 · Benutzer und Rollen (Stufe S),** nach P1.

Beispiele und Kriterien je Paket stehen in `work-packages.json` im selben Ordner.

## Übergabe

- **Entwurfsautor:** Claude, Modell Claude Opus 5.5 (`claude-opus-5-5`), in der Software Factory. Überarbeitet in Versuch 7 zu Issue 14 auf dem Branch `factory/14` nach dem Review von Versuch 6. Der geprüfte Stand ist der Commit, den der Pull Request zeigt.
- **Unabhängiges Review:** besetzt die Factory getrennt. Geprüfter Stand und Ergebnis stehen in der Übergabe des Pull Requests.
- **Dateien:** `spec.md`, `work-packages.json`, `mockup.html` und das Prüfskript `mockup-check.mjs`.
- **Entwurf ansehen:** `mockup.html` lokal im Browser öffnen. Die Leiste oben schaltet zwischen Fenster, Büro 1280 Pixel und Smartphone 390 Pixel, blendet die Pakete ein und lädt den Saisonstart ohne Abholungen. Die Seite „Über den Entwurf“ führt durch den Hauptweg.
