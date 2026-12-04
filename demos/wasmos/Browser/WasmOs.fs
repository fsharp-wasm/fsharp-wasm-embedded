/// WasmOS in the browser: the view of the model of Core/, in four skins.  The DOM is the same in all of them (a top bar, a desktop with its windows, a launcher, a menu); what makes it
/// Windows, macOS, Android or a Linux desktop is the class of the screen and the CSS of the page, and the little that differs in content (a menu bar, a navigation bar) is decided here.
module Demos.WasmOs

open FSharp.Wasm.Actors
open WasmOs.Apps
open WasmOs.Model
open Browser.Html
open Browser.Elmish.Core
open Browser.Timing

let private pad2 (n: int) : string = if n < 10 then "0" + string n else string n
let private clockText (m: Model) : string = pad2 (m.Minutes / 60) + ":" + pad2 (m.Minutes % 60)

let private appIcon (app: App) = span { class' ("icon app-" + appClass app); attr "aria-hidden" "true"; (manifest app).Glyph }

let private ctl (dispatch: Dispatch<Msg>) (cls: string) (label: string) (msg: Msg) =
    button {
        class' ("ctl " + cls)
        ariaLabel label
        onClick (fun () -> dispatch msg)
    }

// ── the apps ──

let private notesBody (m: Model) (dispatch: Dispatch<Msg>) =
    div {
        class' "body notes-body"
        textarea {
            class' "notes-text"
            ariaLabel "Notes"
            value' m.Notes
            onInput (fun s -> dispatch (NotesChanged s))
        }
        el "p" { class' "foot"; string (wordCount m.Notes) + " words" }
    }

let private todoBody (m: Model) (dispatch: Dispatch<Msg>) =
    div {
        class' "body todo-body"
        div {
            class' "row"
            input {
                type' "text"
                ariaLabel "New todo"
                placeholder "Add a todo…"
                value' m.TodoInput
                onInput (fun s -> dispatch (TodoInput s))
            }
            button {
                class' "btn"
                onClick (fun () -> dispatch AddTodo)
                "Add"
            }
        }
        ul {
            class' "todos"
            for (id, text, isDone) in m.Todos do
                li {
                    key' (string id)
                    class' (if isDone then "done" else "")
                    button {
                        class' "check"
                        ariaLabel ((if isDone then "Mark as open: " else "Mark as done: ") + text)
                        attr "aria-pressed" (if isDone then "true" else "false")
                        onClick (fun () -> dispatch (ToggleTodo id))
                        if isDone then "✓" else ""
                    }
                    span { class' "text"; text }
                    button {
                        class' "remove"
                        ariaLabel ("Remove " + text)
                        onClick (fun () -> dispatch (RemoveTodo id))
                        "×"
                    }
                }
        }
    }

let private primesBody (m: Model) (dispatch: Dispatch<Msg>) =
    div {
        class' "body primes-body"
        p "The sieve of Eratosthenes, run by the WebAssembly module on this page: count the primes below"
        div {
            class' "row"
            for limit in [ 100000; 1000000; 10000000 ] do
                button {
                    key' (string limit)
                    class' "btn"
                    onClick (fun () -> dispatch (RunPrimes limit))
                    string limit
                }
        }
        match m.Prime with
        | Some r ->
            div {
                class' "result"
                strong (string r.Count)
                span { " primes below " + string r.Limit + ", counted in " + formatMs r.Ms + " ms" }
            }
        | None -> el "p" { class' "foot"; "Nothing counted yet." }
    }

/// The name of the window that a process belongs to, for the lines about what happened to it.
let private whose (m: Model) (pid: int) : string =
    match m.Wins |> List.tryFind (fun w -> w.Pid = pid) with
    | Some w -> appTitle w.App
    | None -> "process " + string pid

let private tasksBody (m: Model) (dispatch: Dispatch<Msg>) =
    let rows = processes m
    div {
        class' "body tasks-body"
        table {
            thead { tr { th { "Name" }; th { "PID" }; th { "State" }; th { "Handled" }; th { "Restarts" }; th { "Lost" }; th { "" } } }
            tbody {
                for r in rows do
                    tr {
                        key' (string r.WinId)
                        td { appIcon r.App; span { " " + appTitle r.App } }
                        td { if r.Pid = 0 then "–" else string r.Pid }
                        td { class' ("pstate " + (if r.State = "idle" || r.State = "busy" then "ok" elif r.State = "stopped" then "bad" else "")); r.State }
                        td { if r.Pid = 0 then "" else string r.Handled }
                        td { if r.Pid = 0 then "" else string r.Restarts }
                        td { if r.Pid = 0 then "" else string r.Lost }
                        td {
                            class' "acts"
                            when' (r.Pid <> 0) (
                                button {
                                    class' "btn small"
                                    ariaLabel ("Restart " + appTitle r.App)
                                    onClick (fun () -> dispatch (Restart r.WinId))
                                    "Restart"
                                })
                            button {
                                class' "btn small"
                                ariaLabel ("End task " + appTitle r.App)
                                onClick (fun () -> dispatch (Close r.WinId))
                                "End task"
                            }
                        }
                    }
            }
        }
        el "p" {
            class' "foot"
            string (List.length m.Wins) + " windows, " + string (rows |> List.filter (fun r -> r.Pid <> 0) |> List.length) + " processes under the kernel, " + skinName m.Skin + " skin"
        }
        when' (not m.Notices.IsEmpty) (
            ul {
                class' "events"
                for (i, (pid, n)) in m.Notices |> List.truncate 5 |> List.indexed do
                    li { key' (string i); strong (whose m pid); span { " " + noticeText n } }
            })
    }

let private settingsBody (m: Model) (dispatch: Dispatch<Msg>) =
    div {
        class' "body settings-body"
        h3 "System"
        div {
            class' "row wrap"
            for skin in skins do
                button {
                    key' (skinClass skin)
                    class' "btn"
                    attr "aria-pressed" (if skin = m.Skin then "true" else "false")
                    onClick (fun () -> dispatch (SetSkin skin))
                    skinName skin
                }
        }
        h3 "Accent"
        div {
            class' "row"
            for a in accents do
                button {
                    key' a
                    class' "swatch"
                    ariaLabel ("Accent " + a)
                    attr "aria-pressed" (if a = m.Accent then "true" else "false")
                    attr "style" ("background:" + a)
                    onClick (fun () -> dispatch (SetAccent a))
                }
        }
        h3 "Appearance"
        div {
            class' "row"
            button {
                class' "btn"
                attr "aria-pressed" (if m.Dark then "true" else "false")
                onClick (fun () -> dispatch ToggleDark)
                if m.Dark then "Dark" else "Light"
            }
        }
        el "p" { class' "foot"; "One F# program compiled to WebAssembly GC. The system is a skin: the windows, the apps and the state are the same in all of them." }
    }

/// A hosted app: its page in a frame of its own, for as long as its process lives.  A process that was started again gets a fresh frame (the number of its lives is in the key and in the address),
/// one that was given up on says so, and can be revived.
let private hostedBody (m: Model) (dispatch: Dispatch<Msg>) (w: Win) =
    let mf = manifest w.App
    match procOf m w with
    | Some p when alive p ->
        div {
            class' "body frame-body"
            el "iframe" {
                key' ("proc-" + string p.Pid + "." + string p.Restarts)
                attr "id" ("proc-" + string p.Pid)
                class' "frame"
                attr "title" mf.Title
                attr "src" (mf.Url + "&life=" + string p.Restarts)
            }
            when' (not (Kernel.isRunning p)) (
                div {
                    class' "overlay"
                    attr "role" "status"
                    span { if p.Restarts = 0 then "Starting " + mf.Title + "…" else "Started again (" + string p.Restarts + "): " + mf.Title + "…" }
                })
        }
    | _ ->
        div {
            class' "body stopped-body"
            strong (mf.Title + " has stopped")
            p "It failed more often than its supervisor allows, so the system does not start it again by itself."
            button {
                class' "btn"
                onClick (fun () -> dispatch (Revive w.Id))
                "Start it again"
            }
        }

let private body (m: Model) (dispatch: Dispatch<Msg>) (w: Win) =
    match w.App with
    | Notes -> notesBody m dispatch
    | Todo -> todoBody m dispatch
    | Primes -> primesBody m dispatch
    | Tasks -> tasksBody m dispatch
    | Settings -> settingsBody m dispatch
    | Hosted _ -> hostedBody m dispatch w

// ── windows ──

let private winView (m: Model) (dispatch: Dispatch<Msg>) (front: int option) (w: Win) =
    let cls =
        "win app-" + appClass w.App
        + (if front = Some w.Id then " focused" else "")
        + (if w.Minimized then " min" else "")
        + (if w.Maximized then " max" else "")
    div {
        key' (string w.Id)
        class' cls
        role "dialog"
        ariaLabel (appTitle w.App)
        attr "style" ("left:" + string w.X + "px;top:" + string w.Y + "px;width:" + string w.W + "px;height:" + string w.H + "px;z-index:" + string w.Z)
        onClick (fun () -> dispatch (Focus w.Id))
        div {
            class' "titlebar"
            // the title is the handle: the controls are beside it, because a pressed pointer is captured by the element that took the press and would take the click from a button inside it
            div {
                class' "drag"
                onPointerDown (fun x y -> dispatch (PressTitle(w.Id, int x, int y)))
                onPointerMove (fun x y -> dispatch (PointerMove(int x, int y)))
                onPointerUp (fun _ _ -> dispatch PointerUp)
                onPointerCancel (fun () -> dispatch PointerUp)
                appIcon w.App
                span { class' "title"; appTitle w.App }
                when' (w.Pid <> 0) (
                    match procOf m w with
                    | Some p -> span { class' ("pstate " + (if Kernel.isRunning p then "ok" elif alive p then "" else "bad")); Kernel.statusText p.Status }
                    | None -> Browser.Html.Elements.empty)
            }
            div {
                class' "ctls"
                ctl dispatch "min" "Minimise" (Minimize w.Id)
                ctl dispatch "max" (if w.Maximized then "Restore" else "Maximise") (ToggleMaximize w.Id)
                ctl dispatch "close" "Close" (Close w.Id)
            }
        }
        div { class' "content"; body m dispatch w }
        div {
            class' "grip"
            onPointerDown (fun x y -> dispatch (PressGrip(w.Id, int x, int y)))
            onPointerMove (fun x y -> dispatch (PointerMove(int x, int y)))
            onPointerUp (fun _ _ -> dispatch PointerUp)
            onPointerCancel (fun () -> dispatch PointerUp)
        }
    }

// ── the bars of each system ──

let private topBar (m: Model) (dispatch: Dispatch<Msg>) (front: Win option) =
    match m.Skin with
    | Windows -> div { class' "topbar" }
    | MacOs ->
        div {
            class' "topbar"
            span { class' "logo"; "W" }
            strong (match front with Some w -> appTitle w.App | None -> "Finder")
            span { class' "menus"; span { "File" }; span { "Edit" }; span { "View" }; span { "Window" }; span { "Help" } }
            span { class' "spacer" }
            span { class' "clock"; clockText m }
        }
    | Android ->
        div {
            class' "topbar"
            span { class' "clock"; clockText m }
            span { class' "spacer" }
            span { class' "signal"; attr "aria-hidden" "true" }
            span { class' "battery"; attr "aria-hidden" "true" }
        }
    | Linux ->
        div {
            class' "topbar"
            button {
                class' "activities"
                onClick (fun () -> dispatch ToggleMenu)
                "Activities"
            }
            span { class' "spacer" }
            span { class' "clock"; clockText m }
            span { class' "spacer" }
            span { class' "battery"; attr "aria-hidden" "true" }
        }

/// What the launcher shows: the apps of the shell, and the hosted programs that are open.
let private launcherApps (m: Model) : App list = builtins @ (m.Wins |> List.map (fun w -> w.App) |> List.filter isHosted)

let private launcherItem (m: Model) (dispatch: Dispatch<Msg>) (front: Win option) (app: App) =
    let running = m.Wins |> List.exists (fun w -> w.App = app)
    let active = (match front with Some w -> w.App = app | None -> false)
    button {
        key' (appClass app)
        class' ("item" + (if running then " running" else "") + (if active then " active" else ""))
        ariaLabel (appTitle app)
        onClick (fun () -> dispatch (Launch app))
        appIcon app
        span { class' "label"; appTitle app }
    }

let private launcher (m: Model) (dispatch: Dispatch<Msg>) (front: Win option) =
    match m.Skin with
    | Android ->
        div {
            class' "launcher"
            button { class' "nav apps"; ariaLabel "All apps"; onClick (fun () -> dispatch ToggleMenu) }
            button { class' "nav back"; ariaLabel "Back"; onClick (fun () -> dispatch Back) }
            button { class' "nav home"; ariaLabel "Home"; onClick (fun () -> dispatch Home) }
            button { class' "nav recents"; ariaLabel "Recent apps"; onClick (fun () -> dispatch Recents) }
        }
    | _ ->
        div {
            class' "launcher"
            button { class' "start"; ariaLabel (if m.Skin = Windows then "Start" else "All apps"); onClick (fun () -> dispatch ToggleMenu) }
            div { class' "items"; for app in launcherApps m do launcherItem m dispatch front app }
            span { class' "tray"; span { class' "clock"; clockText m } }
        }

let private menu (m: Model) (dispatch: Dispatch<Msg>) =
    div {
        class' "menu"
        role "menu"
        ariaLabel "Applications"
        h3 (match m.Skin with Windows -> "Pinned" | MacOs -> "Launchpad" | Android -> "Apps" | Linux -> "Activities")
        div {
            class' "grid"
            for app in apps do
                button {
                    key' (appClass app)
                    class' "tile"
                    role "menuitem"
                    onClick (fun () -> dispatch (Open app))
                    appIcon app
                    span { class' "label"; appTitle app }
                }
        }
    }

// ── the program ──

let private nowMs () : int64 = int64 (highNow ())

let init () =
    init,
    [ fun dispatch ->
        dispatch (Tick(localMinutes ()))
        setInterval 15000 (fun () -> dispatch (Tick(localMinutes ()))) |> ignore
        // the clock of the kernel: the watchdog looks at every process, and the idle ones are pinged
        setInterval 250 (fun () -> dispatch (Pulse(nowMs ()))) |> ignore ]

/// The frame of a process is found by number, at every message and every post: when the process is started again its frame is a new element with the same id.
let private frameOf (pid: int) : string = "#proc-" + string pid

/// The model decides; the effects it names are carried out here, and their answers come back as messages.
let update (msg: Msg) (m: Model) : Model * Cmd<Msg> =
    let m', effects = WasmOs.Model.update msg m
    let run (effect: Effect) =
        fun (dispatch: Dispatch<Msg>) ->
            match effect with
            | CountPrimes limit ->
                let t0 = highNow ()
                let count = countPrimes limit
                dispatch (PrimesDone(limit, count, highNow () - t0))
            | Post(pid, text) -> Browser.Events.postToFrame (frameOf pid) text
            | Listen pid -> Browser.Events.onFrameMessage (frameOf pid) (fun text -> dispatch (FrameSaid(pid, text, nowMs ())))
    m', List.map run effects

let view (m: Model) (dispatch: Dispatch<Msg>) =
    let sw, sh = screen m.Skin
    let front = focused m
    let frontId = front |> Option.map (fun w -> w.Id)
    div {
        class' "wasmos"
        div {
            class' "skins"
            role "group"
            ariaLabel "System"
            for skin in skins do
                button {
                    key' (skinClass skin)
                    class' "skin"
                    attr "aria-pressed" (if skin = m.Skin then "true" else "false")
                    onClick (fun () -> dispatch (SetSkin skin))
                    skinName skin
                }
        }
        div {
            class' ("stage skin-" + skinClass m.Skin + (if m.Dark then " dark" else ""))
            role "application"
            ariaLabel ("WasmOS, " + skinName m.Skin + " skin")
            attr "style" ("width:" + string sw + "px;height:" + string sh + "px;--accent:" + m.Accent)
            topBar m dispatch front
            div {
                class' "desktop"
                onClick (fun () -> dispatch CloseMenu)
                div {
                    class' "icons"
                    for app in onDesktop do
                        button {
                            key' (appClass app)
                            class' "dicon"
                            onClick (fun () -> dispatch (Open app))
                            appIcon app
                            span { class' "label"; appTitle app }
                        }
                }
                for w in m.Wins do winView m dispatch frontId w
                when' m.MenuOpen (menu m dispatch)
            }
            launcher m dispatch front
        }
    }

let start () =
    run "wasmos-root" { Init = init; Update = update; View = view }
