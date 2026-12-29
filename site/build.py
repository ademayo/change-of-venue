#!/usr/bin/env python3
"""Validate Change of Venue site content and generate assets/content-data.js.

Stdlib only. Exits non-zero without writing output when content or local
references are invalid. Use --check to verify the bundle is current without
writing (exit 2 when missing or stale).
"""

from __future__ import annotations

import argparse
import hashlib
import json
import os
import re
import sys
import tempfile
from datetime import date, datetime
from html.parser import HTMLParser
from pathlib import Path
from urllib.parse import unquote, urlsplit

SCHEMA_VERSION = 1
THEMES = ("dive-bar", "theater", "club")
STATUSES = ("scheduled", "cancelled", "postponed")
PLATFORMS = ("linux", "windows")
ARCHES = ("x86_64",)
CHANNELS = ("stable", "beta", "nightly")
ARTWORK_SUFFIXES = (".webp", ".png", ".jpg", ".jpeg")

SHOW_REQUIRED = (
    "id",
    "title",
    "performers",
    "venue",
    "theme",
    "startTime",
    "description",
    "artwork",
    "status",
    "joinUrl",
)
SHOW_OPTIONAL = ("durationMinutes", "promotionLabel", "promotionDisclosure", "illustrative")
SHOW_ALLOWED = set(SHOW_REQUIRED) | set(SHOW_OPTIONAL)

BUILD_REQUIRED = (
    "version",
    "platform",
    "arch",
    "url",
    "sizeBytes",
    "sha256",
    "releaseDate",
    "notes",
    "channel",
)
BUILD_ALLOWED = set(BUILD_REQUIRED)

ID_RE = re.compile(r"^[a-z0-9]+(?:-[a-z0-9]+)*$")
SEMVER_RE = re.compile(r"^\d+\.\d+\.\d+(?:-[0-9A-Za-z.-]+)?(?:\+[0-9A-Za-z.-]+)?$")
UTC_RE = re.compile(r"^\d{4}-\d{2}-\d{2}T\d{2}:\d{2}:\d{2}Z$")
DATE_RE = re.compile(r"^\d{4}-\d{2}-\d{2}$")
SHA256_RE = re.compile(r"^[0-9a-fA-F]{64}$")
CSS_URL_RE = re.compile(r"url\(\s*(?:\"([^\"]*)\"|'([^']*)'|([^)\s]+))\s*\)")

BUNDLE_REL = Path("assets") / "content-data.js"


class ValidationError(Exception):
    def __init__(self, errors):
        self.errors = list(errors)
        super().__init__("; ".join(self.errors))


def _is_int(value):
    return isinstance(value, int) and not isinstance(value, bool)


def _is_text(value):
    return isinstance(value, str) and bool(value.strip())


def _resolve_local(root: Path, ref: str):
    """Return a resolved path inside root for a relative reference, else None."""
    parsed = urlsplit(ref)
    if parsed.scheme or parsed.netloc:
        return None
    raw_path = unquote(parsed.path)
    if not raw_path or raw_path.startswith("/"):
        return None
    root_resolved = root.resolve()
    candidate = (root_resolved / raw_path).resolve()
    if candidate != root_resolved and root_resolved not in candidate.parents:
        return None
    return candidate


def _is_web_url(ref: str):
    parsed = urlsplit(ref)
    return parsed.scheme.lower() in ("http", "https") and bool(parsed.netloc)


def _load_json(path: Path, label: str, errors):
    try:
        return json.loads(path.read_text(encoding="utf-8"))
    except FileNotFoundError:
        errors.append(f"{label}: file is missing")
    except UnicodeDecodeError as exc:
        errors.append(f"{label}: not valid UTF-8 ({exc})")
    except json.JSONDecodeError as exc:
        errors.append(f"{label}: invalid JSON at line {exc.lineno} column {exc.colno}: {exc.msg}")
    return None


