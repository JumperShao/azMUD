#!/usr/bin/env bash
# Regenerates every screenshot (pages/docs/images/shots) and recording (pages/docs/media) of the documentation from the
# real app, headless, against the built-in loopback MUD and the docs' demo world (tests/AMud.App.Tests/DocShots).
#   pages/tools/shots.sh            all of them
#   pages/tools/shots.sh Map        only the scenes whose test name contains "Map"
set -euo pipefail
cd "$(dirname "$0")/../.."
FILTER="Category=DocShots"
[ $# -gt 0 ] && FILTER="Category=DocShots&FullyQualifiedName~$1"
dotnet build tests/AMud.App.Tests -v q
AMUD_DOCSHOTS=1 dotnet test tests/AMud.App.Tests --no-build --filter "$FILTER"
pages/tools/encode.sh
echo "Screenshots: pages/docs/images/shots   Recordings: pages/docs/media"
