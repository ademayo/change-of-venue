# Change of Venue — Release Plan

**Status:** Planning only; no implementation is authorized by this document.  
**Date:** 2026-12-27  
**Execution model:** One planner/coordinator directing small DeepSeek v4.1-flash work packages, with independent code, visual, and functionality review after every package.

## 1. Release Objective

Ship a polished desktop release of Change of Venue with:

1. A distinctive, modern-minimal interface that is consistent across the game and website.
2. Detailed, believable venues with identities specific to a dive bar, theater, and club rather than reskinned copies of one room.
3. Clear, resilient audio streaming and animation driven by a shared audio timeline, not a fixed BPM.
4. Reliable proximity voice, environmental interaction, ticketing/joining, reconnection, and multiplayer state synchronization.
5. A production landing page with current build downloads, release notes, and upcoming shows.
6. Clean extension points for paid relays, performance tickets, merchandise, and promoted show placements without making those systems release blockers.
7. Reproducible builds, tested distribution packages, useful diagnostics, and an explicit release go/no-go gate.

## 2. Existing Plan Cleanup and Consolidation

Retain the useful transport work already planned, remove duplicate or vaguely bounded tasks, and place every task under one of the work packages below.

- Preserve the four verified `scripts/NetAudio.cs` fixes as the first implementation package:
  - Re-poll `CovNet.PollEvent()` on every event-loop iteration.
  - Treat every `Vector2` returned by `GetBuffer()` as one stereo frame when downmixing.
  - Support both `AudioStreamPlayer` and `AudioStreamPlayer3D` playback pattern matching.
  - Iterate `Node` values in `Leave()` so 3D players do not cause invalid casts.
- Preserve the Rust and Godot baseline build/test task immediately after those fixes.
- Preserve the two-instance ticket-join end-to-end test before removing any diagnostic logging.
- Replace diagnostic prints only after equivalent assertions, counters, or structured diagnostics exist.
- Move the stage-node relay/fan-out work behind the direct two-instance baseline, but ahead of public release load testing.
- Merge overlapping UI tasks into one design-system package plus one package per complete user flow.
- Merge venue prop, lighting, collision, navigation, audio-zone, and optimization work into one completable package per venue.
- Split audio transport quality from audio/animation synchronization; they require different tests.
- Treat monetization as architecture and integration seams for this release unless a later decision explicitly promotes a paid feature into release scope.
- Every future task must name one owner, one bounded file scope, one observable result, and one acceptance test. No task may contain unrelated cleanup.

## 3. Delivery Rules for the Subagent Swarm

### 3.1 Work-package contract

Each implementation assignment must include:

- **Objective:** One behavior or artifact.
- **Scope:** Exact files or directories the worker may change.
- **Context:** Only the relevant architecture, interfaces, and constraints.
- **Acceptance:** Observable behavior, measurable limits, and required evidence.
- **Checks:** Commands or manual steps the functionality reviewer must run.
- **Visual evidence:** Required screenshots or clips when anything user-visible changes.
- **Non-goals:** Features and refactors that are explicitly outside the package.

Workers must not expand scope, add dependencies for convenience, delete failing checks, or replace real verification with screenshots of code.

### 3.2 Mandatory review loop

Run this loop for every work package until all applicable reviewers pass:

1. **Implementer:** Produce the smallest complete change and report changed files and checks run.
2. **Automated gate:** Run targeted formatting, linting, build, type, and test checks. Check the actual diff for placeholders, accidental files, secrets, and unrelated edits.
3. **Code reviewer:** Check correctness, error handling, lifecycle cleanup, networking edge cases, performance, security, maintainability, and conformance with existing project patterns.
4. **Visual reviewer:** For UI or venue work, inspect captures at agreed resolutions and viewpoints. Check hierarchy, consistency, legibility, theme fidelity, asset quality, clipping, lighting, and obvious repetition.
5. **Functionality reviewer:** Independently execute the acceptance steps, including failure and reconnect paths. Confirm that the result works in the running product rather than only compiling.
6. **Repair:** Return a numbered finding list to the implementer. The implementer fixes root causes without weakening tests or hiding defects.
7. **Re-review:** Reviewers recheck failed findings and regressions caused by the repair.

