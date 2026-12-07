# CLAUDE.md

This repo is the upstream Common Lisp **SHOP3** HTN planner (`shop3/`), used here as the **Lisp original**: the reference whose plans a C# reimplementation, meant to be embedded in an in-house .NET system, must reproduce. The C# version favors a usable .NET API over 1:1 parity with the Lisp internals.

## Running the Lisp original

Use the scripts; they encode macOS-specific workarounds. Usage tutorial: `docs/getting-started/README.md`. Details and gotchas: `docs/lisp-reference-setup.md` — read it before changing the scripts or when setup/tests fail.

- `scripts/lisp/setup.sh` — one-time setup (SBCL, submodules, VAL validator). Idempotent.
- `scripts/lisp/plan.sh [--ess] [--tree] <file.lisp>...` — CLI: solve the last defined problem, print the first plan (same output as upstream `shop`/`ess-shop`). Use this to get expected plans.
- `scripts/lisp/run.sh <file.lisp>...` — load SHOP3 and run files in `shop-user`; for `find-plans` options (`:which :all`, `:optimize-cost`).
- `scripts/lisp/test.sh [suite.lisp]` — upstream test suites. The main suite exceeds 10 minutes: run it in the background.

To check C# behavior against the Lisp original, write the domain + problem as a `.lisp` file using `defdomain`/`defproblem` (see `docs/getting-started/delivery.lisp`), get the expected plan with `plan.sh`, and compare as ADR-001 specifies.

## The C# version

Lives in `csharp/` (entry: `csharp/README.md`). Run `dotnet` commands and its scripts from `csharp/`. Paths in its code and docs are relative to `csharp/`; a `../` path points back to the repository (the Lisp tooling and upstream).

When defining a domain or problem with the C# builder DSL (`Shop3.Building`), write each operator and method to read like documentation. Name every argument with its parameter label (`id:`, `head:`, `pre:`, `delete:`, `add:`, `cost:`, `precondition:`, `subtasks:`), and put each labeled argument on its own line:

```csharp
.Operator(
    head: Task("!turn-on", light),
    pre: Fact("off", light),
    delete: [Fact("off", light)],
    add: [Fact("on", light)])
```

## Architecture decisions (ADR)

Decisions live in `csharp/docs/adr/` as binding constraints.

- Before designing or changing C# code, read the ADRs in `csharp/docs/adr/README.md`'s list marked `APPROVED` and follow their **Constraint** sections. Skip `DEPRECATED` and `SUPERSEDED` ones; treat `PROPOSED` as context only.
- When the user makes a design decision, record it: copy `csharp/docs/adr/TEMPLATE.md`, write the Constraint in the imperative, add code references, and add a row to the list. Authoring rules: `csharp/docs/adr/README.md`.
- To change a decision, write a new ADR and mark the old one `SUPERSEDED by ADR-NNN`.

## Upstream code

Treat `shop3/` and `jenkins/` as upstream: leave them unmodified unless the user asks. Our additions live in `scripts/lisp/` and `docs/` (tooling for running the Lisp original) and in `csharp/` (the C# version: code, tests, samples, its scripts and docs, ADRs).
