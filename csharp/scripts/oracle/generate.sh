#!/usr/bin/env bash
# Regenerate oracle fixtures: for each <name>.<case>.options next to <name>.lisp, run the
# Lisp SHOP3 oracle (emit.lisp) and write <name>.<case>.expected. Idempotent; rerunnable.
#
# Usage: scripts/oracle/generate.sh [fixture.lisp ...]   (no args = every tests/fixtures/**/*.lisp)
set -euo pipefail

CS="$(cd "$(dirname "$0")/../.." && pwd)"   # the C# project (csharp/)
ROOT="$(cd "$CS/.." && pwd)"   # the repository: upstream shop3/, jenkins/, scripts/lisp
export CL_SOURCE_REGISTRY="$ROOT/shop3:$ROOT/jenkins/ext//"
export ASDF_OUTPUT_TRANSLATIONS="(:output-translations (\"$ROOT/shop3\" (\"$ROOT/jenkins/tmp/fasls\" :implementation)) :ignore-inherited-configuration)"
LOG="$ROOT/jenkins/tmp/oracle-load.log"
mkdir -p "$(dirname "$LOG")"

if [ $# -eq 0 ]; then
  fixtures=()
  while IFS= read -r f; do fixtures+=("$f"); done < <(find "$CS/tests/fixtures" -name '*.lisp' | sort)
else
  fixtures=("$@")
fi

count=0
for f in "${fixtures[@]}"; do
  [ -f "$f" ] || { echo "generate: no such file: $f" >&2; exit 1; }
  f="$(cd "$(dirname "$f")" && pwd)/$(basename "$f")"
  base="${f%.lisp}"
  for opts in "$base".*.options; do
    [ -f "$opts" ] || continue
    out="${opts%.options}.expected"
    tmp="$out.tmp"
    trap 'rm -f "$tmp"' EXIT
    ORACLE_FIXTURE="$f" ORACLE_OPTIONS="$opts" \
    sbcl --noinform --non-interactive --no-userinit --no-sysinit \
      --eval '(require :asdf)' \
      --eval "(let ((*standard-output* (open \"$LOG\" :direction :output :if-exists :supersede :if-does-not-exist :create)) (*error-output* *standard-output*)) (handler-bind ((warning (function muffle-warning))) (asdf:load-system \"shop3\")) (close *standard-output*))" \
      --load "$CS/scripts/oracle/emit.lisp" > "$tmp"
    mv "$tmp" "$out"
    echo "wrote ${out#$ROOT/}"
    count=$((count + 1))
  done
done
echo "generated $count fixture(s)"
