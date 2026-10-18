# Phase 9: Polish & Platform Support

> Historical: superseded by [ROADMAP.md](../../ROADMAP.md) and [roadmap/plan/](../plan/). Kept for traceability.

> Last updated: 2026-08-10
> Status: planned

DPI support, theming, accessibility, localization, multi-monitor, and auto-update.

---

## Phase 9: Polish & Platform Support
**Duration**: 3-4 weeks (1 developer) | **AI-automatable**: 40% | **Risk**: Medium

### 9.1 DPI/Scale Support (1 week, AI: 35%)

- Per-monitor DPI awareness
- Font size scaling
- Layout dimensions in density-independent pixels
- `wp_fractional_scale_manager_v1` for Wayland
- Per-Monitor DPI V2 for Windows

### 9.2 Theming System (3 days, AI: 55%)

- Light/dark theme toggle
- Custom theme creation
- Theme persistence (settings file)
- Per-control theme overrides

### 9.3 Accessibility (1 week, AI: 30%)

- Keyboard navigation for entire IDE
- Focus indicators (visible ring)
- Screen reader support (AT-SPI on Linux, UIA on Windows)
- Semantic roles on interactive elements
- High contrast theme
- WCAG 2.1 AA compliance

### 9.4 Localization (3 days, AI: 60%)

- Resource string externalization
- UI language switching
- Locale-aware formatting
- Start with English, Spanish

### 9.5 Multi-Monitor (3 days, AI: 40%)

- Detachable panels (float to separate window)
- Panel layout persistence
- DPI-aware scaling per monitor

### 9.6 Auto-Update (2 days, AI: 65%)

- Check for updates on startup
- Download and apply updates
- Rollback on failure
- Uses Velopack updater

---

## Timeline

| Task | Duration | AI: |
|---|---|---|
| DPI/Scale support | 1 week | 35% |
| Theming system | 3 days | 55% |
| Accessibility | 1 week | 30% |
| Localization | 3 days | 60% |
| Multi-monitor | 3 days | 40% |
| Auto-update | 2 days | 65% |

**Total**: ~3.5 weeks

---

## Exit Criteria
- Works on HiDPI screens
- Light and dark themes
- Keyboard-only navigation
- Screen reader compatible
- Multi-monitor support
- Auto-update mechanism
