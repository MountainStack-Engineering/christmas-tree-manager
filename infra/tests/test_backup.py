from contextlib import closing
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
            "drive": "invented-drive", "folder": "invented-folder", "recipient": self.recipient}))

    def waiting(self):
        return list((self.data / "outgoing").glob("*.age"))

    def test_every_run_uploads_a_new_copy(self):
        self.ctm("backup")
        self.ctm("backup")
        self.assertEqual((len(self.service.files), self.waiting()), (2, []))
        self.assertEqual(self.service.messages, [])
        self.assertTrue(all(name.endswith(".db.gz.age") for name in self.service.files))

    def test_failed_uploads_are_kept_and_reported_after_three_hours(self):
        self.service.broken_uploads = 3
        self.ctm("backup")
        self.ctm("backup")
        self.assertEqual((len(self.waiting()), self.service.messages), (2, []))
        self.age_state(4, "backup", "since")
        self.ctm("backup")
        self.assertEqual(len(self.service.messages), 1)
        self.ctm("backup")
        self.assertEqual((len(self.service.files), self.waiting()), (4, []))
        self.assertEqual(len(self.service.messages), 1)

    def test_readback_mismatch_uploads_under_a_new_name(self):
        self.service.corrupted_uploads = 1
        self.ctm("backup")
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
