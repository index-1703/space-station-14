# © SS220, An EULA/CLA with a hosting restriction, full text: https://raw.githubusercontent.com/SerbiaStrong-220/space-station-14/master/CLA.txt

"""Compare JSON dictionaries by file type and entry ID for the wiki API."""

import argparse
import json
import sys
from decimal import Decimal
from pathlib import Path


def build_object_without_duplicates(pairs):
    """Build a JSON object, rejecting duplicate keys at any nesting level."""
    result = {}
    for key, value in pairs:
        if key in result:
            raise ValueError(f"Duplicate JSON key: {key!r}")
        result[key] = value
    return result


def reject_invalid_constant(value):
    """Reject NaN and Infinity, which are not part of standard JSON."""
    raise ValueError(f"Invalid JSON constant: {value}")


def read_json_dictionary(path):
    """Read an {id: data} file and include its path in error messages."""
    try:
        # utf-8-sig also supports UTF-8 files with a BOM.
        with path.open(encoding="utf-8-sig") as stream:
            data = json.load(
                stream,
                object_pairs_hook=build_object_without_duplicates,
                parse_constant=reject_invalid_constant,
                # Parse integers as well, so every JSON number stays exact.
                parse_int=Decimal,
                parse_float=Decimal,
            )
        if not isinstance(data, dict):
            raise ValueError("Expected a top-level object keyed by entry ID")
        return data
    except (ValueError, OSError, UnicodeError) as error:
        raise ValueError(f"{path}: {error}") from error


def load_snapshot(directory):
    """Collect all JSON files in a directory into a {(type, id): data} dictionary."""
    entries = {}
    source_paths = {}

    for json_path in sorted(directory.rglob("*.json")):
        entry_type = json_path.stem
        file_entries = read_json_dictionary(json_path)

        for entry_id, data in file_entries.items():
            entry_key = (entry_type, entry_id)
            if entry_key in entries:
                raise ValueError(
                    f"{json_path}: Duplicate entry {entry_key!r}; "
                    f"already defined in {source_paths[entry_key]}"
                )
            entries[entry_key] = data
            source_paths[entry_key] = json_path

    return entries


def json_equal(before, after):
    """Compare JSON values, ignoring object key order but preserving array order."""
    # Python treats True == 1 and False == 0, but these are distinct JSON values.
    if isinstance(before, bool) or isinstance(after, bool):
        return type(before) is type(after) and before == after
    if isinstance(before, dict) and isinstance(after, dict):
        if before.keys() != after.keys():
            return False
        for key in before:
            if not json_equal(before[key], after[key]):
                return False
        return True
    if isinstance(before, list) and isinstance(after, list):
        if len(before) != len(after):
            return False
        for before_item, after_item in zip(before, after):
            if not json_equal(before_item, after_item):
                return False
        return True
    return before == after


def compare_snapshots(before, after):
    """Return added, updated, and removed entries for the API."""
    changes = {"added": [], "updated": [], "removed": []}
    # Sorting ensures a stable entry order in the output.
    all_entry_keys = sorted(before.keys() | after.keys())

    for entry_key in all_entry_keys:
        entry_type, entry_id = entry_key
        change = {"type": entry_type, "id": entry_id}

        if entry_key not in after:
            changes["removed"].append(change)
        elif entry_key not in before:
            change["data"] = after[entry_key]
            changes["added"].append(change)
        elif not json_equal(before[entry_key], after[entry_key]):
            change["data"] = after[entry_key]
            changes["updated"].append(change)

    return changes


def serialize_json(value, level=0):
    """Format JSON with exact Decimal numbers and two-space indentation."""
    if isinstance(value, Decimal):
        if not value.is_finite():
            raise ValueError(f"Invalid JSON number: {value}")
        # Decimal's finite representation is a JSON number, not a quoted string.
        return str(value)

    indentation = "  " * level
    child_indentation = "  " * (level + 1)

    if isinstance(value, dict):
        if not value:
            return "{}"
        members = []
        for key, item in value.items():
            encoded_key = json.dumps(key, ensure_ascii=False)
            encoded_value = serialize_json(item, level + 1)
            members.append(f"{child_indentation}{encoded_key}: {encoded_value}")
        return "{\n" + ",\n".join(members) + "\n" + indentation + "}"

    if isinstance(value, list):
        if not value:
            return "[]"
        items = [
            child_indentation + serialize_json(item, level + 1)
            for item in value
        ]
        return "[\n" + ",\n".join(items) + "\n" + indentation + "]"

    # Let the standard encoder handle escaping, booleans, null, and other scalars.
    return json.dumps(value, ensure_ascii=False, allow_nan=False)


def parse_arguments():
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument(
        "--before-path",
        type=Path,
        required=True,
        help="Directory containing JSON dictionaries before the changes (recursive)",
    )
    parser.add_argument(
        "--after-path",
        type=Path,
        required=True,
        help="Directory containing JSON dictionaries after the changes (recursive)",
    )
    parser.add_argument(
        "--output",
        type=Path,
        required=True,
        help="Output JSON file for the wiki API",
    )
    return parser.parse_args()


def validate_paths(before_path, after_path, output_path):
    """Reject missing input directories and output paths located inside them."""
    for directory in (before_path, after_path):
        if not directory.is_dir():
            raise ValueError(f"Input directory does not exist: {directory}")
        if output_path == directory or directory in output_path.parents:
            raise ValueError("Output must be outside the input directories")


def main():
    args = parse_arguments()

    try:
        before_path = args.before_path.resolve()
        after_path = args.after_path.resolve()
        output_path = args.output.resolve()
        validate_paths(before_path, after_path, output_path)

        before_entries = load_snapshot(before_path)
        after_entries = load_snapshot(after_path)
        changes = compare_snapshots(before_entries, after_entries)

        # Write the result only after validating both complete snapshots.
        # Keep insertion order: added/updated/removed and type/id/data.
        result = serialize_json(changes)
        output_path.write_text(result + "\n", encoding="utf-8")
    except (ValueError, OSError, UnicodeError, RecursionError) as error:
        print(f"Error: {error}", file=sys.stderr)
        return 1

    print(
        f"Added: {len(changes['added'])}, "
        f"updated: {len(changes['updated'])}, "
        f"removed: {len(changes['removed'])}"
    )
    return 0


if __name__ == "__main__":
    sys.exit(main())