No implementer may approve its own work. No package is complete while any required reviewer has a rejection or an unrun acceptance check. After three failed repair cycles on the same package, stop churn and return to the planner for a smaller design or a corrected specification.

### 3.3 Integration discipline

- Serialize packages that touch the same scene, transport code, design tokens, or release manifest.
- Keep unrelated formatting and cleanup out of feature diffs.
- Rebase and rerun acceptance checks after integration; approval on an old diff is not sufficient.
- Keep a requirement-to-evidence matrix linking each release requirement to its implementation package and review evidence.
- Maintain a single known-issues list. A known issue is not accepted until it has an owner, user impact, and either a fix milestone or an explicit release waiver.

## 4. Phases and Work Packages

## Phase 0 — Baseline, Scope, and Measurable Budgets

### 0.1 Repository and experience inventory

Document current scenes, transport entry points, audio flow, UI screens, export presets, website/deployment assets, existing tests, and partially implemented features. Classify each as retain, repair, replace, or remove.

**Acceptance:** The inventory identifies the path from launch to joining a show, hearing audio, moving through a venue, and leaving. Every retained feature maps to a later package; no existing plan item remains duplicated or ownerless.

### 0.2 Release targets and budgets

Set supported desktop platforms, minimum hardware, resolution/UI-scale matrix, default participant target, frame-time budget, memory ceiling, initial download-size ceiling, and network impairment profiles. Use eight participants as the initial functional multiplayer target until measurements justify a larger claim.

**Acceptance:** Budgets are recorded in one place and used by venue, audio, networking, and release tests. Unsupported platforms and untested scale are not advertised.

### 0.3 Product flow and design briefs

Define the core flow: discover show → obtain build or launch game → join by ticket/listing → enter lobby or venue → hear and speak → interact → leave or reconnect. Produce compact briefs for visual identity, each venue theme, audio behavior, accessibility, and tone of copy.

**Acceptance:** All later visual work can be reviewed against a concrete brief rather than personal taste.

## Phase 1 — Transport Baseline and Instrumentation

### 1.1 Repair `NetAudio.cs`

Implement only the four verified fixes listed in Section 2.

**Acceptance:** `dotnet build ChangeOfVenue.csproj` exits successfully; event polling terminates when no event remains; stereo downmixing is correct; 2D and 3D players both work; leaving a session with 3D players does not throw.

### 1.2 Establish build and test baseline

Run the targeted Rust release build, Rust tests, and Godot C# build. Record pre-existing failures separately instead of hiding them in feature changes.

**Acceptance:** All required baseline commands exit successfully, or any failure has a reproducible report and blocks dependent release work.

### 1.3 Prove the two-instance vertical slice

Run two local game instances using ticket-based joining only. Instance A broadcasts a looping programmatic stereo source on the Music bus; instance B joins and receives it. Confirm peer discovery, heartbeat, nonzero received audio, and nonzero stage/audio-tempo consumption.

**Acceptance:** Both instances join without local mDNS, received-audio counters increase on B, the source remains looped and audible, no `AudioEffectCapture` is shared between peers, both instances shut down cleanly, and the test has explicit timeouts and process cleanup.

### 1.4 Add durable network diagnostics

Replace ad hoc prints with bounded structured events and counters for peer state, bytes/packets, decode failures, jitter-buffer depth, dropped/late frames, reconnects, audio-clock offset, and animation scheduling error. Redact tickets and personal data.

**Acceptance:** The two-instance test can pass from assertions and counters alone. Diagnostic output is rate-limited, useful in bug reports, and disabled or reduced by default in release builds.

### 1.5 Test degraded transport and lifecycle

