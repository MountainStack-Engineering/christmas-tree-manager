"""Paths, state file, lock, Teams messages and HTTP for the season controller."""
from contextlib import closing, contextmanager
from datetime import datetime, timezone
import fcntl
import http.client
import json
import os
from pathlib import Path
import re
import subprocess
import sys
import time
import urllib.request

import database

ROOT = Path(__file__).resolve().parents[2]
HOME = Path(os.environ.get("CTM_HOME", "/opt/ctm"))
DATA = Path(os.environ.get("CTM_DATA", "/var/lib/ctm"))
ETC = Path(os.environ.get("CTM_ETC", "/etc/ctm"))
PROJECT = os.environ.get("CTM_PROJECT", "ctm")
WAIT = float(os.environ.get("CTM_WAIT", "120"))
NETWORK_ERRORS = (OSError, http.client.HTTPException, subprocess.SubprocessError)


class Unhealthy(Exception):
    """Waiting longer will not help."""


def require(ok, message):
    if not ok:
        raise ValueError(message)


def run(*args, timeout=120, env=None, **kwargs):
    return subprocess.run([str(a) for a in args], check=True, capture_output=True, timeout=timeout,
                          env=None if env is None else {**os.environ, **env}, **kwargs).stdout


class NoRedirect(urllib.request.HTTPRedirectHandler):
    def redirect_request(self, *args):
        return None


def http_open(url, data=None, headers=None, method=None):
    """A redirect would repeat credentials to another host, so it is an error."""
    request = urllib.request.Request(url, data=data, headers=headers or {}, method=method)
    return urllib.request.build_opener(NoRedirect).open(request, timeout=60)


def write(path, content, mode=0o600):
    temporary = path.with_name(path.name + ".tmp")
    with temporary.open("wb") as stream:
        os.fchmod(stream.fileno(), mode)
        stream.write(content)
        stream.flush()
        os.fsync(stream.fileno())
    temporary.replace(path)


def load_state():
    path = DATA / "state.json"
    state = json.loads(path.read_bytes()) if path.is_file() else {}
    state.setdefault("alarms", [])
    state.setdefault("outbox", [])
    return state


def save_state(state):
    write(DATA / "state.json", json.dumps(state, sort_keys=True, indent=1).encode())


@contextmanager
def locked():
    DATA.mkdir(mode=0o755, parents=True, exist_ok=True)
    with (DATA / "lock").open("a") as stream:
        fcntl.flock(stream, fcntl.LOCK_EX)
        yield


def alarm(state, key, title, text):
    """Queue one message per event. It is not repeated until clear() ends the event."""
    if key not in state["alarms"]:
        state["alarms"].append(key)
        state["outbox"].append([title, text])
        save_state(state)


def clear(state, key):
    if key in state["alarms"]:
        state["alarms"].remove(key)


def post_teams(title, text):
    # The flow behind the address only accepts titles that start with ALARM.
    card = {"type": "message", "attachments": [{
        "contentType": "application/vnd.microsoft.card.adaptive",
        "content": {"type": "AdaptiveCard", "version": "1.2", "body": [
            {"type": "TextBlock", "text": f"ALARM · {title}"},
            {"type": "TextBlock", "text": text, "wrap": True},
        ]},
    }]}
    url = (ETC / "teams-url").read_text().strip()
    http_open(url, json.dumps(card).encode(), {"Content-Type": "application/json"}).close()


def flush(state):
    """Send waiting messages. What Teams does not accept stays for the next pass."""
    while state["outbox"]:
        try:
            post_teams(*state["outbox"][0])
        except (*NETWORK_ERRORS, ValueError) as error:
            print(f"Teams message not accepted ({type(error).__name__})", file=sys.stderr)
            return
        state["outbox"].pop(0)
        save_state(state)


def compose(release, image, *args, **kwargs):
    return run("docker", "compose", "--project-name", PROJECT, "--file", release / "infra/compose.yml", *args,
               env={"CTM_IMAGE": image, "CTM_DATA": str(DATA), "CTM_ETC": str(ETC)}, **kwargs)


def admin_account():
    for line in (ETC / "app.env").read_text().splitlines():
        key, _, value = line.partition("=")
        if key == "Rechte__Verwaltungskonto":
            return value
    raise ValueError("Administration account is not configured")


def check_database(active):
    with closing(database.connect(DATA / "data" / database.NAME)) as db:
        database.validate(db, admin_account(), active=active)


def check_health(release, image):
    compose(release, image, "exec", "-T", "proxy", "wget", "-q", "-T", "3", "-O", "/dev/null",
            "http://127.0.0.1:8082/login", timeout=30)
    container = compose(release, image, "ps", "-q", "app").decode().strip()
    require(container, "App container is missing")
    info, = json.loads(run("docker", "inspect", container))
    if info["Config"]["Image"] != image or info["RestartCount"] or not info["State"]["Running"]:
        raise Unhealthy("The app container is not the expected one or restarted")
    # docker logs writes the container's stderr to its own stderr.
    logs = run("sh", "-c", 'docker logs "$1" 2>&1', "sh", container)
    if re.search(rb"(?m)^(fail|crit):", logs):
        raise Unhealthy("The app reported a failed start")
    check_database(active=True)


def wait_healthy(release, image):
    deadline = time.monotonic() + WAIT
    while True:
        try:
            return check_health(release, image)
        except Unhealthy:
            raise
        except Exception:
            if time.monotonic() >= deadline:
                raise
        time.sleep(min(2, WAIT / 10))


def gate(opened):
    path = DATA / "gate" / "open"
    if not opened:
        path.unlink(missing_ok=True)
        return
    path.parent.mkdir(mode=0o755, parents=True, exist_ok=True)
    path.parent.chmod(0o755)
    write(path, b"open\n", 0o644)


def start(release, image):
    compose(release, image, "up", "--detach", "--force-recreate", "--remove-orphans", timeout=600)
    wait_healthy(release, image)


def snapshot():
    folder = DATA / "snapshots"
    folder.mkdir(mode=0o700, exist_ok=True)
    target = folder / datetime.now(timezone.utc).strftime("ctm-%Y%m%dT%H%M%S.%fZ.db")
    database.copy(DATA / "data" / database.NAME, target)
    target.chmod(0o600)
    for old in sorted(folder.glob("ctm-*.db"))[:-3]:
        old.unlink()
