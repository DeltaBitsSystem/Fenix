const std = @import("std");
const protocol = @import("protocol.zig");
const command_line = @import("command_line.zig");
const Options = @import("options.zig").Options;

const BOOL = c_int;
const DWORD = u32;
const WORD = u16;
const HANDLE = *anyopaque;
const HPCON = *anyopaque;
const HRESULT = i32;
const LPCWSTR = [*:0]const u16;
const LPWSTR = [*:0]u16;

const COORD = extern struct { X: i16, Y: i16 };

const SRWLOCK = extern struct { ptr: ?*anyopaque = null };

const STARTUPINFOW = extern struct {
    cb: DWORD,
    lpReserved: ?LPWSTR,
    lpDesktop: ?LPWSTR,
    lpTitle: ?LPWSTR,
    dwX: DWORD,
    dwY: DWORD,
    dwXSize: DWORD,
    dwYSize: DWORD,
    dwXCountChars: DWORD,
    dwYCountChars: DWORD,
    dwFillAttribute: DWORD,
    dwFlags: DWORD,
    wShowWindow: WORD,
    cbReserved2: WORD,
    lpReserved2: ?*u8,
    hStdInput: ?HANDLE,
    hStdOutput: ?HANDLE,
    hStdError: ?HANDLE,
};

const STARTUPINFOEXW = extern struct {
    StartupInfo: STARTUPINFOW,
    lpAttributeList: ?*anyopaque,
};

