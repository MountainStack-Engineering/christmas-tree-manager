"""Bring the newest attested build of main to this server, or return to the version before it."""
import base64
from contextlib import closing
from datetime import datetime, timedelta, timezone
import io
import json
import os
import re
import shutil
import sys
import tarfile
import urllib.error

from common import (DATA, ETC, HOME, NETWORK_ERRORS, alarm, check_serving, clear, close_gate, gate, http_open,
                    require, retry, run, save_state, snapshot, start, write)
import database

REPOSITORY = "MountainStack-Engineering/christmas-tree-manager"
WORKFLOW = ".github/workflows/master_build-image.yml"
IMAGE = "docker.io/florianscholzsrssoftware/christmas-tree-manager"
LABEL = "dev.mountainstack.ctm.sqlite-migrations"
GITHUB = os.environ.get("CTM_GITHUB", "https://api.github.com")
GIT = {"GIT_TERMINAL_PROMPT": "0", "GIT_CONFIG_NOSYSTEM": "1", "GIT_CONFIG_GLOBAL": "/dev/null"}


class Rejected(Exception):
    """This build must not be installed; the text is the reason for the Teams message."""


def github(path):
    headers = {"Accept": "application/vnd.github+json", "User-Agent": "ctm-update"}
    with http_open(f"{GITHUB}/repos/{REPOSITORY}/{path}", headers=headers) as response:
        return json.load(response)


def newest_build():
    # No status filter: GitHub sometimes leaves runs out of a list filtered that way. The conclusion is checked here.
    query = "actions/workflows/master_build-image.yml/runs?branch=main&event=push&per_page=20"
    builds = [b for b in github(query)["workflow_runs"]
              if b["path"] == WORKFLOW and b["head_branch"] == "main" and b["event"] == "push"
              and b["conclusion"] == "success" and b["head_repository"]["full_name"] == REPOSITORY]
    if not builds:
        return None
    build = max(builds, key=lambda b: b["id"])
    require(re.fullmatch(r"[a-f0-9]{40}", build["head_sha"]), "Invalid commit in build record")
    return {"run": int(build["id"]), "attempt": int(build["run_attempt"]), "commit": build["head_sha"]}


def git(*args, **kwargs):
    return run("git", "-C", HOME / "repo.git", "-c", "credential.helper=", *args, env=GIT, **kwargs)


def is_ancestor(old, new):
    try:
        git("merge-base", "--is-ancestor", old, new)
    except Exception as error:
        if getattr(error, "returncode", None) == 1:
            return False
        raise
    return True


def export(commit):
    target = HOME / "releases" / commit
    if not target.is_dir():
        partial = target.with_name(commit + ".partial")
        shutil.rmtree(partial, ignore_errors=True)
        partial.mkdir(mode=0o755, parents=True)
        with tarfile.open(fileobj=io.BytesIO(git("archive", commit, "infra"))) as archive:
            archive.extractall(partial, filter="data")
        partial.rename(target)
    return target


def provenance_matches(statement, digest, build):
    predicate = statement["predicate"]
    definition = predicate["buildDefinition"]
    invocation = f"https://github.com/{REPOSITORY}/actions/runs/{build['run']}/attempts/{build['attempt']}"
    return (
        statement["predicateType"] == "https://slsa.dev/provenance/v1"
        and any("sha256:" + s["digest"]["sha256"] == digest for s in statement["subject"])
        and definition["externalParameters"]["workflow"] == {
            "ref": "refs/heads/main", "repository": "https://github.com/" + REPOSITORY, "path": WORKFLOW}
        and any(d["digest"].get("gitCommit") == build["commit"] for d in definition["resolvedDependencies"])
        and predicate["runDetails"]["metadata"]["invocationId"] == invocation
    )


def attested(digest, build):
    try:
        found = github("attestations/" + digest)["attestations"]
    except urllib.error.HTTPError as error:
        if error.code == 404:
            return False
        raise
    return any(provenance_matches(
        json.loads(base64.b64decode(item["bundle"]["dsseEnvelope"]["payload"])), digest, build) for item in found)


def inspect_image(reference):
    run("docker", "pull", "--quiet", reference, timeout=600)
    info, = json.loads(run("docker", "image", "inspect", reference))
    return info


def check_platform(info):
    if (info["Os"], info["Architecture"], info["Config"]["User"]) != ("linux", "amd64", "1654"):
        raise Rejected("Das Programmpaket ist nicht für diesen Server gebaut.")
    return set(filter(None, (info["Config"].get("Labels") or {}).get(LABEL, "").split(",")))


