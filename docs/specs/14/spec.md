# Spezifikation 14: Christbaum Manager neu gestalten

## Kurz gesagt

Der Christbaum Manager bekommt eine neue Oberfläche, die sich nach den Aufgaben richtet. Die Orga steuert die Aktion am Bürorechner. Annahmestellen erfassen und korrigieren Abholungen. Sammelteams finden am Smartphone ihre Tour mit allen Adressen. Daten, Abläufe und Zugriffsrechte bleiben wie heute. Neu sind Navigation, Ansichten, Texte und Gestaltung.

Dazu gehört ein klickbarer Entwurf, den Sie im Browser öffnen. Umgesetzt wird danach in drei Schritten:

- Start, Abholungen und Sammlung mit Tourdetail und Exporten. Damit steht der ganze Weg von der Erfassung bis zur Tourliste am Smartphone.
- Annahmestellen, Straßen, Zettelverteilung und die übrigen Exporte.
- Anmeldung, Profil, Benutzer und Rollen.

Nicht dabei: Zahlungen und PayPal, neue Rechte, Datenübernahme, ein Wechsel von Anmeldeverfahren oder Hosting und kostenpflichtige Dienste.

Das sollten Sie wissen:

- „Anmeldungen“ heißen künftig „Abholungen“, denn „Anmelden“ meint auch das Einloggen.
- Erfassen und Bearbeiten öffnen eine eigene Seite statt eines Dialogs. Das geht am Smartphone und mit der Tastatur besser.
- Nach dem Speichern nennt die Meldung die Tour der Abholung. Hat die Straße keine Tour, warnt sie.
- Die Startseite behält „Einnahmen“ und „Spenden“ mit der heutigen Berechnung.
- Der Schalter für die dunkle Darstellung entfällt.
- CSV-Dateien schützen künftig Kommas und Anführungszeichen, damit keine Spalten verrutschen.

Offen bleibt, was beim Löschen einer Annahmestelle, Straße oder Tour mit Abholungen passiert. Es bleibt wie heute, und die Umsetzung hält es vorher in einem Test fest. Die Darstellung am Smartphone und die Bedienung mit Tastatur und Touch prüfen Sie selbst am Entwurf, denn die automatische Prüfung sieht keine Bildschirme. Die neuen Tests laufen erst automatisch bei jeder Änderung, wenn jemand sie in die bestehende Prüfung einträgt.

Ich empfehle die Freigabe. Der erste Schritt bringt den größten Nutzen und lässt sich mit dem bestehenden Pilottest absichern.

## Ziel und Nutzer

Ein neuer Nutzer findet Erfassung, Korrektur, Suche und Tourarbeit ohne Einweisung. Ein Sammelteam liest seine Tour unterwegs am Smartphone.

| Nutzer | Gerät | Hauptaufgaben |
| --- | --- | --- |
| Orga | Bürorechner | Kennzahlen lesen, Touren und Stammdaten pflegen, Listen ausgeben, Konten verwalten |
| Annahmestelle | Bürorechner oder Tablet | Abholungen in Serie erfassen, suchen, korrigieren |
| Sammelteam | Smartphone, draußen | eigene Tour öffnen, Adressen in Fahrreihenfolge, Kommentar und Telefon lesen |

Die Gruppen beschreiben Aufgaben, keine Rechte. Heute sieht jedes angemeldete Konto alles, und das bleibt so.

Betrieb laut README und den Hosting-Dateien: Container-Web-App hinter einem HTTPS-Proxy, geschützte Seiten mit der bestehenden Anmeldung. Aktive Instanz und Nutzerzahl sind nicht belegt. Ich plane für eine Organisation, einen saisonalen Einsatz und wenige gleichzeitige Nutzer. Der Entwurf zeigt als Beispiel einen Orga-Platz, eine Annahmestelle und zwei Sammelteams. Das begrenzt die spätere Nutzung nicht.

## Umfang

Im Umfang sind alle heutigen Bereiche: Start und Übersicht, Abholungen mit Suche und Bearbeitung, Annahmestellen, Straßen mit Tourzuordnung, Zettelverteilung und Sammlung mit Tourdetail, die Exporte an ihrem Ort sowie Anmeldung, Profil, Benutzer und Rollen.

Nicht im Umfang:

