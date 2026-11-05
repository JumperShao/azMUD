#!/usr/bin/env python3
"""Builds the documentation tree that MkDocs renders (pages/.build/docs).

It copies pages/docs (the guides, tutorials, images and media), renders one page per zScript command and function from
the curated sources in pages/reference/{commands,functions}/*.md, writes the reference indexes (alphabetical and by
category), and resolves the shorthand links [[#WALK]], [[%roomtype]] and [[%roomtype|label]] anywhere in the tree to the
right relative link.

The canonical list of commands and functions, with each one's minimum abbreviation and implementation status, is
docs/status/zscript-coverage.md, which the engine's tests generate from its own tables (run the ZScript tests with
AZMUD_UPDATE_COVERAGE=1). A command or function without a curated page still gets a page, with a "not written yet" note,
and is reported, so the reference always covers everything the engine has.

Usage: python3 pages/tools/gen_reference.py [--strict] [--check] [--list-missing]
  --strict        exit 1 when a page is missing, a [[link]] is broken or front matter is invalid
  --check         only check (write nothing): for authors checking their pages while others build
  --list-missing  list the commands and functions that have no page yet
"""
from __future__ import annotations

import html
import json
import os
import re
import shutil
import sys
from dataclasses import dataclass, field
from pathlib import Path

import yaml

ROOT = Path(__file__).resolve().parents[2]          # the repository
PAGES = ROOT / "pages"
SRC_DOCS = PAGES / "docs"
SRC_REF = PAGES / "reference"
OUT = PAGES / ".build" / "docs"
COVERAGE = ROOT / "docs" / "status" / "zscript-coverage.md"


# ----------------------------------------------------------------------------------------------------------- names

def slug(name: str) -> str:
    """'#WALK' -> 'walk', '#C+' -> 'c-plus', '#T?' -> 't-query', '%roomtype' -> 'roomtype'."""
    n = name.strip().lstrip("#%").lower()
    n = n.replace("+", "-plus").replace("?", "-query")
    if n.endswith("-") and not n.endswith("-plus"):
        n = n[:-1] + "-minus"
    return re.sub(r"[^a-z0-9-]", "-", n)


@dataclass
class Entry:
    name: str                      # "#WALK" or "%roomtype"
    kind: str                      # "command" or "function"
    abbrev: str = ""
    status: str = "implemented"
    note: str = ""
    azmud: bool = False             # an azMUD extension (not in cMUD 3.34)
    aliases: list[str] = field(default_factory=list)
    meta: dict = field(default_factory=dict)
    body: str = ""
    written: bool = False

    @property
    def slug(self) -> str:
        return slug(self.name)

    @property
    def folder(self) -> str:
        return "commands" if self.kind == "command" else "functions"

    @property
    def path(self) -> str:         # relative to the docs root
        return f"reference/{self.folder}/{self.slug}.md"


# ---------------------------------------------------------------------------------------------------- the catalogue

def table_rows(lines: list[str], start: int) -> list[list[str]]:
    rows = []
    i = start
    while i < len(lines) and not lines[i].startswith("|"):
        i += 1
    i += 2  # header and separator
    while i < len(lines) and lines[i].startswith("|"):
        rows.append([c.strip() for c in lines[i].strip().strip("|").split("|")])
        i += 1
    return rows


def load_catalogue() -> dict[str, Entry]:
    lines = COVERAGE.read_text(encoding="utf-8").splitlines()
    heads = {l.strip(): i for i, l in enumerate(lines)}
    entries: dict[str, Entry] = {}
    for row in table_rows(lines, heads["## Commands"]):
        name, abbrev, status, note = (row + ["", "", "", ""])[:4]
        entries[name.upper()] = Entry(name.upper(), "command", abbrev, status, note)
    for row in table_rows(lines, heads["## Functions"]):
        name, status, note = (row + ["", "", ""])[:3]
        entries[name.lower()] = Entry(name.lower(), "function", "", status, note)
    for head, kind in (("### azMUD command extensions", "command"), ("### azMUD function extensions", "function")):
        if head not in heads:
            continue
        for row in table_rows(lines, heads[head]):
            name, note = (row + ["", ""])[:2]
            name = name.upper() if kind == "command" else name.lower()
            same = re.match(r"same as `?([#%][\w+?-]+)`?", note)
            if same and (target := entries.get(same.group(1).upper() if kind == "command" else same.group(1).lower())):
                target.aliases.append(name)
                continue
            if name in entries:
                continue
            entries[name] = Entry(name, kind, name if kind == "command" else "", "implemented", note, azmud=True)
    return entries


