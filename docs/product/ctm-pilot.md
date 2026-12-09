# CTM-Pilot: Abholung erfassen und auf der Sammlungstour wiederfinden

Pilotablauf zu Issue #9. Das Orga-Team erfasst eine Abholung über **Anmeldungen → Abholung erfassen**. Danach findet es sie über **Sammlung → Tour → Anmeldungen** auf der Sammlungstour, die der Straße zugeordnet ist. Der Pilot läuft lokal mit synthetischen Daten in einer frischen SQLite-Datenbank.

Außerhalb dieses Pilots liegen die Produktivumstellung, echte Daten, der PayPal-Import und die Datenmigration.

## Was sich in der Erfassungsmaske geändert hat

- **Deutsche Meldungen am Feld.** Die Pflichtfelder der Maske *Neue Anmeldung* melden sich auf Deutsch:

  | Feld | Meldung |
  | --- | --- |
  | Anmeldedatum | Bitte Anmeldedatum angeben. |
  | Anmeldestelle | Bitte Annahmestelle auswählen. |
  | Name | Bitte Namen angeben. |
  | Straße | Bitte Straße auswählen. |
  | Hausnummer | Bitte Hausnummer angeben. |
  | Anzahl Bäume | Bitte Anzahl der Bäume angeben. |
  | Betrag | Bitte Betrag angeben. |

- **Ohne Adresse wird nichts gespeichert.** Straße und Hausnummer bilden die Adresse. Fehlt eine davon, bleibt der Dialog offen und die Meldung erscheint unter dem leeren Feld. Alle übrigen Eingaben bleiben stehen, und es entsteht keine Anmeldung. Das gilt für **Speichern**, für **Speichern&Neu** und für das Tastenkürzel **Strg+Enter**. Bisher hat Strg+Enter die Prüfung übersprungen und nur „Anmeldung konnte nicht erstellt werden“ gezeigt.
- **Beschriftungen gehören zu ihrem Feld.** Die Beschriftungen *Anmeldestelle*, *Name* und *Straße* verweisen jetzt auf ihr Eingabefeld.
- **Neue Straßen behalten ihre Tour.** Wählt man beim Anlegen einer Straße (**Straßen → Add**) eine Sammlungstour oder Zetteltour, wird diese Auswahl jetzt gespeichert. Bisher blieb die neue Straße ohne Tour, und ihre Abholungen erschienen auf keiner Sammlungstour, bis man die Straße nachträglich bearbeitete.

## Automatisierter Durchlauftest

Aufruf aus dem Wurzelverzeichnis des Repositorys:

```sh
dotnet run --file tests/ctm-pilot/RunPickupPilot.cs
```

Voraussetzungen: das .NET-10-SDK und Zugriff auf die NuGet-Quelle für die Wiederherstellung. Ein Browser, Docker oder eine laufende App werden nicht gebraucht.

Der Test arbeitet so:

- Jeder Aufruf führt den ganzen Durchlauf zweimal aus, jedes Mal auf einer eigenen, neuen SQLite-Datenbank im temporären Verzeichnis des Systems. Der Test prüft, dass sie vor dem Start nicht existiert und nach den Migrationen leer ist. Dann schreibt er die synthetischen Stammdaten aus der Tabelle unten. Annahmestelle und Touren schreibt er direkt, die beiden Straßen legt er wie in der Anleitung über **Straßen → Add** mit gewählter Sammlungstour an. Am Ende jedes Durchlaufs löscht er die Datenbank wieder. Jeder Durchlauf beginnt also mit frischem Zustand.
- Er rendert die echten Komponenten serverseitig: die Seite *Straßen* mit dem Dialog *Neue Straße*, die Seite *Anmeldungen* mit dem Radzen-Dialog *Neue Anmeldung* und die Touransicht *RegistrationsForCollectionTour*. Gespeichert wird über die echte EF-Core-Speicherung. Ersetzt sind nur die Browserdienste, also JavaScript-Interop und Navigation.
- Jede Prüfung steht als `PASS` oder `FAIL` mit ihrer Kriteriums-ID in der Ausgabe. Exitcode `0` heißt alles grün, `1` heißt mindestens eine Abweichung.

