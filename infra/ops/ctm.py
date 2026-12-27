"""Command line of the CTM season server."""
import argparse
import os
from pathlib import Path
import sys

# `python3 -I` does not add the script's directory by itself.
sys.path.insert(0, str(Path(__file__).resolve().parent))

from common import DATA, HOME, ROOT, alarm, clear, flush, load_state, locked, save_state


def status(state):
    backup = state.get("backup", {}).get("uploaded", "none")
    print("version: " + (f"{state['commit'][:7]} (run {state['run']}.{state['attempt']})"
                         if "image" in state else "not installed"))
    print("gate: " + ("open" if (DATA / "gate" / "open").is_file() else "closed"))
    print("updates: " + ("paused" if (DATA / "pause").exists() else "automatic"))
    print("last verified backup: " + backup)


def parse(argv):
    parser = argparse.ArgumentParser(prog="ctm")
    commands = parser.add_subparsers(dest="command", required=True)
    commands.add_parser("update")
    setup = commands.add_parser("install")
    setup.add_argument("--image", required=True)
    setup.add_argument("--run", type=int, required=True)
    setup.add_argument("--attempt", type=int, required=True)
    setup.add_argument("--commit", required=True)
    setup.add_argument("--migrate", action="store_true", help="the image changes the database schema")
    taking = commands.add_parser("takeover", help="make a prepared spare the CTM server")
    taking.add_argument("database", type=Path)
    taking.add_argument("token", type=Path)
    for name in ("backup", "open", "close", "status"):
        commands.add_parser(name)
    restoring = commands.add_parser("restore")
    restoring.add_argument("archive", type=Path)
    restoring.add_argument("target", type=Path)
    commands.add_parser("alarm").add_argument("unit", choices=["update", "backup"])
    return parser.parse_args(argv)


def execute(args, state):
    # Imported late so that the crash alarm still works when one of these modules is broken.
    if args.command == "alarm":
        if args.unit == "backup" and "backup-stale" in state["alarms"]:
            return  # The failed upload already queued a more specific alert.
        alarm(state, "crash-" + args.unit, "CTM-" + ("Update" if args.unit == "update" else "Sicherung")
              + " abgebrochen", "Der automatische Lauf ist mit einem Fehler abgebrochen. "
              "Bitte auf dem Server nachsehen.")
    elif args.command == "backup":
        import backup
        backup.backup(state)
        clear(state, "crash-backup")
    else:
        import update
        if args.command == "update":
            update.update(state)
            clear(state, "crash-update")
        elif args.command == "install":
            build = {"run": args.run, "attempt": args.attempt, "commit": args.commit}
            update.install(state, ROOT, args.image, build, args.migrate)
        elif args.command == "takeover":
            try:
                update.takeover(state, args.database, args.token)
            except update.Rejected as reason:
                # Our own texts without private values: the person has to see why it stopped.
                print(reason, file=sys.stderr)
                raise
        elif args.command == "close":
            (DATA / "pause").touch()
            update.close_gate(state)
        else:
            update.gate(False)
            update.start(HOME / "releases" / state["commit"], state["image"])
            update.gate(True)
            (DATA / "pause").unlink(missing_ok=True)
            clear(state, "closed")
            # If it still does not answer, that is worth a new message.
            clear(state, "down")


def main(argv=None):
    args = parse(argv)
    # The containers run as another user and have to read the exported release.
    os.umask(0o022)
    if args.command == "status":
        status(load_state())
    elif args.command == "restore":
        import backup
        backup.restore(args.archive, args.target)
    else:
        with locked():
            state = load_state()
            try:
                execute(args, state)
            finally:
                save_state(state)
                flush(state)


if __name__ == "__main__":
    try:
        main()
    except Exception as error:
        # Messages of errors can carry private values; the type is enough to look further.
        print(f"ctm failed ({type(error).__name__})", file=sys.stderr)
        sys.exit(1)