def load_variables() -> list[list[str]]:
    lines = COVERAGE.read_text(encoding="utf-8").splitlines()
    heads = {l.strip(): i for i, l in enumerate(lines)}
    return table_rows(lines, heads["## Predefined variables"]) if "## Predefined variables" in heads else []


FRONT = re.compile(r"\A---\n(.*?)\n---\n?(.*)\Z", re.S)


def load_sources(entries: dict[str, Entry], problems: list[str]) -> None:
    by_slug = {(e.folder, e.slug): e for e in entries.values()}
    for folder in ("commands", "functions"):
        for path in sorted((SRC_REF / folder).glob("*.md")):
            text = path.read_text(encoding="utf-8")
            m = FRONT.match(text)
            if not m:
                problems.append(f"{path.relative_to(ROOT)}: no front matter")
                continue
            try:
                meta = yaml.safe_load(m.group(1)) or {}
            except yaml.YAMLError as err:
                problems.append(f"{path.relative_to(ROOT)}: front matter is not valid YAML ({str(err).splitlines()[0]}); quote the value")
                continue
            entry = by_slug.get((folder, path.stem))
            if entry is None:
                problems.append(f"{path.relative_to(ROOT)}: not a {folder[:-1]} the engine has (check docs/status/zscript-coverage.md)")
                continue
            entry.meta, entry.body, entry.written = meta, m.group(2).strip(), True


# --------------------------------------------------------------------------------------------------------- links

LINK = re.compile(r"\[\[([#%][^\]|]+?)(?:\|([^\]]+))?\]\]")


def resolver(entries: dict[str, Entry]):
    lookup: dict[str, Entry] = {}
    for e in entries.values():
        lookup[e.name.lower()] = e
        for a in e.aliases:
            lookup[a.lower()] = e
    return lookup


VARIABLES: set[str] = set()      # predefined variables (%secs, %ioresult...): linked to the variables page


def find(key: str, lookup: dict[str, Entry]) -> Entry | None:
    """A command or function by name, other name, or (commands) cMUD's abbreviation rule: #VAR is #VARIABLE."""
    if (target := lookup.get(key)) is not None:
        return target
    if key.startswith("#"):
        matches = [e for e in lookup.values() if e.kind == "command" and e.name.lower().startswith(key)
                   and len(key) >= len((e.abbrev or e.name))]
        if matches:
            return min(matches, key=lambda e: len(e.name))
    return None


def resolve_links(text: str, page: str, lookup: dict[str, Entry], problems: list[str]) -> str:
    here = os.path.dirname(page)

    def sub(m: re.Match) -> str:
        name, label = m.group(1).strip(), m.group(2)
        key = name.split("(")[0].lower()
        target = find(key, lookup)
        if target is None:
            if key in VARIABLES:
                rel = os.path.relpath("reference/variables.md", here or ".")
                return f"[`{label or name}`]({rel})" if not label else f"[{label}]({rel})"
            problems.append(f"{page}: [[{name}]] is not a command, function or predefined variable")
            return f"`{name}`"
        rel = os.path.relpath(target.path, here or ".")
        return f"[`{label or name}`]({rel})" if not label else f"[{label}]({rel})"

    return LINK.sub(sub, text)


VIDEO = re.compile(r"<(?:video|source)\b[^>]*>", re.S)
MEDIA_ATTR = re.compile(r'\b(src|poster)="(?!https?:|/|#)([^"]+)"')


def fix_media_paths(text: str) -> str:
    """Raw HTML is not rewritten by MkDocs: a page at docs/a/b.md is served at /a/b/, so a <video src> written
    relative to the .md file (as images are) needs one more ../ to reach the same file."""
    return VIDEO.sub(lambda m: MEDIA_ATTR.sub(lambda a: f'{a.group(1)}="../{a.group(2)}"', m.group(0)), text)