Exercise latency, jitter, packet loss, temporary disconnect, host/performer stop, listener leave/rejoin, and relay unavailability where supported.

**Acceptance:** No permanent silence, runaway buffering, duplicate player, stale peer, or unhandled exception remains after recovery. Buffer growth and reconnect time stay within the budgets from Phase 0.

## Phase 2 — Professional UI System and Core Flows

### 2.1 Build the minimal design system

Create a small token set for color, typography, spacing, radii, borders, elevation, motion, and focus states. Build only the components the product uses: buttons, fields, cards/list rows, badges, dialogs, tabs where necessary, loading/empty/error states, and toast or inline feedback.

The visual direction should use one recognizable motif tied to live venues—such as restrained marquee geometry, ticket stubs, or stage-light framing—rather than generic neon gradients, glass panels everywhere, or decorative dashboard clutter.

**Acceptance:** Components share tokens and states; keyboard focus, disabled behavior, readable contrast, and UI scaling are built in. No screen requires a one-off copy of a shared component.

### 2.2 Implement show discovery and joining

Provide a clear show list/details view, ticket or code entry, join progress, understandable errors, and a safe cancel/back path. Keep advanced network diagnostics out of the primary flow.

**Acceptance:** A new user can identify an upcoming show, join it, understand failure states, and retry without restarting the application.

### 2.3 Implement in-venue HUD and social controls

Provide restrained interaction prompts, speaker/mute state, push-to-talk state if used, participant controls, settings access, and leave confirmation only where accidental loss matters. The venue and performance remain visually dominant.

**Acceptance:** Common actions take few steps, prompts do not overlap at supported resolutions, controls work with keyboard and mouse, and the HUD can become quiet during a performance.

### 2.4 Implement settings and onboarding

Cover audio input/output, microphone test, voice volume, push-to-talk/mute, graphics presets, display mode, UI scale, subtitles/captions for textual announcements where applicable, and privacy/help links. Include concise first-run guidance rather than a long tutorial.

**Acceptance:** Settings persist, invalid devices recover gracefully, changes have immediate audible/visible feedback where safe, and defaults work without configuration.

### 2.5 Visual and accessibility polish pass

Review every screen at minimum and maximum supported UI scale, 1280×720 and 1920×1080 at minimum, plus an ultrawide sample if supported. Check long artist/show names, localization-length stress, empty lists, offline states, and error messages.

**Acceptance:** Visual reviewer approves full-screen captures and navigation clips. There are no placeholders, clipped controls, invisible focus states, low-contrast essential text, or inconsistent component styles.

## Phase 3 — Detailed Venue Environments

### 3.1 Create a shared technical venue kit

Define reusable spawn points, stage/performer anchors, audience areas, interaction anchors, collision/navigation rules, audio zones, camera/viewpoint checks, lighting presets, and optimization conventions. Share the technical system, not the entire visual layout.

**Acceptance:** Every venue uses the same joining, movement, voice, interaction, and stage interfaces without venue-specific transport hacks.

### 3.2 Dive bar

Build an intimate, worn but deliberate room: small stage, bar and stools, booths, pool/dart or equivalent themed corner, restrained practical lights, signage, cables, wall wear, and venue-specific props. Keep traversal and stage sightlines clear.

**Acceptance:** The room reads immediately as a dive bar, close-range props hold up visually, performers and attendees fit without collision traps, and proximity voice matches the compact layout.

### 3.3 Theater

Build a formal performance space with stage framing, curtains, seating rows or boxes, aisles, foyer cues, controlled architectural lighting, and clear front-of-house/back-of-house visual hierarchy.

**Acceptance:** Seating and aisles remain navigable, the stage is legible from intended viewpoints, interaction anchors do not conflict with seats, and the environment is visually distinct from the club and dive bar.

### 3.4 Club

Build a larger high-energy room with a DJ/live-performance focal point, dance floor, booth or bar zones, dynamic but controlled lighting, haze used within performance limits, and audio-reactive elements driven by the shared audio timeline.

