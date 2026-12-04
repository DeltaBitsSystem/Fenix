const std = @import("std");
const builtin = @import("builtin");
const posix = std.posix;
const c = std.c;
const protocol = @import("protocol.zig");
const InputQueue = @import("input_queue.zig").InputQueue;
const Options = @import("options.zig").Options;

comptime {
    switch (builtin.os.tag) {
        .linux, .macos => {},
        else => @compileError("fenix-pty supports linux and macos on unix"),
    }
}

extern "c" fn posix_openpt(flags: c_int) c_int;
extern "c" fn grantpt(fd: c_int) c_int;
extern "c" fn unlockpt(fd: c_int) c_int;
extern "c" fn ptsname(fd: c_int) ?[*:0]u8;
extern "c" fn fork() c_int;
extern "c" fn execvp(file: [*:0]const u8, argv: [*:null]const ?[*:0]const u8) c_int;
extern "c" fn _exit(status: c_int) noreturn;
extern "c" fn ioctl(fd: c_int, request: c_ulong, ...) c_int;
extern "c" fn close(fd: c_int) c_int;

const TerminalRequest = struct {
    set_window_size: c_ulong,
    set_controlling_terminal: c_ulong,
};

const terminal_request: TerminalRequest = switch (builtin.os.tag) {
    .linux => .{ .set_window_size = std.os.linux.T.IOCSWINSZ, .set_controlling_terminal = std.os.linux.T.IOCSCTTY },
    .macos => .{ .set_window_size = 0x80087467, .set_controlling_terminal = 0x20007461 },
    else => unreachable,
};

const stdin_fd: posix.fd_t = 0;
const stdout_fd: posix.fd_t = 1;
const stderr_fd: posix.fd_t = 2;

const input_capacity = 256 * 1024;
const drain_idle_milliseconds = 100;
const drain_max_reads = 256;
const terminate_grace_milliseconds = 500;

const Pty = struct {
    master: posix.fd_t,
    child: posix.pid_t,
};

const Transfer = union(enum) {
    bytes: usize,
    would_block,
    closed,
};

var child_signal_pipe: [2]posix.fd_t = .{ -1, -1 };
var output_frame: [protocol.max_data_frame_length]u8 = undefined;
var client_payload: [protocol.max_data_length]u8 = undefined;
var input_queue: InputQueue(input_capacity) = .{};

fn errno() c.E {
    return @fromBackingInt(@intCast(c._errno().*));
}

fn readSome(fd: posix.fd_t, buffer: []u8) Transfer {
    while (true) {
        const rc = c.read(fd, buffer.ptr, buffer.len);
        if (rc > 0) return .{ .bytes = @intCast(rc) };
        if (rc == 0) return .closed;
        switch (errno()) {
            .INTR => continue,
            .AGAIN => return .would_block,
            else => return .closed,
        }
    }
}

fn writeSome(fd: posix.fd_t, bytes: []const u8) Transfer {
    while (true) {
        const rc = c.write(fd, bytes.ptr, bytes.len);
        if (rc >= 0) return .{ .bytes = @intCast(rc) };
        switch (errno()) {
            .INTR => continue,
            .AGAIN => return .would_block,
            else => return .closed,
        }
    }
}

const FdWriter = struct {
    fd: posix.fd_t,

    pub fn writeAll(self: FdWriter, bytes: []const u8) !void {
        var offset: usize = 0;
        while (offset < bytes.len) {
            switch (writeSome(self.fd, bytes[offset..])) {
                .bytes => |count| {
                    if (count == 0) return error.WriteZero;
                    offset += count;
                },
                .would_block, .closed => return error.WriteFailed,
            }
        }
    }
};

const stdout = FdWriter{ .fd = stdout_fd };

fn writeAll(fd: posix.fd_t, bytes: []const u8) !void {
    try (FdWriter{ .fd = fd }).writeAll(bytes);
}

pub fn diag(comptime fmt: []const u8, args: anytype) void {
    var buffer: [512]u8 = undefined;
    const message = std.fmt.bufPrint(&buffer, "fenix-pty: " ++ fmt ++ "\n", args) catch return;
    writeAll(stderr_fd, message) catch {};
}

pub fn writeStdoutError(message: []const u8) void {
    protocol.writeError(stdout, message);
}

fn pollRetry(descriptors: []posix.pollfd, timeout_milliseconds: c_int) !usize {
    while (true) {
        const rc = c.poll(descriptors.ptr, @intCast(descriptors.len), timeout_milliseconds);
        if (rc >= 0) return @intCast(rc);
        if (errno() == .INTR) continue;
        return error.PollFailed;
    }
}

