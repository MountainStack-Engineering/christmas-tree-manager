## Kurz gesagt

Die Feuerwehr Traunstein nutzt CTM nur vom 1. Dezember bis einschließlich 11. Januar. Dieser Entwurf plant, App und Datenbank in Azure danach abzubauen und vor der nächsten Saison aus einer geprüften Sicherung wiederherzustellen. Gebaut wird später in zwei Paketen.

Was es bringt: Im Modelljahr kostet der Betrieb 153,27 Euro brutto statt 1.079,34 Euro mit ganzjähriger Datenbank. Mit 36,57 Euro Reserve sind es 189,84 Euro, also 889,50 Euro oder 82,4 Prozent weniger. Außerhalb der Saison bleiben netto 8,93 Euro für Ablage, Schlüssel und drei kurze Servereinsätze.

Das sollten Sie wissen:

- Dauerhaft und gegen Löschen geschützt bleiben nur Sicherungsablage, Schlüssel, Anwendungsschlüssel, Infrastrukturzustand und Domainname.
- Abgebaut wird erst, wenn die Abschlusssicherung in einer leeren Probe unverändert wieder auftaucht; sonst bleibt die alte Datenbank, und das Betriebsteam wird alarmiert.
- Jeden November wird ohne alten Server wiederhergestellt und gemessen, mit Anmeldung, Rechten und Export.
- Der Zugang öffnet erst nach bestandenem Aufbau, Wiederherstellung, beiden Migrationen und Funktionstests.
- Ausgangspunkt ist ein schon nach PostgreSQL übernommener Bestand; heute läuft CTM mit SQLite in Docker.
- Technik: zwei neue Azure-Bausteine in der App, damit Anmeldungen einen Neuaufbau überstehen, und automatische Läufe im CTM-Projekt auf der vorhandenen CI-Plattform.

Nicht dabei: die Erstübernahme aus SQLite, ein neues Anmeldeverfahren, Umbau gemeinsamer Infrastruktur und jeder echte Lauf in Azure. Die Freigabe gibt weder Geld noch eine Löschung noch den Produktivbetrieb frei.

Offen für Sie, mit Vorschlägen: Aufbewahrung der Sicherungen, höchster Datenverlust und höchste Ausfalldauer.

Risiko: Nach dem Abbau ist die Sicherung der einzige Datenbestand; ist sie nicht einspielbar, sind die Daten verloren. Änderungen an den CI-Abläufen brauchen später Ihre gesonderte Freigabe. Vor echten Daten muss das Startprotokoll bereinigt sein.

Ich empfehle, den Entwurf mit Kriterien, Technik und Architekturskizze als Einheit freizugeben.

## Ziel und Nutzer

CTM soll in der Saison wie geplant laufen und außerhalb der Saison fast nichts kosten. Kein Datensatz, kein Konto und keine Zuordnung darf dabei verloren gehen.

Nutzer sind die Feuerwehr Traunstein mit Orga, Annahme und Tourteams. Das Kostenmodell rechnet mit höchstens drei gleichzeitig angemeldeten Personen. Wie viele Personen insgesamt ein Konto haben, ist nicht bekannt. Diese Spezifikation richtet sich an Eigentümer und Betriebsteam.

**Ist-Betrieb** laut README und Hosting-Dateien: Der Browser erreicht CTM über HTTPS bei nginx, das WebSockets an einen Docker-Container weiterreicht. CTM hat eine eigene Anmeldung. Fach- und Kontodaten liegen in einer SQLite-Datei in einem eingehängten Ordner.

**Zielbild** aus der Kostenrechnung zu Issue 51: In der Saison eine warme Replik in Azure Container Apps (Consumption, 0,5 vCPU, 1 GiB) und PostgreSQL Flexible Server B2afs v2 mit 32 GiB, Rechenregion West Europe als Schätzung. Diese Größen bleiben gleich. Neu ist nur, dass Server und Speicher außerhalb der Saison fehlen.

**Zeiten:** Die Saison reicht vom 1. Dezember 0:00 Uhr bis 11. Januar 24:00 Uhr, beide Tage eingeschlossen: 42 Tage oder 1.008 Stunden. Die Ruhezeit vom 12. Januar bis 30. November hat 323 Tage. Der 12. Januar (Abschluss) und der 30. November (Aufbau) liegen in der Ruhezeit.

## Umfang und Abgrenzung

