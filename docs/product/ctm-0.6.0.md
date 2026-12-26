# CTM 0.6.0 · Anmeldungen diktieren

## Eine Serie starten

1. **Abholungen → Abholung erfassen** öffnen. Datum prüfen und Annahmestelle wählen. Ist die Stelle noch leer, fragt CTM im Gespräch danach.
2. **Mikrofon starten** drücken und den Mikrofonzugriff erlauben. Auf **Ich höre zu** warten.
3. Pro Anmeldung einen zusammenhängenden Satz mit Name, Straße, Hausnummer, Baumzahl und Gesamtbetrag in Euro sprechen. Einen Hinweis direkt am Ende desselben Diktats ergänzen.

> Anna Sommer, Ahornweg sieben B, zwei Bäume, sechs Euro. Hinweis, Baum liegt im Hof.

Nach einer Sprechpause von etwa anderthalb Sekunden beginnt die Erkennung. Die Bearbeitungszeit hängt vom Gerät ab. Rückfragen stehen im Mikrofonbereich. Wenn der Browser eine lokale deutsche Stimme zur Verfügung stellt, liest er sie vor. Bitte die Frage ausreden lassen. Während der Wiedergabe pausiert die Erfassung.

Bei fehlenden Angaben reicht eine kurze Antwort wie „sieben B“, „zwei“ oder „sechs Euro“. CTM gleicht die Straße und den Hausnummernbereich mit dem Verzeichnis ab. Ein unbekannter oder nicht eindeutig zuordenbarer Abholort erfordert eine Rückfrage. Falls nötig das Mikrofon stoppen und die Adresse im Formular auswählen.

**Vollständige Anmeldungen speichert CTM sofort ohne Rückbestätigung.** Weder ein Baum noch drei Euro werden stillschweigend angenommen. Nach „Gespeichert“ beginnt die nächste Anmeldung mit leerem Formular. Nur Datum und Annahmestelle bleiben. Die letzten Einträge stehen in der Sitzungsübersicht. Auch plausibel erkannte Namen und Beträge können falsch sein. Bei Bedarf die gespeicherte Abholung in der Liste korrigieren.

## Unterbrechen

- **„Von vorne“** verwirft ausschließlich den offenen Entwurf. Bereits gespeicherte Anmeldungen bleiben erhalten.
- **„Stopp“** oder **Mikrofon stoppen** schaltet das Mikrofon aus. Der laufende Entwurf bleibt im Formular. Noch nicht ausgewertete Audioabschnitte gehen verloren. Ein bereits ausgelöster Speichervorgang kann noch abgeschlossen werden.
- Ein Tabwechsel oder das Verlassen der Seite beendet die Aufnahme. Nach einem Verbindungsfehler vor erneutem Diktat die zuletzt gespeicherten Abholungen prüfen.

Ab 0.8.0 gibt es eine [optionale Auswertung längerer Diktate mit ChatGPT](ctm-0.8.0.md). Die Freigabe ist an Projekt und Guthaben gebunden.

## Betrieb

CTM braucht eine aktive Sitzung mit Erfassungsrecht, HTTPS und einen Browser mit Mikrofonzugriff und AudioWorklet. Beim ersten Start lädt das Gerät das lokale Sprachmodell und die Laufzeit von CTM (rund 100 MB). Die Erkennung erfolgt im Browser. CTM erhält den erkannten Text und speichert die Anmeldedaten über den regulären Dienst. CTM legt keine Audiodateien oder gesonderten Gesprächsprotokolle an.

Für den lokalen Modellaufbau dient `python tools/voice-assets.py`. Der reguläre Image-Build führt diesen Schritt aus. Die Prüfungen in `tests/ctm-pilot/Suites/VoiceChecks.cs` verwenden ausschließlich synthetische Angaben.