fn addDescriptorFlags(fd: posix.fd_t, get: c_int, set: c_int, flags: c_int) !void {
    const current = c.fcntl(fd, get);
    if (current < 0) return error.FcntlFailed;
    if (c.fcntl(fd, set, current | flags) < 0) return error.FcntlFailed;
}

fn setNonBlocking(fd: posix.fd_t) !void {
    const nonblock: u32 = @bitCast(posix.O{ .NONBLOCK = true });
    try addDescriptorFlags(fd, c.F.GETFL, c.F.SETFL, @bitCast(nonblock));
}

fn setCloseOnExec(fd: posix.fd_t) !void {
    try addDescriptorFlags(fd, c.F.GETFD, c.F.SETFD, c.FD_CLOEXEC);
}

fn ptyOpenFlags() c_int {
    const flags: posix.O = .{ .ACCMODE = .RDWR, .NOCTTY = true };
    return @bitCast(@as(u32, @bitCast(flags)));
}

fn setWinsize(fd: posix.fd_t, columns: u16, rows: u16) !void {
    const size = posix.winsize{ .row = rows, .col = columns, .xpixel = 0, .ypixel = 0 };
    if (ioctl(fd, terminal_request.set_window_size, &size) != 0) return error.WinsizeFailed;
}

fn setSignal(signal: posix.SIG, handler: ?posix.Sigaction.handler_fn, flags: c_uint) void {
    const action = posix.Sigaction{
        .handler = .{ .handler = handler },
        .mask = posix.sigemptyset(),
        .flags = flags,
    };
    posix.sigaction(signal, &action, null);
}

fn onChildSignal(_: posix.SIG) callconv(.c) void {
    const saved = c._errno().*;
    const byte = [1]u8{0};
    _ = c.write(child_signal_pipe[1], &byte, 1);
    c._errno().* = saved;
}

fn installChildSignal() !void {
    if (c.pipe(&child_signal_pipe) != 0) return error.PipeFailed;
    for (child_signal_pipe) |fd| {
        try setNonBlocking(fd);
        try setCloseOnExec(fd);
    }
    setSignal(posix.SIG.CHLD, onChildSignal, posix.SA.RESTART | posix.SA.NOCLDSTOP);
}

fn buildArgv(allocator: std.mem.Allocator, options: Options) ![*:null]const ?[*:0]const u8 {
    const argv = try allocator.allocSentinel(?[*:0]const u8, options.arguments.len + 1, null);
    argv[0] = options.program.ptr;
    for (options.arguments, 1..) |argument, index| argv[index] = argument.ptr;
    return argv.ptr;
}

fn childExec(master: posix.fd_t, slave: posix.fd_t, argv: [*:null]const ?[*:0]const u8) noreturn {
    _ = close(master);
    setSignal(posix.SIG.PIPE, posix.SIG.DFL, 0);
    setSignal(posix.SIG.CHLD, posix.SIG.DFL, 0);
    const empty = posix.sigemptyset();
    posix.sigprocmask(posix.SIG.SETMASK, &empty, null);

    if (c.setsid() < 0) childFail(slave, "setsid failed");
    if (ioctl(slave, terminal_request.set_controlling_terminal, @as(c_ulong, 0)) != 0) childFail(slave, "TIOCSCTTY failed");
    if (c.dup2(slave, stdin_fd) < 0) childFail(slave, "dup2 stdin failed");
    if (c.dup2(slave, stdout_fd) < 0) childFail(slave, "dup2 stdout failed");
    if (c.dup2(slave, stderr_fd) < 0) childFail(slave, "dup2 stderr failed");
    if (slave > stderr_fd) _ = close(slave);

    _ = execvp(argv[0].?, argv);
    childFail(-1, "exec failed");
}

fn childFail(slave: posix.fd_t, message: []const u8) noreturn {
    if (slave > stderr_fd) _ = close(slave);
    writeAll(stderr_fd, "fenix-pty: ") catch {};
    writeAll(stderr_fd, message) catch {};
    writeAll(stderr_fd, "\n") catch {};
    _exit(127);
}

