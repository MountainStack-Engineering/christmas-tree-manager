# CTM 0.8.0 · Diktieren mit optionaler ChatGPT-Auswertung

Weiter zu [CTM 0.9.0 · Einsatzleitung und Jahresvergleich](ctm-0.9.0.md).

Unter **Abholung erfassen** können angemeldete Personen mit Erfassungsrecht wie bisher das Mikrofon nutzen. Der [Ablauf der Spracherfassung](ctm-0.6.0.md) bleibt erhalten. Wenn das Projekt für die externe Auswertung freigegeben ist, erscheint vor dem Start zusätzlich **ChatGPT · GPT-6.3 Astra**. Wer ausschließlich in CTM auswerten will, entfernt das Häkchen vor dem Start.

Whisper Base erkennt das Audio im Browser. Bei aktiver Option sendet CTM den Text der aktuellen Äußerung ab vier Wörtern an die OpenAI Responses API. Er kann personenbezogene Daten wie Namen, Adressen und Ablagehinweise enthalten. Keine Audiodaten, Formulardatenbank, Straßenliste oder früheren Diktate werden angehängt. Der Aufruf setzt `store: false`. Die [Datenverarbeitung bei OpenAI](https://developers.openai.com/api/docs/guides/your-data) ist zusätzlich zum eigenen Datenschutzkonzept zu berücksichtigen. Keine persönlichen ChatGPT-Zugangsdaten oder CLI-Sitzungen auf den Server kopieren.

**Beispiel**

„Also die Anna Sommer aus dem Ahornweg sieben B hat zwei Bäume, nein doch drei Bäume, insgesamt neun Euro. Baum liegt im Hof.“

Astra ordnet die wörtlichen Textstellen zu. CTM prüft die Textstellen und ermittelt Hausnummer, Baumzahl und Eurobetrag selbst. Pflichtangaben und Straße müssen die bisherigen Prüfungen bestehen. Fehlende Angaben führen zu Rückfragen. Bei einer unsicheren KI-Zuordnung wird der Entwurf zurückgesetzt. Vollständige Anmeldungen werden sofort gespeichert. Auch ein plausibel verstandener Name kann falsch sein. Die letzten Einträge lassen sich in der Sitzungsübersicht kontrollieren.

- Stopp und Neustart bleiben lokale Befehle. Kurze Antworten verarbeitet CTM direkt.
- Bei API-Fehler, Zeitüberschreitung oder ausgeschöpftem Budget verarbeitet CTM das laufende Diktat und die restliche Sitzung lokal. Es gibt keine automatische Wiederholung der API-Anfrage.
- Nach einer Unterbrechung startet die nächste Mikrofon-Sitzung wieder mit der dann verfügbaren Auswertung.
- Das Abbrechen einer noch laufenden Anfrage verwirft ihre Antwort. Bereits übermittelte Texte können damit nicht zurückgerufen werden.

## Kosten und Freischaltung

Die Funktion ist ohne Freigabe abgeschaltet. [OpenAI verrechnet nach dem enthaltenen Guthaben auch gekauftes Guthaben](https://help.openai.com/en/articles/20001626-api-credits-benefit-for-eligible-chatgpt-subscriptions). Eine Projektgrenze allein gewährleistet keinen kostenlosen Betrieb. CTM kann die Abrechnungsart nicht am Projektschlüssel erkennen. Maßgeblich sind die Bedingungen der gesamten API-Organisation.

1. Nur für eine ausschließlich für CTM verwendete API-Organisation mit verifiziertem [enthaltenem Guthaben](https://developers.openai.com/api/docs/guides/chatgpt-api-credits) freischalten. Die [Abrechnung](https://platform.openai.com/settings/organization/billing/overview) darf keine bezahlten Guthaben, Zahlungsmittel, automatische Aufladung oder Rechnungsabrechnung zulassen. Bereits verknüpfte Organisationen nicht eigenmächtig wechseln. Bei unklarer Lage die Funktion deaktiviert lassen.
2. Aktuellen Restbetrag und Ablauf des Zuschusses in [Credit grants](https://platform.openai.com/settings/organization/billing/credit-grants) prüfen. Vor der Freigabe die [Standardpreise](https://developers.openai.com/api/docs/pricing) gegen die im Code verwendeten Werte abgleichen. Nur einen Projektschlüssel für CTM mit den notwendigen Berechtigungen für Responses und das gewünschte Modell verwenden.
3. Einmalig mit `python3 tools/voice-grant.py --help` die Parameter prüfen. Ein Betreiber erstellt mit dem Dienstkonto die Kontingentdatei im persistenten CTM-Datenverzeichnis. Die Eingabe erfolgt in ganzen US-Cent aus dem aktuell exklusiv verfügbaren Restbetrag. Eine bestehende Datei wird niemals überschrieben. Das folgende Beispiel enthält Platzhalter.

```sh
python3 tools/voice-grant.py /var/lib/ctm/data/voice-grant.sqlite \
  --project "$PROJECT_ID" --expires "$EXPIRY_WITH_UTC_OFFSET" \
  --available-us-cents "$CONFIRMED_REMAINING_CENTS" --exclusive-free-only-verified
```

4. Die Datei muss dem CTM-Dienstkonto (UID 1654) gehören und für SQLite im selben Verzeichnis beschreibbar sein. Im geschützten Server-Speicher `/etc/ctm/app.env` die Einstellungen `VoiceAi__Project`, `VoiceAi__ApiKey`, `VoiceAi__Ledger=/app/mnt/voice-grant.sqlite` und zuletzt `VoiceAi__IncludedOnly=true` hinterlegen. Den Schlüssel ausschließlich im geschützten Speicher eingeben. Container mit aktualisierter Konfiguration neu erstellen. Der interne TCP-Proxy verbindet nur zu `api.openai.com:443` über Port 8446. Die TLS-Prüfung bleibt in der Anwendung.
5. Vor weiteren Freigaben, einer Wiederherstellung, dem Wechsel des Projekts oder Änderungen an der Abrechnung die Funktion deaktivieren und den Zugang sperren. Keine parallelen Kopien des Kontingents, keine Rücksicherung eines älteren Zählerstands. Bei Verlust bleibt die Funktion aus, bis der Restbetrag erneut geprüft wurde.

CTM nutzt 80 Prozent des bestätigten Guthabens als Obergrenze. Das Programm reserviert vor jedem Aufruf atomar 20 US-Cent und gibt nach erfolgreicher Abrechnung nur die Differenz frei. Die Kalkulation verwendet 8 USD je Million Eingabetokens und 40 USD je Million Ausgabetokens einschließlich Reasoning bei Standardgeschwindigkeit. Der gesamte JSON-Anfragetext ist auf 8192 Byte begrenzt, die Ausgabe auf 1024 Tokens. Die Datenbank enthält Projektkennung, Ablauf, verbleibende Mikro-US-Dollar, Anzahl der Versuche und Sperrstatus. Unklare Verbräuche behalten die Reservierung. Fünf Minuten vor Ablauf oder bei zu geringem Restbetrag greift die lokale Erkennung. Die Freigabe erneuert sich nicht automatisch.