- PayPal-Import, echter Zahlungsfluss und Haushaltsportal (Issue 8)
- Wahl oder Wechsel von Anmelde- und Hostinganbietern, Datenmigration, Produktionsumstellung, kostenpflichtige Dienste
- neue Berechtigungen, etwa eine Ansicht nur für die eigene Tour
- die betriebliche Bedeutung des Abzugs bei „Spenden“
- Rückgängig nach dem Löschen, dunkle Darstellung, Offline-Betrieb
- die Architektur- und Betriebsvorschläge der Projektanalyse; sie gehören zu deren späteren Etappen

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

Am Desktop steht links das Menü in zwei Gruppen, darüber immer der Knopf „Abholung erfassen“. Profil, Benutzer, Rollen und Abmelden liegen im Konto-Menü oben rechts. Am Smartphone liegen vier Ziele unten in Daumenreichweite: Start, Abholungen, Touren und Mehr. Unter „Mehr“ stehen Stammdaten und Konto. Unterseiten haben oben „Zurück“.

### Bereiche

| Bereich | Einstieg | Hauptaktion | Ergebnis | Rückweg | Paket |
| --- | --- | --- | --- | --- | --- |
| Start und Übersicht | nach der Anmeldung, Menü | Aufgabe wählen | Sprung in Erfassung, Suche, Tour | Menü | P1 |
| Abholung erfassen | Knopf oben, Start, Liste | Speichern, Speichern & neu | Meldung mit Tour | Abbrechen | P1 |
| Abholungen suchen und korrigieren | Menü, Start | Suchen, Bearbeiten, Löschen | gefilterte Liste, Änderung | Menü, Zurück | P1 |
| Sammlung mit Tourdetail | Menü, Tourkarten auf Start | Tour öffnen, Team pflegen | Adressen in Fahrreihenfolge | „Alle Touren“ | P1 |
| Exporte Abholungen und Sammlung | „Exportieren“ in Liste und Tour | Format wählen | Datei mit genanntem Umfang | Schließen | P1 |
| Zettelverteilung mit Tourdetail | Menü, Reiter bei Touren | Tour öffnen | Straßen mit Zettelsumme | „Alle Zetteltouren“ | P2 |
| Straßen und Tourzuordnung | Menü, Start „Zu klären“ | anlegen, Touren zuordnen | Abholungen auf der richtigen Tour | Menü, Zurück | P2 |
| Annahmestellen | Menü | anlegen, bearbeiten, löschen | Auswahl in der Erfassung | Menü, Zurück | P2 |
| Exporte Stammdaten und Zettelverteilung | „Exportieren“ in Liste und Tour | Format wählen | Datei mit genanntem Umfang | Schließen | P2 |
| Anmeldung, Passwort vergessen, Registrieren | jede geschützte Seite | Anmelden | gewünschte Seite | Links zur Anmeldung | P3 |
| Profil und Passwort | Konto-Menü, „Mehr“ | Passwort ändern, Abmelden | Meldung | Menü | P3 |
| Benutzer | Konto-Menü, „Mehr“ | anlegen, Rollen zuweisen, löschen | Liste mit Rollen | Zurück | P3 |
| Rollen | Konto-Menü, „Mehr“ | anlegen, löschen | Rollenliste | Menü | P3 |

Sammeltouren ergeben sich aus der Straße. Eine Abholung bekommt keine eigene Tourwahl.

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

