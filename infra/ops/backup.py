"""Encrypted database copies in SharePoint, verified by reading them back."""
import base64
from contextlib import closing
from datetime import datetime, timedelta, timezone
import gzip
import hashlib
import json
import os
from pathlib import Path
import re
import subprocess
import sys
import tempfile
import time
import urllib.error
import urllib.parse
import uuid

from common import DATA, ETC, NETWORK_ERRORS, alarm, clear, http_open, require, run, save_state
import database

LOGIN = os.environ.get("CTM_LOGIN", "https://login.microsoftonline.com")
GRAPH = os.environ.get("CTM_GRAPH", "https://graph.microsoft.com/v1.0")


def encode(value):
    return base64.urlsafe_b64encode(value).rstrip(b"=")


def sign(tenant, client):
    """Log in with the certificate; returns a Graph token."""
    endpoint = f"{LOGIN}/{uuid.UUID(tenant)}/oauth2/v2.0/token"
    client = str(uuid.UUID(client))
    certificate = run("openssl", "x509", "-in", ETC / "upload.crt", "-outform", "DER")
    now = int(time.time())
    header = {"alg": "PS256", "typ": "JWT", "x5t#S256": encode(hashlib.sha256(certificate).digest()).decode()}
    claims = {"aud": endpoint, "iss": client, "sub": client, "jti": str(uuid.uuid4()),
              "nbf": now - 20, "exp": now + 300}
    body = b".".join(encode(json.dumps(part).encode()) for part in (header, claims))
    signature = run("openssl", "dgst", "-sha256", "-sign", ETC / "upload.key",
                    "-sigopt", "rsa_padding_mode:pss", "-sigopt", "rsa_pss_saltlen:digest", input=body)
    form = {"client_id": client, "scope": "https://graph.microsoft.com/.default",
            "grant_type": "client_credentials",
            "client_assertion_type": "urn:ietf:params:oauth:client-assertion-type:jwt-bearer",
            "client_assertion": body + b"." + encode(signature)}
    with http_open(endpoint, data=urllib.parse.urlencode(form).encode()) as response:
        return json.load(response)["access_token"]


def publish(settings, token, path):
    """Upload one file and compare what SharePoint returns. True when the readback matches."""
    for key in ("drive", "folder"):
        require(re.fullmatch(r"[a-zA-Z0-9!_-]+", settings[key]), "Invalid upload target")
    content = path.read_bytes()
    target = f"{GRAPH}/drives/{settings['drive']}/items/{settings['folder']}:/{path.name}:"
    authorization = {"Authorization": "Bearer " + token}
    try:
        http_open(target + "/content?@microsoft.graph.conflictBehavior=fail", data=content, method="PUT",
                headers={**authorization, "Content-Type": "application/octet-stream"}).close()
    except urllib.error.HTTPError as error:
        # 409: an earlier pass uploaded it but could not verify it.
        if error.code != 409:
            raise
    with http_open(target, headers=authorization) as response:
        url = json.load(response)["@microsoft.graph.downloadUrl"]
    with http_open(url) as response:
        return hashlib.file_digest(response, "sha256").digest() == hashlib.sha256(content).digest()


def new_name(folder):
    return folder / datetime.now(timezone.utc).strftime("ctm-%Y%m%dT%H%M%S.%fZ.db.gz.age")


def archive(settings, folder):
    with tempfile.TemporaryDirectory(dir=folder) as work:
        staged = Path(work) / database.NAME
        database.copy(DATA / "data" / database.NAME, staged)
        with closing(database.connect(staged)) as db:
            database.check(db)
        compressed = Path(work) / "database.gz"
        with gzip.open(compressed, "wb") as target:
            target.write(staged.read_bytes())
        partial = Path(work) / "database.age"
        run("age", "--recipient", settings["recipient"], "--output", partial, compressed)
        partial.replace(new_name(folder))


def upload(settings, state, folder):
    token = sign(settings["tenant"], settings["client"])
    for path in sorted(folder.glob("*.age")):
        if not publish(settings, token, path):
            # The name is taken by a broken file and nothing in SharePoint is deleted.
            path.rename(new_name(folder))
            raise ValueError("Readback differs from the upload")
        path.unlink()
        state["backup"]["uploaded"] = datetime.now(timezone.utc).isoformat()
        clear(state, "backup-stale")
        save_state(state)


def report(state):
    since = state["backup"].get("uploaded") or state["backup"]["since"]
    if datetime.now(timezone.utc) - datetime.fromisoformat(since) > timedelta(hours=3):
        alarm(state, "backup-stale", "CTM-Sicherung fehlt",
              "Seit über drei Stunden gibt es keine geprüfte Sicherung in SharePoint. CTM läuft weiter.")


def backup(state):
    if "image" not in state:
        return
    settings = json.loads((ETC / "backup.json").read_bytes())
    state.setdefault("backup", {"since": datetime.now(timezone.utc).isoformat()})
    folder = DATA / "outgoing"
    folder.mkdir(mode=0o700, exist_ok=True)
    archive(settings, folder)
    try:
        upload(settings, state, folder)
    except (*NETWORK_ERRORS, ValueError, KeyError) as error:
        print(f"Upload failed ({type(error).__name__})", file=sys.stderr)
    report(state)


def restore(source, target):
    """Decrypt with the identity on standard input into a new, checked database file. Prints counts only."""
    require(not target.exists() and not target.is_symlink(), "Output already exists")
    with tempfile.TemporaryDirectory(dir=target.parent) as work:
        compressed = os.path.join(work, "database.gz")
        # age reads the identity from our standard input, so it never touches a disk.
        subprocess.run(["age", "--decrypt", "--identity", "-", "--output", compressed, str(source)],
                       check=True, stderr=subprocess.DEVNULL, timeout=600)
        restored = Path(work) / database.NAME
        with gzip.open(compressed, "rb") as packed:
            restored.write_bytes(packed.read())
        with closing(database.connect(restored)) as db:
            counts = database.check(db)
        restored.chmod(0o600)
        os.link(restored, target)
    print(json.dumps(counts, sort_keys=True))
