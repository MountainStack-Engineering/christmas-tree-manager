"""Check and prepare a CTM SQLite database without printing row data.

Runs on its own, also on Windows:
python database.py prepare <copy of last year> <new file> --keep-from 2026-10-01
"""
import argparse
from contextlib import closing
from datetime import date, datetime, timezone
import json
import os
from pathlib import Path
import sqlite3
import sys
import tempfile
from unicodedata import normalize
from uuid import uuid4

NAME = "ChristmasTreeManager.db"
# Every CTM database has at least these. Later ones are compared with the image label, not with this list.
MIGRATIONS = (
    "20240104124449_Initial",
    "20240104124532_Initial",
    "20240104225724_AddHousnumberPostfix",
    "20240106204445_AddTeamLeader",
    "20240107220741_AddFormCount",
)
# Historical database entry without a matching code migration.
LEGACY_DATABASE_MIGRATION = "20241207192942_dotnet-9"
TABLES = (
    "Registrations", "Streets", "RegistrationPoints", "CollectionTours",
    "DistributionTours", "AspNetUsers", "AspNetRoles", "AspNetUserRoles",
    "AspNetUserClaims", "AspNetRoleClaims", "AspNetUserLogins", "AspNetUserTokens",
)
ROLES = ("Orga", "Annahme", "Tourteam")


def require(ok, message):
    if not ok:
        raise ValueError(message)


def connect(path, mode="ro", immutable=False):
    require(path.is_file() and not path.is_symlink() and path.stat().st_size > 0,
            "Database missing or empty")
    uri = path.resolve().as_uri() + "?mode=" + mode
    return sqlite3.connect(uri + ("&immutable=1" if immutable else ""), uri=True, timeout=15)


def history(db):
    return {row[0] for row in db.execute('SELECT MigrationId FROM "__EFMigrationsHistory"')}


def migrations(path):
    """The migrations of the running database that an image has to declare."""
    with closing(connect(path)) as db:
        return history(db) - {LEGACY_DATABASE_MIGRATION}


def check(db):
    db.execute("PRAGMA trusted_schema=OFF")
    require(db.execute("PRAGMA integrity_check").fetchall() == [("ok",)], "Integrity check failed")
    require(db.execute("PRAGMA foreign_key_check").fetchone() is None, "Foreign key check failed")
    require(set(MIGRATIONS) <= history(db), "Unexpected migration history")
    db.execute("SELECT RegistrationDate, HousenumberPostfix FROM Registrations LIMIT 0")
    db.execute("SELECT TeamLeader FROM CollectionTours LIMIT 0")
    db.execute("SELECT DistributionTourFormCount FROM Streets LIMIT 0")
    return {table: db.execute(f'SELECT count(*) FROM "{table}"').fetchone()[0] for table in TABLES}


def builtin_disabled(db):
    return db.execute("""
        SELECT UserName, PasswordHash, EmailConfirmed
        FROM AspNetUsers WHERE NormalizedUserName='SUPERUSER' OR UserName='SuperUser'
    """).fetchall() == [("SuperUser", None, 0)]


def has_rights(db):
    """Whether role rights are stored. The app writes its defaults only into a database without any."""
    return db.execute("SELECT 1 FROM AspNetRoleClaims WHERE ClaimType='ctm:recht' LIMIT 1").fetchone() is not None


def account(db, identifier):
    """Find one usable account by user name, else by e-mail address."""
    require(isinstance(identifier, str) and identifier and identifier.strip() == identifier, "Invalid account input")
    normalized = normalize("NFC", identifier).upper()
    for column in ("NormalizedUserName", "NormalizedEmail"):
        rows = db.execute(f"""
            SELECT Id, UserName, EmailConfirmed, PasswordHash, LockoutEnabled, LockoutEnd
            FROM AspNetUsers WHERE {column}=?
        """, (normalized,)).fetchall()
        if rows:
            break
    require(len(rows) == 1, "Expected exactly one existing account")
    key, username, confirmed, password, lockout, end = rows[0]
    require(username != "SuperUser", "The built-in account cannot be used")
    locked = lockout and end and datetime.fromisoformat(end) > datetime.now(timezone.utc)
    require(confirmed and password and not locked, "Account is not usable")
    return key


def validate(db, admin, active=False):
    counts = check(db)
    require(builtin_disabled(db), "Built-in account must be disabled")
    admin_key = account(db, admin)
    require(db.execute("""
        SELECT 1 FROM AspNetUserRoles AS membership JOIN AspNetRoles AS role
        ON role.Id=membership.RoleId WHERE UserId=? AND role.NormalizedName='ORGA'
    """, (admin_key,)).fetchone(), "Administration account needs the Orga role")
    if active:
        require(db.execute("""
            SELECT 1 FROM AspNetRoleClaims AS claim JOIN AspNetRoles AS role
            ON role.Id=claim.RoleId WHERE role.NormalizedName='ORGA'
            AND ClaimType='ctm:recht' AND ClaimValue='verwaltung.konten'
        """).fetchone(), "Administration rights are inactive")
        require(db.execute("""
            SELECT count(DISTINCT role.NormalizedName)
            FROM AspNetRoleClaims AS claim JOIN AspNetRoles AS role ON role.Id=claim.RoleId
            WHERE role.NormalizedName IN ('ORGA', 'ANNAHME', 'TOURTEAM') AND ClaimType='ctm:recht'
        """).fetchone() == (3,), "Season role rights are incomplete")
    return counts


