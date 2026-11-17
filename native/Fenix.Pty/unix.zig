const std = @import("std");
const builtin = @import("builtin");
const posix = std.posix;
const protocol = @import("protocol.zig");
const Options = @import("options.zig").Options;

const c = std.c;

extern "c" fn posix_openpt(flags: c_int) c_int;
extern "c" fn grantpt(fd: c_int) c_int;
extern "c" fn unlockpt(fd: c_int) c_int;
extern "c" fn ptsname(fd: c_int) ?[*:0]u8;
extern "c" fn fork() c_int;
extern "c" fn execvp(file: [*:0]const u8, argv: [*:null]const ?[*:0]const u8) c_int;
extern "c" fn _exit(status: c_int) noreturn;
extern "c" fn ioctl(fd: c_int, request: c_ulong, ...) c_int;
extern "c" fn close(fd: c_int) c_int;

const TIOCSCTTY: c_ulong = switch (builtin.os.tag) {
    .linux => 0x540e,
    .macos => 0x20007461,
    else => @compileError("fenix-pty supports linux and macos"),
};

const TIOCSWINSZ: c_ulong = switch (builtin.os.tag) {
    .linux => 0x5414,
    .macos => 0x80087467,
    else => @compileError("fenix-pty supports linux and macos"),
};

const Pty = struct {
    master: posix.fd_t,
    child: posix.pid_t,
};

const FdWriter = struct {
    fd: posix.fd_t,

    pub fn writeAll(self: FdWriter, bytes: []const u8) !void {
        var offset: usize = 0;
        while (offset < bytes.len) {
            const rc = c.write(self.fd, bytes.ptr + offset, bytes.len - offset);
            if (rc < 0) {
                if (c._errno().* == @intFromEnum(c.E.INTR)) continue;
                return error.WriteFailed;
            }
            if (rc == 0) return error.WriteZero;
            offset += @intCast(rc);
        }
    }
};

pub fn diag(comptime fmt: []const u8, args: anytype) void {
    var buffer: [512]u8 = undefined;
    const message = std.fmt.bufPrint(&buffer, "fenix-pty: " ++ fmt ++ "\n", args) catch return;
    writeAll(2, message) catch {};
}

pub fn writeStdoutError(message: []const u8) void {
    protocol.writeError(FdWriter{ .fd = 1 }, message);
}

fn writeAll(fd: posix.fd_t, bytes: []const u8) !void {
    try (FdWriter{ .fd = fd }).writeAll(bytes);
}

fn ptyOpenFlags() c_int {
    const flags: posix.O = .{ .ACCMODE = .RDWR, .NOCTTY = true };
    return @bitCast(@as(u32, @bitCast(flags)));
}

fn setWinsize(fd: posix.fd_t, columns: u16, rows: u16) !void {
    const size = posix.winsize{ .row = rows, .col = columns, .xpixel = 0, .ypixel = 0 };
    if (ioctl(fd, TIOCSWINSZ, &size) != 0) return error.WinsizeFailed;
}

fn buildArgv(allocator: std.mem.Allocator, options: Options) ![*:null]const ?[*:0]const u8 {
    const count = options.arguments.len + 2;
    const buffer = try allocator.alloc(?[*:0]const u8, count);
    buffer[0] = options.program.ptr;
    for (options.arguments, 0..) |argument, index| {
        buffer[index + 1] = argument.ptr;
    }
    buffer[count - 1] = null;
    return @ptrCast(buffer.ptr);
}

fn childExec(master: posix.fd_t, slave: posix.fd_t, argv: [*:null]const ?[*:0]const u8) noreturn {
    _ = close(master);
    if (c.setsid() < 0) childFail(slave, "setsid failed");
    if (ioctl(slave, TIOCSCTTY, @as(c_ulong, 0)) != 0) childFail(slave, "TIOCSCTTY failed");
    if (c.dup2(slave, 0) < 0) childFail(slave, "dup2 stdin failed");
    if (c.dup2(slave, 1) < 0) childFail(slave, "dup2 stdout failed");
    if (c.dup2(slave, 2) < 0) childFail(slave, "dup2 stderr failed");
    if (slave > 2) _ = close(slave);

    _ = execvp(argv[0].?, argv);
    childFail(-1, "exec failed");
}

fn childFail(slave: posix.fd_t, message: []const u8) noreturn {
    if (slave > 2) _ = close(slave);
    writeAll(2, "fenix-pty: ") catch {};
    writeAll(2, message) catch {};
    writeAll(2, "\n") catch {};
    _exit(127);
}

fn spawn(options: Options, allocator: std.mem.Allocator) !Pty {
    const master = posix_openpt(ptyOpenFlags());
    if (master < 0) return error.OpenPtyFailed;
    errdefer _ = close(master);

    if (grantpt(master) != 0) return error.GrantPtyFailed;
    if (unlockpt(master) != 0) return error.UnlockPtyFailed;

    const slave_name = ptsname(master) orelse return error.PtsNameFailed;
    const slave = try posix.openat(posix.AT.FDCWD, std.mem.span(slave_name), .{ .ACCMODE = .RDWR, .NOCTTY = true }, 0);
    errdefer _ = close(slave);

    try setWinsize(master, options.columns, options.rows);

    const argv = try buildArgv(allocator, options);
    const pid = fork();
    if (pid < 0) return error.ForkFailed;
    if (pid == 0) childExec(master, slave, argv);

    _ = close(slave);
    return .{ .master = master, .child = @intCast(pid) };
}

fn ignoreSigpipe() void {
    const action = posix.Sigaction{
        .handler = .{ .handler = posix.SIG.IGN },
        .mask = posix.sigemptyset(),
        .flags = 0,
    };
    posix.sigaction(posix.SIG.PIPE, &action, null);
}

