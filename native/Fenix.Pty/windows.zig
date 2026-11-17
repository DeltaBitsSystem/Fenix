const std = @import("std");
const windows = std.os.windows;
const protocol = @import("protocol.zig");
const Options = @import("options.zig").Options;

const HANDLE = windows.HANDLE;
const DWORD = windows.DWORD;
const BOOL = windows.BOOL;
const LPCWSTR = windows.LPCWSTR;
const SECURITY_ATTRIBUTES = windows.SECURITY_ATTRIBUTES;
const STARTUPINFOW = windows.STARTUPINFOW;
const PROCESS_INFORMATION = windows.PROCESS.INFORMATION;

const HPCON = *anyopaque;
const HRESULT = i32;
const COORD = extern struct { X: i16, Y: i16 };

const STARTUPINFOEXW = extern struct {
    StartupInfo: STARTUPINFOW,
    lpAttributeList: ?*anyopaque,
};

const JOBOBJECT_BASIC_LIMIT_INFORMATION = extern struct {
    PerProcessUserTimeLimit: i64,
    PerJobUserTimeLimit: i64,
    LimitFlags: DWORD,
    MinimumWorkingSetSize: usize,
    MaximumWorkingSetSize: usize,
    ActiveProcessLimit: DWORD,
    Affinity: usize,
    PriorityClass: DWORD,
    SchedulingClass: DWORD,
};

const IO_COUNTERS = extern struct {
    ReadOperationCount: u64,
    WriteOperationCount: u64,
    OtherOperationCount: u64,
    ReadTransferCount: u64,
    WriteTransferCount: u64,
    OtherTransferCount: u64,
};

const JOBOBJECT_EXTENDED_LIMIT_INFORMATION = extern struct {
    BasicLimitInformation: JOBOBJECT_BASIC_LIMIT_INFORMATION,
    IoInfo: IO_COUNTERS,
    ProcessMemoryLimit: usize,
    JobMemoryLimit: usize,
    PeakProcessMemoryUsed: usize,
    PeakJobMemoryUsed: usize,
};

const CreatePseudoConsoleFn = *const fn (COORD, HANDLE, HANDLE, DWORD, *HPCON) callconv(.winapi) HRESULT;
const ResizePseudoConsoleFn = *const fn (HPCON, COORD) callconv(.winapi) HRESULT;
const ClosePseudoConsoleFn = *const fn (HPCON) callconv(.winapi) void;

extern "kernel32" fn GetModuleHandleW(name: ?LPCWSTR) callconv(.winapi) ?HANDLE;
extern "kernel32" fn GetProcAddress(module: HANDLE, name: [*:0]const u8) callconv(.winapi) ?*const anyopaque;
extern "kernel32" fn GetStdHandle(which: DWORD) callconv(.winapi) ?HANDLE;
extern "kernel32" fn GetCurrentProcessId() callconv(.winapi) DWORD;
extern "kernel32" fn CreatePipe(read: *HANDLE, write: *HANDLE, attributes: ?*SECURITY_ATTRIBUTES, size: DWORD) callconv(.winapi) BOOL;
extern "kernel32" fn SetHandleInformation(object: HANDLE, mask: DWORD, flags: DWORD) callconv(.winapi) BOOL;
extern "kernel32" fn ReadFile(file: HANDLE, buffer: [*]u8, count: DWORD, read: ?*DWORD, overlapped: ?*anyopaque) callconv(.winapi) BOOL;
extern "kernel32" fn WriteFile(file: HANDLE, buffer: [*]const u8, count: DWORD, written: ?*DWORD, overlapped: ?*anyopaque) callconv(.winapi) BOOL;
extern "kernel32" fn PeekNamedPipe(pipe: HANDLE, buffer: ?*anyopaque, size: DWORD, read: ?*DWORD, available: ?*DWORD, left: ?*DWORD) callconv(.winapi) BOOL;
extern "kernel32" fn CreateJobObjectW(attributes: ?*SECURITY_ATTRIBUTES, name: ?LPCWSTR) callconv(.winapi) ?HANDLE;
extern "kernel32" fn SetInformationJobObject(job: HANDLE, class: DWORD, info: *anyopaque, length: DWORD) callconv(.winapi) BOOL;
extern "kernel32" fn AssignProcessToJobObject(job: HANDLE, process: HANDLE) callconv(.winapi) BOOL;
extern "kernel32" fn TerminateJobObject(job: HANDLE, code: u32) callconv(.winapi) BOOL;
extern "kernel32" fn GetExitCodeProcess(process: HANDLE, code: *DWORD) callconv(.winapi) BOOL;
extern "kernel32" fn WaitForSingleObject(handle: HANDLE, milliseconds: DWORD) callconv(.winapi) DWORD;
extern "kernel32" fn TerminateProcess(process: HANDLE, code: u32) callconv(.winapi) BOOL;
extern "kernel32" fn InitializeProcThreadAttributeList(list: ?*anyopaque, count: DWORD, flags: DWORD, size: *usize) callconv(.winapi) BOOL;
extern "kernel32" fn UpdateProcThreadAttribute(list: *anyopaque, flags: DWORD, attribute: usize, value: *const anyopaque, size: usize, previous: ?*anyopaque, returned: ?*usize) callconv(.winapi) BOOL;
extern "kernel32" fn DeleteProcThreadAttributeList(list: *anyopaque) callconv(.winapi) void;
extern "kernel32" fn Sleep(milliseconds: DWORD) callconv(.winapi) void;