def validate_shows(data, root: Path, errors=None):
    if errors is None:
        errors = []
    label = "shows.json"
    if not isinstance(data, dict):
        errors.append(f"{label}: root must be an object")
        return errors

    extra = sorted(set(data) - {"schemaVersion", "shows"})
    if extra:
        errors.append(f"{label}: unknown field(s): {', '.join(extra)}")
    for missing in ("schemaVersion", "shows"):
        if missing not in data:
            errors.append(f"{label}: missing required field '{missing}'")
    if "schemaVersion" in data:
        value = data["schemaVersion"]
        if not _is_int(value) or value != SCHEMA_VERSION:
            errors.append(f"{label}: schemaVersion must be integer {SCHEMA_VERSION}")

    if "shows" not in data:
        return errors
    shows = data["shows"]
    if not isinstance(shows, list):
        errors.append(f"{label}: 'shows' must be an array")
        return errors

    seen_ids = set()
    for index, show in enumerate(shows):
        prefix = f"shows[{index}]"
        if not isinstance(show, dict):
            errors.append(f"{prefix}: show must be an object")
            continue

        extra = sorted(set(show) - SHOW_ALLOWED)
        if extra:
            errors.append(f"{prefix}: unknown field(s): {', '.join(extra)}")
        for missing in SHOW_REQUIRED:
            if missing not in show:
                errors.append(f"{prefix}: missing required field '{missing}'")

        if "id" in show:
            value = show["id"]
            if not isinstance(value, str) or not ID_RE.match(value):
                errors.append(f"{prefix}.id: must be a lowercase slug (a-z, 0-9, single hyphens)")
            elif value in seen_ids:
                errors.append(f"{prefix}.id: duplicate show id '{value}'")
            else:
                seen_ids.add(value)

        for field in ("title", "venue", "description"):
            if field in show and not _is_text(show[field]):
                errors.append(f"{prefix}.{field}: must be a non-empty string")

        if "performers" in show:
            performers = show["performers"]
            if not isinstance(performers, list) or not performers:
                errors.append(f"{prefix}.performers: must be a non-empty array of strings")
            else:
                for p_index, performer in enumerate(performers):
                    if not _is_text(performer):
                        errors.append(f"{prefix}.performers[{p_index}]: must be a non-empty string")

        if "theme" in show:
            if show["theme"] not in THEMES:
                errors.append(f"{prefix}.theme: must be one of {', '.join(THEMES)}")

        if "startTime" in show:
            value = show["startTime"]
            if not isinstance(value, str) or not UTC_RE.match(value):
                errors.append(f"{prefix}.startTime: must be UTC ISO 8601 (YYYY-MM-DDTHH:MM:SSZ)")
            else:
                try:
                    datetime.strptime(value, "%Y-%m-%dT%H:%M:%SZ")
                except ValueError:
                    errors.append(f"{prefix}.startTime: is not a valid calendar date/time")

        if "durationMinutes" in show:
            value = show["durationMinutes"]
            if not _is_int(value) or not (1 <= value <= 1440):
                errors.append(f"{prefix}.durationMinutes: must be an integer from 1 to 1440")

        if "artwork" in show:
            value = show["artwork"]
            if not _is_text(value):
                errors.append(f"{prefix}.artwork: must be a non-empty relative path")
            elif not value.startswith("assets/img/"):
                errors.append(f"{prefix}.artwork: must be a local path under assets/img/")
            else:
                resolved = _resolve_local(root, value)
                if resolved is None:
                    errors.append(f"{prefix}.artwork: path escapes the site directory")
                elif resolved.suffix.lower() not in ARTWORK_SUFFIXES:
                    errors.append(f"{prefix}.artwork: must be a WebP or PNG/JPEG image")
                elif not resolved.is_file():
                    errors.append(f"{prefix}.artwork: file does not exist: {value}")

        if "status" in show:
            if show["status"] not in STATUSES:
                errors.append(f"{prefix}.status: must be one of {', '.join(STATUSES)}")

        if "joinUrl" in show:
            value = show["joinUrl"]
            if not _is_text(value):
                errors.append(f"{prefix}.joinUrl: must be a non-empty string")
            elif _is_web_url(value):
                pass
            elif urlsplit(value).scheme:
                errors.append(f"{prefix}.joinUrl: unsupported URL scheme")
            else:
                resolved = _resolve_local(root, value)
                if resolved is None:
                    errors.append(f"{prefix}.joinUrl: local link escapes the site directory")
                elif not resolved.is_file():
                    errors.append(f"{prefix}.joinUrl: local link target does not exist: {value}")

        has_label = "promotionLabel" in show
        has_disclosure = "promotionDisclosure" in show
        if has_label != has_disclosure:
            errors.append(
                f"{prefix}: promotionLabel and promotionDisclosure must be provided together"
            )
        for field in ("promotionLabel", "promotionDisclosure"):
            if field in show and not _is_text(show[field]):
                errors.append(f"{prefix}.{field}: must be a non-empty string")

        if "illustrative" in show and not isinstance(show["illustrative"], bool):
            errors.append(f"{prefix}.illustrative: must be true or false")

    return errors


