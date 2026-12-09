'use strict';
// The move profile (the reset build, item 13c; Anthony 2026-12-08): the pure part (util.moveRows, the ESTIMATE spread of
// each bar's volume over its high to low in ticks; util.moveProfile, the POC and the 70% value area) on hand-worked rows,
// and the Profile tool on a stand-in canvas: a drag makes one, it is never a drawing, Escape, its x and a new one clear
// it, the 1 minute bars and the EXACT hook (setMoveSource). Every price, volume and time here is MADE UP.
const test = require('node:test');
const assert = require('node:assert/strict');
const CE = require('../src/chart-engine.js');
const U = CE.util;

const et = (y, mo, d, h, mi, s) => Date.UTC(y, mo - 1, d, h, mi, s || 0) / 1000;   // New York wall clock stored as UTC
const vols = r => Array.from(r.volumes);

/* ---- util.moveRows: the ESTIMATE */
test('moveRows: a bar\'s volume spread evenly over every tick from its low to its high, both ends', () => {
  assert.deepEqual(U.moveRows([{ t: 0, l: 100, h: 101, v: 10 }]), [[100, 2], [100.25, 2], [100.5, 2], [100.75, 2], [101, 2]]);
  // two bars add where they meet; a bar of one price puts all of it there
  assert.deepEqual(U.moveRows([{ t: 0, l: 100, h: 100.5, v: 9 }, { t: 60, l: 100.5, h: 100.5, v: 4 }]), [[100, 3], [100.25, 3], [100.5, 7]]);
  // another tick
  assert.deepEqual(U.moveRows([{ t: 0, l: 10, h: 12, v: 6 }], { tick: 1 }), [[10, 2], [11, 2], [12, 2]]);
});

test('moveRows: only the bars that overlap [from, to); no volume or a low above the high adds nothing', () => {
  const bars = [0, 60, 120, 180, 240].map((t, i) => ({ t, l: 100 + i, h: 100 + i, v: 1 + i }));
  assert.deepEqual(U.moveRows(bars, { from: 60, to: 180 }), [[101, 2], [102, 3]], 'the minutes 60 and 120; 180 starts at to');
  assert.deepEqual(U.moveRows(bars, { from: 90, to: 181 }), [[101, 2], [102, 3], [103, 4]], 'a minute that runs into the span counts');
  assert.deepEqual(U.moveRows(bars, { from: 30, to: 120, barSeconds: 0 }), [[101, 2]], 'barSeconds 0: a start inside the span only');
  assert.deepEqual(U.moveRows([{ t: 0, l: 1, h: 2, v: 0 }, { t: 60, l: 2, h: 1, v: 5 }, { t: 120, l: NaN, h: 2, v: 5 }, null]), []);
  assert.deepEqual(U.moveRows(null), []);
});

/* ---- util.moveProfile: the POC and the value area */
test('moveProfile: hand-worked: the POC, then the larger neighbour a row a step until 70%', () => {
  // 100.00 .. 101.50: 5 10 20 40 15 8 2 = 100. POC 100.75 (40). 40 -> below 20 > above 15: 60 -> above 15 > below 10: 75 >= 70
  const r = U.moveProfile([[100, 5], [100.25, 10], [100.5, 20], [100.75, 40], [101, 15], [101.25, 8], [101.5, 2]]);
  assert.equal(r.total, 100);
  assert.equal(r.pocPrice, 100.75);
  assert.equal(r.max, 40);
  assert.deepEqual([r.val, r.vah, r.vaVolume], [100.5, 101, 75]);
  assert.deepEqual([r.low, r.high, r.poc, r.vaLow, r.vaHigh], [100, 101.5, 3, 2, 4]);
  assert.equal(r.share, 0.7);
});

test('moveProfile: a tie between the two neighbours goes up; exactly 70% stops', () => {
  const a = U.moveProfile([[1, 10], [2, 30], [3, 10]], { tick: 1 });      // 50, want 35: 30, tie 10 / 10 goes up: 40
  assert.deepEqual([a.pocPrice, a.val, a.vah, a.vaVolume], [2, 2, 3, 40]);
  const b = U.moveProfile([[1, 30], [2, 40], [3, 30]], { tick: 1 });      // 100, want 70: 40, tie goes up: 70, done
  assert.deepEqual([b.val, b.vah, b.vaVolume], [2, 3, 70]);
  const c = U.moveProfile([[1, 31], [2, 40], [3, 29]], { tick: 1 });      // below is larger: down
  assert.deepEqual([c.val, c.vah, c.vaVolume], [1, 2, 71]);
});