- **Erfassen.** Eigene Seite. Pflichtfelder wie heute: Anmeldedatum, Annahmestelle, Name, Straße, Hausnummer, Anzahl Bäume, Betrag. Telefon, E-Mail und Kommentar sind aufklappbar. Unter der Straße steht sofort, auf welche Tour die Abholung kommt.
- **Fehler.** Die deutschen Meldungen aus dem Pilot stehen am Feld. Oben fasst ein Hinweis zusammen, was fehlt, und der Fokus springt ins erste fehlerhafte Feld. Alle Eingaben bleiben, nichts wird gespeichert. Das gilt für Speichern, Speichern & neu und Strg+Enter.
- **Speichern.** Die Liste öffnet sich, die neue Zeile ist markiert, und die Meldung nennt Name, Adresse und Tour mit Link. Ohne Tour warnt sie.
- **Speichern & neu.** Das Formular leert sich bis auf Datum und Annahmestelle. Der Fokus steht im Namen, daneben die Abholungen dieser Sitzung.
- **Suchen.** Ein Feld durchsucht Name, Straße mit Hausnummer, Telefon und Kommentar. Dazu kommen Filter für Annahmestelle und Tour, auch „ohne Tour“. Die Trefferzahl steht über der Liste. Ohne Treffer gibt es einen Hinweis mit „Suche zurücksetzen“.
- **Korrigieren.** „Bearbeiten“ in jeder Zeile, „Korrigieren“ im Tourdetail, kein Doppelklick nötig. Wechselt die Tour, sagt die Meldung von wo nach wo.
- **Löschen.** Eine Rückfrage nennt Name, Adresse und Tour.
- **Tourdetail.** Teamangaben und Zähler oben. Die Abholungen stehen nach Straße gruppiert in der heutigen Reihenfolge: Position der Straße, Straßenname, Hausnummer. Eine Tour ohne Straßen und eine Tour ohne Abholungen erklären jeweils den nächsten Schritt.
- **Export.** In jeder Liste und jedem Tourdetail. Der Dialog nennt Umfang, Reihenfolge und Zeilenzahl, bietet die heutigen Formate und zeigt die ersten Zeilen. Der Export eines Tourdetails folgt der Tour, nicht einer Suche. Eine leere Auswahl ergibt nur die Spaltenköpfe.
- **Start.** Drei Aufgaben oben, darunter Abholungen, Bäume, Einnahmen und Spenden. Es folgen „Zu klären“ für Straßen ohne Tour, die Tourkarten, Bäume je Tag und je Annahmestelle sowie die zuletzt erfassten Abholungen.
- **Anmeldung.** Wie heute mit E-Mail und Passwort, „Passwort vergessen“ und „Registrieren“, aber mit deutschen Texten. Nach der Anmeldung geht es zur gewünschten Seite.

### Büro und Smartphone

- **Desktop** für Serienerfassung und Pflege: Menü links, Tabellen mit sichtbarem „Bearbeiten“, Formular mit Seitenspalte für Tour und zuletzt Erfasstes.
- **Smartphone** für die Sammlung: Menü unten, Tabellen werden Karten, im Tourdetail steht die Adresse groß und die Baumzahl rechts. Die Speichern-Leiste klebt über dem Menü.
- **Beide:** Schaltflächen und Felder mindestens 44 Pixel hoch, Systemschrift in 16 Pixel, gleich breite Ziffern. Jedes Feld hat eine verknüpfte Beschriftung. Ein blauer Fokusrahmen ist immer sichtbar. Meldungen kommen in einer Statusausgabe, Fehlerlisten als Alarm. Dialoge schließen mit Esc und geben den Fokus zurück.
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

Der Entwurf simuliert Anmeldung und Dateien im Speicher des Browsers. Er macht keine Netzwerkaufrufe und lädt keine fremden Dateien.

## Abnahmekriterien

### Entwurf

| ID | Kriterium | Nachweis |
| --- | --- | --- |
| AC1 | Neue Informationsarchitektur erlebbar, verständliche Einstiege, Paket je Bereich sichtbar | Entwurf mit „Pakete zeigen“ und Seite „Über den Entwurf“; Prüfskript gleicht Einstiege, Bereiche, Routen und Pakete ab |
| AC2 | Erfassung, Fehler, Speichern, Suche, Korrektur, Tour und Export an Beispielen durchspielbar; leere Listen, fehlende Angaben und Meldungen gestaltet | Prüfskript spielt 30 Fälle mit den Zustandsfunktionen des Entwurfs durch |
| AC3 | Bewusstes Layout für Büro und Smartphone, Tastatur und Touch, sichtbarer Fokus, klare Beschriftungen | Prüfskript prüft Markup aller Ansichten und die CSS-Regeln; Sicht und Bedienung prüft der Owner am Entwurf |
| AC4 | Entwurf, Spezifikation und Pakete im Spec-Ordner, Autor und Review nachvollziehbar | Prüfskript prüft Dateien, Eigenständigkeit, JSON und Pakete; Abschnitt „Übergabe“ |

Das Prüfskript läuft ohne Browser und ohne Netz: `node docs/specs/14/mockup-check.mjs`. Es gibt je Fall `PASS` oder `FAIL` mit der Kriteriums-ID aus.

### Umsetzung

