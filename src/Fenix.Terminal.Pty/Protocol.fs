namespace Fenix.Terminal.Pty

open System
open System.Buffers.Binary
open Fenix.Terminal

[<RequireQualifiedAccess>]
type FrameType =
    | Ready
    | Data
    | Exit
    | Error
    | ClientData
    | Resize
    | Terminate

module FrameType =

    let toByte =
        function
        | FrameType.Ready -> 0x01uy
        | FrameType.Data -> 0x02uy
        | FrameType.Exit -> 0x03uy
        | FrameType.Error -> 0x04uy
        | FrameType.ClientData -> 0x11uy
        | FrameType.Resize -> 0x12uy
        | FrameType.Terminate -> 0x13uy

    let tryParse value =
        match value with
        | 0x01uy -> Some FrameType.Ready
        | 0x02uy -> Some FrameType.Data
        | 0x03uy -> Some FrameType.Exit
        | 0x04uy -> Some FrameType.Error
        | 0x11uy -> Some FrameType.ClientData
        | 0x12uy -> Some FrameType.Resize
        | 0x13uy -> Some FrameType.Terminate
        | _ -> None

type Frame = { Type: FrameType; Payload: byte[] }

type ReadyInfo =
    { ProtocolVersion: uint16
      ChildPid: int
      HelperPid: int }

module Protocol =

    [<Literal>]
    let Version = 1us

    [<Literal>]
    let HeaderLength = 5

    [<Literal>]
    let MaxFrameLength = 1024 * 1024

    [<Literal>]
    let MaxDataLength = 64 * 1024

    let private writeLength (buffer: byte[]) (offset: int) (length: uint32) =
        BinaryPrimitives.WriteUInt32LittleEndian(Span<byte>(buffer, offset, 4), length)

    let private readLength (buffer: byte[]) (offset: int) =
        BinaryPrimitives.ReadUInt32LittleEndian(ReadOnlySpan<byte>(buffer, offset, 4))

    let tryEncode frameType (payload: byte[]) =
        if isNull payload then
            Error "payload must not be null"
        elif payload.Length > MaxFrameLength then
            Error(sprintf "frame payload of %d bytes exceeds the %d byte limit" payload.Length MaxFrameLength)
        elif
            (frameType = FrameType.Data || frameType = FrameType.ClientData)
            && payload.Length > MaxDataLength
        then
            Error(sprintf "data payload of %d bytes exceeds the %d byte limit" payload.Length MaxDataLength)
        else
            let frame = Array.zeroCreate (HeaderLength + payload.Length)
            frame[0] <- FrameType.toByte frameType
            writeLength frame 1 (uint32 payload.Length)
            Array.Copy(payload, 0, frame, HeaderLength, payload.Length)
            Ok frame

    let encode frameType payload =
        match tryEncode frameType payload with
        | Ok frame -> frame
        | Error message -> invalidArg "payload" message

    let decodeHeader (header: byte[]) =
        if isNull header || header.Length <> HeaderLength then
            Error(sprintf "a frame header is %d bytes" HeaderLength)
        else
            match FrameType.tryParse header[0] with
            | None -> Error(sprintf "unknown frame type 0x%02X" header[0])
            | Some frameType ->
                let length = readLength header 1

                if length > uint32 MaxFrameLength then
                    Error(sprintf "frame length %d exceeds the %d byte limit" length MaxFrameLength)
                elif
                    (frameType = FrameType.Data || frameType = FrameType.ClientData)
                    && length > uint32 MaxDataLength
                then
                    Error(sprintf "data frame length %d exceeds the %d byte limit" length MaxDataLength)
                else
                    Ok(frameType, int length)

    let tryDecode (bytes: byte[]) =
        if isNull bytes || bytes.Length < HeaderLength then
            Error(sprintf "a frame header is %d bytes" HeaderLength)
        else
            match decodeHeader bytes[0 .. HeaderLength - 1] with
            | Error message -> Error message
            | Ok(frameType, length) ->
                let total = HeaderLength + length

                if bytes.Length < total then
                    Error(sprintf "expected %d frame bytes but only %d are available" total bytes.Length)
                else
                    Ok(
                        { Type = frameType
                          Payload = bytes[HeaderLength .. total - 1] },
                        total
                    )

    let encodeReady (childPid: int) (helperPid: int) =
        let payload = Array.zeroCreate 10
        BinaryPrimitives.WriteUInt16LittleEndian(Span<byte>(payload, 0, 2), Version)
        BinaryPrimitives.WriteUInt32LittleEndian(Span<byte>(payload, 2, 4), uint32 childPid)
        BinaryPrimitives.WriteUInt32LittleEndian(Span<byte>(payload, 6, 4), uint32 helperPid)
        payload

    let parseReady (payload: byte[]) =
        if isNull payload || payload.Length <> 10 then
            Error "a Ready payload is 10 bytes"
        else
            let version =
                BinaryPrimitives.ReadUInt16LittleEndian(ReadOnlySpan<byte>(payload, 0, 2))

            if version <> Version then
                Error(sprintf "protocol version %d is not supported" version)
            else
                Ok
                    { ProtocolVersion = version
                      ChildPid = int (BinaryPrimitives.ReadUInt32LittleEndian(ReadOnlySpan<byte>(payload, 2, 4)))
                      HelperPid = int (BinaryPrimitives.ReadUInt32LittleEndian(ReadOnlySpan<byte>(payload, 6, 4))) }

    let encodeExit (exitCode: int) (signal: int option) =
        let payload = Array.zeroCreate 8
        BinaryPrimitives.WriteInt32LittleEndian(Span<byte>(payload, 0, 4), exitCode)
        BinaryPrimitives.WriteInt32LittleEndian(Span<byte>(payload, 4, 4), defaultArg signal 0)
        payload

    let parseExit (payload: byte[]) =
        if isNull payload || payload.Length <> 8 then
            Error "an Exit payload is 8 bytes"
        else
            let exitCode =
                BinaryPrimitives.ReadInt32LittleEndian(ReadOnlySpan<byte>(payload, 0, 4))

            let signal =
                BinaryPrimitives.ReadInt32LittleEndian(ReadOnlySpan<byte>(payload, 4, 4))

            if signal = 0 then
                Ok({ ExitCode = exitCode; Signal = None }: TerminalExit)
            else
                Ok(
                    { ExitCode = exitCode
                      Signal = Some signal }
                    : TerminalExit
                )

    let encodeResize (size: TerminalSize) =
        let payload = Array.zeroCreate 4
        BinaryPrimitives.WriteUInt16LittleEndian(Span<byte>(payload, 0, 2), uint16 size.Columns)
        BinaryPrimitives.WriteUInt16LittleEndian(Span<byte>(payload, 2, 2), uint16 size.Rows)
        payload

    let parseResize (payload: byte[]) =
        if isNull payload || payload.Length <> 4 then
            Error "a Resize payload is 4 bytes"
        else
            let columns =
                int (BinaryPrimitives.ReadUInt16LittleEndian(ReadOnlySpan<byte>(payload, 0, 2)))

            let rows =
                int (BinaryPrimitives.ReadUInt16LittleEndian(ReadOnlySpan<byte>(payload, 2, 2)))

            if columns = 0 || rows = 0 then
                Error "a terminal size must be positive"
            else
                Ok { Columns = columns; Rows = rows }
