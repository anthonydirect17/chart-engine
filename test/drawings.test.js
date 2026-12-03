// Node tests for drawings across charts (live/drawings.js, chart 1.62.0): The Desk's shape and the engine's, which
// drawings a chart shows, what changed, the store's calls. Every drawing and price here is MADE UP.
'use strict';
const test = require('node:test');
const assert = require('node:assert/strict');
const DW = require('../live/drawings.js');

const ZONE = { id: 'z1', kind: 'zone', layer: 'Daily pivots', label: '27,500 pivot', tf: '1D', made_utc: '2026-12-02T15:00:00Z',
  a: { t: 1764000000, p: 27450 }, b: { t: 1764600000, p: 27550 }, style: { color: '#c9a227', width: 2, dash: 'dashed', fill: 0.2, extend: true } };
const LINE = { id: 'h1', kind: 'hline', layer: 'My levels', label: 'ON high', tf: '5', price: 27610.25, style: { width: 3 } };

test('NQ and MNQ are one market, ES and MES another', () => {
  assert.equal(DW.marketOf('MNQ'), 'NQ');
  assert.equal(DW.marketOf('mes'), 'ES');
  assert.equal(DW.marketOf('CL'), null);
});

test('a drawing goes from The Desk to the engine and back unchanged', () => {
  const e = DW.toEngine(ZONE);
  assert.deepEqual([e.type, e.label, e.layer, e.width, e.dash, e.fill, e.extend, e.made], ['zone', '27,500 pivot', 'Daily pivots', 2, 'dashed', 0.2, true, ZONE.made_utc]);
  const back = DW.toDesk(e);
  assert.deepEqual(back, { id: 'z1', kind: 'zone', layer: 'Daily pivots', label: '27,500 pivot', tf: '1D', a: ZONE.a, b: ZONE.b, style: ZONE.style });
  const l = DW.toDesk(DW.toEngine(LINE));
  assert.deepEqual([l.kind, l.price, l.style], ['hline', 27610.25, { width: 3 }]);
  assert.equal(DW.toDesk(Object.assign(DW.toEngine(LINE), { fill: 0.5 })).style.fill, undefined, 'a fill is a zone\'s only');
});

test('a layer that is off and a drawing hidden one by one are not drawn', () => {
  const all = [DW.toEngine(ZONE), DW.toEngine(LINE), Object.assign(DW.toEngine(LINE), { id: 'h2', hidden: true })];
  assert.deepEqual(DW.shownOf(all, []).map(e => e.id), ['z1', 'h1']);
  assert.deepEqual(DW.shownOf(all, [{ name: 'Daily pivots', shown: false }]).map(e => e.id), ['h1']);
});

test('what changed: made, changed, taken off; an unchanged drawing is never sent', () => {
  const before = [DW.toEngine(ZONE), DW.toEngine(LINE)];
  const now = [Object.assign(DW.toEngine(ZONE), { label: 'major pivot' }), { id: 't9', type: 'trend', a: { t: 1, p: 1 }, b: { t: 2, p: 2 } }];
  const d = DW.diff(before, now);
  assert.deepEqual(d.put.map(e => e.id), ['z1', 't9']);
  assert.deepEqual(d.retire, ['h1']);
  assert.deepEqual(DW.diff(before, before.map(e => Object.assign({}, e))), { put: [], retire: [] });
});

