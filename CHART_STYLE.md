# Anthony's chart style: the one chart for every project

**Anthony, 2026-09-29:** "that chart is so perfect, lock that in as our exact charting style for this and
all future projects." Then, after comparing engines: "Custom, and honestly I have to say, that is such a
fantastic chart. Thats what I want to actually trade on."

- **Source of truth:** this repo, `anthonydirect17/chart-engine`. The code wins over this page; copy
  values from `src/chart-engine.js`, do not re-derive them.
- **Engine:** the Custom Canvas 2D engine (decided 2026-09-29). Not Lightweight Charts.
- **Sits under** Anthony's `HOUSE_STYLE.md`. The design is Anthony's; do not "improve" it.
- **Engine version:** 1.12.1 (1.5.3 added the 1-hour Initial Balance lines and the Background choice; on the
  default ground every color below is unchanged. 1.6.0 is the live page's Indicators menu "E2" and chip strip; the
  chart itself draws exactly as in 1.5.3. 1.7.0 adds the cumulative delta pane below the chart; with it off the chart
  draws exactly as in 1.6.0. 1.9.0 adds color presets and indicator colors in the gears; with the default colors the
  chart draws exactly as in 1.7.0. 1.12.1 adds the chart signals and their tokens `--sig-bull`, `--sig-bull-line`,
  `--sig-bear`, `--sig-bear-line`; with them off the chart draws exactly as in 1.12.0). Page and engine 1.14.0 (the
  display round, Anthony's list of 2026-10-01): the live pages draw no grid lines by default, keep 80 px of room right of
  the last bar at any zoom, keep every order on the price scale and no longer size it by the VWAP; everything else draws
  as in 1.13.0. Page and engine 1.15.0 (the workspace only; `/single.html` draws exactly as 1.14.0): the Zone drawing, the
  corner readout, compact order labels and spaced day labels on a host's charts (engine options `compactLabels`,
  `toolOrders`, `spacedDays`, all off by default), 4h, 1D and 1W charts; no new colors.

## House style V2, black and gold (page and engine 1.39.0)

**Anthony, 2026-10-24:** "lets unify everything. I really liked the black gold look you showed and I think it should live
through our entire system." On the candles: "my colors for candles change all the time, You can add a black and gold
pre-set, thats fine, but I change them - this is more of an overall theme change." On the feel: "smooth everywhere where
possible as far as we can go."

- **The chart's own colors** (ground, regular-hours ground, grid, axes, crosshair, tags, the exit and live dots) are V2's
  black and warm greys, in the table below; every floor of the next section holds on the V2 ground (axis text 5.55:1, day
  labels 16.8:1, tag text 15.99:1 on its fill, crosshair 3.57:1, divider and tag borders 1.49:1, grid 1.14:1 as drawn (50%); the default
  bear purple reads 2.87:1, 2.77:1 before). The V1 dark ground `#080B10`, saved by a Reset or a pick of Dark before 1.39.0,
  is read as the default ground (`V1_GROUND`, `groundOf`). The engine's own controls (Jump to live, the padlock, the delta
  divider, focus rings, the Colors panel) are gold where they were purple: `#E2C687` on `#17140E` with a `#3C321E` border.
- **Unchanged:** the default candle colors, every indicator's default color (VWAP, levels, the profile, the signals, the
  studies, the drawings), the trade sides and P&L colors, and the chart's motion constants (below).
