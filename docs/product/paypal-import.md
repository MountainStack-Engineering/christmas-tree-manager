# PayPal-Zahlungen als Abholungen übernehmen

## Automatischer Import

Bei aktivierter Automatik prüft CTM beim Serverstart und danach alle 15 Minuten den Zeitraum vom eingestellten Startdatum bis heute. **Start** zeigt den letzten erfolgreichen Abruf, die übernommenen Anmeldezahlungen und mit Geldrecht auch die Zusatzspenden. Bei offenen Fällen stehen dort die Gründe und der Knopf **Fälle prüfen**. Bei einem Abruffehler bleibt der letzte erfolgreiche Stand sichtbar. Meldungen bleiben in CTM.

- Für eine automatische Anmeldung braucht CTM eine erfolgreiche, passende Zahlung, einen Namen, eine eindeutige Lieferadresse, eine klare Baumzahl, mindestens 3 € pro Baum und genau eine Annahmestelle „PayPal“. Zahleradressen, zusätzliche Adresshinweise, gemischte Warenkörbe und Zahlungen nach dem Abholtag erfordern eine Prüfung.
- In einem Mehrfamilienhaus zählt jeder vollständige Name als eigene Anmeldung. Stimmen in derselben Saison Name, Straße, Hausnummer und Zusatz überein, addiert CTM bei offenen Abholungen Bäume und Beträge. Groß- und Kleinschreibung und überzählige Leerzeichen spielen keine Rolle. Das gilt auch für Formular, Diktat und Korrekturen. Bereits geprüfte Abholungen bleiben zur Klärung stehen.
- Jede Zahlung behält ihre eigene Transaktions-ID. Ein erneuter Abruf derselben Zahlung erhöht die Summen nicht. Zwei unterschiedliche Anmeldezahlungen derselben Person für denselben Ort ergeben eine Tourzeile.
- Die Startseite und der Jahresbericht rechnen jede Buchung der ursprünglichen Annahmestelle zu. Bei 4 € am Schalter und 6 € über PayPal stehen 10 € bei der Abholung und jeweils 4 € bzw. 6 € in der Auswertung. Eine später zugeordnete Spende folgt der zugehörigen Buchung. Eine Abholung kann deshalb bei mehreren Annahmestellen erscheinen und zählt insgesamt einmal.
- Das Bearbeitungsformular zeigt die weiteren Buchungen einzeln. Änderungen der Gesamtsummen werden der ersten Buchung zugerechnet. Die Gesamtsummen dürfen die weiteren Buchungen nicht unterschreiten.
- Eine Zusatzspende wird automatisch zugeordnet, wenn genau eine passende Anmeldung desselben PayPal-Kontos im unten beschriebenen Zeitfenster vorliegt. Eine noch ungeklärte Anmeldung blockiert auch die zugehörige Spende. Name und E-Mail allein reichen nur für manuelle Vorschläge.
- Offene Fälle stehen in der Vorschau zuerst. Nach einer manuellen Übernahme prüft CTM den Stand erneut. Nach dem Jahresabschluss endet der automatische Abruf für die Aktion.

## Manuell prüfen und übernehmen

