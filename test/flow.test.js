'use strict';
// The Flow panel (the reset build, item 13b, Anthony 2026-12-08): its pure core (live/flow-core.js) on made-up tables, never
// market data, and the page's rules: read only (it sends only subscribe, ping, htf and weekProfile through the shared feed),
// one socket per instrument, every number with what it stands on.
const test = require('node:test');
const assert = require('node:assert/strict');
const fs = require('node:fs');
const path = require('node:path');
const F = require('../live/flow-core.js');
const BB = require('../live/bar-builder.js');
const FEED = require('../live/feed.js');
const root = path.join(__dirname, '..');
const read = (...p) => fs.readFileSync(path.join(root, ...p), 'utf8');

const day = (y, m, d) => Date.UTC(y, m - 1, d) / 1000;           // a trading day's midnight, bar time
const fromOf = (y, m, d) => day(y, m, d) - 6 * 3600;              // its session's start: 18:00 the evening before

test('the value area: POC, then 70% around it, the larger side first', () => {
  const P = F.createProfile();
  // prices 100..110 (ticks): a bell around 105
  const v = { 100: 1, 101: 2, 102: 5, 103: 10, 104: 20, 105: 30, 106: 18, 107: 8, 108: 4, 109: 1, 110: 1 };
  for (const [p, n] of Object.entries(v)) P.add(+p, n);
  const s = P.summary();
  assert.equal(s.poc, 105);
  assert.equal(s.volume, 100);
  // 30 at 105; down 20 (50, the larger side), up 18 (68), down 10 (78): 70% reached
  assert.deepEqual([s.val, s.vah], [103, 106]);
  assert.deepEqual([s.lo, s.hi], [100, 110]);
  assert.equal(F.createProfile().summary(), null, 'an empty profile has no value area');
});

test('the POC tie goes to the price nearest the middle of the range', () => {
  const P = F.createProfile();
  for (const p of [100, 101, 102, 103, 104]) P.add(p, 1);
  P.add(101, 4); P.add(103, 4);
  P.add(104, 0); P.add(NaN, 5); P.add(102, -3);   // nothing counts but a real volume
  assert.equal(P.summary().poc, 101, 'two equal: 101 and 103 are as near; the lower');
  const Q = F.createProfile();
  for (const p of [100, 104, 105]) Q.add(p, 3);
  Q.add(102, 1);
  assert.equal(Q.summary().poc, 104, '100, 104 and 105 equal: 104 is nearest the middle (102.5)');
});

test('value migration: higher, lower, inside, outside, overlapping', () => {
  const A = { val: 100, vah: 120, poc: 110 };
  assert.equal(F.migration(A, { val: 121, vah: 130, poc: 125 }), 'higher');
  assert.equal(F.migration(A, { val: 80, vah: 99, poc: 90 }), 'lower');
  assert.equal(F.migration(A, { val: 105, vah: 115, poc: 112 }), 'inside');
  assert.equal(F.migration(A, { val: 95, vah: 125, poc: 110 }), 'outside');
  assert.equal(F.migration(A, { val: 110, vah: 130, poc: 118 }), 'overlap higher');
  assert.equal(F.migration(A, { val: 90, vah: 112, poc: 101 }), 'overlap lower');
  assert.equal(F.migration(A, { val: 110, vah: 130, poc: 110 }), 'same');
  assert.equal(F.migration(null, A), null);
});

/* A made-up week: Mon to Fri finished (Wed missing), Today running. Prices in ticks. */
function week() {
  const mk = (date, from, rows, extra) => Object.assign({ date, from, whole: true, coveredFrom: from, drop: null, rows }, extra || {});
  return { type: 'weekProfile', root: 'NQ', tick: 0.25, sessions: [
    mk('2026-11-30', fromOf(2026, 11, 30), [[100, 5], [101, 20], [102, 5]]),                 // Mon: POC 101, range 100..102
    mk('2026-12-01', fromOf(2026, 12, 1), [[110, 5], [111, 30], [112, 5]]),                  // Tue: POC 111
    { date: '2026-12-02', missing: 'no table: ChartBridge was not running for this session, or its file is gone' },
    mk('2026-12-03', fromOf(2026, 12, 3), [[120, 3], [121, 9], [122, 3]], { whole: false, coveredFrom: fromOf(2026, 12, 3) + 7200 }),   // Thu: partial
    mk('2026-12-04', fromOf(2026, 12, 4), [[118, 2], [119, 2], [125, 10], [126, 2]]),        // Fri: POC 125, range 118..126
  ] };
}
function table() {
  const from = fromOf(2026, 12, 7);
  return { from, whole: true, coveredFrom: from, tick: 0.25, drop: null,
    rows: [[from, 124, 4], [from, 125, 3], [from + 1800, 126, 9], [from + 1800, 127, 2]] };   // today 124..127 so far
}

