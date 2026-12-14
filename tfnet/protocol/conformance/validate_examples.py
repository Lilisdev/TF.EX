"""Validates every example of protocol/examples/manifest.json against its JSON Schema (v0 wire format).

Usage: python3 -I protocol/conformance/validate_examples.py protocol
Needs the `jsonschema` package (4.18+, with `referencing`).
"""
import json
import pathlib
import sys

from jsonschema import Draft202012Validator
from referencing import Registry, Resource

SCHEMA_BY_DIRECTION = {
    ("v0", "client"): "v0/client.json",
    ("v0", "server"): "v0/server.json",
    ("v0", "signaling-request"): "v0/signaling-request.json",
    ("v0", "signaling-event"): "v0/signaling-event.json",
    ("v0", "relay-event"): "v0/relay-event.json",
    ("v0", "relay-udp"): "v0/relay-udp.json",
}



def protocol_of(entry):
    """The protocol an example belongs to, as the manifest states it (tfnet/docs/protocols.md).

    The manifest is the single source of truth so that the Python runner and the C# tests cannot
    disagree about which protocol a message serves."""
    protocol = entry.get("protocol")
    if protocol not in ("matchmaking", "lobby", "game"):
        raise SystemExit(f"{entry.get('file')}: no protocol in the manifest (matchmaking|lobby|game)")
    return protocol


def main(root, only=None):
    root = pathlib.Path(root)
    schemas = {}
    registry = Registry()
    for path in sorted((root / "schema").rglob("*.json")):
        schema = json.loads(path.read_text())
        schemas[path.relative_to(root / "schema").as_posix()] = schema
        registry = registry.with_resource(schema["$id"], Resource.from_contents(schema))
    for schema in schemas.values():
        Draft202012Validator.check_schema(schema)

    manifest = json.loads((root / "examples" / "manifest.json").read_text())
    every = manifest["examples"]
    unknown = [e["file"] for e in every if protocol_of(e) not in
               ("matchmaking", "lobby", "game")]
    if unknown:
        raise SystemExit("no protocol for: " + ", ".join(sorted(unknown)))
    # --protocol narrows what is validated, not what must exist: the manifest/disk consistency below
    # always covers every example, so a filter can never hide a missing or an unlisted file.
    entries = [e for e in every if only is None or protocol_of(e) == only]
    listed = {entry["file"] for entry in every}
    on_disk = {p.relative_to(root / "examples").as_posix() for p in (root / "examples").rglob("*.json")} - {"manifest.json"}
    failures = [f"not in manifest: {f}" for f in sorted(on_disk - listed)]
    failures += [f"missing file: {f}" for f in sorted(listed - on_disk)]

    for entry in entries:
        schema_file = SCHEMA_BY_DIRECTION[(entry["version"], entry["direction"])]
        validator = Draft202012Validator(schemas[schema_file], registry=registry)
        instance = json.loads((root / "examples" / entry["file"]).read_text())
        errors = sorted(validator.iter_errors(instance), key=lambda e: e.path)
        if errors:
            failures.append(f"{entry['file']} vs {schema_file}: {errors[0].message[:300]}")

    for failure in failures:
        print("FAIL", failure)
    scope = f" ({only} only)" if only else ""
    print(f"{len(entries)} examples{scope}, {len(schemas)} schemas, {len(failures)} failures")
    return 1 if failures else 0


if __name__ == "__main__":
    args = sys.argv[1:]
    only = None
    if "--protocol" in args:
        i = args.index("--protocol")
        only = args[i + 1] if len(args) > i + 1 else ""
        if only not in ("matchmaking", "lobby", "game"):
            raise SystemExit("--protocol matchmaking|lobby|game")
        del args[i:i + 2]
    root = args[0] if args else "protocol"
    sys.exit(main(root, only))
