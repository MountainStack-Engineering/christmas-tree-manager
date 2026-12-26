"""Create a single, non-renewing CTM allowance. No network, no credentials."""
import argparse
import datetime as dt
import os
from pathlib import Path
import sqlite3


def provision(path, project, expires, cents):
    if not project.startswith("proj_") or not project[5:].replace("_", "").replace("-", "").isalnum():
        raise ValueError("Invalid project ID")
    now = dt.datetime.now(dt.timezone.utc)
    if not expires.tzinfo or not now + dt.timedelta(minutes=5) < expires <= now + dt.timedelta(days=366):
        raise ValueError("Supply the confirmed expiry including its UTC offset")
    if not 25 <= cents <= 600000:
        raise ValueError("Supply available promotional credit in US cents")
    # Refuse to reset a running or spent allowance. Directory belongs to the CTM service.
    fd = os.open(path, os.O_CREAT | os.O_EXCL | os.O_WRONLY, 0o600)
    os.close(fd)
    with sqlite3.connect(path) as db:
        db.execute("""CREATE TABLE allowance(
            id INTEGER PRIMARY KEY CHECK(id=1), project TEXT NOT NULL, expires INTEGER NOT NULL,
            available INTEGER NOT NULL CHECK(available>=0), attempts INTEGER NOT NULL DEFAULT 0,
            blocked INTEGER NOT NULL DEFAULT 0)""")
        # Micro-USD. Keep 20 percent untouched in addition to the per-request reserve.
        db.execute("INSERT INTO allowance(id,project,expires,available) VALUES(1,?,?,?)",
                   (project, int(expires.timestamp()), cents * 8000))


if __name__ == "__main__":
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("path", type=Path)
    parser.add_argument("--project", required=True)
    parser.add_argument("--expires", type=dt.datetime.fromisoformat, required=True)
    parser.add_argument("--available-us-cents", type=int, required=True)
    parser.add_argument("--exclusive-free-only-verified", action="store_true", required=True,
                        help="Confirm exclusive free grant, no purchased balance, postpaid billing or auto recharge")
    args = parser.parse_args()
    provision(args.path, args.project, args.expires, args.available_us_cents)
