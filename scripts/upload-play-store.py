#!/usr/bin/env python3
"""Uploads an Android App Bundle (.aab) to Google Play using the Play Developer API.

Prerequisites
-------------
1. A Google Cloud project with the "Google Play Android Developer API" enabled.
2. A service account (JSON key) in that project.
3. In Play Console -> Users and permissions, invite the service account e-mail and grant
   at least "Release to testing tracks" (or "Release to production") for this app.

Usage
-----
    python scripts/upload-play-store.py --aab path/to/app.aab --track internal
    python scripts/upload-play-store.py --aab app.aab --track production --status draft
    python scripts/upload-play-store.py --aab app.aab --track production \
        --status completed --user-fraction 0.2 --notes-file notes.txt

The service account key is taken from --credentials, else from the
PLAY_SERVICE_ACCOUNT_JSON environment variable, else from scripts/play-service-account.json
(which is git-ignored).
"""

from __future__ import annotations

import argparse
import os
import sys
import zipfile
from pathlib import Path
from typing import NoReturn

PACKAGE_DEFAULT = "com.dossoft.smartboydumpermaui"
TRACK_CHOICES = ("internal", "alpha", "beta", "production")
STATUS_CHOICES = ("draft", "completed", "halted")


def fail(message: str) -> NoReturn:
    print(f"ERROR: {message}", file=sys.stderr)
    raise SystemExit(1)


def _read_varint(data: bytes, pos: int) -> tuple[int, int]:
    result = 0
    shift = 0
    while pos < len(data):
        byte = data[pos]
        pos += 1
        result |= (byte & 0x7F) << shift
        if not byte & 0x80:
            return result, pos
        shift += 7
    raise ValueError("truncated varint")


def _walk_protobuf(data: bytes, depth: int = 0):
    """Yields (field_number, value) pairs; recurses into nested protobuf messages."""
    pos = 0
    while pos < len(data):
        try:
            key, pos = _read_varint(data, pos)
            field_number, wire_type = key >> 3, key & 0x07
            if wire_type == 0:
                value, pos = _read_varint(data, pos)
                yield field_number, value
            elif wire_type == 1:
                pos += 8
            elif wire_type == 2:
                length, pos = _read_varint(data, pos)
                payload = data[pos: pos + length]
                pos += length
                if depth < 12:
                    nested = list(_walk_protobuf(payload, depth + 1))
                    if nested:
                        yield field_number, nested
                yield field_number, payload
            elif wire_type == 5:
                pos += 4
            else:
                return
        except (ValueError, IndexError):
            return


def _nested(fields, depth: int):
    """Yields every nested protobuf message, depth-first."""
    yield fields
    if depth < 12:
        for _field, value in fields:
            if isinstance(value, list):
                yield from _nested(value, depth + 1)


def _find_attribute(manifest: bytes, wanted: str) -> str:
    """Finds an XmlNode attribute value by name in an AAB proto manifest.

    Attribute messages use field 2 (name) and field 3 (value); attributes are
    stored in the element's field 4.
    """
    for fields in _nested(list(_walk_protobuf(manifest)), 0):
        name = value = None
        for field, raw in fields:
            if isinstance(raw, bytes):
                if field == 2:
                    name = raw.decode("utf-8", "replace")
                elif field == 3:
                    value = raw.decode("utf-8", "replace")
        if name == wanted and value:
            return value
    return ""


def bundle_version(aab_path: Path) -> tuple[str, str]:
    """Reads versionName and versionCode from the bundle's protobuf manifest."""
    with zipfile.ZipFile(aab_path) as bundle:
        try:
            manifest = bundle.read("base/manifest/AndroidManifest.xml")
        except KeyError:
            fail("base/manifest/AndroidManifest.xml not found - is this a valid .aab?")
    return _find_attribute(manifest, "versionName"), _find_attribute(manifest, "versionCode")


def resolve_credentials(explicit: str | None) -> Path:
    candidates = []
    if explicit:
        candidates.append(Path(explicit))
    env = os.environ.get("PLAY_SERVICE_ACCOUNT_JSON")
    if env:
        candidates.append(Path(env))
    candidates.append(Path(__file__).resolve().parent / "play-service-account.json")

    for candidate in candidates:
        if candidate.is_file():
            return candidate.resolve()
    fail(
        "No service account key found. Pass --credentials <file.json>, set "
        "PLAY_SERVICE_ACCOUNT_JSON, or place the key at scripts/play-service-account.json."
    )


