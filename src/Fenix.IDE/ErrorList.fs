namespace Fenix.IDE

type ErrorListState =
    { Errors: CompileError list
      Filter: ErrorSeverity option
      IsVisible: bool }

module ErrorListState =
    let empty =
        { Errors = []
          Filter = None
          IsVisible = false }
