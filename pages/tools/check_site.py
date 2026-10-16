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
    class Quiet(http.server.SimpleHTTPRequestHandler):
        def log_message(self, *args):  # no request log
            pass

    handler = functools.partial(Quiet, directory=str(SITE))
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
        failed: list[str] = []
        external: set[str] = set()
        page_external: list[str] = []

        def on_response(r) -> None:
            if r.status < 400:
                return
            # The site's own files must load; outside services (the header's GitHub widget asks api.github.com, which
            # answers 404 while the repository is private) are only noted.
            if r.url.startswith(base):
                failed.append(f"{r.status} {r.url}")
            else:
                external.add(f"{r.status} {r.url}")
                page_external.append(r.url)

        page.on("response", on_response)
        for rel in pages:
            url = base + rel.removesuffix("index.html")
            errors.clear()
            failed.clear()
            page_external.clear()
            page.goto(url, wait_until="load")
            broken = page.evaluate("""() => [...document.images]
                .filter(i => !i.complete || i.naturalWidth === 0).map(i => i.getAttribute('src'))""")
            media = page.evaluate("""() => [...document.querySelectorAll('video[src], video source[src], video[poster]')]
                .flatMap(v => [v.getAttribute('src'), v.getAttribute('poster')]).filter(Boolean)""")
            for v in media:
                if page.request.get(urljoin(page.url, v)).status >= 400:
                    broken.append(v)
            title = page.title()
            if failed:
                problems.append(f"{rel}: failed requests: {failed[:5]}")
            # A console line per failed outside request is expected; any other console error is a problem.
            other = [e for e in errors if not e.startswith("Failed to load resource")] if page_external else errors
            if not failed and other:
                problems.append(f"{rel}: console errors: {other[:3]}")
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
    for e in sorted(external):
        print("note: an outside service failed (not a problem with the site):", e)
    return 1 if problems else 0


if __name__ == "__main__":
    sys.exit(main())
