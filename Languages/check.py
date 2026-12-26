#!/usr/bin/env python3
"""Checks the language files. Mistakes stop it, warnings don't. It needs nothing but Python."""
import json, pathlib, re, sys

here, bad = pathlib.Path(__file__).parent, 0
base = lambda k: re.sub(r"\.(mac|windows)$", "", k)
slots = lambda s: set(re.findall(r"\{[a-z]+\}", s))

def once(pairs):
    d = {}
    for k, v in pairs:
        if k in d: raise ValueError(f'"{k}" is there twice')
        d[k] = v
    return d

def read(p):
    return json.loads(p.read_text(encoding="utf-8"), object_pairs_hook=once)

en = read(here / "en.json")["texts"]
for p in sorted(here.glob("*.json")):
    wrong, notes = [], []
    try:
        j = read(p); texts = j.get("texts")
        if not isinstance(texts, dict): raise ValueError('"texts" is missing')
        if not str(j.get("language") or "").strip(): wrong.append('"language" is empty')
        if j.get("code") != p.stem: wrong.append(f'"code" must be "{p.stem}", like the file\'s name')
        for k, v in texts.items():
            like = en.get(k, en.get(base(k)))
            if like is None: wrong.append(f"{k}: the app has no such text")
            elif not isinstance(v, str) or not v.strip(): wrong.append(f"{k}: empty")
            elif len(v) > 600: wrong.append(f"{k}: too long")
            elif slots(v) != slots(like): wrong.append(f"{k}: must contain {' '.join(sorted(slots(like))) or 'no {words}'}")
            elif k.startswith("word.") and len(v) > 10: wrong.append(f"{k}: longer than 10 characters")
        left = [k for k in en if base(k) == k and k not in texts]
        if left: notes.append(f"{len(left)} texts will be in English: {', '.join(left[:8])}{'…' if len(left) > 8 else ''}")
    except ValueError as e: wrong.append(str(e))
    print(("WRONG " if wrong else "fine  ") + p.name)
    for x in wrong: print("   - " + x)
    for x in notes: print("   note: " + x)
    bad += len(wrong)
sys.exit(bool(bad))