**Acceptance:** Lighting and reactive effects do not obscure interaction prompts or cause unacceptable frame-time spikes. Effects remain synchronized without assuming a constant BPM.

### 3.5 Environment interaction content

Add a small, polished set of meaningful interactions per venue, such as sitting/standing, using a venue-specific object, tipping or applause if supported, inspecting show information, and moving between social zones. Prefer a few complete interactions over many broken props.

**Acceptance:** Every visible prompt performs its advertised action, remote users see the correct state where replication is intended, repeated use is safe, and leaving or disconnecting releases owned interaction state.

### 3.6 Environment optimization and visual review

Apply mesh/texture budgets, LOD or visibility control, occlusion where useful, baked/static lighting where appropriate, collision simplification, and shader/haze limits. Profile from stage, crowd, bar/foyer, and worst-case viewpoints.

**Acceptance:** All venues meet the agreed frame-time and memory budgets on minimum hardware at the release participant target. Visual reviewers approve overview, eye-level, stage, and interaction-detail captures for each venue.

## Phase 4 — Audio Quality and Timeline-Synchronized Animation

### 4.1 Harden capture, encoding, playback, and mixing

Use a consistent speech/music pipeline with explicit sample rate and channel handling, Opus or the existing codec configured intentionally, bounded jitter buffering, packet-loss concealment/FEC where available, correct gain staging, and independent voice/music volume controls. Never share one capture effect between remote sources.

**Acceptance:** Loopback and two-instance tests show clear audio without clipping, channel swapping, accumulating delay, unbounded buffering, or artifacts caused by incorrect stereo handling. Device loss and permission denial produce recoverable errors.

### 4.2 Establish a shared audio clock

Timestamp performance events at the source and map them to each listener’s monotonic audio playback timeline. Account for transport jitter, decode/playback buffering, and output latency. Use bounded offset correction and resynchronization rather than frame counting or wall-clock time alone.

**Acceptance:** Audio-clock offset and correction are measurable. A pause, discontinuity, reconnect, or buffer reset cannot leave animations advancing against an obsolete timeline.

### 4.3 Drive animation and effects from audio time

Schedule animation cues, lighting events, and stage reactions against the shared audio timeline. Define behavior for early, on-time, late, and missed events. Separate essential performance state from cosmetic effects so cosmetic load cannot stall audio.

**Acceptance:** Animation remains aligned across different frame rates and during ordinary jitter. Late cosmetic events are skipped or merged deliberately; they do not trigger a long burst of stale actions.

### 4.4 Support variable tempo without locking BPM

Do not require a fixed BPM for synchronization. Where beat-reactive visuals are desired, use audio features, explicit performer cues, or adaptive tempo/phase estimation with confidence and smoothing. When confidence is low, fall back to energy/envelope-reactive motion instead of forcing a beat grid.

**Acceptance:** Tests include fixed-tempo, tempo-changing, free-form/spoken, and silent source material. No test requires all content to share one BPM, and low-confidence analysis does not produce violent or persistent beat snapping.

### 4.5 Measure quality and synchronization

Run repeatable tests under clean and impaired network profiles and at multiple rendering frame rates. Initial synchronization targets, to be validated against the Phase 0 baseline, are p95 absolute cue-to-audio error no greater than 120 ms under the standard impairment profile and no cumulative drift greater than 50 ms over a ten-minute clean session.

**Acceptance:** Reports include audio-clock offset, cue error distribution, dropped/late audio, and recovery behavior. Failing results block the audio/animation release gate regardless of visual appeal in a single recording.

## Phase 5 — Proximity Voice and Multiplayer Interaction

### 5.1 Complete proximity voice behavior

Apply distance attenuation, appropriate 2D/3D playback, per-user mute and volume, global microphone mute, and venue-zone rules. Performer/stage audio remains distinct from audience proximity voice.

