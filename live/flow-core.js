/*
 * FlowCore: the pure part of the Flow panel (live/flow.js on the chart grid; the reset build, item 13b, Anthony 2026-12-08:
 * "map flows a little bit better", its own panel on the chart page, a 15 minute chart by default, full sessions). No DOM:
 * Node tests require it (test/flow.test.js); a plain <script> sets window.FlowCore. live/flow.js draws it.
 *
 * WHAT IT READS (ChartBridge's own tables, read only; nothing here sends or places anything):
 *   the session table   the "profile" message (0.3.5, nt8/PROTOCOL.md "Served window and session table"): this session's
 *                       volume at each price per half hour of New York time, from 18:00 ET, rows [t, priceTicks, v]; the
 *                       live trades after it come from the chart's own store (its `at`).
 *   the last sessions   the "weekProfile" answer (0.3.7, "Weekly volume profile, on request"): the last 5 finished sessions,
 *                       each the volume at every price of the whole session ({date, from, whole, coveredFrom, drop, rows}), or
 *                       {date, missing}. Without it (an older ChartBridge, or no answer yet) the session table's `last` is
 *                       the one earlier session.
 *   the delta table     the "deltaTable" message (0.6.25, "The delta table"), decoded by BarBuilder.decodeDeltaTable: this
 *                       session's buy, sell and unknown volume per second, and each second's largest single trade. ChartBridge
 *                       keeps it for the running session only, so who is in control is this session's, never an earlier one's.
 *   the 1 minute bars   the chart's own 1 minute bars (every view holds them), for the 60 and 240 minute boxes.
 *
 * Every number says what it stands on: a session ChartBridge does not hold whole says "partial", a session it has no table
 * for is "missing", and a naked POC behind a missing session is "could not tell", never guessed. Times are the chart's bar
 * time (New York wall clock seconds), as every message above gives them.
 */
