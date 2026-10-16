#!/usr/bin/env bash
# Encodes the frame sequences the DocShots recordings wrote (pages/.build/frames/<name>/0000.png...) into
# pages/docs/media/<name>.mp4 (H.264, plays everywhere) and a poster pages/docs/media/<name>.png (the first frame).
# Uses ffmpeg from the PATH, else the linuxserver/ffmpeg Docker image.
set -euo pipefail
cd "$(dirname "$0")/.."
mkdir -p docs/media
ffmpeg_run() {
  if command -v ffmpeg >/dev/null 2>&1; then ffmpeg "$@"
  else docker run --rm -v "$PWD:/w" -w /w linuxserver/ffmpeg:latest "$@"; fi
}
for dir in .build/frames/*/; do
  name=$(basename "$dir")
  [ -f "$dir/0000.png" ] || continue
  echo "encoding $name ($(ls "$dir"/*.png | wc -l | tr -d ' ') frames at $(cat "$dir/fps.txt" 2>/dev/null || echo 10) fps)"
  fps=$(cat "$dir/fps.txt" 2>/dev/null || echo 10)
  ffmpeg_run -loglevel error -y -framerate "$fps" -i ".build/frames/$name/%04d.png" \
    -vf "pad=ceil(iw/2)*2:ceil(ih/2)*2" -c:v libx264 -preset slow -crf 23 -pix_fmt yuv420p -movflags +faststart \
    "docs/media/$name.mp4"
  cp "$dir/0000.png" "docs/media/$name.png"
done