def copy(source, destination, immutable=False):
    with closing(connect(source, immutable=immutable)) as original:
        with closing(sqlite3.connect(destination)) as output:
            original.backup(output)
            output.execute("PRAGMA journal_mode=DELETE")


def disable_builtin(db):
    builtin = db.execute("SELECT Id FROM AspNetUsers WHERE UserName='SuperUser'").fetchone()
    if builtin:
        db.execute("UPDATE AspNetUsers SET PasswordHash=NULL, EmailConfirmed=0, SecurityStamp=? WHERE Id=?",
                   (str(uuid4()), builtin[0]))
    else:
        db.execute("""
            INSERT INTO AspNetUsers (Id, UserName, NormalizedUserName, EmailConfirmed,
             PhoneNumberConfirmed, TwoFactorEnabled, LockoutEnabled, AccessFailedCount, SecurityStamp)
            VALUES (?, 'SuperUser', 'SUPERUSER', 0, 0, 0, 0, 0, ?)
        """, (str(uuid4()), str(uuid4())))
    return builtin is None


def grant_orga(db, admin_key):
    for role in ROLES:
        db.execute("""
            INSERT INTO AspNetRoles (Id, Name, NormalizedName, ConcurrencyStamp)
            VALUES (?, ?, ?, ?) ON CONFLICT(NormalizedName) DO NOTHING
        """, (str(uuid4()), role, role.upper(), str(uuid4())))
    db.execute("""
        INSERT INTO AspNetUserRoles (UserId, RoleId)
        SELECT ?, Id FROM AspNetRoles WHERE NormalizedName='ORGA'
        ON CONFLICT(UserId, RoleId) DO NOTHING
    """, (admin_key,))


def prepare(source, target, cutoff, admin):
    """Turn a copy of last year's database into the one for this season. The source stays unchanged."""
    for suffix in ("-wal", "-shm", "-journal"):
        require(not Path(str(source) + suffix).exists(), "Provide a closed standalone SQLite export")
    require(not target.exists() and not target.is_symlink(), "Output already exists")
    with tempfile.TemporaryDirectory(dir=target.parent) as tmp:
        working = Path(tmp) / NAME
        copy(source, working, immutable=True)
        with closing(connect(working, "rw")) as db:
            before = check(db)
            db.execute("PRAGMA foreign_keys=ON")
            db.execute("PRAGMA secure_delete=ON")
            with db:
                admin_key = account(db, admin)
                old = [(key,) for key, stamp in db.execute("SELECT Id, RegistrationDate FROM Registrations")
                       if datetime.fromisoformat(stamp).date() < cutoff]
                db.executemany("DELETE FROM Registrations WHERE Id=?", old)
                added = disable_builtin(db)
                grant_orga(db, admin_key)
                after = validate(db, admin)
                require(before["Registrations"] - after["Registrations"] == len(old),
                        "Unexpected registration count")
                for table in ("Streets", "RegistrationPoints", "CollectionTours", "DistributionTours"):
                    require(before[table] == after[table], "Unexpected master-data count")
                require(after["AspNetUsers"] == before["AspNetUsers"] + added, "Unexpected account count")
            compact = Path(tmp) / "compact.db"
            # VACUUM leaves no trace of the removed rows in free pages.
            db.execute("VACUUM INTO ?", (str(compact),))
        with closing(connect(compact)) as db:
            require(validate(db, admin) == after, "Compacted database differs")
            require(db.execute("PRAGMA freelist_count").fetchone() == (0,), "Unexpected SQLite free pages")
        compact.chmod(0o600)
        os.link(compact, target)
    return {"before": before, "after": after}


def main(argv=None):
    parser = argparse.ArgumentParser(description="Prepare the database for a season.")
    parser.add_argument("command", choices=["prepare"])
    parser.add_argument("source", type=Path)
    parser.add_argument("output", type=Path)
    parser.add_argument("--keep-from", type=date.fromisoformat, required=True,
                        help="registrations before this date are removed")
    args = parser.parse_args(argv)
    # Asked on standard input so the account name is in no shell history or process list.
    print("Administration account (user name or e-mail):", file=sys.stderr, flush=True)
    admin = sys.stdin.readline().strip()
    print(json.dumps(prepare(args.source, args.output, args.keep_from, admin), sort_keys=True))


if __name__ == "__main__":
    try:
        main()
    except Exception as error:
        # Do not log SQL errors, input values or database filenames.
        print("CTM database operation failed (" + type(error).__name__ + ")", file=sys.stderr)
        sys.exit(1)
