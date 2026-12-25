![Cat Cursor settings](share/studio.png)

# Cat Cursor for Hyprland

Local Linux adaptation of [Cat Cursor](https://github.com/brocketdesign/cat-cursor).
The presets and sound effects come from upstream revision
`6c4a85cf945ceb73bed632f1c0c596e6c654696a`. The build translates the Windows
rig, poses and shader to C++ and OpenGL. The Hyprland event handling and Qt
editor are Linux-specific. The license in this directory covers the new
Linux code only. Upstream code and assets retain their existing terms.

Open Cat Cursor in the launcher to edit the current design. Hide or close the
window to keep the animal running. Use Quit to exit. Volume starts at zero.
The small dot at the paw is the click location. Disable Replace arrow to
keep the system cursor visible instead. Settings are saved in
`~/.config/CatCursor/Hyprland.conf`.

| Action | Control |
|---|---|
| Start, pause, or resume globally | Bind `catcursor --toggle` in Hyprland |
| Pause or resume in settings | Space |
| Show shortcuts | ? |
| Quit in settings | Q |
| Call out | Double click or change output volume |
| Throw yarn | Enable the ball, drag it, then release |
| Hearts or tumble | Shake gently or quickly |

`catcursor --background` starts without the editor. `catcursor --toggle`
starts it in the background or toggles an existing instance. The launcher
reopens the editor through the session bus. No autostart is required.

This build targets one monitor at (0,0), a Hyprland Lua session, systemd
user services, `pactl`, and readable `/dev/input/by-id/*-event-mouse`
devices. It observes mouse events without grabbing them. Reopen after
unplugging a mouse. The overlay passes input through to underlying windows,
including while throwing the yarn. Avoid dragging it over actionable items.
Cursor replacement temporarily hides every system cursor including text and
resize shapes. An independent helper restores visibility on exit or a missed
heartbeat. Emergency restore: `hyprctl eval 'hl.config({cursor={invisible=false}})'`.

Run the following commands from `linux/` in a full checkout. The build reads
animation code from `../windows/` and sound effects from `../Sounds/`.
Build with Python 3, GLM, libepoxy, OpenGL 4.3, CMake, C++20,
Qt 6 Quick, Multimedia, SVG, Wayland, LayerShellQt
and GoogleTest. Run `bin/test` then `cmake --install build --prefix ~/.local`.
`python import_styles.py` refreshes the preset data from `../Sources/Style.swift`.
The converter in `port.py` depends on the source layout at the revision above.
Review its line ranges when changing `Pose.cs`, `Rig.cs` or `cat.hlsl`.