def _file_sha256(path: Path):
    digest = hashlib.sha256()
    with path.open("rb") as handle:
        for chunk in iter(lambda: handle.read(1024 * 1024), b""):
            digest.update(chunk)
    return digest.hexdigest()


def validate_builds(data, root: Path, errors=None):
    if errors is None:
        errors = []
    label = "builds.json"
    if not isinstance(data, dict):
        errors.append(f"{label}: root must be an object")
        return errors

    extra = sorted(set(data) - {"schemaVersion", "builds"})
    if extra:
        errors.append(f"{label}: unknown field(s): {', '.join(extra)}")
    for missing in ("schemaVersion", "builds"):
        if missing not in data:
            errors.append(f"{label}: missing required field '{missing}'")
    if "schemaVersion" in data:
        value = data["schemaVersion"]
        if not _is_int(value) or value != SCHEMA_VERSION:
            errors.append(f"{label}: schemaVersion must be integer {SCHEMA_VERSION}")

    if "builds" not in data:
        return errors
    builds = data["builds"]
    if not isinstance(builds, list):
        errors.append(f"{label}: 'builds' must be an array")
        return errors

    seen_identity = set()
    for index, build in enumerate(builds):
        prefix = f"builds[{index}]"
        if not isinstance(build, dict):
            errors.append(f"{prefix}: build must be an object")
            continue

        extra = sorted(set(build) - BUILD_ALLOWED)
        if extra:
            errors.append(f"{prefix}: unknown field(s): {', '.join(extra)}")
        for missing in BUILD_REQUIRED:
            if missing not in build:
                errors.append(f"{prefix}: missing required field '{missing}'")

        if "version" in build:
            value = build["version"]
            if not isinstance(value, str) or not SEMVER_RE.match(value):
                errors.append(f"{prefix}.version: must be a semantic version (e.g. 0.1.0)")

        if "platform" in build and build["platform"] not in PLATFORMS:
            errors.append(f"{prefix}.platform: must be one of {', '.join(PLATFORMS)}")
        if "arch" in build and build["arch"] not in ARCHES:
            errors.append(f"{prefix}.arch: must be one of {', '.join(ARCHES)}")
        if "channel" in build and build["channel"] not in CHANNELS:
            errors.append(f"{prefix}.channel: must be one of {', '.join(CHANNELS)}")

        if "releaseDate" in build:
            value = build["releaseDate"]
            if not isinstance(value, str) or not DATE_RE.match(value):
                errors.append(f"{prefix}.releaseDate: must be YYYY-MM-DD")
            else:
                try:
                    date.fromisoformat(value)
                except ValueError:
                    errors.append(f"{prefix}.releaseDate: is not a valid calendar date")

        if "notes" in build and not _is_text(build["notes"]):
            errors.append(f"{prefix}.notes: must be a non-empty string")

        if "sizeBytes" in build:
            value = build["sizeBytes"]
            if not _is_int(value) or value <= 0:
                errors.append(f"{prefix}.sizeBytes: must be a positive integer")

        if "sha256" in build:
            value = build["sha256"]
            if not isinstance(value, str) or not SHA256_RE.match(value):
                errors.append(f"{prefix}.sha256: must be 64 hexadecimal characters")

        local_path = None
        if "url" in build:
            value = build["url"]
            if not _is_text(value):
                errors.append(f"{prefix}.url: must be a non-empty string")
            elif _is_web_url(value):
                if urlsplit(value).scheme.lower() != "https":
                    errors.append(f"{prefix}.url: external download URLs must use https://")
            elif urlsplit(value).scheme:
                errors.append(f"{prefix}.url: unsupported URL scheme")
            else:
                local_path = _resolve_local(root, value)
                if local_path is None:
                    errors.append(f"{prefix}.url: local path escapes the site directory")
                elif not local_path.is_file():
                    errors.append(f"{prefix}.url: local artifact does not exist: {value}")

        if local_path is not None and local_path.is_file():
            if _is_int(build.get("sizeBytes")) and local_path.stat().st_size != build["sizeBytes"]:
                errors.append(
                    f"{prefix}.sizeBytes: local artifact is {local_path.stat().st_size} bytes, "
                    f"expected {build['sizeBytes']}"
                )
            if isinstance(build.get("sha256"), str) and SHA256_RE.match(build["sha256"]):
                actual = _file_sha256(local_path)
                if actual != build["sha256"].lower():
                    errors.append(f"{prefix}.sha256: local artifact sha256 is {actual}")

        if all(isinstance(build.get(key), str) for key in ("version", "platform", "arch", "channel")):
            identity = (build["version"], build["platform"], build["arch"], build["channel"])
            if identity in seen_identity:
                errors.append(f"{prefix}: duplicate build identity {identity}")
            else:
                seen_identity.add(identity)

    return errors


