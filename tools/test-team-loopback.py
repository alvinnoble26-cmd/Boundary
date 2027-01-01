#!/usr/bin/env python3
"""Run one Unity development server and one to four UDP clients on loopback."""
import argparse
import heapq
import os
import plistlib
import random
import re
import secrets
import select
import signal
import socket
import subprocess
import tempfile
import threading
import time
from pathlib import Path


def relay(udp, port, profile, stop):
    """One local UDP endpoint per seat. Delay both directions independently."""
    server = ("127.0.0.1", port)
    rng = random.Random(177)
    pending = []
    client = None
    while not stop.is_set():
        now = time.monotonic()
        while pending and pending[0][0] <= now:
            _, packet, destination = heapq.heappop(pending)
            udp.sendto(packet, destination)
        timeout = min(.05, pending[0][0] - now) if pending else .05
        if not select.select([udp], [], [], timeout)[0]:
            continue
        packet, sender = udp.recvfrom(65535)
        if sender != server:
            if client and client != sender and profile.recovery != "reconnect":
                continue
            client = sender
        if not client or rng.random() < profile.loss:
            continue
        delay = profile.delay_ms + rng.uniform(-profile.jitter_ms, profile.jitter_ms)
        heapq.heappush(pending, (time.monotonic() + delay / 1000, packet, client if sender == server else server))