fn statusToExit(raw: u32) struct { code: i32, signal: u32 } {
    if (posix.W.IFEXITED(raw)) {
        return .{ .code = @intCast(posix.W.EXITSTATUS(raw)), .signal = 0 };
    }
    if (posix.W.IFSIGNALED(raw)) {
        const signal: u32 = @intFromEnum(posix.W.TERMSIG(raw));
        return .{ .code = @intCast(128 + signal), .signal = signal };
    }
    return .{ .code = 0, .signal = 0 };
}

fn sleepMillis(milliseconds: u64) void {
    const request = c.timespec{
        .sec = @intCast(milliseconds / 1000),
        .nsec = @intCast((milliseconds % 1000) * 1000 * 1000),
    };
    _ = c.nanosleep(&request, null);
}

fn waitFor(pid: posix.pid_t, milliseconds: u64, status: *c_int) bool {
    var waited: u64 = 0;
    while (waited < milliseconds) {
        const result = c.waitpid(pid, status, posix.W.NOHANG);
        if (result == pid) return true;
        if (result == -1) return true;
        sleepMillis(20);
        waited += 20;
    }
    return false;
}

fn terminateChild(pid: posix.pid_t) u32 {
    var status: c_int = 0;
    posix.kill(-pid, posix.SIG.HUP) catch {};
    if (waitFor(pid, 500, &status)) return @bitCast(status);

    posix.kill(-pid, posix.SIG.TERM) catch {};
    if (waitFor(pid, 500, &status)) return @bitCast(status);

    posix.kill(-pid, posix.SIG.KILL) catch {};
    _ = c.waitpid(pid, &status, 0);
    return @bitCast(status);
}

fn reapChild(pid: posix.pid_t) u32 {
    var status: c_int = 0;
    const result = c.waitpid(pid, &status, 0);
    if (result == pid) return @bitCast(status);
    return 0;
}

const ClientFrame = union(enum) {
    frame: protocol.Header,
    closed,
    invalid: []const u8,
};

fn readClientFrame() ClientFrame {
    var header_bytes: [protocol.header_length]u8 = undefined;
    readExact(0, &header_bytes) catch return .closed;

    const header = protocol.decodeHeader(&header_bytes) catch |err| {
        return .{ .invalid = @errorName(err) };
    };

    protocol.validateClientFrame(header) catch |err| {
        return .{ .invalid = @errorName(err) };
    };

    return .{ .frame = header };
}

fn readExact(fd: posix.fd_t, buffer: []u8) !void {
    var offset: usize = 0;
    while (offset < buffer.len) {
        const count = try posix.read(fd, buffer[offset..]);
        if (count == 0) return error.EndOfStream;
        offset += count;
    }
}

fn readPayload(header: protocol.Header, buffer: []u8) ![]const u8 {
    const length: usize = @intCast(header.length);
    try readExact(0, buffer[0..length]);
    return buffer[0..length];
}

pub fn run(options: Options, allocator: std.mem.Allocator) u8 {
    const out = FdWriter{ .fd = 1 };
    ignoreSigpipe();

    const pty = spawn(options, allocator) catch |err| {
        diag("failed to start the pseudo terminal: {s}", .{@errorName(err)});
        protocol.writeError(out, "failed to start the pseudo terminal");
        return 1;
    };
    defer _ = close(pty.master);

    protocol.writeReady(out, @intCast(pty.child), @intCast(c.getpid())) catch return 1;

    var payload_buffer: [protocol.max_data_length]u8 = undefined;
    var master_open = true;
    var stdin_open = true;
    var terminate = false;

    while (master_open and stdin_open and !terminate) {
        var descriptors = [_]posix.pollfd{
            .{ .fd = 0, .events = posix.POLL.IN },
            .{ .fd = pty.master, .events = posix.POLL.IN },
        };

        _ = posix.poll(&descriptors, -1) catch |err| {
            diag("poll failed: {s}", .{@errorName(err)});
            terminate = true;
            break;
        };

        if (descriptors[0].revents & (posix.POLL.IN | posix.POLL.HUP | posix.POLL.ERR | posix.POLL.NVAL) != 0) {
            switch (readClientFrame()) {
                .closed => stdin_open = false,
                .invalid => |message| {
                    diag("invalid frame from the client: {s}", .{message});
                    protocol.writeError(out, "invalid frame from the client");
                    stdin_open = false;
                },
                .frame => |header| {
                    const payload = readPayload(header, &payload_buffer) catch {
                        stdin_open = false;
                        continue;
                    };

                    switch (header.frame_type) {
                        .client_data => writeAll(pty.master, payload) catch {},
                        .resize => {
                            const size = protocol.parseResize(payload) catch continue;
                            setWinsize(pty.master, size.columns, size.rows) catch |err| {
                                diag("resize failed: {s}", .{@errorName(err)});
                            };
                        },
                        .terminate => terminate = true,
                        else => {},
                    }
                },
            }
        }

        if (descriptors[1].revents & (posix.POLL.IN | posix.POLL.HUP | posix.POLL.ERR | posix.POLL.NVAL) != 0) {
            const count = posix.read(pty.master, &payload_buffer) catch |err| switch (err) {
                error.InputOutput => 0,
                else => blk: {
                    diag("read from the pseudo terminal failed: {s}", .{@errorName(err)});
                    break :blk 0;
                },
            };
            if (count == 0) {
                master_open = false;
            } else {
                protocol.writeFrame(out, .data, payload_buffer[0..count]) catch {
                    stdin_open = false;
                };
            }
        }
    }

    const raw_status = if (master_open) terminateChild(pty.child) else reapChild(pty.child);
    const exit = statusToExit(raw_status);
    protocol.writeExit(out, exit.code, exit.signal) catch return 1;
    return 0;
}
