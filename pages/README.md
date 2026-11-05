# azMUD's documentation site

The source of azMUD's online documentation (guides, tutorials, the mapper, scripting and the complete zScript
reference), built with [MkDocs Material](https://squidfunk.github.io/mkdocs-material/) and published with GitHub Pages.

```
pages/
├── mkdocs.yml            site settings and the navigation
├── build.sh              build or preview the site (Docker, or a local virtualenv)
├── docs/                 the hand-written pages, images and videos
│   ├── getting-started/  guides/  mapper/  scripting/  tutorials/  reference/ (landing page only)
│   ├── images/shots/     screenshots (generated: see "Screenshots and recordings")
│   ├── media/            recordings, .mp4 + poster .png (generated)
│   └── assets/           logo and stylesheet
├── reference/            one curated page per zScript command and function (see reference/README.md)
├── tools/
│   ├── gen_reference.py  renders the reference pages and indexes, resolves [[#NAME]] links
│   ├── shots.sh          regenerates every screenshot and recording
│   └── encode.sh         turns recorded frames into .mp4 videos (ffmpeg)
├── SHOTS.md              the list of screenshots and recordings, and what each must show
└── .build/, site/        generated (git-ignored)
```

## Building and previewing

```sh
pages/build.sh            # builds pages/site (open pages/site/index.html)
pages/build.sh serve      # live preview on http://localhost:8000 (rebuilds as you edit)
pages/build.sh --strict   # what CI should run: fails on missing reference pages, broken links or warnings
```

`build.sh` uses Docker (`squidfunk/mkdocs-material:9`) when Docker is running, and otherwise creates a virtualenv in
`pages/.venv` from `requirements.txt` (Python 3.10+). Every build first runs `tools/gen_reference.py`, which copies
`docs/` to `.build/docs`, renders the reference into it and resolves the shorthand links; MkDocs then builds
`.build/docs`. Edit files in `docs/` and `reference/`, never in `.build/`.

## Writing pages

- Guides, tutorials and the other sections are Markdown files in `docs/<section>/`. Add a new page to `nav:` in
  `mkdocs.yml`. The site uses Material's admonitions (`!!! tip`), tabs, keys (`++ctrl+s++`) and card grids
  (see `docs/index.md`).
- Link a command or function with `[[#WALK]]`, `[[%roomtype]]` or `[[%roomtype|other text]]`: the build turns it into
  a link to its reference page from wherever the page is, accepts cMUD abbreviations (`[[#VAR]]`), links predefined
  variables (`[[%i]]`) to the variables page, and reports anything it cannot resolve.
- Describe what azMUD does, with the names its windows and menus use. When in doubt, read the code
  (`src/AzMud.App/Views/*.axaml` for labels) or the component READMEs; never document a feature from memory of cMUD.
- Style: plain, direct English, second person, short paragraphs, no marketing words.

## The reference

One file per command and function in `reference/commands/` and `reference/functions/`, with a short front matter
(summary, syntax, categories, related) and a body. `reference/README.md` is the full guide for writing them.

The list of commands and functions, their shortest abbreviations and their implementation status come from
`docs/status/zscript-coverage.md`, which the engine's tests generate from its own tables. So when the engine changes:

1. Regenerate the coverage file: `AZMUD_UPDATE_COVERAGE=1 dotnet test tests/AzMud.ZScript.Tests --filter CoverageDocumentIsCurrent`.
2. `python3 pages/tools/gen_reference.py --list-missing` lists every command or function without a page (they still
   get a "not written yet" page, so the reference never has holes); write the missing ones.
3. Update the pages of anything whose behaviour changed, and its `## Differences from cMUD` section.

`--check` validates without writing (handy while someone else is building); `--strict` makes problems fatal.

## Screenshots and recordings

Every image in `docs/images/shots/` and every video in `docs/media/` is generated from the **real app**, rendered
headless (no screen, no other windows, identical on every machine), by opt-in tests in
`tests/AzMud.App.Tests/DocShots/`:

| File | What it holds |
|---|---|
| `DemoWorld.cs` | The demo world, Riverbend: rooms, coloured room types, a maze, a Pause room, a recall portal; served by the built-in loopback MUD with GMCP |
| `DemoPackage.cs` | The demo settings: aliases, triggers, variables, an event, a macro, a button, a path |
| `DocShotTests.cs` | One scene per screenshot (or a few related ones) |
| `DocRecordingTests.cs` | The recordings: frames captured while something happens |
| `DocTutorialShotTests.cs` | The tutorials' step screenshots, in the default Loopback Town world |

Regenerate them all, or the scenes whose names contain a word:

```sh
pages/tools/shots.sh          # every screenshot and recording (a minute or two)
pages/tools/shots.sh Map      # only the scenes with "Map" in their name
```

`shots.sh` builds the test project, runs the scenes with `AZMUD_DOCSHOTS=1` (the scenes skip themselves otherwise, so
the normal test run is unaffected), and runs `tools/encode.sh`, which encodes the frames in `pages/.build/frames/` to
H.264 `.mp4` files with a poster image, using `ffmpeg` if it is installed or the `linuxserver/ffmpeg` Docker image.
Set `AZMUD_DOCSHOTS_DIR=/some/dir` to write the screenshots somewhere else (to compare before replacing them).

To add a screenshot: add its row to `SHOTS.md`, write the scene in `DocShotTests.cs` (copy a neighbour: start a
session with `StartAsync()`, set up the state, `Save(window, "name.png")`), run `pages/tools/shots.sh <SceneName>`,
look at the image, and reference it from the page as `![What it shows](../images/shots/name.png){ .shot }`. For a
recording, add a test to `DocRecordingTests.cs` using `RecordAsync(window, "name", async () => { ... })` and embed it
with `<video class="shot" src="../media/name.mp4" poster="../media/name.png" controls muted loop playsinline></video>`.

Screenshots of the real macOS window chrome (for a release announcement, say) can be taken by hand with
`screencapture -o -w shot.png`, which captures only the window you click, so other windows never appear.

## Checking the site

- `pages/build.sh --strict` — no broken links, no missing pages, no warnings.
- Look at it: `pages/build.sh serve`, or for a quick visual pass of the main pages in a real browser, headless:

  ```sh
  pages/build.sh && docker run --rm -v "$PWD/pages:/pages" -w /pages mcr.microsoft.com/playwright/python:v1.50.0-noble \
    sh -c "pip install -q playwright==1.50.0 && python3 tools/check_site.py"
  ```

  `tools/check_site.py` opens every page of the built site, fails on console errors and broken images, and saves
  screenshots of the key pages in light and dark themes to `pages/.build/site-shots/`.

## Publishing

`.github/workflows/pages.yml` builds the site with `--strict` and deploys it to GitHub Pages. It runs only when started
by hand (Actions › Docs site › Run workflow), so it does not use Actions minutes on every push. Enable Pages once in the
repository settings (Settings › Pages › Source: GitHub Actions).
