"""A temporary CTM server: fake Docker and Ansible on PATH, one fake HTTP service, real git, SQLite, age, openssl."""
import base64
from contextlib import closing
from datetime import datetime, timedelta, timezone
from http.server import BaseHTTPRequestHandler, ThreadingHTTPServer
import json
import os
from pathlib import Path
import shutil
import sqlite3
import subprocess
import sys
import tempfile
import threading
import unittest
from urllib.parse import unquote, urlsplit

OPS = Path(__file__).resolve().parents[1] / "ops"
sys.path.insert(0, str(OPS))
import database
import update

ADMIN = "admin.example"
NEW_ID = 2000

DOCKER = r'''#!/usr/bin/python3 -S
import json, os, sqlite3, sys
path = os.environ["FAKE_WORLD"]
world = json.load(open(path))
args = sys.argv[1:]
behaviour = world["behaviour"].get(world["running"], "ok")
world["calls"].append(args[5] if args[0] == "compose" else args[0])

def finish(code=0, out=""):
    json.dump(world, open(path, "w"))
    print(out, end="")
    sys.exit(code)

if args[0] == "ps":
    finish(out="app1\n" if world["running"] else "")
if args[0] == "rm":
    world["running"] = ""
    finish()
if args[0] == "pull":
    finish(0 if args[-1] in world["images"] else 1)
if args[0] == "image":
    finish(out=json.dumps([world["images"][args[-1]]]))
if args[0] == "inspect":
    finish(out=json.dumps([{"Config": {"Image": world["running"]},
                            "RestartCount": int(behaviour == "restart"), "State": {"Running": True}}]))
if args[0] == "logs":
    print("fail: Startup[0]" if behaviour == "faillog" else "info: Startup[0]", file=sys.stderr)
    finish()
command = args[5]
if command == "restart":
    finish()
if command == "up":
    world["running"] = os.environ["CTM_IMAGE"]
    db = sqlite3.connect(os.environ["CTM_DATA"] + "/data/ChristmasTreeManager.db")
    with db:
        # The first start of the app switches the role rights on.
        db.execute("""INSERT OR IGNORE INTO AspNetRoleClaims (RoleId, ClaimType, ClaimValue)
            SELECT Id, 'ctm:recht', CASE NormalizedName WHEN 'ORGA' THEN 'verwaltung.konten' ELSE 'x' END
            FROM AspNetRoles""")
    db.close()
    finish()
if command == "exec":
    tunnel = args[-1].startswith("http://tunnel")
    finish(1 if (world["behaviour"].get("tunnel") if tunnel else behaviour) == "down" else 0)
finish(out="app\nproxy\ntunnel\n" if "--services" in args else "app1\n")
'''

ANSIBLE = r'''#!/bin/sh
echo "$5" >> "$FAKE_PLAYBOOKS"
'''


