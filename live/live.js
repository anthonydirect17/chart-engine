/*
 * Live chart: connects to ChartBridge (NinjaTrader 8 add-on) and drives chart-engine, mounted by a host page with
 * ChartLive.mount (the workspace, live/index.html, ChartBridge's page). Protocol: nt8/PROTOCOL.md, ChartBridge 0.5.2 or
 * newer (live/COMPAT.json; 1.21.0 dropped the fallbacks for older ones). A mounted chart is
 * read only: it hands its order clicks and drags to its host (the workspace's order ticket, live/trade.js), which sends
 * them with every check. 1.22.0 (Anthony, 2026-10-10): the single chart page (live/single.html) is gone, and with it the
 * chart's own order bar, hotkeys, PIN boot and legend.
 */
/*
 * Saved choices (LivePrefs), in this browser's localStorage. This block also loads in Node, for tests with a
 * stand-in storage; the page code below runs only in a browser. It lives in live.js because nt8/install.ps1
 * copies a fixed list of page files.
 *
 * Every read and write is wrapped: storage can be missing or throw (private windows, blocked site data).
 * Every write changes one field (one setting, one root's range, one indicator on one pane, one bracket stop or
 * target) and reads the key fresh first, so two chart tabs never undo each other's choices (before 1.4.0 each
 * tab wrote its whole in-memory copy back, which put NQ's range back to 20 when another tab saved).
 *
 * Keys (versioned):
 *   live-settings-v2    { root, tf, glide, rangeMode, grid, room } (grid 'off' | 'on' and room, the px right of the last
 *                       bar (0, 40, 80, 160), 1.14.0)
 *   live-range-v2       { NQ: 40, ... } range bar size in ticks, per instrument root; only roots set by hand
 *   live-indicators-v2  { <paneId>: { ind: { <id>: { on, shown, pin } }, recent: [ids], restore: [ids] | null } }
 *                       the Indicators menu per chart pane (1.6.0): on = on this chart, shown = drawn (hidden keeps it on
 *                       the chart), pin = a chip on the pane's strip; the last 5 used; what Hide all hid, for Restore
 *   live-indicator-options-v1  { <paneId>: { vp: { session: 'full' | 'rth' }, delta: { show: 'cum' | 'bar' } } } an
 *                       indicator's own options, per pane (INDICATOR_OPTIONS, 1.6.0; the volume profile's hours, and
 *                       since 1.7.0 what the delta pane shows)
 *   live-pane-heights-v1  { <paneId>: { delta: 0.2 } } the delta pane's share of the chart height, per pane (1.7.0)
 *   live-bracket-v1     { MNQ: { stop, target }, ... } (format unchanged since 1.3.0)
 *   live-bracket-presets-v1  [{ name, stop, target }] the saved bracket presets (1.10.0), ticks, at most 12; cleaned on
 *                       read by OrderTicket.cleanBracketPresets
 *   live-bracket-sel-v1 { MNQ: 'custom' | '1:1' | '1:1.5' | '1:2' | 'p:<preset name>', ... } the preset picked per root
 *   live-bracket-unit-v1  't' | 'pt' the bracket boxes in ticks or points (1.10.0; stored in ticks always)
 *   live-qty-v1         { MNQ: 2, ... } the qty picked last per root, 1 to 9 (1.10.0)
 *   live-hotkeys-v1     { buy, sell, be, close, flattenAll, cutHalf } the trading hotkeys set in Settings (1.11.0; release 1: close
 *                       is named Flatten, cutHalf is Cut half), each a combo
 *                       such as "Alt+B" or ''; none by default; cleaned on read by OrderTicket.cleanHotkeys
 *   live-indicator-colors-v1  { vwap, prior, overnight, value, close, ibHigh, ibLow, vpPoc } the indicators' colors as set
 *                       in their gears (1.9.0); only colors set by hand. The VWAP color the Colors panel kept in
 *                       live-colors-v1 up to 1.8 is copied in once, on page start, when this key has no VWAP.
 *   live-signals-v1     { abs: { <root>: { <chart type>: { LookbackPeriod, VolumeMultiplier, RejectionZone,
 *                       AggregationWindowMs } } }, div: { SwingLookback, MinBarsBetweenSwings, MinDivergencePct },
 *                       auto: { <root>: true } } the chart signals' settings (G1c): absorption per instrument and chart type
 *                       ('range:40', 'm1', ...; the same defaults for every one), the divergence's, and the bubbles' Auto
 *                       floor per instrument; only what was set by hand
 *   live-tape-floors-v1 { <root>: { rth, eth } } the large-print floors (the workspace's Time and Sales floors, 1.12.0), also
 *                       the bubbles' and the absorption bars' large trade (G1c); only those set by hand
 *   live-scale-lock-v1  { <paneId>: true } a chart's price scale locked (1.14.0, review D2); unlocked unless set
 *   live-fit-orders-v1  { <paneId>: false } a chart's "Fit stop and target" switched off (Unreleased, Anthony 2026-11-02); on
 *                       unless set, so a layout saved before it fits as it always did
 *   live-color-presets-v1  { chart: [{ id, name, colors: { up, down, bg }, ind }], indicator: [{ id, name, colors }] }
 *                       the named presets (1.9.0), through presetStore below so a store shared by every PC can replace
 *                       it; a chart preset's optional `ind` is the id of the indicator preset it brings with it
 * The 1.3 keys live-settings-v1 and live-range-v1, and 1.4 to 1.5.3's live-indicators-v1 ({ <paneId>: { volume, vwap,
 * levels, fills, ib } }), are read once, when the new keys do not exist yet, and left in place.
 */
(function (root, factory) {
  if (typeof module === 'object' && module.exports) module.exports = { LivePrefs: factory() };
  else root.LivePrefs = factory();
})(typeof self !== 'undefined' ? self : this, function () {
'use strict';

const ROOTS = ['MNQ', 'NQ', 'MES', 'ES'];
/* 1.15.0: h4, d1 and w1 are NinjaTrader's own 4h, 1D and 1W bars (ChartBridge 0.3.7 htf), in the workspace */
const TFS = ['s15', 's30', 'm1', 'm5', 'm15', 'h1', 'range', 'h4', 'd1', 'w1'];
/* 1.15.0 (Anthony's ruling 2026-10-02): the 1-minute history a chart loads, in days: 1 hour 30, 15 minute 10, the rest
   5 (ChartBridge caps it at 60). In the workspace the one feed of an instrument asks the most any of its panels needs. */
const HISTORY_DAYS = { h1: 30, m15: 10 };
const DEFAULT_DAYS = 5;
const daysFor = tf => (Object.prototype.hasOwnProperty.call(HISTORY_DAYS, tf) ? HISTORY_DAYS[tf] : DEFAULT_DAYS);
/* 1.38.1: a load still LOADING after this many seconds, with nothing from ChartBridge for a few of them, says what it waits for */
const LOAD_WAIT_S = 10;
const GLIDES = ['smooth', 'fast', 'off'];
const RANGE_MODES = ['nt', 'traded'];
/* 1.14.0 (Anthony): grid lines off by default; the room right of the last bar in CSS px (the same on screen at every zoom) */
const GRIDS = ['off', 'on'];
const ROOMS = [0, 40, 80, 120, 160];
const DEFAULT_ROOM = 80;
/* 1.15.0 (Anthony's review of 1.14.0): the workspace's choices are 80, 120 and 160 px, 120 until one is picked; a value
   saved before is kept (ROOMS and DEFAULT_ROOM were the single chart page's, gone in 1.22.0: still read as saved) */
const ROOMS_WS = [80, 120, 160];
const DEFAULT_ROOM_WS = 120;
/* 1.37.0 (Anthony 2026-10-22: "a custom option where I can adjust the size to the right myself"): any whole number of px from
   40 to 600 too, typed in Settings (Custom) or set by dragging the gap right of the last bar on any chart; saved as the presets */
const ROOM_MIN = 40, ROOM_MAX = 600;
const roomOk = v => ROOMS.includes(v) || (Number.isInteger(v) && v >= ROOM_MIN && v <= ROOM_MAX);
/* the ATR readout's period (Anthony's answer, review D2): editable in Settings, 14 by default, whole bars 2 to 100 */
const ATR_MIN = 2, ATR_MAX = 100, DEFAULT_ATR = 14;
const cleanAtr = v => (Number.isInteger(v) && v >= ATR_MIN && v <= ATR_MAX ? v : DEFAULT_ATR);
const DEFAULT_RANGE = { MNQ: 20, NQ: 20, MES: 8, ES: 8 };
const RANGE_MIN = 1, RANGE_MAX = 400;
/*
 * The indicators (1.6.0 menu). `id` is also the chart layer (fills: the fill marks). Listed in the order the menu's
 * "On this chart" group and the chip strip show them. `sw` is the CSS color of the swatch; `short` is the chip text and
 * `letter` the chip on a narrow pane; `alias` holds the short names search matches; `opt` is the read-only setting the
 * gear shows (only what the chart really does; the account whose fills are marked is the one account picker's).
 */
const INDICATORS = [
  { id: 'volume', name: 'Volume bars', code: 'VO', short: 'VOL', letter: 'V', cat: 'volume', sw: 'var(--text3)', alias: 'vol volume bars',
    opt: 'Bottom 16% of the plot, in the candle colors' },
  { id: 'vwap', name: 'VWAP', code: 'VW', short: 'VWAP', letter: 'W', cat: 'price', sw: 'var(--vwap-sw)', alias: 'vwap',
    opt: 'Volume weighted average price: the full session from 18:00 ET, or RTH only from 09:30 ET' },
  /* 1.14.0 (Anthony): the Initial Balance is part of Levels (its own indicator and chip retired), and every level line
     has its own switch in the gear (live-indicator-options-v1 `levels`) */
  { id: 'levels', name: 'Levels', code: 'LV', short: 'LEVELS', letter: 'L', cat: 'price', sw: 'var(--info)',
    alias: 'levels pdh pdl onh onl prior day high low close pc overnight vah val poc value area ib ibh ibl initial balance 1h',
    opt: 'The prior session\'s high, low and close, its value area high, low and point of control (PD VAH, PD VAL, PD POC), the overnight high and low, and today\'s 1 hour Initial Balance (locks 10:30 ET)' },
  /* 1.34.0 (Anthony 2026-10-20: "add some more indicator options. Like EMA's SMA's - maybe RSI and some other basic
     indicators that are commonly used"; his picks): EMA and SMA up to three lines each, Bollinger Bands on the chart, the
     RSI in the lower pane; on the bar closes, continuous across sessions, the forming bar included (BO: BB is the bubbles') */
  { id: 'ema', name: 'EMA', code: 'EM', short: 'EMA', letter: 'E', cat: 'price', sw: 'var(--ema-sw)', alias: 'ema exponential moving average ma',
    opt: 'Exponential moving averages of the bar closes, up to three lines, each its own length and color; each starts from the simple average of its first bars and runs on across sessions' },
  { id: 'sma', name: 'SMA', code: 'SM', short: 'SMA', letter: 'S', cat: 'price', sw: 'var(--sma-sw)', alias: 'sma simple moving average ma',
    opt: 'Simple moving averages of the bar closes, up to three lines, each its own length and color, across sessions' },
  { id: 'bands', name: 'Bollinger Bands', code: 'BO', short: 'BANDS', letter: 'O', cat: 'price', sw: 'var(--bands-sw)', alias: 'bollinger bands bb volatility',
    opt: 'The simple average of the closes (the basis) with a band above and below it, the deviations times the closes\' standard deviation over the same bars, and a faint fill between the bands' },
  { id: 'vp', name: 'Volume profile', code: 'VP', short: 'PROFILE', letter: 'P', cat: 'volume', sw: 'var(--vp-sw)',
    alias: 'vp volume profile poc vah val value area',
    opt: 'Traded volume per price at the right edge: 1-tick rows, the point of control and the 70% value area' },
  { id: 'delta', name: 'Cumulative delta', code: 'CD', short: 'DELTA', letter: 'D', cat: 'volume', sw: 'var(--delta-sw)',
    alias: 'delta cd cvd cumulative order flow divergence',
    opt: 'Market buys minus market sells from 18:00 ET, in a pane below the chart; each trade\'s side comes from ChartBridge 0.3.4. Drag the line above the pane (or focus it and use the arrow keys) to resize it.' },
  { id: 'bubbles', name: 'Large-order bubbles', code: 'BB', short: 'BUBBLES', letter: 'B', cat: 'volume', sw: 'var(--up-text)',
    alias: 'bubbles bb large orders prints big trades block',
    opt: 'Circles at large trades from the page\'s opening: same side prints within 100 ms added up, from the floor up, at the trade price on its bar. The area grows with the square root of the size; buys in the bull color, sells in the bear color.' },
  { id: 'rsi', name: 'RSI', code: 'RS', short: 'RSI', letter: 'R', cat: 'momentum', sw: 'var(--rsi-sw)', alias: 'rsi relative strength momentum oscillator',
    opt: 'Wilder\'s relative strength index of the bar closes, 0 to 100, in a pane below the chart (under the delta pane when both are on) with its two levels and a faint 50. Drag the line above the pane (or focus it and use the arrow keys) to resize it.' },
  { id: 'fills', name: 'Fills', code: 'FL', short: 'FILLS', letter: 'F', cat: 'trades', sw: 'var(--profit)', alias: 'fills executions trades',
    opt: 'Past fills and trade marks of the account picked (side and size at the fill price). Hiding them never hides the open trade: its entry fills, the position line, working orders and stop and target lines stay.' },
  /* release 1 (Bot-Lab plan step 1.6c, Anthony 2026-11-17): the mini ticket, the order ticket's own controls on the chart (the host
     draws it: ChartLive.mount's trade.mini; listed only on a chart whose host has one). No chip: it is a panel, not a line. */
  { id: 'ticket', name: 'Mini ticket', code: 'MT', short: 'TICKET', letter: 'T', cat: 'trades', sw: 'var(--accent, #C9A55C)', nochip: true,
    alias: 'mini ticket order ticket orders trade buy sell flatten cut half merge armed',
    opt: 'The order ticket on this chart, dragged anywhere by its grip (its spot is kept for this chart): Armed, Qty, Buy MKT, Sell MKT, Flatten, Cut half, Merge and the position; the arrow shows every control of the ticket. It is the ticket itself, not a second one: the same account or group, Armed switch, orders and checks. It trades only while this chart is on the ticket\'s instrument.' },
  /* nochip (G1c, Anthony): no chip on the strip and never counted toward it */
  { id: 'absorption', name: 'Absorption bars', code: 'AB', short: 'ABSORB', letter: 'A', cat: 'signals', sw: 'var(--sig-bull)', nochip: true,
    alias: 'absorption absorb combo large trade spike rejection signals bars cyan yellow',
    opt: 'Anthony\'s AbsorptionTradeCombo, from the page\'s opening: a large trade, a volume spike and a rejection close on one bar. Bullish (a large buy, the close in the top of the bar) paints cyan, bearish (a large sell, the close in the bottom) yellow, at the close; an outline while the bar forms.' },
];
/* code: the 2-letter chip in a host's slim header (the workspace, E2a; Anthony approved VO VW LV IB VP CD FL). */
/* Listed in the menu, tagged "coming" and not selectable until they exist (none since the volume profile, 1.6.0, and
   the cumulative delta, 1.7.0). */
const COMING = [];
const CATEGORIES = [{ id: 'price', name: 'Price' }, { id: 'volume', name: 'Volume' }, { id: 'momentum', name: 'Momentum' }, { id: 'trades', name: 'Trades' }, { id: 'signals', name: 'Signals' }];   // Momentum: the RSI (1.34.0)
/* No chip, never counted toward the strip (the absorption bars, G1c). */
const NOCHIP = INDICATORS.filter(d => d.nochip).map(d => d.id);
const IND_IDS = INDICATORS.map(x => x.id);
const RECENT_MAX = 5;
/* The chip strip holds at most 6 pinned indicators (Anthony, 2026-09-29). Read through the exported object, so a
   smoke test can lower it. */
let api = null;
const pinMax = () => (api ? api.PIN_MAX : 10);
/* What the page showed before any choice was made (1.3), plus the 1-hour Initial Balance (1.5.3); the main pane
   starts here, each on the chart, shown and pinned to the chip strip. */
const DEFAULT_INDICATORS = { volume: true, vwap: true, levels: true, fills: true, vp: false, delta: true, bubbles: false, absorption: false, ema: false, sma: false, bands: false, rsi: false, ticket: false };   // the profile: off on every pane; the delta pane (1.7.0): on for the main pane (Anthony)
/* A new pane (the grid, next step) starts with no indicators on; Anthony picks them per pane (2026-09-29). */
const NEW_PANE_INDICATORS = { volume: false, vwap: false, levels: false, fills: false, vp: false, delta: false, bubbles: false, absorption: false, ema: false, sma: false, bands: false, rsi: false, ticket: false };   // release 1: the mini ticket off until added
/* 1.34.0: the studies are off on every pane, also one saved before they existed (cleanPane gives a missing id its default) */
/* The main pane's own five up to 1.5.3, which a pane saved by 1.4 to 1.5.3 lists (paneFromV1); the IB is part of Levels
   since 1.14.0 (migrateIb). */
const V1_LISTED = ['volume', 'vwap', 'levels', 'fills'];
/* The level lines, each with its own switch in the Levels gear (1.14.0, Anthony), in the gear's order: the key, the
   engine's line key (levelLines, ibLines) and the gear's name. */
const LEVEL_LINES = [
  { k: 'pdh', name: 'PDH' }, { k: 'pdl', name: 'PDL' }, { k: 'pc', name: 'Prior close' }, { k: 'onh', name: 'ONH' }, { k: 'onl', name: 'ONL' },
  { k: 'vah', name: 'PD VAH' }, { k: 'val', name: 'PD VAL' }, { k: 'poc', name: 'PD POC' }, { k: 'ibh', name: 'IBH' }, { k: 'ibl', name: 'IBL' },
];
const ONOFF = ['on', 'off'];
/* The lengths an EMA or SMA line can take (1.34.0): its default first, then off (not for the first line), then the rest */
const MA_LENS = ['5', '8', '9', '10', '12', '13', '20', '21', '26', '34', '50', '55', '89', '100', '144', '200'];
const maLens = (def, off) => [def].concat(off && def !== 'off' ? ['off'] : [], MA_LENS.filter(v => v !== def));
/*
 * Options an indicator has besides on and off, each a list of allowed values with the default first (set in its gear
 * panel). The volume profile: the full session from 18:00 ET, or RTH 9:30 to 16:00 ET, 13:00 on NYSE early closes
 * (Anthony's ruling 2026-09-29). The delta pane (1.7.0): the running cumulative as candles ('cum'), or each bar's own
 * buys minus sells around zero ('bar') (Anthony's ruling 2026-09-30).
 */
const INDICATOR_OPTIONS = {
  vp: { session: ['full', 'rth'], dpoc: ONOFF, dvah: ONOFF, dval: ONOFF },          // 1.14.0: the developing POC, VAH and VAL lines
  delta: { show: ['cum', 'bar'], div: ['off', 'on'] },                             // div: the divergence arrows (G1c), off until switched on
  vwap: { session: ['full', 'rth'] },                                              // 1.14.0: from 18:00 ET, or RTH only from 09:30 ET
  levels: Object.fromEntries(LEVEL_LINES.map(L => [L.k, ONOFF])),                  // 1.14.0: each level line on or off
  /* 1.34.0: the lengths in bars (a line 'off'), the bands' length, deviations, basis and fill, the RSI's length and levels */
  ema: { len1: maLens('9', false), len2: maLens('21', true), len3: maLens('off', true) },
  sma: { len1: maLens('20', false), len2: maLens('50', true), len3: maLens('200', true) },
  bands: { len: ['20', '10', '14', '30', '50'], dev: ['2', '1.5', '2.5', '3'], basis: ONOFF, fill: ONOFF },
  rsi: { len: ['14', '2', '5', '7', '9', '21', '28'], levels: ['30/70', '20/80', '25/75', '40/60'] },
};
/** What the chart draws of the studies (ChartEngine setStudies, 1.34.0) from their options on a pane. */
function studiesOf(opts) {
  const n = v => (v === 'off' || v === undefined ? 0 : +v), lv = String(opts.rsi.levels).split('/');
  return { ema: ['len1', 'len2', 'len3'].map(k => n(opts.ema[k])), sma: ['len1', 'len2', 'len3'].map(k => n(opts.sma[k])),
    bands: { len: +opts.bands.len, dev: +opts.bands.dev, basis: opts.bands.basis === 'on', fill: opts.bands.fill === 'on' },
    rsi: { len: +opts.rsi.len, lo: +lv[0], hi: +lv[1] } };
}
/* The delta pane's height (1.7.0), a share of the chart height, per pane: the default and the least and most kept,
   read from the engine (PANE_RATIO, PANE_RATIO_MIN, PANE_RATIO_MAX; review N8), which also keeps both panes at least a
   few rows tall. The engine loads before this file (live/EMBED.md); in Node it is required. */
const ENGINE = typeof self !== 'undefined' && self.ChartEngine ? self.ChartEngine : require('../src/chart-engine.js');
const PANE_HEIGHTS = { delta: { def: ENGINE.PANE_RATIO, min: ENGINE.PANE_RATIO_MIN, max: ENGINE.PANE_RATIO_MAX } };   // 1.34.0: the lower pane's, the RSI's too (one height)
/* On by default without a chip (review N5): the main pane's strip keeps the five chips of 1.6.0, so an indicator added
   (the volume profile) still gets the sixth; pinning the delta pane gives it one like any other. */
const UNPINNED_BY_DEFAULT = ['delta'];
const MAIN_PANE = 'main';

/*
 * The indicators' own colors (1.9.0, Anthony: indicator colors are their own preset group, "so I can set colors for
 * indicators on a white chart vs a dark chart"), each set in its indicator's gear. Defaults are the engine's house
 * colors. The volume bars and the delta pane keep the candle colors, and the fills the house trade-side green and red.
 */
const INDICATOR_COLORS = [
  { key: 'vwap', id: 'vwap', name: 'Line', def: ENGINE.DEFAULT_THEME.vwap },
  { key: 'prior', id: 'levels', name: 'Prior day high and low', def: ENGINE.LEVEL_COLORS.prior },
  { key: 'overnight', id: 'levels', name: 'Overnight high and low', def: ENGINE.LEVEL_COLORS.overnight },
  { key: 'value', id: 'levels', name: 'PD VAH, VAL and POC', def: ENGINE.LEVEL_COLORS.value },
  { key: 'close', id: 'levels', name: 'Prior close', def: ENGINE.LEVEL_COLORS.close },
  { key: 'ibHigh', id: 'levels', name: 'IB high', def: ENGINE.LEVEL_COLORS.ibHigh },
  { key: 'ibLow', id: 'levels', name: 'IB low', def: ENGINE.LEVEL_COLORS.ibLow },
  // 1.14.0 (Anthony): the profile's rows and value area too, brighter by default
  { key: 'vpRow', id: 'vp', name: 'Profile rows', def: ENGINE.DEFAULT_THEME.vpRow },
  { key: 'vpValue', id: 'vp', name: 'Value area rows', def: ENGINE.DEFAULT_THEME.vpValue },
  { key: 'vpPoc', id: 'vp', name: 'Point of control', def: ENGINE.DEFAULT_THEME.vpPoc },
  // the signals (G1c): the absorption bars' bodies and outlines; the divergence arrows use the same pair
  { key: 'sigBull', id: 'absorption', name: 'Bullish (cyan)', def: ENGINE.DEFAULT_THEME.sigBull },
  { key: 'sigBullLine', id: 'absorption', name: 'Bullish outline', def: ENGINE.DEFAULT_THEME.sigBullLine },
  { key: 'sigBear', id: 'absorption', name: 'Bearish (yellow)', def: ENGINE.DEFAULT_THEME.sigBear },
  { key: 'sigBearLine', id: 'absorption', name: 'Bearish outline', def: ENGINE.DEFAULT_THEME.sigBearLine },
  // 1.34.0: the studies' lines (each EMA and SMA line its own), the bands, their basis and fill, the RSI and its levels
  { key: 'ema1', id: 'ema', name: 'Line 1', def: ENGINE.DEFAULT_THEME.ema1 },
  { key: 'ema2', id: 'ema', name: 'Line 2', def: ENGINE.DEFAULT_THEME.ema2 },
  { key: 'ema3', id: 'ema', name: 'Line 3', def: ENGINE.DEFAULT_THEME.ema3 },
  { key: 'sma1', id: 'sma', name: 'Line 1', def: ENGINE.DEFAULT_THEME.sma1 },
  { key: 'sma2', id: 'sma', name: 'Line 2', def: ENGINE.DEFAULT_THEME.sma2 },
  { key: 'sma3', id: 'sma', name: 'Line 3', def: ENGINE.DEFAULT_THEME.sma3 },
  { key: 'bands', id: 'bands', name: 'Bands', def: ENGINE.DEFAULT_THEME.bands },
  { key: 'bandsBasis', id: 'bands', name: 'Basis', def: ENGINE.DEFAULT_THEME.bandsBasis },
  { key: 'bandsFill', id: 'bands', name: 'Fill', def: ENGINE.DEFAULT_THEME.bandsFill },
  { key: 'rsi', id: 'rsi', name: 'Line', def: ENGINE.DEFAULT_THEME.rsi },
  { key: 'rsiLevels', id: 'rsi', name: 'Levels', def: ENGINE.DEFAULT_THEME.rsiLevels },
];
/* Colors added after indicator presets were first saved (G1c): a preset saved before has none of them and takes the
   defaults, so no saved preset is lost. */
const IND_COLOR_LATER = ['sigBull', 'sigBullLine', 'sigBear', 'sigBearLine', 'vpRow', 'vpValue', 'ema1', 'ema2', 'ema3', 'sma1', 'sma2', 'sma3', 'bands', 'bandsBasis', 'bandsFill', 'rsi', 'rsiLevels'];   // 1.34.0: the studies'
const IND_COLOR_KEYS = INDICATOR_COLORS.map(c => c.key);
const HEX = /^#[0-9a-f]{6}$/i;
/** The allowed colors of `v` (#RRGGBB, upper case) for `keys`; the rest left out. */
function cleanColors(v, keys) {
  const out = {};
  if (v && typeof v === 'object') for (const k of keys) if (own(v, k) && typeof v[k] === 'string' && HEX.test(v[k])) out[k] = v[k].toUpperCase();
  return out;
}
/* The two preset groups: a chart preset is the bar colors and the chart background, an indicator preset every
   indicator color. */
const PRESET_GROUPS = { chart: ['up', 'down', 'bg'], indicator: IND_COLOR_KEYS };
/* 1.39.0 (review of #70): whether a preset's colors are the colors in use. A chart preset saved before 1.39.0 holds the V1
   ground #080B10, which now reads as the V2 default (ChartEngine.util.groundOf), so its ground is compared through it. */
const presetGround = c => (typeof c === 'string' && ENGINE.util.groundOf ? String(ENGINE.util.groundOf(c)).toUpperCase() : c);
function presetSame(group, cur, colors) {
  return !!PRESET_GROUPS[group] && PRESET_GROUPS[group].every(k => (k === 'bg' ? presetGround(cur[k]) === presetGround(colors[k]) : cur[k] === colors[k]));
}
const PRESET_MAX = 24, PRESET_NAME_MAX = 40;
/** A preset name as kept: trimmed, inner spaces as one, at most 40 characters; '' when nothing is left. */
function presetName(v) { return typeof v === 'string' ? v.replace(/\s+/g, ' ').trim().slice(0, PRESET_NAME_MAX).trim() : ''; }

const KEYS = { settings: 'live-settings-v2', range: 'live-range-v2', indicators: 'live-indicators-v2', bracket: 'live-bracket-v1', indicatorOptions: 'live-indicator-options-v1',
  paneHeights: 'live-pane-heights-v1', indicatorColors: 'live-indicator-colors-v1', presets: 'live-color-presets-v1', colors: 'live-colors-v1',
  bracketPresets: 'live-bracket-presets-v1', bracketSel: 'live-bracket-sel-v1', bracketUnit: 'live-bracket-unit-v1', qty: 'live-qty-v1',
  hotkeys: 'live-hotkeys-v1', signals: 'live-signals-v1', floors: 'live-tape-floors-v1', scaleLock: 'live-scale-lock-v1', paneRoom: 'live-pane-room-v1',
  fitOrders: 'live-fit-orders-v1' };
/*
 * The chart signals' settings (G1c), by the NinjaScript files' own names, each kept inside the file's [Range]:
 * AbsorptionTradeCombo per instrument and chart type (Anthony: Range 40 and 1 minute first, every other type the same
 * defaults), DeltaDivergenceSignal one set. Whole numbers where the file has an int.
 */
const ABS_SPEC = { LookbackPeriod: { min: 5, max: 200, int: true }, VolumeMultiplier: { min: 1, max: 10 }, RejectionZone: { min: 0.1, max: 0.5 },
  AggregationWindowMs: { min: 50, max: 5000, int: true } };
const DIV_SPEC = { SwingLookback: { min: 2, max: 15, int: true }, MinBarsBetweenSwings: { min: 2, max: 30, int: true }, MinDivergencePct: { min: 0.01, max: 0.5 } };
const FLOOR_MAX = 100000;
/** A setting's value as kept: a number inside its range (a whole one where it must be), else null. */
function cleanSpec(spec, v) {
  const n = typeof v === 'string' && v.trim() !== '' ? Number(v) : v;
  if (typeof n !== 'number' || !isFinite(n) || n < spec.min || n > spec.max || (spec.int && !Number.isInteger(n))) return null;
  return n;
}
/** The chart type the absorption settings are kept for: 'range:40' for Range 40, else the bars ('m1', 's15', ...). */
const chartType = (tf, range) => tf === 'range' ? 'range:' + range : String(tf);
const cleanFloor = v => { const n = typeof v === 'string' && v.trim() !== '' ? Number(v) : v; return Number.isInteger(n) && n >= 1 && n <= FLOOR_MAX ? n : null; };
/** The large-print floors for every root (the workspace's Time and Sales ones): saved ones where valid, else the defaults. */
function cleanLargeFloors(v) {
  const out = {};
  for (const r of ROOTS) {
    const sv = own(v, r) ? v[r] : null, d = ENGINE.LARGE_FLOORS[r];
    const rth = own(sv, 'rth') ? cleanFloor(sv.rth) : null, eth = own(sv, 'eth') ? cleanFloor(sv.eth) : null;
    out[r] = { rth: rth !== null ? rth : d.rth, eth: eth !== null ? eth : d.eth };
  }
  return out;
}
const BRACKET_SELS = ['custom', '1:1', '1:1.5', '1:2'];
/** A bracket preset pick as kept: Custom, a ratio, or 'p:' and a saved preset's name (1 to 24 characters); else Custom. */
function cleanBracketSel(v) {
  if (BRACKET_SELS.includes(v)) return v;
  return typeof v === 'string' && /^p:\S/.test(v) && v.length <= 26 ? v : 'custom';
}
const OLD = { settings: 'live-settings-v1', range: 'live-range-v1', indicators: 'live-indicators-v1' };

/** A whole number of ticks from 1 to 400, or null when the text is not one (half typed, empty, 0, 4.5). */
function parseRange(v) {
  if (typeof v === 'string') { v = v.trim(); if (!/^\d+$/.test(v)) return null; }
  const n = +v;
  return Number.isInteger(n) && n >= RANGE_MIN && n <= RANGE_MAX ? n : null;
}
/** For a committed entry (Enter or leaving the box): clamp into 1 to 400; null when it is not a number at all. */
function clampRange(v) {
  const n = Math.round(+v);
  if (v === '' || v === null || v === undefined || !isFinite(n)) return null;
  return Math.max(RANGE_MIN, Math.min(RANGE_MAX, n));
}

/* The 1.4 to 1.5.3 per-pane flags (live-indicators-v1): known ids only, booleans only, the rest from `base`. */
function cleanIndicators(v, base) {
  const out = Object.assign({}, base || NEW_PANE_INDICATORS);
  if (v && typeof v === 'object') for (const k of Object.keys(out)) if (typeof v[k] === 'boolean') out[k] = v[k];
  return out;
}

const own = (o, k) => !!o && typeof o === 'object' && Object.prototype.hasOwnProperty.call(o, k);
/* An indicator's options: the saved values that are allowed, the defaults for the rest ({} for an unknown id).
   Only own properties count (review S5): 'toString' or '__proto__' is never an indicator, an option or a value. */
function cleanIndicatorOptions(id, v) {
  const spec = own(INDICATOR_OPTIONS, id) ? INDICATOR_OPTIONS[id] : {}, out = {};
  for (const k of Object.keys(spec)) out[k] = own(v, k) && spec[k].includes(v[k]) ? v[k] : spec[k][0];
  return out;
}
/** Whether `value` is an allowed value of option `key` of indicator `id` (own properties only). */
function indicatorOptionAllowed(id, key, value) {
  return own(INDICATOR_OPTIONS, id) && own(INDICATOR_OPTIONS[id], key) && INDICATOR_OPTIONS[id][key].includes(value);
}

/*
 * One pane's indicator state (1.6.0): { ind: { <id>: { on, shown, pin } }, recent: [ids], restore: [ids] | null }.
 *   on      on this chart (listed under "On this chart"); off means it waits in its group with a + to add it
 *   shown   drawn; a hidden one stays on the chart with everything it had (the switch, a chip, Hide all)
 *   pin     a chip on the pane's strip (only while it is on the chart); one added gets a chip while the strip has
 *           fewer than 6 (pinMax), and pinning by hand is refused when it is full
 *   recent  the last 5 used from the menu, newest first
 *   restore what Hide all hid, so Restore brings back that same mix (cleared by any other show or hide)
 * The functions below never change the state they are given; they return a new one.
 */
const isList = v => Array.isArray(v);
function defaultPane(paneId) {
  const main = paneId === MAIN_PANE, ind = {};
  for (const id of IND_IDS) { const on = main && DEFAULT_INDICATORS[id]; ind[id] = { on, shown: true, pin: on && !UNPINNED_BY_DEFAULT.includes(id) && !NOCHIP.includes(id) }; }
  return { ind, recent: [], restore: null };
}
function cleanIdList(v, max) {
  if (!isList(v)) return [];
  const out = [];
  for (const id of v) if (IND_IDS.includes(id) && !out.includes(id)) out.push(id);
  return max ? out.slice(0, max) : out;
}
function cleanPane(v, paneId) {
  const out = defaultPane(paneId);
  if (!v || typeof v !== 'object' || isList(v)) return out;
  const ind = v.ind && typeof v.ind === 'object' && !isList(v.ind) ? v.ind : {};
  for (const id of IND_IDS) {
    const x = ind[id];
    if (!x || typeof x !== 'object') continue;
    for (const f of ['on', 'shown', 'pin']) if (typeof x[f] === 'boolean') out.ind[id][f] = x[f];
    if (NOCHIP.includes(id)) out.ind[id].pin = false;
  }
  out.recent = cleanIdList(v.recent, RECENT_MAX);
  out.restore = isList(v.restore) ? cleanIdList(v.restore) : null;
  /* 1.7.0 (Anthony): a main pane saved before the delta pane existed has no delta key, so it gets the delta pane on,
     with no chip (review N5). Saved after Hide all (nothing shown, a Restore mix kept), it comes back as it was: the
     delta pane hidden with the rest, and Restore brings back the old mix with the delta pane (review N6). An explicit
     entry (off, hidden, pinned) is kept as it is. */
  if (paneId === MAIN_PANE && !(own(ind, 'delta') && ind.delta && typeof ind.delta === 'object')) {
    const hiddenAll = !!out.restore && out.restore.length > 0 && !IND_IDS.some(id => id !== 'delta' && out.ind[id].on && out.ind[id].shown);
    out.ind.delta = { on: true, shown: !hiddenAll, pin: false };
    if (hiddenAll && !out.restore.includes('delta')) out.restore = out.restore.concat('delta');
  }
  return out;
}
/*
 * A pane saved by 1.4 to 1.5.3 (live-indicators-v1), carried over so every indicator draws exactly as before; an
 * explicit off stays off. The main pane listed all five as its own, so each stays on the chart: the ones that were
 * off are hidden (one click brings one back, as before) and all five are pinned. Any other pane started empty, so
 * only the ones that were on are on its chart (pinned); an off there is off, as on a new pane. The volume profile is
 * read like the others: a 1.5.3 save never has a vp key, so it starts off after upgrading from 1.5.3; a save from the
 * unreleased profile test build that had it on keeps it on (shown and pinned, the main pane's sixth chip). The delta
 * pane (1.7.0) is on for the main pane, shown, with no chip (review N5); off on every other pane.
 */
function paneFromV1(v1, paneId) {
  const main = paneId === MAIN_PANE;
  const flags = cleanIndicators(v1, main ? DEFAULT_INDICATORS : NEW_PANE_INDICATORS);
  const out = defaultPane(paneId);
  for (const id of IND_IDS) {
    const listed = main && V1_LISTED.includes(id);                 // the main pane's own five (never the volume profile)
    out.ind[id] = listed ? { on: true, shown: flags[id], pin: true } : { on: flags[id], shown: true, pin: flags[id] };
  }
  /* 1.7.0: the main pane gets the delta pane on (Anthony), like a 1.6.0 save without it, with no chip (review N5) */
  if (main) out.ind.delta = { on: true, shown: true, pin: false };
  /* the 1.5.3 IB as it was, for migrateIb (1.14.0: part of Levels) */
  const ibFlag = v1 && typeof v1.ib === 'boolean' ? v1.ib : main;
  out.ind.ib = main ? { on: true, shown: ibFlag, pin: true } : { on: ibFlag, shown: true, pin: ibFlag };
  return out;
}
/*
 * 1.14.0 (Anthony): the Initial Balance is part of Levels (its own indicator and chip retired). A pane saved before keeps
 * what it showed: the IB on and shown means its two lines on in Levels (Levels off before: on now with only the IB lines,
 * pinned if either was); the IB off or hidden means its lines off. `rawPane` is the pane as saved, `levelOpts` its saved
 * level options. Returns { pane, levels } (the pane without `ib`, Recent and Restore naming Levels instead, and the level
 * options to save), or null when there is nothing to carry over.
 */
function migrateIb(rawPane, levelOpts) {
  if (!rawPane || typeof rawPane !== 'object' || isList(rawPane) || !rawPane.ind || typeof rawPane.ind !== 'object' || !own(rawPane.ind, 'ib')) return null;
  const ind = Object.assign({}, rawPane.ind), ib = ind.ib && typeof ind.ib === 'object' ? ind.ib : {};
  delete ind.ib;
  const ibShown = ib.on === true && ib.shown !== false;
  const lv = ind.levels && typeof ind.levels === 'object' ? ind.levels : null;
  const lvShown = !!lv && lv.on === true && lv.shown !== false;
  const levels = Object.assign({}, levelOpts && typeof levelOpts === 'object' && !isList(levelOpts) ? levelOpts : {});
  if (ibShown) {
    levels.ibh = 'on'; levels.ibl = 'on';
    if (!lvShown) {
      for (const L of LEVEL_LINES) if (L.k !== 'ibh' && L.k !== 'ibl') levels[L.k] = 'off';
      ind.levels = { on: true, shown: true, pin: !!(lv && lv.pin === true) || ib.pin === true };
    }
  } else { levels.ibh = 'off'; levels.ibl = 'off'; }
  const fix = list => (isList(list) ? list.map(x => (x === 'ib' ? 'levels' : x)).filter((x, i, a) => a.indexOf(x) === i) : list);
  return { pane: Object.assign({}, rawPane, { ind, recent: fix(rawPane.recent), restore: fix(rawPane.restore) }), levels };
}
function copyPane(st) {
  const ind = {};
  for (const id of IND_IDS) ind[id] = Object.assign({}, st.ind[id]);
  return { ind, recent: st.recent.slice(), restore: st.restore ? st.restore.slice() : null };
}
const touch = (st, id) => { st.recent = [id].concat(st.recent.filter(x => x !== id)).slice(0, RECENT_MAX); };
const pinnedCount = st => IND_IDS.filter(id => st.ind[id].on && st.ind[id].pin).length;
/* On the chart and shown (in a copy): one that was off gets a chip while the strip has room. */
function putOn(n, id) {
  const x = n.ind[id];
  if (!x.on) { x.pin = !NOCHIP.includes(id) && pinnedCount(n) < pinMax(); x.on = true; }
  x.shown = true;
}
const Pane = {
  /** Chips on the strip now (pinned and on the chart), and whether it is full. */
  pinned(st) { return pinnedCount(st); },
  pinFull(st) { return pinnedCount(st) >= pinMax(); },
  /** Drawn or not, per indicator: what the chart shows. */
  drawn(st) { const out = {}; for (const id of IND_IDS) out[id] = !!(st.ind[id].on && st.ind[id].shown); return out; },
  /** { shown, hidden, on } counts for the button ("shown/on") and the menu. */
  counts(st) {
    let shown = 0, on = 0;
    for (const id of IND_IDS) if (st.ind[id].on) { on++; if (st.ind[id].shown) shown++; }
    return { shown, on, hidden: on - shown };
  },
  /*
   * The changes, each with a fixed result (review S1): the page works out what a click means from what it shows, then
   * applies the same absolute change to its own state and to the state read fresh from storage, so a tab never saves
   * the opposite of what it shows when another tab changed the same pane.
   */
  /** Put it on the chart, shown (a chip while the strip has room; one already on keeps its chip). A recent use. */
  add(st, id, recent) {
    if (!IND_IDS.includes(id)) return st;
    const n = copyPane(st);
    putOn(n, id);
    if (recent !== false) touch(n, id);
    n.restore = null;
    return n;
  },
  /** Show or hide one that is on the chart (a chip, or the menu's switch with `recent`). */
  setShown(st, id, shown, recent) {
    if (!IND_IDS.includes(id) || !st.ind[id].on) return st;
    const n = copyPane(st);
    n.ind[id].shown = !!shown; n.restore = null;
    if (recent) touch(n, id);
    return n;
  },
  /** Hide these (Hide all) and remember them for Restore. */
  hideIds(st, ids) {
    const list = cleanIdList(ids).filter(id => st.ind[id].on);
    if (!list.length) return st;
    const n = copyPane(st);
    for (const id of list) n.ind[id].shown = false;
    n.restore = list;
    return n;
  },
  /** Show these again (Restore). */
  showIds(st, ids) {
    const n = copyPane(st);
    for (const id of cleanIdList(ids)) putOn(n, id);              // shown here means shown after a reload too (review 2, N7)
    n.restore = null;
    return n;
  },
  /** What the switch, +, a Recent button mean now: add it when it is not on the chart, else show or hide it. */
  toggleOp(st, id) {
    if (!IND_IDS.includes(id)) return x => x;
    if (!st.ind[id].on || !st.ind[id].shown) return x => Pane.add(x, id);   // showing writes on and shown, whatever another tab did
    return x => Pane.setShown(x, id, false, true);
  },
  /** What Hide all means now: hide the shown ones, or with none shown bring back what it hid (Restore). */
  hideAllOp(st) {
    const ids = IND_IDS.filter(id => st.ind[id].on && st.ind[id].shown);
    if (ids.length) return x => Pane.hideIds(x, ids);
    const back = st.restore ? st.restore.filter(id => st.ind[id].on) : [];
    if (back.length) return x => Pane.showIds(x, back);
    return x => x;
  },
  toggle(st, id) { return Pane.toggleOp(st, id)(st); },
  hideAll(st) { return Pane.hideAllOp(st)(st); },
  /** The x: take it off the chart (added again, it gets a chip again while the strip has room). */
  remove(st, id) {
    if (!IND_IDS.includes(id)) return st;
    const n = copyPane(st);
    n.ind[id].on = false; n.ind[id].shown = true;
    if (n.restore) { n.restore = n.restore.filter(x => x !== id); if (!n.restore.length) n.restore = null; }
    return n;
  },
  /** Pin or unpin; pinning one that is on the chart while the strip is full is refused (the same state comes back). */
  pin(st, id, pinned) {
    if (!IND_IDS.includes(id) || NOCHIP.includes(id)) return st;   // no chip for it, ever
    const v = pinned === undefined ? !st.ind[id].pin : !!pinned;
    if (v && !st.ind[id].pin && st.ind[id].on && pinnedCount(st) >= pinMax()) return st;
    const n = copyPane(st);
    n.ind[id].pin = v;
    return n;
  },
  /** The footer button's label: "Hide all (n)", or "Restore" when Hide all left nothing shown. */
  hideLabel(st) {
    const c = Pane.counts(st);
    return c.shown ? 'Hide all (' + c.shown + ')' : st.restore && st.restore.some(id => st.ind[id].on) ? 'Restore' : 'Hide all (0)';
  },
};

/* Search: every word typed must be found in the name, the chip text or a short name ("vw", "ib", "pdh", "vol"). */
function searchIndicators(q) {
  const words = String(q || '').trim().toLowerCase().split(/\s+/).filter(Boolean);
  if (!words.length) return [];
  return INDICATORS.concat(COMING).filter(d => {
    const hay = (d.name + ' ' + d.short + ' ' + d.alias).toLowerCase();
    return words.every(w => hay.includes(w));
  });
}

function create(storage) {
  const raw = {
    get(k) { try { const s = storage && storage.getItem(k); return s === null || s === undefined ? null : JSON.parse(s); } catch (e) { return null; } },
    set(k, v) { try { if (storage) storage.setItem(k, JSON.stringify(v)); return true; } catch (e) { return false; } },
    has(k) { try { return !!storage && storage.getItem(k) !== null; } catch (e) { return false; } },
  };
  const obj = k => { const v = raw.get(k); return v && typeof v === 'object' && !Array.isArray(v) ? v : {}; };
  /* read fresh, change one field, write back */
  const patch = (k, field, value) => { const cur = obj(k); cur[field] = value; return raw.set(k, cur); };

  /* one-time carry-over from the 1.3 keys */
  function migrate() {
    if (!raw.has(KEYS.settings)) {
      const s = obj(OLD.settings), next = {};
      if (ROOTS.includes(s.root)) next.root = s.root;
      if (TFS.includes(s.tf)) next.tf = s.tf;
      if (GLIDES.includes(s.glide)) next.glide = s.glide;
      raw.set(KEYS.settings, next);
      if (!raw.has(OLD.indicators) && !raw.has(KEYS.indicators) && s.layers) raw.set(OLD.indicators, { [MAIN_PANE]: cleanIndicators(s.layers, DEFAULT_INDICATORS) });
    }
    if (!raw.has(KEYS.range)) {
      const r = obj(OLD.range), next = {};
      for (const root of ROOTS) { const n = parseRange(r[root]); if (n !== null) next[root] = n; }
      raw.set(KEYS.range, next);
    }
    /* 1.6.0: each pane saved by 1.4 to 1.5.3 carried over once (paneFromV1); panes never saved keep their defaults.
       A damaged live-indicators-v2 is carried over from v1 again rather than read as the defaults (review N3). */
    const v2 = raw.get(KEYS.indicators);
    if (!v2 || typeof v2 !== 'object' || isList(v2)) {             // none yet, or damaged (not JSON): carry v1 over (again)
      const v1 = raw.get(OLD.indicators);
      if (v1 && typeof v1 === 'object' && !isList(v1)) {
        const next = {};
        for (const paneId of Object.keys(v1)) if (paneId && v1[paneId] && typeof v1[paneId] === 'object' && !isList(v1[paneId])) next[paneId] = paneFromV1(v1[paneId], paneId);
        raw.set(KEYS.indicators, next);
      }
    }
    /* 1.14.0: the IB folded into Levels, once per pane saved before (migrateIb); the options first, so a write cut short
       is done again at the next start */
    const v2i = raw.get(KEYS.indicators);
    if (v2i && typeof v2i === 'object' && !isList(v2i)) {
      const allOpts = obj(KEYS.indicatorOptions);
      let moved = false;
      for (const paneId of Object.keys(v2i)) {
        const po = own(allOpts, paneId) && allOpts[paneId] && typeof allOpts[paneId] === 'object' && !isList(allOpts[paneId]) ? allOpts[paneId] : {};
        const m = migrateIb(v2i[paneId], po.levels);
        if (!m) continue;
        v2i[paneId] = m.pane; allOpts[paneId] = Object.assign({}, po, { levels: m.levels }); moved = true;
      }
      if (moved) { raw.set(KEYS.indicatorOptions, allOpts); raw.set(KEYS.indicators, v2i); }
    }
    /* 1.9.0 (review R1): the VWAP color the Colors panel kept in live-colors-v1 up to 1.8, copied once into the
       indicator colors, before the Colors panel (which no longer holds VWAP) writes that key again without it */
    const ic = cleanColors(obj(KEYS.indicatorColors), IND_COLOR_KEYS), oldVwap = cleanColors(obj(KEYS.colors), ['vwap']);
    if (!ic.vwap && oldVwap.vwap) raw.set(KEYS.indicatorColors, Object.assign(ic, oldVwap));
  }
  migrate();
  const paneOk = paneId => typeof paneId === 'string' && !!paneId && !Object.prototype.hasOwnProperty.call(Object.prototype, paneId);
  /* the indicator colors set by hand; before the first one, the VWAP color the Colors panel kept up to 1.8 */
  const savedIndColors = () => raw.has(KEYS.indicatorColors) ? cleanColors(obj(KEYS.indicatorColors), IND_COLOR_KEYS) : cleanColors(obj(KEYS.colors), ['vwap']);

  return {
    raw,
    /** { root, tf, glide, rangeMode } with defaults for anything missing or unknown. */
    settings() {
      const s = obj(KEYS.settings);
      return {
        root: ROOTS.includes(s.root) ? s.root : 'MNQ',
        tf: TFS.includes(s.tf) ? s.tf : 'm1',
        glide: GLIDES.includes(s.glide) ? s.glide : 'smooth',
        rangeMode: RANGE_MODES.includes(s.rangeMode) ? s.rangeMode : 'nt',
        grid: GRIDS.includes(s.grid) ? s.grid : 'off',
        room: roomOk(s.room) ? s.room : DEFAULT_ROOM,
        atr: cleanAtr(s.atr),
      };
    },
    setSetting(field, value) { return patch(KEYS.settings, field, value); },
    /** Whether a room right of price was picked (1.15.0): the workspace's 120 px default applies only when none was. */
    roomSaved() { return roomOk(obj(KEYS.settings).room); },
    /** Range bar size in ticks for a root: the saved one, else the default. */
    range(root) { const n = parseRange(obj(KEYS.range)[root]); return n !== null ? n : (DEFAULT_RANGE[root] || 20); },
    setRange(root, ticks) { const n = parseRange(ticks); if (n === null || !ROOTS.includes(root)) return false; return patch(KEYS.range, root, n); },
    /** One pane's indicator state (see Pane above): the saved one, else the pane's default. */
    pane(paneId) { return cleanPane(paneOk(paneId) ? obj(KEYS.indicators)[paneId] : null, paneId); },
    /** Drawn or not per indicator on a pane. */
    indicators(paneId) { return Pane.drawn(this.pane(paneId)); },
    /**
     * Change one pane: read the key fresh, apply `fn` (one of the Pane functions) to that pane's saved state and write it
     * back, so a change made in another tab (another pane, or another indicator on this one) is never undone.
     */
    updatePane(paneId, fn) {
      if (!paneOk(paneId) || typeof fn !== 'function') return false;
      const all = obj(KEYS.indicators);
      all[paneId] = fn(cleanPane(all[paneId], paneId));
      return raw.set(KEYS.indicators, all);
    },
    /** One indicator's options on one pane, e.g. indicatorOptions('main', 'vp') -> { session: 'full' }. */
    indicatorOptions(paneId, id) {
      const all = obj(KEYS.indicatorOptions), pane = own(all, paneId) ? all[paneId] : null;
      return cleanIndicatorOptions(id, own(pane, id) ? pane[id] : null);
    },
    /** Set one option of one indicator on one pane (read fresh, only that field written); false when not allowed. */
    setIndicatorOption(paneId, id, key, value) {
      if (!indicatorOptionAllowed(id, key, value) || typeof paneId !== 'string' || !paneId) return false;
      // fresh objects with no prototype, filled from own properties only: a pane id such as '__proto__' is a plain
      // key here, never Object.prototype (review S5)
      const all = Object.assign(Object.create(null), obj(KEYS.indicatorOptions));
      const saved = own(all, paneId) && all[paneId] && typeof all[paneId] === 'object' && !Array.isArray(all[paneId]) ? all[paneId] : null;
      const pane = Object.assign(Object.create(null), saved);
      pane[id] = Object.assign(cleanIndicatorOptions(id, own(pane, id) ? pane[id] : null), { [key]: value });
      all[paneId] = pane;
      return raw.set(KEYS.indicatorOptions, all);
    },
    /** The delta pane's height on one pane (1.7.0): its saved share of the chart height, else the default (0.2). */
    paneHeight(paneId, id) {
      if (!own(PANE_HEIGHTS, id)) return null;
      const all = obj(KEYS.paneHeights), pane = own(all, paneId) ? all[paneId] : null, v = own(pane, id) ? pane[id] : null, lim = PANE_HEIGHTS[id];
      return typeof v === 'number' && isFinite(v) && v >= lim.min && v <= lim.max ? v : lim.def;
    },
    /** Save it (read fresh, only this pane's field written; kept between the least and most); false when not allowed. */
    setPaneHeight(paneId, id, ratio) {
      if (!own(PANE_HEIGHTS, id) || typeof paneId !== 'string' || !paneId || typeof ratio !== 'number' || !isFinite(ratio)) return false;
      const lim = PANE_HEIGHTS[id], all = Object.assign(Object.create(null), obj(KEYS.paneHeights));   // no prototype: '__proto__' is a plain key
      const saved = own(all, paneId) && all[paneId] && typeof all[paneId] === 'object' && !Array.isArray(all[paneId]) ? all[paneId] : null;
      const pane = Object.assign(Object.create(null), saved);
      pane[id] = Math.round(Math.min(lim.max, Math.max(lim.min, ratio)) * 1000) / 1000;
      all[paneId] = pane;
      return raw.set(KEYS.paneHeights, all);
    },
    /** Every indicator color (INDICATOR_COLORS): the one set by hand, else the house default. */
    indicatorColors() {
      const s = savedIndColors(), out = {};
      for (const c of INDICATOR_COLORS) out[c.key] = s[c.key] || c.def;
      return out;
    },
    /** Set indicator colors ({ key: '#RRGGBB' }, read fresh, only these written); false when none is allowed. */
    setIndicatorColors(colors) {
      const set = cleanColors(colors, IND_COLOR_KEYS);
      if (!Object.keys(set).length) return false;
      return raw.set(KEYS.indicatorColors, Object.assign(savedIndColors(), set));
    },
    /** The absorption settings for a root and chart type (G1c): the file's defaults for anything not set by hand. */
    absorptionSettings(root, type) {
      const all = obj(KEYS.signals), a = own(all, 'abs') && own(all.abs, root) && own(all.abs[root], type) ? all.abs[root][type] : null, out = {};
      for (const k of Object.keys(ABS_SPEC)) { const v = own(a, k) ? cleanSpec(ABS_SPEC[k], a[k]) : null; out[k] = v !== null ? v : ENGINE.ABSORPTION_DEFAULTS[k]; }
      return out;
    },
    /** Set one absorption setting for a root and chart type (read fresh, only that field written); false when not allowed. */
    setAbsorptionSetting(root, type, key, value) {
      const n = own(ABS_SPEC, key) ? cleanSpec(ABS_SPEC[key], value) : null;
      if (n === null || !ROOTS.includes(root) || typeof type !== 'string' || !/^(range:\d{1,3}|[a-z]\d{1,2})$/.test(type)) return false;
      const all = obj(KEYS.signals), abs = own(all, 'abs') && all.abs && typeof all.abs === 'object' && !isList(all.abs) ? all.abs : {};
      const r = own(abs, root) && abs[root] && typeof abs[root] === 'object' && !isList(abs[root]) ? abs[root] : {};
      const t = own(r, type) && r[type] && typeof r[type] === 'object' && !isList(r[type]) ? r[type] : {};
      t[key] = n; r[type] = t; abs[root] = r; all.abs = abs;
      return raw.set(KEYS.signals, all);
    },
    /** The divergence settings (G1c): DeltaDivergenceSignal's defaults for anything not set by hand. */
    divergenceSettings() {
      const all = obj(KEYS.signals), d = own(all, 'div') ? all.div : null, out = {};
      for (const k of Object.keys(DIV_SPEC)) { const v = own(d, k) ? cleanSpec(DIV_SPEC[k], d[k]) : null; out[k] = v !== null ? v : ENGINE.DIVERGENCE_DEFAULTS[k]; }
      return out;
    },
    setDivergenceSetting(key, value) {
      const n = own(DIV_SPEC, key) ? cleanSpec(DIV_SPEC[key], value) : null;
      if (n === null) return false;
      const all = obj(KEYS.signals), d = own(all, 'div') && all.div && typeof all.div === 'object' && !isList(all.div) ? all.div : {};
      d[key] = n; all.div = d;
      return raw.set(KEYS.signals, all);
    },
    /** The bubbles' Auto floor (the session's top 1%) for a root: off unless switched on. */
    bubbleAuto(root) { const all = obj(KEYS.signals); return own(all, 'auto') && own(all.auto, root) && all.auto[root] === true; },
    setBubbleAuto(root, on) {
      if (!ROOTS.includes(root)) return false;
      const all = obj(KEYS.signals), a = own(all, 'auto') && all.auto && typeof all.auto === 'object' && !isList(all.auto) ? all.auto : {};
      if (on) a[root] = true; else delete a[root];
      all.auto = a;
      return raw.set(KEYS.signals, all);
    },
    /** The large-print floors { <root>: { rth, eth } } (the workspace's Time and Sales floors, one key for both). */
    largeFloors() { return cleanLargeFloors(obj(KEYS.floors)); },
    /** Set one floor ('rth' or 'eth') of one root, a whole number 1 to 100000 (read fresh, only that one written). */
    setLargeFloor(root, which, value) {
      const n = cleanFloor(value);
      if (n === null || !ROOTS.includes(root) || (which !== 'rth' && which !== 'eth')) return false;
      const all = obj(KEYS.floors), r = own(all, root) && all[root] && typeof all[root] === 'object' && !isList(all[root]) ? all[root] : {};
      r[which] = n; all[root] = r;
      return raw.set(KEYS.floors, all);
    },
    /** Whether a chart pane's price scale is locked (1.14.0, review D2): off unless switched on. */
    scaleLocked(paneId) { return paneOk(paneId) && obj(KEYS.scaleLock)[paneId] === true; },
    setScaleLocked(paneId, on) {
      if (!paneOk(paneId)) return false;
      const all = Object.assign(Object.create(null), obj(KEYS.scaleLock));
      if (on) all[paneId] = true; else delete all[paneId];
      return raw.set(KEYS.scaleLock, all);
    },
    /** Whether a chart pane fits its stop and target (Unreleased, Anthony 2026-11-02): on unless switched off, kept per chart
        the way the price scale lock is. */
    fitOrders(paneId) { return !(paneOk(paneId) && obj(KEYS.fitOrders)[paneId] === false); },
    setFitOrders(paneId, on) {
      if (!paneOk(paneId)) return false;
      const all = Object.assign(Object.create(null), obj(KEYS.fitOrders));
      if (on) delete all[paneId]; else all[paneId] = false;
      return raw.set(KEYS.fitOrders, all);
    },
    /** A chart pane's own room right of price, set by dragging its gap (1.39.2), or null: Settings' room applies. */
    paneRoom(paneId) { const v = paneOk(paneId) ? obj(KEYS.paneRoom)[paneId] : null; return roomOk(v) ? v : null; },
    setPaneRoom(paneId, px) {
      if (!paneOk(paneId) || (px !== null && !roomOk(px))) return false;
      const all = Object.assign(Object.create(null), obj(KEYS.paneRoom));
      if (px === null) delete all[paneId]; else all[paneId] = px;
      return raw.set(KEYS.paneRoom, all);
    },
    /** Every chart's own room dropped (1.39.2): a room picked in Settings sets every chart to it again. */
    clearPaneRooms() { return raw.set(KEYS.paneRoom, {}); },
    bracket(root) { return obj(KEYS.bracket)[root]; },
    /** The qty picked last for a root (1.10.0): a whole number 1 to 9, else 1. */
    qty(root) { const v = obj(KEYS.qty)[root]; return Number.isInteger(v) && v >= 1 && v <= 9 ? v : 1; },
    setQty(root, n) { if (!ROOTS.includes(root) || !Number.isInteger(n) || n < 1 || n > 9) return false; return patch(KEYS.qty, root, n); },
    /** The bracket preset picked for a root (1.10.0): see cleanBracketSel. */
    bracketSel(root) { return cleanBracketSel(obj(KEYS.bracketSel)[root]); },
    setBracketSel(root, v) { if (!ROOTS.includes(root)) return false; return patch(KEYS.bracketSel, root, cleanBracketSel(v)); },
    /** The bracket boxes' unit (1.10.0): 't' (ticks, the default) or 'pt' (points). */
    bracketUnit() { return raw.get(KEYS.bracketUnit) === 'pt' ? 'pt' : 't'; },
    setBracketUnit(u) { return raw.set(KEYS.bracketUnit, u === 'pt' ? 'pt' : 't'); },
    /** Set one bracket field ('stop' or 'target', whole ticks 0 to 100000; the page caps what it sends by ChartBridge's
        version, 200 before 0.3.7) for one root; the other field is kept. */
    setBracketField(root, field, ticks) {
      if (!ROOTS.includes(root) || (field !== 'stop' && field !== 'target') || !Number.isInteger(ticks) || ticks < 0 || ticks > 100000) return false;
      const all = obj(KEYS.bracket);
      const cur = all[root] && typeof all[root] === 'object' && !Array.isArray(all[root]) ? all[root] : {};
      cur[field] = ticks; all[root] = cur;
      return raw.set(KEYS.bracket, all);
    },
  };
}

/*
 * The order account when trading comes on (1.6.1, Anthony's ruling 2026-09-30: "the account I was using", not
 * Sim101). `allowed` is ChartBridge's list of trade accounts now; `wanted` is the account this tab is on: after a page
 * load the last one picked on this PC (live-account-v1 under the storage prefix), after a reconnect that keeps the
 * page the one it was on. It is used only when ChartBridge allows it now; otherwise None ('': DECISION 2026-10-14e, no
 * Sim101 fallback: nothing is sent until an account is picked), and `missed` names the account that could not be used,
 * for the note "Last account ... not available". '' wanted is None picked. Nothing about Armed is here: Armed is never
 * saved and is off after every load and every reconnect.
 */
function orderAccount(allowed, wanted) {
  const list = Array.isArray(allowed) ? allowed.filter(a => typeof a === 'string' && a) : [];
  const want = typeof wanted === 'string' ? wanted : '';
  if (want && list.includes(want)) return { account: want, missed: '' };
  return { account: '', missed: want };
}

/*
 * The ticket's daily reset (DECISION 2026-10-14e): ChartBridge puts the bot, the agents and the copier's leader on None in
 * the 17:00 to 18:00 ET break; the ticket's account is each page's own, so the page does the same to it. A pick made before
 * the latest 17:00 ET (New York time, daylight saving included) is reset once: to None when its account is flat with no
 * working order (busy(account) false), else kept with a note naming it. resetDay(ms): the New York date of the latest 17:00
 * ET at or before ms. ticketReset({ account, pickedAt, now, busy }): null when nothing is due (None already, or picked after
 * that 17:00), else { account ('' for None), kept, note }; the caller stamps the pick with now either way, so it runs once.
 */
const ET_PARTS = (() => { try { return new Intl.DateTimeFormat('en-US', { timeZone: 'America/New_York', hourCycle: 'h23', year: 'numeric', month: '2-digit', day: '2-digit', hour: '2-digit' }); } catch (e) { return null; } })();
function etDateHour(ms) {
  if (!ET_PARTS) return null;
  const o = {};
  for (const x of ET_PARTS.formatToParts(new Date(ms))) o[x.type] = x.value;
  return { date: o.year + '-' + o.month + '-' + o.day, hour: +o.hour % 24 };
}
function resetDay(ms) {
  const p = isFinite(ms) ? etDateHour(ms) : null;
  if (!p) return '';
  return p.hour >= 17 ? p.date : etDateHour(ms - (p.hour + 2) * 3600000).date;   // before 17:00: the day before (21:00 to 23:59 there, whatever daylight saving did)
}
function ticketReset(o) {
  const x = o || {}, acct = typeof x.account === 'string' ? x.account : '';
  if (!acct || !isFinite(x.now)) return null;
  const due = resetDay(x.now);
  if (!due || (isFinite(x.pickedAt) && x.pickedAt > 0 && (x.pickedAt > x.now || resetDay(x.pickedAt) === due))) return null;   // a pick "ahead" of now (the clock moved back): not due
  if (typeof x.busy === 'function' && x.busy(acct)) return { account: acct, kept: true, note: 'Daily reset (17:00 ET): the order ticket stays on ' + acct + ': it has a position or a working order there.' };
  return { account: '', kept: false, note: 'Daily reset (17:00 ET): the order ticket is on None (it was ' + acct + '): pick an account to trade.' };
}

/*
 * Named color presets (1.9.0), behind one small interface so a store shared by every PC (Anthony's choice; which
 * store is still to be decided) can replace this browser's storage without changing the page:
 *   list()                     -> Promise of { chart: [preset], indicator: [preset] }
 *   save(group, name, colors, ind) -> Promise of { lists, preset, replaced }; a preset of that name (any case) is
 *                              replaced. `ind` (chart presets only): the id of an indicator preset to bring with it,
 *                              refused when that preset is gone; none drops the link of a preset replaced
 *   rename(group, id, name)    -> Promise of { lists, preset }
 *   remove(group, id)          -> Promise of { lists }
 *   shared                     true when every PC sees the same presets
 * A preset is { id, name, colors } (a chart preset may add `ind`, its linked indicator preset's id; a link to one
 * deleted since is ignored); `colors` holds every key of its group (PRESET_GROUPS). Each call reads the store
 * fresh and changes one preset, so two tabs never undo each other's. A refused call rejects with an Error whose
 * message the page shows as it is.
 */
function cleanPresets(v) {
  const out = { chart: [], indicator: [] };
  for (const g of Object.keys(PRESET_GROUPS)) {
    const list = v && typeof v === 'object' && isList(v[g]) ? v[g] : [], names = new Set(), ids = new Set();
    for (const p of list) {
      if (!p || typeof p !== 'object' || typeof p.id !== 'string' || !p.id || ids.has(p.id)) continue;
      const name = presetName(p.name), colors = cleanColors(p.colors, PRESET_GROUPS[g]);
      if (g === 'indicator') for (const k of IND_COLOR_LATER) if (!colors[k]) colors[k] = INDICATOR_COLORS.find(c => c.key === k).def.toUpperCase();
      if (!name || names.has(name.toLowerCase()) || Object.keys(colors).length !== PRESET_GROUPS[g].length) continue;
      names.add(name.toLowerCase()); ids.add(p.id);
      const q = { id: p.id, name, colors };
      if (g === 'chart' && typeof p.ind === 'string' && p.ind && p.ind.length <= 64) q.ind = p.ind;   // its indicator preset
      out[g].push(q);
      if (out[g].length >= PRESET_MAX) break;
    }
  }
  return out;
}
function localPresetStore(storage) {
  const read = () => { try { const s = storage && storage.getItem(KEYS.presets); return cleanPresets(s ? JSON.parse(s) : null); } catch (e) { return cleanPresets(null); } };
  const write = v => { try { if (!storage) return false; storage.setItem(KEYS.presets, JSON.stringify(v)); return true; } catch (e) { return false; } };
  const fail = m => Promise.reject(new Error(m));
  const done = (all, extra) => write(all) ? Promise.resolve(Object.assign({ lists: all }, extra)) : fail('Not saved: this browser blocks site storage.');
  const newId = () => 'p' + Date.now().toString(36) + Math.random().toString(36).slice(2, 7);
  const taken = (list, name, id) => list.some(p => p.id !== id && p.name.toLowerCase() === name.toLowerCase());
  return {
    shared: false,
    list() { return Promise.resolve(read()); },
    save(group, name, colors, ind) {
      if (!own(PRESET_GROUPS, group)) return fail('Unknown preset group.');
      const n = presetName(name), c = cleanColors(colors, PRESET_GROUPS[group]);
      if (!n) return fail('Type a name for the preset first.');
      if (Object.keys(c).length !== PRESET_GROUPS[group].length) return fail('Not saved: a color is missing.');
      const all = read(), list = all[group], same = list.find(p => p.name.toLowerCase() === n.toLowerCase());
      if (group === 'chart' && ind && !all.indicator.some(p => p.id === ind)) return fail('That indicator preset is gone (deleted in another window).');
      const link = group === 'chart' && ind ? ind : null;          // the chart preset's indicator preset; none drops it
      if (same) { same.name = n; same.colors = c; if (link) same.ind = link; else delete same.ind; return done(all, { preset: same, replaced: true }); }
      if (list.length >= PRESET_MAX) return fail('This group holds ' + PRESET_MAX + ' presets: delete one to save another.');
      const p = { id: newId(), name: n, colors: c };
      if (link) p.ind = link;
      list.push(p);
      return done(all, { preset: p, replaced: false });
    },
    rename(group, id, name) {
      if (!own(PRESET_GROUPS, group)) return fail('Unknown preset group.');
      const n = presetName(name), all = read(), p = all[group].find(x => x.id === id);
      if (!p) return fail('That preset is gone (deleted in another window).');
      if (!n) return fail('Type a name for the preset first.');
      if (taken(all[group], n, id)) return fail('Another preset is already called ' + n + '.');
      p.name = n;
      return done(all, { preset: p });
    },
    remove(group, id) {
      if (!own(PRESET_GROUPS, group)) return fail('Unknown preset group.');
      const all = read();
      all[group] = all[group].filter(p => p.id !== id);
      return done(all, {});
    },
  };
}

/*
 * The stale feed (1.16.0, Anthony): a chart whose line is live but has had no trade for 10 s in RTH (09:30 to 16:00 ET) or
 * 60 s outside it says so. Times are bar time (New York wall clock stored as if UTC). Never while CME Globex is shut (its
 * daily break 17:00 to 18:00 ET, and Friday 17:00 to Sunday 18:00 ET), when no trade is due. Holidays are not known here.
 */
const STALE_RTH_S = 10, STALE_ETH_S = 60, RTH_FROM = 34200, RTH_TO = 57600;
const todOf = t => ((Math.floor(t) % 86400) + 86400) % 86400;
const weekdayOf = t => new Date(Math.floor(t) * 1000).getUTCDay();          // 0 Sunday ... 6 Saturday
/** RTH, 09:30 to 16:00 ET, Monday to Friday, at bar time t. */
function isRthEt(t) { const d = weekdayOf(t), s = todOf(t); return d >= 1 && d <= 5 && s >= RTH_FROM && s < RTH_TO; }
/** Whether CME Globex trades the index futures at bar time t (Sunday 18:00 to Friday 17:00 ET, less the 17:00 to 18:00 break). */
function globexOpen(t) {
  const d = weekdayOf(t), s = todOf(t);
  if (d === 6) return false;
  if (d === 0) return s >= 18 * 3600;
  if (s >= 17 * 3600 && s < 18 * 3600) return false;
  return !(d === 5 && s >= 17 * 3600);
}
/** The seconds a live line has been quiet when that is stale (quietMs since its last trade, at bar time t), else 0. */
function staleSeconds(quietMs, t) {
  if (!(quietMs > 0) || !isFinite(t) || !globexOpen(t)) return 0;
  const sec = Math.floor(quietMs / 1000);
  return sec >= (isRthEt(t) ? STALE_RTH_S : STALE_ETH_S) ? sec : 0;
}

/*
 * The page's clock (1.14.0, Anthony's item 9): the browser's monotonic clock (performance.now()) on a wall-clock base. The
 * base starts at performance.timeOrigin (the page load), and check() moves it to the PC's clock (Date.now()) whenever the
 * two differ by more than 50 ms, as ChartBridge re-anchors its own every 5 s: after Windows time sync steps the PC clock
 * the page follows within 5 s instead of showing a false "local -99 ms (PC clock behind)" until it reloads. now() stays
 * one addition (the live tick path's cost is unchanged), and every user of it (the local delay, the ticket link's
 * stamps) reads the same clock. Options: perfNow, wallNow (functions), origin (the first base), slackMs (50), everyMs (5000).
 */
const CLOCK_SLACK_MS = 50, CLOCK_EVERY_MS = 5000;
function pageClock(o) {
  const opt = o || {};
  const perf = opt.perfNow, wall = opt.wallNow;
  const slack = isFinite(opt.slackMs) ? +opt.slackMs : CLOCK_SLACK_MS, every = isFinite(opt.everyMs) ? +opt.everyMs : CLOCK_EVERY_MS;
  let base = typeof opt.origin === 'number' && isFinite(opt.origin) && opt.origin > 0 ? opt.origin : wall() - perf();
  let timer = null, steps = 0;
  const now = () => base + perf();
  /** Re-anchor when the page's clock and the PC's differ by more than slackMs: returns the step taken in ms (0: none). */
  function check() {
    const d = wall() - now();
    if (!(Math.abs(d) > slack)) return 0;
    base += d; steps++;
    return d;
  }
  return {
    now, check, everyMs: every, slackMs: slack,
    get steps() { return steps; },
    start(setIntervalFn) { if (timer === null) timer = (setIntervalFn || setInterval)(check, every); return this; },
    stop(clearIntervalFn) { if (timer !== null) (clearIntervalFn || clearInterval)(timer); timer = null; },
  };
}

/*
 * The feed delay split (1.24.0, build list #77): the feed delay is ChartBridge's receipt of a trade (rx, this PC's clock)
 * minus the exchange's time on it (u), so a PC clock that runs ahead reads as late data (2026-10-12: "feed 2435 ms" on the
 * laptop, 122 ms after a Windows time sync). ChartBridge 0.5.6 checks this PC's clock against a time server every 5 minutes
 * (hello's and the "pcClock" message's pcClock, nt8/PROTOCOL.md): offsetMs is the server's time minus this PC's, so the
 * clock's part of the feed delay is -offsetMs (the PC ahead: positive) and the real delay is feed + offsetMs. Each part is
 * rounded first, so the three numbers shown always add up ("2435 ms = clock +2310 ms, real 125 ms").
 * With no answer (an older ChartBridge, or no answer from the time server) the feed delay shows as before.
 * The warnings: "PC clock off by N s" from CLOCK_WARN_MS off; the feed in amber from REAL_WARN_MS of real delay and in red
 * from REAL_BAD_MS (ship Wi-Fi), never for the clock's part, and only once the clock is checked.
 */
const CLOCK_WARN_MS = 500, REAL_WARN_MS = 1000, REAL_BAD_MS = 3000;
/** pcClock as kept: { checked: true, offsetMs, rttMs, atUtcMs, server }, { checked: false, why, server }, or null (none sent). */
function pcClockOf(c) {
  if (!c || typeof c !== 'object') return null;
  const str = v => (typeof v === 'string' ? v.slice(0, 200) : '');
  if (c.checked === true && typeof c.offsetMs === 'number' && isFinite(c.offsetMs))
    return { checked: true, offsetMs: c.offsetMs, rttMs: isFinite(c.rttMs) ? +c.rttMs : null, atUtcMs: isFinite(c.atUtcMs) ? +c.atUtcMs : null, server: str(c.server) };
  if (c.checked === false) return { checked: false, why: str(c.why), server: str(c.server) };
  return null;
}
/** A delay in ms as the status line shows it: "<1 ms" under 1, "-40 ms (PC clock behind)" below 0 (no clock checked). */
function fmtDelay(v) { return v === null || v === undefined ? '-' : (v < 1 && v >= 0 ? '<1' : Math.round(v)) + ' ms' + (v < 0 ? ' (PC clock behind)' : ''); }
/** The feed delay and its parts: { feed, clock (ms this PC is ahead; null unchecked), real (null unchecked) }, or null. */
function feedSplit(feed, clock) {
  if (feed === null || feed === undefined || !isFinite(feed)) return null;
  const c = pcClockOf(clock);
  if (!c || !c.checked) return { feed, clock: null, real: null };
  const f = Math.round(feed), ahead = Math.round(-c.offsetMs) || 0;
  return { feed: f, clock: ahead, real: f - ahead };
}
const signedMs = v => (v > 0 ? '+' : '') + v + ' ms';
/** The status line's feed text: "2435 ms = clock +2310 ms, real 125 ms" with the clock checked, else fmtDelay. */
function feedText(feed, clock) {
  const s = feedSplit(feed, clock);
  if (!s) return '-';
  if (s.real === null) return fmtDelay(feed);
  return s.feed + ' ms = clock ' + signedMs(s.clock) + ', real ' + s.real + ' ms';
}
/** The same when the line has no room for the split: "125 ms real" (the split goes in the tooltip), else fmtDelay. */
function feedShort(feed, clock) {
  const s = feedSplit(feed, clock);
  if (!s) return '-';
  return s.real === null ? fmtDelay(feed) : s.real + ' ms real';
}
/** The feed's warning colour: 'bad' (red) from REAL_BAD_MS of real delay, 'warn' (amber) from REAL_WARN_MS, else ''. Only
    with the clock checked: unchecked, a late number may be the clock's. */
function feedLevel(feed, clock) {
  const s = feedSplit(feed, clock);
  if (!s || s.real === null) return '';
  return s.real >= REAL_BAD_MS ? 'bad' : s.real >= REAL_WARN_MS ? 'warn' : '';
}
/** "PC clock off by 2.3 s" when the checked clock is CLOCK_WARN_MS or more off, else ''. */
function clockWarn(clock) {
  const c = pcClockOf(clock);
  if (!c || !c.checked || !(Math.abs(c.offsetMs) >= CLOCK_WARN_MS)) return '';
  return 'PC clock off by ' + (Math.abs(c.offsetMs) / 1000).toFixed(1) + ' s';
}
/** The tooltip's lines about the clock: what was checked and when (fmtTime: UTC ms to text), or why it was not; '' when
    ChartBridge sent nothing (before 0.5.6). */
function clockNote(clock, fmtTime) {
  const c = pcClockOf(clock);
  if (!c) return '';
  if (!c.checked) return 'PC clock not checked' + (c.why ? ': ' + c.why : '') + '. The feed delay includes any error of this PC\'s clock.';
  const ahead = Math.round(-c.offsetMs) || 0;
  const when = c.atUtcMs !== null && typeof fmtTime === 'function' ? ' at ' + fmtTime(c.atUtcMs) : '';
  let t = 'PC clock: ' + (ahead === 0 ? 'right' : Math.abs(ahead) + ' ms ' + (ahead > 0 ? 'ahead of' : 'behind')) + (ahead === 0 ? ' by ' : ' ') + (c.server || 'the time server') +
    ' (checked by ChartBridge' + when + (c.rttMs !== null ? ', round trip ' + Math.round(c.rttMs) + ' ms' : '') + '). Feed = clock + real delay; amber from ' +
    REAL_WARN_MS / 1000 + ' s of real delay, red from ' + REAL_BAD_MS / 1000 + ' s.';
  if (clockWarn(c)) t += '\n' + clockWarn(c) + ': Windows can fix it (Settings, Time and language, Date and time, Sync now).';
  return t;
}

/** Runs fn after `ms` of quiet; flush() runs a waiting call now (on commit, or when the page is closing). */
function debounce(fn, ms) {
  let timer = null, args = null;
  const run = () => { timer = null; const a = args; args = null; if (a) fn.apply(null, a); };
  const d = function () { args = arguments; if (timer) clearTimeout(timer); timer = setTimeout(run, ms); };
  d.flush = () => { if (timer) { clearTimeout(timer); run(); } };
  d.cancel = () => { if (timer) clearTimeout(timer); timer = null; args = null; };
  return d;
}

api = { LOAD_WAIT_S, staleSeconds, isRthEt, globexOpen, STALE_RTH_S, STALE_ETH_S, pageClock, CLOCK_SLACK_MS, CLOCK_EVERY_MS, CLOCK_WARN_MS, REAL_WARN_MS, REAL_BAD_MS, pcClockOf, fmtDelay, feedSplit, feedText, feedShort, feedLevel, clockWarn, clockNote, ABS_SPEC, DIV_SPEC, cleanSpec, chartType, cleanLargeFloors, NOCHIP, IND_COLOR_LATER, create, debounce, orderAccount, resetDay, ticketReset, cleanBracketSel, BRACKET_SELS, localPresetStore, cleanPresets, presetName, cleanColors, INDICATOR_COLORS, IND_COLOR_KEYS, PRESET_GROUPS, presetSame, presetGround, PRESET_MAX, PRESET_NAME_MAX, parseRange, clampRange, cleanIndicators, cleanIndicatorOptions, indicatorOptionAllowed, INDICATOR_OPTIONS, MA_LENS, studiesOf, PANE_HEIGHTS, cleanPane, defaultPane, paneFromV1, Pane, searchIndicators, KEYS, OLD, ROOTS, TFS, GLIDES, RANGE_MODES, GRIDS, ROOMS, DEFAULT_ROOM, ROOMS_WS, DEFAULT_ROOM_WS, ROOM_MIN, ROOM_MAX, roomOk, HISTORY_DAYS, DEFAULT_DAYS, daysFor, ATR_MIN, ATR_MAX, DEFAULT_ATR, cleanAtr,
  DEFAULT_RANGE, INDICATORS, COMING, CATEGORIES, RECENT_MAX, PIN_MAX: 10, LEVEL_LINES, migrateIb, DEFAULT_INDICATORS, NEW_PANE_INDICATORS, MAIN_PANE, RANGE_MIN, RANGE_MAX };
return api;
});


/*
 * ChartLive: the live chart as a mountable piece. The workspace (live/index.html, served by ChartBridge) mounts every
 * chart with it:
 *   ChartLive.mount(container, { wsUrl, feed, view, trade, paneId, storagePrefix, onStatus, brand, ... })  ->  { destroy(), chart, element, paneId, ... }
 * live/EMBED.md lists the files a host loads and what each option does. Everything a chart needs is kept inside
 * the element it creates in `container` (class chart-live, element ids prefixed per mount); the only listeners on
 * document or window are removed again by destroy(), with the timers and the WebSocket. 1.22.0: the standalone page
 * (live/single.html, booted with data-mount="page") is gone; every chart is a mounted one.
 */
if (typeof document !== 'undefined') (() => {
'use strict';
const CE = window.ChartEngine, U = CE.util, BB = window.BarBuilder, BarBuilder = BB.BarBuilder, OT = window.OrderTicket, LP = window.LivePrefs;
const SESSION = 18 * 3600;
const ROOTS = LP.ROOTS;
const TF = {
  s15: { mode: 'time', sec: 15, label: '15s' }, s30: { mode: 'time', sec: 30, label: '30s' },
  m1: { mode: 'time', sec: 60, label: '1m' }, m5: { mode: 'time', sec: 300, label: '5m' },
  m15: { mode: 'time', sec: 900, label: '15m' }, h1: { mode: 'time', sec: 3600, label: '1h' },
  range: { mode: 'range', sec: 30, label: 'Range' },
  // 1.15.0: NinjaTrader's own bars from ChartBridge 0.3.7 (htf / htfBar), not built here
  h4: { mode: 'htf', htf: '4h', sec: 4 * 3600, label: '4h' }, d1: { mode: 'htf', htf: '1D', sec: 86400, label: '1D' },
  w1: { mode: 'htf', htf: '1W', sec: 7 * 86400, label: '1W' },
};
const SESSION_LEAD_S = 6 * 3600;   // 1.61.2: 18:00 ET to the next day's 00:00, a 1D or 1W fill's placement
const GLIDE = { smooth: { candle: 55, fit: 120, follow: 110 }, fast: { candle: 20, fit: 60, follow: 60 }, off: { candle: 0, fit: 0, follow: 0 } };
/* One clock for the whole page (every chart, the workspace, the ticket link's stamps): it follows Windows clock fixes. */
const PAGE_CLOCK = window.ChartLivePageClock || (window.ChartLivePageClock = LP.pageClock({ perfNow: () => performance.now(), wallNow: () => Date.now(), origin: performance.timeOrigin }).start());
const EMBED_PREFIX = 'embed:';            // storage prefix when a host passes none (live/EMBED.md)
let mountCount = 0;
/* The "/" key opens the Indicators menu of the chart under the mouse (1.6.0): each mounted chart notes when the pointer
   is over it. */
let hoverRoot = null;
const mountedRoots = new Set();
/* Charts on one page that share a storage prefix follow each other's account pick (review 2, N6). */
const accountPeers = new Set();
/* Charts on one page that share a storage prefix take a change of the signals' settings or floors at once (G1c). */
const signalPeers = new Set();

/*
 * Trading hotkeys (1.11.0): the one keydown handler, so a later page with several charts can use it for its execution
 * chart. `o.keys()` gives the hotkeys in use ({ buy: 'Alt+B', ... }), `o.actions` the function each one calls (the very
 * functions the order bar's buttons call), `o.root` the chart's element, `o.busy()` whether a menu or dialog of the
 * page is open. Nothing fires while the focus is in a box (input, textarea, select, editable), while a menu or dialog is
 * open, while the focus is outside this chart (a host's own fields), on a key the chart reads as its own, or after
 * another handler took the key. A hotkey that matches calls preventDefault, so the browser does not act on it too;
 * a held key's repeats (e.repeat) never fire an action.
 * 1.16.0: `o.resolve(combo)` and `o.run(id)` in place of keys and actions give a page its other keys (the workspace's Merge,
 * Order Strategy and entry-type keys) under these very rules.
 */
function hotkeyHandler(o) {
  return e => {
    if (e.defaultPrevented || e.isComposing) return;
    const combo = OT.hotkeyCombo(e);
    const id = typeof o.resolve === 'function' ? o.resolve(combo) : OT.hotkeyAction(o.keys(), combo);
    const act = !id ? null : typeof o.run === 'function' ? () => o.run(id) : o.actions[id];
    if (!id || typeof act !== 'function') return;
    const a = document.activeElement;
    /* Close and Flatten all always work while a menu or popover is open (review D2), even from one of its boxes when the
       combo types nothing there (Ctrl or Alt, or an F-key); never while the PIN pad asks */
    const urgent = (id === 'close' || id === 'flattenAll') && !document.querySelector('.cb-pin');
    const inBox = a && (a.isContentEditable || /^(INPUT|TEXTAREA|SELECT)$/.test(a.tagName));
    const popBox = inBox && urgent && (e.ctrlKey || e.altKey || /^F([1-9]|1[0-9]|2[0-4])$/.test(e.key)) && !!a.closest('.ind-panel, .chip-pop, .ce-theme-panel, .set-panel, .more-menu, .ind-chip-list, .ws-pop');
    if (inBox && !popBox) {
      // Close and Flatten all say why nothing happened (1.12.0, the 1.11.0 review); the box keeps the key
      if (urgent && !e.repeat && typeof o.ignored === 'function' && o.root.contains(a)) o.ignored(id);
      return;
    }
    const onBody = !a || a === document.body || a === document.documentElement;
    if (!onBody && !o.root.contains(a)) return;
    if ((!urgent && o.busy()) || OT.isChartKey(e)) return;
    e.preventDefault();
    if (e.repeat) return;
    act();
  };
}

/* A Close or Flatten all key pressed while a box has the focus fires nothing and says so (1.12.0). */
const HOTKEY_IN_BOX = 'Hotkey ignored: a box has the focus.';

const esc = s => String(s).replace(/[&<>"']/g, c => ({ '&': '&amp;', '<': '&lt;', '>': '&gt;', '"': '&quot;', "'": '&#39;' }[c]));

/* The chart's markup. `p` prefixes every id (one prefix per mount). A chart has no order bar of its own (1.22.0: that was
   the single chart page's). 1.16.0 (Anthony): no text inside a chart (no legend), a small badge instead (the corner of the
   chart, or wherever its host puts it): ARMED while its orders are live (o.hosted: a host that trades through the chart),
   and the connection when it is not LIVE or the feed has gone quiet. */
function markup(p, o) {
  const brand = !o.brand ? '' : `
    <div class="brand">
      <div class="logo" aria-hidden="true">
        <svg width="17" height="17" viewBox="0 0 24 24" fill="none" stroke="#E2C687" stroke-width="2"><path d="M7 4v16M17 4v16"/><rect x="4.5" y="8" width="5" height="7" rx="1"/><rect x="14.5" y="6" width="5" height="9" rx="1"/></svg>
      </div>
      <div class="brand-text"><span class="wordmark">The Desk</span><span class="page-name">Live chart</span></div>
    </div>
`;
  const rangeModeSel = `<select class="acct-sel range-mode" id="${p}rangeMode" title="NinjaTrader: every bar is exactly the range, like NinjaTrader's Range bars (a jump is filled with bars at prices that may not have traded). Traded prices only: a jump opens the next bar at the traded price, so a bar can end short of the range.">
          <option value="nt">NinjaTrader</option><option value="traded">Traded prices only</option></select>`;
  return `
  <header class="bar">${brand}
    <div class="seg" id="${p}symSeg" role="group" aria-label="Instrument">
      <button type="button" data-v="MNQ">MNQ</button>
      <button type="button" data-v="NQ">NQ</button>
      <button type="button" data-v="MES">MES</button>
      <button type="button" data-v="ES">ES</button>
    </div>

    <div class="group acct-pick" id="${p}acctWrap" hidden>
      <label class="glabel" for="${p}acctPick">Account</label>
      <select class="acct-sel acct-compact" id="${p}acctPick" title="The chart marks this account's fills"></select>
    </div>

    <div class="group">
      <span class="glabel" id="${p}tfLabel">Bars</span>
      <div class="seg" id="${p}tfSeg" role="group" aria-labelledby="${p}tfLabel">
        <button type="button" data-v="s15">15s</button>
        <button type="button" data-v="s30">30s</button>
        <button type="button" data-v="m1">1m</button>
        <button type="button" data-v="m5">5m</button>
        <button type="button" data-v="m15">15m</button>
        <button type="button" data-v="h1">1h</button>
        <button type="button" data-v="range">Range</button>
      </div>
      <span class="range-box" id="${p}rangeBox" hidden><label class="range-box" for="${p}rangeTicks"><input id="${p}rangeTicks" type="number" min="1" max="400" step="1" inputmode="numeric"><span id="${p}rangeUnit">ticks</span></label>
        <label class="glabel" for="${p}rangeMode">Range style</label>
        ${rangeModeSel}</span>
    </div>

    <div class="group ind-group">
      <div class="ind" id="${p}indWrap" data-pane="${esc(o.paneId)}">
        <button type="button" class="btn ind-btn" id="${p}indBtn" aria-expanded="false" aria-controls="${p}indPanel" aria-haspopup="dialog" title="Indicators on this chart (/ with the mouse over the chart)">Indicators <span class="ind-count" id="${p}indCount"></span><span class="ind-caret" aria-hidden="true"></span></button>
        <div class="ind-panel${o.sideGears ? ' side-gears' : ''}" id="${p}indPanel" role="dialog" aria-label="Indicators on this chart" hidden>
          <div class="ind-head"><span class="ind-title">Indicators</span><span class="ind-sum" id="${p}indSum"></span></div>
          <div class="ind-search">
            <label class="visually-hidden" for="${p}indQ">Search indicators</label>
            <input id="${p}indQ" type="text" placeholder="Search: vwap, ib, pdh, profile" autocomplete="off" spellcheck="false" data-f="q">
            <kbd aria-hidden="true" title="Press / with the mouse over the chart to open this menu">/</kbd>
          </div>
          <div class="visually-hidden" id="${p}indLive" role="status" aria-live="polite"></div>
          <div class="ind-body" id="${p}indBody"></div>
          <div class="ind-sep"></div>
          <div class="ind-foot"><button type="button" class="btn" id="${p}indHideAll" data-f="hideall"></button><button type="button" class="btn ind-levels" id="${p}indLevels" title="My levels: the market's drawings, their style, and the layers this chart shows" hidden>My levels</button></div>
        </div>
      </div>
      <div class="ind-chips" id="${p}indChips" role="group" aria-label="Pinned indicators: click one for its settings and switch"></div>
    </div>

    <div class="group" role="group" aria-label="Drawing tools">
      <button type="button" class="btn" id="${p}toolTrend" aria-pressed="false" title="Trend line: click two points or drag">Trend line</button>
      <button type="button" class="btn" id="${p}toolHline" aria-pressed="false" title="Horizontal line: click a price">Price line</button>
      <button type="button" class="btn" id="${p}toolProfile" aria-pressed="false" title="Profile: drag across a move for its volume at each price, POC and value area (this chart only, never saved; Escape or its x clears it)">Profile</button>
      <button type="button" class="btn" id="${p}clearDraw" title="Remove all drawings on this instrument">Clear</button>
      <button type="button" class="btn" id="${p}levelsBtn" title="My levels: every drawing of this market, its layer, label and style">Levels</button>
    </div>

    <div class="group">
      <span class="glabel" id="${p}glideSegLabel">Glide</span>
      <div class="seg sans" id="${p}glideSeg" role="group" aria-labelledby="${p}glideSegLabel">
        <button type="button" data-v="smooth">Smooth</button>
        <button type="button" data-v="fast">Fast</button>
        <button type="button" data-v="off">Off</button>
      </div>
    </div>

    <span id="${p}colorsHost"></span>
    <button type="button" class="btn" id="${p}resetBtn">Reset view</button>
  </header>
  <div class="alert" id="${p}alertBar" role="alert" hidden>
    <span class="alert-title">ChartBridge</span><span class="alert-text" id="${p}alertText"></span>
    <button type="button" class="btn" id="${p}alertClose">Dismiss</button>
  </div>

  <main class="stage">
    <div class="chart-box" id="${p}chart" aria-label="Live candlestick chart. Arrow keys pan, plus and minus zoom, End jumps to live, A fits the price axis, Delete removes the selected drawing."></div>
    <div class="ch-badge" id="${p}badge" role="status" aria-live="polite">${o.hosted ? `<span class="pill armed" id="${p}bArmed" hidden>ARMED</span>` : ''}<span class="pill" id="${p}bConn" hidden></span></div>
    <div class="notice" id="${p}notice" hidden>
      <h2 id="${p}noticeTitle">Waiting for ChartBridge</h2>
      <p id="${p}noticeText">Start NinjaTrader with the ChartBridge add-on compiled, then this page connects on its own.</p>
    </div>
  </main>

  <footer class="status" aria-live="off">
    <span>feed <b id="${p}dFeed">-</b></span><span class="sep">·</span>
    <span>local <b id="${p}dLocal">-</b></span><span class="sep">·</span>
    <span id="${p}fps">-</span><span class="sep">·</span>
    <span id="${p}ticksSeen">0 ticks</span>
    <span class="ibnote" id="${p}ibNote" hidden></span>
    <span class="ibnote" id="${p}vpNote" hidden></span>
    <span class="ibnote" id="${p}rangeNote" hidden></span>
    <span class="msg" id="${p}statusMsg"></span>
    <span class="ro" id="${p}statusRo">Read only. Orders are placed in NinjaTrader. Live CME data is for this screen only.</span>
  </footer>
`;
}

/* Storage that puts `prefix` in front of every key (LivePrefs and the chart only use getItem and setItem). */
function prefixedStorage(storage, prefix) {
  if (!storage || !prefix) return storage;
  return { getItem: k => storage.getItem(prefix + k), setItem: (k, v) => storage.setItem(prefix + k, v) };
}

/**
 * Mount a live chart in `container`. Options (live/EMBED.md):
 *   wsUrl          ChartBridge WebSocket URL (a string). Required unless `feed` is given.
 *   paneId         key for this chart's indicators and drawings (default 'main').
 *   storagePrefix  put in front of every storage key (default 'embed:'; the workspace uses '', the keys the single chart
 *                  page used until 1.22.0).
 *   onStatus       called with { state, paneId, root, attempt } on every connection state change
 *                  (state: 'connecting', 'loading', 'live' or 'offline').
 *   brand          show The Desk logo and "Live chart" in the toolbar (default false).
 *   presetStore    where the Colors panel's named presets live (1.9.0): an object with LivePrefs.localPresetStore's
 *                  interface (list, save, rename, remove, shared). Default: this browser's storage, under the prefix.
 * Added for the workspace (live/index.html, E2a); each is optional and changes nothing when left out:
 *   feed           a ChartFeed hub (live/feed.js): the chart takes its instrument's data from the window's one connection
 *                  for that instrument instead of opening its own WebSocket (wsUrl is then not needed).
 *   view           { root, tf, range }: the chart's own instrument, bars and range size. The chart starts on them and
 *                  never saves them under the prefix (the host keeps them, onView tells it of a change).
 *   onView         called with { root, tf, range } when the chart's instrument, bars or range size change.
 *   toolbar        false: the chart's toolbar is not shown; the host shows its own header with the chart's Indicators
 *                  button (the returned `indicators` element) and calls setView, chart.setTool, chart.reset.
 *   onColors       called after the Colors panel or an indicator gear changed a color (the host refreshes its other charts).
 *   compact        true: for a small panel. The legend is at most 2 lines (no source line, no LIVE pill, no bar time; the
 *                  prices by importance) and the status line shows only while it carries a note (no delays, fps, ticks).
 *   moveExact      the reset build, item 13c (the Profile tool): fn({ root, from, to, tick }) -> { whole: true, rows:
 *                  [[price, volume], ...] } or a Promise of it, the volume at each price for the span [from, to) (bar time)
 *                  when the page can answer for the whole span (ChartBridge's per minute session table); the profile then
 *                  says EXACT. Left out, or any other answer: ESTIMATED from the chart's 1 minute bars (the engine's
 *                  setMoveSource, README "Move profile").
 * The returned object then also has setView(view), view(), refreshSettings() (Glide and Range style read again from
 * storage), refreshColors() (the colors read again from storage), `indicators` and `colors` (the Indicators and Colors
 * elements, for a host to place).
 * A mounted chart never sends an order itself, whatever the options say: no GET /session, no auth, no order messages
 * ever, no order bar, no Armed switch. With `trade` its Shift+click, Ctrl+click, drags and x go to the host, which sends
 * them through its own TradeCore with every check (the workspace's ticket); without it they do nothing.
 */
function mount(container, options) {
  const opt = options || {};
  if (!container || container.nodeType !== 1) throw new Error('ChartLive.mount needs a container element');
  const FEED = opt.feed && typeof opt.feed.open === 'function' ? opt.feed : null;   // the window's shared data (live/feed.js)
  if (!opt.wsUrl && !FEED) throw new Error('ChartLive.mount needs options.wsUrl');
  if (!FEED && typeof opt.wsUrl !== 'string') throw new Error('ChartLive.mount needs options.wsUrl as a string (since chart 1.22.0 not a function or a promise)');
  const VIEW = opt.view && typeof opt.view === 'object' ? opt.view : null;           // the host keeps root, tf and range
  const SLIM = opt.toolbar === false;                                               // the host shows its own header
  const COMPACT = opt.compact === true;                                             // a small panel: notes only on the status line
  const onView = typeof opt.onView === 'function' ? opt.onView : null;
  const onColors = typeof opt.onColors === 'function' ? opt.onColors : null;
  const PANE = typeof opt.paneId === 'string' && opt.paneId ? opt.paneId : LP.MAIN_PANE;
  const PREFIX = typeof opt.storagePrefix === 'string' ? opt.storagePrefix : EMBED_PREFIX;
  const onStatus = typeof opt.onStatus === 'function' ? opt.onStatus : null;
  const WS_URL = opt.wsUrl;
  const p = 'chart-live-' + (++mountCount) + '-';

  /* ---------------- this chart's element, lookups, and everything destroy() undoes */
  const rootEl = document.createElement('div');
  rootEl.className = 'chart-live' + (SLIM ? ' slim' : '') + (COMPACT ? ' compact' : '');
  // hosted: a host that trades through the chart (the workspace) gets the ARMED pill in the badge; a read-only mount none
  const hostTrades = !!opt.trade && ['place', 'move', 'cancel'].every(k => typeof opt.trade[k] === 'function');
  rootEl.innerHTML = markup(p, { brand: !!opt.brand, paneId: PANE, sideGears: SLIM, hosted: hostTrades });
  container.appendChild(rootEl);
  const els = {};
  for (const el of rootEl.querySelectorAll('[id]')) if (el.id.startsWith(p)) els[el.id.slice(p.length)] = el;
  const $ = id => els[id] || null;
  let destroyed = false;
  const cleanups = [];                                   // document and window listeners, intervals
  const listen = (target, type, fn) => { target.addEventListener(type, fn); cleanups.push(() => target.removeEventListener(type, fn)); };
  /* the chip settings popover (1.14.0; see openPop), made up front: the chips are drawn before the menu's code runs */
  const chipPop = document.createElement('div');
  chipPop.className = 'ind-set chip-pop'; chipPop.id = p + 'chipPop'; chipPop.setAttribute('role', 'dialog'); chipPop.hidden = true;
  let popId = null;
  const every = (fn, ms) => { const id = setInterval(fn, ms); cleanups.push(() => clearInterval(id)); };
  const timers = new Set();                              // one-off timers (cancel all pacing)
  const later = (fn, ms) => { const id = setTimeout(() => { timers.delete(id); fn(); }, ms); timers.add(id); };

  /* Saved choices: read once here, written one field at a time as they change (LivePrefs above). */
  const prefs = LP.create(prefixedStorage((() => { try { return window.localStorage; } catch (e) { return null; } })(), PREFIX));
  let IS = prefs.pane(PANE);                            // this pane's indicators (LivePrefs.Pane): on the chart, shown, pinned
  const S = Object.assign(prefs.settings(), { layers: LP.Pane.drawn(IS), options: Object.fromEntries(Object.keys(LP.INDICATOR_OPTIONS).map(id => [id, prefs.indicatorOptions(PANE, id)])) });   // layers: what is drawn; options: every indicator's (1.34.0: the studies' too)
  /* 1.15.0: a host's charts (the workspace) take the room right of 120 px until one is picked */
  const roomOf = s => (prefs.roomSaved() ? s.room : LP.DEFAULT_ROOM_WS);
  /* 1.39.2 (Anthony 2026-10-27: "the others should stay fixed when I am dragging on one chart"): this chart's own room when
     its gap was dragged, else Settings' */
  const roomFor = s => { const own = prefs.paneRoom(PANE); return own !== null ? own : roomOf(s); };
  S.room = roomFor(S);
  const ranges = {};
  for (const r of ROOTS) ranges[r] = prefs.range(r);
  if (VIEW) {                                            // the host's own view: nothing of it is saved here
    if (ROOTS.includes(VIEW.root)) S.root = VIEW.root;
    if (LP.TFS.includes(VIEW.tf)) S.tf = VIEW.tf;
    const n = LP.parseRange(VIEW.range);
    if (n !== null) ranges[S.root] = n;
  }
  const saveSetting = k => { if (!(VIEW && (k === 'root' || k === 'tf'))) prefs.setSetting(k, S[k]); };
  const saveRange = (root, n) => { if (!VIEW) prefs.setRange(root, n); };
  const viewChanged = () => { if (DW) DW.retf(); if (onView) { try { onView({ root: S.root, tf: S.tf, range: ranges[S.root] }); } catch (e) { setTimeout(() => { throw e; }); } } };
  /* Drawings are kept per pane and instrument; the main pane keeps the key the standalone page always used. */
  const drawingsKey = root => 'live-drawings-v1-' + (PANE === LP.MAIN_PANE ? '' : PANE + '-') + root;
  const store = {                                  // single-value keys (fill account, drawings), try/catch inside
    get(k, d) { const v = prefs.raw.get(k); return v === null ? d : v; },
    set(k, v) { prefs.raw.set(k, v); },
  };
  /* 1.62.0, drawings across charts (live/drawings.js): The Desk keeps them, one set a market (NQ and MNQ one), so every
     chart, pane and PC of the market shows the same; this browser's copy stays as the fallback and the first upload */
  const DWC = typeof window !== 'undefined' && window.DeskDrawings ? window.DeskDrawings : null;
  let dwPanel = null, dwChip = null, dwSets = null;   // 1.66.1: the set chip and the Sets checklist
  /* 1.66.0, layers per chart (Anthony 2026-12-03): this chart's own on and off for each layer, and the layer its new drawings
     go to, kept by a host with its layout (opt.drawLayers, opt.onDrawLayers: the workspace's panel) or else in this page's
     storage; every chart of the page shares one copy of the market's drawings (DeskDrawings.pageHub), so a move on one
     chart is on the others at once */
  const onDrawLayers = typeof opt.onDrawLayers === 'function' ? opt.onDrawLayers : null;
  const drawViewKey = 'live-draw-layers-v1' + (PANE === LP.MAIN_PANE ? '' : '-' + PANE);
  const DW = DWC ? DWC.createStore({
    root: null,
    hub: DWC.pageHub ? DWC.pageHub() : undefined,
    tf: () => drawTf(),                                   // 1.66.0: a plain drawing shows on its own timeframe only
    view: onDrawLayers ? opt.drawLayers : store.get(drawViewKey, null),
    onView: v => { if (onDrawLayers) { try { onDrawLayers(v); } catch (e) { setTimeout(() => { throw e; }); } } else store.set(drawViewKey, v); },
    onShown: list => { chart.setDrawings(list, { keep: true }); store.set(drawingsKey(D.root), list); if (dwPanel) dwPanel.refresh(); if (dwSets) dwSets.refresh(); },
    onState: w => { if (w) setStatus(w, 'warn'); else if (/^Drawings: /.test($('statusMsg').textContent)) setStatus('', ''); },
  }) : null;
  /* 1.66.0: a chart's new drawings go to its own choice, else "This chart only" (the default layer: plain, this timeframe);
     the one choice every chart shared before 1.66.0 ('live-draw-layer') is no longer read, so nothing is shared unasked */
  const drawLayerNow = () => (DW ? DW.drawLayer() : 'My levels');
  /* 1.66.0: the timeframe a drawing records ("Drawn on"): a Range chart with its size (range40), so a Range 20 and a Range 40
     chart are two charts for "This chart only" (Anthony's rule: "stays on the chart you drew it on") */
  function drawTf() { return S.tf === 'range' ? 'range' + ranges[S.root] : S.tf; }
  /* 1.63.0, the setup tag on a fill (live/fill-tags.js): The Desk's tag of the fill's trade on hover, its fix on a click */
  const FTC = typeof window !== 'undefined' && window.FillTags ? window.FillTags : null;
  const FT = FTC ? FTC.createStore({}) : null;
  let ftMenu = null;
  let drawnMarks = [];                                 // the fills drawn now (not a group's): the tag's hover finds them
  function loadTags() {
    if (!FT || !D.root) return;
    const bs = chart.bars();
    if (!bs.length) return;
    FT.load(D.root, FTC.windowOf(bs[0].t, bs[bs.length - 1].t));
  }

  /* exchange clock: New York wall time as bar-time seconds; the offset is refreshed every minute */
  let etOffset = U.zoneSeconds(Date.now() / 1000) - Date.now() / 1000;
  every(() => { etOffset = U.zoneSeconds(Date.now() / 1000) - Date.now() / 1000; }, 60000);
  const etNow = () => Date.now() / 1000 + etOffset;
  const nowMs = PAGE_CLOCK.now;                        // 1.14.0: follows the PC's clock (LivePrefs.pageClock)

  let IC = prefs.indicatorColors();                    // the indicators' colors (1.9.0), set in their gears
  /* the indicator colors the chart draws with (the level and IB lines go with the levels): 1.34.0 the studies' too */
  const chartIndColors = () => ({ vwap: IC.vwap, vpPoc: IC.vpPoc, vpRow: IC.vpRow, vpValue: IC.vpValue, sigBull: IC.sigBull, sigBullLine: IC.sigBullLine, sigBear: IC.sigBear, sigBearLine: IC.sigBearLine,
    ema1: IC.ema1, ema2: IC.ema2, ema3: IC.ema3, sma1: IC.sma1, sma2: IC.sma2, sma3: IC.sma3, bands: IC.bands, bandsBasis: IC.bandsBasis, bandsFill: IC.bandsFill, rsi: IC.rsi, rsiLevels: IC.rsiLevels });
  const AXIS_W = 78;                                   // the price axis width (the engine's default), so the page knows where the plot ends
  /* 1.15.0 (Anthony's ruling 3): what the 4h, 1D and 1W charts draw. The delta pane, the bubbles and the absorption bars
     work on the page's own intraday bars: none on these. VWAP, the session levels and the volume profile are intraday:
     shown on 4h (from the 1-minute bars, as on every view), not on 1D and 1W (a note says so). The indicators stay on
     the chart (switching back to 5 min shows them). */
  const HTF_OFF = { delta: false, absorption: false, bubbles: false, divergence: false };
  const DAILY_OFF = Object.assign({ vwap: false, levels: false, ib: false, vp: false }, HTF_OFF);
  const layerMask = () => { const tf = TF[S.tf]; return tf.mode !== 'htf' ? null : tf.htf === '4h' ? HTF_OFF : DAILY_OFF; };
  const masked = k => { const m = layerMask(); return !!m && m[k] === false; };
  const maskLayers = partial => { const m = layerMask(), out = Object.assign({}, partial); if (m) for (const k of Object.keys(out)) if (m[k] === false) out[k] = false; return out; };
  /* a host's charts (the workspace, 1.15.0): compact order labels with the full one on hover, and Shift and Ctrl clicks
     that place orders whatever drawing tool is armed (the single chart page drew as 1.14.0 until 1.22.0) */
  const HOSTED = !!(opt.trade && typeof opt.trade.place === 'function');
  const chart = CE.create($('chart'), {
    barSeconds: 60, precision: 2, tick: 0.25, axisWidth: AXIS_W,
    session: { start: SESSION, rthStart: 34200, rthEnd: 57600 },
    layers: maskLayers({ volume: S.layers.volume, vwap: S.layers.vwap, levels: S.layers.levels, ib: S.layers.levels, vp: S.layers.vp, delta: S.layers.delta, trades: false,
      absorption: S.layers.absorption, bubbles: S.layers.bubbles, divergence: S.layers.delta && S.options.delta.div === 'on',
      ema: S.layers.ema, sma: S.layers.sma, bands: S.layers.bands, rsi: S.layers.rsi }),   // 1.34.0: the studies, on every bar type
    grid: S.grid === 'on', room: S.room,                 // 1.14.0: grid lines (off by default) and the room right of price
    compactLabels: HOSTED, toolOrders: HOSTED, spacedDays: HOSTED,
    motion: GLIDE[S.glide], clock: etNow, theme: chartIndColors(),
  });
  chart.setStudies(LP.studiesOf(S.options));                     // 1.34.0: the studies' lengths and levels, per pane
  /* the reset build, item 13c: the Profile tool's volume. ESTIMATED from this instrument's 1 minute bars (whatever the
     chart's bars); EXACT only through the host's moveExact, for the instrument shown */
  chart.setMoveSource({
    minutes: () => (D.m1 ? D.m1.bars : null),
    exact: typeof opt.moveExact === 'function' ? span => { const root = D.root; return root ? opt.moveExact(Object.assign({ root }, span)) : null; } : null,
  });
  { const raw = chart.setLayers; chart.setLayers = partial => raw(maskLayers(partial)); }   // every change goes through the mask
  /* the layers as the indicators say, through the mask (a change of bars) */
  const remask = () => chart.setLayers({ volume: !!S.layers.volume, vwap: !!S.layers.vwap, levels: !!S.layers.levels, ib: !!S.layers.levels, vp: !!S.layers.vp, delta: !!S.layers.delta,
    absorption: !!S.layers.absorption, bubbles: !!S.layers.bubbles, divergence: !!S.layers.delta && S.options.delta.div === 'on',
    ema: !!S.layers.ema, sma: !!S.layers.sma, bands: !!S.layers.bands, rsi: !!S.layers.rsi });
  chart.setDeltaView({ mode: S.options.delta.show, ratio: prefs.paneHeight(PANE, 'delta') });   // the delta pane (1.7.0), per pane


  /* ---------------- per-instrument data */
  const D = { root: null, name: null, tick: 0.25, ready: false, hist: [], ticks: new BB.TickStore(), m1: null, cur: null, day: null, tickHours: 0, tickFrom: Infinity, trimmed: false,
    lv: [], lvSrc: null, ib: null, ibKey: '', on: null, onKey: '', vp: null, liveFrom: null, delta: null,
    // the delta pane (1.7.0): the number of tick backfill trades (the store's trades before the first live one), and the
    // window the current delta was built with ({ from, by, why, journal })
    backfill: 0, deltaCov: null,
    // ChartBridge 0.6.25's delta table (BB.decodeDeltaTable, with `at`: the store's length when it came), null without one
    dtab: null,
    sub: 0, window: false, table: null, vpTable: null, sync: null,
    loadAt: 0, loadMsgAt: 0 };   // 1.38.1: when the load began, and its last message   // served window and session table (1.8.0): see "Served window" below
  /* 1.15.0: this chart's 4h, 1D or 1W bars from ChartBridge (htfSync below): asked for which root and timeframe, and how it went */
  let deltaViewDay = null;                                     // the delta session the pane's label was last made for (deltaView)
  const H = { root: null, tf: '', id: 0, state: 'idle', bars: [], error: '', retry: 0, wait: 0, tries: 0, at: 0, retryAt: 0, pending: false, stale: '' };
  let htfSeq = 0;
  /* The chart signals' objects (G1c, see sigReplay below): what the chart draws, made again with the bars. */
  // version: a counter the page bumps on any change of what is drawn (the chart redraws when it moves)
  const SIG = { absorption: null, bubbles: null, divergence: null, cd: null, version: 0, job: null, rangeFrom: undefined };
  const sigSum = () => (SIG.absorption ? SIG.absorption.version : 0) + (SIG.bubbles ? SIG.bubbles.version : 0) + (SIG.divergence ? SIG.divergence.version : 0);
  let sigFloors = prefs.largeFloors();
  let bridgeVersion = '';                                      // ChartBridge's version from hello (shown in Settings)
  let pcClock = null;                                          // 1.24.0: ChartBridge 0.5.6's check of this PC's clock (pcClockOf), null before it
  /* Seconds and range bars are built from ticks; minute and hour bars only need 1-minute history (fast load).
     Range bars need the backfill to reach back to a session start (see rangeHistoryFrom in bar-builder.js).
     With ChartBridge 0.3.5 (hello "liveFirst") seconds and range views get ChartBridge's served window instead: the last
     rangeHours of trades (its config, default 2), whatever tickHours says (any number above 0 asks for it). */
  const tickView = () => TF[S.tf].mode === 'range' || TF[S.tf].sec < 60;
  const WINDOW_TICK_HOURS = 2;
  const viewTicksWanted = () => LIVE_FIRST ? (tickView() ? WINDOW_TICK_HOURS : 0) : TF[S.tf].mode === 'range' ? BB.rangeTickHours(etNow(), SESSION) : TF[S.tf].sec < 60 ? 8 : 0;
  const viewTicksMissing = () => LIVE_FIRST ? tickView() && D.tickHours === 0
    : TF[S.tf].mode === 'range' ? BB.rangeNeedsReload(D.tickFrom, etNow(), SESSION, D.trimmed) : TF[S.tf].sec < 60 && D.tickHours === 0;
  // The delta pane loads nothing of its own (Anthony, round 4): it counts live trades from the page's open, on any view.
  /* Each rule for ticks as its own function; the load asks for the most any of them wants (another rule joins as one
     more term of the max). 1.6.1 loads no tick history beyond the view's (as 1.6.0; Anthony 2026-09-30, after ChartBridge's
     big loads froze NinjaTrader during RTH); the volume profile's whole session, and the last session's after a weekend
     load, come from ChartBridge 0.3.5's session table (vpBuild). */
  const ticksWanted = () => viewTicksWanted();
  const ticksMissing = () => viewTicksMissing();
  /* The last price seen per instrument, kept across loads: click-to-place orders work while a view loads (1.8.0). */
  const lastSeen = {};                                   // root -> { p, at }: a price older than LAST_SEEN_MS is not used
  let instruments = {};
  const fills = new Map();            // id -> fill, all instruments
  /* The account (1.6.0, Anthony: one picker). The chart marks the fills of one account: its host's order account when the
     host trades through it (the workspace's ticket), else `viewAccount`, the last one picked in the toolbar's compact
     picker, saved in live-account-v1. The 1.5 fills choice (live-fill-account-v1) is read once when there is none yet; its
     "All accounts" is gone and means none chosen. (1.22.0: the single chart page's order bar picker, and the account each
     of its tabs traded, are gone with that page.) */
  let viewAccount = (() => {
    const v = store.get('live-account-v1', null);
    if (typeof v === 'string' && v) return v;
    const old = store.get('live-fill-account-v1', '');
    return typeof old === 'string' ? old : '';
  })();
  const accountsSeen = new Set();
  let helloSeen = false;                                       // ChartBridge has said which accounts it knows
  let ticksSeen = 0;
  const delays = { feed: [], local: [] };

  /* `keep` (1.15.0, review): a new load of the instrument shown (the shared line loading deeper history, a reconnect): the
     bars, levels, profile, delta and order lines stay drawn until the new history is in, then rebuild swaps them in one
     frame; nothing blanks */
  function resetData(root, keep) {
    if (D.root !== root) chart.clearMoveProfile();             // the reset build, item 13c: a move profile belongs to its market
    D.root = root; D.name = root; D.ready = false; D.hist = []; D.ticks = new BB.TickStore(); D.m1 = null; D.cur = null; D.day = null; D.trimmed = false;
    D.lv = []; D.lvSrc = null; D.ib = null; D.ibKey = ''; D.on = null; D.onKey = ''; ibNote(null);
    D.vp = null; D.liveFrom = null; if (!keep) chart.setProfile(null); vpNote();
    D.window = false; D.table = null; D.sync = null; rangeNote();
    D.backfill = 0; D.deltaCov = null; D.dtab = null;
    deltaJob = null; D.delta = null; if (!keep) chart.setDelta(null); deltaView();   // a build of the old load stops
    if (SIG.job || SIG.absorption || SIG.bubbles || SIG.divergence) { SIG.job = null; SIG.absorption = SIG.bubbles = SIG.divergence = SIG.cd = null; SIG.version++; }   // made again with the bars
    const inst = instruments[root];
    if (inst) { D.name = inst.name; D.tick = inst.tick || 0.25; }
    if (!keep) {
      chart.setPriceFormat({ precision: precisionOf(), tick: D.tick });
      chart.setBars([], { barSeconds: TF[S.tf].sec });
      chart.setLevels([]);
    }
    const localDrawings = store.get(drawingsKey(root), []);
    chart.setDrawings(localDrawings);
    if (DW) {                                             // 1.62.0: The Desk's set; the first time, this browser's goes up
      DW.setRoot(root);
      DW.seed(localDrawings);                             // 1.66.0: one copy a page: this chart's own until The Desk answers
      DW.load(root).then(ok => {
        if (ok && D.root === root && !DW.list().length && Array.isArray(localDrawings) && localDrawings.length) {
          DW.changed(localDrawings, { layer: drawLayerNow(), tf: drawTf() });
          chart.setDrawings(localDrawings);
        }
      });
    }
    applyMarkers();
    if (HOST) renderHost();
    if (FT) setTimeout(loadTags, 1500);                  // 1.63.0: the fills' tags once the bars are in
  }

  function tfSeconds() { return TF[S.tf].sec; }

  /* Build the chart's bars for the current timeframe from 1m history + ticks. */
  function rebuild() {
    if (!D.ready) return;
    const tf = TF[S.tf];
    let rangeFrom;                                        // where the range bars start, handed to the delta (review 2 N2)
    chart.setBarSeconds(tf.sec);
    D.sync = null; rangeNote();                          // a range view's proven point (buildWindow)
    remask(); htfSync();                                 // 1.15.0: what this timeframe draws; its htf bars asked for (or dropped)
    if (tf.mode === 'htf') { D.cur = null; htfShow(); }   // NinjaTrader's own 4h, 1D, 1W bars (ChartBridge 0.3.7)
    else if (tf.mode === 'time' && tf.sec >= 60) {
      D.cur = null;
      const bars = tf.sec === 60 ? D.m1.bars : U.aggregate(D.m1.bars, tf.sec);
      chart.setBars(bars, { barSeconds: tf.sec });
      chart.setCountdown(null);
    } else if (D.window) {
      buildWindow(tf);
      rangeFrom = 0;                                     // the window's range bars are built from its first trade (the delta's too)
    } else {
      D.cur = tf.mode === 'range' ? rangeBuilder() : new BarBuilder({ mode: 'time', seconds: tf.sec, tick: D.tick, sessionStart: SESSION });
      const from = rangeFrom = tf.mode === 'range' ? BB.rangeStartIndex(D.ticks, D.tickFrom, SESSION) : 0;
      D.ticks.feed(D.cur, from);
      const partial = tf.mode === 'range' ? BB.partialStart(D.ticks, from, SESSION) : null;
      if (partial !== null) setStatus('Range bars start at ' + U.fmtHM(partial) + ' ET: NinjaTrader sent less tick history than asked, so bars until the next 18:00 session may differ from NinjaTrader\'s.', '');
      chart.setBars(D.cur.bars, { barSeconds: tf.sec });
      if (tf.mode === 'range') chart.setCountdown(() => { const r = D.cur && D.cur.rangeLeft(); return r ? '▲' + r.up + ' ▼' + r.down : ''; });
      else chart.setCountdown(null);
      if (!D.ticks.length) setStatus('No tick history came back from NinjaTrader, so ' + tf.label + ' bars start with the next live tick.', 'warn');
    }
    deltaStart({ rangeFrom: tf.mode === 'range' ? rangeFrom : undefined });   // the delta pane, from the same store, in slices (review S5)
    sigRebuild(tf.mode === 'range' ? rangeFrom : undefined);   // the chart signals on the new bars (G1c), range bars from where the chart's start
    updateLevels();
    applyMarkers();
    vwapApply();                                         // RTH only VWAP (1.14.0): from the new bars
    readouts();
  }

  /*
   * Served window (1.8.0, ChartBridge 0.3.5; nt8/PROTOCOL.md "Served window"). A seconds or range view starts with the last
   * rangeHours of trades (2 by default), which ChartBridge keeps for the session: a reload or a second page gets the same
   * trades, from the same first one. Range bars depend on where the build starts, so the view draws them only from the
   * first bar proven to be NinjaTrader's own (RangeSync in bar-builder.js: a session start, or a swing of more than the
   * range each way), and none before it; once drawn they stay all day (the store keeps the session's trades, onTick).
   * Seconds bars start at the first whole bar. The session VWAP starts from ChartBridge's session table (vwapSeed): its
   * price times volume and volume, less the trades the page holds; while the table is still building there is no VWAP
   * on these views (the table's backfill sends a new "profile" when it is whole, and the view is built again).
   */
  function newBuilder(tf, seed) {
    return tf.mode === 'range'
      ? new BarBuilder({ mode: 'range', rangeTicks: ranges[D.root], rangeMode: S.rangeMode, tick: D.tick, sessionStart: SESSION, vwapSeed: seed })
      : new BarBuilder({ mode: 'time', seconds: tf.sec, tick: D.tick, sessionStart: SESSION, vwapSeed: seed });
  }
  function buildWindow(tf) {
    if (tf.mode === 'time') {
      const t0 = D.ticks.length ? D.ticks.time(0) : Infinity;
      // the first bar the window holds whole: the one after the bar of its first trade
      const from = isFinite(t0) ? D.ticks.indexAt((Math.floor(t0 / tf.sec) + 1) * tf.sec) : 0;
      D.cur = newBuilder(tf, vwapSeed(from));
      D.ticks.feed(D.cur, from);
      chart.setBars(D.cur.bars, { barSeconds: tf.sec });
      chart.setCountdown(null);
    } else {
      const seed = vwapSeed(0), b = newBuilder(tf, seed), sync = { rs: new BB.RangeSync(ranges[D.root], D.tick, SESSION), bar: -1 };
      // the window starts with its session's first trade (the table has no trade of that session before it, a page opened
      // soon after 18:00 ET): the bar it opens is NinjaTrader's (Break at EOD)
      if (seed && seed.vol === 0 && D.ticks.length && U.tradeDay(D.ticks.time(0), SESSION) === seed.day) sync.bar = 0;
      D.cur = b;
      D.sync = sync;
      D.ticks.feed({ addQuiet(t, p, v) { const n0 = b.bars.length; b.addQuiet(t, p, v); if (sync.bar < 0 && sync.rs.step(t, p)) sync.bar = n0; } }, 0);
      showRange();
    }
    if (!D.ticks.length) setStatus('No tick history came back from NinjaTrader, so ' + tf.label + ' bars start with the next live tick.', 'warn');
  }
  /* The range bars from the first proven one (none until one is proven). */
  function showRange() {
    const sync = D.sync, on = sync.bar >= 0;
    chart.setBars(on ? D.cur.bars.slice(sync.bar) : [], { barSeconds: TF[S.tf].sec });
    chart.setCountdown(on ? () => { const r = D.cur && D.cur.rangeLeft(); return r ? '▲' + r.up + ' ▼' + r.down : ''; } : null);
    rangeNote();
  }
  function rangeNote() {
    const el = $('rangeNote'); if (!el) return;
    let text = TF[S.tf].mode === 'htf' ? htfNote() : D.ready && D.sync && D.sync.bar < 0
      ? 'Range bars start where they are proven to match NinjaTrader\'s: after a swing of more than the range each way, or at the next 18:00 ET session.' : '';
    // review 3 S-C: the VWAP of a served-window view never goes silently: after a feed drop it is kept (the table's sums and
    // the page's trades) and says what it misses; with no table from 18:00 it is not drawn and says why
    const T = D.table;
    if (!text && D.ready && D.window && tickView() && S.layers.vwap && T && T.day === U.tradeDay(etNow(), SESSION)) {
      if (T.drop && T.coveredFrom <= T.from + 1) text = 'VWAP and ' + (TF[S.tf].mode === 'range' ? 'range bars after ' + U.fmtHM(T.drop.at) + ' ET miss' : 'bars miss') + ' the trades while the data connection was down (' + U.fmtHM(T.drop.at) + ' ET).';
      else if (!T.whole) text = /^(wanted|queued|asked|failed once)/.test(T.backfill) ? 'VWAP: shown once ChartBridge has loaded this session from 18:00 ET (building).'
        : /^waiting/.test(T.backfill) ? 'VWAP not shown yet: loading this session waits for NinjaTrader, which has not answered an earlier tick request.'
        : 'VWAP not shown: ChartBridge has this session\'s trades only since ' + U.fmtHM(T.coveredFrom) + ' ET.';
    }
    if (el.textContent !== text) el.textContent = text;
    el.hidden = !text;
  }
  /* The session VWAP's start for a build fed from store index `from`: the session table's price times volume and volume
     (every trade of its session up to the table's store index `at`), less the trades of that session in [from, at), or
     plus those in [at, from). null while the table is not whole, or unknown. Whole ticks, so the sums are exact. */
  function vwapSeed(from) {
    const T = D.table;
    if (!T || !(T.whole || (T.drop && T.coveredFrom <= T.from + 1))) return null;   // after a feed drop: every trade seen (the note says what is missing)
    let pv = T.pvTicks, vol = T.vol;
    const lo = Math.min(from, T.at), hi = Math.min(Math.max(from, T.at), D.ticks.length), sign = from < T.at ? -1 : 1;
    for (let i = lo; i < hi; i++) {
      if (U.tradeDay(D.ticks.time(i), SESSION) !== T.day) continue;
      const v = D.ticks.volume(i);
      pv += sign * Math.round(D.ticks.price(i) / T.tick) * v; vol += sign * v;
    }
    return vol >= 0 && pv >= 0 ? { day: T.day, pv: pv * T.tick, vol } : null;
  }
  /* ChartBridge's "profile" (0.3.5): the session's volume at each price per half hour, exactly the trades before the store's
     current end (the ones after come as live ticks). */
  function onProfile(m) {
    const s = m.session, tick = +m.tick > 0 ? +m.tick : D.tick;
    if (!s || !Array.isArray(s.rows)) { D.table = null; return; }
    let pvTicks = 0, vol = 0;
    for (const r of s.rows) { pvTicks += r[1] * r[2]; vol += r[2]; }
    D.table = { from: +s.from, day: U.tradeDay(+s.from + 1, SESSION), whole: s.whole === true, coveredFrom: +s.coveredFrom, rows: s.rows,
      backfill: typeof s.backfill === 'string' ? s.backfill : '', drop: s.drop && +s.drop.at > 0 ? { at: +s.drop.at, why: String(s.drop.why || '') } : null, tick, pvTicks, vol, at: D.ticks.length,
      // the finished session's table (an RTH profile kept overnight and over a weekend, as 1.6.1 keeps it)
      last: m.last && Array.isArray(m.last.rows) ? { from: +m.last.from, day: U.tradeDay(+m.last.from + 1, SESSION), whole: m.last.whole === true, coveredFrom: +m.last.coveredFrom, rows: m.last.rows, backfill: 'done', drop: null } : null };
    if (D.ready) {
      vpBuild();
      if (D.window && tickView()) rebuild();              // the VWAP from the table now (the backfill made it whole)
    }
  }

  /* ChartBridge 0.6.25's "deltaTable": the session's buy, sell and unknown volume per second, exactly the trades before the
     store's current end (the ones after come as live ticks). A table pushed after ready (ChartBridge read the session's saved
     table back after this load) builds the delta again, the one shown kept until the new one is in. No session (no trade
     since ChartBridge started): the count of an older ChartBridge's page. */
  function onDeltaTable(m) {
    const T = m.session ? BB.decodeDeltaTable(m.session) : null;
    if (T) T.at = D.ticks.length;
    D.dtab = T;
    if (D.ready) deltaStart({ keep: true });
  }

  function updateLevels() {
    if (!D.m1 || !D.m1.bars.length) return;
    const lv = U.sessionLevels(D.m1.bars, { asOf: etNow(), sessionStart: SESSION, tick: D.tick });
    if (lv) { lv.onh = null; lv.onl = null; }          // ONH and ONL come from updateON: live overnight, locked at 9:30
    D.lvSrc = lv;
    D.lv = U.levelLines(lv, IC);
    D.day = U.tradeDay(etNow(), SESSION);
    updateON(true);
    updateIB(true);
  }

  /*
   * The overnight high and low (ONH, ONL), live then locked the way the IB is: the high and low from the session's
   * 18:00 ET start up to 9:30:00 ET, drawn from 18:00 in the IB's long dashes while they form, moving with each new
   * high or low, then solid from 9:30:00 (by the clock, within half a second) until the next 18:00. From the 1-minute
   * bars (D.m1) as the IB, so a page loaded mid-session has them from the history. Nothing is drawn when they cannot be
   * exact (the history does not reach back to 18:00, or ChartBridge says the data connection was down in the window)
   * or there is no Globex session (a weekend, New Year's Day, Good Friday, Christmas); the status line says why.
   * Run from updateLevels, on a trade inside the window that makes a new high or low, and twice a second.
   */
  function updateON(force) {
    if (!D.m1) return;
    const T = D.table, day = U.tradeDay(etNow(), SESSION);
    const dropAt = T && T.day === day && T.drop ? T.drop.at : undefined;
    const on = U.overnightRange(D.m1.bars, { asOf: etNow(), sessionStart: SESSION, barSeconds: 60, dropAt });
    const key = on.state + '|' + on.high + '|' + on.low + '|' + on.start;
    D.on = on;
    if (!force && key === D.onKey) return;
    D.onKey = key;
    if (!force) { drawLevels(); ibNote(D.ib); }        // forced from updateLevels: updateIB draws right after
  }
  /* Every level line on the chart: the prior session's, ONH and ONL, the IB, as switched on in the Levels gear. */
  const drawLevels = () => chart.setLevels(levelsOn(D.lv.concat(U.onLines(D.on, IC), U.ibLines(D.ib, IC))));

  /*
   * The 1-hour Initial Balance (1.5.3): today's high and low from 9:30:00 up to 10:30:00 ET, "IBH" and "IBL" drawn
   * from 9:30, long dashes until 10:30:00, then solid. Always from the 1-minute bars (D.m1), whatever the chart
   * shows: every view holds them (history, then built from the live trades), a 1-minute bar never straddles 9:30 or
   * 10:30, and its high and low are exactly those of the trades inside it, so the IB is the same on 1m, seconds,
   * 15m, 1h and Range bars, live or after a reload, here and in a mounted chart. Nothing is drawn when it cannot be
   * exact (no bar of today's session before 9:30, or a minute of the hour missing) or there is no regular session
   * (weekend, NYSE holiday); the status line says which.
   * Run from updateLevels, on a trade inside the hour that makes a new high or low, and twice a second (the clock
   * crossing 9:30, 10:30 or 18:00). Levels are handed to the chart only when something changed.
   */
  function updateIB(force) {
    if (!D.m1) return;
    const ib = U.initialBalance(D.m1.bars, { asOf: etNow(), sessionStart: SESSION, barSeconds: 60 });
    const key = ib.state + '|' + ib.high + '|' + ib.low + '|' + ib.start;
    D.ib = ib;
    if (!force && key === D.ibKey) return;
    D.ibKey = key;
    drawLevels();
    ibNote(ib);
  }
  /* The level lines switched on in the Levels gear (1.14.0: each line on its own; the IB's two are Levels' too). */
  const levelsOn = list => list.filter(L => !L.key || S.options.levels[L.key] !== 'off');
  const ibShown = () => !!S.layers.levels && !masked('levels') && (S.options.levels.ibh !== 'off' || S.options.levels.ibl !== 'off');
  /* New indicator colors (a gear, an indicator preset, Default colors): the chart's VWAP and profile colors, the level
     and IB lines as they are, and the swatches. Nothing is computed again from the bars. */
  function applyIndicatorColors() {
    chart.setTheme(chartIndColors());
    if (D.lvSrc) D.lv = U.levelLines(D.lvSrc, IC);
    if (D.m1) drawLevels();
    paintColors();
  }
  const IB_NOTES = {
    uncovered: 'Initial balance not shown: the history does not reach back before 9:30 ET today, so the first hour may be incomplete.',
    gap: 'Initial balance not shown: minutes are missing between 9:30 and 10:30 ET, so it could be wrong. A reload fetches the history again.',
    inexact: 'Initial balance not shown: the bars do not line up with 9:30 and 10:30 ET.',
    empty: 'Initial balance not shown: no trades yet between 9:30 and 10:30 ET.',
  };
  const ON_NOTES = {
    uncovered: 'Overnight high and low not shown: the history does not reach back to the 18:00 ET start of this session, so the overnight may be incomplete.',
    gap: 'Overnight high and low not shown: the data connection was down during the overnight session, so they could be wrong.',
    inexact: 'Overnight high and low not shown: the bars do not line up with 18:00 and 9:30 ET.',
    empty: 'Overnight high and low not shown: no trades between 18:00 and 9:30 ET.',
  };
  const onShown = () => !!S.layers.levels && !masked('levels') && (S.options.levels.onh !== 'off' || S.options.levels.onl !== 'off');
  /* A quiet note on the status line, only while the IB indicator is on and the IB cannot be shown for a reason; the
     overnight high and low's note follows it, while either line is on and they cannot be shown. */
  function ibNote(ib) {
    const el = $('ibNote'); if (!el) return;
    let text = ib && ibShown() ? IB_NOTES[ib.state] || '' : '';
    if (ib && ibShown() && ib.state === 'closed') {                     // a holiday gets a note (naming the day), a weekend none
      const wd = new Date(ib.start * 1000).getUTCDay();
      text = wd === 0 || wd === 6 ? '' : 'Initial balance: no stock market session on ' + U.fmtDate(ib.start) + ' (NYSE holiday).';
    }
    const onText = D.on && onShown() ? ON_NOTES[D.on.state] || '' : '';
    if (onText) text = text ? text + ' ' + onText : onText;
    el.textContent = text; el.hidden = !text;
  }

  /*
   * The volume profile (1.6.0; Anthony's ruling 2026-09-29): the 'vp' indicator, off by default, drawn
   * by the engine at the right edge of the plot behind the candles, 1-tick rows, POC and 70% value area highlighted.
   * The option S.options.vp.session picks the full session from 18:00 ET ('full') or RTH 9:30 to 16:00 ET ('rth').
   * Built from the TickStore when the indicator is on at `ready`, when it is switched on, and when the option
   * changes (the store holds every trade the page got: the backfill, then each live tick), then fed each live tick
   * right after the store's push in onTick, so it holds exactly what the store holds (VolumeProfile in the engine
   * has the notes, and the backfill seam that is not settled). It holds the last session with trades and keeps it
   * after that session ends (1.6.1, Anthony's rulings 2026-09-30: the engine's `keep`): the full session over
   * weekends and NYSE holidays until the next session's first trade (on weekday evenings it moves at 18:00), RTH also
   * through the weekday night until the next RTH trade, so a Friday can be reviewed over the weekend. The legend
   * names the session's day, "(Fri)". Built from the store by VolumeProfile.fromStore: the last trade's session, or a
   * day earlier while that holds nothing (RTH: back to the last RTH in the store; the full session over a weekend or a
   * holiday). It holds only the ticks the view loaded (1.6.1 loads no more than 1.6.0) and the live ones. The IB keeps
   * its own rule (none on weekends and holidays). It does not depend on the view, so changing bars keeps it. While it
   * is off there is no profile at all.
   * Views that load no tick history (1m and longer, when the page subscribed on one: tickHours 0) have only the
   * live trades since `ready`, so the profile starts at the first live trade; a quiet note on the status line says
   * so, and says when the tick history does not reach back to 18:00 (or 9:30 for RTH).
   */
  function vpBuild() {
    D.vp = null; D.vpTable = null;
    if (S.layers.vp && D.ready && !masked('vp')) {
      const opts = { tick: D.tick, sessionStart: SESSION, rth: S.options.vp.session === 'rth', keep: true };
      let vp = CE.VolumeProfile.fromStore(D.ticks, opts);   // the last session with trades, kept until the next one's first
      // 1.8.0: ChartBridge's session table (or, with nothing of its session counted yet, the last session's: an RTH profile
      // kept overnight), unless the page's own trades are of a later session (it was open across 18:00)
      const tv = vpFromTable(opts);
      if (tv && !tv.vp.empty && !(vp.day !== null && vp.day > tv.vp.day)) { vp = tv.vp; D.vpTable = tv.table; }
      D.vp = vp;
    }
    chart.setProfile(D.vp);
    vpNote();
  }
  /* ChartBridge's table as a profile (1.8.0): its rows (a row's time is the start of its half hour of New York time, and
     9:30, 13:00 and 16:00 are half hour edges, so RTH takes exactly its rows too), then the trades the store got after it.
     When that counts nothing (an RTH profile before today's 9:30), the last session's table, kept as 1.6.1 keeps it. */
  function vpFromTable(opts) {
    const T = D.table;
    if (!T) return null;
    const make = tab => {
      const v = new CE.VolumeProfile(opts);
      for (const r of tab.rows) v.add(r[0], +(r[1] * T.tick).toFixed(10), r[2]);
      D.ticks.feed(v, T.at, v.startOfDay(tab.day));
      return v;
    };
    let v = make(T), tab = T;
    if (v.empty && T.last) { v = make(T.last); tab = T.last; }
    return { vp: v, table: tab };
  }
  /* What the profile holds against what its session needs: the session held (kept after it ends), or while there is
     none yet the clock's; and from when every trade is known: the tick backfill's start (later when NinjaTrader sent
     less than asked, or the page dropped its oldest ticks; earlier when it sent more), or with no tick history
     (tickHours 0) the moment the page went live. */
  function vpCover() {
    const now = etNow(), held = !D.vp.empty, need = D.vp.day !== null ? D.vp.startOfDay(D.vp.day) : D.vp.startOf(now);
    const t0 = D.ticks.length ? D.ticks.time(0) : Infinity;
    /* The first tick later than asked means NinjaTrader sent less, except when the ticks were asked from before the
       session's start and the first tick is the session's first trade: stamped a few ms after 18:00:00.000 (or 9:30),
       with nothing traded before it after a halt or the break (review 2 S4). Checked against the 1-minute bars the
       page loaded (review 3 S3): none with volume between the start and the first tick's minute, and that minute's
       ticks hold its bar's volume (2% for rounding). With no bar to check against, only within 5 s of the start. */
    const sessionFirst = !D.trimmed && D.tickFrom <= need && t0 >= need && openWhole(need, t0);
    const tab = D.vpTable;                             // 1.8.0: from ChartBridge's table, it says itself from when it is whole
    const coveredFrom = tab ? (tab.whole ? Math.min(tab.from, need) : tab.coveredFrom) : D.tickHours > 0 ? (sessionFirst ? Math.min(D.tickFrom, need) : Math.max(Math.min(D.tickFrom, t0), D.trimmed || t0 - 600 > D.tickFrom ? t0 : -Infinity)) : D.liveFrom;
    const partial = held && coveredFrom > need, t = Math.min(coveredFrom, now), hm = U.fmtHM(t);
    // where the ticks start, to the second when that is in the session's first minute ("from 18:00:45", review 3 S3)
    const fromText = partial && hm === U.fmtHM(need) ? hm + ':' + String(Math.floor(U.tod(t) % 60)).padStart(2, '0') : hm;
    return { now, held, need, coveredFrom, partial, fromText };
  }
  /* The end of the trading the profile counts (review 3 S-B: a drop after it misses nothing): the RTH close (16:00, 13:00 on
     an early close) for RTH, else 17:00 ET, the session's close. */
  const vpEnd = need => D.vp && D.vp.rth ? Math.floor(need / 86400) * 86400 + (U.rthClose(need) || 57600) : need + 23 * 3600;
  let openChecked = { key: '', whole: false };
  function openWhole(need, t0) {
    const key = need + '|' + t0 + '|' + D.hist.length;
    if (openChecked.key === key) return openChecked.whole;
    const m0 = Math.floor(t0 / 60) * 60;
    let bar0 = null, before = false;
    for (const b of D.hist) { if (b.t >= need && b.t < m0 && b.v > 0) before = true; if (b.t === m0) bar0 = b; }
    let whole;
    if (!bar0) whole = t0 <= need + 5;
    else if (before) whole = false;
    else { let v = 0; for (let i = 0; i < D.ticks.length && D.ticks.time(i) < m0 + 60; i++) v += D.ticks.volume(i); whole = v >= bar0.v * 0.98; }
    openChecked = { key, whole };
    return whole;
  }
  /* The quiet note while the profile is on and cannot show the whole session (or RTH) for a reason. */
  function vpNote() {
    const el = $('vpNote'); if (!el) return;
    let text = '';
    if (S.layers.vp && D.ready && D.vp) {
      const { now, held, need, coveredFrom, partial, fromText } = vpCover(), rth = D.vp.rth, from = rth ? '9:30' : '18:00';
      /* nothing counted yet: a small note, never an error, and never advice to reload (1.6.1 loads no tick history
         beyond the view's: the last session after a load comes with chart 1.8.0's session table) */
      if (!held && rth) {
        const next = U.rthDay(need) && now < need ? ' The next starts at 9:30 ET.' : '';
        const open = U.rthClose(now) !== null && U.tod(now) >= 34200 && U.tod(now) < U.rthClose(now);
        text = D.tickHours === 0 ? 'Volume profile (RTH): this view loads no tick history, so it counts the RTH trades from ' + (open ? 'now' : 'the next 9:30 ET') + ' on.'
          : 'Volume profile (RTH): the last RTH session is not in the tick history this view loaded.' + next;
      }
      else if (!held) text = D.tickHours === 0 ? 'Volume profile from ' + U.fmtHM(Math.min(coveredFrom, now)) + ' ET: this view loads no tick history, so it counts the live trades from then on.'
        : 'Volume profile: no trades of the last session in the tick history this view loaded.';
      else if (D.vpTable && D.vpTable.drop && D.vpTable.drop.at >= need && D.vpTable.drop.at < vpEnd(need)) text = 'Volume profile missing trades: the data connection was down at ' + U.fmtHM(D.vpTable.drop.at) + ' ET, and the trades while it was down are not in it.';
      else if (partial && D.vpTable) {                 // 1.8.0: ChartBridge's table: its one backfill still to come (building), or none (since)
        const T = D.vpTable, building = /^(wanted|queued|asked|failed once)/.test(T.backfill);
        text = building ? 'Volume profile building, from ' + fromText + ' ET: ChartBridge started after ' + from + ' ET and loads the session once, in the background.'
          : /^waiting/.test(T.backfill) ? 'Volume profile since ' + fromText + ' ET: loading this session waits for NinjaTrader, which has not answered an earlier tick request.'   // review 4 S2
          : 'Volume profile since ' + fromText + ' ET: ChartBridge started after ' + from + ' ET' + (/^none \(not in profileRoots/.test(T.backfill) ? ' and this instrument is not in its profileRoots.' : ' and could not load the session' + (T.backfill ? ' (' + T.backfill + ').' : '.'));
      }
      else if (partial) {                              // the session held is only partly in the tick history
        text = D.tickHours > 0 ? 'Volume profile from ' + fromText + ' ET: the tick history does not reach back to ' + from + ' ET.'
          : 'Volume profile from ' + fromText + ' ET: this view loads no tick history, so it counts the live trades from then on.';
      }
    }
    if (el.textContent !== text) el.textContent = text;
    el.hidden = !text;
  }
  /*
   * The cumulative delta pane (1.7.0; Anthony's rulings 2026-09-30): market buys minus market sells, the side of each
   * trade from ChartBridge 0.3.4 (`s` on every trade; the page never works one out), as candles of the running value
   * from 18:00 ET (or each bar's own delta, the "Show" option) in a pane below the chart, drawn by the engine on the
   * chart's own bars (ChartEngine.CumulativeDelta has the rules). On by default on the main pane.
   * Built from the TickStore with the bars (rebuild: a reload, a bar type or size change) or on its own when it is
   * shown, then each live trade is added after the bar builders in onTick, told which bar it made, so it holds exactly
   * the trades the store holds and the bars the chart shows, with no rebuild per trade. Hidden, there is no core.
   * Every ChartBridge this page works with (0.5.2 or newer, live/COMPAT.json) sends sides, so the pane never waits to
   * learn whether they come (1.21.0: the note for ChartBridge 0.3.3 and older is gone).
   * It counts only trades with a measured side, from the start of that window (deltaCoverage): a session that started
   * before it counts from its first complete bar, and the pane's title and the legend say since when ("since 10:04 ET
   * (page opened)").
   * Nothing is added to the status line, so the chart's height stays as in 1.6.0 on every view.
   */
  /*
   * The delta's window (1.7.0; Anthony, round 4: "Delta is a tool I use WHILE trading, not for historical look backs"):
   * only trades whose side was measured count. Those are the live trades, and the backfill trades inside ChartBridge's
   * quote window: ChartBridge 0.3.4.1 asks NinjaTrader for historical quotes only for its last `quoteHours` of the
   * backfill (0 by default), and gives every trade before that a tick-rule side (`sm` 3), which is never counted. So:
   *   - the backfill's measured window starts at its first trade with a measured side (`sm` 1 or 2,
   *     TickStore.firstMeasured); from just after it every trade is held (the backfill is one run up to ChartBridge's
   *     seam, then every live trade) and counted, labelled "since HH:MM ET";
   *   - with none (quoteHours 0, the default), the window opens with the page: from just after the first live trade, or
   *     from the moment the page went live (this PC's clock at `ready`) when that is earlier, so a page open across 18:00
   *     in the break counts the new session from 18:00. That moment counts LIVE_MARGIN (5 s) later, or the PC clock's lag
   *     behind the data's plus CLOCK_SLACK (2 s) when that is more: each live tick's `u` (the data's UTC time) minus this
   *     page's clock, or minus `rx`, is at most that lag, and a tick showing more lag than the delta was built with
   *     builds it again with the later start (onTick). Labelled "since HH:MM ET (page opened)", or with no bracket for a
   *     count that began with a switch of instrument;
   *   - after a trim, not before the store's first trade.
   * The count (K below) then lives across every later load of the same instrument (round 5, review 4 B1).
   * Bars that started before the window are left out whole (on 5m and longer, the trades of the bar holding the start
   * count by their own time, round 5 S1); each session counts from 0 at 18:00 ET.
   */
  const LIVE_MARGIN = 5, CLOCK_SLACK = 2;
  let clockAhead = -Infinity, clockAheadUsed = 0;         // the data's clock ahead of this PC's (s): measured, and in whole seconds as used
  const liveLate = () => Math.max(LIVE_MARGIN, clockAheadUsed + CLOCK_SLACK);
  /*
   * The count (round 5, review 4 B1: "losing the count because the page reconnected is wrong"): the trades counted since
   * the count began, per instrument, kept outside the store that every load (resetData) replaces. It begins at the first
   * `ready` of an instrument (the page's opening, or a switch of instrument) with the window above and the backfill's
   * measured trades in it, then takes every live trade of that instrument, also those that arrive while a later load of
   * it is on its way. A later load of the same instrument (a ChartBridge reconnect, a view that needs more ticks) builds
   * the delta from it, so the count and its "since ... (page opened)" stay as they were. Its trades are dropped at each
   * 18:00 ET (the count starts again at 0 there anyway), and the oldest 500,000 when it passes 2.5 million, like the
   * store: at most one session of one instrument. A switch of instrument starts a new count. Trades that came in neither
   * live nor with a measured side (while a reconnect was down, or held by ChartBridge during a reload and sent only in
   * the new backfill with tick-rule sides) are not in it, by the measured-sides rule.
   */
  const K = { root: null, opened: false, started: false, load: 0, open: false, openWhy: '', liveFrom: null, firstT: null, fixedFrom: -Infinity,
    floor: -Infinity, day: null, trades: new BB.TickStore(), base: null, lastT: null, gap: false, missed: 0 };
  // K.base: the backfill's measured trades, { store, from, to }: on the count's first load the store itself (nothing
  // copied), and before a later load only this session's part of it, copied once (countKeepBase), so no store is held twice
  let loadSeq = 0;
  function countReset(root) {
    K.root = root; K.started = false; K.trades = new BB.TickStore(); K.base = null; K.day = null; K.firstT = null; K.floor = -Infinity;
    K.lastT = null; K.gap = false; K.missed = 0;
    K.openWhy = K.opened ? '' : 'page opened';         // "(page opened)" only for the page's first instrument
    K.opened = true;
  }
  /* The window from this load's store (the count's first load, or before it begins). */
  function storeCoverage() {
    const live = D.liveFrom === null ? Infinity : D.liveFrom + liveLate();
    const n = D.ticks.length, k = D.ticks.firstMeasured(0, Math.min(D.backfill, n));
    let cov;
    if (k < Math.min(D.backfill, n)) cov = { from: D.ticks.time(k), index: k, by: 'store', why: '' };   // the backfill's measured window, from its first trade on
    else {                                                                    // none: from the page's opening
      const b = Math.min(D.backfill, n), first = b < n ? D.ticks.time(b) : Infinity;   // the first live trade counts (round 6)
      cov = live < first ? { from: live, index: b, by: 'live', why: K.openWhy } : { from: first, index: b, by: 'first', why: K.openWhy };
    }
    if (D.trimmed && n && D.ticks.time(0) + 1e-6 > cov.from) cov = { from: D.ticks.time(0) + 1e-6, index: cov.index, by: 'store', why: '' };
    return cov;
  }
  /* The count begins (onReady, before the first build): its window, and the backfill's measured trades in it. */
  function countStart() {
    const cov = storeCoverage();
    K.started = true; K.load = loadSeq; K.open = cov.by !== 'store'; K.liveFrom = D.liveFrom; K.fixedFrom = cov.from;
    K.base = cov.index < D.backfill ? { store: D.ticks, from: cov.index, to: D.backfill } : null;
    if (K.base) K.day = U.tradeDay(D.ticks.time(D.backfill - 1), SESSION);
  }
  /* Before a later load of the count's instrument replaces the store: keep only this session's measured backfill trades. */
  function countKeepBase() {
    const b = K.base;
    if (!b || b.store !== D.ticks) return;
    const kept = new BB.TickStore(), start = BB.sessionStartOf(etNow(), SESSION);
    for (let i = b.from; i < b.to; i++) { const t = b.store.time(i); if (t >= start) kept.push(t, b.store.price(i), b.store.volume(i), b.store.side(i), b.store.method(i)); }
    K.base = kept.length ? { store: kept, from: 0, to: kept.length } : null;
  }
  /* The store dropped its oldest n trades (onTick): the count's part of it moves with it. */
  function countStoreTrimmed(n) {
    const b = K.base;
    if (!b || b.store !== D.ticks) return;
    b.from -= n; b.to -= n;
    if (b.from < 0) { b.from = 0; K.floor = Math.max(K.floor, D.ticks.time(0) + 1e-6); }
    if (b.to <= 0) K.base = null;
  }
  /*
   * A live trade of the count's instrument; true when the count's trades were dropped (a new session, or the cap).
   * The seconds the count missed (round 6): a later load of the instrument (a reconnect, a bridge restart, a view that
   * needs more ticks) leaves a hole, the trades between the last one counted before it and the first of the new load
   * (ChartBridge holds a page's trades during a load and sends the ones its backfill holds only there, with tick-rule
   * sides under quoteHours 0). Its length on the trades' own clock, from the last trade before it (the hole can be no
   * longer), in this session only; the label shows the session's total from 1 s ("missed 32 s").
   */
  function countAdd(m) {
    const t = m.t, day = U.tradeDay(t, SESSION);
    let dropped = false;
    if (K.day !== null && day > K.day && (K.trades.length || K.base)) { K.trades = new BB.TickStore(); K.base = null; dropped = true; }   // 18:00 ET: a new session from 0
    if (K.day !== null && day > K.day && K.missed) { K.missed = 0; deltaView(); }   // the new session's title drops the old gap
    if (K.day === null || day > K.day) K.day = day;
    if (K.firstT === null) K.firstT = t;
    if (K.gap && D.ready && D.root === K.root) {         // the first trade of the new load
      K.gap = false;
      if (K.lastT !== null) { const hole = t - Math.max(K.lastT, BB.sessionStartOf(t, SESSION)); if (hole > 0) { K.missed += hole; deltaView(); } }
    }
    if (K.lastT === null || t > K.lastT) K.lastT = t;
    K.trades.push(t, m.p, m.v || 0, m.s, m.sm);
    if (K.trades.length > 2500000) { K.trades.dropFirst(500000); K.base = null; K.floor = K.trades.time(0) + 1e-6; dropped = true; sigCountTrimmed(500000); }
    return dropped;
  }
  const countMissed = () => K.started && K.root === D.root ? K.missed : 0;
  /* The window a build counts from: the count's, when it began on an earlier load of this instrument, else this store's. */
  function deltaCoverage() {
    // ChartBridge's delta table (0.6.25): every trade of the session (from 18:00 ET, or from when ChartBridge started) to the
    // store's `at`, then the store's trades: the same count on every load, reload, timeframe, instrument or layout switch
    if (D.dtab) {
      const T = D.dtab;
      return { from: T.coveredFrom, by: 'table', why: T.why === 'start' ? 'ChartBridge started' : T.why === 'feed' ? 'data connection down at 18:00' : '', index: T.at, table: true, missed: T.missed,
        day: U.tradeDay(T.from + 1, SESSION) };   // the table's trading day: its missed seconds are that session's only (R12 S3)
    }
    if (!(K.started && K.root === D.root && K.load !== loadSeq)) return storeCoverage();
    const live = K.liveFrom + liveLate(), first = K.firstT !== null ? K.firstT : Infinity;
    let cov = !K.open ? { from: K.fixedFrom, by: 'store', why: '' } : live < first ? { from: live, by: 'live', why: K.openWhy } : { from: first, by: 'first', why: K.openWhy };
    if (K.floor > cov.from) cov = { from: K.floor, by: 'store', why: '' };
    cov.journal = true; cov.index = 0;
    return cov;
  }
  const rangeBuilder = () => new BarBuilder({ mode: 'range', rangeTicks: ranges[D.root], rangeMode: S.rangeMode, tick: D.tick, sessionStart: SESSION });
  /* The delta is kept while it is on the chart, shown or hidden (review S5: showing it again is then at once; a trade
     costs O(1)); not when it is off the chart. */
  const deltaWanted = () => IS.ind.delta.on && D.ready && !masked('delta');
  /* Feeds a range bar builder and the delta core together: each trade goes to the delta with the bar it made. */
  const pairFeed = (builder, cd) => ({ addQuiet(t, p, v, s, sm) { builder.addQuiet(t, p, v); const b = builder.bars; cd.add(t, v, s, b[b.length - 1].t, sm); } });
  /*
   * Build the delta from the store in slices of at most DELTA_SLICE_MS, one task each, so no frame waits on it (review
   * S5: 1.8 million trades took one 150 to 380 ms task). Time bars bucket by themselves; range bars go through a new
   * builder fed the same trades from the same place, which makes the same bars as the chart's. Live trades keep going
   * into the store meanwhile and the build reads on to its end; only then is the delta handed to the chart (never a
   * half-built value shown as the current one) and fed trade by trade in onTick. A new load, bar type or trim starts over.
   */
  const DELTA_SLICE_MS = 8, DELTA_SLICE_TRADES = 20000, SCAN_STEP = 4096;
  /*
   * A hidden tab: Chrome runs a chain of setTimeout(0) tasks there at most once a second (after 5 minutes, once a minute),
   * so a build started while the tab is hidden (a reconnect) goes slowly and the pane stays empty until the tab is shown,
   * when it finishes at once. Accepted (review 2 N3): nothing shows while hidden. live-first's yieldTask (rAF, or a
   * MessageChannel when hidden) is the better tool after that merge.
   * opts.keep: the delta on the chart stays (and keeps its live trades) until the new one is complete, for a rebuild of
   * a delta that is already right in everything but its start (the clock check, live-first's grown history), so the
   * pane never goes blank. opts.rangeFrom: where the chart's range bars start (rebuild just found it), so the store is
   * not scanned twice; otherwise the scan runs in the slices too (review 2 N2: after a trim it walks the rest of the
   * older session, up to 46 ms for 2.1 million trades).
   */
  let deltaJob = null;
  function deltaStart(opts) {
    const o = opts || {};
    deltaJob = null;
    if (!deltaWanted()) { deltaSet(null); return; }
    const tf = TF[S.tf], range = tf.mode === 'range';
    const cov = deltaCoverage();
    const cd = new CE.CumulativeDelta({ sessionStart: SESSION, seconds: range ? 0 : tf.sec, coveredFrom: cov.from, byTime: !range && tf.sec >= 300 });
    let job;
    if (cov.table) {
      // from ChartBridge's delta table (BB.TableReplay): its seconds, then the store's trades after it; on range bars the
      // window's sided trades in the bars they made
      job = deltaJob = { cd, cov, tr: new BB.TableReplay(D.ticks, D.dtab, cd, range ? rangeBuilder() : null) };
    } else if (cov.journal) {
      // from the count (a later load of the same instrument): its trades on this load's bars; on range bars by their order
      // in this load's store, as the chart's range bars were built (BB.RangeReplay, round 6), never by their time
      const segs = (K.base ? [{ st: K.base.store, i: K.base.from, end: K.base.to }] : []).concat({ st: K.trades, i: 0, end: null });
      job = deltaJob = range ? { cd, cov, segs, replay: null, i: o.rangeFrom === undefined ? null : o.rangeFrom, scan: 0, from: D.tickFrom }
        : { cd, cov, feed: cd, segs };
    } else {
      // counted from the window's first trade by its place in the store (never a backfill trade before it, whatever its
      // time); range bars are still built from their session's start, the trades before the window only into the bars
      const builder = range ? rangeBuilder() : null;
      job = deltaJob = { cd, cov, store: D.ticks, feed: range ? pairFeed(builder, cd) : cd, pre: range ? { addQuiet: (t, p, v) => builder.addQuiet(t, p, v) } : null,
        i: range ? (o.rangeFrom === undefined ? null : o.rangeFrom) : cov.index, scan: 0, from: D.tickFrom };
    }
    if (!o.keep || !D.delta) deltaSet(null);
    const slice = () => {
      if (destroyed || job !== deltaJob) return;
      const t0 = performance.now();
      if (job.tr) {                                         // the delta table (0.6.25)
        let done;
        do done = job.tr.step(DELTA_SLICE_TRADES);
        while (!done && performance.now() - t0 < DELTA_SLICE_MS);
        if (!done) { later(slice, 0); return; }
        deltaJob = null;
        D.deltaCov = job.cov;
        deltaSet(job.cd);
        return;
      }
      if (job.i === null) {                                 // BB.rangeStartIndex, a slice at a time
        const n = D.ticks.length;
        let j = job.scan;
        while (j < n && BB.sessionStartOf(D.ticks.time(j), SESSION) < job.from) if ((++j & (SCAN_STEP - 1)) === 0 && performance.now() - t0 >= DELTA_SLICE_MS) break;
        job.scan = j;
        if (j < n && BB.sessionStartOf(D.ticks.time(j), SESSION) < job.from) { later(slice, 0); return; }
        job.i = j < n ? j : 0;                              // no session start covered: from the first trade, as the chart
      }
      if (job.replay !== undefined) {                       // the count on range bars
        if (!job.replay) job.replay = new BB.RangeReplay(D.ticks, job.i, job.segs, rangeBuilder(), (t, v, s2, barT, sm) => job.cd.add(t, v, s2, barT, sm));
        let done;
        do done = job.replay.step(DELTA_SLICE_TRADES);
        while (!done && performance.now() - t0 < DELTA_SLICE_MS);
        if (!done) { later(slice, 0); return; }
      } else if (job.segs) {                                // the count: its kept backfill part, then its live trades (to their end)
        for (;;) {
          const g = job.segs[0], end = () => g.end === null ? g.st.length : g.end;
          do g.i = g.st.feedSides(job.feed, g.i, null, Math.min(end(), g.i + DELTA_SLICE_TRADES));
          while (g.i < end() && performance.now() - t0 < DELTA_SLICE_MS);
          if (g.i < end()) { later(slice, 0); return; }
          if (g.end === null) break;
          job.segs.shift();
        }
      } else {
        const st = D.ticks;
        do job.i = job.i < job.cov.index ? st.feedSides(job.pre, job.i, null, Math.min(job.cov.index, job.i + DELTA_SLICE_TRADES))
          : st.feedSides(job.feed, job.i, null, job.i + DELTA_SLICE_TRADES);
        while (job.i < st.length && performance.now() - t0 < DELTA_SLICE_MS);
        if (job.i < st.length) { later(slice, 0); return; }
      }
      deltaJob = null;
      D.deltaCov = job.cov;
      deltaSet(job.cd);
    };
    slice();                                                // a small store is done at once
  }
  /* Off the chart: no delta at all. */
  function deltaStop() { deltaJob = null; deltaSet(null); }
  function deltaSet(cd) { D.delta = cd; chart.setDelta(cd); deltaView(); if (typeof sigDivergence === 'function') sigDivergence(false); }
  const deltaBuilding = () => deltaJob !== null;
  /* Why a session may count from later than 18:00, for the pane's title (the page sets no note since 1.21.0). */
  const deltaWhy = () => D.deltaCov ? D.deltaCov.why : '';
  /* 0.6.25: a count from ChartBridge's delta table says from when it counts even from 18:00 ("since 18:00 ET"), and the seconds
     ChartBridge did not see (a feed drop, a NinjaTrader restart) as its missed seconds */
  /* R12 S3: a chart left open across 18:00 counts the new session from the live trades: the table's missed seconds were the
     session before's, so they show only while the newest session is the table's (onTick calls this at the first trade of a
     later trading day) */
  function deltaView() {
    const tab = D.deltaCov && D.deltaCov.table ? D.deltaCov : null, ses = D.delta && D.delta.session;
    deltaViewDay = ses ? ses.day : null;
    chart.setDeltaView({ note: '', reason: deltaWhy(), missed: tab ? (ses && ses.day === tab.day ? tab.missed : 0) : countMissed(), start: !!tab });
  }
  /* Written only when it changes (the badge, the notes): no layout for an unchanged value. */
  const put = (el, k, v) => { if (el && el[k] !== v) el[k] = v; };
  /*
   * An indicator's option (LivePrefs INDICATOR_OPTIONS), saved per pane: setIndicatorOption('vp', 'session', 'rth').
   * Returns false for an option or value that does not exist. The volume profile is rebuilt from the store.
   * Always saved, also when the tab already shows that value: another tab may have saved the other one since (review
   * S2), and a click is saved as what this tab shows, on a fresh read (only this pane's field is written).
   */
  function setIndicatorOption(id, key, value) {
    if (!LP.indicatorOptionAllowed(id, key, value)) return false;   // own properties only: 'toString' is not an option
    prefs.setIndicatorOption(PANE, id, key, value);
    if (S.options[id][key] !== value) {
      S.options[id][key] = value;
      if (id === 'vp' && key === 'session') vpBuild();
      if (id === 'vp' && key !== 'session') profileLines();               // the developing POC, VAH and VAL (1.14.0)
      if (id === 'levels') { if (D.m1) drawLevels(); ibNote(D.ib); }
      if (id === 'vwap') vwapApply();
      if (id === 'delta' && key === 'show') chart.setDeltaView({ mode: value });   // the same core, drawn the other way
      if (id === 'delta' && key === 'div') sigApply();               // the divergence arrows (G1c)
      if (id === 'ema' || id === 'sma' || id === 'bands' || id === 'rsi') chart.setStudies(LP.studiesOf(S.options));   // 1.34.0: worked out again
    }
    syncIndicators();
    return true;
  }


  /*
   * Chart signals (G1c): absorption bars, large-order bubbles and the delta pane's divergence arrows (ChartEngine's
   * Absorption, LargePrints and DeltaDivergence, ported from Anthony's NinjaScript files). Fed the live trades of this
   * instrument with their sides as they come (onTick, one trade at a time: never a loop over history per trade), so
   * they count from the page's opening only. A rebuild (another bar type or size, a reload) or a change of settings
   * replays the count's live trades (K above: every live trade of this instrument since the page opened, kept across
   * loads) in slices, as the delta build does; the divergence is worked out again from the bars when the bars or the
   * delta core change, once per bar close after that.
   * Settings: the absorption's per instrument and chart type, the divergence's, the bubbles' Auto (live-signals-v1),
   * the large-print floors (live-tape-floors-v1, the workspace's Time and Sales floors; RTH 09:30 to 16:15 ET).
   */
  const sigType = () => LP.chartType(S.tf, ranges[S.root]);
  const sigFloorAt = root => { const f = sigFloors[root]; return f ? t => CE.largeFloorAt(f, t) : () => Infinity; };
  const sigWanted = () => ({ abs: !!IS.ind.absorption.on && !masked('absorption'), bub: !!IS.ind.bubbles.on && !masked('bubbles'), div: !!IS.ind.delta.on && S.options.delta.div === 'on' && !masked('delta') });
  const SIG_GEARS = ['absorption', 'bubbles', 'delta'];
  const newAbsorption = () => new CE.Absorption({ settings: prefs.absorptionSettings(D.root, sigType()), floorAt: sigFloorAt(D.root), tick: D.tick });
  const newBubbles = () => new CE.LargePrints({ floorAt: sigFloorAt(D.root), auto: prefs.bubbleAuto(D.root), tick: D.tick, sessionStart: SESSION });
  chart.setSignals(SIG);
  /* Start over from the count's live trades: `what` names the ones to make again ({ abs, bub }); the others keep going. */
  function sigReplay(what) {
    const want = sigWanted(), was = SIG.job;
    SIG.job = null;
    // a replay still going for the other one is stopped here, so it starts again with this one
    const doAbs = what.abs || !!(was && was.abs && was.abs === SIG.absorption), doBub = what.bub || !!(was && was.bub && was.bub === SIG.bubbles);
    if (doAbs) SIG.absorption = want.abs && D.root ? newAbsorption() : null;
    if (doBub) SIG.bubbles = want.bub && D.root ? newBubbles() : null;
    SIG.version++;
    const abs = doAbs ? SIG.absorption : null, bub = doBub ? SIG.bubbles : null;
    if (!abs && !bub) return;
    if (!(K.started && K.root === D.root && D.ready)) return;
    // range bars: each counted trade in the bar it made, by its order in the store, as the delta pane does (BB.RangeReplay),
    // so a rebuild paints the bars that live trading painted; time bars bucket by time
    const range = TF[S.tf].mode === 'range' && SIG.rangeFrom !== undefined;
    const seg = { st: K.trades, i: 0, end: null }, from = D.tickFrom;
    const job = SIG.job = { abs, bub, seg, replay: null };
    const take = (t, p, v, s, barT) => {
      if (job.abs && barT !== undefined) job.abs.add(t, p, v, s, barT, chart.bars());
      if (job.bub) job.bub.add(t, p, v, s, barT);          // the bar it traded in (1.14.0): a bubble never straddles bars
    };
    const sink = { addQuiet(t, p, v, s) { const bars = chart.bars(), i = CE.barIndexAt(bars, t); take(t, p, v, s, i >= 0 ? bars[i].t : undefined); } };
    if (range) job.replay = new BB.RangeReplay(D.ticks, SIG.rangeFrom, [seg], rangeBuilder(), (t, v, s2, barT) => take(t, seg.st.price(seg.i), v, s2, barT));
    const slice = () => {
      if (destroyed || SIG.job !== job) return;
      // the count dropped its trades (18:00 ET), or the store was trimmed under a range replay: again
      if (seg.st !== K.trades || (job.replay && D.tickFrom !== from)) { sigReplay({ abs: !!job.abs, bub: !!job.bub }); return; }
      const t0 = performance.now();
      if (job.replay) {
        let done;
        do done = job.replay.step(DELTA_SLICE_TRADES);
        while (!done && performance.now() - t0 < DELTA_SLICE_MS);
        SIG.version++;
        if (!done) { later(slice, 0); return; }
      } else {
        do seg.i = seg.st.feedSides(sink, seg.i, null, seg.i + DELTA_SLICE_TRADES);
        while (seg.i < seg.st.length && performance.now() - t0 < DELTA_SLICE_MS);
        SIG.version++;
        if (seg.i < seg.st.length) { later(slice, 0); return; }
      }
      SIG.job = null; SIG.version++;                       // through: live trades from here on
    };
    slice();
  }
  /* The count dropped its oldest n trades (countAdd): a replay reading it keeps its place. */
  function sigCountTrimmed(n) { const j = SIG.job; if (j && j.seg.st === K.trades) j.seg.i = Math.max(0, j.seg.i - n); }
  /* The divergence: made again when its settings, the bars or the delta core change; then one step per bar close. */
  const divWanted = () => S.options.delta.div === 'on' && IS.ind.delta.on;
  function sigDivergence(force) {
    const want = divWanted() && !!D.delta;
    if (!want) { if (SIG.divergence) { SIG.divergence = null; SIG.cd = null; SIG.version++; } return; }
    if (force || !SIG.divergence || SIG.cd !== D.delta) { SIG.divergence = new CE.DeltaDivergence({ settings: prefs.divergenceSettings() }); SIG.cd = D.delta; SIG.version++; }
    const bars = chart.bars(), dv = SIG.divergence;
    if (bars === dv.bars && dv.next >= bars.length - 1) return;   // no bar closed since: nothing to do
    const cd = D.delta, cb = cd.bars, v0 = dv.version;
    dv.update(bars, i => {                                 // the delta at the close of bar i, carried over a bar with no trade
      const t = bars[i].t, k = cd.lowerBound(t);
      if (k < cb.length && cb[k].t === t) return cb[k].c;
      const j = k - 1;
      return j >= 0 && U.tradeDay(cb[j].t, SESSION) === U.tradeDay(t, SESSION) ? cb[j].c : null;
    });
    if (dv.version !== v0) SIG.version++;
  }
  /* On new bars (a load, another bar type or size): the absorption bars again; the bubbles only after a new load (they
     are kept by time, whatever the bars); the divergence from the bars. */
  function sigRebuild(rangeFrom) { SIG.rangeFrom = rangeFrom; sigReplay({ abs: true, bub: !SIG.bubbles }); sigDivergence(true); }
  /* One live trade, after the chart and the delta core took it (onTick). */
  function sigTrade(t, p, v, s, barT) {
    const job = SIG.job, v0 = sigSum();
    if (SIG.absorption && !(job && job.abs === SIG.absorption)) SIG.absorption.add(t, p, v, s, barT, chart.bars());
    if (SIG.bubbles && !(job && job.bub === SIG.bubbles)) SIG.bubbles.add(t, p, v, s, barT);
    if (sigSum() !== v0) SIG.version++;                    // the versions only grow: any change moves the sum
    if (SIG.divergence || divWanted()) sigDivergence(false);
  }
  /* The signals' layers on the chart: the absorption bars and bubbles as drawn, the arrows with the delta pane. */
  function sigLayers() {
    const div = !!S.layers.delta && S.options.delta.div === 'on';
    chart.setLayers({ absorption: !!S.layers.absorption, bubbles: !!S.layers.bubbles, divergence: div });
  }
  /* What is on the chart changed: make what is wanted and drop what is not (kept while hidden, as the delta pane). */
  function sigApply() {
    const want = sigWanted(), what = { abs: want.abs !== !!SIG.absorption, bub: want.bub !== !!SIG.bubbles };
    if (what.abs || what.bub) sigReplay(what);
    sigDivergence(false);
    sigLayers();
  }
  /* Settings read again (another chart or window changed them, or this one did): replay only what they change. */
  function sigRefresh(render) {
    if (destroyed) return;
    const f = prefs.largeFloors(), floorsNew = JSON.stringify(f) !== JSON.stringify(sigFloors);
    sigFloors = f;
    const want = sigWanted(), a = SIG.absorption, b = SIG.bubbles;
    const absNew = want.abs && (!a || floorsNew || JSON.stringify(a.s) !== JSON.stringify(Object.assign({}, CE.ABSORPTION_DEFAULTS, prefs.absorptionSettings(D.root, sigType()))));
    const bubNew = want.bub && (!b || floorsNew || b.auto !== prefs.bubbleAuto(D.root));
    if (absNew || bubNew) sigReplay({ abs: absNew, bub: bubNew });
    if (want.div && SIG.divergence && JSON.stringify(SIG.divergence.s) !== JSON.stringify(prefs.divergenceSettings())) sigDivergence(true);
    if (render !== false && !$('indPanel').hidden && M.gear && SIG_GEARS.includes(M.gear)) renderMenu();
  }
  /* Charts on this page with this prefix follow a change made in one of them at once; other windows by the storage
     event. The workspace's own floors (its Settings and tape gears) call refreshSettings, and hear of a change made
     here through the window event 'chartlive-floors'. */
  signalPeers.add({ prefix: PREFIX, refresh: sigRefresh });
  cleanups.push(() => { for (const peer of signalPeers) if (peer.refresh === sigRefresh) signalPeers.delete(peer); });
  const sigChanged = floors => {
    sigRefresh(false);                                     // this chart's gear shows what was typed already
    for (const peer of signalPeers) if (peer.prefix === PREFIX && peer.refresh !== sigRefresh) peer.refresh();
    if (floors) { try { window.dispatchEvent(new CustomEvent('chartlive-floors', { detail: { prefix: PREFIX } })); } catch (e) { /* old browser */ } }
  };
  listen(window, 'storage', e => { if (e.key === PREFIX + LP.KEYS.signals || e.key === PREFIX + LP.KEYS.floors) sigRefresh(); });

  /* readyAt (ms): when the shared feed's load became ready, for a chart that joins it later (live/feed.js); else now */
  function onReady(readyAt) {
    const nowEt = typeof readyAt === 'number' && isFinite(readyAt) && readyAt > 0 ? readyAt / 1000 + etOffset : etNow();
    // With ticks: 1m history up to the start of the current minute, and the forming minute rebuilt from
    // ticks. Without ticks: keep NinjaTrader's forming minute and let live ticks continue it.
    const cutoff = D.tickHours > 0 ? Math.floor(nowEt / 60) * 60 : Infinity;
    const seen = new Map();
    for (const b of D.hist) if (b.t < cutoff) seen.set(b.t, b);
    const hist = [...seen.values()].sort((a, b) => a.t - b.t);
    D.m1 = new BarBuilder({ mode: 'time', seconds: 60, tick: D.tick, sessionStart: SESSION });
    D.m1.seed(hist);
    if (D.tickHours > 0) {
      const lastHist = hist.length ? hist[hist.length - 1].t + 60 : -Infinity;
      D.ticks.feed(D.m1, 0, Math.max(cutoff, lastHist));
    }
    D.ready = true;
    D.liveFrom = nowEt;
    if (D.m1.last) lastSeen[D.root] = { p: D.m1.last.c, at: performance.now() };   // monotonic (review D2): a clock fix never ages it
    D.backfill = D.ticks.length;
    if (!K.started || K.root !== D.root) countStart();   // the count begins with this instrument's first load (round 5)
    rebuild();
    vpBuild();
    setConn('live');
    if (FT) loadTags();                                   // 1.66.0: the fills' tags as soon as the bars are in (not a minute later)
    if (!(TF[S.tf].mode === 'htf' && H.state === 'old')) $('notice').hidden = true;   // 1.15.0: "4h bars need ChartBridge 0.3.7" stays
  }

  function onTick(m) {
    if (m.root === D.root) lastSeen[m.root] = { p: m.p, at: performance.now() };   // ChartBridge holds live trades during a load: this is the price when it began
    // the count takes every live trade of its instrument, also one that arrives while a later load of it is on its way
    const countDropped = K.started && m.root === K.root && countAdd(m);
    if (m.root !== D.root || !D.ready) return;
    const t = m.t, p = m.p, v = m.v || 0;
    D.ticks.push(t, p, v, m.s, m.sm);                  // columns, not one array per trade (TickStore, bar-builder.js); the side since 1.7.0
    if (D.vp) D.vp.add(t, p, v);                       // the volume profile holds what the store holds (vpBuild)
    let deltaFed = false;
    // Over 2.5 million trades the trades of earlier sessions go (the first session left is partial now); the current
    // session's never do, so range bars built from the store stay all day (1.8.0; BB.trimCount).
    const drop = D.ticks.length > TRIM_CAP ? BB.trimCount(D.ticks, etNow(), SESSION, TRIM_CAP, TRIM_HARD, 500000) : 0;
    if (drop > 0) {
      D.ticks.dropFirst(drop); D.tickFrom = D.ticks.time(0) + 0.001; D.trimmed = true;
      if (D.table) D.table.at = Math.max(0, D.table.at - drop);
      if (D.dtab) D.dtab.at = Math.max(0, D.dtab.at - drop);
      D.backfill = Math.max(0, D.backfill - drop); countStoreTrimmed(drop);
      if (deltaBuilding()) { deltaStart(); deltaFed = true; }   // the store (or the count's part of it) moved under a build: start it over
    }
    if (countDropped && deltaBuilding() && deltaJob.cov.journal) { deltaStart(); deltaFed = true; }   // the count moved under a build
    // how far the data's clock runs ahead of this PC's (review 2 S1): when it is more than the delta was built with and
    // that delta counted from the moment the page went live, build it again with the later start (it holds this trade)
    const ahead = typeof m.u === 'number' && isFinite(m.u) ? Math.max(m.u - Date.now(), typeof m.rx === 'number' && isFinite(m.rx) ? m.u - m.rx : -Infinity) / 1000 : -Infinity;
    if (ahead > clockAhead) {
      clockAhead = ahead;
      if (ahead > clockAheadUsed) {
        const before = liveLate();
        clockAheadUsed = Math.ceil(ahead);               // whole seconds, so a creeping measure rebuilds rarely
        const cov = deltaJob ? deltaJob.cov : D.delta ? D.deltaCov : null;
        if (liveLate() > before && cov && cov.by === 'live') { deltaStart({ keep: true }); deltaFed = true; }
      }
    }
    // the first live trade after a build that counted from the moment the page went live (plus its margin): every trade
    // from just after it is held, so count from there, a few seconds earlier (round 5: on 5m and longer they show)
    if (!deltaFed) {
      const cov = deltaJob ? deltaJob.cov : D.delta ? D.deltaCov : null;
      if (cov && cov.by === 'live' && t < cov.from) { deltaStart({ keep: true }); deltaFed = true; }
    }
    ticksSeen++;
    const r1 = D.m1.add(t, p, v);
    const tf = TF[S.tf];
    let barT;                                          // the start of the chart bar this trade made (for the delta pane)
    if (tf.mode === 'htf') htfTick(t, p);             // 1.15.0: the forming bar's close, high and low between htfBar messages
    else if (tf.mode === 'time' && tf.sec >= 60) { chart.update(tf.sec === 60 ? r1.bar : U.foldLast(D.m1.bars, tf.sec)); barT = Math.floor(r1.bar.t / tf.sec) * tf.sec; }
    else if (D.cur) {
      const n0 = D.cur.bars.length, r = D.cur.add(t, p, v), ch = r.changed;
      if (D.sync && D.sync.bar < 0) { if (D.sync.rs.step(t, p)) { D.sync.bar = n0; showRange(); } }   // the first proven range bar
      else for (let i = 0; i < ch.length; i++) chart.update(ch[i]);   // a finished range bar, phantom bars, the new bar
      barT = r.bar.t;
    }
    if (D.delta && !deltaFed) {
      D.delta.add(t, v, m.s, barT, m.sm);              // one trade, one bar: never a rebuild per trade
      if (D.delta.session && D.delta.session.day !== deltaViewDay) deltaView();   // a new session (18:00 ET): its own label (R12 S3)
    }
    sigTrade(t, p, v, m.s, barT);                      // the chart signals (G1c): O(1) a trade, a step per bar close
    const now = nowMs();
    pushDelay(delays.feed, m.rx - m.u);
    pushDelay(delays.local, now - m.rx);
    if (pendRx === null && typeof m.rx === 'number') pendRx = m.rx;   // 1.16.0: tape timing (the oldest trade not drawn)
    lastTradeAt = now; if (staleSec) syncStale();       // 1.16.0: the stale feed clears with this trade
    if (r1.isNew && U.tradeDay(t, SESSION) !== D.day) updateLevels();
    else if (D.ib && t >= D.ib.start && t < D.ib.end && (D.ib.high === null || p > D.ib.high || p < D.ib.low)) updateIB(false);
    else if (D.on && D.on.state === 'forming' && t >= D.on.start && t < D.on.end && (D.on.high === null || p > D.on.high || p < D.on.low)) updateON(false);
  }

  const TRIM_CAP = 2500000, TRIM_HARD = 8000000;       // trades; 8 million is some 190 MB, far above a busy session
  function pushDelay(arr, v) { if (isFinite(v)) { arr.push(v); if (arr.length > 300) arr.shift(); } }
  function median(arr) { if (!arr.length) return null; const s = arr.slice().sort((a, b) => a - b); return s[Math.floor(s.length / 2)]; }
  function pct95(arr) { if (!arr.length) return null; const s = arr.slice().sort((a, b) => a - b); return s[Math.min(s.length - 1, Math.floor(s.length * 0.95))]; }

  /* ---------------- fills */
  function addFill(f) {
    if (!f || !f.id) return;
    fills.set(f.account + '|' + f.id, { t: f.t, price: f.p, side: f.side, qty: f.qty, root: f.root, name: f.name, account: f.account, id: f.id });
    if (f.account && !accountsSeen.has(f.account)) { accountsSeen.add(f.account); syncAccounts(); }
  }
  /* Accounts known to this chart (ChartBridge's list and any with fills), those with fills first. */
  function knownAccounts() {
    const withFills = new Set([...fills.values()].map(f => f.account));
    const names = [...accountsSeen].sort((a, b) => (withFills.has(b) - withFills.has(a)) || a.localeCompare(b));
    if (viewAccount && !accountsSeen.has(viewAccount)) names.unshift(viewAccount);   // keep a saved choice even before it reconnects
    return { names, withFills };
  }
  /** The account whose fills are marked. */
  function account() {
    if (HOST && HT.account) return HT.account;                    // a host's chart: the host's order account (the workspace's ticket)
    return viewAccount || OT.defaultAccount(knownAccounts().names, '');
  }
  /* The picker from the state; the fills follow. */
  function syncAccounts(listed) {
    if (listed) for (const a of listed) accountsSeen.add(a);
    const { names, withFills } = knownAccounts(), cur = account();
    const label = n => !accountsSeen.has(n) ? (helloSeen ? n + ' (no longer listed)' : n) : withFills.has(n) ? n : n + ' (no fills yet)';
    const opts = () => names.length ? names.map(n => new Option(label(n), n)) : [new Option('No accounts yet', '')];
    if ($('acctWrap').hidden) { $('acctWrap').hidden = false; fitChips(); }   // the toolbar's compact picker (the toolbar changed)
    $('acctPick').replaceChildren(...opts()); $('acctPick').value = cur; $('acctPick').disabled = !names.length;
    applyMarkers();
  }
  function pickViewAccount(v) {
    viewAccount = v;
    store.set('live-account-v1', v);
    syncAccounts();
    for (const peer of accountPeers) if (peer.prefix === PREFIX && peer.follow !== followAccount) peer.follow(v);
  }
  /* Another chart with this prefix (on this page, or in another tab) picked an account: show the same. */
  function followAccount(v) {
    if (typeof v !== 'string' || v === viewAccount || destroyed) return;
    viewAccount = v;
    syncAccounts();
  }
  accountPeers.add({ prefix: PREFIX, follow: followAccount });
  cleanups.push(() => { for (const peer of accountPeers) if (peer.follow === followAccount) accountPeers.delete(peer); });
  // 1.14.0: Glide, Range style, grid lines and the room right of price changed in another tab or the workspace
  listen(window, 'storage', e => { if (e.key === PREFIX + LP.KEYS.settings) refreshSettings(); });
  listen(window, 'storage', e => { if (e.key === PREFIX + LP.KEYS.paneRoom) refreshSettings(); });   // 1.39.2: Settings dropped the charts' own rooms
  listen(window, 'storage', e => {
    if (e.key !== PREFIX + 'live-account-v1') return;
    try { followAccount(JSON.parse(e.newValue)); } catch (err) { /* not ours */ }
  });
  /* Fills of the account picked, on this instrument. With Fills hidden (its switch, a chip or Hide all) past fills go,
     but the open trade never does: its entry fills stay (OrderTicket.openEntryFills, checked against the position its
     host reports), and the position line, working orders and stop and target lines are not indicators at all. */
  /* 1.40.0 (Anthony 2026-10-30): with a group as the host's account, one mark per group fill (OrderTicket.groupFillMarks: the members'
     fills of one side within 2 s, at their average price, the contracts summed); the same Fills switch and open-trade rule as one
     account's; the hover (the chart's tooltip, as a group's order line) lists each account's own fill. A single account's chart is as before. */
  let groupMarks = [];
  function applyMarkers() {
    const acc = account(), grp = HOST && /^group:/.test(acc) && Array.isArray(HT.members);
    const mine = !acc ? [] : grp ? OT.groupFillMarks([...fills.values()].filter(f => f.root === D.root), HT.members, 2)
      : [...fills.values()].filter(f => f.root === D.root && f.account === acc);
    groupMarks = grp ? mine : [];
    let list = mine;
    if (!S.layers.fills) {
      const pos = HOST && HT.root === D.root ? HT.position : null;
      list = OT.openEntryFills(mine, pos ? pos.qty : undefined);
    }
    // 1.61.2 (Anthony 2026-11-30, "its showing on air over the prior candle"): a 1D or 1W bar starts at 00:00 of its trading
    // day (ChartBridge HtfStart) while the session opens at 18:00 the evening before, so a fill is placed six hours later,
    // for its bar only (its time and price are unchanged): an evening fill then sits on its own session's candle.
    const tf = TF[S.tf];
    if (tf && tf.mode === 'htf' && tf.htf !== '4h') {
      const lead = f => Object.assign({}, f, { t: f.t + SESSION_LEAD_S });
      list = list.map(lead);
      groupMarks = groupMarks.map(lead);          // the group fill's hover finds its mark where it is drawn
    }
    drawnMarks = grp ? [] : list;
    chart.setMarkers(list);
  }
  /* decimals needed to show every tick exactly: 0.25 -> 2, 0.1 -> 1, 1 -> 0 */
  function decimalsOf(tick) {
    const s = String(tick);
    if (s.includes('e-')) return +s.split('e-')[1];
    return (s.split('.')[1] || '').length;
  }
  const precisionOf = () => Math.min(8, decimalsOf(D.tick));

  /* ---------------- connection */
  /* A query string is never shown on screen. (1.22.0: wsUrl is a string; a function or a promise of one, for The Desk's
     relay and its single-use tickets, went with that relay.) */
  let ws = null, wsTries = 0, everConnected = false, reconnectTimer = 0, connectSeq = 0, lastUrl = '', lastFastRetry = 0;
  /* ChartBridge 0.3.5 lists "liveFirst" and "profile" in hello's `features`. Only then does the page send its subscribe id,
     ask for the served window on seconds and range views, and ask for the session table ("profile"); ChartBridge 0.3.4 and
     older get the subscribe of 1.6.0. */
  let LIVE_FIRST = false, PROFILE = false, HTF_OK = false, DELTA_TABLE = false, subSeq = 0;   // DELTA_TABLE: ChartBridge 0.6.25's delta table
  const shownUrl = u => u ? String(u).split('?')[0] : 'ChartBridge';

  function connect() {
    reconnectTimer = 0;
    if (destroyed) return;
    setConn('connecting');
    connectSeq++;
    if (FEED) { openSocket(''); return; }               // the window's connection for this instrument (live/feed.js)
    openSocket(WS_URL);
  }
  function openSocket(url) {
    lastUrl = url ? String(url) : '';
    let sock;
    try { sock = FEED ? FEED.open(S.root) : new WebSocket(url); } catch (e) { scheduleReconnect(); return; }
    ws = sock;
    sock.onopen = () => { if (sock !== ws) return; wsTries = 0; everConnected = true; setStatus('', ''); };
    // the shared feed hands the message over parsed (once for every chart of the instrument)
    sock.onmessage = ev => { if (sock !== ws) return; let m = ev.message; if (!m) { try { m = JSON.parse(ev.data); } catch (e) { return; } } handle(m); };
    sock.onclose = () => { if (sock !== ws) return; ws = null; D.ready = false; setConn('offline'); scheduleReconnect(); };
    sock.onerror = () => { /* onclose follows */ };
  }
  function scheduleReconnect() {
    if (destroyed) return;
    wsTries++;
    // 1.15.0 (review): a host's chart tries again at once after a drop (not twice within 5 s), then backs off as before
    const now0 = Date.now(), fast = wsTries === 1 && now0 - lastFastRetry > 5000;
    if (fast) lastFastRetry = now0;
    const wait = fast ? 0 : Math.min(5000, 500 * wsTries);
    if (!everConnected || wsTries > 2) showNotice(everConnected ? 'Lost ChartBridge' : 'Waiting for ChartBridge',
      'Trying ' + shownUrl(lastUrl) + ' again. Check that NinjaTrader is running and ChartBridge compiled (messages appear in New > NinjaScript Output).');
    reconnectTimer = setTimeout(connect, wait);
  }
  /* Read only: nothing but subscribe, ping and htf (1.15.0, a request for bars) ever leaves this chart, whatever calls send. */
  const READ_ONLY_TYPES = ['subscribe', 'ping', 'htf'];   // htf (0.3.7): a request for NinjaTrader's 4h, 1D or 1W bars, never an order
  function send(obj) {
    if (!READ_ONLY_TYPES.includes(obj && obj.type)) return;
    if (ws && ws.readyState === 1) ws.send(JSON.stringify(obj));
  }
  function subscribe(root) {
    loadSeq++;
    const keep = root === D.root && chart.bars().length > 0;   // 1.15.0: a host's chart keeps its bars on a reload
    if (root !== K.root) countReset(root);             // a new instrument: a new count; the same one keeps its count (round 5)
    else if (K.started) { countKeepBase(); K.gap = true; }   // and notes the seconds it misses (round 6)
    resetData(root, keep);
    setConn('loading');
    D.loadAt = D.loadMsgAt = Date.now();
    D.tickHours = ticksWanted();
    D.tickFrom = D.tickHours > 0 ? etNow() - D.tickHours * 3600 : Infinity;
    // 1.15.0: deeper history for the 1 hour (30 days) and 15 minute (10 days) charts
    D.days = LP.daysFor(S.tf);
    const msg = { type: 'subscribe', root, days: D.days, tickHours: D.tickHours };
    D.sub = LIVE_FIRST || PROFILE ? ++subSeq : 0;
    if (D.sub) msg.sub = D.sub;
    if (LIVE_FIRST && D.tickHours > 0) { msg.liveFirst = true; D.window = true; }
    if (PROFILE) msg.profile = true;
    if (DELTA_TABLE) msg.deltaTable = true;            // the session's delta from 18:00 ET (ChartBridge 0.6.25), and sides in the served window
    send(msg);
    htfSync(true);                                      // 1.15.0: a new load (or connection) asks for its htf bars again, the ones shown kept
  }
  /* A message of an older subscribe of this page (ChartBridge 0.3.5 echoes the page's id; one already on its way when the
     page subscribed again can still arrive). Only checked when the page sent an id. */
  const stale = m => D.sub > 0 && m.sub !== undefined && m.sub !== null && +m.sub !== D.sub;
  /* The shared feed's load can hold more than this chart asked for (another chart of the instrument needs ticks): the
     chart takes it as it is, as if it had asked for it (the tick hours, the served window, where the ticks begin). */
  function adoptLoad(l) {
    if (!l || typeof l !== 'object') return;
    if (+l.days > 0) D.days = +l.days;                  // 1.15.0: the shared load can hold more days than this chart asked
    D.tickHours = +l.tickHours > 0 ? +l.tickHours : 0;
    D.window = !!l.window && D.tickHours > 0;
    D.tickFrom = typeof l.tickFrom === 'number' && isFinite(l.tickFrom) ? l.tickFrom / 1000 + etOffset : Infinity;
  }

  /*
   * 4h, 1D and 1W bars (1.15.0, Anthony's ruling 2; nt8/PROTOCOL.md "Higher-timeframe bars", ChartBridge 0.3.7): NinjaTrader's
   * own bars (about 300), asked once per load with `htf`, the forming one kept up to date by `htfBar` (at most once a second).
   * Between them a live trade moves the forming bar's close, high and low when it falls inside that bar (exact, and one
   * compare per trade); its volume and a new bar wait for htfBar. With ChartBridge older than 0.3.7 the chart says it needs
   * 0.3.7. A refusal or a timeout says why (ChartBridge's own words: NinjaTrader did not answer within 15 s, and when it can
   * be asked again) and is asked again 60 s later; the page itself gives up waiting after 130 s (ChartBridge takes a request
   * still queued back after 120 s). Every chart of the instrument in a window shares the one connection: an answer for the
   * root and timeframe is taken while this chart waits for one, whatever its id.
   */
  const htfTf = () => (TF[S.tf].mode === 'htf' ? TF[S.tf].htf : '');
  const fmtClockEt = t => { const w = Math.floor(U.tod(t)), z = n => (n < 10 ? '0' : '') + n; return z(Math.floor(w / 3600)) + ':' + z(Math.floor(w / 60) % 60) + ':' + z(w % 60); };
  function htfClear() { clearTimeout(H.retry); clearTimeout(H.wait); H.retry = H.wait = 0; }
  /* ask when this chart shows htf bars and has none asked for its instrument and timeframe on this connection */
  function htfSync(force) {
    const tf = htfTf();
    if (!tf) { if (H.root !== null) { htfClear(); H.root = null; H.tf = ''; H.state = 'idle'; H.bars = []; } return; }
    if (!helloSeen) return;
    if (H.root === D.root && H.tf === tf) { if (force) htfAsk(true); return; }   // asked again on this connection, the bars kept
    htfClear();
    H.root = D.root; H.tf = tf; H.bars = []; H.error = ''; H.tries = 0;
    htfAsk();
  }
  /* `again`: bars are shown (a reload of the line, a reconnect): they stay until the answer replaces them */
  function htfAsk(again) {
    htfClear();
    if (destroyed || !htfTf() || H.root !== D.root) return;
    if (!HTF_OK) { H.state = 'old'; H.pending = false; htfShow(); return; }
    const keep = !!again && H.state === 'ok' && H.bars.length > 0;
    H.id = ++htfSeq; H.tries++; H.at = Date.now(); H.pending = keep;
    if (!keep) H.state = 'asked';
    send({ type: 'htf', root: H.root, tf: H.tf, id: H.id });
    H.wait = setTimeout(() => {
      if (H.state !== 'asked' && !H.pending) return;
      htfFailed('ChartBridge did not answer in 130 s.');
    }, 130000);
    if (!keep) htfShow();
  }
  function htfFailed(why) {
    clearTimeout(H.retry);
    const again = Date.now() + 60000;
    H.retryAt = again;
    if (H.pending && H.state === 'ok') { H.pending = false; H.stale = why; }   // the bars shown stay, said to be as last loaded
    else { H.state = 'error'; H.error = why; }
    H.retry = setTimeout(() => { if (htfTf() === H.tf && H.root === D.root && (H.state === 'error' || H.stale)) htfAsk(H.state === 'ok'); }, 60000);
    if (H.state === 'error') htfShow(); else { rangeNote(); syncNote(); }
  }
  function onHtf(m) {
    if (!htfTf() || m.root !== H.root || m.tf !== H.tf || !(H.state === 'asked' || H.pending || +m.id === H.id)) return;
    clearTimeout(H.wait); H.wait = 0;
    const list = Array.isArray(m.bars) ? m.bars : [];
    if (m.error || !list.length) { htfFailed(String(m.error || 'NinjaTrader sent no ' + H.tf + ' bars.')); return; }
    H.bars = list.filter(b => Array.isArray(b) && b.length >= 5 && [0, 1, 2, 3, 4].every(k => isFinite(b[k])))
      .map(b => ({ t: +b[0], o: +b[1], h: +b[2], l: +b[3], c: +b[4], v: +b[5] || 0 })).sort((a, b) => a.t - b.t);
    H.state = 'ok'; H.error = ''; H.pending = false; H.stale = '';
    if (m.name && D.root === m.root) D.name = m.name;
    htfShow();
  }
  function onHtfBar(m) {
    if (H.state !== 'ok' || m.root !== H.root || m.tf !== H.tf || !Array.isArray(m.bars) || htfTf() !== H.tf) return;
    for (const b of m.bars) {
      if (!Array.isArray(b) || b.length < 5) continue;
      const bar = { t: +b[0], o: +b[1], h: +b[2], l: +b[3], c: +b[4], v: +b[5] || 0 }, n = H.bars.length, lastB = H.bars[n - 1];
      if (lastB && bar.t === lastB.t) H.bars[n - 1] = bar;
      else if (!lastB || bar.t > lastB.t) H.bars.push(bar);
      else {                                           // a closed bar's final values after its next bar began here (review)
        const k = H.bars.findIndex(x => x.t === bar.t), cb = chart.bars(), j = cb.findIndex(x => x.t === bar.t);
        if (k >= 0) H.bars[k] = bar;
        if (j >= 0) { Object.assign(cb[j], { o: bar.o, h: bar.h, l: bar.l, c: bar.c, v: bar.v }); chart.redraw(); }
        continue;
      }
      chart.update(bar);
    }
  }
  /* a live trade inside the forming bar: its close, high and low, exactly (the volume waits for htfBar) */
  function htfTick(t, p) {
    if (H.state !== 'ok') return;
    const b = H.bars[H.bars.length - 1];
    if (!b || U.htfStart(t, H.tf) !== b.t) return;
    b.c = p; if (p > b.h) b.h = p; if (p < b.l) b.l = p;
    chart.update(b);
  }
  /* what the chart shows for its htf view: the bars, or nothing and why */
  function htfShow() {
    const tf = TF[S.tf];
    if (tf.mode !== 'htf' || destroyed) return;
    if (H.state === 'ok' && H.root === D.root) {
      chart.setBars(H.bars, { barSeconds: tf.sec });
      chart.setCountdown(() => { const b = H.bars[H.bars.length - 1]; return b ? U.fmtRemain(U.htfEnd(b.t, H.tf) - etNow()) : ''; });
      if (helloSeen && $('noticeTitle').dataset.htf) { $('notice').hidden = true; delete $('noticeTitle').dataset.htf; }
    } else {
      chart.setBars([], { barSeconds: tf.sec }); chart.setCountdown(null);
      if (H.state === 'old') { showNotice(tf.label + ' bars need ChartBridge 0.3.7 or newer', 'This PC runs ChartBridge ' + (bridgeVersion || 'older than 0.3.7') + '. The 1 minute to 1 hour bars work as before.'); $('noticeTitle').dataset.htf = '1'; }
    }
    rangeNote(); syncNote(); vwapApply(); readouts();
  }
  /* the chart's note line for an htf view: waiting, the reason it has none, and the intraday indicators not drawn */
  function htfNote() {
    const tf = TF[S.tf];
    let text = H.state === 'ok' && H.stale ? tf.label + ' bars as last loaded: ' + H.stale.replace(/\.?$/, '.') + ' Asked again at ' + fmtClockEt(H.retryAt / 1000 + etOffset) + ' ET.'
      : H.state === 'asked' ? 'Asking ChartBridge for NinjaTrader\'s ' + tf.label + ' bars...'
      : H.state === 'error' ? tf.label + ' bars: ' + H.error.replace(/\.?$/, '.') + (/again/i.test(H.error) ? '' : ' Asked again at ' + fmtClockEt(H.retryAt / 1000 + etOffset) + ' ET.')
      : H.state === 'old' ? tf.label + ' bars need ChartBridge 0.3.7 or newer.' : '';
    if (!text && tf.htf !== '4h') {
      const off = [S.layers.vwap ? 'VWAP' : '', S.layers.levels ? 'levels' : '', S.layers.vp ? 'volume profile' : ''].filter(Boolean);
      if (off.length) text = off.join(', ').replace(/, ([^,]*)$/, ' and $1') + ' are intraday: not drawn on ' + tf.label + ' bars.';
    }
    return text;
  }
  /* 4h VWAP: the session's, from the 1-minute bars, as of each bar's end (the 4h bars start with the 18:00 session) */
  function m1VwapAt(end) {
    const bs = D.m1 ? D.m1.bars : null;
    if (!bs || !bs.length) return null;
    let lo = 0, hi = bs.length - 1, k = -1;
    while (lo <= hi) { const mid = (lo + hi) >> 1; if (bs[mid].t < end) { k = mid; lo = mid + 1; } else hi = mid - 1; }
    if (k < 0 || U.tradeDay(bs[k].t, SESSION) !== U.tradeDay(end - 1, SESSION)) return null;
    const v = bs[k].vw;
    return v === undefined || v === null ? null : v;
  }

  function handle(m) {
    switch (m.type) {
      case 'hello':
        helloSeen = true;
        LIVE_FIRST = Array.isArray(m.features) && m.features.includes('liveFirst');
        PROFILE = Array.isArray(m.features) && m.features.includes('profile');
        HTF_OK = Array.isArray(m.features) && m.features.includes('htf');   // 0.3.7: 4h, 1D and 1W bars
        DELTA_TABLE = Array.isArray(m.features) && m.features.includes('deltaTable');   // 0.6.25: the delta table
        instruments = {};
        for (const i of m.instruments || []) instruments[i.root] = i;
        readouts();
        bridgeVersion = typeof m.version === 'string' ? m.version : '';
        pcClock = LP.pcClockOf(m.pcClock);               // 1.24.0: none from ChartBridge before 0.5.6
        syncVersion();
        syncAccounts(m.accounts || []);
        subscribe(S.root);
        // 1.16.0: the update notice's "copied: press F5" goes once this ChartBridge is that version (display only, after
        // everything else; a mounted chart has no notice)
        if (window.ChartUpdateNotice && window.ChartUpdateNotice.bridge) window.ChartUpdateNotice.bridge(bridgeVersion);
        break;
      case 'history':
        if (m.root !== D.root || stale(m)) return;
        if (m.load) adoptLoad(m.load);
        if (m.name) D.name = m.name;
        for (const b of m.bars) D.hist.push({ t: b[0], o: b[1], h: b[2], l: b[3], c: b[4], v: b[5] });
        D.loadMsgAt = Date.now();
        setStatus('Loading ' + D.root + ' history: ' + D.hist.length.toLocaleString() + ' minutes', '');
        break;
      case 'ticks':
        if (m.root !== D.root || stale(m)) return;
        if (m.load) adoptLoad(m.load);
        D.ticks.pushAll(m.ticks);
        D.loadMsgAt = Date.now();
        // [t, p, v, s, sm] (0.3.4); ChartBridge 0.3.5's served window sends [t, p, v] (no side) though its live trades carry sides
        setStatus('Loading ' + D.root + ' ticks: ' + D.ticks.length.toLocaleString(), '');
        break;
      case 'ready':
        if (m.root !== D.root || stale(m)) return;
        if (m.load) adoptLoad(m.load);
        setStatus('', '');
        onReady(m.readyAt);
        break;
      case 'historyLate':
        /* 1.38.1 (ChartBridge 0.6.8): this load went ready on stand-in history (NinjaTrader's minute answer did not come in time)
           and the answer has come since: load again, the bars shown kept meanwhile */
        if (m.root === D.root && !stale(m) && D.ready) subscribe(D.root);
        break;
      case 'profile':
        // with this load's id before its "ready"; without one when the table's backfill made it whole (only once live)
        if (m.root !== D.root || (m.sub !== undefined && m.sub !== null ? stale(m) : !D.ready)) return;
        onProfile(m);
        break;
      case 'deltaTable':
        // 0.6.25: with this load's id before its "ready"; without one when ChartBridge read the session's saved table back after it
        if (m.root !== D.root || (m.sub !== undefined && m.sub !== null ? stale(m) : !D.ready)) return;
        onDeltaTable(m);
        break;
      case 'tick': onTick(m); break;
      case 'htf': onHtf(m); break;                         // 1.15.0: NinjaTrader's 4h, 1D or 1W bars (ChartBridge 0.3.7)
      case 'htfBar': onHtfBar(m); break;
      // 'settlement' (0.3.7): the change from it was the single chart page's legend; the workspace's Quote board reads it
      case 'execs': for (const f of m.list || []) addFill(f); syncAccounts(); applyMarkers(); break;
      case 'exec': addFill(m); applyMarkers(); break;
      /* 1.13.0: a warning (for example a mistyped maxTicksAway in config.txt, which means NO limit) stays on screen
         until dismissed, as in the workspace; other notes go to the status line */
      case 'status': if (m.level === 'error') alertLoud(m.text); else if (m.level === 'warn' && m.text && !COMPACT) alertLoud(m.text, true); else setStatus(m.text, m.level); break;
      case 'pcClock': pcClock = LP.pcClockOf(m); break;   // 1.24.0: a new check of this PC's clock (ChartBridge 0.5.6)
    }
  }

  /* ---------------- orders from the chart. A chart sends none itself (1.22.0: the single chart page's own order bar and its
     TradeCore are gone); a chart mounted with `trade` (the workspace) hands its order clicks and drags to the host, which
     sends them through its own TradeCore (live/trade.js) with every check (HOST, below). */
  /* The last price: the chart's, or while a view loads the last one seen for the instrument (1.8.0: orders keep working). */
  const LAST_SEEN_MS = 10000;                           // review 3 N-2: an older price (another instrument's visit, a long load) is unknown
  const lastPrice = () => {
    if (D.m1 && D.m1.last) return D.m1.last.c;
    const x = lastSeen[D.root];
    return x && performance.now() - x.at < LAST_SEEN_MS ? x.p : null;
  };
  /* A host's chart (ChartLive.mount's `trade`, the workspace): the host says what to show (its order account's working
     orders and position on this chart's instrument) and whether the chart is live for orders (the ticket's instrument
     while Armed); the chart hands it Shift+click, Shift+right click, Ctrl+click, drags and the x. The host sends them
     through its TradeCore with every check, or forwards them to the window that has the ticket. The chart itself still
     sends only subscribe, ping and htf. */
  const HOST = opt.trade && typeof opt.trade.place === 'function' && typeof opt.trade.move === 'function' && typeof opt.trade.cancel === 'function' ? opt.trade : null;
  const HT = { root: '', live: false, account: '', accountShort: '', orders: [], position: null, pointValue: 0, qty: 1, members: null };
  /* release 1 (Bot-Lab plan step 1.6c): the mini ticket (the indicator 'ticket'). While it is on this chart and shown, the host
     draws it in the chart's stage: HOST.mini({ stage, paneId, root }) returns its undo; root() is this chart's instrument now.
     The chart itself still never sends an order: the mini ticket is the host's order ticket. */
  let miniOff = null;
  function miniSync() {
    const want = !destroyed && !!HOST && typeof HOST.mini === 'function' && !!IS.ind.ticket && IS.ind.ticket.on && IS.ind.ticket.shown;
    if (want && !miniOff) { try { miniOff = HOST.mini({ stage: $('chart').parentElement, paneId: PANE, root: () => S.root }) || null; } catch (e) { miniOff = null; setTimeout(() => { throw e; }); } }
    else if (!want && miniOff) { const undo = miniOff; miniOff = null; try { undo(); } catch (e) { setTimeout(() => { throw e; }); } }
  }
  cleanups.push(() => { const undo = miniOff; miniOff = null; if (undo) try { undo(); } catch (e) { /* the host's */ } });
  miniSync();
  const armedHere = () => HT.live && HT.root === D.root;

  /*
   * Selling by mouse button (1.10.0): Shift + right click, or Ctrl + left click, on the plot sells at the price, a limit
   * or a stop by the last price as with Shift+click. Only while Armed and with no drawing tool, never on an order's label
   * or tag (those drag or cancel the order), and only for a click that does not move; the keys must still be held at the
   * release. Such a press is kept from the chart (no pan, no drawing picked). Ctrl and Shift together send nothing. The
   * browser's menu never opens anywhere on the chart (plot, price and time axes, delta pane). `lastUp`: the keys of the
   * last release, read by orderPlace. "Armed" is the host's (the workspace's ticket): the chart is live for orders.
   */
  const BOTH_KEYS = 'Ctrl and Shift together: nothing was sent. Shift+click buys; Shift+right click or Ctrl+click sells.';
  let lastUp = null;
  /* 1.63.0, the setup tag on a fill (live/fill-tags.js): on every chart page with fills, hosted or not */
  function setupFillTags() {
    const host = $('chart'), cv = host.querySelector('canvas');
    if (!cv || !FT) return;
    /* 1.63.0: the fill drawn under the mouse (within 8 px of its tip) that The Desk knows, or null. 1.66.0 (any: true): any
       fill under the mouse, its trade null when The Desk gave none, so the hover can say why */
    function fillAt(pt, any) {
      if (!FT || !drawnMarks.length) return null;
      const bs = chart.bars();
      if (!bs.length) return null;
      const idx = t => { let lo = 0, hi = bs.length - 1; if (t < bs[0].t) return 0; while (lo < hi) { const mid = (lo + hi + 1) >> 1; if (bs[mid].t <= t) lo = mid; else hi = mid - 1; } return lo; };
      for (const m of drawnMarks) {
        if (!m.id) continue;
        const x = chart.barToX(idx(m.t)), y = chart.priceToY(m.price);
        if (Math.abs(x - pt.x) <= 8 && Math.abs(y - pt.y) <= 10) {
          const trade = FT.tradeOf(m.id);
          if (trade || any) return { mark: m, trade, x, y };
        }
      }
      return null;
    }
    function fillTagTip(pt) { const hit = fillAt(pt, true); return !hit ? '' : hit.trade ? FTC.tagText(hit.trade) : FTC.missText(FT.state(), FT.whyOf(hit.mark.id)); }
    /* 1.63.0: a plain click on a fill The Desk knows (no key held, no tool, no drag): the tag's one-click fix */
    let tagDown = null;
    host.addEventListener('pointerdown', e => {
      tagDown = e.target === cv && e.button === 0 && !e.ctrlKey && !e.shiftKey && !e.altKey && !e.metaKey && e.pointerType !== 'touch'
        ? { x: e.clientX, y: e.clientY } : null;
    }, true);
    host.addEventListener('click', e => {
      const d = tagDown; tagDown = null;
      if (!d || !FT || !ftMenu || e.target !== cv || chart.getTool()) return;
      if (Math.abs(e.clientX - d.x) + Math.abs(e.clientY - d.y) > 3) return;
      const r = cv.getBoundingClientRect(), pt = { x: e.clientX - r.left, y: e.clientY - r.top };
      const hit = fillAt(pt);
      if (!hit) return;
      const hr = rootEl.getBoundingClientRect();
      ftMenu.open(e.clientX - hr.left + 8, e.clientY - hr.top + 8, hit.trade, play => {
        FT.fix(hit.mark.id, play).then(j => {
          setStatus('Tag set: ' + ((j && j.setup && j.setup.name) || (typeof play === 'string' ? play : play.play + ' ' + play.level)) + '.');
          loadTags();
        }, err => setStatus('The tag was not changed: ' + err.message, 'warn'));
      });
    });
    host.addEventListener('pointermove', e => {
      if (e.target !== cv || cv.dataset.groupTip === '1') return;   // a group's own tip first (setupSellClicks)
      const r = cv.getBoundingClientRect();
      const tip = fillTagTip({ x: e.clientX - r.left, y: e.clientY - r.top });
      if (cv.title !== tip && (tip || cv.dataset.fillTag)) { cv.title = tip; cv.dataset.fillTag = tip ? '1' : ''; }
    });
  }

  function setupSellClicks(sell) {
    const host = $('chart'), cv = host.querySelector('canvas');
    host.addEventListener('contextmenu', e => e.preventDefault());   // the whole chart: plot, axes, delta pane (Anthony 2026-10-01)
    if (!cv) return;
    const plotAt = e => {
      const r = cv.getBoundingClientRect(), x = e.clientX - r.left, y = e.clientY - r.top;
      return x >= 0 && x < r.width - AXIS_W && y >= 0 && y < chart.deltaPane().plotHeight ? { x, y } : null;
    };
    const inR = (r, pt) => !!r && pt.x >= r.x && pt.x <= r.x + r.w && pt.y >= r.y && pt.y <= r.y + r.h;
    const onOrder = pt => chart.orderHandles().some(h => inR(h.box, pt) || inR(h.xbox, pt) || inR(h.tag, pt));
    /* 1.33.0 (Anthony 2026-10-19): a group's line (a group on the order ticket) lists each account's order in its tooltip */
    host.addEventListener('pointermove', e => {
      if (e.target !== cv) return;
      const r = cv.getBoundingClientRect(), pt = { x: e.clientX - r.left, y: e.clientY - r.top };
      const h = HOST ? chart.orderHandles().find(x => inR(x.box, pt) || inR(x.tag, pt)) : null;
      const o = h ? HT.orders.find(x => x && x.id === h.id && typeof x.groupTip === 'string') : null;
      const pb = !h && HOST && HT.position && typeof HT.position.groupTip === 'string' ? chart.positionBox() : null;   // 1.34.0: the group's position
      const fillTip = o ? '' : groupFillTip(pt);   // 1.40.0: a group fill's members (its small mark first: the position's label is wide)
      const tip = o ? o.groupTip : fillTip || (pb && inR(pb, pt) ? HT.position.groupTip : '');
      if (cv.title !== tip && (tip || cv.dataset.groupTip)) { cv.title = tip; cv.dataset.groupTip = tip ? '1' : ''; }
    });
    /* 1.40.0: the group fill mark under the mouse (within 8 px of its tip), its words with each member's fill, or '' */
    function groupFillTip(pt) {
      if (!groupMarks.length) return '';
      const bs = chart.bars();
      if (!bs.length) return '';
      const idx = t => { let lo = 0, hi = bs.length - 1; if (t < bs[0].t) return 0; while (lo < hi) { const mid = (lo + hi + 1) >> 1; if (bs[mid].t <= t) lo = mid; else hi = mid - 1; } return lo; };
      const dec = precisionOf(), fmt = p => (+p).toLocaleString('en-US', { minimumFractionDigits: dec, maximumFractionDigits: dec });
      for (const m of groupMarks) {
        const x = chart.barToX(idx(m.t)), y = chart.priceToY(m.price);
        if (Math.abs(x - pt.x) <= 8 && Math.abs(y - pt.y) <= 10) return OT.groupFillWords(m, fmt);
      }
      return '';
    }
    let press = null;
    host.addEventListener('pointerdown', e => {
      if (e.target !== cv || e.pointerType === 'touch') return;
      if (!((e.button === 0 && e.ctrlKey) || (e.button === 2 && e.shiftKey))) return;
      if (!armedHere() || (chart.getTool() && !HOST)) return;   // 1.15.0: a host's armed tool waits for a plain click
      const pt = plotAt(e);
      if (!pt || onOrder(pt)) return;
      e.stopPropagation();                                         // the chart never sees it: no pan, no drawing picked
      press = { id: e.pointerId, button: e.button, x: e.clientX, y: e.clientY, moved: false };
      try { cv.setPointerCapture(e.pointerId); } catch (err) { /* ignore */ }
    }, true);
    host.addEventListener('pointermove', e => {
      if (press && e.pointerId === press.id && Math.abs(e.clientX - press.x) + Math.abs(e.clientY - press.y) > 2) press.moved = true;
    }, true);
    const up = e => {
      if (e.target === cv) lastUp = { ctrlKey: e.ctrlKey, shiftKey: e.shiftKey, altKey: e.altKey, button: e.button };
      if (!press || e.pointerId !== press.id) return;
      const pr = press; press = null;
      e.stopPropagation();
      if (e.type === 'pointercancel' || pr.moved) return;
      const pt = plotAt(e);
      if (!pt) return;
      if (!(pr.button === 0 ? e.ctrlKey : e.shiftKey)) return;    // let go of the key first: nothing, like Shift+click
      if (e.ctrlKey && e.shiftKey) { flash(BOTH_KEYS, 'warn'); return; }
      if (!armedHere()) return;
      sell(U.roundTo(chart.yToPrice(pt.y), D.tick), { ctrl: e.ctrlKey, alt: e.altKey, shift: e.shiftKey });   // 1.16.0: the keys held, for a host's entry types
    };
    host.addEventListener('pointerup', up, true);
    host.addEventListener('pointercancel', up, true);
  }

  /* A host's chart: its lines as the host said, only for the instrument it said them for (a switch clears them until the
     host speaks again); live for orders only then. */
  let hostLive = false;
  function renderHost() {
    const mine = !!HT.root && HT.root === D.root;
    const live = mine && HT.live;
    if (live !== hostLive) { hostLive = live; rootEl.classList.toggle('is-armed', live); chart.setOrderEditing(live); syncBadge(); }
    chart.setOrders(mine ? HT.orders : []);
    chart.setPosition(mine && HT.position && HT.position.qty ? HT.position : null, { pointValue: HT.pointValue });
  }
  /* 1.15.0 (Anthony: after a recompile Armed had gone off with the reconnect; a press on his stop did nothing and said
     nothing, and he thought he had lost control): a press on an order's label or tag while this chart is not live for
     orders says why, once per press (the host words it: Armed off, and why it went off). Notes only: nothing is sent. */
  chart.on('orderPressOff', () => {
    if (!HOST || hostLive || HT.root !== D.root || destroyed) return;
    let text = '';
    try { text = typeof HOST.pressOff === 'function' ? String(HOST.pressOff(D.root) || '') : ''; } catch (e) { text = ''; }
    flash(text || 'Armed is off: arm to move or cancel orders.', 'warn');
  });
  /** For the host: { root, live, account, orders, position, pointValue, qty }; null clears. */
  function setTrade(t) {
    if (!HOST || destroyed) return;
    const x = t && typeof t === 'object' ? t : {};
    HT.root = typeof x.root === 'string' ? x.root : '';
    HT.live = !!x.live;
    HT.orders = Array.isArray(x.orders) ? x.orders : [];
    HT.position = x.position && +x.position.qty ? x.position : null;
    HT.pointValue = +x.pointValue || 0;
    HT.qty = Number.isInteger(x.qty) ? x.qty : 1;
    HT.accountShort = typeof x.accountShort === 'string' ? x.accountShort.slice(0, 40) : '';
    HT.members = Array.isArray(x.members) ? x.members.filter(m => typeof m === 'string' && m).slice(0, 64) : null;   // 1.40.0: a group's members
    const acct = typeof x.account === 'string' ? x.account : '';
    const acctNew = acct !== HT.account;
    HT.account = acct;
    renderHost();
    if (acctNew) syncAccounts(); else applyMarkers();
  }

  /* ---------------- UI */
  const CONN = { connecting: ['CONNECTING', ''], loading: ['LOADING', ''], live: ['LIVE', 'live'], offline: ['OFFLINE', 'bad'] };
  let connState = 'connecting';
  function setConn(state) {
    connState = CONN[state] ? state : 'connecting';
    if (state === 'live') lastTradeAt = nowMs();          // 1.16.0: the stale count starts when the load goes live
    syncBadge();
    syncVersion();
    // contract (1.16.0): the contract's name for a host's header (the legend that showed it is gone from a mounted chart)
    if (onStatus) { try { onStatus({ state: connState, paneId: PANE, root: D.root || S.root, attempt: wsTries, contract: D.name || '' }); } catch (e) { setTimeout(() => { throw e; }); } }
  }
  /*
   * The connection on the chart (1.16.0): the badge says only what is not normal (CONNECTING, LOADING, OFFLINE) and ARMED
   * while its orders are live (the host's ticket armed on its instrument). Stale feed (Anthony): no trade for 10 s in RTH (09:30 to 16:00 ET) or 60 s outside it while the line is
   * live and the market open: a thin amber edge on the chart and "Feed stale 12 s", gone with the next trade.
   */
  let lastTradeAt = 0, staleSec = 0;
  function staleNow() {
    if (connState !== 'live' || !D.ready || !lastTradeAt) return 0;
    return LP.staleSeconds(nowMs() - lastTradeAt, etNow());
  }
  function syncStale() {
    const sec = staleNow();
    if (sec === staleSec) return;
    const was = staleSec > 0;
    staleSec = sec;
    if (was !== sec > 0) rootEl.classList.toggle('is-stale', sec > 0);
    syncBadge();
  }
  function syncBadge() {
    const c = $('bConn'), a = $('bArmed'), bd = $('badge');
    if (!c) return;
    if (bd.dataset.conn !== connState) bd.dataset.conn = connState;   // for a host and the tests: the state, also while LIVE
    if (bd.dataset.stale !== String(staleSec)) bd.dataset.stale = String(staleSec);
    const text = staleSec > 0 ? 'Feed stale ' + staleSec + ' s' : connState === 'live' ? '' : CONN[connState][0];
    put(c, 'textContent', text); put(c, 'hidden', !text);
    put(c, 'className', 'pill' + (staleSec > 0 ? ' warn' : connState === 'offline' ? ' bad' : ''));
    put(c, 'title', staleSec > 0 ? 'No trade from ChartBridge for ' + staleSec + ' s (' + (LP.isRthEt(etNow()) ? 'RTH: 10 s' : 'outside RTH: 60 s') + '). It clears with the next trade.' : versionText());
    put(a, 'hidden', !hostLive);
    /* 1.34.0 (Anthony 2026-10-20: the badge covered the instrument): the account's short name (its label on the Accounts tab,
       a group's name), the whole name in the tooltip; the badge gives way before the instrument does (workspace.css) */
    const full = String(HT.account || '').replace(/^group:/, 'group ');
    put(a, 'textContent', 'ARMED');   // 1.34.1 (Anthony 2026-10-21): a small chip, "ARMED" only; the account or group on hover
    put(a, 'title', hostLive && full ? 'Armed: this chart\'s orders go to ' + (HT.accountShort && HT.accountShort !== full ? HT.accountShort + ' (' + full + ')' : full) : '');
  }
  /* 1.14.0 (Anthony): the versions, quietly: the badge's tooltip */
  const versionText = () => 'chart ' + CE.VERSION + ' · ChartBridge ' + (bridgeVersion || '-');
  function syncVersion() { put($('bConn'), 'title', versionText()); }
  function setStatus(text, level) { clearTimeout(flashTimer); const el = $('statusMsg'); el.textContent = text || ''; el.className = 'msg' + (level ? ' ' + level : ''); syncNote(); }
  /* compact (a host's small panel): the status line shows only while it carries a note (live.css .has-note) */
  let noteOn = false;
  function syncNote() {
    if (!COMPACT) return;
    const on = !!$('statusMsg').textContent || ['ibNote', 'vpNote', 'rangeNote'].some(k => !$(k).hidden && !!$(k).textContent);
    if (on !== noteOn) { noteOn = on; rootEl.classList.toggle('has-note', on); }
  }
  /* Error-level status from ChartBridge (for example a bracket leg rejected: the position may have no stop) stays
     on screen until dismissed. The newest three are kept. */
  const alerts = [];
  let alertErr = false;
  function alertLoud(text, warn) {
    alerts.push(new Date().toLocaleTimeString() + '  ' + text); while (alerts.length > 3) alerts.shift();
    if (!warn) alertErr = true;
    $('alertText').textContent = alerts.join('\n'); $('alertBar').hidden = false;
    $('alertBar').classList.toggle('warn', !alertErr);                // red once an error is in it
  }
  $('alertClose').addEventListener('click', () => { alerts.length = 0; alertErr = false; $('alertBar').hidden = true; });
  /* Order messages show for a while, then clear (errors stay longer). */
  let flashTimer = 0;
  function flash(text, level) { setStatus(text, level); const t = text; flashTimer = setTimeout(() => { if ($('statusMsg').textContent === t) setStatus('', ''); }, level === 'error' ? 12000 : 6000); }
  function showNotice(title, text) { $('noticeTitle').textContent = title; $('noticeText').textContent = text; $('notice').hidden = false; }

  chart.on('legend', e => {
    legendAt = e;                                         // the bar under the crosshair (else the newest), for the Data Box
    if (barSubs.size) barChanged();
  });
  chart.on('drawings', list => {
    store.set(drawingsKey(D.root), list);
    if (DW && DW.market()) DW.changed(list, { layer: drawLayerNow(), tf: drawTf() }).then(() => { if (dwPanel) dwPanel.refresh(); });
  });
  chart.on('drawingSelect', id => { if (dwPanel) dwPanel.select(id); });
  /* 1.62.0: Clear with The Desk's drawings turns every layer of the market off (My levels turns them on again): one
     click never wipes the market's levels on every chart. 1.66.0: on this chart only (its own layers) */
  function clearDrawings() {
    if (!DW || !DW.market()) { chart.clearDrawings(); return 'deleted'; }
    const names = new Set(DW.layers().map(l => l.name).concat(DW.list().map(e => e.layer || DWC.DEFAULT_LAYER)));
    for (const n of names) DW.setLayer(n, false);
    setStatus('Every layer is off on this chart only (' + DW.market() + '); no drawing was deleted. My levels (Indicators menu) turns them on again.');
    return 'layers';
  }

  /* ---------------- the Data Box (1.16.0, Anthony: the workspace's panel): what a host shows of the bar under the crosshair,
     else the newest. Nothing is worked out unless a host listens (onBar); then once per change of the legend (after a draw
     that changed it) or of the bubble under the mouse, and barInfo() reads it: a search in the delta core and in the
     bubbles, no loop over history. */
  let legendAt = null, hoverBub = null;
  const barSubs = new Set();
  function barChanged() { const h = !!(legendAt && legendAt.hovering); for (const fn of barSubs) { try { fn(h); } catch (e) { setTimeout(() => { throw e; }); } } }
  /* the large-order bubbles on the bar starting at t (the next bar starts at t1): how many, the largest and its side */
  function bubblesOn(t, t1) {
    const list = SIG.bubbles && S.layers.bubbles && !masked('bubbles') ? SIG.bubbles.list : null;
    if (!list) return null;
    let lo = 0, hi = list.length;
    while (lo < hi) { const m = (lo + hi) >> 1; if (list[m].t < t) lo = m + 1; else hi = m; }
    const out = { n: 0, max: 0, side: 0 };
    for (let k = lo; k < list.length && list[k].t < t1; k++) {
      const x = list[k];
      if (x.b !== undefined && x.b !== t) continue;
      out.n++;
      if (x.v > out.max) { out.max = x.v; out.side = x.side; }
    }
    return out;
  }
  function barInfo() {
    const e = legendAt;
    if (!e || !e.bar || destroyed) return null;
    const b = e.bar, i = e.index, bs = chart.bars(), next = i + 1 < bs.length ? bs[i + 1].t : Infinity;
    const cd = S.layers.delta && !masked('delta') ? D.delta : null, db = cd ? cd.at(b.t) : null;
    return {
      root: D.root || S.root, name: D.name || D.root || S.root, tf: S.tf, range: S.tf === 'range' ? ranges[D.root || S.root] : null, tick: D.tick, dp: precisionOf(),
      index: i, t: b.t, end: barEnd(b, i), forming: !!e.forming, hovering: !!e.hovering,
      o: b.o, h: b.h, l: b.l, c: b.c, v: b.v || 0,
      // buys, sells, unknown and the largest trade from the delta pane's core (null: not counted there); why not
      // a bar built from ChartBridge's delta table with a second whose largest trade is not known (an older saved file): none (0, '-')
      delta: db ? { buy: db.buy, sell: db.sell, unknown: db.unknown, big: db.bigMissing ? 0 : db.big || 0 } : null,
      deltaWhy: db ? '' : !S.layers.delta ? 'off' : masked('delta') ? 'htf' : deltaBuilding() || !cd ? 'building' : 'before',
      deltaFrom: cd && cd.session && cd.session.partial ? cd.session.from : null,
      bubbles: bubblesOn(b.t, next),
      bubble: hoverBub ? { side: hoverBub.side, v: hoverBub.v, p: hoverBub.p, t: hoverBub.t } : null,
    };
  }

  /* ---------------- tape timing (1.16.0, a debug readout): the time from ChartBridge's receipt of a trade (its rx) to the
     first frame drawn after it. One stamp (the oldest trade not drawn yet), one number per frame, no list. */
  let pendRx = null, drawDelay = null, drawMax = 0, drawN = 0, drawMaxShown = null;
  chart.on('drawn', () => {
    if (pendRx === null) return;
    const d = nowMs() - pendRx;
    pendRx = null; drawDelay = d; drawN++;
    if (d > drawMax) drawMax = d;
  });

  /* ---------------- readouts (1.14.0, Anthony's item 5), in the chart's corner (1.15.0): the time left in the bar (Range
     bars: the ticks left up and down) and the ATR of the chart's own closed bars (ATR_PERIOD, NinjaTrader's ATR). Once a
     second, on the second, and when the view changes; never on the tick path. (The change from the prior settlement was
     the single chart page's legend, gone in 1.22.0; the workspace's Quote board shows it.) */
  let cornerBar = '', cornerAtr = '', cornerAtrShort = '', cornerBub = '';   // the corner readout's parts (syncCorner)
  function readouts() {
    if (destroyed) return;
    const b = D.ready ? chart.lastBar() : null, dp = precisionOf();
    let bar = '';
    if (b) {
      if (S.tf === 'range') { const r = D.cur && D.cur.rangeLeft(); bar = r ? 'Bar ▲' + r.up + ' ▼' + r.down + 't' : ''; }
      else if (TF[S.tf].mode === 'htf') bar = H.state === 'ok' ? 'Bar ' + U.fmtRemain(U.htfEnd(b.t, H.tf) - etNow()) : '';   // 1.15.0
      else bar = 'Bar ' + U.barRemain(b.t, TF[S.tf].sec, etNow());
    }
    const a = b ? chart.atr(S.atr) : null, at = a === null ? '' : 'ATR(' + S.atr + ') ' + U.fmtPrice(U.roundTo(a, Math.pow(10, -dp)), dp);
    /* 1.15.0 (Anthony's review of 1.14.0): the bar countdown and the ATR live in one place, a quiet readout in the chart's
       corner (shown on small panels too) */
    cornerBar = bar; cornerAtr = at; cornerAtrShort = a === null ? '' : 'ATR ' + U.fmtPrice(U.roundTo(a, Math.pow(10, -dp)), dp); syncCorner();
    syncStale();                                          // 1.16.0: the stale feed, once a second as the countdown
    drawMaxShown = drawN ? drawMax : null; drawMax = 0; drawN = 0;   // 1.16.0: the tape timing's worst of the last second
  }
  later(() => { readouts(); every(readouts, 1000); }, 1000 - Date.now() % 1000 + 5);   // on the second, as the price tag's countdown
  /* The corner readout (1.15.0) and, on a mounted chart (1.16.0, Anthony), the bubble under the mouse in front of it:
     "Buy 142 · Bar 0:54 · ATR(14) 5.58", set when the bubble changes (the bubble event), the rest once a second. */
  function syncCorner() {
    chart.setCorner([cornerBub, cornerBar, cornerAtr].filter(Boolean).join(' · '),
      [cornerBub, cornerBar.replace(/^Bar /, ''), cornerAtrShort].filter(Boolean).join(' · '));
  }

  /* The VWAP gear's hours (1.14.0, Anthony): the session's from 18:00 ET (each bar's own vw, as always) or RTH only, from
     09:30 to 16:00 ET, worked out from the 1-minute bars (every view holds them) as the session's is from history, and
     read at each bar's end (a bar ending outside RTH has none, so the line breaks). Made again once a second while it
     is on (a few thousand bars, never per trade) and with the bars. */
  let vwapSeries = null, vwapVer = 0;
  function barEnd(b, i) {
    const bs = chart.bars(), now = etNow();
    if (TF[S.tf].mode === 'htf') return Math.min(U.htfEnd(b.t, TF[S.tf].htf), now);   // 1.15.0
    if (S.tf === 'range') return i >= 0 && i < bs.length - 1 ? bs[i + 1].t : now;
    return Math.min(b.t + TF[S.tf].sec, now);
  }
  function vwapFor(b, i) {
    if (S.options.vwap.session !== 'rth') return TF[S.tf].mode === 'htf' ? m1VwapAt(barEnd(b, i) + 1e-3) : b.vw;   // 1.15.0: 4h from the 1-minute bars
    return vwapSeries ? U.vwapAt(vwapSeries, barEnd(b, i)) : null;
  }
  function vwapApply() {
    if (S.options.vwap.session === 'rth' && D.m1 && D.m1.bars.length) {
      vwapSeries = U.rthVwapUpdate(vwapSeries, D.m1.bars, { sessionStart: SESSION }); vwapVer++;   // the closed bars once, the forming bar again (review D2)
      chart.setVwapSource((t, i) => { const bs = chart.bars(); return bs[i] ? U.vwapAt(vwapSeries, barEnd(bs[i], i)) : null; });
    } else if (TF[S.tf].mode === 'htf') {
      // 1.15.0: NinjaTrader's 4h bars carry no VWAP: the session's from the 1-minute bars, as of each bar's end
      vwapSeries = null; vwapVer++;
      chart.setVwapSource((t, i) => { const bs = chart.bars(); return bs[i] ? m1VwapAt(barEnd(bs[i], i) + 1e-3) : null; });
    } else { vwapSeries = null; chart.setVwapSource(null); }
  }
  every(() => { if (S.options.vwap.session === 'rth' && S.layers.vwap) vwapApply(); }, 1000);
  /* 1.38.1 (WORK 2026-10-23: the League chart sat on LOADING for 50 s and more, saying nothing): a load past LOAD_WAIT_S with
     nothing from ChartBridge for 3 s says what it waits for, counting up, until its next message or ready */
  every(() => {
    if (connState !== 'loading' || D.ready || !D.loadAt) return;
    const now = Date.now(), sec = Math.floor((now - D.loadAt) / 1000);
    if (sec < LP.LOAD_WAIT_S || now - D.loadMsgAt < 3000) return;
    setStatus('Waiting for NinjaTrader\'s ' + D.root + ' history (' + sec + ' s)', '');
  }, 1000);
  /* the developing POC, VAH and VAL lines (1.14.0, the VP gear) */
  function profileLines() { const o = S.options.vp; chart.setProfileLines({ poc: o.dpoc === 'on', vah: o.dvah === 'on', val: o.dval === 'on' }); }
  profileLines();

  /* A small panel (a compact chart under 700 px wide or 400 px tall) is marked short (live.css). 1.22.0: the header text
     (the legend) and its Aa toggle were the single chart page's, gone with it. */
  /* the price scale lock (1.14.0, review D2): saved per chart, off by default */
  chart.setScaleLock(prefs.scaleLocked(PANE));
  chart.on('scaleLock', v => prefs.setScaleLocked(PANE, v));
  /* Fit stop and target (Unreleased, Anthony 2026-11-02): the toggle beside the lock, saved per chart, on by default */
  chart.setFitOrders(prefs.fitOrders(PANE));
  chart.on('fitOrders', v => prefs.setFitOrders(PANE, v));
  /* 1.37.0: the room right set by dragging the gap on this chart. 1.39.2 (Anthony 2026-10-27): this chart's own, saved for it;
     the other charts keep theirs (until then every chart took it, and a daily chart beside a minute chart was pushed off
     its bars). A room picked in Settings sets every chart to it again. */
  chart.on('room', px => {
    if (!LP.roomOk(px)) return;
    S.room = px; prefs.setPaneRoom(PANE, px);
  });
  listen(window, 'storage', e => {
    if (e.key === PREFIX + LP.KEYS.scaleLock) chart.setScaleLock(prefs.scaleLocked(PANE));
    if (e.key === PREFIX + LP.KEYS.fitOrders) chart.setFitOrders(prefs.fitOrders(PANE));
  });
  function shortHeader() {
    if (!COMPACT) return;
    const r = rootEl.getBoundingClientRect(), sh = r.width < 700 || r.height < 400;
    if (rootEl.classList.contains('short') !== sh) rootEl.classList.toggle('short', sh);
  }
  if (COMPACT && typeof ResizeObserver === 'function') { const ro2 = new ResizeObserver(shortHeader); ro2.observe(rootEl); cleanups.push(() => ro2.disconnect()); }

  /* The bubble under the mouse (1.14.0, Anthony from WORK: no numbers on the chart, the size on hover; 1.16.0: in the
     corner readout). The chart hit-tests on mouse moves only. */
  chart.on('bubble', b => {
    hoverBub = b;
    if (barSubs.size) barChanged();
    const t = b ? (b.side > 0 ? 'Buy ' : 'Sell ') + U.fmtVolume(Math.round(b.v)) : '';
    if (t !== cornerBub) { cornerBub = t; syncCorner(); }
  });
  shortHeader();
  /* A drawing error (1.5.1): the chart keeps running; say so on the status line until a clean frame clears it. */
  const DRAW_ERR = 'Chart drawing error: ';
  chart.on('error', e => {
    if (e) setStatus(DRAW_ERR + e.message + '. The chart keeps running; reload the page if this stays.', 'error');
    else if ($('statusMsg').textContent.startsWith(DRAW_ERR)) setStatus('', '');
  });
  /* the delta pane's height, dragged or keyed on its divider: saved per pane when the move ends (1.7.0) */
  chart.on('paneResize', e => { if (e && e.done) prefs.setPaneHeight(PANE, 'delta', e.ratio); });
  chart.on('tool', t => { $('toolTrend').setAttribute('aria-pressed', String(t === 'trend')); $('toolHline').setAttribute('aria-pressed', String(t === 'hline')); $('toolProfile').setAttribute('aria-pressed', String(t === 'profile')); });

  let PR = null;                                         // the preset groups in the Colors panel, below (1.9.0)
  /* onColors (a host's other charts follow): only for a change made here, never for the start or a refreshColors() */
  let colorsLive = false, colorsQuiet = false;
  const colorsChanged = () => { if (onColors && colorsLive && !colorsQuiet) { try { onColors(); } catch (e) { setTimeout(() => { throw e; }); } } };
  const presetStore = opt.presetStore && typeof opt.presetStore.list === 'function' ? opt.presetStore
    : LP.localPresetStore(prefixedStorage((() => { try { return window.localStorage; } catch (e) { return null; } })(), PREFIX));
  const themePanel = CE.mountThemePanel(chart, $('colorsHost'), {
    storageKey: PREFIX + 'live-colors-v1', vwap: false,
    note: presetStore.shared ? 'Presets are shared by every PC. The colors in use are saved in this browser.' : 'Colors and presets are saved in this browser only.',
    onChange: () => { paintColors(); if (PR) renderPresets(); colorsChanged(); },
  });
  /* The page's colors from the chart's theme and the indicator colors: the legend, the swatches, and on any ground but
     the default the toolbar, the order bar, the menus and the status line (chromeColors). Once per change. */
  function paintColors() {
    const T = chart.colors(), st = rootEl.style;
    st.setProperty('--vwap-sw', T.vwapText); st.setProperty('--up-text', T.upText); st.setProperty('--down-text', T.downText);
    // the legend sits on the chart, so it follows the chart's ground (1.5.3)
    st.setProperty('--chart-bg', T.bg); st.setProperty('--lg-bg', T.legendBg); st.setProperty('--lg-head', T.tagText);
    st.setProperty('--lg-text2', T.text2); st.setProperty('--lg-dim', T.axisText); st.setProperty('--lg-buy', T.long); st.setProperty('--lg-sell', T.short);
    // buy and sell keep their green and red; where they do not read on the ground, a halo in the house ink (1.5.3)
    const halo = ink => ink ? '0 0 2px ' + ink + ', 0 0 1px ' + ink + ', 0 0 1px ' + ink : 'none';
    st.setProperty('--lg-buy-halo', halo(T.halo.long)); st.setProperty('--lg-sell-halo', halo(T.halo.short));
    rootEl.dataset.ground = T.ground;
    // the toolbar, the order bar, menus and status line match the chart's ground (Anthony: 1.5.3 a light one, 1.9.0 every
    // one); the default ground keeps the house style exactly
    const chrome = U.chromeColors(T);
    for (const k of U.CHROME_VARS) { if (chrome) st.setProperty(k, chrome[k]); else st.removeProperty(k); }
    // menu swatches sit on the page chrome: the indicator colors, moved to read there on a light one
    const onChrome = c => chrome ? U.markOnGround(c, chrome['--bg'], CE.FLOOR.text, T.to) : c;
    st.setProperty('--ib-sw', onChrome(IC.ibHigh));
    st.setProperty('--vp-sw', onChrome(IC.vpPoc));
    st.setProperty('--vp-poc', T.vpPocText);                      // the legend's POC, on the chart ground
    st.setProperty('--delta-sw', T.upText);                       // the delta pane's swatch: the bull candle color, readable here
    st.setProperty('--sig-bull', onChrome(T.sigBull)); st.setProperty('--sig-bear', onChrome(T.sigBear));   // the signals (G1c)
    // 1.34.0: the studies' swatches, each its first line's color (the RSI's its line's), moved to read on the chrome
    st.setProperty('--ema-sw', onChrome(IC.ema1)); st.setProperty('--sma-sw', onChrome(IC.sma1)); st.setProperty('--bands-sw', onChrome(IC.bands)); st.setProperty('--rsi-sw', onChrome(IC.rsi));
    // a host's slim header holds the Indicators menu and the chips outside this element: their swatches follow too
    if (SLIM) for (const el of [$('indWrap'), $('indChips')]) for (const k of ['--vwap-sw', '--up-text', '--down-text', '--ib-sw', '--vp-sw', '--delta-sw', '--vp-poc', '--sig-bull', '--sig-bear', '--ema-sw', '--sma-sw', '--bands-sw', '--rsi-sw']) el.style.setProperty(k, st.getPropertyValue(k));
  }

  /*
   * Color presets (1.9.0, Anthony: "Bar colors and chart color should be a preset. Indicator colors should have their
   * own preset group"). Two groups in the Colors panel: chart presets (bull, bear and the chart background) and
   * indicator presets (every indicator color, each set in its gear). Pick one to use it; save the colors in use under a
   * name (a name already there replaces that preset); rename; delete, after a second click. The presets come from
   * presetStore; the colors in use stay this browser's (live-colors-v1, live-indicator-colors-v1).
   * A chart preset can remember one indicator preset (1.9.0, Anthony: "link the groups"): the chart group's save row has
   * "Indicator colors: None / <each indicator preset>", set at first to the indicator preset holding the colors in use
   * (else None). The chart preset keeps that preset's id; picking it applies both. A save never makes or changes an
   * indicator preset, and a re-save sets the link only as the select says. A link to one deleted since is ignored.
   */
  const PR_GROUPS = [
    { g: 'chart', title: 'Chart presets', hint: 'Bar colors and the chart background.', place: 'Name this chart look' },
    { g: 'indicator', title: 'Indicator presets', hint: 'Every indicator\'s colors, set in its gear in the Indicators menu.', place: 'Name these indicator colors' },
  ];
  const PR_SVG = {
    edit: '<svg width="12" height="12" viewBox="0 0 12 12" fill="none" stroke="currentColor" stroke-width="1.3" stroke-linejoin="round" aria-hidden="true"><path d="M2 10l.6-2.4L8.2 2 10 3.8 4.4 9.4z"/></svg>',
    x: '<svg width="11" height="11" viewBox="0 0 12 12" fill="none" stroke="currentColor" stroke-width="1.5" stroke-linecap="round" aria-hidden="true"><path d="M2 2l8 8M10 2l-8 8"/></svg>',
  };
  // indSel: the save row's indicator preset as chosen by hand ('' None, an id), or null to follow the colors in use
  PR = { lists: { chart: [], indicator: [] }, note: { chart: '', indicator: '' }, edit: null, confirm: null, indSel: null };
  const prCurrent = g => { if (g !== 'chart') return Object.assign({}, IC); const c = themePanel.get(); return { up: c.up, down: c.down, bg: c.bg }; };
  /* 1.39.0 (review of #70): a chart preset saved before 1.39.0 (ground #080B10) still shows as in use (LP.presetSame) */
  const prSame = (g, colors) => LP.presetSame(g, prCurrent(g), colors);
  const prSwatch = (g, c) => g === 'chart'
    ? `<span class="pr-sw" style="background:${LP.presetGround(c.bg)}" aria-hidden="true"><i style="background:${c.up}"></i><i style="background:${c.down}"></i></span>`
    : `<span class="pr-sw pr-sw-ind" aria-hidden="true">${['vwap', 'prior', 'ibHigh', 'vpPoc'].map(k => `<i style="background:${c[k]}"></i>`).join('')}</span>`;
  const prSel = f => '[data-f="' + CSS.escape(f) + '"]';
  themePanel.slot.innerHTML = PR_GROUPS.map(G => `<div class="pr-group" data-g="${G.g}" role="group" aria-labelledby="${p}pr-${G.g}">` +
    `<div class="ce-lbl" id="${p}pr-${G.g}">${G.title}</div><div class="ce-note">${G.hint}</div><div class="pr-list"></div>` +
    `<div class="pr-save"><input type="text" class="pr-name-in" maxlength="${LP.PRESET_NAME_MAX}" placeholder="${G.place}" aria-label="${G.place}" spellcheck="false" autocomplete="off">` +
    `<button type="button" class="pr-btn" data-act="save">Save</button></div>` +
    (G.g === 'chart' ? `<label class="pr-inc"><span>Indicator colors</span><select class="pr-ind" data-f="ind" title="The indicator preset this chart preset brings with it"></select></label>` : '') +
    `<div class="pr-note" role="status"></div></div>`).join('');

  function prRow(g, pr) {
    const name = esc(pr.name), id = esc(pr.id);
    if (PR.edit && PR.edit.g === g && PR.edit.id === pr.id)
      return `<div class="pr-row is-edit" data-id="${id}"><input type="text" class="pr-edit" data-f="edit:${id}" value="${esc(PR.edit.text)}" maxlength="${LP.PRESET_NAME_MAX}" aria-label="New name for ${name}" spellcheck="false" autocomplete="off">` +
        `<button type="button" class="pr-btn" data-act="rename-ok" data-f="renok:${id}">Save</button><button type="button" class="pr-btn quiet" data-act="cancel" data-f="cancel:${id}">Cancel</button></div>`;
    if (PR.confirm && PR.confirm.g === g && PR.confirm.id === pr.id)
      return `<div class="pr-row is-confirm" data-id="${id}"><span class="pr-ask">Delete ${name}?</span>` +
        `<button type="button" class="pr-btn bad" data-act="delete-ok" data-f="delok:${id}">Delete</button><button type="button" class="pr-btn quiet" data-act="cancel" data-f="cancel:${id}">Keep</button></div>`;
    const ip = prLinked(pr), use = 'Use ' + name + (ip ? ', with the indicator preset ' + esc(ip.name) : '');
    return `<div class="pr-row" data-id="${id}"><button type="button" class="pr-pick" data-act="pick" data-f="pick:${id}" aria-pressed="${prSame(g, pr.colors)}" title="${use}">${prSwatch(g, pr.colors)}<span class="pr-n">${name}</span></button>` +
      `<button type="button" class="pr-ic" data-act="rename" data-f="ren:${id}" aria-label="Rename ${name}" title="Rename">${PR_SVG.edit}</button>` +
      `<button type="button" class="pr-ic" data-act="delete" data-f="del:${id}" aria-label="Delete ${name}" title="Delete">${PR_SVG.x}</button></div>`;
  }
  /* Save, or Replace when the name typed is a preset's already */
  function prLabel(box) {
    const n = LP.presetName(box.querySelector('.pr-name-in').value).toLowerCase(), save = box.querySelector('[data-act="save"]');
    const same = n ? PR.lists[box.dataset.g].find(x => x.name.toLowerCase() === n) : null;
    save.textContent = same ? 'Replace' : 'Save';
    save.title = same ? 'Replace ' + same.name + ' with the colors in use' : 'Save the colors in use as a preset';
  }
  function renderPresets() {
    for (const box of themePanel.slot.querySelectorAll('.pr-group')) {
      const g = box.dataset.g, a = document.activeElement, focus = a && box.contains(a) ? a.dataset.f : null;
      box.querySelector('.pr-list').innerHTML = PR.lists[g].length ? PR.lists[g].map(pr => prRow(g, pr)).join('') : '<div class="pr-empty">None saved yet.</div>';
      box.querySelector('.pr-note').textContent = PR.note[g];
      prLabel(box);
      const sel = box.querySelector('.pr-ind');
      if (sel) {
        const opts = '<option value="">None</option>' + PR.lists.indicator.map(x => `<option value="${esc(x.id)}">${esc(x.name)}</option>`).join('');
        if (sel.dataset.opts !== opts) { sel.innerHTML = opts; sel.dataset.opts = opts; }
        const held = PR.lists.indicator.find(x => prSame('indicator', x.colors));
        const chosen = PR.indSel !== null && (PR.indSel === '' || PR.lists.indicator.some(x => x.id === PR.indSel));
        sel.value = chosen ? PR.indSel : held ? held.id : '';
      }
      if (focus && !box.contains(document.activeElement)) (box.querySelector(prSel(focus)) || box.querySelector('.pr-name-in')).focus();
    }
  }
  const prFocusRow = (box, id) => { const b = box.querySelector(prSel('pick:' + id)); (b || box.querySelector('.pr-name-in')).focus(); };
  /* One store call: the lists it returns, cleaned first (a shared store hands over what another PC wrote: presets of a
     bad shape, a bad color or no name are left out), and a note (what was done, or why it was refused). */
  const prName = r => (r && r.preset && LP.presetName(r.preset.name)) || 'the preset';
  function prRun(g, call, said) {
    return Promise.resolve(call).then(r => { PR.lists = LP.cleanPresets(r && r.lists); PR.note[g] = said(r || {}); },
      e => {                                                    // refused: nothing was written; list what the store holds
        PR.note[g] = e && e.message ? String(e.message) : 'Not saved.';
        return presetStore.list().then(lists => { PR.lists = LP.cleanPresets(lists); }, () => {});
      })
      .then(() => { if (!destroyed) renderPresets(); });
  }
  /* a chart preset's indicator preset, while it is still there */
  const prLinked = pr => pr.ind ? PR.lists.indicator.find(x => x.id === pr.ind) || null : null;
  function prSave(box) {
    const g = box.dataset.g, input = box.querySelector('.pr-name-in'), sel = box.querySelector('.pr-ind');
    const ind = g === 'chart' && sel && sel.value ? PR.lists.indicator.find(x => x.id === sel.value) || { id: sel.value } : null;
    prRun(g, presetStore.save(g, input.value, prCurrent(g), ind ? ind.id : undefined), r => {
      input.value = ''; PR.indSel = null;
      return (r.replaced ? 'Replaced ' : 'Saved ') + prName(r) + (ind && ind.name ? ', with the indicator preset ' + ind.name : '') + '.';
    });
  }
  function prRename(box, pr) {
    const g = box.dataset.g;
    prRun(g, presetStore.rename(g, pr.id, PR.edit ? PR.edit.text : ''), r => { PR.edit = null; return 'Renamed to ' + r.preset.name + '.'; })
      .then(() => { if (!PR.edit) prFocusRow(box, pr.id); });
  }
  function prPick(g, pr) {
    PR.note[g] = 'Using ' + pr.name + '.';
    if (g === 'chart') {
      const ip = prLinked(pr);                                      // its indicator preset too, when it is still there
      if (ip) { PR.note.chart = 'Using ' + pr.name + ', with ' + ip.name + '.'; PR.note.indicator = 'Using ' + ip.name + '.'; setIndicatorColors(ip.colors); }
      themePanel.set({ up: pr.colors.up, down: pr.colors.down, bg: pr.colors.bg });   // painted and listed again by onChange
      return;
    }
    setIndicatorColors(pr.colors);
    renderPresets();
  }
  const prRefresh = () => presetStore.list().then(lists => { PR.lists = LP.cleanPresets(lists); }, e => {
    PR.note.chart = PR.note.indicator = 'Presets not reachable' + (e && e.message ? ': ' + e.message : '.');
  }).then(() => { if (!destroyed) renderPresets(); });
  themePanel.slot.addEventListener('click', e => {
    const b = e.target.closest('button[data-act]'); if (!b) return;
    const box = b.closest('.pr-group'), g = box.dataset.g, row = b.closest('.pr-row'), id = row ? row.dataset.id : null;
    const pr = id ? PR.lists[g].find(x => x.id === id) : null, act = b.dataset.act;
    PR.note[g] = '';
    if (act === 'save') { prSave(box); return; }
    if (act === 'cancel') { PR.edit = PR.confirm = null; renderPresets(); prFocusRow(box, id); return; }
    if (!pr) { renderPresets(); return; }
    if (act === 'pick') prPick(g, pr);
    else if (act === 'rename') {
      PR.edit = { g, id, text: pr.name }; PR.confirm = null; renderPresets();
      const inp = box.querySelector('.pr-edit'); if (inp) { inp.focus(); inp.select(); }
    } else if (act === 'rename-ok') prRename(box, pr);
    else if (act === 'delete') { PR.confirm = { g, id }; PR.edit = null; renderPresets(); const k = box.querySelector('[data-act="delete-ok"]'); if (k) k.focus(); }
    else if (act === 'delete-ok') { PR.confirm = null; prRun(g, presetStore.remove(g, id), () => 'Deleted ' + pr.name + '.').then(() => box.querySelector('.pr-name-in').focus()); }
  });
  themePanel.slot.addEventListener('input', e => {
    const t = e.target;
    if (t.classList.contains('pr-ind')) PR.indSel = t.value;
    else if (t.classList.contains('pr-name-in')) prLabel(t.closest('.pr-group'));
    else if (t.classList.contains('pr-edit') && PR.edit) PR.edit.text = t.value;
  });
  /* Enter saves; Escape leaves a rename or a delete question without closing the panel */
  themePanel.slot.addEventListener('keydown', e => {
    const t = e.target, box = t.closest && t.closest('.pr-group'); if (!box) return;
    const row = t.closest('.pr-row'), id = row ? row.dataset.id : null;
    if (e.key === 'Enter' && t.classList.contains('pr-name-in')) { e.preventDefault(); prSave(box); }
    else if (e.key === 'Enter' && t.classList.contains('pr-edit')) {
      e.preventDefault();
      const pr = PR.lists[box.dataset.g].find(x => x.id === id); if (pr) prRename(box, pr);
    } else if (e.key === 'Escape' && row && (row.classList.contains('is-edit') || row.classList.contains('is-confirm'))) {
      e.preventDefault(); e.stopPropagation();
      PR.edit = PR.confirm = null; renderPresets(); prFocusRow(box, id);
    }
  });
  themePanel.element.querySelector('.ce-theme-btn').addEventListener('click', () => {
    if (!themePanel.isOpen()) return;
    PR.edit = PR.confirm = null; PR.note.chart = PR.note.indicator = ''; PR.indSel = null;
    prRefresh();                                              // another tab (or PC) may have changed them
  });
  prRefresh();

  /* Indicator colors (1.9.0): set in the gears and by an indicator preset; saved one change at a time, read fresh. */
  function setIndicatorColors(colors) {
    const set = LP.cleanColors(colors, LP.IND_COLOR_KEYS);
    if (!Object.keys(set).length) return;
    IC = Object.assign({}, IC, set);
    prefs.setIndicatorColors(set);
    applyIndicatorColors();
    if (PR && themePanel.isOpen()) renderPresets();
    colorsChanged();
  }

  function syncButtons() {
    for (const b of $('symSeg').children) b.setAttribute('aria-pressed', String(b.dataset.v === S.root));
    for (const b of $('tfSeg').children) b.setAttribute('aria-pressed', String(b.dataset.v === S.tf));
    for (const b of $('glideSeg').children) b.setAttribute('aria-pressed', String(b.dataset.v === S.glide));
    syncIndicators();
    $('rangeBox').hidden = S.tf !== 'range';
    if (document.activeElement !== $('rangeTicks')) $('rangeTicks').value = ranges[S.root];
    $('rangeTicks').setAttribute('aria-label', 'Range bar size for ' + S.root + ' in ticks');
    $('rangeMode').value = S.rangeMode;
  }
  $('symSeg').addEventListener('click', e => {
    const b = e.target.closest('button'); if (!b || b.dataset.v === S.root) return;
    S.root = b.dataset.v; saveSetting('root'); syncButtons();
    subscribe(S.root);
    viewChanged();
  });
  $('tfSeg').addEventListener('click', e => {
    const b = e.target.closest('button'); if (!b || b.dataset.v === S.tf) return;
    S.tf = b.dataset.v; saveSetting('tf'); syncButtons();
    if (ticksMissing()) subscribe(S.root);      // the tick backfill does not reach back far enough for this view: fetch it
    else rebuild();
    viewChanged();
  });

  /* Range size, per root. The chart rebuilds only when the size is committed (Enter, the arrows, or leaving the box),
     never on a half-typed number (a slow "1" on the way to "12"). While typing, a whole number 1 to 400 is saved a
     moment after the last key, so a reload keeps it; anything else ("450", empty) drops that and puts the committed
     size back in storage. A page closed or reloaded mid-typing saves the box with the same rule as Enter
     (450 becomes 400), never a stale prefix. */
  let rangeTyped = null;                                   // { root, n }: typed, saved, not committed
  const rangeTypedSave = LP.debounce(() => { if (rangeTyped) saveRange(rangeTyped.root, rangeTyped.n); }, 350);
  function rangeTypedDrop() {
    rangeTypedSave.cancel();
    if (rangeTyped) { saveRange(rangeTyped.root, ranges[rangeTyped.root]); rangeTyped = null; }
  }
  function commitRange(root, n) {                          // n from clampRange; null puts the committed size back
    rangeTypedSave.cancel(); rangeTyped = null;
    if (n === null) { saveRange(root, ranges[root]); return false; }
    saveRange(root, n);
    if (ranges[root] === n) return false;
    ranges[root] = n;
    if (DW && root === S.root && S.tf === 'range') DW.retf();   // 1.66.0: another Range size is another chart's plain drawings
    return true;
  }
  $('rangeTicks').addEventListener('input', e => {
    const n = LP.parseRange(e.target.value);
    if (n === null) { rangeTypedDrop(); return; }
    rangeTyped = { root: S.root, n };
    rangeTypedSave();
  });
  $('rangeTicks').addEventListener('change', e => {
    const changed = commitRange(S.root, LP.clampRange(e.target.value));
    e.target.value = ranges[S.root];
    if (changed && S.tf === 'range') rebuild();
    if (changed) viewChanged();
  });
  $('rangeMode').addEventListener('change', e => {
    if (!LP.RANGE_MODES.includes(e.target.value)) return;
    S.rangeMode = e.target.value; saveSetting('rangeMode');
    if (S.tf === 'range') rebuild();
  });
  $('glideSeg').addEventListener('click', e => {
    const b = e.target.closest('button'); if (!b) return;
    S.glide = b.dataset.v; chart.setMotion(GLIDE[S.glide]); saveSetting('glide'); syncButtons();
  });
  /* grid lines, the room right of price and the ATR period are set in the workspace's Settings for every chart (1.22.0:
     the single chart page's own Settings are gone) */

  /*
   * Indicators (1.6.0, Anthony's menu "E2"): one menu per chart pane, saved per pane id (LivePrefs.Pane).
   * The menu: a search box (focused on open), the last 5 used, "On this chart" (a show or hide switch that keeps
   * everything, the swatch, the name, a pin for the chip strip, a gear with the one open settings panel, an x to take it
   * off), then the groups, folded, one open at a time, each with a + to add, and Hide all / Restore. The chip strip next
   * to the button holds the pinned ones: one click shows or hides; on a narrow pane each chip is one letter.
   */
  /* release 1 (1.6c): the mini ticket is listed only where the host draws it (the workspace's charts) */
  const hostOnly = d => d.id !== 'ticket' || !!(opt.trade && typeof opt.trade.mini === 'function');
  const IND = LP.INDICATORS.filter(hostOnly), ALL_DEFS = IND.concat(LP.COMING);
  const defOf = id => ALL_DEFS.find(d => d.id === id);
  const M = { q: '', cat: null, gear: null, returnTo: null, note: '' };   // menu state that is not saved
  const SVG = {
    plus: '<svg width="10" height="10" viewBox="0 0 10 10" fill="none" stroke="currentColor" stroke-width="1.6" stroke-linecap="round" aria-hidden="true"><path d="M5 1v8M1 5h8"/></svg>',
    pin: '<svg width="13" height="13" viewBox="0 0 14 14" stroke="currentColor" stroke-width="1.4" stroke-linejoin="round" aria-hidden="true"><path d="M7 1.5l1.7 3.5 3.8.5-2.8 2.6.7 3.8L7 10.1 3.6 11.9l.7-3.8L1.5 5.5l3.8-.5z"/></svg>',
    gear: '<svg width="13" height="13" viewBox="0 0 14 14" fill="none" stroke="currentColor" stroke-width="1.4" stroke-linecap="round" aria-hidden="true"><path d="M2 4h6M11 4h1M2 10h1M6 10h6"/><circle cx="9.5" cy="4" r="1.5"/><circle cx="4.5" cy="10" r="1.5"/></svg>',
    x: '<svg width="11" height="11" viewBox="0 0 12 12" fill="none" stroke="currentColor" stroke-width="1.5" stroke-linecap="round" aria-hidden="true"><path d="M2 2l8 8M10 2l-8 8"/></svg>',
  };

  /* Draw what the state says: only the layers that changed are handed to the chart. */
  function applyIndicators() {
    const drawn = LP.Pane.drawn(IS);
    for (const k of Object.keys(drawn)) {
      if (drawn[k] === S.layers[k]) continue;
      S.layers[k] = drawn[k];
      if (k === 'fills') applyMarkers(); else chart.setLayers(k === 'levels' ? { levels: drawn[k], ib: drawn[k] } : { [k]: drawn[k] });   // the IB is Levels' (1.14.0)
      if (k === 'levels') ibNote(D.ib);
      if (k === 'vp') vpBuild();                                   // built from the tick store when shown, dropped when not
    }
    // the delta pane (1.7.0): kept while on the chart, shown or hidden, so the chip or the switch shows it at once
    // (review S5); made from the store when it comes onto the chart, never with a reload (round 4)
    if (deltaWanted() && !D.delta && !deltaBuilding()) deltaStart();
    else if (!IS.ind.delta.on && (D.delta || deltaBuilding())) deltaStop();
    else deltaView();
    sigApply();                                                    // the chart signals (G1c): made when added, dropped when off
    miniSync();                                                    // release 1 (1.6c): the mini ticket, drawn by the host
    syncIndicators();
  }
  /* One change, here and in storage (read fresh there, so another tab's choices are kept). `fn` runs twice, so it
     must be absolute: what a click means is worked out from IS first (Pane.toggleOp, hideAllOp; review S1). */
  function changeIndicators(fn) {
    IS = fn(IS);
    prefs.updatePane(PANE, fn);
    applyIndicators();
  }

  function rowHtml(d) {
    const st = IS.ind[d.id], coming = !!d.coming, on = !coming && st.on, shown = on && st.shown, pinned = !coming && st.pin, open = M.gear === d.id;
    const name = esc(d.name), setId = p + 'indSet-' + d.id;
    const lead = coming ? '<span class="ind-lead" aria-hidden="true"></span>'
      : on ? `<button type="button" class="ind-switch" data-act="toggle" data-id="${d.id}" data-f="sw:${d.id}" aria-pressed="${shown}" aria-label="${shown ? 'Hide' : 'Show'} ${name}" title="${shown ? 'Hide' : 'Show'}; its settings are kept"><span class="knob" aria-hidden="true"></span></button>`
      : `<button type="button" class="ind-add" data-act="toggle" data-id="${d.id}" data-f="add:${d.id}" aria-label="Add ${name} to this chart" title="Add to this chart">${SVG.plus}</button>`;
    /* the pin only on rows on this chart (Anthony); the gear wherever there is something to read */
    const tools = coming ? '<span class="ind-ic-sp" aria-hidden="true"></span>'
      : (on && !d.nochip ? `<button type="button" class="ind-ic ind-pin" data-act="pin" data-id="${d.id}" data-f="pin:${d.id}" aria-pressed="${pinned}" aria-label="${pinned ? 'Unpin ' + name + ' from' : 'Pin ' + name + ' to'} the chip strip" title="${pinned ? 'Unpin from' : 'Pin to'} the chip strip">${SVG.pin}</button>`
        : on ? '<span class="ind-ic-sp" aria-hidden="true" title="No chip: it stays off the strip"></span>' : '') +
        `<button type="button" class="ind-ic" data-act="gear" data-id="${d.id}" data-f="gear:${d.id}" aria-expanded="${open}"${open ? ` aria-controls="${setId}"` : ''} aria-label="${name} settings" title="Settings">${SVG.gear}</button>`;
    const x = on ? `<button type="button" class="ind-ic" data-act="remove" data-id="${d.id}" data-f="x:${d.id}" aria-label="Take ${name} off this chart" title="Take off this chart">${SVG.x}</button>` : '';
    const set = open && !coming ? `<div class="ind-set" id="${setId}" data-id="${d.id}"><div class="ind-set-line"><span class="ind-set-sw" style="--sw: ${d.sw}" aria-hidden="true"></span><span class="ind-set-t">${esc(d.opt)}</span></div>${optionsHtml(d.id)}${signalsHtml(d.id)}${colorsHtml(d.id)}</div>` : '';
    return `<div class="ind-item${coming ? ' is-coming' : ''}${shown ? ' is-shown' : ''}" data-id="${d.id}"><div class="ind-row">${lead}` +
      `<span class="sw" style="--sw: ${shown ? d.sw : 'var(--line-strong)'}" aria-hidden="true"></span><span class="ind-name">${name}</span>` +
      (coming ? '<span class="ind-tag">coming</span>' : '') + tools + x + `</div>${set}</div>`;
  }
  /* An indicator's real options in its gear panel (LivePrefs INDICATOR_OPTIONS): today the volume profile's hours. */
  /* on / off switches shown as a group of toggles (1.14.0): each a line of its own (Levels: the prior session's and the IB;
     the profile: its developing POC, VAH and VAL) */
  const TOG = (name, what) => ({ toggle: name, label: name, values: { on: ['On', what + ': shown'], off: ['Off', what + ': not shown'] } });
  const TOGGLE_GROUP = { levels: ['Lines', 'Each line on or off; the prior session\'s levels, the overnight high and low, and today\'s Initial Balance'],
    vp: ['Developing', 'The current session\'s point of control and value area, drawn as they build'],
    bands: ['Show', 'The basis (the simple average) and the faint fill between the bands'] };
  /* 1.34.0: a long list of values (the EMA and SMA lengths) is a select, the three lines' side by side in one row */
  const SELECT_GROUP = { ema: ['Lengths', 'Each line\'s length in bars; Off hides that line'], sma: ['Lengths', 'Each line\'s length in bars; Off hides that line'] };
  const LEN_SEL = (n, what) => ({ select: 'Line ' + n, label: 'Line ' + n,
    values: Object.fromEntries(['off'].concat(LP.MA_LENS).map(v => [v, v === 'off' ? ['Off', what + ' line ' + n + ': not drawn'] : [v, what + ' line ' + n + ': ' + v + ' bars']])) });
  const vals = (list, f) => Object.fromEntries(list.map(v => [v, f(v)]));
  const OPTION_TEXT = { vp: { session: { label: 'Hours', values: { full: ['Session', 'Every trade from 18:00 ET'], rth: ['RTH', '9:30 to 16:00 ET (13:00 on NYSE early closes)'] } },
      dpoc: TOG('dPOC', 'The developing point of control'), dvah: TOG('dVAH', 'The developing value area high'), dval: TOG('dVAL', 'The developing value area low') },
    vwap: { session: { label: 'Hours', values: { full: ['Full session', 'From 18:00 ET (the default)'], rth: ['RTH only', 'From 09:30 ET to 16:00 ET; none outside regular hours'] } } },
    levels: Object.fromEntries(LP.LEVEL_LINES.map(L => [L.k, TOG(L.name, L.name)])),
    delta: { show: { label: 'Show', values: { cum: ['Cumulative', 'Candles of buys minus sells, from 0 at 18:00 ET'], bar: ['Bar delta', 'Each bar\'s own buys minus sells, above or below zero'] } },
      div: { label: 'Show divergences', values: { off: ['Off', 'No divergence arrows'], on: ['On', 'Arrows at swings where price and delta disagree (Anthony\'s DeltaDivergenceSignal), from the page\'s opening'] } } },
    ema: { len1: LEN_SEL(1, 'EMA'), len2: LEN_SEL(2, 'EMA'), len3: LEN_SEL(3, 'EMA') },
    sma: { len1: LEN_SEL(1, 'SMA'), len2: LEN_SEL(2, 'SMA'), len3: LEN_SEL(3, 'SMA') },
    bands: { len: { label: 'Length', values: vals(LP.INDICATOR_OPTIONS.bands.len, v => [v, 'The average and deviation of the last ' + v + ' closes']) },
      dev: { label: 'Deviations', values: vals(LP.INDICATOR_OPTIONS.bands.dev, v => [v, 'The bands ' + v + ' standard deviations above and below the basis']) },
      basis: TOG('Basis', 'The basis, the simple average (dashed)'), fill: TOG('Fill', 'The faint fill between the bands') },
    rsi: { len: { label: 'Length', values: vals(LP.INDICATOR_OPTIONS.rsi.len, v => [v, 'Wilder\'s smoothing over ' + v + ' bars']) },
      levels: { label: 'Levels', values: vals(LP.INDICATOR_OPTIONS.rsi.levels, v => [v, 'Dashed lines at ' + v.replace('/', ' and ')]) } } };
  /*
   * The signals' own settings in their gears (G1c), each a number box with the NinjaScript file's name for it and its
   * range: the absorption bars' per instrument and chart type, the divergence's (with Show divergences on), and the
   * large-print floors with the bubbles' Auto. A box applies as it is typed when it holds an allowed value (saved, the
   * signals replayed); leaving it puts the value in use back.
   */
  const SIG_TEXT = {
    LookbackPeriod: ['Lookback period', 'bars', 'Bars averaged for the volume spike (LookbackPeriod)'],
    VolumeMultiplier: ['Volume multiplier', 'x', 'The bar\'s volume against that average (VolumeMultiplier)'],
    RejectionZone: ['Rejection zone', 'of bar', 'The close in the top or bottom of the bar\'s range (RejectionZone)'],
    AggregationWindowMs: ['Aggregation window', 'ms', 'Same side prints at one price within this, added up (AggregationWindowMs)'],
    SwingLookback: ['Swing lookback', 'bars', 'Bars each side that confirm a swing (SwingLookback)'],
    MinBarsBetweenSwings: ['Min bars between swings', 'bars', 'MinBarsBetweenSwings'],
    MinDivergencePct: ['Min divergence', '', 'Price apart by this times 1% or delta by this share of the earlier swing\'s (MinDivergencePct)'],
  };
  const sigStep = spec => spec.int ? '1' : spec.max <= 1 ? '0.01' : '0.1';
  function numRow(group, key, spec, value) {
    const t = SIG_TEXT[key], id = p + 'sig-' + group + '-' + key;
    return `<div class="ind-num"><label class="ind-num-n" for="${id}" title="${esc(t[2])}">${esc(t[0])}</label>` +
      `<input class="ind-hex ind-num-in" id="${id}" type="number" inputmode="decimal" min="${spec.min}" max="${spec.max}" step="${sigStep(spec)}" value="${value}" data-sig="${group}:${key}" data-f="sig:${group}:${key}" title="${esc(t[2])}, ${spec.min} to ${spec.max}">` +
      `<span class="ind-num-u">${esc(t[1])}</span></div>`;
  }
  const typeLabel = () => S.tf === 'range' ? 'Range ' + ranges[S.root] : TF[S.tf].label;
  function floorsHtml() {
    const f = sigFloors[S.root], id = p + 'sigFloor-';
    return `<div class="ind-num ind-num-2"><span class="ind-num-n">Large trade, ${esc(S.root)}</span>` +
      `<label class="ind-num-l" for="${id}rth">RTH</label><input class="ind-hex ind-num-in" id="${id}rth" type="number" inputmode="numeric" min="1" max="100000" step="1" value="${f.rth}" data-sig="floor:rth" data-f="sig:floor:rth" title="${esc(S.root)} large trade floor, 09:30 to 16:15 ET">` +
      `<label class="ind-num-l" for="${id}eth">Overnight</label><input class="ind-hex ind-num-in" id="${id}eth" type="number" inputmode="numeric" min="1" max="100000" step="1" value="${f.eth}" data-sig="floor:eth" data-f="sig:floor:eth" title="${esc(S.root)} large trade floor, the rest of the session"></div>`;
  }
  /* A signal's number box: an allowed value is saved and applied at once; anything else is marked and kept as typed. */
  function sigInput(el) {
    const [g, k] = el.dataset.sig.split(':'), v = el.value;
    const ok = g === 'abs' ? prefs.setAbsorptionSetting(S.root, sigType(), k, v) : g === 'div' ? prefs.setDivergenceSetting(k, v) : g === 'floor' ? prefs.setLargeFloor(S.root, k, v) : false;
    if (!ok) { el.setAttribute('aria-invalid', 'true'); return; }
    el.removeAttribute('aria-invalid');
    sigChanged(g === 'floor');
  }
  /* Leaving a box: the value in use back in it. */
  function sigShown(el) {
    const [g, k] = el.dataset.sig.split(':');
    el.removeAttribute('aria-invalid');
    el.value = g === 'abs' ? prefs.absorptionSettings(S.root, sigType())[k] : g === 'div' ? prefs.divergenceSettings()[k] : sigFloors[S.root][k];
  }
  function signalsHtml(id) {
    if (id === 'absorption') {
      const a = prefs.absorptionSettings(S.root, sigType());
      return `<div class="ind-nums"><div class="ind-cap-in">${esc(S.root)}, ${esc(typeLabel())}</div>` +
        Object.keys(LP.ABS_SPEC).map(k => numRow('abs', k, LP.ABS_SPEC[k], a[k])).join('') + floorsHtml() +
        '<span class="ind-set-note">Each instrument and bar type keeps its own. The floors are the bubbles\' and Time and Sales\' too.</span></div>';
    }
    if (id === 'bubbles') {
      const auto = prefs.bubbleAuto(S.root), lbl = p + 'sigAuto';
      return `<div class="ind-nums">${floorsHtml()}` +
        `<div class="ind-set-opt"><span class="glabel" id="${lbl}">Floor</span><span class="seg sans ind-opt" role="group" aria-labelledby="${lbl}">` +
        `<button type="button" data-act="sigauto" data-v="off" data-f="sigauto:off" aria-pressed="${!auto}" title="The RTH and overnight floors above">Fixed</button>` +
        `<button type="button" data-act="sigauto" data-v="on" data-f="sigauto:on" aria-pressed="${auto}" title="The session's top 1% of trade sizes">Auto</button></span>` +
        `<span class="ind-set-note">${auto ? 'Auto: the session\'s top 1% of sizes' + (SIG.bubbles && SIG.bubbles.autoFloor !== null ? ' (now ' + SIG.bubbles.autoFloor + ')' : ', the fixed floor until 200 have traded') : 'The floors above, for ' + esc(S.root)}</span></div></div>`;
    }
    if (id === 'delta' && S.options.delta.div === 'on') {
      const d = prefs.divergenceSettings();
      return '<div class="ind-nums">' + Object.keys(LP.DIV_SPEC).map(k => numRow('div', k, LP.DIV_SPEC[k], d[k])).join('') +
        '<span class="ind-set-note">Cyan below a bullish swing, yellow above a bearish one; hollow until the swing is confirmed (the colors are the absorption bars\').</span></div>';
    }
    return '';
  }
  function optionsHtml(id) {
    if (!Object.prototype.hasOwnProperty.call(LP.INDICATOR_OPTIONS, id)) return '';
    const keys = Object.keys(LP.INDICATOR_OPTIONS[id]), togs = keys.filter(k => OPTION_TEXT[id][k].toggle);
    const tg = !togs.length ? '' : (() => {
      const lblId = p + 'indTog-' + id, g = TOGGLE_GROUP[id];
      return `<div class="ind-set-opt ind-togs-row"><span class="glabel" id="${lblId}" title="${esc(g[1])}">${esc(g[0])}</span><span class="ind-togs" role="group" aria-labelledby="${lblId}">` +
        togs.map(k => { const on = S.options[id][k] === 'on', t = OPTION_TEXT[id][k];
          return `<button type="button" class="ind-tog" data-act="opt" data-id="${id}" data-k="${k}" data-v="${on ? 'off' : 'on'}" data-f="tog:${id}:${k}" aria-pressed="${on}" title="${esc(t.values[on ? 'on' : 'off'][1])}; click to turn it ${on ? 'off' : 'on'}">${esc(t.toggle)}</button>`; }).join('') + '</span></div>';
    })();
    const sels = keys.filter(k => OPTION_TEXT[id][k].select);
    const sl = !sels.length ? '' : (() => {
      const lblId = p + 'indSel-' + id, g = SELECT_GROUP[id], who = esc(defOf(id).name);
      return `<div class="ind-set-opt"><span class="glabel" id="${lblId}" title="${esc(g[1])}">${esc(g[0])}</span><span class="ind-sels" role="group" aria-labelledby="${lblId}">` +
        sels.map(k => { const t = OPTION_TEXT[id][k], cur = S.options[id][k];
          return `<select class="acct-sel ind-sel" data-act="optsel" data-id="${id}" data-k="${k}" data-f="sel:${id}:${k}" aria-label="${who} ${esc(t.select)} length" title="${esc(t.values[cur][1])}">` +
            LP.INDICATOR_OPTIONS[id][k].map(v => `<option value="${v}"${v === cur ? ' selected' : ''}>${esc(t.values[v][0])}</option>`).join('') + '</select>'; }).join('') +
        `</span><span class="ind-set-note">${esc(g[1])}</span></div>`;
    })();
    return sl + keys.filter(k => !OPTION_TEXT[id][k].toggle && !OPTION_TEXT[id][k].select).map(k => {
      const t = OPTION_TEXT[id][k], cur = S.options[id][k], lblId = p + 'indOpt-' + id + '-' + k;
      const btns = LP.INDICATOR_OPTIONS[id][k].map(v => `<button type="button" data-act="opt" data-id="${id}" data-k="${k}" data-v="${v}" data-f="opt:${id}:${k}:${v}" aria-pressed="${v === cur}" title="${esc(t.values[v][1])}">${esc(t.values[v][0])}</button>`).join('');
      return `<div class="ind-set-opt"><span class="glabel" id="${lblId}">${esc(t.label)}</span><span class="seg sans ind-opt" role="group" aria-labelledby="${lblId}">${btns}</span><span class="ind-set-note">${esc(t.values[cur][1])}</span></div>`;
    }).join('') + tg;
  }
  /* An indicator's colors in its gear panel (1.9.0): a picker and a hex box each, and Default colors. Every chart on
     this page and its storage prefix shares them, as the Colors panel's; an indicator preset saves them all. */
  function colorsHtml(id) {
    const list = LP.INDICATOR_COLORS.filter(c => c.id === id);
    if (!list.length) return '';
    const who = esc(defOf(id).name);
    return '<div class="ind-colors">' + list.map(c => {
      const lbl = p + 'indCol-' + c.key;
      return `<div class="ind-color"><span class="ind-color-n" id="${lbl}">${esc(c.name)}</span>` +
        `<input type="color" data-ck="${c.key}" data-f="col:${c.key}" value="${IC[c.key].toLowerCase()}" aria-labelledby="${lbl}" title="${who}: ${esc(c.name)}">` +
        `<input type="text" class="ind-hex" data-hk="${c.key}" data-f="hex:${c.key}" value="${IC[c.key]}" maxlength="7" spellcheck="false" autocomplete="off" aria-label="${who} ${esc(c.name)} hex"></div>`;
    }).join('') +
      `<div class="ind-colors-foot"><button type="button" class="ind-rec" data-act="coldef" data-id="${id}" data-f="coldef:${id}">Default colors</button>` +
      '<span class="ind-set-note">Save them all as an indicator preset in Colors.</span></div></div>';
  }
  /* A hex box: #RRGGBB, #RGB, the # may be left out (as the Colors panel's). */
  const hexOf = text => {
    let v = String(text).trim(); if (v[0] !== '#') v = '#' + v;
    if (/^#[0-9a-f]{3}$/i.test(v)) v = '#' + v[1] + v[1] + v[2] + v[2] + v[3] + v[3];
    return /^#[0-9a-f]{6}$/i.test(v) ? v.toUpperCase() : null;
  };
  function renderMenu() {
    const body = $('indBody'), c = LP.Pane.counts(IS);
    $('indSum').textContent = c.on ? c.shown + ' shown' + (c.hidden ? ', ' + c.hidden + ' hidden' : '') : 'none on this chart';
    const hide = $('indHideAll'), label = LP.Pane.hideLabel(IS);
    hide.textContent = label;
    hide.disabled = label === 'Hide all (0)';
    hide.title = label === 'Restore' ? 'Show again the ones Hide all hid' : 'Hide every indicator on this chart, settings kept. The open trade, working orders and stop and target lines always stay.';
    const focusKey = document.activeElement && body.contains(document.activeElement) ? document.activeElement.dataset.f : null;
    let html = M.note ? `<div class="ind-note">${esc(M.note)}</div>` : '';
    const q = M.q.trim();
    if (q) {
      const found = LP.searchIndicators(q).filter(hostOnly);
      html += `<div class="ind-cap">${found.length ? 'Results' : 'No match'}</div>` + found.map(rowHtml).join('');
    } else {
      if (IS.recent.length) html += '<div class="ind-recent"><span class="ind-cap-in">Recent</span>' + IS.recent.map(id => {
        const d = defOf(id), shown = IS.ind[id].on && IS.ind[id].shown;
        return `<button type="button" class="ind-rec" data-act="toggle" data-id="${id}" data-f="rec:${id}" aria-pressed="${shown}" aria-label="${esc(d.name)}" title="${esc(d.name)}: click to ${IS.ind[id].on ? (shown ? 'hide' : 'show') : 'add'}">${esc(d.short)}</button>`;
      }).join('') + '</div>';
      html += '<div class="ind-cap">On this chart</div>';
      const onChart = IND.filter(d => IS.ind[d.id].on);
      html += onChart.length ? onChart.map(rowHtml).join('') : '<div class="ind-empty">Nothing on this chart yet: add one from a group below.</div>';
      html += '<div class="ind-sep"></div>';
      for (const cat of LP.CATEGORIES) {
        const all = ALL_DEFS.filter(d => d.cat === cat.id), open = M.cat === cat.id;
        html += `<button type="button" class="ind-cat" data-act="cat" data-id="${cat.id}" data-f="cat:${cat.id}" aria-expanded="${open}"><span class="ind-caret${open ? ' is-open' : ''}" aria-hidden="true"></span><span class="ind-cat-name">${esc(cat.name)}</span><span class="ind-cat-n">${all.length}</span></button>`;
        if (open) {
          const rows = all.filter(d => d.coming || !IS.ind[d.id].on);
          html += rows.length ? rows.map(rowHtml).join('') : '<div class="ind-empty">All on this chart</div>';
        }
      }
      html += '<div class="ind-coming">Coming: time and sales</div>';
    }
    body.innerHTML = html;
    /* 1.14.0 (no scrolling, ever): on the page and in the workspace the open gear's settings show in a card beside the
       menu (live.css .side-gears), not under its row, so the menu keeps its height and fits the screen */
    $('indPanel').classList.toggle('has-gear', !!body.querySelector('.ind-set'));
    /* one live region, changed only when its text changes, so a screen reader hears the result count and notes once */
    const said = M.note || (q ? (() => { const n = LP.searchIndicators(q).length; return n ? n + (n === 1 ? ' match' : ' matches') : 'No match'; })() : '');
    if ($('indLive').textContent !== said) $('indLive').textContent = said;
    if (!$('indPanel').hidden && placeMenu) placeMenu();       // its size changed: placed again so it stays on screen
    if (focusKey) {                                                 // keep the keyboard where it was
      const alt = { 'sw:': 'add:', 'add:': 'sw:', 'x:': 'add:', 'rec:': 'rec:' };
      let el = body.querySelector(`[data-f="${focusKey}"]`);
      if (!el) for (const k of Object.keys(alt)) if (focusKey.startsWith(k)) el = body.querySelector(`[data-f="${alt[k] + focusKey.slice(k.length)}"]`);
      (el || $('indQ')).focus();
    }
  }
  function renderChips() {
    const strip = $('indChips'), pinned = IND.filter(d => IS.ind[d.id].on && IS.ind[d.id].pin);
    strip.classList.toggle('is-empty', !pinned.length);
    strip.innerHTML = pinned.map(d => {
      const shown = IS.ind[d.id].shown;
      return `<button type="button" class="ind-chip" data-id="${d.id}" aria-pressed="${shown}" aria-haspopup="dialog" aria-expanded="${popId === d.id}" aria-label="${esc(d.name)}" title="${esc(d.name)}: ${shown ? 'shown' : 'hidden'}; click for its settings and switch">` +
        `<span class="sw" style="--sw: ${shown ? d.sw : 'var(--line-strong)'}" aria-hidden="true"></span>` +
        (SLIM ? `<span class="ind-chip-c" aria-hidden="true">${esc(d.code)}</span>` : `<span class="ind-chip-t" aria-hidden="true">${esc(d.short)}</span><span class="ind-chip-l" aria-hidden="true">${esc(d.letter)}</span>`) + '</button>';
    }).join('') + '<button type="button" class="ind-chip-more" aria-haspopup="true" aria-expanded="false" hidden></button><div class="ind-chip-list" role="group" aria-label="More pinned indicators" hidden></div>';
    strip.appendChild(chipPop);                              // the chip's settings (1.14.0), kept across redraws
    fitChips();
    if (popId) renderPop();
  }
  /* In a host's slim header (toolbar: false) the strip has the room the header leaves: 2-letter chips, and those that do
     not fit go behind a "+N" chip that opens a small list of them (the same chips). The header never wraps or scrolls.
     1.14.0: with up to ten chips, a host's own toolbar does the same once its one-letter chips do not fit either. */
  let chipListOpen = false;
  function unlistChips() {
    const strip = $('indChips'), more = strip.querySelector('.ind-chip-more'), list = strip.querySelector('.ind-chip-list');
    if (!more || !list) return;
    for (const c of [...list.children]) strip.insertBefore(c, more);
    more.hidden = true;
  }
  function fitSlimChips() {
    const strip = $('indChips'), more = strip.querySelector('.ind-chip-more'), list = strip.querySelector('.ind-chip-list');
    if (!more || !list) return;
    unlistChips();
    const over = () => strip.scrollWidth > strip.clientWidth + 1;
    if (over()) {
      more.hidden = false;
      const shown = [...strip.querySelectorAll(':scope > .ind-chip[data-id]')];
      let n = 0;
      do { const c = shown.pop(); if (!c) break; list.insertBefore(c, list.firstChild); n++; more.textContent = '+' + n; } while (over());
      more.setAttribute('aria-label', n + ' more pinned ' + (n === 1 ? 'indicator' : 'indicators'));
      more.title = [...list.children].map(c => c.getAttribute('aria-label')).join(', ');
    }
    showChipList(chipListOpen && !more.hidden);
  }
  /* A chip opens its indicator's settings (1.14.0, Anthony: "many times a day"): the gear's card, in a popover dropped
     from the chip, with an on/off switch at the top. Off hides the indicator and keeps the chip, so the same popover
     turns it back on; unpinning stays in the menu. Closed by a click outside, Escape or the chip again; the focus then
     leaves it (handBack), so the hotkeys work at once. Placed fixed (a header clips its overflow), under the chip, or
     flipped up or left near an edge; it never scrolls. */
  const handBack = el => { if (el && document.activeElement === el) el.blur(); };
  function popHtml(id) {
    const d = defOf(id), st = IS.ind[id], shown = st.on && st.shown, name = esc(d.name);
    return `<div class="chip-pop-head"><button type="button" class="ind-switch" data-act="popsw" data-id="${id}" data-f="popsw:${id}" aria-pressed="${shown}" aria-label="${shown ? 'Hide' : 'Show'} ${name}" title="${shown ? 'Hide' : 'Show'}; the chip and the settings are kept"><span class="knob" aria-hidden="true"></span></button>` +
      `<span class="chip-pop-name">${name}</span><span class="chip-pop-state">${shown ? 'On' : 'Off'}</span></div>` +
      `<div class="ind-set-line"><span class="ind-set-sw" style="--sw: ${d.sw}" aria-hidden="true"></span><span class="ind-set-t">${esc(d.opt)}</span></div>` +
      optionsHtml(id) + signalsHtml(id) + colorsHtml(id);
  }
  function chipOf(id) {
    const strip = $('indChips'), c = strip.querySelector(`:scope > .ind-chip[data-id="${id}"]`);
    if (c) return c;
    const more = strip.querySelector('.ind-chip-more');
    return more && !more.hidden ? more : null;               // behind "+N": dropped from it
  }
  function placePop() {
    const a = chipOf(popId); if (!a) return;
    const r = a.getBoundingClientRect(), w = chipPop.offsetWidth, h = chipPop.offsetHeight, W = window.innerWidth, H = window.innerHeight;
    /* clear of the order ticket (review D2): in the workspace never over the ticket's panel, so Flatten, Close, Cancel all
       and the ticket's buttons stay reachable */
    const avoid = [...document.querySelectorAll('.ws-panel[data-type="ticket"]')].map(e => e.getBoundingClientRect());
    const base = r.bottom;
    const fits = (x, y) => x >= 8 && y >= 8 && x + w <= W - 8 && y + h <= H - 8 && !avoid.some(q => x < q.right && x + w > q.left && y < q.bottom && y + h > q.top);
    const xs = [r.left, r.right - w].concat(avoid.map(q => q.left - 8 - w), avoid.map(q => q.right + 8));
    const ys = [base + 6, r.top - 6 - h].concat(avoid.map(q => q.bottom + 6));
    let at = null;
    for (const y of ys) { for (const x of xs) if (fits(x, y)) { at = [x, y]; break; } if (at) break; }
    if (!at) at = [Math.max(8, Math.min(r.left, W - 8 - w)), Math.max(8, Math.min(base + 6, H - 8 - h))];   // whole on screen at least
    chipPop.style.top = Math.round(at[1]) + 'px'; chipPop.style.left = Math.round(at[0]) + 'px';
  }
  function renderPop() {
    const st = popId && IS.ind[popId];
    if (!st || !st.on || !st.pin) { closePop(false); return; }   // taken off the chart or unpinned: nothing to show
    const focusKey = document.activeElement && chipPop.contains(document.activeElement) ? document.activeElement.dataset.f : null;
    chipPop.innerHTML = popHtml(popId);
    placePop();
    if (focusKey) { const el = chipPop.querySelector(`[data-f="${focusKey}"]`); if (el) el.focus(); }
  }
  function openPop(id) {
    if (popId === id) { closePop(true); return; }
    if (!$('indPanel').hidden && openMenu) openMenu(false);
    showChipList(false);
    popId = id; chipPop.hidden = false;
    chipPop.setAttribute('aria-label', defOf(id).name + ' settings');
    for (const c of $('indChips').querySelectorAll('.ind-chip[data-id]')) c.setAttribute('aria-expanded', String(c.dataset.id === id));
    renderPop();
  }
  function closePop(back) {
    if (!popId) return;
    popId = null; chipPop.hidden = true; chipPop.innerHTML = '';
    for (const c of $('indChips').querySelectorAll('.ind-chip[data-id]')) c.setAttribute('aria-expanded', 'false');
    if (back) handBack(document.activeElement);              // the focus goes back to the page: hotkeys work at once
  }
  function showChipList(v) {
    const strip = $('indChips'), more = strip.querySelector('.ind-chip-more'), list = strip.querySelector('.ind-chip-list');
    if (!more || !list) return;
    chipListOpen = v;
    list.hidden = !v; more.setAttribute('aria-expanded', String(v));
    if (!v) return;
    const r = more.getBoundingClientRect();                 // fixed: the header strip clips its overflow
    list.style.top = Math.round(r.bottom + 4) + 'px';
    list.style.left = Math.round(Math.max(8, Math.min(window.innerWidth - list.offsetWidth - 8, r.left))) + 'px';
  }
  /* The strip never wraps and never moves the toolbar (review N4): it always keeps room for a full strip of one-letter
     chips (6), so pinning or unpinning cannot change the toolbar's lines, and chips show their names only when that
     fits without adding a toolbar line; otherwise each is one letter. */
  function fitChips() {
    if (SLIM) { fitSlimChips(); return; }                  // the workspace's 2-letter chips, the rest behind "+N"
    const strip = $('indChips'), bar = strip.closest('.bar');
    unlistChips();
    const most = Math.min(LP.PIN_MAX, IND.filter(d => !d.nochip && !d.coming).length);   // room for every chip there can be
    const room = Math.min(most * 30 + (most - 1) * 4, Math.max(0, bar.clientWidth - $('indWrap').offsetWidth - 8));
    strip.style.setProperty('--chip-room', room + 'px');
    strip.classList.add('is-narrow');
    const h = bar.offsetHeight;
    strip.classList.remove('is-narrow');
    if (bar.offsetHeight > h || strip.scrollWidth > strip.clientWidth + 1) strip.classList.add('is-narrow');
    if (strip.scrollWidth > strip.clientWidth + 1) fitSlimChips();   // one letter each still too wide: the rest behind "+N"
    else showChipList(false);
  }
  function syncIndicators() {
    const c = LP.Pane.counts(IS);
    $('indCount').textContent = c.shown + '/' + c.on;
    $('indBtn').setAttribute('aria-label', 'Indicators, ' + c.shown + ' shown of ' + c.on + ' on this chart');
    renderChips();
    if (!$('indPanel').hidden) renderMenu();
  }
  const STRIP_FULL = () => 'The chip strip holds ' + LP.PIN_MAX + ': unpin one to pin another.';
  function indAction(act, id) {
    M.note = '';
    if (act === 'toggle') {
      const adding = !IS.ind[id].on, full = LP.Pane.pinFull(IS);
      if (adding && full) M.note = LP.INDICATORS.find(d => d.id === id).name + ' added without a chip. ' + STRIP_FULL();
      changeIndicators(LP.Pane.toggleOp(IS, id));
    } else if (act === 'remove') { if (M.gear === id) M.gear = null; changeIndicators(st => LP.Pane.remove(st, id)); }
    else if (act === 'pin') {
      const v = !IS.ind[id].pin;
      if (v && LP.Pane.pinFull(IS)) { M.note = STRIP_FULL(); renderMenu(); return; }   // refused: the strip is full
      changeIndicators(st => LP.Pane.pin(st, id, v));
    }
    else if (act === 'gear') { M.gear = M.gear === id ? null : id; renderMenu(); }
    else if (act === 'coldef') {
      const set = {}; for (const c of LP.INDICATOR_COLORS) if (c.id === id) set[c.key] = c.def;
      setIndicatorColors(set);
      renderMenu();
    }
    else if (act === 'cat') { M.cat = M.cat === id ? null : id; renderMenu(); }
  }
  let openMenu, placeMenu = null;
  {
    const wrap = $('indWrap'), btn = $('indBtn'), panel = $('indPanel'), q = $('indQ');
    /* The panel stays inside the chart's own element (a pane can be narrow, and a host may clip it). */
    const place = () => {
      /* 1.14.0 (no scrolling, ever): in the workspace the menu is placed where it fits whole: below the button, else as
         high as it must; moved left to stay on screen. Only a menu taller than the window scrolls its list. */
      if (SLIM) {
        const b = btn.getBoundingClientRect(), w = wrap.getBoundingClientRect();
        const below = b.bottom, room = window.innerHeight - 8;
        /* 1.34.0 (the audit): never under the host's top bar (the workspace's .ws-top sits over the panels): a tall menu moved up
           stops just below it, and its list scrolls inside when even that is not room enough */
        const bar = document.querySelector('.ws-top'), minTop = bar ? Math.ceil(bar.getBoundingClientRect().bottom) + 6 : 8;
        panel.style.maxWidth = Math.max(220, Math.floor(window.innerWidth - 16)) + 'px';
        panel.style.maxHeight = '';
        /* 1.39.1: the gear's card beside the menu only when the menu and the card fit side by side on the screen; else (a phone,
           a 400 px window) the card goes in the menu's list under its row (gear-in), as on a host's chart, and scrolls with it.
           Decided before the menu's height is measured, as it changes that height */
        const card = panel.querySelector('.ind-set'), gear = !!card && panel.classList.contains('has-gear');
        panel.classList.remove('gear-left', 'gear-in');
        if (card) { card.style.top = ''; card.style.maxHeight = ''; }
        const side = gear && panel.offsetWidth + card.offsetWidth + 8 <= window.innerWidth - 16;
        if (gear && !side) panel.classList.add('gear-in');
        const h = panel.offsetHeight;
        let top = below + 6;
        if (top + h > room) top = Math.max(minTop, room - h);
        panel.style.top = Math.round(top - w.top) + 'px';
        if (top + h > room) panel.style.maxHeight = Math.max(120, Math.floor(room - top)) + 'px';
        panel.style.left = '0px';
        const extra = side ? card.offsetWidth + 8 : 0;          // the gear's card beside it
        const over = panel.getBoundingClientRect().right + extra - (window.innerWidth - 8);
        if (over > 0) panel.style.left = -Math.ceil(Math.min(over, w.left - 8)) + 'px';
        if (extra) {                                             // the card on the left when the right has no room; up as needed
          if (card.getBoundingClientRect().right > window.innerWidth - 8) panel.classList.add('gear-left');
          /* 1.39.1: never taller than the room between the top bar and the window's foot: a taller card scrolls inside itself */
          card.style.maxHeight = Math.max(120, Math.floor(room - minTop)) + 'px';
          const cr = card.getBoundingClientRect(), cb = cr.bottom - room;
          if (cb > 0) card.style.top = Math.round(-1 - Math.min(cb, Math.max(0, cr.top - minTop))) + 'px';   // up as needed, never under the top bar
        } else if (gear && !side) {                              // in the list: scrolled into its sight, as little as needed
          const lb = $('indBody').getBoundingClientRect(), cr = card.getBoundingClientRect();
          if (cr.bottom > lb.bottom) $('indBody').scrollTop += Math.ceil(Math.min(cr.bottom - lb.bottom, cr.top - lb.top));
          else if (cr.top < lb.top) $('indBody').scrollTop -= Math.ceil(lb.top - cr.top);
        }
        return;
      }
      const r = rootEl.getBoundingClientRect(), b = btn.getBoundingClientRect(), w = wrap.getBoundingClientRect();
      const below = b.bottom;                                     // a host's chart with its toolbar: inside the chart, as before
      panel.style.top = Math.round(below - w.top + 6) + 'px';
      panel.style.maxWidth = Math.max(220, Math.floor(r.right - b.left - 8)) + 'px';
      panel.style.maxHeight = Math.max(200, Math.floor(Math.min(r.bottom, window.innerHeight) - below - 14)) + 'px';
    };
    placeMenu = place;
    /* 1.39.1: the window resized while the menu is open (a browser bar shown, the window made smaller): placed again, so it stays
       below the top bar and on screen */
    listen(window, 'resize', () => { if (!panel.hidden) place(); });   // removed by destroy()
    openMenu = (v, from) => {
      if (v === !panel.hidden) { if (v) q.focus(); return; }
      panel.hidden = !v; btn.setAttribute('aria-expanded', String(v));
      if (v) {
        closePop(false);
        M.returnTo = from && from !== document.body && !wrap.contains(from) ? from : btn;
        M.cat = null; M.q = ''; q.value = ''; M.note = '';            // groups folded and a clean search on every open (Anthony)
        place(); renderMenu(); q.focus(); q.select();
      } else { M.gear = null; M.note = ''; M.q = ''; q.value = ''; $('indLive').textContent = ''; }   // reopening shows the normal view (review S2)
    };
    const close = refocus => {
      if (panel.hidden) return;
      openMenu(false);
      if (refocus) { const to = M.returnTo && M.returnTo.isConnected ? M.returnTo : btn; to.focus(); }
    };
    btn.addEventListener('click', () => { if (panel.hidden) openMenu(true, btn); else close(false); });
    q.addEventListener('input', () => { M.q = q.value; renderMenu(); });
    q.addEventListener('keydown', e => {
      if (e.key !== 'Enter' || !M.q.trim()) return;                 // Enter adds or shows the first match, never hides it
      const first = LP.searchIndicators(M.q).find(d => !d.coming);
      if (!first) return;
      e.preventDefault();
      if (!IS.ind[first.id].on) indAction('toggle', first.id);
      else if (!IS.ind[first.id].shown) { M.note = ''; changeIndicators(st => LP.Pane.add(st, first.id)); }
    });
    panel.addEventListener('click', e => {
      const b = e.target.closest('button[data-act]');
      if (!b || !panel.contains(b)) return;
      if (b.dataset.act === 'opt') { M.note = ''; setIndicatorOption(b.dataset.id, b.dataset.k, b.dataset.v); return; }   // saved per pane, as it is
      if (b.dataset.act === 'sigauto') { prefs.setBubbleAuto(S.root, b.dataset.v === 'on'); sigChanged(false); renderMenu(); return; }
      indAction(b.dataset.act, b.dataset.id);
    });
    /* a color picker or hex box in a gear: applied as it changes, the menu is not drawn again (a picker stays open) */
    panel.addEventListener('input', e => {
      if (e.target.dataset.sig && panel.contains(e.target)) { sigInput(e.target); return; }
      const t = e.target, k = t.dataset.ck || t.dataset.hk;
      if (!k || !panel.contains(t)) return;
      const v = t.dataset.ck ? t.value.toUpperCase() : hexOf(t.value);
      if (!v) { t.setAttribute('aria-invalid', 'true'); return; }
      t.removeAttribute('aria-invalid');
      setIndicatorColors({ [k]: v });
      const other = panel.querySelector(t.dataset.ck ? `input[data-hk="${k}"]` : `input[data-ck="${k}"]`);
      if (other) other.value = t.dataset.ck ? v : v.toLowerCase();
    });
    panel.addEventListener('change', e => {
      if (e.target.dataset.sig && panel.contains(e.target)) { sigShown(e.target); return; }
      if (e.target.dataset.act === 'optsel' && panel.contains(e.target)) { M.note = ''; setIndicatorOption(e.target.dataset.id, e.target.dataset.k, e.target.value); return; }   // 1.34.0: a length
      const t = e.target, k = t.dataset.hk;
      if (k && panel.contains(t)) { t.removeAttribute('aria-invalid'); t.value = IC[k]; }   // leaving the box puts the color in use back
    });
    $('indHideAll').addEventListener('click', () => { M.note = ''; changeIndicators(LP.Pane.hideAllOp(IS)); });
    $('indChips').addEventListener('click', e => {
      if (chipPop.contains(e.target)) return;                       // the popover's own clicks (below)
      if (e.target.closest('.ind-chip-more')) { if (popId) closePop(false); showChipList(!chipListOpen); return; }
      const b = e.target.closest('button.ind-chip[data-id]'); if (!b) return;
      openPop(b.dataset.id);                                     // 1.14.0: its settings and switch, not a toggle
      handBack(b);
    });
    /* the popover: the gear's own controls, and its switch */
    chipPop.addEventListener('click', e => {
      const b = e.target.closest('button[data-act]');
      if (!b || !chipPop.contains(b)) return;
      const id = b.dataset.id, act = b.dataset.act;
      if (act === 'popsw') {
        const v = !(IS.ind[id].on && IS.ind[id].shown);
        changeIndicators(v ? st => LP.Pane.add(st, id, false) : st => LP.Pane.setShown(st, id, false));   // the chip stays
        renderPop(); return;
      }
      if (act === 'opt') { setIndicatorOption(id, b.dataset.k, b.dataset.v); renderPop(); return; }
      if (act === 'sigauto') { prefs.setBubbleAuto(S.root, b.dataset.v === 'on'); sigChanged(false); renderPop(); return; }
      if (act === 'coldef') { const set = {}; for (const c of LP.INDICATOR_COLORS) if (c.id === id) set[c.key] = c.def; setIndicatorColors(set); renderPop(); }
    });
    chipPop.addEventListener('input', e => {
      const t = e.target;
      if (t.dataset.sig) { sigInput(t); return; }
      const k = t.dataset.ck || t.dataset.hk; if (!k) return;
      const v = t.dataset.ck ? t.value.toUpperCase() : hexOf(t.value);
      if (!v) { t.setAttribute('aria-invalid', 'true'); return; }
      t.removeAttribute('aria-invalid');
      setIndicatorColors({ [k]: v });
      const other = chipPop.querySelector(t.dataset.ck ? `input[data-hk="${k}"]` : `input[data-ck="${k}"]`);
      if (other) other.value = t.dataset.ck ? v : v.toLowerCase();
    });
    chipPop.addEventListener('change', e => {
      const t = e.target;
      if (t.dataset.sig) { sigShown(t); return; }
      if (t.dataset.act === 'optsel') { setIndicatorOption(t.dataset.id, t.dataset.k, t.value); renderPop(); return; }   // 1.34.0: a length
      if (t.dataset.hk) { t.removeAttribute('aria-invalid'); t.value = IC[t.dataset.hk]; }
      if (t.tagName === 'INPUT' && t.type === 'color') handBack(t);
    });
    listen(document, 'pointerdown', e => {
      if (!popId || chipPop.contains(e.target)) return;
      const c = e.target.closest && e.target.closest('.ind-chip, .ind-chip-more');
      if (c && $('indChips').contains(c)) return;                  // a chip: its own click decides
      closePop(true);
    });
    listen(document, 'keydown', e => { if (popId && e.key === 'Escape') { e.preventDefault(); closePop(true); } });
    listen(window, 'resize', () => { if (popId) placePop(); });
    listen(document, 'pointerdown', e => { if (!panel.hidden && !wrap.contains(e.target)) close(false); });
    listen(document, 'pointerdown', e => { if (chipListOpen && !$('indChips').contains(e.target)) showChipList(false); });
    listen(document, 'keydown', e => { if (chipListOpen && e.key === 'Escape') { e.preventDefault(); showChipList(false); const m = $('indChips').querySelector('.ind-chip-more'); if (m) m.focus(); } });
    wrap.addEventListener('keydown', e => {
      if (panel.hidden) return;
      if (e.key === 'Escape') { e.preventDefault(); e.stopPropagation(); close(true); return; }
      if ((e.key === 'ArrowDown' || e.key === 'ArrowUp') && panel.contains(e.target) && e.target.tagName !== 'SELECT') {
        const list = [...panel.querySelectorAll('input, button, select')].filter(el => !el.disabled && el.offsetParent !== null);
        const i = list.indexOf(e.target);
        if (i < 0) return;
        e.preventDefault();
        const next = list[(i + (e.key === 'ArrowDown' ? 1 : list.length - 1)) % list.length];
        if (next) next.focus();
      }
    });
    wrap.addEventListener('focusout', e => { if (!panel.hidden && e.relatedTarget && !wrap.contains(e.relatedTarget)) openMenu(false); });
    /* "/" opens this chart's menu only when the focus is inside this chart, or on the page itself (nothing focused) with
       the mouse over this chart (or it is the only chart). Never while typing in a box (order quantity, bracket ticks,
       range size), never while anything outside the chart has the focus (a host's dialog or fields), never with Ctrl,
       Alt or Cmd, and the PIN pad stops every key before it gets here. */
    listen(document, 'keydown', e => {
      if (e.key !== '/' || e.ctrlKey || e.metaKey || e.altKey || e.defaultPrevented || destroyed) return;
      const a = document.activeElement;
      if (a && (a.isContentEditable || /^(INPUT|TEXTAREA|SELECT)$/.test(a.tagName))) return;
      const onBody = !a || a === document.body || a === document.documentElement;
      if (!onBody && !rootEl.contains(a) && !wrap.contains(a)) return;   // the focus is elsewhere (a host dialog, another chart)
      const mine = !onBody || (hoverRoot ? hoverRoot === rootEl : mountedRoots.size === 1);
      if (!mine) return;
      e.preventDefault();
      openMenu(true, a);
    });
    rootEl.addEventListener('pointerenter', () => { hoverRoot = rootEl; });
    rootEl.addEventListener('pointerleave', () => { if (hoverRoot === rootEl) hoverRoot = null; });
    mountedRoots.add(rootEl);
    cleanups.push(() => { mountedRoots.delete(rootEl); if (hoverRoot === rootEl) hoverRoot = null; });
    if (typeof ResizeObserver === 'function') {
      const ro = new ResizeObserver(() => { fitChips(); if (!panel.hidden) place(); });
      ro.observe(rootEl);
      ro.observe(rootEl.querySelector('.bar'));                  // the toolbar's own width (a host resizing the pane)
      if (SLIM) ro.observe($('indChips'));                       // in the host's header: the room it has
      cleanups.push(() => ro.disconnect());
    }
  }
  $('acctPick').addEventListener('change', e => pickViewAccount(e.target.value));
  $('toolTrend').addEventListener('click', () => chart.setTool(chart.getTool() === 'trend' ? null : 'trend'));
  $('toolHline').addEventListener('click', () => chart.setTool(chart.getTool() === 'hline' ? null : 'hline'));
  $('toolProfile').addEventListener('click', () => chart.setTool(chart.getTool() === 'profile' ? null : 'profile'));
  $('clearDraw').addEventListener('click', clearDrawings);
  if (DWC && DW) {
    dwPanel = DWC.mountPanel({ doc: document, host: rootEl, chart, store: DW, fmt: p => Number(p).toFixed(precisionOf()),
      layerNow: drawLayerNow, setLayerNow: n => DW.setDraw(n), tf: drawTf, title:() => D.root + ' ' + (S.tf === 'range' ? 'Range ' + ranges[S.root] : TF[S.tf] ? TF[S.tf].label : '') });
    $('levelsBtn').addEventListener('click', () => dwPanel.toggle());
    /* 1.66.0: every chart mounts without its toolbar (the Levels button's home), so My levels is also in the chart's own
       Indicators menu, which every host shows; a host that must not show it (the Markup Studio's blind charts) passes
       levels: false */
    if (opt.levels !== false) {
      $('indLevels').hidden = false;
      $('indLevels').addEventListener('click', () => { if (openMenu) openMenu(false); dwPanel.open(); });
      /* 1.66.1: a selected drawing's set chip, and the Sets checklist for this chart (the two everyday actions) */
      if (DWC.mountChip) {
        dwChip = DWC.mountChip({ doc: document, host: rootEl, canvas: $('chart').querySelector('canvas'), chart, store: DW, tf: drawTf });
        dwSets = DWC.mountSets({ doc: document, host: rootEl, store: DW });
        cleanups.push(() => { dwChip.destroy(); dwSets.destroy(); });
      }
    }
    cleanups.push(DW.poll());
    if (FT) {                                            // 1.63.0: the fills' tags, read again every minute
      ftMenu = FTC.mountMenu({ doc: document, host: rootEl });
      setupFillTags();
      cleanups.push(FT.poll(loadTags));
      cleanups.push(() => ftMenu.destroy());
    }
    cleanups.push(() => dwPanel.destroy());
  } else $('levelsBtn').hidden = true;
  $('resetBtn').addEventListener('click', () => chart.reset());
  syncButtons();
  syncAccounts();

  /* order actions on the chart: only a host's chart (the workspace) has them, handed to the host */
  const KIND_TEXT = { limit: 'LMT', stop: 'STP' };
  const qtyShown = () => HT.qty;
  /* Shift held over the chart (1.10.0): a click buys here, a right click sells; the preview shows the buy and says what
     the right click would place. */
  const previewAt = price => {
    const qty = qtyShown(), last = lastPrice();
    return { side: 'buy', kind: OT.placeKind('buy', price, last), qty: isFinite(qty) ? qty : 0, note: 'click · right click: SELL ' + KIND_TEXT[OT.placeKind('sell', price, last)] };
  };
  if (HOST) {
    /* A host's chart (the workspace)  } else if (HOST) {
    /* A host's chart (the workspace): the mouse rules (Shift+click buys, Shift+right click or Ctrl+click sells), handed to
       the host with this chart's instrument and the kind this chart's own price gives (a limit or a stop; null with no
       price yet). */
    const call = (fn, a) => { try { fn.apply(HOST, a); } catch (e) { setTimeout(() => { throw e; }); } };
    const kindAt = (side, price) => { const last = lastPrice(); return last > 0 ? OT.placeKind(side, price, last) : null; };
    chart.setOrderPreview(previewAt);
    /* 1.16.0: the keys held on the click go to the host too (an entry-type modifier, ChartBridge 0.4.0's orderTypes) */
    chart.on('orderPlace', e => {
      if (lastUp && lastUp.ctrlKey) { flash(BOTH_KEYS, 'warn'); return; }
      if (armedHere()) call(HOST.place, ['buy', e.price, D.root, kindAt('buy', e.price), { ctrl: false, alt: !!(lastUp && lastUp.altKey), shift: true }]);
    });
    setupSellClicks((price, mods) => call(HOST.place, ['sell', price, D.root, kindAt('sell', price), mods]));
    chart.on('orderMove', e => { if (armedHere()) call(HOST.move, [e.id, e.price, D.root, e.from]); else renderHost(); });
    chart.on('orderCancel', e => { if (armedHere()) call(HOST.cancel, [e.id, D.root]); });
    chart.on('orderPlanAdd', e => { if (armedHere() && typeof HOST.planAdd === 'function') call(HOST.planAdd, [e.id, e.which, D.root]); });
  }

  /* Anything typed but not yet saved is saved when the page is closed, reloaded or hidden, and on destroy(). */
  const saveWaiting = () => {
    const box = $('rangeTicks');
    if (document.activeElement === box) {                  // mid-typing: save what Enter would commit
      const n = LP.clampRange(box.value);
      rangeTypedSave.cancel(); rangeTyped = null;
      saveRange(S.root, n === null ? ranges[S.root] : n);
    }
  };
  listen(window, 'pagehide', saveWaiting);
  listen(document, 'visibilitychange', () => { if (document.visibilityState === 'hidden') saveWaiting(); });

  /* ---------------- status line */
  every(() => {
    const f = median(delays.feed), l = median(delays.local);
    // 1.24.0: with ChartBridge 0.5.6's clock check, the clock's part and the real delay ("2435 ms = clock +2310 ms, real
    // 125 ms"), coloured by the real delay; without it as before
    $('dFeed').textContent = LP.feedText(f, pcClock);
    $('dFeed').className = LP.feedLevel(f, pcClock);
    $('dFeed').title = LP.clockNote(pcClock, ms => new Date(ms).toLocaleTimeString());
    // 1.15.0 (review): the local delay's p95 too
    const l95 = pct95(delays.local), ms = v => (v < 1 && v >= 0 ? '<1' : Math.round(v)) + ' ms';
    $('dLocal').textContent = l === null ? '-' : ms(l) + (l95 === null ? '' : ' (p95 ' + ms(l95) + ')');
    const s = chart.stats();
    $('fps').textContent = s.idle ? 'idle' : s.fps + ' fps · ' + s.drawMs.toFixed(1) + ' ms/frame';
    $('ticksSeen').textContent = ticksSeen.toLocaleString() + ' live ticks';
    // the clock crossing 9:30, 10:30 or 18:00, with or without trades; also while offline, when minutes missing
    // since the drop hide the IB (a 'gap') rather than leave a stale one up
    if (D.m1) { updateON(false); updateIB(false); }   // and 9:30 locking ONH and ONL
    // the full-session profile moves to the new session at 18:00 ET on the clock on weekday evenings; over a weekend
    // or a holiday it keeps the last session until the next session's first trade, and RTH never moves on the clock
    // (1.6.1, the engine's keep)
    if (D.vp) D.vp.advance(etNow());
    vpNote(); rangeNote(); syncNote();
  }, 500);

  if (document.fonts && document.fonts.load) {
    Promise.all([document.fonts.load('500 11px "IBM Plex Mono"'), document.fonts.load('600 10px "IBM Plex Sans Condensed"'), document.fonts.load('600 11px "IBM Plex Mono"')]).then(() => { if (!destroyed) { chart.setLayers({}); fitChips(); } }, () => {});
  }
  connect();

  /* ---------------- take it all down: socket, timers, listeners, the chart and its element */
  function destroy() {
    if (destroyed) return;
    try { saveWaiting(); } catch (e) { /* storage blocked */ }
    destroyed = true;
    clearTimeout(reconnectTimer); clearTimeout(flashTimer);
    for (const id of timers) clearTimeout(id);
    timers.clear();
    rangeTypedSave.cancel();
    for (const undo of cleanups.splice(0).reverse()) undo();
    const sock = ws; ws = null; connectSeq++;
    if (sock) { sock.onopen = sock.onmessage = sock.onclose = sock.onerror = null; try { sock.close(); } catch (e) { /* already closed */ } }
    themePanel.destroy();
    chart.destroy();
    rootEl.remove();
  }
  /* ---------------- for a host (the workspace): the view, the general settings and the colors (see mount above) */
  function setView(v) {
    if (destroyed || !v || typeof v !== 'object') return;
    const root = ROOTS.includes(v.root) ? v.root : S.root, tf = LP.TFS.includes(v.tf) ? v.tf : S.tf;
    const n = v.range === undefined || v.range === null ? null : LP.parseRange(v.range);
    const rootNew = root !== S.root, tfNew = tf !== S.tf, rangeNew = n !== null && n !== ranges[root];
    if (!rootNew && !tfNew && !rangeNew) return;
    if (n !== null) { ranges[root] = n; saveRange(root, n); }
    S.root = root; S.tf = tf;
    if (rootNew) saveSetting('root');
    if (tfNew) saveSetting('tf');
    syncButtons();
    if (rootNew) {
      subscribe(S.root);
    } else if (tfNew && (ticksMissing() || LP.daysFor(tf) > (D.days || 0))) subscribe(S.root);   // 1.15.0: or more days
    else if (tfNew || (rangeNew && S.tf === 'range')) rebuild();
    viewChanged();
  }
  function refreshSettings() {
    if (destroyed) return;
    const s = prefs.settings();
    if (s.glide !== S.glide) { S.glide = s.glide; chart.setMotion(GLIDE[S.glide]); }
    if (s.rangeMode !== S.rangeMode) { S.rangeMode = s.rangeMode; if (S.tf === 'range') rebuild(); }
    if (s.grid !== S.grid) { S.grid = s.grid; chart.setGrid(S.grid === 'on'); }
    if (roomFor(s) !== S.room) { S.room = roomFor(s); chart.setRoom(S.room); }
    if (s.atr !== S.atr) { S.atr = s.atr; readouts(); }
    syncButtons();
    sigRefresh();                                          // the signals' settings and the large-print floors (G1c)
  }
  function refreshColors() {
    if (destroyed) return;
    colorsQuiet = true;
    try {
      const ic = prefs.indicatorColors();
      if (LP.IND_COLOR_KEYS.some(k => ic[k] !== IC[k])) { IC = ic; applyIndicatorColors(); }
      let saved = null;
      try { saved = JSON.parse(window.localStorage.getItem(PREFIX + 'live-colors-v1')); } catch (e) { saved = null; }
      const cur = themePanel.get(), diff = {};
      for (const k of ['up', 'down', 'bg']) {
        const v = saved && typeof saved[k] === 'string' && /^#[0-9a-f]{6}$/i.test(saved[k]) ? saved[k].toUpperCase() : CE.DEFAULT_THEME[k];
        if (v && v !== cur[k]) diff[k] = v;
      }
      if (Object.keys(diff).length) themePanel.set(diff);
      else if (PR) renderPresets();
    } finally { colorsQuiet = false; }
  }
  colorsLive = true;
  /* 1.66.0: My levels from a host's own menu (the workspace's pane "..." menu): this chart's panel, its layer switches */
  const openLevels = () => { if (dwPanel && opt.levels !== false) { dwPanel.open(); return true; } return false; };
  const openSets = () => { if (dwSets) { dwSets.open(); return true; } return false; };   // 1.66.1
  return { destroy, chart, element: rootEl, paneId: PANE, clearDrawings, openLevels, openSets, setsOffered: () => !!dwSets, levelsOffered: () => !!dwPanel && opt.levels !== false,
    drawLayers: () => (DW ? DW.view() : null), setIndicatorOption, indicatorOptions: id => Object.assign({}, Object.prototype.hasOwnProperty.call(S.options, id) ? S.options[id] : {}),
    setView, view: () => ({ root: S.root, tf: S.tf, range: ranges[S.root] }), refreshSettings, refreshColors, setTrade,
    indicators: $('indWrap'), chips: $('indChips'), colors: themePanel.element,
    /** For a host that shows one status line for all its charts: this chart's delays (medians, ms) and frame rate. */
    stats: () => ({ root: D.root, feed: median(delays.feed), local: median(delays.local), localP95: pct95(delays.local), chart: chart.stats(),
      draw: drawDelay, drawMax: drawMaxShown, stale: staleSec }),
    /** The Data Box (1.16.0): barInfo() is the bar under the crosshair (else the newest) with its buys, sells, largest trade
        and bubbles; onBar(fn) calls fn(hovering) when it may have changed (returns the undo). badge: the ARMED and connection badge,
        for a host to place in its own header (it stays in the chart's corner otherwise). */
    timing: () => ({ draw: drawDelay, drawMax: drawMaxShown }),
    barInfo, onBar: fn => { if (typeof fn !== 'function') return () => {}; barSubs.add(fn); return () => barSubs.delete(fn); },
    badge: $('badge'),
    /** The chart's data, for tests and the console: read it, never change it (that breaks the chart). 1.22.0: the single
        chart page's window.liveData, now on every mount (test/chart-host.html puts it back on window). */
    data: () => D };
}

window.ChartLive = { mount, EMBED_PREFIX, hotkeyHandler, HOTKEY_IN_BOX };
})();
