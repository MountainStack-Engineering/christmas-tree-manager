## Purpose

CTM läuft in Azure nur in der Saison vom 20. Dezember bis einschließlich 12. Januar. Danach baut der Betrieb App und Datenbank ab und stellt sie vor der nächsten Saison aus einer geprüften Sicherung wieder her. Dauerhaft bleiben nur geschützte Sicherungen, Schlüssel und Verwaltungsdaten. Diese Fähigkeit beschreibt Kosten, Trennung der Ressourcen und den Jahresablauf mit seinen Sperren und Rückwegen.

## ADDED Requirements

### Requirement: Saisonfenster vom 20. Dezember bis 12. Januar in der Kostenrechnung

AC5 der Projektanalyse enthält (MUST) einen eigenen Abschnitt für das Saisonfenster 20.12.2026 bis einschließlich 12.01.2027 im Modelljahr 1.12.2026 bis 30.11.2027, jährlich in deutscher Ortszeit, Schließen am 13.01. um 0:00 Uhr. Je Monat stehen 12 Tage und 288 Stunden Erreichbarkeit, die begründete aktive Nutzung und die Bereitschaft als Rest. Die Nachrechnung zählt Tage und Stunden selbst aus den Datumsgrenzen. Beispielwerte in Szenarien gelten für Prüfkopien.

#### Scenario: Kalender und Stunden gehen auf

- **GIVEN** der neue Abschnitt nennt 20.12.2026 bis 12.01.2027, Dezember 12 Tage mit 288 Stunden, davon 60 aktiv, und Januar 12 Tage mit 288 Stunden, davon 40 aktiv
- **WHEN** die Nachrechnung läuft
- **THEN** sie zählt aus den Datumsgrenzen 12 + 12 = 24 Tage, 576 Stunden und 365 − 24 = 341 übrige Tage und meldet diese Fälle als bestanden
- **AND** sie bestätigt die Bereitschaft von 228 Stunden im Dezember und 248 Stunden im Januar

#### Scenario: Zu viele aktive Stunden werden abgewiesen

- **GIVEN** eine Prüfkopie des Abschnitts nennt für Dezember 300 aktive Stunden bei 288 erreichbaren Stunden
- **WHEN** die Nachrechnung läuft
- **THEN** sie meldet „FAIL Dezember: 300 aktive Stunden über 288 erreichbaren Stunden“
- **AND** sie endet mit einem Exitcode ungleich 0

### Requirement: Betriebsphasen außerhalb der Erreichbarkeit

Aufbau, Abschluss und Abbau, Proben sowie der ganzjährige Dauerbestand stehen (MUST) in eigenen Zeilen außerhalb der 576 Stunden Erreichbarkeit, je dem Kalendermonat zugeordnet, in dem sie anfallen. Laufen zwei Server gleichzeitig, zählen beide. Die Zeitansätze der Saisonplanung gelten als Annahmen, angepasst an den neuen Kalender.

#### Scenario: Übergang und Proben stehen neben der Erreichbarkeit

- **GIVEN** der Abschnitt nennt 24 Stunden Aufbau am 19.12., 24 Stunden Quelle am 13.01., darin parallel 12 Stunden Abschlussprobe, und 12 Stunden Jahresprobe am 23.11.
- **WHEN** die Nachrechnung läuft
- **THEN** sie meldet 576 Stunden Erreichbarkeit, 48 Stunden Übergang, 24 Stunden Proben und zusammen 648 Serverstunden
- **AND** sie ordnet den Aufbau dem Dezember und Quelle und Abschlussprobe dem Januar zu und führt den Dauerbestand mit 365 Tagen

### Requirement: Nachrechenbare Jahreskosten für drei Sitzungen