const PROC_THREAD_ATTRIBUTE_PSEUDOCONSOLE: usize = 0x00020016;
const JOB_OBJECT_LIMIT_KILL_ON_JOB_CLOSE: DWORD = 0x00002000;
const JOB_OBJECT_EXTENDED_LIMIT_INFORMATION_CLASS: DWORD = 9;
const HANDLE_FLAG_INHERIT: DWORD = 0x00000001;
const STD_INPUT_HANDLE: DWORD = @bitCast(@as(i32, -10));
const STD_OUTPUT_HANDLE: DWORD = @bitCast(@as(i32, -11));
const STD_ERROR_HANDLE: DWORD = @bitCast(@as(i32, -12));
const WAIT_OBJECT_0: DWORD = 0;
const INFINITE: DWORD = 0xffffffff;

const SpinLock = struct {
    locked: std.atomic.Value(bool) = std.atomic.Value(bool).init(false),

    fn lock(self: *SpinLock) void {
        while (self.locked.swap(true, .acquire)) {
            while (self.locked.load(.monotonic)) std.atomic.spinLoopHint();
        }
    }

    fn unlock(self: *SpinLock) void {
        self.locked.store(false, .release);
    }
};

var stdout_lock: SpinLock = .{};

const ConPtyApi = struct {
    create: CreatePseudoConsoleFn,
    resize: ResizePseudoConsoleFn,
    close: ClosePseudoConsoleFn,
};

const State = struct {
    api: ConPtyApi,
    console: HPCON,
    input: HANDLE,
    output: HANDLE,
    process: HANDLE,
    job: HANDLE,
    pid: u32,
    console_open: bool = true,
};

const HandleWriter = struct {
    handle: HANDLE,

    pub fn writeAll(self: HandleWriter, bytes: []const u8) !void {
        var offset: usize = 0;
        while (offset < bytes.len) {
            var written: DWORD = 0;
            const count: DWORD = @intCast(@min(bytes.len - offset, 1024 * 1024));
            if (!WriteFile(self.handle, bytes.ptr + offset, count, &written, null).toBool()) return error.WriteFailed;
            if (written == 0) return error.WriteZero;
            offset += written;
        }
    }
};

fn stderrHandle() ?HANDLE {
    return GetStdHandle(STD_ERROR_HANDLE);
}

fn stdoutHandle() !HANDLE {
    return GetStdHandle(STD_OUTPUT_HANDLE) orelse error.StdoutUnavailable;
}

pub fn diag(comptime fmt: []const u8, args: anytype) void {
    const handle = stderrHandle() orelse return;
    var buffer: [512]u8 = undefined;
    const message = std.fmt.bufPrint(&buffer, "fenix-pty: " ++ fmt ++ "\n", args) catch return;
    _ = WriteFile(handle, message.ptr, @intCast(message.len), null, null);
}

fn writeFrame(writer: HandleWriter, frame_type: protocol.FrameType, payload: []const u8) !void {
    stdout_lock.lock();
    defer stdout_lock.unlock();
    try protocol.writeFrame(writer, frame_type, payload);
}

pub fn writeStdoutError(message: []const u8) void {
    const handle = stdoutHandle() catch return;
    writeFrame(HandleWriter{ .handle = handle }, .error_frame, message) catch {};
}

