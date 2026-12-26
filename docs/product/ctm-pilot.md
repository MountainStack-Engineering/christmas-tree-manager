# Abholung erfassen, wiederfinden und auf der Sammlungstour sehen, dazu Anmeldung und Profil

Diese Seite beschreibt den Hauptweg von der Erfassung bis zur Sammeltour. Die Arbeitsoberfläche stammt aus Paket P1 (Issue #16), die neue Sammlung aus Paket P2 (Issue #17), die neuen Seiten der Annahmestellen aus dem ersten Teil von Paket P3 (Issue #18), die eigene Seite zum [Bearbeiten einer Straße](#straßen-bearbeiten) aus Issue #41 (ebenfalls P3), die [Zettelverteilung](#zettelverteilung-planen-und-drucken) aus Paket P4 (Issue #19). Der Pilot aus Issue #9 läuft weiter. Dazu kommt die Verwaltung von [Benutzern und Rollen](#benutzer-und-rollen) (Issue #21, Paket P6).

Das Orga-Team erfasst eine Abholung über **Abholung erfassen**, findet sie in der Liste **Abholungen** wieder und sieht sie über den Link in der Meldung auf der Sammeltour, die der Straße zugeordnet ist. Der Ablauf läuft lokal mit synthetischen Daten in einer frischen SQLite-Datenbank.

Seit Issue #20 (Paket P5 der Spezifikation) gehören auch **Anmeldung, Registrierung, „Passwort vergessen“ und das Profil** zur neuen Oberfläche; siehe [Anmeldung und Profil](#anmeldung-und-profil).

Unter **Abholungen → PayPal-Import** lassen sich [Zahlungen direkt aus dem PayPal-Konto übernehmen](paypal-import.md). Die Automatik prüft alle 15 Minuten. Unklare Zahlungen und Fehler erscheinen für die berechtigte Orga unter **Start**.

## Jahresberichte und Abschluss

Unter **Start → Jahresberichte** zeigt die App für jede erfasste Aktion eine Vorschau oder den dauerhaft gespeicherten Abschluss. Maßgeblich ist das Anmeldedatum. Die Aktion 2027 umfasst den 1. Juli 2026 bis zum 30. Juni 2027. Die Auswahl wechselt zwischen den Jahrgängen. **Drucken / PDF** öffnet die Druckansicht ohne Navigation und Kontoinformationen.

- **Anmeldungen und Sammlung** umfassen die Zahl der Anmeldungen, Bäume, abgeholten, fehlenden und offenen Abholungen sowie Touren und Straßen mit Anmeldungen. Die Abholquote bezieht sich auf die Zahl der Anmeldungen. Für die abgeholten Bäume zählt die eingetragene Baumzahl aller als abgeholt markierten Adressen.
- **Einnahmen** umfassen den bei Anmeldung erfassten Betrag und spätere bestätigte PayPal-Spenden. Der Spendenanteil ist die Summe der Spenden im Verhältnis zu den Einnahmen. Bei Anmeldungen wird nur der Mehrbetrag über 3 € je Baum als Spende gezählt. Hinzu kommen separate Spenden in voller Höhe. Noch vorhandene Spenden zu einzeln gelöschten Anmeldungen werden nach Zahlungstag berücksichtigt und getrennt ausgewiesen.
- **Annahmestellen** stehen mit ihrem Namen und ihren Summen im Bericht. Die Veränderungen zeigen den Unterschied zum abgeschlossenen Vorjahr. Ein Vergleich der Spenden je Stelle erscheint nur bei eindeutig übereinstimmenden Namen.
- Für die Ansicht müssen Rollenrechte aktiv sein und das Konto braucht „Abholungen suchen und lesen“ und „Einnahmen und Spenden sehen“. Für den Abschluss braucht das Konto zusätzlich „Abholungen löschen“ und „Benutzer, Rollen und Rechte verwalten“. In der Entwicklungsumgebung kann auch die Entwickleranmeldung die Funktion testen.

### Ablauf nach der Sammlung

1. Alle Rückmeldungen der Sammelteams und Zahlungseingänge prüfen. Vor dem Abschluss offene Anmeldungen, fehlende Tourzuordnungen und die Namen der Annahmestellen prüfen. Die Namen der Annahmestellen werden im Bericht dauerhaft übernommen. Die Vorschau zeigt auch offene Abholungen. Sie kann ab dem Tag nach dem für diese Saison konfigurierten `Aktion__Abholtag` abgeschlossen werden, sonst nach dem 30. Juni.
2. Unter **Abschluss vorbereiten** Aktionsjahr und Anzahl der betroffenen Einträge kontrollieren. Für die Aktion 2027 beispielsweise `ABSCHLUSS 2027` eingeben. Erst **Bericht speichern und Anmeldungen löschen** löst die Aktion aus. Es gibt keinen zeitgesteuerten Löschlauf.
3. Der Server prüft Rechte und Bestand erneut. Er speichert die Summen, entfernt die zur Saison gehörenden PayPal-Importeinträge, die Anmeldungen samt Kontaktdaten, Baumpositionen, Hinweisen und Einsatzdaten sowie abgelaufene Tourzugänge dieser Saison in einer Datenbanktransaktion. Bei einer Abweichung zur Vorschau neu laden. Nach erfolgreichem Abschluss ist der Bericht unveränderlich. Erneute Erfassung und PayPal-Abrufe für den abgeschlossenen Zeitraum sind gesperrt.

### Umfang der Löschung

Die Löschung betrifft die aktive Anwendungsdatenbank. Die Daten bei PayPal, Benachrichtigungen in Postfächern, lokale Exporte, Ausdrucke, Protokolle und Sicherungskopien werden dadurch nicht geändert. Bereits geladene Ansichten in anderen Sitzungen bitte schließen. Bei Wiederherstellung älterer Sicherungen vor Freigabe den Stand der Abschlüsse prüfen.

Straßen, Touren, Teams, Annahmestellen, Deckblätter und Benutzer bleiben als Stammdaten bestehen. Hinweise zu einzelnen Abholungen gehören ins Anmeldeformular. Freitexte auf Deckblättern separat prüfen. Die Jahresberichte sind eine interne Statistik und enthalten auch Summen kleiner Annahmestellen.

## Was sich geändert hat

### Aktion Christbaum 2027

Die Oberfläche orientiert sich an den Anmeldezetteln und Plakaten der Freiwilligen Feuerwehren Stadt Traunstein und Surberg. Das Wappen, das Löschfahrzeug und die Anmeldestelle stammen aus den beiden Plakaten der Aktion 2027. Die Webversion lädt diese drei Grafiken und die Schrift Nunito Sans lokal. Die [Schriftlizenz](../../src/ChristmasTreeManager/wwwroot/fonts/NunitoSans-LICENSE.txt) liegt bei.

Der auf Start und auf dem Anmeldeplakat angezeigte Samstag, 9. Januar 2027, steht unter `Aktion.Abholtag` in [appsettings.json](../../src/ChristmasTreeManager/appsettings.json). Für eine andere Saison kann der Betrieb `Aktion__Abholtag` im Format `JJJJ-MM-TT` setzen. Bei fehlendem oder ungültigem Wert entfällt die Datumszeile. Der Termin dient der Orientierung. Die Übersicht zählt weiterhin den gesamten Datenbestand im jeweiligen Berechtigungsumfang.

### Rahmen und Menü

- **Am Bürorechner** steht das Menü links in zwei Gruppen: *Arbeit* mit Start, Abholungen, Sammlung und Zettelverteilung, *Stammdaten* mit Straßen und Annahmestellen. Darüber steht immer **Abholung erfassen**. Profil, Benutzer, Rollen und Abmelden liegen im Konto-Menü oben rechts.
- **Am Smartphone** liegt das Menü unten: Start, Abholungen, Touren und Mehr. Unter **Mehr** stehen Zettelverteilung, Straßen, Annahmestellen, Profil, Benutzer, Rollen und Abmelden. **Abholung erfassen** steht oben als Plus-Symbol.
- **Rückweg auf Unterseiten.** Jede Unterseite zeigt oben den Rückweg zu ihrer Übersicht: „Alle Abholungen“, „Alle Touren“, „Alle Zetteltouren“, „Alle Straßen“, „Alle Annahmestellen“, „Alle Benutzer“ oder „Alle Rollen“. Das gilt auch für die heutigen Seiten zum Anlegen und Bearbeiten, wenn man sie direkt über ihre Adresse öffnet, zum Beispiel `/street/add`.
- **Neue Namen:** „Abholungen“ statt „Anmeldungen“, „Zettelverteilung“ statt „Zettelaustragen“.
- **Der Schalter für die dunkle Darstellung entfällt.** Die App ist immer hell, auch wenn der Browser die frühere Wahl noch gespeichert hat.
- **Start und Sammlung** stehen im neuen Rahmen. Von den Karten auf Start und aus der Tourliste führt **Tour öffnen** in dieselbe Ansicht. Straßen und ihre Tourzuordnung pflegt die Orga auf der Straßenseite; jede Straße hat dort **Bearbeiten**, siehe [Straßen bearbeiten](#straßen-bearbeiten).
- **Benutzer und Rollen** sind neu gestaltet, siehe [Benutzer und Rollen](#benutzer-und-rollen).
- **Die Zettelverteilung ist neu gestaltet:** Tourliste, eigene Seiten für **Neue Zetteltour** und **Bearbeiten**, Tourdetail mit Zettelsumme und **Bearbeiten** je Straße und ein Exportdialog mit Vorschau. Siehe [Zettelverteilung planen und drucken](#zettelverteilung-planen-und-drucken).
- **Straßen** zeigt auf dem Smartphone Karten mit Ortsteil, Sammeltour und Zetteltour. **Alle Spalten und Filter anzeigen** öffnet die vollständige Tabelle. Am Bürorechner erscheint die Tabelle direkt.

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

Auf der Seite *Straßen* öffnet **Bearbeiten** in der Zeile die Seite der Straße; dort wählt man die Sammeltour, siehe [Straßen bearbeiten](#straßen-bearbeiten). Lehnt die Datenbank das Speichern ab, etwa weil die Straße inzwischen gelöscht wurde, steht oben „Die Abholung konnte nicht gespeichert werden.“; die Eingaben bleiben für einen neuen Versuch stehen.

### Abholungen suchen

Die Liste *Abholungen* zeigt Name, Adresse, Bäume, Betrag, Tour und Annahmestelle mit Anmeldedatum. Am Smartphone wird jede Zeile zu einer Karte.

- **Suchen** durchsucht Name, Straße mit Hausnummer und Zusatz, Telefon, E-Mail, Betrag (z. B. 20,00) und Kommentar. Mehrere Wörter müssen alle vorkommen, Groß- und Kleinschreibung spielt keine Rolle. `Ahornweg 7` findet „Ahornweg 7b“. Die Suche startet mit Enter oder **Suchen**.
- **Filter** für Annahmestelle und Tour, auch **Ohne Tour**, wirken sofort und lassen sich mit der Suche kombinieren.
- **Sortieren:** „Neueste zuerst“ nach Anmeldedatum, bei gleichem Tag die zuletzt erfasste zuerst; „Name A–Z“; „Straße und Hausnummer“ mit der Hausnummer als Zahl.
- Auf dem Smartphone öffnet **Filter** die Auswahl von Annahmestelle, Tour und Sortierung. Die Zahl am Knopf zeigt, wie viele Einstellungen von der Standardansicht abweichen.
- **Trefferzahl** über der Liste: „3 Abholungen“ ohne Suche und Filter, sonst „1 von 3 Abholungen“. Bei Suche oder Filter steht daneben **Suche zurücksetzen**.
- **Leere Liste:** Zum Saisonstart steht „Noch keine Abholungen erfasst“ mit **Abholung erfassen**. Ohne Treffer steht „Keine Abholung gefunden“ mit **Suche zurücksetzen**; das leert Suchtext und beide Filter.

### Annahmestellen pflegen

**Annahmestellen** im Menü links, am Smartphone unter **Mehr**, zeigt alle Annahmestellen nach Namen mit Adresse und der Zahl ihrer Abholungen. Die Reihenfolge folgt den deutschen Namensregeln; „Ärztehaus“ steht bei A. Am Smartphone wird jede Zeile zu einer Karte.

- **Neue Annahmestelle** öffnet eine eigene Seite statt eines Dialogs. Die Adresse ist `/registration-point/add`. Pflichtfelder sind **Name** und **Adresse**.
- **Bearbeiten** steht sichtbar in jeder Zeile, ein Doppelklick ist nicht mehr nötig. Es öffnet die Seite „*Name* bearbeiten“ unter `/registration-point/edit/` mit der ID der Stelle. Die ID wird nicht mehr angezeigt.
- **Speichern** wechselt zur Liste. Oben steht „Annahmestelle gespeichert: Annahme Bahnhof. Sie steht jetzt in der Erfassung zur Auswahl.“ Die Stelle ist sofort in **Abholung erfassen** unter **Annahmestelle** wählbar. **Abbrechen** führt ohne Speichern zur Liste.
- **Fehlt eine Angabe,** bleibt die Seite stehen. Unter dem Feld steht „Bitte Namen angeben.“ oder „Bitte Adresse angeben.“, oben fasst ein Hinweis zusammen, was fehlt, und der Fokus springt ins erste fehlerhafte Feld. Eingaben nur aus Leerzeichen gelten als fehlend. Alle Eingaben bleiben, es entsteht keine Annahmestelle. Die Adresse ist jetzt auch beim Bearbeiten Pflicht.
- **Lehnt die Datenbank das Speichern ab,** etwa weil die Stelle inzwischen gelöscht wurde, steht oben „Die Annahmestelle konnte nicht gespeichert werden.“; die Eingaben bleiben stehen.
- **Ohne Annahmestellen** steht „Noch keine Annahmestelle“ mit **Neue Annahmestelle**. Eine Adresse mit unbekannter ID zeigt „Annahmestelle nicht gefunden“ mit dem Rückweg **Alle Annahmestellen**.

Gegenüber der bisherigen Liste fällt weg:

- **Filter und Sortierung an den Spalten.** Die Liste hat keine Suche und steht immer nach Namen. Wer nur einen Teil der Annahmestellen oder eine andere Reihenfolge braucht, stellt das für die Datei unter **Auswahl exportieren** ein, siehe unten.
- **Seiten und Seitengröße.** Alle Annahmestellen stehen auf einer Seite; die Auswahl von 10, 50, 100 oder 500 Zeilen je Seite und das Blättern gibt es nicht mehr.
- **Erstelldatum, Ersteller, Änderungsdatum und Bearbeiter.** Die Liste zeigt diese vier Angaben nicht mehr. Sie stehen weiter in jeder CSV- und Excel-Datei, in den Spalten `CreatedAt`, `CreatedBy`, `UpdatedAt` und `UpdatedBy`.

Bis zu den Folgetickets arbeiten zwei Aktionen wie bisher:

- **Löschen** steht auf der Bearbeiten-Seite rechts in der Leiste neben **Speichern** und **Abbrechen**, nicht mehr als Symbol in der Liste. Die einfache Rückfrage „Sind Sie sicher, dass Sie diese Annahmestelle löschen wollen?“ schließt mit **Abbrechen** oder Esc. **Löschen** löscht die Stelle endgültig und wie bisher alle ihre Abholungen mit; danach steht auf der Liste „Annahmestelle gelöscht: …“. Die Rückfrage, die diese Abholungen vorher nennt, folgt.
- **Exportieren** im Kopf der Liste bietet **CSV** und **Excel** über die bisherigen Adressen. Die Datei `RegistrationPoints.csv` oder `RegistrationPoints.xlsx` hat die sieben Spalten `Id`, `Name`, `Address`, `CreatedBy`, `UpdatedBy`, `UpdatedAt`, `CreatedAt`. Ohne weitere Angabe enthält sie alle Annahmestellen nach Namen in der Sortierung der Datenbank, bei gleichem Namen nach ID. Umlaute am Wortanfang können dort anders einsortiert sein als in der Liste. Exportdialog mit Vorschau und neue Dateinamen folgen.
- **Auswahl exportieren** unter dem Kopf der Liste klappt drei Felder auf. Sie ersetzen bis zum Export-Ticket Filter und Sortierung der bisherigen Liste und gelten nur für die Dateien, nicht für die Liste:
  - **Enthält:** Die Datei enthält nur Annahmestellen, bei denen der Text im Namen, in der Adresse, beim Ersteller oder beim Bearbeiter steht. Groß- und Kleinschreibung zählt: „Bahnhof“ findet „Annahme Bahnhof“, „bahnhof“ nicht.
  - **Sortieren nach** Name, Adresse, Erstelldatum, Ersteller, Änderungsdatum oder Bearbeiter und **Reihenfolge** aufsteigend oder absteigend. Bei gleichem Wert entscheidet die ID.
  - Sobald etwas eingestellt ist, steht unter **CSV** und **Excel**, was die Dateien enthalten, zum Beispiel „Die Dateien enthalten 1 von 2 Annahmestellen, sortiert nach Name aufsteigend.“ Ein leeres Feld **Enthält** mit **Name** und **Aufsteigend** liefert wieder alle. Die Auswahl gilt, bis die Seite neu geöffnet wird.
  - Nicht übernommen sind die Filter der bisherigen Liste auf Erstell- und Änderungsdatum und ihre Vergleichsarten wie „beginnt mit“ oder „ist leer“. Dafür die Datei nach dem Datum sortieren und im Tabellenprogramm filtern.

### Straßen bearbeiten

Jede Straße hat eine eigene Bearbeiten-Seite mit ihrer ID in der Adresse. Unter **Straßen** öffnet **Neue Straße** den Dialog zum Anlegen. **Ohne Sammeltour** und **Ohne Zetteltour** zeigen die Straßen mit fehlender Zuordnung. **Alle** hebt diese Auswahl auf. Die Links unter **Zu klären** führen direkt zur jeweiligen Auswahl. CSV und Excel berücksichtigen die gewählte Zuordnung und zusätzliche Spaltenfilter.

- **Bearbeiten** steht sichtbar in der ersten Spalte jeder Zeile und lässt sich mit Tab erreichen; ein Doppelklick auf die Zeile öffnet nichts mehr. Der zugängliche Name nennt Straße und Ortsteil, zum Beispiel „Lindenstraße (Mitte) bearbeiten“.
- Die Seite heißt „*Straßenname* bearbeiten“ und steht unter `/street/edit/{Id}`. Die Liste setzt die ID mit `Uri.EscapeDataString` in die Adresse, zum Beispiel `/street/edit/ex-st-lindenstrasse` für die Lindenstraße des Testbestands. Die Adresse lässt sich direkt aufrufen, als Lesezeichen speichern und neu laden; sie zeigt immer den gespeicherten Stand der Straße. Oben steht der Rückweg **Alle Straßen** zur Liste `/streets`.
- Das Formular zeigt in drei Gruppen *Adresse* (Straßenname, Postleitzahl, Ort, Ortsteil, Hausnummer von und bis), *Sammlung* (Sammeltour und Position auf der Tour) und *Zettelverteilung* (Zetteltour und Anzahl Zettel). Die Tourlisten bieten „Keine“ und die vorhandenen Touren an.
- **Speichern** schreibt alle Angaben in einem Vorgang, also auch Zetteltour und Anzahl Zettel gemeinsam, und wechselt zur Liste. Oben steht „Straße gespeichert: Lindenstraße.“ **Abbrechen** führt ohne Speichern zur Liste.
- **Pflicht** sind wie bisher Straßenname, Postleitzahl, Ort, Ortsteil und beide Hausnummern. Position und Anzahl Zettel sind ganze Zahlen ab 0; leer gelassen gelten sie als 0. Sammeltour und Zetteltour sind freiwillig. Fehlt eine Angabe oder ist eine Zahl ungültig, steht die Meldung am Feld („Bitte Straßennamen angeben.“, „Bitte Ortsteil angeben.“, „Bitte die erste Hausnummer angeben.“, „Bitte eine ganze Zahl angeben.“ und so weiter), oben fasst ein Hinweis zusammen, der Fokus springt ins erste fehlerhafte Feld, und es wird nichts gespeichert.
- **Unberührte Felder bleiben, wie sie sind.** Wer nur Tour oder Zettelzahl ändert, speichert Straßenname, Postleitzahl, Ort und Ortsteil Zeichen für Zeichen wie vorher, auch mit Leerzeichen am Anfang oder Ende. Nur in geänderten Feldern entfernt die Seite Leerzeichen am Rand; Eingaben nur aus Leerzeichen gelten als fehlend.
- **Lehnt die Datenbank das Speichern ab,** etwa weil die Straße oder die gewählte Tour inzwischen gelöscht wurde, steht oben „Die Straße konnte nicht gespeichert werden. …“; die Eingaben bleiben stehen, gespeichert ist nichts.
- **Unbekannte ID:** `/street/edit` ohne ID oder mit einer ID, die es nicht gibt, zeigt „Straße nicht gefunden“ mit **Alle Straßen** und ohne Formular.
- Die Seite verlangt wie alle Seiten die Anmeldung. Wer nicht angemeldet ist, landet auf der Anmeldeseite und kommt danach auf die aufgerufene Straße.

**Einstieg für das Zetteltourdetail (#19).** Ein Link auf `street/edit/{Uri.EscapeDataString(street.Id)}` öffnet die Seite einer Straße; nach **Speichern** und **Abbrechen** geht es zur Liste `/streets`. Seit #19 führt im Zetteltourdetail unter `/distribution-tours/{Id}/streets` **Bearbeiten** in jeder Zeile über diesen Link auf die Seite der Straße; der frühere Doppelklick-Dialog im Zetteltourdetail ist entfallen.

### Anmeldung und Profil

Anmeldung, Registrierung und „Passwort vergessen“ sind drei eigene Seiten in einer Karte, ohne Menü. Alle Texte sind deutsch. Die E-Mails, die die App verschickt, und ihre Bestätigungslinks sind unverändert, also weiter englisch. Wer sich anmelden darf und was ein Konto sehen darf, hat sich nicht geändert.

| Seite | Adresse | Ohne Anmeldung erreichbar |
| --- | --- | --- |
| Anmelden | `/login` | ja |
| Konto registrieren | `/application-user/register` | ja |
| Passwort vergessen | `/forgot-password` | ja |
| Profil | `/profile` | nein |

Ohne Anmeldung erreichbar ist außerdem wie bisher `/unauthorized`. Jede andere Seite führt ohne Anmeldung zur Anmeldeseite.

**Anmelden.** Wer eine geschützte Seite aufruft, sieht zuerst die Anmeldeseite und landet nach der Anmeldung auf der gewünschten Seite, auch wenn die Adresse einen Zusatz wie `?saved=…` hat. Ohne gewünschte Seite führt die Anmeldung zum Start. Das Feld **E-Mail** nimmt auch Benutzernamen ohne „@“ an.

- Nach einem Fehlversuch bleiben die gewünschte Seite und ihre Adressparameter erhalten. Die E-Mail bleibt im Feld, das Passwortfeld ist leer und die Meldung steht über dem Formular. Wurde das Formular vor Aufbau der Verbindung zur App abgeschickt, muss auch die E-Mail erneut eingegeben werden.
- Unter dem Formular führen **Passwort vergessen?** und **Konto registrieren** zu den beiden anderen Seiten; **Zur Anmeldung** führt zurück. Die gewünschte Seite bleibt dabei erhalten.
- Nach dem Abmelden erscheint die Anmeldeseite ohne eigene Meldung „Sie sind abgemeldet.“ Der Abmeldevorgang ist der bisherige.

| Anlass | Anzeige auf der Anmeldeseite |
| --- | --- |
| E-Mail oder Passwort falsch | E-Mail oder Passwort stimmt nicht. |
| Konto noch nicht bestätigt | Ihr Konto ist noch nicht bestätigt. Bitte öffnen Sie zuerst den Link in der E-Mail. |
| Feld leer | Bitte E-Mail angeben. / Bitte Passwort angeben. (am Feld) |
| Bestätigungslink ungültig | Der Bestätigungslink ist ungültig oder wurde schon verwendet. |
| Anmeldung aus anderem Grund gescheitert | Die Anmeldung hat nicht geklappt. Bitte versuchen Sie es noch einmal. |
| Konto über den Link bestätigt | Ihr Konto ist bestätigt. Sie können sich jetzt anmelden. |
| Passwort über den Link zurückgesetzt | Ihr Passwort wurde zurückgesetzt. Sie bekommen gleich eine E-Mail mit dem neuen Passwort. |

**Konto registrieren.** E-Mail, Passwort und Wiederholung eingeben, dann **Registrieren**. Danach zeigt die Anmeldeseite „Konto angelegt. Bitte bestätigen Sie es über den Link in der E-Mail, dann können Sie sich anmelden.“ Die App schickt wie bisher die E-Mail „Confirm your registration“. Erst nach dem Klick auf deren Link kann man sich anmelden.

**Passwort vergessen.** E-Mail eingeben, dann **Neues Passwort anfordern**. Hat die App die Anfrage angenommen, zeigt die Anmeldeseite den Hinweis: „Wenn es zu dieser E-Mail ein Konto gibt, kommt gleich eine E-Mail mit einem Bestätigungslink. Nach der Bestätigung bekommen Sie ein neues Passwort per E-Mail.“ Der Hinweis ist derselbe, ob es zu der E-Mail ein Konto gibt oder nicht; das verrät die Seite nicht. Gibt es das Konto, ist die E-Mail „Confirm your password reset“ dann wie bisher verschickt. Nach dem Klick auf deren Link kommt die E-Mail „New password“ mit dem neuen Passwort; bis dahin gilt das bisherige.

In zwei Fällen erscheint dieser Hinweis nicht, und die Seite „Passwort vergessen“ bleibt stehen. Ohne E-Mail steht am Feld „Bitte E-Mail angeben.“ Konnte die App die E-Mail nicht verschicken, steht über dem Formular „Das hat nicht geklappt. Bitte versuchen Sie es später noch einmal oder wenden Sie sich an die Orga.“ Dann ist keine E-Mail unterwegs; auf eine E-Mail zu warten hilft nicht, die Anfrage ist zu wiederholen.

**Profil.** Die Seite zeigt E-Mail und Rollen des Kontos. Darunter ändert man das Passwort: bisheriges Passwort, neues Passwort und Wiederholung, dann **Passwort ändern**. Oben auf der Seite steht danach „Passwort geändert.“ **Abmelden** steht im Profil, im Konto-Menü oben rechts und unter **Mehr**.

**Passwortregel.** Sie ist unverändert und steht jetzt unter dem Feld: „Das Passwort braucht mindestens 6 Zeichen, je einen Groß- und Kleinbuchstaben, eine Ziffer und ein Sonderzeichen.“

**Meldungen am Feld.** Fehlt eine Angabe oder lehnt die App sie ab, bleibt die Seite stehen. Die Meldung steht am Feld, oben fasst ein Hinweis zusammen, was zu prüfen ist, und der Fokus springt ins erste betroffene Feld. Die E-Mail bleibt stehen, die Passwortfelder sind danach leer.

| Seite | Feld | Meldung |
| --- | --- | --- |
| Registrieren, Passwort vergessen | E-Mail | Bitte E-Mail angeben. |
| Registrieren | E-Mail | Bitte eine gültige E-Mail angeben. |
| Registrieren | E-Mail | Diese E-Mail hat schon ein Konto. |
| Registrieren | Passwort | Bitte Passwort angeben. |
| Registrieren | Passwort wiederholen | Bitte Passwort wiederholen. |
| Registrieren, Profil | Wiederholung | Die Passwörter stimmen nicht überein. |
| Registrieren, Profil | Passwort, Neues Passwort | die Passwortregel von oben, wenn das Passwort zu einfach ist |
| Profil | Bisheriges Passwort | Bitte bisheriges Passwort angeben. |
| Profil | Bisheriges Passwort | Das bisherige Passwort stimmt nicht. |
| Profil | Neues Passwort | Bitte neues Passwort angeben. |
| Profil | Neues Passwort wiederholen | Bitte neues Passwort wiederholen. |

Scheitert etwas anderes, zum Beispiel der Versand der E-Mail, steht über dem Formular: „Das hat nicht geklappt. Bitte versuchen Sie es später noch einmal oder wenden Sie sich an die Orga.“ Bei der Registrierung kann das Konto dann schon angelegt sein; ein zweiter Versuch meldet in dem Fall „Diese E-Mail hat schon ein Konto.“ Die Orga kann das Konto unter **Benutzer** prüfen.

### Was bis zu den Folgetickets wie heute arbeitet

- **Bearbeiten** steht jetzt sichtbar in jeder Zeile, ein Doppelklick ist nicht mehr nötig. Es öffnet weiter den bisherigen Dialog, jetzt mit dem Titel „Abholung bearbeiten“. Nach dem Schließen steht der Fokus wieder auf „Bearbeiten“ der Zeile. Passt die Abholung nach der Korrektur nicht mehr zu Suche oder Filter, verschwindet sie aus den Treffern, und der Fokus steht auf der Überschrift „Abholungen“; Suche und Filter bleiben stehen. Vom Tourdetail aus öffnet **Korrigieren** das Formular als eigene Seite.
- **Löschen** steht in jeder Zeile und fragt wie bisher nach. Die Rückfrage mit Name, Adresse und Tour folgt.
- **Exportieren** öffnet die Dateiauswahl. CSV und Excel enthalten alle Abholungen, unabhängig von Suche und Filtern.

## Einsatzmodus und Tourenkarte

Unter **Sammlung** führt **Tourenkarte** zur Übersicht. Jede Farbe steht dort für eine Tour. Die Liste zeigt pro Fahrzeug die Zahl geprüfter Stopps. Mit einem Klick auf den Tournamen lässt sich die Auswahl eingrenzen. Ein Kartenpunkt öffnet die Adresse. **Im Einsatz öffnen** springt zum zugehörigen Stopp. Mehrfaches Antippen wechselt zwischen Abholungen am selben Punkt.

**Einsatzmodus** öffnet die Fahrreihenfolge einer Tour. Am Handy wechselt **Karte** zur Karte und **Liste** zurück. Rot steht für offen, Grün für abgeholt und Orange für fehlend. Die Liste zeigt den Status auch als Text. Ein Stopp entspricht einer Anmeldung, einschließlich aller dort bestellten Bäume.

- **Abgeholt** oder **Baum fehlt** speichert den Status für alle Geräte und wählt den nächsten offenen Stopp. Beide Meldungen zählen als geprüft. **Rückgängig** nimmt die letzte eigene Meldung zurück. Über die Liste lässt sich jeder abgeschlossene Stopp **Wieder öffnen**.
- **Baum fehlt** im Statusfilter zeigt die Nachkontrolle. **Ohne Kartenpunkt** listet Adressen ohne eindeutigen Treffer auf. Die Stoppliste bleibt vollständig nutzbar.
- **Aktualisieren** lädt den aktuellen Stand. Beim Auswählen, Filtern und Speichern liest die App die Daten erneut. Bei einer zwischenzeitlichen Änderung meldet sie den Konflikt. Es gibt keine Hintergrundortung und keine Offline-Warteschlange.
- Die Karte verwendet die gespeicherte Reihenfolge und plant keine Fahrstrecke. Der lokale Adressabgleich verwendet PLZ, Straße, Hausnummer und Zusatz für 83278 und 83362. Die Hausposition kann vom Ablageort des Baums abweichen.

### Sammeltour exportieren

Unter **Sammlung → Tour öffnen → Exportieren** zeigt die Vorschau die ersten drei Stopps. Anzahl und Baumsumme beziehen sich auf die gesamte Tour. Erst der PDF-Download erzeugt gegebenenfalls den Tourzugang.

- **Route** folgt im Sammeltour-PDF auf das Deckblatt. Die Nummern entsprechen der Sammelliste. Die rote Linie folgt dem lokalen Straßennetz in der gespeicherten Reihenfolge. Pfeile zeigen die Richtung. Nahe beieinanderliegende, fortlaufende Stopps können einen gemeinsamen Nummernbereich tragen. Pro Blatt stehen bis zu 48 Stopps und 14 Straßenabschnitte. Der letzte Stopp erscheint als Anschluss auf der Folgeseite.
- Ein markierter Ablageort hat Vorrang vor der Hausadresse. Fehlende Kartenpunkte und Lücken im Straßennetz stehen unter der Karte. CTM zeichnet keine Verbindung über fehlende Stopps hinweg. Fehlen alle Punkte, steht die Straßenfolge bei der Liste. Leere Touren und Zetteltouren erhalten keine Routenkarte.
- Der Vorschlag verbindet aufeinanderfolgende Stopps über das örtliche Straßennetz mit hinterlegten Einbahnstraßen. Die Reihenfolge bleibt unverändert. Abbiegeverbote, Durchfahrtshöhen, Fahrzeuggewicht und aktuelle Sperren werden nicht vollständig berücksichtigt. Das Team prüft die Anfahrt vor Ort. Für die Berechnung werden keine Abholadressen an externe Dienste übertragen.
- **PDF** enthält die Stopps in Tourreihenfolge mit laufender Nummer, Adresse, Name, Baumzahl und Kästchen zum Abhaken. Ein vorhandener Hinweis steht direkt unter dem zugehörigen Stopp in einer eigenen Zeile. Jede A4-Seite trägt den Tournamen, Spaltenköpfe und die Seitenzahl. Die letzte Seite zeigt die Gesamtsumme. Häkchen auf Papier müssen separat im Einsatzmodus erfasst werden.
- **Excel** behält die bisherigen Spalten und Datentypen. Die Kopfzeile bleibt beim Scrollen sichtbar und die Spalten lassen sich filtern.
- **CSV** behält die bisherigen Spalten und die Reihenfolge für die Weiterverarbeitung.

### Deckblatt der Sammeltour

Nur der PDF-Export einer **Sammeltour** stellt der Liste ein A4-Deckblatt voran. Die Seitenzählung der Abholliste beginnt weiterhin bei eins. Zetteltouren starten im Einzel- und Sammeldruck direkt mit den beiden Listen zum Auseinanderschneiden. Sie erhalten weder Deckblatt noch QR-Code oder PIN.

- Unter **Sammlung → Tour öffnen → Exportieren → PDF** öffnet **Deckblatt bearbeiten** die Angaben für diese Tour. Das erfordert das Recht **Sammeltouren pflegen**. Wer nur das Druckrecht hat, kann das Deckblatt der eigenen Tour ansehen.
- **Gemeinsame Vorlage für Sammeltouren bearbeiten** ändert Kummernummer, Ansprechperson, Start, Mittagessen, Hinweise und Sicherheit für alle Sammeltouren ohne eigene Angaben. Die optionale Tournummer steht nur auf einem individuellen Deckblatt. Leere Felder entfallen.
- **Deckblatt speichern** übernimmt die angezeigten Angaben als eigenständige Kopie für die Tour. Änderungen der gemeinsamen Vorlage wirken dann erst wieder nach **Wieder gemeinsame Vorlage verwenden** und Bestätigung. Tourname, Fahrzeug, Team und Mengen kommen immer frisch aus der Tour.
- Für die Grundwerte lassen sich `Aktion__Kummernummer` und `Aktion__Kontakt` in der jeweiligen Umgebung setzen. Ohne diese Angaben bleiben beide Felder zunächst leer. Die Orga kann die gemeinsame Vorlage direkt in der Anwendung ausfüllen. Vor dem Druck die Kontaktdaten und Zeiten der aktuellen Aktion prüfen.
- Der Zugang steht ausschließlich auf dem Deckblatt. Für die Zuteilung von Tourcode und PIN gelten die bisherigen Rechte, der konfigurierte Abholtag und die öffentliche Basisadresse. Der Editor erzeugt keinen Zugang.

### Mit dem gedruckten Tourblatt anmelden

1. Die Orga öffnet **Sammlung → Tour öffnen → Exportieren → PDF**. Auf dem Deckblatt stehen ein achtstelliger Tourcode, eine sechsstellige PIN und die Anmeldeadresse. Pro PDF-Download entsteht ein eigener Zugang. Mehrere Helfer können denselben Ausdruck verwenden. Kopien ermöglichen den gleichen Zugriff, deshalb PDF und Blatt vertraulich behandeln.
2. **Mit Kamera** den QR-Code scannen oder im PDF antippen. Der Tourcode ist bereits eingetragen. **Ohne Kamera** die gedruckte Adresse mit `/einsatz` öffnen und den Tourcode eintippen. In beiden Fällen die PIN vom Blatt eingeben und **Zur Tour anmelden** wählen. Führende Nullen gehören zur PIN. Der Rufname ist freiwillig und kennzeichnet die Meldung. Ohne Angabe erscheint „Tourteam“. Nach fünf aufeinanderfolgenden Fehlversuchen ist die Anmeldung für diesen Ausdruck fünf Minuten gesperrt. **Abmelden** beendet nur die eigene Sitzung.
3. **Info & Ablageort** öffnet die Einsatznotiz. Mit **Ablageort markieren** den Punkt auf der Karte antippen und **Speichern** wählen. Eine Markierung ersetzt den Adresspunkt in der Karte. Nach dem Entfernen erscheint wieder die Adresse, sofern sie eindeutig ist. Auch für eine unbekannte Adresse lässt sich ein Punkt setzen.
4. Über **Karte → Standort** den Standortzugriff auf dem Gerät erlauben. Blau zeigt den eigenen Standort, der Kreis dessen Genauigkeit. Die Entfernung ist die Luftlinie. Das Ziel ist der markierte Ablageort oder ersatzweise die Hausadresse. **GPS aus** beendet die Ortung. Diese Standortanzeige bleibt lokal. Die getrennte Funktion **Standort teilen** zeigt den freigegebenen Fahrzeugstandort allen mit Leserecht für sämtliche Sammeltouren. Siehe [Fahrzeugkarte und Prognose](ctm-0.7.0.md).
5. Die Einsatzansichten und die Tourenkarte aktualisieren sich bei Meldungen und gleichen den Serverstand zusätzlich alle 30 Sekunden ab. Die Notiz und der Rufname der letzten Meldung sind in der jeweiligen Tour sichtbar. Eine veraltete Bearbeitung kann eine neuere Meldung nicht überschreiben.
6. Bei Verlust unter **Sammlung → Tour öffnen → Tour-PINs verwalten** die bisherigen Zugänge der Tour sperren und neu drucken. Auch bereits geöffnete Sitzungen verlieren beim nächsten Abgleich den Zugriff. Die Daten auf Papier bleiben lesbar.

### Einführung in bestehende Installationen

Die Anwendungsmigration `TourAccess` legt Einsatznotiz, Ablageort und Tourzugänge an. `TourPin` ergänzt PIN-Prüfwert und Fehlversuche. Frühere QR-Ausdrucke ohne PIN gelten nicht mehr. Die Tourblätter nach dem Update neu erstellen.

Die Datenbank speichert je Ausdruck die Prüfwerte von Tourcode und PIN, Tour, Aussteller, Ablaufdatum und Anmeldeversuche. Die URL enthält nur den Tourcode als Fragment. Ohne die passende PIN zeigt `/einsatz` keine Tourdaten. Nach der Anmeldung speichert der Browser im aktuellen Tab ein geschütztes Sitzungsticket für bis zu zwölf Stunden. Ablaufdatum und Sperre des Tourzugangs gelten unabhängig davon. Die Mannschaft bekommt keine Kontorechte, Telefonnummern, E-Mail-Adressen oder Dateiabrufe.

Für die Direktanmeldung benötigt das ausstellende Konto aktivierte Rollenrechte, Tourpflege, Tourleserecht, PDF und Einsatzrecht der betreffenden Tour. Beim Drucken ohne diese Kombination führt der Code zur regulären Kontoanmeldung für den Einsatzmodus. Der direkte Zugang endet um Mitternacht nach `Aktion__Abholtag` in der Zeitzone Europe/Berlin. Die Berechtigung des Ausstellers wird erneut geprüft. Bei nicht konfigurierter oder abgelaufener Aktion erfolgt die Anmeldung über das Konto.

Für eigene Installationen `Aktion__BasisUrl` auf die von den Handys erreichbare HTTPS-Adresse ohne Unterpfad setzen. Die Saisonumgebung gibt `https://ctm.mountainstack.dev` vor. Ohne gültige Adresse bleibt der Ausdruck ohne QR-Code. Im lokalen Entwicklungsbetrieb ist der Loopback-Test möglich.

Die Anwendungsmigration `CollectionProgress` ergänzt die Abholung um Status, Revision sowie Zeitpunkt und Konto der letzten Meldung. Vorhandene Stopps starten offen. Der Status gehört zur Abholung und bleibt auch bei einer Adresskorrektur erhalten. Bei Bedarf den Stopp wieder öffnen. Die Ausgabeformate der bisherigen Listen bleiben unverändert.

**Sammeltouren lesen** schaltet die Ansicht frei. Zum Melden braucht ein Konto zusätzlich **Abholstatus im Einsatz ändern** für die betreffende Tour. Bei erstmaliger Einrichtung bekommt das Tourteam beides für zugeordnete Touren. Der bisherige Betrieb ohne aktivierte Rollenrechte behandelt weiter alle angemeldeten Konten gleich.

Bereits eingerichtete Rollen bleiben unverändert. Fehlt allen Verwaltungsrollen das neue Recht, kann der Betreiber die [einmalige Freischaltung für eine geprüfte Orga-Rolle](../../tools/enable-collection-status.sql) in der Identity-Datenbank verwenden. Anschließend kann die Orga das Recht im Rolleneditor gezielt an Tourteams vergeben. Konten müssen ihren Touren zugeordnet sein.

### Kartenmaterial aktualisieren

Die [regionalen Daten von Geofabrik](https://download.geofabrik.de/europe/germany/bayern/oberbayern.html) stammen von [OpenStreetMap-Mitwirkenden](https://www.openstreetmap.org/copyright). Die aufbereiteten Daten stehen unter ODbL 1.0 im Ordner `wwwroot/map`. Die Adressdatei enthält öffentliche Gebäudedaten ohne CTM-Anmeldungen. Für ein Update im Projektstamm mit Python, osmium und shapely `python tools/build-collection-map.py oberbayern-latest.osm.pbf` und `python tools/build-collection-roads.py oberbayern-latest.osm.pbf` ausführen, Datum in `credits.txt` aktualisieren und die App neu bauen. Karte und Adressverzeichnis gemeinsam ausliefern.

## Sammeltouren planen und abfahren

Die Schritte beschreiben ein Konto mit allen Rechten, etwa der Orga. Nach dem Einschalten der Rollenrechte sieht jedes Konto nur die Touren, Knöpfe, Formate und Felder seiner Rechte; was sich dann ändert, steht bei den Schritten und unter [Was die Rechte auf den Fachseiten bewirken](#was-die-rechte-auf-den-fachseiten-bewirken).

1. **Start** zeigt je nach Berechtigung die Abholungen, Bäume, Einnahmen und Spenden. **Nach Anmeldedatum** zeigt bis zu sieben Tage mit Anmeldungen. Mit den Pfeilen blättert man zu früheren oder späteren Tagen. Die Auswahl wechselt je nach Recht zwischen Bäumen, Abholungen, Einnahmen und Spenden. Neben den Annahmestellen steht jeweils die Zahl der Bäume. Mit Lese- und Geldrecht zeigt [Spenden je Annahmestelle](paypal-import.md#auswertung) die Mehrbeträge bei Anmeldung, separate PayPal-Spenden und den Durchschnitt pro Anmeldung. **Zuletzt erfasst** zeigt die fünf neuesten Abholungen. **Alle Touren** führt zur Sammlung. Auf jeder Tourkarte stehen Name, Teamleitung, Fahrzeug und die Zahl der Straßen, Abholungen und Bäume.
2. Unter **Sammlung** stehen die Sammeltouren nach Namen: alle Touren oder, beim Umfang „Zugeordnete Touren“, nur die dem Konto zugeordneten. **Sammeltouren suchen** findet Touren nach Name, Team, Fahrzeug und Erstellungs- oder Änderungsangaben. Diese Angaben stehen in **Erstellt** und **Geändert**. Über **Touren pro Seite**, **Zurück** und **Weiter** lässt sich die Liste durchblättern. Jede Suche liest die Touren neu beim Server, nach einem Entzug also nur noch die erlaubten. **Neue Sammeltour** öffnet das Formular mit Name, Teamleitung, Fahrer, Fahrzeug und Mitarbeitern; sie und **Team bearbeiten** gibt es nur mit „Sammeltouren pflegen“. **Team bearbeiten** führt aus der Liste oder aus dem Detail zum gleichen Formular. **Speichern** öffnet das Detail und meldet, dass die Tour gespeichert wurde.
3. Das Detail zeigt Team und Zähler und gruppiert die Abholungen nach Straße. Straßen stehen nach Tourposition und Name, Abholungen darin nach Hausnummer und Zusatz. Auf jeder Karte stehen Adresse, Baumzahl, Name und gegebenenfalls Telefon, E-Mail und Kommentar; beim Umfang „Zugeordnete Touren“ ohne E-Mail. **Abholungen dieser Tour suchen** findet Karten über diese Angaben, auch über die Baumzahl. Die Treffer bleiben nach Straßen in Fahrreihenfolge gruppiert. Ohne zugeordnete Straßen führt **Straßen zuordnen** zur Straßenseite. Bei zugeordneten Straßen ohne Abholungen führt **Abholung erfassen** zur Erfassung.
4. Über **Korrigieren** auf einer Karte öffnet sich **Abholung bearbeiten** mit einem Link zur aktuellen Tour. Wird eine Straße einer anderen Tour gewählt, öffnet **Speichern** das neue Tourdetail und die Meldung nennt die alte und die neue Zuordnung.
5. Unter **Team bearbeiten** öffnet **Löschen** eine Rückfrage. Sind Straßen zugeordnet, nennt der Dialog die zugeordneten Straßen. Ordnen Sie die Straßen zuerst einer anderen Tour oder keiner Tour zu. Eine freie Tour wird mit **Tour löschen** endgültig gelöscht.
6. **Exportieren** in Liste und Detail öffnet die Formatwahl mit Umfang, Reihenfolge, Dateiname, Gesamtzeilenzahl und den ersten Zeilen. Downloads setzen eine Anmeldung voraus. Die Liste bietet CSV und Excel nach Tournamen und umfasst alle Seiten. Im Detail sind CSV, Excel und PDF in Fahrreihenfolge verfügbar. Angeboten werden nur die Formate, für die das Konto ein Recht hat: CSV und Excel mit „Sammellisten als Datei ausgeben“, PDF mit „Tour als PDF ausdrucken“. Suchtexte dienen zum Auffinden in der Ansicht. Vorschau und Datei zeigen alle Touren beziehungsweise alle Abholungen der geöffneten Tour, die das Konto mit dem Recht des gewählten Formats erreicht; mit „Zugeordnete Touren“ also nur die zugeordneten. Der Dialog liest die Zeilen beim Öffnen und bei jedem Formatwechsel neu; fehlt das Recht inzwischen, zeigt er „Kein Zugriff. …“ und keine Daten. Die Tabellenvorschau zeigt Zeilenumbrüche innerhalb eines Felds. Dateinamen schreiben Umlaute als ae, oe und ue und ß als ss, etwa `Aktion-Christbaum-2027_Sammeltour_tour-sued.pdf`. CSV und Excel des Details enthalten Telefon und E-Mail, beim Umfang „Zugeordnete Touren“ ohne E-Mail. Der PDF-Ausdruck enthält den Tour- und Teamkopf, Adresse, Name, Baumzahl, Kommentar und die Baumsumme. Tabellen einer leeren Tour enthalten nur die Spaltenköpfe. Der leere Ausdruck zeigt Tourkopf, Team und Summe 0.

## Zettelverteilung planen und drucken

Vor der Aktion plant die Orga, wer in welchen Straßen die Info-Zettel verteilt, und druckt die Listen für die Teams gesammelt oder einzeln.

**Einstieg.** Am Bürorechner steht **Zettelverteilung** im Menü links unter *Arbeit*. Am Smartphone führt **Mehr** unten rechts zu **Zettelverteilung**; in der Leiste unten ist dabei **Touren** markiert. Jede Unterseite zeigt oben den Rückweg **Alle Zetteltouren**.

1. **Tourliste.** Die Seite *Zetteltouren* zeigt alle Touren nach Namen, bei gleichem Namen nach ihrer ID. Je Tour stehen dort der Name, „Mitarbeiter …“, die Zahl der Straßen und die Zahl der Zettel. Ist kein Mitarbeiter eingetragen, steht „Mitarbeiter offen“. Eine Tour ohne Straßen ist an „0 Straßen“ in Orange zu erkennen. **Straßen öffnen** führt zum Tourdetail, **Bearbeiten** zum Formular der Tour. Ohne Touren steht „Noch keine Zetteltour“ mit **Neue Zetteltour**. Die Liste hat keine Suche, keine Spaltenfilter und keine Seitenauswahl mehr; Erstelldatum, Ersteller, Änderungsdatum und Bearbeiter stehen weiter in jeder CSV- und Excel-Datei.
2. **Neue Zetteltour** und **Bearbeiten** öffnen eine eigene Seite statt eines Dialogs, unter `/distribution-tour/add` und `/distribution-tour/edit/` mit der ID der Tour. Pflichtfeld ist **Name der Tour**, dazu kommt **Mitarbeiter** („Wer verteilt die Zettel?“). Die ID wird nicht mehr angezeigt. **Speichern** öffnet das Tourdetail; oben steht „Tour gespeichert: Zettel Süd.“ Fehlt der Name, bleibt die Seite stehen, unter dem Feld steht „Bitte Tournamen angeben.“, und der Fokus springt ins Feld. **Abbrechen** führt ohne Speichern zurück.
3. **Tourdetail.** Oben stehen „Mitarbeiter …“, die Zahl der Straßen und die Zahl der Zettel. Die Tabelle zeigt die Straßen der Tour nach Namen, bei gleichem Namen nach ihrer ID, mit Ortsteil, Hausnummernbereich („alle“, „ab 3“ oder „1–30“), Zettelzahl und **Bearbeiten**, das die Seite der Straße öffnet. In der Fußzeile steht die **Summe** der Zettel. Postleitzahl und Ort stehen nicht mehr in der Tabelle, aber weiter in den CSV- und Excel-Dateien und der Ort im Ausdruck; Filter, Spaltensortierung und Seitenauswahl der bisherigen Tabelle sind entfallen. Am Smartphone wird jede Straße zu einer Karte, die Summe zur letzten Karte. Hat die Tour noch keine Straße, steht „Dieser Tour ist noch keine Straße zugeordnet“ mit **Straßen öffnen**. Eine Adresse mit unbekannter ID zeigt „Tour nicht gefunden“ mit **Alle Zetteltouren**.
4. **Straßen zuordnen.** Welche Straße zu welcher Zetteltour gehört und wie viele Zettel sie braucht, pflegt die Orga bei den Straßen, nicht im Tourformular. Jede Straße gehört zu höchstens einer Zetteltour und darf auch ohne Zetteltour bleiben. Der Weg: **Straßen** im Menü öffnen (am Smartphone unter **Mehr**; aus einem leeren Tourdetail über **Straßen öffnen**), in der Zeile der Straße **Bearbeiten** wählen, auf der Seite der Straße (siehe [Straßen bearbeiten](#straßen-bearbeiten)) **Zetteltour** wählen, **Anzahl Zettel** eintragen und speichern. Danach steht die Straße mit ihrer Zettelzahl im Tourdetail, und die Summe zählt sie mit. Eine Straße, die schon in einer Tour steht, öffnet man direkt im Tourdetail über **Bearbeiten** in ihrer Zeile; der zugängliche Name nennt die Straße, etwa „Kastanienweg bearbeiten“. Wer auf der Seite der Straße **Zetteltour** auf „Keine“ setzt und speichert, hebt die Zuordnung auf; die Straße steht dann in keinem Tourdetail mehr. Haben alle Straßen eine Zetteltour, nennt **Start** unter *Zu klären* keine Straßen ohne Zetteltour mehr.
5. **Löschen** steht auf der Bearbeiten-Seite. Hat die Tour noch Straßen, lässt sie sich nicht löschen: Der Dialog „Tour kann nicht gelöscht werden“ nennt die Straßen, zum Beispiel „„Zettel Ost“ hat noch 1 Straße: Kastanienweg. Ordnen Sie diese Straße zuerst einer anderen Tour oder keiner Tour zu. Danach lässt sich die Tour löschen.“, und bietet nur **Schließen**. Eine Tour ohne Straßen fragt mit „Tour löschen?“ nach; **Tour löschen** löscht sie endgültig, danach steht auf der Liste „Tour gelöscht: …“. **Abbrechen** und Esc lassen alles, wie es ist. Wird der Tour zwischen Rückfrage und Löschen noch eine Straße zugeordnet, bleibt die Tour bestehen, und der Dialog nennt diese Straße.
6. **Exportieren** steht im Kopf der Tourliste und des Tourdetails. **PDF zum Ausdrucken** ist vorausgewählt. Beim Sammeldruck zeigt die Vorschau die Zahl der druckbaren Touren, ihre Zettelsumme und die ersten drei Touren. Sie meldet Touren ohne Straßen, die im PDF fehlen, und Touren mit Straßen und 0 Zetteln, die enthalten sind. Wer Straßen lesen darf, sieht außerdem die Zahl der Straßen ohne Zetteltour, sofern es welche gibt. Gibt es keine druckbare Tour, erscheint ein Hinweis und der Download entfällt. Kann die PDF-Vorschau nicht geladen werden, lassen sich CSV und Excel weiter auswählen. Bei den übrigen Ausgaben nennt der Dialog Umfang, Reihenfolge, Dateiname und Zeilenzahl und zeigt die ersten drei Zeilen. **Datei herunterladen** lädt die Datei, **Schließen** oder Esc schließt den Dialog.

| Wo | Format | Datei | Inhalt |
| --- | --- | --- | --- |
| Tourliste | PDF | `Aktion-Christbaum-2027_Zetteltouren.pdf` | alle Zetteltouren mit mindestens einer Straße, nach Namen und bei gleichem Namen nach ID. Jede Tour beginnt auf einer neuen Seite und hat denselben Aufbau wie der Einzelausdruck. Lange Touren laufen über mehrere Seiten. |
| Tourliste | CSV | `Aktion-Christbaum-2027_Zetteltouren.csv` | alle Zetteltouren nach Namen mit den sieben Spalten `Id`, `Name`, `Staff`, `CreatedBy`, `UpdatedBy`, `UpdatedAt`, `CreatedAt` |
| Tourliste | Excel | `Aktion-Christbaum-2027_Zetteltouren.xlsx` | dieselben Zeilen und Spalten |
| Tourdetail | PDF | `Aktion-Christbaum-2027_Zetteltour_zettel-west.pdf` | der Ausdruck für das Team: „Zetteltour: …“, „Team: …“, je Straße Ort, Straße und Zettelzahl, am Ende „Summe Zettel: …“. Jede Zeile und die Summe stehen zweimal nebeneinander, zum Auseinanderschneiden. Beschriftung und Summe bleiben in beiden Hälften auf einer Zeile, auch bei fünfstelligen Summen. |
| Tourdetail | CSV | `Aktion-Christbaum-2027_Zetteltour_zettel-west.csv` | die Straßen der Tour nach Namen mit den 16 Spalten des Straßenexports, darunter `DisplayName` (etwa „Ahornweg 3-ꝏ \| Musterstadt“) und `DistributionTourFormCount` |
| Tourdetail | Excel | `Aktion-Christbaum-2027_Zetteltour_zettel-west.xlsx` | dieselben Zeilen und Spalten; die Zettelzahl steht als Zahl in der Zelle |

- **Excel im Tourdetail liefert jetzt eine Datei.** Bisher geschah bei dieser Auswahl nichts.
- **Dateinamen** folgen dem Tournamen in Kleinbuchstaben, mit ae, oe, ue und ss statt Umlauten und ß, etwa `Aktion-Christbaum-2027_Zetteltour_zettel-sued.pdf`.
- **Der Export des Tourdetails folgt der Tour.** Er enthält immer genau die Straßen der geöffneten Tour in der Reihenfolge der Tabelle.
- **Eine Tour ohne Straßen** ergibt als CSV und Excel nur die Spaltenköpfe und als Ausdruck Kopf, Team und zweimal „Summe Zettel: 0“. Der Dialog sagt das vorher.
- **CSV** setzt Angaben mit Komma, Anführungszeichen oder Zeilenumbruch in Anführungszeichen; die Spalten verrutschen nicht.
- **Zugriff auf die Dateien.** Alle sechs Downloads verlangen die Anmeldung. Bei aktiven Rollenrechten benötigen die Dateien der Tourliste und der PDF-Einzelausdruck „Zettelverteilung lesen und ausgeben“. Für die Straßendateien im Tourdetail ist zusätzlich „Straßen lesen und ausgeben“ nötig.
- **Adresse des Sammeldrucks.** `GET /export/distributiontours/pdf` lädt `Aktion-Christbaum-2027_Zetteltouren.pdf`. Wie beim Einzel-PDF ist auch die Variante `/export/distributiontours/pdf(fileName='Beispiel')` möglich. Zulässige Abfrageparameter ändern den Ausdruck nicht. Ohne Anmeldung antwortet die Adresse mit 401, ohne Zettelrecht mit 403 und bei unzulässigen Abfrageparametern mit 400, jeweils ohne Datei. Ohne druckbare Tour gibt es 204. Dieselben Rechte gelten beim Lesen der Touren und beim Aufbau der Vorschau im Fachdienst.

Bekannte Abweichungen vom Entwurf, für die Abnahme:

- **Keine Reiter „Sammlung“ und „Zettelverteilung“** über den Tourlisten. Beide Listen sind über das Menü erreichbar, am Smartphone über **Touren** und **Mehr**.
- **Kein Doppelklick im Tourdetail.** Die Straße öffnet man über **Bearbeiten** in ihrer Zeile; nach **Speichern** und **Abbrechen** geht es wie auf der Seite der Straße üblich zur Liste *Straßen*, nicht zurück ins Tourdetail.

## Benutzer und Rollen

Die Orga verwaltet Konten und Rollen über **Benutzer** und **Rollen** im Konto-Menü oben rechts, am Smartphone unter **Mehr**. Beide Seiten haben die neue Gestaltung: Tabellen mit sichtbaren Aktionen, am Smartphone Karten, eigene Formularseiten statt Dialogen. Ein Doppelklick ist nirgends nötig.

**Rollen tragen Rechte.** Was ein Konto sehen und tun darf, bestimmen die Rechte seiner Rollen, sobald Rollenrechte eingeschaltet sind. Bis dahin gelten die bisherigen Zugriffe. Der Live-Abruf von PayPal-Zahlungen erfordert aktivierte Rollenrechte. Einzelheiten stehen unter [Rollenrechte](#rollenrechte).

### Benutzer

Die Liste *Benutzer* zeigt alle Konten nach E-Mail von A bis Z, je Konto seine Rollen oder „keine“. **Neuer Benutzer** und **Bearbeiten** in jeder Zeile öffnen das Formular als eigene Seite. Die Adressen bleiben `/application-users`, `/application-user/add` und `/application-user/{Id}/edit`.

Das Formular hat vier Gruppen:

- **Konto** mit der E-Mail. Die E-Mail ist zugleich der Anmeldename. **Neu:** Wer die E-Mail eines Kontos ändert, ändert damit seinen Anmeldenamen. Das Konto meldet sich danach mit der neuen Adresse und dem bisherigen Passwort an, mit der alten Adresse nicht mehr. Bisher blieb eine geänderte E-Mail ohne Wirkung.
- **Rollen** als Checkboxen, nach Namen von A bis Z. Haken setzen weist die Rolle zu, Haken entfernen entzieht sie. Ohne Rollen steht dort „Noch keine Rollen angelegt.“
- **Sammeltouren** mit einem Haken je Sammeltour. Die Zuordnung wirkt nur bei Rechten mit dem Umfang „Zugeordnete Touren“, zum Beispiel für ein Tourteam. Wird eine Tour gelöscht, entfällt ihre Zuordnung; Formular und Benutzerliste zeigen sie nicht mehr.
- **Passwort** mit „Passwort“ und „Passwort wiederholen“. Beim Anlegen sind beide Pflicht. Beim Bearbeiten heißt die Gruppe „Neues Passwort setzen (freiwillig)“: Bleiben die Felder leer, bleibt das Passwort, wie es ist. Unter dem Feld steht die Regel: mindestens 6 Zeichen, mit Groß- und Kleinbuchstaben, Ziffer und Sonderzeichen.

**Speichern** wechselt zur Liste. Dort steht die Meldung, zum Beispiel „Benutzer gespeichert: team-west@beispiel.de (Orga).“ oder „Benutzer gespeichert: team-ost@beispiel.de, ohne Rolle.“ **Abbrechen** führt ohne Speichern zur Liste. Konto, Rollen, Sammeltouren und Passwort werden zusammen gespeichert oder gar nicht.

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

Nach **Rolle löschen** meldet die Seite „Rolle gelöscht: Annahme.“ Die Konten bleiben bestehen und verlieren nur die Rolle. Lehnt eine Regel der Verwaltung das Löschen ab, nennt die Seite deren Meldung, zum Beispiel „Danach hätte kein nutzbares Konto mehr das Recht „Benutzer, Rollen und Rechte verwalten“. Nichts wurde gespeichert.“; die Rolle bleibt.

Gibt es ein Konto oder eine Rolle beim Bestätigen nicht mehr, etwa weil jemand anderes schneller war, steht in der Meldung „Dieses Konto gibt es nicht mehr.“ beziehungsweise „Diese Rolle gibt es nicht mehr.“

## Rollenrechte

Rollenrechte legen je Rolle fest, was ihre Konten sehen und tun dürfen. Ein Konto hat die Rechte aller seiner Rollen. Ein Recht gilt, solange mindestens eine Rolle es gewährt. Der Server liest Rollen, Rechte und Tourzuordnungen bei jeder Aktion neu, nicht aus der Anmeldung: Ein gespeicherter Entzug wirkt ab der nächsten Aktion, auch in einer schon offenen Seite und mit weiter gültiger Anmeldung. Als Aktion zählen in den Listen auch Suchen, Filtern, Sortieren, Blättern und das Ändern der Seitenlänge: Sie lesen Rechte und Zeilen neu, zeigen also keine Zeile mehr, die das Konto inzwischen nicht mehr sehen darf.

### Rechtekatalog

| Bereich | Rechte |
| --- | --- |
| Abholungen | Abholungen erfassen; Abholungen suchen und lesen; Abholungen korrigieren; Abholungen löschen; Abholungen als Datei ausgeben |
| Geld | PayPal-Zahlungen importieren und Einnahmen und Spenden sehen |
| Sammlung | Sammeltouren lesen; Tour als PDF ausdrucken; Sammellisten als Datei ausgeben, Abholstatus im Einsatz ändern und Sammeltouren pflegen |
| Zettelverteilung | Zettelverteilung lesen und ausgeben; Zettelverteilung pflegen |
| Straßen | Straßen lesen und ausgeben; Straßen pflegen |
| Annahmestellen | Annahmestellen lesen und ausgeben; Annahmestellen pflegen |
| Verwaltung | Benutzer, Rollen und Rechte verwalten (privilegiert) |

Die Rechteseite nennt zu jedem Recht seine Wirkung und seine feste Kennung, zum Beispiel `abholungen.lesen`. Die vier Sammlungsrechte „Sammeltouren lesen“, „Tour als PDF ausdrucken“, „Abholstatus im Einsatz ändern“ und „Sammellisten als Datei ausgeben“ haben einen gemeinsamen Umfang: „Alle Touren“ oder „Zugeordnete Touren“. Mit „Zugeordnete Touren“ zählen die Sammeltouren, die dem Konto im Benutzerformular zugeordnet sind. Hat ein Konto über zwei Rollen beide Umfänge, gilt „Alle Touren“.

Jedes angemeldete Konto darf ohne Rolle sein Profil lesen, sein Passwort ändern und sich abmelden. Ein Konto ohne Fachrecht sieht auf Start nur „Ihr Konto hat noch keine Fachrechte. Bitte wenden Sie sich an die Orga.“ und im Menü nur **Profil** und **Abmelden**. Eine Seite ohne passendes Recht zeigt „Kein Zugriff. Ihrem Konto fehlt das Recht „…“. Bitte wenden Sie sich an die Orga.“ Menüpunkte und Startabschnitte ohne Recht sind ausgeblendet.

### Rechte einer Rolle bearbeiten

Die Rollenliste zeigt je Rolle die Zahl der Benutzer und der Rechte und den Knopf **Rechte**. Er öffnet die Seite „Rechte der Rolle …“ unter `/application-role/{Id}/rights`. Oben stehen die Konten mit dieser Rolle, darunter die 19 Rechte in sieben Gruppen.

- Ein Haken vergibt ein Recht, ein entfernter Haken entzieht es.
- Korrigieren, Löschen, Dateien, PDF, Einsatz und Pflegen brauchen das Leserecht ihres Bereichs. Der Haken setzt es mit und sperrt es mit dem Hinweis „Wird für „…“ gebraucht.“, solange es gebraucht wird.
- „Sammeltouren pflegen“ geht nur mit dem Umfang „Alle Touren“.
- Rechts fasst „Was Konten mit dieser Rolle können“ zusammen, was erlaubt und was gesperrt ist. Eine Rolle ohne Recht zeigt „Noch kein Fachrecht. Konten sehen nur ihr Profil.“

**Speichern** speichert die ganze Auswahl und führt zur Rollenliste mit der Meldung, zum Beispiel „Rechte gespeichert: Annahme, 5 Rechte.“ **Abbrechen** verwirft alle nicht gespeicherten Haken. Lehnt der Server ab, steht seine Meldung oben, die Haken bleiben, und nichts ist gespeichert. Neue Rollen haben kein Recht.

### Regeln der Verwaltung

Konten, Rollen, Rechte und Tourzuordnungen ändert nur, wer „Benutzer, Rollen und Rechte verwalten“ hat. Jede Änderung wird ganz oder gar nicht gespeichert, auf den Seiten wie an den Identity-Adressen. Eine Ablehnung nennt ihren Grund:

| Regel | Meldung |
| --- | --- |
| Ohne Verwaltungsrecht | Ihrem Konto fehlt das Recht „Benutzer, Rollen und Rechte verwalten“. |
| Rollen, Touren, E-Mail, Passwort oder Löschen des eigenen Kontos in der Benutzerverwaltung | Ihr eigenes Konto ändert ein anderes Konto mit Verwaltungsrecht. |
| Ein Konto bekäme ein Recht oder eine Tour, die die handelnde Person selbst nicht erreicht | Sie können nur Rechte vergeben, die Sie selbst haben: … |
| Passwort, E-Mail oder Löschen eines Kontos mit Rechten, die die handelnde Person nicht hat | Passwort, E-Mail und Löschen eines fremden Kontos gehen nur, wenn Sie jedes seiner Rechte selbst haben. |
| Passwort oder E-Mail eines anderen Kontos mit Verwaltungsrecht | Passwort und E-Mail eines Kontos mit Verwaltungsrecht ändert nur die Person selbst oder „Passwort vergessen“. |
| Danach hätte kein nutzbares Konto mehr das Verwaltungsrecht | Danach hätte kein nutzbares Konto mehr das Recht „Benutzer, Rollen und Rechte verwalten“. Nichts wurde gespeichert. |

Nutzbar ist ein Konto mit bestätigter E-Mail und Passwort, ohne laufende Sperre und nicht „SuperUser“. Das eingebaute Konto „SuperUser“ hat nie ein Fachrecht, auch mit Rolle. Es behält seinen Anmeldenamen „SuperUser“, auch wenn seine E-Mail geändert wird. Auch das Anlegen einer Rolle prüft das Verwaltungsrecht zusammen mit dem Speichern. Das eigene Passwort ändert jede Person im Profil. Entziehen geht ohne Grenze.

Die Identity-Adresse `odata/Identity/ApplicationUsers` liefert das eigene Konto jedem Konto, nur mit Id, UserName, Email, EmailConfirmed und den Rollen mit Id und Name. Fremde Konten und die Liste liest nur die Verwaltung, dazu je Konto die Sperre (LockoutEnd) und die Sammeltouren. Andere Felder oder Erweiterungen in `$select` oder `$expand` antworten 400. Die Rollenliste `odata/Identity/ApplicationRoles` liefert je Rolle nur Id und Name. Beide Listen unterstützen $orderby für die sichtbaren Einzelwerte sowie $skip und $top. Beim Anlegen liefert die Antwort die Adresse des neuen Eintrags im Location-Header. Rollen können eine eigene freie ID mitbringen. Der Anmeldestatus `Account/CurrentUser` nennt Name, Konto-Id und Rollen, aber nicht den Sicherheitsstempel der Anmeldung.

### Einschalten beim Start

Rollenrechte schaltet die App einmal beim Start ein. Bis dahin sieht und bearbeitet jedes angemeldete Konto alles, wie bisher, nur ohne Rechteseite. Dafür trägt der Betrieb in der Konfiguration des Containers vier Werte ein und startet die App neu:

| Wert | Bedeutung |
| --- | --- |
| `Rechte__Verwaltungskonto` | Die E-Mail eines nutzbaren Kontos mit der Orga-Rolle. Es behält das Verwaltungsrecht. |
| `Rechte__Rollen__Orga` | Die Rolle für die Vorlage Orga: alle 19 Rechte mit „Alle Touren“. |
| `Rechte__Rollen__Annahme` | Die Rolle für die Vorlage Annahme: Abholungen erfassen, suchen und lesen, korrigieren. |
| `Rechte__Rollen__Tourteam` | Die Rolle für die Vorlage Tourteam: Sammeltouren lesen, Abholstatus im Einsatz ändern und Tour als PDF ausdrucken mit „Zugeordnete Touren“. |

Gibt es eine eingetragene Rolle noch nicht, legt die App sie ohne Konten an. Andere Rollen bekommen kein Recht. Konten, Passwörter und Rollenzuordnungen bleiben unverändert. Das Log zeigt dann zum Beispiel „Rollenrechte eingeschaltet: Orga 19 Rechte, Annahme 3 Rechte, Tourteam 3 Rechte.“

Fehlt etwas, schreibt die App nichts und nennt alle Gründe im Log und als Hinweis auf der Rollenseite, zum Beispiel „Rollenrechte sind nicht eingeschaltet: Für die Vorlage Annahme ist keine Rolle eingetragen.“ Gründe sind: kein Verwaltungskonto eingetragen, das Konto gibt es nicht, es ist „SuperUser“, es hat keine bestätigte E-Mail, kein Passwort oder eine laufende Sperre, es hat die Orga-Rolle nicht, für eine Vorlage ist keine Rolle eingetragen, eine Rolle steht bei mehreren Vorlagen. Nach der Korrektur genügt ein Neustart.

Eingeschaltet ist, sobald ein Rollenrecht gespeichert ist. Danach wirken die vier Werte nicht mehr; ein weiterer Start meldet „Rollenrechte sind schon eingeschaltet. Nichts wurde geändert.“ Die Entwickleranmeldung „admin“ hat nur in der Entwicklungsumgebung alle Rechte. Auch für sie gilt Regel 5: Sie kann nicht das letzte Verwaltungsrecht eines nutzbaren Kontos entziehen, auch nicht, wenn es das letzte gespeicherte Rollenrecht ist.

### Was die Rechte auf den Fachseiten bewirken

Nach dem Einschalten zeigen die Seiten nur Knöpfe, Formate und Abschnitte, für die das Konto ein Recht hat. Geschützt wird aber im Server: Jede Aktion des Fachdienstes prüft ihr Recht selbst, bevor sie liest oder schreibt. Fehlt es, ändert sich nichts in der Datenbank.

- **Abholungen.** „Bearbeiten“ braucht „Abholungen korrigieren“, „Löschen“ braucht „Abholungen löschen“, die Exportknöpfe brauchen „Abholungen als Datei ausgeben“. Jede Suche liest die Abholungen neu beim Server. Fehlt das Leserecht inzwischen, zeigt die offene Seite „Kein Zugriff. Ihrem Konto fehlt das Recht „Abholungen suchen und lesen“. Bitte wenden Sie sich an die Orga.“ und keine Zeile.
- **Abholung erfassen ohne Leserecht.** „Speichern“ wirkt dann wie „Speichern & neu“: Das Formular bleibt offen und meldet die gespeicherte Abholung, zum Beispiel „Abholung gespeichert: Clara Ceder, Ahornweg 7. Sie steht auf Tour Nord.“ Den Link zur Tour gibt es nur mit „Sammeltouren lesen“ für diese Tour, den Link zu den Straßen nur mit „Straßen pflegen“. Die Auswahllisten der Erfassung liefern nur Id und Name der Annahmestellen und Name, Ort, Hausnummernbereich und Tour der Straßen.
- **Start.** Tourkarten brauchen „Sammeltouren lesen“, „Zu klären“ braucht „Straßen lesen und ausgeben“, die Bäume je Tag und Annahmestelle und **Zuletzt erfasst** brauchen „Abholungen suchen und lesen“, „Einnahmen“ und „Spenden“ brauchen „Einnahmen und Spenden sehen“. Mit dem Geldrecht allein liefert der Fachdienst nur die Summen der Beträge und Bäume je Tag, keine einzelne Abholung, keine Namen, Adressen oder Kontakte. „Mehr“ zeigt nur Einträge mit Recht.
- **Sammlung.** Mit „Zugeordnete Touren“ zeigen Start und Tourliste nur die zugeordneten Touren. Das Tourdetail zeigt dann Kopf, Adresse, Name, Bäume, Kommentar und Telefon, aber keine E-Mail. Eine andere Tour zeigt „Kein Zugriff. Diese Tour ist Ihrem Konto nicht zugeordnet. Bitte wenden Sie sich an die Orga.“ und keine Abholung. „Team bearbeiten“ und „Neue Sammeltour“ brauchen „Sammeltouren pflegen“, „Korrigieren“ braucht „Abholungen korrigieren“. **Exportieren** im Tourdetail erscheint nur, wenn „Tour als PDF ausdrucken“ oder „Sammellisten als Datei ausgeben“ diese Tour erreicht; mit dem Umfang „Zugeordnete Touren“ also nur bei zugeordneten Touren. Die Suche im Tourdetail liest die Tour neu und prüft dabei das Recht; in der Tourliste tun das Suchen, Blättern und die Seitenlänge.
- **Ausgabe einer Tour.** Der Dialog bietet nur erlaubte Formate an: PDF mit „Tour als PDF ausdrucken“, CSV und Excel mit „Sammellisten als Datei ausgeben“. Vorschau und Datei haben dieselben Felder. Das PDF enthält Kopf, Adresse, Name, Bäume, Kommentar und die Summe der Bäume, kein Telefon und keine E-Mail. CSV und Excel einer Tour enthalten Id, Address, Customer, TreeCount, Comment, Phone und Mail, beim Umfang „Zugeordnete Touren“ ohne Mail. Den Betrag enthält keine Tourausgabe.
- **Zettelverteilung.** Anlegen, Bearbeiten und Löschen von Zetteltouren gibt es nur mit „Zettelverteilung pflegen“. Die Straßen einer Zetteltour gibt es als CSV und Excel nur mit „Straßen lesen und ausgeben“, bearbeiten lassen sie sich nur mit „Straßen pflegen“; das PDF der Zetteltour hat jedes Konto mit „Zettelverteilung lesen und ausgeben“. Das Detail einer Zetteltour zeigt nur deren Straßen mit Zettelzahl, auch für ein Konto, das zusätzlich Abholungen erfasst. Liste und Detail prüfen vor dem Öffnen des Exportdialogs das Leserecht erneut. Fehlt es inzwischen, verschwindet der Inhalt und die Seite zeigt „Kein Zugriff.“ Auch jeder Formatwechsel im offenen Exportdialog prüft die Rechte und liest die Zeilen neu: Fehlt für CSV oder Excel des Tourdetails inzwischen „Straßen lesen und ausgeben“, zeigt der Dialog nur „Kein Zugriff. …“, ohne Vorschau und ohne Link. Mit „Zettelverteilung lesen und ausgeben“ allein liefern Tourdetail und PDF zu jeder Straße nur Name, Ort, Ortsteil, Hausnummern und Zettelzahl, ohne die Sammeltour und ihr Team. Jeder Download prüft die Rechte erneut.
- **Tourauswahl.** Die Auswahl der Sammeltour in „Straße anlegen“ und „Straße bearbeiten“ und der Tourfilter der Abholungsliste bieten mit „Straßen pflegen“ beziehungsweise „Abholungen suchen und lesen“ immer alle Touren mit ihrem Namen an. Hat das Konto zusätzlich eine Rolle mit „Zugeordnete Touren“, etwa Tourteam, bleibt die Auswahl vollständig; eine Straße auf einer nicht zugeordneten Tour lässt sich weiter dort speichern. Tourliste, Tourdetail, Vorschau und Dateien bleiben auf den Umfang der Sammlungsrechte begrenzt.
- **Annahmestellen.** Jede Eingabe in **Auswahl exportieren** (Enthält, Sortieren nach, Reihenfolge) liest Rechte und Annahmestellen neu; erst danach übernimmt die Seite Trefferzahl, Hinweis und Exportlinks. Fehlt „Annahmestellen lesen und ausgeben“ inzwischen, zeigt die offene Seite nur „Kein Zugriff. Ihrem Konto fehlt das Recht „Annahmestellen lesen und ausgeben“. Bitte wenden Sie sich an die Orga.“, ohne Zeilen, Hinweis und Exportlinks.
- **Straßen und Annahmestellen löschen.** Hängen Abholungen daran, löscht das Löschen sie mit und braucht deshalb zusätzlich „Abholungen löschen“. Fehlt es, zeigt der Dialog ohne Namen nur zum Beispiel „Diese Straße hat 1 Abholung. Zum Löschen fehlt Ihnen das Recht „Abholungen löschen“. Nichts wurde gelöscht.“ und **Schließen**. Anlegen, Bearbeiten und Löschen sind nur mit dem Pflegerecht des Bereichs sichtbar.

### Dateien, Berichte und Uploads

Jede Dateiadresse unter `/export` verlangt eine Anmeldung, auch vor dem Einschalten; ohne Anmeldung antwortet sie 401. Nach dem Einschalten braucht jede Datei ihr Recht; ohne Recht antwortet sie 403 ohne Datei, auch mit Dateinamen oder Abfrageparametern:

| Adresse | Recht |
| --- | --- |
| `/export/registrations/…` | Abholungen als Datei ausgeben |
| `/export/collectiontours/csv`, `…/excel` | Sammellisten als Datei ausgeben, nur Touren im Umfang |
| `/export/collectiontours/{Tour}/registrations/csv`, `…/excel` | Sammellisten als Datei ausgeben, nur für eine Tour im Umfang |
| `/export/collectiontours/{Tour}/registrations/pdf` | Tour als PDF ausdrucken, nur für eine Tour im Umfang |
| `/export/distributiontours/…` | Zettelverteilung lesen und ausgeben |
| `/export/streets/…` | Straßen lesen und ausgeben |
| `/export/registrationpoints/…` | Annahmestellen lesen und ausgeben |

Abfrageparameter erweitern nie Umfang oder Spalten. Ein Filter, eine Sortierung, eine Auswahl (`$select`) oder eine Erweiterung (`$expand`) auf ein Feld, das die Ausgabe für das Konto nicht enthält, antwortet an jeder Dateiadresse 400 ohne Datei; beim PDF einer Tour etwa ein Filter auf `Mail`, `Phone` oder `Donation`, beim PDF einer Zetteltour alles außer Ort, Name und Zettelzahl der Straßen. Filter und Sortierung der Listen dürfen über die Straße und Annahmestelle einer Abholung und über die Touren einer Straße gehen, aber nur auf deren Namen, wie die Liste sie zeigt: `Street.Name` und `RegistrationPoint.Name` bei Abholungen, `CollectionTour.Name` und `DistributionTour.Name` bei Straßen. Ein Filter wird wie in den Tabellen der App als Ausdruck mit Parameter geschrieben, zum Beispiel `$filter=x => x.Street.Name == "Ahornweg"` oder `$filter=x => x.CollectionTour.Name.Contains("Nord")`, eine Sortierung als Pfad, zum Beispiel `$orderby=RegistrationPoint.Name`. Ein anderes Feld dort, etwa `x.Street.CreatedBy`, antwortet 400; ebenso die OData-Schreibweise mit Schrägstrich und `eq` (`Street/Name eq 'Ahornweg'`), die die Dateiadressen nicht auswerten. `$skip` und `$top` der Tourliste gelten erst nach der Begrenzung auf die Touren im Umfang. Die technischen Adressen `/__ssrsreport`, `/ssrsproxy/…` und `/upload/…` nutzt die Oberfläche nicht. Sie brauchen „Benutzer, Rollen und Rechte verwalten“ und antworten vor dem Einschalten und nach einem Abbruch jedem Konto 403.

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
- Er rendert die echten Komponenten serverseitig: den gemeinsamen Rahmen mit den Seiten *Abholung erfassen*, *Abholungen* und *Mehr*, die Seite *Straßen* mit dem Dialog *Neue Straße* und der Seite zum Bearbeiten einer Straße, die Touransicht der Sammlung, die Seiten der Annahmestellen (Liste, *Neue Annahmestelle* und Bearbeiten), die Seiten der Zettelverteilung (Tourliste, *Neue Zetteltour*, Bearbeiten, Tourdetail und Exportdialog) und die Seiten für Benutzer und Rollen. Gespeichert wird über die echte EF-Core-Speicherung. Ersetzt sind die Browserdienste, also JavaScript-Interop und Navigation. Die HTTP-Prüfung der Tourdownloads verwendet die echten Controller und die Cookie-Authentifizierung in der ASP.NET-Core-Anfragepipeline.
- Für Benutzer und Rollen startet der Lauf zusätzlich die App selbst im selben Prozess, an der Loopback-Adresse mit freiem Port und auf der SQLite-Datei des Abschnitts. Die Seiten sprechen wie im Betrieb über den `SecurityService` mit den Identity-Endpunkten der App. Der Testbestand hat die Konten orga@beispiel.de (Rolle Orga), annahme@beispiel.de (Rolle Annahme), team-nord@beispiel.de und team-sued@beispiel.de; ihre Passwörter erzeugt jeder Lauf neu. An- und Abmelden prüft der Test über den Anmeldeweg der App (`Account/Login`).
- Statt echtem E-Mail-Versand hat der Lauf ein Test-Postfach: einen kleinen Empfänger an der Loopback-Adresse, der Nachrichten nur sammelt. Die Mail-Einstellungen (`Smtp`) jedes Stores zeigen darauf. Zu Beginn sendet der Test eine Probenachricht mit denselben Einstellungen und demselben Client wie die App und findet sie im Test-Postfach. Am Ende prüft er, dass kein Ablauf der Abholungen, der Sammlung, der Annahmestellen, der Zettelverteilung und der Benutzer- und Rollenverwaltung eine E-Mail ausgelöst hat. Die Prüfungen zu Anmeldung und Profil haben je Abschnitt ein eigenes Test-Postfach, siehe unten.
- Der Lauf stellt die Kultur des Rechners auf die invariante Kultur. Betrag, Datum und Sortierung müssen also aus der App selbst deutsch sein.
- Jede Prüfung steht als `PASS` oder `FAIL` mit ihrer ID in der Ausgabe. Am Anfang steht die verwendete Version von Radzen.Blazor, am Ende die Zahl der Prüfungen je ID, getrennt nach den acht Suiten „P1 und Pilot“, „P2“, „P3“, „P4“, „P6“, „P5“ „P36“ und „#41“. Exitcode `0` heißt alles grün, `1` heißt mindestens eine Abweichung, eine ID ohne Prüfung oder eine Prüfung mit unbekannter ID.

**Acht Suiten, getrennte IDs.** Die Spezifikationen zählen die Beispiele je Paket von E1 an. Damit ein Beispiel aus einem anderen Paket nie als Nachweis für Issue #36 gilt, tragen die Beispiele der Pakete P1, P2, P3, P4, P5 und P6 im Test ihr Paketkennzeichen: `P1-E1` bis `P1-E7`, `P2-E1` bis `P2-E12`, `P3-E6`, `P4-E1` bis `P4-E11`, `P5-E1` bis `P5-E9` und `P6-E1` bis `P6-E6`; die Kriterien des Pilots aus Issue #9 heißen `Pilot-AC1` bis `Pilot-AC3`. Die bloßen IDs `AC1` bis `AC6` und `E1` bis `E12` gehören allein den Prüfungen der Rollenrechte (Issue #36). Jede Suite hat ihre eigene Pflichtliste.

### Beispiele des Pakets P1

Die Beispiele des Pakets P1 tragen im Lauf das Kennzeichen `P1-`. Bis Issue #21 liefen sie als E1 bis E7. Die Beispiele des Pakets P6 heißen P6-E1 bis P6-E6 (siehe [Benutzer und Rollen im Test](#benutzer-und-rollen-im-test)), die des Pakets P5 P5-E1 bis P5-E9 (siehe [Anmeldung und Profil, Paket P5](#anmeldung-und-profil-paket-p5)); die bloßen IDs AC1 bis AC6 und E1 bis E12 gehören Issue #36 (siehe [Rollenrechte im Test](#rollenrechte-im-test)).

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
| P1-K1 | Menü links mit beiden Gruppen und Menü unten mit Start, Abholungen, Touren und Mehr; alle Einträge führen auf die heutigen Seiten. „Abholung erfassen“ steht im Rahmen jeder Seite. Der aktive Eintrag ist gekennzeichnet, auch auf Unterseiten. Jede Unterseite der App zeigt den Rückweg zu ihrer Übersicht, auch die Seiten zum Anlegen und Bearbeiten. Das Konto-Menü erscheint nur angemeldet; „Mehr“ enthält alle sechs Ziele und Abmelden. Jede Seite außer Anmeldung, Registrierung, „Passwort vergessen“ und `/unauthorized` verlangt die Anmeldung. Der Themenschalter und das Themen-Cookie sind entfallen. |
| P1-K2 | Alle sieben Pflichtfeldmeldungen an einem Formular, in dem auch die vorbelegten Felder ausdrücklich geleert sind, die Meldungen für Eingaben, die keine Zahl sind, Betrag `12,50` als 12,5, Tab-Reihenfolge ohne feste Positionen, Strg+Enter ohne Ausnahme für bestimmte Felder, Fokus im ersten fehlerhaften Feld. Zweimal „Speichern“ ergibt einen Datensatz. Lehnt die Datenbank ab, bleiben Seite und Eingaben stehen. **Vorbelegung** (`Capture.PrefillOnOpen`): Beim Öffnen stehen Anzahl Bäume auf 1 und Betrag auf 3; Name, Straße, Hausnummer, Zusatz, Telefon, E-Mail und Kommentar sind leer. Sind beide vorbelegten Felder geleert, stehen über **Speichern**, **Speichern & neu** und **Strg+Enter** jeweils „Bitte Anzahl der Bäume angeben.“ und „Bitte Betrag angeben.“ am Feld, die übrigen Eingaben bleiben, und es entsteht keine Abholung. **Unberührter Betrag und Strg+Enter im Erfolgsfall** (`Capture.CtrlEnterSavesWithUntouchedAmount`): In einer gültigen Erfassung wird nur die Anzahl auf 4 geändert, der Betrag bleibt auf 3 stehen. Strg+Enter ist die erste Speicheraktion: Die Datenbank enthält genau eine neue Abholung mit 4 Bäumen und Betrag 3, die Seite wechselt zur Liste mit Meldung und markierter Zeile, und es öffnet sich kein Folgeformular. Das Formularmodell liefert für das neue Formular und für das Folgeformular dieselben Startwerte 1 und 3. |
| P1-K3 | Tour unter der Straße, Meldung mit Tour oder Warnung, Wechsel zur Liste nur mit der ID in der Adresse, „In dieser Sitzung erfasst“ mit höchstens fünf Einträgen. Wird die Straße bei offenem Formular an anderer Stelle einer Tour zugeordnet, nennt die Meldung die Tour. |
| P1-K4 | Suche über alle vier Felder, kombinierte Filter, „Ohne Tour“, die drei Sortierungen samt Gleichstand, Trefferzahl und beide Leerzustände, einmal an der Auswahlregel direkt und einmal an der gerenderten Liste. Dort zeigt ein Bestand mit zwei Annahmestellen, dass die Suche über den Kommentar trifft, dass Suche, Tour und Annahmestelle zusammen weniger zeigen als jeder Filter allein und dass die Hausnummern 3, 7b und 12 einer Straße in dieser Reihenfolge stehen. Suchtext mit Anführungszeichen, Klammern und „or“ ergibt den Leerzustand. „Bearbeiten“ und „Löschen“ mit eindeutigem Namen je Zeile; nach dem Dialog bleiben Suche und Sortierung, auch wenn die korrigierte Abholung aus den Treffern fällt. Löschen direkt aus der frisch geöffneten Liste, ohne vorherigen Dialog, entfernt die Abholung und zeigt danach keine Fehlermeldung. Die Exportaktion nennt ihren Umfang und ruft die bisherigen Adressen ohne Suchparameter auf. |
| P1-K8 | Jedes Eingabefeld hat eine verknüpfte Beschriftung, die Fehlerliste meldet sich als Alarm, die Statusausgabe als Status. Das Stylesheet enthält den Fokusrahmen, mindestens 44 Pixel für alle verwendeten Schaltflächen samt den Textschaltflächen der Fehlerliste und „Suche zurücksetzen“, die Kartenansicht, die Speicherleiste über der unteren Navigation und den Abstand für die Navigation am Smartphone. Nach „Bearbeiten“ geht der Fokus zurück auf die Zeile oder, wenn sie aus den Treffern gefallen ist, auf die Überschrift der Liste. Die 20 Spalten des Exports der Abholungen sind unverändert. Die Testkonfiguration hat ein Test-Postfach statt echtem E-Mail-Versand. |

### Benutzer und Rollen im Test

Jeder Abschnitt hat einen frischen Bestand mit den vier Konten und den Rollen Orga und Annahme. Listen und Zähler liest der Test nach dem Speichern aus einer neu geöffneten Seite, nicht aus dem Formular. Die Beispiele E1 bis E6 des Pakets P6 laufen im Test und im Nachweis als **P6-E1** bis **P6-E6**. Der Lauf prüft am Ende, dass unter P6-E1 bis P6-E6 und P6-K1 bis P6-K4 nur Fälle dieses Pakets laufen. Diese Abschnitte laufen ohne eingetragene Konfiguration, Rollenrechte sind dort also nicht eingeschaltet.

| ID | Was der Test prüft |
| --- | --- |
| P6-E1 | Mit den Rollen Orga und Annahme legt die Orga team-west@beispiel.de mit Rolle „Orga“ und Passwort an: Die Statusausgabe zeigt „Benutzer gespeichert: team-west@beispiel.de (Orga).“, und die Benutzerliste zeigt das Konto mit der Rolle „Orga“. |
| P6-E2 | annahme@beispiel.de über **Bearbeiten** öffnen, Haken bei „Annahme“ weg, bei „Orga“ setzen, speichern: Die Statusausgabe zeigt „Benutzer gespeichert: annahme@beispiel.de (Orga).“, die Benutzerliste zeigt bei ihm nur „Orga“, die Rollenliste zählt bei „Annahme“ 0 Benutzer. |
| P6-E3 | Bei team-sued@beispiel.de **Löschen** und bestätigen: Die Rückfrage nennt das Konto, danach fehlt es in der Liste, und die Anmeldung damit scheitert. |
| P6-E4 | Unter „Neue Rolle“ den Namen „Fahrer“ eingeben und **Rolle anlegen**: Die Statusausgabe zeigt „Rolle angelegt: Fahrer.“, die Rollenliste zeigt Orga, Annahme und Fahrer, „Fahrer“ genau einmal und mit 0 Benutzern, und im Benutzerformular ist „Fahrer“ wählbar. |
| P6-E5 | Noch einmal „Fahrer“: Am Feld steht „Diese Rolle gibt es schon.“, der Name bleibt im Feld, die Rollenliste zeigt „Fahrer“ weiter genau einmal. Dasselbe gilt für „fahrer“, „ Fahrer “ und „FAHRER“. |
| P6-E6 | Bei der Rolle „Annahme“, die nur annahme@beispiel.de hat, **Löschen** und bestätigen: Die Rückfrage lautet wörtlich wie in der Tabelle oben, danach zeigt die Rollenliste nur „Orga“, die Benutzerliste bei annahme@beispiel.de „keine“, und das Konto meldet sich weiter an. |
| P6-K1 | Aufbau von Liste und Formular nach dem Entwurf. Jede Meldung des Formulars einmal, darunter ein zu schwaches Passwort und eine schon vergebene E-Mail, die der Server ablehnt: Meldung am Feld, Fehlerliste, Fokus, E-Mail und Rollenhaken bleiben, nichts gespeichert. E-Mail ändern: Der Anmeldename folgt, das Konto bleibt bestätigt, die Anmeldung gelingt mit der neuen Adresse und scheitert mit der alten. Das Konto „SuperUser“ bleibt mit unveränderter Kennung speicherbar. Ein beim Bearbeiten gesetztes Passwort gilt, ein leeres Feld lässt das Passwort. Rückfrage: Abbrechen und Esc ohne Änderung mit Fokus zurück auf „Löschen“; danach zeigt die neu geöffnete Benutzerliste das Konto weiter mit seiner Rolle und alle Konten wie vorher, und die Anmeldung mit dem bisherigen Passwort gelingt. Ein inzwischen gelöschtes Konto ergibt eine Fehlermeldung. Unbekannte Id, Meldung „ohne Rolle“, Leerzustand der Rollen. |
| P6-K2 | Hinweis der Rollenseite mit seinem Text (seit Issue #36: „Rollenrechte sind nicht eingeschaltet: …“, solange sie nicht eingeschaltet sind). Leerer Name. Anlegen über die eigene Seite. Rollenliste nach Namen mit den tatsächlichen Zuordnungen. Rückfrage ohne Konto, mit einem und mit zwei Konten, Abbrechen und Esc, eine inzwischen gelöschte Rolle. Rollen mit den Namen `<b>Fahrer</b>` und „Müller & Söhne“ erscheinen in Liste, Statusausgabe, Checkbox und Rückfrage wörtlich als Text. Leerzustand „Noch keine Rollen“. |
| P6-K3 | Ohne Anmeldung weist jeder Identity-Endpunkt für Benutzer und Rollen ab, lesend wie schreibend, und der Bestand bleibt. Ein angemeldetes Konto ohne Rolle und eines mit Rolle sind an den Endpunkten gleich zugelassen: Benutzer und Rollen lesen, Rolle anlegen und löschen, Konto anlegen, ändern und löschen. **Seitenaufrufe über den Router der App** (`Access.Pages`): Als Gast leitet jede der fünf Verwaltungsadressen zur Anmeldeseite und liefert weder Seite noch Konto noch Rolle. Ein angemeldetes Konto ohne Rolle und eines mit Rolle bekommen dieselben fünf Seiten mit denselben Inhalten: Benutzerliste mit allen Konten, beide Benutzerformulare mit den Rollenhaken, Rollenliste und „Neue Rolle“. **Kontoänderungen mit beiden Konten** (`Access.Changes`): Jedes der beiden legt über die Seiten der Verwaltung eine Rolle und einen Benutzer mit Rolle an, ändert dessen Rollen und Passwort und löscht beide wieder, mit denselben Meldungen und demselben Ergebnis im Bestand und bei der Anmeldung. Seiten und Endpunkte behalten Adressen und Schutzattribut, ohne Rollenprüfung. Die Seiten arbeiten über den `SecurityService`. Keine neue Migration. Lehnt der Identity-Speicher einen Schritt ab, bleibt nichts halb gespeichert: weder Rollen noch Passwort beim Bearbeiten, kein Konto beim Anlegen. |
| P6-K4 | Die vier Seiten in der Prüfung der Schaltflächen-Klassen (mindestens 44 Pixel) und des tabindex. Jedes Feld und jede Checkbox hat eine verknüpfte Beschriftung, die Checkboxen stehen in der Gruppe „Rollen“, ihre Zeile ist mindestens 44 Pixel hoch. Beide Listen sind Tabellen mit Überschriftzeile, unsichtbarer Beschriftung und `data-label`; die Zahl der Benutzer steht in einer Zahlenspalte. Die Formulare nutzen die klebende Speicherleiste. Kein Datengitter, kein Zeilenklick, kein Doppelklick. Kein Ablauf löst eine E-Mail aus. |

### Rollenrechte im Test

Die Abschnitte von Issue #36 starten die App wie die Abschnitte von P6 im selben Prozess. Zum Einschalten ruft der Test den Übergang der App mit Verwaltungskonto orga@beispiel.de und den Rollen Orga, Annahme und Tourteam auf. E6 bis E8 starten die App selbst auf einer vorher angelegten Datenbank, mit den vier Konfigurationswerten als Startargumenten und erneut auf derselben Datei, und lesen dabei das Log mit.

| ID | Was der Test prüft |
| --- | --- |
| AC1 | Rollenliste mit Benutzer- und Rechtezahl und **Rechte**; Rechteseite mit allen 19 Rechten in sieben Gruppen, Bezeichnung, Wirkung und Kennung; mitgesetzte und gesperrte Leserechte; Umfang der Sammlungsrechte; Zusammenfassung; neue Rolle ohne Recht; Gruppe „Sammeltouren“ im Benutzerformular, ohne verwaiste Zuordnung nach dem Löschen einer Tour; dieselbe leere Tour wirkt vor ihrer Löschung über den Fachdienst und danach weder im Entscheider noch im Formular noch in der Kontoantwort. |
| AC2 | Ein über zwei Rollen vergebenes Verwaltungsrecht: Nach dem ersten Entzug liefert die Benutzerliste mit demselben Cookie weiter Daten, nach dem letzten 403. Der Entzug einer Rolle wirkt ebenso bei der nächsten Anfrage. Dazu die Zeilen der Tabelle „Entzug wirkt ab der nächsten Fachaktion“ in derselben gerenderten Seite und mit demselben Cookie: Suche in der offenen Abholungsliste, in der offenen Sammeltourenliste nach Entzug einer Tourzuordnung und des Leserechts, Blättern und größere Seitenlänge dort, Filter in der offenen Straßenliste und im offenen Tourdetail, Datei- und Seitenaufruf per HTTP, neues Löschrecht ab dem nächsten Laden. Die Exportauswahl der offenen Annahmestellenliste mit zwei Rollen, die das Leserecht gewähren: nach dem ersten Entzug weiter Treffer, nach dem letzten für Text, Sortierung und Reihenfolge nur die Zugriffsmeldung, auch im Zwischenrender keine neue Trefferzahl, CSV und Excel mit demselben Cookie 403. Der offene Exportdialog einer Zetteltour nach Entzug des Straßenrechts: Der Wechsel von PDF auf CSV oder Excel zeigt nur die Zugriffsmeldung ohne Vorschau, Bearbeiter und Link, auch im Zwischenrender keine Tabelle, die Straßendatei mit demselben Cookie 403. Die Tourauswahl von Straßenpflege und Abholungsfilter vor und nach einer zusätzlichen Rolle Tourteam nur für Tour Nord mit Tour Nord und Tour Süd, während Tourliste, Detail, PDF und Dateien beim Umfang des Tourteams bleiben. |
| AC3 | Ohne Anmeldung antwortet jede Dateiadresse unter `/export` samt Dateinamen- und Parametervarianten 401 ohne Datei. Berichte und Uploads antworten einem Konto ohne Verwaltungsrecht 403, mit Verwaltungsrecht gehen sie weiter. Das Inventar des Entwurfs (`ROUTES` und `SERVICE` in `openspec/changes/issue-32-rechte-je-rolle/mockup.html`) gegen den Quelltext: jede öffentliche Methode des Fachdienstes steht darin und weist ein Konto ohne Recht ab, lässt aber jedes ihrer Rechte zu; jede Seite verlangt ihr Recht; jede Dateiadresse samt Varianten antwortet ohne ihr Recht 403 ohne Datei und mit ihrem Recht mit der Datei; Parameter auf nicht enthaltene Felder 400, auch `$select` und `$expand` und beim PDF einer Zetteltour, während die Abfragen der Seiten gültig bleiben; Vorschau gleich Datei bei Leserecht für alle und Dateirecht für zugeordnete Touren, auch mit `$top`, und die Zugriffsmeldung im neu geöffneten Exportdialog nach dem Entzug; Zetteltouren ohne Schreibaktionen und ohne Straßendateien für ein Konto, das sie nur liest; Tourdetail, Ausdruck und Straßen des Fachdienstes mit dem Zettelrecht allein nur mit den Feldern der Zettelverteilung, ohne verknüpfte Sammeltour samt Team und ohne Bearbeiter; Start mit „Zuletzt erfasst“ und mit dem Geldrecht allein ohne Daten einzelner Abholungen; Entwickleranmeldung vor dem Einschalten ohne technische Adressen; Auswahllisten nur mit den Feldern des Formulars; Löschen mit Abholungen ohne „Abholungen löschen“ abgewiesen, Bestand unverändert; Korrektur einer vorhandenen Abholung als Annahme in einer frischen Sitzung mit Rückgabe, Dialogschluss, Liste und Bestand. |
| AC4 | Vor dem Einschalten: Hinweis der Rollenseite, keine Rechteseite, kein Speichern von Rollenrechten, Technikadressen 403. Jeder Abbruchgrund des Übergangs einzeln und zusammen mit Log und unverändertem Bestand. Die Regeln 1 bis 5 an beiden Schreibweisen der Identity-Adressen, Löschen der letzten Verwaltungsrolle über die Adresse und auf der Rollenseite mit ihrer Meldung, Rollenanlage unter der gemeinsamen Sperre, „SuperUser“ ohne Fachrecht auch nach einer Änderung seiner E-Mail und zwei gleichzeitige Entzüge; Regel 5 mit der Entwickleranmeldung, wenn das Verwaltungsrecht das letzte gespeicherte Rollenrecht ist. |
| AC5 | Rechtekatalog und Profilaktionen; eigenes Konto mit den festgelegten Feldern in beiden Schreibweisen; fremde Konten, Benutzerliste und Rollenliste nur mit Verwaltungsrecht; andere Felder und Erweiterungen 400; der Anmeldestatus ohne Sicherheitsstempel. |
| AC6 | Startbelegung der drei Vorlagen und je Konto des Testbestands jede Zelle, mit Rollen und Anmeldung mit dem bisherigen Passwort. Zusätzlich jede Zelle über Fachdienst, Startseite und Dateiadressen für orga@beispiel.de, annahme@beispiel.de, team-nord@beispiel.de (Tourteam, Tour Nord), team-sued@beispiel.de (Tourteam ohne Tour) und ein Konto ohne Rolle. Ein „Ja“ zählt nur mit gelungener Fachaktion und ihrem Ergebnis: Erfassen, Korrigieren und Löschen einer Abholung, Anlegen und Löschen von Sammeltour, Zetteltour, Straße und Annahmestelle, Dateien mit Inhalt. |
| E1 bis E12 | Die Beispiele der Spezifikation 32 mit ihren Gegebenheiten, Aktionen und Ergebnissen wörtlich: Rechteseite mit Abbrechen und Speichern (E1), selbst registriertes Konto ohne Fachrecht mit Passwortwechsel über das Profil (E2), Vergabegrenze (E3), eigenes Konto über die Identity-Adresse (E4), letzter Verwaltungszugang (E5), Einschalten (E6), Abbruch und Wiederanlauf (E7), zweiter Start (E8), Entzug einer von zwei Rollen in der offenen Seite (E9), erster und letzter Entzug eines doppelt vergebenen Rechts (E10), Tourteam mit eigener und fremder Tour samt PDF, Vorschau und Parametern (E11), abgewiesenes Löschen einer Straße mit Abholung (E12). |

### Prüfungen des Pilots aus Issue #9

Die Prüfungen des Pilots laufen einzeln weiter, im Lauf und im Nachweis als Pilot-AC1 bis Pilot-AC3. Weil die Erfassung keine Dialogschleife mehr ist, heißen drei davon anders:

| Bisher | Jetzt |
| --- | --- |
| Dialog bleibt offen | Seite bleibt, keine Navigation |
| Kein weiterer Dialog öffnet sich | Kein Dialog öffnet sich |
| Dialog mit Ergebnis geschlossen, Erfolgsmeldung „Anmeldung gespeichert!“ | Wechsel zur Liste, Erfolgsmeldung in der Statusausgabe |

Die Pilotfälle tragen Baumanzahl und Betrag ausdrücklich ein. Sie hängen damit nicht von der Vorbelegung mit 1 Baum und 3 € ab.

| ID | Was der Test prüft |
| --- | --- |
| Pilot-AC3 (Einrichtung) | Beide Straßen, über **Straßen → Neue Straße** mit Sammlungstour angelegt: Der Dialog schließt, und die gespeicherte Straße ist über einen neuen Datenkontext der gewählten Tour zugeordnet. |
| Pilot-AC2 | Vier Fälle: fehlende Straße mit **Speichern**, fehlende Hausnummer mit **Speichern & neu**, fehlende Straße mit **Strg+Enter** und fehlende Hausnummer mit **Strg+Enter**. In jedem Fall: Die deutsche Meldung steht am leeren Feld, und dessen Beschriftung verweist auf dieses Feld. Annahmestelle, Name, Hausnummer oder Straße, Zusatz, Baumanzahl und Betrag bleiben erhalten. Die Seite bleibt stehen, es öffnet sich kein Dialog, und es erscheint kein Speicherfehler. Über einen neuen Datenkontext bleiben die Datenbank und beide Touren leer. |
| Pilot-AC1 | Eine gültige Abholung *Ahornweg 7b* mit zwei Bäumen, über **Speichern** erfasst: kein Fehlerhinweis, die Seite wechselt zur Liste, und die Statusausgabe meldet die Abholung mit ihrer Tour. Nach erneutem Laden gibt es genau eine Abholung. Die Pilot-Tour Nord zeigt genau eine Karte in der Gruppe *Ahornweg* mit der Adresse `Musterstadt \| Ahornweg 7b` und der Anzahl `2`. |
| Pilot-AC3 | Beide Touren werden getrennt über ihre IDs geöffnet. Die ID der gespeicherten Abholung steht genau einmal auf einer Karte der Pilot-Tour Nord. In der Pilot-Tour Süd fehlt sowohl die Abhol-ID als auch die Adresse. Beide Durchläufe beginnen auf einem neuen, leeren Store und erzeugen je eine eigene Abholung. |

### Anmeldung und Profil, Paket P5

Diese Suite arbeitet anders als die Prüfungen der Abholungen, weil Anmeldung, Registrierung und Passwortänderung über HTTP laufen:

- **Testhost.** Je Abschnitt startet der Test einen kleinen Webserver an der Loopback-Adresse mit freiem Port. Er baut den Kontoteil von `Program.cs` nach: die Controller der App samt `AccountController`, ASP.NET Core Identity mit Cookie-Sitzungen und die Kontenschnittstelle, auf einer frischen SQLite-Datei für App und Identity. Seiten liefert er nicht aus.
- **Seiten über den Router.** Jeder Seitenaufruf rendert die App über `Routes.razor`, also mit der echten Anmeldeprüfung und dem Layout der Seite. Der Anmeldezustand kommt wie in der App aus `Account/CurrentUser`, mit den Cookies des Seitenaufrufs.
- **Browser.** Ein Test-Browser hält die Cookies, ruft Adressen des Servers wie `Account/Logout` und die Links aus den E-Mails wirklich ab und folgt den Weiterleitungen. Ein vollständiger Seitenwechsel ist im Test eine neue Sitzung.
- **Test-Postfach.** Jeder Abschnitt hat ein eigenes. Der Abschnitt zum Versandfehler zeigt mit seinen Mail-Einstellungen auf einen Port, an dem niemand annimmt.
- **Testbestand.** Jeder Abschnitt lädt den vollständigen Testbestand des freigegebenen Entwurfs: die Stammdaten wie oben, dazu die Teams von Tour Nord und Tour Süd, Zettel West und Zettel Ost mit ihren Straßen und die vier Abholungen Lea Probe (Ahornweg 3), Jonas Muster (Eichenstraße 12), Karl Test (Birkenallee 21) und Mia Platzhalter (Kastanienweg 5a) mit zusammen 6 Bäumen und 58 Euro. Die Konten sind `orga@beispiel.de` (Rolle Orga), `annahme@beispiel.de` (Rolle Annahme), `team-nord@beispiel.de` und `team-sued@beispiel.de`. Der Test liest die vier Abholungen aus dem Entwurf (`openspec/changes/archive/2026-12-09-issue-14-neugestaltung/mockup.html`) und vergleicht sie mit der Datenbank. Nur die Prüfung der Anmeldung ohne „@“ legt zusätzlich das Konto `testleitung` an. Die Kennwörter sind synthetisch und erfüllen die Passwortregel.

| ID | Was der Test prüft |
| --- | --- |
| P5-E1 | Niemand ist angemeldet, `orga@beispiel.de` ist bestätigt. Der Aufruf der Abholungen zeigt zuerst die Anmeldeseite. Nach der Anmeldung mit dem richtigen Passwort folgt ein vollständiger Seitenwechsel zur Seite der Abholungen, die dann erscheint. |
| P5-E2 | Auf der Anmeldeseite `orga@beispiel.de` mit falschem Passwort und **Anmelden**: Die Seite zeigt „E-Mail oder Passwort stimmt nicht.“, und die E-Mail steht noch im Feld. |
| P5-E3 | Auf „Konto registrieren“ wird `neu@beispiel.de` mit zweimal demselben Passwort registriert: Die Anmeldeseite zeigt „Konto angelegt. Bitte bestätigen Sie es über den Link in der E-Mail, dann können Sie sich anmelden.“, das Test-Postfach enthält genau eine E-Mail an `neu@beispiel.de` mit dem Betreff „Confirm your registration“, und das Konto ist noch nicht bestätigt. |
| P5-E4 | Direkt danach die Anmeldung mit `neu@beispiel.de` und dem gewählten Passwort: Die Anmeldeseite zeigt „Ihr Konto ist noch nicht bestätigt. Bitte öffnen Sie zuerst den Link in der E-Mail.“, die E-Mail steht noch im Feld, und niemand ist angemeldet. |
| P5-E5 | Auf „Passwort vergessen“ `orga@beispiel.de` und **Neues Passwort anfordern**: Die Anmeldeseite zeigt den neutralen Hinweis, das Test-Postfach enthält genau eine E-Mail an `orga@beispiel.de` mit dem Betreff „Confirm your password reset“, und die Anmeldung mit dem bisherigen Passwort gelingt weiter. |
| P5-E6 | **Neues Passwort anfordern** ohne E-Mail: Am Feld steht „Bitte E-Mail angeben.“, und es wird keine E-Mail verschickt. |
| P5-E7 | Im Profil von `orga@beispiel.de` ein neues Passwort mit abweichender Wiederholung und **Passwort ändern**: An „Neues Passwort wiederholen“ steht „Die Passwörter stimmen nicht überein.“, und die Anmeldung gelingt weiter nur mit dem bisherigen Passwort. |
| P5-E8 | Im Profil das richtige bisherige Passwort und zweimal dasselbe neue: Die Statusausgabe zeigt „Passwort geändert.“, und in frischen Sitzungen gelingt die Anmeldung nur mit dem neuen Passwort. |
| P5-E9 | `orga@beispiel.de` ist angemeldet und wählt im Konto-Menü **Abmelden**: Der Aufruf der Abholungen zeigt danach die Anmeldeseite statt der Abholungen. |

| ID | Was der Test prüft |
| --- | --- |
| P5-K1 | P5-E1, P5-E2 und P5-E4, dazu: Das Formular trägt `novalidate` und prüft nur „nicht leer“; ein Konto mit einem Benutzernamen ohne „@“ meldet sich an. Die Rücksprungadresse mit Querystring bleibt nach einem Fehlversuch und nach dem Wechsel zu Registrierung und Passwortanfrage und zurück erhalten und wird nach der Anmeldung genau angesteuert; ein fremdes oder absolutes Ziel wird nicht angesteuert und führt zum Start. Die Rückmeldungen des Controllers und der Bestätigungslinks werden zu den deutschen Anzeigen der Tabelle oben. Ein unbekannter Fehlerwert zeigt die allgemeine Meldung, ein unbekannter Hinweiswert nichts, und ein frei gewählter Text aus der Adresse erscheint nicht auf der Seite. Weder E-Mail noch Passwort stehen in einer Adresse. |
| P5-K2 | P5-E3, P5-E5 und P5-E6, dazu: Die E-Mails der Registrierung und der Passwortanfrage haben den bisherigen Text und Link. Der Link der Registrierung bestätigt das Konto. Der Link der Passwortanfrage löst die E-Mail „New password“ aus; danach gilt das Passwort aus der E-Mail. Eine unbekannte Adresse bekommt denselben neutralen Hinweis, und das Postfach bleibt leer. Vorhandenes Konto, zu einfaches Passwort, E-Mail ohne „@“, abweichende Wiederholung und Versandfehler ergeben die deutsche Meldung; kein Antworttext des Servers steht auf der Seite, die E-Mail bleibt, die Passwortfelder sind leer. Die Passwortregel der Anzeige entspricht den Regeln, die Identity anwendet. |
| P5-K3 | P5-E7, P5-E8 und P5-E9, dazu: Das Profil zeigt E-Mail und Rollen. Falsches bisheriges Passwort und zu einfaches neues Passwort stehen als deutsche Meldung am Feld, das Passwort bleibt unverändert. **Abmelden** unter „Mehr“ und im Profil nutzt denselben Abmeldevorgang wie das Konto-Menü; danach ist niemand angemeldet. |
| P5-K4 | Ohne Anmeldung erreichbar sind der QR-Einstieg `/einsatz`, `/login`, `/application-user/register`, `/forgot-password` und `/unauthorized`. Alle anderen Adressen der App führen ohne Anmeldung über den Router zur Anmeldeseite; angemeldet öffnen sie sich wie bisher. Die Kontenschnittstelle und die Passwortänderung leiten ohne Anmeldung zur Anmeldeseite und tun nichts. Der `AccountController` hat dieselben Aktionen mit demselben Schutz. Die Passwortfelder sind beschriftet, tragen `current-password` beziehungsweise `new-password` und sperren weder Einfügen noch Passwortmanager. Jedes Formular trägt `method="post"`, die Anmeldung zusätzlich die Zieladresse `Account/Login`. Die Browserfunktion der Anmeldung sendet per POST an die eigene App und nutzt weder Browserspeicher noch Protokollausgaben. |
| P5-K5 | Je Seite eine Überschrift erster Ebene, verknüpfte Beschriftungen und Feldmeldungen, Fehlerliste als Alarm, Statusausgabe mit Statusrolle vor dem Inhalt, Fokus im ersten betroffenen Feld, nur native Bedienelemente, kein Doppelklick. Die Karte der Anmeldung trägt die Klasse des Rahmens; Bild, Logo und „Willkommen!“ der alten Anmeldung sind entfallen. Schaltflächen und die Links „Passwort vergessen?“, „Konto registrieren“ und „Zur Anmeldung“ sind mindestens 44 Pixel hoch; die Karte passt sich schmalen Flächen an. Die Suite läuft auf einer frischen SQLite-Datenbank mit dem vollständigen Testbestand des Entwurfs (vier Abholungen, 6 Bäume, 58 Euro, vier Konten) und einem eigenen Test-Postfach. |

Der Pilot prüft zu P5-K1 und P5-K4 auch den Formularversand vor Aufbau der interaktiven Verbindung. Er ruft Abholungen mit zwei Query-Parametern, Profil und „Mehr“ anonym auf, sendet das Anmeldeformular direkt per HTTP und prüft nach einem Fehlversuch, dass das Ziel erhalten bleibt und die richtige Anmeldung genau dorthin führt.

Grenzen des Tests:

- Er hat keinen Browser. Wie die Seiten am Bürorechner und am Smartphone aussehen und wie sie sich mit Tastatur und Touch bedienen lassen, prüft der Owner bei der Abnahme (siehe unten). Der Test prüft dafür Markup, Stylesheet und Handler.
- Strg+Enter löst der Test so aus, wie das Browser-Skript die .NET-Seite aufruft. Wohin der Fokus geht, liest er an den Aufrufen des Fokushelfers ab.
- Die Anmeldegrenze `[Authorize]` der Seiten prüft der Router der App. Die Prüfungen der Abholungen, der Sammlung, der Annahmestellen und der Zettelverteilung rendern die Komponenten direkt, melden sich nicht an und prüfen, dass jede Seite das Attribut trägt. Für Benutzer und Rollen läuft die App mit: Dort meldet sich der Test über den Anmeldeweg an und ruft als Gast, als Konto ohne Rolle und als Konto mit Rolle die Identity-Endpunkte und die fünf Verwaltungsseiten auf. Die Seiten kommen dabei über den Router der App, so fertig aufgebaut, wie die App sie beim Aufruf der Adresse ausliefert. Die Kontoänderungen beider angemeldeten Konten laufen über die direkt gerenderten Seiten mit dem Anmelde-Cookie des jeweiligen Kontos; die Endpunkte der App entscheiden über den Zugriff. Für alle anderen geschützten Seiten prüft die P5-Suite die Anmeldegrenze: Sie ruft jede geschützte Adresse ohne Anmeldung über den Router der App auf. Die laufende Browser-Sitzung nach dem Seitenaufruf (die Verbindung für die Bedienung) gehört zur Abnahme.
- **Nachgebauter Testhost.** Die P5-Suite startet nicht `Program.cs`, sondern einen Testhost mit denselben Diensten für Konten. Weicht `Program.cs` später davon ab, etwa bei den Passwortregeln oder der Reihenfolge der Pipeline, merkt der Test das nur, wo er es ausdrücklich prüft. HTTPS, der Proxy davor und die Auslieferung der Seiten durch den Server sind nicht Teil des Tests.
- **Ersetzte Browserfunktion.** Die Anmeldeseite sendet das Formular im Browser über die Funktion `ctmAccount.signIn` aus `wwwroot/js/account-form.js`. Der Test ersetzt sie durch eine echte HTTP-Anfrage an den Testhost mit denselben Feldern und liefert wie sie Status und Endadresse zurück. Die Datei selbst läuft in keinem automatischen Test; der Test liest nur ihren Quelltext. Sie enthält deshalb keine Entscheidung: Was die Antwort bedeutet, wohin es danach geht und dass das Passwort geleert wird, entscheidet die Anmeldeseite, und das prüft der Test.
- Passwortmanager und das automatische Ausfüllen des Browsers kann der Test nicht zeigen.
- Er läuft gegen SQLite. Der Betrieb mit Postgres ist damit nicht geprüft.
- Die Radzen-Version ist im App-Projekt nicht festgelegt. Der Lauf nennt die verwendete Version in seiner ersten Zeile.

### Automatisierte Beispiele für Sammlung

Der Durchlauftest prüft P2-K1 bis P2-K5 und die zwölf Beispiele des Pakets P2 als **P2-E1** bis **P2-E12**. Er bedient die gerenderten Tour- und Exportaktionen, liest CSV und Excel aus den Download-Streams und prüft den Text des erzeugten PDF.

### Automatisierte Prüfungen für Annahmestellen

Der Abschnitt für Issue #18 prüft P3-K3, P3-K6 und das Beispiel E6 des Pakets P3, im Lauf und im Nachweis als **P3-E6**. Jede Prüfung läuft auf einer eigenen frischen SQLite-Datenbank mit dem Testbestand. Der Test folgt den gerenderten Links, speichert über die Formulare und liest danach über einen neuen Datenkontext.

| ID | Was der Test prüft |
| --- | --- |
| P3-E6 | Im Bestand nur mit „Annahmestelle Testhof“ folgt der Test auf der Liste dem Link **Neue Annahmestelle**, trägt „Annahme Bahnhof“ mit „Bahnhofstraße 2, 99999 Musterstadt“ ein und speichert. Die Statusausgabe der Liste zeigt „Annahmestelle gespeichert: Annahme Bahnhof. Sie steht jetzt in der Erfassung zur Auswahl.“, die Liste zeigt „Annahme Bahnhof“ vor „Annahmestelle Testhof“. Danach bietet die Auswahl **Annahmestelle** in **Abholung erfassen** „Annahme Bahnhof“ unter der gespeicherten ID vor „Annahmestelle Testhof“ an, über die Aktion im Rahmen und in einer neu geöffneten Erfassung. |
| P3-K3 | Liste nach deutschen Namensregeln mit der ID als letztem Schlüssel, mit Adresse, Abholungszahl und dem Link „Bearbeiten“ mit dem Namen „*Name* bearbeiten“. Anlegen und Ändern über die Links und Formulare: Name und Adresse stehen ohne Leerraum in der Datenbank, mit dem bisherigen Audit-Benutzer; die Statusausgabe und die Reihenfolge der Liste stimmen, und die Erfassung bietet die geänderte Stelle an. Feldmeldungen „Bitte Namen angeben.“ und „Bitte Adresse angeben.“, auch für Eingaben nur aus Leerzeichen: Das Feld ist als ungültig markiert und mit der Meldung verknüpft, die Meldung ist ein Alarm, der Fokus geht ins erste fehlerhafte Feld, die Eingaben bleiben, es entsteht keine Stelle. Zweimaliges Absenden ergibt eine Stelle. Wurde die Stelle inzwischen gelöscht, steht ein deutscher Hinweis da, und die Eingaben bleiben. Leerzustand „Noch keine Annahmestelle“, „Annahmestelle nicht gefunden“ mit Rückweg bei unbekannter oder fehlender ID. Die englischen Resttexte der früheren Seiten kommen nicht mehr vor. |
| P3-K6 | Am Markup von sieben Ansichten (Liste mit Zeilen und leer, *Neue Annahmestelle* und Bearbeiten, beide auch im Fehlerzustand, Seite ohne Treffer): Jede Schaltfläche und jeder Link in Knopfform nutzt eine Klasse des Rahmens mit mindestens 44 Pixeln. Die Tabelle trägt die Klassen und Beschriftungen für die Kartenansicht, die Aktionsleiste klebt am Smartphone über dem Menü, jedes Feld hat eine verknüpfte Beschriftung, es gibt kein positives `tabindex`, der Fokusrahmen gilt im ganzen Rahmen. Statusausgabe, aktiver Menüeintrag, Rückweg, die bisherigen Adressen und die Anmeldepflicht bleiben. **Exportieren** führt mit „CSV“ und „Excel“ auf die bisherigen Adressen; die Dateien dahinter enthalten ohne Auswahl alle Annahmestellen mit den sieben Spalten nach Namen. **Auswahl exportieren** gibt Text und Sortierung an dieselben Adressen weiter: Der Test liest CSV und Excel über den echten Controller und prüft die Auswahl über Name, Adresse, Ersteller und Bearbeiter, Sonderzeichen im Text, jede der sechs Spalten auf- und absteigend, die Zahl im Hinweis und dass die Liste selbst unverändert bleibt. **Löschen** steht beschriftet in der Aktionsleiste der Bearbeiten-Seite: Abbrechen und Esc lassen den Bestand unverändert und geben den Fokus zurück, Bestätigen löscht über den bisherigen Dienst samt den Abholungen der Stelle und führt zur Liste, ein Fehler erscheint als deutscher Hinweis. Kein Ablauf löst eine E-Mail aus. |

### Automatisierte Prüfungen für Straßen bearbeiten (Issue #41)

Der Abschnitt für Issue #41 prüft AC1 bis AC4, im Lauf und im Nachweis unter I41-AC1 bis I41-AC4. Jede Prüfung läuft auf einer eigenen frischen SQLite-Datenbank mit dem Testbestand des Entwurfs; Zettel West und Zettel Ost legt der Test dabei selbst an. Er rendert die echte Straßenliste und die echte Seite, folgt den gerenderten Links, löst die Formularereignisse aus und liest danach über einen neuen Datenkontext.

| ID | Was der Test prüft |
| --- | --- |
| AC1 | Jede Zeile der Liste hat den Link **Bearbeiten** mit dem Namen „*Straße* (*Ortsteil*) bearbeiten“ und dem Ziel `/street/edit/` mit der kodierten ID, auch für eine ID mit Leerzeichen und Umlaut; das Gitter hat keinen Doppelklick mehr. Der Link öffnet „Lindenstraße bearbeiten“ mit den gespeicherten Angaben und dem Rückweg **Alle Straßen**. Ein direkter Aufruf und ein Neuladen in neuen Sitzungen zeigen dieselbe Straße ohne Dialog und ohne die nicht gespeicherten Eingaben. Über den Router der App öffnet die Adresse nach der Anmeldung die Seite der Lindenstraße. |
| AC2 | Beschriftungen und Tourlisten der Seite, Aktionsleiste im P3-Muster. Das Beispiel aus #41: Lindenstraße, **Zettel Ost**, 20, **Speichern** (zweimal abgesendet): eine Navigation zur Liste, Meldung „Straße gespeichert: Lindenstraße.“, in der Datenbank Zettel Ost und 20 bei unveränderten übrigen Feldern; Kastanienweg und alle anderen Straßen bleiben unverändert, der erneute Aufruf zeigt „Zettel Ost“ und 20. Eine Straße, deren Name und Adresse Leerzeichen am Rand haben, behält sie beim Speichern nur der Zetteltour Zeichen für Zeichen. **Abbrechen** nach Änderungen lässt den Bestand unverändert. Seit #19 führt im Zetteltourdetail **Bearbeiten** in der Zeile des Kastanienwegs ohne Doppelklick und ohne Dialog auf seine Seite; **Speichern** schreibt dort 31 Zettel und führt zur Liste. |
| AC3 | Pflichtfelder und Zahlen wie bisher mit deutschen Meldungen am Feld, Fehlerliste als Alarm und Fokus im ersten Feld; nichts gespeichert. Sammeltour und Zetteltour lassen sich auf „Keine“ setzen. Unbekannte, leere und fehlende IDs zeigen „Straße nicht gefunden“ ohne Formular. Eine inzwischen gelöschte Straße oder Zetteltour ergibt einen deutschen Hinweis ohne Schreibzugriff; danach speichert dieselbe Sitzung eine andere Straße, ohne die abgelehnte Änderung mitzuschreiben. Als Gast leitet der Router der App zur Anmeldung. |
| AC4 | Jeder Abschnitt läuft auf frischer SQLite-Datenbank mit synthetischen Daten, kein Ablauf löst eine E-Mail aus. Routen und Anmeldepflicht der Seite, die Beschreibung von Route, Link und Beispiel in dieser Anleitung, und dass AC1 bis AC4 im Lauf und im Nachweis nur die Prüfungen von #41 enthalten. |

### Automatisierte Prüfungen für das Startprotokoll (Issue #50)

Der Abschnitt für Issue #50 prüft AC1 und AC2, im Lauf und im Nachweis unter I50-AC1 und I50-AC2. Er startet die echte App auf einer frischen SQLite-Datenbank, löst beide Datenkontexte (Anwendung und Identität) in einem neuen Dienstbereich auf und liest die Konsolenausgabe dabei ungefiltert. Die Berichte nennen keine Rohwerte, nur die Namen gefundener Werte.

| ID | Was der Test prüft |
| --- | --- |
| I50-AC1 | Mit SQLite lautet die Ausgabe genau „[ApplicationDbContext] Use DatabaseProvider.Sqlite“ und „[IdentityDbContext] Use DatabaseProvider.Sqlite“, ohne Verbindungszeichenfolge, Dateipfad, Verzeichnis oder Dateinamen der Datenbank. |
| I50-AC2 | Mit `DatabaseProvider` Postgres und eindeutig markierten Testwerten lösen beide Kontexte mit Npgsql auf, ohne Datenbankzugriff. Die Ausgabe lautet genau „[ApplicationDbContext] Use DatabaseProvider.Postgres“ und „[IdentityDbContext] Use DatabaseProvider.Postgres“, ohne Verbindungszeichenfolge, Server, Datenbankname, Benutzername oder Passwort. Danach hat die App wieder ihre SQLite-Konfiguration. |

AC3 von Issue #50 (unveränderte Meldung der Rollenrechte beim Start) belegen die bestehenden Wortlautprüfungen E6 bis E8 von Issue #36.

### Automatisierte Prüfungen für die Zettelverteilung

Der Abschnitt für Issue #19 prüft P4-K1 bis P4-K4 und die elf Beispiele des Pakets P4 als **P4-E1** bis **P4-E11**. Jede Prüfung läuft auf einer eigenen frischen SQLite-Datenbank mit dem freigegebenen Testbestand: Zettel West (Jugendgruppe A) mit Ahornweg (40 Zettel), Eichenstraße (35) und Birkenallee (25), Zettel Ost (Jugendgruppe B) mit Kastanienweg (30), die Lindenstraße ohne Zetteltour. Der Test folgt den gerenderten Links, speichert über die Formulare, öffnet den Exportdialog und lädt jede Datei über die Adresse von **Datei herunterladen** durch den echten `ExportController`. CSV und Excel liest er aus dem Download; im PDF liest er den Text samt seiner Position auf der Seite und belegt so, dass jede Zeile zweimal nebeneinander steht.

| ID | Was der Test prüft |
| --- | --- |
| P4-E1 | Mit Zettel Ost und Zettel West legt die Orga über **Neue Zetteltour** „Zettel Süd“ mit Mitarbeiter „Jugendgruppe C“ an: Die Statusausgabe zeigt „Tour gespeichert: Zettel Süd.“, das Tourdetail zeigt „Dieser Tour ist noch keine Straße zugeordnet“ mit dem Link „Straßen öffnen“, und die Tourliste zeigt Zettel Ost, Zettel Süd, Zettel West in dieser Reihenfolge, Zettel Süd mit „0 Straßen“ und „0 Zettel“. |
| P4-E2 | Zettel West mit „Jugendgruppe A“: Über **Bearbeiten** den Mitarbeiter auf „Pfadfinder West“ ändern und speichern. Das Tourdetail zeigt „Mitarbeiter Pfadfinder West“, und der heruntergeladene PDF-Ausdruck enthält „Team: Pfadfinder West“. |
| P4-E3 | Ausgangslage: Zettel Ost mit Kastanienweg (30 Zettel), die Lindenstraße ohne Zetteltour, Start nennt „1 Straßen ohne Zetteltour“. Über **Bearbeiten** der Lindenstraße auf der Seite *Straßen* öffnet der Test das Straßenformular aus P3 (`/street/edit/{Id}`), wählt „Zettel Ost“, trägt 20 ein und speichert; die Seite führt zur Straßenliste, in der Datenbank steht Zettel Ost mit 20. Neu geladen zeigt das Tourdetail von Zettel Ost Kastanienweg mit 30 und Lindenstraße mit 20 Zetteln und die Summe 50, und der neu geladene Start nennt keine Straße ohne Zetteltour mehr. |
| P4-E4 | Das Tourdetail von Zettel West zeigt Ahornweg, Birkenallee und Eichenstraße mit 40, 25 und 35 Zetteln und in der Fußzeile die Summe 100. |
| P4-E5 | In „Zettel Ost bearbeiten“ auf **Löschen**: Der Dialog „Tour kann nicht gelöscht werden“ zeigt wörtlich „„Zettel Ost“ hat noch 1 Straße: Kastanienweg. Ordnen Sie diese Straße zuerst einer anderen Tour oder keiner Tour zu. Danach lässt sich die Tour löschen.“ und nur „Schließen“; Zettel Ost und Kastanienweg sind danach unverändert. |
| P4-E6 | Tourliste als CSV: Die Kopfzeile lautet „Id,Name,Staff,CreatedBy,UpdatedBy,UpdatedAt,CreatedAt“, danach folgen genau zwei Zeilen, zuerst Zettel Ost, dann Zettel West. |
| P4-E7 | Tourliste als Excel: die sieben Spalten der CSV-Datei und genau zwei Datenzeilen, Zettel Ost mit Staff „Jugendgruppe B“ und Zettel West mit Staff „Jugendgruppe A“. |
| P4-E8 | Tourdetail von Zettel West als PDF: „Zetteltour: Zettel West“ und „Team: Jugendgruppe A“, dann je Straße eine Zeile mit Musterstadt, Straße und Zettelzahl für Ahornweg (40), Birkenallee (25) und Eichenstraße (35), jede zweimal nebeneinander auf derselben Höhe, und zweimal „Summe Zettel: 100“. |
| P4-E9 | Tourdetail als CSV: die 16 Spalten des Straßenexports und genau drei Zeilen Ahornweg, Birkenallee, Eichenstraße mit `DistributionTourFormCount` 40, 25 und 35; `DisplayName` lautet beim Ahornweg „Ahornweg 3-ꝏ \| Musterstadt“; Kastanienweg fehlt. |
| P4-E10 | Tourdetail als Excel: eine Excel-Datei mit den 16 Spalten und genau drei Datenzeilen Ahornweg, Birkenallee, Eichenstraße; `DistributionTourFormCount` steht als Zahl 40, 25 und 35 darin. |
| P4-E11 | „Zettel Süd“ mit „Jugendgruppe C“ und ohne Straße als PDF: „Zetteltour: Zettel Süd“ und „Team: Jugendgruppe C“, keine Straßenzeile und zweimal „Summe Zettel: 0“. |
| P4-K1 | Tourliste nach Namen und bei gleichem Namen nach ID, mit Mitarbeiter, Straßen- und Zettelzahl, „Mitarbeiter offen“ und dem Leerzustand „Noch keine Zetteltour“. „Straßen öffnen“ und „Bearbeiten“ tragen den Namen ihrer Tour als zugänglichen Namen. Anlegen und Ändern über die Formulare: Name und Mitarbeiter ohne Leerraum in der Datenbank, bisheriger Audit-Benutzer, Feldmeldung „Bitte Tournamen angeben.“ auch für Leerzeichen, zweimaliges Absenden ergibt eine Tour, deutscher Hinweis, wenn die Tour inzwischen gelöscht wurde. Löschen: Sperrdialog mit einer und mit zwei Straßen in Einzahl und Mehrzahl, Rückfrage für die freie Tour mit Abbrechen und Esc, erneute Belegungsprüfung im Dienst, wenn ein zweiter Datenkontext zwischen Rückfrage und Löschen eine Straße zuordnet, Schutz durch den bestehenden Fremdschlüssel, Löschen der freien Tour mit Meldung auf der Liste. |
| P4-K2 | Tourdetail mit Mitarbeiter, Straßenzahl und Zettelsumme im Kopf, Straßen nach Namen und bei gleichem Namen nach ID mit Ortsteil und Hausnummernbereich, ohne die Straßen der Gegentour. Leerzustand mit „Straßen öffnen“ zur Straßenliste, „Tour nicht gefunden“ mit Rückweg, neuer Bestand bei neuer Tour-ID. „Bearbeiten“ in jeder Straßenzeile: Ziel `/street/edit/` mit der ID der Straße und zugänglicher Name „*Straße* bearbeiten“, für Zettel West, Zettel Ost und nach E3 auch für die Lindenstraße; der Link öffnet die Seite der Straße mit ihren Angaben. |
| P4-K3 | Alle fünf Formate über den Dialog: Dateinamen `zetteltouren` und `zetteltour-…`, Umfang, Zeilenzahl und Vorschau stimmen mit der Datei überein, auch für den Ausdruck. Eine Reihenfolge für Liste, Detail, Vorschau, CSV, Excel und PDF an einem Bestand mit gleichnamigen Touren und Straßen. CSV mit Komma, Anführungszeichen und Zeilenumbruch in einem Feld. Leere Tour: nur Spaltenköpfe, leerer Ausdruck mit Summe 0. Die Tourspalten der Straßendateien sind gefüllt. Der Export folgt der Tour. Die bisherigen Adressen behalten ausdrücklichen Dateinamen, Sortierung und Zeilenlimit; der allgemeine Straßenexport bleibt. Alle fünf Adressen liefern über die Anfragepipeline von ASP.NET Core die Datei als Anhang mit ihrem Dateinamen. |
| P4-K4 | An acht Ansichten und dem Exportdialog: Schaltflächen und Links in Knopfform mit mindestens 44 Pixeln, verknüpfte Beschriftungen, Feldfehler und Fehlerliste als Alarm, Statusausgabe, kein positives `tabindex`, kein Doppelklick, kein Datengitter. Die Tabelle des Tourdetails trägt die Klassen und Beschriftungen für die Kartenansicht, die Summenzeile eine Beschriftung je Zelle samt Regel für das Smartphone. Export-, Sperr- und Löschdialog schließen mit Esc; der Fokus geht zurück auf „Exportieren“ beziehungsweise „Löschen“. Ein Tourname mit Markup-Zeichen erscheint überall als Text. Aktiver Menüeintrag, Rückweg „Alle Zetteltouren“ und der Eintrag unter „Mehr“. Adressen und Anmeldepflicht der Seiten bleiben, die Download-Adressen bleiben gleich und verlangen die Anmeldung, keine Migration, 7 und 16 Spalten. Kein Ablauf löst eine E-Mail aus. |

### Zuordnung der Beispiele im Nachweis

Die Beispiele heißen in jedem Paket E1, E2 und so weiter. Im Lauf und im Nachweis der CI tragen die Beispiele der Pakete P1, P2, P3, P4, P5 und P6 deshalb ihr Paketkennzeichen: **P1-E1** bis **P1-E7**, **P2-E1** bis **P2-E12**, **P3-E6**, **P4-E1** bis **P4-E11**, **P5-E1** bis **P5-E9** und **P6-E1** bis **P6-E6**. Die bloßen Einträge **E1** bis **E12** und **AC1** bis **AC6** gehören zu Issue #36 (siehe [Rollenrechte im Test](#rollenrechte-im-test)). Der Lauf prüft diese Zuordnung selbst: Unter „E6“ stehen nur Zeilen von Issue #36, die gleichnamigen Beispiele stehen unter „P1-E6“, „P2-E6“, „P3-E6“, „P4-E6“, „P5-E6“ und „P6-E6“, und Kennung und Dateiname jedes Eintrags sind eindeutig. Außerdem prüft er, dass unter den IDs der Pakete P5 und P6 und unter den bloßen IDs von Issue #36 nur Fälle des jeweiligen Pakets laufen.

## Bedienbarer Stand lokal

Für die Abnahme startet man die App lokal mit einer eigenen, leeren SQLite-Datenbank. Die App lauscht dabei nur auf der Loopback-Adresse. Die Einstellungen `DatabaseProvider` und `ConnectionStrings:Application` gelten für beide Datenkontexte (Anwendung und Identität), deshalb setzt man sie vor dem Start explizit:

```sh
export ASPNETCORE_ENVIRONMENT=Development
export DatabaseProvider=Sqlite
export ConnectionStrings__Application="Data Source=$(mktemp -d)/ctm-pilot.db"
dotnet run --project src/ChristmasTreeManager --urls http://127.0.0.1:5000
```

Beim Start legt die App die Tabellen über die Migrationen an. Auf der Konsole nennt sie für jeden Datenkontext nur Kontext und Anbieter, etwa „[ApplicationDbContext] Use DatabaseProvider.Sqlite“; Verbindungszeichenfolge, Dateipfad, Server, Datenbankname, Benutzername und Passwort erscheinen dort nicht. Danach `http://127.0.0.1:5000` im Browser öffnen.

**Anmeldung.** Nur in der Umgebung `Development` nimmt die Anmeldeseite den lokalen Entwicklungszugang an: Benutzername `admin`, Kennwort `admin`. In jeder anderen Umgebung ist er abgeschaltet. Die App selbst prüft die Loopback-Adresse nicht. Dass nur der eigene Rechner zugreift, sorgt allein der Start mit `--urls http://127.0.0.1:5000`. Alle Seiten außer Anmeldung, Registrierung und „Passwort vergessen“ bleiben ohne Anmeldung gesperrt. Registrierung und „Passwort vergessen“ verschicken E-Mails. Ohne eingerichteten Versand (`Smtp`) enden lokal die Registrierung und die Passwortanfrage für ein vorhandenes Konto mit der Meldung „Das hat nicht geklappt. …“.

### Stammdaten anlegen

Dieselben synthetischen Daten wie im Test über die Oberfläche anlegen. In **Sammlung** öffnet **Neue Sammeltour** das Formular, in **Zettelverteilung** **Neue Zetteltour**. Auf **Annahmestellen** öffnet **Neue Annahmestelle** eine eigene Seite mit den Feldern **Name** und **Adresse**; **Speichern** führt zurück zur Liste. Auf **Straßen** heißt die Aktion **Neue Straße** und öffnet einen Dialog.

| Menü | Eingaben |
| --- | --- |
| Annahmestellen | Name `Pilot-Annahmestelle Testhof`, Adresse `Testweg 1` |
| Sammlung | Name `Pilot-Tour Nord`, Teamleitung `Iris Leitung`, Fahrer `Uwe Fahrer`, Fahrzeug `Transporter 3`, Mitarbeiter `Jan Helfer` |
| Sammlung | Name `Pilot-Tour Süd` |
| Straßen | Postleitzahl `99999`, Stadt `Musterstadt`, Ortsteil `Pilot`, Name `Ahornweg`, Sammlungstour `Pilot-Tour Nord` |
| Straßen | Postleitzahl `99999`, Stadt `Musterstadt`, Ortsteil `Pilot`, Name `Birkenallee`, Sammlungstour `Pilot-Tour Süd` |
| Straßen | Postleitzahl `99999`, Stadt `Musterstadt`, Ortsteil `Pilot`, Name `Lindenstraße`, ohne Sammlungstour |
| Zettelverteilung | Name der Tour `Zettel West`, Mitarbeiter `Jugendgruppe A` |
| Zettelverteilung | Name der Tour `Zettel Ost`, ohne Mitarbeiter |

### Ablauf prüfen

1. **Abholung erfassen** im Menü links wählen. Der Fokus steht im Namen, die Annahmestelle ist vorgewählt, in *Anzahl Bäume* steht `1` und in *Betrag in Euro* steht `3`.
2. Namen `Erika Pilot` eingeben, die Straße leer lassen, Hausnummer `7`, Zusatz `b`, Anzahl Bäume von `1` auf `2` und Betrag von `3` auf `20` ändern. Dann **Speichern** und anschließend **Strg+Enter** im Namensfeld. Unter *Straße* steht „Bitte Straße auswählen.“, oben steht der Hinweis, alle Eingaben bleiben stehen.
3. Straße `Ahornweg | Musterstadt` wählen. Darunter steht „Kommt auf Pilot-Tour Nord“. **Speichern.** Die Liste öffnet sich, die neue Zeile ist markiert, und oben steht „Abholung gespeichert: Erika Pilot, Ahornweg 7b. Sie steht auf Pilot-Tour Nord.“
4. **Pilot-Tour Nord öffnen** in der Meldung wählen. Unter *Ahornweg* steht die Karte mit der Adresse `Musterstadt | Ahornweg 7b` und **2 Bäume**. **Korrigieren** öffnet die Abholung für Erika Pilot. **Pilot-Tour Nord öffnen** führt zurück. Über **Start** die Karte für Pilot-Tour Süd öffnen. Sie hat einen Leerzustand, solange noch keine Abholung zugeordnet ist.
5. Wieder **Abholung erfassen**: `Otto Ohnetour`, `Lindenstraße`, Hausnummer `4`, die vorbelegte Anzahl `1` stehen lassen, Betrag `10`, dann **Speichern & neu**. Die Meldung warnt, dass die Lindenstraße noch zu keiner Sammeltour gehört, mit dem Link „Straße einer Tour zuordnen“. Das Formular behält Datum und Annahmestelle, Anzahl Bäume steht wieder auf `1` und Betrag wieder auf `3`, die übrigen Felder sind leer. Rechts steht die Abholung unter „In dieser Sitzung erfasst“ mit „keine Tour“.
6. Im offenen Formular `Vera Vorgabe`, `Birkenallee`, Hausnummer `5` eingeben, Anzahl und Betrag nicht anfassen, dann **Strg+Enter**. Die Liste öffnet sich, die neue Zeile ist markiert, zeigt 1 Baum und 3,00 € und steht auf Pilot-Tour Süd. Es öffnet sich kein weiteres Formular.
7. In der Liste nach `Ahornweg 7` suchen: eine Zeile, darüber „1 von 3 Abholungen“. Nach `Zypressenhain` suchen: „Keine Abholung gefunden“ mit **Suche zurücksetzen**. Den Tourfilter auf **Ohne Tour** stellen: nur Otto Ohnetour.
8. **Abholung erfassen** öffnen, `Lars Leerfeld`, `Birkenallee`, Hausnummer `6` eingeben, beide vorbelegten Felder leeren und **Speichern**. Unter *Anzahl Bäume* steht „Bitte Anzahl der Bäume angeben.“, unter *Betrag in Euro* steht „Bitte Betrag angeben.“. Es entsteht keine Abholung.

### Sicht und Bedienung, vom Owner zu prüfen

Diese Punkte kann der Test nicht zeigen. Sie gehören zur Abnahme am Bürorechner und am Smartphone oder in der Smartphone-Ansicht des Browsers.

- **Bürorechner:** Menü links, Konto oben rechts, Formular mit Seitenspalte, Tabelle mit sichtbarem „Bearbeiten“ und „Löschen“.
- **Smartphone:** Menü unten, „Abholung erfassen“ oben als Plus, „Mehr“ mit allen Einträgen. Die Liste zeigt Karten, „Bearbeiten“ und „Löschen“ stehen getrennt untereinander. In der Erfassung, den Tourformularen und der Korrekturseite bleibt die Leiste mit „Speichern“ über dem Menü erreichbar, und der letzte Inhalt jeder Seite wird vom Menü nicht verdeckt.
- **Dialoge am Smartphone:** „Bearbeiten“, Exportvorschau und die Rückfrage beim Löschen liegen über dem Menü unten.
- **Tourkarten am Smartphone:** Adresse oben links und Baumzahl oben rechts müssen gut lesbar sein. Name, Telefon, E-Mail und Kommentar bleiben auf der Karte sichtbar. **Korrigieren** lässt sich mit Touch sicher antippen.
- **Tastatur in Sammlung:** Der Fokusrahmen ist auf **Korrigieren**, **Exportieren** und den Dialogaktionen sichtbar. Export- und Löschdialog mit Esc schließen und prüfen, dass der Fokus tatsächlich auf den auslösenden Knopf zurückgeht.
- **Tastatur:** Mit Tab durch Menü, Formular und Liste gehen. Die Reihenfolge folgt der Seite, und ein blauer Rahmen zeigt immer, wo der Fokus steht. Das Konto-Menü schließt mit Esc.
- **Vorbelegte Felder:** Beim Öffnen von **Abholung erfassen** und nach **Speichern & neu** stehen `1` in *Anzahl Bäume* und `3` in *Betrag in Euro*, am Bürorechner und am Smartphone gut lesbar. Beide Werte lassen sich mit Tastatur und Touch markieren, überschreiben und leeren.
- **Strg+Enter ohne Feldwechsel:** Im Formular als Letztes den Betrag tippen und sofort Strg+Enter drücken. Die Abholung wird mit diesem Betrag gespeichert.
- **Direktaufruf:** `http://127.0.0.1:5000/registration/add` direkt öffnen und neu laden. Danach steht der Fokus im Namen, und Speichern und Strg+Enter arbeiten.
- **Rückweg:** `http://127.0.0.1:5000/street/add` und `http://127.0.0.1:5000/collection-tour/add` direkt öffnen. Oben steht „Alle Straßen“ beziehungsweise „Alle Touren“ und führt zur Übersicht.
- **Kleine Schaltflächen am Smartphone:** Im Formular ohne Angaben speichern und einen Eintrag der Fehlerliste antippen; in der Liste nach `Ahornweg` suchen und **Suche zurücksetzen** neben der Trefferzahl antippen. Beide lassen sich gut treffen.
- **Fokus nach der Korrektur:** In der Liste nach einem Namen suchen, die Zeile über **Bearbeiten** öffnen, den Namen ändern und speichern. Die Zeile verschwindet aus den Treffern, und der nächste Tab-Schritt beginnt oben in der Liste.
- **Helle Darstellung:** Wer früher die dunkle Darstellung gewählt hatte, sieht die App jetzt hell.
- **Bereiche im neuen Rahmen:** Start, Sammlung und Straßen bei der Abnahme auch am Smartphone auf Lesbarkeit und Bedienung prüfen.
- **Straßen bearbeiten:** In der breiten Straßenliste steht **Bearbeiten** in der ersten Spalte, am Bürorechner und am Smartphone ohne seitliches Scrollen erreichbar. Mit Tab zum Link gehen, Enter öffnet die Seite. Auf `/street/edit/…` die Lindenstraße auf Zettel Ost mit 20 Zetteln setzen und speichern; die Leiste mit **Speichern** bleibt am Smartphone über dem Menü erreichbar. Die Seite neu laden und als Lesezeichen öffnen. Im Zetteltourdetail **Bearbeiten** einer Straße mit Tab erreichen und öffnen.
- **Annahmestellen:** Am Smartphone zeigt die Liste Karten mit **Bearbeiten** je Karte. Auf *Neue Annahmestelle* und der Bearbeiten-Seite bleibt die Leiste mit **Speichern** über dem Menü unten erreichbar. Mit Tab durch Liste und Formular gehen: Der blaue Rahmen zeigt immer, wo der Fokus steht. Ohne Angaben speichern: Die Meldungen stehen am Feld. Nach dem Speichern steht die Meldung oben auf der Liste. Die Rückfrage beim Löschen mit Esc schließen und prüfen, dass der Fokus wieder auf **Löschen** steht. **Auswahl exportieren** aufklappen, einen Text eingeben und **CSV** laden: Der Hinweis unter den Knöpfen und die Datei passen zusammen, auch am Smartphone.

Für die **Zettelverteilung** (Issue #19) kommen diese Punkte dazu. Vorher auf *Straßen* dem Ahornweg die Zetteltour `Zettel West` mit `40` und der Birkenallee `Zettel West` mit `25` Zetteln geben.

- **Tourliste und Tourdetail am Smartphone:** Über **Mehr** die **Zettelverteilung** öffnen. Die Tourkarten stehen untereinander, **Straßen öffnen** und **Bearbeiten** lassen sich sicher antippen. Im Tourdetail wird jede Straße zu einer Karte mit **Bearbeiten**, das sich ebenso sicher antippen lässt.
- **Lesbarkeit der Straßensumme auf schmalen Flächen:** Im Tourdetail von `Zettel West` steht die Summe `65` am Bürorechner in der Fußzeile unter der Spalte *Zettel*, am Smartphone als letzte Karte „Summe“ mit „Zettel 65“. Sie ist von den Straßenzeilen klar zu unterscheiden und nicht abgeschnitten.
- **Dialoge auf schmalen Flächen:** **Exportieren** im Tourdetail öffnen, zwischen PDF, CSV und Excel wechseln und die Vorschau seitlich schieben; **Datei herunterladen** und **Schließen** bleiben erreichbar. In `Zettel West bearbeiten` auf **Löschen**: Der Sperrdialog nennt beide Straßen und liegt über dem Menü unten. Bei `Zettel Ost` ohne Straße erscheint die Rückfrage „Tour löschen?“.
- **Tastatur:** Export-, Sperr- und Löschdialog mit Esc schließen und prüfen, dass der Fokus wieder auf **Exportieren** beziehungsweise **Löschen** steht. Mit Tab durch Tourliste und Formular gehen; der blaue Rahmen zeigt den Fokus.
- **Ausdruck** einer Zetteltour öffnen und entlang der gestrichelten Mittellinie teilen. Beide Hälften enthalten den Tourkopf, das Team, die Straßen mit Zettelzahl und Kästchen sowie die Summe. Die Seitenzählung beginnt pro Tour bei eins. Die Handyvorschau zeigt ein Exemplar, das PDF immer beide.
- **Sammeldruck:** In der Tourliste **Exportieren** wählen und `Aktion-Christbaum-2027_Zetteltouren.pdf` herunterladen. Die Kopfzeile der nächsten Tour beginnt auf einer neuen Seite. Touren ohne Straßen fehlen, Touren mit Straßen und 0 Zetteln sind enthalten.
- **Bekannte Abweichungen:** Die Reiter „Sammlung“ und „Zettelverteilung“ aus dem Entwurf gibt es nicht. „Bearbeiten“ je Straße im Tourdetail folgt mit der Seite „Straße bearbeiten“.

Für **Benutzer und Rollen** kommen diese Punkte dazu. Mit dem lokalen Entwicklungszugang lassen sich Rollen und Konten anlegen, zum Beispiel die Rollen `Orga` und `Annahme` und das Konto `team-west@beispiel.de`.

- **Smartphone:** Benutzer- und Rollenliste erscheinen als Karten. Die Rollen-Checkboxen im Benutzerformular lassen sich gut treffen. „Speichern“ klebt über dem Menü unten. Beide Rückfragen („Benutzer löschen?“, „Rolle löschen?“) liegen über dem Menü.
- **Tastatur:** Mit Tab durch Liste und Formular gehen; die Reihenfolge folgt der Seite. An den Checkboxen ist der blaue Fokusrahmen sichtbar. Beide Rückfragen schließen mit Esc, danach steht der Fokus wieder auf „Löschen“.
- **Browser mit Passwortmanager:** Das Formular „Neuer Benutzer“ wird nicht mit den eigenen Zugangsdaten gefüllt.

Zu Anmeldung und Profil (Issue #20) kommen diese Punkte dazu:

- **Anmeldung im Browser:** Einmal mit falschem und einmal mit richtigem Passwort anmelden. Nach dem Fehlversuch steht die Meldung über dem Formular, die E-Mail steht noch im Feld, das Passwort ist leer, und in der Adresszeile stehen weder E-Mail noch Passwort. Nach der richtigen Anmeldung öffnet sich die gewünschte Seite. Diesen Weg durch den Browser zeigt kein automatischer Test.
- **Gewünschte Seite:** Abgemeldet `http://127.0.0.1:5000/registrations` aufrufen, anmelden: Es öffnet sich die Liste der Abholungen, nicht der Start.
- **Breiten:** Anmeldung, „Konto registrieren“, „Passwort vergessen“ und Profil am Bürorechner und am Smartphone ansehen. Die Karte steht mittig und füllt am Smartphone die Breite; im Profil stehen E-Mail und Rollen am Smartphone untereinander.
- **Passwortmanager:** Der Browser oder Passwortmanager bietet auf der Anmeldeseite das gespeicherte Konto an und füllt beide Felder; die Anmeldung gelingt danach ohne weiteres Tippen. Bei Registrierung und Passwortänderung bietet er an, das neue Passwort zu speichern. Einfügen aus der Zwischenablage geht in jedem Passwortfeld.
- **Abmelden ohne Meldung:** Nach **Abmelden** erscheint die Anmeldeseite. Die Meldung „Sie sind abgemeldet.“ aus dem Entwurf gibt es nicht, weil der bisherige Abmeldevorgang unverändert bleibt.
- **E-Mails:** Registrierung und „Passwort vergessen“ mit dem echten Versand der Zielumgebung einmal durchspielen; die E-Mails und ihre Links sind die bisherigen.
- **Tastatur:** Auf allen vier Seiten mit Tab durch Felder, Schaltfläche und Links gehen und mit Enter absenden; der blaue Rahmen zeigt den Fokus.