Im Umfang der späteren Umsetzung ist, was die beiden Arbeitspakete unten nennen: Infrastruktur, Schlüsselring der App, die Abläufe des Jahres, Kostenrechnung und Betriebshandbuch.

Nicht im Umfang und jeweils eigene Entscheidungen sind die Erstübernahme aus SQLite, ein Wechsel des Anmeldeverfahrens, Änderungen an gemeinsamer Infrastruktur von MountainStack, andere Plattformen oder Regionen und jede produktive Ausführung. Die Bereinigung der Startprotokolle bleibt bei Issue 50 und muss vor einem Betrieb mit echten Daten nachgewiesen sein.

## Ablauf

### Was bleibt und was geht

```text
DAUERHAFT  eigene Zustandsablage, Löschsperre, Betriebsteam
+--------------------------------------------------------------+
| Sicherungsablage  Tages- und Abschlusssicherungen, Manifeste |
|                   Anwendungsschlüsselring, Zustandsablagen   |
| Schlüsseltresor   Sicherungsschlüssel mit allen Versionen    |
| DNS-Eintrag       in der vorhandenen Zone                    |
+--------------------------------------------------------------+
     ^ schreibt Sicherungen          | liefert Sicherung und
     |                               v Schlüssel
SAISONAL  eigene Zustandsablage, vom Aufbau 30.11. bis Abbau 12.1.
+--------------------------------------------------------------+
| Container-App mit Umgebung ----> PostgreSQL-Server, 32 GiB   |
| Netz- und Firewallregeln, Laufzeitüberwachung, Warnregeln    |
+--------------------------------------------------------------+
PROBE  eigene Zustandsablage, nur für Stunden
+--------------------------------------------------------------+
| leerer Probeserver, bei Bedarf Probe-App, ohne Weg zur App   |
+--------------------------------------------------------------+
GEMEINSAM  nur genutzt, nie von CTM verwaltet
  Ablaufumgebung, Alarmweg, DNS-Zone (MountainStack, wenn
  bestätigt), Image-Ablage auf Docker Hub
```

| Ressource | Schutz | Wiederherstellung | Verantwortlich |
| --- | --- | --- | --- |
| Sicherungsablage | Löschsperre, keine Löschregel | Versionierung, gelöschte Blobs und Container 30 Tage | Betriebsteam |
| Schlüsseltresor | Löschsperre, Bereinigungsschutz | Versionen bleiben aktiv, solange eine Sicherung sie braucht; Tresor 90 Tage | Betriebsteam |
| Anwendungsschlüsselring | im Tresor geschützt | wie Sicherungsablage | Betriebsteam |
| Zustandsablagen | Sperre während eines Laufs | wie Sicherungsablage | Betriebsteam |
| DNS-Eintrag | nur im Dauerzustand | fehlt er, legt der nächste Plan des Dauerzustands nur diesen Namen aus Code und versioniertem Zustand neu an; andere Einträge der Zone bleiben unberührt | Betriebsteam, Zugang vom Zoneninhaber |

Der Abbau löscht nur, was in der saisonalen Ablage steht und als saisonal markiert ist. Vor jedem Löschen prüft er die Liste gegen Dauerbestand und gemeinsame Dienste; ist die Schnittmenge nicht leer, hält er an. Beispielplan: Er löscht App-Umgebung, App, PostgreSQL-Server samt Speicher, Firewallregel und Warnregel, also fünf Ressourcen. Sicherungsablage, Tresor, Schlüsselring, Zustandsablagen, DNS-Eintrag und alle gemeinsamen Dienste fehlen in der Liste; die Schnittmenge ist leer. Gemeinsame Dienste nutzt CTM nur, wenn das Betriebsteam sie als verfügbar und freigegeben einträgt. Fehlt ein Dienst, hält der betroffene Lauf vor jeder Änderung an und meldet ihn. Der DNS-Eintrag zeigt in der Ruhezeit auf nichts Erreichbares; der Aufbau setzt ihn auf die neue App.

### Jahreslauf

```text
1.12. 0:00                         11.1. 24:00
  |<------- Saison: 42 Tage, 1.008 h ------->|
  | App offen, Sicherung täglich 2:00 Uhr,   |
  | Überwachung mit Alarm                    |
                                       12.1.  Sperre 0:00, Abschluss-
                                              sicherung, Probe 12 h,
                                              Abbau; Quelle 24 h
13.1. bis 22.11.  kein Server; Prüfung am ersten Montag im Monat
23.11.            Jahresprobe ohne alten Server, 12 h
30.11.            Aufbau, Einspielen, Migrationen, Funktionstests,
                  Server 24 h; Öffnen am 1.12. um 0:00 Uhr
```

