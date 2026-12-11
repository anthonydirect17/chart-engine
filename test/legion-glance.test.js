// The Agents panel, a view into Legion (chart 1.69.0; Anthony, structure review 2026-12-09, item 11, and the plain cards he chose
// on 2026-12-10): live/legion-glance.js's pure part (LegionGlanceCore): Legion's address from ChartBridge's /diag, the words for
// each state, the cards from a SAMPLE glance (made up here: no real PC, account or number), and the one poller (only while shown,
// one at a time, GET only, no credentials). Plus the page: loaded and installed, read only, no button that acts, no dashes, green
// and red only for P&L and the trade side.
'use strict';
const test = require('node:test');
const assert = require('node:assert/strict');
const fs = require('node:fs');
const path = require('node:path');
const G = require('../live/legion-glance.js');
const read = f => fs.readFileSync(path.join(__dirname, '..', f), 'utf8');

/* a SAMPLE glance as Legion's GET /api/glance answers (Bot-Lab legion/glance.py), every name and number made up */
function sample() {
  return {
    format: 'legion.glance/1', now: 1800000000,
    pcs: [{ name: 'WORK', version: '0.8.1', age_s: 2, stale: false, why: null, idle: 1 }, { name: 'HOME', version: '0.8.1', age_s: 40, stale: true, why: 'no feed from HOME', idle: 0 }],
    bots: [
      { pc: 'WORK', kind: 'agent', id: 'a1', name: 'Sample Fade', lane: { name: 'Eval lane A', stage: 'Eval' }, state: 'auto', connected: true, stand_down: null, stale: false, source: 'broker',
        accounts: [{ name: 'SAMPLE-EVAL-1', source: 'broker', sim: false, listed: true, positions: [{ root: 'MNQ', side: 'long', size: 2, avg: 21034.25 }], pnl_today: 120.5, realized: 80, open: 40.5, why: null },
          { name: 'SAMPLE-EVAL-2', source: 'broker', sim: true, listed: true, positions: [], pnl_today: -30, realized: -30, open: 0, why: null }],
        accounts_more: 0, pnl_today: 90.5, pnl_why: null },
      { pc: 'WORK', kind: 'agent', id: 'a3', name: 'Sample Solo', lane: null, state: 'off', connected: true, stand_down: null, stale: false, source: 'broker',
        accounts: [{ name: 'SAMPLE-SOLO', source: 'broker', sim: false, listed: true, positions: [{ root: 'NQ', side: 'short', size: 1, avg: null }], pnl_today: null, realized: null, open: null, why: 'NinjaTrader gave no P&L today' }],
        accounts_more: 0, pnl_today: null, pnl_why: 'not known for SAMPLE-SOLO' },
      { pc: 'HOME', kind: 'bot', id: 'bot', name: 'Sample Personal Bot', lane: null, state: 'shadow', connected: true, stand_down: null, stale: true, source: 'own',
        accounts: [{ name: 'SAMPLE-PERSONAL', source: 'own', sim: false, listed: true, positions: [], pnl_today: 45, realized: 45, open: null, why: null }], accounts_more: 0, pnl_today: 45, pnl_why: null },
    ],
    bots_more: 0,
    total: { pnl_today: 135.5, accounts: 3, not_known: 1, bots: 3, auto: 1, stale_pcs: 1 },
  };
}

test('Legion\'s address is ChartBridge\'s own, from /diag legion.url; not set and not read say so', () => {
  assert.equal(G.legionUrl({ legion: { on: true, url: 'http://100.64.0.10:8861' } }), 'http://100.64.0.10:8861');
  assert.equal(G.legionUrl({ legion: { on: true, url: 'http://127.0.0.1:8861/' } }), 'http://127.0.0.1:8861', 'the server PC: loopback; a trailing slash dropped');
  assert.equal(G.legionUrl({ legion: { on: true, url: 'https://legion-box:8861' } }), 'https://legion-box:8861');
  for (const d of [{}, { legion: null }, { legion: { on: false, url: '' } }, { legion: { on: true, url: 'javascript:alert(1)' } },
    { legion: { on: true, url: 'http://x:8861/api"><b>' } }, { legion: { on: true, url: 'ftp://x' } }, { legion: { on: true, url: 5 } }])
    assert.equal(G.legionUrl(d), '', JSON.stringify(d));
  assert.equal(G.legionUrl(null), null, '/diag did not read: not known, not "not set"');
  assert.equal(G.view({ base: '' }).msg.text, 'Legion is not set on this PC\'s ChartBridge');
  assert.match(G.view({ base: '' }).msg.hint, /config\.txt/);
  assert.equal(G.view({ base: null, diagOk: false }).msg.text, G.NO_DIAG);
});

