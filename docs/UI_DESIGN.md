# UI Design System — "House Lights"

## Concept
Gig-poster roadhouse / supper club. Deep bottle-green walls, cream lettering, tomato
red-orange and chalk-blue stage gels, printed on paper with visible ink grain.
Replaces the earlier plum/magenta "Velvet Marquee" neon palette. No black-and-gold,
no pink neon.

## Color tokens
| Token | Hex | Role |
| Background / ink | #0F211C | app background, overlays |
| Panel surface | #17332B | side panels, cards, tray |
| Raised surface | #21453A | hover surfaces, active tabs |
| Hairline / border | #355F50 | dividers, 1px borders (decorative only; 1.88:1 on panel — never the sole control boundary) |
| Primary text | #F2E9D8 | warm cream; 13.89:1 on bg, 11.28:1 on panel |
| Muted text | #9FB5A9 | pale sage; 7.70:1 on bg, 6.25:1 on panel |
| Primary accent | #F47049 | tomato stage gel; selected pills, primary buttons, slider fill; 4.70:1 on panel, #0B1A16 text on it = 6.19:1 |
| Secondary accent | #8FC7E8 | chalk-blue spot gel; focus ring, kickers, section labels, primary button hover; 7.45:1 on panel |
| Success | #7FCF9A | 7.31:1 on panel |
| Warning | #E8B45C | semantic only |
| Danger | #F26D6D | 4.65:1 on panel, distinct from tomato primary |
| Slightly darker ink for text on accents | #0B1A16 | text over #F47049 / #8FC7E8 fills |

WCAG 2.1: body text >=4.5:1, UI >=3:1 — all above pass.

## Typography
- Display / poster: **Alfa Slab One** Regular (OFL-1.1, JM Solé) — headings only, >=24px, ALL CAPS. Use for screen titles 24–64px ("PERFORMER OR VIEWER", "PERFORMER SETUP", venue title, band overlay title). Never body copy, never <24px.
- UI / body: **Fira Sans** Regular 400 / Medium 500 / SemiBold 600 (OFL-1.1, Mozilla / Telefónica) — body 14–16px, line-height ~1.45; buttons/pills 12–15px (Medium/SemiBold); kickers and row labels 12px SemiBold ALL CAPS with +0.5–1.5px tracking. Avoid Light/Thin weights in UI. No extra tracking on body copy.
- Files: assets/fonts/AlfaSlabOne-Regular.ttf (+ AlfaSlabOne-OFL.txt), assets/fonts/FiraSans-Regular.ttf, FiraSans-Medium.ttf, FiraSans-SemiBold.ttf (+ FiraSans-OFL.txt). Old Limelight/Barlow/InterTight/SpecialElite files removed.

## Copy rules
Plain, functional venue language. No two-part imperative slogans ("Build X. Own Y."),
no rhetorical questions, no roadmap promises in UI. Titles name the screen
("PERFORMER OR VIEWER", "PERFORMER SETUP"); descriptions say what the controls do.

## Godot theme mapping
- Window/clear color: #0F211C. Sidebar panel: #17332B at 0.97–0.98 alpha, 1px #355F50 edge.
- Text: #F2E9D8; muted/meta: #9FB5A9.
- Pill normal: transparent (cream 3%) + #355F50 border; hover: #21453A + #F47049 border; pressed/selected: #F47049 fill + #0B1A16 text; focus: 2px #8FC7E8 ring.
- Primary button: #F47049 fill + #0B1A16 text; hover: #8FC7E8 fill + #0B1A16 text.
- Field: #17332B/cream 3% fill, #355F50 border, focus #8FC7E8, caret #F47049.
- Slider: track #355F50, fill #F47049, grabber #F2E9D8, highlight #F47049.
- Scrollbar: track transparent/panel, grabber #2E5A4B (raised), highlight #F47049.
- Kickers/section labels: #8FC7E8 (or #F47049 for the primary accent).
- Code tokens in scripts/CharacterCustomizer.cs and scripts/StageController.cs map as: _ink -> #0F211C, panel color (_black) -> #17332B, _bone -> #F2E9D8, _amber -> #F47049, _teal -> #8FC7E8, _dusk -> #9FB5A9, _hairline -> #355F50. Bright accents take dark #0B1A16/#0F211C text on hover/pressed.

## Generated key art (FLUX / Black Forest Labs)
- Splash screen: assets/ui/splash_screen.png — 1280x800 (16:10), FLUX.2 [flex], steps 50, guidance 7. Title only, no tagline.
  Prompt: A screen-printed gig-poster style splash screen. A large roadhouse theatre marquee sign reading "CHANGE OF VENUE" in heavy cream #F2E9D8 lettering lit from within, set on a deep bottle-green #0F211C board and framed by rows of round warm cream bulbs. No other text anywhere — no tagline, no subtext, no captions. The sign spans the upper third, centered. Below it, heavy deep brick-red #3B1418 velvet curtains are parted to reveal a dim supper-club stage: a drum kit, microphone stand, guitar amplifiers, guitars and a keyboard rig in dark silhouette. Two wide volumetric spotlight beams, one tomato red-orange #F47049 and one chalk blue #8FC7E8, cut through haze and cross over the stage floor. Rich dark bottle-green #0F211C shadows, symmetrical front-facing composition, one-point perspective, generous margin, visible offset risograph grain and screen-print ink texture, 35mm lens at f/4, low-key warm stage lighting, crisp legible typography, 16:10 aspect ratio.
- App icon: assets/ui/app_icon.png — 1024x1024, FLUX.2 [pro]. Edge-to-edge bottle-green tile, cream slab "C", tomato diagonal band, no frame.
  Prompt: A bold flat vector app icon that fills the entire square canvas edge to edge: a deep bottle-green #0F211C tile with slightly rounded corners, no outer border, no background margin, no frame. Centered on it is a single huge uppercase letter "C" in heavy cream #F2E9D8 slab serif. Behind the letter, a wide tomato red-orange #F47049 diagonal band runs from the top-left corner to the bottom-right corner, clipped by the tile edges. Screen-print poster style, thick geometric shapes, generous negative space, subtle risograph ink grain, flat even colors, orthographic front view, crisp edges, 1:1 square.

## Licenses
Alfa Slab One — SIL Open Font License 1.1 (assets/fonts/AlfaSlabOne-OFL.txt). Fira Sans — SIL Open Font License 1.1 (assets/fonts/FiraSans-OFL.txt).

## Dense HUD exception
Compact in-venue labels and counters may render at 10–13px (`UiTheme.TypeScale.Caption/Label/Body`) where the 14–16px body size would crowd the stage view. Screen titles, primary buttons and body copy keep the documented scale; this exception is limited to dense HUD metadata and row labels.
