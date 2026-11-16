module Counter

open Fenix.Dsl
open Fenix.Dsl.Leaves
open Fenix.Dsl.Props

type Model = { Count: int }

let initial = { Count = 0 }