test('the words: money, prices and ages as the page shows them; not known, never a guess', () => {
  assert.equal(G.money(1234.5), '+$1,234.50'); assert.equal(G.money(-30), '-$30.00'); assert.equal(G.money(0), '$0.00');
  assert.equal(G.money(null), 'not known'); assert.equal(G.money(NaN), 'not known'); assert.equal(G.money('5'), 'not known');
  assert.equal(G.price(21034.25), '21,034.25'); assert.equal(G.price(null), 'not reported');
  assert.equal(G.age(3.4), '3s'); assert.equal(G.age(125), '2m'); assert.equal(G.age(3900), '1h 5m'); assert.equal(G.age(null), 'not known');
  assert.deepEqual(['auto', 'copilot', 'shadow', 'off', null].map(s => G.modeOf({ state: s })[1]), ['Auto', 'Copilot', 'Shadow', 'Off', 'Mode not known']);
  assert.deepEqual(G.posParts({ side: 'short', size: 3, root: 'MNQ', avg: 21000 }), { side: 'Short', cls: 'short', rest: '3 MNQ @ 21,000.00' });
  assert.equal(G.posParts({ side: 'long', size: 1, root: 'NQ', avg: null }).rest, '1 NQ, average not reported');
});

test('the cards: name, PC and lane, account chips, the mode, positions and the day; the total line and each PC\'s age', () => {
  const v = G.view({ base: 'http://100.64.0.10:8861', glance: sample(), gotAt: 1000, nowMs: 3000 });
  assert.equal(v.msg, null);
  assert.equal(v.empty, '');
  assert.match(v.total, /Today<\/span><b class="lg-pnl up">\+\$135\.50<\/b>/);
  assert.match(v.total, /3 accounts, not known for 1/); assert.match(v.total, /3 bots, 1 in Auto/);
  assert.match(v.total, /includes 1 PC with no feed now \(its last numbers\)/);   // the review: a stale PC's numbers are said
  // Anthony 2026-12-11: no account to sum reads "none" with no stale note unless a stale PC's card is in it
  const empty = G.view({ base: 'http://100.64.0.10:8861', glance: Object.assign(sample(), { bots: [], total: { pnl_today: null, accounts: 0, not_known: 0, bots: 0, auto: 0, stale_pcs: 1 } }), gotAt: 1, nowMs: 1 });
  assert.match(empty.total, /none<\/b><span class="lg-tn">no account in a lane<\/span>/);
  assert.doesNotMatch(empty.total, /not known|no feed/);
  assert.match(v.pcs, /WORK 4s/, 'the age grows from the answer\'s own (2 s) by the time since it came (2 s)');
  assert.match(v.pcs, /class="lg-pc warn"[^>]*>HOME no feed 42s/);
  const fade = v.cards.slice(0, v.cards.indexOf('Sample Solo'));
  assert.match(fade, /<span class="lg-mode auto">Auto<\/span>/);
  assert.match(fade, /WORK · Eval lane A \(Eval\)/);
  assert.match(fade, /<span class="lg-chip"[^>]*>SAMPLE-EVAL-1<\/span>/, 'the real account name, as Legion shows it');
  assert.match(fade, /<span class="lg-chip"[^>]*>SAMPLE-EVAL-2<i>Sim<\/i><\/span>/);
  assert.match(fade, /<span class="lg-side long">Long<\/span> 2 MNQ @ 21,034\.25/);
  assert.match(fade, /lg-pos lg-flat">Flat/);
  assert.match(fade, /<span>Day<\/span><b class="lg-pnl up">\+\$90\.50<\/b>/);
  const solo = v.cards.slice(v.cards.indexOf('Sample Solo'), v.cards.indexOf('Sample Personal Bot'));
  assert.match(solo, /lg-mode off">Off/); assert.match(solo, /WORK · one account/);
  assert.match(solo, /<span class="lg-side short">Short<\/span> 1 NQ, average not reported/);
  assert.match(solo, /<b class="lg-pnl nk">not known<\/b>/); assert.match(solo, /Day not known for SAMPLE-SOLO/);
  const bot = v.cards.slice(v.cards.lastIndexOf('<article', v.cards.indexOf('Sample Personal Bot')));
  assert.match(bot, /lg-card stale/); assert.match(bot, /No feed from HOME for 42s: its last state/);
  assert.match(bot, /On the personal account: its own share only/);
  assert.doesNotMatch(v.cards, /<button|onclick/i, 'no button that acts: the controls stay in Legion');
});

test('nothing runs, no PC, the server not reachable (the last answer kept, greyed), a name with markup', () => {
  const none = Object.assign(sample(), { bots: [], total: { pnl_today: null, accounts: 0, not_known: 0, bots: 0, auto: 0, stale_pcs: 0 } });
  assert.equal(G.view({ base: 'http://100.64.0.10:8861', glance: none, gotAt: 1, nowMs: 1 }).empty, 'Nothing runs: no bot is placed or connected on WORK, HOME.');
  assert.equal(G.view({ base: 'http://100.64.0.10:8861', glance: Object.assign(none, { pcs: [] }), gotAt: 1, nowMs: 1 }).empty, 'No trading PC is sending to Legion yet.');
  const off = G.view({ base: 'http://100.64.0.10:8861', glance: null, err: 'not reachable', nowMs: 1 });
  assert.equal(off.msg.text, 'Cannot reach the server'); assert.equal(off.cards, '');
  const old = G.view({ base: 'http://100.64.0.10:8861', glance: sample(), gotAt: 0, err: 'not reachable', nowMs: 90000 });
  assert.equal(old.msg.text, 'Cannot reach the server'); assert.match(old.msg.hint, /last answer, 1m old/); assert.equal(old.stale, true);
  assert.notEqual(old.cards, '');
  const bad = sample(); bad.bots[0].name = '<img src=x onerror=alert(1)>'; bad.bots[0].accounts[0].name = '"><b>';
  const h = G.view({ base: 'x', glance: bad, gotAt: 0, nowMs: 0 }).cards;
  assert.doesNotMatch(h, /<img|"><b>/); assert.match(h, /&lt;img src=x/);
  assert.equal(G.view({ base: 'x', glance: { format: 'other' }, gotAt: 0, nowMs: 0 }).cards, '', 'not a legion.glance/1 answer: nothing drawn');
});

function fakeEnv(answers) {
  const calls = [];
  let shown = true, now = 0, ticker = null;
  const env = {
    fetch: (u, o) => { calls.push({ u, o }); const a = answers(u); if (a instanceof Error) return Promise.reject(a); return Promise.resolve({ ok: a.status === 200, status: a.status, json: () => Promise.resolve(a.body) }); },
    now: () => now,
    every: (fn, ms) => { ticker = { fn, ms }; return () => { ticker = null; }; },
    shown: () => shown,
    changed: () => {},
  };
  return { env, calls, set: (k, v) => { if (k === 'shown') shown = v; else now = v; }, ticker: () => ticker };
}
const settle = () => new Promise(r => setTimeout(r, 0));

test('the poller: /diag first, then Legion every 2 s only while shown, one at a time, GET with no credentials', async () => {
  let legion = { status: 200, body: sample() };
  const f = fakeEnv(u => (u === '/diag' ? { status: 200, body: { legion: { on: true, url: 'http://100.64.0.10:8861' } } } : legion));
  const p = G.createPoller(f.env);
  f.set('shown', false);
  p.start(); await settle();
  assert.equal(f.calls.length, 0, 'not shown: nothing read');
  assert.equal(f.ticker().ms, 2000, 'every 2 s');
  f.set('shown', true);
  await f.ticker().fn(); await settle();
  assert.deepEqual(f.calls.map(c => c.u), ['/diag', 'http://100.64.0.10:8861/api/glance']);
  for (const c of f.calls) { assert.equal(c.o.credentials, 'omit'); assert.equal(c.o.cache, 'no-store'); assert.equal(c.o.method, undefined, 'GET'); assert.equal(c.o.body, undefined); }
  assert.equal(p.S.glance.format, 'legion.glance/1');
  f.set('now', 30000); await f.ticker().fn();
  assert.deepEqual(f.calls.slice(2).map(c => c.u), ['http://100.64.0.10:8861/api/glance'], '/diag again only after a minute');
  f.set('now', 61000); await f.ticker().fn();
  assert.deepEqual(f.calls.slice(3).map(c => c.u), ['/diag', 'http://100.64.0.10:8861/api/glance']);
  /* one at a time: a tick while one is out reads nothing more */
  let release; legion = null;
  const slow = fakeEnv(u => (u === '/diag' ? { status: 200, body: { legion: { url: 'http://100.64.0.10:8861' } } } : { status: 200, body: sample() }));
  const inner = slow.env.fetch;
  let asked = 0;
  slow.env.fetch = (u, o) => (u === '/diag' ? inner(u, o) : (asked++, new Promise(r => { release = () => r(inner(u, o)); })));
  const q = G.createPoller(slow.env);
  const first = q.tick(); await settle(); await settle();
  await q.tick(); await q.tick();
  assert.equal(asked, 1, 'one poll at a time');
  release(); await first;
  /* the server not reachable, an answer of another kind, Legion not set */
  const down = fakeEnv(u => (u === '/diag' ? { status: 200, body: { legion: { url: 'http://100.64.0.10:8861' } } } : new TypeError('Failed to fetch')));
  const d = G.createPoller(down.env); await d.tick();
  assert.equal(d.S.err, 'not reachable');
  const odd = fakeEnv(u => (u === '/diag' ? { status: 200, body: { legion: { url: 'http://100.64.0.10:8861' } } } : { status: 200, body: { sections: {} } }));
  const o = G.createPoller(odd.env); await o.tick();
  assert.equal(o.S.err, 'not a legion.glance/1 answer'); assert.equal(o.S.glance, null);
  const unset = fakeEnv(() => ({ status: 200, body: { legion: { on: false, url: '' } } }));
  const u = G.createPoller(unset.env); await u.tick();
  assert.equal(u.S.base, ''); assert.deepEqual(unset.calls.map(c => c.u), ['/diag'], 'not set: Legion is never asked');
  p.stop(); assert.equal(f.ticker(), null); assert.equal(p.running(), false);
});

test('the page: loaded before workspace.js, installed, read only, no dashes, green and red only for P&L and sides, no motion', () => {
  const html = read('live/index.html'), js = read('live/legion-glance.js'), css = read('live/legion-glance.css'), ws = read('live/workspace.js');
  assert.ok(html.indexOf('<script src="legion-glance.js"></script>') > 0 && html.indexOf('<script src="legion-glance.js"></script>') < html.indexOf('<script src="workspace.js"></script>'));
  assert.match(html, /<link rel="stylesheet" href="legion-glance\.css">/);
  const files = JSON.parse(read('nt8/install-files.json')).www;
  for (const f of ['legion-glance.js', 'legion-glance.css']) assert.ok(files.some(x => x.from === 'live/' + f && x.to === f), f + ' installed');
  assert.match(ws, /else if \(p\.type === 'agents'\) mountLegionGlance\(v\);/);
  assert.match(ws, /window\.LegionGlance\.mount\(v\.body\)/);
  assert.match(ws, /read only, from Legion/);
  assert.doesNotMatch(js, /\.send\(|new WebSocket|method: ?'(POST|PUT|DELETE)'|type: ?'(order|change|cancel|flatten|plan|agent[A-Z]\w*)'|<button/, 'reads only: two GETs, no socket, no message, no button');
  assert.match(js, /<a class="lg-open" target="_blank" rel="noopener"/, '"Open Legion" is a real link, a new window');
  assert.match(js, /credentials: 'omit'/);
  assert.equal((js.match(/setInterval\(/g) || []).length, 1, 'one poller for the page');
  for (const f of ['live/legion-glance.js', 'live/legion-glance.css', 'test/legion-glance.test.js', 'test/legion-glance-smoke.mjs']) assert.doesNotMatch(read(f), /[\u2013\u2014]/, f + ': no em or en dashes');
  const greenRed = css.split('\n').filter(l => /--ws-buy|--ws-sell/.test(l));
  assert.ok(greenRed.length === 4 && greenRed.every(l => /^\.lg-side\.(long|short) |^\.lg-pnl\.(up|dn) /.test(l)), 'green and red only for the side and P&L: ' + greenRed.join(' | '));
  assert.doesNotMatch(css.replace(/\/\*[\s\S]*?\*\//g, '').replace(/transition: none !important; animation: none !important;/, ''), /transition|animation|@keyframes/, 'no motion');
  assert.doesNotMatch(css, /crimson|#9F1239|#E0445E|#7B5CFF|#B69CFF/i, 'V2: no V1 purple or crimson');
});