### Phasen, Abbruch und Wiederholung

Jeder Abbruch alarmiert das Betriebsteam mit Phase, Schritt und Grund.

| Phase | Auslöser und Vorbedingung | Erfolg | Abbruch: sicherer Zustand | Erneuter Lauf |
| --- | --- | --- | --- | --- |
| Tagessicherung | täglich 2:00 Uhr in der Saison | neue verschlüsselte Sicherung mit Manifest | App bleibt offen, alte Sicherungen unverändert; Alarm, sobald die letzte Sicherung älter als 26 h ist | jederzeit, neuer Name, überschreibt nie |
| Abschluss | 12.1. 0:00 Uhr, Dienste bestätigt | neue Schreibzugriffe sofort abgewiesen, begonnene Änderungen bis 0:15 Uhr fertig, dann Datenbank nur lesend und Abschlusssicherung mit Manifest | Quelle bleibt, App geschlossen; ist um 0:15 Uhr noch eine Änderung offen, keine Sicherung und kein Abbau | Sperre ununterbrochen: Sicherung weiter nutzbar; nach neuen Schreibzugriffen: neue Sperre und Sicherung |
| Probe und Abbau | jüngste Sicherung, Sperre ununterbrochen, Schlüssel verfügbar | Abgleich ohne Abweichung, Nachweis gespeichert, saisonaler Bestand gelöscht | Quelle mit Speicher bleibt, App geschlossen, Probe entfernt | neue Probe mit neuem Probeserver |
| Monatsprüfung | erster Montag 6:00 Uhr, kein Server nötig | Sicherung, Prüfsumme, Schutz und Schlüssel bestätigt | nichts geändert | jederzeit, nur lesend |
| Jahresprobe | 23.11., jüngste Abschlusssicherung | Dauer gemessen, Abgleich, Anmeldung, Rechte und Export bestanden, Probe entfernt | nur Probe-Ressourcen betroffen; Reste mit Kosten je Tag gemeldet | jederzeit vor dem Aufbau |
| Aufbau | 30.11., Abschlusssicherung mit bestandener Probe, Dienste bestätigt | Funktionstest am geschlossenen Ziel bestanden; Zugang öffnet am 1.12. um 0:00 Uhr | Zugang geschlossen, Ressourcen bleiben zur Fehlersuche | spielt nur in leere Datenbank ein; überspringt ein vollständiges Einspielen derselben Sicherung; hält bei jedem anderen Inhalt an |

Der Abgleich vergleicht Datensätze je Tabelle, Beziehungen wie Abholungen je Straße, Rollen je Konto, Rechte je Rolle und Touren je Konto sowie Summen von Bäumen, Beträgen und Zettelzahlen. Konten samt Passwort-Hashes bleiben gleich, also gelten die bisherigen Passwörter. Die Jahresprobe prüft zusätzlich mit Prüfkonten, die es nur in der Probekopie gibt, erlaubte und verweigerte Exporte nach den Rollenrechten.

Fach- und Kontodaten haben je einen eigenen Datenkontext mit derselben Verbindung. Der Aufbau migriert und prüft sie getrennt. Ein App-Start ohne Fehler zählt nicht, weil der Start Migrationsfehler heute stumm abfängt. Vor dem Öffnen prüft im Funktionstest ein Prüfkonto der Tour Nord am geschlossenen Ziel: Tour Nord druckbar, Tour Süd und Export verweigert. Danach wird es gelöscht, und die Zählwerte entsprechen wieder dem Manifest. Jedes andere Ergebnis hält den Zugang geschlossen.

### Technik

Die Infrastruktur steht als Code im Terraform-Format und läuft mit OpenTofu. Die Zustandsablagen liegen in der Sicherungsablage; diese wird einmalig angelegt und dann vom Dauerzustand verwaltet. Die Abläufe sind geplante Läufe im CTM-Repository auf der vorhandenen CI-Plattform. Sie melden sich ohne gespeichertes Passwort bei Azure an. Die Sicherung ist ein logischer PostgreSQL-Export, verschlüsselt mit einem Datenschlüssel, den der Sicherungsschlüssel im Tresor schützt. Sie lässt sich also ohne den alten Server einspielen. Migrationen laufen je Datenkontext als eigenes Migrationspaket von Entity Framework.

