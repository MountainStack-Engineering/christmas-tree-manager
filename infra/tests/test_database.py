from contextlib import closing
from datetime import date
from pathlib import Path
import shutil
import sqlite3
import subprocess
import sys
import tempfile
import unittest

from test_support import OPS, database, make_database


class PrepareTest(unittest.TestCase):
    def setUp(self):
        self.folder = Path(tempfile.mkdtemp(prefix="ctm-prepare-"))
        self.addCleanup(shutil.rmtree, self.folder)
        self.source = self.folder / "last-year.db"
        # An account with a user name only, without an e-mail address.
        make_database(self.source, admin="leitung")
        with closing(sqlite3.connect(self.source)) as db, db:
            db.execute("DELETE FROM AspNetUserRoles")
            db.execute("UPDATE AspNetUsers SET PasswordHash='old', EmailConfirmed=1 WHERE UserName='SuperUser'")

    def test_prepare(self):
        before = self.source.read_bytes()
        target = self.folder / "season.db"
        result = subprocess.run(
            [sys.executable, "-I", OPS / "database.py", "prepare", self.source, target, "--keep-from", "2026-10-01"],
            input="leitung\n", capture_output=True, text=True, check=True)
        self.assertNotIn("leitung", result.stdout)
        self.assertEqual(self.source.read_bytes(), before)
        with closing(database.connect(target)) as db:
            counts = database.validate(db, "leitung")
            self.assertEqual((counts["Registrations"], counts["Streets"], counts["AspNetUsers"]), (1, 1, 2))
            self.assertEqual(db.execute("SELECT UserId, RoleId FROM AspNetUserRoles").fetchall(), [("a", "Orga")])

    def test_unknown_account_writes_nothing(self):
        target = self.folder / "season.db"
        with self.assertRaises(ValueError):
            database.prepare(self.source, target, date(2026, 10, 1), "nobody")
        self.assertEqual(sorted(p.name for p in self.folder.iterdir()), ["last-year.db"])


if __name__ == "__main__":
    unittest.main()
