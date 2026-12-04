/// The apps of WasmOS and what the system knows about each: its manifest.
///
/// An app is either one of the shell (a window of the shell's own program: its state is in the shell's model, and it ends with the shell) or a **hosted** program: a page with a module of its own,
/// which the shell runs as a process under the kernel of `FSharp.Wasm.Actors` (its own instance, so that it can be terminated from outside and started again).  What the shell has to know to
/// do that is in the manifest, as data: where the program is, how big its window is, how long a message may take before the watchdog ends it.  Adding an app to the system is adding a line here.
module WasmOs.Apps

type App =
    | Notes
    | Todo
    | Primes
    | Tasks
    | Settings
    /// a program of its own, by the id of its manifest
    | Hosted of id: string

type Manifest =
    { Title: string
      /// the class of its icon and window in the page's sheet
      Class: string
      /// one character on the icon
      Glyph: string
      /// the size of its window, in the pixels of the desktop
      Size: int * int
      /// where the program is served from, relative to the page of the shell; "" for an app of the shell
      Url: string
      /// the longest it may hold a message before the watchdog ends it, in ms; a page that computes for longer on its main thread looks hung, so a heavy program asks for more
      BudgetMs: int64
      About: string }

let private shell (title: string) (cls: string) (glyph: string) (size: int * int) (about: string) : Manifest =
    { Title = title; Class = cls; Glyph = glyph; Size = size; Url = ""; BudgetMs = 0L; About = about }

/// A program of the platform, served beside the shell (`demos/<name>/` of fsharp-wasm-runtime).  `?wasmos` is what makes its page speak the contract of a hosted app (runtime/frame.js).
let private program (id: string) (title: string) (glyph: string) (size: int * int) (url: string) (budgetMs: int64) (about: string) : string * Manifest =
    id, { Title = title; Class = id; Glyph = glyph; Size = size; Url = url + "?wasmos"; BudgetMs = budgetMs; About = about }

/// The programs that run as processes of their own, in the order of the menu.
let hostedManifests : (string * Manifest) list =
    [ program "scada" "SCADA" "◉" (780, 470) "../scada/" 8000L "Four plants that run: ore, corrugated board, bottling, sand sorting."
      program "plc" "PLC" "ƒ" (780, 470) "../plc/" 8000L "IEC 61131-3 Structured Text: edit, run, watch, force, trend."
      program "widget-editor" "Widget Editor" "✎" (800, 480) "../widget-editor/" 8000L "A visual editor for layouts, drawn on a canvas."
      program "accounting-grid" "Accounting" "Σ" (800, 480) "../accounting-grid/" 15000L "A ledger of a million lines as a pivot table."
      program "charts" "Charts" "▲" (760, 470) "../charts/" 15000L "Ten million samples at the frame rate of the screen."
      program "graphics-gallery" "Gallery" "◆" (700, 460) "../graphics-gallery/" 8000L "Thirteen scenes of the scene graph."
      program "canvas-draw" "Draw" "✐" (640, 440) "../canvas-draw/" 8000L "A canvas to draw on."
      program "canvas-mandelbrot" "Mandelbrot" "∞" (600, 440) "../canvas-mandelbrot/" 15000L "The set, computed in the module."
      program "probe" "Process lab" "λ" (360, 300) "probe.html" 3000L "A process that can trap and hang: what the kernel does about it." ]

let builtins : App list = [ Notes; Todo; Primes; Tasks; Settings ]

/// What lies on the desktop: the apps of the shell, and the lab for processes.  Every app is in the menu.
let onDesktop : App list = builtins @ [ Hosted "probe" ]

/// Every app of the system: the shell's own, then the hosted programs.
let apps : App list = builtins @ (hostedManifests |> List.map (fst >> Hosted))

let private unknown : Manifest = shell "Unknown app" "unknown" "?" (360, 260) "An app that is not in the registry."

let manifest (app: App) : Manifest =
    match app with
    | Notes -> shell "Notes" "notes" "N" (420, 300) "Text, and the words in it."
    | Todo -> shell "Todo" "todo" "T" (340, 400) "A list of things to do."
    | Primes -> shell "Primes" "primes" "π" (400, 310) "The sieve of Eratosthenes, in the module of the shell."
    | Tasks -> shell "Task Manager" "tasks" "M" (430, 290) "The processes of the system."
    | Settings -> shell "Settings" "settings" "S" (470, 360) "The system, the accent, the appearance."
    | Hosted id ->
        match hostedManifests |> List.tryFind (fun (i, _) -> i = id) with
        | Some(_, m) -> m
        | None -> unknown

/// A program with a module of its own: a process, not a window of the shell.
let isHosted (app: App) : bool = (manifest app).Url <> ""
