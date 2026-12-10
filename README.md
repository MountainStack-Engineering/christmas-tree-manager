# ChristmasTreeManager

## Record a pickup, find it again and see it on the collection tour
The new workspace (menu on the left on a desktop, at the bottom on a phone), the page *Abholung erfassen* with its German field messages and status messages, the searchable list *Abholungen*, how to start the app locally with synthetic data, and the automated walkthrough test (`dotnet run --file tests/ctm-pilot/RunPickupPilot.cs`, also run by the Release build of the solution): see [docs/product/ctm-pilot.md](docs/product/ctm-pilot.md).

## Sign in, register, reset and change the password
The German pages *Anmelden*, *Konto registrieren*, *Passwort vergessen* and *Profil*, their addresses and messages, and what the automated test covers: see the section [Anmeldung und Profil](docs/product/ctm-pilot.md#anmeldung-und-profil) in the same document.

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