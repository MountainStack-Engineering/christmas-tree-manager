## Kurz gesagt

Heute darf jedes angemeldete Konto alles. Künftig legt die Orga je Rolle fest, was deren Konten sehen und tun dürfen. Gebaut werden eine Rechteseite an der Rollenliste, eine Serverprüfung für jede Fachaktion und Datei und ein sicherer Übergang für die laufende Installation. Ein klickbarer Entwurf zeigt Editor und Wirkung an Beispielkonten.

Vorgeschlagene Startbelegung:

- Orga: alles, auch Benutzer, Rollen und Rechte.
- Annahme: Abholungen erfassen, suchen und korrigieren, samt Betrag. Kein Löschen, keine Dateien, keine Geldsummen.
- Tourteam: nur die eigene Sammeltour lesen und als PDF drucken, mit Telefon, ohne E-Mail.
- Neue Rollen und Konten ohne Rolle: nur das eigene Profil.

Das sollten Sie wissen:

- Ein Konto hat die Rechte aller seiner Rollen. Ein Entzug wirkt ab der nächsten Aktion, auch in einer offenen Seite.
- Ein Tourteam sieht seine Tour erst, wenn die Orga sein Konto im Benutzerformular der Tour zuordnet.
- Niemand ändert das eigene Konto in der Benutzerverwaltung oder vergibt Rechte, die das eigene Konto nicht hat. Mindestens ein Konto behält immer das Verwaltungsrecht.
- Eingeschaltet wird beim Start der neuen Version, nur wenn ein von Ihnen benanntes Konto mit der Orga-Rolle sicher anmeldbar ist. Sonst bleibt alles wie heute.
- Konten ohne passende Rolle sehen danach nur noch ihr Profil. Vergeben Sie die Rollen vorher.
- Ungenutzte technische Adressen für Berichte und Uploads fallen weg.

Nicht dabei: andere Anmeldeverfahren, Rechte je Annahmestelle, ein Änderungsprotokoll, Zahlungen, ein öffentliches Portal.

Risiken: Das Konto „SuperUser“ hat ein im Quelltext lesbares Passwort; es bekommt keine Rechte und taugt nicht als Verwaltungskonto. Die Umsetzung kommt in zwei Paketen. Das erste bleibt nach dem Einbau wirkungslos, bis das zweite die Rechte einschaltet. Beide beginnen erst nach dem Merge der Benutzer- und Rollenverwaltung und Ihrer Freigabe.

Ich empfehle die Freigabe.

## Ziel und Nutzer

Jede Person sieht und ändert nur, was ihre Aufgabe braucht. Namen, Adressen, Telefon, E-Mail und Beträge stehen nicht mehr allen Konten offen.

Nutzer sind die Orga am Bürorechner, Annahmestellen am Bürorechner oder Tablet und Sammelteams unterwegs am Smartphone. Laut README und Hosting-Dateien läuft die App als Container hinter HTTPS mit eigener Anmeldung. Wie in Spezifikation 14 plane ich für eine Organisation mit wenigen gleichzeitig angemeldeten Personen im saisonalen Einsatz; die tatsächliche Zahl ist nicht belegt.

Die Rechte hängen an den Rollen der Benutzer- und Rollenverwaltung aus Issue 21 (Pull Request 27). Bis jetzt behandeln Issue 14 und Issue 21 alle angemeldeten Konten gleich. Diese Spezifikation ersetzt das.

## Umfang und Abgrenzung

Im Umfang der späteren Umsetzung:

- Rechtekatalog mit 17 Fachrechten in sieben Bereichen und drei Profilaktionen.
- Rechteseite je Rolle mit Speichern und Abbrechen, Tourzuordnung im Benutzerformular.
- Prüfung jeder Seite, jeder Fachdienst-Methode, jeder Datei und jeder Konto-Adresse auf dem Server.
- Regeln gegen Selbstvergabe und gegen den Verlust des letzten Verwaltungszugangs.
- Übergang mit Startbelegung für die laufende Installation.
- Profil mit eigenen Rollen, Rechten und Touren.
- Angepasste Hinweise auf der Rollenseite, in README und Pilotanleitung, dazu die Tests.

