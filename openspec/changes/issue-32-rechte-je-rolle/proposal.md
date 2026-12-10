## Kurz gesagt

Heute darf jedes angemeldete Konto alles. Künftig legt die Orga je Rolle fest, was deren Konten sehen und tun dürfen. Gebaut werden eine Rechteseite an der Rollenliste, eine Serverprüfung jeder Fachaktion und Datei und ein sicherer Übergang.

Vorgeschlagene Startbelegung:

- Orga: alles, auch Benutzer, Rollen und Rechte.
- Annahme: Abholungen erfassen, suchen und korrigieren; nicht löschen, keine Dateien, keine Geldsummen.
- Tourteam: nur die eigene Sammeltour lesen und als PDF drucken, mit Telefon, ohne E-Mail und Betrag.
- Neue Rollen und Konten ohne Rolle: nur das heutige Profil.

Das sollten Sie wissen:

- Ein Haken vergibt sein Recht und bei Bedarf das Leserecht des Bereichs: Wer Abholungen korrigiert, kann sie auch suchen.
- Ein Konto hat die Rechte aller seiner Rollen. Ein Entzug wirkt ab der nächsten Aktion, auch in einer offenen Seite.
- Ein Tourteam sieht nur Touren, denen die Orga sein Konto zuordnet.
- Niemand ändert das eigene Konto in der Benutzerverwaltung oder vergibt Rechte oder Touren über die eigenen hinaus. Ein nutzbares Konto behält immer das Verwaltungsrecht. Das eingebaute Konto „SuperUser“ bekommt nie Rechte.
- Eingeschaltet wird beim Start der neuen Version, wenn ein von Ihnen benanntes Konto sicher anmeldbar ist und alle drei Rollen eingetragen sind. Sonst bricht der Wechsel ab, und jedes angemeldete Konto darf weiter alles, auch die Abholungsliste herunterladen. Ohne Anmeldung gibt es aber keine Datei mehr, anders als heute. Berichte und Uploads bleiben dann für alle gesperrt.
- Vergeben Sie die Rollen vorher; Konten ohne passende Rolle sehen danach nur ihr Profil.

Nicht dabei: andere Anmeldeverfahren, Rechte je Annahmestelle, ein Änderungsprotokoll, Zahlungen, ein öffentliches Portal.

Risiko: Die Umsetzung ist ein großes Paket, weil Vergabe, Startbelegung und Schutz nur zusammen wirken. Sie beginnt erst nach dem Merge der Rollenverwaltung und Ihrer Freigabe.

Ich empfehle die Freigabe.

## Ziel und Nutzer

Jede Person sieht und ändert nur, was ihre Aufgabe braucht. Namen, Adressen, Telefon, E-Mail und Beträge stehen nicht mehr allen Konten offen.

Nutzer sind die Orga am Bürorechner, Annahmestellen am Bürorechner oder Tablet und Sammelteams unterwegs am Smartphone. Laut README und Hosting-Dateien läuft die App als Container hinter HTTPS mit eigener Anmeldung. Wie in Spezifikation 14 plane ich für eine Organisation mit wenigen gleichzeitig angemeldeten Personen im saisonalen Einsatz; die tatsächliche Zahl ist nicht belegt.

Die Rechte hängen an den Rollen der Benutzer- und Rollenverwaltung aus Issue 21 (Pull Request 27). Bis jetzt behandeln Issue 14 und Issue 21 alle angemeldeten Konten gleich. Diese Spezifikation ersetzt das.

## Umfang und Abgrenzung

Im Umfang der späteren Umsetzung:

- Rechtekatalog mit 17 Fachrechten in sieben Bereichen und den drei Aktionen der heutigen Profilseite.
- Rechteseite je Rolle, Tourzuordnung im Benutzerformular.
- Prüfung jeder Seite, jeder Fachdienst-Methode, jeder Datei und jeder Konto-Adresse auf dem Server.
- Regeln gegen Selbstvergabe und gegen den Verlust des letzten Verwaltungszugangs.
- Übergang mit Startbelegung für die laufende Installation.
- Anmeldung für alle Dateien; die ungenutzten technischen Adressen für Berichte und Uploads nur noch mit Verwaltungsrecht.
- Angepasste Hinweise auf der Rollenseite, in README und Pilotanleitung, dazu die Tests.

Nicht im Umfang: eine Produktänderung in dieser Runde, Wechsel von Anbieter, Hosting oder Anmeldeverfahren, zusätzliche Dienste, Zahlungen, ein öffentliches Portal, eine neue Profilansicht, ein Änderungsprotokoll, das Abschalten der Selbstregistrierung und das Entfernen des Kontos „SuperUser“. Spätere Möglichkeiten wie Rechte je Annahmestelle oder Straße, Zuordnung zu Zetteltouren oder eine eigene Rolle für Zettelteams lassen sich mit dem Editor oder einem Folgeauftrag ergänzen.

## Ablauf

### Rechte einer Rolle einstellen

1. Die Orga öffnet im Konto-Menü „Rollen“ und klickt bei einer Rolle auf „Rechte“.
2. Die Seite zeigt die Konten dieser Rolle und alle Rechte in sieben Gruppen, je mit Bezeichnung, Wirkung und Kennung. Rechts steht, was Konten mit dieser Rolle können.
3. Ein Haken vergibt, ein entfernter Haken entzieht. Ein gebrauchtes Leserecht setzt der Editor mit und sperrt es.
4. „Speichern“ führt zur Rollenliste mit „Rechte gespeichert: <Rolle>, <Zahl> Rechte.“ Erneutes Öffnen zeigt dieselbe Auswahl. „Abbrechen“ verwirft alles.
5. Ein Tourteam-Konto ordnet die Orga im Benutzerformular unter „Sammeltouren“ seiner Tour zu.

