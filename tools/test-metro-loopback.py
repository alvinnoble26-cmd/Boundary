#!/usr/bin/env python3
"""Run a local Development player as host plus guest, using Boot, PurrNet and Game."""
import argparse
import os
import json
import urllib.request
from pathlib import Path
import plistlib
import re
import socket
import subprocess
import tempfile
import time


def read_log(path):
    return path.read_text(errors="replace") if path.exists() else ""


def main():
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("app", type=Path)
    parser.add_argument("--overthrow", action="store_true", help="Verify Star Ball on the concentric map")
    parser.add_argument("--rejoin", action="store_true", help="Disconnect and rejoin a running Star Ball round")
    parser.add_argument("--queue-emulator", action="store_true", help="Pair the two players through local Auth and Firestore")
    parser.add_argument("--rendered", action="store_true", help="Verify ignition cameras and both visible result screens in windowed development players")
    args = parser.parse_args()
    if args.rendered and not args.overthrow:
        parser.error("--rendered requires --overthrow")
    if args.rejoin and not args.overthrow:
        parser.error("--rejoin requires --overthrow")
    info = plistlib.loads((args.app / "Contents/Info.plist").read_bytes())
    binary = args.app / "Contents/MacOS" / info["CFBundleExecutable"]
    folder = Path(tempfile.mkdtemp(prefix="metro-loopback-"))
    print(f"Player logs in {folder}", flush=True)
    with socket.socket(socket.AF_INET, socket.SOCK_DGRAM) as sock:
        sock.bind(("127.0.0.1", 0))
        port = sock.getsockname()[1]
    environment = {key: value for key, value in os.environ.items()
                   if not key.startswith(("ARBITRIUM_", "EDGEGAP_"))}
    allocation_url = None
    if args.queue_emulator:
        if not args.overthrow:
            parser.error("--queue-emulator requires --overthrow")
        environment.update(BOUNDARY_COLISEUM_EMULATOR="1", BOUNDARY_COLISEUM_QUEUE_URL="http://127.0.0.1:15001")
        url = "http://127.0.0.1:18080/v1/projects/demo-boundary-dyson/databases/(default)/documents/coliseumQueues/coliseum-dyson-1/servers"
        data = {"fields": {"protocol": {"stringValue": "coliseum-dyson-1"},
                           "clientVersion": {"stringValue": "1.17"}, "serverVersion": {"stringValue": "v22"},
                           "deadline": {"integerValue": str(int(time.time()*1000)+600000)},
                           "idleUntil": {"integerValue": str(int(time.time()*1000)+120000)},
                           "ready": {"booleanValue": True}, "host": {"stringValue": "127.0.0.1"},
                           "port": {"integerValue": str(port)}}}
        registration = urllib.request.Request(url, data=json.dumps(data).encode(),
                                              headers={"Content-Type":"application/json", "Authorization":"Bearer owner"})
        with urllib.request.urlopen(registration) as response:
            if response.status != 200:
                raise RuntimeError("Local allocation registration failed")
            allocation_url = "http://127.0.0.1:18080/v1/" + json.load(response)["name"]
    processes = {}
    checkpoint = folder / "both-peers-received-state"

    def launch(role):
        display = ["-overthrow-rendered", "-screen-fullscreen", "0", "-screen-width", "960", "-screen-height", "540"] if args.rendered else ["-batchmode", "-nographics"]
        return subprocess.Popen([str(binary), *display,
                                 "-logFile", str(folder / f"{role}.log"),
                                 "-overthrow-smoke" if args.overthrow else "-metro-smoke", role, str(port), str(checkpoint),
                                 *(["-overthrow-rejoin"] if args.rejoin else [])],
                                env=environment, stdout=subprocess.DEVNULL, stderr=subprocess.DEVNULL)

    try:
        processes["host"] = launch("host")
        deadline = time.monotonic() + 95
        successes = {}
        samples = {}
        while time.monotonic() < deadline:
            for role, process in list(processes.items()):
                log = read_log(folder / f"{role}.log")
                error = re.search(r"^(?:[\w.]+Exception:.*|UnityEngine\.Debug:LogError[^\n]*)", log, re.MULTILINE)
                if error:
                    raise RuntimeError(f"{role} logged a Unity error: {error.group()} (see {folder})")
                failure = re.search(r"\[Metro smoke\] FAIL[^\n]*", log)
                if failure:
                    raise RuntimeError(f"{role} {failure.group()}")
                details = r"epoch=\d+ carrier=-?\d+" if args.overthrow else r"epoch=\d+ hp=[\d.]+ chunks=\d+"
                sample = re.search(r"\[Metro smoke\] CHECK \w+ (" + details + ")", log)
                if sample:
                    samples[role] = sample.group(1)
                success = re.search(r"\[Metro smoke\] PASS [^\n]*epoch=(\d+)[^\n]*", log)
                if success and role not in successes:
                    if not args.overthrow and "airBrake=spent,rejected,refilled guestBars=2" not in success.group():
                        raise RuntimeError(f"{role} did not verify its guest air-brake cycle: {success.group()}")
                    print(success.group(), flush=True)
                    successes[role] = int(success.group(1))
                if process.poll() is not None and role not in successes:
                    raise RuntimeError(f"{role} exited {process.returncode} without reporting PASS: {folder}")
                if role == "host" and "guest" not in processes and "[Metro smoke] READY" in log:
                    processes["guest"] = launch("guest")
            if len(samples) == 2 and not checkpoint.exists():
                if samples["host"] != samples["guest"]:
                    raise RuntimeError(f"peers observed different replicated combat states: {samples}")
                checkpoint.touch()
                print("Both processes confirmed "+samples["host"], flush=True)
            if len(successes) == 2:
                if successes["host"] != successes["guest"]:
                    raise RuntimeError("peers have different server departure epochs")
                if args.overthrow:
                    print("PASS Both peers observed the same Star Ball carrier, round epoch, two scores and final result.", flush=True)
                    return
                print("PASS Both processes verified the departure epoch, ride, combat, and one guest air brake per Soul Bar.", flush=True)
                return
            time.sleep(0.25)
        raise RuntimeError(f"Timed out waiting for {set(['host','guest'])-set(successes)}; see {folder}")
    finally:
        for process in processes.values():
            if process.poll() is None:
                process.terminate()
        for process in processes.values():
            try:
                process.wait(timeout=4)
            except subprocess.TimeoutExpired:
                process.kill()
                process.wait()
        if allocation_url:
            release = urllib.request.Request(allocation_url, method="DELETE", headers={"Authorization": "Bearer owner"})
            with urllib.request.urlopen(release):
                pass


if __name__ == "__main__":
    main()
