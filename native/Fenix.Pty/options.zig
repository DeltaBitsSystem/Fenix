pub const Options = struct {
    columns: u16,
    rows: u16,
    program: [:0]const u8,
    arguments: []const [:0]const u8,
};
