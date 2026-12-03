#!/usr/bin/env bash
# Run the upstream SHOP3 test suite on SBCL (wraps jenkins/run-tests.sh).
# Usage: scripts/lisp/test.sh [test-shop3.lisp | test-shop3-satellite.lisp | test-shop-unifier.lisp ...]
# No args = all three suites. The main suite (test-shop3.lisp) takes well over 10 minutes.
# Log: jenkins/tmp/results/sbcl.text
set -euo pipefail

ROOT="$(cd "$(dirname "$0")/../.." && pwd)"
BASH5="$(brew --prefix)/bin/bash"   # run-tests.sh uses `declare -A`; macOS /bin/bash is 3.2

cd "$ROOT/jenkins"
exec "$BASH5" ./run-tests.sh sbcl "$@"