test('moveProfile: at an end, the only side left is taken; a price nobody traded is a row of 0', () => {
  const a = U.moveProfile([[5, 50], [6, 10], [7, 10], [8, 10]], { tick: 1 }); // 80, want 56; the POC at the bottom: up only, 50 60
  assert.deepEqual([a.pocPrice, a.val, a.vah, a.vaVolume], [5, 5, 6, 60]);
  const t = U.moveProfile([[5, 10], [6, 10], [7, 10], [8, 40]], { tick: 1 }); // 70, want 49; the POC at the top: down only, 40 50
  assert.deepEqual([t.pocPrice, t.val, t.vah, t.vaVolume], [8, 7, 8, 50]);
  const b = U.moveProfile([[1, 4], [3, 10], [4, 1]], { tick: 1 });           // 2 traded nothing
  assert.deepEqual(vols(b), [4, 0, 10, 1]);
  // 15, want 10.5: 10 -> above 1 > below 0: 11, done
  assert.deepEqual([b.pocPrice, b.val, b.vah, b.vaVolume], [3, 3, 4, 11]);
});

test('moveProfile: a POC tie goes to the row nearest the middle, then the lower', () => {
  assert.equal(U.moveProfile([[1, 10], [2, 5], [3, 10], [4, 5], [5, 10]], { tick: 1 }).pocPrice, 3, 'the middle one');
  assert.equal(U.moveProfile([[1, 10], [2, 10]], { tick: 1 }).pocPrice, 1, 'equally near: the lower');
  assert.equal(U.moveProfile([[1, 10], [4, 10], [5, 1]], { tick: 1 }).pocPrice, 4, 'nearer the middle (3) of the range traded');
});

test('moveProfile: prices on the nearest tick, the same price twice adds; nothing to count is null', () => {
  const r = U.moveProfile([[100.26, 3], [100.25, 2], [100.5, 1], [100.4, 0], ['x', 5], null]);
  assert.deepEqual([r.low, r.high, r.total], [100.25, 100.5, 6]);
  assert.deepEqual(vols(r), [5, 1]);
  assert.equal(U.moveProfile([]), null);
  assert.equal(U.moveProfile([[100, 0]]), null);
  assert.equal(U.moveProfile(undefined), null);
});

test('moveProfile: the shape profileRects reads (the POC row MOVE_WIDTH of the width)', () => {
  const r = U.moveProfile(U.moveRows([{ t: 0, l: 99, h: 101, v: 90 }, { t: 60, l: 100, h: 100.25, v: 40 }]));
  let maxW = 0, kinds = new Set();
  const n = U.profileRects(r, { lo: 98, hi: 102, plotW: 200, plotH: 400, dpr: 1, width: CE.util.MOVE_WIDTH }, (k, x, y, w) => { kinds.add(k); maxW = Math.max(maxW, w); });
  assert.ok(n > 5);
  assert.equal(maxW, 200 * 0.45);
  assert.deepEqual([...kinds].sort(), [0, 1, 2]);
  assert.equal(U.MOVE_SHARE, 0.7);
});

