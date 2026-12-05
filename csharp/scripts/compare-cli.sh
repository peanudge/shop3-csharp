#!/usr/bin/env bash
# Compare the C# CLI with the Lisp oracle CLI on each file (only the ==== plan block).
# Usage: scripts/compare-cli.sh FILE...   Exit: 0 = all MATCH or BOTH-NOPLAN, 1 = any mismatch.
# BOTH-NOPLAN: neither side printed a plan (both say "no plan" or both fail); their messages are shown.
set -uo pipefail
CS="$(cd "$(dirname "$0")/.." && pwd)"   # the C# project (csharp/)
ROOT="$(cd "$CS/.." && pwd)"   # the repository: upstream shop3/, jenkins/, scripts/lisp
[ $# -gt 0 ] || { sed -n '2,3p' "$0" | sed 's/^# \{0,1\}//'; exit 1; }
dotnet build "$CS/src/Shop3.Cli" -c Release -v quiet -nologo >&2 || exit 1
TMP="$(mktemp -d)"; trap 'rm -rf "$TMP"' EXIT
# Keep only the lines from the first to the second '=====' separator.
block() { awk '/^={20,}$/ { n++; print; if (n == 2) exit; next } n == 1 { print }'; }
rc=0
for f in "$@"; do
  rm -f "$TMP/diff"
  "$ROOT/scripts/lisp/plan.sh" "$f" 2>"$TMP/lisp.err" | block >"$TMP/lisp.out"
  dotnet "$CS/src/Shop3.Cli/bin/Release/net10.0/Shop3.Cli.dll" plan "$f" 2>"$TMP/cs.err" | block >"$TMP/cs.out"
  if [ ! -s "$TMP/lisp.out" ] && [ ! -s "$TMP/cs.out" ]; then
    echo "BOTH-NOPLAN $f"; sed 's/^/  lisp: /' "$TMP/lisp.err" | tail -1; sed 's/^/  csharp: /' "$TMP/cs.err" | tail -1
  elif [ -s "$TMP/lisp.out" ] && diff -u --label "lisp:$f" --label "csharp:$f" "$TMP/lisp.out" "$TMP/cs.out" >"$TMP/diff"; then
    echo "MATCH $f"
  else
    rc=1; echo "MISMATCH $f"; cat "$TMP/diff" 2>/dev/null; cat "$TMP/lisp.err" "$TMP/cs.err"
  fi
done
exit $rc
