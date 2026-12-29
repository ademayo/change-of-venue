#!/usr/bin/env python3
"""Offline stdlib self-check for the Change of Venue landing page (Phase 6.1/6.2)."""

from __future__ import annotations

import copy
import hashlib
import importlib.util
import json
import re
import shutil
import subprocess
import sys
import tempfile
import unittest
from html.parser import HTMLParser
from pathlib import Path

SITE_DIR = Path(__file__).resolve().parent
REPO_ROOT = SITE_DIR.parent
BUILD_PY = SITE_DIR / "build.py"

sys.dont_write_bytecode = True
_spec = importlib.util.spec_from_file_location("site_build", BUILD_PY)
site_build = importlib.util.module_from_spec(_spec)
_spec.loader.exec_module(site_build)


def load_content(name):
    return json.loads((SITE_DIR / "content" / name).read_text(encoding="utf-8"))


def show_doc():
    return copy.deepcopy(load_content("shows.json"))


def build_doc():
    return copy.deepcopy(load_content("builds.json"))


def valid_build():
    return {
        "version": "0.2.0",
        "platform": "linux",
        "arch": "x86_64",
        "url": "https://dl.example.test/change-of-venue-0.2.0-linux-x86_64.zip",
        "sizeBytes": 12345678,
        "sha256": "a" * 64,
        "releaseDate": "2027-01-15",
        "notes": "First public build.\nIncludes the Linux net library.",
        "channel": "stable",
    }


def external_builds_doc():
    return {"schemaVersion": 1, "builds": [valid_build()]}


def mutate_shows(mutate):
    doc = show_doc()
    mutate(doc)
    return site_build.validate_shows(doc, SITE_DIR, [])


def mutate_builds(mutate, root=SITE_DIR):
    doc = external_builds_doc()
    mutate(doc)
    return site_build.validate_builds(doc, Path(root), [])


def run_build(root, *extra):
    return subprocess.run(
        [sys.executable, str(BUILD_PY), "--root", str(root), *extra],
        capture_output=True,
        text=True,
        check=False,
    )


class PageParser(HTMLParser):
    def __init__(self):
        super().__init__(convert_charrefs=True)
        self.ids = set()
        self.hrefs = []
        self.srcs = []
        self.tags = []

    def handle_starttag(self, tag, attrs):
        attr_map = dict(attrs)
        self.tags.append((tag, attr_map))
        if attr_map.get("id"):
            self.ids.add(attr_map["id"])
        if attr_map.get("href") is not None:
            self.hrefs.append((tag, attr_map["href"]))
        if attr_map.get("src") is not None:
            self.srcs.append((tag, attr_map["src"]))


def parse_page(path):
    parser = PageParser()
    parser.feed(path.read_text(encoding="utf-8"))
    parser.close()
    return parser


def copy_site(tmp_path):
    target = Path(tmp_path) / "site"
    shutil.copytree(SITE_DIR, target)
    return target


