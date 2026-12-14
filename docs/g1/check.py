"""Recompute the planner decisions and check the archived scores without MuJoCo."""
import csv
import hashlib
import json
from pathlib import Path

from planner15 import preview, successor

ROOT = Path(__file__).resolve().parent


def read(name):
    return json.loads((ROOT / name).read_bytes())


def check(name, expected):
    if hashlib.sha256((ROOT / name).read_bytes()).hexdigest() != expected:
        raise ValueError(f"Checksum mismatch for {name}")


def main():
    if not __debug__:
        raise RuntimeError("Run without -O to enable assertions")
    files = read("checksums.json")
    for name, digest in files.items():
        check(name, digest)
    movie = read("G1-15-turn.json")
    check("G1-15-turn.mp4", movie["output"]["G1-15-turn.mp4"])
    for name in ("choice.json", "layout.json", "summary.json", "verify.json"):
        check("online/" + name, movie["hashes"][name])

    with (ROOT / "exam.csv").open(encoding="utf-8", newline="") as f:
        rows = list(csv.DictReader(f))
    records = [json.loads(line) for line in (ROOT / "layouts.jsonl").read_bytes().splitlines()]
    plans = {r["id"]: preview(r["layout"]) for r in records}
    assert len(plans) == len(records) == 120
    wins = {}
    for kind, policy in (("primary", "online"), ("control", "fixed")):
        trials = [r for r in rows if r["kind"] == kind]
        assert len(trials) == 120 and {r["id"] for r in trials} == set(plans)
        for r in trials:
            assert r["policy"] == policy
            assert r["status"] == ("ran" if plans[r["id"]]["ok"] else "unsupported")
            if r["accepted"] == "True":
                assert r["status"] == "ran" and r["physics_ok"] == "True"
        wins[policy] = {r["id"] for r in trials if r["accepted"] == "True"}
        case = next(r for r in trials if r["id"] == "u052")
        check(policy + "/verify.json", case["verify"])
        assert read(policy + "/layout.json") == next(r["layout"] for r in records if r["id"] == "u052")
        feedback = read(policy + "/summary.json")["transition"]
        lane, _, status = successor(plans["u052"], feedback, fixed=policy == "fixed")
        assert (lane, status) == (feedback["chosen"], feedback["status"])
        print(policy, "u052:", status, lane, "accepted:", len(wins[policy]))
    turn = {r["id"] for r in records if r["category"] == "turn"}
    assert sum(p["ok"] for p in plans.values()) == 108
    assert len(wins["online"]) == 100 and len(wins["fixed"]) == 64
    assert wins["fixed"] < wins["online"] and wins["online"] - wins["fixed"] <= turn
    print("120 layouts, 108 supported, 36 additional successes on turn layouts.")


if __name__ == "__main__":
    main()
