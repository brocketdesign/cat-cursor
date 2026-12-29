#!/bin/zsh
# Build both renderers with identical settings. All test images stay off screen.
set -euo pipefail
cd "${0:A:h:h}"
mkdir -p build/bench/original
git archive "${1:-320436985a25f86e9e4518ab54f4dce4d7f83117}" Sources | tar -xf - -C build/bench/original
for variant in original optimized; do
  src=Sources
  if [[ $variant == original ]]; then src=build/bench/original/Sources; fi
  cat "$src/Renderer.swift" Tests/RenderBench.swift > build/bench/main.swift
  cat >> build/bench/main.swift <<'SWIFT'
func overlayWindow(_ size: CGSize, level: Int) -> NSWindow { fatalError() }
enum Look { static let now = Look.yarn; case yarn; var accentHex: String { "A04023" } }
func L(_ key: String) -> String { key }
SWIFT
  swiftc -O -wmo -target "$(uname -m)-apple-macos14.0" "$src"/{Rig,Pose,Powers,Style,Toys,Follower}.swift build/bench/main.swift -o "build/bench/run-$variant"
done
