// Node tests for the setup tag on a fill (live/fill-tags.js, chart 1.63.0): the hover's words, the fix's choices, the
// window asked of The Desk, and the store against a made-up Desk. Tags here are MADE UP; no account, no price.
'use strict';
const test = require('node:test');
const assert = require('node:assert/strict');
const FT = require('../live/fill-tags.js');

const trade = (over = {}) => Object.assign({
  direction: 'long', entry_exec_ids: ['e1'], exec_ids: ['e1', 'e2'],
  setup: { setup_id: 4, name: 'Fade ONH', source: 'tag' },
  tag: { value: 'fade@onh', name: 'Fade ONH', play: 'fade', level: 'onh', ticks: -8, zone_points: 10,
         confluence: [{ level: 'vwap', ticks: 12 }, { level: 'drawn', ticks: 16, drawing: { id: 'z', label: '4h supply', kind: 'zone' } }] },
  bar_status: 'ok', bar_note: null, waiting: false, untagged: null,
}, over);

test('the hover says the setup, the tag in plain words and the levels also in the zone', () => {
  const t = FT.tagText(trade());
  assert.match(t, /^Setup: Fade ONH \(automatic\)\nTag: Fade ONH, entry 2 points below ONH\.\nAlso in the zone: VWAP 3, my zone "4h supply" 4 pts\./);
  assert.match(t, /Click the fill to change it\.$/);
  assert.match(FT.tagText(trade({ setup: { name: 'Retest VWAP', source: 'reviewed' } })), /^Setup: Retest VWAP \(your pick\)/);
  assert.match(FT.tagText(trade({ tag: { value: 'none', zone_points: 10 } })), /Tag: No level within 10 points of the entry\./);
  assert.match(FT.tagText(trade({ tag: null, waiting: true })), /Tag: waiting for bars\./);
  assert.match(FT.tagText(trade({ tag: null, untagged: 'before_start' })), /before tagging started/);
  const inside = trade({ tag: { value: 'breakout@drawn', play: 'breakout', level: 'drawn', ticks: -48, inside: true,
    drawing: { id: 'z', label: '4h supply', kind: 'zone' }, confluence: [] } });
  assert.match(FT.tagText(inside), /Tag: Breakout my zone "4h supply", entry inside my zone "4h supply"\./);
  assert.equal(FT.tagText(null), '');
});

test('the fix offers each level in the zone with its three plays, every drawing as one, then No level', () => {
  const c = FT.choices(trade());
  assert.deepEqual(c.map(g => g.group), ['At ONH', 'At VWAP', 'At my zone "4h supply"', 'No level']);
  assert.deepEqual(c[0].options, [{ value: 'breakout@onh', text: 'Breakout ONH' }, { value: 'retest@onh', text: 'Retest ONH' },
    { value: 'fade@onh', text: 'Fade ONH' }]);
  const two = trade({ tag: { value: 'fade@drawn', play: 'fade', level: 'drawn', ticks: 4, drawing: { label: 'a', kind: 'hline' },
    confluence: [{ level: 'drawn', ticks: 8, drawing: { label: 'b', kind: 'hline' } }] } });
  assert.deepEqual(FT.choices(two).map(g => g.group), ['At my levels', 'No level']);
  assert.deepEqual(FT.choices(trade({ tag: null })), [{ group: 'No level', options: [{ value: 'none', text: 'No level' }] }]);
});

test('the window is the chart newest 30 days padded a day, in UTC ms', () => {
  const day = 86400;
  assert.deepEqual(FT.windowOf(1000 * day, 1010 * day), { from: 999 * day * 1000, to: 1011 * day * 1000 });
  assert.deepEqual(FT.windowOf(0, 400 * day), { from: 369 * day * 1000, to: 401 * day * 1000 });
  assert.equal(FT.windowOf(5, 1), null);
});

test('the store reads The Desk for the window, finds a fill by its id, and sends a fix by that id', async () => {
  const calls = [];
  const fetch = (u, o = {}) => {
    calls.push([u, o.method || 'GET', o.body || null]);
    if (u === '/diag') return Promise.resolve({ ok: true, json: () => Promise.resolve({ desk: { deskUrl: 'http://desk.example.com:8800' } }) });
    if (u.includes('/api/chart-tags?')) return Promise.resolve({ ok: true, json: () => Promise.resolve({ trades: [trade()] }) });
    return Promise.resolve({ ok: true, json: () => Promise.resolve({ changed: 1, setup: { name: 'Retest ONH' } }) });
  };
  const s = FT.createStore({ fetch });
  assert.equal(await s.load('mnq', { from: 1, to: 2 }), true);
  assert.equal(calls[1][0], 'http://desk.example.com:8800/api/chart-tags?root=MNQ&from=1&to=2');
  assert.equal(s.tradeOf('e2').setup.name, 'Fade ONH');
  assert.equal(s.tradeOf('zz'), null);
  const j = await s.fix('e1', 'retest@onh');
  assert.equal(j.setup.name, 'Retest ONH');
  assert.deepEqual(JSON.parse(calls[2][2]), { exec_id: 'e1', play: 'retest@onh' });
  assert.equal(calls[2][1], 'POST');
  assert.equal(await s.load('CL', { from: 1, to: 2 }), false);
  assert.equal(s.tradeOf('e1'), null);
  const down = FT.createStore({ fetch: u => (u === '/diag' ? Promise.reject(new Error('x')) : Promise.reject(new Error('no answer'))) });
  assert.equal(await down.load('NQ', { from: 1, to: 2 }), false);
});

