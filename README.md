# Cat Cursor

Your Mac's pointer, replaced by a little cat that runs after your mouse. Or a fox. Or a bunny.

![Characters running and talking](docs/demo.gif)

**[Download for Mac](https://github.com/brocketdesign/cat-cursor/releases/latest/download/Cat-Cursor.zip)** · macOS 14 or later, Apple Silicon and Intel · [Watch the video](https://github.com/brocketdesign/cat-cursor/releases/latest/download/cat-cursor-square.mp4)

## Install

1. Download and open the zip, then drag **Cat Cursor** to your Applications folder.
2. Open it. macOS blocks it the first time, because the app isn't registered with Apple (that needs a paid developer account).
3. Go to **System Settings > Privacy & Security**, scroll down and click **Open Anyway**. You only do this once.

The app asks for no permissions and never goes online. To turn the cat off, press Control-Option-Command-C or use its menu bar icon. Quitting brings your normal arrow back.

## What it does

![Every reaction](docs/reactions.png)

Clicks, scrolling, purring and dizzy falls have soft sound effects, and each animal has its own voice. Turn them on or off in the menu bar menu, or set the volume in the **Cursor** tab.

It also has a ball of yarn you can throw around the screen (in the menu bar menu).

## 12 characters

![The built-in characters](docs/characters.png)

## Make your own

Change the colours, pattern, eyes, ears, tail and accessories, use any emoji or your own picture, or press **Surprise me**. The app's icons change to match.

![The customize window](docs/make-your-own.png)

## Build it yourself

`./build.sh` builds the app, zips it and installs it in `~/Applications`. It needs Xcode's command line tools and nothing else.

| File | What's in it |
|---|---|
| `Pose.swift` | The moves |
| `Rig.swift` | The bones |
| `Renderer.swift` | The GPU drawing |
| `Follower.swift` | Reactions to the mouse |
| `Style.swift` | The built-in characters |

Your own styles are saved in `~/Library/Application Support/Cat Cursor/styles.json`. `CATCURSOR_DIR=$(mktemp -d) "build/Cat Cursor.app/Contents/MacOS/CatCursor" --logictest` runs the checks without moving your pointer. `promo/` draws the video and pictures, and `promo/sound.py` makes every sound and the music.

### Performance diagnostics

Build with `./build.sh --no-install` to avoid replacing your installed copy. The executable accepts:

- `--perf-benchmark`: offscreen rig, Metal and effects timings for each animation, without changing the pointer. Add `--reverse` to reverse the state order.
- `--perf-monitor`: five-second summaries of process CPU, memory, display-link timing, per-stage CPU wall time and Metal execution, grouped by animation and surface. Optional; off by default. Quit any running Cat Cursor before launching a normal monitored instance. `--perf-monitor --selftest` exercises a short scripted overlay without hiding or moving the real pointer.

The **Performance** tab in the Studio sidebar shows the last 60 seconds of cursor render submissions, process CPU and physical memory footprint. Select 0.5s, 1s or 5s sampling; the setting is remembered. The minute of history remains in memory while Cat Cursor runs, even with Studio closed. Curves and numeric transitions animate only while the panel is visible, and respect Reduce Motion. The frame-rate chart counts accepted cursor render submissions (or picture layer updates), not confirmed display presentations. CPU and memory include the Studio preview when open; close Studio for an overlay-only baseline.

GPU execution time is not GPU utilization, and callback frequency is not measured presentation FPS.

Inspired by the "Cat cursor" concept by [bitan paul (@bitan_builds)](https://x.com/bitan_builds/status/2136065279038029899). All code and drawings here were made from scratch.
