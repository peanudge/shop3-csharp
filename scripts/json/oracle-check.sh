#!/usr/bin/env bash
# Oracle check of the JSON corpus: convert every tests/fixtures/json domain + each of its problems to Lisp with
# `shop3 to-lisp`, then run scripts/compare-cli.sh (C# plan vs the Lisp oracle) on the generated .lisp files.
# Usage: scripts/json/oracle-check.sh [OUTDIR]   (default: a temp dir)   Exit: 0 = all MATCH or BOTH-NOPLAN.
# Needs SBCL (scripts/lisp/setup.sh) and python3 (reads the "domain"/"problem" keys of the JSON files). lab-robot gets the can-reach defun, which its domain calls via `call`.
# The C# CLI cannot run Lisp defuns (can-reach, print-current-state), so for those fixtures (lab-robot,
# test-assign-star) the generated file is instead run on the oracle and compared with the oracle's result for
# the original fixture's problem (SAME / DIFF).
set -uo pipefail
shopt -s nullglob
ROOT="$(cd "$(dirname "$0")/../.." && pwd)"
OUT="${1:-$(mktemp -d)}"; mkdir -p "$OUT"
dotnet build "$ROOT/src/Shop3.Cli" -c Release -v quiet -nologo >&2 || exit 1
CLI=("dotnet" "$ROOT/src/Shop3.Cli/bin/Release/net10.0/Shop3.Cli.dll")
J="$ROOT/tests/fixtures/json"
files=(); rc=0
oracle_only() { # generated.lisp fixture problem
  local q; q="$(mktemp)"; echo "(format t \"RESULT ~S~%\" (find-plans '$3 :which :all :verbose nil))" >"$q"
  local src a b; src="$(ls "$ROOT"/tests/fixtures/*/"$2".lisp)"
  a="$("$ROOT/scripts/lisp/run.sh" "$src" "$q" 2>&1 | grep '^RESULT')"
  b="$("$ROOT/scripts/lisp/run.sh" "$1" "$q" 2>&1 | grep '^RESULT')"; rm -f "$q"
  if [ -n "$a" ] && [ "$a" = "$b" ]; then echo "SAME $1"; else rc=1; echo "DIFF $1"; echo "  fixture: $a"; echo "  json:    $b"; fi
}
for d in "$J"/*.domain.json; do
  base="$(basename "$d" .domain.json)"; fixture="${base%%.*}"
  for p in "$J/$fixture".*.problem.json; do
    # sort-by.highest.domain.json pairs with sort-by.simple-sort-by-highest...: pair by the problem's "domain" key.
    dom="$(python3 -c 'import json,sys;print(json.load(open(sys.argv[1])).get("domain",""))' "$p")"
    dname="$(python3 -c 'import json,sys;print(json.load(open(sys.argv[1]))["domain"])' "$d")"
    [ "$dom" = "$dname" ] || continue
    out="$OUT/$(basename "$p" .problem.json).lisp"
    { echo "(in-package :shop-user)"
      if [ "$fixture" = lab-robot ]; then sed -n '/^(defun can-reach/,/^$/p' "$ROOT/tests/fixtures/scenarios/lab-robot.lisp"; fi
      "${CLI[@]}" to-lisp "$d" "$p"; } >"$out" || { echo "to-lisp failed: $d $p" >&2; exit 1; }
    case "$fixture" in
      lab-robot|test-assign-star) oracle_only "$out" "$fixture" "$(python3 -c 'import json,sys;print(json.load(open(sys.argv[1]))["problem"])' "$p")" ;;
      *) files+=("$out") ;;
    esac
  done
done
"$ROOT/scripts/compare-cli.sh" "${files[@]}" || rc=1
exit $rc