class _HtmlRefCollector(HTMLParser):
    def __init__(self):
        super().__init__(convert_charrefs=True)
        self.refs = []
        self.ids = set()

    def handle_starttag(self, tag, attrs):
        for name, value in attrs:
            if name == "id" and value:
                self.ids.add(value)
            elif name in ("href", "src") and value is not None:
                self.refs.append((tag, name, value))


def _skip_reference(ref: str, tag: str | None = None):
    value = ref.strip()
    low = value.lower()
    if not value or value.startswith("#"):
        return True
    if low.startswith(("mailto:", "tel:", "data:")):
        return True
    if tag == "a" and low.startswith(("http://", "https://")):
        return True
    return False


def _unsupported_reference(ref: str) -> bool:
    value = ref.strip()
    low = value.lower()
    if low.startswith("//"):
        return True
    return bool(urlsplit(value).scheme) and not low.startswith(("mailto:", "tel:", "data:", "http://", "https://"))


def validate_asset_references(root: Path, errors=None):
    if errors is None:
        errors = []
    root_resolved = root.resolve()
    generated_bundle = (root_resolved / BUNDLE_REL).resolve()

    for html_path in sorted(root.glob("*.html")):
        collector = _HtmlRefCollector()
        try:
            collector.feed(html_path.read_text(encoding="utf-8"))
            collector.close()
        except UnicodeDecodeError as exc:
            errors.append(f"{html_path.name}: not valid UTF-8 ({exc})")
            continue
        for tag, attr, ref in collector.refs:
            if _skip_reference(ref, tag):
                continue
            if _unsupported_reference(ref):
                errors.append(
                    f"{html_path.name}: external or unsupported scheme in <{tag} {attr}=\"{ref}\">"
                )
                continue
            parsed = urlsplit(ref)
            raw_path = unquote(parsed.path)
            if not raw_path or raw_path.startswith("/"):
                errors.append(
                    f"{html_path.name}: <{tag} {attr}=\"{ref}\"> must be a relative local path"
                )
                continue
            candidate = (html_path.parent / raw_path).resolve()
            if candidate != root_resolved and root_resolved not in candidate.parents:
                errors.append(f"{html_path.name}: reference escapes site: {ref}")
            elif candidate == generated_bundle:
                continue  # build writes this bundle after validation
            elif not candidate.is_file():
                errors.append(
                    f"{html_path.name}: missing local asset for <{tag} {attr}=\"{ref}\">"
                )

    for css_path in sorted(root.rglob("*.css")):
        text = css_path.read_text(encoding="utf-8")
        css_rel = css_path.relative_to(root_resolved)
        for match in CSS_URL_RE.finditer(text):
            ref = next(group for group in match.groups() if group is not None)
            if _skip_reference(ref):
                continue
            if _unsupported_reference(ref):
                errors.append(f"{css_rel}: external or unsupported scheme in url({ref})")
                continue
            parsed = urlsplit(ref)
            raw_path = unquote(parsed.path)
            if not raw_path or raw_path.startswith("/"):
                errors.append(f"{css_rel}: url({ref}) must be a relative local path")
                continue
            candidate = (css_path.parent / raw_path).resolve()
            if candidate != root_resolved and root_resolved not in candidate.parents:
                errors.append(f"{css_rel}: url({ref}) escapes site")
            elif not candidate.is_file():
                errors.append(f"{css_rel}: missing local asset url({ref})")

    return errors


