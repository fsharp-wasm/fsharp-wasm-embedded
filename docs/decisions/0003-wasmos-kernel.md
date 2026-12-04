# 0003. WasmOS runs its hosted apps as processes under a kernel

Status: **built for the first step of 0002**, 2026-12-04. Decided by the maintainer's request ("get some inspiration of design and software architecture for our OS from
[DbgOS](https://www.timdbg.com/posts/dbgos-actor-model/); improve our OS to host all our applications"); the open items at the end are his to decide.

## What we took from DbgOS, and what we did with it

The article's operating system is a set of small programs under an actor model: every program is described by a manifest, handles one message at a time, and a supervisor that can end and start it again
is what keeps one broken program from taking the desktop with it. We read it as seven rules and put each where it belongs in our stack (the lower layer first, nothing written twice):

| Rule | Where it is here |
|---|---|
| An app is described by a **manifest**, not by code in the shell | `Core/Apps.fs`: title, class, icon glyph, window size, URL, the time budget of a message. Adding an app is adding a line |
| State and effects as data (TEA): the shell decides, the world carries out | `Core/Model.fs` returns `Effect`s (`Post`, `Listen`, `CountPrimes`); the page of the shell runs them. The model runs under .NET in the tests |
| **One message at a time**, numbered, answered by its number | `Kernel` of `FSharp.Wasm.Actors` (fsharp-wasm-core): a process holds one message; an answer of an earlier life or a second answer does nothing |
| A **watchdog** that ends what does not answer, and a supervisor that starts it again | `Kernel.update` with `Tick`: a message, an upgrade or a start held longer than the budget of the app ends the instance; the restart policy is the supervisor's (one failure drops the suspect message, the mail is kept, a process that fails more often than allowed within the window is given up) |
| A **versioned snapshot** that makes a restart or a swap keep the state | the page says its state (`checkpoint`, unasked, after a change); a restart sends it back once (`restore`); a state that has failed its owner twice in a row is not given back |
| Even the **UI is an actor**: a window shows a process | a hosted app is a same-origin `iframe` with a module of its own; the window is its surface, the process table (Task Manager) its supervisor's view |
| **Isolation by instances that can be ended from outside** | the frame is replaced, so the instance is gone and a new one starts; `Kill` is the shell's own way to end a process, counted as any other failure (the Task Manager's "Restart") |

Nothing of the kernel is new code of WasmOS: it is the pure state machine that the actor library of core now has (`Kernel`, 16 examples and a seeded world that crashes, answers late, upgrades,
ends from outside and kills by the watchdog; 203 of 203 tests of core under .NET and as WebAssembly GC, 2026-12-04). WasmOS adds the manifest, the wire to the pages and the view.

## What was built

- `Core/Apps.fs`, the registry: the five apps of the shell and nine hosted programs: eight of the platform (SCADA, PLC, Widget Editor, Accounting, Charts, Gallery, Draw, Mandelbrot) and the
  *Process lab* (a page that can trap and hang, to see what the kernel does): 14 apps, all in the menu; the desktop holds the shell's own apps and the lab.
- `Core/Wire.fs`, the contract between the shell and a page, as JSON objects `{"wasmos":1,"type":…}`: `up`, `handled`, `checkpoint`/`snapshot`, `crashed` from the page; `message`, `restore`, `ask`
  from the shell. It is decoded in the pure part (77 checks of the model under .NET, 2026-12-04, were 40).
- `Core/Model.fs`: the processes, `Pulse` (the world's clock, every 250 ms), the ping (every 1000 ms: a message like any other, so that a page that does not answer it is a hung page), the start budget
  (15 s), `Restart`, `Revive`, and the notices of the kernel in words.
- `runtime/frame.js` of fsharp-wasm-runtime: the **page agent** `window.wasmos`, active only when the page is opened with `?wasmos`. It reports `up`, `handled`, `crashed` (an uncaught error, an unhandled
  rejection), answers `ask` with the page's state and gives `restore` to the page. A page that does not know about WasmOS still runs in a window, with a process that is up and answers.
- The page of the shell finds a process's frame by its number, listens to it once, and posts to it (`Browser.Events.onFrameMessage`, `Browser.Events.postToFrame` of the runtime).
- The Task Manager is the process table: number, state, handled messages, lives, the last thing the kernel did, with Restart and End task, and the kernel's notices as a log.

Checked 2026-12-04: the model, 77 checks under .NET (`dotnet run --project demos/wasmos/Tests -c Release`, stock SDK); the module, compiled by fsharp-wasm and validated (`wasm-tools validate --features gc`);
in headless Chromium the page drives it (`tests/e2e/wasmos.mjs`, 55 checks, against the build and against the committed `site/`), among them: a hosted app runs in its own frame and its process says it is up; a
trap ends the process and the supervisor starts it again with the same number and the page has its count back; a page that stops answering is ended by the watchdog and started again with its state; Restart in the
Task Manager ends the instance and starts it again with its state; End task removes the window and its frame.

The compiler needed four fixes for this (and for the actors library under it); each has a test of its own in its QuickTest that fails without the fix: `unit` in an option, in a tuple, in the field of a
record or class, and a curried function with a `unit` parameter called through a generic function (fsharp-wasm `develop` up to `d97b690`).

## What was measured, and what it means

**An iframe is not a process boundary for time.** A busy loop of 1500 ms in a same-origin frame stalled the timer of the page of the shell for 1592 ms; in a cross-site frame (`localhost` inside `127.0.0.1`)
for 1505 ms (headless Chromium, 2026-12-04). So the frame gives *isolation of state and a module of its own that can be thrown away*, not preemption: a page that computes without returning blocks the shell
for as long as it computes, and the watchdog can only end a page that stops *answering*, which it does after its budget plus a ping (measured: 4197 to 4206 ms for the lab's 3000 ms budget and a ping every
1000 ms). The budgets in the manifest are therefore generous for the heavy programs (15 s for the Accounting grid, the Charts and the Mandelbrot, 8 s for the other programs of the platform, 3 s for the lab): a page that computes for longer on
its main thread looks hung.

The module of the shell grew from 65 to 124 kB (names stripped) by the kernel, the JSON of the wire and the process view.

## What is not done

- **Real termination of a runaway page needs a worker.** A page in a Web Worker (or a process of its own) can be terminated while it loops; that is the way the `worker-actor` demo of the runtime runs its
  processes. Putting a hosted app into a worker means its DOM has to be given up (a canvas by `OffscreenCanvas`, the DOM as patches), which is the patch stream of 0002, steps 1 to 3.
- **The patch stream and the compositor** (0002) are not built: a hosted app draws into its own frame, the shell does not compose surfaces.
- **The apps of the shell** (Notes, Todo, Primes, Task Manager, Settings) are still windows of the shell's program: their state is in its model and they end with it. Making them modules of their own is
  the work of step 3 of 0002 and does not pay until the stream exists.
- **Capabilities** (what an app may ask of the device, `apis.json`) are not checked yet.
- **State format**: the page's state is text that the page itself writes and reads (the lab keeps a number). A version in it, and a migration on a hot swap, is the page's job; the kernel has the upgrade
  (`Upgrade`: drain the message, ask for the state, swap the instance) but the shell does not offer it yet.