- **The page chrome** (the workspace, its panels, menus, dialogs, the ticket, the PIN pad, the Markup Studio) takes The Desk's
  V2 tokens (TheDesk `frontend/src/styles/tokens.css`): ground `#050506`, panels `#0C0C0F`, raised `#111114` and `#18181C`,
  lines `#1B1B20` and `#2A2824`, text `#ECE9E2`, `#F7F3EA`, `#A6A196`, `#8A857B`; gold `#C9A55C`, gold text `#E2C687`, soft
  gold `#F2E4C2`; info `#8FB4E8`, warn `#E8B85C`. Gold replaces the purple accent and the crimson everywhere: the logo (a black
  tile, gold glyph and border glow), the wordmark, Armed (gold with dark ink `#140F06`, 8.19:1; the V1 names `--crimson` and
  `--crimson-word` are kept), the chart's armed ring, the LIVE account marks. Green and red only for P&L and trade side
  (the Account page's room meter in the loss red, crimson before). Danger stays red: Flatten, the NO STOP question's Send,
  Delete group and both switches to a LIVE account (the Bot tab's and the Agent tab's) keep the sell red, and never take the
  gold hover border. Buttons and tabs are pills, popovers and dialogs 14 px with
  a gold border, panels and cards a gold hairline along the top, the top bar a gold hairline under it.
- **Motion (V2):** one ease, `cubic-bezier(.22, 1, .36, 1)`. Menus and popovers (Indicators, Colors, the chip popovers, + Add
  panel, Settings, Screens) fade in as they open; a dialog that asks nothing about orders fades in (no movement, so no button is ever hit off its place); the top bar's own
  buttons (never Flatten all or Flatten every, nor the NO STOP question's buttons) ease their hover and lift 1 px; a tab bar's
  gold ink slides to the chosen tab (`ChartMotion.syncInk`); the PIN card fades in once; the Studio's buttons and tabs ease.
  The limits: a live value (prices, the quote board, Time and Sales, position, P&L, order state, the ticket, the chart and its
  order and position lines) shows its true value at once and nothing on or around it moves; every control takes its click
  on the first frame (a menu or a dialog while it is still fading in); Buy, Sell, Flatten, B/E, Arm and Disarm fire on the
  click with no motion; the order dialogs (the group entry, Flatten every account, Order Strategies) appear at once. Reduced
  motion (the system's, or the page's Less motion) turns all of it off. `npm run smoke:v2` checks these in a page.

## The brand: Imperium and Aureus (page 1.44.0)

**Anthony, 2026-11-06:** the suite is **IMPERIUM**; the chart page (the workspace, `live/index.html`, "TRADING SCREEN"
before) is **AUREUS**. ChartBridge keeps its name ("LIVE · ChartBridge" is unchanged), and so do the Agent and Bot pages'
titles and every name inside a panel.

- **The wordmark** (`.ws-title.ws-mark`), where TRADING SCREEN was, at the left of the 40 px top bar (the bar stays 40 px):
  a small **IMPERIUM** (Cinzel 600 10px, letter spacing .32em) above **AUREUS** (Cinzel 700 17px, letter spacing .12em),
  2 px apart, centered on each other, about 29 px tall and 83 px wide (TRADING SCREEN was 102 px), both in the wordmark's
  gold text `#E2C687` (`--ws-gold-text`, 11.78:1 on the bar's `#0C0C0F`) with its soft gold glow. Screen readers hear
  "Aureus, Imperium".
- **Cinzel is for titles and headers only:** the wordmark, page titles and major section headers, bold (600 to 700),
  never below 14px except the small IMPERIUM line (10px, its capitals 8 px tall as drawn; `npm run smoke:brand` wants at
  least 6.5). The stack is `"Cinzel", "Trajan Pro", Georgia, serif` (`--ws-title-font`). Cinzel, the Latin subset of 600
  and 700, is served from the page's folder (`live/fonts/cinzel.css`, `Cinzel-SemiBold.woff2`, `Cinzel-Bold.woff2`; SIL Open Font
  License 1.1 in `OFL-cinzel.txt`), never from the internet.
- **IBM Plex stays for everything else:** panel titles, buttons, tabs, labels and text in Plex Sans and Sans Condensed, and
  every price, time and live value in Plex Mono, unchanged. A live value is never in Cinzel.
- **The browser tab:** "Aureus · Imperium" while the page loads, then "Main · Aureus · Imperium" (the layout's name first,
  and "ARMED · ..." in front while this window's ticket is Armed, as before; "Main · Workspace" before 1.44.0). A middle
  dot, never an em or en dash.
- The engine draws no title: `src/chart-engine.js` has no font for it and stays one dependency-free file.
- **No font from another host** (Anthony 2026-11-06, "bundle Plex too"): every page (the chart page, the kit, the Markup
  Studio, the demo page) takes IBM Plex, the Agent tab's fonts and Cinzel from `live/fonts`; `live/fonts/SOURCE.txt` records
  each file's source, copyright line and SHA-256. `test/font-hosts.test.js` fails on a font host or an outside link.

## Colors

Candle colors are Anthony's choice and can be changed in the chart's **Colors** panel (presets and
pickers, saved per browser); the indicators' colors in their gears (1.9.0). Defaults:

| Use | Value |
|---|---|
| Bull candle and volume | `#4B9CD3` Carolina blue (volume at 26% opacity) |
| Bear candle and volume | `#6D28D9` deep purple (volume at 26% opacity) |
| VWAP | `#B69CFF` (its color in the VWAP gear, 1.9.0) |
| Trade entry | `#3DDC97` long, `#FF7A7A` short (house trade-side colors) |
| Trade result line and chip | `#3DDC97` profit, `#FF7A7A` loss |
| Trade exit, live dot | `#F7F3EA` (1.39.0; `#F2F6FA` before) |
| Working orders (1.3.0) | `#3DDC97` buy, `#FF7A7A` sell (house trade-side colors) |
| Position line and tag | `#F7F3EA` (1.39.0; `#F2F6FA` before); open P&L text `#3DDC97` profit, `#FF7A7A` loss |
| Armed (live page and ticket) | 1.39.0: V2 gold `#C9A55C` with dark ink `#140F06`, the outline in the gold text `#E2C687`, the chart's armed ring gold. Before, 1.13.0: the house crimson `#9F1239` switch and ARMED pill with the logo's light ink `#FFE4EA` (6.7:1), the order bar or ticket outline in the crimson word color `#E0445E` (4.5:1 on the bar); the chart's outline the workspace accent `#7B5CFF` with a soft glow on both pages; amber `#E0B45A` before |
| ARMED chip in a chart's header | 1.34.1 (Anthony): a small chip, 8 px type, that says ARMED only; the account or group on hover, never written on the chart |
| Chart ground | `#050506` (1.39.0, V2; `#080B10` before) |
| Regular-hours ground (bars under 1 hour) | `#09090B` (V1 `#0B1016`) |
| Grid hairlines | `rgba(42,40,36,0.50)` (V1 `rgba(42,54,69,0.30)`) |
| Axis borders | `#1B1B20` (V1 `#18212C`) |
| Session divider, tag borders | `#302D28` (V1 `#2A3645`) |
| Crosshair lines | `#6B665C` (V1 `#5B6B80`) |
| Axis text | `#8A857B`; day and month labels `#ECE9E2` (V1 `#8392A5`, `#E6EDF5`) |
| Crosshair tags | fill `#18181C`, border `#302D28`, text `#F7F3EA` (V1 `#141C26`, `#2A3645`, `#F2F6FA`) |
| Overnight high/low | `#7FB2FF` |
| Prior-day high/low | `#9AA8B8` |
| Prior close | `#8392A5` |
| Value area high/low | `#E0B45A` |
| Initial Balance high (1.5.3) | `#F7C6EC` bright orchid (Anthony: the high brighter than the low; 1.59:1 from the low) |
| Initial Balance low (1.5.3) | `#E58BD2` orchid, the base (the one level hue nothing else on the chart uses) |
| Signals, bullish (G1c) | `--sig-bull` `#38DCE8` a softer cyan; outline `--sig-bull-line` `#9CF1F7` (Anthony's NinjaTrader cyan, toned) |
| Signals, bearish (G1c) | `--sig-bear` `#F3D84A` a warm yellow; outline `--sig-bear-line` `#FFEC8F` (his NinjaTrader yellow, toned) |
| EMA lines 1, 2, 3 (1.34.0) | `#FF9F43` orange, `#FFD08A` apricot, `#C2662A` burnt orange (the EMAs warm) |
| SMA lines 1, 2, 3 (1.34.0) | `#E6EDF5` near white, `#BFCBDB` silver, `#5C6B85` steel (the SMAs cool neutrals) |
| Bollinger Bands (1.34.0) | bands `#7BC4C4` muted teal, basis `#5E9E9E` (dashed), fill `#7BC4C4` at 7% |
| RSI (1.34.0) | line `#D8CCFF` soft lavender (a step lighter than the VWAP), levels `#8392A5` |
| Time and Sales, above the ask (1.14.0) | `--tape-above` `#9CF5CB`, the brighter green (14.9:1 on the tape's panel `#0B0F15`) |
| Time and Sales, at the ask (1.14.0) | `--tape-ask` `#3DDC97`, the house buy green (10.9:1) |
| Time and Sales, between (1.14.0) | `--tape-mid` `#9AA8B8`, the quiet grey (7.9:1) |
| Time and Sales, at the bid (1.14.0) | `--tape-bid` `#FF5C7A`, the tape's sell red (6.5:1) |
| Time and Sales, below the bid (1.14.0) | `--tape-below` `#FFA3B4`, the brighter red (10.2:1) |
| Time and Sales, a big trade's lift (1.14.0) | `--tape-big-lift` `#FFFFFF`: a big trade's price and size are its color mixed 30% toward it |

Presets: Carolina / purple (default), Mint / coral (`#4FD1A5` / `#F0717A`, the Chart lab v0 look),
House green / red (`#3DDC97` / `#FF7A7A`), and since 1.39.0 **Black and gold** (`#D4B06A` / `#7A7468`, the V2 chart gold and a
warm graphite; wicks and volume bars follow the candle colors, volume at 26%; on the V2 ground bull 9.91:1, bear 4.39:1,
2.26:1 and an RGB distance of 108 apart, at least 1.30:1 apart on every ground; the bear 3.04:1 over the profile's value-area
rows, the default's 1.99:1). Its bull gold is close to the value-area and PD POC level gold `#E0B45A` (1.06:1): the levels
are dashed lines with names and tags, the candles bodies. Text drawn in a candle color is lightened until it reads
at 4.5:1 on the ground; the last-price tag picks dark or white text for its fill.

**Background (1.5.3, Anthony's request).** The Colors panel has a Background section: presets Dark `#050506` since
1.39.0 (`#080B10` before; the default, the look above), Black `#000000`, Blue-grey `#1B2433` and Light `#F5F7FA`, and a picker for any
color. On the default ground nothing changes. On any other ground the theme is rebuilt once per change (never per
frame) from the engine's helpers (`buildTheme`, `readableOn`, `legible`):
- Neutrals are mixed from the ground toward an ink (`#F2F6FA` on a dark ground, `#080B10` on a light one, picked
  by `readableOn`): RTH ground 2.5%, grid 6%, axis borders 9%, divider and tag borders 20%, crosshair 40%, axis
  text 57%, day labels 95%, crosshair tag fill 7%, tag text, exit dot and live dot the ink.
- Each is then pushed further toward white or black until it reaches its floor: text 4.5:1, day labels and tag
  text 7:1, crosshair and lines (VWAP, drawings) 3:1, candle bodies 2.5:1 (the default bear purple reads 2.87:1 on
  the V2 default ground, 2.77:1 on V1's `#080B10`), divider 1.4:1, grid 1.12:1. Colored marks (candles, VWAP, levels and their names, trade
  sides, results) keep their hue and move only as far as needed; the colors as chosen are kept, so going back to
  the default ground gives them back unchanged.
- A colored mark moves toward white or black, whichever reaches its floor with the smaller change, so it keeps as
  much hue as it can (`markOnGround`).
- Buy and sell (long and short) keep their colors on every ground: `#3DDC97` and `#FF7A7A` as chosen, never moved.
  Where one does not read on the ground, marks and lines (fill and entry triangles, order lines) get an outline that
  reads 3:1 and text (fill quantity, order labels, the position's side word, stop tags, the legend's last fill) a
  3 px halo that reads 4.5:1, in `#080B10` or `#F2F6FA`, whichever stands out more from the ground. On the default
  ground no outline or halo is drawn.
- Other pairs a trader must tell apart stay apart on every ground (`pairOnGround`): bull and bear, profit and loss,
  and the IB high and low (the high always the brighter: 1.5:1 on every preset, 1.25:1 at the least). Apart means 1.25:1 between them
  or an RGB distance of 60 (the defaults: buy and sell 219, bull and bear 121). If moving each on its own would bring
  them together, the one farther from the ground is pushed further; if that cannot part them (a ground near
  mid-grey, where nothing keeps its hue at 4.5:1), the lighter goes toward white and the darker toward black, each
  reading at least 3.5:1 (the floor itself where the ground allows). On `#767676`: bull light blue, bear dark
  purple, IBH white, IBL black.
- On such a ground the other levels can come out the same color; their dash patterns and names tell them apart.
- The live page's legend sits on the chart and follows it (`legendBg` is the ground at 78%, names in the tag text
  color, secondary text `text2`).
- **The page chrome matches every ground** (Anthony: 1.5.3 a light one, 1.9.0 "the top bar matches every ground").
  On the default ground the page keeps the house style exactly. On any other ground the toolbar, the order bar, the
  Indicators menu, the Colors button and panel, and the status line take their colors from `chromeColors(theme)`:
  - a dark ground: the house dark chrome lifted by the same steps over it (bar `#0F151D` is the house ground plus
    7, 10, 13 in red, green, blue; Black gives bar `#070A0D`, Blue-grey `#222E40`), the house text where it reads;
  - a light ground: raised surfaces 5% and 10% toward the house near-black, borders 12% and 24%, accents deep purple
    `#6D28D9` on a light purple tint (the 1.5.3 light chrome, unchanged on grounds that had it);
  - a mid ground, where black or white text reads under 9:1 on it: the chrome's ground is the chart's lightened or
    darkened just enough for 9:1 (`#808080` gives `#AAAAAA`), so Buy and Sell keep their colors apart;
  - text at 7:1 and secondary text, accents, warn and info at 4.5:1, each on the surface it sits on that reads worst
    (the ground, the raised surfaces, the Armed bar's amber tint).
- **The order bar follows the page chrome (1.9.0, Anthony: "white chart, white top bar").** On the default ground it
  is exactly the 1.5.2 bar (dark `#0F151D` bar, green Buy, red Sell, the amber Armed switch and tint, on `#080B10`).
  On any other ground it takes the chrome's colors: its ground is the chrome's, the bar the raised surface, Buy and
  Sell keep an 8% tint (16% on hover) of the house `#3DDC97` and `#FF7A7A`, their text the same hue moved until it
  reads 4.5:1 on the hover tint over the bar and over the Armed bar, Armed the amber `--warn` with ground-colored text
  (4.5:1). 1.13.0: Armed is the house crimson instead (below); its outline is `--crimson-word`, which `chromeColors`
  moves to 4.5:1 on every ground as before. Before 1.9.0 the bar never changed with the ground (review 2, B1); Anthony asked for it to follow. Only
  colors change: every control, its place and what it does stay as they were.
- **Dimmed controls (1.9.0, review R2):** Buy, Sell, Flatten and Cancel all fade to 0.45 while disarmed, and every
  control to 0.4 while trading is off, on the house bar. On any other ground `chromeColors` raises those opacities
  (`--obar-off`, `--obar-disabled`) in 0.05 steps until each dimmed control reads at least as well as on the house
  bar (disarmed Buy 2.85:1, Sell 2.28:1, Flatten and Cancel all 4.01:1; trading off Buy 2.51:1, as measured in the
  page). Worked out once per change of the ground, never per frame.
- **Order bar essentials (1.10.0, Anthony).** In order: Armed, Account, **Qty** (a select 1 to 9 in the select style,
  mono 12px; the choices over the root's cap disabled, never hidden, and "max 5" in the `.ounit` grey beside it), Buy
  MKT, Sell MKT, **Bracket** (a preset select, mono 12px: Custom, 1:1, 1:1.5, 1:2, a "Saved" group, Save current...,
  and Delete for the saved preset picked; Save current... swaps the select for a name box with Save and x), the stop
  and target boxes, a **t / pt** toggle in the segmented style), then Flatten, **B/E** (a `.btn` like Flatten, dimmed
  with it while disarmed, disabled with no position or no ChartBridge stop) and Cancel all. The Shift+click Buy / Sell
  toggle and the "stop / target ticks" text are gone. No new colors. One line at 1440 and 1920 px; it wraps below about
  1280 as before. On a phone (720 px and less) the Armed switch keeps the width of its armed text, so arming never
  rewraps the bar.
- Saved per browser with the other colors (`live-colors-v1`, one field at a time, per storage prefix, so The
  Desk's embedded chart keeps its own).

**Presets and indicator colors (1.9.0, Anthony: "Bar colors and chart color should be a preset. Indicator colors
should have their own preset group, so I can set colors for indicators on a white chart vs a dark chart").**
- The Colors panel holds Bull, Bear and the Background (VWAP moved to its gear), then two preset groups: **Chart
  presets** (bull, bear and the background) and **Indicator presets** (every indicator color). Each lists its presets
  (a swatch and the name; the one matching the colors in use is shown pressed), a pencil to rename, an x to delete
  (a second click confirms, Escape keeps it), and a name box with Save (Replace when the name is taken, any case).
- Indicator colors are set in each indicator's gear, a picker and a hex box each, and Default colors: VWAP (line),
  Levels (prior day, overnight, value area, prior close, and since 1.14.0 the IB high and low), Volume profile (rows,
  value area rows and point of control, 1.14.0), EMA and SMA (each line, 1.34.0), Bollinger Bands (bands, basis, fill)
  and RSI (line, levels). The volume bars and the delta pane keep the candle colors; fills keep the house trade-side colors (no
  colors of their own, Anthony). On a ground other than the default they move to read exactly as the house colors do;
  1.34.0: the studies' lines of one area (the plot, the RSI's pane) that then look alike part, the later one moving on
  toward the ink (never to where it reads less).
- The IB high stays the brighter with any colors (Anthony): on the default ground the chosen IB colors are drawn as
  chosen while the high is the brighter by 1.25:1; when it is not (a high picked darker than its low, or the same),
  the pair is drawn as on the other grounds, and if even that leaves the high the darker, the high moves toward white
  and the low toward black until it is (`ibPair`).
- A chart preset can remember one indicator preset (Anthony: "link the groups"). The chart group's save row has
  **Indicator colors: None / <each indicator preset>**, set at first to the indicator preset that holds the indicator
  colors in use, else None; the chart preset keeps that preset's id, and picking it applies both. A save never makes
  or changes an indicator preset, and a re-save sets the link only as the select says. If that indicator preset is
  deleted later, the chart preset still works, without it and without a message.
- The colors in use stay per browser (`live-colors-v1`, `live-indicator-colors-v1`); the presets go through one small
  store interface (`LivePrefs.localPresetStore`: this browser today, a store shared by every PC once one is chosen).

## Type

IBM Plex Mono for every number on the chart (axis labels 400 11px, tags and legend numbers 500 11px,
countdown 400 10px). IBM Plex Sans Condensed 600 10px for level names. Legend text IBM Plex Sans 12px.

## Layout

- Price axis on the right, 78 px wide. Time axis at the bottom, 26 px tall.
- Candles use the plot from 8% below the top to 20% above the bottom with volume on (8% when off).
- Volume sits in the bottom 16% of the plot, scaled to the largest bar in view.
- Right offset: 8 empty bars past the last bar (the engine's default). The live pages (1.14.0, Anthony: price was
  jammed against the scale): **room right** of 80 px, the same on screen at every zoom (8 bars shrank to a few px zoomed
  out); None, 40, 80 or 160 px in Settings; Jump to live and End keep it. 1.15.0 (Anthony's review): the workspace offers 80,
  120 and 160 px, **120** until one is picked (a value saved before is kept; `/single.html` keeps its 1.14.0 choices).
  1.37.0 (Anthony 2026-10-22: "I still find myself needing more room to the right"): **Custom** beside the three, any whole
  width from 40 to 600 px typed in its 64 px box; and on any chart, while it follows live, a drag in the gap between the last
  bar and the price axis sets it (the cursor there is `col-resize`; left widens the room, right narrows it, 40 to 600 px; never
  with Shift or Ctrl, which place orders, nor with a drawing tool armed; an order's label or tag under the mouse still takes the
  press first). Jump to live and End keep it. 1.39.2 (Anthony 2026-10-27: "the others should stay fixed when I am dragging on
  one chart"): the dragged room is that chart's own, saved for it; the other charts keep theirs, and Settings keeps its width.
  A room picked in Settings (a preset or Custom) sets every chart to it again, the dragged ones too. The room drawn is never
  wider than 80% of the plot, so the last bar always stays on screen (a 600 px room on a narrow daily chart had pushed every
  bar off it and left the price scale nothing to fit).
  Default bar spacing 7 px; zoom range 0.6 to 48 px.
- **The price scale** fits the candles in view, eased with the 120 ms re-fit. 1.14.0 (Anthony, from WORK: on the smaller
  panels the high ran under the legend): the top keeps the legend's height and 8 px free (8% when that is more, 45% of
  the plot at most). 1.14.0: it also takes in every working
  order, the position's stop and target legs and the planned stop and target lines ("zoom to brackets", Anthony: on HOME
  the stop sat off the chart), and no longer the VWAP (one far from price squashed the candles). 1.16.0 (Anthony): it also
  takes in the large-order bubbles in view (only those, at their drawn radius), so no bubble crosses the top of the plot.
  1.42.0 (Anthony 2026-11-02): taking in the orders is the **Fit stop and target** toggle beside the padlock, on by
  default (as above); off, the scale fits the candles (and bubbles) only and the view never moves for an order line.
- **Order edge markers (1.42.0, with Fit stop and target off):** an order line off the price scale (a stop, a target, a
  planned line or a working entry) is a marker at the plot's top right edge (above the view) or bottom right edge (below),
  6 px in from the price axis and 4 px from the edge, the VWAP marker's shape: 16 px tall, radius 3, on the legend ground, a
  small triangle pointing to the line and its short name and price in 500 10px mono ("STP 20,084.00", "TGT 19,999.50",
  "SL", "TP" for a planned line, "BUY LMT" / "SELL STP" for an entry), the triangle and text in the line's side color
  with a 1 px border in that color dashed as its axis tag (3/2 a stop, 2/3 a planned line at 70%, solid a limit). Several at
  one edge stack 2 px apart, the farthest price outermost, under (or over) the VWAP's marker; the corner readout keeps
  clear of them. A marker is drawn only, nothing is sent from it; lines in view are drawn and dragged as ever.
- Legend top-left over the chart, on `rgba(8,11,16,0.78)`, radius 8: symbol, timeframe, status pill;
  then time, O H L C, change and percent, volume; then VWAP and the trade under the cursor. It shows
  the bar under the crosshair, or the forming bar when the pointer is away. On phones it drops its
  secondary text and third row. 1.14.0 readouts, 400 12px mono in the secondary text color: after the status pill
  "Bar 0:23" (time left in the bar; Range bars "Bar ▲3 ▼5t", the ticks left up and down) and "ATR(14) 12.50"
  (NinjaTrader's ATR of the chart's own closed bars); after the bar's change "+0.42% vs settle" in the bull or bear text
  color (the last price against the prior settlement from ChartBridge 0.3.7; blank, never estimated, with none). Once a
  second, on the second.
- **Corner readout (1.15.0, the workspace, Anthony's item 9):** the bar countdown and the ATR leave the header text and live in
  one quiet readout at the plot's bottom right, 6 px in: "Bar 0:23 · ATR(14) 12.50" (Range "Bar ▲3 ▼5t", 4h/1D/1W to the bar's
  real close) in 500 10px mono, the secondary text color on the legend ground, radius 4, 16 px tall; moved up past any order
  label and the VWAP's marker (never on the price axis, the padlock or Jump to live, which sit in the axis column); on a plot
  too narrow for it the short form "0:23 · ATR 12.50". Shown on small panels and with the header text off. The workspace's
  headers no longer show the change from the settlement (the Quote board has it). 1.16.0: the bubble under the mouse comes
  first, "Buy 142 · Bar 0:23 · ATR(14) 12.50" (short form "Buy 142 · 0:23 · ATR 12.50"), set when the bubble changes.
- **No text inside a mounted chart (1.16.0, Anthony):** the workspace's charts (and a host's) have no legend and no **Aa**
  toggle; the single chart page kept its legend as above until it was removed (1.22.0). A small badge, in the panel header (or the chart's top left
  corner when a host does not place it), 9px pills: **ARMED · account** in the ARMED pill's colors while the chart takes
  orders, and the connection only when it is not LIVE (CONNECTING, LOADING, OFFLINE in the loss color).
- **Stale feed (1.16.0):** no trade for 10 s in RTH (09:30 to 16:00 ET) or 60 s outside it, while the line is live and CME
  Globex open: a 2 px amber edge (`--warn` at 75%) inside the chart's border, over the candles and taking no room, and
  "Feed stale 12 s" in the badge in amber. Gone with the next
  trade.

## Drawing

- **The canvas on whole device pixels (1.37.0, Anthony 2026-10-22: one grid panel's chart soft when zoomed out):** the chart's
  canvas covers whole device pixels (its edges are the panel's, rounded to the screen's pixel grid, each by less than half a
  device pixel), so the browser shows it one to one and never resamples it; nothing drawn changes. `npm run smoke:blur` checks it
  at 100%, 125%, 150% and 200% scaling.
- **Candles:** body 72% of bar spacing, wick 1 device pixel, both snapped to device pixels. Below
  about 2.5 px spacing bodies collapse to the wick.
- **Grid:** price lines about every 52 px on 1 / 2 / 2.5 / 5 times a power of ten, in whole ticks.
  Time labels at least 84 px apart on round times; daily bars get month labels and dates. 1.14.0 (Anthony): the grid
  lines are **off by default** on the live pages (Settings, Grid lines); the axis labels, session dividers and RTH
  shading stay.
- **Sessions:** CME sessions start at 18:00 ET; each start gets a dashed divider and a bold day label.
  Times show in exchange time. Regular hours (9:30 to 16:00) get the lighter ground on bars under
  1 hour. 24/7 markets set the session start to midnight and switch the shading off.
- **Levels:** full-width lines at 70% opacity (prior-day dashed 6/4, value area 3/4,
  prior close dotted 2/3; the overnight high and low are drawn as the IB is, below). Name at the right edge of the plot; names within 12 px merge ("VAL · PDL") into one
  string in the first (highest) level's color.
  Each level gets an outlined tag on the price axis; tags push apart and grid labels hide under them.
  Tags never sit under the last-price tag: levels at or above the last price stack upward from it, the
  rest stack downward (since 1.2.1).
- **Initial Balance (1.5.3):** today's high and low of the first hour of regular trading, 9:30:00 up to (not
  including) 10:30:00 New York time, named "IBH" and "IBL", in the level style above (70%, name at the right edge,
  outlined tag) but drawn from the 9:30 bar to the right edge, not across the whole plot (Anthony). The high in the
  brighter orchid. While forming, long dashes 12/5 (only the forming IB and the forming ONH / ONL use them), moving with each new high or low.
  From 10:30:00 (by the clock, within half a second, trade or no trade) solid for the rest of the trading day,
  until the 18:00 session start. Before 9:30 nothing is drawn for today.
  - **Data rule:** always the 1-minute bars (the live page's `D.m1`), whatever the view. Every view holds them
    (NinjaTrader's 1-minute history, then bars built from the live trades), both window edges are whole minutes so
    a 1-minute bar never straddles 9:30 or 10:30, and a 1-minute bar's high and low are exactly those of the trades
    inside it. So a trade at 10:29:59.999 counts and one at 10:30:00.000 does not, and the values are the same on
    1m, 15s, 30s, 5m, 15m, 1h and Range bars, live or after a reload, and in `ChartLive.mount`. The bars on screen
    are never used: a 15-minute, 1-hour or Range bar can straddle 10:30 and carry later prices. The engine's
    `initialBalance` also takes trades, and refuses ('inexact') any bars that straddle an edge.
  - **Shown only when exact:** the 1-minute bars must hold a bar from today's session (from 18:00) ending at or
    before 9:30, and every minute from 9:30 to the one in progress (to 10:29 once locked). Otherwise nothing is
    drawn and the status line says why in the quiet grey (the history does not reach back before 9:30, or minutes
    are missing). This also covers data that stopped: while ChartBridge is unreachable the minutes since the drop
    are missing, so the IB goes until the reconnect reloads the history. No trades in the hour: nothing, with a
    note. Weekends and NYSE full-day holidays (New Year's, MLK, Presidents', Good Friday, Memorial, Juneteenth,
    Independence, Labor, Thanksgiving, Christmas, with the NYSE's observed-day rules) have no regular session:
    nothing, even though Globex trades; a holiday gets a note naming the day, a weekend none. Early-close days have
    an IB. Not detectable from bars: a minute that has a bar but lost some trades.
  - Part of **Levels** since 1.14.0 (Anthony): IBH and IBL are two of the Levels gear's toggles (its own entry and
    "IB" chip retired; its status notes still read "Initial balance not shown: ..."). A pane saved before keeps what
    it showed (`LivePrefs.migrateIb`).
- **Overnight high and low (ONH, ONL; chart 1.40.0, Sunday 11-01 build):** the high and low of the overnight session,
  from the session's 18:00 New York start (the evening before; Sunday 18:00 for a Monday) up to (not including) 9:30:00,
  named "ONH" and "ONL", live then locked exactly as the Initial Balance is: in the overnight color `#7FB2FF` (both
  lines), 70%, name at the right edge, outlined tag, drawn from the 18:00 bar to the right edge (not across the whole
  plot). While the overnight session runs, long dashes 12/5, moving with each new high or low; from 9:30:00 (by the
  clock, within half a second, trade or no trade) solid for the rest of the trading day, until the next 18:00 start,
  when the next overnight forms from its first trade. Engine: `overnightRange` and `onLines` (`sessionLevels` still
  reports `onh` / `onl`; the live page and the demo draw them through `onLines` instead of the full-width `levelLines`).
  - **Data rule:** the IB's: always the 1-minute bars (`D.m1`), whatever the view, so the values are the same on every
    timeframe, live or after a reload, and a page loaded mid-session has them from NinjaTrader's history. Bar time is
    the New York wall clock, so the DST Sundays open at 18:00 like any other. A bar across 18:00 or 9:30 is refused.
  - **Shown only when exact (no line, never a wrong one):** the history must reach back before the session's 18:00
    start; otherwise nothing is drawn and the status line says so ("Overnight high and low not shown: ...", after the
    IB's note when both show). Nothing either when ChartBridge reports the data connection down inside the window (its
    profile's drop), or locked with no trade in the window. Quiet overnight minutes with no trade are normal, so a
    missing minute is not taken as a hole. No Globex session that trading day (weekends, New Year's Day, Good Friday,
    Christmas): nothing, no note. NYSE-only holidays (Globex trades, as Thanksgiving) have their overnight, locked at 9:30;
    so does Good Friday 2026, CME's abbreviated session to 09:15 ET (`cmeShortSessions`, Anthony's ruling 2026-11-18).
- **Levels' lines, each its own toggle (1.14.0, Anthony):** the Levels gear lists PDH, PDL, Prior close, ONH, ONL,
  PD VAH, PD VAL, PD POC, IBH and IBL as a row of small toggles (`.ind-tog`, 24 px, 600 11px mono, styled as the chips: on = solid border on `--s3`,
  off = dashed in the quiet grey), all on
  by default, saved per chart. The prior day's value area reads **PD VAH** / **PD VAL**, and its point of control
  **PD POC** is drawn in the value-area gold with a dash-dot 8/3/2/3 (`PD_POC_DASH`, no other level uses it).
- **Volume profile (1.6.0; Anthony's ruling 2026-09-29):** the session's traded volume per price,
  1-tick rows, as horizontal bars from the right edge of the plot, in front of the grid and behind the volume bars,
  levels, VWAP and candles. The largest row (the POC) is 25% of the plot width (`VP_WIDTH`), the rest in proportion.
  Opaque fills (each editable in the profile's gear since 1.14.0, `--vp-row`, `--vp-value`): rows
  outside the value area `#19212C` (brighter in 1.14.0), the 70% value area a step stronger `#212C3B` (capped at 1.13.0's,
  Anthony: a bear candle over it keeps 1.99:1), the POC row in
  the value-level gold `#E0B45A`. On another ground the two row colors are mixed from the ground toward the ink
  (7.5% and 14%) and the POC moves until it reads at 3:1 on the value-area rows. Each row is its price span tall
  (price minus half a tick to plus half a tick) in whole device pixels, with a 1 px gap once rows are 4 px or taller;
  rows thinner than a pixel share it, the bar as long as the largest of them and the POC winning, so it always
  shows; the POC bar is at least 2 CSS px tall, centred on its row. Off by default on every pane; the Indicators menu adds it (Volume group), and its gear panel holds a Session (from 18:00 ET) or RTH (9:30:00 up to 16:00:00 ET, 13:00 on NYSE early-close days, none on
  weekends and NYSE holidays) choice. The last session's profile stays until the next session's first trade (1.6.1,
  Anthony's rulings 2026-09-30): the full session over weekends and NYSE holidays (on weekday evenings it moves at
  18:00 as before), RTH also through the weekday night until the next 9:30; for the ticks the page has (no more
  tick history is loaded for it); the IB keeps its own rule. Candles over the rows
  read lower than on the bare ground (default: bear 1.99:1 over the value area, 2.28:1 over the other
  rows since 1.14.0, 2.42 before); their floor there is open for Anthony.
  - **Developing POC, VAH and VAL (1.14.0):** toggles dPOC, dVAH, dVAL in the profile's gear, on by default. Solid
    lines across the plot at 85% (the prior day's levels are dashed): the POC 1.5 px in `vpPocText`, the value area's
    edges 1 px in the secondary text color, each named at the profile's left edge (600 10px Condensed, right aligned,
    2 px above its line). From the profile's per-version columns: never walked per frame or per tick. The legend adds "POC 26,150.50 · VA 26,101.50 to 26,289.50 (Fri)", the POC price
  in the gold and the session's day in the quiet grey.
- **Cumulative delta pane (1.7.0; Anthony's rulings 2026-09-30):** market buys minus market sells (contracts), each
  trade's side from ChartBridge 0.3.4 (the page never works one out), in a pane **below** the plot, on the plot's own
  bars (every bar type: seconds, minutes, hours, range), so it shares the x axis, scrolling, zoom and the crosshair (the
  pointer over either draws the bar's line through both, the time tag and the legend follow it). Candles of the running
  cumulative: open = the value at the bar's start (the previous bar's close in the session, 0 at 18:00 ET), high, low,
  close = its extremes and last value in the bar, in the candle colors (bull `#4B9CD3` when close >= open, bear
  `#6D28D9`), bodies and wicks as the price candles. The gear's **Show** option: Cumulative (default) or Bar delta, each
  bar's own buys minus sells as a bar from a zero line (bull color at or above zero). It starts at 0 again at 18:00 ET.
  Layout: the plot, a 4 px band (a 1 px `#18212C` line on each side), the pane, then the time axis; the pane starts at
  20% of the chart height (plot plus pane plus band) and the band is the divider: drag it, or Tab to it and use the
  arrow keys (2%), Page Up and Down (10%), Home and End; a 2 px `#B69CFF` line at 55% inside the 4 px band on hover,
  drag and focus. Its grab area is 10 px tall from the plot's bottom edge down (the band and the pane's top 6 px) and
  stops at the price axis, so it covers neither the price plot nor its axis. "Jump to live" sits 12 px above the pane
  while it is shown. Kept between 8% and 60%, and never under 48 px for the pane or 120 px for the plot. Inside the pane: the RTH shading, time
  grid and session dividers as in the plot, value grid lines in the grid color, the zero line in the divider color, a
  title at the top left on the legend ground ("CUMULATIVE DELTA" 600 10px Condensed caps in the axis text color, the
  value in 500 11px mono, then "since 10:04 ET (page opened)" in 500 10px Condensed when the session counts from later than 18:00: the first counted
  bar's exact start, HH:MM on the minute, else HH:MM:SS, and tenths when not on the second; ", missed 32 s" after it
  when the count missed a second or more of the session, a reconnect or a reload, 1.7.0 round 6);
  on its axis round values (400 11px mono, "+10,000", "-5,000", "0") and the newest bar's value in a tag in the candle
  color, the pointer's value in the crosshair tag. The value scale fits the candles in view (12% free at the top and
  bottom), eased like the price scale. Numbers with thousands separators and a sign. Bars with no delta (before the page
  has every trade, or with no trade) stay blank; a session that counts from later than 18:00 gets a dashed
  `#8392A5` line at its first counted bar. (A note from the page, drawn alone with the title in 500 12px Condensed,
  centered, was the page's "Delta needs ChartBridge 0.3.4 on this PC" until chart 1.21.0; the page sets none now.) Legend: "Delta +12,345" (bull color above zero, bear
  below), "Bar delta +123" in bar mode, "Delta since 18:37:16.6 +1,234" for a later start ("Delta since 18:37:16.6, missed 32 s +1,234" after a gap), and "· 37 unknown" (the unknown
  side volume of the session, dim) when there is any. On by default on the main pane, without a chip (pin it from the
  menu for one); its own Indicators entry "Cumulative delta" (chip DELTA, letter D) in the Volume group.
- **Chart signals (G1c; Anthony's rulings 2026-10-01).** Three, from the trades ChartBridge sides (an unknown side is
  left out), counted from the page's opening only (Anthony uses them strictly live), each in its gear and saved like the
  other indicator settings. Colors: Anthony's NinjaTrader cyan and yellow toned to the house palette (not `#00FFFF` and
  `#FFFF00`): `--sig-bull` `#38DCE8` and `--sig-bear` `#F3D84A`, each with a slightly brighter outline shade
  (`--sig-bull-line` `#9CF1F7`, `--sig-bear-line` `#FFEC8F`). The cyan is 11.8:1 on the ground and clearly apart from the
  Carolina bull candle (1.8:1 lighter and greener, an RGB distance of 70); the yellow is lemon beside the value-area gold. Set in the
  Absorption bars gear (an indicator preset keeps them; a preset saved before G1c takes the defaults). On another ground
  they move as candle bodies (2.5:1) and the outlines as lines (3:1), keeping their hue (Light: bodies `#2AA5AE` and `#AA9734`,
  outlines `#5E9194` and `#998E56`).
  - **Absorption bars** (Anthony's AbsorptionTradeCombo, Signals group, no chip and never counted toward the strip): a
    large trade (a single print, or same side prints at one price within the aggregation window added up, from the
    large-print floor), a volume spike (the bar's volume at least the multiplier times the average of the lookback bars
    before it) and a rejection close (close ratio in the top or bottom rejection zone) on one bar, the large trade's side
    matching (the latest large print in the bar gives the side). Painted at the close only: the whole candle in the signal
    color with a crisp 1 device pixel inner outline around the body in its brighter shade. While a bar forms with the three
    holding, a 1 px outline in the outline shade one pixel clear of its body; it goes when they stop holding, and the bar
    is painted at its close only if they hold then (Anthony; NinjaTrader paints mid-bar and never un-paints). No line, no
    label. Settings per instrument and chart type (Range 40, 1 minute, ...; the file's defaults for each: LookbackPeriod 20,
    VolumeMultiplier 1.8, RejectionZone 0.35, AggregationWindowMs 500), inside the file's ranges.
  - **Large-order bubbles** (Volume group, chip BB / B): same side prints within 100 ms of the first added up, from the
    floor, a circle centred on the trade price (volume weighted, on the tick) and its bar (1.14.0: a bar change closes a
    group, so a bubble is always placed on the bar its prints traded in). 1.14.0 (Anthony, from WORK:
    "bubble size must show the order size"): the area follows the size against the floor, radius = 4.8 px x sqrt(size /
    floor): 4.8 px at the floor, 6.8 at twice it, 9.6 at four times, 15.2 at ten times, 27 px at most (about 32 times);
    before, the fourth root put every print near the floor at the same small size. Zoomed in past the default 7 px spacing every radius grows with the square root of the spacing, at most 1.6
    times. Filled in the side's candle color as it reads on the ground (`upText` buys, `downText` sells) at 32%, a crisp
    1.25 px ring in the same color at 92% with a 1 px hairline of the ground just outside it, so it stays clear on a candle
    of its own color. Drawn over the candles but see-through (a range bar's body spans nearly the whole bar, so behind it a
    bubble would be hidden), the larger first. 1.14.0: no numbers on the chart; with the mouse over one (the topmost under
    the pointer, 3 px of slop, tested on mouse moves only) the legend's top line says "Bubble Buy 142 @ 31,120.25
    08:44:05.3" in 500 12px mono, in the side's text color (1.16.0: on a workspace chart, "Buy 142" in the corner readout,
    and the whole line in the Data Box). Floors RTH (09:30 to 16:15 ET) / overnight: NQ 50 / 25, ES 100 / 50, MNQ 100 / 50, MES 100 / 50, the same
    numbers as the workspace's Time and Sales (one key, `live-tape-floors-v1`), editable in the gear and in the
    workspace's Settings; Auto (per instrument) uses the session's top 1% of group sizes once 200 groups have traded.
  - **Divergence arrows** (Anthony's DeltaDivergenceSignal v1.0, the delta pane's gear: Show divergences, off by
    default, with SwingLookback 5, MinBarsBetweenSwings 3, MinDivergencePct 0.10): in the delta pane only, on the pane's
    own cumulative delta, at bar close. An 11 by 11 px arrow 4 px below a bullish swing's delta candle and above a bearish
    one: solid in the signal color once the swing is confirmed; hollow (a 1.25 px outline in the outline shade on the
    ground) from the close of the bar that beats the previous swing with the delta not following, gone if a later bar
    takes its high (low) first.
- **Studies (1.34.0; Anthony 2026-10-20: "add some more indicator options. Like EMA's SMA's - maybe RSI"):** on the bar
  closes of every bar type, continuous across sessions (no reset at 18:00), the forming bar included and moving with
  it; nothing drawn until there are enough bars. They never size the price scale (as the VWAP). The closed bars' values
  are kept and only the forming bar's worked out again on a tick; all again when the bars are replaced or an option
  changes. Drawn over the levels and under the VWAP and candles.
  - **EMA** and **SMA**: up to three lines each, 1.25 px at 90%, each its own length (a select in the gear: 5 to 200
    bars, Off for lines 2 and 3; EMA 9, 21 and Off, SMA 20, 50 and 200 by default) and color. The EMA starts at its
    length's bar from the simple average of the first closes, then prev + (close - prev) x 2 / (length + 1).
  - **Bollinger Bands**: the SMA of the closes (the basis, 1 px dashed 4 3), and the bands that many population
    standard deviations above and below it over the same closes (1 px at 85%), a 7% fill between them. Gear: Length
    20, 10, 14, 30, 50; Deviations 2, 1.5, 2.5, 3; Show Basis and Fill.
  - **RSI**: Wilder's (the first averages simple over the length, then (prev x (length - 1) + this) / length; 100 with
    no loss, 50 with no change at all), Length 14, 2, 5, 7, 9, 21, 28 and Levels 30/70, 20/80, 25/75, 40/60 in its gear.
    In the lower pane on a fixed 0 to 100 scale (8 px free above 100 and under 0): the levels dashed 4 3 at 85%, 50 in
    the divider color, the line 1.25 px; the title "RSI 14" with the value of the bar under the pointer (else the
    newest, one decimal) as the delta pane's; on its axis the levels and 50, the newest value in a tag in the RSI's
    color, the pointer's value in the crosshair tag.
  - **The lower pane** is the delta pane's, the RSI's, or both: one height (the delta pane's, saved as before) and one
    divider ("Lower pane" to a screen reader when the RSI is in it). With both, the delta on top and the RSI under it,
    the height split evenly with a 4 px band between them (a 1 px `#18212C` line on each side), each at least 48 px when
    the chart has the room.
- **VWAP:** 1.5 px line at 90% opacity, restarting each session. 1.14.0: off the price scale (it no longer sizes it), a
  marker at the plot's top or bottom right edge, 16 px tall, radius 3, on the legend ground: a small triangle pointing
  to it and "VWAP 25,512.25" in 500 10px mono, both in the VWAP color. Its gear's **Hours** (1.14.0, per chart):
  **Full session** from 18:00 ET (the default) or **RTH only** from 09:30 ET, from the 1-minute bars' typical prices,
  none drawn outside 09:30 to 16:00 ET (the legend "VWAP -").
- **Trades:** entry triangle pointing the trade's way, exit dot, dashed line and chip ("+8.75 pt") in
  the result color. Chips step down so they never overlap. The result is (pOut - pIn) * dir, or the trade's
  `pts` when given (1.32.2: a trade with adds drawn from its first entry to its last exit, its result the average).
- **Fills (1.3.1):** a triangle in the side color with its tip at the fill price (buy up, sell down),
  quantity beside it in 10 px mono (buys below the price, sells above). Fills on one bar, side and price
  merge into one mark with the summed quantity; labels on one bar that would overlap step away from the
  price by 10 px, keeping price order.
- **Orders (1.3.0):** a 1 px line across the plot in the side color (buy green, sell red): limits and
  targets solid, stops dashed 6/4. A label at the right end of the plot ("BUY LMT 2", bracket legs "SELL TGT
  2" / "SELL STP 2", the quantity still to fill) on the ground at 92% with a side-colored border (dashed for
  stops), plus a close x while order editing is on. Labels that would overlap step left (until 1.38.0; see below). The price-axis tag
  is filled in the side color for limits and outlined (dashed) for stops, and stacks with the level tags.
  An order moved and waiting for its answer draws at 55%. Labels draw above the last price line and live dot.
  **1.37.0 (Anthony 2026-10-22: "I still find the chips and the lines obstructing price, especially when price is moving and im
  trying to click and trail a stop"):** the line at **60%** (was 90%; 33% while a move waits), back to full while the mouse is
  on it (within 4 px), on its label or on its tag, or while it is dragged (then 1.5 px, as before). An order's label (SL, TP, an
  entry; compact or full; planned legs too) draws at **55%** of its strength where a candle (its high to low) is behind it, and
  at full strength while the mouse is within 24 px of it or it is dragged; a label over the empty room draws as before. Only how
  strongly they draw changes: every hit area, the drag and the clicks are the same boxes.
  **1.38.0 (Anthony 2026-10-22 at WORK: "when I am dragging the stop over the entry, it kicks out over the active candles"):**
  every order and position label stays right-aligned at the plot's right edge, in the gutter beside the price axis; a label never
  steps left onto the candles. Labels that would overlap stack up and down in the gutter instead, 20 px (the label's 18 and 2)
  at a time: the label of the order pressed or dragged is placed first, in the row it was drawn in at the press, moved only by the drag
  (compact on a host's chart while dragged), and after a drag that moved the order it stays first in the row it was released in
  until the next such drag, that order is gone or the mouse leaves the chart (the label under a still mouse never changes owner).
  1.39.1: the order label under the mouse (its body, its x, its add cells) is also kept first in the row it is drawn in, like a
  pressed one, until the mouse moves off it or leaves the chart, so an order arriving at the same price earlier in the list never
  takes that row (a hover alone moves no label; after an Escape the label goes back to its row before the press). Then the position's, then the orders' in their order, each at its line when free, else the nearest free row,
  first away from the label it meets (down when level with it). A label off its line gets a 1 px leader in its border color at
  its strength, from its right end along the 6 px gutter to its line. Each label's hit areas (its body, its x, its add cells) are
  its own boxes wherever it lands.
- **Compact labels (1.15.0, a host's charts: the workspace; Anthony from his two-monitor setup, images/67.webp):** the same
  colors, borders and dashes, the text 500 10px mono in a 14 px box with 4 px padding, right-aligned where the full label
  would end: "TGT 1", "STP 1" (a leg's side is its color), "BUY LMT 1", planned "SL -12t" / "TP +24t", the position "L1
  +4.50 +$90" (side letter and size, points, whole dollars). The full label (the 1.14.0 one) while the mouse is over it, and
  while it has "+SL" / "+TP" cells. The hit areas, the stacking and the x (its 18 px cell) are the full label's, so nothing
  that was clickable shrank.
- **A group's lines (1.33.0, Anthony 2026-10-19):** with a group on the order ticket, one line per level of the members' orders,
  drawn exactly as one account's (colors, borders, dashes, compact and full labels), its quantity the members' sum and its label
  followed by the group and how many accounts it covers: "STP 9 · Lucid ×4" ("SELL STP 9 · Lucid ×4" in full). Each account's
  order is in the line's tooltip. Dragging it moves every member's order to the price dropped at.
- **A group's close stops and targets merge (1.43.0, Anthony 2026-11-04):** on a group MARKET entry each account fills at its own
  price and ChartBridge places each account's bracket from that account's own fill, so the members' stops (and targets) can sit a
  tick apart. A group's stops, and separately its targets, of the same role, side and kind whose prices are within
  `GROUP_MERGE_TICKS` (2, `live/order-ticket.js`) of each other draw as ONE line, and so do one entry line's planned stops (or its
  planned targets). Entries still merge only at one price; a single account's lines never merge.
  - **The clustering rule** (`mergeLevels`): sort the prices from the end nearest the entry outward (a sell stop's highest first,
    a buy stop's lowest, a sell target's lowest, a buy target's highest; a planned line by its plan role and closing side). The
    first price opens a cluster; each next price joins it while it is at most 2 ticks from that cluster's FIRST price, else it
    opens the next cluster. No cluster spans more than 2 ticks, so a chain of 1 tick gaps never grows into one long line (ticks
    0, 1, 2, 3, 4 give two lines); 3 ticks apart stay two lines, as before.
  - **Its price: the most protective, the cluster's price nearest the entry** (for a stop, the highest under a long; for a target,
    the lowest over a long). That is the first member order the market reaches, so the line never shows more room than the
    tightest account has: when price touches the line, an account's order is filling, never before. A quantity-weighted price would
    sit between the members, past the tightest stop, and a member could be stopped out before price reached the line. The money is
    never understated either way, as the label's figures are each member's own (below).
  - **Its label:** the quantity is the members' sum, labelled as today ("STP 9 · Lucid ×4", "SELL STP 9 · Lucid ×4" in full).
    **Its ticks and dollars** are the sum of each member's own risk: each member's order at its own price, measured from its own
    account's position average (a planned line: from its own entry), times its own contracts; the dollars are that sum times the
    point value, and the ticks are that sum per contract (the contracts' weighted average of the members' own ticks, a half
    rounded away from zero, so a risk is never shown smaller). When every member filled at one price and the line covers the
    group's whole position, this is the figure 1.42 showed (from the group's average). While the line is dragged, or its moves wait for their answers, every member is at the line's price
    and the figures follow the drag live. The engine takes each member's order as `parts` on the line.
  - **Its tooltip:** when the members' prices differ it starts with the range and where the line sits ("Group Lucid: SELL STP
    25,406.50 to 25,406.75, the line at 25,406.75 (the nearest the entry)"), then each account's order with its own price, as
    before. One price: the tooltip as before.
  - **Its id is sticky** (the review of 69eebe1): each member order remembers the line it was last drawn in. After the walk, each
    cluster takes the id its lead (the member nearest the entry) had, if no cluster before it took it; else the id most of its
    members had, if free; else a new one ("G~stop~sell~stop~<ticks>", with ".<n>" after it when that id was given out before),
    so no two lines share an id, a line that went never hands its id on, and a line whose members did not change keeps its id. So
    a drag in progress survives the lead's stop filling, a neighbouring cluster's change and a late bracket arriving nearer the
    entry. While a group move waits for its answers, every member it covers stays in that line at the price asked for, until each
    is moved, refused or never sent (it is then drawn where it is) or gone, or 5 s have passed: no second line meanwhile. The ids
    are per window, so the same id can be another line in another window: a drag, x or +SL / +TP from a window other than the
    ticket's carries the member orders that window drew on the line, and the ticket's window acts on those only (the ones still
    working orders of the group on that instrument, of the line's role, side and kind, or its planned stop or target), never on
    its own line of that id; none left: nothing is sent and the ticket says why. In the ticket's own window, the id.
  - **Its actions:** dragging it moves EVERY member's order to the single price it is dropped at (one `change` per member, the
    ticket saying each member's result); its x cancels each member's order; a planned line's drag, x, +SL and +TP go to each
    member's entry. Order placement and ChartBridge are unchanged.
- **Planned stop and target (1.13.0, ChartBridge 0.3.8):** a resting entry's planned legs draw as its legs would (the
  leg's side color), but clearly planned: the line finely dashed 2/4 at 70% (40% while a move waits for its answer),
  the label "SL plan -12t" / "TP plan +24t" (ticks from the fill, from the line's live distance while dragged) with a
  dashed border, the price tag outlined. They hang off the entry: while the entry is dragged they move with it. While
  order editing is on, an entry missing one shows "+SL" / "+TP" cells in its label, before the x, in the label's type.
- **Position (1.3.0):** a 1.5 px `#F2F6FA` line at 60% at the average price (1.37.0: **1 px**, full strength and 1.5 px while the
  mouse is on it, its label or its tag), a label "LONG 2  +3.50 pt
  +$14.00" (side word in the side color, P&L in the result color; points per contract, dollars for the
  position) and an outlined tag on the price axis.
- **Last price:** dotted line in the forming bar's color; filled tag with price and countdown to bar
  close. Each tick flashes the tag white (38%, fading over about 160 ms) and pulses a ring from the
  live dot (500 ms).
- **Crosshair:** dashed 4/4, snaps to the bar center, with price and date/time tags.
- **Zone (1.15.0, Anthony):** a box between two prices (on the tick) and two times: the drawing color at 10% (16% while
  selected or being drawn) with a crisp 1 device pixel edge at 85%, above the grid and the profile, behind the volume bars,
  levels and candles; its four corners get the drawings' handles when selected. A corner resizes it, an edge moves it (the
  inside only once it is selected, so a pan over a big zone stays a pan); Delete removes it; saved with the chart's drawings.
- **Profile, the move profile (the reset build, item 13c; Anthony 2026-12-08, the mockup approved):** a drag across a move
  (or a click at each end) picks whole bars; only the time span counts, every price inside it does. Drawn on that chart only:
  the volume at each price as a histogram from the span's left edge, the POC row `MOVE_WIDTH` (45%) of the span's width, one
  row a tick (rows under a pixel share it as in the volume profile, `profileRects`), behind the candles: the POC row bright
  gold `#E2C687` at 85%, the value area rows gold `#C9A55C` at 55%, the rest grey `#6B665C` at 50%. Over the candles: the
  POC a solid 1.5 px `#E2C687` line across the span; the 70% value area's high and low 1 px `#C9A55C` lines dashed 5/4 at
  90%; tags "POC 25,251.75", "VAH ...", "VAL ..." (mono 500 10px) at the span's right edge on a 15 px dark pill (`#111114`
  at 92%, the POC's border and text gold, the others a `#3C321E` border and `#ECE9E2` text), pushed apart where they meet.
  The tag box above the span (under its low where the plot has no room above; at the left of the span): `#111114` at 95%,
  radius 6, a `#3C321E` border and a gold hairline along its top, "MOVE PROFILE" (Plex Sans Condensed 600 11px, `#E2C687`),
  then in mono 500 10.5px the span's times in New York ("Tue 8 Dec 09:30 to 11:45 ET", `#A6A196`), "Move 80.00 pts, high
  ..., low ...", "POC ...   VA ... to ...", "87,196 contracts" with EXACT (`#E2C687`) or ESTIMATED (`#E8B85C`) at its right,
  and an x at the top right (`#A6A196`, gold under the mouse) that clears it. Value area: from the POC, the larger of the two
  neighbouring rows a row a step, a tie up, to 70% of the volume (`util.moveProfile`). One at a time; Escape, its x or a new
  one clears it; never a drawing, never saved, never on another chart, gone on reload. ESTIMATED: the 1 minute bars, each
  minute's volume spread evenly over its high to low in ticks (`util.moveRows`); EXACT only from the page's answer for the
  whole span (`setMoveSource`'s `exact`).
  1.69.0 (Anthony 2026-12-10: "the ability to click and drag expand shrink and move it"; what changes: "Its measured
  span"; the colours stay as they are): an edge (6 px either side, from the move's high to its low) drags to widen or
  narrow the span, the histogram or the tag box drags to slide it, in whole bars, never past the other edge (one bar at
  least) nor the first or last bar; while dragging, the new span is drawn ESTIMATED; on release it is measured again and
  EXACT asked for again. Under the mouse only (so the look is unchanged otherwise): both edges as 1 px lines from the
  high to the low, `#C9A55C` at 60% (the one held or hovered `#E2C687` at 95%), each with a 6 by 18 px grip at its middle
  (`#111114` with a gold border); the cursor is `ew-resize` on an edge and `move` on the body. A press anywhere else on
  the span still pans; Shift and Ctrl never grab it (they place orders); a cancelled drag leaves it as it was.
- **Day labels (1.15.0, a host's charts):** a session's day label closer than 70 px to the last one drawn keeps its divider
  and leaves out its text (4h and 1h bars no longer print days over each other).

## Motion (the feel Anthony approved)

| Motion | Time constant |
|---|---|
| Wheel zoom, eased, anchored under the pointer | 75 ms |
| Price axis re-fitting as the view changes | 120 ms |
| Forming candle growing toward each tick (close, high, low) | 55 ms |
| Scroll by one bar when a new bar opens while following | 110 ms |
| Throw after a drag (friction) | 325 ms |

- Dragging pans 1:1 with no smoothing. Letting go while moving throws the chart (pointer moved in the
  last 60 ms, faster than 0.2 px/ms).
- Frames draw only when something changes. Target 60 fps and under 1 ms a frame.
- `prefers-reduced-motion`: no easing, no throw, no pulse.

## Interaction

- **Settings and hotkeys (1.11.0, Anthony).** A `Settings` `.btn` with a caret after Colors, on the trading page only,
  opening a 400 px panel in the Indicators panel's style (`#0B1016`, a `#2A3645` border, radius 12, the same shadow;
  right-aligned under the button, left-aligned when that would leave the screen): the title "Settings" (600 13px), a
  "HOTKEYS" caption (caps mono 10px), and a row per action (Buy MKT, Sell MKT, B/E, Close, Flatten all): the name
  (13px), a 150 px read-only key box (mono 600 12px on the ground, a `#B69CFF` border while it takes keys, "None" when
  empty) and a Clear `.btn`; under a row a one-line note (11px: "Saved." in grey, a refusal in amber, blocked storage
  in red). A grey 11px foot says what the keys do. After a pick in an order bar select or the t / pt toggle, and on Enter in a
  bracket box, the focus leaves the control so the hotkeys work at once. Flatten (button and hotkeys) works with Armed
  off, so it does not dim while disarmed (Buy, Sell, B/E and Cancel all still do). Escape (outside a key box) or a click outside closes it. No new
  colors; the order bar does not change.
- **The single chart page's cleanup (1.14.0, Anthony: "the 1m format with everything on one line"; the page is gone since 1.22.0).** One toolbar line
  at 1366, 1920 and 2560 px: the instruments, Bars and the range size, Indicators and its chips (the workspace's 2-letter
  chips, VO VW LV FL, 30 px tall; up to ten pinned, those that do not fit behind a **+N** chip that opens a small
  list of them), a **⋯** `.btn` opening a small menu (Trend line, Price line,
  Clear drawings, Reset view; 500 13px, the accent tint on hover and while a tool is on), Colors, Settings. Settings
  gain a "CHART" section above the hotkeys: Glide, Range style, Grid lines (Off / On), Room right (None, 40, 80, 160 px), ATR period (a 64 px number box, 2 to 100, 14 by default; review D2),
  each a 32 px row of its name (13px) and the toolbar's control;
  then Change PIN and the versions (400 11px mono, the
  quiet grey). A host's chart with its own toolbar keeps the 1.13.0 toolbar.
- Drag to pan and throw. Wheel or pinch zooms at the pointer; a sideways trackpad swipe pans.
- While following the live edge, zoom keeps the live edge in place. Panning away shows "Jump to live": since 1.14.0 a
  small icon (24 x 22 px, radius 6, `#B69CFF` on `#1A1230` with a `#3B2A6B` border (1.39.0: `#E2C687` on `#17140E`, `#3C321E`), a play-to-end glyph, tooltip "Jump
  to live (End)") at the top of the price scale, moved down only to stay clear of the tags there; the axis prices under
  it are not drawn. End or the icon returns.
- **Price scale lock (1.14.0, review D2):** a 24 x 20 px padlock centred in the corner under the price axis (beside the
  time axis; nothing else is drawn there): unlocked, an open padlock in the quiet grey `#7F8C9C`, the text color and a
  `#2A3645` border on hover; locked, a closed padlock in `#B69CFF` on `#1A1230` with a `#3B2A6B` border (1.39.0: the same gold). Saved per chart.
- **Fit stop and target (1.42.0, Anthony 2026-11-02):** a 24 x 20 px toggle left of the padlock, 4 px between, the two
  centred together in that corner (the padlock alone, with the toggle off by option, stays centred as before); the padlock's
  look exactly: on (the default), a top and a bottom line with an arrow out to each, in the quiet grey, the text color and a
  border on hover; off, the arrows folded in, in the padlock's locked gold (`#E2C687` on `#17140E`, `#3C321E` border), as the
  state that holds the view. Tooltip "Fit stop and target: on. The price scale zooms out to keep working orders, stops and
  targets in view (click to turn off)" / "Fit stop and target: off. The view never moves for an order; a line off the chart
  shows as a marker at the top or bottom edge (click to turn on)". Saved per chart as the padlock is (`live-fit-orders-v1`,
  only the charts switched off), so a layout saved before it fits as it always did.
- Drag the price axis to stretch price (auto-fit off; chart drag then pans price too). 1.14.0: while following live, a
  new trade that takes the forming bar within 12 px of the header or the bottom brings the auto-fit back (eased), and
  so does going back to live. Double-click
  the price axis or press A for auto-fit. Drag the time axis to zoom. Double-click the chart to reset.
- Keys: left/right pan with a glide, + and - zoom, End live, A auto-fit. The chart is focusable.
- Orders (only while order editing is on, which the live page ties to Armed): drag an order's label or
  price tag to move it, snapped to the tick, with its tag following; Escape during the drag puts it back, and
  so does letting go anywhere but inside the plot at a price on screen (nothing is sent);
  the x cancels. Order labels take the pointer before drawings (not while a drawing tool is active).
  Shift+click without moving places an order at the snapped price (the page picks side and kind); hold
  Shift to see a dotted preview line and label. A plain click, a drag or a Shift+drag never places one.
  Live page (1.10.0): the mouse button picks the side, so the order bar has no Buy / Sell toggle. Shift + left click
  buys; Shift + right click and Ctrl + left click sell (the page handles those two, while Armed, with no drawing tool,
  never on an order's label or tag; such a press does not pan or pick a drawing). Ctrl and Shift together send nothing.
  The preview shows the buy and names the sell ("click · right click: SELL STP"). No browser menu over the plot.
- Switching timeframe keeps bar spacing and the live edge (or the time at the right edge).
- **The drawing ring (1.15.0, the workspace, Anthony):** a middle-click (no modifier) on a chart's plot opens four 32 px round
  tools 40 px around the pointer, on the menus' ground and border (`#0F141C`, `#3B2A6B`, the accent tint and `#7B5CFF` border
  on hover): Trend line (top), Price line (right), Clear this chart (bottom), Zone (left), and a 6 px accent dot at the
  centre. The reset build, item 13c: Profile (the move profile) in the top left corner of the ring, clear of Trend line and
  Zone. Moved in to stay inside the plot; fixed, never scrolling. A tool arms on that chart, draws one drawing and goes
  off; Escape takes back the ring, an armed tool or a drawing half made; a click outside closes it; the focus goes back to
  the page. The middle button never places, moves or cancels an order, and its press is kept from the browser over the
  charts (no auto-scroll). While a tool is armed a Shift or Ctrl click is an order click as with none. The small menu (⋯)
  keeps Reset view and says "Drawing tools: middle-click the chart".
- Live page, **Indicators menu "E2"** (1.6.0, as Anthony approved it in the design canvas): one per chart pane, a
  `.btn` showing shown/on-this-chart ("4/5"), opening a 460 px panel (never wider than the pane) on `#0B1016` with a
  `#2A3645` border, radius 12, the Colors panel's shadow, padding 8:
  - Title "Indicators" (600 13px) and "4 shown, 1 hidden" (mono 11px `#8392A5`); a search box (34 px, `#0F151D`, a
    `#3B2A6B` border) with a "/" key cap, focused on open. It matches names and short names (vwap; ib ibh ibl; pdh pdl
    onh onl levels; vol volume; fills); Enter adds or shows the first match, never hides it. Groups folded and the
    search empty on every open.
  - "Recent": the last 5 used (mono 11px outlined buttons); a click adds, shows or hides.
  - "On this chart" (caps mono 10px): every indicator on the pane, a row each (36 px): a switch (32 by 18; on: the
    accent tint with a `#B69CFF` knob) that shows or hides and keeps everything, the swatch (12 by 3, grey when hidden),
    the name (13px), a pin (star, filled `#B69CFF` when pinned) for the chip strip, a gear opening the one settings panel
    open at a time (`#0F151D`, what the indicator does, read only, and its real options: the Volume profile's Hours,
    Session or RTH, and the Cumulative delta's Show, Cumulative or Bar delta, in the toolbar's segmented style at 11 px), and an x that takes it off the chart. Pins only on
    these rows; group rows have the + and the gear.
  - The groups, folded, one open at a time: Price (VWAP, Levels, EMA, SMA, Bollinger Bands), Volume (Volume bars, Volume
    profile, Cumulative delta, Large-order bubbles), Momentum (RSI, 1.34.0), Trades (Fills), Signals (Absorption bars,
    G1c); a dashed + adds one.
    Then "Coming: time and sales".
  - "Hide all (n)", which becomes "Restore" and brings back the same mix (not everything). Fills are included.
  - **The live trade always stays** (Anthony): hiding Fills (switch, chip or Hide all) hides past fills and trade
    marks, never the open trade: its entry fills stay marked, and the position line and label, working orders and
    stop and target lines are not indicators at all.
  - Keys: "/" opens the menu of this chart when the focus is inside it, or with nothing focused, of the chart under
    the mouse (not while typing in a box, not while anything outside the chart has the focus, not with Ctrl, Alt or
    Cmd; no other key of the chart or the order bar uses it); arrows move through the menu; Escape or a click outside
    closes it and Escape puts the focus back where it was.
  - The panel opens below the order bar when there is one (the Armed switch, the account and the position readout
    stay in view) and its list scrolls inside when the space is short. 1.14.0 (no scrolling, ever): placed where it
    fits whole (below the order bar, else below its button, else as high as it must), and an open gear's settings sit in
    a 300 px column beside the list (its title the indicator's name, 600 13px), so it grows sideways; only a menu taller
    than the window scrolls its list. 1.39.1: in the workspace the menu and the gear's card stay between the top bar and
    the window's foot (placed again when the window is resized); a card taller than that room scrolls inside itself; where
    the menu and the card do not fit side by side (a 400 px window) the card sits in the list under its row, as on a
    host's chart, scrolled into sight.
  - **Chip strip** next to the button: pinned indicators only, at most 10 since 1.14.0 (6 before; Anthony): an added
    indicator gets a chip while there is room; pinning onto a full strip is refused with a note in the menu. Since
    1.14.0 (Anthony) a click opens the indicator's settings in a popover dropped 6 px below the chip (flipped up or left
    near an edge, fixed, never scrolling): the gear's card as in the menu (300 px, padding 12, radius 12, the menu's
    ground, border and shadow) with a header line of the on/off switch, the name (600 13px) and On / Off (500 11px mono,
    quiet). Off hides the indicator and keeps the chip (dashed); unpinning stays in the menu. A click outside, Escape or
    the chip again closes it and the focus leaves it, so the hotkeys work at once (the workspace's KEYS reads OFF while
    it is open). A chip behind "+N" opens it from "+N". A chip
    is 30 px tall, mono 600 11px: shown = `#141C26` with a solid `#2A3645` border and its color line; hidden = no fill,
    a dashed border, grey text and a grey line. The strip always keeps room for six one-letter chips, and shows the
    names only when that adds no toolbar line; otherwise each chip is one letter (V W L I D F) over its line. So it never
    wraps and pinning or unpinning never moves the order bar or the chart.
  - Saved per pane (`live-indicators-v2`). The main pane starts with the five on, shown and pinned (chips V W L I F),
    and the cumulative delta on and shown without a chip (1.7.0; a pane saved by 1.4 to 1.5.3 keeps its choices: the
    ones that were off stay on its chart, hidden; a main pane saved before 1.7.0 gets the delta on with no chip, hidden
    with the rest and in the Restore mix when it was saved after Hide all); a new pane starts with none on (Anthony,
    2026-09-29).
- **Account** (1.6.0, Anthony: one picker for both). On a trading page the order bar's Account picker (600 13px
  mono in the head text color, 34 px tall, at least 150 px wide) is the only account control: orders go to it and the
  chart marks its fills only. With trading off it still works (the fills follow it; no order can be sent). With no
  order bar (a mounted chart) a compact picker (600 12px mono) sits in the toolbar after the
  instruments. No "All accounts"; no colors per account. Saved in `live-account-v1` (the 1.5 fills choice is read once).
- PIN pad (live page, 1.5.2, ChartBridge 0.3.2; `live/pin.css`): a centered card on `#0B1016` with a `#2A3645`
  border, radius 12 and the Colors panel's shadow, over the `#080B10` ground (at 90% with a light blur over the
  chart for Change PIN). The logo and wordmark as in the toolbar, a 600 18px title, four 14 px dots (filled
  `#B69CFF`), a 3 by 4 pad of 56 px keys (500 20px IBM Plex Mono digits; Clear in 600 11px Condensed caps;
  a delete icon). A refused PIN reads in the warn amber `#E0B45A` with a 300 ms shake (none with reduced motion).
  Keyboard: digits, Backspace, Delete clears, Escape clears (or closes Change PIN).
- Range bars (live page, 1.4.0) are built like NinjaTrader's by default: every finished bar is exactly the range,
  the next opens one tick on, and a jump is filled with phantom bars (no volume). "Traded prices only" keeps the
  older way. See `docs/RANGE_BARS.md`.
  The select that picks between them has a visible **Range style** label (the toolbar's `.glabel` style, like
  "Bars"), 1.5.1.
- The legend's source line names both versions: "NinjaTrader via ChartBridge 0.3.4 · chart 1.7.0" (1.5.1).

## The workspace (1.12.0)

- **Top bar**, 40 px: the wordmark (IMPERIUM above AUREUS since 1.44.0, "The brand" above; TRADING SCREEN before), the connection, the New York clock, one status line for the window (worst feed
  and local delay, frame rate), notes, then on the right **KEYS ON / KEYS OFF** (mono 11 px in a 1 px box: ON in the
  buy green, OFF muted), **Flatten all** (the sell red on its dark ground, semibold; dimmed only while not connected or
  not signed in, never for Armed), Colors, Layout, + Add panel, Settings. 1.14.0: the connection's tooltip says
  "chart 1.14.0 · ChartBridge 0.3.8", as does the foot of Settings.
- **No scrolling, ever (1.14.0, Anthony).** Colors in two columns (560 px: the colors, then the preset groups), Settings
  in two columns (800 px: the charts and hotkeys, then large prints, the PIN, the layout and the versions); popovers
  open under their button when they fit, else moved up until they do. Time and Sales rows are the only scroll.
- **Resize from any edge or corner (1.14.0, Anthony):** 7 px bands on the edges (3 px of them in the gap) and 14 px
  corners; nothing shows until the pointer is on one, then a 2 px accent `#7B5CFF` line on that edge (an L at a corner);
  the bottom right corner keeps its grip lines. Snapped to whole cells; an overlap is refused. Moving stays on the header.
- **Time and Sales (1.14.0, NinjaTrader style):** each row's price and size in its category's color (ChartBridge 0.3.8's
  `q`, the `--tape-*` tokens above; set in the tape's gear, Default colors), by side when there is no `q` (buy `#3DDC97`,
  sell `#FF5C7A`, unknown in the text color). A big trade (the bubbles' floors, one setting): 700, its color mixed 30%
  toward white, on its color at 24% over the panel, with a 3 px bar of it at the left edge; its time in the secondary text.
- **Under the top bar**, only while there is one: ChartBridge's order errors (sell red border and ground) and what was
  not sent (warn amber), each with Dismiss.
- **Chart panels**: the slim 28 px header, the compact chart. A chart live for orders (the ticket's instrument while
  Armed) has a purple outline on its stage, the workspace accent `#7B5CFF` (Anthony), with a soft static glow (a
  1 px ring and an 8 px shadow at 45%); no new color, no animation. 1.13.0: the Armed switch and the ticket's outline
  are deep red (the house crimson, Anthony); the chart borders stay purple with the glow (`--armed-ring`).
- **Short header (1.14.0, Anthony):** a chart panel under 700 px wide or 400 px tall shows its header text as one quiet
  line (17 px: the name, bars, last price and change, the indicators' values); the bar's open, high, low, volume, the
  readouts and a hovered bubble come on a second line only while the crosshair is over the chart (the price scale does
  not move for it). A bigger panel shows the full header.
- **Header text toggle (1.14.0; gone from the workspace in 1.16.0 and with the single chart page in 1.22.0):** **Aa**
  (`.lg-tog`, the header's 22 px button style, pressed = on) next to Indicators. Off: no header text at all, not even on hover, nor the hovered
  bubble's; the price scale takes the room back with the 120 ms re-fit. Saved per chart (`live-legend-v1`).
- **The NO STOP question (1.13.0)** takes no room and is never modal, so nothing resizes or scrolls: in the workspace a strip over the top bar from the left up to KEYS, one line, the text cut short with
  the whole of it in the tooltip (the `.ws-alert` shape). Cancel then Send, Send in the loss red; Cancel has the
  focus. It covers no order control (the order bar, KEYS, Flatten all, the ticket). The protection line's gap ("NO STOP on 1") is
  the loss red of the NO STOP tag.
- **The order ticket**: the order bar's own controls and colors (live.css) in a column, 6 px gaps, 28 px controls:
  instrument and account; Armed (the crimson switch, the ticket outlined in `--crimson-word` while Armed, 1.13.0); Qty with "max N" and the
  bracket preset; Bracket, stop, target and t / pt; Buy MKT and Sell MKT, half each; B/E, Flatten, Cut half, Cancel all
  and Merge in a grid of three (release 1); then the position and P&L, the stop and target cover, the last fill (buy green, sell red), "Also open"
  lines in warn amber each with its Close, the account note, the Cancel all line and the notes line (11 px; warn and
  loss colors). A ticket panel under 400 px tall (the default 2 x 3 at 1366x768) is compact, 4 px gaps and 24 px controls,
  so the managed line and its bar trail warning stay inside it (1.42); it follows the panel's size, never the ticket's
  content, so nothing moves when a trade opens. It fits a 2 x 3 panel at 1366x768 without scrolling; a shorter panel
  scrolls inside. The placeholder
  in another window says "Ticket is in the other window" with Move the ticket here; with no ticket anywhere "No window
  has the ticket" with Use the ticket here.

- **4h, 1D and 1W (1.15.0, ChartBridge 0.3.7):** NinjaTrader's own bars (`htf`, the forming one by `htfBar` and the live
  trades' close, high and low), on their own row of the bars picker ("Needs ChartBridge 0.3.7 or newer", dashed, with an
  older one). No RTH shading or delta pane on them; VWAP (the session's, from the 1-minute bars) and levels on 4h; on 1D and
  1W no VWAP, levels or profile, and the chart's note says so. Daily labels as for daily bars.
- **History (1.15.0):** a 1 hour chart loads 30 days of 1-minute history, a 15 minute chart 10, the rest 5.
- **Account panel (1.15.0; removed in release 1):** the old Account panel (today's figures, Positions with Close, Orders
  with x, Fills on the ticket's account) is gone; it had not been offered since 1.34.0, and a saved layout that still holds
  one opens without it, quietly. The Account page has its figures.
- **Quote board (1.15.0):** NQ and ES (1.16.0, Anthony 2026-10-05: the MNQ and MES rows went; display only): last, change and % from the prior settlement (buy green or sell red; blank
  without one), the session's high and low, in the same rows; under 400 px the change and %, and the high and low,
  stack; a 2 x 1 board shows the last, change and % (at 1366 px the last and %), the rest in the row's tooltip. 1.61.1: the
  wide rows give the prices more room than the change and % (9, 9, 7, 9, 9), and a board under 240 px narrows the name
  column and the gaps, so NQ's and ES's figures fit from 200 px; a change from an earlier settlement than the prior
  session's (that session has none, as Thanksgiving) says so in a small grey line under its row, "vs 11-25 settle".
- **Trade tags (1.34.0, Anthony 2026-10-21):** a placeable panel (+ Add panel) following the order ticket's account and
  instrument. One line says which trade it tags ("Next trade · MNQ · flat", "Open trade · LONG 2 MNQ since 10:31:05", "Last trade
  · closed ..."), with a Next trade / Last trade switch while flat; then four rows of 22 px pill chips (Setup, Grade, Context,
  Trigger), a muted uppercase label at the left of each (1.35.0: then the Note box). A set chip is the purple tint with the accent border and its phase in
  small mono capitals (PRE, OPEN, AFTER); the others are the field color. Green and red only for the side word (LONG, SHORT). A
  one-line note at the foot (amber when The Desk is not reachable). Clicks only, no hotkeys.
- **The Trade tags note and the lost line (1.35.0, Anthony 2026-10-21):** under the chips a one-line Note box (the label at the
  left like the rows', a 22 px field-colored box, the accent border while it has the focus, at most 200 characters); Enter or
  leaving the box saves it. A loss of records shows as one amber line at the top of the panel (under the trade line) saying
  when and why, with a small Seen button; it goes once seen.
- **Legion, its own page (plan step 3.2):** the chart page's top bar keeps Chart, the Bot button and a small **Legion** link
  between them (the top bar's button look, `ws-legionlink`, shown with a v3 ChartBridge); it opens `legion.html` in its own window
  (named `legion`), and Legion's **Charts** opens the chart page in the window named `chart`. The chart page has no Legion,
  Colosseum, Praetorian or Agent tab any more, and a chart's ⋯ has no League trades switch; an old `?tab=` address forwards to
  Legion (`?tab=praetorian` opens the Bot tab here when the Bot was the side used last). Legion's look (`live/legion.css`, the
  Legion mockup version 8 on the house style V2 tokens): the ground `#07070a` with a faint gold grid and a gold halo at the top,
  gold trim (`--ws-gold`) with bronze `#B07A3C` beside it (the Roman numerals and the IMPERIUM suite word), 12 px cut corners on
  its cards, the wordmark LEGION in the title font (Cinzel) in the hot gold, the five tabs in 600 13 px Chakra Petch capitals
  with their numerals (I Castra, II Cohorts, III Colosseum, IV Ludus, V Go live), the selected one in gold with a gold underline.
  The sticky header holds the clock, ChartBridge's state pill, Charts and **Stop all automation** (the chart page's sell tone on
  its ground, the one stop button), on every tab. Its question floats under the header beside the button; Stop all's answer
  line, the panels' note line and ChartBridge's alert line float over the bottom of the window (the page keeps that much room
  below its last line), so nothing under the pointer ever moves. No confirm is ever under those lines (the R12 delta review of
  plan step 3.3): on Cohorts the lanes' head (Armed, Kill all and their questions) comes first, above the cohort model and the
  Drone sky (Anthony 2026-11-19: "Yes, Kill all at the top"), scrolls with the page, and stacks above the lines. The lines are
  never hidden (Stop all's answer and ChartBridge's errors stay in sight and announced): they take the lowest band of the window
  clear of the lanes' head and of every question open in the page (a Copilot proposal, "Trade a LIVE account", "Flatten and turn
  him off"), and scroll inside it. Stacking, low to high: the lines, the lanes' head, the header, Stop all's question. The Kill
  all question says Yes and Cancel are in the row above, where Kill all was; on a 320 px phone their words take two lines. Praetorian's side shows the Agent desk on one screen: Legion's
  chrome goes compact (the Cohorts sides move into the header) while it is shown. The moved views keep their own drawing.
- **The League tab (1.35.0, Anthony 2026-10-21; from plan step 3.2 Legion's Colosseum, its third tab):** on the chart page it
  was the top bar's League button, right after the Agent tab, opening the league view in place of the grid. A head line: "Shadow league", "SHADOW: no orders" (11 px mono capitals in a dashed
  purple box), the legend strip (each seat's letter in an 18 px ring of its color, then its name: H Haiku amber `#FFC266`, S
  Sonnet cyan `#5DE0F0`, O Opus violet `#B69CFF`), and on the right the date, the time and "day closed, recording to 17:00"
  after the close. Then one MNQ chart (the chart as everywhere) and a 420 px column: each seat's day (a 3 px left edge in its
  color), the API spend against the caps, the week and month table, the decision log (a refusal in amber). The seat colors are
  used only for the league's letters, legend and marks; no green or red in the view.
- **A past day in the League view (1.41.0, Anthony's task "League view opens a given past day"):** Legion's address
  `legion.html?tab=colosseum&day=YYYY-MM-DD` (The Desk's Agent Stats day rows link to the chart page's old
  `?tab=league&day=`, which forwards there) opens the view on that session date, read only.
  After the legend: "Past day YYYY-MM-DD · read only" in the same dashed tint box as SHADOW (11 px mono), then a "Back to
  today" button (the top bar's button look). The chart head says whether the chart's history (its 5 days) holds the day ("...
  is in the chart's history: drag the chart back to it.", or that the history starts after it); the chart itself opens at
  its live edge as always. Each seat's line says the live status is not kept per day; the spend line says the same; the table
  head reads "Seat (as of now)". A day with no paper trade and no decision says, in the amber problem line, "No league record
  for YYYY-MM-DD: no paper trade and no decision. Not enough data to show that day." A day that is not a date, not a calendar
  date, or after the league's current session date (New York, from 17:00 the next date, a weekend Monday) is said in that line
  and the live day shows; the current session's own date is the live view. A session the chart's history spans but holds no
  bar of says "The chart holds no bar of the YYYY-MM-DD session: no marks drawn for it."
- **The league's marks (1.35.0):** on an overlay canvas over the chart, drawn after each frame the chart draws (the chart's
  own canvas and look untouched): a hollow circle at a paper fill and a hollow diamond at its exit, 8 px, 1.5 px stroke in the
  seat's color with its letter inside (600 10 px mono); the stop as a dashed line (4 3) and the target as a dotted line (1 3) at
  50 % from the fill to the exit (to the right edge while open). Faint (a chart's ⋯ "League trades (faint)", off by default,
  NQ and MNQ only): 6 px marks, 8 px letters, the marks at 55 % and the lines at 30 %. Plan step 3.2: the chart page reads no
  league any more, so the faint switch is gone with its read.
- **The Bot as a panel (1.35.0, Anthony 2026-10-21; removed in 1.36.0, merged into the Agents strip as its bot card; from 1.36.0 the Bot button stays in the top bar on every layout):** "Bot" in + Add panel, at most one a layout: a 28 px header with the
  name, then the very Bot button the top bar had and one muted line. While a view is open (Bot, Agent, League), or while the
  button carries its red alert, it sits in the top bar where the Bot tab was, with or without a Bot panel. With no room on the grid, the menu item opens the Bot view itself and says so. The Bot view
  is unchanged, and so was the Agent tab, in the top bar where it was (plan step 3.2: it is Praetorian on Legion now).
- **The Agents panel, a view into Legion (1.69.0, Anthony 2026-12-09 item 11 and 2026-12-10, "plain cards", not the drone
  sky; replaces the Drone sky and the strip below, which are no longer mounted):** the same panel (+ Add panel "Agents", one a
  layout, the 28 px header "Agents" and "read only, from Legion" in muted mono). On the ground color `--ws-bg`: the total line (6
  px 10 px, a 1 px bottom line, a gold wash from the left at 8%): "TODAY" (500 10 px uppercase, muted), the day's P&L (600 15 px
  mono, green up, red down), the counts (11 px mono, `--ws-text2`, a muted middle dot between), each PC's feed age in a 1 px
  pill (11 px mono, muted; a quiet PC in `--ws-warn`), then at the right "Open Legion", a link styled as a small gold-trim button
  (600 11.5 px, `--ws-gold-text`, a 1 px `--ws-gold-border`, 6 px corners). A plain-words box under it when needed (Legion not set,
  the server not reachable: amber on `--ws-warn-ground`; waiting: muted). Then the cards in a grid (at least 250 px each, 8 px
  apart, the body scrolling down, never sideways): the panel color, a 1 px line, a 2 px left edge in the second line color, 6 px
  corners; the name (600 13 px) and the mode chip (600 10.5 px mono capitals: AUTO filled with the gold fill and `--ws-on-gold`
  ink, COPILOT gold outline, SHADOW a dashed outline, OFF muted on the row color); the PC and lane (11 px muted); each account:
  its chip (11 px mono in a 1 px gold-border pill, SIM in 9.5 px muted capitals) with its day at the right, its positions under
  it ("Long" or "Short" 600 in green or red, then size, root and "@ average", 11 px mono), or "Flat" muted; then a 1 px line and
  "DAY" with the card's day (600 13 px mono). Notes in 11 px (amber for a quiet PC, a runner not connected or a stand down;
  muted for a day not known). A quiet PC's card at 55% opacity; the last answer while the server is not reachable at 60%. Green
  and red only for the side and P&L. No motion.
- **The Agents strip (1.36.0, Anthony 2026-10-22):** a placeable panel (+ Add panel, one a layout), a 28 px header ("Agents",
  "read only" in muted mono), then one row of cards 240 to 360 px wide (the row scrolls sideways when they no longer fit). A card:
  the panel color, a 1 px line, 6 px corners and a 3 px left edge in the seat's color (a live agent's in the second line color);
  its letter in a 20 px ring; the name in 600 13 px; the mode in 600 14 px mono capitals, SHADOW or LIVE only (SHADOW in a
  dashed purple box, LIVE filled with the accent `#7B5CFF`, its account kind under it in 11 px muted text); the one-word state as an amber chip; then Now, Today, Spend and Thoughts rows
  with a muted 10 px uppercase label at the left (as Trade tags; the Thoughts label above its lines, which take the card's width), figures in 11 px mono; a thought is its time, action (10 px mono capitals), confidence and first line. Green and red only for the side word
  (LONG, SHORT) and P&L, and the bot card's red alert in the Bot button's own alert look (`bt-alert`: the border at 60 % of the
  sell red, the chip's ink `#FFC9D3` on the sell ground). The bot card's Rails row takes the Spend row's place. A thought's full reasoning opens in a box over the strip's foot (the pop color, 8 px corners). No motion.
- **The Agents panel with no league (plan step 3.2):** the chart page reads no league, so the Drone sky below has no seat drones
  and no league warning: one drone per live agent and the bot, in the strip's own `#9AA8B8`. A click on an agent's drone, or its
  name in the corner line, opens Praetorian on Legion on that agent; the bot's still opens the Bot view here.
- **The Agents panel, Drone sky (1.38.0, Anthony 2026-10-23, the approved mockup version 4, style "drones"):** the same panel
  (+ Add panel "Agents", one a layout, the header "Agents" and "read only"); the 1.36.0 cards above are now each drone's hover card.
  One canvas on the ground color `--ws-bg`, then a 30 px feed line (a 1 px top line, 12.5 px mono, a purple wash from the left at
  10%). The sky: very faint code rain (digits and signs, 11 px mono, 13 px columns, the head at 9% of `rgba(200,185,255)`, the tail
  at 5% of `#5B3DFF` fading out, falling at about a third of the mockup's speed) and drifting dust (`rgba(167,123,255,.25)`, 0.2
  to 1.4 px), behind everything. The price: one light pillar per MNQ minute bar (as many as fit at about 13 px, 24 to 90) across
  3% to 86% of the width, from 40% to 96% of the height: the wick a 1 px line at 18% of `#D9DCF0`, the body at 75% of `#E2D6FF`,
  a soft column under it from 10% of `#A77BFF` fading down; a bar a laser crosses lights in that drone's color and fades over
  about 0.6 s. The price now: a white 3 px dot, "MNQ 25,425.50" (600 11 px mono) and the time in ET (10 px muted) to its right,
  each open trade's R under them (600 10 px mono, green up, red down, its letter and "B/E" at break-even). A drone per agent
  active today (a seat fades into "+N idle" once The Desk says the league's day is closed, unless it still holds a position or a resting order; a seat's own risk stop, "day stopped", keeps it a drone with that word), left to right in slots of at least a third of the width (150 px, 90 slim): a hexagon hull (13 px, 9 slim) with
  wings, the dark hull `#0B0F1C` and a 1.3 px line in its color, a lens of its color with a white arc turning, a ring at 2.2 times
  the hull, dashed (4 4, turning) for SHADOW and solid for LIVE; colors H `#FFC266`, S `#5DE0F0`, O `#B69CFF` (the League's), a
  live agent and the bot `#9AA8B8` (the strip's own for them). Its text block, inside its slot (fields that do not fit are cut or
  dropped, never over the next slot): its letter (Orbitron 700, 15 px, 12 slim), the name in capitals, its one-word state in
  amber (red for the bot's alert) and the mode (Orbitron 700, 9 px, 8 slim, muted); position (green long, red short, or "flat"),
  today's R (green, red) and its spend (11 px mono, 10 slim); then (full only) "N looks left" and what it does (9.5 px mono) and the
  30-tick look cap (3 px ticks over at most 120 px, the used ones dark). Below 200 px of height: the slim layout (two lines). A
  look: a fan from the drone to the bars it sweeps (the last 18, back to now) at 22% of its color, a laser (a 3.5 times wide halo
  at 35%, the core at 95%, a white center at 70%) and a burn mark; a trade: a 1.5 px laser tether to its entry, green while its
  open R is up, red while down (muted while R is not known), a white packet running along it, the entry (its color at 60%) and the
  stop (`--ws-sell` at 55%) dashed 2 4 from the entry to now; Anthony's entries: a white `#F2F4FF` diamond with an "A", dropping
  in over 0.6 s with a ring when new. A pass or an exit: one ring growing from the drone over 0.7 s. The feed line: the drone's
  letter in its color (Orbitron 700 12 px), the time (muted), the text typed in with a decode effect, the amber note when The Desk
  cannot be read, and the "+N idle" chip (11 px mono in a 1 px pill, named on hover; "+N more" when the panel is too narrow for
  every drone, a click on it listing them in a pop-color box over the feed's right end: letter, name, state in amber). Nobody active: "No agents active today" (500 13 px, the second text color) over the moving background. The hover
  card: the strip's card in a box of the pop color with 8 px corners and the pop shadow, a thought's full reasoning under it.
  Glow: the canvas's shadow blur on the lasers, the lens, the price dot and the beacons only.
- **The Multi-Account panel (1.37.0, Anthony 2026-10-22):** a placeable panel (+ Add panel, one a layout), the Account page's tab
  strip (Groups, Copier). Groups: a bar (Group dropdown; Risk, a 56 px mono box and "% of each account's max loss"; "One
  direction, always (no hedging inside a group)" in 11 px mono; Group settings and New group buttons at the right), the group's
  settings or New group in a box of the field color with a 1 px line and 6 px corners (labels 10 px mono capitals), then two lanes
  side by side (one under the other below 620 px): **Trades with the group** with a solid line in the tint line color over a tint
  gradient, its name in 600 12 px capitals in the soft violet, and **Bench** with a dashed line, its name in the second text color
  and "sits out new entries, keeps its rules" muted; each lane's sum at its right in 11 px mono ("3 accounts · $375 at risk a
  trade", "1 sitting out"); 1.38.0: a lane's header wraps inside its lane (the sum on a line of its own when it does not fit
  beside the name), never over the other lane. A chip is 188 px: the row color, a 1 px line (the tint line color in the trading lane), 5 px corners;
  the account in 500 12 px mono after a 7 px dot (the accent in the trading lane, muted on the bench) and a SIM or LIVE mark;
  its type on The Desk in 11 px; "Room" and "Risk" with their dollars in 11 px mono; any reason in 500 10 px mono amber. A drop
  target lights with a 2 px accent outline; a dragged chip at 45%. The join step (an account in no group, dragged or clicked into
  the group) sits on the full row under its chip: the field color, a 1 px tint line, 5 px corners, the join words in 11 px in the
  second text color, then the highest close box (96 px, right aligned), Put in (the accent button) and Cancel, 26 px high. The
  line under the lanes in 12 px, amber for a refusal. No
  green or red (no P&L, no trade side); no motion. Copier: the Account page's copier exactly as it was.
- **Update floors from The Desk (1.35.0, Anthony 2026-10-21):** a small button beside "Settings for every account" on the
  Accounts tab; it opens a box above the rows (the field color, a 1 px line, 8 px corners): each account's floor from The
  Desk in bold mono beside ChartBridge's now, the source muted, every skip muted with why, then "Send N floors to
  ChartBridge" (the amber confirm button of the Accounts tab) and Cancel. After Send each row says sent, set or refused (amber).
- **The account lifecycle (1.40.0, Anthony 2026-10-30):** the account's drawer has a Prop field with Blown and Promoted (small
  buttons as Set floor, 11 px), shown only for an account with a prop account on The Desk; a click opens the Accounts tab's amber
  confirm row under the account ("Mark EVAL-A Blown on The Desk? ...", Mark Blown and Cancel), never a browser dialog. Once marked,
  a pill in 700 9.5 px capitals with a 1 px line: BLOWN in the warn amber, PROMOTED in the gold text color (an outcome is no P&L
  and no trade side: never green or red). What ChartBridge still has to do sits in a box above the rows (the warn ground, a 1 px
  dark gold line, 8 px corners), a refusal in amber. **Not in NinjaTrader now** is a section of its own under the accounts (the
  section heading of Gone and Hidden): each row the account in bold, what holds it muted ("in Lucid · copier follower (on)"),
  then its buttons at the right (Remove from group, Turn follower off or Remove follower, Hide, Blown, Promoted); the accounts
  only not connected this session are folded behind a Show row. The Multi-Account panel's chip of such a member has a dashed
  line and the amber reason "not in NinjaTrader now"; under it a full row with "SIM-B is not in NinjaTrader now." in 11 px and
  a Remove button in the panel's danger style (a second click sends it: "Remove from Lucid? Click again"). No motion.
- **Screens (1.35.0):** when the browser hides where its windows are (Brave's Shields), or Window management is blocked or not
  offered, or the pop-ups were blocked, the Screens pop-up (380 px) starts with a numbered list of what to allow, in a box
  with an amber edge.
- **Text panels never cost the charts (Anthony's ruling for 1.15.0):** the Quote board's and the Account page's figures
  are written at most 4 times a second, in one animation frame, only the cells that changed; a trade only notes the price.

## Honesty rules

- Anything not real is labelled on the chart (legend "sample data", SIM pill).
- Levels, VWAP, the Initial Balance and trade marks are computed from bars, never typed in. A level that cannot be
  computed exactly is not drawn (the IB says why on the status line).
- Served window (1.8.0): range bars are drawn only from the first bar proven to be NinjaTrader's own; before it the chart
  is empty and the status line says "Range bars start where they are proven to match NinjaTrader's" in the quiet grey.
  Range and seconds bars carry no VWAP while ChartBridge's session table is still building (legend "VWAP -"), and the
  profile's note reads "Volume profile building, from 10:45 ET" until it is whole.
