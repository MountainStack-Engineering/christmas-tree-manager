## Kurz gesagt

Die Feuerwehr Traunstein will CTM künftig nur vom 20. Dezember bis einschließlich 12. Januar betreiben, also 24 statt 42 Tage. Dieser Entwurf plant, die Kostenrechnung dafür neu aufzustellen und die Betriebsdokumentation an die geänderten Vorgaben anzupassen. Gebaut wird später in einem einzigen Paket. Es rechnet nur und schreibt Dokumentation, es richtet nichts in Azure ein.

Was die Rechnung zeigen muss:

- je 12 Tage und 288 Stunden im Dezember und im Januar, getrennt von Aufbau, Abbau, Proben und dem ganzjährigen Bestand
- alle Kosten für drei gleichzeitige Sitzungen, geschätzt für West Europe, mit Sicherungen, Wiederherstellung und Zugang, mit Nettosumme, Steuer, Reserve und dem Abstand zu 200 Euro brutto im Jahr
- unbekannte Kosten, etwa mögliche Microsoft-Lizenzen, als offene Spanne und nie als null

Die alten Rechnungen bleiben zum Vergleich stehen: 1.079,34 Euro für den ganzjährigen Betrieb und 189,84 Euro für 42 Saisontage. Der zweite Wert ist kein Ziel für die 24 Tage.

Das sollten Sie wissen:

- Die beiden geplanten Umsetzungspakete aus der Saisonplanung bleiben, wie sie sind: zuerst die Infrastruktur, dann Sicherung, Abbau und Wiederanlauf. Beide beginnen erst, wenn Sie die neue Rechnung geprüft und das jeweilige Paket freigegeben haben. Das erste Paket übernimmt die geprüfte Rechnung und rechnet nicht noch einmal.
- Neu ist, dass jede Saison mit einer leeren Abholungsliste beginnt. Straßen, Annahmestellen, Touren und Team bleiben erhalten.
- Für die Aufbewahrung rechnet der Entwurf mit Löschung ab 1. Februar 2028 für die erste Saison. Das ist nur eine Rechengröße, keine Freigabe zum Löschen.

Nicht dabei sind Anmeldedesign, Notfallzugang, Werkzeugwechsel, weitere Umgebungen und jeder Schritt in Azure.

Risiko: Der erste Zieltermin, der 20.12.2026, ist in vier Tagen. Bis dahin sind beide Umsetzungspakete nicht gebaut. Offen bleiben der Microsoft-Mandant, die Zahl der Konten und der Löschstichtag.

Ich empfehle, den Entwurf freizugeben.

## Ziel und Nutzer

Die Feuerwehr Traunstein erfasst mit CTM echte Christbaumabholungen. Bis zu drei interne Kräfte arbeiten gleichzeitig im Browser auf Rechner, Tablet oder Smartphone unter https://ctm.mountainstack.dev. Bürger haben keinen Zugang.

Diese Spezifikation richtet sich an Eigentümer und Betriebsteam. Sie sollen vor dem Bau der Infrastruktur wissen, was das kürzere Zeitfenster im Jahr kostet und ob 200 Euro brutto reichen.

**Heute** beschreiben README und Hosting-Dateien einen Betrieb mit nginx, Docker und SQLite. Der Build veröffentlicht nur ein Container-Image.

**Rechenbasis** ist die Azure-Produktion aus der freigegebenen Saisonplanung (Issue 54, Revision 2): eine warme Container-App, ein PostgreSQL-Server nur in der Saison und ein getrennter, geschützter Dauerbestand für Sicherungen und Schlüssel. Die Infrastruktur steht im Terraform-Format und läuft mit OpenTofu. Rechenregion ist West Europe als Schätzung. Daran ändert dieser Entwurf nichts.

## Umfang und Abgrenzung

Im Umfang des Pakets:

- ein neuer Abschnitt in AC5 der Projektanalyse für das Saisonfenster 20.12.2026 bis 12.01.2027
- die Erweiterung der vorhandenen Nachrechnung, die alte und neue Rechnung prüft
- ein Abgleich mit der Saisonplanung in der Projektanalyse

Nicht im Umfang sind ein Vergleich oder Wechsel der Werkzeuge, weitere Umgebungen, ganzjähriger Betrieb, ein Bürgerportal, Anmelde- und Notfalldesign samt Mockup, jede Umsetzung und Automatisierung, Buchung, Bereitstellung, Löschung und Betrieb mit echten Daten.

## Ablauf

### Das Jahr im neuen Kalender

```text
Modelljahr 1.12.2026 bis 30.11.2027, 365 Tage

19.12.      Aufbau 24 h, Funktionstest, Zugang noch zu
20.12. 0:00 Zugang offen
  |<-- Dezember: 12 Tage, 288 h -->|<-- Januar: 12 Tage, 288 h -->|
  | Tagessicherung, Sicherung vor jedem Update                     |
13.01. 0:00 Zugang zu, Abschlusssicherung, Probe 12 h parallel
            zur Quelle 24 h, danach Abbau
14.01. bis 18.12.  kein Server; Monatsprüfung; Jahresprobe 23.11.

Übrige Tage im Modelljahr: 365 - 24 = 341
```