test('the store reads The Desk, sends a change, a retire and a layer, and says when The Desk does not answer', async () => {
  const calls = [];
  let fail = false;
  const fetch = (url, o = {}) => {
    calls.push([o.method || 'GET', url, o.body ? JSON.parse(o.body) : null]);
    if (url === '/diag') return Promise.resolve({ ok: true, json: () => Promise.resolve({ desk: { deskUrl: 'http://desk.example.com:8800' } }) });
    if (fail) return Promise.reject(new Error('made up: no answer'));
    const body = url.includes('/api/chart-drawings?') ? { market: 'NQ', drawings: [ZONE, LINE], layers: [{ name: 'Daily pivots', shown: true }] } : {};
    return Promise.resolve({ ok: true, json: () => Promise.resolve(body) });
  };
  let shown = null, said = '';
  const st = DW.createStore({ fetch, root: 'MNQ', onShown: l => { shown = l; }, onState: w => { said = w; } });
  assert.equal(await st.load('MNQ'), true);
  assert.deepEqual(shown.map(e => e.id), ['z1', 'h1']);
  assert.equal(calls[1][1], 'http://desk.example.com:8800/api/chart-drawings?market=NQ');
  await st.changed([Object.assign(DW.toEngine(ZONE), { width: 4 })], { layer: 'My levels', tf: '5' });
  const sent = calls.slice(2).map(c => [c[0], c[1].replace('http://desk.example.com:8800', ''), c[2]]);
  assert.deepEqual(sent.map(c => c.slice(0, 2)), [['PUT', '/api/chart-drawings'], ['POST', '/api/chart-drawings/retire']]);
  assert.equal(sent[0][2].drawing.style.width, 4);
  assert.deepEqual(sent[1][2], { market: 'NQ', id: 'h1' });
  await st.setLayer('Daily pivots', false);
  assert.deepEqual(shown, [], 'its layer is off');
  fail = true;
  assert.equal(await st.load('NQ'), false);
  assert.match(said, /The Desk did not answer/);
  assert.equal(st.reachable(), false);
});

/* ---------------- 1.66.0 (Anthony 2026-12-03): "moving a drawing on one chart, does not move it on the others"; "the layer
   system we had, where we can turn on or off the drawing set per chart individually"; a new layer "Only where drawn". */
function fakeDesk(start) {
  const desk = { drawings: (start || []).map(d => JSON.parse(JSON.stringify(d))), layers: [], calls: [], down: false };
  desk.fetch = (url, o = {}) => {
    const body = o.body ? JSON.parse(o.body) : null;
    desk.calls.push([o.method || 'GET', url.replace('http://desk.example.com:8800', ''), body]);
    if (url === '/diag') return Promise.resolve({ ok: true, json: () => Promise.resolve({ desk: { deskUrl: 'http://desk.example.com:8800' } }) });
    if (desk.down) return Promise.reject(new Error('made up: no answer'));
    let out = {};
    if (url.includes('/api/chart-drawings?')) out = { market: 'NQ', drawings: JSON.parse(JSON.stringify(desk.drawings)), layers: desk.layers.slice() };
    else if (url.endsWith('/api/chart-drawings') && o.method === 'PUT') {
      const i = desk.drawings.findIndex(d => d.id === body.drawing.id);
      if (i >= 0) desk.drawings[i] = body.drawing; else desk.drawings.push(body.drawing);
    } else if (url.endsWith('/api/chart-drawings/retire')) desk.drawings = desk.drawings.filter(d => d.id !== body.id);
    return Promise.resolve({ ok: true, json: () => Promise.resolve(out) });
  };
  desk.gets = () => desk.calls.filter(c => c[0] === 'GET' && c[1].startsWith('/api/chart-drawings?')).length;
  return desk;
}
const pane = (hub, extra) => {
  const p = { shown: null, views: [], said: [] };
  p.st = DW.createStore(Object.assign({ hub, root: 'MNQ', onShown: l => { p.shown = l; }, onView: v => p.views.push(v), onState: w => p.said.push(w) }, extra || {}));
  p.ids = () => p.shown.map(e => e.id).sort();
  p.at = id => p.shown.find(e => e.id === id);
  return p;
};
const sleep = ms => new Promise(r => setTimeout(r, ms));

