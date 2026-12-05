#!/usr/bin/env bash
# Lab-scale benchmark: Lisp oracle vs C# port. Min wall time of RUNS runs each.
# Usage: scripts/bench/run.sh [--sizes "1024 4096 16384"] [--runs 3] [--moves 8] [--empty 32] [--hard]
set -uo pipefail
CS="$(cd "$(dirname "$0")/../.." && pwd)"   # the C# project (csharp/)
ROOT="$(cd "$CS/.." && pwd)"   # the repository: upstream shop3/, jenkins/, scripts/lisp
SIZES="1024 4096 16384"; RUNS=3; MOVES=8; EMPTY=32; HARD=""; TAG=lab
while [ $# -gt 0 ]; do
  case "$1" in
    --sizes) SIZES="$2"; shift 2;; --runs) RUNS="$2"; shift 2;;
    --moves) MOVES="$2"; shift 2;; --empty) EMPTY="$2"; shift 2;;
    --hard) HARD="--hard"; TAG=lab-hard; shift;;
    *) echo "unknown arg $1" >&2; exit 1;;
  esac
done
OUT="$ROOT/jenkins/tmp/bench"; mkdir -p "$OUT"
dotnet build "$CS/src/Shop3.Cli" -c Release -v quiet -nologo >&2 || exit 1
DLL="$CS/src/Shop3.Cli/bin/Release/net10.0/Shop3.Cli.dll"
block() { awk '/^={20,}$/ { n++; print; if (n == 2) exit; next } n == 1 { print }'; }
# min wall seconds of RUNS runs of "$@" (stdout to $OUTFILE)
# microseconds since epoch (bash >= 5 EPOCHREALTIME, else python3)
now() { if [ -n "${EPOCHREALTIME:-}" ]; then local t=${EPOCHREALTIME/[.,]/}; echo "$t"; else python3 -c 'import time;print(int(time.time()*1e6))'; fi; }
minrun() {
  local best="" t0 t1 d
  for _ in $(seq "$RUNS"); do
    t0=$(now); "$@" >"$OUTFILE" 2>/dev/null || { echo FAIL; return; }
    t1=$(now); d=$((t1 - t0))
    if [ -z "$best" ] || [ "$d" -lt "$best" ]; then best=$d; fi
  done
  printf '%d.%02d\n' $((best / 1000000)) $(((best % 1000000) / 10000))
}
printf '%-10s %-8s %-6s %-9s %-9s %s\n' positions facts steps lisp_s csharp_s match
for P in $SIZES; do
  F="$OUT/$TAG-$P.lisp"
  python3 "$CS/scripts/bench/gen-lab.py" --positions "$P" --empty "$EMPTY" --moves "$MOVES" $HARD --out "$F" >/dev/null || exit 1
  FACTS=$(awk '/^\(defproblem/ {p=1} p && /^   \(/ {n++} END{print n}' "$F")
  OUTFILE="$OUT/$TAG-lisp-$P.out"; LT=$(minrun "$ROOT/scripts/lisp/plan.sh" "$F")
  OUTFILE="$OUT/$TAG-cs-$P.out";   CT=$(minrun dotnet "$DLL" plan "$F")
  block <"$OUT/$TAG-lisp-$P.out" >"$OUT/$TAG-lisp-$P.plan"; block <"$OUT/$TAG-cs-$P.out" >"$OUT/$TAG-cs-$P.plan"
  STEPS=$(($(wc -l <"$OUT/$TAG-lisp-$P.plan") - 2))
  if [ -s "$OUT/$TAG-lisp-$P.plan" ] && cmp -s "$OUT/$TAG-lisp-$P.plan" "$OUT/$TAG-cs-$P.plan"; then M=MATCH; else M=MISMATCH; fi
  printf '%-10s %-8s %-6s %-9s %-9s %s\n' "$P" "$FACTS" "$STEPS" "$LT" "$CT" "$M"
done