fn loadConPtyApi() !ConPtyApi {
    const module_name = std.unicode.utf8ToUtf16LeStringLiteral("kernel32.dll");
    const module = GetModuleHandleW(module_name) orelse return error.Kernel32Unavailable;

    const create_raw = GetProcAddress(module, "CreatePseudoConsole") orelse return error.ConPtyUnavailable;
    const resize_raw = GetProcAddress(module, "ResizePseudoConsole") orelse return error.ConPtyUnavailable;
    const close_raw = GetProcAddress(module, "ClosePseudoConsole") orelse return error.ConPtyUnavailable;

    return .{
        .create = @ptrCast(@alignCast(create_raw)),
        .resize = @ptrCast(@alignCast(resize_raw)),
        .close = @ptrCast(@alignCast(close_raw)),
    };
}

fn writeAllHandle(handle: HANDLE, bytes: []const u8) !void {
    try (HandleWriter{ .handle = handle }).writeAll(bytes);
}

fn readExact(handle: HANDLE, buffer: []u8) !void {
    var offset: usize = 0;
    while (offset < buffer.len) {
        var read: DWORD = 0;
        const count: DWORD = @intCast(@min(buffer.len - offset, 1024 * 1024));
        if (!ReadFile(handle, buffer.ptr + offset, count, &read, null).toBool()) return error.ReadFailed;
        if (read == 0) return error.EndOfStream;
        offset += read;
    }
}

fn coordFor(columns: u16, rows: u16) !COORD {
    const max: u16 = @intCast(std.math.maxInt(i16));
    if (columns == 0 or rows == 0 or columns > max or rows > max) return error.InvalidSize;
    return .{ .X = @intCast(columns), .Y = @intCast(rows) };
}

fn appendRepeated(allocator: std.mem.Allocator, list: *std.ArrayList(u8), byte: u8, count: usize) !void {
    var index: usize = 0;
    while (index < count) : (index += 1) try list.append(allocator, byte);
}

fn appendQuoted(allocator: std.mem.Allocator, list: *std.ArrayList(u8), argument: []const u8) !void {
    try list.append(allocator, '"');
    var backslashes: usize = 0;

    for (argument) |character| {
        if (character == '\\') {
            backslashes += 1;
        } else if (character == '"') {
            try appendRepeated(allocator, list, '\\', backslashes * 2 + 1);
            try list.append(allocator, '"');
            backslashes = 0;
        } else {
            if (backslashes > 0) {
                try appendRepeated(allocator, list, '\\', backslashes);
                backslashes = 0;
            }
            try list.append(allocator, character);
        }
    }

    if (backslashes > 0) try appendRepeated(allocator, list, '\\', backslashes * 2);
    try list.append(allocator, '"');
}

fn buildCommandLine(allocator: std.mem.Allocator, options: Options) ![:0]u16 {
    var line: std.ArrayList(u8) = .empty;
    defer line.deinit(allocator);
    try appendQuoted(allocator, &line, options.program);
    for (options.arguments) |argument| {
        try line.append(allocator, ' ');
        try appendQuoted(allocator, &line, argument);
    }
    return std.unicode.utf8ToUtf16LeAllocZ(allocator, line.items);
}

