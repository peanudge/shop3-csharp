#!/usr/bin/env bash
# Command-line SHOP3 planner: load domain/problem files, print the first plan.
# Equivalent to the upstream `shop` / `ess-shop` CLI (shop3/buildapp), without buildapp/Quicklisp.
#
# Usage: scripts/lisp/plan.sh [--ess] [--tree] FILE...
#   FILE...  .lisp files with defdomain + defproblem (one combined file, or domain then problem).
#            The last problem defined is solved.
#   --ess    use Explicit Stack Search (find-plans-stack), like `ess-shop`. Default: classic find-plans.
#   --tree   also print the plan tree.
# Output: plan between two '=====' lines, one step per line: "  n: (OPERATOR ARGS...): cost"
# Exit: 0 = plan found, 1 = error or no plan.
set -euo pipefail

ROOT="$(cd "$(dirname "$0")/../.." && pwd)"
export CL_SOURCE_REGISTRY="$ROOT/shop3:$ROOT/jenkins/ext//"
export ASDF_OUTPUT_TRANSLATIONS="(:output-translations (\"$ROOT/shop3\" (\"$ROOT/jenkins/tmp/fasls\" :implementation)) :ignore-inherited-configuration)"

if [ $# -eq 0 ] || [ "$1" = "--help" ] || [ "$1" = "-h" ]; then
  sed -n '2,11p' "$0" | sed 's/^# \{0,1\}//'
  exit 0
fi

# Pass arguments as absolute paths, one per line.
PLAN_ARGS=""
for a in "$@"; do
  case "$a" in
    --*) PLAN_ARGS+="$a"$'\n' ;;
    *)   [ -f "$a" ] || { echo "plan: no such file: $a" >&2; exit 1; }
         PLAN_ARGS+="$(cd "$(dirname "$a")" && pwd)/$(basename "$a")"$'\n' ;;
  esac
done
export PLAN_ARGS

# Compiler/load chatter goes to a log; plan output stays on stdout.
LOG="$ROOT/jenkins/tmp/plan-load.log"
mkdir -p "$(dirname "$LOG")"
sbcl --noinform --non-interactive --no-userinit --no-sysinit \
  --eval '(require :asdf)' \
  --eval "(let ((*standard-output* (open \"$LOG\" :direction :output :if-exists :supersede :if-does-not-exist :create)) (*error-output* *standard-output*)) (handler-bind ((warning (function muffle-warning))) (asdf:load-system \"shop3\")) (close *standard-output*))" \
  --load "$ROOT/scripts/lisp/plan.lisp"