Nicht im Umfang: eine Produktänderung in dieser Runde, Wechsel von Anbieter, Hosting oder Anmeldeverfahren, zusätzliche Dienste, Zahlungen, ein öffentliches Portal, Rechte je Annahmestelle oder Straße, Zuordnung zu Zetteltouren, ein Änderungsprotokoll, das Abschalten der Selbstregistrierung und das Entfernen des Kontos „SuperUser“.

## Ablauf

### Rechte einer Rolle einstellen

1. Die Orga öffnet im Konto-Menü „Rollen“ und klickt bei Annahme auf „Rechte“.
2. Die Seite zeigt die Konten dieser Rolle und alle Rechte in sieben Gruppen, je mit Bezeichnung, Wirkung und Kennung. Rechts steht, was Konten mit dieser Rolle können.
3. Ein Haken vergibt, ein entfernter Haken entzieht. Ein gebrauchtes Leserecht setzt der Editor mit und sperrt es.
4. „Speichern“ führt zur Rollenliste mit „Rechte gespeichert: Annahme, 4 Rechte.“ Erneutes Öffnen zeigt dieselbe Auswahl. „Abbrechen“ verwirft alles.
5. Ein Tourteam-Konto ordnet die Orga im Benutzerformular unter „Sammeltouren“ seiner Tour zu.

### Was ein Konto darf

Ein Konto hat die Rechte aller seiner Rollen. Der Server liest sie bei jeder Aktion frisch, nicht aus dem Cookie. Ein gespeicherter Entzug wirkt deshalb ab der nächsten Aktion, auch wenn die Person angemeldet bleibt oder eine Seite offen hat. Die Oberfläche blendet aus, was fehlt; geschützt wird aber auf dem Server, auch bei direkten Aufrufen und Dateien.

### Einschalten am Bestand

```text
Start der neuen Version
  |
  +-- schon ein Rollenrecht gespeichert? -- ja --> nichts tun
  |
  +-- Verwaltungskonto eingetragen, vorhanden, bestätigt,
  |   mit Passwort, nicht gesperrt, nicht "SuperUser",
  |   hat die als Orga eingetragene Rolle?
  |        nein --> abbrechen, nichts schreiben, Grund im Log
  |                 und auf der Rollenseite; alles wie heute
  |        ja
  v
eine Transaktion: Startbelegung auf die eingetragenen Rollen
schreiben, fehlende Rolle anlegen
  |
  v
Rechte gelten ab sofort; Konten und Zuordnungen unverändert
```

Das reale Verwaltungskonto wählen Sie erst bei der Freigabe der Umschaltung. Hier genügen Beispielkonten.

### Technik

```text
Blazor-Seite ----------------> Fachdienst --------> Abholungen,
Exportadresse, Vorschau -----> Fachdienst           Touren, Straßen
Benutzer- und Rollenadressen -> Identity ----------> Konten, Rollen
Profil, Passwort, Abmelden ---> Identity, nur eigenes Konto
            |
            |  jede Stelle fragt vor dem Zugriff
            v
Entscheider: Konto-Id aus der Anmeldung; Rollen, Rechte und
Touren frisch aus dem Identity-Speicher
```

Die App nutzt weiter ASP.NET Core Identity und die vorhandenen Rollen, ohne weiteren Dienst. Rechte stehen als Rollen-Claims, Tourzuordnungen als Konto-Claims. Beide Tabellen gibt es in SQLite und PostgreSQL seit der ersten Migration, ein Schemawechsel ist nicht nötig. Wird er doch nötig, bekommen beide Migrationspfade eine Migration.

## Entscheidungen

### Zur gesammelten Freigabe