def verified_image(build):
    """The image of this run by digest, after provenance, platform and database schema were checked."""
    info = inspect_image(f"{IMAGE}:run-{build['run']}-{build['attempt']}")
    name = IMAGE.removeprefix("docker.io/") + "@"
    for digest in (d.partition("@")[2] for d in info.get("RepoDigests", []) if d.startswith(name)):
        if attested(digest, build):
            break
    else:
        raise Rejected("Die Herkunft des Programmpakets ließ sich nicht bestätigen.")
    if check_platform(info) != database.migrations(DATA / "data" / database.NAME):
        raise Rejected("Die neue Version ändert den Aufbau der Datenbank. Das geht während der Saison nur von Hand, "
                       "siehe Betriebsanleitung.")
    return f"{IMAGE}@{digest}"


def playbook(release):
    run("ansible-playbook", "--inventory", "localhost,", "--connection", "local",
        release / "infra/ansible/site.yml", timeout=900)


def set_current(release):
    link = HOME / "current"
    temporary = HOME / "current.tmp"
    temporary.unlink(missing_ok=True)
    temporary.symlink_to(release)
    temporary.replace(link)


def cleanup(*keep):
    for folder in (HOME / "releases").iterdir():
        if folder.name not in keep:
            shutil.rmtree(folder, ignore_errors=True)


def restore_version(state):
    """Bring the last good version back and open the gate. Otherwise the gate stays closed."""
    release = HOME / "releases" / state["commit"]
    gate(False)
    try:
        try:
            playbook(release)
        except Exception as error:
            # The containers matter more than the rest of the server setup.
            print(f"Playbook of the previous version failed ({type(error).__name__})", file=sys.stderr)
        start(release, state["image"])
    except Exception as error:
        print(f"Previous version did not pass ({type(error).__name__})", file=sys.stderr)
        return False
    gate(True)
    clear(state, "closed")
    return True


def reject(state, build, reason):
    state["rejected"] = [build["run"], build["attempt"]]
    alarm(state, "rejected-%d-%d" % (build["run"], build["attempt"]), "CTM-Update nicht eingespielt",
          f"Stand {build['commit'][:7]} wurde nicht übernommen. {reason}")
    save_state(state)


def switch(state, build, image):
    release = export(build["commit"])
    try:
        playbook(release)
        close_gate(state)
        snapshot()
        start(release, image)
    except Exception as error:
        print(f"New version failed ({type(error).__name__})", file=sys.stderr)
        state["rejected"] = [build["run"], build["attempt"]]
        save_state(state)
        if restore_version(state):
            outcome = "Die bisherige Version läuft wieder."
        else:
            outcome = "Auch die bisherige Version besteht die Prüfung nicht. CTM bleibt geschlossen."
            # This message already says so; the next passes must not repeat it.
            state["alarms"].append("closed")
        reject(state, build, "Der Start ist fehlgeschlagen. " + outcome)
        cleanup(state["commit"], state.get("previous"))
        return
    previous = state["commit"]
    state.update(build, image=image, previous=previous)
    save_state(state)
    set_current(release)
    gate(True)
    cleanup(build["commit"], previous)


def is_known(state, build):
    newest = max([state["run"], state["attempt"]], state.get("rejected", [0, 0]))
    return [build["run"], build["attempt"]] <= newest


def fetch_main():
    git("fetch", "--quiet", "origin", "+refs/heads/main:refs/remotes/origin/main")


def find_update(state):
    """The next version to install as (build, image), or None."""
    build = newest_build()
    if not build or is_known(state, build):
        return None
    fetch_main()
    try:
        if not (is_ancestor(build["commit"], "refs/remotes/origin/main")
                and is_ancestor(state["commit"], build["commit"])):
            raise Rejected("Er baut nicht auf dem laufenden Stand von main auf.")
        return build, verified_image(build)
    except Rejected as reason:
        reject(state, build, str(reason))


def report_stale(state):
    since = datetime.fromisoformat(state["checked"])
    if datetime.now(timezone.utc) - since > timedelta(hours=6):
        alarm(state, "stale", "CTM-Updates werden nicht geprüft",
              "Seit über sechs Stunden ließ sich nicht prüfen, ob es eine neue Version gibt. CTM läuft weiter.")


def mark_checked(state):
    state["checked"] = datetime.now(timezone.utc).isoformat()
    clear(state, "stale")


def keep_builtin_disabled(state):
    """The app recreates a deleted SuperUser with a password that anybody can read in the public repository."""
    path = DATA / "data" / database.NAME
    with closing(database.connect(path)) as db:
        if database.builtin_disabled(db):
            return
    with closing(database.connect(path, "rw")) as db, db:
        db.execute("BEGIN IMMEDIATE")
        database.disable_builtin(db)
    alarm(state, "builtin", "CTM-Konto „SuperUser“ wieder gesperrt",
          "Das eingebaute Konto „SuperUser“ war anmeldbar oder gelöscht. Sein Passwort ist öffentlich bekannt. "
          "Es ist jetzt wieder gesperrt.")
    # The next time is a new event.
    clear(state, "builtin")


