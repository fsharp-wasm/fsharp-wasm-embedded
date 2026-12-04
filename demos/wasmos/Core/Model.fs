/// The model of WasmOS: a small desktop that looks like Windows, macOS, Android or a Linux desktop, from one program.
///
/// Everything here is a pure function of a message and a state, and what has to happen in the world (a timed computation, a message to a page) is data (`Effect`): the same module runs under .NET
/// (the tests) and as WebAssembly GC (the demo).  What the four systems share is the model; what makes them look different is the skin, a few numbers and the CSS of the page.
///
/// The apps of the shell are windows of this program.  The **hosted** apps (`Apps`) are programs of their own, each a process under the kernel of `FSharp.Wasm.Actors`: the window shows the
/// process (a frame), the kernel numbers its mail, a ping that a hung page does not answer makes the watchdog end it, and its supervisor starts it again, from the state it handed over.
/// The model only says what the kernel decided (`Post`, and what the frame of a process is); the page of the shell is the world that carries it out.
module WasmOs.Model

open FSharp.Wasm.Actors
open WasmOs.Apps

type Skin =
    | Windows
    | MacOs
    | Android
    | Linux

/// One window.  Position and size are in the pixels of the desktop; a maximised window ignores them (the skin's CSS fills the desktop).
type Win =
    { Id: int
      App: App
      X: int
      Y: int
      W: int
      H: int
      /// the stacking order: the highest of the windows that are not minimised has the focus
      Z: int
      Minimized: bool
      Maximized: bool
      /// the process of a hosted app, 0 for an app of the shell
      Pid: int }

/// What a pressed pointer is doing: the position it started at and the geometry of the window then, so that every move is computed from the start and not accumulated.
type Gesture =
    | Idle
    | Moving of id: int * px: int * py: int * wx: int * wy: int
    | Resizing of id: int * px: int * py: int * w: int * h: int

type Prime = { Limit: int; Count: int; Ms: float }

/// How often the shell asks a process whether it is alive, and how long a module may take to start (the budget of a message is the manifest's).
let pingEveryMs : int64 = 1000L
let startBudgetMs : int64 = 15000L

type Model =
    { Skin: Skin
      Dark: bool
      Accent: string
      Wins: Win list
      NextId: int
      NextZ: int
      Gesture: Gesture
      MenuOpen: bool
      /// minutes since midnight, local time (the browser tells)
      Minutes: int
      Notes: string
      TodoInput: string
      Todos: (int * string * bool) list
      NextTodo: int
      Prime: Prime option
      /// the processes of the hosted apps; their messages are the kinds of `Wire` (a ping)
      Kernel: Kernel<string>
      /// the clock of the kernel in ms (the page tells with `Pulse` and with what a frame says)
      Now: int64
      NextPing: int64
      /// the state of an earlier life of a process, to be handed to its page once it says it is up
      Restoring: (int * string) list
      /// what the kernel told about the processes, newest first
      Notices: (int * Notice) list }

type Msg =
    | SetSkin of Skin
    | ToggleDark
    | SetAccent of string
    | Open of App
    | Launch of App
    | Close of int
    | Minimize of int
    | ToggleMaximize of int
    | Focus of int
    | PressTitle of id: int * x: int * y: int
    | PressGrip of id: int * x: int * y: int
    | PointerMove of x: int * y: int
    | PointerUp
    | ToggleMenu
    | CloseMenu
    | Home
    | Back
    | Recents
    | Tick of minutes: int
    | NotesChanged of string
    | TodoInput of string
    | AddTodo
    | ToggleTodo of int
    | RemoveTodo of int
    | RunPrimes of int
    | PrimesDone of limit: int * count: int * ms: float
    /// the clock of the page, in ms: the watchdog looks at every process, and the idle ones are pinged
    | Pulse of nowMs: int64
    /// what the frame of a process said (`Wire`), and when
    | FrameSaid of pid: int * text: string * nowMs: int64
    /// end the process of this window and start it again (what the Task Manager's button asks for)
    | Restart of int
    /// a process the supervisor gave up on: start the window's app again, from its `init`
    | Revive of int