test('the chart page loads it beside the drawings and installs it', () => {
  const fs = require('node:fs'), path = require('node:path');
  const read = f => fs.readFileSync(path.join(__dirname, '..', f), 'utf8');
  for (const f of ['live/index.html', 'live/agent.html', 'live/bot.html', 'live/legion.html', 'live/markup.html']) {
    assert.match(read(f), /<script src="drawings\.js"><\/script>\n<script src="fill-tags\.js"><\/script>/, f);
  }
  assert.match(read('nt8/install-files.json'), /"from": "live\/fill-tags\.js", "to": "fill-tags\.js"/);
  assert.ok(!/[–—]/.test(read('live/fill-tags.js')), 'no en or em dashes');
});

test('1.66.0 ("hovering a fill shows nothing extra"): a fill with no tag says why: not read yet, The Desk did not answer or refused, no tag', async () => {
  const s = FT.createStore({ fetch: () => Promise.reject(new Error('x')) });
  assert.match(FT.missText(s.state()), /^Tag: not read from The Desk yet/);
  assert.equal(await s.load('NQ', { from: 1, to: 2 }), false);
  assert.equal(FT.missText(s.state()), 'Tag: The Desk did not answer.');
  const answer = (status, body) => (u => (u === '/diag' ? Promise.reject(new Error('no diag'))
    : Promise.resolve({ ok: status === 200, status, json: () => Promise.resolve(body) })));
  const old = FT.createStore({ fetch: answer(404, { detail: 'Not Found' }) });
  await old.load('MNQ', { from: 1, to: 2 });
  assert.equal(FT.missText(old.state()), 'Tag: The Desk did not give the tags (it said 404 Not Found: an older Desk, without the setup tag?).');
  const guard = FT.createStore({ fetch: answer(403, { detail: 'made up: not from this PC' }) });
  await guard.load('MNQ', { from: 1, to: 2 });
  assert.match(FT.missText(guard.state()), /it said 403 made up: not from this PC\)\.$/);
  const none = FT.createStore({ fetch: answer(200, { trades: [] }) });
  assert.equal(await none.load('MNQ', { from: 1, to: 2 }), true);
  assert.equal(none.tradeOf('e1'), null);
  assert.equal(FT.missText(none.state()), 'No tag on The Desk for this fill (The Desk has no trade with this fill\'s execution id).');
  await none.load('CL', { from: 1, to: 2 });
  assert.match(FT.missText(none.state()), /NQ, MNQ, ES and MES fills only/);
});

test('1.66.0: the chart page reads the tags once the bars are in, and the hover uses the words above for any fill under the mouse', () => {
  const fs = require('node:fs'), path = require('node:path');
  const js = fs.readFileSync(path.join(__dirname, '..', 'live/live.js'), 'utf8');
  assert.match(js, /setConn\('live'\);\n    if \(FT\) loadTags\(\);/);
  assert.match(js, /hit\.trade \? FTC\.tagText\(hit\.trade\) : FTC\.missText\(FT\.state\(\)\)/);
});

test('1.66.0: with The Desk\'s levels_in_zone the fix picks the level too ({exec_id, play, level}); an older Desk: the plays as before', async () => {
  const t = Object.assign(trade(), { levels_in_zone: [{ key: 'onh', label: 'ONH' }, { key: 'drawn:z2', label: 'HTF zone 25,500' }, { label: 'no key' }] });
  const c = FT.choices(t);
  assert.deepEqual(c.map(g => g.group), ['At ONH', 'At HTF zone 25,500', 'No level']);
  assert.deepEqual(c[1].options.map(o => o.text), ['Breakout HTF zone 25,500', 'Retest HTF zone 25,500', 'Fade HTF zone 25,500']);
  assert.deepEqual(c[1].options[1].value, { play: 'retest', level: 'drawn:z2' });
  assert.equal(c[2].options[0].value, 'none');
  const older = FT.choices(trade());
  assert.ok(older.every(g => g.options.every(o => typeof o.value === 'string')), 'an older Desk: play@level strings as before');
  const bodies = [];
  const fetch = (u, o = {}) => {
    if (u === '/diag') return Promise.resolve({ ok: true, json: () => Promise.resolve({ desk: { deskUrl: 'http://desk.example.com:8800' } }) });
    if (o.body) bodies.push(JSON.parse(o.body));
    return Promise.resolve({ ok: true, json: () => Promise.resolve({ changed: 1, setup: { name: 'Retest my zone' } }) });
  };
  const s = FT.createStore({ fetch });
  await s.fix('e1', c[1].options[1].value);
  await s.fix('e1', 'none');
  await s.fix('e1', older[0].options[0].value);
  assert.deepEqual(bodies, [{ exec_id: 'e1', play: 'retest', level: 'drawn:z2' }, { exec_id: 'e1', play: 'none' }, { exec_id: 'e1', play: older[0].options[0].value }]);
});
