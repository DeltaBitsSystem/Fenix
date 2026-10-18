module Fenix.Dsl.Tests.BuilderTests

open Expecto
open Fenix.Core
open Fenix.Layout
open Fenix.Dsl

let tests =
    testList "Builders" [
        test "vstack creates correct tree" {
            let result =
                vstack [] [
                    vstack [] [
                        Leaves.text "a" []
                        Leaves.text "b" []
                    ]
                ]
            Expect.equal result.Kind Box "Should be Box"
            Expect.equal result.Style.Direction Column "Should be Column"
            Expect.equal result.Children.Length 1 "Should have 1 child"
        }
        test "hstack creates Row layout" {
            let result =
                hstack [] [
                    Leaves.text "x" []
                ]
            Expect.equal result.Style.Direction Row "Should be Row"
        }
        test "nested vstack/hstack works at any depth" {
            let result =
                vstack [] [
                    hstack [] [
                        vstack [] [
                            Leaves.text "deep" []
                        ]
                    ]
                ]
            Expect.equal result.Kind Box "Should be Box"
            Expect.equal result.Children.Length 1 "Should have 1 child"
        }
    ]
