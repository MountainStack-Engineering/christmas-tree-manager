# CTM 0.15.0 · Spracherfassung mit GPT-Transcribe

Nach dem Start übermittelt der Browser nach einer Pause von rund 1,3 Sekunden abgeschlossene Sprachabschnitte als PCM16 an den angemeldeten CTM-Dialog. Nach Prüfung des Erfassungsrechts und einer atomaren Budgetreservierung erzeugt CTM im Speicher eine WAV-Datei und übermittelt sie an [OpenAI Audio Transcriptions](https://developers.openai.com/api/docs/guides/speech-to-text). Deutsch, Orte und ausgewählte Straßennamen dienen als Hinweise. CTM prüft die Antwort anhand seines Straßenverzeichnisses und der Formularregeln. Mehrdeutige Adressen bleiben zur Bestätigung offen. Eindeutige vollständige Anmeldungen werden sofort gespeichert. Gleich klingende Namen können abweichen.

CTM legt keine Tondateien oder Rohtranskripte ab. Sprachabschnitte können Namen, Adressen und Umgebungsstimmen enthalten. Der Hinweis steht vor dem Start im Formular. Stopp und Tabwechsel beenden die Aufnahme. Bereits übertragene Abschnitte können berechnet werden. Es gibt keine automatische Wiederholung und keinen Wechsel zu einem Geräte-Modell. Ohne Zugang bleibt die manuelle Anmeldung verfügbar.

## Bezahlte Freigabe für die Aktion 2027

Für den produktiven Server ein separates OpenAI-Projekt mit einem eingeschränkten Projektschlüssel für Audio-Transkriptionen verwenden. Den Schlüssel ausschließlich im geschützten Serverspeicher hinterlegen. Die Grenzen gelten für die in CTM ausgelösten API-Aufrufe.

Einmalig auf dem Server als Dienstbenutzer mit UID 1654 das Kontingent anlegen. Der Befehl verweigert das Überschreiben einer vorhandenen Datei.

    python3 tools/voice-grant.py /var/lib/ctm/data/voice-audio-2027.sqlite --project "$PROJECT_ID" --paid-audio-2027

In der geschützten Datei /etc/ctm/app.env werden VoiceAi__Project, VoiceAi__ApiKey, VoiceAi__Ledger=/app/mnt/voice-audio-2027.sqlite, VoiceAi__PaidSeason=2027 und VoiceAi__Transcription=true benötigt. Die bisherige Freigabe VoiceAi__IncludedOnly muss aus sein. Nach einer Änderung der Umgebung den App-Container mit dem verifizierten Image neu erstellen und Erreichbarkeit prüfen. Bei einem Wechsel des Schlüssels im selben Projekt das bestehende Kontingent beibehalten. Bei Verlust, Rücksicherung eines älteren Zählerstands, Preis- oder Projektwechsel den Zugang vorher sperren und den Verbrauch prüfen.

Alle berechtigten Konten teilen sich 5 USD für die Saison 2027. Die zusätzliche Textauswertung ist in diesem Modus gesperrt. [GPT-Transcribe](https://developers.openai.com/api/docs/models/gpt-transcribe) kostet zum Stand der Einführung 0,0045 USD je Audiominute. CTM reserviert eine Minute pro Abschnitt von höchstens 39 Sekunden. Mit einem gültigen Dauerbeleg wird die Differenz zur auf volle Sekunden aufgerundeten Dauer freigegeben, mindestens die selbst berechnete Aufnahmedauer bleibt belastet. Bei fehlendem Beleg oder einem Fehler bleibt die volle Reservierung bestehen. Die Sperre greift bei unzureichendem Rest, bei verweigertem Zugang und fünf Minuten vor dem Saisonende am 1. Juli 2027 um 00 Uhr deutscher Zeit. Das Kontingent wird nicht automatisch erneuert.
