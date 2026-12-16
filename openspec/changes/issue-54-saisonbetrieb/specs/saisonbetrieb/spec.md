## Purpose

CTM läuft in Azure nur in der Saison vom 1. Dezember bis einschließlich 11. Januar. Danach baut der Betrieb App und Datenbank ab und stellt sie vor der nächsten Saison aus einer geprüften Sicherung wieder her. Dauerhaft bleiben nur geschützte Sicherungen, Schlüssel und Verwaltungsdaten. Diese Fähigkeit beschreibt Kosten, Trennung der Ressourcen und den Jahresablauf mit seinen Sperren und Rückwegen.

## ADDED Requirements

### Requirement: Nachrechenbare Saisonkosten

Die Betriebsdokumentation enthält (MUST) neben der unveränderten ganzjährigen Rechnung (1.079,34 € brutto) die Saisonvariante mit den Tarifen vom 15.12.2026, dem Kurs 1 EUR = 1,0733 USD, den Freimengen und 19 % Umsatzsteuer. Außerhalb der Saison stehen Server und DB-Speicher nur in 48 Übergangs- und 24 Probestunden. Eine Nachrechnung prüft jede Zeile aus Menge und Tarif, rundet je Posten auf Cent, prüft netto, Steuer, brutto, Reserve und Ersparnis und nennt jede Abweichung.

#### Scenario: Saisonvariante ergibt die Vorlage

- **GIVEN** die Betriebsdokumentation enthält die Saisonvariante mit 42 Betriebstagen (1.008 Stunden, davon 184 aktiv und 824 idle), 323 Ruhetagen, 48 Übergangs- und 24 Probestunden für Server und Speicher, 8 GB Dauerablage und den Tarifen vom 15.12.2026
- **WHEN** die Nachrechnung läuft
- **THEN** sie meldet 128,80 € netto, 24,47 € Umsatzsteuer, 153,27 € brutto, 36,57 € Reserve und 189,84 € gesamt
- **AND** gegenüber 1.079,34 € brutto eine Ersparnis von 889,50 € (82,4 %) und endet erfolgreich

#### Scenario: Falsche Zeile fällt auf

- **GIVEN** in der Saisonvariante stehen bei „Datenbank Proben“ 30 statt 24 Stunden, der Betrag ist unverändert 2,30 €
- **WHEN** die Nachrechnung läuft
- **THEN** sie meldet für „Datenbank Proben“ erwartet 2,88 €, gefunden 2,30 €
- **AND** sie endet mit Fehler

### Requirement: Getrennte Dauer- und Saisonressourcen

CTM führt (MUST) Dauerbestand (Sicherungsablage mit Schlüsselring und Zustandsablagen, Schlüsseltresor, DNS-Eintrag), Saison (App mit Umgebung, PostgreSQL-Server samt Speicher, Netzregeln, Überwachung) und Probe in getrennten Zustandsablagen. Jede Ressource trägt ihre Kostenart. Gemeinsame Dienste stehen in keiner CTM-Ablage. Vor jedem Löschen prüft der Lauf die Löschliste gegen Dauerbestand und gemeinsame Dienste. Bei Treffer oder fehlender Kostenart hält er ohne Änderung an und alarmiert.

#### Scenario: Beispielabbau lässt Dauerbestand unberührt

- **GIVEN** eine Beispielumgebung mit dauerhaft ctm-dauer-sicherung, ctm-dauer-schluessel und dem DNS-Eintrag ctm.beispiel.de, saisonal ctm-saison-umgebung, ctm-saison-app, ctm-saison-pg mit 32 GiB, der Firewallregel ctm-saison-fw und der Warnregel ctm-saison-warnung, dazu der gemeinsame Alarmweg von MountainStack
- **WHEN** der Abbauplan erstellt und geprüft wird
- **THEN** er löscht genau ctm-saison-umgebung, ctm-saison-app, ctm-saison-pg samt Speicher, ctm-saison-fw und ctm-saison-warnung
- **AND** die Schnittmenge mit Dauerbestand und gemeinsamen Diensten ist leer, und die Prüfung meldet „Abbauplan geprüft: 5 saisonale Ressourcen, 0 geschützte.“

