namespace Fenix.Gpu

open System
open System.IO
open System.Reflection
open System.Text
open System.Text.RegularExpressions

type ShaderConstant =
    | UInt of uint32
    | Int of int
    | Float of float32
    | Bool of bool

/// A shader assembled from named modules. `Origins[i]` is the module and 1-based line that produced line i + 1 of
/// `Text`, so compiler messages can point at the file a person edits rather than at the assembled source.
type ComposedShader =
    { Name: string
      Text: string
      Origins: struct (string * int) array }

module ComposedShader =
    let locate (shader: ComposedShader) (line: int) =
        if line >= 1 && line <= shader.Origins.Length then
            Some shader.Origins[line - 1]
        else
            None

/// Named WGSL modules. A module pulls in another with a line `#import Name`; every module is included once, before
/// the first module that imports it, so shared declarations never repeat and the order is the dependency order.
type ShaderLibrary =
    private { Modules: Map<string, string> }

module ShaderLibrary =
    let private importLine =
        Regex(@"^\s*#import\s+([A-Za-z_][A-Za-z0-9_.]*)\s*$", RegexOptions.Compiled)

    let private compilerLocation = Regex(@"wgsl:(\d+):(\d+)", RegexOptions.Compiled)

    let empty = { Modules = Map.empty }

    let add (name: string) (source: string) (library: ShaderLibrary) =
        { Modules = library.Modules |> Map.add name source }

    let names (library: ShaderLibrary) =
        library.Modules |> Map.keys |> List.ofSeq

    let tryFind (name: string) (library: ShaderLibrary) = library.Modules |> Map.tryFind name

    /// Every `*.wgsl` file of `directory`, named by its file name without the extension.
    let ofDirectory (directory: string) : Result<ShaderLibrary, string> =
        if not (Directory.Exists directory) then
            Error $"The shader directory is missing at {directory}"
        else
            Directory.GetFiles(directory, "*.wgsl")
            |> Array.sort
            |> Array.fold
                (fun library path -> add (Path.GetFileNameWithoutExtension path) (File.ReadAllText path) library)
                empty
            |> Ok

    /// Every embedded resource ending in `.wgsl`, named by the last segment of its resource name without the
    /// extension. Embedding keeps shaders inside the assembly, so a missing file cannot fail at runtime.
    let ofAssembly (assembly: Assembly) : ShaderLibrary =
        assembly.GetManifestResourceNames()
        |> Array.filter (fun resource -> resource.EndsWith(".wgsl", StringComparison.Ordinal))
        |> Array.sort
        |> Array.fold
            (fun library resource ->
                let stem = resource.Substring(0, resource.Length - ".wgsl".Length)
                let name = stem.Substring(stem.LastIndexOf('.') + 1)
                use stream = assembly.GetManifestResourceStream resource
                use reader = new StreamReader(stream)
                add name (reader.ReadToEnd()) library)
            empty

    let private literal constant =
        match constant with
        | UInt value -> "u32", $"{value}u"
        | Int value -> "i32", $"{value}i"
        | Float value when Single.IsFinite value ->
            "f32", value.ToString("R", Globalization.CultureInfo.InvariantCulture) + "f"
        | Float value -> invalidArg (nameof constant) $"A WGSL constant must be finite, got {value}."
        | Bool value -> "bool", (if value then "true" else "false")

    /// WGSL `const` declarations, so values decided in F# reach the shader as typed constants instead of text
    /// substituted into it.
    let constants (values: (string * ShaderConstant) list) =
        let builder = StringBuilder()

        for name, value in values do
            let wgslType, text = literal value
            builder.Append($"const {name}: {wgslType} = {text};\n") |> ignore

        builder.ToString()

    let private lines (source: string) =
        source.Replace("\r\n", "\n").Split('\n')

    let compose (entry: string) (library: ShaderLibrary) : Result<ComposedShader, string> =
        let text = StringBuilder()
        let origins = ResizeArray<struct (string * int)>()
        let included = Collections.Generic.HashSet<string>()

        let rec visit (name: string) (chain: string list) : Result<unit, string> =
            if List.contains name chain then
                let cycle = (name :: chain) |> List.rev |> String.concat " -> "
                Error $"Shader modules import each other in a cycle: {cycle}"
            elif included.Contains name then
                Ok()
            else
                match tryFind name library with
                | None -> Error $"Shader module '{name}' does not exist"
                | Some source ->
                    let sourceLines = lines source

                    let rec walk index =
                        if index >= sourceLines.Length then
                            Ok()
                        else
                            let line = sourceLines[index]
                            let matched = importLine.Match line

                            if matched.Success then
                                let imported = matched.Groups[1].Value

                                match visit imported (name :: chain) with
                                | Error _ when tryFind imported library |> Option.isNone ->
                                    Error $"{name}.wgsl:{index + 1}: imports unknown module '{imported}'"
                                | Error message -> Error message
                                | Ok() -> walk (index + 1)
                            else
                                text.Append(line).Append('\n') |> ignore
                                origins.Add(struct (name, index + 1))
                                walk (index + 1)

                    match walk 0 with
                    | Ok() ->
                        included.Add name |> ignore
                        Ok()
                    | Error message -> Error message

        visit entry []
        |> Result.map (fun () ->
            { Name = entry
              Text = text.ToString()
              Origins = origins.ToArray() })

    /// Rewrites the compiler's `wgsl:line:column` references to the module and line they came from.
    let explain (shader: ComposedShader) (message: string) =
        compilerLocation.Replace(
            message,
            MatchEvaluator(fun location ->
                let line = int location.Groups[1].Value

                match ComposedShader.locate shader line with
                | Some(struct (moduleName, moduleLine)) -> $"{moduleName}.wgsl:{moduleLine}:{location.Groups[2].Value}"
                | None -> location.Value)
        )

    let create (gpu: GpuDevice) (shader: ComposedShader) : Result<GpuShader, GpuError> =
        try
            Ok(gpu.CreateShader(shader.Name, shader.Text))
        with GpuException(ShaderCompile(label, message)) ->
            Error(ShaderCompile(label, explain shader message))

    /// Composes `entry` and compiles it; composition errors surface as a `ShaderCompile` of that entry.
    let build (gpu: GpuDevice) (entry: string) (library: ShaderLibrary) : Result<GpuShader, GpuError> =
        match compose entry library with
        | Error message -> Error(ShaderCompile(entry, message))
        | Ok shader -> create gpu shader

