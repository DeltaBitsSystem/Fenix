const std = @import("std");

pub const version: u16 = 1;
pub const header_length: usize = 5;
pub const max_frame_length: usize = 1024 * 1024;
pub const max_data_length: usize = 64 * 1024;

pub const FrameType = enum(u8) {
    ready = 0x01,
    data = 0x02,
    exit = 0x03,
    error_frame = 0x04,
    client_data = 0x11,
    resize = 0x12,
    terminate = 0x13,
};

pub const Header = struct {
    frame_type: FrameType,
    length: u32,
};

pub const Size = struct {
    columns: u16,
    rows: u16,
};

pub fn writeFrame(writer: anytype, frame_type: FrameType, payload: []const u8) !void {
    if (payload.len > max_frame_length) return error.FrameTooLarge;
    if (frame_type == .data and payload.len > max_data_length) return error.DataTooLarge;

    var header: [header_length]u8 = undefined;
    header[0] = @intFromEnum(frame_type);
    std.mem.writeInt(u32, header[1..5], @intCast(payload.len), .little);

    try writer.writeAll(&header);
    try writer.writeAll(payload);
}

pub fn decodeHeader(bytes: *const [header_length]u8) !Header {
    const frame_type = std.enums.fromInt(FrameType, bytes[0]) orelse return error.UnknownFrameType;
    const length = std.mem.readInt(u32, bytes[1..5], .little);
    if (length > max_frame_length) return error.FrameTooLarge;
    if (frame_type == .data and length > max_data_length) return error.DataTooLarge;
    if (frame_type == .client_data and length > max_data_length) return error.DataTooLarge;
    return .{ .frame_type = frame_type, .length = length };
}

pub fn validateClientFrame(header: Header) !void {
    switch (header.frame_type) {
        .client_data => {
            if (header.length > max_data_length) return error.DataTooLarge;
        },
        .resize => {
            if (header.length != 4) return error.InvalidResize;
        },
        .terminate => {
            if (header.length != 0) return error.InvalidTerminate;
        },
        else => return error.UnexpectedFrame,
    }
}

pub fn writeReady(writer: anytype, child_pid: u32, helper_pid: u32) !void {
    var payload: [10]u8 = undefined;
    std.mem.writeInt(u16, payload[0..2], version, .little);
    std.mem.writeInt(u32, payload[2..6], child_pid, .little);
    std.mem.writeInt(u32, payload[6..10], helper_pid, .little);
    try writeFrame(writer, .ready, &payload);
}

pub fn writeExit(writer: anytype, exit_code: i32, signal: u32) !void {
    var payload: [8]u8 = undefined;
    std.mem.writeInt(i32, payload[0..4], exit_code, .little);
    std.mem.writeInt(u32, payload[4..8], signal, .little);
    try writeFrame(writer, .exit, &payload);
}

pub fn writeError(writer: anytype, message: []const u8) void {
    writeFrame(writer, .error_frame, message) catch {};
}

pub fn parseResize(payload: []const u8) !Size {
    if (payload.len != 4) return error.InvalidResize;
    const columns = std.mem.readInt(u16, payload[0..2], .little);
    const rows = std.mem.readInt(u16, payload[2..4], .little);
    if (columns == 0 or rows == 0) return error.InvalidResize;
    return .{ .columns = columns, .rows = rows };
}

test "frame header round trip" {
    var buffer: [16]u8 = undefined;
    var stream = std.Io.Writer.fixed(&buffer);
    try writeFrame(&stream, .ready, "abc");
    const written = stream.buffered();
    try std.testing.expectEqual(@as(usize, 8), written.len);
    try std.testing.expectEqual(@as(u8, 0x01), written[0]);
    try std.testing.expectEqual(@as(u32, 3), std.mem.readInt(u32, written[1..5], .little));
}

test "unknown frame types are rejected" {
    var header = [5]u8{ 0x7f, 0, 0, 0, 0 };
    try std.testing.expectError(error.UnknownFrameType, decodeHeader(&header));
    header[0] = 0x02;
    header[1] = 0x01;
    header[2] = 0x00;
    header[3] = 0x01;
    header[4] = 0x00;
    try std.testing.expectError(error.DataTooLarge, decodeHeader(&header));
}

test "resize payload parsing" {
    const payload = [4]u8{ 100, 0, 30, 0 };
    const size = try parseResize(&payload);
    try std.testing.expectEqual(@as(u16, 100), size.columns);
    try std.testing.expectEqual(@as(u16, 30), size.rows);
    try std.testing.expectError(error.InvalidResize, parseResize(&[_]u8{ 0, 0, 0, 0 }));
}

test "client frames are validated" {
    try std.testing.expectError(error.UnexpectedFrame, validateClientFrame(.{ .frame_type = .ready, .length = 0 }));
    try std.testing.expectError(error.InvalidResize, validateClientFrame(.{ .frame_type = .resize, .length = 2 }));
    try std.testing.expectError(error.InvalidTerminate, validateClientFrame(.{ .frame_type = .terminate, .length = 1 }));
    try std.testing.expectError(error.DataTooLarge, validateClientFrame(.{ .frame_type = .client_data, .length = max_data_length + 1 }));
    try validateClientFrame(.{ .frame_type = .resize, .length = 4 });
    try validateClientFrame(.{ .frame_type = .terminate, .length = 0 });
    try validateClientFrame(.{ .frame_type = .client_data, .length = max_data_length });
}