class ShowValidationTests(unittest.TestCase):
    def test_shipped_shows_document_is_valid(self):
        doc = load_content("shows.json")
        self.assertEqual(site_build.validate_shows(doc, SITE_DIR, []), [])
        self.assertEqual(doc["schemaVersion"], 1)
        self.assertGreaterEqual(len(doc["shows"]), 1)

    def test_empty_shows_collection_is_valid(self):
        doc = {"schemaVersion": 1, "shows": []}
        self.assertEqual(site_build.validate_shows(doc, SITE_DIR, []), [])

    def test_optional_variants_accepted(self):
        def minimal(doc):
            show = doc["shows"][0]
            for field in ("durationMinutes", "promotionLabel", "promotionDisclosure", "illustrative"):
                show.pop(field, None)
            show["performers"] = ["Solo Act"]
            show["status"] = "scheduled"
            show["joinUrl"] = "https://shows.example.test/join/abc"
            show["startTime"] = "2028-02-29T19:00:00Z"

        self.assertEqual(mutate_shows(minimal), [])

        def cancelled(doc):
            show = doc["shows"][0]
            show["status"] = "cancelled"
            show["durationMinutes"] = 1440

        self.assertEqual(mutate_shows(cancelled), [])

        def postponed_promoted(doc):
            show = doc["shows"][0]
            show["status"] = "postponed"
            show["illustrative"] = False
            show["promotionLabel"] = "Featured"
            show["promotionDisclosure"] = "Promoted placement is labeled separately."

        self.assertEqual(mutate_shows(postponed_promoted), [])

    def test_broken_shows_root_rejected(self):
        cases = [
            ("unknown root field", lambda d: d.update({"extra": 1})),
            ("missing schemaVersion", lambda d: d.pop("schemaVersion")),
            ("wrong schemaVersion", lambda d: d.update({"schemaVersion": 2})),
            ("bool schemaVersion", lambda d: d.update({"schemaVersion": True})),
            ("missing shows", lambda d: d.pop("shows")),
            ("shows not array", lambda d: d.update({"shows": {}})),
            ("shows null", lambda d: d.update({"shows": None})),
            ("root not object", lambda d: None),
        ]
        for label, mutate in cases:
            with self.subTest(label):
                if label == "root not object":
                    errors = site_build.validate_shows([], SITE_DIR, [])
                else:
                    errors = mutate_shows(mutate)
                self.assertTrue(errors, f"expected rejection: {label}")

    def test_broken_show_required_fields_rejected(self):
        for field in site_build.SHOW_REQUIRED:
            with self.subTest(field):
                def mutate(doc, field=field):
                    doc["shows"][0].pop(field)
                self.assertTrue(mutate_shows(mutate), f"missing {field} accepted")

    def test_broken_show_id_rejected(self):
        cases = [
            ("uppercase", lambda d: d["shows"][0].update({"id": "Roadhouse"})),
            ("spaces", lambda d: d["shows"][0].update({"id": "road house"})),
            ("double hyphen", lambda d: d["shows"][0].update({"id": "road--house"})),
            ("empty", lambda d: d["shows"][0].update({"id": ""})),
            ("non-string", lambda d: d["shows"][0].update({"id": 7})),
            ("duplicate id", lambda d: d["shows"][1].update({"id": d["shows"][0]["id"]})),
        ]
        for label, mutate in cases:
            with self.subTest(label):
                self.assertTrue(mutate_shows(mutate), f"{label} accepted")

    def test_broken_show_text_fields_rejected(self):
        for field in ("title", "venue", "description"):
            for label, value in (("empty", ""), ("whitespace", "  "), ("non-string", 5), ("null", None)):
                with self.subTest(field=field, label=label):
                    def mutate(doc, field=field, value=value):
                        doc["shows"][0][field] = value
                    self.assertTrue(mutate_shows(mutate))

    def test_broken_show_performers_rejected(self):
        cases = [
            ("empty list", lambda d: d["shows"][0].update({"performers": []})),
            ("not list", lambda d: d["shows"][0].update({"performers": "The Band"})),
            ("empty entry", lambda d: d["shows"][0].update({"performers": ["The Band", ""]})),
            ("non-string entry", lambda d: d["shows"][0].update({"performers": ["The Band", 3]})),
            ("null", lambda d: d["shows"][0].update({"performers": None})),
        ]
        for label, mutate in cases:
            with self.subTest(label):
                self.assertTrue(mutate_shows(mutate))

    def test_broken_show_theme_rejected(self):
        for value in ("arena", "DIVE-BAR", "", None):
            with self.subTest(value):
                def mutate(doc, value=value):
                    doc["shows"][0]["theme"] = value
                self.assertTrue(mutate_shows(mutate))

    def test_broken_show_start_time_rejected(self):
        cases = [
            ("date only", "2027-06-12"),
            ("offset instead of Z", "2027-06-12T19:00:00+00:00"),
            ("no seconds", "2027-06-12T19:00Z"),
            ("invalid calendar", "2027-02-30T19:00:00Z"),
            ("bad hour", "2027-06-12T25:00:00Z"),
            ("non-string", 12345),
        ]
        for label, value in cases:
            with self.subTest(label):
                def mutate(doc, value=value):
                    doc["shows"][0]["startTime"] = value
                self.assertTrue(mutate_shows(mutate))

    def test_broken_show_duration_rejected(self):
        for value in (0, -5, "90", True, 1441, None, 90.5):
            with self.subTest(value):
                def mutate(doc, value=value):
                    doc["shows"][0]["durationMinutes"] = value
                self.assertTrue(mutate_shows(mutate))

    def test_broken_show_artwork_rejected(self):
        cases = [
            ("missing file", "assets/img/missing.webp"),
            ("non-image suffix", "assets/img/show-dive-bar.glb"),
            ("outside assets/img", "assets/ui/splash_screen.png"),
            ("remote url", "https://cdn.example.test/art.webp"),
            ("traversal", "assets/img/../../../etc/passwd"),
            ("absolute", "/assets/img/show-dive-bar.webp"),
            ("non-string", 42),
            ("empty", ""),
        ]
        for label, value in cases:
            with self.subTest(label):
                def mutate(doc, value=value):
                    doc["shows"][0]["artwork"] = value
                self.assertTrue(mutate_shows(mutate))

    def test_broken_show_status_rejected(self):
        for value in ("active", "sold-out", "", None, 1):
            with self.subTest(value):
                def mutate(doc, value=value):
                    doc["shows"][0]["status"] = value
                self.assertTrue(mutate_shows(mutate))

    def test_broken_show_join_url_rejected(self):
        cases = [
            ("empty", ""),
            ("javascript scheme", "javascript:alert(1)"),
            ("data scheme", "data:text/html,join"),
            ("missing local file", "missing-join.html"),
            ("traversal", "../outside.html"),
            ("non-string", 99),
        ]
        for label, value in cases:
            with self.subTest(label):
                def mutate(doc, value=value):
                    doc["shows"][0]["joinUrl"] = value
                self.assertTrue(mutate_shows(mutate))

    def test_broken_show_promotion_pair_rejected(self):
        cases = [
            ("label only", lambda d: d["shows"][2].pop("promotionDisclosure")),
            ("disclosure only", lambda d: d["shows"][2].pop("promotionLabel")),
            ("empty label", lambda d: d["shows"][2].update({"promotionLabel": ""})),
            ("empty disclosure", lambda d: d["shows"][2].update({"promotionDisclosure": "  "})),
            ("non-string label", lambda d: d["shows"][2].update({"promotionLabel": 5})),
        ]
        for label, mutate in cases:
            with self.subTest(label):
                self.assertTrue(mutate_shows(mutate))

    def test_broken_show_illustrative_rejected(self):
        for value in ("yes", 1, 0, None):
            with self.subTest(value):
                def mutate(doc, value=value):
                    doc["shows"][0]["illustrative"] = value
                self.assertTrue(mutate_shows(mutate))

    def test_broken_show_unknown_field_rejected(self):
        def mutate(doc):
            doc["shows"][0]["featured"] = True

        self.assertTrue(mutate_shows(mutate))

    def test_broken_show_entry_rejected(self):
        def mutate(doc):
            doc["shows"][0] = "not an object"

        self.assertTrue(mutate_shows(mutate))


