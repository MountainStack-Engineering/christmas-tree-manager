from contextlib import closing
import json
import os
import shutil
import sqlite3
import subprocess
import sys
import unittest

from test_support import NEW_ID, OPS, Server, database, image, record, update

# Two servers report to the same place, so every title ends with the server's name.
DOWN = "ALARM · CTM antwortet nicht · " + os.uname().nodename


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

    def test_newest_successful_build_despite_an_outdated_filtered_list(self):
        new = self.publish()
        self.service.outdated_runs = [record(1000, self.commits[0])]
        self.service.runs += [record(NEW_ID + 1, self.commits[1]) | {"conclusion": "failure"},
                              record(NEW_ID + 2, self.commits[1]) | {"conclusion": None}]
        self.ctm("update")
        self.assertEqual((self.state()["image"], self.state()["run"]), (new, NEW_ID))

    def test_prepared_spare_does_nothing(self):
        shutil.rmtree(self.data)
        self.publish()
        before = self.world()["calls"]
        self.ctm("update")
        self.ctm("backup")
        self.assertEqual(self.world()["calls"], before)
        self.assertEqual((self.service.messages, self.service.files), ([], {}))
        self.assertEqual(sorted(p.name for p in self.data.iterdir()), ["lock", "state.json"])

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
        # The old version was already down while open, then the update failed; nothing repeats.
        self.assertEqual(len(self.service.messages), 2, self.service.messages)
        self.assertIn("geschlossen", self.service.messages[1][1])
        self.set_world("behaviour", self.old, "ok")
        self.ctm("update")
        self.assert_unchanged(messages=2)

    def test_interrupted_switch_settles(self):
        (self.data / "gate/open").unlink()
        self.set_world("behaviour", self.old, "ok")
        self.ctm("update")
        self.assert_unchanged()
        self.assertIn("up", self.world()["calls"][1:])

    def sql(self, statement):
        with closing(sqlite3.connect(self.database)) as db, db:
            return db.execute(statement).fetchall()

    def test_changed_accounts_do_not_block_update_or_way_back(self):
        self.sql("DELETE FROM AspNetUserRoles")
        self.sql("UPDATE AspNetUsers SET PasswordHash=NULL WHERE Id='a'")
        new = self.publish()
        self.ctm("update")
        self.assertEqual((self.state()["image"], self.is_open()), (new, True))
        self.set_world("behaviour", self.publish(NEW_ID + 1, character="d"), "down")
        self.ctm("update")
        self.assertTrue(self.is_open())
        self.assertIn("läuft wieder", self.service.messages[0][1])

    def test_recreated_or_deleted_superuser_is_disabled(self):
        for count, change in enumerate(("UPDATE AspNetUsers SET PasswordHash='public', EmailConfirmed=1 "
                                        "WHERE Id='s'", "DELETE FROM AspNetUsers WHERE Id='s'"), 1):
            self.sql(change)
            self.ctm("update")
            self.ctm("update")
            with closing(database.connect(self.database)) as db:
                self.assertTrue(database.builtin_disabled(db))
            self.assert_unchanged(messages=count)
        self.assertIn("SuperUser", self.service.messages[0][0])

    def test_open_ctm_that_stops_answering_is_reported_until_it_answers(self):
        (self.data / "pause").touch()
        for broken, name in ((self.old, "app"), ("tunnel", "tunnel")):
            with self.subTest(name):
                self.service.messages.clear()
                self.set_world("behaviour", broken, "down")
                self.ctm("update")
                self.ctm("update")
                self.assertEqual([m[0] for m in self.service.messages], [DOWN])
                self.assertTrue(self.is_open())
                self.set_world("behaviour", broken, "ok")
                self.ctm("update")
                self.assertNotIn("down", self.state()["alarms"])

    def test_outage_that_survives_open_is_reported_again(self):
        self.set_world("behaviour", "tunnel", "down")
        for command in ("update", "open", "update"):
            self.ctm(command)
        self.assertEqual([m[0] for m in self.service.messages], [DOWN] * 2)

    def test_closed_by_hand_leaves_the_database_alone(self):
        self.ctm("close")
        self.database.unlink()
        self.ctm("update")
        self.assertEqual(self.service.messages, [])

    def test_tunnel_outage_does_not_undo_a_version(self):
        self.set_world("behaviour", "tunnel", "down")
        new = self.publish()
        self.ctm("update")
        self.assertEqual((self.state()["image"], self.is_open()), (new, True))

    def test_close_cuts_open_connections(self):
        self.ctm("close")
        self.assertFalse(self.is_open())
        self.assertIn("restart", self.world()["calls"])

    def test_tools_do_not_read_the_callers_input(self):
        script = "import sys, common; common.run('cat'); print(sys.stdin.read())"
        result = subprocess.run([sys.executable, "-c", script], cwd=self.ops, input="rest of the script",
                                capture_output=True, text=True, check=True)
        self.assertEqual(result.stdout.strip(), "rest of the script")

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

    def test_install_requires_the_administration_account(self):
        release = self.home / "releases" / self.commits[0]
        shutil.copytree(OPS, release / "infra/ops", ignore=shutil.ignore_patterns("__pycache__"))
        with closing(sqlite3.connect(self.database)) as db, db:
            db.execute("DELETE FROM AspNetUserRoles")
            db.execute("DELETE FROM AspNetRoleClaims")
        args = ["install", "--image", image("c"), "--run", "1", "--attempt", "1", "--commit", self.commits[0]]
        self.ctm(*args, script=release / "infra/ops/ctm.py", fails=True)
        self.assertNotIn("up", self.world()["calls"][1:])

    def test_install_with_stored_rights_ignores_the_first_account(self):
        release = self.home / "releases" / self.commits[0]
        shutil.copytree(OPS, release / "infra/ops", ignore=shutil.ignore_patterns("__pycache__"))
        (self.data / "state.json").unlink()
        (self.etc / "app.env").write_text("")
        with closing(sqlite3.connect(self.database)) as db, db:
            db.execute("DELETE FROM AspNetUserRoles")
        first = self.publish()
        args = ["install", "--image", first, "--run", "1000", "--attempt", "1", "--commit", self.commits[0]]
        self.ctm(*args, script=release / "infra/ops/ctm.py")
        self.assertEqual(self.state()["image"], first)

    def test_install_refuses_without_database(self):
        release = self.home / "releases" / self.commits[0]
        shutil.copytree(OPS, release / "infra/ops", ignore=shutil.ignore_patterns("__pycache__"))
        self.database.unlink()
        args = ["install", "--image", image("c"), "--run", "1", "--attempt", "1", "--commit", self.commits[0]]
        self.ctm(*args, script=release / "infra/ops/ctm.py", fails=True)
        self.assertNotIn("pull", self.world()["calls"])


