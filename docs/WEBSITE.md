# Change of Venue Website — Phase 6.1 and 6.2

This document covers the static landing page and validated public content models
for RELEASE_PLAN.md packages **6.1 (public content models)** and **6.2 (landing
page)**. Packages **6.3–6.5** remain deferred (see the end of this file).

## Files

| Path | Purpose |
|---|---|
| `site/content/shows.json` | Versioned show schedule (`schemaVersion: 1`). |
| `site/content/builds.json` | Versioned download manifest (`schemaVersion: 1`), currently empty. |
| `site/index.html` | Landing page: explanation, shows, downloads, supported platforms, venue imagery. |
| `site/help.html` | Joining, hosting, building from source, troubleshooting. |
| `site/privacy.html` | Website and desktop-app data handling. |
| `site/assets/site.css` | House Lights tokens, local fonts, responsive layout, focus/reduced-motion styles. |
| `site/assets/main.js` | Dependency-free renderer for shows and builds; local + UTC times; empty states. |
| `site/assets/content-data.js` | Generated bundle written atomically by `site/build.py`; do not edit by hand. |
| `site/assets/img/` | Derived WebP/PNG imagery (hero, venue/show artwork, icon); no GLBs. |
| `site/assets/fonts/` | Local copies of Alfa Slab One and Fira Sans plus OFL license texts. |
| `site/build.py` | Stdlib-only validator and bundle generator (`--check` detects stale bundles). |
| `site/test_site.py` | Stdlib-only offline self-check (`python3 site/test_site.py`). |

## Content models (`schemaVersion: 1`)

Both files are strict JSON objects with exactly the root fields listed below.
Unknown fields at root or item level are rejected, as are missing required
fields, wrong types, invalid timestamps/dates, and malformed IDs. Validation
errors are collected and printed by `site/build.py`; the build exits non-zero
without writing output.

### `site/content/shows.json`

Root: `{"schemaVersion": 1, "shows": [...]}`.

| Field | Required | Rules |
|---|---|---|
| `id` | yes | Stable lowercase slug (`a-z`, `0-9`, single hyphens); unique across shows. |
| `title` | yes | Non-empty string. |
| `performers` | yes | Non-empty array of non-empty strings. |
| `venue` | yes | Non-empty string (venue name). |
| `theme` | yes | One of `dive-bar`, `theater`, `club`. |
| `startTime` | yes | UTC ISO 8601 `YYYY-MM-DDTHH:MM:SSZ`; must be a valid calendar time. |
| `durationMinutes` | no | Integer 1–1440. When present, the page shows the end time in local time and UTC. |
| `description` | yes | Non-empty string. |
| `artwork` | yes | Local relative path under `assets/img/`; file must exist and end in `.webp`, `.png`, `.jpg`, or `.jpeg`. |
| `status` | yes | One of `scheduled`, `cancelled`, `postponed`. |
| `joinUrl` | yes | `https://`/`http://` URL, or an existing relative local page (fragment allowed). `javascript:`/`data:` and escaping paths are rejected. |
| `promotionLabel` | no | Non-empty string; must be paired with `promotionDisclosure`. |
| `promotionDisclosure` | no | Non-empty string; must be paired with `promotionLabel`. |
| `illustrative` | no | Boolean. Marks sample-only content in the UI. |

Missing optional content is intentional: a show without `durationMinutes` omits
the end line, and a show without promotion fields shows no promotion badge or
disclosure. When `shows` is empty, the page renders a "No upcoming shows"
empty state.

### `site/content/builds.json`

Root: `{"schemaVersion": 1, "builds": [...]}`.

| Field | Required | Rules |
|---|---|---|
| `version` | yes | Semantic version (`MAJOR.MINOR.PATCH`, optional `-prerelease`/`+build`). |
| `platform` | yes | `linux` or `windows` only. |
| `arch` | yes | `x86_64` only. |
| `url` | yes | `https://` URL, or a relative local artifact path that exists. External `http://` and other schemes are rejected. |
| `sizeBytes` | yes | Positive integer byte count (not a boolean or string). |
| `sha256` | yes | 64 hexadecimal characters. |
| `releaseDate` | yes | `YYYY-MM-DD`, valid calendar date. |
| `notes` | yes | Non-empty string; newlines are preserved in the UI. |
| `channel` | yes | One of `stable`, `beta`, `nightly`. |

Duplicate `(version, platform, arch, channel)` entries are rejected.

**Local artifact integrity:** for a relative local `url`, the build checks that
the file exists, that its byte size equals `sizeBytes`, and that its SHA-256
equals `sha256`. A mismatch fails validation before deployment. External URLs
are link-validated only (`https://`); byte/checksum verification for published
artifacts belongs to package 6.3.

**Empty state:** `site/content/builds.json` ships with `"builds": []`, because
no real release artifacts exist yet. The landing page renders a real empty
state ("No public builds published yet") with a link to
`help.html#building`. Adding validated build entries renders download cards
with version, platform/arch, channel, release date, size, notes, SHA-256
checksum, and a prominent `Download for Linux/Windows` action.

## Illustrative sample shows

All shows currently in `site/content/shows.json` are **illustrative samples**
and are marked `"illustrative": true` plus "Illustrative sample" in each
description. The landing page labels them with an `Illustrative sample` badge
and explains that the schedule is not a real event listing. One sample includes
`promotionLabel`/`promotionDisclosure` to exercise the disclosure path; it is
still ordered chronologically.

