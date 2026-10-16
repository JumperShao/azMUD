#!/usr/bin/env bash
# Builds the documentation site into pages/site (see pages/README.md).
#   pages/build.sh            build (Docker if it is running, else a virtualenv in pages/.venv)
#   pages/build.sh serve      live preview on http://localhost:8000
#   pages/build.sh --strict   fail on missing reference pages, broken [[links]] and MkDocs warnings
set -euo pipefail
cd "$(dirname "$0")"
MODE=build; STRICT=""
for a in "$@"; do case "$a" in serve) MODE=serve ;; --strict) STRICT="--strict" ;; esac; done
IMAGE=squidfunk/mkdocs-material:9

run() {
  if docker info >/dev/null 2>&1; then
    docker run --rm -v "$PWD/..:/repo" -w /repo/pages ${PORT:+-p 8000:8000} --entrypoint sh "$IMAGE" -c "$*"
  else
    [ -d .venv ] || { python3 -m venv .venv && .venv/bin/pip install -q -r requirements.txt; }
    (. .venv/bin/activate && sh -c "$*")
  fi
}

if [ "$MODE" = serve ]; then
  PORT=1 run "python3 tools/gen_reference.py && mkdocs serve -a 0.0.0.0:8000"
else
  run "python3 tools/gen_reference.py $STRICT && mkdocs build ${STRICT:+--strict}"
  echo "Built: pages/site/index.html"
fi
