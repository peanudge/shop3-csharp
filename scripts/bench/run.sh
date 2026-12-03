#!/usr/bin/env bash
# Lab-scale benchmark: Lisp oracle vs C# port. Min wall time of RUNS runs each.
# Usage: scripts/bench/run.sh [--sizes "1024 4096 16384"] [--runs 3] [--moves 8] [--empty 32]
set -uo pipefail
ROOT="$(cd "$(dirname "$0")/../.." && pwd)"
SIZES="1024 4096 16384"; RUNS=3; MOVES=8; EMPTY=32
while [ $# -gt 0 ]; do
  case "$1" in
    --sizes) SIZES="$2"; shift 2;; --runs) RUNS="$2"; shift 2;;
    --moves) MOVES="$2"; shift 2;; --empty) EMPTY="$2"; shift 2;;
    *) echo "unknown arg $1" >&2; exit 1;;
  esac
done
OUT="$ROOT/jenkins/tmp/bench"; mkdir -p "$OUT"
dotnet build "$ROOT/src/Shop3.Cli" -c Release -v quiet -nologo >&2 || exit 1
DLL="$ROOT/src/Shop3.Cli/bin/Release/net10.0/Shop3.Cli.dll"
block() { awk '/^={20,}$/ { n++; print; if (n == 2) exit; next } n == 1 { print }'; }
# min wall seconds of RUNS runs of "$@" (stdout to $OUTFILE)
now() { python3 -c 'import time;print(time.time())'; }
minrun() {
  local best="" t0 t1 d
  for _ in $(seq "$RUNS"); do
    t0=$(now); "$@" >"$OUTFILE" 2>/dev/null; t1=$(now)
    d=$(python3 -c "print(round($t1-$t0,2))")
    if [ -z "$best" ] || python3 -c "import sys;sys.exit(0 if $d<$best else 1)"; then best=$d; fi
  done
  echo "$best"
}
printf '%-10s %-8s %-6s %-9s %-9s %s\n' positions facts steps lisp_s csharp_s match
for P in $SIZES; do
  F="$OUT/lab-$P.lisp"
  python3 "$ROOT/scripts/bench/gen-lab.py" --positions "$P" --empty "$EMPTY" --moves "$MOVES" --out "$F" >/dev/null
  FACTS=$(awk '/^\(defproblem/ {p=1} p && /^   \(/ {n++} END{print n}' "$F")
  OUTFILE="$OUT/lisp-$P.out"; LT=$(minrun "$ROOT/scripts/lisp/plan.sh" "$F")
  OUTFILE="$OUT/cs-$P.out";   CT=$(minrun dotnet "$DLL" plan "$F")
  block <"$OUT/lisp-$P.out" >"$OUT/lisp-$P.plan"; block <"$OUT/cs-$P.out" >"$OUT/cs-$P.plan"
  STEPS=$(($(wc -l <"$OUT/lisp-$P.plan") - 2))
  if [ -s "$OUT/lisp-$P.plan" ] && cmp -s "$OUT/lisp-$P.plan" "$OUT/cs-$P.plan"; then M=MATCH; else M=MISMATCH; fi
  printf '%-10s %-8s %-6s %-9s %-9s %s\n' "$P" "$FACTS" "$STEPS" "$LT" "$CT" "$M"
done