(function (root, factory) {
  if (typeof module === 'object' && module.exports) module.exports = factory();
  else root.FlowCore = factory();
})(typeof self !== 'undefined' ? self : this, function () {
'use strict';

const VERSION = '1.0.0';
const VALUE_SHARE = 0.7;               // the value area: the prices around the POC that hold 70% of the session's volume
const SESSION_SECONDS = 23 * 3600;     // a Globex session: 18:00 ET to 17:00 ET the next day
const HALF_HOUR = 1800;
const NOW_WINDOW = 15 * 60;            // "now" in the control meter: the last 15 minutes
const HOUR_WINDOW = 60 * 60;
const FLIP_WINDOW = 15 * 60;           // control flips when the rolling 15 minute delta changes sign
// the control card's rows (Anthony 2026-12-11: "More time windows", "Bought and sold counts"): each its bought, sold, delta, buy %
const WINDOWS = [['5m', 'Last 5 min', 5 * 60], ['15m', 'Last 15 min', 15 * 60], ['30m', 'Last 30 min', 30 * 60],
  ['1h', 'Last hour', 60 * 60], ['4h', 'Last 4 hours', 4 * 60 * 60]];
const BOXES = [60, 240];               // the boxes: the high and low of the last 60 and 240 minutes
const DAYS = ['Sun', 'Mon', 'Tue', 'Wed', 'Thu', 'Fri', 'Sat'];

const isNum = v => typeof v === 'number' && isFinite(v);

/* ---------------------------------------------------------------- one session's profile */
/**
 * A profile: price (in ticks) to volume. add(priceTicks, v) adds; summary() is its POC and value area, in ticks.
 */
function createProfile() {
  const vol = new Map();
  let total = 0, lo = Infinity, hi = -Infinity;
  return {
    add(p, v) {
      if (!isNum(p) || !isNum(v) || !(v > 0)) return;
      p = Math.round(p);
      vol.set(p, (vol.get(p) || 0) + v); total += v;
      if (p < lo) lo = p;
      if (p > hi) hi = p;
    },
    get total() { return total; },
    get lo() { return total > 0 ? lo : null; },
    get hi() { return total > 0 ? hi : null; },
    volumeAt: p => vol.get(p) || 0,
    summary() { return valueArea(vol, total, lo, hi); },
  };
}

/**
 * The POC and the value area of a profile (prices in ticks). The POC is the price with the most volume (a tie: the one
 * nearest the middle of the session's range, then the lower). The value area grows from the POC one price at a time
 * toward the side whose next price holds more volume (a tie: up), until it holds VALUE_SHARE of the volume. A price
 * nobody traded counts 0 (the area steps over it). null for an empty profile.
 */
function valueArea(vol, total, lo, hi) {
  if (!(total > 0)) return null;
  const mid = (lo + hi) / 2;
  let poc = lo, best = -1;
  for (let p = lo; p <= hi; p++) {
    const v = vol.get(p) || 0;
    if (v > best || (v === best && Math.abs(p - mid) < Math.abs(poc - mid))) { best = v; poc = p; }
  }
  let vah = poc, val = poc, acc = best;
  const want = total * VALUE_SHARE;
  while (acc < want && (val > lo || vah < hi)) {
    const up = vah < hi ? (vol.get(vah + 1) || 0) : -1, dn = val > lo ? (vol.get(val - 1) || 0) : -1;
    if (up >= dn) { vah++; acc += up; } else { val--; acc += dn; }
  }
  return { poc, vah, val, lo, hi, volume: total, pocVolume: best };
}

/* The trading day (yyyy-mm-dd) of a session that starts at `from` (18:00 ET the evening before, bar time). */
function dayOf(from) {
  const d = new Date((from + 6 * 3600) * 1000);
  return d.toISOString().slice(0, 10);
}
/* "Mon" for a trading day. */
function weekday(date) {
  const d = new Date(String(date) + 'T12:00:00Z');
  return isNaN(d.getTime()) ? '' : DAYS[d.getUTCDay()];
}

/* ---------------------------------------------------------------- the sessions */
/**
 * The sessions to draw and read, oldest first, the running one last:
 *   { date, label, from, end, running, missing, whole, partialFrom, drop, profile, sum }
 * from: o.week (the weekProfile answer: { tick, sessions }), o.table (the chart's session table: { from, whole,
 * coveredFrom, rows: [t, priceTicks, v], tick, drop, last }), o.live (the running session's trades after the table:
 * [{ t, p, v }], prices in points) and o.tick (the instrument's tick, for o.live). A finished session in the week answer
 * wins over the table's `last` for the same day.
 */
function sessionsOf(o) {
  o = o || {};
  const tick = isNum(o.tick) && o.tick > 0 ? o.tick : (o.table && isNum(o.table.tick) && o.table.tick > 0 ? o.table.tick : 0.25);
  const out = new Map();
  const week = o.week && Array.isArray(o.week.sessions) ? o.week : null;
  if (week) {
    for (const s of week.sessions) {
      if (!s || typeof s.date !== 'string') continue;
      if (s.missing || !Array.isArray(s.rows)) { out.set(s.date, { date: s.date, missing: typeof s.missing === 'string' ? s.missing : 'no table', running: false }); continue; }
      const P = createProfile();
      for (const r of s.rows) if (Array.isArray(r)) P.add(+r[0], +r[1]);
      const from = +s.from;
      out.set(s.date, { date: s.date, from, end: from + SESSION_SECONDS, running: false, missing: '', whole: s.whole === true,
        partialFrom: s.whole === true ? null : (isNum(+s.coveredFrom) ? +s.coveredFrom : null), drop: s.drop || null, profile: P });
    }
  }
  const T = o.table;
  if (T && T.last && Array.isArray(T.last.rows) && isNum(+T.last.from)) {
    const date = dayOf(+T.last.from);
    if (!out.has(date) || out.get(date).missing) out.set(date, tableSession(T.last, false, null));
  }
  if (T && Array.isArray(T.rows) && isNum(+T.from)) {
    const s = tableSession(T, true, Array.isArray(o.live) ? o.live : null, tick);
    out.set(s.date, s);
  }
  const list = [...out.values()].sort((a, b) => (a.date < b.date ? -1 : a.date > b.date ? 1 : 0));
  for (const s of list) {
    s.label = s.running ? 'Today' : weekday(s.date);
    s.sum = s.profile ? s.profile.summary() : null;
  }
  return list;
}
/* A session from a session table ({ from, whole, coveredFrom, rows [t, priceTicks, v], drop }), with the running one's
   live trades after it. */
function tableSession(T, running, live, tick) {
  const P = createProfile(), from = +T.from;
  for (const r of T.rows) if (Array.isArray(r)) P.add(+r[1], +r[2]);
  if (live && tick > 0) for (const x of live) if (x && isNum(x.t) && x.t >= from) P.add(Math.round(x.p / tick), x.v);
  return { date: dayOf(from), from, end: from + SESSION_SECONDS, running, missing: '', whole: T.whole === true,
    partialFrom: T.whole === true ? null : (isNum(+T.coveredFrom) ? +T.coveredFrom : null), drop: T.drop || null, profile: P, cells: running ? T.rows : null };
}

/* ---------------------------------------------------------------- value migration */
/**
 * Where a session's value sits against the session before it (prices in ticks): 'higher' (all of it above the earlier
 * value), 'lower', 'overlap higher' (overlapping, the POC higher), 'overlap lower', 'inside', 'outside', or 'same'
 * (overlapping with the same POC). null when either has no value area.
 */
function migration(prev, cur) {
  if (!prev || !cur) return null;
  if (cur.val > prev.vah) return 'higher';
  if (cur.vah < prev.val) return 'lower';
  if (cur.vah <= prev.vah && cur.val >= prev.val) return 'inside';
  if (cur.vah > prev.vah && cur.val < prev.val) return 'outside';
  if (cur.poc > prev.poc) return 'overlap higher';
  if (cur.poc < prev.poc) return 'overlap lower';
  return 'same';
}
/** The ladder: each session (oldest first) with its value area and its move against the session before it. A missing
    session breaks the chain: the one after it says 'could not tell' (its true session before has no table). */
function ladder(sessions) {
  const out = [];
  let prev = null, gap = false;
  for (const s of sessions) {
    if (s.missing || !s.sum) { out.push({ date: s.date, label: s.label || weekday(s.date), missing: s.missing || 'no trades', move: null }); gap = true; prev = null; continue; }
    out.push({ date: s.date, label: s.label, running: s.running, whole: s.whole, val: s.sum.val, vah: s.sum.vah, poc: s.sum.poc,
      move: prev ? migration(prev, s.sum) : (gap ? 'could not tell' : null) });
    prev = s.sum; gap = false;
  }
  return out;
}

/* ---------------------------------------------------------------- naked POCs */
/**
 * The finished sessions' POCs that no later session has traded at (the running one so far included). Each:
 * { date, label, poc (ticks), from, end, state: 'naked' | 'could not tell', why }. A later session with no table makes the
 * POC 'could not tell' (it may have traded there); a POC traded at since is left out. The running session's own POC is
 * never naked.
 */
function nakedPocs(sessions) {
  const out = [];
  for (let i = 0; i < sessions.length; i++) {
    const s = sessions[i];
    if (s.running || s.missing || !s.sum) continue;
    const p = s.sum.poc;
    let state = 'naked', why = '';
    for (let k = i + 1; k < sessions.length; k++) {
      const n = sessions[k];
      if (n.missing || !n.profile) { state = 'could not tell'; why = 'no table for ' + (n.label || weekday(n.date)) + ' ' + n.date; continue; }
      if (n.profile.total > 0 && n.profile.lo <= p && n.profile.hi >= p) { state = 'traded'; break; }
      if (!n.running && !n.whole) { state = 'could not tell'; why = (n.label || weekday(n.date)) + ' ' + n.date + ' is partial'; }
    }
    if (state !== 'traded') out.push({ date: s.date, label: s.label, poc: p, from: s.from, end: s.end, state, why });
  }
  return out;
}

/* ---------------------------------------------------------------- who is in control */
/**
 * Buying against selling, from the delta table (dt: decoded, columns sec, buy, sell) and the live trades after it
 * (live: [{ t, v, s }], s 1 buy, -1 sell, anything else unknown), up to `now` (bar time; the newest second seen when left
 * out): { now, hour, today: { buy, sell, delta, buyPct }, flip: { at, to: 'buyers' | 'sellers' } or null, side: 'buyers' |
 * 'sellers' | 'even', from (the table's coveredFrom), missed }. null with no delta table.
 */
function control(dt, live, now) {
  if (!dt || !dt.sec) return null;
  const n = dt.n || dt.sec.length;
  let last = n ? dt.sec[n - 1] : -Infinity;
  const L = Array.isArray(live) ? live.filter(x => x && isNum(x.t) && isNum(x.v) && x.v > 0) : [];   // the trades after the table (its `at`)
  for (const x of L) if (x.t > last) last = x.t;
  const T = isNum(now) ? now : last;
  if (!isNum(T)) return null;
  const sums = { now: { buy: 0, sell: 0 }, hour: { buy: 0, sell: 0 }, today: { buy: 0, sell: 0 } };
  const wins = WINDOWS.map(([key, label, sec]) => ({ key, label, sec, buy: 0, sell: 0 }));
  const perMin = new Map();
  const put = (t, b, s) => {
    if (t > T) return;
    sums.today.buy += b; sums.today.sell += s;
    for (const w of wins) if (t > T - w.sec) { w.buy += b; w.sell += s; }
    if (t > T - HOUR_WINDOW) { sums.hour.buy += b; sums.hour.sell += s; }
    if (t > T - NOW_WINDOW) { sums.now.buy += b; sums.now.sell += s; }
    const m = Math.floor(t / 60) * 60;
    perMin.set(m, (perMin.get(m) || 0) + b - s);
  };
  for (let i = 0; i < n; i++) put(dt.sec[i], dt.buy[i], dt.sell[i]);
  for (const x of L) put(x.t, x.s === 1 ? x.v : 0, x.s === -1 ? x.v : 0);
  const fin = k => { const a = sums[k]; a.delta = a.buy - a.sell; a.buyPct = a.buy + a.sell > 0 ? a.buy / (a.buy + a.sell) * 100 : null; return a; };
  // the flip: the newest minute where the rolling 15 minute delta changed sign (zero minutes keep the side before)
  const mins = [...perMin.keys()].sort((a, b) => a - b);
  let flip = null, roll = 0, side = 0;
  const q = [];
  for (const m of mins) {
    q.push(m); roll += perMin.get(m);
    while (q.length && q[0] <= m - FLIP_WINDOW) roll -= perMin.get(q.shift());
    const sg = roll > 0 ? 1 : roll < 0 ? -1 : 0;
    if (sg && sg !== side) { if (side) flip = { at: m, to: sg > 0 ? 'buyers' : 'sellers' }; side = sg; }
  }
  const nowD = fin('now').delta;
  const rowOf = a => Object.assign(a, { delta: a.buy - a.sell, buyPct: a.buy + a.sell > 0 ? a.buy / (a.buy + a.sell) * 100 : null });
  const windows = wins.map(rowOf).concat([rowOf({ key: 'session', label: 'Session', sec: null, buy: sums.today.buy, sell: sums.today.sell })]);
  return { now: sums.now, hour: fin('hour'), today: fin('today'), windows, flip, side: nowD > 0 ? 'buyers' : nowD < 0 ? 'sellers' : 'even',
    from: isNum(dt.coveredFrom) ? dt.coveredFrom : null, missed: isNum(dt.missed) ? dt.missed : 0, at: T };
}

/* ---------------------------------------------------------------- where size traded */
/**
 * Where size traded this session: each half hour's heaviest price (from the session table's rows [t, priceTicks, v], t the
 * half hour's start, and the live trades after it), the top `n` (default 12) half hours, heaviest first:
 * { t, p (ticks), v, share (of the session's volume) }.
 */
function heavyCells(rows, live, tick, n) {
  const cell = new Map();
  let total = 0;
  const add = (t, p, v) => { if (!isNum(t) || !isNum(p) || !(v > 0)) return; const k = t + ':' + p; cell.set(k, (cell.get(k) || 0) + v); total += v; };
  for (const r of rows || []) if (Array.isArray(r)) add(+r[0], Math.round(+r[1]), +r[2]);
  if (tick > 0) for (const x of live || []) if (x && isNum(x.t)) add(Math.floor(x.t / HALF_HOUR) * HALF_HOUR, Math.round(x.p / tick), x.v);
  // one cell a half hour (its heaviest price), so the circles show where size went across the session, not one busy half hour
  const best = new Map();
  for (const [k, v] of cell) {
    const i = k.indexOf(':'), t = +k.slice(0, i), p = +k.slice(i + 1), cur = best.get(t);
    if (!cur || v > cur.v || (v === cur.v && p < cur.p)) best.set(t, { t, p, v });
  }
  const list = [...best.values()];
  list.sort((a, b) => b.v - a.v || a.t - b.t || a.p - b.p);
  return list.slice(0, n > 0 ? n : 12).map(c => Object.assign(c, { share: total > 0 ? c.v / total : 0 }));
}
/** The running session's largest single trades from the delta table (each second's largest, any side): the top `n`
    (default 5), largest first: { t, size }. Seconds whose largest is not known (0) or comes live (-1) are left out. */
function largestPrints(dt, n) {
  if (!dt || !dt.big) return [];
  const out = [];
  const k = dt.n || dt.sec.length;
  for (let i = 0; i < k; i++) if (dt.big[i] > 0) out.push({ t: dt.sec[i], size: dt.big[i] });
  out.sort((a, b) => b.size - a.size || a.t - b.t);
  return out.slice(0, n > 0 ? n : 5);
}

/**
 * The chart bar a "where size traded" cell goes on (Anthony 2026-12-11: the circles printed on the wrong bar, as the bubbles
 * once did). A cell is a half hour's heaviest price (t the half hour's start, p in ticks); a 5 or 15 minute chart has several
 * bars in that half hour, and the price may have traded in only one of them. The bar is the one of `bars` (the chart's, each
 * { t, h, l, v }) overlapping the half hour where the 1 minute bars `m1` ({ t, h, l, v }) whose range holds the price traded
 * the most volume; with no 1 minute bar holding it, the overlapping chart bar whose own range holds the price with the most
 * volume; with none, -1 (the cell is not drawn: never on a bar that did not trade its price). `sec` is the chart bar's length.
 */
function cellBar(cell, bars, m1, sec, tick) {
  if (!cell || !Array.isArray(bars) || !(sec > 0) || !(tick > 0)) return -1;
  const px = cell.p * tick, t0 = cell.t, t1 = cell.t + HALF_HOUR;
  const holds = b => b && isNum(b.l) && isNum(b.h) && b.l <= px + 1e-9 && b.h >= px - 1e-9;
  const vol = b => (isNum(b.v) && b.v > 0 ? b.v : 1);
  const cand = [];
  for (let k = 0; k < bars.length; k++) {
    const b = bars[k];
    if (!b || !isNum(b.t) || b.t >= t1 || b.t + sec <= t0) continue;
    cand.push(k);
  }
  if (!cand.length) return -1;
  let best = -1, bestV = 0;
  if (Array.isArray(m1)) for (const k of cand) {
    const a = Math.max(t0, bars[k].t), z = Math.min(t1, bars[k].t + sec);
    let v = 0;
    for (const m of m1) if (m && isNum(m.t) && m.t >= a && m.t < z && holds(m)) v += vol(m);
    if (v > bestV) { bestV = v; best = k; }
  }
  if (best >= 0) return best;
  for (const k of cand) if (holds(bars[k]) && vol(bars[k]) > bestV) { bestV = vol(bars[k]); best = k; }
  return best;
}

/* ---------------------------------------------------------------- the 60 and 240 minute boxes */
/**
 * The high and low of the last 60 and 240 minutes before the newest (forming) 1 minute bar, and where the last price is
 * against them. bars: the chart's 1 minute bars ({ t, h, l, c }, oldest first). Each box: { minutes, from, to, hi, lo,
 * bars (how many minutes it holds), state: 'above' | 'below' | 'inside', at (0 at the low to 100 at the high) }, or
 * { minutes, state: 'not enough' } when fewer than half its minutes are there (a session's first hour, a gap).
 */
function boxes(bars) {
  const B = Array.isArray(bars) ? bars : [];
  if (B.length < 2) return BOXES.map(m => ({ minutes: m, state: 'not enough' }));
  const cur = B[B.length - 1], last = cur.c;
  return BOXES.map(m => {
    const from = cur.t - m * 60;
    let hi = -Infinity, lo = Infinity, k = 0;
    for (let i = B.length - 2; i >= 0 && B[i].t >= from; i--) { if (B[i].h > hi) hi = B[i].h; if (B[i].l < lo) lo = B[i].l; k++; }
    if (k < m / 2) return { minutes: m, state: 'not enough', bars: k };
    const state = last > hi ? 'above' : last < lo ? 'below' : 'inside';
    return { minutes: m, from, to: cur.t, hi, lo, bars: k, state, at: hi > lo ? Math.max(0, Math.min(100, (last - lo) / (hi - lo) * 100)) : 50, last };
  });
}

/* ---------------------------------------------------------------- words */
const signed = v => (v > 0 ? '+' : v < 0 ? '−' : '') + Math.abs(Math.round(v)).toLocaleString('en-US');
/** "14:32" for a bar time. */
const hm = t => { const d = new Date(t * 1000); return String(d.getUTCHours()).padStart(2, '0') + ':' + String(d.getUTCMinutes()).padStart(2, '0'); };
/** A price in ticks as text, at the instrument's tick. */
const price = (ticks, tick) => (ticks * tick).toLocaleString('en-US', { minimumFractionDigits: 2, maximumFractionDigits: 2 });

return { VERSION, VALUE_SHARE, SESSION_SECONDS, NOW_WINDOW, HOUR_WINDOW, FLIP_WINDOW, BOXES, WINDOWS,
  createProfile, valueArea, dayOf, weekday, sessionsOf, migration, ladder, nakedPocs, control, heavyCells, cellBar, largestPrints, boxes,
  signed, hm, price };
});