def main() -> int:
    parser = argparse.ArgumentParser(description="Upload an .aab to Google Play.")
    parser.add_argument("--aab", required=True, help="Path to the .aab file to upload")
    parser.add_argument("--package", default=PACKAGE_DEFAULT, help=f"Application id (default: {PACKAGE_DEFAULT})")
    parser.add_argument("--track", default="internal", choices=TRACK_CHOICES, help="Release track (default: internal)")
    parser.add_argument(
        "--status",
        default="completed",
        choices=STATUS_CHOICES,
        help="Release status; use 'draft' to prepare the release for a manual rollout in Play Console",
    )
    parser.add_argument("--user-fraction", type=float, default=None, help="Staged rollout fraction, e.g. 0.2")
    parser.add_argument("--notes-file", default=None, help="UTF-8 file with release notes (one line per bullet)")
    parser.add_argument("--notes-locale", default="de-DE", help="Language of the release notes (default: de-DE)")
    parser.add_argument("--credentials", default=None, help="Service account JSON key")
    parser.add_argument(
        "--changes-not-sent-for-review",
        action="store_true",
        help="Upload without sending for review (managed publishing)",
    )
    parser.add_argument("--dry-run", action="store_true", help="Validate input, do not call the API")
    args = parser.parse_args()

    aab_path = Path(args.aab).resolve()
    if not aab_path.is_file():
        fail(f"Bundle not found: {aab_path}")
    if aab_path.suffix.lower() != ".aab":
        fail(f"Not an .aab file: {aab_path}")

    version_name, version_code = bundle_version(aab_path)
    print(f"Bundle : {aab_path.name}")
    print(f"Package: {args.package}")
    print(f"Version: {version_name or '?'} (versionCode {version_code or '?'})")
    print(f"Track  : {args.track} [{args.status}]")

    notes = None
    if args.notes_file:
        notes_path = Path(args.notes_file).resolve()
        if not notes_path.is_file():
            fail(f"Release notes file not found: {notes_path}")
        notes = notes_path.read_text(encoding="utf-8").strip()
        print(f"Notes  : {notes_path.name} ({args.notes_locale})")

    if args.dry_run:
        print("\nDry run - no changes were sent to Google Play.")
        return 0

    credentials_path = resolve_credentials(args.credentials)
    print(f"Key    : {credentials_path}")

    from google.oauth2 import service_account
    from googleapiclient.discovery import build
    from googleapiclient.http import MediaFileUpload

    scopes = ["https://www.googleapis.com/auth/androidpublisher"]
    credentials = service_account.Credentials.from_service_account_file(str(credentials_path), scopes=scopes)
    service = build("androidpublisher", "v3", credentials=credentials, cache_discovery=False)

    edit_id = None
    try:
        edit = service.edits().insert(body={}, packageName=args.package).execute()
        edit_id = edit["id"]
        print(f"Edit   : {edit_id}")

        print("Uploading bundle ...")
        bundle = (
            service.edits()
            .bundles()
            .upload(
                packageName=args.package,
                editId=edit_id,
                media_body=MediaFileUpload(str(aab_path), mimetype="application/octet-stream", resumable=True),
            )
            .execute()
        )
        uploaded_code = bundle.get("versionCode")
        print(f"Uploaded versionCode {uploaded_code}")

        release = {"versionCodes": [str(uploaded_code)], "status": args.status}
        if args.status == "completed" and args.user_fraction is not None:
            release["userFraction"] = args.user_fraction
        if notes:
            release["releaseNotes"] = [{"language": args.notes_locale, "text": notes}]

        service.edits().tracks().update(
            packageName=args.package,
            editId=edit_id,
            track=args.track,
            body={"track": args.track, "releases": [release]},
        ).execute()

        commit_kwargs = {}
        if args.changes_not_sent_for_review:
            commit_kwargs["changesNotSentForReview"] = True
        result = service.edits().commit(packageName=args.package, editId=edit_id, **commit_kwargs).execute()
        edit_id = None
        print("\nUpload successful.")
        print(f"Edit committed: {result.get('id')}")
        print(f"Track: {args.track}, status: {result.get('track') or args.status}")
    except SystemExit:
        raise
    except Exception as exc:  # noqa: BLE001 - surface the API error verbatim
        if edit_id:
            try:
                service.edits().delete(packageName=args.package, editId=edit_id).execute()
                print("Rolled back the open edit.", file=sys.stderr)
            except Exception:  # noqa: BLE001
                pass
        fail(f"{type(exc).__name__}: {exc}")
    return 0


if __name__ == "__main__":
    raise SystemExit(main())