class BuildValidationTests(unittest.TestCase):
    def test_shipped_builds_empty_and_valid(self):
        doc = load_content("builds.json")
        self.assertEqual(site_build.validate_builds(doc, SITE_DIR, []), [])
        self.assertEqual(doc["builds"], [])

    def test_empty_builds_collection_is_valid(self):
        self.assertEqual(
            site_build.validate_builds({"schemaVersion": 1, "builds": []}, SITE_DIR, []), []
        )

    def test_valid_external_build_accepted(self):
        self.assertEqual(site_build.validate_builds(external_builds_doc(), SITE_DIR, []), [])

    def test_valid_multiple_channels_accepted(self):
        doc = external_builds_doc()
        second = valid_build()
        second.update({"platform": "windows", "channel": "beta", "version": "0.3.0-beta.1"})
        doc["builds"].append(second)
        self.assertEqual(site_build.validate_builds(doc, SITE_DIR, []), [])

    def test_valid_local_artifact_checked(self):
        with tempfile.TemporaryDirectory() as td:
            root = Path(td)
            downloads = root / "downloads"
            downloads.mkdir()
            payload = b"change-of-venue local artifact\n"
            artifact = downloads / "cov-0.2.0-linux-x86_64.zip"
            artifact.write_bytes(payload)
            build = valid_build()
            build.update({
                "url": "downloads/cov-0.2.0-linux-x86_64.zip",
                "sizeBytes": len(payload),
                "sha256": hashlib.sha256(payload).hexdigest(),
            })
            doc = {"schemaVersion": 1, "builds": [build]}
            self.assertEqual(site_build.validate_builds(doc, root, []), [])

    def test_broken_local_artifact_size_and_sha_rejected(self):
        with tempfile.TemporaryDirectory() as td:
            root = Path(td)
            downloads = root / "downloads"
            downloads.mkdir()
            payload = b"change-of-venue local artifact\n"
            artifact = downloads / "cov-0.2.0-linux-x86_64.zip"
            artifact.write_bytes(payload)
            good = valid_build()
            good.update({
                "url": "downloads/cov-0.2.0-linux-x86_64.zip",
                "sizeBytes": len(payload),
                "sha256": hashlib.sha256(payload).hexdigest(),
            })

            wrong_size = copy.deepcopy(good)
            wrong_size["sizeBytes"] += 1
            errors = site_build.validate_builds({"schemaVersion": 1, "builds": [wrong_size]}, root, [])
            self.assertTrue(any("sizeBytes" in e for e in errors))

            wrong_sha = copy.deepcopy(good)
            wrong_sha["sha256"] = "0" * 64
            errors = site_build.validate_builds({"schemaVersion": 1, "builds": [wrong_sha]}, root, [])
            self.assertTrue(any("sha256" in e for e in errors))

            missing = copy.deepcopy(good)
            missing["url"] = "downloads/missing.zip"
            errors = site_build.validate_builds({"schemaVersion": 1, "builds": [missing]}, root, [])
            self.assertTrue(any("does not exist" in e for e in errors))

    def test_broken_builds_root_rejected(self):
        cases = [
            ("unknown root field", lambda d: d.update({"extra": 1})),
            ("missing schemaVersion", lambda d: d.pop("schemaVersion")),
            ("wrong schemaVersion", lambda d: d.update({"schemaVersion": 1.0})),
            ("bool schemaVersion", lambda d: d.update({"schemaVersion": True})),
            ("missing builds", lambda d: d.pop("builds")),
            ("builds not array", lambda d: d.update({"builds": "none"})),
            ("builds null", lambda d: d.update({"builds": None})),
        ]
        for label, mutate in cases:
            with self.subTest(label):
                self.assertTrue(mutate_builds(mutate), f"expected rejection: {label}")
        self.assertTrue(site_build.validate_builds([], SITE_DIR, []))

    def test_broken_build_required_fields_rejected(self):
        for field in site_build.BUILD_REQUIRED:
            with self.subTest(field):
                def mutate(doc, field=field):
                    doc["builds"][0].pop(field)
                self.assertTrue(mutate_builds(mutate), f"missing {field} accepted")

    def test_broken_build_version_rejected(self):
        for value in ("1.0", "v0.1.0", "", "0.1.0.0", 10, None):
            with self.subTest(value):
                def mutate(doc, value=value):
                    doc["builds"][0]["version"] = value
                self.assertTrue(mutate_builds(mutate))

    def test_broken_build_platform_arch_channel_rejected(self):
        cases = [
            ("platform macos", lambda d: d["builds"][0].update({"platform": "macos"})),
            ("platform case", lambda d: d["builds"][0].update({"platform": "Linux"})),
            ("platform list", lambda d: d["builds"][0].update({"platform": ["linux"]})),
            ("arch arm64", lambda d: d["builds"][0].update({"arch": "arm64"})),
            ("arch x86", lambda d: d["builds"][0].update({"arch": "x86"})),
            ("channel alpha", lambda d: d["builds"][0].update({"channel": "alpha"})),
            ("channel non-string", lambda d: d["builds"][0].update({"channel": 2})),
        ]
        for label, mutate in cases:
            with self.subTest(label):
                self.assertTrue(mutate_builds(mutate))

    def test_broken_build_url_rejected(self):
        cases = [
            ("empty", ""),
            ("http", "http://dl.example.test/cov.zip"),
            ("ftp scheme", "ftp://dl.example.test/cov.zip"),
            ("javascript scheme", "javascript:alert(1)"),
            ("missing local artifact", "downloads/missing.zip"),
            ("traversal", "../outside.zip"),
            ("non-string", 42),
        ]
        for label, value in cases:
            with self.subTest(label):
                def mutate(doc, value=value):
                    doc["builds"][0]["url"] = value
                self.assertTrue(mutate_builds(mutate))

    def test_broken_build_size_and_sha_rejected(self):
        cases = [
            ("size zero", lambda d: d["builds"][0].update({"sizeBytes": 0})),
            ("size negative", lambda d: d["builds"][0].update({"sizeBytes": -1})),
            ("size string", lambda d: d["builds"][0].update({"sizeBytes": "100"})),
            ("size bool", lambda d: d["builds"][0].update({"sizeBytes": True})),
            ("size float", lambda d: d["builds"][0].update({"sizeBytes": 1.5})),
            ("sha short", lambda d: d["builds"][0].update({"sha256": "abc"})),
            ("sha non-hex", lambda d: d["builds"][0].update({"sha256": "g" * 64})),
            ("sha non-string", lambda d: d["builds"][0].update({"sha256": 123})),
            ("sha null", lambda d: d["builds"][0].update({"sha256": None})),
        ]
        for label, mutate in cases:
            with self.subTest(label):
                self.assertTrue(mutate_builds(mutate))

    def test_broken_build_release_date_and_notes_rejected(self):
        cases = [
            ("date format", lambda d: d["builds"][0].update({"releaseDate": "2027-1-5"})),
            ("date calendar", lambda d: d["builds"][0].update({"releaseDate": "2027-02-30"})),
            ("date non-string", lambda d: d["builds"][0].update({"releaseDate": 20270115})),
            ("notes empty", lambda d: d["builds"][0].update({"notes": ""})),
            ("notes whitespace", lambda d: d["builds"][0].update({"notes": "   "})),
            ("notes non-string", lambda d: d["builds"][0].update({"notes": ["x"]})),
        ]
        for label, mutate in cases:
            with self.subTest(label):
                self.assertTrue(mutate_builds(mutate))

    def test_broken_build_duplicate_identity_rejected(self):
        def mutate(doc):
            doc["builds"].append(copy.deepcopy(doc["builds"][0]))

        self.assertTrue(mutate_builds(mutate))

    def test_broken_build_unknown_field_rejected(self):
        def mutate(doc):
            doc["builds"][0]["signature"] = "extra"

        self.assertTrue(mutate_builds(mutate))


