# CTM auf eigenem Server (Saison 2026/27)

Der Christmas Tree Manager läuft vom 28. Dezember 2026 bis Mitte Februar 2027 auf einem Contabo-Server. Diese Lösung ersetzt für diese Saison den Azure-Plan aus den Issues #54 und #60.

## Was läuft wo

```mermaid
flowchart LR
    Browser --> Cloudflare["Cloudflare Tunnel"]
    subgraph Server["Contabo-Server"]
        tunnel --> proxy
        proxy --> app["app (CTM + SQLite)"]
    end
    Cloudflare --> tunnel
    Server -- "alle 6 h verschlüsselt, 72 h Aufbewahrung" --> SharePoint["Microsoft 365 · CTM-Ordner"]
    Server -- "fragt alle 5 Minuten nach neuen Versionen" --> GitHub["GitHub und Docker Hub"]
    Server -- "Alarme" --> Teams
```

Ein zweiter Server (`ctb-ctm-prod-app02`) steht als [Ersatz](#ersatzserver-übernehmen) bereit. Er ist gleich eingerichtet, hat aber keine Daten und kein Tunnel-Token.

Die App erreicht über den internen TCP-Proxy nur die festgelegten Ziele für Microsoft 365, die Live-API von PayPal und die [optionale ChatGPT-Auswertung](../docs/product/ctm-0.8.0.md). Die TLS-Verbindung endet in der App. Server, Zugang und DNS beschreibt [Terraform](terraform/README.md).

Jeder Merge nach `main` kommt von selbst auf den Server: Herkunft prüfen, Datenbank kopieren, neue Version starten, prüfen. Schlägt das fehl, läuft wieder die vorige Version und Teams meldet es.

## Was tue ich wann

Alle Befehle laufen auf dem Server. SSH wird dafür in Terraform geöffnet und danach wieder geschlossen.

| Anlass | Vorgehen |
| --- | --- |
| Stand ansehen | `sudo ctm status` |
| Neue Version | Nach `main` mergen. Nichts weiter tun. |
| Fehlgeschlagene Version erneut versuchen | In GitHub Actions den Lauf neu starten („Re-run all jobs“). |
| Updates anhalten / fortsetzen | `sudo touch /var/lib/ctm/pause` / `sudo rm /var/lib/ctm/pause` |
| CTM schließen | `sudo ctm close` (hält auch die Updates an) |
| CTM öffnen | `sudo ctm open` (startet neu, prüft, öffnet, setzt Updates fort) |
| Alarm „CTM antwortet nicht“ | `sudo ctm open` startet alles neu. Hilft das nicht: Protokolle ansehen und prüfen, ob Cloudflare eine Störung meldet. |
| Protokolle | `journalctl -u ctm-update -u ctm-backup`, `sudo docker logs ctm-app-1` |
| Version ändert die Datenbank | Siehe unten |
| Sicherung zurückspielen | Siehe unten |
| Server verloren | [Ersatzserver übernehmen](#ersatzserver-übernehmen) |

### Version mit geänderter Datenbank

Teams meldet, dass die Version nicht eingespielt wurde. Sie nur zu einer ruhigen Zeit von Hand übernehmen. `<commit>` ist der volle Commit auf `main`, `<run>` und `<attempt>` stehen beim Lauf in GitHub Actions.

```sh
sudo ctm close
sudo ctm backup
sudo git -C /opt/ctm/repo.git fetch origin +refs/heads/main:refs/remotes/origin/main
sudo install -d /opt/ctm/releases/<commit>
sudo git -C /opt/ctm/repo.git archive <commit> infra | sudo tar -x -C /opt/ctm/releases/<commit>
sudo ansible-playbook -i localhost, -c local /opt/ctm/releases/<commit>/infra/ansible/site.yml
sudo docker pull docker.io/florianscholzsrssoftware/christmas-tree-manager:run-<run>-<attempt>   # zeigt den Digest
sudo python3 -I -B /opt/ctm/releases/<commit>/infra/ops/ctm.py install --migrate \
  --image docker.io/florianscholzsrssoftware/christmas-tree-manager@sha256:<digest> \
  --run <run> --attempt <attempt> --commit <commit>
sudo ctm open
```

Scheitert der Start, bleibt CTM geschlossen. Dann die Kopie aus `/var/lib/ctm/snapshots/` wie eine Sicherung zurücklegen (Schritt 3 unten) und `sudo ctm open`.

### Sicherungen und Aufbewahrung

Der Timer startet um 00, 06, 12 und 18 Uhr UTC. So bleiben auch bei der Zeitumstellung sechs Stunden Abstand. Nach einer Unterbrechung holt systemd einen verpassten Lauf nach. `systemctl list-timers ctm-backup.timer` zeigt den nächsten Lauf.

CTM prüft die SQLite-Kopie, komprimiert und verschlüsselt sie mit age. Es lädt die Datei aus dem konfigurierten Microsoft-365-Ordner wieder herunter und vergleicht den SHA-256-Wert. Bei einem Fehler bleiben ausstehende verschlüsselte Dateien auf dem Server. Der nächste Lauf überträgt sie erneut. Bei einem Alarm den Upload prüfen und nach der Korrektur `sudo ctm backup` ausführen.

Erst wenn die aktuelle Sicherung geprüft und im vollständigen Verzeichnis sichtbar ist, verschiebt CTM mindestens 72 Stunden alte Sicherungen in den Papierkorb. Es berücksichtigt ausschließlich reguläre Dateien im konfigurierten Ordner mit dem Namen `ctm-YYYYMMDDTHHMMSS.ffffffZ.db.gz.age`. Geänderte Dateien schützt der ETag. Der Zeitraum gilt auch für manuelle Sicherungen im selben Ordner. Separate Jahresarchive gehören in einen anderen Ordner.

Im Normalbetrieb sind ungefähr zwölf Stände verfügbar. Zusätzliche manuelle Sicherungen und die bisherigen stündlichen Stände bleiben bis zum Ablauf ihrer 72 Stunden erhalten. Bei einem Fehler kann die Aufbewahrung länger dauern. Der Papierkorb und lokale Snapshots vor einem Update haben eigene Fristen.

### Sicherung zurückspielen

Der geheime Schlüssel bleibt auf dem eigenen Rechner (Linux oder WSL mit `age`), nie auf dem Server.

1. Die gewünschte Datei `ctm-….db.gz.age` aus SharePoint laden.
2. `python3 infra/ops/ctm.py restore <Datei> wiederhergestellt.db < schluessel.txt` (zeigt nur Anzahlen).
3. Datei auf den Server kopieren, dort:

```sh
sudo ctm close
sudo sh -eu <<'ENDE' && sudo ctm open
test -s wiederhergestellt.db
docker stop ctm-app-1
alt=/var/lib/ctm/vorher-$(date +%Y%m%d-%H%M%S)
mkdir -m 700 "$alt"
mv /var/lib/ctm/data/ChristmasTreeManager.db* "$alt"/
install -o 1654 -g 1654 -m 600 wiederhergestellt.db /var/lib/ctm/data/ChristmasTreeManager.db
ENDE
```

Der Block bricht beim ersten Fehler ab, CTM bleibt dann geschlossen. Die alte Datenbank liegt im Ordner `vorher-…`.

Danach die Kopie vom Server und vom eigenen Rechner löschen.

## Ersatzserver übernehmen

Der Ersatz übernimmt nie von selbst. Danach müssen sich alle neu anmelden.

1. Den verlorenen Server abhängen, denn nie dürfen zwei Server gleichzeitig antworten. Dafür im [Cloudflare-Dashboard](https://dash.cloudflare.com/?to=/:account/tunnels) den Tunnel `ctm-season` öffnen, „Rotate token“ wählen und „Also disconnect existing replicas“ ankreuzen. Das neue Token aus dem Dialog auf dem eigenen Rechner in die Datei `token` legen. Mit dem alten Token kann der verlorene Server [keine Verbindung mehr aufbauen](https://developers.cloudflare.com/tunnel/reference/tunnel-tokens/), auch wenn er noch läuft oder später wieder startet.
2. SSH zum Ersatzserver [mit Terraform öffnen](terraform/README.md#server). Dabei seinen Namen und seine Zustandsdatei verwenden.
3. Die neueste Sicherung auf den eigenen Rechner laden und entschlüsseln ([Schritte 1 und 2](#sicherung-zurückspielen)).
4. Beide Dateien auf den Ersatzserver kopieren:

```sh
scp wiederhergestellt.db token admin@<Adresse des Ersatzservers>:
```

5. Auf dem Ersatzserver:

```sh
sudo ctm takeover wiederhergestellt.db token && sudo ctm open
```

Der Befehl nimmt die neueste erfolgreiche Version von `main` und prüft ihre Herkunft. Bricht er ab, bleibt CTM geschlossen. Nach dem Beheben der Ursache einfach noch einmal ausführen. Startet die neueste Version nicht, die Version davor installieren: ihren Code wie in [Schritt 4 der Erstinstallation](#erstinstallation) ohne `git clone` bereitlegen, mit `sudo docker pull` den Digest holen und dann Schritt 7 ausführen.

6. Die Anmeldung prüfen, dann `sudo ctm backup`. Meldet Cloudflare stattdessen einen Fehler des Tunnels, stimmt das Token nicht. Dann die richtige Datei `token` ablegen und neu öffnen:

```sh
sudo install -o 1654 -g 1654 -m 400 token /etc/ctm/tunnel/token && sudo ctm open
```

7. SSH wieder schließen. Die Datenbank und die Datei `token` auf beiden Rechnern löschen.
8. Bei der Entra-App der SharePoint-Ablage das Zertifikat des verlorenen Servers löschen. Startet er doch wieder, legt er sonst stündlich seine alten Daten als neueste Sicherung ab.

Soll der alte Server doch weiterlaufen, auf dem Ersatz den zweiten Block der [Probe](#übernahme-proben) ausführen und das neue Token wie in Schritt 6 auf dem alten Server ablegen.

## Ersatzserver vorbereiten

1. [Schritte 4 und 5 der Erstinstallation](#erstinstallation) ausführen, aber ohne `app.env` und ohne Tunnel-Token.
2. `sudo install -m 600 /dev/null /etc/ctm/app.env` legt `app.env` leer an. Die Rechte stehen schon in der Datenbank.
3. `sudo ln -sfn /opt/ctm/releases/<commit> /opt/ctm/current`

Mit diesem Verweis laufen die Zeitschaltungen und tun nichts, bis eine Version installiert ist.

### Übernahme proben

Bei der Probe läuft CTM auf dem ersten Server weiter. Deshalb gilt:

- Der Ersatz bekommt nie das echte Tunnel-Token, sonst antworten zwei Server.
- Er darf keine Kopien in den echten Sicherungsordner legen. Dafür liegt `upload.key` während der Probe beiseite. Die Zeitschaltungen anzuhalten reicht nicht, weil die Übernahme sie wieder startet.

Nur die Datenbank auf den Ersatz kopieren und dort:

```sh
sudo mv /etc/ctm/upload.key /etc/ctm/upload.key.probe && echo probe > token && sudo ctm takeover wiederhergestellt.db token
```

CTM bleibt geschlossen. Danach wird der Server wieder ein leerer Ersatz:

```sh
sudo flock /var/lib/ctm/lock sh -eu <<'ENDE'
rm -f /var/lib/ctm/state.json
docker ps --all --quiet | xargs -r docker rm --force
rm -f /var/lib/ctm/data/ChristmasTreeManager.db* /var/lib/ctm/pause /var/lib/ctm/gate/open
rm -rf /var/lib/ctm/snapshots/* /var/lib/ctm/outgoing
rm -f /etc/ctm/tunnel/token wiederhergestellt.db token
[ ! -e /etc/ctm/upload.key.probe ] || mv /etc/ctm/upload.key.probe /etc/ctm/upload.key
ENDE
```

## Erstinstallation

1. Server und Cloudflare mit [Terraform](terraform/README.md) anlegen. In `allow_emails` steht zuerst nur die eigene Adresse.
2. Auf dem eigenen Rechner die Datenbank vorbereiten. Grundlage ist eine abgeschlossene Kopie des Vorjahres. Anmeldungen vor dem Datum werden entfernt, Straßen, Touren und Konten bleiben. Das gewählte Verwaltungskonto (mit Passwort) erhält die Rolle Orga:
   `python infra/ops/database.py prepare vorjahr.db saison.db --keep-from 2026-10-01`
3. Ebenfalls dort einen Sicherungsschlüssel erzeugen (`age-keygen -o schluessel.txt`) und offline aufbewahren. Nur die Zeile `public key` kommt auf den Server.
4. Auf dem Server Code holen und einrichten:

```sh
sudo git clone --bare https://github.com/MountainStack-Engineering/christmas-tree-manager /opt/ctm/repo.git
sudo install -d /opt/ctm/releases/<commit>
sudo git -C /opt/ctm/repo.git archive <commit> infra | sudo tar -x -C /opt/ctm/releases/<commit>
sudo ansible-playbook -i localhost, -c local /opt/ctm/releases/<commit>/infra/ansible/site.yml
```

5. Private Dateien ablegen (nur für root lesbar):

| Datei | Inhalt |
| --- | --- |
| `/etc/ctm/app.env` | `Rechte__Verwaltungskonto=<Konto aus Schritt 2>` |
| `/etc/ctm/tunnel/token` | Ausgabe `tunnel_token` aus Terraform, Besitzer 1654, Rechte 0400 |
| `/etc/ctm/backup.json` | `{"tenant":"…","client":"…","drive":"…","folder":"…","recipient":"age1…"}` |
| `/etc/ctm/upload.key`, `upload.crt` | Zertifikat der Entra-App, die in die SharePoint-Ablage schreiben darf |
| `/etc/ctm/teams-url` | Adresse für Alarme |

6. Datenbank ablegen: `sudo install -o 1654 -g 1654 -m 600 saison.db /var/lib/ctm/data/ChristmasTreeManager.db`
7. `sudo python3 -I -B /opt/ctm/releases/<commit>/infra/ops/ctm.py install --image <Image mit Digest> --run <run> --attempt <attempt> --commit <commit>`. CTM bleibt geschlossen.
8. `sudo ctm open`, dann `sudo ctm backup` und die Sicherung einmal zur Probe zurücklesen.
9. Anmeldung und Zugang prüfen. Danach die übrigen Adressen in `allow_emails` eintragen. Dann in `terraform/edge` noch einmal `terraform apply` ausführen.

## Saisonende (vor dem 18. Februar 2027)

1. In CTM die Daten exportieren, die aufbewahrt werden sollen.
2. `sudo ctm close`, dann `sudo ctm backup`. In SharePoint prüfen, dass die letzte Datei da ist, und sie zur Probe zurücklesen.
3. Entscheiden, wie lange die Sicherungen bleiben, und das Datum notieren.
4. DNS, Tunnel und Zugang entfernen (`terraform destroy` in `terraform/edge`).
5. Daten löschen: auf beiden Servern `sudo docker rm -f $(sudo docker ps -aq)` und `sudo rm -rf /var/lib/ctm /etc/ctm`; in SharePoint die Sicherungen samt Papierkorb zum notierten Datum; auf eigenen Rechnern Kopien und Schlüssel.
6. Den Zugang der Entra-App entziehen. Beide Contabo-Verträge enden am 18. Februar 2027; vorher im Kundenkonto prüfen, dass sie gekündigt sind.

## Bewusste Abkürzungen

- Der Ersatzserver übernimmt nicht von selbst und niemand überwacht ihn. Bei einem Ausfall können bei regulärem Betrieb bis zu sechs Stunden Änderungen verloren gehen. Nach fehlgeschlagenen Sicherungen zählt die letzte erfolgreich geprüfte Kopie.
- Gesichert wird nur die Datenbank. Nach einem Serververlust melden sich alle neu an.
- Versionen mit geänderter Datenbank nur von Hand. Dabei wird die Herkunft des Images nicht automatisch geprüft.
- Die Herkunft wird über GitHub per TLS geglaubt, die Signatur wird nicht nachgerechnet. Das schützt vor Fremden, nicht vor Personen mit Schreibrecht am Repository.
- Alarme kommen vom Server selbst. Fällt er ganz aus, meldet niemand etwas.
- Alte Images bleiben auf dem Server liegen.
- Der Zustand von Terraform liegt lokal bei der betreuenden Person.