test('1.66.0: a move on one chart shows on every chart of the page at once, with no read of The Desk in between', async () => {
  const desk = fakeDesk([ZONE, LINE]);
  const hub = DW.createHub({ fetch: desk.fetch });
  const a = pane(hub), b = pane(hub), c = pane(hub, { root: 'NQ' });
  await Promise.all([a.st.load('MNQ'), b.st.load('MNQ'), c.st.load('NQ')]);
  assert.equal(desk.gets(), 1, 'one read for the three charts of the market');
  const reads = desk.gets();
  const moved = a.shown.map(e => (e.id === 'h1' ? Object.assign({}, e, { price: 27650.5 }) : e));
  const sending = a.st.changed(moved, { layer: 'My levels', tf: '1' });
  assert.equal(b.at('h1').price, 27650.5, 'the other chart at once');
  assert.equal(c.at('h1').price, 27650.5, 'NQ and MNQ are one market');
  assert.equal(desk.gets(), reads, 'no read needed');
  await sending;
  assert.equal(desk.drawings.find(d => d.id === 'h1').price, 27650.5, 'sent to The Desk');
  await b.st.patch('z1', { label: 'weekly pivot', width: 3 });
  assert.equal(a.at('z1').label, 'weekly pivot'); assert.equal(c.at('z1').width, 3);
  await c.st.retire('z1');
  assert.deepEqual(a.ids(), ['h1']); assert.deepEqual(b.ids(), ['h1']);
});

test('1.66.0: another PC\'s move shows within one poll (5 s), once a market a page; a read begun before an edit here is not taken', async () => {
  assert.equal(DW.POLL_MS, 5000);
  const desk = fakeDesk([LINE]);
  const hub = DW.createHub({ fetch: desk.fetch, pollMs: 15 });
  const a = pane(hub), b = pane(hub);
  await a.st.load('MNQ'); await b.st.load('MNQ');
  const stopA = a.st.poll(), stopB = b.st.poll();
  const before = desk.gets();
  desk.drawings[0] = Object.assign({}, desk.drawings[0], { price: 27700 });   // moved on another PC
  await sleep(60);
  assert.equal(a.at('h1').price, 27700); assert.equal(b.at('h1').price, 27700);
  const polls = desk.gets() - before;
  assert.ok(polls >= 1 && polls <= 6, 'one read a tick for the market, not one a chart: ' + polls);
  stopA(); stopB();
  const n = desk.gets(); await sleep(40);
  assert.equal(desk.gets(), n, 'no chart listening: no poll');
  // a read that began before an edit here never puts the old drawing back
  let release;
  const slow = Object.assign({}, desk, { fetch: (u, o = {}) => (u.includes('/api/chart-drawings?') && release === null
    ? new Promise(r => { release = () => r(desk.fetch(u, o)); }) : desk.fetch(u, o)) });
  const hub2 = DW.createHub({ fetch: slow.fetch });
  const p = pane(hub2);
  await p.st.load('MNQ');
  release = null;
  const reading = hub2.read('NQ');
  await p.st.changed([Object.assign({}, p.at('h1'), { price: 27800 })], { layer: 'My levels', tf: '1' });
  desk.drawings[0].price = 27700;                         // as if The Desk answered from before the edit
  release();
  const r = await reading;
  assert.equal(r.applied, false);
  assert.equal(p.at('h1').price, 27800);
});

