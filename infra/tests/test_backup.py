from contextlib import closing
from datetime import datetime, timedelta, timezone
import json
import sqlite3
import subprocess
import unittest

from test_support import Server, database


class BackupTest(Server):
    @classmethod
    def setUpClass(cls):
        super().setUpClass()
        subprocess.run(["openssl", "req", "-x509", "-newkey", "rsa:2048", "-nodes", "-days", "1", "-subj", "/CN=test",
                        "-keyout", cls.shared / "upload.key", "-out", cls.shared / "upload.crt"],
                       check=True, capture_output=True)
        keygen = subprocess.run(["age-keygen"], check=True, capture_output=True, text=True).stdout
        cls.identity = keygen
        cls.recipient = keygen.split("public key: ")[1].split()[0]

    def setUp(self):
        super().setUp()
        for name in ("upload.key", "upload.crt"):
            (self.etc / name).write_bytes((self.shared / name).read_bytes())
        (self.etc / "backup.json").write_text(json.dumps({
            "tenant": "00000000-0000-0000-0000-000000000001", "client": "00000000-0000-0000-0000-000000000002",
            "drive": "invented-drive", "folder": "invented-folder", "recipient": self.recipient, "rotate72h": True}))

    def waiting(self):
        return list((self.data / "outgoing").glob("*.age"))

    def test_every_run_uploads_a_new_copy(self):
        self.ctm("backup")
        self.ctm("backup")
        self.assertEqual((len(self.service.files), self.waiting()), (2, []))
        self.assertEqual(self.service.messages, [])
        self.assertTrue(all(name.endswith(".db.gz.age") for name in self.service.files))

    def test_failed_uploads_are_kept_and_reported_immediately(self):
        self.service.broken_uploads = 2
        self.ctm("backup", fails=True)
        self.ctm("backup", fails=True)
        self.ctm("alarm", "backup")
        self.assertEqual(len(self.waiting()), 2)
        self.assertEqual(len(self.service.messages), 1)
        self.ctm("backup")
        self.assertEqual((len(self.service.files), self.waiting()), (3, []))
        self.assertEqual(len(self.service.messages), 1)
        self.assertNotIn("backup-stale", self.state()["alarms"])

    def test_failed_retry_does_not_count_as_a_fresh_copy(self):
        self.service.broken_uploads = 1
        self.ctm("backup", fails=True)
        self.service.corrupted_uploads = 1
        self.ctm("backup", fails=True)
        self.assertNotIn("uploaded", self.state()["backup"])
        self.assertEqual(len(self.waiting()), 2)
        self.assertEqual(len(self.service.messages), 1)

    def test_rolling_window_includes_all_pages_and_preserves_unrelated_files(self):
        def copy(hours):
            return (datetime.now(timezone.utc) - timedelta(hours=hours)).strftime("ctm-%Y%m%dT%H%M%S.%fZ.db.gz.age")
        keep = {copy(71.99), "other.age", "ctm-20260000T000000.000000Z.db.gz.age", "manual.db.gz.age"}
        expire = {copy(72), copy(144)}
        self.service.files.update(dict.fromkeys(keep | expire, b"old"))
        self.ctm("backup")
        self.assertEqual(set(self.service.files) & (keep | expire), keep)
        self.assertEqual(len(self.service.files), len(keep) + 1)
        self.assertEqual(self.service.messages, [])

    def test_existing_destination_stays_append_only_until_enabled(self):
        old = "ctm-20200101T000000.000000Z.db.gz.age"
        self.service.files[old] = b"old"
        config = self.etc / "backup.json"
        settings = json.loads(config.read_text())
        del settings["rotate72h"]
        config.write_text(json.dumps(settings))
        self.ctm("backup")
        self.assertIn(old, self.service.files)
        self.assertEqual(len(self.service.files), 2)

    def test_partial_or_unsafe_listing_never_purges(self):
        old = "ctm-20200101T000000.000000Z.db.gz.age"
        self.service.files[old] = b"old"
        self.service.hide_latest = True
        self.ctm("backup")
        self.assertIn(old, self.service.files)
        self.service.hide_latest = False
        self.service.next_page = "https://example.invalid/another-drive"
        self.ctm("backup")
        self.assertIn(old, self.service.files)
        self.service.next_page = None
        self.service.changed = True
        self.ctm("backup")
        self.assertIn(old, self.service.files)
        self.assertEqual(len(self.service.messages), 1)
        self.assertIn("backup-retention", self.state()["alarms"])
        self.service.changed = False
        self.ctm("backup")
        self.assertNotIn(old, self.service.files)
        self.assertNotIn("backup-retention", self.state()["alarms"])

    def test_readback_mismatch_uploads_under_a_new_name(self):
        self.service.corrupted_uploads = 1
        old = "ctm-20200101T000000.000000Z.db.gz.age"
        self.service.files[old] = b"old"
        self.ctm("backup", fails=True)
        self.assertIn(old, self.service.files)
        self.assertNotIn("uploaded", self.state()["backup"])
        self.ctm("backup")
        self.assertEqual((len(self.service.files), self.waiting()), (3, []))
        self.assertIn("uploaded", self.state()["backup"])

    def test_restore(self):
        # A recreated SuperUser must not make a backup unusable.
        with closing(sqlite3.connect(self.database)) as db, db:
            db.execute("UPDATE AspNetUsers SET PasswordHash='public' WHERE Id='s'")
        self.ctm("backup")
        archive = self.root / "archive.age"
        archive.write_bytes(next(iter(self.service.files.values())))
        target = self.root / "restored.db"
        counts = json.loads(self.ctm("restore", str(archive), str(target), input=self.identity))
        self.assertEqual((counts["Registrations"], counts["Streets"]), (2, 1))
        with closing(database.connect(target)) as db:
            database.check(db)
        self.ctm("restore", str(archive), str(self.database), input=self.identity, fails=True)
        self.ctm("restore", str(archive), str(self.root / "other.db"), input="wrong", fails=True)
        self.assertFalse((self.root / "other.db").exists())


if __name__ == "__main__":
    unittest.main()