## Kosten

Rechenbasis sind die Kostenrechnung zu Issue 51 in der Projektanalyse und ihre Tarife vom 15.12.2026: Kurs 1 EUR = 1,0733 USD (EZB), PostgreSQL 0,10296 USD je Serverstunde, Speicher 0,1369 USD je GiB-Monat, Hot-LRS-Blob 0,0196 USD je GB-Monat, Tresor 0,03 USD je 10.000 Operationen, Container Apps idle 0,000004 USD je vCPU-s und GiB-s. Freimengen von dort: Container Apps je Monat 180.000 vCPU-s, 360.000 GiB-s und 2 Mio. Anfragen, Logs 5 GB, Egress 100 GB, Sicherungsspeicher bis 32 GiB.

Zusätzliche Tarife, abgerufen am 16.12.2026 über die öffentliche Azure Retail Prices API (West Europe, Consumption, USD). Alle galten schon vor dem 15.12.2026:

| Tarif | meterId | Einheit | USD | gültig ab |
| --- | --- | --- | ---: | --- |
| Hot LRS Write Operations | 15adff7b-0dab-4c00-889d-caa6d4fb31bb | 10.000 | 0,054 | 09.05.2016 |
| Hot Read Operations | 36c961e5-3c53-4481-b339-a10c6fe0f491 | 10.000 | 0,0043 | 09.05.2016 |
| LRS List and Create Container Operations | 4e17851a-a733-4d2f-91ce-4cabf5963024 | 10.000 | 0,054 | 01.12.2018 |
| Alerts Metric Monitored | 6860c782-bbcc-41ed-a218-fb308dd0942e | Zeitreihe und Monat | 0 bis 10, dann 0,10 | 01.02.2018 |

Saisonvariante, in USD gerechnet und je Posten auf Cent in EUR gerundet. Speichermonate nach Tagen: Saison 12 × 42/365 = 1,3808, Ruhezeit 10,6192; Server-Speicher je Stunde 32 GiB × h/730.

| Posten | Saison: Menge × Tarif | € | Ruhezeit: Menge × Tarif | € | Jahr € |
| --- | --- | ---: | --- | ---: | ---: |
| App | wie Issue 51: 18,5328 USD | 17,27 | 12.1.: 1 h idle nach der Sperre, 1.800 vCPU-s und 3.600 GiB-s × 0,000004 = 0,0216 USD; November 2 × 4 h Probe-App und Funktionstest in der Freimenge: 0 | 0,02 | 17,29 |
| Datenbank Saison und Übergang | 1.008 h × 0,10296 = 103,7837 USD | 96,70 | 48 h (12.1. Quelle 24 h, parallel zur Probe; 30.11. Aufbau 24 h) × 0,10296 = 4,9421 USD | 4,60 | 101,30 |
| Speicher Saison und Übergang | 32 × 1,3808 × 0,1369 = 6,0491 USD | 5,64 | 32 × 48/730 × 0,1369 = 0,2881 USD | 0,27 | 5,91 |
| Datenbank Proben | – | 0,00 | 24 h (12.1. 12 h, 23.11. 12 h) × 0,10296 = 2,4710 USD | 2,30 | 2,30 |
| Speicher Proben | – | 0,00 | 32 × 24/730 × 0,1369 = 0,1440 USD | 0,13 | 0,13 |
| Dauerablage 8 GB | 8 × 1,3808 × 0,0196 = 0,2165 USD | 0,20 | 8 × 10,6192 × 0,0196 = 1,6651 USD | 1,55 | 1,75 |
| Sicherungsoperationen | 10.000 Schreiben × 0,054 = 0,0540 USD | 0,05 | 10.000 Lesen × 0,0043 + 10.000 Listen × 0,054 = 0,0583 USD | 0,05 | 0,10 |
| Schlüssel | 2.000 Operationen × 0,03 = 0,0060 USD | 0,01 | 2.000 Operationen = 0,0060 USD | 0,01 | 0,02 |
| Logs, Warnregeln, Egress | unter 5 GB, höchstens 10 Zeitreihen, unter 100 GB: 0 | 0,00 | keine | 0,00 | 0,00 |
| Gemeinsame Dienste | DNS-Zone, Docker Hub, Ablaufumgebung und Alarmweg sind schon bezahlt und hier nicht angesetzt | 0,00 | wie Saison | 0,00 | 0,00 |
| **Summe netto** | | **119,87** | | **8,93** | **128,80** |

