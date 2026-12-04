/// What the shell and a hosted page say to each other: JSON text, one object each, `{"wasmos":1,"type":…}`.  The page's side is `runtime/frame.js` of fsharp-wasm-runtime (`window.wasmos`).
///
///   page → shell   up                      the module is instantiated and takes messages
///                  handled {seq}           the message of this number is done (the kernel hands out the next one)
///                  checkpoint {state}      the state the page keeps (unasked, after a change)
///                  snapshot {state}        the state, asked for by an upgrade
///                  crashed {why}           a module trapped
///   shell → page   message {seq, type}     a numbered message (a `ping` is one: a page that does not answer it is hung)
///                  restore {state}         the state of the last life, sent once after `up` of a process that was started again
///                  ask                     say your state
///
/// It is decoded here, in the pure part, so that it runs under .NET in the tests; the page and the frame are the browser's.
module WasmOs.Wire

open FSharp.Wasm.Data

type Said =
    | Up
    | Handled of seq: int
    | Checkpoint of state: string
    | Crashed of why: string
    /// text that is not the contract: not heard
    | Noise

let private tag = "wasmos"

/// What a page said.  Anything that is not a JSON object with `wasmos: 1` is noise (a page that is not ours may post to its parent too).
let decode (text: string) : Said =
    match Json.tryParse text with
    | Some j when Json.intOr tag 0 j = 1 ->
        match Json.stringOr "type" "" j with
        | "up" -> Up
        | "handled" -> Handled(Json.intOr "seq" 0 j)
        | "checkpoint" | "snapshot" -> Checkpoint(Json.stringOr "state" "" j)
        | "crashed" -> Crashed(Json.stringOr "why" "" j)
        | _ -> Noise
    | _ -> Noise

let private say (fields: (string * Json) list) : string = Json.stringify (JObj((tag, JNum 1.0) :: fields))

/// A numbered message of the kernel's mailbox.
let message (seq: int) (kind: string) : string = say [ "type", JStr "message"; "seq", JNum(float seq); "kind", JStr kind ]

let restore (state: string) : string = say [ "type", JStr "restore"; "state", JStr state ]

let ask : string = say [ "type", JStr "ask" ]

/// The message that tells a page it is alive; the answer is its proof.
let ping : string = "ping"
