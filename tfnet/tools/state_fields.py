#!/usr/bin/env python3
"""Field list of TF.State's snapshot, generated from the model classes.

TF.Net describes the state a peer compares; it does not compute it. This tool reads the MessagePack
model of the state (``src/state/TF.State.Domain``) at the pinned commit and writes the field list as
JSON: every class, its ``[Key(n)]`` and the type of each keyed property. That is the ``TF.State/0``
schema a second implementation has to reproduce to compare two peers.

Usage:
    python3 -I tfnet/tools/state_fields.py src/state/TF.State.Domain > tfnet/protocol/state/tf-state-0.json
    python3 -I tfnet/tools/state_fields.py --check src/state/TF.State.Domain tfnet/protocol/state/tf-state-0.json

``--check`` regenerates and compares, so the committed file cannot drift from the model.
"""
import json
import pathlib
import re
import sys

KEY = re.compile(r"\[Key\((\d+)\)\]")
PROP = re.compile(r"public\s+(?:override\s+)?([\w\.\<\>\[\]\?, ]+?)\s+(\w+)\s*\{\s*get")
# MessagePack keys public fields as well as properties (PlayerCorpse keeps three of them).
FIELD = re.compile(r"public\s+(?:readonly\s+)?([\w\.\<\>\[\]\?, ]+?)\s+(\w+)\s*;")
CLASS = re.compile(r"\b(?:class|struct|enum)\s+(\w+)")


def fields_of(text):
    """(class, key, type, name) for every [Key(n)] property in one source file."""
    out = []
    current = None
    pending_key = None
    for line in text.splitlines():
        stripped = line.strip()
        if stripped.startswith("//"):
            continue
        match = CLASS.search(stripped)
        if match:
            current = match.group(1)
        key = KEY.search(stripped)
        if key:
            pending_key = int(key.group(1))
            continue
        if pending_key is not None:
            prop = PROP.search(stripped) or FIELD.search(stripped)
            if prop:
                out.append((current, pending_key, prop.group(1).strip(), prop.group(2)))
                pending_key = None
            elif stripped and not stripped.startswith("//"):
                # [Key(n)] on its own line is followed by the property on the next one.
                pending_key = pending_key if stripped.startswith("[") else None
    return out


def build(root):
    root = pathlib.Path(root)
    classes, annotations = {}, 0
    for path in sorted(root.rglob("*.cs")):
        text = path.read_text(encoding="utf-8", errors="replace")
        annotations += len([line for line in text.splitlines()
                            if KEY.search(line) and not line.strip().startswith("//")])
        for cls, key, typ, name in fields_of(text):
            if cls is None:
                continue
            classes.setdefault(cls, []).append(
                {"key": key, "name": name, "type": typ, "file": path.relative_to(root).as_posix()})
    for entries in classes.values():
        entries.sort(key=lambda e: e["key"])
    return {
        "format": "tf-state/0",
        "source": "src/state/TF.State.Domain (MessagePack model of the snapshot)",
        "note": "Generated from the model's [Key(n)] annotations; TF.Net describes these fields, it does "
                "not decide them. A digest over them is what two peers compare (docs/protocols.md, Game).",
        "classes": len(classes),
        "keys": sum(len(v) for v in classes.values()),
        "annotations": annotations,
        "field_lists": dict(sorted(classes.items())),
    }


def main(argv):
    if argv and argv[0] == "--check":
        root, committed = argv[1], pathlib.Path(argv[2])
        generated = build(root)
        if json.loads(committed.read_text(encoding="utf-8")) != generated:
            print(f"{committed}: differs from the model — regenerate it", file=sys.stderr)
            return 1
        print(f"{committed}: matches the model ({generated['classes']} classes, {generated['keys']} keys)")
        return 0
    root = argv[0] if argv else "src/state/TF.State.Domain"
    data = build(root)
    if data["annotations"] != data["keys"]:
        print(f"warning: {data['annotations']} [Key(n)] annotations, {data['keys']} parsed properties",
              file=sys.stderr)
    json.dump(data, sys.stdout, indent=1, sort_keys=False)
    sys.stdout.write("\n")
    return 0


if __name__ == "__main__":
    sys.exit(main(sys.argv[1:]))