| Jahreswert | netto | 19 % USt | brutto |
| --- | ---: | ---: | ---: |
| Saisonvariante | 128,80 | 24,47 | 153,27 |
| Reserve | 30,73 | 5,84 | 36,57 |
| **Saisonvariante mit Reserve** | **159,53** | **30,31** | **189,84** |
| Ganzjährig, unverändert aus Issue 51 | 907,01 | 172,33 | 1.079,34 |
| **Ersparnis** | **747,48** | | **889,50 (82,4 %)** |

Nachrechnung: 119,87 + 8,93 = 128,80; 128,80 × 0,19 = 24,472, gerundet 24,47; 128,80 + 24,47 = 153,27. Reserve 30,73 × 1,19 = 36,57. 153,27 + 36,57 = 189,84. 1.079,34 − 189,84 = 889,50; 889,50 ÷ 1.079,34 = 0,8241. Server und Speicher stehen 1.008 + 48 + 24 = 1.080 Stunden statt 8.760. Steuer ist auf die Jahressumme gerechnet; je Spalte gerundet ergäbe sich ein Cent mehr.

**Schätzungen:** 8 GB Dauerablage, die Zahl der Operationen, 1 h Nachlauf am 12.1., je 4 h Probe-App und Funktionstest, 24 h Quelle und 24 h Aufbau. Die 24 Probestunden teilen sich auf zwei halbe Tage für Einspielen, Abgleich und Aufräumen. Der frühere Vierstundentest aus Issue 51 zählt nur im Vergleich.

**Reserve:** Den Betrag von 36,57 Euro übernehme ich aus der Vorlage im Issue. Er deckt rund 300 Stunden Server mit Speicher (30,73 ÷ 0,10152 Euro je Stunde), also gut zwölf Tage, in denen die Quelle nach einer misslungenen Probe weiterläuft.

**Abweichungen:** Zur Vorlage gibt es keine. Gegenüber Issue 51 ändern sich netto: Datenbankstunden −736,74, Speicher −42,94, alter Wiederherstellungstest −0,41, App +0,02, Dauerablage, Operationen und Schlüssel +1,86 statt 0,01 für den Schlüsselring. 907,01 − 736,74 − 42,94 − 0,41 + 0,02 + 1,86 = 128,80.

## Entscheidungen

### Mit dieser Freigabe

- Saison und Ruhezeit wie oben, Abschluss am 12. Januar, Aufbau am 30. November, Öffnen am 1. Dezember um 0:00 Uhr.
- Die oben gezeigte Trennung von Dauerbestand, Saison und Probe samt Schutz.
- Abbau nur nach bestandener Probe; jeder Fehler erhält die Quelle und hält den Zugang geschlossen.
- Technik: OpenTofu, logische verschlüsselte Sicherung, Schlüssel nur im Tresor, Migrationen je Datenkontext, geplante Läufe im CTM-Repository.
- Zwei neue Azure-Pakete in der App für den Anwendungsschlüsselring, nur mit Azure-Konfiguration aktiv; ohne sie läuft die App wie heute.
- Annahmen, die sich später leicht ändern lassen: Sicherung um 2:00 Uhr, Alarm, sobald die letzte Sicherung älter als 26 h oder die App 5 Minuten nicht bereit ist, 15 Minuten für begonnene Änderungen, Monatsprüfung am ersten Montag, Jahresprobe am 23. November, 30 Tage Wiederherstellung gelöschter Blobs.

Nicht freigegeben werden Ausgaben, Löschungen und Läufe in Azure. Der erste echte Abschluss und der erste echte Aufbau brauchen je Ihre eigene Entscheidung.

### Offen für Sie

Diese drei Punkte bleiben offen. Bis Sie entscheiden, löscht kein Lauf eine Sicherung, und gemessene Werte werden nur gemeldet. Unabhängig davon bleiben die letzte benötigte Sicherung und ihre Schlüsselversion immer erhalten, bis eine neuere Sicherung ihre Probe bestanden hat.

