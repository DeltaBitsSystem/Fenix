const std = @import("std");
const builtin = @import("builtin");
const Options = @import("options.zig").Options;

fn diag(comptime format: []const u8, args: anytype) void {
    if (builtin.os.tag == .windows) {
        @import("windows.zig").diag(format, args);
    } else {
        @import("unix.zig").diag(format, args);
    }
}

fn writeStdoutError(message: []const u8) void {
    if (builtin.os.tag == .windows) {
        @import("windows.zig").writeStdoutError(message);
    } else {
        @import("unix.zig").writeStdoutError(message);
    }
}

fn runPlatform(options: Options, allocator: std.mem.Allocator) u8 {
    if (builtin.os.tag == .windows) return @import("windows.zig").run(options, allocator);
    return @import("unix.zig").run(options, allocator);
}

fn usage(message: []const u8) u8 {
    diag("{s}", .{message});
    writeStdoutError(message);
    return 2;
}

pub fn main(init: std.process.Init.Minimal) u8 {
    const allocator = std.heap.page_allocator;
    const arguments = init.args.toSlice(allocator) catch return usage("out of memory");

    var columns: u16 = 0;
    var rows: u16 = 0;
    var index: usize = 1;

    while (index < arguments.len) {
        const argument = arguments[index];
        if (std.mem.eql(u8, argument, "--cols")) {
            index += 1;
            if (index >= arguments.len) return usage("--cols requires a value");
            columns = std.fmt.parseUnsigned(u16, arguments[index], 10) catch return usage("invalid --cols value");
        } else if (std.mem.eql(u8, argument, "--rows")) {
            index += 1;
            if (index >= arguments.len) return usage("--rows requires a value");
            rows = std.fmt.parseUnsigned(u16, arguments[index], 10) catch return usage("invalid --rows value");
        } else if (std.mem.eql(u8, argument, "--")) {
            index += 1;
            break;
        } else {
            return usage("unexpected argument before --");
        }
        index += 1;
    }

    if (columns == 0 or rows == 0) return usage("--cols and --rows must be positive");
    if (index >= arguments.len) return usage("a program is required after --");

    const options = Options{
        .columns = columns,
        .rows = rows,
        .program = arguments[index],
        .arguments = arguments[index + 1 ..],
    };

    return runPlatform(options, allocator);
}

test {
    _ = @import("protocol.zig");
    _ = @import("input_queue.zig");
    _ = @import("command_line.zig");
    if (builtin.os.tag != .windows) _ = @import("unix.zig");
}
