#!/usr/bin/env bash
# Set up the Lisp SHOP3 reference environment on macOS (Apple Silicon, Homebrew).
# Idempotent: safe to re-run.
#   1. installs sbcl, bison, flex, bash (>=4, needed by jenkins/run-tests.sh)
#   2. initializes git submodules (jenkins/ext/*)
#   3. builds the VAL plan validator (jenkins/ext/VAL/validate)
set -euo pipefail

ROOT="$(cd "$(dirname "$0")/../.." && pwd)"

echo "==> Homebrew packages"
for pkg in sbcl bison flex bash; do
  brew list --formula "$pkg" >/dev/null 2>&1 || brew install "$pkg"
done

echo "==> Git submodules"
git -C "$ROOT" submodule update --init --recursive

echo "==> VAL validator"
VAL="$ROOT/jenkins/ext/VAL"
if [ -x "$VAL/validate" ]; then
  echo "already built: $VAL/validate"
  exit 0
fi

# Homebrew bison/flex: the system bison shim requires full Xcode.
export PATH="$(brew --prefix bison)/bin:$(brew --prefix flex)/bin:$PATH"

# On some CommandLineTools installs clang++ cannot find libc++ headers by default.
# Pick the first SDK whose libc++ headers compile, and pass them explicitly.
CLT_SDKS=/Library/Developer/CommandLineTools/SDKs
probe() {
  printf '#include <string>\nint main(){}\n' |
    c++ -nostdinc++ -isystem "$1/usr/include/c++/v1" -isysroot "$1" -x c++ - -o /dev/null 2>/dev/null
}
SDK=""
for s in $(ls -r "$CLT_SDKS" | grep -E '^MacOSX[0-9.]+\.sdk$'); do
  if probe "$CLT_SDKS/$s"; then SDK="$CLT_SDKS/$s"; break; fi
done
if [ -z "$SDK" ]; then
  echo "No usable macOS SDK with libc++ headers under $CLT_SDKS" >&2
  exit 1
fi
echo "using SDK: $SDK"

make -C "$VAL" -j8 \
  CXX="c++ -nostdinc++ -isystem $SDK/usr/include/c++/v1 -isysroot $SDK" \
  CC="cc -isysroot $SDK" \
  LINKER="c++ -isysroot $SDK -g"

test -x "$VAL/validate" && echo "built: $VAL/validate"
