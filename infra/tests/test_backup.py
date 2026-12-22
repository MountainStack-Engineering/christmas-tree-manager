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

    def change(self):
        with closing(sqlite3.connect(self.database)) as db, db:
            db.execute("INSERT INTO Streets VALUES (NULL, 1)")

    def waiting(self):
        return list((self.data / "outgoing").glob("*.age"))

    def test_unchanged_changed_and_daily(self):
        self.ctm("backup")
        self.ctm("backup")
        self.assertEqual(len(self.service.files), 1)
        self.change()
        self.ctm("backup")
        self.assertEqual(len(self.service.files), 2)
        self.age_state(24, "backup", "uploaded")
        self.ctm("backup")
        self.assertEqual(len(self.service.files), 3)
        self.ctm("backup", "--now")
        self.assertEqual(len(self.service.files), 4)
        self.assertEqual(self.waiting(), [])
        self.assertEqual(self.service.messages, [])
        self.assertTrue(all(name.endswith(".db.gz.age") for name in self.service.files))

    def test_broken_upload_is_retried_and_missing_backup_reported_once(self):
        self.service.broken_uploads = 3
        self.ctm("backup")
        self.ctm("backup")
        self.assertEqual((len(self.waiting()), self.service.messages), (1, []))
        self.age_state(27, "backup", "since")
        self.ctm("backup")
        self.assertEqual(len(self.service.messages), 1)
        self.ctm("backup")
        self.assertEqual((len(self.service.files), self.waiting()), (1, []))
        self.assertEqual(len(self.service.messages), 1)

    def test_readback_mismatch_uploads_under_a_new_name(self):
        self.service.corrupted_uploads = 1
        self.ctm("backup")
        self.assertNotIn("uploaded", self.state()["backup"])
        self.ctm("backup")
        self.assertEqual((len(self.service.files), self.waiting()), (2, []))
        self.assertIn("uploaded", self.state()["backup"])

    def test_restore(self):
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