#### Scenario: Abbauplan mit geschützter Ressource wird abgelehnt

- **GIVEN** ctm-dauer-sicherung ist versehentlich in die saisonale Zustandsablage geraten
- **WHEN** der Abbau seinen Plan prüft
- **THEN** er hält vor jedem Löschen an und alarmiert „Abbau angehalten: ctm-dauer-sicherung ist geschützt.“
- **AND** keine Ressource ist gelöscht

#### Scenario: Ressource ohne Kostenart wird abgelehnt

- **GIVEN** der saisonale Plan enthält die Warnregel ctm-saison-cpu ohne Kostenart
- **WHEN** der Plan geprüft wird
- **THEN** die Prüfung schlägt fehl mit „ctm-saison-cpu hat keine Kostenart.“
- **AND** nichts wird angelegt oder geändert

### Requirement: Schutz des Dauerbestands

Sicherungsablage und Schlüsseltresor tragen (MUST) Löschsperren. Blobs sind versioniert, gelöschte Blobs und Container 30 Tage wiederherstellbar. Der Tresor hat vorläufiges Löschen mit Bereinigungsschutz, und jede Schlüsselversion bleibt aktiv, solange eine Sicherung sie braucht. Den DNS-Eintrag beschreibt nur der Dauerzustand; fehlt er, legt dessen nächster Plan nur diesen Namen neu an. Ohne Aufbewahrungsfrist des Eigentümers löscht keine Regel und kein Lauf eine Sicherung.

#### Scenario: Plan des Dauerbestands ist geschützt

- **GIVEN** der Plan für ctm-dauer-sicherung und ctm-dauer-schluessel
- **WHEN** die Schutzprüfung ihn liest
- **THEN** sie findet Löschsperren, Blob-Versionierung, Wiederherstellung gelöschter Blobs und Container für 30 Tage sowie vorläufiges Löschen mit Bereinigungsschutz am Tresor
- **AND** derselbe Plan ohne Blob-Versionierung lässt die Prüfung mit „ctm-dauer-sicherung: Versionierung fehlt.“ fehlschlagen

#### Scenario: Ohne Aufbewahrungsentscheidung wird nichts gelöscht

- **GIVEN** keine Aufbewahrungsfrist ist eingetragen; in der Sicherungsablage liegen die Abschlusssicherungen von 2027 und 2028 und 42 Tagessicherungen der Saison 2028/29
- **WHEN** der Plan des Dauerbestands erstellt wird
- **THEN** er enthält keine Regel, die Sicherungen löscht, verschiebt oder in der Aufbewahrung begrenzt
- **AND** er löscht keine Ressource

#### Scenario: Verlorener DNS-Eintrag kommt aus dem Dauerzustand zurück

- **GIVEN** in der Zone beispiel.de fehlt der Eintrag ctm.beispiel.de; der Dauerzustand führt ihn mit dem Ziel ctm-saison-app; die Zone enthält außerdem www.beispiel.de und mail.beispiel.de
- **WHEN** der Plan des Dauerbestands erstellt wird
- **THEN** er legt genau einen Eintrag an: ctm.beispiel.de mit dem Ziel ctm-saison-app
- **AND** www.beispiel.de, mail.beispiel.de und die Zone selbst stehen nicht im Plan

### Requirement: Anwendungsschlüsselring in der Dauerablage

Ist die Azure-Konfiguration für den Schlüsselring gesetzt, legt die App (MUST) ihre Datenschutz-Schlüssel in der Sicherungsablage ab, geschützt mit einem Schlüssel aus dem Tresor. Eine neu gestartete oder neu aufgebaute App nutzt denselben Ring weiter, ausgestellte Anmeldungen bleiben gültig. Fehlt die Konfiguration, verhält sich die App wie heute im Docker-Betrieb und greift nicht auf Azure zu.

#### Scenario: Neu aufgebaute App nutzt den bisherigen Ring

- **GIVEN** die App läuft mit Azure-Konfiguration und hat ihren Schlüsselring in ctm-dauer-sicherung abgelegt; team-nord@beispiel.de ist angemeldet und hat ein Anmelde-Cookie dieser App
- **WHEN** die saisonale App gelöscht, neu aufgebaut und mit derselben Konfiguration gestartet wird
- **THEN** sie akzeptiert das Cookie, und team-nord@beispiel.de sieht Tour Nord ohne neue Anmeldung
- **AND** der Ring in ctm-dauer-sicherung enthält dieselben Schlüssel wie vorher

