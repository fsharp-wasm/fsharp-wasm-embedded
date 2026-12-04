// The model of WasmOS under .NET: windows, focus, the gestures, the Android navigation, the apps, the processes of the hosted apps and the wire to their pages.   dotnet run --project demos/wasmos/Tests
open FSharp.Wasm.Actors
open WasmOs
open WasmOs.Apps
open WasmOs.Model

let mutable failed = 0
let check (name: string) (ok: bool) =
    printfn "%s %s" (if ok then "✓" else "✗") name
    if not ok then failed <- failed + 1

let run (msgs: Msg list) (m: Model) : Model = msgs |> List.fold (fun acc msg -> fst (update msg acc)) m
let ids (m: Model) = m.Wins |> List.map (fun w -> w.App)
let top (m: Model) = focused m |> Option.map (fun w -> w.App)
let win (app: App) (m: Model) = m.Wins |> List.find (fun w -> w.App = app)

// ── opening, focus, closing ──
let m1 = run [ Open Notes; Open Todo ] init
check "opening two apps makes two windows" (ids m1 = [ Notes; Todo ])
check "the last one opened has the focus" (top m1 = Some Todo)
check "opening an app that is open does not make another window, it brings it to the front" (let m = run [ Open Notes ] m1 in List.length m.Wins = 2 && top m = Some Notes)
check "closing the focused window gives the focus to the next one" (let m = run [ Close (win Todo m1).Id ] m1 in ids m = [ Notes ] && top m = Some Notes)
check "a press inside a window that was just minimised does not bring it back (the click of the minimise button reaches the window after it)" (
    let id = (win Todo m1).Id
    let m = run [ Minimize id; Focus id ] m1
    (win Todo m).Minimized && top m = Some Notes)
check "a press inside a window behind brings it to the front" (let m = run [ Focus (win Notes m1).Id ] m1 in top m = Some Notes)
check "a minimised window does not have the focus" (let m = run [ Minimize (win Todo m1).Id ] m1 in top m = Some Notes)
check "the menu closes when an app is opened from it" (let m = run [ ToggleMenu; Open Tasks ] init in not m.MenuOpen && ids m = [ Tasks ])

// ── the launcher: a press on the item of the window in front sends it away, as on Windows and macOS; on Android nothing is minimised ──
check "a launcher press on the window in front minimises it" (let m = run [ Open Notes; Launch Notes ] init in (win Notes m).Minimized && top m = None)
check "a launcher press on a minimised window brings it back" (let m = run [ Open Notes; Launch Notes; Launch Notes ] init in not (win Notes m).Minimized && top m = Some Notes)
check "a launcher press on a window behind brings it to the front" (let m = run [ Open Notes; Open Todo; Launch Notes ] init in top m = Some Notes)
check "a launcher press opens an app that is not open" (let m = run [ Launch Tasks ] init in ids m = [ Tasks ])
check "on Android a press on the window in front does not minimise it" (let m = run [ SetSkin Android; Open Notes; Launch Notes ] init in not (win Notes m).Minimized)

// ── gestures: moves are computed from where the press started, and stay on the screen ──
let moved = run [ PressTitle((win Notes m1).Id, 100, 100); PointerMove(130, 140) ] m1
check "dragging the title bar moves the window by the distance of the pointer" (let a, b = win Notes m1, win Notes moved in b.X = a.X + 30 && b.Y = a.Y + 40)
check "the move does not accumulate: the same position twice is the same window" (let again = run [ PointerMove(130, 140) ] moved in win Notes again = win Notes moved)
check "a press on the title bar brings the window to the front" (let m = run [ PressTitle((win Notes m1).Id, 0, 0) ] m1 in top m = Some Notes)
check "the window stays on the screen" (let m = run [ PressTitle((win Notes m1).Id, 500, 300); PointerMove(-5000, -5000) ] m1 in let w = win Notes m in w.Y = 0 && w.X + w.W >= 120)
check "releasing the pointer ends the gesture" ((run [ PointerUp ] moved).Gesture = Idle)
check "a pointer move without a press does nothing" (run [ PointerMove(10, 10) ] m1 = m1)
let resized = run [ PressGrip((win Notes m1).Id, 400, 300); PointerMove(450, 340) ] m1
check "dragging the grip resizes the window" (let a, b = win Notes m1, win Notes resized in b.W = a.W + 50 && b.H = a.H + 40)
check "a window cannot be made smaller than 240 by 160" (let m = run [ PressGrip((win Notes m1).Id, 400, 300); PointerMove(-9000, -9000) ] m1 in let w = win Notes m in w.W = 240 && w.H = 160)
check "changing the system ends a gesture" ((run [ SetSkin MacOs ] moved).Gesture = Idle)
check "maximising and back" (let id = (win Notes m1).Id in let a = run [ ToggleMaximize id ] m1 in (win Notes a).Maximized && not (win Notes (run [ ToggleMaximize id ] a)).Maximized)