def run(app, size, depart, rejoin=False, humans=None, rendered=False, rift=False, response=None):
    executable = plistlib.loads((app / "Contents/Info.plist").read_bytes())["CFBundleExecutable"]
    binary = app / "Contents/MacOS" / executable
    folder = Path(tempfile.mkdtemp(prefix="boundary-team-"))
    humans = humans or size
    print(f"Testing {size // 2}v{size // 2}, humans={humans}, departure={depart}, reconnect={rejoin}, logs {folder}", flush=True)
    with socket.socket(socket.AF_INET, socket.SOCK_DGRAM) as udp:
        udp.bind(("127.0.0.1", 0))
        port = udp.getsockname()[1]
    roles = ["1", "-1", "2", "-2"][:humans]
    seats = [secrets.token_hex(24) for _ in roles] + ["cpu"] * (size - humans)
    processes = {}
    relays = []
    stop = threading.Event()
    results = set()
    suspended = False
    resume_at = None
    fragments = {}
    fracture = os.environ.get("BOUNDARY_TEST_FRACTURE") == "1"
    epochs = set()

    def launch(role):
        endpoint = port
        checkpoint = "ready-"
        env = {k: v for k, v in os.environ.items()
               if not k.startswith(("EDGEGAP_", "ARBITRIUM_", "BOUNDARY_", "ASCENT_"))}
        env.update(BOUNDARY_TEST_ROLE=role, BOUNDARY_TEST_SIZE=str(size), BOUNDARY_TEST_LEAVE=str(int(depart)))
        env["BOUNDARY_TEST_HUMANS"] = str(humans)
        if fracture:
            env["BOUNDARY_TEST_FRACTURE"] = "1"
        if rift:
            env["BOUNDARY_TEST_RIFT"] = "1"
        if role == "server":
            if rift:
                env["BOUNDARY_MODE"] = "rift"
            env["BOUNDARY_SEATS"] = ",".join(seats)
            # Only the local server gets cosmetic fixtures. Never forward hosted
            # settlement credentials into this disposable match.
            for key in ("BOUNDARY_SKINS", "ASCENT_LOOKS"):
                if key in os.environ:
                    env[key] = os.environ[key]
        else:
            env["BOUNDARY_TEST_SEAT"] = seats[roles.index(role)]
        if response:
            if role == "server":
                # Keep the dedicated server waiting for its own checkpoint while
                # the rendered clients exercise the hosted-match code path.
                checkpoint = "server-"
                if humans == 1:
                    env.update(BOUNDARY_CPU_NAME="17", BOUNDARY_CPU_TROPHIES="50000")
            else:
                env.update(BOUNDARY_TEST_HOST="127.0.0.1", BOUNDARY_TEST_DASH="1", BOUNDARY_TEST_RESPONSE="1")
                if response.recovery:
                    env["BOUNDARY_TEST_RECOVERY"] = response.recovery
                udp = socket.socket(socket.AF_INET, socket.SOCK_DGRAM)
                udp.bind(("127.0.0.1", 0))
                endpoint = udp.getsockname()[1]
                worker = threading.Thread(target=relay, args=(udp, port, response, stop), daemon=True)
                worker.start()
                relays.append((udp, worker))
        graphics = (["-overthrow-rendered", "-screen-fullscreen", "0", "-screen-width", "1140", "-screen-height", "640"]
                    if rendered and role != "server" else ["-batchmode", "-nographics"])
        processes[role] = subprocess.Popen([
            str(binary), *graphics, "-logFile", str(folder / f"{role}.log"),
            "-overthrow-smoke", "host" if role == "server" else "guest", str(endpoint), str(folder / checkpoint),
            *(["-overthrow-rejoin"] if rejoin else [])],
            stdout=subprocess.DEVNULL, stderr=subprocess.DEVNULL, env=env)

    try:
        launch("server")
        deadline = time.monotonic() + (230 if rift else 100)
        while time.monotonic() < deadline:
            # Suspend the entire process, including PurrNet. Calling Unity's pause
            # callback alone still drains packets and cannot reproduce iOS sleep.
            if (response and response.recovery in ("resume", "timeout") and not suspended
                    and (folder / "ready-.suspended").exists()):
                suspended = True
                processes["1"].send_signal(signal.SIGSTOP)
                resume_at = time.monotonic() + (2.5 if response.recovery == "resume" else 10.5)
            if resume_at and time.monotonic() >= resume_at:
                processes["1"].send_signal(signal.SIGCONT)
                resume_at = None
            for role, process in list(processes.items()):
                path = folder / f"{role}.log"
                log = path.read_text(errors="replace") if path.exists() else ""
                error = re.search(r"^(?:[\w.]+Exception:.*|UnityEngine\.Debug:LogError.*|\[Metro smoke\] FAIL.*)", log, re.M)
                if error:
                    raise RuntimeError(f"{role} {error.group()} ({folder})")
                if role == "server" and len(processes) == 1 and "[Metro smoke] READY" in log:
                    for client in roles:
                        launch(client)
                        time.sleep(.35)
                epoch = re.search(r"\[Metro smoke\] ROSTER .*epoch=(\d+)", log)
                if epoch:
                    epochs.add(epoch.group(1))
                success = re.search(r"\[Metro smoke\] PASS .*", log)
                if success and role not in results:
                    if response and role == "1" and response.recovery not in ("exit", "timeout"):
                        for probe in ("RESPONSE", "LOOK", "DASH"):
                            line = re.search(r"^\[Metro smoke\] " + probe + r" .*", log, re.M)
                            if not line:
                                raise RuntimeError(f"Missing {probe} probe ({folder})")
                            print(line.group(), flush=True)
                    if fracture:
                        fragments[role] = sorted(re.findall(r"^\[Metro smoke\] FRAGMENT (.*)", log, re.M))
                    print(success.group(), flush=True)
                    results.add(role)
                if process.poll() is not None and role not in results:
                    raise RuntimeError(f"{role} exited early ({folder})")
            if response and results == set(roles):
                if len(epochs) != 1:
                    raise RuntimeError(f"Mismatched round epochs {epochs}")
                return
            if len(results) == humans + 1:
                if rendered and not rift and not depart and "ASCENT_LOOKS" in os.environ:
                    looks = os.environ["ASCENT_LOOKS"].split(",")
                    if len(looks) != size or any(looks[humans:]):
                        raise ValueError("Supply one cosmetic per seat and empty CPU slots")
                    expected = dict(zip(["1", "-1", "2", "-2"], looks))
                    for role in roles:
                        output = (folder / f"{role}.log").read_text(errors="replace")
                        observed = dict(re.findall(r"^\[Metro smoke\] LOOK seat=(-?\d+) item=([\w-]*)", output, re.M))
                        if observed != expected:
                            raise RuntimeError(f"Cosmetic mismatch for {role}: {observed}, expected {expected} ({folder})")
                    print(f"PASS {humans} clients agree on all {size} cosmetic slots", flush=True)
                if fracture:
                    reference = fragments["server"]
                    if len(reference) < 2 or any(rows != reference for rows in fragments.values()):
                        raise RuntimeError(f"Different replicated fragments {fragments}")
                    print(f"PASS {len(reference)} identical fragment seeds, dimensions and velocities across {humans} clients")
                if len(epochs) != 1:
                    raise RuntimeError(f"Mismatched round epochs {epochs}")
                return
            time.sleep(.25)
        raise TimeoutError(f"Missing results from {set(processes) - results} ({folder})")
    finally:
        if resume_at and processes["1"].poll() is None:
            processes["1"].send_signal(signal.SIGCONT)
        stop.set()
        for udp, worker in relays:
            worker.join()
            udp.close()
        for process in processes.values():
            if process.poll() is None:
                process.terminate()
        for process in processes.values():
            try:
                process.wait(timeout=5)
            except subprocess.TimeoutExpired:
                process.kill()
                process.wait()