def collect_site_payload(root: Path):
    root = root.resolve()
    errors = []
    shows_data = _load_json(root / "content" / "shows.json", "shows.json", errors)
    builds_data = _load_json(root / "content" / "builds.json", "builds.json", errors)

    payload = None
    content_errors = []
    if shows_data is not None:
        validate_shows(shows_data, root, content_errors)
    if builds_data is not None:
        validate_builds(builds_data, root, content_errors)
    errors.extend(content_errors)
    validate_asset_references(root, errors)

    if errors:
        raise ValidationError(errors)

    payload = {
        "schemaVersion": SCHEMA_VERSION,
        "shows": shows_data["shows"],
        "builds": builds_data["builds"],
    }
    return payload


def content_hash(payload):
    canonical = json.dumps(payload, sort_keys=True, separators=(",", ":"), ensure_ascii=False)
    return hashlib.sha256(canonical.encode("utf-8")).hexdigest()


def render_bundle(payload):
    bundle = {
        "schemaVersion": payload["schemaVersion"],
        "contentHash": content_hash(payload),
        "shows": payload["shows"],
        "builds": payload["builds"],
    }
    data = json.dumps(bundle, ensure_ascii=False, indent=2).replace("</", "<\\/")
    return (
        "/* Generated by site/build.py from content/shows.json and content/builds.json. */\n"
        "window.COV_CONTENT = "
        + data
        + ";\n"
    )


def write_bundle(root: Path, payload, check_only=False):
    target = root / BUNDLE_REL
    expected = render_bundle(payload)
    digest = content_hash(payload)

    if check_only:
        if not target.is_file():
            return 2, f"stale bundle: {BUNDLE_REL.as_posix()} is missing; run python3 site/build.py"
        try:
            current = target.read_text(encoding="utf-8")
        except UnicodeDecodeError:
            return 2, f"stale bundle: {BUNDLE_REL.as_posix()} is not UTF-8; run python3 site/build.py"
        if current != expected:
            return 2, f"stale bundle: {BUNDLE_REL.as_posix()} does not match content; run python3 site/build.py"
        return 0, f"bundle is current ({BUNDLE_REL.as_posix()}, content sha256 {digest})"

    target.parent.mkdir(parents=True, exist_ok=True)
    handle_fd, tmp_name = tempfile.mkstemp(
        prefix=".content-data.", suffix=".tmp", dir=target.parent
    )
    try:
        with os.fdopen(handle_fd, "w", encoding="utf-8", newline="\n") as handle:
            handle.write(expected)
            handle.flush()
            os.fsync(handle.fileno())
        os.chmod(tmp_name, 0o644)
        os.replace(tmp_name, target)
    except BaseException:
        try:
            os.unlink(tmp_name)
        except OSError:
            pass
        raise
    return 0, f"wrote {BUNDLE_REL.as_posix()} (content sha256 {digest})"


def main(argv=None):
    parser = argparse.ArgumentParser(description="Validate site content and generate content-data.js")
    parser.add_argument(
        "--root",
        type=Path,
        default=Path(__file__).resolve().parent,
        help="site root directory (default: directory containing build.py)",
    )
    parser.add_argument(
        "--check",
        action="store_true",
        help="validate and verify the generated bundle is current without writing",
    )
    args = parser.parse_args(argv)
    root = args.root.resolve()

    try:
        payload = collect_site_payload(root)
    except ValidationError as exc:
        print("site build failed:", file=sys.stderr)
        for error in exc.errors:
            print(f"  - {error}", file=sys.stderr)
        return 1

    try:
        code, message = write_bundle(root, payload, check_only=args.check)
    except OSError as exc:
        print(f"site build failed: cannot write bundle: {exc}", file=sys.stderr)
        return 1

    stream = sys.stdout if code == 0 else sys.stderr
    print(message, file=stream)
    return code


if __name__ == "__main__":
    sys.exit(main())