fn spawn(options: Options, allocator: std.mem.Allocator) !State {
    const api = try loadConPtyApi();

    var input_read: HANDLE = undefined;
    var input_write: HANDLE = undefined;
    var output_read: HANDLE = undefined;
    var output_write: HANDLE = undefined;

    if (!CreatePipe(&input_read, &input_write, null, 0).toBool()) return error.CreatePipeFailed;
    var input_read_open = true;
    errdefer if (input_read_open) windows.CloseHandle(input_read);
    errdefer windows.CloseHandle(input_write);

    if (!CreatePipe(&output_read, &output_write, null, 0).toBool()) return error.CreatePipeFailed;
    var output_write_open = true;
    errdefer windows.CloseHandle(output_read);
    errdefer if (output_write_open) windows.CloseHandle(output_write);

    _ = SetHandleInformation(input_write, HANDLE_FLAG_INHERIT, 0);
    _ = SetHandleInformation(output_read, HANDLE_FLAG_INHERIT, 0);

    var console: HPCON = undefined;
    const size = try coordFor(options.columns, options.rows);
    if (api.create(size, input_read, output_write, 0, &console) < 0) return error.CreatePseudoConsoleFailed;
    const console_open = true;
    errdefer if (console_open) api.close(console);

    windows.CloseHandle(input_read);
    input_read_open = false;
    windows.CloseHandle(output_write);
    output_write_open = false;

    const job = CreateJobObjectW(null, null) orelse return error.CreateJobFailed;
    errdefer windows.CloseHandle(job);

    var limits = std.mem.zeroes(JOBOBJECT_EXTENDED_LIMIT_INFORMATION);
    limits.BasicLimitInformation.LimitFlags = JOB_OBJECT_LIMIT_KILL_ON_JOB_CLOSE;
    if (!SetInformationJobObject(job, JOB_OBJECT_EXTENDED_LIMIT_INFORMATION_CLASS, @ptrCast(&limits), @sizeOf(JOBOBJECT_EXTENDED_LIMIT_INFORMATION)).toBool()) {
        return error.ConfigureJobFailed;
    }

    var attribute_size: usize = 0;
    _ = InitializeProcThreadAttributeList(null, 1, 0, &attribute_size);
    if (attribute_size == 0) return error.AttributeListFailed;

    const words = (attribute_size + @sizeOf(usize) - 1) / @sizeOf(usize);
    const attribute_memory = try allocator.alloc(usize, words);
    defer allocator.free(attribute_memory);

    const attribute_list: *anyopaque = @ptrCast(attribute_memory.ptr);
    if (!InitializeProcThreadAttributeList(attribute_list, 1, 0, &attribute_size).toBool()) {
        return error.AttributeListFailed;
    }
    defer DeleteProcThreadAttributeList(attribute_list);

    if (!UpdateProcThreadAttribute(attribute_list, 0, PROC_THREAD_ATTRIBUTE_PSEUDOCONSOLE, @ptrCast(&console), @sizeOf(HPCON), null, null).toBool()) {
        return error.AttributeListFailed;
    }

    var startup = std.mem.zeroes(STARTUPINFOEXW);
    startup.StartupInfo.cb = @sizeOf(STARTUPINFOEXW);
    startup.lpAttributeList = attribute_list;

    const program = try std.unicode.utf8ToUtf16LeAllocZ(allocator, options.program);
    defer allocator.free(program);
    const command_line = try buildCommandLine(allocator, options);
    defer allocator.free(command_line);

    var info: PROCESS_INFORMATION = undefined;
    const flags = windows.CreateProcessFlags{ .extended_startupinfo_present = true };
    const created = windows.kernel32.CreateProcessW(
        program.ptr,
        command_line.ptr,
        null,
        null,
        .FALSE,
        flags,
        null,
        null,
        @ptrCast(&startup),
        &info,
    );
    if (!created.toBool()) return error.CreateProcessFailed;

    windows.CloseHandle(info.hThread);

    if (!AssignProcessToJobObject(job, info.hProcess).toBool()) {
        _ = TerminateProcess(info.hProcess, 1);
        windows.CloseHandle(info.hProcess);
        return error.AssignJobFailed;
    }

    return .{
        .api = api,
        .console = console,
        .input = input_write,
        .output = output_read,
        .process = info.hProcess,
        .job = job,
        .pid = info.dwProcessId,
        .console_open = console_open,
    };
}

fn closeConsole(state: *State) void {
    if (state.console_open) {
        state.api.close(state.console);
        state.console_open = false;
    }
}

const OutputContext = struct {
    output: HANDLE,
    stdout: HANDLE,
    done: *std.atomic.Value(bool),
};

fn outputLoop(context: *OutputContext) void {
    var buffer: [64 * 1024]u8 = undefined;
    while (true) {
        var read: DWORD = 0;
        if (!ReadFile(context.output, &buffer, buffer.len, &read, null).toBool()) break;
        if (read == 0) break;
        writeFrame(HandleWriter{ .handle = context.stdout }, .data, buffer[0..read]) catch break;
    }
    context.done.store(true, .release);
}

fn readClientFrame(handle: HANDLE) !?protocol.Header {
    var header_bytes: [protocol.header_length]u8 = undefined;
    readExact(handle, &header_bytes) catch return null;
    const header = try protocol.decodeHeader(&header_bytes);
    try protocol.validateClientFrame(header);
    return header;
}

fn readPayload(handle: HANDLE, header: protocol.Header, buffer: []u8) ![]const u8 {
    const length: usize = @intCast(header.length);
    try readExact(handle, buffer[0..length]);
    return buffer[0..length];
}

fn waitForProcess(state: *State, milliseconds: u32) bool {
    var waited: u32 = 0;
    while (waited < milliseconds) {
        if (WaitForSingleObject(state.process, 0) == WAIT_OBJECT_0) return true;
        Sleep(20);
        waited += 20;
    }
    return WaitForSingleObject(state.process, 0) == WAIT_OBJECT_0;
}

