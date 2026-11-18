# Poise marketing page

Open `index.html` in a browser, or serve the folder from any static host. It is self-contained: no build, dependencies, external fonts, trackers or network services. Keep `styles.css`, `script.js` and `assets/` alongside it. Nothing has been published.

## Design

The page pairs a persuasive, product-led landing structure with a calm, readable long-form column:

- A centred hero with a "New in 0.2" pill, a two-line headline with a gradient accent, two calls to action and a requirements line.
- An interactive desktop illustration (HTML/CSS, scaled with container query units) with tabs for Recording Mode, Backdrop, Spotlight, Keyboard lock and Put it back. It plays Recording Mode once when scrolled into view, unless the visitor interacts first or prefers reduced motion. Five presses of Esc unlock the keyboard scene, as in the app. It changes only the page.
- "What is it?" prose with a sticky "What's included" card, then numbered sections: the panel (real screenshots that swap from a feature list), all sixteen switches with honest availability labels, a by-hand comparison, how restoration works, everyday uses, pricing, system requirements and installation, grouped FAQs, and a closing call to action.
- Light and dark themes follow the visitor's system setting. Layouts are checked from 360px to 1440px.

## Second design: long-form page

`long-form/index.html` is an alternative, self-contained page in a classic long-form product-manual style: a light paper-grey page with a white header, an ink-navy serif reading column with sans-serif headings, a white "What’s included?" card pinned at the top right (it moves under the introduction on phones), then numbered steps, each a heading followed by a large white-framed picture: a desktop illustration with a play button that gets the screen ready and puts it back, the panel and a switch’s options, Recording Mode settings, and how restoring works; a "fits in a lot of places" list, a requirements table, installation with a copyable command, and every FAQ answer visible on the page. It shares `assets/` with the main page and has its own `styles.css` and `script.js`. The same "Before publishing" notes apply to it.

## Interactions

- Get Poise explains that purchases are not yet available. There is no checkout, download or email collection.
- Screenshots enlarge in a dialog; Escape closes it.
- FAQs use native disclosure controls.
- The example command can be copied.

## Before publishing

- Replace "Launch price coming soon" (the `data-price` element) and the pricing FAQ with approved pricing, and confirm licence terms and update coverage. No subscription or lifetime-update promise is made.
- Connect Get Poise to the approved purchase or download flow, and add licence, privacy and support pages.
- Remove the unsigned-build wording in Installation and the FAQ once releases are code-signed.
- Confirm final publisher identity and footer wording.

## Checking the page

`node verify.cjs` serves the folder over local HTTP and drives it in headless Edge: demo scenes, switch details, screenshot swap and dialog, pricing notice, FAQ, overflow at 360–1440px, image loading and script errors. It also checks the long-form page (demo play and restore, pricing notice, screenshot dialog, overflow, images and script errors). It saves light, dark and mobile previews of both pages (`preview-*.png`, not committed). Set `PLAYWRIGHT_CORE` and `BROWSER_PATH` if they are not in their default locations.

## Asset provenance

`assets/poise-panel.png`, `assets/poise-backdrop.png` and `assets/poise-settings.png` are unmodified screenshots rendered by Poise 0.2.0's own smoke mode (`Poise.exe --smoke`) in isolated storage. The logo and favicon are local SVG/CSS. The desktop demonstration is HTML/CSS and is labelled as an illustration; names and messages in it are fictional.

## Typography

Inter is served locally from `assets/InterVariable.woff2` under the SIL Open Font License; see `assets/Inter-LICENSE.txt`. No external font requests are made.