def make_database(path, admin=ADMIN, registrations=("2025-12-01T10:00:00", "2026-11-01T10:00:00")):
    with closing(sqlite3.connect(path)) as db, db:
        db.executescript("""
            CREATE TABLE __EFMigrationsHistory (MigrationId TEXT PRIMARY KEY);
            CREATE TABLE Registrations (Id INTEGER PRIMARY KEY, RegistrationDate TEXT, HousenumberPostfix TEXT,
                Note TEXT);
            CREATE TABLE Streets (Id INTEGER PRIMARY KEY, DistributionTourFormCount INTEGER);
            CREATE TABLE RegistrationPoints (Id INTEGER PRIMARY KEY);
            CREATE TABLE CollectionTours (Id INTEGER PRIMARY KEY, TeamLeader TEXT);
            CREATE TABLE DistributionTours (Id INTEGER PRIMARY KEY);
            CREATE TABLE AspNetUsers (Id TEXT PRIMARY KEY, UserName TEXT, NormalizedUserName TEXT, Email TEXT,
                NormalizedEmail TEXT, EmailConfirmed INTEGER, PasswordHash TEXT, SecurityStamp TEXT,
                PhoneNumberConfirmed INTEGER, TwoFactorEnabled INTEGER, LockoutEnabled INTEGER, LockoutEnd TEXT,
                AccessFailedCount INTEGER);
            CREATE TABLE AspNetRoles (Id TEXT PRIMARY KEY, Name TEXT, NormalizedName TEXT UNIQUE,
                ConcurrencyStamp TEXT);
            CREATE TABLE AspNetUserRoles (UserId TEXT, RoleId TEXT, PRIMARY KEY (UserId, RoleId));
            CREATE TABLE AspNetRoleClaims (Id INTEGER PRIMARY KEY, RoleId TEXT, ClaimType TEXT, ClaimValue TEXT,
                UNIQUE (RoleId, ClaimType, ClaimValue));
            CREATE TABLE AspNetUserClaims (Id INTEGER PRIMARY KEY);
            CREATE TABLE AspNetUserLogins (LoginProvider TEXT);
            CREATE TABLE AspNetUserTokens (UserId TEXT);
            INSERT INTO Streets VALUES (1, 0);
        """)
        history = (*database.MIGRATIONS, database.LEGACY_DATABASE_MIGRATION)
        db.executemany("INSERT INTO __EFMigrationsHistory VALUES (?)", [(m,) for m in history])
        db.executemany("INSERT INTO Registrations (RegistrationDate) VALUES (?)", [(r,) for r in registrations])
        for key, name, confirmed, password in (("a", admin, 1, "hash"), ("s", "SuperUser", 0, None)):
            db.execute("INSERT INTO AspNetUsers (Id, UserName, NormalizedUserName, EmailConfirmed, PasswordHash,"
                       " LockoutEnabled) VALUES (?, ?, ?, ?, ?, 0)", (key, name, name.upper(), confirmed, password))
        for role in database.ROLES:
            db.execute("INSERT INTO AspNetRoles (Id, Name, NormalizedName) VALUES (?, ?, ?)",
                       (role, role, role.upper()))
        db.execute("INSERT INTO AspNetUserRoles VALUES ('a', 'Orga')")


class Service:
    """GitHub, Teams, Microsoft login and Graph in one local server."""

    def __init__(self):
        self.reset()
        service = self

        class Handler(BaseHTTPRequestHandler):
            def log_message(self, *args):
                pass

            def reply(self, status, body=b""):
                if not isinstance(body, bytes):
                    body = json.dumps(body).encode()
                self.send_response(status)
                self.send_header("Content-Length", str(len(body)))
                self.end_headers()
                self.wfile.write(body)

            def do_GET(self):
                url = urlsplit(self.path)
                self.reply(*service.get(unquote(url.path), url.query))

            def do_POST(self):
                body = self.rfile.read(int(self.headers["Content-Length"]))
                if self.path.startswith("/teams"):
                    if service.teams_down:
                        return self.reply(503)
                    service.messages.append([b["text"] for b in
                                             json.loads(body)["attachments"][0]["content"]["body"]])
                    return self.reply(202)
                self.reply(200, {"access_token": "invented-token"})

            def do_PUT(self):
                body = self.rfile.read(int(self.headers["Content-Length"]))
                self.reply(service.put(unquote(urlsplit(self.path).path), body), {})

            def do_DELETE(self):
                item_id = self.path.rsplit("/", 1)[1]
                name = service.file_ids[item_id]
                if service.changed or self.headers.get("If-Match") != '"' + item_id + '"':
                    return self.reply(412)
                del service.files[name]
                self.reply(204)

        self.server = ThreadingHTTPServer(("127.0.0.1", 0), Handler)
        self.url = f"http://127.0.0.1:{self.server.server_port}"
        threading.Thread(target=self.server.serve_forever, args=(0.05,), daemon=True).start()

    def reset(self):
        self.runs, self.attestations, self.files, self.messages = [], {}, {}, []
        self.outdated_runs = []
        self.github_down = self.teams_down = False
        self.broken_uploads = self.corrupted_uploads = 0
        self.file_ids = {}
        self.changed = self.hide_latest = False
        self.next_page = None

    def get(self, path, query):
        if path.startswith("/graph/"):
            if path.endswith("/children"):
                names = sorted(self.files)
                if self.hide_latest:
                    names = names[:-1]
                items = []
                for i, name in enumerate(names):
                    key = f"item{i}"
                    self.file_ids[key] = name
                    items.append({"id": key, "name": name, "file": {}, "eTag": '"' + key + '"'})
                if query == "second":
                    return 200, {"value": items[1:]}
                if len(items) > 1:
                    return 200, {"value": items[:1], "@odata.nextLink": self.next_page or self.url + path + "?second"}
                return 200, {"value": items}
            if "/download/" in path:
                return 200, self.files[path.rsplit("/", 1)[1]]
            name = path.rsplit(":/", 1)[1].rstrip(":")
            if name not in self.files:
                return 404, {}
            return 200, {"@microsoft.graph.downloadUrl": f"{self.url}/graph/download/{name}"}
        if self.github_down:
            return 503, {}
        if "/attestations/" in path:
            digest = path.rsplit("/", 1)[1]
            if digest not in self.attestations:
                return 404, {}
            payload = base64.b64encode(json.dumps(self.attestations[digest]).encode()).decode()
            return 200, {"attestations": [{"bundle": {"dsseEnvelope": {"payload": payload}}}]}
        # Like the real one, a list filtered by status can lag behind.
        return 200, {"workflow_runs": self.outdated_runs if "status=" in query else self.runs}

    def put(self, path, body):
        name = path.rsplit(":/", 2)[1]
        if self.broken_uploads:
            self.broken_uploads -= 1
            return 500
        if name in self.files:
            return 409
        if self.corrupted_uploads:
            self.corrupted_uploads -= 1
            body = body[:-1]
        self.files[name] = body
        return 201