#### Scenario: Ohne Azure-Konfiguration läuft die App wie bisher

- **GIVEN** die App startet wie in hosting/docker-compose.yml mit SQLite-Datei und ohne Azure-Konfiguration
- **WHEN** sich orga@beispiel.de anmeldet und die Abholungsliste öffnet
- **THEN** Anmeldung und Liste funktionieren wie heute
- **AND** die App hat keine Verbindung zu Blob Storage oder zum Tresor aufgebaut

### Requirement: Gemeinsame Dienste nur nach Bestätigung

CTM nutzt (MUST) gemeinsame Dienste von MountainStack, etwa die Ablaufumgebung, den Alarmweg oder den Zugang zur DNS-Zone, nur, wenn sie in der Betriebskonfiguration als verfügbar und für CTM freigegeben eingetragen sind. Jeder Lauf prüft vor seinem ersten Eingriff, ob die von ihm benötigten Dienste eingetragen und erreichbar sind. Fehlt einer, hält der Lauf vor jeder Änderung an und meldet den Dienst. Ist der Alarmweg selbst betroffen, endet der Lauf sichtbar als fehlgeschlagen.

#### Scenario: Fehlender Dienst hält den Aufbau an

- **GIVEN** Ablaufumgebung und Alarmweg sind bestätigt, der Zugang zur DNS-Zone ist nicht eingetragen
- **WHEN** der Aufbau am 30. November 2027 startet
- **THEN** er legt nichts an und alarmiert „Aufbau angehalten: Zugang zur DNS-Zone ist für CTM nicht bestätigt.“
- **AND** der Lauf endet als fehlgeschlagen

### Requirement: Täglich gesicherter Saisonbetrieb

Vom 1. Dezember bis 11. Januar entsteht (MUST) täglich um 2:00 Uhr deutscher Zeit eine verschlüsselte logische Sicherung beider Datenkontexte unter neuem Namen. Ihr Manifest nennt Zeitpunkt, Migrationsstand, Prüfsumme, Schlüsselversion und Zählwerte. Die Überwachung prüft App-Bereitschaft, Fehlerantworten, CPU-Guthaben und Speicher der Datenbank. Ist die letzte Sicherung älter als 26 Stunden oder die App 5 Minuten nicht bereit, alarmiert sie das Betriebsteam; der Betrieb läuft weiter.

#### Scenario: Ausbleibende Tagessicherung meldet sich

- **GIVEN** die Sicherung vom 14. Dezember 2027 um 2:00 Uhr ist vollständig; am 15. Dezember ist die Sicherungsablage nicht erreichbar
- **WHEN** die Überwachung am 15. Dezember um 4:01 Uhr prüft
- **THEN** sie alarmiert „Tagessicherung fehlt: letzte erfolgreiche Sicherung 14.12.2027 02:00, älter als 26 Stunden.“
- **AND** die Sicherung vom 14. Dezember ist unverändert und die App bleibt erreichbar

### Requirement: Schreibsperre und Abschlusssicherung

Am 12. Januar um 0:00 Uhr weist der Abschluss (MUST) jeden neuen Schreibzugriff sofort ab. Begonnene Änderungen dürfen bis 0:15 Uhr fertig werden. Sind alle fertig, wird die Datenbank nur lesend, und die Sicherung beginnt. Ist um 0:15 Uhr noch eine offen, hält er ohne Sicherung und Abbau an und alarmiert; Quelle und Sperre bleiben. Die Abschlusssicherung ist ein konsistenter, verschlüsselter logischer Export beider Datenkontexte: Konten samt Passwort-Hashes, Rollen, Rechten und Tourzuordnungen.

#### Scenario: Bestandener Abschluss baut die Saison ab

