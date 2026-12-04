const std = @import("std");

pub fn InputQueue(comptime capacity: usize) type {
    return struct {
        const Self = @This();

        bytes: [capacity]u8 = undefined,
        start: usize = 0,
        end: usize = 0,

        pub fn pending(self: *const Self) []const u8 {
            return self.bytes[self.start..self.end];
        }

        pub fn isEmpty(self: *const Self) bool {
            return self.start == self.end;
        }

        pub fn freeSpace(self: *const Self) usize {
            return capacity - (self.end - self.start);
        }

        pub fn push(self: *Self, data: []const u8) error{QueueFull}!void {
            if (data.len > self.freeSpace()) return error.QueueFull;
            if (data.len > capacity - self.end) self.compact();
            @memcpy(self.bytes[self.end..][0..data.len], data);
            self.end += data.len;
        }

        pub fn consume(self: *Self, count: usize) void {
            std.debug.assert(count <= self.end - self.start);
            self.start += count;
            if (self.start == self.end) self.clear();
        }

        pub fn clear(self: *Self) void {
            self.start = 0;
            self.end = 0;
        }

        fn compact(self: *Self) void {
            const length = self.end - self.start;
            @memmove(self.bytes[0..length], self.bytes[self.start..self.end]);
            self.start = 0;
            self.end = length;
        }
    };
}

test "pushed bytes come out in order across partial consumption" {
    var queue: InputQueue(8) = .{};
    try queue.push("abcde");
    queue.consume(3);
    try std.testing.expectEqualStrings("de", queue.pending());
    try queue.push("fghij");
    try std.testing.expectEqualStrings("defghij", queue.pending());
    try std.testing.expectEqual(@as(usize, 1), queue.freeSpace());
}

test "a full queue rejects data without losing what it holds" {
    var queue: InputQueue(4) = .{};
    try queue.push("abcd");
    try std.testing.expectError(error.QueueFull, queue.push("e"));
    try std.testing.expectEqualStrings("abcd", queue.pending());
}

test "consuming everything resets the queue" {
    var queue: InputQueue(4) = .{};
    try queue.push("ab");
    queue.consume(2);
    try std.testing.expect(queue.isEmpty());
    try queue.push("wxyz");
    try std.testing.expectEqualStrings("wxyz", queue.pending());
}
