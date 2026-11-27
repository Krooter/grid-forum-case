#!/usr/bin/env python3
"""The checks before a task is called done (CLAUDE.md): validate, the forum client, build, unit and service tests.

  checks.py            validate + client + build + tests (the service tests need Docker running; the client needs Node 24)
  checks.py --e2e      also the end-to-end tests, against a running `docker compose up`

Stops at the first check that fails and prints a one-line summary of each.
"""
import os
import subprocess
import sys
import time
from pathlib import Path

ROOT = Path(__file__).resolve().parents[1]
CLIENT = ROOT / "src" / "Clients" / "ForumWeb"
NPM = "npm.cmd" if os.name == "nt" else "npm"


def client_commands():
    """The forum client (spec/06, D-25): install when needed, its tests, and its build into the gateway's
    wwwroot, before the .NET build so the gateway and its tests see the real page."""
    modules = CLIENT / "node_modules"
    lock = CLIENT / "package-lock.json"
    install = not modules.exists() or modules.stat().st_mtime < lock.stat().st_mtime
    return ([[NPM, "ci", "--no-audit", "--no-fund"]] if install else []) + [[NPM, "test"], [NPM, "run", "build"]]


def run(name, commands, env=None, cwd=ROOT):
    """Runs one command, or a list of them in order, stopping at the first that fails."""
    started = time.time()
    ok = True
    for command in commands if isinstance(commands[0], list) else [commands]:
        print(f"\n── {name}: {' '.join(command)}", flush=True)
        try:
            ok = subprocess.run(command, cwd=cwd, env={**os.environ, **(env or {})}).returncode == 0
        except FileNotFoundError:
            print(f"{command[0]} not found", flush=True)
            ok = False
        if not ok:
            break
    return name, ok, time.time() - started


def main():
    e2e = "--e2e" in sys.argv
    steps = [
        ("validate", [sys.executable, "tool/validate.py"], None),
        ("client", client_commands(), None),
        ("build", ["dotnet", "build", "Forum.slnx", "--nologo", "-v", "q"], None),
        ("test", ["dotnet", "test", "Forum.slnx", "--no-build", "--nologo", "-v", "q"], {"FORUM_E2E": "1" if e2e else "0"}),
    ]
    results = []
    for name, command, env in steps:
        results.append(run(name, command, env, cwd=CLIENT if name == "client" else ROOT))
        if not results[-1][1]:
            break
    print("\n── summary")
    for name, ok, seconds in results:
        print(f"{'pass' if ok else 'FAIL'}  {name}  ({seconds:.0f}s)")
    skipped = [name for name, _, _ in steps][len(results):]
    for name in skipped:
        print(f"skip  {name}")
    if not e2e:
        print("note  end-to-end tests not run (use --e2e with the Compose stack up)")
    return 0 if all(ok for _, ok, _ in results) and not skipped else 1


if __name__ == "__main__":
    sys.exit(main())