/* ---- the Profile tool on a stand-in canvas */
function stubChart() {
  const ops = [];
  class Path2D { constructor() { this.rects = []; } rect(x, y, w, h) { this.rects.push([x, y, w, h]); } moveTo() {} lineTo() {} closePath() {} arc() {} }
  const ctx = new Proxy({}, {
    get(t, k) {
      if (k in t) return t[k];
      if (k === 'measureText') return s => ({ width: String(s).length * 7 });
      if (k === 'fillRect') return (x, y, w, h) => ops.push({ op: 'rect', color: t.fillStyle, r: [x, y, w, h] });
      if (k === 'stroke') return () => ops.push({ op: 'stroke', color: t.strokeStyle });
      if (k === 'fillText') return s => ops.push({ op: 'text', s: String(s), color: t.fillStyle });
      return () => {};
    },
    set(t, k, v) { t[k] = v; return true; },
  });
  const made = [];
  const element = () => made[made.push({
    handlers: {}, style: {}, dataset: {}, hidden: false, textContent: '', tabIndex: -1,
    classList: { add() {}, remove() {}, toggle() {}, contains() { return false; } },
    addEventListener(type, fn) { this.handlers[type] = fn; }, removeEventListener(type) { delete this.handlers[type]; },
    appendChild(c) { return c; }, remove() {}, setAttribute() {}, hasAttribute() { return false; },
    getContext: () => ctx, focus() {}, setPointerCapture() {},
    getBoundingClientRect: () => ({ left: 0, top: 0, width: 1078, height: 626, right: 1078, bottom: 626 }),
  }) - 1];
  let frameFn = null;
  global.document = { createElement: element, getElementById: () => null, head: { appendChild() {} } };
  global.window = { devicePixelRatio: 1 };
  global.requestAnimationFrame = fn => { frameFn = fn; return 1; };
  global.cancelAnimationFrame = () => { frameFn = null; };
  global.Path2D = Path2D;
  delete require.cache[require.resolve('../src/chart-engine.js')];
  const E = require('../src/chart-engine.js');
  const bars = [];
  const T0 = et(2026, 9, 29, 9, 30);
  for (let i = 0; i < 120; i++) { const c = 100 + i * 0.25; bars.push({ t: T0 + i * 60, o: c - 0.25, h: c + 0.5, l: c - 0.5, c, v: 10, vw: c }); }
  const host = element();
  const chart = E.create(host, { clock: () => bars[bars.length - 1].t + 30 });
  chart.setBars(bars);
  const cv = made.find(m => m.handlers.pointerdown);
  let ts = 1000;
  const frame = () => { ops.length = 0; const f = frameFn; frameFn = null; if (f) f(ts += 16); };
  for (let i = 0; i < 40; i++) frame();                                   // let the view settle
  const ev = (x, y, extra) => Object.assign({ clientX: x, clientY: y, pointerId: 1, button: 0, pointerType: 'mouse', timeStamp: ts, shiftKey: false, ctrlKey: false, preventDefault() {} }, extra || {});
  const press = (x, y) => cv.handlers.pointerdown(ev(x, y));
  const dragAcross = (i0, i1) => {
    const y = chart.priceToY(bars[i0].c);
    press(chart.barToX(i0), y); cv.handlers.pointermove(ev(chart.barToX(i1), y)); cv.handlers.pointerup(ev(chart.barToX(i1), y)); frame();
  };
  const key = k => host.handlers.keydown({ key: k, preventDefault() {} });
  return { E, chart, ops, bars, frame, press, dragAcross, key };
}

test('the tool: a drag across bars makes one move profile of those whole bars, never a drawing, and the tool goes off', () => {
  const { chart, bars, dragAcross } = stubChart();
  const seen = [], drew = [];
  chart.on('moveProfile', m => seen.push(m)); chart.on('drawings', d => drew.push(d));
  chart.setTool('profile');
  assert.equal(chart.getTool(), 'profile');
  dragAcross(60, 79);
  const m = chart.moveProfile();
  assert.ok(m, 'one is made');
  assert.equal(chart.getTool(), null, 'the tool is off after one');
  assert.deepEqual([m.from, m.to], [bars[60].t, bars[79].t + 60], 'whole bars: the first bar\'s start to the last bar\'s end');
  assert.equal(m.exact, false);
  assert.equal(m.total, 20 * 10, 'every contract of the 20 bars (no 1 minute source: the chart\'s own bars)');
  assert.deepEqual([m.low, m.high, m.points], [bars[60].l, bars[79].h, bars[79].h - bars[60].l]);
  assert.deepEqual(chart.getDrawings(), [], 'not a drawing');
  assert.equal(drew.length, 0, 'nothing for the page to save');
  assert.equal(seen.length, 1);
  assert.deepEqual(seen[0], m);
});

test('the tool: it draws the POC row bright gold and the tag box with MOVE PROFILE, the times in New York and ESTIMATED', () => {
  const { E, chart, ops, dragAcross } = stubChart();
  chart.setTool('profile'); dragAcross(60, 79);                             // dragAcross draws a frame
  const C = E.util.MOVE_COLORS;
  assert.ok(ops.some(o => o.op === 'rect' && o.color === C.poc), 'the POC row');
  assert.ok(ops.some(o => o.op === 'rect' && o.color === C.value), 'the value area rows');
  const texts = ops.filter(o => o.op === 'text').map(o => o.s);
  const m = chart.moveProfile(), f = p => E.util.fmtPrice(p, 2);
  for (const s of ['MOVE PROFILE', 'Tue 29 Sep 10:30 to 10:50 ET', 'POC ' + f(m.poc), 'VAH ' + f(m.vah), 'VAL ' + f(m.val), '200 contracts', 'ESTIMATED'])
    assert.ok(texts.includes(s), s + ' in ' + JSON.stringify(texts));
  assert.ok(texts.some(s => s.startsWith('Move ' + f(m.points) + ' pts')), 'the move in points');
  assert.ok(!texts.includes('EXACT'));
});

