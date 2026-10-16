#!/usr/bin/env python3
"""Opens every page of the built site (pages/site) in headless Chromium and reports problems a link checker misses:
JavaScript console errors, images and videos that fail to load, pages without a title. Saves screenshots of the key
pages, in the light and the dark theme, to pages/.build/site-shots/ for a visual review.

Run (from the repository root, after pages/build.sh):
  docker run --rm -v "$PWD/pages:/pages" -w /pages mcr.microsoft.com/playwright/python:v1.50.0-noble \
    sh -c "pip install -q playwright==1.50.0 && python3 tools/check_site.py"
Exit status 1 when a page has a problem.
"""
from __future__ import annotations

import functools
import http.server
import socketserver
import sys
import threading
from pathlib import Path
from urllib.parse import urljoin

from playwright.sync_api import sync_playwright

SITE = Path(__file__).resolve().parents[1] / "site"
SHOTS = Path(__file__).resolve().parents[1] / ".build" / "site-shots"
KEY_PAGES = [
    "", "getting-started/", "getting-started/interface/", "guides/triggers/", "mapper/", "mapper/walking/",
    "scripting/zscript-basics/", "tutorials/", "tutorials/auto-heal/", "reference/", "reference/commands/",
    "reference/commands/walk/", "reference/functions/roomtype/",
]


def serve() -> tuple[socketserver.TCPServer, int]:
    handler = functools.partial(http.server.SimpleHTTPRequestHandler, directory=str(SITE))
    httpd = socketserver.ThreadingTCPServer(("127.0.0.1", 0), handler)
    threading.Thread(target=httpd.serve_forever, daemon=True).start()
    return httpd, httpd.server_address[1]


def main() -> int:
    if not (SITE / "index.html").exists():
        print("Build the site first: pages/build.sh")
        return 2
    pages = sorted(p.relative_to(SITE).as_posix() for p in SITE.rglob("index.html"))
    httpd, port = serve()
    base = f"http://127.0.0.1:{port}/"
    problems: list[str] = []
    SHOTS.mkdir(parents=True, exist_ok=True)
    with sync_playwright() as pw:
        browser = pw.chromium.launch()
        page = browser.new_page(viewport={"width": 1280, "height": 900})
        errors: list[str] = []
        page.on("console", lambda m: errors.append(m.text) if m.type == "error" else None)
        page.on("pageerror", lambda e: errors.append(str(e)))
        for rel in pages:
            url = base + rel.removesuffix("index.html")
            errors.clear()
            page.goto(url, wait_until="load")
            broken = page.evaluate("""() => [...document.images]
                .filter(i => !i.complete || i.naturalWidth === 0).map(i => i.getAttribute('src'))""")
            media = page.evaluate("""() => [...document.querySelectorAll('video[src], video source[src], video[poster]')]
                .flatMap(v => [v.getAttribute('src'), v.getAttribute('poster')]).filter(Boolean)""")
            for v in media:
                if page.request.get(urljoin(page.url, v)).status >= 400:
                    broken.append(v)
            title = page.title()
            if errors:
                problems.append(f"{rel}: console errors: {errors[:3]}")
            if broken:
                problems.append(f"{rel}: broken images/videos: {broken}")
            if not title.strip():
                problems.append(f"{rel}: no title")
        for scheme in ("default", "slate"):
            for rel in KEY_PAGES:
                page.goto(base + rel, wait_until="load")
                page.evaluate(f"""() => document.body.setAttribute('data-md-color-scheme', '{scheme}')""")
                name = (rel.strip("/").replace("/", "_") or "home") + f"-{'light' if scheme == 'default' else 'dark'}.png"
                page.screenshot(path=str(SHOTS / name), full_page=False)
        browser.close()
    httpd.shutdown()
    print(f"checked {len(pages)} pages; screenshots of {len(KEY_PAGES)} key pages in {SHOTS}")
    for p in problems:
        print("problem:", p)
    return 1 if problems else 0


if __name__ == "__main__":
    sys.exit(main())
