module Fenix.Core.Tests.UndoRedoTests

open Expecto
open Fenix.Core

let tests =
    testList
        "Fenix.Core.UndoRedo"
        [ test "create returns initial state" {
              let ur = UndoRedo.create 42
              Expect.equal (UndoRedo.current ur) 42 "current should be 42"
              Expect.isFalse (UndoRedo.canUndo ur) "should not be able to undo"
              Expect.isFalse (UndoRedo.canRedo ur) "should not be able to redo"
          }

          test "push adds to Past, clears Future" {
              let ur = UndoRedo.create 1
              let ur2 = UndoRedo.push 2 ur
              let ur3 = UndoRedo.push 3 ur2
              Expect.equal (UndoRedo.current ur3) 3 "current should be 3"
              Expect.isTrue (UndoRedo.canUndo ur3) "should be able to undo"
              Expect.isFalse (UndoRedo.canRedo ur3) "should not be able to redo"
              Expect.equal (List.length ur3.Past) 2 "past should have 2 entries"
          }

          test "undo returns previous state" {
              let ur = UndoRedo.create 1 |> UndoRedo.push 2
              let result = UndoRedo.undo ur
              Expect.isSome result "undo should return Some"
              Expect.equal (UndoRedo.current result.Value) 1 "current after undo should be 1"
          }

          test "redo returns next state" {
              let ur = UndoRedo.create 1 |> UndoRedo.push 2
              let ur2 = UndoRedo.undo ur |> Option.get
              let result = UndoRedo.redo ur2
              Expect.isSome result "redo should return Some"
              Expect.equal (UndoRedo.current result.Value) 2 "current after redo should be 2"
          }

          test "undo on empty Past returns None" {
              let ur = UndoRedo.create 1
              Expect.isNone (UndoRedo.undo ur) "undo on fresh stack should be None"
          }

          test "redo on empty Future returns None" {
              let ur = UndoRedo.create 1
              Expect.isNone (UndoRedo.redo ur) "redo on fresh stack should be None"
          }

          test "chain of undo/redo preserves state" {
              let ur = UndoRedo.create "a" |> UndoRedo.push "b" |> UndoRedo.push "c"
              let ur2 = UndoRedo.undo ur |> Option.get
              let ur3 = UndoRedo.undo ur2 |> Option.get
              Expect.equal (UndoRedo.current ur3) "a" "double undo should return to a"
              let ur4 = UndoRedo.redo ur3 |> Option.get
              Expect.equal (UndoRedo.current ur4) "b" "first redo should return to b"
              let ur5 = UndoRedo.redo ur4 |> Option.get
              Expect.equal (UndoRedo.current ur5) "c" "second redo should return to c"
          }

          test "Past is truncated to 100 entries" {
              let mutable ur = UndoRedo.create 0

              for i in 1..150 do
                  ur <- UndoRedo.push i ur

              Expect.equal (List.length ur.Past) 100 "Past should be truncated to 100"
              Expect.equal (UndoRedo.current ur) 150 "current should be 150"
          } ]