const PROCESS_INFORMATION = extern struct {
    hProcess: HANDLE,
    hThread: HANDLE,
    dwProcessId: DWORD,
    dwThreadId: DWORD,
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
extern "kernel32" fn GetLastError() callconv(.winapi) DWORD;
extern "kernel32" fn CloseHandle(handle: HANDLE) callconv(.winapi) BOOL;
extern "kernel32" fn CreatePipe(read: *HANDLE, write: *HANDLE, attributes: ?*anyopaque, size: DWORD) callconv(.winapi) BOOL;
extern "kernel32" fn ReadFile(file: HANDLE, buffer: [*]u8, count: DWORD, read: ?*DWORD, overlapped: ?*anyopaque) callconv(.winapi) BOOL;
extern "kernel32" fn WriteFile(file: HANDLE, buffer: [*]const u8, count: DWORD, written: ?*DWORD, overlapped: ?*anyopaque) callconv(.winapi) BOOL;
extern "kernel32" fn CreateEventW(attributes: ?*anyopaque, manual_reset: BOOL, initial_state: BOOL, name: ?LPCWSTR) callconv(.winapi) ?HANDLE;
extern "kernel32" fn SetEvent(event: HANDLE) callconv(.winapi) BOOL;
extern "kernel32" fn WaitForSingleObject(handle: HANDLE, milliseconds: DWORD) callconv(.winapi) DWORD;
extern "kernel32" fn WaitForMultipleObjects(count: DWORD, handles: [*]const HANDLE, wait_all: BOOL, milliseconds: DWORD) callconv(.winapi) DWORD;
extern "kernel32" fn CreateJobObjectW(attributes: ?*anyopaque, name: ?LPCWSTR) callconv(.winapi) ?HANDLE;
extern "kernel32" fn SetInformationJobObject(job: HANDLE, class: DWORD, info: *anyopaque, length: DWORD) callconv(.winapi) BOOL;
extern "kernel32" fn AssignProcessToJobObject(job: HANDLE, process: HANDLE) callconv(.winapi) BOOL;
extern "kernel32" fn TerminateJobObject(job: HANDLE, code: u32) callconv(.winapi) BOOL;
extern "kernel32" fn TerminateProcess(process: HANDLE, code: u32) callconv(.winapi) BOOL;
extern "kernel32" fn GetExitCodeProcess(process: HANDLE, code: *DWORD) callconv(.winapi) BOOL;
extern "kernel32" fn ResumeThread(thread: HANDLE) callconv(.winapi) DWORD;
extern "kernel32" fn InitializeProcThreadAttributeList(list: ?*anyopaque, count: DWORD, flags: DWORD, size: *usize) callconv(.winapi) BOOL;
extern "kernel32" fn UpdateProcThreadAttribute(list: *anyopaque, flags: DWORD, attribute: usize, value: *const anyopaque, size: usize, previous: ?*anyopaque, returned: ?*usize) callconv(.winapi) BOOL;
extern "kernel32" fn DeleteProcThreadAttributeList(list: *anyopaque) callconv(.winapi) void;
extern "kernel32" fn CreateProcessW(application: ?LPCWSTR, command_line: ?LPWSTR, process_attributes: ?*anyopaque, thread_attributes: ?*anyopaque, inherit_handles: BOOL, flags: DWORD, environment: ?*anyopaque, directory: ?LPCWSTR, startup: *STARTUPINFOW, information: *PROCESS_INFORMATION) callconv(.winapi) BOOL;
extern "kernel32" fn GetEnvironmentVariableW(name: LPCWSTR, buffer: ?[*]u16, size: DWORD) callconv(.winapi) DWORD;
extern "kernel32" fn GetFileAttributesW(path: LPCWSTR) callconv(.winapi) DWORD;
extern "kernel32" fn AcquireSRWLockExclusive(lock: *SRWLOCK) callconv(.winapi) void;
extern "kernel32" fn ReleaseSRWLockExclusive(lock: *SRWLOCK) callconv(.winapi) void;

const PROC_THREAD_ATTRIBUTE_PSEUDOCONSOLE: usize = 0x00020016;
const JOB_OBJECT_LIMIT_KILL_ON_JOB_CLOSE: DWORD = 0x00002000;
const JOB_OBJECT_EXTENDED_LIMIT_INFORMATION_CLASS: DWORD = 9;
const EXTENDED_STARTUPINFO_PRESENT: DWORD = 0x00080000;
const CREATE_SUSPENDED: DWORD = 0x00000004;
const CREATE_UNICODE_ENVIRONMENT: DWORD = 0x00000400;
const STARTF_USESTDHANDLES: DWORD = 0x00000100;
const STD_INPUT_HANDLE: DWORD = @bitCast(@as(i32, -10));
const STD_OUTPUT_HANDLE: DWORD = @bitCast(@as(i32, -11));
const STD_ERROR_HANDLE: DWORD = @bitCast(@as(i32, -12));
const INVALID_HANDLE_VALUE: usize = std.math.maxInt(usize);
const INVALID_FILE_ATTRIBUTES: DWORD = 0xffffffff;
const FILE_ATTRIBUTE_DIRECTORY: DWORD = 0x10;
const WAIT_OBJECT_0: DWORD = 0;
const WAIT_TIMEOUT: DWORD = 0x102;
const INFINITE: DWORD = 0xffffffff;
const STILL_ACTIVE: DWORD = 259;
const TRUE: BOOL = 1;
const FALSE: BOOL = 0;

const terminate_grace_milliseconds: DWORD = 2000;
const max_io_chunk: usize = 1024 * 1024;

var output_frame: [protocol.max_data_frame_length]u8 = undefined;
var client_payload: [protocol.max_data_length]u8 = undefined;
var active_session: Session = undefined;
var active_input: InputContext = undefined;

fn stdHandle(which: DWORD) ?HANDLE {
    const handle = GetStdHandle(which) orelse return null;
    if (@intFromPtr(handle) == INVALID_HANDLE_VALUE) return null;
    return handle;
}

fn closeHandle(handle: HANDLE) void {
    _ = CloseHandle(handle);
}

const HandleWriter = struct {
    handle: HANDLE,

    pub fn writeAll(self: HandleWriter, bytes: []const u8) !void {
        var offset: usize = 0;
        while (offset < bytes.len) {
            var written: DWORD = 0;
            const count: DWORD = @intCast(@min(bytes.len - offset, max_io_chunk));
            if (WriteFile(self.handle, bytes.ptr + offset, count, &written, null) == FALSE) return error.WriteFailed;
            if (written == 0) return error.WriteZero;
            offset += written;
        }
    }
};

fn readExact(handle: HANDLE, buffer: []u8) !void {
    var offset: usize = 0;
    while (offset < buffer.len) {
        var read: DWORD = 0;
        const count: DWORD = @intCast(@min(buffer.len - offset, max_io_chunk));
        if (ReadFile(handle, buffer.ptr + offset, count, &read, null) == FALSE) return error.EndOfStream;
        if (read == 0) return error.EndOfStream;
        offset += read;
    }
}

pub fn diag(comptime fmt: []const u8, args: anytype) void {
    const handle = stdHandle(STD_ERROR_HANDLE) orelse return;
    var buffer: [512]u8 = undefined;
    const message = std.fmt.bufPrint(&buffer, "fenix-pty: " ++ fmt ++ "\n", args) catch return;
    (HandleWriter{ .handle = handle }).writeAll(message) catch {};
}

pub fn writeStdoutError(message: []const u8) void {
    const handle = stdHandle(STD_OUTPUT_HANDLE) orelse return;
    protocol.writeError(HandleWriter{ .handle = handle }, message);
}

const ConPtyApi = struct {
    create: CreatePseudoConsoleFn,
    resize: ResizePseudoConsoleFn,
    close: ClosePseudoConsoleFn,
};

fn loadConPtyApi() !ConPtyApi {
    const module = GetModuleHandleW(std.unicode.utf8ToUtf16LeStringLiteral("kernel32.dll")) orelse return error.Kernel32Unavailable;
    const create = GetProcAddress(module, "CreatePseudoConsole") orelse return error.ConPtyUnavailable;
    const resize = GetProcAddress(module, "ResizePseudoConsole") orelse return error.ConPtyUnavailable;
    const close = GetProcAddress(module, "ClosePseudoConsole") orelse return error.ConPtyUnavailable;
    return .{
        .create = @ptrCast(@alignCast(create)),
        .resize = @ptrCast(@alignCast(resize)),
        .close = @ptrCast(@alignCast(close)),
    };
}

fn coordFor(columns: u16, rows: u16) !COORD {
    const max: u16 = std.math.maxInt(i16);
    if (columns == 0 or rows == 0 or columns > max or rows > max) return error.InvalidSize;
    return .{ .X = @intCast(columns), .Y = @intCast(rows) };
}

const FileProbe = struct {
    allocator: std.mem.Allocator,

    pub fn isFile(self: FileProbe, path: []const u8) bool {
        const wide = std.unicode.utf8ToUtf16LeAllocZ(self.allocator, path) catch return false;
        defer self.allocator.free(wide);
        const attributes = GetFileAttributesW(wide.ptr);
        return attributes != INVALID_FILE_ATTRIBUTES and attributes & FILE_ATTRIBUTE_DIRECTORY == 0;
    }
};

fn searchPath(allocator: std.mem.Allocator) ![]u8 {
    const name = std.unicode.utf8ToUtf16LeStringLiteral("PATH");
    const length = GetEnvironmentVariableW(name, null, 0);
    if (length == 0) return allocator.dupe(u8, "");
    const wide = try allocator.alloc(u16, length);
    defer allocator.free(wide);
    const written = GetEnvironmentVariableW(name, wide.ptr, length);
    if (written == 0 or written >= length) return allocator.dupe(u8, "");
    return std.unicode.utf16LeToUtf8Alloc(allocator, wide[0..written]);
}

fn resolveProgram(allocator: std.mem.Allocator, program: []const u8) ![:0]u16 {
    const path = try searchPath(allocator);
    defer allocator.free(path);
    const resolved = try command_line.resolve(allocator, program, path, FileProbe{ .allocator = allocator }) orelse return error.ProgramNotFound;
    defer allocator.free(resolved);
    return std.unicode.utf8ToUtf16LeAllocZ(allocator, resolved);
}

const Console = struct {
    lock: SRWLOCK = .{},
    api: ConPtyApi,
    handle: HPCON,
    input: HANDLE,
    open: bool = true,

    fn write(self: *Console, bytes: []const u8) void {
        AcquireSRWLockExclusive(&self.lock);
        defer ReleaseSRWLockExclusive(&self.lock);
        if (self.open) (HandleWriter{ .handle = self.input }).writeAll(bytes) catch {};
    }

    fn resize(self: *Console, columns: u16, rows: u16) void {
        const coord = coordFor(columns, rows) catch return;
        AcquireSRWLockExclusive(&self.lock);
        defer ReleaseSRWLockExclusive(&self.lock);
        if (self.open and self.api.resize(self.handle, coord) < 0) diag("ResizePseudoConsole failed", .{});
    }

    fn close(self: *Console) void {
        AcquireSRWLockExclusive(&self.lock);
        defer ReleaseSRWLockExclusive(&self.lock);
        if (!self.open) return;
        self.open = false;
        self.api.close(self.handle);
        closeHandle(self.input);
    }
};

const Session = struct {
    console: Console,
    output: HANDLE,
    process: HANDLE,
    job: HANDLE,
    pid: u32,
};

fn createJob() !HANDLE {
    const job = CreateJobObjectW(null, null) orelse return error.CreateJobFailed;
    errdefer closeHandle(job);
    var limits = std.mem.zeroes(JOBOBJECT_EXTENDED_LIMIT_INFORMATION);
    limits.BasicLimitInformation.LimitFlags = JOB_OBJECT_LIMIT_KILL_ON_JOB_CLOSE;
    if (SetInformationJobObject(job, JOB_OBJECT_EXTENDED_LIMIT_INFORMATION_CLASS, @ptrCast(&limits), @sizeOf(JOBOBJECT_EXTENDED_LIMIT_INFORMATION)) == FALSE) {
        return error.ConfigureJobFailed;
    }
    return job;
}

fn spawn(options: Options, allocator: std.mem.Allocator) !Session {
    const api = try loadConPtyApi();
    const size = try coordFor(options.columns, options.rows);

    const application = try resolveProgram(allocator, options.program);
    defer allocator.free(application);
    const line_utf8 = try command_line.build(allocator, options.program, options.arguments);
    defer allocator.free(line_utf8);
    const line = try std.unicode.utf8ToUtf16LeAllocZ(allocator, line_utf8);
    defer allocator.free(line);

    var input_read: HANDLE = undefined;
    var input_write: HANDLE = undefined;
    if (CreatePipe(&input_read, &input_write, null, 0) == FALSE) return error.CreatePipeFailed;
    defer closeHandle(input_read);
    errdefer closeHandle(input_write);

    var output_read: HANDLE = undefined;
    var output_write: HANDLE = undefined;
    if (CreatePipe(&output_read, &output_write, null, 0) == FALSE) return error.CreatePipeFailed;
    defer closeHandle(output_write);
    errdefer closeHandle(output_read);

    var console: HPCON = undefined;
    if (api.create(size, input_read, output_write, 0, &console) < 0) return error.CreatePseudoConsoleFailed;
    errdefer api.close(console);

    const job = try createJob();
    errdefer closeHandle(job);

    var attribute_size: usize = 0;
    _ = InitializeProcThreadAttributeList(null, 1, 0, &attribute_size);
    if (attribute_size == 0) return error.AttributeListFailed;
    const attribute_memory = try allocator.alignedAlloc(u8, .of(usize), attribute_size);
    defer allocator.free(attribute_memory);
    const attribute_list: *anyopaque = @ptrCast(attribute_memory.ptr);
    if (InitializeProcThreadAttributeList(attribute_list, 1, 0, &attribute_size) == FALSE) return error.AttributeListFailed;
    defer DeleteProcThreadAttributeList(attribute_list);
    if (UpdateProcThreadAttribute(attribute_list, 0, PROC_THREAD_ATTRIBUTE_PSEUDOCONSOLE, console, @sizeOf(HPCON), null, null) == FALSE) {
        return error.AttributeListFailed;
    }

    var startup = std.mem.zeroes(STARTUPINFOEXW);
    startup.StartupInfo.cb = @sizeOf(STARTUPINFOEXW);
    startup.StartupInfo.dwFlags = STARTF_USESTDHANDLES;
    startup.StartupInfo.hStdInput = @ptrFromInt(INVALID_HANDLE_VALUE);
    startup.StartupInfo.hStdOutput = @ptrFromInt(INVALID_HANDLE_VALUE);
    startup.StartupInfo.hStdError = @ptrFromInt(INVALID_HANDLE_VALUE);
    startup.lpAttributeList = attribute_list;

    var info: PROCESS_INFORMATION = undefined;
    const flags = EXTENDED_STARTUPINFO_PRESENT | CREATE_SUSPENDED | CREATE_UNICODE_ENVIRONMENT;
    if (CreateProcessW(application.ptr, line.ptr, null, null, FALSE, flags, null, null, &startup.StartupInfo, &info) == FALSE) {
        diag("CreateProcessW failed with error {d}", .{GetLastError()});
        return error.CreateProcessFailed;
    }
    defer closeHandle(info.hThread);
    errdefer closeHandle(info.hProcess);
    errdefer _ = TerminateProcess(info.hProcess, 1);

    if (AssignProcessToJobObject(job, info.hProcess) == FALSE) return error.AssignJobFailed;
    if (ResumeThread(info.hThread) == INFINITE) return error.ResumeFailed;

    return .{
        .console = .{ .api = api, .handle = console, .input = input_write },
        .output = output_read,
        .process = info.hProcess,
        .job = job,
        .pid = info.dwProcessId,
    };
}

const OutputContext = struct {
    output: HANDLE,
    stdout: HANDLE,
};

fn outputLoop(context: *const OutputContext) void {
    const writer = HandleWriter{ .handle = context.stdout };
    const payload = protocol.dataPayload(&output_frame);
    while (true) {
        var read: DWORD = 0;
        if (ReadFile(context.output, payload.ptr, @intCast(payload.len), &read, null) == FALSE) return;
        if (read == 0) return;
        writer.writeAll(protocol.encodeDataFrame(&output_frame, read)) catch return;
    }
}

const InputContext = struct {
    stdin: HANDLE,
    console: *Console,
    stop: HANDLE,
    rejected: std.atomic.Value(bool) = .init(false),
};

fn inputLoop(context: *InputContext) void {
    defer _ = SetEvent(context.stop);
    while (true) {
        var header_bytes: [protocol.header_length]u8 = undefined;
        readExact(context.stdin, &header_bytes) catch return;

        const header = protocol.decodeHeader(&header_bytes) catch |err| return reject(context, err);
        protocol.validateClientFrame(header) catch |err| return reject(context, err);

        const payload = client_payload[0..header.length];
        readExact(context.stdin, payload) catch return;

        switch (header.frame_type) {
            .client_data => context.console.write(payload),
            .resize => {
                const size = protocol.parseResize(payload) catch continue;
                context.console.resize(size.columns, size.rows);
            },
            .terminate => return,
            else => unreachable,
        }
    }
}

fn reject(context: *InputContext, err: anyerror) void {
    diag("invalid frame from the client: {s}", .{@errorName(err)});
    context.rejected.store(true, .release);
}

fn finishProcess(session: *Session) DWORD {
    if (WaitForSingleObject(session.process, terminate_grace_milliseconds) != WAIT_OBJECT_0) {
        _ = TerminateJobObject(session.job, 1);
        _ = WaitForSingleObject(session.process, INFINITE);
    }
    var exit_code: DWORD = 1;
    if (GetExitCodeProcess(session.process, &exit_code) == FALSE or exit_code == STILL_ACTIVE) exit_code = 1;
    return exit_code;
}

pub fn run(options: Options, allocator: std.mem.Allocator) u8 {
    const stdin = stdHandle(STD_INPUT_HANDLE) orelse return 1;
    const stdout = stdHandle(STD_OUTPUT_HANDLE) orelse return 1;
    const writer = HandleWriter{ .handle = stdout };

    active_session = spawn(options, allocator) catch |err| {
        diag("failed to start ConPTY: {s}", .{@errorName(err)});
        protocol.writeError(writer, switch (err) {
            error.ConPtyUnavailable => "unsupported-platform: ConPTY requires Windows 10 version 1809 or later",
            error.ProgramNotFound => "the program was not found on PATH",
            else => "failed to start the ConPTY session",
        });
        return 1;
    };
    defer closeHandle(active_session.process);
    defer closeHandle(active_session.output);
    defer active_session.console.close();

    const stop = CreateEventW(null, TRUE, FALSE, null) orelse return 1;

    protocol.writeReady(writer, active_session.pid, GetCurrentProcessId()) catch return 1;

    const output_context = OutputContext{ .output = active_session.output, .stdout = stdout };
    const output_thread = std.Thread.spawn(.{}, outputLoop, .{&output_context}) catch return 1;

    active_input = .{ .stdin = stdin, .console = &active_session.console, .stop = stop };
    const input_thread = std.Thread.spawn(.{}, inputLoop, .{&active_input}) catch {
        active_session.console.close();
        output_thread.join();
        return 1;
    };
    input_thread.detach();

    const waits = [_]HANDLE{ active_session.process, stop };
    _ = WaitForMultipleObjects(waits.len, &waits, FALSE, INFINITE);

    active_session.console.close();
    const exit_code = finishProcess(&active_session);
    output_thread.join();

    if (active_input.rejected.load(.acquire)) protocol.writeError(writer, "invalid frame from the client");
    protocol.writeExit(writer, @bitCast(exit_code), 0) catch return 1;
    return 0;
}