Erreichbar ist CTM 576 Stunden. Darin steckt die aktive Nutzung, der Rest ist Bereitschaft der warmen App. Aufbau, Abschluss, Abbau und Proben liegen außerhalb dieser 576 Stunden und stehen in eigenen Zeilen. Der Dauerbestand läuft alle 365 Tage.

Die Zeitansätze aus der Saisonplanung gelten weiter, nur an den neuen Kalender angepasst: 24 Stunden Aufbau am 19.12., 24 Stunden Quelle am 13.01., darin parallel 12 Stunden Abschlussprobe, 12 Stunden Jahresprobe am 23.11. Laufen zwei Server gleichzeitig, zählen beide. Damit ergeben sich 576 + 48 + 24 = 648 Serverstunden im Jahr. Das Paket begründet diese Werte und die aktive Nutzung neu und darf sie anpassen.

### Was die Rechnung enthält

Das Paket rechnet für drei gleichzeitige Sitzungen. Es nutzt die Tarife vom 15.12.2026 aus AC5 und den Kurs 1 EUR = 1,0733 USD und ergänzt fehlende Tarife mit Quelle und Abrufdatum. Jeder Tarif steht einmal mit Einheit, Menge und Rechenweg. Die Freimengen der App rechnet es je Kalendermonat genau einmal an, zuerst auf aktive Nutzung. Aufbau am 19.12. und Saison im Dezember teilen sich also die Dezember-Freimenge.

Posten:

- App mit Bereitschaft und aktiver Nutzung, je Monat
- Datenbank mit Speicher für Saison, Übergang und Proben
- Dauerbestand mit Sicherungsablage, Schlüsseln und Nebendiensten
- verschlüsselte Sicherungen, getrennt nach Abholdaten und Folgejahresbestand, einschließlich Überlappung: Die Abholdaten der Vorsaison liegen bis 31. Januar neben denen der laufenden Saison
- Wiederherstellung und Proben
- Zugang mit Zertifikat, DNS und möglichen Microsoft-Lizenzen

Am Ende stehen Jahresnetto, 19 % Umsatzsteuer auf die Jahressumme, brutto, eine begründete Reserve und die Differenz 200 Euro minus Jahressumme mit Reserve. Beträge werden je Posten auf Cent gerundet.

### Unbekannte Kosten

Ob für die Microsoft-Anmeldung Lizenzen je Person anfallen, ist offen, ebenso die Zahl der Konten insgesamt. Diese Zahl ist nicht die Zahl der gleichzeitigen Sitzungen. Die Rechnung weist solche Kosten als Spanne aus, bei Bedarf als Betrag je Konto mal Kontenzahl, und zeigt die Kontenzahl, bei der das Budget erreicht ist, sobald ein Preis je Konto bekannt ist. Solange die Obergrenze offen ist, behauptet sie nicht, dass das Budget hält. Ein unbekannter Betrag mit null fällt in der Nachrechnung als Fehler auf.

### Nachrechnung

Die vorhandene Nachrechnung prüft den Abschnitt aus Issue 51 weiter unverändert. Zusätzlich zählt sie den neuen Kalender selbst aus den Datumsgrenzen, rechnet jede Zeile aus Menge und Tarif nach und meldet jede falsche Zeile mit Soll, Ist und Fehlerstatus. Mehr aktive als erreichbare Stunden weist sie zurück. Fehlerfälle prüft sie an geänderten Prüfkopien des Dokuments. Sie läuft wie heute lokal über die .NET-Kommandozeile, die CI-Abläufe ändern sich nicht.

### Abgleich mit der Saisonplanung

Das Paket schreibt in die Projektanalyse, welche Aussagen der Saisonplanung (Issue 54) sich ändern. Der Abgleich ist die Grundlage für die beiden späteren Umsetzungspakete.

| Bisher in der Saisonplanung | Neu |
| --- | --- |
| Saison 1.12. bis 11.1., 42 Tage, 1.008 h | 20.12. bis 12.01., 24 Tage, 576 h |
| Kosten 189,84 € brutto mit Reserve | neue Rechnung; 189,84 € und 1.079,34 € nur als Vergleich |
| Aufbau 30.11., Öffnen 1.12. 0:00 | Aufbau vor dem 20.12., Öffnen 20.12. 0:00 mit der neuesten erfolgreichen Version |
| Tagessicherung 1.12. bis 11.1. | 20.12. bis 12.01., zusätzlich vor jedem Update |
| Abschluss 12.1. 0:00 | Schließen 13.01. 0:00, Abschlusssicherung, Probe, dann Abbau |
| Wiederanlauf mit allen Daten der Vorsaison | Abholungsliste beginnt leer, auch wenn die Sicherung besteht; Straßen, Annahmestellen, Touren mit Straßenzuordnungen und Team bleiben; Konten und Rechte erst nach Prüfung |
| Probe vergleicht den ganzen Bestand | bleibt so; die isolierte Probe prüft den alten Stand vollständig |
| Aufbewahrung offen | ein Jahr, Stichtag 31. Januar; Rechengröße für 2026/27: bis einschließlich 31.01.2028, Löschung ab 01.02.2028 |
| kein Lauf löscht eine Sicherung | gilt weiter, bis Sie die Löschung eigens freigeben |
| Anmeldeverfahren nicht im Umfang | Ziel Microsoft-Anmeldung; Design und Einrichtung offen, siehe unten |
| Fehlgeschlagene Probe erhält die Quelle | bleibt: Quelle erhalten, Zugang geschlossen |

