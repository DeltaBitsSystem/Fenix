const std = @import("std");

pub fn appendQuoted(allocator: std.mem.Allocator, list: *std.ArrayList(u8), argument: []const u8) !void {
    try list.append(allocator, '"');
    var backslashes: usize = 0;

    for (argument) |character| {
        switch (character) {
            '\\' => backslashes += 1,
            '"' => {
                try list.appendNTimes(allocator, '\\', backslashes * 2 + 1);
                try list.append(allocator, '"');
                backslashes = 0;
            },
            else => {
                try list.appendNTimes(allocator, '\\', backslashes);
                backslashes = 0;
                try list.append(allocator, character);
            },
        }
    }

    try list.appendNTimes(allocator, '\\', backslashes * 2);
    try list.append(allocator, '"');
}

pub fn build(allocator: std.mem.Allocator, program: []const u8, arguments: []const [:0]const u8) ![]u8 {
    var line: std.ArrayList(u8) = .empty;
    errdefer line.deinit(allocator);
    try appendQuoted(allocator, &line, program);
    for (arguments) |argument| {
        try line.append(allocator, ' ');
        try appendQuoted(allocator, &line, argument);
    }
    return line.toOwnedSlice(allocator);
}

pub fn isBareName(program: []const u8) bool {
    return std.mem.indexOfAny(u8, program, "\\/:") == null;
}

fn hasExtension(program: []const u8) bool {
    return std.mem.indexOfScalar(u8, program, '.') != null;
}

pub fn resolve(allocator: std.mem.Allocator, program: []const u8, search_path: []const u8, probe: anytype) !?[]u8 {
    if (!isBareName(program)) return try allocator.dupe(u8, program);

    const suffix: []const u8 = if (hasExtension(program)) "" else ".exe";
    var directories = std.mem.splitScalar(u8, search_path, ';');

    while (directories.next()) |raw| {
        const directory = std.mem.trim(u8, std.mem.trim(u8, raw, " "), "\"");
        if (directory.len == 0) continue;

        const separator: []const u8 = if (directory[directory.len - 1] == '\\' or directory[directory.len - 1] == '/') "" else "\\";
        const candidate = try std.mem.concat(allocator, u8, &.{ directory, separator, program, suffix });
        if (probe.isFile(candidate)) return candidate;
        allocator.free(candidate);
    }

    return null;
}

fn expectCommandLine(expected: []const u8, program: []const u8, arguments: []const [:0]const u8) !void {
    const line = try build(std.testing.allocator, program, arguments);
    defer std.testing.allocator.free(line);
    try std.testing.expectEqualStrings(expected, line);
}

test "arguments are quoted following the CommandLineToArgvW rules" {
    try expectCommandLine("\"cmd.exe\" \"/c\" \"echo ok\"", "cmd.exe", &.{ "/c", "echo ok" });
    try expectCommandLine("\"a\" \"say \\\"hi\\\"\"", "a", &.{"say \"hi\""});
    try expectCommandLine("\"a\" \"C:\\dir\\\\\"", "a", &.{"C:\\dir\\"});
    try expectCommandLine("\"a\" \"x\\\\\\\"y\"", "a", &.{"x\\\"y"});
    try expectCommandLine("\"a\" \"\"", "a", &.{""});
}

const FakeFiles = struct {
    files: []const []const u8,

    pub fn isFile(self: FakeFiles, path: []const u8) bool {
        for (self.files) |file| {
            if (std.mem.eql(u8, file, path)) return true;
        }
        return false;
    }
};

test "bare program names are searched on PATH, never in the working directory" {
    const files = FakeFiles{ .files = &.{ "C:\\Windows\\System32\\cmd.exe", "C:\\Tools\\pwsh.exe" } };
    const allocator = std.testing.allocator;

    const cmd = (try resolve(allocator, "cmd.exe", "C:\\Tools;C:\\Windows\\System32", files)).?;
    defer allocator.free(cmd);
    try std.testing.expectEqualStrings("C:\\Windows\\System32\\cmd.exe", cmd);

    const pwsh = (try resolve(allocator, "pwsh", " \"C:\\Tools\\\" ;;C:\\Windows\\System32", files)).?;
    defer allocator.free(pwsh);
    try std.testing.expectEqualStrings("C:\\Tools\\pwsh.exe", pwsh);

    try std.testing.expectEqual(@as(?[]u8, null), try resolve(allocator, "missing", "C:\\Tools", files));
}

test "explicit paths are used as given" {
    const files = FakeFiles{ .files = &.{} };
    const path = (try resolve(std.testing.allocator, "C:\\Shells\\nu.exe", "C:\\Tools", files)).?;
    defer std.testing.allocator.free(path);
    try std.testing.expectEqualStrings("C:\\Shells\\nu.exe", path);
}
