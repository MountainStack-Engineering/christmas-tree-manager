import shutil
import unittest

from test_support import NEW_ID, OPS, Server, database, image, record, update


class UpdateTest(Server):
    def assert_unchanged(self, messages=0):
        self.assertEqual(self.state()["image"], self.old)
        self.assertEqual(self.world()["running"], self.old)
        self.assertTrue(self.is_open())
        self.assertEqual(len(self.service.messages), messages)

    def test_new_version(self):
        new = self.publish()
        self.ctm("update")
        state = self.state()
        self.assertEqual((state["image"], state["run"], state["commit"]), (new, NEW_ID, self.commits[1]))
        self.assertEqual(self.world()["running"], new)
        self.assertTrue(self.is_open())
        self.assertEqual((self.home / "current").resolve().name, self.commits[1])
        self.assertEqual(len(list((self.data / "snapshots").iterdir())), 1)
        self.assertEqual(self.service.messages, [])

    def test_nothing_new_foreign_or_older(self):
        new = self.commits[1]
        for runs in ([], [record(1000, new)], [record(999, new)], [record(NEW_ID, new, repository="someone/fork")],
                     [record(NEW_ID, new, branch="develop")]):
            self.service.runs = runs
            self.ctm("update")
            self.assert_unchanged()
        self.assertNotIn("pull", self.world()["calls"])

    def test_wrong_provenance_is_reported_once(self):
        self.publish(attested_commit=self.commits[0])
        self.ctm("update")
        self.ctm("update")
        self.assert_unchanged(messages=1)
        title, text = self.service.messages[0]
        self.assertTrue(title.startswith("ALARM · "))
        self.assertIn("Herkunft", text)

    def test_schema_change_is_refused(self):
        self.publish(migrations=(*database.MIGRATIONS, "20270101000000_New"))
        self.ctm("update")
        self.assert_unchanged(messages=1)
        self.assertIn("Datenbank", self.service.messages[0][1])

    def test_commit_without_infra_is_skipped(self):
        self.git("checkout", "-qb", "bare-commit", self.commits[1])
        self.addCleanup(self.git, "checkout", "-q", "main")
        self.git("rm", "-qr", "infra/ops")
        self.git("commit", "-qm", "without infra")
        commit = self.git("rev-parse", "HEAD")
        # The server fetches from the shared origin, so main moves there for this test.
        self.git("branch", "-f", "main", commit)
        self.addCleanup(self.git, "branch", "-f", "main", self.commits[1])
        self.publish(commit=commit)
        self.ctm("update")
        self.assert_unchanged()

    def test_failed_start_returns_to_the_previous_version(self):
        for behaviour in ("faillog", "restart", "down"):
            with self.subTest(behaviour):
                run_id = self.state().get("rejected", [NEW_ID])[0] + 1
                self.set_world("behaviour", self.publish(run_id), behaviour)
                self.service.messages.clear()
                self.ctm("update")
                self.assert_unchanged(messages=1)
                self.assertIn("läuft wieder", self.service.messages[0][1])
        self.ctm("update")
        self.assert_unchanged(messages=1)

    def test_both_versions_fail(self):
        self.set_world("behaviour", self.publish(), "down")
        self.set_world("behaviour", self.old, "down")
        self.ctm("update")
        self.ctm("update")
        self.assertFalse(self.is_open())
        self.assertEqual(len(self.service.messages), 1)
        self.assertIn("geschlossen", self.service.messages[0][1])
        self.set_world("behaviour", self.old, "ok")
        self.ctm("update")
        self.assert_unchanged(messages=1)

    def test_interrupted_switch_settles(self):
        (self.data / "gate/open").unlink()
        self.set_world("behaviour", self.old, "ok")
        self.ctm("update")
        self.assert_unchanged()
        self.assertIn("up", self.world()["calls"][1:])

    def test_pause(self):
        self.publish()
        (self.data / "pause").touch()
        self.age_state(48, "checked")
        self.ctm("update")
        self.assert_unchanged()
        self.assertNotIn("pull", self.world()["calls"])

    def test_github_unreachable_for_six_hours(self):
        self.service.github_down = True
        self.ctm("update")
        self.assert_unchanged()
        self.age_state(7, "checked")
        self.service.teams_down = True
        self.ctm("update")
        self.assertEqual(len(self.state()["outbox"]), 1)
        self.service.teams_down = False
        self.ctm("update")
        self.ctm("update")
        self.assert_unchanged(messages=1)

    def test_crash_alarm_once_until_the_next_good_run(self):
        self.ctm("alarm", "update")
        self.ctm("alarm", "update")
        self.assertEqual(len(self.service.messages), 1)
        self.ctm("update")
        self.ctm("alarm", "update")
        self.assertEqual(len(self.service.messages), 2)


class SwitchesTest(Server):
    def test_install_stays_closed_until_open(self):
        release = self.home / "releases" / self.commits[0]
        shutil.copytree(OPS, release / "infra/ops", ignore=shutil.ignore_patterns("__pycache__"))
        (self.data / "state.json").unlink()
        first = image("c")
        self.set_world("images", first, {
            "Os": "linux", "Architecture": "amd64",
            "Config": {"User": "1654", "Labels": {update.LABEL: ",".join(database.MIGRATIONS)}}})
        args = ["install", "--image", first, "--run", "1000", "--attempt", "1", "--commit", self.commits[0]]
        self.ctm(*args, script=release / "infra/ops/ctm.py")
        self.assertFalse(self.is_open())
        self.ctm("update")
        self.assertFalse(self.is_open())
        self.assertEqual((self.home / "current").resolve(), release.resolve())
        self.ctm("open")
        self.assertTrue(self.is_open())
        self.assertFalse((self.data / "pause").exists())
        self.assertIn("gate: open", self.ctm("status"))
        self.ctm("close")
        self.assertFalse(self.is_open())
        self.assertIn("updates: paused", self.ctm("status"))

    def test_install_refuses_without_database(self):
        release = self.home / "releases" / self.commits[0]
        shutil.copytree(OPS, release / "infra/ops", ignore=shutil.ignore_patterns("__pycache__"))
        self.database.unlink()
        args = ["install", "--image", image("c"), "--run", "1", "--attempt", "1", "--commit", self.commits[0]]
        self.ctm(*args, script=release / "infra/ops/ctm.py", fails=True)
        self.assertNotIn("pull", self.world()["calls"])


if __name__ == "__main__":
    unittest.main()
