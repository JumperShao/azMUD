---
title: azMUD
description: The cross-platform MUD client that carries on cMUD and zMUD. Guides, tutorials and the complete zScript reference.
hide:
  - navigation
  - toc
---

<div class="azmud-hero" markdown>
![azMUD](assets/logo.png)
<div markdown>
# azMUD

**A MUD client for macOS, Windows and Linux that carries on from cMUD and zMUD.** Your aliases, triggers, scripts and
maps come with you, and they keep working.
</div>
</div>

![azMUD connected to a MUD, with the map docked beside the output](images/shots/main-window.png){ .shot }

## Start here

<div class="azmud-cards" markdown>

<a class="azmud-card" href="getting-started/" markdown>
**Getting started**
Install azMUD, open your first session and find your way around the window.
</a>

<a class="azmud-card" href="getting-started/importing/" markdown>
**Coming from cMUD or zMUD**
Bring your packages, settings and maps across.
</a>

<a class="azmud-card" href="tutorials/" markdown>
**Tutorials**
Step-by-step: your first trigger, an auto-healer, a chat window, a mapped area.
</a>

<a class="azmud-card" href="guides/" markdown>
**Guides**
Aliases, triggers, variables, events, buttons, windows, logging and more.
</a>

<a class="azmud-card" href="mapper/" markdown>
**The mapper**
Follow your character, edit the map and speedwalk anywhere.
</a>

<a class="azmud-card" href="scripting/" markdown>
**Scripting**
The zScript language from the ground up, plus Lua and the Claude assistant.
</a>

<a class="azmud-card" href="reference/" markdown>
**Reference**
Every command and function, one page each, with examples.
</a>

</div>

## What azMUD does

- **Runs your cMUD scripts.** azMUD's zScript engine is compatible with cMUD 3.34: every command and function is
  there, with the differences listed on each [reference](reference/index.md) page.
- **Imports what you have.** cMUD packages and session folders, zMUD settings, and cMUD maps open as they are.
- **Maps for you.** The [mapper](mapper/index.md) follows you by GMCP, MXP or the room text. It speedwalks with
  your MUD's own run command, and stops at mazes and Pause rooms.
- **Automates with triggers, aliases, variables and events** in a package editor modelled on cMUD's.
- **Docks everything.** The map, named windows, the package editor and the status bar dock where you want them.
- **Speaks the protocols:** GMCP, MXP, MSDP, MCCP, MSP, ATCP, telnet and TLS.
- **Helps you write scripts.** The optional Claude assistant can write triggers for you, test them and explain old
  scripts.

<video class="shot" src="media/walk.mp4" poster="media/walk.png" controls muted loop playsinline></video>

*Double-click a room and azMUD walks there, one step at a time, following the MUD's output.*