fn spawn(options: Options, allocator: std.mem.Allocator) !Pty {
    const argv = try buildArgv(allocator, options);

    const master = posix_openpt(ptyOpenFlags());
    if (master < 0) return error.OpenPtyFailed;
    errdefer _ = close(master);

    if (grantpt(master) != 0) return error.GrantPtyFailed;
    if (unlockpt(master) != 0) return error.UnlockPtyFailed;
    try setCloseOnExec(master);

    const slave_name = ptsname(master) orelse return error.PtsNameFailed;
    const slave = try posix.openat(posix.AT.FDCWD, std.mem.span(slave_name), .{ .ACCMODE = .RDWR, .NOCTTY = true, .CLOEXEC = true }, 0);
    defer _ = close(slave);

    try setWinsize(master, options.columns, options.rows);

    const pid = fork();
    if (pid < 0) return error.ForkFailed;
    if (pid == 0) childExec(master, slave, argv);

    try setNonBlocking(master);
    return .{ .master = master, .child = @intCast(pid) };
}

const ExitStatus = struct { code: i32, signal: u32 };

fn statusToExit(raw: u32) ExitStatus {
    if (posix.W.IFEXITED(raw)) return .{ .code = @intCast(posix.W.EXITSTATUS(raw)), .signal = 0 };
    if (posix.W.IFSIGNALED(raw)) {
        const signal: u32 = @backingInt(posix.W.TERMSIG(raw));
        return .{ .code = @intCast(128 + signal), .signal = signal };
    }
    return .{ .code = 0, .signal = 0 };
}

fn tryReap(pid: posix.pid_t) ?u32 {
    var status: c_int = 0;
    while (true) {
        const result = c.waitpid(pid, &status, posix.W.NOHANG);
        if (result == pid) return @bitCast(status);
        if (result == 0) return null;
        if (errno() == .INTR) continue;
        return 0;
    }
}

fn reapWithin(pid: posix.pid_t, milliseconds: c_int) ?u32 {
    var elapsed: c_int = 0;
    while (true) {
        if (tryReap(pid)) |status| return status;
        if (elapsed >= milliseconds) return null;
        var none = [0]posix.pollfd{};
        _ = pollRetry(&none, 20) catch {};
        elapsed += 20;
    }
}

fn reapBlocking(pid: posix.pid_t) u32 {
    var status: c_int = 0;
    while (true) {
        const result = c.waitpid(pid, &status, 0);
        if (result == pid) return @bitCast(status);
        if (result < 0 and errno() == .INTR) continue;
        return 0;
    }
}

fn terminateChild(pid: posix.pid_t) u32 {
    const signals = [_]posix.SIG{ posix.SIG.HUP, posix.SIG.TERM };
    for (signals) |signal| {
        _ = c.kill(-pid, signal);
        if (reapWithin(pid, terminate_grace_milliseconds)) |status| return status;
    }
    _ = c.kill(-pid, posix.SIG.KILL);
    return reapBlocking(pid);
}

fn relayOutput(master: posix.fd_t) !Transfer {
    const payload = protocol.dataPayload(&output_frame);
    var filled: usize = 0;
    var last: Transfer = .would_block;

    while (filled < payload.len) {
        last = readSome(master, payload[filled..]);
        switch (last) {
            .bytes => |count| filled += count,
            .would_block, .closed => break,
        }
    }

    if (filled > 0) try stdout.writeAll(protocol.encodeDataFrame(&output_frame, filled));
    if (last == .closed) return .closed;
    return if (filled > 0) .{ .bytes = filled } else last;
}

fn flushInput(master: posix.fd_t) void {
    while (!input_queue.isEmpty()) {
        switch (writeSome(master, input_queue.pending())) {
            .bytes => |count| {
                if (count == 0) return;
                input_queue.consume(count);
            },
            .would_block => return,
            .closed => {
                input_queue.clear();
                return;
            },
        }
    }
}

fn drainChildSignals() void {
    var bytes: [64]u8 = undefined;
    while (true) {
        switch (readSome(child_signal_pipe[0], &bytes)) {
            .bytes => continue,
            .would_block, .closed => return,
        }
    }
}

fn readExact(fd: posix.fd_t, buffer: []u8) !void {
    var offset: usize = 0;
    while (offset < buffer.len) {
        switch (readSome(fd, buffer[offset..])) {
            .bytes => |count| offset += count,
            .would_block, .closed => return error.EndOfStream,
        }
    }
}

const ClientAction = enum { keep_going, stop };