if __name__ == "__main__":
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("app",type=Path)
    parser.add_argument("--rejoin-only", action="store_true")
    parser.add_argument("--size", type=int, choices=(2,4))
    parser.add_argument("--humans", type=int, choices=(1,2,3,4), help="Run one 2v2 with the remaining seats filled by CPUs")
    parser.add_argument("--rendered", action="store_true", help="Show client windows and verify the victory cameras")
    parser.add_argument("--rift", action="store_true", help="Play a full Rift Rings round, including a 10-10 tie")
    parser.add_argument("--response", action="store_true", help="Measure rendered 1v1 input under delay. Use --humans 1 for a 50k opponent")
    parser.add_argument("--recovery", choices=("resume", "reconnect", "timeout", "exit"),
                        help="Exercise mobile pause, UDP loss or forfeit in the two-client response test")
    parser.add_argument("--delay-ms", type=float, default=60, help="One-way delay for --response")
    parser.add_argument("--jitter-ms", type=float, default=12)
    parser.add_argument("--loss", type=float, default=.01, help="Fraction of packets dropped")
    args = parser.parse_args()
    if args.recovery and (not args.response or args.humans == 1):
        parser.error("--recovery needs --response and two human clients")
    if args.response:
        if args.rejoin_only or args.rift or args.size == 4 or (args.humans or 2) > 2:
            parser.error("--response requires a standard 1v1")
        if not (0 <= args.jitter_ms <= args.delay_ms < 1000 and 0 <= args.loss < 1):
            parser.error("Check delay, jitter and loss")
        run(args.app, 2, False, humans=args.humans, rendered=True, response=args)
        raise SystemExit
    if args.rift:
        if args.humans and args.humans > (args.size or 4):
            parser.error("more humans than seats")
        if args.rejoin_only and (args.size == 2 or (args.humans or 4) < 3):
            parser.error("Rift reconnect needs a 2v2 with a human in seat 2")
        run(args.app, args.size or 4, False, args.rejoin_only, args.humans, args.rendered, rift=True)
        raise SystemExit
    if args.humans:
        run(args.app, 4, False, humans=args.humans, rendered=args.rendered)
        raise SystemExit
    if not args.rejoin_only and args.size != 4:
        run(args.app, 2, False, rendered=args.rendered)
    if not args.rejoin_only and args.size != 2:
        run(args.app, 4, False, rendered=args.rendered)
        run(args.app, 4, True, rendered=args.rendered)
        for humans in (1,2,3):
            run(args.app, 4, False, humans=humans, rendered=args.rendered)
    if args.size != 2:
        run(args.app, 4, True, True, rendered=args.rendered)