test('the tool: Escape, its x, and a new one clear it; clearMoveProfile too', () => {
  const { chart, frame, press, dragAcross, key } = stubChart();
  chart.setTool('profile'); dragAcross(10, 30);
  assert.ok(chart.moveProfile());
  key('Escape');
  assert.equal(chart.moveProfile(), null, 'Escape');
  chart.setTool('profile'); dragAcross(10, 30); frame();
  const first = chart.moveProfile();
  chart.setTool('profile'); dragAcross(40, 50);
  assert.notEqual(chart.moveProfile().from, first.from, 'a new one replaces it');
  frame();
  const b = chart.moveProfileBox();
  assert.ok(b && b.x, 'its x is drawn');
  press(b.x.x + b.x.w / 2, b.x.y + b.x.h / 2);
  assert.equal(chart.moveProfile(), null, 'its x');
  chart.setTool('profile'); dragAcross(10, 30);
  assert.equal(chart.clearMoveProfile(), true);
  assert.equal(chart.clearMoveProfile(), false);
  chart.setTool('profile'); press(chart.barToX(5), 100); press(chart.barToX(5), 100);
  assert.equal(chart.moveProfile(), null, 'a click and a click on the same place makes none');
});

test('the source: the page\'s 1 minute bars are the ESTIMATE when they reach back to the span\'s start', () => {
  const { chart, bars, dragAcross } = stubChart();
  // made-up minutes: 3 contracts each at one price, 1 minute bars over the whole chart
  const minutes = bars.map(b => ({ t: b.t, h: 200, l: 200, v: 3 }));
  chart.setMoveSource({ minutes: () => minutes });
  chart.setTool('profile'); dragAcross(60, 69);
  const m = chart.moveProfile();
  assert.equal(m.total, 30, 'the ten minutes of the span');
  assert.deepEqual([m.poc, m.exact], [200, false]);
  chart.setMoveSource({ minutes: () => minutes.slice(65) });              // they start after the span: the chart's own bars
  chart.setTool('profile'); dragAcross(60, 69);
  assert.equal(chart.moveProfile().total, 100);
});

test('the EXACT hook: a whole answer, sync or a Promise, says EXACT; anything else stays ESTIMATED', async () => {
  const { chart, bars, ops, dragAcross } = stubChart();
  const asked = [];
  chart.setMoveSource({ exact: span => { asked.push(span); return { whole: true, rows: [[105, 7], [105.25, 3]] }; } });
  chart.setTool('profile'); dragAcross(20, 29);
  assert.deepEqual(asked, [{ from: bars[20].t, to: bars[29].t + 60, tick: 0.25 }], 'asked once, with the span');
  let m = chart.moveProfile();
  assert.deepEqual([m.exact, m.poc, m.total], [true, 105, 10]);
  assert.ok(ops.some(o => o.op === 'text' && o.s === 'EXACT'));
  for (const ans of [null, undefined, { whole: false, rows: [[105, 7]] }, { whole: true, rows: [] }, { rows: [[105, 7]] }]) {
    chart.setMoveSource({ exact: () => ans });
    chart.setTool('profile'); dragAcross(20, 29);
    assert.equal(chart.moveProfile().exact, false, JSON.stringify(ans));
  }
  chart.setMoveSource({ exact: () => { throw new Error('made up'); } });
  chart.setTool('profile'); dragAcross(20, 29);
  assert.equal(chart.moveProfile().exact, false, 'a throw');
  let resolve;
  chart.setMoveSource({ exact: () => new Promise(r => { resolve = r; }) });
  chart.setTool('profile'); dragAcross(20, 29);
  assert.equal(chart.moveProfile().exact, false, 'ESTIMATED until it answers');
  resolve({ whole: true, rows: [[110, 1]] }); await new Promise(r => setImmediate(r));
  m = chart.moveProfile();
  assert.deepEqual([m.exact, m.poc], [true, 110]);
  // an answer after the profile was cleared changes nothing
  chart.setTool('profile'); dragAcross(20, 29);
  chart.clearMoveProfile();
  resolve({ whole: true, rows: [[110, 1]] }); await new Promise(r => setImmediate(r));
  assert.equal(chart.moveProfile(), null);
  chart.setMoveSource({ exact: () => Promise.reject(new Error('made up')) });
  chart.setTool('profile'); dragAcross(20, 29); await new Promise(r => setImmediate(r));
  assert.equal(chart.moveProfile().exact, false, 'a rejected answer');
});
