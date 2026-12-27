"""Encrypted CTM database copies in Microsoft 365 with verified readback and rolling retention."""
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
RETENTION = timedelta(hours=72)
STAMP = "ctm-%Y%m%dT%H%M%S.%fZ.db.gz.age"
ARCHIVE = re.compile(r"ctm-[0-9]{8}T[0-9]{6}\.[0-9]{6}Z\.db\.gz\.age")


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
    return folder / datetime.now(timezone.utc).strftime(STAMP)


def expired_files(settings, token, verified):
    """Finish all pages before mutating the collection. Only consider our own regular files."""
    children = f"{GRAPH}/drives/{settings['drive']}/items/{settings['folder']}/children"
    url = children + "?$select=id,name,file,folder,remoteItem,eTag&$top=200"
    headers = {"Authorization": "Bearer " + token}
    cutoff = datetime.now(timezone.utc) - RETENTION
    seen = set()
    expired = []
    found = False
    while url:
        require(url.startswith(GRAPH + "/") and url not in seen, "Unexpected Graph page")
        seen.add(url)
        with http_open(url, headers=headers) as response:
            page = json.load(response)
        for item in page["value"]:
            name = item["name"]
            if (not isinstance(item.get("file"), dict) or item.get("folder") is not None
                    or item.get("remoteItem") is not None
                    or not ARCHIVE.fullmatch(name)):
                continue
            if name == verified:
                found = True
                continue
            try:
                created = datetime.strptime(name, STAMP).replace(tzinfo=timezone.utc)
            except ValueError:
                continue
            if created <= cutoff:
                require(re.fullmatch(r"[a-zA-Z0-9!_-]+", item["id"]) and item["eTag"], "Invalid file metadata")
                expired.append((item["id"], item["eTag"]))
        url = page.get("@odata.nextLink")
    require(found, "Verified backup missing from folder")
    return expired


def rotate(settings, token, verified):
    for item_id, tag in expired_files(settings, token, verified):
        target = f"{GRAPH}/drives/{settings['drive']}/items/{item_id}"
        headers = {"Authorization": "Bearer " + token, "If-Match": tag}
        with http_open(target, method="DELETE", headers=headers) as response:
            require(response.status == 204, "Could not recycle expired backup")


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
        return partial.replace(new_name(folder))


def upload(settings, state, folder, fresh):
    token = sign(settings["tenant"], settings["client"])
    pending = sorted(path for path in folder.glob("*.age") if path != fresh and ARCHIVE.fullmatch(path.name))
    for path in [*pending, fresh]:
        if not publish(settings, token, path):
            # Keep a local retry copy. Never rotate after a failed readback.
            path.rename(new_name(folder))
            raise ValueError("Readback differs from the upload")
        path.unlink()
    state["backup"]["uploaded"] = datetime.now(timezone.utc).isoformat()
    clear(state, "backup-stale")
    save_state(state)
    # Existing SharePoint installations stay append-only until a target is explicitly opted in.
    if settings.get("rotate72h") is not True:
        return
    try:
        rotate(settings, token, fresh.name)
    except (*NETWORK_ERRORS, ValueError, KeyError) as error:
        alarm(state, "backup-retention", "CTM-Aufbewahrung prüfen",
              "Die Sicherung wurde geprüft. Die Bereinigung nach 72 Stunden ist fehlgeschlagen.")
        print(f"Retention failed ({type(error).__name__})", file=sys.stderr)
    else:
        clear(state, "backup-retention")


def backup(state):
    if "image" not in state:
        return
    settings = json.loads((ETC / "backup.json").read_bytes())
    state.setdefault("backup", {"since": datetime.now(timezone.utc).isoformat()})
    folder = DATA / "outgoing"
    folder.mkdir(mode=0o700, exist_ok=True)
    fresh = archive(settings, folder)
    try:
        upload(settings, state, folder, fresh)
    except (*NETWORK_ERRORS, ValueError, KeyError) as error:
        print(f"Upload failed ({type(error).__name__})", file=sys.stderr)
        alarm(state, "backup-stale", "CTM-Sicherung fehlt",
              "Die aktuelle Sicherung konnte nicht bestätigt werden. Bitte den Upload prüfen.")
        raise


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
