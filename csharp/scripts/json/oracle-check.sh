#!/usr/bin/env bash
# Oracle check of the JSON corpus. For each tests/fixtures/json domain and each problem of the same fixture whose
# "domain" key names it, `shop3 to-lisp` writes OUTDIR/<problem>.lisp (domain + problem; lab-robot's file also gets
# the can-reach defun from tests/fixtures/scenarios/lab-robot.lisp, which its domain calls via `call`).
# Those files are compared by scripts/compare-cli.sh (C# plan vs the Lisp oracle: MATCH / BOTH-NOPLAN / MISMATCH),
# except lab-robot and test-assign-star: the C# CLI cannot run their Lisp defuns (can-reach, print-current-state), so
# the generated file is run on the oracle and its find-plans :which :all result compared with the oracle's result for
# the original fixture (SAME / DIFF). to-lisp warnings go to stderr.
# Usage: scripts/json/oracle-check.sh [OUTDIR]   (default: a temp dir)
# Exit: 0 = every file MATCH, BOTH-NOPLAN or SAME; 1 = otherwise. Needs SBCL (scripts/lisp/setup.sh) and python3.
set -uo pipefail
shopt -s nullglob
CS="$(cd "$(dirname "$0")/../.." && pwd)"   # the C# project (csharp/)
ROOT="$(cd "$CS/.." && pwd)"   # the repository: upstream shop3/, jenkins/, scripts/lisp
OUT="${1:-$(mktemp -d)}"; mkdir -p "$OUT"
dotnet build "$CS/src/Shop3.Cli" -c Release -v quiet -nologo >&2 || exit 1
CLI=("dotnet" "$CS/src/Shop3.Cli/bin/Release/net10.0/Shop3.Cli.dll")
J="$CS/tests/fixtures/json"
files=(); rc=0
oracle_only() { # generated.lisp fixture problem
  local q; q="$(mktemp)"; echo "(format t \"RESULT ~S~%\" (find-plans '$3 :which :all :verbose nil))" >"$q"
  local src a b; src="$(ls "$CS"/tests/fixtures/*/"$2".lisp)"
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
      if [ "$fixture" = lab-robot ]; then sed -n '/^(defun can-reach/,/^$/p' "$CS/tests/fixtures/scenarios/lab-robot.lisp"; fi
      "${CLI[@]}" to-lisp "$d" "$p"; } >"$out" || { echo "to-lisp failed: $d $p" >&2; exit 1; }
    case "$fixture" in
      lab-robot|test-assign-star) oracle_only "$out" "$fixture" "$(python3 -c 'import json,sys;print(json.load(open(sys.argv[1]))["problem"])' "$p")" ;;
      *) files+=("$out") ;;
    esac
  done
done
"$CS/scripts/compare-cli.sh" "${files[@]}" || rc=1
exit $rc