// ── the Android navigation ──
let three = run [ SetSkin Android; Open Notes; Open Todo; Open Tasks ] init
check "Home minimises every window" (let m = run [ Home ] three in List.forall (fun w -> w.Minimized) m.Wins && top m = None)
check "Back closes the window in front" (let m = run [ Back ] three in ids m = [ Notes; Todo ])
check "Back with nothing open does nothing" (run [ Back ] init = init)
check "Recents brings the window that has been in the back the longest to the front" (top (run [ Recents ] three) = Some Notes)
check "Recents again goes on to the next" (top (run [ Recents; Recents ] three) = Some Todo)

// ── the skins ──
check "every skin has a size, the phone is narrow" (let w, h = screen Android in w < h && fst (screen Windows) > fst (screen Android))
check "the skins have distinct class names" (List.length (skins |> List.map skinClass |> List.distinct) = 4)
check "settings: dark and accent" (let m = run [ ToggleDark; SetAccent "#8e44ad" ] init in m.Dark && m.Accent = "#8e44ad")

// ── the apps ──
check "todo: add, toggle, remove" (
    let m = run [ TodoInput "buy milk"; AddTodo ] init
    let id = m.NextTodo - 1
    List.length m.Todos = 3 && m.TodoInput = "" && (let t = run [ ToggleTodo id ] m in t.Todos |> List.exists (fun (i, _, d) -> i = id && d)) && List.length (run [ RemoveTodo id ] m).Todos = 2)
check "todo: an empty text adds nothing" (run [ TodoInput "   "; AddTodo ] init |> fun m -> List.length m.Todos = 2)
check "notes keep what is typed" ((run [ NotesChanged "x" ] init).Notes = "x")
check "the primes below 1 000, 100 000 and 1 000 000" (countPrimes 1000 = 168 && countPrimes 100000 = 9592 && countPrimes 1000000 = 78498)
check "the primes below 0, 1, 2 and 3" (countPrimes 0 = 0 && countPrimes 1 = 0 && countPrimes 2 = 1 && countPrimes 3 = 2)
check "RunPrimes asks the world to count, and the answer is kept" (
    let m, fx = update (RunPrimes 1000) init
    fx = [ CountPrimes 1000 ] && m = init && (let r = run [ PrimesDone(1000, 168, 0.5) ] init in r.Prime = Some { Limit = 1000; Count = 168; Ms = 0.5 }))
check "formatMs: one decimal" (formatMs 0.04 = "0.0" && formatMs 2.34 = "2.3" && formatMs 12.0 = "12.0" && formatMs 0.96 = "1.0")
check "wordCount" (wordCount "" = 0 && wordCount "  one  two\nthree\t" = 3 && wordCount "x" = 1)
check "the clock is set by Tick" ((run [ Tick 615 ] init).Minutes = 615)


// ── the registry of apps ──
let hostedIds = hostedManifests |> List.map fst
check "the hosted apps have distinct ids, a page of their own that speaks the contract (?wasmos), and a budget" (
    List.length (List.distinct hostedIds) = List.length hostedIds
    && hostedManifests |> List.forall (fun (_, mf) -> mf.Url.EndsWith "?wasmos" && mf.BudgetMs >= 1000L))
check "every app has a title, a class and a size that fits the screen of the desktops" (
    apps |> List.forall (fun a -> let mf = manifest a in let w, h = mf.Size in mf.Title <> "" && mf.Class <> "" && w <= 800 && h <= 480))
check "the apps of the shell are not hosted, the others are" (builtins |> List.forall (isHosted >> not) && hostedIds |> List.forall (fun id -> isHosted (Hosted id)))
check "an app that is not in the registry is shown as such, and is not a process" (not (isHosted (Hosted "nothing")) && appTitle (Hosted "nothing") = "Unknown app")
check "a window opens on the screen, for every app and on the desktops" (
    apps |> List.forall (fun a -> let w = win a (run [ Open a ] init) in w.X >= 0 && w.Y >= 0 && w.X + w.W <= 920 && w.Y + w.H <= 580))

// ── processes: a hosted app is a process under the kernel ──
let both (msgs: Msg list) (m: Model) : Model * Effect list =
    msgs |> List.fold (fun (acc, fx) msg -> let a, f = update msg acc in a, fx @ f) (m, [])