**Acceptance:** Voice becomes quieter with distance, stage audio does not inherit audience attenuation accidentally, muted users transmit nothing intended to be private, and joining/leaving users do not create duplicate or orphaned audio sources.

### 5.2 Harden interaction authority and replication

Use one interaction contract for focus detection, prompts, validation, action execution, replicated state, and cleanup. Validate requests at the authoritative boundary and rate-limit repeatable actions.

**Acceptance:** Two clients cannot leave an exclusive interaction permanently occupied, invalid/distant requests fail safely, and disconnect/venue-change cleanup restores the correct state.

### 5.3 Run social multiplayer scenarios

Test two clients first, then the Phase 0 participant target: simultaneous entry, movement between zones, crowded voice, interaction contention, mute/block/report where present, performer reconnect, listener reconnect, and orderly shutdown.

**Acceptance:** All core social actions remain understandable and functional at the tested participant count, with no persistent ghost peers, stuck props, voice leaks, or unbounded network/audio resource growth.

### 5.4 Add relay/fan-out mode and capacity evidence

Complete the stage-node relay/fan-out work behind the same public join/session contract. Preserve direct P2P as the free/small-show path where practical. Instrument relay health, per-session capacity, dropped audio, and clean fallback or failure behavior.

**Acceptance:** A show works through the relay without clients needing internal network knowledge. Relay loss produces controlled recovery or a clear error. Advertised capacity is limited to measured soak-test results.

## Phase 6 — Landing Page, Downloads, and Show Publishing

### 6.1 Define public content models

Use versioned, validated data for shows and downloadable artifacts. A show needs a stable ID, title, performers, venue/theme, start time in UTC with local display, duration or end time if known, description, artwork, status, join/ticket link, and optional promotion fields. A build needs version, platform/architecture, URL, size, checksum, release date, notes, and channel.

**Acceptance:** Invalid or incomplete content fails validation before deployment. Missing optional content produces intentional empty states rather than broken layout.

### 6.2 Build the landing page

Create a responsive page with a clear identity, concise explanation, upcoming shows, prominent latest-download actions, supported-platform details, screenshots/venue imagery, and links to help/privacy/community as applicable. Match the game’s design tokens and motif without copying game HUD conventions into the website.

**Acceptance:** The page is usable on mobile and desktop, keyboard accessible, fast on a normal connection, readable without animation, and approved through visual review at representative widths.

### 6.3 Automate latest-build downloads

Generate the download manifest from actual release artifacts. Update it atomically only after upload succeeds. Display version, platform, size, release notes, and checksum/signature information where available. Keep previous releases reachable through a restrained archive or release-notes link.

**Acceptance:** Every displayed download URL returns the expected artifact and checksum, an incomplete publish never replaces the working latest release, and rollback is a manifest/content operation rather than a code rewrite.

### 6.4 Publish upcoming shows

Provide a repeatable author/review/publish workflow, ordering by start time, cancellation/postponement states, past-show handling, empty state, and direct show links. Do not require a code change for ordinary show updates.

**Acceptance:** A test show can be drafted, previewed, published, updated, and cancelled. Times are correct across representative time zones, and expired shows leave the upcoming list automatically.

### 6.5 Deployment and quality checks

Add preview deployments or an equivalent staging path, link checking, content-schema validation, responsive smoke tests, metadata/social previews, caching rules, backup/rollback, and a documented production deployment owner.

**Acceptance:** Production deployment is repeatable, the site remains usable if the show feed is empty, broken artifacts cannot be published as latest, and a previous known-good deployment can be restored.

## Phase 7 — Monetization-Ready Foundations (Non-Blocking Unless Promoted)

### 7.1 Establish catalog, entitlement, and receipt boundaries

Define stable product IDs and server-authoritative entitlement concepts for hosted relays, performance access, merchandise orders, and promoted shows. Keep provider secrets and payment authority out of the game client. Use idempotent receipts/webhooks as the eventual boundary between payment providers and entitlements.

