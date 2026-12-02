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