Der Abschnitt rechnet (MUST) für drei Sitzungen in West Europe als Schätzung: App, Datenbank mit Speicher, Dauerbestand, Nebendienste, Sicherung, Wiederherstellung, Proben, Zugang. Jeder Tarif steht einmal mit Quelle, Datum, Einheit und Kurs; Freimengen zählen je Monat einmal, zuerst aktiv. Am Ende stehen netto, 19 % Steuer auf die Jahressumme, brutto, Reserve und 200 € minus Summe mit Reserve. Die Nachrechnung meldet jede falsche Zeile mit Soll und Ist.

#### Scenario: Jahresrechnung zeigt den Abstand zum Budget

- **GIVEN** eine Prüfkopie mit 80,00 € Jahresnetto, 20,00 € Reserve netto und ohne offene Posten
- **WHEN** die Nachrechnung läuft
- **THEN** sie meldet 15,20 € Umsatzsteuer, 95,20 € brutto, 23,80 € Reserve brutto, 119,00 € Jahressumme mit Reserve und 81,00 € Abstand zum Budget von 200 €
- **AND** sie endet mit Exitcode 0

#### Scenario: Falsche Zeile meldet Soll und Ist

- **GIVEN** in einer Prüfkopie steht bei „Datenbank Rechenzeit“ im Dezember 288 h × 0,10296 USD, als Betrag aber noch 96,70 € aus der 42-Tage-Rechnung
- **WHEN** die Nachrechnung läuft
- **THEN** sie meldet „FAIL Datenbank Rechenzeit Dezember: Soll 27,63 €, Ist 96,70 €“
- **AND** sie endet mit einem Exitcode ungleich 0

#### Scenario: Freimenge zählt je Monat nur einmal

- **GIVEN** eine Prüfkopie zieht die Dezember-Freimenge von 180.000 vCPU-s einmal für den Aufbau am 19.12. und noch einmal für die Saison ab dem 20.12. ab
- **WHEN** die Nachrechnung läuft
- **THEN** sie meldet „FAIL Freimenge Dezember mehrfach angerechnet“
- **AND** sie endet mit einem Exitcode ungleich 0

### Requirement: Sicherungen mit einem Jahr Aufbewahrung

Die Rechnung führt (MUST) verschlüsselte Sicherungen der Abholdaten getrennt vom Folgejahresbestand und rechnet mit einem Jahr Aufbewahrung und Stichtag 31. Januar. Die Abholdaten der Vorsaison liegen also bis 31. Januar neben denen der laufenden Saison; diese Überlappung ist im Speicher enthalten. Für 2026/27 gilt als Planungsannahme die Aufbewahrung bis einschließlich 31.01.2028.

#### Scenario: Abholdaten der Vorsaison zählen bis 31. Januar

- **GIVEN** eine Prüfkopie rechnet die Sicherung der Abholdaten der Vorsaison nur bis 12. Januar statt bis 31. Januar
- **WHEN** die Nachrechnung läuft
- **THEN** sie meldet „FAIL Sicherungsablage: Abholdaten der Vorsaison bis 31.01. fehlen“
- **AND** sie endet mit einem Exitcode ungleich 0

### Requirement: Offene Kosten bleiben sichtbar

Unbekannte Kosten wie mögliche Microsoft-Lizenzen stehen (MUST) als begründete offene Spanne und nie als null. Die Kontenzahl steht getrennt von den drei Sitzungen; hängt ein Posten davon ab, steht er als Preis je Konto mal Kontenzahl. Ein Posten mit 0 € braucht eine Quelle mit Datum. Ist eine Obergrenze offen, nennt die Rechnung den Budgetabstand nur ohne offene Posten und behauptet keine Budgeteinhaltung.

#### Scenario: Unbekannte Lizenzkosten mit null fallen auf

- **GIVEN** eine Prüfkopie setzt die Microsoft-Lizenzen mit 0,00 € an, ohne Quelle, und die Kontenzahl ist unbekannt
- **WHEN** die Nachrechnung läuft
- **THEN** sie meldet „FAIL Lizenzen: 0,00 € ohne Nachweis, als offene Spanne ausweisen“
- **AND** sie endet mit einem Exitcode ungleich 0