/// What the world has to do for the model.
type Effect =
    /// the timed computation of the Primes app
    | CountPrimes of limit: int
    /// say something to the page of this process
    | Post of pid: int * text: string
    /// listen to the frame of this process (once, for the life of the process number: its frame is found by number and replaced when the process is started again)
    | Listen of pid: int

// ── the skins: what differs in numbers (the look is the CSS of the page) ──

/// The size of the screen of a skin, in pixels.
let screen (skin: Skin) : int * int =
    match skin with
    | Android -> 390, 780
    | _ -> 920, 580

let skinName (skin: Skin) : string =
    match skin with
    | Windows -> "Windows"
    | MacOs -> "macOS"
    | Android -> "Android"
    | Linux -> "Linux"

let skinClass (skin: Skin) : string =
    match skin with
    | Windows -> "windows"
    | MacOs -> "macos"
    | Android -> "android"
    | Linux -> "linux"

let skins : Skin list = [ Windows; MacOs; Android; Linux ]

let appTitle (app: App) : string = (manifest app).Title
let appClass (app: App) : string = (manifest app).Class

let accents : string list = [ "#0a84ff"; "#8e44ad"; "#e67e22"; "#16a085" ]

/// Primes below `limit`, by the sieve of Eratosthenes: the work of the Primes app (a few milliseconds for a million, in the module).
let countPrimes (limit: int) : int =
    if limit < 2 then 0
    else
        let composite = Array.zeroCreate<bool> (limit + 1)
        let mutable count = 0
        for i in 2 .. limit do
            if not composite.[i] then
                count <- count + 1
                if i <= limit / i then
                    let mutable j = i * i
                    while j <= limit do
                        composite.[j] <- true
                        j <- j + i
        count

/// Milliseconds with one decimal, as text (F#'s `string` of a float can be `5E-05`).
let formatMs (ms: float) : string =
    let tenths = int64 (ms * 10.0 + 0.5)
    string (tenths / 10L) + "." + string (tenths % 10L)

/// The words of a text: runs of characters that are not blank.
let wordCount (text: string) : int =
    let mutable words = 0
    let mutable inside = false
    for i in 0 .. text.Length - 1 do
        let c = text.[i]
        let blank = c = ' ' || c = '\n' || c = '\t' || c = '\r'
        if blank then inside <- false
        elif not inside then
            inside <- true
            words <- words + 1
    words

let init : Model =
    { Skin = Windows
      Dark = false
      Accent = "#0a84ff"
      Wins = []
      NextId = 1
      NextZ = 1
      Gesture = Idle
      MenuOpen = false
      Minutes = 9 * 60 + 41
      Notes = "Welcome to WasmOS.\n\nOne program, four looks: change the system in Settings, or with the buttons above the screen.\nThe windows, the menu and the apps are the same in all of them."
      TodoInput = ""
      Todos = [ 1, "Compile F# to WebAssembly GC", true; 2, "Run it as a desktop", false ]
      NextTodo = 3
      Prime = None
      Kernel = Kernel.create startBudgetMs
      Now = 0L
      NextPing = pingEveryMs
      Restoring = []
      Notices = [] }

// ── processes ──

/// What the kernel wants done, carried into the model: the state to hand back after a restart is kept, a notice is recorded, and what is to be said to a page becomes an effect.  Starting and
/// stopping an instance is not an effect: the frame of a process is in the view while the process lives, and a new one (another key) after it was started again.
let private perform (commands: KernelCommand<string> list) (m: Model) : Model * Effect list =
    let without (pid: int) (xs: (int * string) list) = xs |> List.filter (fun (p, _) -> p <> pid)
    commands
    |> List.fold
        (fun (m: Model, fx: Effect list) c ->
            match c with
            | StartProc(pid, _, Some snap) -> { m with Restoring = (pid, snap.State) :: without pid m.Restoring }, fx
            | StartProc(pid, _, None) -> { m with Restoring = without pid m.Restoring }, fx
            | StopProc pid -> { m with Restoring = without pid m.Restoring }, fx
            | Deliver(pid, seq, kind) -> m, fx @ [ Post(pid, Wire.message seq kind) ]
            | AskSnapshot pid -> m, fx @ [ Post(pid, Wire.ask) ]
            | Notify(pid, n) -> { m with Notices = (pid, n) :: List.truncate 29 m.Notices }, fx)
        (m, [])

