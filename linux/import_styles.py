"""Extract preset data from the adjacent upstream checkout for local builds."""
import json
import re
from pathlib import Path

source = Path("../Sources/Style.swift").read_text()
styles = []
for line in source.splitlines():
    if not line.strip().startswith('Style(id: "'):
        continue
    style = dict(name="Midnight", animal="cat", pattern="solid", fur="050505",
                 fur2="292929", eye="E5B437", inner="161616", outline="FAFAF7",
                 accessory="none", accessoryColor="D8392F", hero="none", accent="E5B437",
                 word="MEOW!", emoji="🐸", head=1, ears=1, tail=1, chub=1, fluff=1,
                 pupilSize=.68, eyeSize=1, nose=False, pupil="050505")
    for key, value in re.findall(r'(\w+): ("[^"]*"|[^,)]+)', line):
        style[key] = value[1:] if value.startswith(".") else json.loads(value)
    styles.append(style)
assert len(styles) == 18, len(styles)
Path("src/styles.json").write_text(json.dumps(styles, ensure_ascii=False, indent=2))
