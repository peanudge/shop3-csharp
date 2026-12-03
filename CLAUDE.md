# CLAUDE.md

This repo is the upstream Common Lisp **SHOP3** HTN planner (`shop3/`), used here as the **oracle** for a C# reimplementation meant to be embedded in an in-house .NET system. The C# port favors a usable .NET API over 1:1 parity with the Lisp internals.

## Running the Lisp oracle

Use the scripts; they encode macOS-specific workarounds. Details and gotchas: `docs/lisp-reference-setup.md` — read it before changing the scripts or when setup/tests fail.

- `scripts/lisp/setup.sh` — one-time setup (SBCL, submodules, VAL validator). Idempotent.
- `scripts/lisp/run.sh <file.lisp>...` — load SHOP3 and run domain/problem files in `shop-user`.
- `scripts/lisp/test.sh [suite.lisp]` — upstream test suites. The main suite exceeds 10 minutes: run it in the background.

To check C# behavior against the oracle, write the domain + problem as a `.lisp` file using `defdomain`/`defproblem`/`find-plans` (see `shop3/examples/toy/`) and compare plans, costs, and expansion counts.

## Upstream code

Treat `shop3/` and `jenkins/` as upstream: leave them unmodified unless the user asks. Our additions live in `scripts/`, `docs/`, and the C# project.