# ------------------------------------------------------------------------------------------------------- rendering

STATUS = {
    "implemented": ("success", "Implemented"),
    "partial": ("warning", "Partly implemented"),
    "n/a": ("info", "Dropped in azMUD"),
    "missing": ("failure", "Not implemented yet"),
}


def md_escape(text: str) -> str:
    return text.replace("|", "\\|")


def render_entry(e: Entry) -> str:
    meta = e.meta
    title = e.name
    summary = (meta.get("summary") or e.note or "").strip()
    syntax = meta.get("syntax") or []
    if isinstance(syntax, str):
        syntax = [syntax]
    cats = meta.get("categories") or ["Uncategorised"]
    out = [
        "---",
        f"title: \"{title}\"",
        f"description: {json.dumps(summary or title)}",
        "---",
        "",
        f"# {title}",
        "",
    ]
    badges = []
    if e.azmud:
        badges.append('<span class="azmud-badge azmud-badge--ext" title="Not in cMUD 3.34: added by azMUD">azMUD extension</span>')
    kind, label = STATUS.get(e.status, ("info", e.status))
    if e.status != "implemented":
        badges.append(f'<span class="azmud-badge azmud-badge--{kind}">{label}</span>')
    if badges:
        out += [" ".join(badges), ""]
    if summary:
        out += [summary, ""]
    def code(t: str) -> str:
        return f"<code>{html.escape(t)}</code>"

    rows = []
    if syntax:
        rows.append(("Syntax", "<br>".join(code(s) for s in syntax)))
    if e.abbrev and e.abbrev != e.name:
        rows.append(("Shortest form", code(e.abbrev)))
    if e.aliases:
        rows.append(("Also", ", ".join(code(a) for a in e.aliases)))
    rows.append(("Category", ", ".join(f'<a href="../#{slug_cat(c)}">{html.escape(c)}</a>' for c in cats)))
    out += ['<table class="azmud-meta">', *(f"<tr><th>{k}</th><td>{v}</td></tr>" for k, v in rows), "</table>", ""]
    if e.status == "n/a":
        # A cMUD command or function azMUD does not have: the page stays, so imported scripts and searches find why.
        reason = f"{e.note[0].upper()}{e.note[1:]}." if e.note else ""
        out += [f'!!! info "{label}"',
                f"    azMUD accepts this cMUD {e.kind} so imported scripts still load, but it does "
                f"nothing beyond a one-time message. {reason} See [what azMUD leaves out](../../getting-started/not-in-azmud.md).", ""]
    elif e.status != "implemented" and e.note:
        out += [f'!!! {"warning" if e.status in ("partial", "missing") else "info"} "{label}"', f"    {e.note}", ""]
    if e.written:
        out += [e.body, ""]
    else:
        out += [
            '!!! note "This page has not been written yet"',
            f"    {e.note or 'See the cMUD documentation for this ' + e.kind + '.'}",
            "",
        ]
    related = meta.get("related") or []
    if related:
        out += ["## See also", "", " · ".join(f"[[{r}]]" for r in related), ""]
    return "\n".join(out)


def slug_cat(c: str) -> str:
    return re.sub(r"[^a-z0-9]+", "-", c.lower()).strip("-")


def render_index(kind: str, entries: list[Entry]) -> str:
    folder = "commands" if kind == "command" else "functions"
    noun = "Commands" if kind == "command" else "Functions"
    intro = SRC_REF / f"{folder}-index.md"
    out = [f"# {noun}", ""]
    if intro.exists():
        out += [intro.read_text(encoding="utf-8").strip(), ""]
    out += [f"## A–Z", "", f"| {noun[:-1]} | What it does |", "|---|---|"]
    for e in sorted(entries, key=lambda x: x.name.lstrip("#%").lower()):
        summary = (e.meta.get("summary") or e.note or "").strip()
        extra = " <span class=\"azmud-badge azmud-badge--ext\">azMUD</span>" if e.azmud else ""
        if e.status not in ("implemented",):
            extra += f" <span class=\"azmud-badge azmud-badge--{STATUS.get(e.status, ('info',))[0]}\">{e.status}</span>"
        out.append(f"| [`{e.name}`]({e.slug}.md){extra} | {md_escape(summary)} |")
    cats: dict[str, list[Entry]] = {}
    for e in entries:
        for c in e.meta.get("categories") or ["Uncategorised"]:
            cats.setdefault(c, []).append(e)
    out += ["", "## By category", ""]
    for c in sorted(cats, key=lambda x: (x == "Uncategorised", x.lower())):
        out += [f"### {c} {{ #{slug_cat(c)} }}", "",
                " · ".join(f"[`{e.name}`]({e.slug}.md)" for e in sorted(cats[c], key=lambda x: x.name.lower())), ""]
    return "\n".join(out)