Diese Kriterien gelten für die späteren Pakete und sind getrennt von denen des Entwurfs. Die Beispiele in den Paketen werden zu automatischen Tests. Sie rendern die echten Komponenten ohne Browser wie der Pilottest und prüfen gegen eine frische SQLite-Datenbank mit den synthetischen Daten des Entwurfs.

**P1**

- P1-K1 Neues Layout mit Menü links am Desktop und unten am Smartphone. „Abholung erfassen“ ist von jeder Seite erreichbar. Die Menünamen folgen dem Entwurf.
- P1-K2 Erfassung: deutsche Meldungen am Feld, Eingaben bleiben, nichts gespeichert. Das gilt für Speichern, Speichern & neu und Strg+Enter. Der Pilottest bleibt grün.
- P1-K3 Nach dem Speichern meldet eine Statusausgabe die Tour oder warnt, wenn die Straße keine hat.
- P1-K4 Suche über Name, Straße mit Hausnummer, Telefon und Kommentar, Filter für Annahmestelle und Tour, gestaltete leere Liste.
- P1-K5 Korrektur aus Liste und Tourdetail. Ein Tourwechsel wird gemeldet.
- P1-K6 Tourdetail in der heutigen Reihenfolge, nach Straße gruppiert, mit Zählern und Leerzuständen, am Smartphone als Karten.
- P1-K7 Exporte von Abholungen, Sammeltouren und Sammeltourdetail mit Umfangsangabe. Inhalt, Reihenfolge und Filterumfang bleiben wie heute und werden je Format am synthetischen Bestand geprüft. CSV schützt Kommas, Anführungszeichen und Zeilenumbrüche.
- P1-K8 Start mit Aufgaben, Kennzahlen, „Zu klären“ und Tourkarten. Einnahmen und Spenden behalten die heutige Berechnung. Keine englischen Vorlagentexte mehr.
- P1-K9 Jedes Feld hat eine verknüpfte Beschriftung. Fokus ist sichtbar, Hauptaktionen sind beschriftet und mindestens 44 Pixel hoch. Alles geht per Tastatur, ohne Doppelklick.

**P2**

- P2-K1 Straßen: Suche, Filter „ohne Sammeltour“ und „ohne Zetteltour“, Formular mit Sammeltour, Position, Zetteltour und Zettelzahl. Speichern meldet die Tour und mitwandernde Abholungen.
- P2-K2 Annahmestellen anlegen, bearbeiten und mit Rückfrage löschen. Eine neue Stelle ist sofort in der Erfassung wählbar.
- P2-K3 Zettelverteilung: Tourliste und Tourdetail mit Straßen, Zettelzahl und Summe.
- P2-K4 Exporte von Straßen, Annahmestellen, Zetteltouren und Zetteltourdetail werden je Format auf Inhalt, Reihenfolge und Filterumfang geprüft. Excel im Zetteltourdetail liefert eine Datei; heute passiert dort nichts.
- P2-K5 Löschen mit abhängigen Daten verhält sich wie heute. Ein Test hält das vor dem Umbau fest.
- P2-K6 Dieselben Regeln für Beschriftung, Fokus und Bedienung wie P1-K9.

**P3**

- P3-K1 Anmeldung mit deutschen Texten und verständlicher Fehlermeldung. Danach geht es zur gewünschten Seite. Passwort vergessen und Registrieren funktionieren wie heute.
- P3-K2 Profil: Passwort ändern mit Rückmeldung. Abmelden gibt es im Konto-Menü und unter „Mehr“.
- P3-K3 Benutzer: Liste mit Rollen, anlegen, bearbeiten, Passwort setzen, löschen mit Rückfrage.
- P3-K4 Rollen anlegen und mit Rückfrage löschen. Ein Hinweis sagt, dass Rollen heute keine Rechte steuern.
- P3-K5 Die Berechtigungen bleiben unverändert. Geschützte Seiten verlangen weiter eine Anmeldung.
- P3-K6 Dieselben Regeln wie P1-K9. Passwortfelder erlauben Einfügen und Passwortmanager.

## Entscheidungen

### Getroffen

