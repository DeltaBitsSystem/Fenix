// Writes src/Gpu/Fenix.Gpu/WebGpu.fs from the C headers in native/webgpu, and the struct layouts a C compiler gives them,
// which a test compares with the F# ones.
//
//   dotnet fsi scripts/generate-webgpu.fsx
//
// To move to another wgpu-native release: scripts/update-wgpu.sh <version>.
open System
open System.Diagnostics
open System.IO
open System.Text.RegularExpressions

let root = Path.GetFullPath(Path.Combine(__SOURCE_DIRECTORY__, ".."))
let headers = Path.Combine(root, "native", "webgpu")
let version = File.ReadAllText(Path.Combine(headers, "version.txt")).Trim()

/// The enums Fenix.Gpu shows to its users. Everything else stays inside the assembly.
let publicEnums =
    set
        [ "AddressMode"
          "BlendFactor"
          "BlendOperation"
          "BufferBindingType"
          "BufferUsage"
          "ColorWriteMask"
          "CompareFunction"
          "CompositeAlphaMode"
          "CullMode"
          "FilterMode"
          "FrontFace"
          "IndexFormat"
          "LoadOp"
          "MipmapFilterMode"
          "PresentMode"
          "PrimitiveTopology"
          "SamplerBindingType"
          "ShaderStage"
          "StencilOperation"
          "StorageTextureAccess"
          "StoreOp"
          "TextureAspect"
          "TextureFormat"
          "TextureSampleType"
          "TextureUsage"
          "TextureViewDimension"
          "VertexFormat"
          "VertexStepMode" ]

/// Structs with a C union, which sequential layout cannot express, and the ones that hold them.
let unsupported = set [ "NativeDisplayHandle"; "InstanceExtras" ]

let source =
    let read name =
        File.ReadAllText(Path.Combine(headers, name))

    let text = read "webgpu.h" + "\n" + read "wgpu.h"
    let text = Regex.Replace(text, @"/\*.*?\*/", "", RegexOptions.Singleline)
    let text = Regex.Replace(text, @"//[^\n]*", "")

    let text =
        Regex.Replace(text, @"^[ \t]*#(?:[^\n]*\\\r?\n)*[^\n]*", "", RegexOptions.Multiline)

    Regex.Replace(text, @"\bWGPU(_[A-Z]+_ATTRIBUTE|_NULLABLE|_EXPORT)\b", "")

let matches pattern =
    Regex.Matches(source, pattern, RegexOptions.Singleline) |> Seq.toList

let short (name: string) =
    if name.StartsWith "WGPU" then name.Substring 4 else name

let camel (name: string) =
    string (Char.ToLowerInvariant name[0]) + name.Substring 1

let pascal (name: string) =
    string (Char.ToUpperInvariant name[0]) + name.Substring 1

let evaluate (expression: string) =
    Regex.Matches(expression, @"1\s*<<\s*(\d+)|0x([0-9A-Fa-f]+)|(\d+)")
    |> Seq.fold
        (fun total part ->
            if part.Groups[1].Success then
                total ||| (1UL <<< int part.Groups[1].Value)
            elif part.Groups[2].Success then
                total ||| Convert.ToUInt64(part.Groups[2].Value, 16)
            else
                total ||| UInt64.Parse part.Groups[3].Value)
        0UL

let caseName (name: string) = Regex.Replace(name, @"^(\d)D", "D$1")

type EnumType =
    { Name: string
      Flags: bool
      Cases: (string * uint64) list }

let enums =
    let plain =
        [ for definition in matches @"typedef\s+enum\s+(WGPU\w+)\s*\{(.*?)\}" do
              let cases =
                  [ for case in Regex.Matches(definition.Groups[2].Value, @"WGPU\w+?_(\w+)\s*=\s*([^,}]+)") do
                        if not (case.Groups[1].Value.EndsWith "Force32") then
                            caseName case.Groups[1].Value, evaluate case.Groups[2].Value ]

              { Name = short definition.Groups[1].Value
                Flags = false
                Cases = cases } ]

    let flags =
        [ for definition in matches @"typedef\s+WGPUFlags\s+(WGPU\w+)\s*;" do
              let name = definition.Groups[1].Value

              let cases =
                  [ for case in matches $@"static\s+const\s+{name}\s+{name}_(\w+)\s*=\s*([^;]+);" do
                        if case.Groups[1].Value <> "Force32" then
                            case.Groups[1].Value, evaluate case.Groups[2].Value ]

              { Name = short name
                Flags = true
                Cases = cases } ]

    plain @ flags

