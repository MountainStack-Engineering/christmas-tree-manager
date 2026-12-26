"""Start the real containers of compose.yml with synthetic data and check them.

Needs Linux, root (file owners as on the server), Docker with compose, openssl and
playwright with chromium: sudo python3 -B infra/tests/stack.py
"""
import base64
from contextlib import closing
from datetime import date
import hashlib
import http.client
import json
import os
from pathlib import Path
import secrets
import shutil
import sqlite3
import ssl
import struct
import subprocess
import sys
import tempfile
import time
from uuid import uuid4

INFRA = Path(__file__).resolve().parents[1]
HOST = "ctm.mountainstack.dev"
CTM = ("docker.io/florianscholzsrssoftware/christmas-tree-manager@sha256:"
       "902d22b79da5b72908d2bf24ddf2ef0afaa2f4b488504c4d05021901d2207022")
NGINX = "docker.io/library/nginx@sha256:83cc137be6094da4a311e2882a048eb15d463ff06250f4c05dd611d27468bdce"
HELPER = ("docker.io/library/python@sha256:"
          "d348349087e79cfc52b4a3eda389c62ff9cee8f71f01cafb9e0f4e3e7eb70c14")
BLOCKED = ("/application-user/register", "/forgot-password", "/reset-password", "/Account/Register",
           "/Account/ConfirmEmail", "/Account/ResetPassword", "/Account/ConfirmPasswordReset")
# The edge in front of the tunnel listener, in place of Cloudflare and cloudflared.
EDGE = """
pid /tmp/nginx.pid;
error_log /dev/null emerg;
events {}
http {
    access_log off;
    client_body_temp_path /tmp/client;
    proxy_temp_path /tmp/proxy;
    fastcgi_temp_path /tmp/fastcgi;
    uwsgi_temp_path /tmp/uwsgi;
    scgi_temp_path /tmp/scgi;
    resolver 127.0.0.11 valid=2s ipv6=off;
    server {
        listen 9443 ssl;
        ssl_certificate /tls/tls.crt;
        ssl_certificate_key /tls/tls.key;
        location / {
            set $tunnel http://proxy:8081;
            proxy_pass $tunnel;
            proxy_http_version 1.1;
            proxy_set_header Host $host;
            proxy_set_header Upgrade $http_upgrade;
            proxy_set_header Connection $http_connection;
        }
    }
}
"""


def docker(*args, **kwargs):
    return subprocess.run(["docker", *map(str, args)], check=True, capture_output=True, timeout=300,
                          **kwargs).stdout.decode()


def refused(*args):
    """True when the command inside Docker fails."""
    return subprocess.run(["docker", *args], capture_output=True, timeout=60).returncode != 0


def until(action, seconds=60):
    stop = time.monotonic() + seconds
    while True:
        try:
            if action():
                return
        except (OSError, subprocess.CalledProcessError, http.client.HTTPException):
            pass
        assert time.monotonic() < stop, "Timed out"
        time.sleep(0.5)


def add_fixture(db, admin, password):
    """An account, one street with its tour and pickup point, and one pickup of last season."""
    salt = os.urandom(16)
    hashed = hashlib.pbkdf2_hmac("sha512", password.encode(), salt, 100000)
    stored = base64.b64encode(b"\x01" + struct.pack(">III", 2, 100000, 16) + salt + hashed).decode()
    stamp = "2025-01-03T08:00:00"
    columns = "CreatedBy, UpdatedBy, CreatedAt, UpdatedAt"
    values = ("synthetic", "synthetic", stamp, stamp)
    with closing(sqlite3.connect(db)) as conn, conn:
        conn.execute("""
            INSERT INTO AspNetUsers (Id, UserName, NormalizedUserName, Email, NormalizedEmail,
              EmailConfirmed, PasswordHash, SecurityStamp, ConcurrencyStamp,
              PhoneNumberConfirmed, TwoFactorEnabled, LockoutEnabled, AccessFailedCount)
            VALUES ('admin-fixture', ?, ?, ?, ?, 1, ?, ?, ?, 0, 0, 0, 0)
        """, (admin, admin.upper(), admin, admin.upper(), stored, str(uuid4()), str(uuid4())))
        conn.execute(f"INSERT INTO CollectionTours (Id, Name, Vehicle, Driver, Staff, TeamLeader, {columns}) "
                     "VALUES ('tour', 'Synthetic', '', '', '', '', ?, ?, ?, ?)", values)
        conn.execute(f"INSERT INTO RegistrationPoints (Id, Name, Address, {columns}) "
                     "VALUES ('point', 'Synthetic', '', ?, ?, ?, ?)", values)
        conn.execute(f"""
            INSERT INTO Streets (Id, ZipCode, City, District, Name, LowestHouseNumber, HighestHouseNumber,
              CollectionTourId, CollectionTourOrderNumber, DistributionTourFormCount, {columns})
            VALUES ('street', '', 'Synthetic', '', 'Synthetic', 0, 99, 'tour', 1, 0, ?, ?, ?, ?)
        """, values)
        conn.execute(f"""
            INSERT INTO Registrations (Id, RegistrationPointId, RegistrationDate, Customer, StreetId,
              Housenumber, Phone, Mail, TreeCount, Donation, Comment, HousenumberPostfix, {columns})
            VALUES ('prior', 'point', ?, 'Last season', 'street', 1, '', '', 1, 0, '', '', ?, ?, ?, ?)
        """, (stamp, *values))


