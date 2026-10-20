module Fenix.Controls.Tests.DataGridTests

open Expecto
open Fenix.Core
open Fenix.Render
open Fenix.Layout
open Fenix.Dsl
open Fenix.Dsl.Props
open Fenix.Controls

let theme = ExtendedTheme.Default

let tests =
    testList
        "DataGrid"
        [ test "DataGrid.create returns Element with Kind = DataGrid" {
              let cols =
                  [ { Header = "Name"
                      Width = 100f
                      accessor = fun (o: obj) -> string o } ]

              let rows: obj list = [ box "row1" ]
              let elem = DataGrid.create theme cols rows []
              Expect.equal elem.Kind DataGrid "Kind should be DataGrid"
          }

          test "DataGrid.create stores columns and rows in Extra" {
              let cols =
                  [ { Header = "Col"
                      Width = 50f
                      accessor = fun (o: obj) -> string o } ]

              let rows: obj list = [ box "data" ]
              let elem = DataGrid.create theme cols rows []
              Expect.isTrue (elem.Extra.ContainsKey("columns")) "Extra should contain columns"
              Expect.isTrue (elem.Extra.ContainsKey("rows")) "Extra should contain rows"
          }

          test "DataGrid.create with empty columns and rows" {
              let cols: DataColumn list = []
              let rows: obj list = []
              let elem = DataGrid.create theme cols rows []
              Expect.equal elem.Kind DataGrid "Kind should be DataGrid with empty data"
          }

          test "DataGrid.create applies props" {
              let cols: DataColumn list = []
              let rows: obj list = []
              let elem = DataGrid.create theme cols rows [ width 400f ]
              Expect.equal elem.Style.Width (Some(Dim.Px 400f)) "Width prop should be applied"
          }

          test "DataGrid.create sets Theme" {
              let cols: DataColumn list = []
              let rows: obj list = []
              let elem = DataGrid.create theme cols rows []
              Expect.isSome elem.Theme "Theme should be set"
          }

          test "DataGrid.create sets Key" {
              let cols: DataColumn list = []
              let rows: obj list = []
              let elem = DataGrid.create theme cols rows []
              Expect.equal elem.Key (Some "datagrid") "Key should be datagrid"
          } ]