#### Scenario: Offene Lizenzspanne verhindert eine Budgetzusage

- **GIVEN** eine Prüfkopie mit 119,00 € Jahressumme mit Reserve für alle bekannten Posten; die Lizenzen stehen offen als Kontenzahl × 12 Monate × Preis je Konto, beides unbekannt
- **WHEN** die Nachrechnung läuft
- **THEN** sie meldet „Abstand zum Budget ohne offene Posten: 81,00 €; Budgeteinhaltung nicht gesichert: Lizenzen offen“
- **AND** die Ausgabe enthält keine Aussage, dass das Budget eingehalten ist

### Requirement: Frühere Kostenrechnungen bleiben erhalten

Der Abschnitt „Saisonfall Feuerwehr Traunstein“ aus Issue 51 mit 42 Tagen, ganzjähriger Datenbank und 1.079,34 € brutto bleibt (MUST) unverändert, und die Nachrechnung prüft ihn weiter mit allen bisherigen Fällen. Der neue Abschnitt nennt 1.079,34 € (Issue 51) und 189,84 € mit Reserve für 42 Saisontage (Issue 54) als frühere Vergleichswerte. Keiner von beiden ist Sollbetrag der neuen Rechnung.

#### Scenario: Alte und neue Rechnung werden getrennt geprüft

- **GIVEN** AC5 enthält den unveränderten Abschnitt aus Issue 51 mit 907,01 € netto und 1.079,34 € brutto und den neuen Abschnitt für 24 Tage
- **WHEN** die Nachrechnung läuft
- **THEN** sie meldet alle bisherigen Fälle des Abschnitts aus Issue 51 als bestanden und prüft den neuen Abschnitt in eigenen Fällen
- **AND** sie findet 1.079,34 € und 189,84 € im neuen Abschnitt als Vergleichswerte und vergleicht die neue Jahressumme mit keinem davon als Soll

### Requirement: Abgleich mit der Saisonplanung aus Issue 54

Die Projektanalyse ordnet (MUST) jede geänderte Aussage der Saisonplanung neu zu: Termine, Sicherung vor Updates, null Vorjahresabholungen trotz Sicherung, übernommene Stammdaten, Touren und Team, Konten und Rechte nach Prüfung, Aufbewahrung bis 31.01.2028 ohne Löschfreigabe, Quelle und Sperre bleiben bei gescheiterter Probe, offene Zugangs- und Löschfragen. Sie verweist auf Issue 58, das die geprüfte Rechnung übernimmt, und Issue 59. Die Nachrechnung prüft jeden Punkt.

#### Scenario: Abgleich nennt alle Änderungen

- **GIVEN** der Abgleich nennt Öffnen am 20.12. um 0:00 Uhr, Schließen am 13.01. um 0:00 Uhr, 0 Vorjahresabholungen trotz Sicherung mit 1.251 Abholungen, die übernommenen Stammdaten, Touren und das Team, Aufbewahrung bis 31.01.2028, die offenen Zugangs- und Löschentscheidungen sowie Issue 58 und Issue 59
- **WHEN** die Nachrechnung den Abgleich prüft
- **THEN** sie meldet jeden dieser Punkte als bestanden
- **AND** sie findet den Hinweis, dass Issue 58 die geprüfte Rechnung übernimmt und keine zweite Nachrechnung beauftragt ist

#### Scenario: Fehlender Punkt im Abgleich fällt auf

- **GIVEN** in einer Prüfkopie fehlt im Abgleich der Satz zur leeren Abholungsliste zum Saisonstart
- **WHEN** die Nachrechnung den Abgleich prüft
- **THEN** sie meldet „FAIL Abgleich: leere Abholungsliste zum Saisonstart fehlt“
- **AND** sie endet mit einem Exitcode ungleich 0