test('the sessions: the week answer, then the running session with its live trades', () => {
  const T = table();
  const live = [{ t: T.from + 4000, p: 32, v: 7 }, { t: T.from + 4100, p: 31.75, v: 1 }];   // 32.00 = 128 ticks, 31.75 = 127
  const S = F.sessionsOf({ week: week(), table: T, live, tick: 0.25 });
  assert.deepEqual(S.map(s => s.label), ['Mon', 'Tue', 'Wed', 'Thu', 'Fri', 'Today']);
  assert.equal(S[2].missing.startsWith('no table'), true);
  assert.equal(S[3].whole, false);
  assert.equal(S[3].partialFrom, fromOf(2026, 12, 3) + 7200);
  const today = S[5];
  assert.equal(today.running, true);
  assert.equal(today.date, '2026-12-07');
  assert.equal(today.profile.total, 4 + 3 + 9 + 2 + 7 + 1);
  assert.equal(today.profile.hi, 128, 'the live trade at 32.00 extends the range');
  assert.equal(today.sum.poc, 126);
  assert.equal(today.end - today.from, 23 * 3600, 'a session runs 18:00 to 17:00');
});

test('without a week answer the table\'s last session is the one before', () => {
  const T = table();
  T.last = { from: fromOf(2026, 12, 4), whole: true, coveredFrom: fromOf(2026, 12, 4), rows: [[fromOf(2026, 12, 4), 125, 10], [fromOf(2026, 12, 4), 118, 2]] };
  const S = F.sessionsOf({ table: T });
  assert.deepEqual(S.map(s => [s.label, s.date]), [['Fri', '2026-12-04'], ['Today', '2026-12-07']]);
  assert.equal(S[0].sum.poc, 125);
  // the week answer wins for the same day
  const W = F.sessionsOf({ week: week(), table: T });
  assert.equal(W.find(s => s.date === '2026-12-04').profile.total, 16);
});

test('the ladder: each session against the one before; a missing one breaks the chain', () => {
  const L = F.ladder(F.sessionsOf({ week: week(), table: table() }));
  assert.deepEqual(L.map(x => [x.label, x.move]), [['Mon', null], ['Tue', 'higher'], ['Wed', null], ['Thu', 'could not tell'], ['Fri', 'higher'], ['Today', 'overlap higher']]);
  assert.equal(L[2].missing.startsWith('no table'), true);
  assert.equal(L[5].running, true);
});

test('naked POCs: untouched since, never the running session, "could not tell" behind a missing or partial session', () => {
  const N = F.nakedPocs(F.sessionsOf({ week: week(), table: table() }));
  // Mon 101 and Tue 111: Wed has no table, Thu is partial: could not tell (no later session traded at them). Thu 121: Fri
  // traded 118..126, so it is not naked. Fri 125: today traded 124..127: not naked.
  assert.deepEqual(N.map(x => [x.label, x.poc, x.state]), [['Mon', 101, 'could not tell'], ['Tue', 111, 'could not tell']]);
  assert.match(N[0].why, /is partial|no table/);
  // a clean week: Fri's POC 140 with today below it is naked
  const W = week(); W.sessions[4].rows = [[140, 10], [139, 1]]; W.sessions[2] = { date: '2026-12-02', from: fromOf(2026, 12, 2), whole: true, coveredFrom: fromOf(2026, 12, 2), rows: [[90, 1]] };
  W.sessions[3].whole = true;
  const M = F.nakedPocs(F.sessionsOf({ week: W, table: table() }));
  assert.deepEqual(M.map(x => [x.label, x.poc, x.state]), [['Mon', 101, 'naked'], ['Tue', 111, 'naked'], ['Wed', 90, 'naked'], ['Thu', 121, 'naked'], ['Fri', 140, 'naked']]);
  assert.equal(M[4].end, fromOf(2026, 12, 4) + 23 * 3600, 'the dashed line starts at its session\'s end');
});