| Punkt | Vorschlag | Folgen für Kosten und Messung |
| --- | --- | --- |
| Aufbewahrung | Abschlusssicherungen der letzten zwei Saisons, Tagessicherungen bis 30 Tage nach Saisonende. | Jedes weitere GB kostet rund 0,22 Euro im Jahr. Die Monatsprüfung zählt Sicherungen je Alter. |
| Höchster Datenverlust | 24 Stunden als Diskussionsgrundlage aus der Projektanalyse; in der Saison deckt der Server selbst kleinere Verluste über 7 Tage Zeitpunkt-Wiederherstellung ab. | Tägliche Sicherung genügt. Kürzer heißt häufiger sichern, wenige Cent mehr. Gemessen wird das Alter der letzten Sicherung. |
| Wiederanlaufzeit | 4 Stunden als Diskussionsgrundlage aus der Projektanalyse. | Die Jahresprobe misst sie. Deutlich kürzer ginge nur mit stehendem Ersatzserver, rund 2,44 Euro netto je Tag. |

## Arbeitspakete

Die Pakete bauen und testen die Abläufe. Sie führen nichts in Azure aus.

**P1 · Dauerhafte und saisonale CTM-Infrastruktur trennen (Stufe L, ohne Vorgänger).** Infrastrukturbeschreibung mit getrennten Zustandsablagen, Schutz des Dauerbestands, Kostenart je Ressource, Prüfung des Abbauplans, Prüfung gemeinsamer Dienste, Anwendungsschlüsselring in der Dauerablage, Wiederherstellung des DNS-Eintrags aus dem Dauerzustand, Warnregel für eine ausbleibende Tagessicherung, Saisonvariante der Kostenrechnung mit Nachrechnung und Betriebshandbuch. Nachweis durch Beispielpläne ohne Azure-Zugang, die geschützte Ressourcen nie berühren, und durch App-Tests mit und ohne Azure-Konfiguration. Stufe L, weil das Paket Infrastruktur festlegt und den Schutz des einzigen Datenbestands trägt, der nach dem Abbau bleibt. Abnahme: die zwölf Beispiele des Pakets. Nicht dabei: echte Azure-Ressourcen und die Abläufe aus P2.

**P2 · Sicherung, Proben, Abbau und Wiederanlauf automatisieren (Stufe L, nach P1).** Tagessicherung, Abschluss mit Sperre und Frist für begonnene Änderungen, Probe und Abbau, Monatsprüfung, Jahresprobe und Aufbau mit getrennten Migrationen, mit Alarm, Rückweg und Wiederholung. Nachweis durch wiederholbare synthetische Proben gegen ein lokales PostgreSQL und eine nachgebildete Blob-Ablage, mit eingespeisten Fehlern. Stufe L, weil ein Fehler Daten verlieren oder falsche Zugriffsrechte freischalten kann. Abnahme: die zwölf Beispiele des Pakets. Nicht dabei: echte Läufe, Löschen nach einer Frist und Ziele für Datenverlust oder Wiederanlauf als Sperre.

Voraussetzung für beide: Ihre gemeinsame Freigabe von Kriterien, Technik und Architekturskizze dieses Entwurfs und Ihre gesonderte Freigabe für Änderungen an den CI-Abläufen. Zwei Pakete, weil eines allein für eine Prüfung zu groß wäre und P2 den geschützten Dauerbestand aus P1 voraussetzt.

| Kriterium im Issue | Anforderungen | Paket |
| --- | --- | --- |
| 1 Jahresrechnung | Nachrechenbare Saisonkosten | P1 |
| 2 Nachrechnung | Nachrechenbare Saisonkosten | P1 |
| 3 Dauerbestand und Abbaugrenzen | Getrennte Dauer- und Saisonressourcen; Schutz des Dauerbestands; Anwendungsschlüsselring in der Dauerablage; Gemeinsame Dienste nur nach Bestätigung | P1 |
| 4 Saisonbetrieb und Abschluss | Täglich gesicherter Saisonbetrieb (Warnregel in P1); Schreibsperre und Abschlusssicherung; Abbau nur nach bestandener Probe | P1, P2 |
| 5 Ruhezeit und Jahresprobe | Prüfungen in der Ruhezeit; Jährliche Wiederherstellungsprobe | P2 |
| 6 Wiederanlauf und offene Ziele | Wiederanlauf zum 1. Dezember; Wiederholbarer Aufbau; Getrennt geprüfte Migrationen; offene Punkte oben | P2 |