| ID | Was der Test prüft |
| --- | --- |
| AC3 (Einrichtung) | Beide Straßen, über **Straßen → Add** mit Sammlungstour angelegt: Der Dialog schließt, und die gespeicherte Straße ist über einen neuen Datenkontext der gewählten Tour zugeordnet. |
| AC2 | Vier Fälle: fehlende Straße mit **Speichern**, fehlende Hausnummer mit **Speichern&Neu**, fehlende Straße mit **Strg+Enter** und fehlende Hausnummer mit **Strg+Enter**. In jedem Fall: Die deutsche Meldung steht am leeren Feld, und dessen Beschriftung verweist auf dieses Feld. Annahmestelle, Name, Hausnummer oder Straße, Zusatz und Baumanzahl bleiben erhalten. Der Dialog bleibt offen, es öffnet sich kein weiterer Dialog, und es erscheint kein Erstellungsfehler. Über einen neuen Datenkontext bleiben die Datenbank und beide Touren leer. |
| AC1 | Eine gültige Abholung *Ahornweg 7b* mit zwei Bäumen, über **Speichern** erfasst: kein Fehlerhinweis, die Erfolgsmeldung erscheint, und der Dialog schließt mit Ergebnis. Nach erneutem Laden gibt es genau eine Anmeldung. Die Pilot-Tour Nord zeigt genau eine Zeile mit der Adresse `Musterstadt \| Ahornweg 7b` und der Anzahl `2`. |
| AC3 | Beide Touren werden getrennt über ihre IDs geöffnet. Die ID der gespeicherten Abholung steht genau einmal in der Pilot-Tour Nord und keinmal in der Pilot-Tour Süd, die auch keine Zeile mit der Adresse zeigt. Beide Durchläufe beginnen auf einem neuen, leeren Store und erzeugen je eine eigene Abholung. |

Grenzen des Tests:

- Die Straßen- und Annahmestellen-Auswahl ist virtualisiert und braucht ohne Browser eine Layoutmessung. Der Test wählt deshalb über die Auswahlmethode der Radzen-Komponente, die sonst ein Klick auf den Listeneintrag auslöst.
- Strg+Enter löst der Test so aus, wie das Browser-Skript die .NET-Seite aufruft.
- Die Anmeldegrenze `[Authorize]` prüft der Router der App. Der Test rendert die Komponenten direkt und deckt die Anmeldung daher nicht ab.

## Bedienbarer Stand lokal

Für die Abnahme startet man die App lokal mit einer eigenen, leeren SQLite-Datenbank. Die App lauscht dabei nur auf der Loopback-Adresse. Die Einstellungen `DatabaseProvider` und `ConnectionStrings:Application` gelten für beide Datenkontexte (Anwendung und Identität), deshalb setzt man sie vor dem Start explizit:

```sh
export ASPNETCORE_ENVIRONMENT=Development
export DatabaseProvider=Sqlite
export ConnectionStrings__Application="Data Source=$(mktemp -d)/ctm-pilot.db"
dotnet run --project src/ChristmasTreeManager --urls http://127.0.0.1:5000
```

Beim Start legt die App die Tabellen über die Migrationen an. Danach `http://127.0.0.1:5000` im Browser öffnen.

**Anmeldung.** Nur in der Umgebung `Development` nimmt die Anmeldeseite den lokalen Entwicklungszugang an: Benutzername `admin`, Kennwort `admin`. In jeder anderen Umgebung ist er abgeschaltet. Die App selbst prüft die Loopback-Adresse nicht. Dass nur der eigene Rechner zugreift, sorgt allein der Start mit `--urls http://127.0.0.1:5000`. Die Seiten *Anmeldungen* und *Sammlung* bleiben ohne Anmeldung gesperrt.

### Stammdaten anlegen

Dieselben synthetischen Daten wie im Test über die Oberfläche anlegen. Unter **Sammlung** heißt die Schaltfläche **Tour anlegen**, bei Straßen und Annahmestellen **Add**.

| Menü | Eingaben |
| --- | --- |
| Annahmestellen | Name `Pilot-Annahmestelle Testhof`, Addresse `Testweg 1` |
| Sammlung | Name `Pilot-Tour Nord` |
| Sammlung | Name `Pilot-Tour Süd` |
| Straßen | Postleitzahl `99999`, Stadt `Musterstadt`, Ortsteil `Pilot`, Name `Ahornweg`, Sammlungstour `Pilot-Tour Nord` |
| Straßen | Postleitzahl `99999`, Stadt `Musterstadt`, Ortsteil `Pilot`, Name `Birkenallee`, Sammlungstour `Pilot-Tour Süd` |

### Ablauf prüfen

1. **Anmeldungen → Abholung erfassen.** Annahmestelle `Pilot-Annahmestelle Testhof` wählen und den Namen `Erika Pilot` eingeben. Die Straße leer lassen, Hausnummer `7`, Zusatz `b`, Anzahl Bäume `2`. Dann **Speichern** und anschließend **Strg+Enter** im Namensfeld. Unter *Straße* steht „Bitte Straße auswählen.“, alle Eingaben bleiben stehen, und der Dialog bleibt offen.
2. Straße `Ahornweg | Musterstadt` wählen und **Speichern**. Die Meldung „Anmeldung gespeichert!“ erscheint, und der Dialog schließt.
3. Im Menü **Sammlung** bei `Pilot-Tour Nord` **Tourliste** öffnen. Die Liste zeigt genau eine Zeile mit der Adresse `Musterstadt | Ahornweg 7b` und der Anzahl `2`.
4. Dasselbe bei `Pilot-Tour Süd`: Diese Abholung erscheint dort nicht.

Wie die Maske und die Touransicht aussehen und ob sich der Dialog mit der Tastatur gut bedienen lässt, prüft der Owner bei der Abnahme an diesem Stand. Die CI deckt das nicht ab.
