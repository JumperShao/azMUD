---
summary: "Lists the running threads, names the current thread, or starts a new thread that runs commands in the background."
syntax:
  - "#THREAD"
  - "#THREAD name"
  - "#THREAD name {commands}"
categories: [Threads]
related: ["#STOP", "#SUSPEND", "#RESUME", "#WAIT", "#WAITFOR", "#WAITTHREAD", "#WAITSIGNAL", "#SIGNAL", "#SECTION", "%threadid", "%threadname"]
---

A thread is a script that runs alongside everything else. Any script that uses [[#WAIT]], [[#WAITFOR]] or another wait is a
thread while it waits, and the MUD's text and your other scripts carry on in the meantime. `#THREAD` lets you start a
thread on purpose, give threads names so you can find them, and see which ones exist.

## Parameters

| Parameter | Description |
|---|---|
| `name` | Optional. With no `commands`, it renames the thread the script is running in. With `commands`, it is the name of the new thread. |
| `commands` | Optional. The commands the new thread runs. The thread starts right after the current command line finishes. |

## Details

- With no arguments, the running threads are listed as `number: name`, with `(suspended)` after those that are suspended.
- A thread ends when its commands are done. [[#STOP]] with its name or number ends it early.
- [[%threadid]] and [[%threadname]] return the number and name of the thread that is running, and `%threadname` can set it.
- Several threads can change the same variables at the same time. Wrap the part that must not be interrupted in
  [[#SECTION]] so only one thread at a time runs it.
- [[#WAITTHREAD]] waits for another thread; [[#WAITSIGNAL]] and [[#SIGNAL]] let threads signal each other.

## Examples

```
#THREAD
```
Lists the running threads.

```
#THREAD "main"
```
Names the thread this script runs in `main`.

```
#THREAD "abc" {#WAITFOR "abc";def}
```
Starts a thread named `abc` that waits for the text `abc` from the MUD, then sends `def`.

```
#THREAD counter {#WHILE (1) {#WAIT 1000;#ADD n 1}}
#STOP counter
```
Counts up once a second in the background, until it is stopped.