let lab = Hosted "probe"
let say (pid: int) (now: int64) (text: string) = FrameSaid(pid, text, now)
let up pid now = say pid now """{"wasmos":1,"type":"up"}"""
let handled pid now (n: int) = say pid now (sprintf """{"wasmos":1,"type":"handled","seq":%d}""" n)
let kept pid now (s: string) = say pid now (sprintf """{"wasmos":1,"type":"checkpoint","state":"%s"}""" s)
let trapped pid now = say pid now """{"wasmos":1,"type":"crashed","why":"unreachable"}"""
let opened, openFx = both [ Open Notes; Open lab ] init
let pid0 = (win lab opened).Pid
let proc (a: App) (m: Model) = procOf m (win a m) |> Option.get
let posts (fx: Effect list) = fx |> List.choose (function Post(p, t) -> Some(p, t) | _ -> None)
let restarts (a: App) (m: Model) = (proc a m).Restarts

check "an app of the shell has no process; a hosted app has one, and the page is told to listen to its frame" (
    (win Notes opened).Pid = 0 && pid0 > 0 && openFx = [ Listen pid0 ] && procOf opened (win Notes opened) = None)
check "a process is starting until its page says it is up, then it is idle" (
    (proc lab opened).Status = ProcStatus.Starting && (proc lab (run [ up pid0 10L ] opened)).Status = ProcStatus.Idle)
check "opening a hosted app that is open does not start another process" (let m, fx = both [ Open lab ] opened in m.Kernel.Procs.Length = 1 && fx = [])
check "the process of a hosted app has the budget of its manifest" ((proc lab opened).Spec.BudgetMs = (manifest lab).BudgetMs)

// the ping: an idle process is asked once a second, and the answer is what keeps it alive
let alive0 = run [ up pid0 10L ] opened
check "no ping before the second is over" (let _, fx = both [ Pulse 500L ] alive0 in posts fx = [])
let pinged, pingFx = both [ Pulse 1000L ] alive0
check "an idle process is pinged once a second, with a number" (
    (match posts pingFx with
     | [ p, t ] -> p = pid0 && Wire.decode t = Wire.Noise && t.Contains "\"seq\":1" && t.Contains "\"ping\""
     | _ -> false)
    && (proc lab pinged).Status = ProcStatus.Busy)
check "a process that is busy is not pinged again" (let _, fx = both [ Pulse 2100L ] pinged in posts fx = [])
let answered = run [ handled pid0 1010L 1 ] pinged
check "the answer ends the message: the process is idle again, and the kernel knows how long it took" (
    let p = proc lab answered in p.Status = ProcStatus.Idle && p.Handled = 1 && p.LastMs = 10L)
check "a late or repeated answer changes nothing" (run [ handled pid0 1020L 1; handled pid0 1030L 7 ] answered |> fun m -> proc lab m = proc lab answered)
check "the next ping is a second after the last" (let _, fx = both [ Pulse 1500L; Pulse 2000L ] answered in (posts fx |> List.length) = 1)

// the watchdog: a page whose event loop is blocked does not answer
let notices (m: Model) = m.Notices |> List.map snd
let hung = run [ Pulse 1000L; Pulse 4100L ] alive0
check "a page that does not answer within its budget is ended and started again" (
    let p = proc lab hung
    p.Status = ProcStatus.Starting && p.Restarts = 1 && p.Dropped = 1 && List.contains Notice.TimedOut (notices hung) && List.contains Notice.Restarted (notices hung))
check "a page that is not up within the start budget is ended too" (let m = run [ Pulse 15500L ] opened in (proc lab m).Restarts = 1)
check "the restart keeps the window and the process number" ((win lab hung).Pid = pid0 && List.length hung.Wins = 2)

// the state: what the page hands over comes back
let kept7 = run [ up pid0 10L; kept pid0 20L "7" ] opened
let reborn, rebornFx = both [ trapped pid0 30L; up pid0 40L ] kept7
check "a trap ends the process and it starts again" ((proc lab (run [ trapped pid0 30L ] kept7)).Status = ProcStatus.Starting && List.contains Notice.Trapped (notices (run [ trapped pid0 30L ] kept7)))
check "the state of the life before is handed to the page once it says it is up again" (posts rebornFx = [ pid0, Wire.restore "7" ] && reborn.Restoring = [])
check "nothing is handed back before the page is up" (let m, fx = both [ trapped pid0 30L ] kept7 in posts fx = [] && m.Restoring = [ pid0, "7" ])
check "a state that has been the death of the process twice in a row is not handed back a third time" (
    let m, fx = both [ trapped pid0 30L; up pid0 40L; trapped pid0 50L; up pid0 60L ] kept7
    posts fx = [ pid0, Wire.restore "7" ] && m.Restoring = [] && (proc lab m).Restarts = 2)