/// An event of the kernel at `now`, and what follows from it.
let private kernelStep (now: int64) (event: KernelEvent<string>) (m: Model) : Model * Effect list =
    let k, cs = Kernel.update now event m.Kernel
    perform cs { m with Kernel = k }

let private spec (app: App) : Spec =
    let mf = manifest app
    { Spec.make mf.Class { Name = mf.Class; Version = 1 } with BudgetMs = mf.BudgetMs }

/// A process is there to be shown: it is starting or running (a frame is in the window), not given up.
let alive (p: Proc<string>) : bool = p.Status <> ProcStatus.Stopped

let procOf (m: Model) (w: Win) : Proc<string> option = if w.Pid = 0 then None else Kernel.tryFind w.Pid m.Kernel

let noticeText (n: Notice) : string =
    match n with
    | Notice.Trapped -> "trapped"
    | Notice.Killed -> "ended"
    | Notice.TimedOut -> "did not answer in time"
    | Notice.Restarted -> "started again"
    | Notice.GivenUp -> "given up"
    | Notice.Upgraded -> "upgraded"
    | Notice.UpgradeRefused -> "upgrade refused"

/// A row of the Task Manager: a window and what is known of its process (nothing, for an app of the shell).
type ProcRow =
    { WinId: int
      App: App
      /// 0 for an app of the shell
      Pid: int
      State: string
      Restarts: int
      Handled: int
      /// messages that were being handled when the process died, and messages pushed out of its full mailbox
      Lost: int
      /// how long the last message took, in ms
      LastMs: int64
      /// what the kernel said last about it
      Last: string }

let processes (m: Model) : ProcRow list =
    m.Wins
    |> List.map (fun w ->
        match procOf m w with
        | Some p ->
            { WinId = w.Id; App = w.App; Pid = p.Pid; State = Kernel.statusText p.Status; Restarts = p.Restarts; Handled = p.Handled; Lost = p.Dropped + p.Overflowed
              LastMs = p.LastMs
              Last = m.Notices |> List.tryFind (fun (pid, _) -> pid = p.Pid) |> Option.map (snd >> noticeText) |> Option.defaultValue "" }
        | None ->
            { WinId = w.Id; App = w.App; Pid = 0; State = "in the shell"; Restarts = 0; Handled = 0; Lost = 0; LastMs = 0L; Last = "" })

// ── windows ──

let private mapWin (id: int) (f: Win -> Win) (m: Model) : Model =
    { m with Wins = m.Wins |> List.map (fun w -> if w.Id = id then f w else w) }

let private find (id: int) (m: Model) : Win option = m.Wins |> List.tryFind (fun w -> w.Id = id)

/// The window that has the focus: the highest of those that are not minimised.
let focused (m: Model) : Win option =
    m.Wins |> List.filter (fun w -> not w.Minimized) |> List.sortByDescending (fun w -> w.Z) |> List.tryHead

