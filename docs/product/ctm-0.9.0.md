# CTM 0.9.0 · Einsatzleitung

## Vor dem Start

1. **Sammeltag** auf dem großen Bildschirm öffnen und **Vollbild** wählen. Das Leserecht für alle Sammeltouren reicht dafür. Die Fahrzeugliste wechselt automatisch. Der Bildschirm zeigt keine Freitexte aus dem Funk.
2. **Sammeltag → Einsatzleitung** an einem zweiten Arbeitsplatz öffnen. Wer hier arbeitet, braucht Lese- und Einsatzrecht jeweils für alle Sammeltouren.
3. Pro Tour mit dem QR-Code und der separaten PIN vom Deckblatt anmelden. Nur ein Gerät pro Fahrzeug sollte den Standort teilen. Die Seite im Vordergrund lassen. Auf unterstützten Geräten versucht CTM den Bildschirm wach zu halten. Der Hinweis unter dem Fahrzeugstatus zeigt, ob es geklappt hat.

## Auf Tour

- **Unterwegs**, **Pause**, **Abladen** oder **Fertig** wählen. Erst wenn keine Bäume mehr offen sind, lässt sich „Fertig“ melden.
- Mit **Problem melden** eine kurze Beschreibung ohne Personendaten senden. Bei der Einsatzleitung bleibt der Fall offen, bis ihn jemand als gelöst markiert. Bei dringenden Fällen bitte direkt anrufen. Nachrichten benötigen eine Verbindung.
- Nachrichten der Einsatzleitung mit **Verstanden** bestätigen. Eine Bestätigung pro Tour genügt.
- Die Geschwindigkeit zählt abgeholte Bäume in den letzten 60 Minuten seit spätestens Mitternacht. Fehlende Bäume zählen bei der Prüfung, nicht als abgeholt. Pause, Abladen und offene Probleme unterbrechen die Prognose für das betroffene Fahrzeug.
- Nach 45 Sekunden gilt ein GPS-Signal als veraltet. Nach 90 Sekunden verschwindet die Position und CTM warnt beim Fahrzeug. Eine neue Position oder das Beenden der Freigabe hebt diese Warnung auf. CTM speichert keine Fahrstrecke.

## Arbeiten in der Zentrale

**Meldungen** zeigt Probleme und noch unbestätigte Nachrichten. **Antwort vorbereiten** stellt das Fahrzeug als Empfänger ein. Erst **Nachricht senden** übermittelt den Text.

Unter **Zuteilung** erscheinen bei **Nachsammlung** zunächst fehlende Bäume. Für vergessene Abholungen bei Bedarf offene Adressen einblenden. Eine bisher unbekannte Adresse zuerst als Abholung erfassen und einer Straße mit Tour zuordnen. **Unterstützung** verschiebt offene Abholungen zu einem anderen Fahrzeug. Die Liste der Ziele ist nach offenen Bäumen sortiert.

Die Zuteilung gilt nur für die gewählten Abholungen. Die Straßenplanung bleibt bestehen. Das Ziel erhält die Abholungen und eine Nachricht. Bei einer zwischenzeitlichen Änderung wird die gesamte Auswahl abgelehnt. Papierlisten bei Änderungen neu drucken oder das betroffene Team direkt informieren. Vor weiteren Änderungen aus dem Offlinebetrieb zuerst synchronisieren.

Das **Protokoll** zeigt die neuesten Ereignisse zuerst. Nachrichten, Zuteilungen und Einsatzprotokoll werden beim Abschluss der Aktion zusammen mit den Anmeldungen entfernt. Bereits exportierte Unterlagen und Sicherungen bleiben separat zu behandeln.

## Auswertung und Betrieb

Unter **Jahresberichte** die aktuelle Vorschau öffnen. Die Vergleichstabelle zeigt das Vorjahr, die aktuelle Aktion und absolute Unterschiede. Historische Berichte ohne verlässliche Einsatz- und PayPal-Details werden nur anhand der gemeinsamen Kennzahlen verglichen.

Bei PayPal zeigt CTM den Zeitpunkt des eigenen Abrufs und, wenn mitgeliefert, den Stand des Zahlungsberichts an. Die Automatik läuft alle 15 Minuten. Unklare Zahlungen bleiben zur Prüfung in CTM.

[CTM Erreichbarkeit](../../.github/workflows/availability.yml) prüft den öffentlichen Anmeldeweg von GitHub Actions aus etwa alle 15 Minuten. Drei erfolglose Versuche führen zu einem fehlgeschlagenen Lauf. Für den Alarm die Actions-Benachrichtigungen in GitHub aktivieren. Der Zeitplan kann verzögert laufen und prüft nach dem 17. Februar 2027 nur bei manuellem Start. Die Teams-Alarme auf dem Server bleiben unabhängig davon bestehen.

Die neuen Tabellen `RunAssignments` und `DispatchEntries` erfordern das [manuelle Update mit Sicherung](../../infra/README.md#version-mit-geänderter-datenbank). Vor und nach der Installation die Datenbankintegrität sowie die Zahlen für Anmeldungen, PayPal-Importe und Jahresberichte vergleichen.
