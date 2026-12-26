# CTM 0.7.0 · Fahrzeugkarte und Prognose

## Im Fahrzeug

1. Die Sammeltour per QR-Code und PIN oder über das CTM-Konto im Einsatzmodus öffnen.
2. **Standort teilen** auf einem Gerät der Besatzung drücken. Dem Browser den Standortzugriff erlauben. Die Uhrzeit und die Genauigkeit in Metern zeigen die letzte bestätigte Übermittlung an.
3. Den Tab sichtbar halten. **Freigabe beenden**, Wechsel in den Hintergrund oder eine erkannte Offline-Verbindung beenden die Freigabe. Bei der Rückkehr erneut starten.

Die Freigabe gilt für eine Tour und deren aktuelles Fahrzeug. Solange ein Gerät eine gültige Position liefert, kann ein zweites die Position dieser Tour nicht übernehmen. Weitere Geräte können weiterhin Bäume abhaken. Ohne Freigabe bleiben die übrigen Funktionen einschließlich der lokalen blauen Standortanzeige verfügbar.

CTM fragt bei laufender Freigabe etwa alle zwölf Sekunden einen aktuellen Standort ab. Nur Messungen innerhalb der Traunsteiner Karte mit höchstens 200 Metern gemeldeter Ungenauigkeit werden angenommen. Bei fehlender Verbindung werden keine Standorte nachgesendet. Die Berechtigung und bei Tourzugängen die Gültigkeit des Ausdrucks werden bei jeder gültigen Meldung geprüft.

Im reinen Microsoft-Modus prüft CTM die Mandantenbindung, die Kontosperre und die aktuellen Rechte des Ausstellers. Das Tourblatt funktioniert auch nach dessen Abmeldung. Die Besatzung erhält damit nur Zugriff auf die gedruckte Tour.

## Auf der Startseite

Die Kachel **Sammeltag** ist für angemeldete Benutzer mit Leserecht für alle Sammeltouren sichtbar. Ein Tourblatt oder das Leserecht für einzelne Touren reicht dafür nicht aus. Am konfigurierten Abholtag oder bei einer aktiven Standortmeldung öffnet sich die Karte automatisch. **Fahrzeuge anzeigen** öffnet sie auch sonst. Über die GPS-Schaltfläche in der Liste springt die Karte zum Fahrzeug, **Alle Fahrzeuge** stellt die Übersicht wieder her.

- Die aktuelle Meldung zeigt die Uhrzeit und Genauigkeit. Nach 45 Sekunden erscheint „Veraltet“. Nach 90 Sekunden fällt die Position aus der Anzeige. Die Karte und die Liste gleichen sich ungefähr alle zehn Sekunden ab.
- Die Anwendung hält nur die letzte Meldung je Tour im Arbeitsspeicher der einzelnen CTM-Instanz. Beim Beenden entfernt sie die Meldung. Bei einem Verbindungsabbruch greift die Zeitgrenze. Ein Neustart leert den Speicher. Es wird keine Fahrstrecke in der Datenbank oder im Änderungsverlauf abgelegt.
- Fortschritt und Status beziehen sich auf die Bäume der aktiven Saison. Geprüft sind abgeholte und als fehlend gemeldete Bäume. Erneut geöffnete Abholungen zählen wieder als offen. Eine offene Anmeldung ohne Tour erscheint als Hinweis.

## Prognose

Die Prognose verwendet pro Tour die jüngsten Statusmeldungen der aktuell geprüften Anmeldungen am heutigen Berliner Kalendertag, höchstens aus den letzten 60 Minuten. GPS, Freitextänderungen und Markierungen beeinflussen die Schätzung nicht.

Mindestens drei verschiedene Meldezeitpunkte müssen mindestens drei Minuten abdecken. Die erste Meldung startet die Zeitmessung. Liegt die erste Meldung zwölf Minuten zurück und wurden seitdem vier weitere Bäume geprüft, rechnet CTM mit drei Minuten pro Baum. Für acht noch offene Bäume wird eine Restzeit von etwa 24 Minuten angezeigt.

Nach mehr als 20 Minuten ohne neue Meldung, bei einer Restzeit über zwölf Stunden oder bei zu wenigen Messwerten entfällt die Schätzung. Das Gesamtende ist die späteste geschätzte Fertigstellung einer noch offenen Tour. Es erscheint erst, wenn alle offenen Touren eine Schätzung haben und keine Abholung ohne Tour offen ist. Die letzte Abholung beendet die Tour. Fahrt zur Entladung und Rückkehr zur Wache sind nicht eingerechnet.