let enumNames = enums |> List.map _.Name |> Set.ofList

let objects =
    [ for definition in matches @"typedef\s+struct\s+WGPU\w+Impl\s*\*\s*WGPU(\w+)\s*;" -> definition.Groups[1].Value ]

let objectNames = Set.ofList objects

let callbacks =
    [ for definition in matches @"typedef\s+void\s*\(\*\s*WGPU(\w+)\)\((.*?)\)\s*;" do
          // `WGPUProcX` types only name the functions again.
          if not (definition.Groups[1].Value.StartsWith "Proc") then
              definition.Groups[1].Value, definition.Groups[2].Value ]

let callbackNames = callbacks |> List.map fst |> Set.ofList |> Set.add "Proc"

let structs =
    [ for definition in matches @"typedef\s+struct\s+WGPU(\w+)\s*\{([^{}]*)\}\s*WGPU\1\s*;" do
          if not (unsupported.Contains definition.Groups[1].Value) then
              definition.Groups[1].Value, definition.Groups[2].Value ]

/// F# spelling of a C type. `signature` is the syntax of an `extern`, where a pointer is written `T*`.
let typeName signature (declaration: string) =
    let stars = declaration |> Seq.filter ((=) '*') |> Seq.length

    let bare =
        Regex.Replace(declaration.Replace("*", " "), @"\b(const|struct)\b", " ").Trim()

    let name = short bare

    let plain =
        match name with
        | "void" -> "unit"
        | "char"
        | "uint8_t" -> "byte"
        | "uint16_t" -> "uint16"
        | "uint32_t" -> "uint32"
        | "int"
        | "int32_t" -> "int"
        | "uint64_t"
        | "Flags"
        | "SubmissionIndex" -> "uint64"
        | "size_t" -> "unativeint"
        | "float" -> "float32"
        | "double" -> "float"
        | "Bool" -> "uint32"
        | _ -> name

    let pointer inner =
        if signature then inner + "*" else $"nativeptr<{inner}>"

    if callbackNames.Contains name then
        "nativeint"
    elif plain = "unit" && stars > 0 then
        "nativeint"
    elif objectNames.Contains name && stars = 0 then
        pointer plain
    elif objectNames.Contains name then
        pointer "nativeint"
    elif stars = 0 then
        plain
    elif stars = 1 then
        pointer plain
    else
        failwith $"no F# spelling for '{declaration}'"

let splitDeclaration (text: string) =
    let found = Regex.Match(text.Trim(), @"^(.*?[\s\*])(\w+)$", RegexOptions.Singleline)

    if not found.Success then
        failwith $"cannot read '{text}'"

    found.Groups[1].Value, found.Groups[2].Value

let parameters (text: string) =
    match text.Trim() with
    | ""
    | "void" -> []
    | list ->
        [ for part in list.Split ',' do
              let kind, name = splitDeclaration part

              let words = name.Split '_'
              let name = words[0] + String.Join("", words[1..] |> Array.map pascal)
              kind, (if name = "type" then "kind" else name) ]

let structBodies = Map.ofList structs

let functions =
    [ for definition in matches @"(?<=[;}\s])((?:[\w]+\s+)+\**\s*|\w+\s*\*+\s*)wgpu(\w+)\(([^()]*)\)\s*;" ->
          definition.Groups[1].Value.Trim(), definition.Groups[2].Value, definition.Groups[3].Value ]
    |> List.distinctBy (fun (_, name, _) -> name)

let fields (body: string) =
    [ for line in body.Split ';' do
          if line.Trim() <> "" then
              splitDeclaration line ]

/// F# needs a struct before the ones that hold it.
let orderedStructs =
    let rec visit (seen: Set<string>, ordered) name =
        if seen.Contains name then
            seen, ordered
        else
            let seen, ordered =
                fields structBodies[name]
                |> List.choose (fun (kind, _) ->
                    let inner = (typeName false kind).Replace("nativeptr<", "").TrimEnd '>'

                    if inner <> name && structBodies.ContainsKey inner then
                        Some inner
                    else
                        None)
                |> List.fold visit (seen.Add name, ordered)

            seen, name :: ordered

    structs |> List.map fst |> List.fold visit (Set.empty, []) |> snd |> List.rev

let output = Text.StringBuilder()