- **GIVEN** am 11. Januar 2028 hat CTM 1.250 Abholungen mit 1.874 Bäumen und 18.745,50 €, 312 Straßen, 14 Sammeltouren und 9 Konten; team-nord@beispiel.de hat die Rolle Tourteam und ist Tour Nord zugeordnet; annahme@beispiel.de beginnt um 23:59:58 Uhr, die Abholung „Erik Eiche, Eichenstraße 12, 1 Baum, 10 Euro“ zu speichern, das Speichern endet um 0:00:02 Uhr; um 0:00:05 Uhr will leitung@beispiel.de die Abholung „Hanna Holz, Lindenweg 3, 2 Bäume, 20 Euro“ speichern; die Abschlusssicherung von 2027 liegt in der Sicherungsablage
- **WHEN** der Abschluss am 12. Januar 2028 um 0:00 Uhr läuft
- **THEN** Hanna Holz wird sofort abgewiesen und nicht gespeichert; Erik Eiche ist gespeichert, und die Abschlusssicherung beginnt erst danach
- **AND** die Abschlusssicherung enthält 1.251 Abholungen mit 1.875 Bäumen und 18.755,50 €, darunter Erik Eiche und nicht Hanna Holz
- **AND** die Probe findet keine Abweichung bei Datensätzen je Tabelle, Abholungen je Straße und Annahmestelle, Straßen je Tour, Rollen je Konto, Rechten je Rolle und Touren je Konto, auch nicht bei team-nord@beispiel.de und Tour Nord
- **AND** danach sind nur der saisonale Bestand und die Probe-Ressourcen gelöscht; die Abschlusssicherung von 2027 ist unverändert

#### Scenario: Offene Änderung nach Fristablauf hält den Abschluss an

- **GIVEN** am 12. Januar 2028 gilt seit 0:00 Uhr die Schreibsperre; eine um 23:59 Uhr begonnene Änderung von annahme@beispiel.de ist um 0:15 Uhr noch nicht abgeschlossen
- **WHEN** der Abschluss um 0:15 Uhr die Frist prüft
- **THEN** er alarmiert „Abschluss angehalten: 1 laufende Änderung nach 15 Minuten offen, keine Abschlusssicherung geschrieben.“
- **AND** es gibt keine Abschlusssicherung 2028-01-12, kein Abbau beginnt, ctm-saison-pg samt Speicher besteht weiter und neue Schreibzugriffe bleiben gesperrt

### Requirement: Abbau nur nach bestandener Probe

Die Probe spielt (MUST) genau die Abschlusssicherung mit dem Tresorschlüssel in einen leeren, isolierten Probeserver ein und vergleicht Datensätze, Beziehungen, Summen und Migrationsstand mit dem Manifest. Abgebaut wird nur, wenn sie ohne Abweichung bestanden ist, ihr Nachweis gespeichert ist, die Sicherung die jüngste ist und die Sperre seither gilt. Sonst bleiben Quelle und Sperre, und der Lauf alarmiert. Nach neuen Schreibzugriffen braucht der Abbau eine neue Sicherung und Probe.

#### Scenario: Fehlender Schlüssel erhält die Quelle

- **GIVEN** die Abschlusssicherung vom 12. Januar 2028 ist geschrieben; die Schlüsselversion, mit der sie verschlüsselt ist, ist im Tresor deaktiviert
- **WHEN** die Probe sie einspielen will
- **THEN** sie alarmiert „Abbau verhindert: Schlüsselversion der Abschlusssicherung 2028-01-12 nicht verfügbar.“
- **AND** ctm-saison-pg samt Speicher besteht weiter, die App bleibt geschlossen und die Probe-Ressourcen sind entfernt

#### Scenario: Beschädigte Sicherung erhält die Quelle

- **GIVEN** die Abschlusssicherung vom 12. Januar 2028 ist geschrieben, ihre Prüfsumme passt nicht mehr zum Manifest
- **WHEN** die Probe sie einspielen will
- **THEN** sie alarmiert „Abbau verhindert: Abschlusssicherung 2028-01-12 ist beschädigt.“
- **AND** ctm-saison-pg samt Speicher besteht weiter und kein Abbau beginnt

#### Scenario: Abweichung verlangt einen neuen Abschluss