**Acceptance:** Current free/P2P flows work without payment accounts or placeholders for unfinished checkout. Adding a provider later does not require rewriting venue, audio, or show-domain logic.

### 7.2 Design paid hosted relays

Specify quoting, entitlement checks, session limits, usage metering, abuse controls, refund/revocation behavior, and graceful behavior when a paid relay is unavailable. Keep billing claims separate from measured network capacity.

**Acceptance:** The relay service has clear integration points and cannot be activated accidentally by an untrusted client claiming to have paid.

### 7.3 Design tickets and merchandise checkout

Define performance ticket states, merchant-of-record/provider responsibilities, signed webhook verification, idempotency, refunds/chargebacks, regional tax implications, fulfillment status for merchandise, and support ownership.

**Acceptance:** No real payment is collected until the complete provider, webhook, entitlement, refund, and support path has passed independent security and functionality review.

### 7.4 Design promoted show placements

Reserve clearly labeled promotional slots in show discovery, with moderation, scheduling, basic reporting, and separation between paid placement and chronological upcoming-show ordering.

**Acceptance:** Paid prominence cannot silently replace normal show discovery, and an unpaid show remains publishable and accessible.

## Phase 8 — Release Hardening and Distribution

### 8.1 Error handling, privacy, and support diagnostics

Audit user-facing errors, logs, crash handling, ticket redaction, microphone/privacy messaging, data retention, and support bundles. Provide an opt-in diagnostic export with a clear description of its contents.

**Acceptance:** Users receive actionable errors rather than stack traces or silent failure. Logs and site analytics do not expose tickets, credentials, raw voice, or unnecessary personal data.

### 8.2 Security and abuse review

Review untrusted network messages, interaction validation, ticket handling, download-manifest integrity, site content publishing, relay abuse, rate limits, mute/block/report needs, and dependency vulnerabilities. Resolve or explicitly waive findings with recorded rationale.

**Acceptance:** No unresolved critical/high security finding remains. Client-provided payment, identity, or authority claims are never trusted without server verification.

### 8.3 Reproducible packages

Configure versioned Godot exports and required Rust artifacts for each supported desktop target. Include license notices, third-party attributions, release notes, checksums, and signing/notarization where available. Verify clean-machine installation and launch.

**Acceptance:** Each advertised artifact is produced from a tagged release commit, passes its platform smoke test, and matches the website manifest.

### 8.4 Performance, stability, and soak testing

Run a complete show rehearsal covering joining, performance audio, variable-tempo animation, proximity voice, interactions, website discovery, and leaving. Extend to a multi-hour soak with reconnects and repeated sessions. Profile worst-case venue viewpoints and target participant counts.

**Acceptance:** No memory/resource growth, accumulating audio drift, degraded frame budget, stale session, or reconnect failure exceeds the agreed release limits.

### 8.5 Documentation and operational readiness

Publish concise install, joining, hosting/performing, microphone setup, controls, troubleshooting, privacy, and known-issues documentation. Document show publishing, artifact publishing, rollback, relay operation, and incident response for whoever operates the release.

**Acceptance:** A fresh reviewer can follow the documents without developer assistance to install, join a test show, configure audio, and report a useful diagnostic.

### 8.6 Release candidate and go/no-go review

Freeze features, generate release candidates, rerun the full requirement-to-evidence matrix, and classify remaining defects. Only explicit release waivers may carry known user-visible defects into the launch.

**Acceptance:** Code, visual, functionality, security, and operations reviewers all approve the same release candidate. Website artifacts and show data match that candidate. Otherwise the release remains no-go.

## 5. Milestones

