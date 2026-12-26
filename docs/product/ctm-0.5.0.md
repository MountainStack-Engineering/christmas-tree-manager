# CTM 0.5.0 · Einsatz und Saisonwechsel

## Ergänzungen in 0.5.1

- Ändert jemand die Anmeldung oder meldet das Fahrzeug einen neuen Stand, verweigert CTM das Löschen aus der älteren Liste. Die aktualisierte Abholung bitte zuerst prüfen.
- Der manuelle PayPal-Abruf und die Vorschläge für Zusatzspenden bleiben in der aktiven Saison. Auch der Rückblick für die Zuordnung endet an der Saisongrenze.
- Die Einsatzansicht aktualisiert sich auch nach Änderungen an Straßen und Sammeltouren. Treffen Meldungen während eines laufenden Abrufs ein, folgt ein weiterer Abgleich.
- Die Spracheingabe kennt deutsche Zahlwörter bis 99 und nennt fehlende Angaben. Bei „Ahornweg, zwei Bäume“ bleibt die Hausnummer offen. Ein erkannter Straßenname muss weiterhin eindeutig zu einem Hausnummernbereich passen.
- Eurobeträge in Eingabe, Listen und Summen verwenden `decimal`. In der Datenbank bleiben sie in ganzen Cent. Für den Wechsel von 0.5.0 auf 0.5.1 ist keine Datenbankmigration nötig.
- Die Datenzugriffe für Abholungen, Straßen, Annahmestellen, Sammeltouren, Zetteltouren und Startseite liegen in sechs eigenen Diensten. Die Seiten nutzen weiterhin den gemeinsamen Einstieg über `ApplicationDbService`. Löschrückfragen sowie wiederkehrende Formularaktionen und Fehlermeldungen nutzen gemeinsame Komponenten.

## Vor der Sammlung

- **Start → Hinweise** zeigt mit Lese- und Geldrecht Mehrfachbelegungen derselben Adresse, fehlende Touren, null Bäume, Beträge unter dem Grundbetrag sowie Zusatzbeträge ab 100 Euro. Mehrere Anmeldungen im selben Haus können korrekt sein. Die Hinweise ändern keine Daten.
- Unter **Änderungsverlauf** sehen Berechtigte mit zusätzlichem Verwaltungsrecht, wer eine Anmeldung angelegt, bearbeitet oder direkt gelöscht hat und wer einen Einsatzstatus oder eine Einsatzinfo geändert hat. Der Verlauf beginnt mit 0.5.0. Er enthält Feldnamen und Aktionen. Vorherige Feldwerte, Kontaktangaben der Abholenden und Gesprächsinhalte werden nicht protokolliert. Der Jahresabschluss löscht die Einträge der Aktion.
- Bei parallelen Korrekturen verwirft CTM den veralteten Speicherversuch. **Neu laden** übernimmt die aktuelle Fassung. Eigene noch benötigte Änderungen vorher merken und anschließend neu eintragen.
- **Abholungen** lädt 50 Treffer pro Seite. Die Baumzahl und Trefferzahl beziehen sich auf die gesamte Suche. Der Export enthält weiterhin alle Abholungen der aktiven Saison.
- Die [PayPal-Prüfung](paypal-import.md) meldet nachträgliche Stornos und erkennbare Rückzahlungen. Buchungen und Abholungen werden dabei nicht automatisch storniert.

## Sprachnachrichten erfassen

Unter **Abholung erfassen → Sprachnachricht einlesen** eine Audiodatei bis 8 MB und 90 Sekunden auswählen oder Text einfügen. Die unterstützten Audioformate hängen vom Browser ab. Bei Problemen WAV oder MP3 verwenden. Die erste Erkennung lädt rund 100 MB vom CTM-Server. Audio wird im Browser verarbeitet. Der Text gelangt zur Prüfung in die CTM-Sitzung. CTM speichert kein Audio und kein gesondertes Transkript.

