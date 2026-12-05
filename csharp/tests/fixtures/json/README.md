# JSON example set (equivalence tests)

Domains of the saved expected results (`.lisp` files under `tests/fixtures/`) rewritten by hand in the JSON domain language (spec
`docs/superpowers/specs/2026-12-04-json-front-end-design.md` §4, ADR-008). `tests/Shop3.OracleTests/JsonEquivalenceTests.cs`
plans every `<name>.<case>.problem.json` against the domains `<name>.domain.json` and `<name>.*.domain.json`, and
the problem of the same name (the JSON `problem` value) from the one `tests/fixtures/**/<name>.lisp` outside this
folder, with `:which :first` and `:which :all`; steps and costs must print identically. It also plans the `ShopJson.ToLisp`
text of the JSON files, and requires the JSON domains to load without cross-check warnings (`AllowedWarnings` is empty).
The expected cases per `.lisp` file are listed in `ExpectedCases`; keep it in step with the table below. To add one: copy
the `.lisp` domain item by item (same variable names, same branch order), write one problem file per `.lisp` problem that its `.options` file uses, register any Lisp `defun` the domain calls in
`FixtureFunctions.RegisterFor`, and list the functions in the domain's `functions`.

Problem files name their domain. A `.lisp` problem without a domain (`axiom-else-bug`, `sort-by`) is planned with that
domain as `:domain`; `sort-by` has one problem file per domain (`sort-by.simple-sort-by[-highest].problem.json`,
both `"problem": "simple-sort-by"`).

| `.lisp` file | Problems | Constructs |
|---|---|---|
| getting-started/delivery | morning-mail | named branches, `not`, constants in tasks |
| scenarios/lab-robot | all 7 | `first`, `call` of a C# function (`can-reach`), `not`/`and` |
| connectives/connectives | p-connectives | `exists`, `forall` (condition), `first` around `exists`, `bagOf`, `setOf`, `imply`, `enforce`, `external` |
| examples/protection-test | all 13 | `protect` (atom and `not`) in add and delete, duplicate method heads, `ordered`/`unordered` in problems |
| examples/axiom-else-bug | is-domain-ok, testing-labeled-axioms | axioms with unnamed and named branches, `call` of `=`. The `eval` of `error` branches, `check-constraint` (list pattern in the head, `call` of `<=`, keyword constants) and `test-patch` are converted and loaded but not planned |
| examples/test-assign-star | 7 (see below) | planned: `!pickup`, the `pickup` method, `!pickup2` with the `choose` axiom (`assignEach`, i.e. `assign*`). Converted and loaded only: `pickup2`, `pickup3`, `!check` with the `different`/`same` axioms (`not`, empty body), `print-current-state` (`eval` of a C# function) |
| tests/sort-by | simple-sort-by on `sort-by` and `sort-by-highest` | `sortBy` asc and desc (`#'>`), operator with only `add` |
| toy/ordering | p1, p2, p3 | nested `unordered`/`ordered` in methods and problems |
| examples/effects | all 5 | `forall` effects in delete and add, `fail` tokens, a variable as the whole add/delete list, `!!` operators |
| toy/unbound | p1 | `assign`, `eval` with `<`, operator arguments bound by the precondition |
| examples/user-inop | unord-p | `immediate`, `cost` (0 and 2), `!!inop`, unordered nets |

**`{"lisp"}` escapes** (constructs the JSON language does not express):
- connectives: `(exists (?x) (:first (on ?x ?b)) ((clear ?x)))` and the `forall` twin. A query (`first`) is only
  allowed as a whole `pre`/`body`, not as quantifier bounds.
- effects: the `fail` tokens in `!with-fail`'s effect lists (`{"lisp": "fail"}`).
- axiom-else-bug: `!establish-bad-axiom`'s add list is the bare atom `(bad-axiom 22)` in the `.lisp` (not a list of
  atoms), so its elements are `{"lisp": "bad-axiom"}`, `{"lisp": "22"}`. Its problem (`this-should-work-if-patch-is-ok`)
  is not planned.

**Left out**
- axiom-else-bug: the axiom `(:- (:unbound :unbound) nil)`; an axiom head name cannot start with `:` in JSON. It is
  reached only by `testing-check-constraint`, which has no saved expected result (it errors in SBCL).
- test-assign-star: the problems whose tasks hold a variable (`(!pickup2 ?a)`, `need-second`, …); a JSON problem cannot
  contain variables. Planned: get-something, shouldnt-work, get-something-with-choose, get-many-things-no-choose1/2,
  get-many-things-no-var, get-something-method. Of these only get-something-with-choose reaches the `choose` axiom
  (`assign*`); the `pickup2`/`pickup3`/`print-current-state` methods and `!check` with its `different`/`same` axioms
  are only reached by the variable problems, so they are converted and loaded but not planned.
- user-inop: unord-q and unord-r (about 5 s each for the four plannings a case runs); unord-p covers `immediate`.

**Variable renames.** Variables that occur once and are don't-cares are renamed with a `_` prefix (`?y` → `{"var": "_y"}`
in connectives `test-forall`/`test-external`, `?x` in `test-bagof`/`test-setof`, the unused arguments of
`!found`/`!none`, `!b2` in ordering, `?q`/`?w` in unbound); plans print bound values, not names, so this changes nothing.
A method or axiom head variable that a branch ignores is not warned about (spec §5.2), so no warnings are allowed.