class TakeoverTest(Server):
    """A prepared spare: no version, no data, an empty app.env and the files of the person."""

    def setUp(self):
        super().setUp()
        self.backup, self.token = self.root / "restored.db", self.root / "token"
        self.database.rename(self.backup)
        self.token.write_text("invented-token")
        (self.data / "state.json").unlink()
        (self.data / "gate/open").unlink()
        (self.etc / "app.env").write_text("")
        (self.etc / "tunnel").mkdir()
        world = self.world()
        world.update(running="", calls=[])
        self.world_file.write_text(json.dumps(world))

    def takeover(self, **kwargs):
        self.ctm("takeover", str(self.backup), str(self.token), **kwargs)

    def assert_closed_without_version(self):
        self.assertNotIn("image", self.state())
        self.assertFalse(self.is_open())
        self.assertTrue((self.data / "pause").exists())

    def test_takeover_stays_closed_until_open(self):
        new = self.publish()
        self.takeover()
        self.assertEqual((self.state()["image"], self.state()["run"]), (new, NEW_ID))
        self.assertEqual((self.home / "current").resolve().name, self.commits[1])
        self.assertFalse(self.is_open())
        self.assertTrue((self.data / "pause").exists())
        self.assertEqual((self.etc / "tunnel/token").read_text(), "invented-token")
        self.assertEqual([p.stat().st_mode & 0o777 for p in (self.database, self.etc / "tunnel/token")],
                         [0o600, 0o400])
        self.ctm("open")
        self.assertTrue(self.is_open())

    def test_second_run_after_a_failed_start(self):
        new = self.publish()
        self.set_world("behaviour", new, "down")
        self.takeover(fails=True)
        self.assert_closed_without_version()
        journal = self.database.with_name(database.NAME + "-journal")
        journal.write_text("left over")
        self.set_world("behaviour", new, "ok")
        self.takeover()
        self.assertEqual(self.state()["image"], new)
        self.assertIn("rm", self.world()["calls"])
        self.assertFalse(journal.exists())

    def test_wrong_provenance_names_the_reason(self):
        self.publish(attested_commit=self.commits[0])
        self.takeover(fails=True)
        self.assertIn("Herkunft", self.stderr)
        self.assert_closed_without_version()
        self.assertNotIn("up", self.world()["calls"])

    def test_refused_where_a_version_is_installed(self):
        self.publish()
        self.database.write_text("live data")
        (self.etc / "tunnel/token").write_text("live token")
        self.save({"run": 1000, "attempt": 1, "commit": self.commits[0], "image": self.old})
        self.takeover(fails=True)
        self.assertIn("schon eine Version", self.stderr)
        self.assertEqual(self.database.read_text(), "live data")
        self.assertEqual((self.etc / "tunnel/token").read_text(), "live token")
        self.assertEqual(self.world()["calls"], [])
        self.assertFalse((self.data / "pause").exists())


if __name__ == "__main__":
    unittest.main()