def watch(state):
    try:
        retry(check_serving, HOME / "releases" / state["commit"], state["image"])
    except Exception as error:
        print(f"CTM does not answer ({type(error).__name__})", file=sys.stderr)
        alarm(state, "down", "CTM antwortet nicht",
              "Die Seite ist offen, aber CTM oder der Tunnel antwortet nicht. Auf dem Server startet "
              "„sudo ctm open“ alles neu.")
        return
    clear(state, "down")


def update(state):
    if "image" not in state:
        return
    opened = (DATA / "gate" / "open").is_file()
    paused = (DATA / "pause").exists()
    if paused:
        # A pause is no failed check.
        mark_checked(state)
        if not opened:
            # Closed by hand: somebody may be replacing the database.
            return
    keep_builtin_disabled(state)
    if not opened and not restore_version(state):
        alarm(state, "closed", "CTM ist geschlossen",
              "Die laufende Version besteht die Prüfung nicht. Die Seite bleibt geschlossen, bis sie wieder läuft. "
              "Bitte auf dem Server nachsehen.")
        return
    watch(state)
    if paused:
        return
    try:
        found = find_update(state)
    except (*NETWORK_ERRORS, json.JSONDecodeError) as error:
        print(f"Update check failed ({type(error).__name__})", file=sys.stderr)
        report_stale(state)
        return
    mark_checked(state)
    if found:
        switch(state, *found)


def check_accounts(active):
    """Only for the first start: later, accounts and rights belong to the people who use CTM."""
    lines = (ETC / "app.env").read_text().splitlines()
    settings = dict(line.partition("=")[::2] for line in lines)
    with closing(database.connect(DATA / "data" / database.NAME)) as db:
        database.validate(db, settings.get("Rechte__Verwaltungskonto"), active=active)


def install(state, release, image, build, migrate=False):
    """Set the first version. CTM stays closed and paused until `ctm open`."""
    require(release == (HOME / "releases" / build["commit"]).resolve(), "Call install from the release of this commit")
    require(re.fullmatch(re.escape(IMAGE) + r"@sha256:[a-f0-9]{64}", image), "Give the CTM image by digest")
    write(DATA / "pause", b"")
    close_gate(state)
    with closing(database.connect(DATA / "data" / database.NAME)) as db:
        first = not database.has_rights(db)
    if first:
        check_accounts(active=False)
    declared = check_platform(inspect_image(image))
    present = database.migrations(DATA / "data" / database.NAME)
    require(declared >= present if migrate else declared == present, "Image and database schema do not match")
    snapshot()
    start(release, image)
    if first:
        check_accounts(active=True)
    else:
        keep_builtin_disabled(state)
    previous = state.get("commit")
    state.pop("rejected", None)
    state.update(build, image=image, previous=previous)
    clear(state, "closed")
    mark_checked(state)
    save_state(state)
    set_current(release)


def place(path, content, mode):
    """Write a private file for the containers, owned like the folder that the playbook made for it."""
    owner = path.parent.stat()
    write(path, content, mode)
    os.chown(path, owner.st_uid, owner.st_gid)


def takeover(state, source, token):
    """Make a prepared spare the CTM server: the given data and the newest build, closed until `ctm open`."""
    if "image" in state:
        raise Rejected("Auf diesem Server ist schon eine Version installiert. Nichts wurde geändert.")
    with closing(database.connect(source)) as db:
        database.check(db)
    content, secret = source.read_bytes(), token.read_bytes()
    if not secret.strip():
        raise Rejected("Die Datei mit dem Tunnel-Token ist leer.")
    write(DATA / "pause", b"")
    # A failed earlier attempt may have left containers that hold the database.
    containers = run("docker", "ps", "--all", "--quiet").decode().split()
    if containers:
        run("docker", "rm", "--force", *containers)
    target = DATA / "data" / database.NAME
    for suffix in ("-wal", "-shm", "-journal"):
        target.with_name(target.name + suffix).unlink(missing_ok=True)
    place(target, content, 0o600)
    place(ETC / "tunnel" / "token", secret, 0o400)
    build = newest_build()
    if not build:
        raise Rejected("GitHub nennt keine erfolgreiche Version.")
    fetch_main()
    if not is_ancestor(build["commit"], "refs/remotes/origin/main"):
        raise Rejected("Die neueste Version liegt nicht auf main.")
    image = verified_image(build)
    release = export(build["commit"]).resolve()
    playbook(release)
    install(state, release, image, build)