- **Rechtekatalog**: die 17 Rechte mit Kennung, Bezeichnung, Bereich und Wirkung und die drei Profilaktionen, wie in der Spezifikation „rollenrechte“.
- **Startbelegung**: jede Zelle der Tabelle für Orga, Annahme, Tourteam und Konten ohne Rolle, samt der Daten je Rolle. Die Annahme darf nicht löschen; Fehler korrigiert sie, gelöscht wird durch die Orga.
- **Tourteam**: Telefon im Tourdetail für Rückfragen an der Tür, nicht im PDF. Keine E-Mail, keine Beträge.
- **Tourzuordnung**: im Benutzerformular über die feste Id der Sammeltour, nicht über den Freitext „Team“.
- **Zeitgrenze**: ab der nächsten Aktion nach dem Speichern, auch mit gültigem Cookie und offener Seite.
- **Verwaltung**: fünf Regeln gegen Selbstvergabe und Aussperren, jede Änderung ganz oder gar nicht.
- **Übergang**: nur mit von Ihnen benanntem, sicher anmeldbarem Verwaltungskonto; sonst bleibt alles wie heute.
- **Technische Adressen**: Berichts-Proxy und Upload werden nicht genutzt und fallen weg.

### Warum Rechte gebündelt sind

- **Lesen mit Ausgabe** bei Zettelverteilung, Straßen und Annahmestellen: Die Dateien enthalten nichts, was die Liste nicht zeigt, und keine Abholungsdaten.
- **Pflegen** fasst bei Stammdaten Anlegen, Ändern und Löschen zusammen: Dieselben Personen planen die Saison; das Mitlöschen von Abholungen sichert das Löschrecht für Abholungen ab.
- **Abholungen und Sammlung** trennen Lesen, Korrigieren, Löschen und Dateien, weil dort Namen, Telefon, E-Mail und Beträge stehen.
- **Verwaltung** ist ein Recht: Wer Konten verwaltet, verteilt über Rollen jedes Recht. Eine Trennung täuschte Schutz nur vor; die Vergabe ist ohnehin auf die eigenen Rechte begrenzt.

### Offen, ohne Einfluss auf die Pakete

Ob Annahmestellen später nur eigene Abholungen sehen und ob Zettelteams eine eigene Rolle brauchen. Beides geht später mit dem Editor oder einem Folgeauftrag.

## Arbeitspakete

**P1 · Rollenrechte vergeben und durchsetzen (Stufe L).** Rechteseite, Tourzuordnung, Entscheider, Prüfung in allen Bereichen und die Verwaltungsregeln. Es ist groß, weil eine halbe Durchsetzung Schutz nur vortäuschen würde. Nach dem Merge bleibt es ruhend, bis ein Rollenrecht gespeichert ist; bis dahin ändert sich für Nutzer nichts.

**P2 · Rollenrechte einschalten (Stufe M).** Übergang mit Startbelegung, Profil, Hinweise, Anleitung und der umgestellte Gleichbehandlungstest. Erst damit werden Vergabe, Startbelegung und Durchsetzung gemeinsam aktiv.

Zwei Pakete statt einem, damit jeder Pull Request prüfbar bleibt und trotzdem alles in einem Schritt eingeschaltet wird.

Voraussetzungen für beide: Die Benutzer- und Rollenverwaltung aus Issue 21 (Pull Request 27) ist gemergt, und Sie haben diesen Entwurf an der geprüften Revision freigegeben. Die Pakete übernehmen nur die freigegebene Belegung. Grundlage der Tests ist die vorhandene CTM-Durchlaufsuite ohne Browser mit synthetischem Bestand, direkten HTTP-Aufrufen und gerenderten Komponenten.

## Prüfung und Freigabe

Das Prüfskript neben dem Entwurf läuft ohne Browser und Netz. Es gleicht Katalog, Startbelegung, Beispielkonten und Meldungen zwischen Entwurf, Spezifikation und Paketen ab und vergleicht das Inventar der Seiten, Adressen und Fachdienst-Methoden mit dem Quelltext. Aufruf aus dem Wurzelverzeichnis: `node openspec/changes/issue-32-rechte-je-rolle/mockup-check.mjs`.

Die Factory legt Entwurf, Rechtekatalog und Startbelegung an derselben geprüften Revision getrennt zur Freigabe vor. Erst Ihre dokumentierte Freigabe gibt die Umsetzung frei. Aussehen und Bedienung des Entwurfs prüfen Sie bei der Abnahme im Browser.
