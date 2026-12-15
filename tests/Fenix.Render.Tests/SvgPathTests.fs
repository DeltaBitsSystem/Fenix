module Fenix.Render.Tests.SvgPathTests

open Expecto
open Fenix.Core
open Fenix.Render

let private p x y : Point = { X = x; Y = y }

let private parseOk data =
    match SvgPath.parse data with
    | Ok path -> path.Commands
    | Error message -> failtestf "parse failed: %s" message

let private endPoint command =
    match command with
    | PathCommand.MoveTo point
    | PathCommand.LineTo point
    | PathCommand.QuadraticTo(_, point)
    | PathCommand.CubicTo(_, _, point) -> Some point
    | _ -> None

let private near (expected: Point) (actual: Point) =
    abs (expected.X - actual.X) < 0.001f && abs (expected.Y - actual.Y) < 0.001f

let tests =
    testList
        "SvgPath"
        [ test "absolute move, lines, horizontal, vertical and close" {
              Expect.equal
                  (parseOk "M1 2 L3 4 H10 V20 Z")
                  [ PathCommand.MoveTo(p 1f 2f)
                    PathCommand.LineTo(p 3f 4f)
                    PathCommand.LineTo(p 10f 4f)
                    PathCommand.LineTo(p 10f 20f)
                    PathCommand.Close ]
                  "commands"
          }
          test "relative commands accumulate from the current point" {
              Expect.equal
                  (parseOk "m1 1 l2 0 v3 h-2 z")
                  [ PathCommand.MoveTo(p 1f 1f)
                    PathCommand.LineTo(p 3f 1f)
                    PathCommand.LineTo(p 3f 4f)
                    PathCommand.LineTo(p 1f 4f)
                    PathCommand.Close ]
                  "commands"
          }
          test "implicit lineto after moveto and compact numbers" {
              Expect.equal
                  (parseOk "M0,0 10-5.5.5.5")
                  [ PathCommand.MoveTo(p 0f 0f)
                    PathCommand.LineTo(p 10f -5.5f)
                    PathCommand.LineTo(p 0.5f 0.5f) ]
                  "commands"
          }
          test "exponents parse" { Expect.equal (parseOk "M1e1 2E-1") [ PathCommand.MoveTo(p 10f 0.2f) ] "exponent" }
          test "smooth cubic reflects the previous control point" {
              match parseOk "M0 0 C0 10 10 10 10 0 S20 -10 20 0" with
              | [ _; _; PathCommand.CubicTo(c1, _, _) ] -> Expect.equal c1 (p 10f -10f) "reflected"
              | other -> failtestf "unexpected %A" other
          }
          test "smooth quadratic reflects the previous control point" {
              match parseOk "M0 0 Q5 10 10 0 T20 0" with
              | [ _; _; PathCommand.QuadraticTo(c, end') ] ->
                  Expect.equal c (p 15f -10f) "reflected"
                  Expect.equal end' (p 20f 0f) "end"
              | other -> failtestf "unexpected %A" other
          }
          test "half circle arc ends exactly at the target and stays on the circle" {
              let commands = parseOk "M0 10 A10 10 0 0 1 20 10"
              let last = commands |> List.last |> endPoint
              Expect.equal last (Some(p 20f 10f)) "ends at target"

              for command in commands |> List.tail do
                  match endPoint command with
                  | Some point ->
                      let radius = sqrt ((point.X - 10f) ** 2f + (point.Y - 10f) ** 2f)
                      Expect.floatClose Accuracy.medium (float radius) 10.0 "on circle"
                  | None -> ()

              Expect.equal (commands.Length - 1) 2 "two quarter segments"
          }
          test "sweep flag picks the side of the arc" {
              let midY data =
                  match parseOk data with
                  | [ _; PathCommand.CubicTo(_, _, mid); _ ] -> mid.Y
                  | other -> failtestf "unexpected %A" other

              Expect.isLessThan (midY "M0 10 A10 10 0 0 1 20 10") 10f "sweep 1 goes up in y-down space"
              Expect.isGreaterThan (midY "M0 10 A10 10 0 0 0 20 10") 10f "sweep 0 goes down"
          }
          test "radii too small are scaled up" {
              let commands = parseOk "M0 0 A1 1 0 0 1 10 0"
              Expect.equal (commands |> List.last |> endPoint) (Some(p 10f 0f)) "reaches end"
          }
          test "zero radius arc is a line" {
              Expect.equal
                  (parseOk "M0 0 A0 5 0 0 1 4 0")
                  [ PathCommand.MoveTo(p 0f 0f); PathCommand.LineTo(p 4f 0f) ]
                  "line"
          }
          test "invalid data returns errors" {
              Expect.isError (SvgPath.parse "10 10") "no command"
              Expect.isError (SvgPath.parse "M0 0 X1 1") "unknown command"
              Expect.isError (SvgPath.parse "M0 0 A1 1 0 2 1 3 3") "bad flag"
              Expect.isError (SvgPath.parse "M0 0 L1") "missing number"
          }
          test "fit centers and scales into the target" {
              let path =
                  match SvgPath.parse "M0 0 L24 24" with
                  | Ok path -> path
                  | Error message -> failtest message

              let fitted =
                  SvgPath.fit
                      { X = 0f
                        Y = 0f
                        Width = 24f
                        Height = 24f }
                      { X = 100f
                        Y = 0f
                        Width = 96f
                        Height = 48f }
                      path

              Expect.equal
                  fitted.Commands
                  [ PathCommand.MoveTo(p 124f 0f); PathCommand.LineTo(p 172f 48f) ]
                  "scaled 2x, centered"
          } ]
