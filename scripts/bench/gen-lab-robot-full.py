#!/usr/bin/env python3
"""Write the full-lab scenarios of tests/Shop3.Scenarios/LabRobotScenarios.cs as .lisp, for the Lisp SHOP3.

Usage: scripts/bench/gen-lab-robot-full.py {seven-moves|ten-blocked} OUT.lisp && scripts/lisp/plan.sh OUT.lisp

The domain is copied from tests/fixtures/scenarios/lab-robot.lisp (everything before its first defproblem); the
facts are those the C# test builds, in the same order (LabRobotDomain.IdleRobot r1, r2, FullLab, move requests).
Keep the EMPTY/REQUESTS tables below in step with the C# tests.
"""
import os
import sys

ROOT = os.path.dirname(os.path.dirname(os.path.dirname(os.path.abspath(__file__))))
RACKS, ROWS, COLS, LEVELS, SLOTS = 16, 8, 2, 8, 8

SEVEN_EMPTY = ["p-2-3-1-4-5", "p-5-8-2-8-8", "p-8-1-1-1-1", "p-9-4-2-6-3",
               "p-12-2-1-3-3", "p-14-6-1-2-7", "p-16-8-2-8-8", "p-3-3-2-3-3"]
SEVEN_REQUESTS = [("p-2-3-1-4-6", "p-2-3-1-4-5"), ("p-1-1-1-1-1", "p-5-8-2-8-8"),
                  ("p-9-4-2-6-4", "p-8-1-1-1-1"), ("p-13-1-1-1-1", "p-12-2-1-3-3"),
                  ("p-16-1-2-1-1", "p-14-6-1-2-7"), ("p-11-5-1-5-5", "p-16-8-2-8-8"),
                  ("p-4-4-1-1-8", "p-3-3-2-3-3")]
CASES = {
    "seven-moves": (SEVEN_EMPTY, SEVEN_REQUESTS),
    "ten-blocked": (
        SEVEN_EMPTY + ["p-6-1-1-1-1", "p-10-1-1-1-1"],
        SEVEN_REQUESTS[:4] + [("p-5-5-1-1-1", "p-5-5-1-1-2")] + SEVEN_REQUESTS[4:]
        + [("p-7-2-2-2-2", "p-6-1-1-1-1"), ("p-15-3-1-1-1", "p-10-1-1-1-1")]),
}


def labware_at(pos):
    v = [int(x) for x in pos.split("-")[1:]]
    return f"lw-{((((v[0] - 1) * ROWS + v[1] - 1) * COLS + v[2] - 1) * LEVELS + v[3] - 1) * SLOTS + v[4]}"


def main():
    if len(sys.argv) != 3 or sys.argv[1] not in CASES:
        sys.exit(__doc__)
    empty, requests = CASES[sys.argv[1]]
    twin = open(os.path.join(ROOT, "tests/fixtures/scenarios/lab-robot.lisp")).read()
    domain = twin[:twin.index("(defproblem")]
    facts = []
    for r in ("r1", "r2"):
        facts += [f"(robot {r})", f"(arm-at {r} home)", f"(gripper-free {r})"]
    n = 0
    for rack in range(1, RACKS + 1):
        for row in range(1, ROWS + 1):
            for col in range(1, COLS + 1):
                for level in range(1, LEVELS + 1):
                    for slot in range(1, SLOTS + 1):
                        n += 1
                        p = f"p-{rack}-{row}-{col}-{level}-{slot}"
                        facts.append(f"(empty {p})" if p in empty else f"(at lw-{n} {p})")
    facts += [f"(move-request {labware_at(src)} {dest})" for src, dest in requests]
    with open(sys.argv[2], "w") as f:
        f.write(domain)
        f.write(f"(defproblem full-lab lab-robot\n  ({chr(10).join('   ' + x for x in facts).lstrip()})\n  ((move-all)))\n")
    print(f"wrote {sys.argv[2]}: {len(facts)} facts")


main()
