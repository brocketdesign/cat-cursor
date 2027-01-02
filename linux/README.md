![Cat Cursor settings](share/studio.png)

# Cat Cursor for Linux (experimental)

Based on the original experimental Linux adaptation by [Jiri Popek (jardous)](https://github.com/brocketdesign/cat-cursor/pull/10), commit `8e47c43`, retaining its MIT license. Local adaptation of [Cat Cursor](https://github.com/brocketdesign/cat-cursor).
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


## KDE Plasma Wayland

KDE support uses KWin's scripting API (`workspace.cursorPosChanged`) and a
native compositor scene effect. The app renders a small alpha-cropped sprite
through a sealed-size memfd shared-memory buffer, with one frame in flight;
KWin draws it as an ImageItem in its scene, not a transparent full-screen
window. This avoids forced blur from effects such as Better Blur DX without
changing their settings. The temporary pointer script and effect lease are
session-scoped. No `/dev/input` access is required and pointer coordinates
are not sent to a server. Without the matching native scene effect
(`catcursor_scene`, frame protocol 2), only the editor is available; no overlay
is created and the normal cursor remains visible.

Build the Qt companion as usual, then launch from the checkout:

    cmake -S linux -B linux/build
    cmake --build linux/build -j4
    linux/build/catcursor

For the KDE cursor overlay, pointer replacement, and button/wheel reactions,
build the native effect against the exact active KWin development headers
and version:

    cmake -S linux -B linux/build -DCATCURSOR_KWIN_EFFECT=ON
    cmake --build linux/build -j4
    linux/bin/test-kwin

The additional development tools are KWin development files and
extra-cmake-modules. GLM is discovered from the system or the ignored
`linux/.deps/glm` directory. The effect is never auto-installed or enabled at login. If it is already
installed, the application can load it for the current session and unload it
on normal exit. Start with `--no-native` to opt out of automatic loading. For a manually approved installation, a distro package or admin
may install only the `kwin-effect` component to Qt's plugin directory:

    cmake --install linux/build --prefix /usr --component kwin-effect

This installation usually requires administrator privileges; first verify that
the configured Qt plugins directory matches the local distro. The effect can
then be loaded explicitly for the current session:

    qdbus6 org.kde.KWin /Effects org.kde.kwin.Effects.loadEffect catcursor_scene
    linux/build/catcursor

Quit Cat Cursor before unloading:

    qdbus6 org.kde.KWin /Effects org.kde.kwin.Effects.unloadEffect catcursor_scene

The effect accepts a short lease only from the D-Bus owner of Cat Cursor.
It restores the pointer on app exit, after 1.8 seconds without a heartbeat,
on the lock screen, or when the effect is unloaded. Mouse reactions are sent
only to the owner of the lease; no keyboard data is collected. A disconnected
or unresponsive app cannot keep the system cursor hidden.

Limitations: tested on a single primary display (including fractional
scaling). Other compositors, multiple outputs, and X11 remain unsupported by
this KDE backend. The experimental Hyprland backend is retained, but was not
rerun on a physical Hyprland session. Upstream toy additions are not all ported;
the Linux editor includes the original animated rig, presets and yarn from PR #10.

### Tests

    ctest --test-dir linux/build --output-on-failure
    glslangValidator -S frag linux/build/cat.frag
    linux/build/catcursor --smoke-test
    linux/bin/test-kwin

The last command starts a private virtual KWin and D-Bus session on the local
computer, without installing a plugin into the running desktop. It checks
unauthorized lease denial, rendering, normal shutdown, heartbeat loss, and
process crash recovery. The native effect was tested against KWin 6.8.4 in a private compositor
and visually verified on a real single-display Garuda KDE session with
Better Blur DX enabled. Physical button/wheel reactions were not independently
verified. Older Plasma versions may require an API/ABI adaptation.

The source project has no top-level license file as of this revision. The MIT
file in this directory describes the new Linux code only. Please seek upstream
licensing clarification before standalone binary distribution.
