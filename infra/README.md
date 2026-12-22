# CTM auf eigenem Server (Saison 2026/27)

Der Christmas Tree Manager läuft vom 28. Dezember 2026 bis Mitte Februar 2027 auf einem Contabo-Server. Diese Lösung ersetzt für diese Saison den Azure-Plan aus den Issues #54 und #60.

## Was läuft wo

```mermaid
flowchart LR
    Browser --> Cloudflare["Cloudflare: Anmeldung per Einmalcode, Tunnel"]
    subgraph Server["Contabo-Server"]
        tunnel --> proxy
        proxy --> app["app (CTM + SQLite)"]
    end
    Cloudflare --> tunnel
    Server -- "verschlüsselte Sicherung, stündlich geprüft" --> SharePoint
    Server -- "fragt alle 5 Minuten nach neuen Versionen" --> GitHub["GitHub und Docker Hub"]
    Server -- "Alarme" --> Teams
```

Die App hat keinen Weg ins Internet. Server, Zugang und DNS beschreibt [Terraform](terraform/README.md).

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
| Server verloren | Neuer Server, [Erstinstallation](#erstinstallation) mit der zurückgespielten Sicherung. Alle melden sich neu an. |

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
5. Daten löschen: auf dem Server `sudo docker rm -f $(sudo docker ps -aq)` und `sudo rm -rf /var/lib/ctm /etc/ctm`; in SharePoint die Sicherungen samt Papierkorb zum notierten Datum; auf eigenen Rechnern Kopien und Schlüssel.
6. Den Zugang der Entra-App entziehen. Der Contabo-Vertrag endet am 18. Februar 2027; vorher im Kundenkonto prüfen, dass er gekündigt ist.

## Bewusste Abkürzungen

- Ein Server ohne Ersatz. Bei Ausfall gehen höchstens die Änderungen seit der letzten Sicherung verloren (etwa eine Stunde).
- Gesichert wird nur die Datenbank. Nach einem Serververlust melden sich alle neu an.
- Versionen mit geänderter Datenbank nur von Hand; dabei wird die Herkunft des Images nicht automatisch geprüft.
- Die Herkunft wird über GitHub per TLS geglaubt, die Signatur wird nicht nachgerechnet. Das schützt vor Fremden, nicht vor Personen mit Schreibrecht am Repository.
- Alarme kommen vom Server selbst. Fällt er ganz aus, meldet niemand etwas.
- Alte Images bleiben auf dem Server liegen.
- SharePoint-Sicherungen werden nicht automatisch gelöscht.
- Der Zustand von Terraform liegt lokal bei der betreuenden Person.
