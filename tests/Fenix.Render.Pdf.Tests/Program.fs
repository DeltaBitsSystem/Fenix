module Fenix.Render.Pdf.Tests.Program

open Expecto

[<EntryPoint>]
let main argv =
    match argv with
    | [| "--write"; path |] ->
        PdfTests.sample path
        0
    | _ ->
        runTestsWithCLIArgs
            []
            argv
            (testList "Fenix.Render.Pdf.Tests" [ FontTests.tests; ShaperTests.tests; PdfTests.tests ])