Die Abholdaten und ihre Kopien werden getrennt vom Folgejahresbestand und verschlüsselt gesichert.

Als späterer Zielzustand, für den hier kein Paket entsteht:

- Regulär melden sich nur einzeln vorab zugelassene Microsoft-Dienstkonten der Domäne feuerwehr-traunstein.de an. Die Zuordnung zum CTM-Konto läuft über Mandant und unveränderliche Konto-ID.
- Die Orga vergibt Fachrechte im CTM, und das CTM prüft sie bei jeder Fachaktion. Ohne Fachrechte bleiben nur Profil und Abmeldung.
- Empfohlen ist ein Notfallzugang, der unabhängig von Microsoft nur den Orga-Zugang wiederherstellt.
- Vor echten Daten werden HTTPS, aktive Rollen, regulärer Orga-Zugang und Notfallzugang geprüft.
- In der Saison spielt der Betrieb erfolgreiche Builds von main automatisch ein: vorher sichern, danach den Betrieb prüfen, bei Fehlern zum letzten funktionierenden Stand zurück.

## Entscheidungen

### Mit dieser Freigabe

- Die Kostenrechnung für 24 Tage kommt vor den beiden Umsetzungspaketen und ist das einzige neue Paket.
- Rechenregion West Europe als Schätzung, Budget 200 Euro brutto, netto mit ausgewiesen.
- Unbekannte Kosten bleiben als offene Spanne sichtbar und zählen nie als null.
- Neue Saisons beginnen mit null Vorjahresabholungen.
- Für die Kosten gilt die Aufbewahrung bis einschließlich 31.01.2028 für die Saison 2026/27.

Nicht freigegeben werden Ausgaben, Bereitstellung, Löschungen und Betrieb mit echten Daten.

### Offen, in eigenen Entscheidungen

- Anmeldedesign mit klickbarem Mockup, darin: Notfallzugang nur für den Orga-Zugang (empfohlen) oder mit vollen Orga-Rechten, und wer ihn aktivieren darf.
- Welcher Microsoft-Mandant die Dienstkonten führt, ob Konten einzeln vorab zugelassen werden (empfohlen) und bei Lizenzen je Person, wie viele Konten es insgesamt gibt.
- Löschstichtag: Löschung ab 01.02.2028 (empfohlen und hier gerechnet) oder schon am 31.01.2028. Die Löschung selbst braucht Ihre eigene Freigabe.
- Die Szenarien der Saisonplanung mit 1. Dezember, 11. Januar und voller Übernahme der Abholungen passen die beiden Umsetzungspakete vor ihrer Freigabe an den Abgleich an.

## Arbeitspakete

**P1 · Saisonkosten für 24 Tage nachrechnen und Betriebsdokumentation abgleichen (Stufe M, ohne Vorgänger).** Neuer Abschnitt in AC5 der Projektanalyse mit Kalender, Mengen, Tarifen, offenen Spannen und Budgetabstand; erweiterte Nachrechnung mit Fehlerfällen; Abgleich mit der Saisonplanung. Abnahme über die zwölf Beispiele des Pakets. Stufe M, weil nur Dokumentation und ein Prüfskript betroffen sind.

Danach folgen unverändert die beiden Pakete der Saisonplanung: Infrastruktur und Schutz des Dauerbestands (Issue 58) und danach Sicherung, Abbau und Wiederanlauf (Issue 59). Jedes braucht die geprüfte neue Rechnung und seine eigene Freigabe. Dieser Entwurf legt keine Kopie davon an.

| Kriterium im Issue | Anforderungen | Paket |
| --- | --- | --- |
| AC1 Kalender und Stunden | Saisonfenster vom 20. Dezember bis 12. Januar in der Kostenrechnung; Betriebsphasen außerhalb der Erreichbarkeit; Frühere Kostenrechnungen bleiben erhalten | P1 |
| AC2 Jahressumme und Budget | Nachrechenbare Jahreskosten für drei Sitzungen; Sicherungen mit einem Jahr Aufbewahrung; Offene Kosten bleiben sichtbar | P1 |
| AC3 Abgleich mit der Saisonplanung | Abgleich mit der Saisonplanung aus Issue 54 | P1 |