def record(run_id, commit, repository=update.REPOSITORY, branch="main"):
    return {"id": run_id, "run_attempt": 1, "head_sha": commit, "path": update.WORKFLOW, "head_branch": branch,
            "event": "push", "conclusion": "success", "head_repository": {"full_name": repository}}


def statement(digest, run_id, commit):
    repository = "https://github.com/" + update.REPOSITORY
    return {"predicateType": "https://slsa.dev/provenance/v1",
            "subject": [{"digest": {"sha256": digest.removeprefix("sha256:")}}],
            "predicate": {
                "buildDefinition": {
                    "externalParameters": {"workflow": {
                        "ref": "refs/heads/main", "repository": repository, "path": update.WORKFLOW}},
                    "resolvedDependencies": [{"digest": {"gitCommit": commit}}]},
                "runDetails": {"metadata": {
                    "invocationId": f"{repository}/actions/runs/{run_id}/attempts/1"}}}}


def image(character):
    return f"{update.IMAGE}@sha256:{character * 64}"


class Server(unittest.TestCase):
    """An installed and open CTM at run 1000."""

    @classmethod
    def setUpClass(cls):
        cls.shared = Path(tempfile.mkdtemp(prefix="ctm-shared-"))
        cls.addClassCleanup(shutil.rmtree, cls.shared)
        cls.service = Service()
        cls.addClassCleanup(cls.service.server.server_close)
        cls.addClassCleanup(cls.service.server.shutdown)
        # A local copy of the code: every command is a new process, and reading from a Windows drive is slow.
        cls.ops = cls.shared / "ops"
        shutil.copytree(OPS, cls.ops, ignore=shutil.ignore_patterns("__pycache__"))
        (cls.shared / "bin").mkdir()
        for name, script in (("docker", DOCKER), ("ansible-playbook", ANSIBLE)):
            (cls.shared / "bin" / name).write_text(script)
            (cls.shared / "bin" / name).chmod(0o755)
        cls.make_origin()

    @classmethod
    def git(cls, *args, at="origin"):
        command = ["git", "-C", cls.shared / at, "-c", "user.name=test", "-c", "user.email=test@example.invalid"]
        return subprocess.run([*command, *args], check=True, capture_output=True, text=True,
                              env=os.environ | {"GIT_CONFIG_GLOBAL": "/dev/null"}).stdout.strip()

    @classmethod
    def make_origin(cls):
        origin = cls.shared / "origin"
        (origin / "infra/ops").mkdir(parents=True)
        (origin / "infra/ops/ctm.py").write_text("")
        subprocess.run(["git", "init", "-q", "-b", "main", origin], check=True)
        cls.commits = []
        for text in ("first", "second"):
            (origin / "infra/compose.yml").write_text(text)
            cls.git("add", ".")
            cls.git("commit", "-qm", text)
            cls.commits.append(cls.git("rev-parse", "HEAD"))

    def setUp(self):
        self.root = Path(tempfile.mkdtemp(prefix="ctm-"))
        self.addCleanup(shutil.rmtree, self.root)
        self.service.reset()
        self.home, self.data, self.etc = (self.root / name for name in ("opt", "lib", "etc"))
        for folder in (self.home / "releases", self.data / "data", self.data / "gate", self.etc):
            folder.mkdir(parents=True)
        subprocess.run(["git", "clone", "-q", "--bare", self.shared / "origin", self.home / "repo.git"], check=True)
        self.database = self.data / "data" / database.NAME
        make_database(self.database)
        (self.etc / "app.env").write_text(f"Rechte__Verwaltungskonto={ADMIN}\n")
        (self.etc / "teams-url").write_text(self.service.url + "/teams\n")
        self.world_file = self.root / "world.json"
        self.playbooks = self.root / "playbooks"
        self.old = image("a")
        self.world_file.write_text(json.dumps({"images": {}, "behaviour": {}, "running": self.old, "calls": []}))
        self.env = os.environ | {
            "PATH": f"{self.shared / 'bin'}:{os.environ['PATH']}", "FAKE_WORLD": str(self.world_file),
            "FAKE_PLAYBOOKS": str(self.playbooks), "CTM_HOME": str(self.home), "CTM_DATA": str(self.data),
            "CTM_ETC": str(self.etc), "CTM_WAIT": "0.2", "CTM_GITHUB": self.service.url,
            "CTM_LOGIN": self.service.url + "/login", "CTM_GRAPH": self.service.url + "/graph"}
        self.ctm("status")
        update_up = [sys.executable, self.shared / "bin/docker", "compose", "-", "-", "-", "-", "up"]
        subprocess.run(update_up, env=self.env | {"CTM_IMAGE": self.old}, check=True)
        now = datetime.now(timezone.utc).isoformat()
        self.save({"run": 1000, "attempt": 1, "commit": self.commits[0], "image": self.old, "checked": now})
        (self.data / "gate/open").write_text("open\n")

    def ctm(self, *args, fails=False, script=None, **kwargs):
        result = subprocess.run([sys.executable, "-I", "-B", script or self.ops / "ctm.py", *args], env=self.env, capture_output=True,
                                text=True, timeout=30, **kwargs)
        self.stderr = result.stderr
        self.assertEqual(result.returncode != 0, fails, result.stderr)
        return result.stdout

    def state(self):
        return json.loads((self.data / "state.json").read_text())

    def save(self, state):
        (self.data / "state.json").write_text(json.dumps(state))

    def age_state(self, hours, *keys):
        state = self.state()
        target = state
        for key in keys[:-1]:
            target = target[key]
        target[keys[-1]] = (datetime.now(timezone.utc) - timedelta(hours=hours)).isoformat()
        self.save(state)

    def world(self):
        return json.loads(self.world_file.read_text())

    def set_world(self, key, name, value):
        world = self.world()
        world[key][name] = value
        self.world_file.write_text(json.dumps(world))

    def is_open(self):
        return (self.data / "gate/open").is_file()

    def publish(self, run_id=NEW_ID, commit=None, migrations=database.MIGRATIONS, attested_commit=None,
                character="b"):
        """A new successful run on main with its image and provenance."""
        commit = commit or self.commits[1]
        digest = "sha256:" + character * 64
        tag = f"{update.IMAGE}:run-{run_id}-1"
        info = {"Os": "linux", "Architecture": "amd64",
                "RepoDigests": [update.IMAGE.removeprefix("docker.io/") + "@" + digest],
                "Config": {"User": "1654", "Labels": {update.LABEL: ",".join(migrations)}}}
        for reference in (tag, image(character)):
            self.set_world("images", reference, info)
        self.service.runs = [record(run_id, commit)]
        self.service.attestations[digest] = statement(digest, run_id, attested_commit or commit)
        return image(character)