test('who is in control: now, the hour, the session, and the last flip', () => {
  const from = fromOf(2026, 12, 7), T0 = from + 3 * 3600;
  // a made-up delta table: 30 minutes of buying (2 a second against 1), then 20 minutes of selling (1 against 3)
  const rows = [];
  let prev = from;
  const push = (t, b, s) => { rows.push(t - prev, b, s, 1); prev = t; };
  for (let k = 0; k < 30 * 60; k += 10) push(T0 + k, 2, 1);
  for (let k = 30 * 60; k < 50 * 60; k += 10) push(T0 + k, 1, 3);
  const dt = BB.decodeDeltaTable({ from, coveredFrom: from, big: true, rows, unknown: [] });
  assert.ok(dt && dt.n === 300);
  const C = F.control(dt, [], T0 + 50 * 60);
  assert.equal(C.side, 'sellers');
  assert.equal(C.today.delta, 180 * 1 - 120 * 2, 'buying 180 seconds of +1, selling 120 of -2');
  assert.equal(C.now.delta, 89 * -2, 'the last 15 minutes (after T - 15 min, up to T): selling only');
  assert.ok(C.flip && C.flip.to === 'sellers');
  assert.ok(C.flip.at > T0 + 30 * 60 && C.flip.at < T0 + 50 * 60, 'the flip came after the selling began');
  assert.equal(Math.round(C.today.buyPct), Math.round((180 * 2 + 120) / (180 * 3 + 120 * 4) * 100));
  // live trades after the table count by their side
  const D = F.control(dt, [{ t: T0 + 50 * 60 + 5, v: 500, s: 1 }, { t: T0 + 50 * 60 + 6, v: 9, s: 0 }]);
  assert.equal(D.now.delta, 89 * -2 + 500, 'now is the newest trade (T + 6 s): still 89 selling seconds in the window, and the buy');
  assert.equal(D.side, 'buyers');
  assert.equal(F.control(null, []), null, 'no delta table: no meter');
});

test('who is in control: every window with its bought and sold (Anthony 2026-12-11)', () => {
  const from = fromOf(2026, 12, 7), T0 = from + 6 * 3600;
  const rows = [];
  let prev = from;
  const push = (t, b, s) => { rows.push(t - prev, b, s, 1); prev = t; };
  for (let k = 0; k < 5 * 3600; k += 60) push(T0 + k, 3, 1);                  // five hours: 3 bought, 1 sold a minute
  const dt = BB.decodeDeltaTable({ from, coveredFrom: from, big: true, rows, unknown: [] });
  const T = T0 + 5 * 3600 - 60;                                               // the newest second
  const C = F.control(dt, [], T);
  assert.deepEqual(C.windows.map(w => w.key), ['5m', '15m', '30m', '1h', '4h', 'session']);
  const w = Object.fromEntries(C.windows.map(x => [x.key, x]));
  assert.deepEqual([w['5m'].buy, w['5m'].sell, w['5m'].delta], [15, 5, 10], 'the 5 minutes after T - 5 min, up to T: 5 rows');
  assert.deepEqual([w['1h'].buy, w['1h'].sell], [180, 60]);
  assert.deepEqual([w['4h'].buy, w['4h'].sell], [720, 240]);
  assert.deepEqual([w.session.buy, w.session.sell], [900, 300], 'the session: every row');
  assert.equal(Math.round(w.session.buyPct), 75);
  assert.deepEqual([C.now.buy, C.hour.buy, C.today.buy], [w['15m'].buy, w['1h'].buy, w.session.buy], 'the old rows unchanged');
});

test('where size traded: each cell on the chart bar that traded its price in its half hour (Anthony 2026-12-11)', () => {
  const t = 36000, tick = 0.25, sec = 900;                                    // a half hour at 10:00; 15 minute bars
  const bars = [{ t: t - 900, h: 102, l: 100, v: 50 }, { t, h: 101, l: 99, v: 40 }, { t: t + 900, h: 98, l: 96, v: 90 }, { t: t + 1800, h: 97, l: 95, v: 10 }];
  const cell = { t, p: 97 / tick };                                           // 97: traded only in the half hour's second bar
  const m1 = []; for (let k = 0; k < 30; k++) m1.push(k < 15 ? { t: t + k * 60, h: 101, l: 99, v: 3 } : { t: t + k * 60, h: 98, l: 96, v: 6 });
  assert.equal(F.cellBar(cell, bars, m1, sec, tick), 2, 'the 10:15 bar, where 97 traded; never the 10:00 bar at the half hour\'s middle');
  assert.equal(F.cellBar({ t, p: 100 / tick }, bars, m1, sec, tick), 1, 'a price both bars hold goes where the 1 minute bars traded it');
  assert.equal(F.cellBar(cell, bars, [], sec, tick), 2, 'no 1 minute bars: the overlapping bar whose own range holds it');
  assert.equal(F.cellBar({ t, p: 120 / tick }, bars, m1, sec, tick), -1, 'a price no bar of its half hour traded: not drawn');
  assert.equal(F.cellBar(cell, [{ t: t - 7200, h: 99, l: 90, v: 5 }], m1, 4 * 3600, tick), 0, 'a 4 hour bar (08:00 to 12:00) holds the whole half hour');
  assert.equal(F.cellBar(cell, bars, m1, 0, tick), -1);
});