class AssetAndContentTests(unittest.TestCase):
    def test_shipped_asset_references_pass_validator(self):
        self.assertEqual(site_build.validate_asset_references(SITE_DIR, []), [])

    def test_asset_reference_validator_rejects_broken_refs(self):
        with tempfile.TemporaryDirectory() as td:
            root = Path(td)
            (root / "assets" / "img").mkdir(parents=True)
            (root / "assets" / "img" / "ok.png").write_bytes(b"png")
            (root / "content").mkdir()
            (root / "index.html").write_text(
                '<!doctype html><html><body>'
                '<a href="#main">Skip</a>'
                '<a href="https://example.test/">External</a>'
                '<a href="mailto:help@example.test">Mail</a>'
                '<a href="help.html#joins">Help</a>'
                '<img src="assets/img/ok.png" alt="ok">'
                '<script src="assets/content-data.js"></script>'
                '<link rel="stylesheet" href="assets/site.css">'
                '</body></html>',
                encoding="utf-8",
            )
            (root / "help.html").write_text('<h1 id="joins">Help</h1>', encoding="utf-8")
            (root / "assets" / "site.css").write_text(
                '@font-face{src:url("img/ok.png")}', encoding="utf-8"
            )
            self.assertEqual(site_build.validate_asset_references(root, []), [])

            (root / "index.html").write_text(
                '<img src="assets/img/missing.png" alt="">', encoding="utf-8"
            )
            errors = site_build.validate_asset_references(root, [])
            self.assertTrue(any("missing.png" in e for e in errors))

            (root / "index.html").write_text(
                '<img src="../outside.png" alt="">', encoding="utf-8"
            )
            errors = site_build.validate_asset_references(root, [])
            self.assertTrue(any("escapes site" in e for e in errors))

            (root / "index.html").write_text(
                '<img src="/assets/img/ok.png" alt="">', encoding="utf-8"
            )
            errors = site_build.validate_asset_references(root, [])
            self.assertTrue(any("relative local path" in e for e in errors))

            (root / "index.html").write_text('<p>ok</p>', encoding="utf-8")
            (root / "assets" / "site.css").write_text(
                '@font-face{src:url("fonts/missing.ttf")}', encoding="utf-8"
            )
            errors = site_build.validate_asset_references(root, [])
            self.assertTrue(any("missing.ttf" in e for e in errors))

    def test_asset_existence_and_no_glb(self):
        scan_files = [
            p for p in SITE_DIR.rglob("*")
            if p.is_file() and p.suffix.lower() in {".html", ".css", ".js", ".json"}
        ]
        for path in scan_files:
            text = path.read_text(encoding="utf-8")
            self.assertNotIn(".glb", text.lower(), f"GLB reference in {path}")

        for path in SITE_DIR.glob("*.html"):
            parsed = parse_page(path)
            for tag, ref in parsed.hrefs + parsed.srcs:
                if ref.startswith(("#", "mailto:", "tel:", "data:", "http://", "https://")):
                    continue
                local = ref.split("#", 1)[0].split("?", 1)[0]
                if not local:
                    continue
                self.assertTrue((path.parent / local).is_file(), f"{path.name}: missing {ref}")

        shows_doc = load_content("shows.json")
        for show in shows_doc["shows"]:
            artwork = SITE_DIR / show["artwork"]
            self.assertTrue(artwork.is_file())
            self.assertLess(artwork.stat().st_size, 250_000)
            header = artwork.read_bytes()[:12]
            if artwork.suffix == ".webp":
                self.assertEqual(header[:4], b"RIFF")
                self.assertEqual(header[8:12], b"WEBP")

        image_dir = SITE_DIR / "assets" / "img"
        for name in ("hero.webp", "show-dive-bar.webp", "show-theater.webp", "show-club.webp"):
            path = image_dir / name
            self.assertTrue(path.is_file(), name)
            self.assertGreater(path.stat().st_size, 1024)
            self.assertLess(path.stat().st_size, 250_000)
        icon = image_dir / "app-icon.png"
        self.assertTrue(icon.is_file())
        self.assertEqual(icon.read_bytes()[:8], b"\x89PNG\r\n\x1a\n")

    def test_house_lights_tokens_and_local_fonts(self):
        css = (SITE_DIR / "assets" / "site.css").read_text(encoding="utf-8")
        for token in (
            "#0F211C",
            "#17332B",
            "#21453A",
            "#355F50",
            "#F2E9D8",
            "#9FB5A9",
            "#F47049",
            "#8FC7E8",
            "#0B1A16",
            "#7FCF9A",
            "#E8B45C",
            "#F26D6D",
        ):
            self.assertIn(token, css, f"missing House Lights token {token}")
        self.assertIn('"Alfa Slab One"', css)
        self.assertIn('"Fira Sans"', css)
        fonts_dir = SITE_DIR / "assets" / "fonts"
        for name in (
            "AlfaSlabOne-Regular.ttf",
            "FiraSans-Regular.ttf",
            "FiraSans-SemiBold.ttf",
            "AlfaSlabOne-OFL.txt",
            "FiraSans-OFL.txt",
        ):
            self.assertTrue((fonts_dir / name).is_file(), name)
            self.assertGreater((fonts_dir / name).stat().st_size, 1000)

    def test_anchors_skip_link_and_cross_page_links(self):
        pages = {
            path.name: parse_page(path)
            for path in SITE_DIR.glob("*.html")
        }
        self.assertIn("index.html", pages)
        self.assertIn("help.html", pages)
        self.assertIn("privacy.html", pages)
        self.assertIn("main", pages["index.html"].ids)
        self.assertTrue(
            any(tag == "a" and ref == "#main" for tag, ref in pages["index.html"].hrefs),
            "skip link missing",
        )
        for anchor in ("shows", "downloads", "venues"):
            self.assertIn(anchor, pages["index.html"].ids)
        for anchor in ("joining", "building", "getting-started", "hosting", "troubleshooting"):
            self.assertIn(anchor, pages["help.html"].ids)

        for name, parsed in pages.items():
            page_path = SITE_DIR / name
            for tag, ref in parsed.hrefs:
                low = ref.lower()
                if low.startswith(("mailto:", "tel:", "data:", "http://", "https://", "//")):
                    continue
                if ref.startswith("#"):
                    self.assertIn(ref[1:], parsed.ids, f"{name}: broken same-page anchor {ref}")
                    continue
                target_part, _, fragment = ref.partition("#")
                target_path = (page_path.parent / target_part).resolve()
                self.assertTrue(target_path.is_file(), f"{name}: target missing {ref}")
                if fragment and target_path.suffix == ".html":
                    target_parsed = pages.get(target_path.name) or parse_page(target_path)
                    self.assertIn(
                        fragment,
                        target_parsed.ids,
                        f"{name}: broken cross-page anchor {ref}",
                    )

    def test_no_placeholder_or_false_claim_text(self):
        forbidden = (
            "lorem ipsum",
            "todo",
            "fixme",
            "tbd",
            "coming soon",
            "placeholder",
            "insert text",
            "example.com",
            "your content here",
            "google-analytics",
            "googletagmanager",
            "gtag(",
            "plausible.io",
            "analytics.js",
            "stripe.com",
            "paypal.com",
            "hotjar",
        )
        scan = [
            p for p in SITE_DIR.rglob("*")
            if p.is_file() and p.suffix.lower() in {".html", ".css", ".js", ".json"}
        ]
        for path in scan:
            text = path.read_text(encoding="utf-8").lower()
            for term in forbidden:
                self.assertNotIn(term, text, f"{term!r} found in {path.relative_to(SITE_DIR)}")

    def test_asset_validator_rejects_unsupported_reference_schemes(self):
        tmp = Path(tempfile.mkdtemp())
        try:
            (tmp / "index.html").write_text(
                '<script src="//cdn.example.test/x.js"></script><a href="javascript:alert(1)">x</a>',
                encoding="utf-8",
            )
            errors = site_build.validate_asset_references(tmp)
            self.assertEqual(len(errors), 2, errors)
        finally:
            shutil.rmtree(tmp)

    def test_no_external_or_network_code(self):
        for path in SITE_DIR.glob("*.html"):
            parsed = parse_page(path)
            for tag, ref in parsed.hrefs + parsed.srcs:
                if tag in ("script", "img", "link"):
                    self.assertFalse(
                        ref.startswith(("http://", "https://", "//")),
                        f"{path.name}: external {tag} dependency {ref}",
                    )
        main_js = (SITE_DIR / "assets" / "main.js").read_text(encoding="utf-8")
        for term in ("fetch(", "XMLHttpRequest", "WebSocket", "navigator.sendBeacon", "eval("):
            self.assertNotIn(term, main_js, f"network/eval call in main.js: {term}")
        self.assertIn("COV_CONTENT", main_js)
        self.assertIn("schemaVersion", main_js)

    def test_sample_shows_are_marked_illustrative_and_documented(self):
        shows = load_content("shows.json")["shows"]
        self.assertTrue(shows)
        for show in shows:
            self.assertIs(show.get("illustrative"), True, show["id"])
            self.assertTrue(show["description"].lower().startswith("illustrative sample"))
        main_js = (SITE_DIR / "assets" / "main.js").read_text(encoding="utf-8")
        self.assertIn("Illustrative sample", main_js)
        website_doc = (REPO_ROOT / "docs" / "WEBSITE.md").read_text(encoding="utf-8")
        self.assertIn("illustrative", website_doc.lower())
        self.assertIn("6.4", website_doc)

    def test_builds_empty_state_and_supported_platforms(self):
        self.assertEqual(load_content("builds.json")["builds"], [])
        main_js = (SITE_DIR / "assets" / "main.js").read_text(encoding="utf-8")
        self.assertIn("No public builds published yet", main_js)
        self.assertIn("help.html#building", main_js)
        self.assertIn("Download for ", main_js)
        self.assertIn("SHA-256 checksum", main_js)
        index_html = (SITE_DIR / "index.html").read_text(encoding="utf-8")
        self.assertIn("Supported platforms", index_html)
        self.assertIn("x86_64", index_html)
        self.assertIn("not supported", index_html)

    def test_local_and_utc_display_and_promotion_disclosure_hooks(self):
        main_js = (SITE_DIR / "assets" / "main.js").read_text(encoding="utf-8")
        for term in (
            "formatLocal",
            "formatUtc",
            "timeZone: \"UTC\"",
            "promotionDisclosure",
            "promotionLabel",
            "durationMinutes",
            "joinUrl",
        ):
            self.assertIn(term, main_js)
        self.assertIn("Promotion disclosure:", main_js)
        self.assertIn("How to join", main_js)

    def test_focus_skip_and_reduced_motion_styles(self):
        css = (SITE_DIR / "assets" / "site.css").read_text(encoding="utf-8")
        self.assertIn(":focus-visible", css)
        self.assertIn("prefers-reduced-motion", css)
        self.assertIn(".skip-link", css)
        index_html = (SITE_DIR / "index.html").read_text(encoding="utf-8")
        self.assertIn('class="skip-link" href="#main"', index_html)
        self.assertIn('id="main"', index_html)