### Was ein Konto darf

Der Server liest Rollen, Rechte und Touren bei jeder Aktion frisch, nicht aus dem Cookie. Die Oberfläche blendet aus, was fehlt; geschützt wird aber auf dem Server, auch bei direkten Aufrufen, Vorschau und Dateien. Für jede Tourausgabe legt die Spezifikation die Felder fest; Vorschau und Datei zeigen dieselben.

### Einschalten am Bestand

```text
Start der neuen Version
  |
  +-- schon ein Rollenrecht gespeichert? -- ja --> nichts tun
  |
  +-- Verwaltungskonto eingetragen, vorhanden, nutzbar,
  |   nicht "SuperUser", mit der Orga-Rolle?
  |   Rollen für Orga, Annahme und Tourteam eingetragen?
  |        nein --> abbrechen, nichts schreiben, alle Gründe
  |                 im Log und auf der Rollenseite
  |        ja
  v
eine Transaktion: Startbelegung auf die eingetragenen Rollen
schreiben, fehlende Rolle ohne Konten anlegen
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
- **Startbelegung**: jede Zelle der Tabelle dort. Die Annahme löscht nicht; gelöscht wird durch die Orga.
- **Tourdaten**: Das Tourteam sieht Fahrzeug und Team seiner Tour und Telefon für Rückfragen an der Tür, im PDF kein Telefon. Die Felder je Tourausgabe stehen in der Spezifikation „zugriffsschutz“.
- **Erfassen ohne Leserecht**: Das Formular bleibt nach dem Speichern offen und meldet die Abholung, statt zur gesperrten Liste zu führen.
- **Eigenes Konto**: Die Anmeldung und die Profilseite lesen es wie heute; die Antwort enthält nur Id, Name, E-Mail, Bestätigung und Rollen. Die Benutzerliste zeigt der Verwaltung dazu nur Sperre und Sammeltouren, nie Anmeldedaten wie Passwort-Hash oder Sicherheitsstempel.
- **Vergabegrenze**: Maßgeblich ist, was ein Konto nach der Änderung tatsächlich erreicht, auch bei Touren.
- **Übergang**: alle Gründe für einen Abbruch, wie im Ablauf oben.
- **Technische Adressen**: Berichtsweiterleitung und Upload erreichen keine CTM-Daten an der Prüfung vorbei, sind heute aber ohne Anmeldung offen. Sie bleiben und brauchen künftig das Verwaltungsrecht. Vor dem Einschalten und nach einem Abbruch hat das niemand, also sind sie dann für jedes Konto gesperrt.

### Warum Rechte gebündelt sind

- **Lesen mit Ausgabe** bei Zettelverteilung, Straßen und Annahmestellen: Die Dateien enthalten nichts, was die Liste nicht zeigt, und keine Abholungsdaten.
- **Pflegen** fasst bei Stammdaten Anlegen, Ändern und Löschen zusammen: Dieselben Personen planen die Saison; das Mitlöschen von Abholungen sichert das Löschrecht für Abholungen ab.
- **Abholungen und Sammlung** trennen Lesen, Korrigieren, Löschen und Dateien, weil dort Namen, Telefon, E-Mail und Beträge stehen.
- **Verwaltung** ist ein Recht: Wer Konten verwaltet, verteilt über Rollen jedes Recht. Eine Trennung täuschte Schutz nur vor; die Vergabe ist ohnehin auf die eigenen Rechte begrenzt.

### Offen

Nichts, was die Umsetzung aufhält.

## Arbeitspakete

**P1 · Rollenrechte vergeben, durchsetzen und einschalten (Stufe L).** Rechteseite, Tourzuordnung, Entscheider, Prüfung in allen Bereichen, Verwaltungsregeln, Übergang mit Startbelegung, Hinweise, README und Pilotanleitung. Ein Paket, weil Vergabe, Startbelegung und Schutz bei derselben Freischaltung zusammenwirken: Ein Teil allein würde Schutz nur vortäuschen oder eine ruhende Zwischenversion brauchen. Im Paket werden zuerst Entscheider, Editor, Verwaltungsregeln und Übergang am Identity-Bestand geprüft, danach Fachdienst, Seiten und Exporte umgestellt und die ganze Startbelegung geprüft.

Voraussetzungen: Die Benutzer- und Rollenverwaltung aus Issue 21 (Pull Request 27) ist gemergt, und Sie haben diesen Entwurf an der geprüften Revision freigegeben. Das Paket übernimmt nur die freigegebene Belegung. Grundlage der Tests ist die vorhandene CTM-Durchlaufsuite ohne Browser mit synthetischem Bestand, direkten HTTP-Aufrufen und gerenderten Komponenten.

## Prüfung und Freigabe

Das Prüfskript neben dem Entwurf läuft ohne Browser und Netz. Es gleicht Katalog, Startbelegung, Beispielkonten und Meldungen zwischen Entwurf, Spezifikation und Paket ab und vergleicht das Inventar der Seiten, Adressen und Fachdienst-Methoden mit dem Quelltext. Aufruf aus dem Wurzelverzeichnis: `node openspec/changes/issue-32-rechte-je-rolle/mockup-check.mjs`.

Die Factory legt Entwurf, Rechtekatalog und Startbelegung an derselben geprüften Revision getrennt zur Freigabe vor. Erst Ihre dokumentierte Freigabe gibt die Umsetzung frei. Aussehen und Bedienung des Entwurfs prüfen Sie bei der Abnahme im Browser.