/// Scalar, vector and matrix members a uniform struct may hold, with WGSL's uniform address-space layout.
type UniformType =
    | F32
    | I32
    | U32
    | Vec2
    | Vec3
    | Vec4
    | Mat4
    | ArrayOf of element: UniformType * count: int

type UniformField =
    {
        Name: string
        Type: UniformType
        /// Byte offset inside the struct.
        Offset: int
        Size: int
    }

/// A uniform struct whose offsets are computed from WGSL's layout rules and whose WGSL declaration is generated
/// from the same description, so the F# writer and the shader cannot disagree about where a member lives.
type UniformLayout =
    { StructName: string
      Fields: UniformField array
      Size: int }

    /// Byte offset of `name`; fails loudly at setup because a wrong name is a programming error.
    member this.Offset(name: string) =
        match this.Fields |> Array.tryFind (fun field -> field.Name = name) with
        | Some field -> field.Offset
        | None -> invalidArg (nameof name) $"Uniform struct {this.StructName} has no member '{name}'."

    /// Offset of `name` in 4-byte elements, for writers that pack a `float32` array.
    member this.ElementOffset(name: string) = this.Offset name / 4

    member this.ElementCount = this.Size / 4

module UniformLayout =
    let private roundUp alignment value =
        (value + alignment - 1) / alignment * alignment

    let rec private alignOf uniformType =
        match uniformType with
        | F32
        | I32
        | U32 -> 4
        | Vec2 -> 8
        | Vec3
        | Vec4
        | Mat4 -> 16
        | ArrayOf(element, _) -> roundUp 16 (alignOf element)

    let rec private sizeOf uniformType =
        match uniformType with
        | F32
        | I32
        | U32 -> 4
        | Vec2 -> 8
        | Vec3 -> 12
        | Vec4 -> 16
        | Mat4 -> 64
        | ArrayOf(element, count) -> count * roundUp (alignOf element) (sizeOf element)

    let rec private wgslType uniformType =
        match uniformType with
        | F32 -> "f32"
        | I32 -> "i32"
        | U32 -> "u32"
        | Vec2 -> "vec2<f32>"
        | Vec3 -> "vec3<f32>"
        | Vec4 -> "vec4<f32>"
        | Mat4 -> "mat4x4<f32>"
        | ArrayOf(element, count) -> $"array<{wgslType element}, {count}>"

    let rec private validate name uniformType =
        match uniformType with
        | ArrayOf(_, count) when count < 1 -> Error $"Uniform member '{name}' is an array of {count} elements."
        | ArrayOf(element, _) when roundUp (alignOf element) (sizeOf element) % 16 <> 0 ->
            Error
                $"Uniform member '{name}' is an array whose element stride is not a multiple of 16 bytes, which WGSL rejects in uniform buffers; use vec4 elements."
        | ArrayOf(element, _) -> validate name element
        | _ -> Ok()

    let create (structName: string) (members: (string * UniformType) list) : Result<UniformLayout, string> =
        let duplicates =
            members
            |> List.countBy fst
            |> List.filter (fun (_, count) -> count > 1)
            |> List.map fst

        if not duplicates.IsEmpty then
            let repeated = String.Join(", ", duplicates)
            Error $"Uniform struct {structName} repeats members: {repeated}"
        else
            let folder state (name, uniformType) =
                match state, validate name uniformType with
                | Error message, _
                | _, Error message -> Error message
                | Ok(offset, fields), Ok() ->
                    let start = roundUp (alignOf uniformType) offset
                    let size = sizeOf uniformType

                    Ok(
                        start + size,
                        { Name = name
                          Type = uniformType
                          Offset = start
                          Size = size }
                        :: fields
                    )

            members
            |> List.fold folder (Ok(0, []))
            |> Result.bind (fun (finish, fields) ->
                if fields.IsEmpty then
                    Error $"Uniform struct {structName} has no members."
                else
                    Ok
                        { StructName = structName
                          Fields = fields |> List.rev |> Array.ofList
                          Size = roundUp 16 finish })

    let wgsl (layout: UniformLayout) =
        let builder = StringBuilder()
        builder.Append($"struct {layout.StructName} {{\n") |> ignore

        for field in layout.Fields do
            builder.Append($"    {field.Name}: {wgslType field.Type},\n") |> ignore

        builder.Append("}\n").ToString()