let private bump (id: int) (m: Model) : Model =
    let m' = mapWin id (fun w -> { w with Z = m.NextZ; Minimized = false }) m
    { m' with NextZ = m.NextZ + 1 }

let private clamp (lo: int) (hi: int) (v: int) : int = max lo (min hi v)

/// Open an app: its window comes to the front when it is open already; otherwise a window opens, and a hosted app gets a process of its own (the page listens to its frame).
let private openApp (app: App) (m: Model) : Model * Effect list =
    match m.Wins |> List.tryFind (fun w -> w.App = app) with
    | Some w -> bump w.Id m, []
    | None ->
        let n = List.length m.Wins
        let width, height = (manifest app).Size
        let sw, sh = screen m.Skin
        let kernel, pid = if isHosted app then (let k, pid, _ = Kernel.spawn m.Now (spec app) m.Kernel in k, pid) else m.Kernel, 0
        let win =
            { Id = m.NextId; App = app; X = clamp 0 (max 0 (sw - width)) (130 + 34 * (n % 6)); Y = clamp 0 (max 0 (sh - height - 60)) (40 + 30 * (n % 6))
              W = width; H = height; Z = m.NextZ; Minimized = false; Maximized = false; Pid = pid }
        { m with Wins = m.Wins @ [ win ]; NextId = m.NextId + 1; NextZ = m.NextZ + 1; Kernel = kernel }, (if pid <> 0 then [ Listen pid ] else [])

/// A press on a launcher item: a window that is in front goes away, one that is behind or minimised comes to the front, none is opened.
let private launch (app: App) (m: Model) : Model * Effect list =
    match m.Wins |> List.tryFind (fun w -> w.App = app), focused m with
    | Some w, Some f when f.Id = w.Id && m.Skin <> Android -> mapWin w.Id (fun w -> { w with Minimized = true }) m, []
    | _ -> openApp app m

/// A window goes, and its process with it: the kernel stops the instance and forgets the process.
let private closeWin (id: int) (m: Model) : Model * Effect list =
    match find id m with
    | None -> m, []
    | Some w ->
        let m1 = { m with Wins = m.Wins |> List.filter (fun x -> x.Id <> id) }
        if w.Pid = 0 then m1, [] else kernelStep m.Now (KernelEvent.Close w.Pid) m1

/// Time has passed: the watchdog ends what holds a message too long, and each process that is idle is pinged, so that one whose page does not answer is found within a budget.
let private pulse (now: int64) (m: Model) : Model * Effect list =
    let m1, fx1 = kernelStep now KernelEvent.Tick { m with Now = now }
    if now < m1.NextPing then m1, fx1
    else
        let idle = m1.Kernel.Procs |> List.filter (fun p -> p.Status = ProcStatus.Idle) |> List.map (fun p -> p.Pid)
        idle
        |> List.fold
            (fun (m: Model, fx: Effect list) pid ->
                let m', f = kernelStep now (KernelEvent.Send(pid, Wire.ping)) m
                m', fx @ f)
            ({ m1 with NextPing = now + pingEveryMs }, fx1)

/// What a frame said, as an event of its process; the state of the life before is handed back to a page that was started again as soon as it says it is up.
let private frameSaid (pid: int) (text: string) (now: int64) (m: Model) : Model * Effect list =
    let m0 = { m with Now = now }
    let event =
        match Wire.decode text with
        | Wire.Up -> Some(KernelEvent.Up pid)
        | Wire.Handled seq -> Some(KernelEvent.Handled(pid, seq))
        | Wire.Checkpoint state -> Some(KernelEvent.Checkpointed(pid, { Schema = 1; State = state }))
        | Wire.Crashed _ -> Some(KernelEvent.Crashed pid)
        | Wire.Noise -> None
    match event with
    | None -> m0, []
    | Some e ->
        let m1, fx = kernelStep now e m0
        match e, m1.Restoring |> List.tryFind (fun (p, _) -> p = pid), Kernel.tryFind pid m1.Kernel with
        | KernelEvent.Up _, Some(_, state), Some p when Kernel.isRunning p ->
            { m1 with Restoring = m1.Restoring |> List.filter (fun (q, _) -> q <> pid) }, fx @ [ Post(pid, Wire.restore state) ]
        | _ -> m1, fx

let update (msg: Msg) (m: Model) : Model * Effect list =
    let plain (m': Model) = m', []
    match msg with
    | SetSkin skin -> plain { m with Skin = skin; MenuOpen = false; Gesture = Idle }
    | ToggleDark -> plain { m with Dark = not m.Dark }
    | SetAccent a -> plain { m with Accent = a }
    | Open app -> openApp app { m with MenuOpen = false }
    | Launch app -> launch app { m with MenuOpen = false }
    | Close id -> closeWin id { m with Gesture = Idle }
    | Minimize id -> plain (mapWin id (fun w -> { w with Minimized = true }) m)
    | ToggleMaximize id -> plain (bump id (mapWin id (fun w -> { w with Maximized = not w.Maximized }) m))
    // a press inside a window brings it to the front; a minimised window is not pressed on (its own button's click reaches here after it was minimised): it comes back by the launcher
    | Focus id -> plain (match find id m with Some w when not w.Minimized && (focused m |> Option.map (fun f -> f.Id)) <> Some id -> bump id m | _ -> m)
    | PressTitle(id, x, y) ->
        plain (match find id m with
               | Some w -> { bump id m with Gesture = Moving(id, x, y, w.X, w.Y); MenuOpen = false }
               | None -> m)
    | PressGrip(id, x, y) ->
        plain (match find id m with
               | Some w -> { bump id m with Gesture = Resizing(id, x, y, w.W, w.H) }
               | None -> m)
    | PointerMove(x, y) ->
        let sw, sh = screen m.Skin
        plain (match m.Gesture with
               | Moving(id, px, py, wx, wy) ->
                   mapWin id (fun w -> { w with X = clamp (120 - w.W) (sw - 120) (wx + x - px); Y = clamp 0 (sh - 90) (wy + y - py) }) m
               | Resizing(id, px, py, w0, h0) ->
                   mapWin id (fun w -> { w with W = clamp 240 (sw - w.X) (w0 + x - px); H = clamp 160 (sh - w.Y) (h0 + y - py) }) m
               | Idle -> m)
    | PointerUp -> plain { m with Gesture = Idle }
    | ToggleMenu -> plain { m with MenuOpen = not m.MenuOpen }
    | CloseMenu -> plain { m with MenuOpen = false }
    | Home -> plain { m with Wins = m.Wins |> List.map (fun w -> { w with Minimized = true }); MenuOpen = false }
    | Back ->
        (match focused m with
         | Some w -> closeWin w.Id { m with MenuOpen = false }
         | None -> plain { m with MenuOpen = false })
    | Recents ->
        // the window that has been in the back the longest comes to the front
        plain (match m.Wins |> List.sortBy (fun w -> w.Z) |> List.tryHead with
               | Some w -> bump w.Id { m with MenuOpen = false }
               | None -> m)
    | Tick minutes -> plain { m with Minutes = minutes }
    | NotesChanged s -> plain { m with Notes = s }
    | TodoInput s -> plain { m with TodoInput = s }
    | AddTodo ->
        let text = m.TodoInput.Trim()
        if text = "" then plain m
        else plain { m with Todos = m.Todos @ [ m.NextTodo, text, false ]; NextTodo = m.NextTodo + 1; TodoInput = "" }
    | ToggleTodo id -> plain { m with Todos = m.Todos |> List.map (fun (i, t, d) -> if i = id then i, t, not d else i, t, d) }
    | RemoveTodo id -> plain { m with Todos = m.Todos |> List.filter (fun (i, _, _) -> i <> id) }
    | RunPrimes limit -> m, [ CountPrimes limit ]
    | PrimesDone(limit, count, ms) -> plain { m with Prime = Some { Limit = limit; Count = count; Ms = ms } }
    | Pulse now -> pulse now m
    | FrameSaid(pid, text, now) -> frameSaid pid text now m
    | Restart id ->
        (match find id m with
         | Some w when w.Pid <> 0 -> kernelStep m.Now (KernelEvent.Kill w.Pid) m
         | _ -> plain m)
    | Revive id ->
        (match find id m with
         | Some w when w.Pid <> 0 ->
             let k0, _ = Kernel.update m.Now (KernelEvent.Close w.Pid) m.Kernel
             let k1, pid, _ = Kernel.spawn m.Now (spec w.App) k0
             { mapWin id (fun x -> { x with Pid = pid }) m with Kernel = k1 }, [ Listen pid ]
         | _ -> plain m)