Text prüfen und **Formular ausfüllen** drücken. Eindeutige Straßen mit Hausnummer, Namen nach Wendungen wie „Mein Name ist“ und Baumzahlen können vorbefüllt werden. Vor dem Speichern alle Felder prüfen, besonders ähnlich klingende Straßen, Zahlwörter, Annahmestelle und Betrag. Ein vorhandener Betrag wird durch Spracheingabe nicht verändert.

## Am Sammeltag

Die **Tourenkarte** enthält die Einsatzleitstelle mit Fortschritt, offenen und fehlenden Stopps und letzter Rückmeldung je Tour. Die Auswahl eines Fahrzeugs filtert die Karte. Eine Rückmeldung ist kein GPS-Standort des Fahrzeugs. Geschriebene Statusänderungen lösen eine Aktualisierung aus. Alle 30 Sekunden erfolgt zusätzlich ein Abgleich. Nach Rechteänderungen werden nur noch freigegebene Touren angezeigt.

Die Tour vor der Abfahrt online öffnen und den Tab geöffnet lassen. **Offline-Liste öffnen** zeigt Adresse, Baumzahl und Status der geladenen Tour. Bei erkanntem Netzausfall öffnet sich die Liste automatisch. Die Statusknöpfe merken Meldungen zunächst lokal vor. Bei Netzrückkehr startet der Abgleich. Bei Bedarf **Abgleichen** drücken. Auf „0 ausstehend“ achten, bevor der Tab geschlossen wird.

- Nur die bereits geöffnete Liste funktioniert offline. Anmeldung, erstmaliges Laden, Karte, neue Hinweise und Standortänderungen benötigen eine Verbindung.
- Der Tab hält Adressen im Arbeitsspeicher. Wenn verfügbar, speichert der Sitzungsspeicher ausstehende IDs, Versionsstände und Statuswerte. Ein geschlossener Tab kann ungesendete Meldungen verlieren.
- CTM prüft Rechte, Tourzugehörigkeit und Version beim Speichern erneut. Bei einem Konflikt den Online-Stand prüfen, die lokale Meldung verwerfen und den gewünschten Status gegebenenfalls neu setzen.

## Jahreswechsel

Unter **Jahresberichte** alle Zahlungen und offenen Stopps prüfen. Der Abschluss mit der angezeigten Bestätigung speichert die Summen und löscht die Saison-Einzeldaten dauerhaft aus CTM. Exportdateien und bestehende Sicherungen sind separat zu behandeln.

Erst nach dem Abschluss der aktuellen Aktion kann die Orga mit Abschluss- und PayPal-Recht im **Saisonwechsel** das nächste Abholdatum, den PayPal-Start und den Artikel festlegen. Erst die ausdrückliche Bestätigung aktiviert die neue Saison. Straßen, Touren, Besatzungen und Annahmestellen bleiben erhalten und müssen geprüft werden. Eine Saison beginnt am 1. Juli des Vorjahres und endet am 30. Juni.

## Betrieb und Tests

Vor einem lokalen Test mit Audio oder dem Veröffentlichen `python tools/voice-assets.py` ausführen. Der Image-Build erledigt das automatisch. Das Skript prüft die heruntergeladenen Dateien anhand festgelegter SHA-256-Werte. Die Anwendung lädt die Dateien für Transformers.js 3.8.1, ONNX Runtime und das quantisierte Whisper-Base-Modell von der eigenen Domain. Die Lizenztexte liegen unter `wwwroot/voice`.

Die Migration `SeasonOperations` konvertiert bestehende Eurobeträge in Cent. Vor dem manuellen Update nach [Betriebsanleitung](../../infra/README.md) sichern. Beträge und PayPal-Verknüpfungen vor dem Öffnen abgleichen. Aktionsberichte bleiben unangetastet.

Die Pilottests unter `tests/ctm-pilot/Suites` laufen über `dotnet run --file tests/ctm-pilot/RunPickupPilot.cs` und über den Release-Build der Lösung. Die Tests für den Jahreswechsel, konkurrierende Korrekturen und PayPal verwenden synthetische Daten.