class Stack:
    def __init__(self, path):
        self.path = path
        self.project = "ctm-stack-" + secrets.token_hex(4)
        self.admin = "fixture." + secrets.token_hex(4)
        self.password = secrets.token_urlsafe(24) + "aA1!"
        self.marker = "fixture-" + secrets.token_hex(8)
        self.data, self.etc, self.release = path / "data", path / "etc", path / "release"
        self.database = self.data / "data" / "ChristmasTreeManager.db"
        # common.py reads these when it is imported.
        os.environ.update(CTM_DATA=str(self.data), CTM_ETC=str(self.etc), CTM_PROJECT=self.project,
                          CTM_WAIT="90")
        sys.path.insert(0, str(INFRA / "ops"))
        import common
        self.common = common

    def prepare_files(self):
        for folder in (self.data / "data" / "home", self.data / "gate", self.etc / "tls",
                       self.etc / "tunnel", self.path / "seed"):
            folder.mkdir(parents=True)
        for part in ("compose.yml", "proxy"):
            source, target = INFRA / part, self.release / "infra" / part
            target.parent.mkdir(parents=True, exist_ok=True)
            (shutil.copytree if source.is_dir() else shutil.copy)(source, target)
        for path in (self.path, self.release, *self.release.rglob("*")):
            path.chmod(0o755 if path.is_dir() else 0o644)
        subprocess.run(["sh", INFRA / "ansible/files/certificate.sh", self.etc / "tls"], check=True,
                       capture_output=True, timeout=60)
        (self.etc / "app.env").write_text(f"Rechte__Verwaltungskonto={self.admin}\n")
        token = self.etc / "tunnel" / "token"
        # Not a token: cloudflared reads it, refuses it and never connects anywhere.
        token.write_text("synthetic")
        token.chmod(0o400)
        os.chown(token, 1654, 1654)

    def seed(self):
        """Let CTM create an empty database, fill it and prepare it as for a new season."""
        import database
        name = self.project + "-seed"
        source = self.path / "seed" / "ChristmasTreeManager.db"
        docker("run", "-d", "--name", name, "--network", "none", "-e", "HOME=/tmp",
               "-e", "ConnectionStrings__Application=Data Source=/tmp/seed.db", CTM)
        until(lambda: "Now listening on:" in docker("logs", name))
        docker("stop", name)
        docker("cp", name + ":/tmp/seed.db", source)
        docker("rm", name)
        add_fixture(source, self.admin, self.password)
        result = database.prepare(source, self.database, date(2026, 10, 1), self.admin)
        assert (result["before"]["Registrations"], result["after"]["Registrations"]) == (1, 0)
        for path in (self.data / "data", self.data / "data" / "home", self.database):
            os.chown(path, 1654, 1654)
            path.chmod(0o700 if path.is_dir() else 0o600)

    def compose(self, *args):
        return self.common.compose(self.release, CTM, *args).decode()

    def container(self, service):
        return self.compose("ps", "--all", "-q", service).strip()

    def start_edge(self):
        name = self.project + "-edge"
        (self.path / "edge.conf").write_text(EDGE)
        (self.path / "edge.conf").chmod(0o644)
        docker("create", "--name", name, "--user", "1654:1654", "--read-only", "--tmpfs", "/tmp",
               "-v", f"{self.path}/edge.conf:/edge.conf:ro",
               "-v", f"{self.etc}/tls:/tls:ro", "--entrypoint", "nginx", NGINX,
               "-c", "/edge.conf", "-g", "daemon off;")
        docker("network", "connect", self.project + "_internal", name)
        docker("start", name)
        info, = json.loads(docker("inspect", name))
        # The host reaches a container on the default bridge without a published port.
        self.address = info["NetworkSettings"]["Networks"]["bridge"]["IPAddress"]

    def get(self, path, host=HOST):
        """One request through the tunnel listener."""
        connection = http.client.HTTPSConnection(self.address, 9443, timeout=20,
                                                 context=ssl._create_unverified_context())
        with closing(connection):
            connection.request("GET", path, headers={"Host": host})
            response = connection.getresponse()
            return response.status, response.read().decode(errors="replace")

    def browser(self, cookies=None):
        task = {"address": self.address, "account": self.admin, "password": self.password,
                "marker": self.marker, "cookies": cookies}
        result = subprocess.run([sys.executable, INFRA / "tests/browser.py"], input=json.dumps(task).encode(),
                                capture_output=True, timeout=120)
        assert result.returncode == 0, result.stderr.decode().strip()
        return json.loads(result.stdout)

    def check_closed_gate_and_routes(self):
        until(lambda: self.get("/login")[0] == 503)
        assert "Gerade geschlossen" in self.get("/login")[1]
        assert self.get("/", host="other.example.invalid")[0] == 421
        self.common.gate(True)
        assert self.get("/login")[0] == 200
        assert self.get("/", host="other.example.invalid")[0] == 421
        for path in BLOCKED:
            assert self.get(path)[0] == 404, path

    def check_own_address(self):
        """What the app sees under its public name: private certificate, blocked routes."""
        script = f"""
import http.client, ssl
context = ssl.create_default_context(cafile="/ca.crt")
for path, expected in [("/login", 200)] + [(p, 404) for p in {BLOCKED!r}]:
    connection = http.client.HTTPSConnection("{HOST}", context=context, timeout=10)
    connection.request("GET", path)
    assert connection.getresponse().status == expected, path
"""
        docker("run", "--rm", "--network", self.project + "_internal",
               "-v", f"{self.etc}/tls/ca.crt:/ca.crt:ro", HELPER, "python", "-c", script)

    def check_isolation(self):
        app = self.container("app")
        routes = docker("exec", app, "cat", "/proc/net/route").splitlines()[1:]
        assert routes and all(line.split()[1] != "00000000" for line in routes), "App has a default route"
        assert refused("exec", app, "timeout", "5", "bash", "-c", "exec 3<>/dev/tcp/192.0.2.1/443")
        assert refused("exec", app, "touch", "/probe")
        # No credentials or external requests. Only test the four fixed TCP listeners.
        assert "PayPal__Gateway=true" in json.loads(docker("inspect", app))[0]["Config"]["Env"]
        assert "VoiceAi__Gateway=true" in json.loads(docker("inspect", app))[0]["Config"]["Env"]
        listeners = docker("exec", self.container("microsoft"), "cat", "/proc/net/tcp").splitlines()[1:]
        ports = {int(row.split()[1].split(":")[1], 16) for row in listeners
                 if row.split()[3] == "0A" and row.split()[1].startswith("00000000:")}
        assert ports == {8443, 8444, 8445, 8446}, ports
        for service in ("app", "proxy", "tunnel", "microsoft"):
            info, = json.loads(docker("inspect", self.container(service)))
            host = info["HostConfig"]
            assert info["Config"]["User"] == "1654:1654", service
            assert host["ReadonlyRootfs"] and host["CapDrop"] == ["ALL"], service
            assert "no-new-privileges:true" in host["SecurityOpt"] and host["Memory"], service
            assert host["RestartPolicy"]["Name"] == "unless-stopped", service
            assert not any(info["NetworkSettings"]["Ports"].values()), service

    def check_missing_database(self):
        aside = self.path / "aside.db"
        self.database.rename(aside)
        docker("restart", self.container("app"))
        time.sleep(5)
        assert not self.database.exists(), "The app created a new database"
        aside.rename(self.database)
        docker("restart", self.container("app"))

    def run(self, step):
        step("prepare files and seed database", lambda: (self.prepare_files(), self.seed()))
        # The health check of `ctm update` against this compose file.
        step("start and pass the health check", lambda: self.common.start(self.release, CTM))
        step("tunnel reads its token", lambda: until(
            lambda: "not valid" in self.common.run("sh", "-c", 'docker logs "$1" 2>&1', "sh",
                                                   self.container("tunnel")).decode()))
        step("edge in front of the tunnel listener", self.start_edge)
        step("closed gate, wrong host, blocked routes", self.check_closed_gate_and_routes)
        step("own address with private certificate", self.check_own_address)
        step("isolation and hardening", self.check_isolation)
        cookies = []
        step("sign in, enter a pickup, export", lambda: cookies.extend(self.browser()))
        ids = [self.container(service) for service in ("app", "proxy")]
        step("restart containers and keep the session", lambda: (
            docker("restart", *ids, self.container("tunnel")),
            self.common.retry(self.common.check_health, self.release, CTM), self.browser(cookies)))
        step("recreate containers and keep the session", lambda: (
            self.common.start(self.release, CTM), self.browser(cookies)))
        step("never create a missing database", self.check_missing_database)

    def cleanup(self):
        for suffix in ("-seed", "-edge"):
            subprocess.run(["docker", "rm", "-f", "-v", self.project + suffix], capture_output=True, timeout=60)
        if (self.release / "infra/compose.yml").is_file():
            self.compose("down", "--volumes", "--remove-orphans", "--timeout", "5")


def main():
    start = time.monotonic()
    with tempfile.TemporaryDirectory(prefix="ctm-stack-") as path:
        stack = Stack(Path(path))
        current = [""]

        def step(name, action):
            current[0] = name
            began = time.monotonic()
            action()
            print(f"ok {time.monotonic() - began:5.1f}s  {name}", flush=True)

        try:
            stack.run(step)
        except Exception as error:
            detail = str(error) if isinstance(error, AssertionError) else type(error).__name__
            print(f"Stack check failed at: {current[0]} ({detail})", file=sys.stderr)
            return 1
        finally:
            stack.cleanup()
    print(f"Stack check passed in {time.monotonic() - start:.1f}s")
    return 0


if __name__ == "__main__":
    sys.exit(main())