1. **Abholungen → PayPal-Import** öffnen. Oben stehen die Umgebung und der für die Saison konfigurierte Artikel.
2. Den Zahlungszeitraum auswählen und **Zahlungen abrufen** drücken. Bei laufender Automatik öffnet sich die Vorschau direkt mit dem Aktionszeitraum. Über **Zeitraum ändern** sind bis zu 31 Kalendertage möglich. Voreingestellt sind die letzten sieben Tage nach deutscher Ortszeit. [PayPal Transaction Search](https://developer.paypal.com/api/transaction-search/v1/search-get) kann neue Buchungen mit bis zu drei Stunden Verzögerung zeigen.
3. Die Annahmestelle wählen. Eine eindeutig „PayPal“ benannte Annahmestelle wird vorausgewählt. Bei Bedarf vorher unter **Annahmestellen** anlegen.
4. Abholort und Baumzahl pro Zahlung prüfen. Unter **Bearbeiten** lassen sich Name, Straße, Hausnummer, Zusatz, E-Mail und der Hinweis für das Sammelteam korrigieren. Bei einer Zahleradresse den Abholort besonders prüfen.
5. Die gewünschten Zahlungen anhaken und **Auswahl übernehmen** drücken. Die Auswahl bleibt beim Blättern bestehen. Ein Wechsel des Zeitraums verwirft den Entwurf. Die Vorschau allein legt keine Abholungen an.

Der Import verwendet die Lieferadresse und ersatzweise die Zahleradresse. Straße, Ort oder Ortsteil, PLZ und Hausnummernbereich dienen der Zuordnung zu den vorhandenen Straßen. Unklare Treffer erfordern eine manuelle Auswahl. Die Sammeltour ergibt sich wie bei jeder Abholung aus der Straße.

Bei einem passenden Artikel zählen die übermittelten Stückzahlen dieses Artikels. Bei einem passenden Verwendungszweck kann die Menge einer einzelnen Position dienen. Fehlt eine eindeutige Menge, ist **1 Baum** voreingestellt. Der Betrag kann eine zusätzliche Spende enthalten. Er fließt als Bruttobetrag der gesamten Zahlung vor PayPal-Gebühren ein. Gemischte Warenkörbe und schon von Hand erfasste Anmeldungen bitte gesondert prüfen.

## Zahlung ohne Anmeldung erledigen

Bei einer Zahlung, für die keine neue Abholung nötig ist, **Ohne Anmeldung erledigen** wählen und mit **Erledigen** bestätigen. Für separate Spenden gibt es **Ohne Zuordnung erledigen**. Das gilt jeweils nur für die gewählte Zahlung. Andere Zahlungen werden davon unabhängig geprüft.

CTM speichert den Erledigungsvermerk mit dem Zahlungsschlüssel und den Zeitpunkten bis zum Saisonabschluss. Es entstehen keine Anmeldung und keine Gutschrift in der Einnahmen- oder Spendenstatistik. Bei PayPal ändert sich nichts. Die Automatik überspringt den Fall und die Warnung auf der Startseite entfällt nach der nächsten Prüfung.

Im PayPal-Import den betreffenden Zeitraum abrufen und **Wieder öffnen** bestätigen, um den Fall erneut prüfen zu lassen. Eindeutige Zahlungen kann die Automatik dann wieder übernehmen. Bereits übernommene Zahlungen bleiben auch nach dem Löschen der Anmeldung gegen Doppelimport geschützt.

## Zusätzliche PayPal-Spenden

Die Registerkarte **Spenden** erscheint für Konten mit Import- und Geldrecht, sobald der Abruf Spendenvorschläge enthält. Die Menge auf einem Spendenbeleg hat keinen Einfluss auf die Baumzahl.

- Der feste Spendenzweck aus der Beispielbenachrichtigung kann über `PayPal__DonationMarker` angepasst werden. Der Abgleich berücksichtigt Artikel, Artikelbeschreibung, Betreff und Notiz. Andere als Spende gekennzeichnete Zahlungen (`T0013`) erscheinen nur mit einem passenden Vorschlag oder einem vorhandenen Import. Die Markierung für die Anmeldung hat Vorrang.
- Die Zuordnung vergleicht Anmeldungen am Spendentag und bis zu sieben Kalendertage zuvor. Bei vorhandenen PayPal-Zeitstempeln muss die Anmeldung spätestens zur Spende erfolgt sein. Stimmen beide PayPal-Kontokennungen überein, ist das der stärkste Hinweis. Bei abweichenden Kennungen entsteht kein Vorschlag. Fehlt eine Kennung, dienen zuerst die E-Mail-Adresse und dann der vollständige Name als Vergleich. Die Kontokennung steht nur im aktuellen Abruf zur Verfügung.
- Bei genau einem besten Treffer zeigt das Formular einen Vorschlag. Mehrere gleich gute Treffer erfordern eine Auswahl. Unter **Suchen** lassen sich auch Anmeldungen ab 90 Tagen vor Beginn des Abrufzeitraums über Name, Straße oder E-Mail suchen. Pro Suchbegriff erscheinen bis zu 25 Ergebnisse. Ein gleicher Name allein kann täuschen. Bitte Abholadresse und Person kontrollieren.
- Bei der manuellen Übernahme jede Spende einzeln anhaken. Bei einer neuen Anmeldung diese im selben Import ebenfalls anhaken. Für eine bereits gespeicherte Anmeldung kann die Spende separat übernommen werden. Die zugehörige Annahmestelle ergibt sich aus der Abholung. Ohne verlässliche Zuordnung die Spende offen lassen.
- Weitere Zahlungen derselben Person sind möglich. Jede Spende wird mit Transaktions-ID, Zeitpunkt und Betrag in Cent getrennt gespeichert. Der ursprüngliche Anmeldebetrag bleibt erhalten. Bei einem erneuten Abruf zeigt die Vorschau die bereits zugeordnete Anmeldung, sofern sie im Suchzeitraum liegt.

### Auswertung

**Start → Spenden je Annahmestelle** zeigt für Konten mit Lese- und Geldrecht die Aufteilung in Mehrbeträge bei der Anmeldung und spätere PayPal-Spenden. Eine Zeile aufklappen, um Anmeldezahl, Einnahmen und den Anteil an allen Spenden zu sehen. Der Durchschnitt bezieht sich auf alle Anmeldungen der Stelle. Die Rangfolge kann nach Summe, Durchschnitt oder Name sortiert werden.

Bei der Anmeldung zählt der positive Anteil über 3 € pro Baum. Ein zu niedriger Betrag kürzt keine andere Spende. Separate PayPal-Spenden zählen in voller Höhe. Im Tagesdiagramm sind sie dem Anmeldedatum zugeordnet. Die Annahmestelle folgt der aktuellen Anmeldung. Nach deren Löschung bleiben bereits bestätigte separate Spenden in den Gesamtsummen erhalten und erscheinen als gesonderter Hinweis ohne Zuordnung. Die Abholungsliste und ihre Exporte behalten den ursprünglichen Anmeldebetrag.

## Konto anbinden

- Im [PayPal Developer Dashboard](https://developer.paypal.com/dashboard/applications) eine REST-App für das empfangende Geschäftskonto einrichten und für die gewählte Umgebung **Transaction Search** aktivieren. Zur [Einrichtung der Berichtsberechtigung](https://developer.paypal.com/community/blog/PayPal_AG_Grid_Part_1/) und [Authentifizierung](https://developer.paypal.com/api/rest/authentication/) siehe PayPal.
- Client-ID und Secret über die geschützte Serverkonfiguration der App bereitstellen. Keine Zugangsdaten in Git, Screenshots oder den Browser übernehmen. Für Tests eine getrennte Testdatenbank verwenden. Auch importierte Sandbox-Anmeldungen erscheinen in der angeschlossenen Datenbank.
- Dienst nach der Konfigurationsänderung neu starten. Die App wendet beim Start die Migration für die Importhistorie im Anwendungsspeicher an. Die Verknüpfung zur Abholung ist optional, der Zahlungsschlüssel eindeutig.
- Zuerst eine bekannte Zahlung über einen kleinen Zeitraum abrufen. Mit der PayPal-Ansicht Namen, Lieferadresse, Anzahl, Datum und Betrag vergleichen. Erst danach bestätigen und durch erneuten Abruf den Hinweis **Bereits übernommen** prüfen.

| Umgebungsvariable | Einstellung |
| --- | --- |
| `PayPal__Mode` | `Sandbox` als Standard oder ausdrücklich `Live` für das echte Konto |
| `PayPal__AutoFrom` | Optionales Startdatum im Format `yyyy-MM-dd`, z. B. `2026-12-01`. Aktiviert die Automatik nur in Live. Startdatum und Abholtag müssen in derselben Aktion liegen. Vor der nächsten Aktion Datum, Abholtag und Artikel anpassen. |
| `PayPal__Gateway` | Im Produktions-Compose auf `true` gesetzt. Der interne TCP-Proxy leitet Port 8445 ausschließlich an `api-m.paypal.com:443` weiter. Die Sandbox bleibt in Produktion gesperrt. |
| `PayPal__ClientId` | Client-ID der REST-App aus dieser Umgebung |
| `PayPal__ClientSecret` | Secret derselben REST-App aus dem Secret-Speicher |
| `PayPal__Marker` | Optional für einen Saisonwechsel. Standard ist `Aktion Christbaum 2027 - Anmeldung` |

## Rechte bei der Einrichtung

Für den Live-Abruf müssen die Rollenrechte aktiv sein. Die Rolle braucht **PayPal-Zahlungen importieren** (`geld.paypal`), **Abholungen erfassen** und **Abholungen suchen und lesen**. Beim erstmaligen Einschalten erhält die Orga alle drei Rechte. Die Entwickleranmeldung funktioniert für den Abruf ausschließlich in der Sandbox.

Bestehende Rollen bleiben beim Update unverändert. Wer das Recht selbst besitzt, kann es in der Rollenverwaltung weitergeben. Falls es noch niemand besitzt, muss die Datenbankadministration es einmalig in der **Identity-Datenbank** vergeben. Vorher Rollennamen, Mitglieder und Zuständigkeit für das PayPal-Konto kontrollieren. Diese optionale Vorlage gilt für eine vorhandene Rolle namens „Orga“ mit Verwaltungs-, Erfassungs- und Leserecht. Bei abweichendem Namen den Vergleich mit `NormalizedName` entsprechend anpassen.

```sql
INSERT INTO "AspNetRoleClaims" ("RoleId", "ClaimType", "ClaimValue")
SELECT r."Id", 'ctm:recht', 'geld.paypal'
FROM "AspNetRoles" r
WHERE r."NormalizedName" = 'ORGA'
  AND 3 = (
    SELECT COUNT(DISTINCT c."ClaimValue") FROM "AspNetRoleClaims" c
    WHERE c."RoleId" = r."Id" AND c."ClaimType" = 'ctm:recht'
      AND c."ClaimValue" IN ('verwaltung.konten', 'abholungen.erfassen', 'abholungen.lesen')
  )
  AND NOT EXISTS (
    SELECT 1 FROM "AspNetRoleClaims" c
    WHERE c."RoleId" = r."Id" AND c."ClaimType" = 'ctm:recht' AND c."ClaimValue" = 'geld.paypal'
  );
```

Danach die Rechte der Rolle prüfen und die Seite **Abholungen** neu öffnen.

## Welche Daten die App verarbeitet

Der Server ruft die Kontobewegungen des Zeitraums lesend ab. In der Vorschau erscheinen nur erfolgreiche, positive EUR-Zahlungen bekannter [Zahlungsarten](https://developer.paypal.com/reports/reference/t-codes/). Für Anmeldungen müssen Artikelname, Betreff oder Zahlungsnotiz vollständig mit dem konfigurierten Text übereinstimmen. Großschreibung und mehrfache Leerzeichen spielen keine Rolle. Für Zusatzspenden gelten die eigenen Zuordnungsregeln. Sonstige Buchungen erscheinen nur in der Gesamtzahl der geprüften Bewegungen. Bei mehr als 5.000 Bewegungen den Zeitraum verkürzen.

Vor der manuellen Übernahme ruft die App den Zeitraum erneut ab und prüft die ausgewählten Zahlungen sowie die Rechte. Sie schließt erkennbare Stornos und verknüpfte Rückzahlungen im abgefragten Zeitraum aus. Erkennt der nächste Abruf ein Storno oder eine verknüpfte Erstattung zu einer bereits übernommenen Zahlung, erscheint auf Start ein Prüfhinweis. Unter **Fälle prüfen** zeigt CTM die betroffene Transaktion und die Anmeldung, sofern sie noch vorhanden ist. Die Orga klärt Betrag und Abholung einzeln. CTM löscht oder verrechnet nichts automatisch. Rückzahlungen außerhalb des Abrufzeitraums oder ohne passende PayPal-Referenz müssen separat geprüft werden. Der Import verändert keine Zahlung bei PayPal.

Die ausgewählten Abholungen werden zusammen gespeichert. Für den Dublettenschutz bleiben Umgebung, Transaktions-ID und Importzeit nach dem einzelnen Löschen einer Abholung bis zum [Jahresabschluss](ctm-pilot.md#jahresberichte-und-abschluss) erhalten. Der Abschluss löscht auch diese Einträge und sperrt den abgeschlossenen Zeitraum bereits vor dem PayPal-Abruf. Anmeldungen mit PayPal-Zahlungen lassen sich nur innerhalb derselben Saison verschieben. Für dieselbe Transaktion kann dann nur manuell wieder eine Abholung angelegt werden. Eine andere Transaktions-ID an derselben Adresse kann eine weitere Anmeldung sein. Die Automatik berücksichtigt bereits in CTM erfasste Papieranmeldungen beim Adressvergleich.

Die App übernimmt keine Zahlungsnotizen oder Transaktionskennungen in die Hinweise auf den Tourblättern. Die Benachrichtigung aus Outlook ist für den laufenden Betrieb entbehrlich.