- **GIVEN** die Probe vom 12. Januar 2028 fand 1.250 statt 1.251 Abholungen; die Quelle blieb erhalten; das Betriebsteam hat am 13. Januar Schreibzugriffe zugelassen und eine Korrektur gespeichert
- **WHEN** der Abschluss am 14. Januar erneut läuft
- **THEN** er sperrt erneut, schreibt die neue Abschlusssicherung 2028-01-14 und prüft sie in einer neuen Probe
- **AND** der Abbau bezieht sich nur auf 2028-01-14; die Sicherung 2028-01-12 und ihre Probe erlauben keinen Abbau

### Requirement: Prüfungen in der Ruhezeit

In der Ruhezeit prüft (MUST) ein Lauf monatlich am ersten Montag um 6:00 Uhr ohne Datenbankserver, ob die jüngste Abschlusssicherung vorhanden ist und ihre Prüfsumme zum Manifest passt. Er prüft auch, ob Versionierung und Löschschutz aktiv sind und ob die benötigte Schlüsselversion aktiv ist und nicht zum Löschen vorgemerkt. Mit einer Probe-Entschlüsselung zeigt er, dass der Schlüssel die Sicherung öffnet. Er ändert nichts. Fehlt etwas, alarmiert er das Betriebsteam.

#### Scenario: Deaktivierte Schlüsselversion meldet sich

- **GIVEN** die Abschlusssicherung 2028-01-12 ist vorhanden und unverändert; ihre Schlüsselversion wurde am 20. März 2028 deaktiviert
- **WHEN** die Monatsprüfung am 3. April 2028 läuft
- **THEN** sie alarmiert „Ruhezeitprüfung: Schlüsselversion der Abschlusssicherung 2028-01-12 ist deaktiviert.“
- **AND** Sicherung, Tresor und Schlüssel sind unverändert

### Requirement: Jährliche Wiederherstellungsprobe

Mindestens jährlich, vorgesehen am 23. November, stellt (MUST) ein Lauf die jüngste Abschlusssicherung ohne alten Server in einem isolierten Probeserver wieder her. Er misst die Dauer und gleicht Datensätze, Beziehungen, Summen, Konten samt Passwort-Hashes, Rollen, Rechte und Tourzuordnungen ab. Mit Prüfkonten nur in der Probekopie prüft er Anmeldung, Rechte und Export nach der Spezifikation der Rollenrechte. Danach entfernt er nur Probe-Ressourcen; Reste meldet er mit Kosten je Tag.

#### Scenario: Wiederherstellung ohne alten Server

- **GIVEN** seit dem 12. Januar 2028 gibt es keinen CTM-Datenbankserver; die Abschlusssicherung 2028-01-12 enthält 1.251 Abholungen, 9 Konten und team-nord@beispiel.de als Tourteam für Tour Nord
- **WHEN** die Jahresprobe am 23. November 2028 läuft
- **THEN** sie meldet die gemessene Dauer, 1.251 Abholungen, 1.875 Bäume, 18.755,50 € und keine Abweichung bei Beziehungen, Konten, Rollen, Rechten und Tourzuordnungen
- **AND** das Prüfkonto Tourteam der Tour Nord erhält das PDF von Tour Nord, für Tour Süd „Kein Zugriff. Diese Tour ist Ihrem Konto nicht zugeordnet. Bitte wenden Sie sich an die Orga.“ und für /export/registrations/csv 403; das Prüfkonto Orga erhält die CSV mit 1.251 Abholungen; danach besteht keine Probe-Ressource mehr

#### Scenario: Nicht entfernte Probe-Ressource wird gemeldet

- **GIVEN** die Jahresprobe am 23. November 2028 ist bestanden; das Löschen des Probeservers ctm-probe-pg schlägt fehl
- **WHEN** der Lauf aufräumt
- **THEN** er alarmiert „Probe-Ressource bleibt bestehen: ctm-probe-pg, geschätzt 2,44 € netto je Tag.“
- **AND** keine dauerhafte oder saisonale Ressource ist verändert

### Requirement: Wiederanlauf zum 1. Dezember

Der Aufbau am 30. November baut (MUST) Infrastruktur und DNS-Ziel auf, spielt die jüngste geprüfte Abschlusssicherung in die leere Datenbank ein, migriert beide Datenkontexte und testet die Funktionen, jeweils nach Erfolg des vorigen Schritts. Der Funktionstest prüft mit einem danach gelöschten Prüfkonto Anmeldung, Touren und Export. Nur bei Erfolg öffnet der Zugang am 1. Dezember um 0:00 Uhr, sonst alarmiert der Lauf.