check "a message handled in between ends the run of failures" (
    let _, fx = both [ trapped pid0 30L; up pid0 40L; Pulse 1100L; handled pid0 1105L 1; trapped pid0 1200L; up pid0 1300L ] kept7
    List.length (posts fx |> List.filter (fun (_, t) -> t = Wire.restore "7")) = 2)

// the supervisor: more restarts than the intensity allows, and the process is given up
let gaveUp = run [ trapped pid0 100L; up pid0 110L; trapped pid0 200L; up pid0 210L; trapped pid0 300L; up pid0 310L; trapped pid0 400L ] kept7
check "more restarts within the window than the manifest allows: the process is stopped, and the window says so" (
    (proc lab gaveUp).Status = ProcStatus.Stopped && not (alive (proc lab gaveUp)) && List.contains Notice.GivenUp (notices gaveUp) && List.length gaveUp.Wins = 2)
check "a process that is given up takes no more events" (run [ up pid0 500L; trapped pid0 600L ] gaveUp |> fun m -> proc lab m = proc lab gaveUp)
let revived, reviveFx = both [ Revive (win lab gaveUp).Id ] gaveUp
check "starting a given-up app again is a new process in the same window, from its init" (
    let w = win lab revived in w.Pid <> pid0 && (procOf revived w |> Option.get).Status = ProcStatus.Starting && reviveFx = [ Listen w.Pid ] && procOf revived w <> None
    && Kernel.tryFind pid0 revived.Kernel = None && (win lab revived).Id = (win lab gaveUp).Id)

// ending a process from outside
let killed = run [ up pid0 10L; Restart (win lab opened).Id ] opened
check "restarting from the Task Manager ends the instance and starts it again" (
    let p = proc lab killed in p.Restarts = 1 && p.Status = ProcStatus.Starting && List.contains Notice.Killed (notices killed))
check "restarting an app of the shell does nothing" (run [ Restart (win Notes opened).Id ] opened = opened)

// closing
check "closing the window of a hosted app ends its process" (
    let m = run [ Close (win lab opened).Id ] opened in m.Kernel.Procs = [] && ids m = [ Notes ])
check "on Android, Back closes the hosted app in front and its process" (
    let m = run [ SetSkin Android; Open lab; Back ] init in m.Wins = [] && m.Kernel.Procs = [])
check "the process of a window that is minimised goes on" (let m = run [ up pid0 10L; Minimize (win lab opened).Id ] opened in (proc lab m).Status = ProcStatus.Idle)

// the frames
check "a frame that says something that is not the contract is not heard" (
    let m, fx = both [ say pid0 5L "hello"; say pid0 6L """{"type":"up"}"""; say pid0 7L """{"wasmos":2,"type":"up"}""" ] opened
    fx = [] && (proc lab m) = (proc lab opened))
check "a frame of a process that is gone is not heard" (let m, fx = both [ say 99 5L """{"wasmos":1,"type":"up"}""" ] opened in fx = [] && m.Kernel = opened.Kernel)

// the Task Manager
check "the process table: an app of the shell is in the shell, a hosted app has its number, its state and its restarts" (
    let rows = processes hung
    (rows |> List.find (fun r -> r.App = Notes)).State = "in the shell"
    && (let r = rows |> List.find (fun r -> r.App = lab) in r.Pid = pid0 && r.State = "starting" && r.Restarts = 1 && r.Last = "started again"))

// the wire
check "wire: the words a page says" (
    Wire.decode """{"wasmos":1,"type":"up"}""" = Wire.Up
    && Wire.decode """{"wasmos":1,"type":"handled","seq":12}""" = Wire.Handled 12
    && Wire.decode """{"wasmos":1,"type":"checkpoint","state":"{\"n\":3}"}""" = Wire.Checkpoint "{\"n\":3}"
    && Wire.decode """{"wasmos":1,"type":"snapshot","state":"x"}""" = Wire.Checkpoint "x"
    && Wire.decode """{"wasmos":1,"type":"crashed","why":"unreachable"}""" = Wire.Crashed "unreachable")
check "wire: what is not the contract is noise" (
    [ ""; "null"; "[]"; "{"; """{"wasmos":1}"""; """{"wasmos":1,"type":"dance"}""" ] |> List.forall (fun t -> Wire.decode t = Wire.Noise))
check "wire: the shell's words are JSON with the contract's tag" (
    Wire.message 3 "ping" = """{"wasmos":1,"type":"message","seq":3,"kind":"ping"}""" && Wire.ask = """{"wasmos":1,"type":"ask"}""" && Wire.restore "5" = """{"wasmos":1,"type":"restore","state":"5"}""")

if failed > 0 then
    printfn "\n%d failed" failed
    exit 1
else
    printfn "\nall checks passed"
