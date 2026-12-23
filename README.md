# ChristmasTreeManager

## Record a pickup, find it again and see it on the collection tour
The new workspace (menu on the left on a desktop, at the bottom on a phone), the page *Abholung erfassen* with its German field messages and status messages, the searchable list *Abholungen*, how to start the app locally with synthetic data, and the automated walkthrough test (`dotnet run --file tests/ctm-pilot/RunPickupPilot.cs`, also run by the Release build of the solution): see [docs/product/ctm-pilot.md](docs/product/ctm-pilot.md).

## Sign in, register, reset and change the password
The German pages *Anmelden*, *Konto registrieren*, *Passwort vergessen* and *Profil*, their addresses and messages, and what the automated test covers: see the section [Anmeldung und Profil](docs/product/ctm-pilot.md#anmeldung-und-profil) in the same document.

## Sammeltouren

Auf **Start** zeigt jede Tourkarte Teamleitung, Fahrzeug und die Zahl der Straßen, Abholungen und Bäume. **Tour öffnen** führt zu den nach Straße gruppierten Abholungen in Fahrreihenfolge. Über **Korrigieren** lässt sich eine Abholung öffnen und speichern; der Knopf erscheint nur mit dem Recht *Abholungen korrigieren*. Die Tour ergibt sich aus der Straße.

Unter **Sammlung** lassen sich Touren suchen. Mit *Sammeltouren lesen* im Umfang *Alle Touren* sieht ein Konto alle Touren, mit *Zugeordnete Touren* nur die ihm zugeordneten, im Tourdetail dann ohne E-Mail. Anlegen, Bearbeiten (**Team bearbeiten**) und das Löschen freier Touren gibt es nur mit *Sammeltouren pflegen*. Im Tourdetail lassen sich die Karten samt Kontaktdaten durchsuchen. **Exportieren** zeigt eine Vorschau und erscheint nur, wenn ein Ausgaberecht die Liste oder die geöffnete Tour erreicht: CSV und Excel für Liste und Detail mit *Sammellisten als Datei ausgeben*, PDF für das Tourdetail mit *Tour als PDF ausdrucken*. Jede Datei verlangt eine Anmeldung. Vor dem Einschalten der Rollenrechte hat jedes angemeldete Konto alle diese Aktionen (siehe [Role rights](#role-rights)). Einzelheiten und der Ablauf für die Abnahme stehen in der [Pilotanleitung](docs/product/ctm-pilot.md).

## Annahmestellen

Unter **Annahmestellen** stehen alle Stellen nach Namen mit Adresse und der Zahl ihrer Abholungen. **Neue Annahmestelle** und **Bearbeiten** (nach dem Einschalten der Rollenrechte nur mit *Annahmestellen pflegen*) öffnen eine eigene Seite mit den Pflichtfeldern Name und Adresse. Nach dem Speichern steht die Stelle sofort in **Abholung erfassen** zur Auswahl. **Löschen** steht auf der Bearbeiten-Seite, **Exportieren** mit CSV und Excel im Kopf der Liste.

Die Liste hat keine Spaltenfilter, keine Spaltensortierung und keine Seitenauswahl mehr und zeigt Erstelldatum, Ersteller, Änderungsdatum und Bearbeiter nicht mehr an. Diese vier Angaben stehen weiter in jeder CSV- und Excel-Datei. Wer nur einen Teil der Annahmestellen oder eine andere Reihenfolge in der Datei braucht, stellt das unter **Auswahl exportieren** ein. Einzelheiten stehen in der [Pilotanleitung](docs/product/ctm-pilot.md#annahmestellen-pflegen).

## Straßen

Unter **Straßen** öffnet **Bearbeiten** in jeder Zeile die eigene Seite der Straße unter `/street/edit/{Id}`. Dort lassen sich Adresse, Hausnummern, Sammeltour mit Position und Zetteltour mit Anzahl Zettel gemeinsam speichern; die Adresse lässt sich direkt aufrufen und neu laden. Einzelheiten stehen in der [Pilotanleitung](docs/product/ctm-pilot.md#straßen-bearbeiten).

## Zettelverteilung

Unter **Zettelverteilung**, am Smartphone unter **Mehr**, stehen alle Zetteltouren nach Namen mit Mitarbeiter, Straßenzahl und Zettelzahl. **Neue Zetteltour** und **Bearbeiten** öffnen eine eigene Seite mit dem Pflichtfeld Name und dem Feld Mitarbeiter. **Straßen öffnen** zeigt das Tourdetail: die Straßen der Tour nach Namen mit Zettelzahl, **Bearbeiten** je Straße zur Seite der Straße und der Summe in der Fußzeile. Eine Tour mit Straßen lässt sich nicht löschen; der Dialog nennt die Straßen.

**Exportieren** zeigt eine Vorschau und bietet für die Tourliste CSV und Excel, für das Tourdetail den PDF-Ausdruck, CSV und Excel. Für CSV und Excel im Tourdetail ist zusätzlich „Straßen lesen und ausgeben“ erforderlich, sobald die Rollenrechte aktiv sind. Die Zuordnung einer Straße zur Zetteltour und ihre Zettelzahl pflegt die Orga auf der Seite der Straße; haben alle Straßen eine Zetteltour, nennt **Start** keine Straße ohne Zetteltour mehr. Einzelheiten stehen in der [Pilotanleitung](docs/product/ctm-pilot.md#zettelverteilung-planen-und-drucken).

## Manage users and roles
The pages *Benutzer* and *Rollen* (account menu, on a phone under *Mehr*): the user list with roles, the user form as its own page with role checkboxes and password, the role list with *Neue Rolle*, and the delete confirmations that name the affected accounts. The user form also has the group *Sammeltouren* for assigning collection tours to an account. See [Benutzer und Rollen](docs/product/ctm-pilot.md#benutzer-und-rollen).

## Role rights
Each role grants rights from a fixed catalogue of 17 rights in seven groups (pickups, money, collection, flyer distribution, streets, registration points, administration). An account has the rights of all its roles. The button *Rechte* in the role list opens the page *Rechte der Rolle …* where the Orga ticks rights and saves them. Accounts without any right only see the hint on *Start*, *Profil* and *Abmelden*. The administration of accounts, roles and rights needs the right *Benutzer, Rollen und Rechte verwalten*, and nobody can grant more than they have themselves.

Role rights are switched on once at start-up. Until then every signed-in account is treated alike, as before. Set these four values in the container configuration, then restart the app:

| Setting | Meaning |
| --- | --- |
| `Rechte__Verwaltungskonto` | E-mail of a usable account with the Orga role; it keeps the administration right |
| `Rechte__Rollen__Orga` | Role that gets all 17 rights |
| `Rechte__Rollen__Annahme` | Role that gets *Abholungen erfassen*, *suchen und lesen* and *korrigieren* |
| `Rechte__Rollen__Tourteam` | Role that gets *Sammeltouren lesen* and *Tour als PDF ausdrucken* for its assigned tours; created empty if it does not exist |

If anything is missing, the app writes nothing and names every reason in the log and on the role page ("Rollenrechte sind nicht eingeschaltet: …"). Once a role right is stored, the settings no longer have an effect. File downloads under `/export` always need a sign-in; the report and upload addresses need the administration right.

Once switched on, every page, button, export format and section of *Start* appears only with its right, and the server checks the right again on every action, also in a page that is already open: without it a page shows "Kein Zugriff. …", a file address answers 403 without a file, and nothing is changed. With the scope *Zugeordnete Touren* an account sees only its assigned collection tours, without e-mail addresses; other tours show "Kein Zugriff. Diese Tour ist Ihrem Konto nicht zugeordnet. …". Deleting a street or registration point that still has pickups also needs *Abholungen löschen*. Query parameters (`$filter`, `$orderby`, `$select`, `$expand`) on a field that an output does not contain answer 400 without a file. A collection tour detail offers *Exportieren* only when an output right reaches that tour. The flyer tour list and detail check permissions again before opening the export dialog. The registration point list checks permissions and refreshes the rows on every input in *Auswahl exportieren*. The collection tour choice in the street forms and the tour filter of the pickup list offer all tour names with *Straßen pflegen* or *Abholungen suchen und lesen*, even when another role of the account reads only assigned tours; the tour list, tour detail, preview and files keep that scope. The export dialog reads its preview fresh from the server with the right and scope of the chosen format, so preview and file always show the same tours and fields. *Start* shows the five most recently recorded pickups with *Abholungen suchen und lesen*; with only *Einnahmen und Spenden sehen* it reads only the sums per day. The built-in account "SuperUser" keeps its sign-in name and never has a right. Details: [Rollenrechte](docs/product/ctm-pilot.md#rollenrechte) and [Was die Rechte auf den Fachseiten bewirken](docs/product/ctm-pilot.md#was-die-rechte-auf-den-fachseiten-bewirken).

## Betrieb in der Saison 2026/27
CTM läuft auf einem eigenen Server, der neue Versionen von `main` selbst übernimmt. Einrichtung, Updates, Sicherung und Saisonende stehen in [infra/README.md](infra/README.md).

## Hosting app with docker
1. enable ssh root login
    Access the sshd_config file using a text editor like nano: `sudo nano /etc/ssh/sshd_config`; change `PermitRootLogin` to `yes`.
2. Setup nginx with ssh
    apt-get update
    apt-get install nginx certbot -y
    cd /etc/nginx/sites-available/
    Create domain config file: nano yourdomain.de.conf
    Create certificate: openssl dhparam -out /etc/ssl/certs/dhparam.pem 4096
    systemctl stop nginx
    certbot certonly -d yourdomain.de
    ln -s /etc/nginx/sites-available/yourdomain.de.conf /etc/nginx/sites-enabled/
    nginx -t
    systemctl start nginx
3. Setup docker with app
    Install docker on linux Hosting:
     sudo apt-get install docker-ce docker-ce-cli containerd.io docker-buildx-plugin docker-compose-plugin
     sudo systemctl enable docker.service
     sudo systemctl enable containerd.service
     sudo groupadd docker
     sudo usermod -aG docker <currentuser>
    Login in to docker container registry
    Pull image
    Create self signed certbot
     dotnet dev-certs https -ep ${HOME}/https/aspnetapp.pfx -p ctm