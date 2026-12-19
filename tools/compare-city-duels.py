#!/usr/bin/env python3
"""Compare matching graphical Unity CPU Practice series. No simulation takes place here."""
import argparse
from collections import defaultdict
import json
from pathlib import Path

def load(path):
    series = json.loads(path.read_text())
    rows = series["rounds"]
    if (not series.get("complete") or len(rows) != series["expectedTrials"] or
            not rows or series["graphics"] == "Null"):
        raise ValueError(f"{path}: expected a complete graphical series")
    return series, rows

def trial_key(row):
    return row["seed"], row["route"], row["playerKit"], row["enemyKit"]

def totals(rows):
    seconds = sum(r["seconds"] for r in rows)
    hits = sum(r["playerHits"] + r["enemyHits"] for r in rows)
    damage = sum(r["playerDamage"] + r["enemyDamage"] for r in rows)
    visible = sum(r["lineOfSightSeconds"] for r in rows)
    close = sum(r["closeRangeSeconds"] for r in rows)
    confirmed = sum(a["casts"] for r in rows for a in r["abilities"])
    blocked = sum(a["offensiveCastsFromCover"] for r in rows for a in r["abilities"])
    falls = sum(r["playerFalls"] + r["enemyFalls"] for r in rows)
    return [seconds, confirmed, hits, damage / seconds, 100*visible/seconds, 100*close/seconds, blocked, falls]

def report(old, new):
    base, a = load(old)
    candidate, b = load(new)
    if base["version"] != candidate["version"] or list(map(trial_key, a)) != list(map(trial_key, b)):
        raise ValueError("Series version, seeds, routes, order or loadouts differ.")
    print("| Metric | Baseline | Candidate |\n|---|---:|---:|")
    labels = ["Simulated duel seconds", "Accepted casts", "Opponent damage ticks", "Opponent damage / second",
              "Clear sightline %", "Within 18 m %", "Offensive casts with occluded target", "Falls below −18 m"]
    for label, prev, now in zip(labels, totals(a), totals(b)):
        print(f"| {label} | {prev:.2f} | {now:.2f} |")
    print("\n| Seed / opening | Build | Winner | Duration | First damage | Player/CPU damage | Outcome |")
    print("|---|---|---|---:|---:|---:|---|")
    for first, second in zip(a,b):
        for r, build in ((first, "Baseline"), (second, "Candidate")):
            first_hit = "—" if r["firstHit"] < 0 else f'{r["firstHit"]:.2f}s'
            cause = (r.get("cause") or r["result"]).replace("|", "→")
            loser_y = r["enemyMinY"] if r["winner"] == "Player" else r["playerMinY"]
            if r["winner"] != "None" and loser_y <= -64:
                cause = f"Abyss at y={loser_y:.1f}"
            print(f'| {r["seed"]} / {r["route"]} | {build} | {r["winner"]} | {r["seconds"]:.1f}s |'
                  f' {first_hit} | {r["playerDamage"]:.1f}/{r["enemyDamage"]:.1f} | {cause} |')
    usage = defaultdict(lambda: [[0,0,0], [0,0,0]])
    for index, rows in enumerate((a,b)):
        for r in rows:
            for item in r["abilities"]:
                u = usage[item["ability"]][index]
                u[0] += item["casts"]
                u[1] += item["damageTicks"]
                u[2] += item["damage"]
    print("\n| Ability / source | Baseline casts / damage ticks / damage | Candidate casts / damage ticks / damage |")
    print("|---|---:|---:|")
    for key, pair in sorted(usage.items()):
        print(f'| {key} | ' + " | ".join(f"{x}/{y}/{z:.1f}" for x,y,z in pair) + " |")
    print("\nDamage ticks include sustained beams and contacts. Falls count entries below the lowest intact gallery.")
    print("Winning by a fall can end a match with HP remaining. A time-limit draw has no winner.")

if __name__ == "__main__":
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("baseline", type=Path)
    parser.add_argument("candidate", type=Path)
    args = parser.parse_args()
    report(args.baseline, args.candidate)