- Navigation nach Aufgaben. Neue Namen: „Abholungen“ statt „Anmeldungen“, „Zettelverteilung“ statt „Zettelaustragen“, „Neue …“ statt „Add“.
- Erfassen und Bearbeiten als eigene Seite, nicht als Dialog.
- Die Tour ergibt sich aus der Straße und wird schon beim Erfassen angezeigt.
- Die Startseite behält „Einnahmen“ und „Spenden“ mit der heutigen Berechnung, wie für die Geldsummen entschieden. Eine kleine Zeile nennt die Rechnung, nicht ihre Bedeutung.
- Eigenständige helle Gestaltung, kein Hell-Dunkel-Schalter mehr.
- Export über einen Dialog mit Umfang und Vorschau, Formate wie heute, CSV mit korrekter Maskierung.
- Adressen, Dienste, Datenmodell und Rechte der App bleiben. Löschen bleibt endgültig.
- Drei Pakete, damit Fachabläufe und Kontobedienung getrennt prüfbar bleiben.

### Offen

- **Löschfolgen.** Was mit Abholungen beim Löschen ihrer Annahmestelle, Straße oder Tour geschieht, wird in P2 per Test festgehalten. Eine Änderung wäre eine eigene Entscheidung.
- **Zahlungen aus Issue 8.** Die Abhängigkeit liegt am Erfassungseingang. Eine bestätigte Abholzahlung muss eindeutig einer Adresse und einer Baumanzahl zugeordnet werden können und sich von einer separaten Spende unterscheiden. Welche Angaben der vorhandene Zahlungsweg liefert, klärt erst der spätere Integrationsentwurf. Dann bekommt die Erfassung womöglich eine Zahlungsangabe. Die Pakete hier brauchen Issue 8 nicht.
- **Geldsummen.** Bedeutung und Höhe des Abzugs bei „Spenden“ klärt der Owner getrennt.
- **CI.** Die CI baut heute nur. Ob sie die neuen Tests ausführt, entscheidet der Owner; die Factory ändert keine Workflows.
- **Ungeschützte Endpunkte.** Die Projektanalyse nennt ungeschützte Export- und Report-Endpunkte. Das ist kein Gestaltungsthema und gehört in ein eigenes Issue.

## Arbeitspakete

Alle drei Pakete beginnen erst nach der Designfreigabe. P2 und P3 bauen auf dem Rahmen aus P1 auf und sind voneinander unabhängig.

- **P1 · Arbeitsoberfläche, Start, Abholungen und Sammlung (Stufe L).** Das Paket baut den gemeinsamen Rahmen mit Layout, Thema, Formular- und Meldungsmustern zusammen mit dem Hauptweg. Getrennt wäre keins von beiden für Nutzer prüfbar. Es berührt den meistgenutzten Ablauf und die Sammelausgaben. Prüfung: Pilottest, Beispiele E1 bis E12, Exporte von Abholliste, Tourübersicht und Tourdetail.
- **P2 · Annahmestellen, Straßen, Zettelverteilung und übrige Exporte (Stufe M).** Übernimmt den Rahmen aus P1. Schließt Stammdatenpflege und Zettelarbeit ab und hält Feld-, Zuordnungs- und Exportparität fest, einschließlich der Excel-Lücke im Zetteltourdetail.
- **P3 · Anmeldung, Profil und Verwaltung (Stufe M).** Setzt auf die Gestaltung aus P1 und deckt die bestehenden Abläufe für Anmeldung, Passwort, Benutzer und Rollen ab. Die Berechtigungslogik bleibt.

Beispiele und Kriterien je Paket stehen in `work-packages.json` im selben Ordner.

## Übergabe

- **Entwurfsautor:** Claude, Modell Claude Opus 5.5 (`claude-opus-5-5`), in der Software Factory. Versuch 3 zu Issue 14 auf dem Branch `factory/14`. Der geprüfte Stand ist der Commit, den der Pull Request zeigt.
- **Unabhängiges Review:** besetzt die Factory getrennt. Geprüfter Stand und Ergebnis stehen in der Übergabe des Pull Requests.
- **Dateien:** `spec.md`, `work-packages.json`, `mockup.html` und das Prüfskript `mockup-check.mjs`.
- **Entwurf ansehen:** `mockup.html` lokal im Browser öffnen. Die Leiste oben schaltet zwischen Fenster, Büro 1280 Pixel und Smartphone 390 Pixel, blendet die Pakete ein und lädt den Saisonstart ohne Abholungen. Die Seite „Über den Entwurf“ führt durch den Hauptweg.