#### Scenario: Aufbau öffnet erst nach allen Prüfungen

- **GIVEN** die Abschlusssicherung 2028-01-12 mit bestandener Probe; Ablaufumgebung, Alarmweg und DNS-Zugang sind bestätigt; es gibt keinen saisonalen Bestand
- **WHEN** der Aufbau am 30. November 2028 läuft
- **THEN** das Protokoll zeigt Infrastruktur, Einspielen, Migration Fachdaten, Migration Kontodaten und Funktionstests in dieser Reihenfolge als bestanden
- **AND** im Funktionstest meldet sich ein Prüfkonto mit der Rolle Tourteam für Tour Nord am noch geschlossenen Ziel an, erhält das PDF von Tour Nord, für Tour Süd „Kein Zugriff. Diese Tour ist Ihrem Konto nicht zugeordnet. Bitte wenden Sie sich an die Orga.“ und für /export/registrations/csv 403
- **AND** danach gibt es das Prüfkonto nicht mehr, CTM hat wie im Manifest 1.251 Abholungen und 9 Konten, und die App ist erst ab dem 1. Dezember um 0:00 Uhr von außen erreichbar

### Requirement: Wiederholbarer Aufbau

Ein erneuter Aufbau verdoppelt (MUST) keine Daten und überschreibt keine bestehende Datenbank. Er spielt nur in eine leere Datenbank ein. Enthält sie bereits genau dieselbe, vollständig eingespielte Abschlusssicherung, überspringt er das Einspielen und setzt fort. Bei jedem anderen Inhalt hält er an, spielt nichts ein und alarmiert.

#### Scenario: Unterbrochener Lauf verdoppelt nichts

- **GIVEN** Lauf 1 am 30. November 2028 hat die Abschlusssicherung 2028-01-12 vollständig eingespielt und wurde vor den Migrationen abgebrochen
- **WHEN** der Aufbau erneut läuft
- **THEN** er meldet „Einspielen übersprungen: Datenbank enthält bereits Abschlusssicherung 2028-01-12.“ und setzt mit den Migrationen fort
- **AND** CTM hat danach 1.251 Abholungen und 9 Konten, nicht mehr

#### Scenario: Bestehende Datenbank wird nicht überschrieben

- **GIVEN** die App ist seit dem 1. Dezember 2028 offen; am 3. Dezember ist eine Abholung dazugekommen
- **WHEN** jemand den Aufbau am 3. Dezember erneut startet
- **THEN** er alarmiert „Aufbau angehalten: Datenbank enthält bereits Daten, nichts eingespielt.“
- **AND** die Datenbank hat weiter 1.252 Abholungen und die App bleibt erreichbar

### Requirement: Getrennt geprüfte Migrationen

Fach- und Kontodaten (ApplicationDbContext, IdentityDbContext) teilen Verbindung und Migrationshistorie. Der Aufbau migriert (MUST) jeden Kontext in einem eigenen Schritt mit Exitstatus und Protokoll. Je Kontext prüft er: keine offene Migration, alle Migrationen der Version in der Historie, Tabellen und Spalten wie im Modell. Ein App-Start ohne Fehler ist kein Nachweis, weil der Start Migrationsfehler heute ohne Meldung abfängt.

#### Scenario: Fehlende Kontodaten-Migration hält den Zugang geschlossen

- **GIVEN** die Fachdaten sind mit 20240104124622_Initial und 20240107220815_AddFormCount migriert; bei den Kontodaten sind 20240104124555_Initial und 20240104225951_AddHousenumberPostfix eingetragen, 20240106204513_AddTeamLeader scheitert; die App startet trotzdem ohne Fehler
- **WHEN** der Aufbau die Kontodaten prüft
- **THEN** er meldet „Migration Kontodaten fehlgeschlagen: 20240106204513_AddTeamLeader offen.“ und alarmiert
- **AND** Funktionstests laufen nicht und der Zugang bleibt am 1. Dezember geschlossen