These samples must be replaced with real published show content through the
future **6.4** author/review/publish workflow; they must not ship as real event
listings. `site/test_site.py` asserts the illustrative marking and documentation
hook so the samples cannot silently lose that label.

## Build, validation, and stale-bundle detection

```bash
python3 site/build.py          # validate content/assets, atomically write site/assets/content-data.js
python3 site/build.py --check  # validate and verify bundle is current (exit 2 if missing/stale)
python3 site/test_site.py      # offline stdlib self-check
```

- Validation covers `shows.json`, `builds.json`, local artifact byte
  size/SHA-256 when present, artwork files, and local `href`/`src`/CSS `url()`
  references in all HTML/CSS files.
- On validation failure, `build.py` exits `1`, prints each error, and writes
  nothing (an existing bundle is left untouched).
- On success, `build.py` renders `window.COV_CONTENT = {schemaVersion,
  contentHash, shows, builds};` and replaces the bundle via a temp file in the
  same directory plus `os.replace`.
- `contentHash` is the SHA-256 of the canonicalized validated content.
  `--check` compares the exact expected bundle text, so a missing, edited, or
  outdated bundle exits `2`.
- The landing page's `assets/main.js` reads `window.COV_CONTENT`; it makes no
  network requests. It sorts shows chronologically by start time, renders both
  local and UTC times, labels promotion disclosures, and sorts builds newest
  first with a "Latest for Linux/Windows" badge per platform/arch.

## Design and content constraints

- **House Lights tokens:** bottle green `#0F211C`, panel `#17332B`, raised
  `#21453A`, hairline `#355F50`, cream `#F2E9D8`, muted `#9FB5A9`, tomato
  `#F47049`, chalk blue `#8FC7E8`, dark ink `#0B1A16`, success `#7FCF9A`,
  warning `#E8B45C`, danger `#F26D6D`. Alfa Slab One is used for display
  headings at 24px or larger, ALL CAPS; Fira Sans 400/600 for body and UI.
- **Fonts:** copied from `assets/fonts/` (`AlfaSlabOne-Regular.ttf`,
  `FiraSans-Regular.ttf`, `FiraSans-SemiBold.ttf`) with their OFL-1.1 license
  texts into `site/assets/fonts/`. No external font requests.
- **Imagery:** `site/assets/img/hero.webp` is a 1200px WebP derived from
  `assets/ui/splash_screen.png`; `show-dive-bar.webp`, `show-theater.webp`, and
  `show-club.webp` are 640×400 WebP crops derived from
  `assets/venues/DiveBar_vb_wood_planks.png`,
  `assets/venues/Theater_vb_velvet.png`, and
  `assets/venues/Club_vb_metal.png`; `app-icon.png` is a 128px copy of
  `assets/ui/app_icon.png`. No GLB/GLTF models are referenced or loaded.
- **Supported platforms:** Linux x86_64 and Windows x86_64 only; the page states
  that macOS, ARM, 32-bit, mobile, and console builds are not supported.
- **Accessibility/motion:** skip link to `#main`, semantic landmarks and
  headings, visible 2px chalk-blue focus ring, 44px minimum button height,
  responsive grid down to narrow mobile widths, and a
  `prefers-reduced-motion: reduce` guard that disables transitions/smooth
  scrolling. Content is readable without animation.
- **Truthfulness:** the site loads no analytics, cookies, third-party embeds,
  or payment/checkout scripts. Copy says clearly that the site does not sell
  tickets or process payments and that show listings are illustrative samples.
  No community link is published because there is no public community
  destination yet; adding one later is a content-only change.
- **No placeholders:** `site/test_site.py` scans site HTML/CSS/JS/JSON for
  lorem ipsum, TODO/FIXME/TBD, "coming soon", placeholder/insert text,
  `example.com`, and known analytics/payment SDK identifiers.

## Self-check coverage

`python3 site/test_site.py` runs offline with the Python standard library. It
covers valid content, empty collections, optional show/build variants, ~40
broken show/build rejection cases (missing/unknown fields, types, enums, UTC
timestamps, dates, durations, checksums, sizes, local artifact mismatches, URL
schemes, promotion pairing, traversal), HTML/CSS asset-reference validation,
CLI success/failure paths (including no write on failure and unchanged existing
bundle), stale/missing bundle detection, House Lights tokens and local fonts,
image existence/size/no-GLB, anchors/skip link/cross-page links, placeholder and
false-claim scans, illustrative sample marking, and builds empty state hooks.

## Deferred packages (not in this change)

- **6.3 Automate latest-build downloads:** generate `builds.json` from real
  release artifacts after upload, expose archive/release notes, and verify
  remote artifact checksums.
- **6.4 Publish upcoming shows:** repeatable author/review/publish workflow,
  ordering, cancellation/postponement handling, past-show expiry, and replacing
  the illustrative sample shows without code changes.
- **6.5 Deployment and quality checks:** staging/preview, link checking,
  responsive smoke tests, metadata/social previews, caching, backup/rollback,
  and production deployment ownership.

Current limits until then: show/build data renders client-side from the
generated bundle (JavaScript required for those lists); local time formatting
depends on the browser's `Intl.DateTimeFormat`; past shows are not filtered out;
and `builds.json` remains empty until real artifacts exist.