test('1.66.0: layers per chart: at the upgrade every layer as The Desk shows it; a new layer only on the chart it was drawn on', async () => {
  const desk = fakeDesk([ZONE, LINE]);
  desk.layers = [{ name: 'Daily pivots', shown: true }, { name: 'Old', shown: false }];
  const hub = DW.createHub({ fetch: desk.fetch });
  const h1 = pane(hub), m5 = pane(hub);
  await h1.st.load('MNQ'); await m5.st.load('MNQ');
  assert.deepEqual(h1.ids(), ['h1', 'z1'], 'nothing seen before 1.66.0 goes away');
  assert.deepEqual(m5.views[m5.views.length - 1], { on: { NQ: { 'My levels': true, 'Daily pivots': true, Old: false } } }, 'the view saved');
  // the 1 hour chart draws an HTF zone in a new layer
  const htf = { id: 'z2', type: 'zone', a: { t: 1764000000, p: 27300 }, b: { t: 1764600000, p: 27350 } };
  await h1.st.changed(h1.shown.concat([htf]), { layer: 'HTF zones', tf: 'h1' });
  assert.ok(h1.at('z2'), 'shown where it was drawn');
  assert.equal(m5.at('z2'), undefined, 'off on the execution chart');
  assert.equal(m5.st.layers().find(l => l.name === 'HTF zones').shown, false);
  assert.equal(desk.calls.filter(c => c[1] === '/api/chart-layers').length, 0, 'a chart\'s switch is never The Desk\'s');
  await m5.st.setLayer('HTF zones', true);                 // "if I turn them on, I want to see them on my execution charts"
  assert.ok(m5.at('z2'));
  await h1.st.setLayer('Daily pivots', false);
  assert.equal(h1.at('z1'), undefined, 'off on the 1 hour chart');
  assert.ok(m5.at('z1'), 'still on the 5 minute chart');
  // another PC (another page): the new layer turns up off; a reload keeps each chart's own
  const pc2 = pane(DW.createHub({ fetch: desk.fetch }), { view: { on: { NQ: { 'My levels': true, 'Daily pivots': true, Old: false } } } });
  await pc2.st.load('NQ');
  assert.equal(pc2.at('z2'), undefined, 'a layer made after this chart had its view starts off');
  const again = pane(DW.createHub({ fetch: desk.fetch }), { view: h1.st.view() });
  await again.st.load('NQ');
  assert.deepEqual(again.ids(), h1.ids(), 'the saved view, as left');
  // a drawing's own on and off stays every chart's
  await m5.st.patch('h1', { hidden: true });
  assert.equal(h1.at('h1'), undefined); assert.equal(m5.at('h1'), undefined);
});

test('1.66.0: a chart that has not read The Desk keeps what it draws on; the views kept are cleaned', () => {
  const layers = DW.deskLayers([DW.toEngine(ZONE)], [{ name: 'Old', shown: false }]);
  assert.deepEqual(layers.map(l => l.name + ':' + l.shown), ['My levels:true', 'Old:false', 'Daily pivots:true']);
  const first = DW.adopt(null, 'NQ', layers, new Set(['Mine']));
  assert.deepEqual(first.view.on.NQ, { 'My levels': true, Old: false, 'Daily pivots': true, Mine: true });
  const later = DW.adopt(first.view, 'NQ', layers.concat([{ name: 'New', shown: true }]));
  assert.equal(later.view.on.NQ.New, false); assert.equal(later.changed, true);
  assert.equal(DW.adopt(later.view, 'NQ', layers).changed, false);
  assert.deepEqual(DW.paneLayers(null, 'NQ', layers).map(l => l.shown), [true, false, true], 'no view yet: as The Desk shows');
  assert.equal(DW.cleanView(null), null);
  assert.equal(DW.cleanView({ on: { CL: { a: true } } }), null, 'NQ and ES only');
  assert.deepEqual(DW.cleanView({ on: { NQ: { ok: true, ' padded': true, bad: 'yes', ['x'.repeat(25)]: true } }, draw: '  HTF   zones ' }),
    { on: { NQ: { ok: true } }, draw: 'HTF zones' });
  const many = {}; for (let i = 0; i < 80; i++) many['L' + i] = true;
  assert.equal(Object.keys(DW.cleanView({ on: { ES: many } }).on.ES).length, 60);
});