class CliAndBundleTests(unittest.TestCase):
    def test_shipped_bundle_is_current(self):
        result = run_build(SITE_DIR, "--check")
        self.assertEqual(result.returncode, 0, result.stderr)
        self.assertTrue((SITE_DIR / "assets" / "content-data.js").is_file())

    def test_cli_build_writes_bundle_and_check_passes(self):
        with tempfile.TemporaryDirectory() as td:
            root = copy_site(td)
            bundle = root / "assets" / "content-data.js"
            bundle.unlink(missing_ok=True)
            result = run_build(root)
            self.assertEqual(result.returncode, 0, result.stderr)
            self.assertTrue(bundle.is_file())
            self.assertEqual(list((root / "assets").glob("*.tmp")), [])

            text = bundle.read_text(encoding="utf-8")
            data = json.loads(text.split("window.COV_CONTENT = ", 1)[1].rstrip().rstrip(";"))
            self.assertEqual(data["schemaVersion"], 1)
            self.assertEqual(data["shows"], load_content("shows.json")["shows"])
            self.assertEqual(data["builds"], load_content("builds.json")["builds"])
            expected_hash = site_build.content_hash({
                "schemaVersion": 1,
                "shows": load_content("shows.json")["shows"],
                "builds": load_content("builds.json")["builds"],
            })
            self.assertEqual(data["contentHash"], expected_hash)

            check = run_build(root, "--check")
            self.assertEqual(check.returncode, 0, check.stderr)

    def test_cli_failure_path_writes_nothing(self):
        with tempfile.TemporaryDirectory() as td:
            root = copy_site(td)
            bundle = root / "assets" / "content-data.js"
            bundle.unlink(missing_ok=True)
            shows_path = root / "content" / "shows.json"
            broken = load_content("shows.json")
            del broken["shows"][0]["title"]
            shows_path.write_text(json.dumps(broken), encoding="utf-8")

            result = run_build(root)
            self.assertNotEqual(result.returncode, 0)
            self.assertIn("site build failed", result.stderr)
            self.assertFalse(bundle.exists(), "bundle written despite invalid content")

            bundle.write_text("sentinel\n", encoding="utf-8")
            result = run_build(root)
            self.assertNotEqual(result.returncode, 0)
            self.assertEqual(bundle.read_text(encoding="utf-8"), "sentinel\n")

            shows_path.write_text("{ not json", encoding="utf-8")
            result = run_build(root)
            self.assertNotEqual(result.returncode, 0)
            self.assertEqual(bundle.read_text(encoding="utf-8"), "sentinel\n")

    def test_cli_stale_and_missing_bundle_detection(self):
        with tempfile.TemporaryDirectory() as td:
            root = copy_site(td)
            bundle = root / "assets" / "content-data.js"
            self.assertEqual(run_build(root).returncode, 0)
            self.assertEqual(run_build(root, "--check").returncode, 0)

            shows_path = root / "content" / "shows.json"
            changed = load_content("shows.json")
            changed["shows"][0]["title"] = "Renamed Sample Show"
            shows_path.write_text(json.dumps(changed), encoding="utf-8")
            stale = run_build(root, "--check")
            self.assertEqual(stale.returncode, 2)
            self.assertIn("stale bundle", stale.stderr)

            self.assertEqual(run_build(root).returncode, 0)
            self.assertEqual(run_build(root, "--check").returncode, 0)

            bundle.write_text(bundle.read_text(encoding="utf-8") + "// drift\n", encoding="utf-8")
            tampered = run_build(root, "--check")
            self.assertEqual(tampered.returncode, 2)

            bundle.unlink()
            missing = run_build(root, "--check")
            self.assertEqual(missing.returncode, 2)
            self.assertIn("missing", missing.stderr)


if __name__ == "__main__":
    unittest.main(verbosity=2)
