# Cat Cursor — Linux Port

Native Rust port of [`brocketdesign/cat-cursor`](https://github.com/brocketdesign/cat-cursor) for Linux:
- **Wayland** via `wlr-layer-shell` (`Layer::Overlay` click-through surface) + `evdev` global input + automatic `wl_pointer::Enter` cursor position sync and gain self-calibration.
- **X11** via `x11rb` (32-bit ARGB overlay + `XShape` empty input region + `XFixes` cursor hide/restore + `XQueryPointer`).

## Features

- All **12 built-in characters** + **6 superheroes** (`Voltpaw`, `Emberfox`, `Frostbun`, `Bouldor`, `Duskclaw`, `Novahound`) with power effects (lightning, fire, ice, quake, shadow smoke, stars).
- GPU rendering with **wgpu** (Vulkan/GL) using the ported SDF capsule shader (`src/shaders/cat.wgsl`, drawn only on the cat's bounding quad) and 2D effects shader (`src/shaders/fx.wgsl`).
- Full click-through overlay: clicks, drags, and scrolling pass straight through to underlying windows.
- System cursor stays visible and unmodified (no transparent cursor theme required).
- Supports both **relative mice** (`REL_X/Y/WHEEL`) and **touchpads** (`ABS_MT_POSITION_X/Y` / `ABS_X/Y` with physical `mm` resolution scaling) via `evdev`, with adaptive acceleration and automatic idle re-sync/gain calibration.
- Idle toys (yarn ball, wind-up mouse, feather, plush fish), throwable screen yarn ball, sound effects (`rodio`), system tray (`ksni` StatusNotifierItem), and standalone `egui` Settings Studio.
- 5 embedded languages (`en`, `es`, `fr`, `ja`, `zh-Hans`) plus runtime JSON language loading.

## Desktop / Compositor Compatibility

| Environment | Supported | Notes |
|---|---|---|
| **X11** (i3, Awesome, XFCE, MATE, Cinnamon, KDE/GNOME on X11) | Yes | Exact global pointer via `XQueryPointer` |
| **Wayland: niri, Hyprland, Sway, River, Labwc, Wayfire** | Yes | Uses `zwlr_layer_shell_v1` |
| **KDE Plasma (Wayland)** | Yes | KWin supports `zwlr_layer_shell_v1` |
| **COSMIC (Wayland)** | Yes | Supports `zwlr_layer_shell_v1` |
| **GNOME (Wayland / Mutter)** | No (native) | Mutter does not implement `wlr-layer-shell` |

## Requirements

For Wayland global mouse/touchpad/hotkey input via `evdev`, your user must be in the `input` group:

```bash
sudo usermod -aG input $USER
```

Log out and back in for the group change to take effect.

## Build

```bash
cd linux
cargo build --release
```

Binary output: `target/release/cat-cursor`.

## Usage

```bash
# Default (auto-selects Wayland or X11)
./target/release/cat-cursor

# Start with a specific character (e.g. marmalade, voltpaw, emberfox, fox, bunny...)
./target/release/cat-cursor --style voltpaw

# Force backend
./target/release/cat-cursor --backend wayland
./target/release/cat-cursor --backend x11

# Open Settings Studio (runs as a separate process, live-syncs config/styles)
./target/release/cat-cursor --settings

# Logic tests and offscreen PNG render test
./target/release/cat-cursor --logictest
./target/release/cat-cursor --render-test /tmp/cat.png marmalade

# Enable verbose sync/calibration logs
RUST_LOG=debug ./target/release/cat-cursor
```

## Hotkeys & Tray

- **`Ctrl + Alt + Shift + C`** — toggle Cat Cursor on/off.
- **`Ctrl + Alt + Shift + S`** — manually re-sync cursor position (Wayland).
- **System tray** — switch character, pick idle toy, toss/remove yarn ball, toggle sounds, re-sync cursor, open Settings Studio, quit.

Config and custom styles are stored in `~/.config/cat-cursor/` (or `$CATCURSOR_DIR`).

## Install

```bash
install -Dm755 target/release/cat-cursor ~/.local/bin/cat-cursor
```

Sound files are searched in `./Sounds`, `../Sounds`, relative to the binary, or `/usr/share/cat-cursor/Sounds`.