fn handleClientFrame(master: posix.fd_t) ClientAction {
    var header_bytes: [protocol.header_length]u8 = undefined;
    readExact(stdin_fd, &header_bytes) catch return .stop;

    const header = protocol.decodeHeader(&header_bytes) catch |err| return rejectClient(err);
    protocol.validateClientFrame(header) catch |err| return rejectClient(err);

    const payload = client_payload[0..header.length];
    readExact(stdin_fd, payload) catch return .stop;

    switch (header.frame_type) {
        .client_data => {
            input_queue.push(payload) catch unreachable;
            flushInput(master);
        },
        .resize => {
            const size = protocol.parseResize(payload) catch return .keep_going;
            setWinsize(master, size.columns, size.rows) catch |err| diag("resize failed: {s}", .{@errorName(err)});
        },
        .terminate => return .stop,
        else => unreachable,
    }
    return .keep_going;
}

fn rejectClient(err: anyerror) ClientAction {
    diag("invalid frame from the client: {s}", .{@errorName(err)});
    protocol.writeError(stdout, "invalid frame from the client");
    return .stop;
}

const Outcome = union(enum) {
    child_exited: u32,
    master_closed,
    stopped,
};

const readable = posix.POLL.IN | posix.POLL.HUP | posix.POLL.ERR | posix.POLL.NVAL;

fn relay(pty: Pty) Outcome {
    while (true) {
        const accepts_client = input_queue.freeSpace() >= protocol.max_data_length;
        const master_events: i16 = if (input_queue.isEmpty()) posix.POLL.IN else posix.POLL.IN | posix.POLL.OUT;

        var descriptors = [_]posix.pollfd{
            .{ .fd = child_signal_pipe[0], .events = posix.POLL.IN, .revents = 0 },
            .{ .fd = pty.master, .events = master_events, .revents = 0 },
            .{ .fd = if (accepts_client) stdin_fd else -1, .events = posix.POLL.IN, .revents = 0 },
        };

        _ = pollRetry(&descriptors, -1) catch |err| {
            diag("poll failed: {s}", .{@errorName(err)});
            return .stopped;
        };

        if (descriptors[0].revents != 0) {
            drainChildSignals();
            if (tryReap(pty.child)) |status| return .{ .child_exited = status };
        }

        if (descriptors[1].revents & posix.POLL.OUT != 0) flushInput(pty.master);

        if (descriptors[1].revents & readable != 0) {
            const result = relayOutput(pty.master) catch return .stopped;
            if (result == .closed) return .master_closed;
        }

        if (descriptors[2].revents & readable != 0) {
            if (handleClientFrame(pty.master) == .stop) return .stopped;
        }
    }
}

fn drainOutput(master: posix.fd_t) void {
    var reads: usize = 0;
    while (reads < drain_max_reads) : (reads += 1) {
        var descriptors = [_]posix.pollfd{.{ .fd = master, .events = posix.POLL.IN, .revents = 0 }};
        const ready = pollRetry(&descriptors, drain_idle_milliseconds) catch return;
        if (ready == 0) return;
        const result = relayOutput(master) catch return;
        if (result != .bytes) return;
    }
}

pub fn run(options: Options, allocator: std.mem.Allocator) u8 {
    setSignal(posix.SIG.PIPE, posix.SIG.IGN, 0);

    installChildSignal() catch |err| {
        diag("failed to watch the child process: {s}", .{@errorName(err)});
        writeStdoutError("failed to start the pseudo terminal");
        return 1;
    };

    const pty = spawn(options, allocator) catch |err| {
        diag("failed to start the pseudo terminal: {s}", .{@errorName(err)});
        writeStdoutError("failed to start the pseudo terminal");
        return 1;
    };
    defer _ = close(pty.master);

    protocol.writeReady(stdout, @intCast(pty.child), @intCast(c.getpid())) catch return 1;

    const raw_status = switch (relay(pty)) {
        .child_exited => |status| blk: {
            drainOutput(pty.master);
            break :blk status;
        },
        .master_closed => reapWithin(pty.child, terminate_grace_milliseconds) orelse terminateChild(pty.child),
        .stopped => terminateChild(pty.child),
    };

    const exit = statusToExit(raw_status);
    protocol.writeExit(stdout, exit.code, exit.signal) catch return 1;
    return 0;
}

test "exit statuses follow the shell convention" {
    const exited = statusToExit(7 << 8);
    try std.testing.expectEqual(@as(i32, 7), exited.code);
    try std.testing.expectEqual(@as(u32, 0), exited.signal);
    const signalled = statusToExit(15);
    try std.testing.expectEqual(@as(i32, 143), signalled.code);
    try std.testing.expectEqual(@as(u32, 15), signalled.signal);
}