let line (text: string) =
    output.Append(text).Append('\n') |> ignore

let writeEnum indent access (definition: EnumType) =
    if definition.Flags then
        line $"{indent}[<System.Flags>]"

    line $"{indent}type {access}{definition.Name} ="

    for name, value in definition.Cases do
        let literal =
            if definition.Flags then
                $"0x{value:X}UL"
            else
                $"0x{value:X}"

        line $"{indent}    | {name} = {literal}"

    line ""

line "// <auto-generated/>"
line $"// Written by scripts/generate-webgpu.fsx from the headers of wgpu-native {version}. Do not edit."
line "#nowarn \"9\""
line ""
line "namespace Fenix.Gpu"
line ""
line "open System.Runtime.InteropServices"
line ""

for definition in enums do
    if publicEnums.Contains definition.Name then
        writeEnum "" "" definition

line "/// The C API of WebGPU as wgpu-native implements it. Only `Fenix.Gpu` calls it."
line "module internal Wgpu ="
line "    [<Literal>]"
line "    let Library = \"wgpu_native\""
line ""
line "    [<Literal>]"
line $"    let Version = \"{version}\""
line ""

for definition in enums do
    if not (publicEnums.Contains definition.Name) then
        writeEnum "    " "" definition

for name in objects do
    line "    [<Struct>]"
    line $"    type {name} ="
    line "        struct"
    line "        end"
    line ""

for name in orderedStructs do
    line "    [<Struct; StructLayout(LayoutKind.Sequential)>]"
    line $"    type {name} ="

    for kind, field in fields structBodies[name] do
        line "        [<DefaultValue(false)>]"
        line $"        val mutable {pascal field}: {typeName false kind}"

    line ""

for name, signature in callbacks do
    let arguments =
        parameters signature
        |> List.map (fun (kind, name) -> $"{name}: {typeName false kind}")
        |> String.concat " * "

    line "    [<UnmanagedFunctionPointer(CallingConvention.Cdecl)>]"
    line $"    type {name} = delegate of {arguments} -> unit"
    line ""

for result, name, signature in functions do
    if name <> "GetProcAddress" then
        let arguments =
            parameters signature
            |> List.map (fun (kind, name) -> $"{typeName true kind} {name}")
            |> String.concat ", "

        let result =
            match typeName true result with
            | "unit" -> "void"
            | other -> other

        line $"    [<DllImport(Library, EntryPoint = \"wgpu{name}\", CallingConvention = CallingConvention.Cdecl)>]"
        line $"    extern {result} {camel name}({arguments})"
        line ""

let target = Path.Combine(root, "src", "Gpu", "Fenix.Gpu", "WebGpu.fs")
File.WriteAllText(target, output.ToString())

/// What a C compiler says about every struct: "Name size field:offset ...".
let writeLayouts () =
    let directory = Directory.CreateTempSubdirectory "webgpu-layouts"
    let program = Path.Combine(directory.FullName, "layouts.c")
    let binary = Path.Combine(directory.FullName, "layouts")

    let code =
        Text.StringBuilder "#include <stddef.h>\n#include <stdio.h>\n#include \"wgpu.h\"\nint main(void) {\n"

    for name in List.sort (List.map fst structs) do
        code.Append(sprintf "printf(\"%s %%zu\", sizeof(WGPU%s));\n" name name)
        |> ignore

        for _, field in fields structBodies[name] do
            code.Append(sprintf "printf(\" %s:%%zu\", offsetof(WGPU%s, %s));\n" (pascal field) name field)
            |> ignore

        code.Append "printf(\"\\n\");\n" |> ignore

    File.WriteAllText(program, code.Append("return 0;\n}\n").ToString())

    let run (file: string) (arguments: string list) =
        let info = ProcessStartInfo(file, arguments, RedirectStandardOutput = true)
        use running = Process.Start info
        let text = running.StandardOutput.ReadToEnd()
        running.WaitForExit()

        if running.ExitCode <> 0 then
            failwith $"{file} failed"

        text

    run "cc" [ "-I"; headers; "-o"; binary; program ] |> ignore
    File.WriteAllText(Path.Combine(root, "tests", "Fenix.Render.Tests", "webgpu-layouts.txt"), run binary [])
    directory.Delete true

writeLayouts ()
printfn $"{enums.Length} enums, {structs.Length} structs, {callbacks.Length} callbacks, {functions.Length} functions."