| Milestone | Required result |
|---|---|
| M0 — Trustworthy baseline | Phase 0 and Phase 1 packages pass; two instances join and stream with durable diagnostics. |
| M1 — One polished vertical slice | One venue, complete join/social flow, core UI, audio timeline, and interactions pass end-to-end review. |
| M2 — Content complete | Dive bar, theater, club, all core UI flows, variable-tempo synchronization, and relay path pass their budgets. |
| M3 — Public presence | Landing page, validated upcoming shows, and atomic latest-build publishing work in production. |
| M4 — Release candidate | Packages, documentation, security review, soak tests, and operational rollback pass on the same tagged candidate. |
| M5 — Launch | Go/no-go approvals are recorded; deployment and downloads are verified after publication. |

## 6. Requirement Traceability and Release Evidence

| Requirement | Primary packages | Minimum evidence |
|---|---|---|
| Professional, unique, minimal UI | 0.3, 2.1–2.5 | Design brief, component inventory, full-flow captures, accessibility and responsive checks. |
| Detailed themed venues | 3.1–3.6 | Per-venue captures, traversal/interaction test, frame-time and memory reports. |
| Quality streaming and sync without locked BPM | 1.1–1.5, 4.1–4.5 | Audio tests, impairment reports, clock/cue metrics, variable-tempo and free-form samples. |
| Proximity chat and environment interaction | 5.1–5.4 | Multi-client scenarios, attenuation/mute checks, contention and cleanup tests, relay evidence. |
| Landing page, latest builds, upcoming shows | 6.1–6.5 | Responsive/accessibility checks, content workflow proof, artifact/checksum/link verification, rollback proof. |
| Future paid relays, tickets, merch, promoted shows | 7.1–7.4 | Boundary/threat-model documents and integration seams; no false claim that payments are live. |
| Release-ready and streamlined existing plan | 2, 8.1–8.6 | Deduplicated traceability matrix, clean release artifacts, diagnostics, docs, soak results, signed go/no-go record. |

## 7. Release Non-Goals

Unless explicitly added later, this release does not promise:

- Live payment collection, merchandise fulfillment, or paid promotion sales.
- Mobile, console, VR, or user-authored venue support.
- Perfect beat detection for arbitrary music or a universal fixed BPM.
- Attendee capacity beyond measured load/soak results.
- A large catalog of shallow venue interactions.
- Unmoderated public show publishing or anonymous payment authority.

## 8. Principal Risks and Required Responses

- **Visual polish hides transport defects:** Audio and multiplayer gates must pass before final venue/UI approval.
- **Frame-clock animation drifts from audio:** All performance cues use the audio timeline and publish scheduling-error metrics.
- **Fixed-tempo assumptions produce brittle visuals:** Test tempo changes and free-form content; use confidence-based fallbacks.
- **Detailed venues exceed hardware budgets:** Profile each venue during creation, not in a final optimization emergency.
- **Relay work destabilizes direct P2P:** Keep both behind the same session contract and regression-test direct joining after relay changes.
- **Download/show publishing ships stale or broken content:** Validate schemas and artifacts, publish atomically, and rehearse rollback.
- **Cheap workers produce broad, inconsistent changes:** Keep packages small, file scopes strict, and independent code/visual/functionality review mandatory.
- **Monetization contaminates the free release:** Keep payment and entitlement code server-authoritative and outside free-flow dependencies until deliberately enabled.
- **Diagnostics leak sensitive data:** Redact tickets and personal data, never record raw voice, and review exported support bundles.

## 9. Immediate Execution Order

1. Baseline inventory, measurable budgets, and concise design briefs.
2. `NetAudio.cs` fixes, baseline builds/tests, and two-instance E2E proof.
3. Durable diagnostics and degraded-network recovery.
4. One polished venue vertical slice with the minimal design system, shared audio clock, proximity voice, and interactions.
5. Remaining venue themes and complete UI flows.
6. Variable-tempo synchronization measurements and relay/fan-out capacity evidence.
7. Landing page, show publishing, and release-artifact pipeline.
8. Distribution hardening, full rehearsal/soak, documentation, and release-candidate review.

Monetization implementation begins only by an explicit later scope decision; its architectural boundaries should be respected throughout the packages above.
