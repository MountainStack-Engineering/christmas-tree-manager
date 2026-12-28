"""Create a single, non-renewing CTM allowance. No network, no credentials."""
import argparse
from contextlib import closing
import datetime as dt
import os
from pathlib import Path
import sqlite3


def provision(path, project, expires, cents, *, paid_season=False):
    if not project.startswith("proj_") or not project[5:].replace("_", "").replace("-", "").isalnum():
        raise ValueError("Invalid project ID")
    now = dt.datetime.now(dt.timezone.utc)
    if paid_season:
        if expires is not None or cents is not None:
            raise ValueError("The paid 2027 audio budget and expiry are fixed")
        project = "audio:2027:" + project
        expires = dt.datetime.fromisoformat("2027-07-01T00:00:00+02:00")
        cents = 500
    if not expires or not expires.tzinfo or not now + dt.timedelta(minutes=5) < expires <= now + dt.timedelta(days=366):
        raise ValueError("Supply the confirmed expiry including its UTC offset")
    if not cents or not 25 <= cents <= 600000:
        raise ValueError("Supply available promotional credit in US cents")
    # Refuse to reset a running or spent allowance. Directory belongs to the CTM service.
    fd = os.open(path, os.O_CREAT | os.O_EXCL | os.O_WRONLY, 0o600)
    os.close(fd)
    with closing(sqlite3.connect(path)) as db, db:
        db.execute("""CREATE TABLE allowance(
            id INTEGER PRIMARY KEY CHECK(id=1), project TEXT NOT NULL, expires INTEGER NOT NULL,
            available INTEGER NOT NULL CHECK(available>=0), attempts INTEGER NOT NULL DEFAULT 0,
            blocked INTEGER NOT NULL DEFAULT 0)""")
        # Micro-USD. Promotional grants retain their additional 20 percent buffer.
        db.execute("INSERT INTO allowance(id,project,expires,available) VALUES(1,?,?,?)",
                   (project, int(expires.timestamp()), cents * (10000 if paid_season else 8000)))


if __name__ == "__main__":
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("path", type=Path)
    parser.add_argument("--project", required=True)
    parser.add_argument("--expires", type=dt.datetime.fromisoformat)
    parser.add_argument("--available-us-cents", type=int)
    mode = parser.add_mutually_exclusive_group(required=True)
    mode.add_argument("--paid-audio-2027", action="store_true", help="One shared USD 5 audio budget through June 2027")
    mode.add_argument("--exclusive-free-only-verified", action="store_true",
                        help="Confirm exclusive free grant, no purchased balance, postpaid billing or auto recharge")
    args = parser.parse_args()
    provision(args.path, args.project, args.expires, args.available_us_cents, paid_season=args.paid_audio_2027)