test('1.66.0: the ring\'s Clear switches every layer off on THAT chart only: no drawing deleted, nothing sent, the other charts unchanged', async () => {
  const desk = fakeDesk([ZONE, LINE]);
  const hub = DW.createHub({ fetch: desk.fetch });
  const a = pane(hub), b = pane(hub);
  await a.st.load('MNQ'); await b.st.load('MNQ');
  const sent = desk.calls.length;
  // what live.js clearDrawings does with The Desk's drawings
  for (const n of new Set(a.st.layers().map(l => l.name).concat(a.st.list().map(e => e.layer)))) await a.st.setLayer(n, false);
  assert.deepEqual(a.shown, [], 'nothing shown on the chart cleared');
  assert.deepEqual(b.ids(), ['h1', 'z1'], 'the other chart unchanged');
  assert.equal(desk.calls.length, sent, 'nothing sent to The Desk: no retire, no layer');
  assert.equal(desk.drawings.length, 2, 'every drawing kept');
  assert.deepEqual(a.views[a.views.length - 1].on.NQ, { 'My levels': false, 'Daily pivots': false }, 'remembered as this chart\'s view');
  const fs = require('node:fs'), path = require('node:path');
  const live = fs.readFileSync(path.join(__dirname, '..', 'live/live.js'), 'utf8');
  const fn = live.slice(live.indexOf('  function clearDrawings() {'), live.indexOf('/* ---------------- the Data Box'));
  assert.match(fn, /if \(!DW \|\| !DW\.market\(\)\) \{ chart\.clearDrawings\(\); return 'deleted'; \}/, 'only without The Desk\'s drawings is anything deleted');
  assert.match(fn, /for \(const n of names\) DW\.setLayer\(n, false\);/);
  assert.match(fn, /My levels \(Indicators menu\) turns them on again/, 'says where to turn them on, a place every host shows');
  const ws = fs.readFileSync(path.join(__dirname, '..', 'live/workspace.js'), 'utf8');
  assert.match(ws, /only; the drawings stay\. My levels \(the middle of the ring, or this chart\\'s \.\.\. menu\) turns them on again\./);
});

test('1.66.0: My levels is reachable from every chart: the Indicators menu (every host), the workspace\'s ring and ... menu; not on the blind Markup charts', () => {
  const fs = require('node:fs'), path = require('node:path');
  const read = f => fs.readFileSync(path.join(__dirname, '..', f), 'utf8');
  const live = read('live/live.js');
  assert.match(live, /<button type="button" class="btn ind-levels" id="\$\{p\}indLevels"[^>]*hidden>My levels<\/button>/);
  assert.match(live, /if \(opt\.levels !== false\) \{\n      \$\('indLevels'\)\.hidden = false;/);
  for (const f of ['live/bot.js', 'live/agent.js', 'live/legion-tabs.js', 'live/workspace.js']) {
    assert.match(read(f), /ChartLive\.mount\(/, f);
    assert.doesNotMatch(read(f), /levels: false/, f + ' keeps My levels');
  }
  assert.match(read('live/markup.js'), /compact: true, toolbar: false, levels: false \}\);/, 'the Markup Studio: no dates on screen in blind mode');
});

test('1.66.0: before The Desk answers, each chart\'s own copy stays on it when another chart of the page draws', async () => {
  const desk = fakeDesk([]); desk.down = true;
  const hub = DW.createHub({ fetch: desk.fetch });
  const a = pane(hub), b = pane(hub);
  a.st.setRoot('MNQ'); a.st.seed([{ id: 'loc1', type: 'hline', price: 1 }]);
  b.st.setRoot('MNQ'); b.st.seed([{ id: 'loc2', type: 'hline', price: 2 }]);
  await a.st.load('MNQ'); await b.st.load('MNQ');
  await a.st.changed([{ id: 'loc1', type: 'hline', price: 1 }, { id: 'new', type: 'hline', price: 3 }], { layer: 'My levels', tf: '1' });
  assert.ok(b.ids().includes('loc2'), 'b keeps its own copy');
  assert.ok(b.ids().includes('new'), 'and shows a\'s new line');
});

test('1.66.0 (Anthony 2026-12-03): a chart pane added now starts with only "My levels" on; the charts at the upgrade keep every layer', async () => {
  const desk = fakeDesk([ZONE, LINE]);
  desk.layers = [{ name: 'Daily pivots', shown: true }];
  const hub = DW.createHub({ fetch: desk.fetch });
  const old = pane(hub), added = pane(hub, { view: { on: {}, start: 'default' } });
  await old.st.load('MNQ'); await added.st.load('MNQ');
  assert.deepEqual(old.ids(), ['h1', 'z1'], 'an existing chart: as The Desk shows each layer');
  assert.deepEqual(added.ids(), ['h1'], 'a new chart: only My levels');
  assert.deepEqual(added.views[added.views.length - 1], { on: { NQ: { 'My levels': true, 'Daily pivots': false } }, start: 'default' });
  await added.st.setLayer('Daily pivots', true);
  assert.deepEqual(added.ids(), ['h1', 'z1'], 'switched on there by hand');
  assert.deepEqual(DW.cleanView({ on: {}, start: 'default' }), { on: {}, start: 'default' });
  assert.deepEqual(DW.paneLayers({ on: {}, start: 'default' }, 'NQ', DW.deskLayers([], [{ name: 'X', shown: true }])).map(l => l.shown), [true, false], 'before its first read too');
  const fs = require('node:fs'), path = require('node:path');
  assert.match(fs.readFileSync(path.join(__dirname, '..', 'live/workspace.js'), 'utf8'), /\{ type: 'chart', root: 'MNQ', tf: 'm1', drawLayers: \{ on: \{\}, start: 'default' \} \}/, 'Add panel: a chart starts so');
  const W = require('../live/workspace.js');
  assert.deepEqual(W.cleanLayout({ panels: [{ id: 'n1', type: 'chart', root: 'MNQ', tf: 'm1', x: 0, y: 0, w: 4, h: 3, drawLayers: { on: {}, start: 'default' } }] }).panels[0].drawLayers, { on: {}, start: 'default' }, 'kept with the layout');
});

/* ---------------- 1.66.0, Anthony 2026-12-03, "Only on that chart (Recommended)": "A plain drawing stays on the chart you drew
   it on (that market and timeframe, e.g. NQ 1 hour, on every PC). To share it, put it in a named set (like 'HTF zones') and
   switch that set on for other charts. Today's existing drawings stay on the timeframe they were drawn on." */
test('1.66.0: a plain drawing (This chart only) shows only on its own timeframe; a named set on every chart where it is on', async () => {
  const PLAIN = { id: 'p1', kind: 'hline', layer: 'My levels', label: '', tf: 'h1', price: 27600, style: {} };
  const OLD = { id: 'p0', kind: 'hline', layer: 'My levels', label: 'from 1.62', tf: 'm5', price: 27500, style: {} };
  const NOTF = { id: 'p9', kind: 'hline', layer: 'My levels', label: '', tf: '', price: 27400, style: {} };
  const SET = Object.assign({}, ZONE, { layer: 'HTF zones' });
  const desk = fakeDesk([PLAIN, OLD, NOTF, SET]);
  const hub = DW.createHub({ fetch: desk.fetch });
  let tfA = 'h1', tfB = 'm1';
  const a = pane(hub, { tf: () => tfA }), b = pane(hub, { tf: () => tfB, root: 'NQ' });
  await a.st.load('MNQ'); await b.st.load('NQ');
  assert.deepEqual(a.ids(), ['p1', 'p9', 'z1'], 'NQ 1 hour: its own plain line, the set, the one with no timeframe');
  assert.deepEqual(b.ids(), ['p9', 'z1'], 'NQ 1 min: not the 1 hour plain line; the set (on at the upgrade); the one with no timeframe');
  // a plain line drawn on the 1 min chart stays there, sent with its timeframe
  await b.st.changed(b.shown.concat([{ id: 'p2', type: 'hline', price: 27700 }]), { layer: b.st.drawLayer(), tf: 'm1' });
  assert.equal(b.st.drawLayer(), 'My levels', 'new drawings go to This chart only unless the chart picks a set');
  assert.ok(b.at('p2') && !a.at('p2'), 'only on NQ 1 min');
  assert.equal(desk.drawings.find(d => d.id === 'p2').tf, 'm1');
  // moved into a named set: shared (on where the set is on); moved back: tied to its drawn timeframe again
  await b.st.patch('p2', { layer: 'HTF zones' });
  assert.ok(a.at('p2') && b.at('p2'), 'in a named set: on both');
  await a.st.patch('p2', { layer: 'My levels' });
  assert.ok(!a.at('p2') && b.at('p2'), 'back to This chart only: on its drawn timeframe (1 min) only');
  // the chart's timeframe changes: its own plain drawings follow
  tfA = 'm5'; a.st.retf();
  assert.deepEqual(a.ids(), ['p0', 'p9', 'z1'], 'NQ 5 min now: the old 5 min line (today\'s drawings stay on their timeframe)');
  // the ring's Clear: every layer off on this chart, plain drawings included
  for (const l of a.st.layers()) await a.st.setLayer(l.name, false);
  assert.deepEqual(a.shown, []);
  assert.ok(b.at('p2') && b.at('z1'), 'the other chart unchanged');
  // a new pane: no named set on, only its own timeframe's plain drawings
  const fresh = pane(hub, { tf: () => 'm5', view: { on: {}, start: 'default' } });
  await fresh.st.load('NQ');
  assert.deepEqual(fresh.ids(), ['p0', 'p9'], 'a new 5 min chart: its plain drawings, no set');
});

test('1.66.0: the panel names the default layer "This chart only" and flags a plain drawing with no timeframe', () => {
  const fs = require('node:fs'), path = require('node:path');
  const js = fs.readFileSync(path.join(__dirname, '..', 'live/drawings.js'), 'utf8');
  assert.match(js, /const PLAIN_WORDS = 'This chart only';/);
  assert.match(js, /set\(\{ layer: layerOfWords\(layer\.value\) \}\)/, 'typing This chart only moves a drawing back');
  assert.match(js, /'none: every chart'/);
  const live = fs.readFileSync(path.join(__dirname, '..', 'live/live.js'), 'utf8');
  assert.match(live, /tf: \(\) => drawTf\(\),/); assert.match(live, /const viewChanged = \(\) => \{ if \(DW\) DW\.retf\(\);/);
  assert.match(live, /const drawLayerNow = \(\) => \(DW \? DW\.drawLayer\(\) : 'My levels'\);/, 'the old shared choice is not read');
});

test('1.66.0: a Range chart\'s size is part of its timeframe: Range 20 and Range 40 are two charts; a bare "range" one shows on every Range chart', async () => {
  const R40 = { id: 'r40', kind: 'hline', layer: 'My levels', label: '', tf: 'range40', price: 27600, style: {} };
  const BARE = { id: 'rb', kind: 'hline', layer: 'My levels', label: '', tf: 'range', price: 27500, style: {} };
  const desk = fakeDesk([R40, BARE]);
  const hub = DW.createHub({ fetch: desk.fetch });
  let size = 40;
  const a = pane(hub, { tf: () => 'range' + size }), b = pane(hub, { tf: () => 'range20' }), m1 = pane(hub, { tf: () => 'm1' });
  await a.st.load('NQ'); await b.st.load('NQ'); await m1.st.load('NQ');
  assert.deepEqual(a.ids(), ['r40', 'rb'], 'Range 40: its own line and the bare range one');
  assert.deepEqual(b.ids(), ['rb'], 'Range 20: not the Range 40 line');
  assert.deepEqual(m1.ids(), [], 'a 1 min chart: neither');
  await b.st.changed(b.shown.concat([{ id: 'r20', type: 'hline', price: 27700 }]), { layer: b.st.drawLayer(), tf: 'range20' });
  assert.equal(desk.drawings.find(d => d.id === 'r20').tf, 'range20', 'recorded with its size');
  assert.ok(!a.at('r20'));
  size = 20; a.st.retf();
  assert.deepEqual(a.ids(), ['r20', 'rb'], 'the chart set to Range 20: Range 20\'s plain drawings');
  const fs = require('node:fs'), path = require('node:path');
  const live = fs.readFileSync(path.join(__dirname, '..', 'live/live.js'), 'utf8');
  assert.match(live, /function drawTf\(\) \{ return S\.tf === 'range' \? 'range' \+ ranges\[S\.root\] : S\.tf; \}/);
  assert.equal((live.match(/tf: drawTf\(\)/g) || []).length, 2, 'every drawing sent records it');
  assert.match(live, /if \(DW && root === S\.root && S\.tf === 'range'\) DW\.retf\(\);/, 'a new Range size switches the plain drawings');
  assert.match(fs.readFileSync(path.join(__dirname, '..', 'live/drawings.js'), 'utf8'), /'range: every Range chart'/, 'flagged in My levels');
});
