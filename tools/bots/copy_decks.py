#!/usr/bin/env python3
"""copy_decks.py <deck folder> <out> <built-in decks json>: copies the player's decks (read only) to <out>/decks and writes <out>/decks.json for one arena run,
leaving out a list identical to a deck the game ships."""
import json
import os
import re
import shutil
import sys


def cards(text):
    lines = (line.strip() for line in text.replace("\ufeff", "").splitlines())
    return sorted(re.sub(r"\s+", " ", line) for line in lines if line and not line.startswith("#") and not line.lower().startswith("legality"))


def read(path):
    with open(path, encoding="utf-8-sig") as f:
        return f.read()


def main(source, out, shipped):
    own = [cards(deck["text"]) for deck in json.loads(read(shipped))]
    folder = os.path.join(out, "decks")
    shutil.rmtree(folder, ignore_errors=True)  # a copy left by a start that failed
    os.makedirs(folder)
    decks = []
    for name in sorted(f for f in os.listdir(source) if f.endswith(".txt")):
        text = read(os.path.join(source, name))
        if cards(text) in own:
            print("left out, same as a built-in deck:", name[:-4])
            continue
        shutil.copy2(os.path.join(source, name), folder)
        decks.append({"name": name[:-4], "text": text})
    with open(os.path.join(out, "decks.json"), "w", encoding="utf-8") as f:
        json.dump(decks, f, ensure_ascii=False)
    print(len(decks), "decks copied")
    return 0 if len(decks) > 1 else 1


if __name__ == "__main__":
    sys.exit(main(*sys.argv[1:4]))