pub fn run(options: Options, allocator: std.mem.Allocator) u8 {
    var state = spawn(options, allocator) catch |err| {
        diag("failed to start ConPTY: {s}", .{@errorName(err)});

        if (err == error.ConPtyUnavailable) {
            writeStdoutError("unsupported-platform: ConPTY requires Windows 10 version 1809 or later");
        } else {
            writeStdoutError("failed to start the ConPTY session");
        }

        return 1;
    };

    const stdout = stdoutHandle() catch {
        closeConsole(&state);
        windows.CloseHandle(state.input);
        windows.CloseHandle(state.output);
        windows.CloseHandle(state.process);
        windows.CloseHandle(state.job);
        return 1;
    };

    writeFrame(HandleWriter{ .handle = stdout }, .ready, blk: {
        var payload: [10]u8 = undefined;
        std.mem.writeInt(u16, payload[0..2], protocol.version, .little);
        std.mem.writeInt(u32, payload[2..6], state.pid, .little);
        std.mem.writeInt(u32, payload[6..10], GetCurrentProcessId(), .little);
        break :blk &payload;
    }) catch {
        closeConsole(&state);
        return 1;
    };

    var output_done = std.atomic.Value(bool).init(false);
    var output_context = OutputContext{
        .output = state.output,
        .stdout = stdout,
        .done = &output_done,
    };
    const output_thread = std.Thread.spawn(.{}, outputLoop, .{&output_context}) catch {
        closeConsole(&state);
        return 1;
    };

    var payload_buffer: [protocol.max_data_length]u8 = undefined;
    var terminate = false;

    const stdin = GetStdHandle(STD_INPUT_HANDLE) orelse {
        closeConsole(&state);
        output_thread.join();
        return 1;
    };

    while (true) {
        if (WaitForSingleObject(state.process, 0) == WAIT_OBJECT_0) break;

        var available: DWORD = 0;
        if (!PeekNamedPipe(stdin, null, 0, null, &available, null).toBool()) {
            terminate = true;
            break;
        }

        if (available >= protocol.header_length) {
            const header = readClientFrame(stdin) catch |err| {
                diag("invalid frame from the client: {s}", .{@errorName(err)});
                writeStdoutError("invalid frame from the client");
                terminate = true;
                break;
            };

            if (header) |frame_header| {
                const payload = readPayload(stdin, frame_header, &payload_buffer) catch {
                    terminate = true;
                    break;
                };

                switch (frame_header.frame_type) {
                    .client_data => writeAllHandle(state.input, payload) catch {},
                    .resize => {
                        const size = protocol.parseResize(payload) catch continue;
                        const coord = coordFor(size.columns, size.rows) catch continue;
                        if (state.api.resize(state.console, coord) < 0) {
                            diag("ResizePseudoConsole failed", .{});
                        }
                    },
                    .terminate => terminate = true,
                    else => {},
                }
            } else {
                terminate = true;
                break;
            }
        } else {
            Sleep(10);
        }
    }

    if (terminate) {
        closeConsole(&state);
        if (!waitForProcess(&state, 2000)) {
            _ = TerminateJobObject(state.job, 1);
            _ = TerminateProcess(state.process, 1);
        }
    }

    var waited: u32 = 0;
    while (!output_done.load(.acquire) and waited < 2000) {
        Sleep(20);
        waited += 20;
    }

    closeConsole(&state);
    output_thread.join();
    windows.CloseHandle(state.output);
    windows.CloseHandle(state.input);

    var exit_code: DWORD = 0;
    _ = GetExitCodeProcess(state.process, &exit_code);
    if (WaitForSingleObject(state.process, 0) != WAIT_OBJECT_0) {
        _ = TerminateJobObject(state.job, 1);
        _ = TerminateProcess(state.process, 1);
        _ = WaitForSingleObject(state.process, INFINITE);
        _ = GetExitCodeProcess(state.process, &exit_code);
    }

    windows.CloseHandle(state.process);
    windows.CloseHandle(state.job);

    writeFrame(HandleWriter{ .handle = stdout }, .exit, blk: {
        var payload: [8]u8 = undefined;
        std.mem.writeInt(i32, payload[0..4], @bitCast(exit_code), .little);
        std.mem.writeInt(u32, payload[4..8], 0, .little);
        break :blk &payload;
    }) catch return 1;

    return 0;
}
