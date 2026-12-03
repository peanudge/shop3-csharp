#!/usr/bin/env bash
# Load SHOP3 into SBCL and load one or more Lisp files in the SHOP-USER package.
# Usage: scripts/lisp/run.sh shop3/examples/toy/basic-example.lisp [more.lisp ...]
# Output: SBCL compiler notes (lines starting with ';') are filtered out.
set -euo pipefail

ROOT="$(cd "$(dirname "$0")/../.." && pwd)"
export CL_SOURCE_REGISTRY="$ROOT/shop3:$ROOT/jenkins/ext//"
export ASDF_OUTPUT_TRANSLATIONS="(:output-translations (\"$ROOT/shop3\" (\"$ROOT/jenkins/tmp/fasls\" :implementation)) :ignore-inherited-configuration)"

args=()
for f in "$@"; do
  args+=(--eval "(load \"$(cd "$(dirname "$f")" && pwd)/$(basename "$f")\")")
done

sbcl --noinform --non-interactive --no-userinit --no-sysinit \
  --eval '(require :asdf)' \
  --eval '(handler-bind ((warning (function muffle-warning))) (asdf:load-system "shop3"))' \
  --eval '(in-package :shop-user)' \
  "${args[@]}" 2>&1 | grep -v '^;' | grep -v '^$'