test('where size traded: the heaviest half hour cells and the largest single trades', () => {
  const T = table();
  const H = F.heavyCells(T.rows, [{ t: T.from + 1900, p: 31.5, v: 9 }], 0.25, 3);
  assert.deepEqual(H.map(c => [c.t - T.from, c.p, c.v]), [[1800, 126, 18], [0, 124, 4]], 'one cell a half hour, its heaviest price; the live trade folds into its half hour');
  assert.equal(Math.round(H[0].share * 100), Math.round(18 / 27 * 100));
  const from = T.from;
  const dt = BB.decodeDeltaTable({ from, coveredFrom: from, big: true, rows: [100, 5, 3, 40, 2, 1, 0, 0, 3, 7, 7, 90, 1, 1, 1, -1], unknown: [] });
  assert.deepEqual(F.largestPrints(dt, 5).map(x => [x.t - from, x.size]), [[105, 90], [100, 40]], 'not known (0) and live (-1) left out');
});

test('the 60 and 240 minute boxes from the 1 minute bars', () => {
  const t0 = day(2026, 12, 7) + 10 * 3600;
  const bars = [];
  for (let i = 0; i < 300; i++) bars.push({ t: t0 + i * 60, h: 100 + (i < 200 ? 10 : 2), l: 100 - (i < 100 ? 10 : 2), c: 100 });
  bars.push({ t: t0 + 300 * 60, h: 103, l: 101, c: 103 });   // the forming minute, above the last hour's high
  const [b60, b240] = F.boxes(bars);
  assert.deepEqual([b60.minutes, b60.hi, b60.lo, b60.bars, b60.state], [60, 102, 98, 60, 'above']);
  assert.deepEqual([b240.minutes, b240.hi, b240.lo, b240.bars, b240.state], [240, 110, 90, 240, 'inside']);
  assert.equal(Math.round(b240.at), 65);
  assert.equal(F.boxes(bars.slice(-20))[0].state, 'not enough', 'fewer than half the minutes');
  assert.equal(F.boxes([]).length, 2);
});

test('the page is read only: the shared feed lets weekProfile through with its own keys and nothing else new', () => {
  assert.deepEqual(FEED.weekProfileOf({ type: 'weekProfile', root: 'NQ', id: 3, extra: 'x' }), { type: 'weekProfile', root: 'NQ', id: 3 });
  assert.deepEqual(FEED.weekProfileOf({ type: 'weekProfile', root: 'NQ' }), { type: 'weekProfile', root: 'NQ' });
  assert.equal(FEED.weekProfileOf({ type: 'weekProfile', root: '' }), null);
  assert.equal(FEED.weekProfileOf({ type: 'weekProfile', root: 'NQ', id: 'x' }).id, undefined);
  const js = read('live', 'flow.js');
  assert.doesNotMatch(js, /new WebSocket|\.post\(|fetch\(/, 'no socket and no request of its own: the window\'s shared feed only');
  for (const t of ['placeOrder', 'cancelOrder', 'flatten', 'botAnswer', 'agentRules']) assert.doesNotMatch(js, new RegExp(t), t);
  // 1.69.0 (Anthony 2026-12-10): a panel on the chart grid, not a window: on + Add panel, no Flow button, no flow.html
  const html = read('live', 'index.html'), ws = read('live', 'workspace.js');
  assert.match(html, /data-add="flow"/, 'Flow is on + Add panel');
  assert.doesNotMatch(html, /flow\.html|id="wsFlow"/, 'the old Flow window and its top bar button are gone');
  assert.match(html, /<script src="flow-core\.js"><\/script>\s*<script src="flow\.js"><\/script>/);
  assert.match(ws, /else if \(p\.type === 'flow'\) mountFlow\(v\);/);
  assert.match(ws, /window\.FlowPanel\.create\(\{ feed: hub, storage: store,/, 'on the workspace\'s own shared feed');
  const files = JSON.parse(read('nt8', 'install-files.json')).www.map(f => f.from);
  for (const f of ['live/flow-core.js', 'live/flow.js', 'live/flow.css']) assert.ok(files.includes(f), f + ' is installed on the PCs');
  assert.equal(fs.existsSync(path.join(root, 'live', 'flow.html')), false);
  assert.doesNotMatch(js + read('live', 'flow.css'), /[–—]/, 'no en or em dashes');
});

test('the chart takes the chart page\'s colors: the same storage keys, a change in another window followed', () => {
  const js = read('live', 'flow.js');
  assert.match(js, /paneId: 'flow', storagePrefix: '',/, 'the workspace\'s keys (its own paneId for indicators and drawings)');
  assert.match(js, /addEventListener\('storage', onStorage\)/);
  assert.match(js, /'live-colors-v1', 'live-indicator-colors-v1'/);
  assert.match(js, /refreshColors\(\)/);
});

test('the words carry no Bot-Lab terms (the chart is public)', () => {
  const all = read('live', 'flow.js') + read('live', 'flow-core.js') + read('live', 'flow.css');
  assert.doesNotMatch(all, /\b(chop|choppy|calm|volatile|trend up|trend down|regime)\b/i);
});