def render_variables(rows: list[list[str]]) -> str:
    intro = SRC_REF / "variables-index.md"
    out = ["# Predefined variables", ""]
    if intro.exists():
        out += [intro.read_text(encoding="utf-8").strip(), ""]
    out += ["| Variable | Meaning |", "|---|---|"]
    for row in rows:
        name, status, note = (row + ["", "", ""])[:3]
        badge = "" if status == "implemented" else f" <span class=\"azmud-badge azmud-badge--info\">{status}</span>"
        out.append(f"| `{md_escape(name)}`{badge} | {md_escape(note)} |")
    return "\n".join(out)


# ------------------------------------------------------------------------------------------------------------ main

def main() -> int:
    strict = "--strict" in sys.argv
    problems: list[str] = []
    entries = load_catalogue()
    for row in load_variables():
        for v in row[0].split(","):
            v = v.strip().lower()
            if v.startswith("%") and ".." not in v:
                VARIABLES.add(v)
    load_sources(entries, problems)
    lookup = resolver(entries)

    # Built in a folder of its own and swapped in at the end, so that two builds at once (or a preview server reading
    # the tree) never see a half-written tree.
    check_only = "--check" in sys.argv
    final = OUT
    OUT_TMP = OUT.parent / f".docs-{os.getpid()}"
    shutil.rmtree(OUT_TMP, ignore_errors=True)
    shutil.copytree(SRC_DOCS, OUT_TMP)
    globals()["OUT"] = OUT_TMP

    for kind in ("command", "function"):
        group = [e for e in entries.values() if e.kind == kind]
        folder = OUT / "reference" / ("commands" if kind == "command" else "functions")
        folder.mkdir(parents=True, exist_ok=True)
        for e in group:
            (OUT / e.path).write_text(resolve_links(render_entry(e), e.path, lookup, problems), encoding="utf-8")
        index = f"reference/{folder.name}/index.md"
        (OUT / index).write_text(resolve_links(render_index(kind, group), index, lookup, problems), encoding="utf-8")
    (OUT / "reference" / "variables.md").write_text(render_variables(load_variables()), encoding="utf-8")

    # The shorthand links in the guides and tutorials, and the paths in raw <video> tags.
    for path in OUT.rglob("*.md"):
        rel = path.relative_to(OUT).as_posix()
        if rel.startswith("reference/commands/") or rel.startswith("reference/functions/"):
            continue
        text = path.read_text(encoding="utf-8")
        new = resolve_links(text, rel, lookup, problems) if "[[" in text else text
        if "<video" in new and path.name != "index.md":
            new = fix_media_paths(new)
        if new != text:
            path.write_text(new, encoding="utf-8")

    if check_only:
        shutil.rmtree(OUT_TMP, ignore_errors=True)
    else:
        old_tree = final.parent / f".old-{os.getpid()}"
        if final.exists():
            try:
                final.rename(old_tree)
            except OSError:
                shutil.rmtree(final, ignore_errors=True)
        OUT_TMP.rename(final)
        shutil.rmtree(old_tree, ignore_errors=True)

    unwritten = sorted(e.name for e in entries.values() if not e.written)
    total = len(entries)
    print(f"reference: {total - len(unwritten)}/{total} pages written; {len(unwritten)} still to write")
    if unwritten and "--list-missing" in sys.argv:
        print("  " + " ".join(unwritten))
    for p in problems:
        print("problem:", p)
    return 1 if strict and (problems or unwritten) else 0


if __name__ == "__main__":
    sys.exit(main())
