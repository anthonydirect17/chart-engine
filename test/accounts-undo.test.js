'use strict';
// Chart 1.65.0 (Anthony 2026-12-03, two screenshots of the Accounts panel): "we need to have a way to minimize or collapse these
// hidden accounts ... I dont want to see them unless I open a collapsible tab in this panel - secondly, there should be a way to
// undo a blown mark ... now it starts in that hidden tab and I have to pull it out and re-tick its box."
// The Hidden section is one line until opened (remembered on this PC), and Undo beside a Blown or Promoted mark takes The Desk's
// mark away, Shows the account and ticks it only if it was ticked before the mark. Made-up account names only.
const test = require('node:test');
const assert = require('node:assert');
const fs = require('node:fs');
const path = require('node:path');
const AC = require('../live/accounts.js');

const read = f => fs.readFileSync(path.join(__dirname, '..', f), 'utf8');

/* ---------------- the pure parts */
test('1.65.0: the record kept at a mark: ticked or not, the group, the copier follower (listed, not listed, not known)', () => {
  const S = {
    accounts: [{ name: 'EVAL-A', trade: true, group: 'g1' }, { name: 'EVAL-B', trade: false }],
    notListed: [{ name: 'EVAL-C', trade: true }],
    groups: [{ id: 'g1', name: 'Lucid', members: ['EVAL-A'] }],
    copier: { followers: [{ account: 'EVAL-B', on: true, qty: 2, size: 'micro', lossLimit: 300 }] },
  };
  assert.deepEqual(AC.outcomePrior('EVAL-A', S, 5), { at: 5, ticked: true, group: { id: 'g1', name: 'Lucid' }, follower: null });
  assert.deepEqual(AC.outcomePrior('EVAL-B', S, 5), { at: 5, ticked: false, group: null, follower: { on: true, qty: 2, size: 'micro', lossLimit: 300 } });
  assert.equal(AC.outcomePrior('EVAL-C', S, 5).ticked, true, 'one NinjaTrader does not list now: its tick from notListed');
  assert.equal(AC.outcomePrior('EVAL-D', S, 5).ticked, null, 'not known: null (Undo then leaves it unticked)');
  assert.equal(AC.outcomePrior('EVAL-A', {}, 5).ticked, null);
});

test('1.65.0: the kept records read back checked; anything else is left out', () => {
  const ok = AC.cleanPriors(JSON.stringify({ 'EVAL-A': { at: 1, outcome: 'blown', ticked: true, group: { id: 'g1', name: 'Lucid' }, follower: null } }));
  assert.deepEqual(ok, { 'EVAL-A': { at: 1, outcome: 'blown', ticked: true, group: { id: 'g1', name: 'Lucid' }, follower: null } });
  assert.deepEqual(AC.cleanPriors('not json'), {});
  assert.deepEqual(AC.cleanPriors(null), {});
  assert.deepEqual(AC.cleanPriors([1, 2]), {});
  const odd = AC.cleanPriors({ 'EVAL-B': { ticked: 'yes', outcome: 'passed', group: { id: '' } } });
  assert.deepEqual(odd['EVAL-B'], { at: 0, outcome: null, ticked: null, group: null, follower: null }, 'a tick that is not true or false is not known');
});

test('1.65.0: Undo asks in words: the tick as before the mark, or unticked with no record; the group and the copier never by itself', () => {
  const yes = AC.undoWords('EVAL-A', 'blown', { ticked: true, group: { id: 'g1', name: 'Lucid' }, follower: { on: true } });
  assert.match(yes, /^Undo Blown on EVAL-A\? The Desk's Blown mark is taken away, EVAL-A comes out of Hidden, and it is ticked to trade again, as it was before the mark\./);
  assert.match(yes, /It was in Lucid: it does not rejoin by itself; Put back in Lucid follows \(it asks the highest close, as the Group list does\)\./);
  assert.match(yes, /It was a copier follower \(on\): the copier is not changed/);
  assert.match(yes, /No order is placed, changed or cancelled\.$/);
  assert.match(AC.undoWords('EVAL-A', 'promoted', { ticked: false }), /Undo Promoted on EVAL-A\? .* it stays unticked, as it was before the mark\./);
  const none = AC.undoWords('EVAL-A', 'blown', null);
  assert.match(none, /it stays unticked: this PC kept no record of its tick from before the mark \(marked before chart 1\.65\.0, on another PC or on The Desk\); tick it yourself if it should trade\./);
  assert.ok(!/[\u2013\u2014]/.test(yes + none));
});

test('1.65.0: Undo\'s next step: Show while hidden, then the tick only when it was ticked, the account listed and connected', () => {
  const on = { accountChecks: true };
  const u = t => ({ prior: t === undefined ? null : { ticked: t } });
  const acct = x => Object.assign({ name: 'EVAL-A', state: 'active', connection: 'connected', trade: false }, x);
  assert.equal(AC.undoStep('EVAL-A', u(true), { switches: on, archived: [{ name: 'EVAL-A' }], accounts: [] }).step, 'show');
  assert.equal(AC.undoStep('EVAL-A', u(true), { switches: { accountChecks: false }, archived: [{ name: 'EVAL-A' }] }).step, 'blocked');
  assert.match(AC.undoStep('EVAL-A', u(true), { switches: on, archived: [], accounts: [] }).why, /waits until NinjaTrader has EVAL-A connected this session/);
  assert.equal(AC.undoStep('EVAL-A', u(true), { switches: on, archived: [], accounts: [acct({ connection: 'disconnected' })] }).step, 'wait');
  assert.equal(AC.undoStep('EVAL-A', u(true), { switches: on, archived: [], accounts: [acct({ state: 'gone' })] }).step, 'wait');
  assert.equal(AC.undoStep('EVAL-A', u(true), { switches: on, archived: [], accounts: [acct()] }).step, 'tick');
  assert.equal(AC.undoStep('EVAL-A', u(true), { switches: on, archived: [], accounts: [acct({ trade: true })] }).step, 'done');
  assert.equal(AC.undoStep('EVAL-A', u(false), { switches: on, archived: [], accounts: [acct()] }).step, 'done', 'not ticked before: never ticked');
  assert.equal(AC.undoStep('EVAL-A', u(), { switches: on, archived: [], accounts: [acct()] }).step, 'done', 'no record: never ticked');
  assert.equal(AC.undoStep('EVAL-A', u(), { switches: on, archived: [{ name: 'EVAL-A' }], accounts: [] }).step, 'show', 'no record: still shown');
});

/* ---------------- the feed */
function memStore() { const m = new Map(); return { getItem: k => (m.has(k) ? m.get(k) : null), setItem: (k, v) => m.set(k, String(v)), m }; }
async function loadFeed(deskRows, storage) {
  const file = require.resolve('../live/accounts.js');
  const sent = [], socks = [], puts = [];
  class FakeSocket {
    constructor(url) { this.url = url; this.readyState = 1; socks.push(this); setTimeout(() => this.onopen && this.onopen(), 0); }
    send(t) { sent.push(JSON.parse(t)); }
    close() { this.readyState = 3; }
    deliver(m) { this.onmessage({ data: JSON.stringify(m) }); }
  }
  const saved = { window: global.window, document: global.document, WebSocket: global.WebSocket };
  delete require.cache[file];
  const core = require(file);
  global.window = { AccountsCore: core }; global.document = {}; global.WebSocket = FakeSocket;
  delete require.cache[file];
  require(file);
  const page = global.window.AccountsPage;
  Object.assign(global, saved);
  for (const k of Object.keys(saved)) if (saved[k] === undefined) delete global[k];
  const feed = page.createFeed({
    wsUrl: () => 'ws://localhost:8765/ws', pin: null, framed: false, changed: () => {}, note: () => {}, orderSend: () => { throw new Error('no order path'); }, storage: storage || null,
    fetch: (u, o) => {
      if (o && o.method === 'PUT') { puts.push({ u, body: JSON.parse(o.body) }); return Promise.resolve({ ok: true, json: () => Promise.resolve({}) }); }
      return Promise.resolve(u === '/session' ? { ok: true, text: () => Promise.resolve('{"token":"tok"}') }
        : u === '/diag' ? { ok: true, json: () => Promise.resolve({ desk: { deskUrl: 'http://localhost:8800' } }) }
        : /chart-accounts$/.test(u) ? { ok: true, json: () => Promise.resolve({ accounts: deskRows() }) }
        : { ok: false, status: 404, json: () => Promise.resolve({}) });
    },
  });
  return { feed, sent, socks, puts, FakeSocket, settle: () => new Promise(r => setTimeout(r, 5)) };
}
const ON = { accountChecks: true, orderTypes: false, strategies: false, merge: false, cancelFromList: false, copier: true, bot: false };
const TYPE = { id: 'sample-50k', firm: 'Sample', name: '50K' };
async function up(F) {
  F.feed.start(['v3']);
  await F.settle();
  const s = F.socks[0];
  s.deliver({ type: 'hello', version: '0.6.27', instruments: [], features: ['v3'] });
  s.deliver({ type: 'trading', enabled: true, accounts: [], maxQty: {}, switches: ON });
  return s;
}
const ORDER_TYPES = ['order', 'change', 'plan', 'cancel', 'flatten', 'merge', 'agentFlattenOff', 'agentStopAll'];

test('1.65.0: Blown then Undo: The Desk first, then Show once and the tick once (it was ticked); never a group, the copier or an order', async () => {
  let outcome = null;
  const store = memStore();
  const F = await loadFeed(() => [{ account: 'EVAL-A', accountType: TYPE, outcome }], store);
  const G = global.WebSocket; global.WebSocket = F.FakeSocket;
  try {
    const s = await up(F);
    const acct = x => Object.assign({ name: 'EVAL-A', sim: false, connection: 'connected', state: 'active', canHide: true, trade: true, positions: [] }, x);
    s.deliver({ type: 'groups', list: [{ id: 'g1', name: 'Lucid', members: ['EVAL-A'] }] });
    s.deliver({ type: 'copier', canRemove: true, armed: false, leader: null, followers: [] });
    s.deliver({ type: 'accounts', list: [acct()], archived: [], notListed: [] });
    await F.settle(); await F.settle();
    // the mark: the record is kept first (ticked, in Lucid), then the lifecycle takes it out of Lucid and hides it
    outcome = 'blown';
    assert.deepEqual(await F.feed.setOutcome('EVAL-A', 'blown'), { ok: true });
    const kept = JSON.parse(store.getItem(AC.PRIOR_KEY));
    assert.equal(kept['EVAL-A'].ticked, true); assert.deepEqual(kept['EVAL-A'].group, { id: 'g1', name: 'Lucid' }); assert.equal(kept['EVAL-A'].outcome, 'blown');
    await F.settle();
    assert.equal(F.sent.filter(m => m.type === 'accountGroup').length, 1, 'out of Lucid');
    s.deliver({ type: 'groups', list: [{ id: 'g1', name: 'Lucid', members: [] }] });
    await F.settle();
    assert.equal(F.sent.filter(m => m.type === 'accountArchive').length, 1, 'hidden');
    s.deliver({ type: 'accounts', list: [], archived: [{ name: 'EVAL-A', at: 1 }], notListed: [] });
    await F.settle();
    // Undo
    const n = F.sent.length;
    outcome = null;
    const r = await F.feed.undoOutcome('EVAL-A');
    assert.equal(r.ok, true); assert.equal(r.prior.ticked, true);
    assert.deepEqual(F.puts.filter(p => /\/outcome$/.test(p.u)).map(p => p.body), [{ outcome: 'blown' }, { outcome: null }], 'The Desk: the mark, then none');
    assert.equal(JSON.parse(store.getItem(AC.PRIOR_KEY))['EVAL-A'], undefined, 'the record goes with the Undo');
    await F.settle();
    const after = () => F.sent.slice(n);
    assert.deepEqual(after().map(m => m.type), ['accountUnarchive'], 'Show first, and only Show while it is hidden');
    s.deliver({ type: 'accounts', list: [], archived: [{ name: 'EVAL-A', at: 1 }], notListed: [] });   // not yet: never asked again
    await F.settle();
    assert.equal(after().filter(m => m.type === 'accountUnarchive').length, 1);
    s.deliver({ type: 'accounts', list: [acct({ trade: false })], archived: [], notListed: [] });   // shown, unchecked (as ChartBridge does)
    await F.settle();
    assert.deepEqual(after().map(m => m.type), ['accountUnarchive', 'accountTrade']);
    assert.deepEqual({ ...after()[1], cid: 'x' }, { type: 'accountTrade', cid: 'x', account: 'EVAL-A', on: true });
    s.deliver({ type: 'accounts', list: [acct({ trade: false })], archived: [], notListed: [] });   // the tick not seen yet: asked once only
    await F.settle();
    assert.equal(after().filter(m => m.type === 'accountTrade').length, 1);
    s.deliver({ type: 'accounts', list: [acct({ trade: true })], archived: [], notListed: [] });
    await F.settle();
    assert.equal(F.feed.S.undo.get('EVAL-A').step, 'done');
    assert.ok(!after().some(m => m.type === 'accountGroup' || /^copier/.test(m.type) || ORDER_TYPES.includes(m.type)), 'never a group, the copier or an order: ' + JSON.stringify(after()));
    assert.equal(F.feed.S.lifecycle.has('EVAL-A'), false, 'the lifecycle forgot it (no outcome)');
    assert.ok(F.feed.S.log.some(l => /EVAL-A: Undo Blown from this page; it was ticked before the mark/.test(l.text)));
    F.feed.undoClose('EVAL-A');
    assert.equal(F.feed.S.undo.has('EVAL-A'), false);
  } finally { global.WebSocket = G; F.feed.stop(); }
});

test('1.65.0: Undo with no record (marked on The Desk, another PC, or before 1.65.0): shown, never ticked; a refused Show is shown, never sent again', async () => {
  let outcome = 'blown';
  const F = await loadFeed(() => [{ account: 'EVAL-B', accountType: TYPE, outcome }], memStore());
  const G = global.WebSocket; global.WebSocket = F.FakeSocket;
  try {
    const s = await up(F);
    s.deliver({ type: 'groups', list: [] });
    s.deliver({ type: 'copier', canRemove: true, armed: false, leader: null, followers: [] });
    s.deliver({ type: 'accounts', list: [], archived: [{ name: 'EVAL-B', at: 1 }], notListed: [] });
    await F.settle(); await F.settle();
    assert.equal(F.feed.priorOf('EVAL-B'), null);
    outcome = null;
    const r = await F.feed.undoOutcome('EVAL-B');
    assert.equal(r.ok, true); assert.equal(r.prior, null);
    await F.settle();
    const shows = () => F.sent.filter(m => m.type === 'accountUnarchive');
    assert.equal(shows().length, 1);
    s.deliver({ type: 'reject', cid: shows()[0].cid, reason: 'made-up refusal' });
    for (let i = 0; i < 3; i++) { s.deliver({ type: 'accounts', list: [], archived: [{ name: 'EVAL-B', at: 1 }], notListed: [] }); await F.settle(); }
    assert.equal(shows().length, 1, 'never in a loop');
    assert.equal(F.feed.S.undo.get('EVAL-B').tried.get('show').state, 'refused');
    s.deliver({ type: 'accounts', list: [{ name: 'EVAL-B', state: 'active', connection: 'connected', trade: false, positions: [] }], archived: [], notListed: [] });
    await F.settle();
    assert.equal(F.sent.filter(m => m.type === 'accountTrade').length, 0, 'no record: it stays unticked');
    assert.equal(F.feed.S.undo.get('EVAL-B').step, 'done');
    assert.ok(F.feed.S.log.some(l => /no record of its tick from before the mark on this PC: it stays unticked/.test(l.text)));
    assert.deepEqual(await F.feed.undoOutcome('EVAL-B'), { ok: false, error: 'EVAL-B has no Blown or Promoted mark on The Desk now' });
  } finally { global.WebSocket = G; F.feed.stop(); }
});

test('1.65.0: an account not ticked before the mark is shown and stays unticked; marked again meanwhile, Undo stops', async () => {
  let outcome = null;
  const store = memStore();
  const F = await loadFeed(() => [{ account: 'EVAL-C', accountType: TYPE, outcome }], store);
  const G = global.WebSocket; global.WebSocket = F.FakeSocket;
  try {
    const s = await up(F);
    s.deliver({ type: 'groups', list: [] });
    s.deliver({ type: 'copier', canRemove: true, armed: false, leader: null, followers: [] });
    s.deliver({ type: 'accounts', list: [{ name: 'EVAL-C', state: 'active', connection: 'connected', trade: false, canHide: true, positions: [] }], archived: [], notListed: [] });
    await F.settle(); await F.settle();
    outcome = 'promoted';
    await F.feed.setOutcome('EVAL-C', 'promoted');
    assert.equal(F.feed.priorOf('EVAL-C').ticked, false);
    s.deliver({ type: 'accounts', list: [], archived: [{ name: 'EVAL-C', at: 1 }], notListed: [] });
    await F.settle();
    outcome = null;
    await F.feed.undoOutcome('EVAL-C');
    await F.settle();
    s.deliver({ type: 'accounts', list: [{ name: 'EVAL-C', state: 'active', connection: 'connected', trade: false, positions: [] }], archived: [], notListed: [] });
    await F.settle();
    assert.equal(F.sent.filter(m => m.type === 'accountTrade').length, 0);
    assert.equal(F.feed.S.undo.get('EVAL-C').step, 'done');
    // marked again: the Undo's line goes, and a fresh record is kept (the account as it stands now)
    outcome = 'blown';
    await F.feed.setOutcome('EVAL-C', 'blown');
    assert.equal(F.feed.S.undo.has('EVAL-C'), false);
    assert.equal(F.feed.priorOf('EVAL-C').outcome, 'blown');
  } finally { global.WebSocket = G; F.feed.stop(); }
});

test('1.65.0: once a window has seen a marked account hidden, a Show by hand is not hidden again in that page load', async () => {
  const F = await loadFeed(() => [{ account: 'EVAL-D', accountType: TYPE, outcome: 'blown' }], null);
  const G = global.WebSocket; global.WebSocket = F.FakeSocket;
  try {
    const s = await up(F);
    s.deliver({ type: 'groups', list: [] });
    s.deliver({ type: 'copier', canRemove: true, armed: false, leader: null, followers: [] });
    s.deliver({ type: 'accounts', list: [], archived: [{ name: 'EVAL-D', at: 1 }], notListed: [] });
    await F.settle(); await F.settle();
    assert.equal(F.feed.S.lifecycle.get('EVAL-D').step, 'done');
    s.deliver({ type: 'accounts', list: [{ name: 'EVAL-D', state: 'active', connection: 'connected', trade: false, canHide: true, positions: [] }], archived: [], notListed: [] });
    await F.settle();
    assert.equal(F.sent.filter(m => m.type === 'accountArchive').length, 0, 'never hidden again here');
    assert.equal(F.feed.S.lifecycle.get('EVAL-D').step, 'shown');
  } finally { global.WebSocket = G; F.feed.stop(); }
});

/* ---------------- review of 1.65.0: an Undo acts only in its own run; the record never goes stale; out of a group and the copier
   still follow a Show by hand; the question reads the record Undo uses; Hidden rows carry only the mark and Undo */
const NEVER_AGAIN = ['accountTrade', 'accountUnarchive'];
const live = x => Object.assign({ sim: false, connection: 'connected', state: 'active', canHide: true, trade: true, positions: [] }, x);
/* The Desk's own change (its Prop screen, or the next minute's read): the rows the next read gives and the row this window has now */
function deskSays(F, marks, name, outcome) { marks[name] = outcome; const row = F.feed.S.desk.get(name); if (row) row.outcome = outcome; }
async function deliverAll(F, s, list, archived) { s.deliver({ type: 'accounts', list, archived: archived || [], notListed: [] }); await F.settle(); await F.settle(); }

test('review 1 (A): an Undo that found the account ticked and not hidden is finished: an untick, a Hide or a Gone and back by hand later are never undone by the page', async () => {
  const marks = { 'EVAL-A': null };
  const F = await loadFeed(() => Object.keys(marks).map(n => ({ account: n, accountType: TYPE, outcome: marks[n] })), memStore());
  const G = global.WebSocket; global.WebSocket = F.FakeSocket;
  try {
    const s = await up(F);
    s.deliver({ type: 'groups', list: [] });
    s.deliver({ type: 'copier', canRemove: true, armed: false, leader: null, followers: [] });
    await deliverAll(F, s, [live({ name: 'EVAL-A' })]);
    marks['EVAL-A'] = 'blown';
    assert.deepEqual(await F.feed.setOutcome('EVAL-A', 'blown'), { ok: true });
    await F.settle();
    marks['EVAL-A'] = null;   // Undo before ChartBridge hid it: still ticked, still listed
    assert.equal((await F.feed.undoOutcome('EVAL-A')).ok, true);
    await F.settle(); await F.settle();
    const n = F.sent.length, after = () => F.sent.slice(n).filter(m => NEVER_AGAIN.includes(m.type));
    assert.equal(F.feed.S.undo.get('EVAL-A').step, 'done');
    assert.equal(F.feed.S.undo.get('EVAL-A').final, true);
    await deliverAll(F, s, [live({ name: 'EVAL-A', trade: false })]);   // Anthony unticks it by hand
    assert.deepEqual(after(), [], 'an untick by hand is never undone: ' + JSON.stringify(after()));
    await deliverAll(F, s, [], [{ name: 'EVAL-A', at: 2 }]);   // Anthony hides it by hand
    assert.deepEqual(after(), [], 'a Hide by hand is never undone');
    await deliverAll(F, s, [live({ name: 'EVAL-A', trade: false, state: 'gone' })]);   // gone, then back, unticked
    await deliverAll(F, s, [live({ name: 'EVAL-A', trade: false })]);
    assert.deepEqual(after(), [], 'Gone and back: never ticked by the finished Undo');
  } finally { global.WebSocket = G; F.feed.stop(); }
});

test('review 1 (B): a finished Undo never acts on a later mark and its Undo on The Desk', async () => {
  const marks = { 'EVAL-B': null };
  const F = await loadFeed(() => Object.keys(marks).map(n => ({ account: n, accountType: TYPE, outcome: marks[n] })), memStore());
  const G = global.WebSocket; global.WebSocket = F.FakeSocket;
  try {
    const s = await up(F);
    s.deliver({ type: 'groups', list: [] });
    s.deliver({ type: 'copier', canRemove: true, armed: false, leader: null, followers: [] });
    await deliverAll(F, s, [live({ name: 'EVAL-B' })]);
    marks['EVAL-B'] = 'blown';
    await F.feed.setOutcome('EVAL-B', 'blown');
    await F.settle();
    marks['EVAL-B'] = null;
    await F.feed.undoOutcome('EVAL-B');
    await F.settle(); await F.settle();
    assert.equal(F.feed.S.undo.get('EVAL-B').step, 'done', 'found ticked and listed: done, nothing sent');
    const n = F.sent.length, after = () => F.sent.slice(n).filter(m => NEVER_AGAIN.includes(m.type));
    // marked again on The Desk (not from this page): the lifecycle hides it
    deskSays(F, marks, 'EVAL-B', 'blown');
    await deliverAll(F, s, [live({ name: 'EVAL-B' })]);
    assert.ok(F.sent.slice(n).some(m => m.type === 'accountArchive'), 'the lifecycle hides it');
    await deliverAll(F, s, [], [{ name: 'EVAL-B', at: 3 }]);
    // Anthony takes that mark away on The Desk: the page sends nothing he did not confirm
    deskSays(F, marks, 'EVAL-B', null);
    await deliverAll(F, s, [], [{ name: 'EVAL-B', at: 3 }]);
    await deliverAll(F, s, [live({ name: 'EVAL-B', trade: false })]);
    assert.deepEqual(after(), [], 'no Show and no tick with no confirm: ' + JSON.stringify(after()));
  } finally { global.WebSocket = G; F.feed.stop(); }
});

test('review 2 (C): an Undo on The Desk drops this browser\'s record, so a later mark\'s Undo never ticks by an old record', async () => {
  const marks = { 'EVAL-C': null };
  const store = memStore();
  const F = await loadFeed(() => Object.keys(marks).map(n => ({ account: n, accountType: TYPE, outcome: marks[n] })), store);
  const G = global.WebSocket; global.WebSocket = F.FakeSocket;
  try {
    const s = await up(F);
    s.deliver({ type: 'groups', list: [] });
    s.deliver({ type: 'copier', canRemove: true, armed: false, leader: null, followers: [] });
    await deliverAll(F, s, [live({ name: 'EVAL-C' })]);
    marks['EVAL-C'] = 'blown';
    await F.feed.setOutcome('EVAL-C', 'blown');   // the record: ticked
    await F.settle();
    assert.equal(JSON.parse(store.getItem(AC.PRIOR_KEY))['EVAL-C'].ticked, true);
    await deliverAll(F, s, [], [{ name: 'EVAL-C', at: 1 }]);
    deskSays(F, marks, 'EVAL-C', null);   // Anthony undoes it on The Desk
    await deliverAll(F, s, [], [{ name: 'EVAL-C', at: 1 }]);
    assert.equal(JSON.parse(store.getItem(AC.PRIOR_KEY))['EVAL-C'], undefined, 'the record goes with The Desk\'s Undo');
    assert.equal(F.feed.priorOf('EVAL-C'), null);
    await deliverAll(F, s, [live({ name: 'EVAL-C', trade: false })]);   // shown by hand, left unticked on purpose
    deskSays(F, marks, 'EVAL-C', 'blown');   // marked again on The Desk
    await deliverAll(F, s, [live({ name: 'EVAL-C', trade: false })]);
    await deliverAll(F, s, [], [{ name: 'EVAL-C', at: 2 }]);
    marks['EVAL-C'] = null;
    const r = await F.feed.undoOutcome('EVAL-C');
    assert.equal(r.ok, true); assert.equal(r.prior, null, 'no record: it stays unticked');
    await F.settle();
    await deliverAll(F, s, [live({ name: 'EVAL-C', trade: false })]);
    assert.equal(F.sent.filter(m => m.type === 'accountTrade').length, 0, 'never ticked by the old record');
    assert.equal(F.feed.S.undo.get('EVAL-C').step, 'done');
  } finally { global.WebSocket = G; F.feed.stop(); }
});

test('review 2: two windows on one browser: each reads the records again before it writes, so neither loses the other\'s', async () => {
  const marks = { 'EVAL-X': null, 'EVAL-Y': null };
  const store = memStore();
  const rows = () => Object.keys(marks).map(n => ({ account: n, accountType: TYPE, outcome: marks[n] }));
  const A = await loadFeed(rows, store), B = await loadFeed(rows, store);
  const G = global.WebSocket;
  try {
    const go = async W => {
      global.WebSocket = W.FakeSocket;
      const s = await up(W);
      s.deliver({ type: 'groups', list: [] });
      s.deliver({ type: 'copier', canRemove: true, armed: false, leader: null, followers: [] });
      await deliverAll(W, s, [live({ name: 'EVAL-X' }), live({ name: 'EVAL-Y', trade: false })]);
      return s;
    };
    await go(A); await go(B);   // both windows read the (empty) records at start
    marks['EVAL-X'] = 'blown';
    assert.deepEqual(await A.feed.setOutcome('EVAL-X', 'blown'), { ok: true });
    marks['EVAL-Y'] = 'promoted';
    assert.deepEqual(await B.feed.setOutcome('EVAL-Y', 'promoted'), { ok: true });
    await B.settle(); await B.settle();
    const kept = JSON.parse(store.getItem(AC.PRIOR_KEY));
    assert.equal(kept['EVAL-X'] && kept['EVAL-X'].ticked, true, 'window B kept window A\'s record');
    assert.equal(kept['EVAL-Y'] && kept['EVAL-Y'].ticked, false);
    marks['EVAL-X'] = null;
    const r = await B.feed.undoOutcome('EVAL-X');   // Undo in window B of window A's mark
    assert.equal(r.ok, true); assert.equal(r.prior && r.prior.ticked, true, 'window B reads window A\'s record');
    assert.equal(JSON.parse(store.getItem(AC.PRIOR_KEY))['EVAL-X'], undefined);
    assert.equal(JSON.parse(store.getItem(AC.PRIOR_KEY))['EVAL-Y'].outcome, 'promoted', 'the other record stays');
  } finally { global.WebSocket = G; A.feed.stop(); B.feed.stop(); }
});

test('review 3 (D): a marked account shown by hand is never hidden again, but out of its group and the copier still follow', async () => {
  const F = await loadFeed(() => [{ account: 'EVAL-D', accountType: TYPE, outcome: 'blown' }], null);
  const G = global.WebSocket; global.WebSocket = F.FakeSocket;
  try {
    const s = await up(F);
    s.deliver({ type: 'groups', list: [] });
    s.deliver({ type: 'copier', canRemove: true, armed: false, leader: null, followers: [] });
    await deliverAll(F, s, [], [{ name: 'EVAL-D', at: 1 }]);
    assert.equal(F.feed.S.lifecycle.get('EVAL-D').step, 'done');
    await deliverAll(F, s, [live({ name: 'EVAL-D', trade: false })]);   // shown by hand
    assert.equal(F.feed.S.lifecycle.get('EVAL-D').step, 'shown');
    s.deliver({ type: 'groups', list: [{ id: 'g2', name: 'Apex', members: ['EVAL-D'] }] });   // put in a group by hand, still marked
    await deliverAll(F, s, [live({ name: 'EVAL-D', trade: false, group: 'g2' })]);
    assert.deepEqual(F.sent.filter(m => m.type === 'accountGroup').map(m => ({ account: m.account, group: m.group })), [{ account: 'EVAL-D', group: null }], 'it leaves the group');
    s.deliver({ type: 'groups', list: [{ id: 'g2', name: 'Apex', members: [] }] });
    s.deliver({ type: 'copier', canRemove: true, armed: false, leader: null, followers: [{ account: 'EVAL-D', on: true, qty: 1, size: 'micro', lossLimit: null }] });   // made a follower by hand
    await deliverAll(F, s, [live({ name: 'EVAL-D', trade: false })]);
    assert.ok(F.sent.some(m => m.type === 'copierFollower' && m.account === 'EVAL-D' && m.on === false), 'its follower turned off');
    s.deliver({ type: 'copier', canRemove: true, armed: false, leader: null, followers: [{ account: 'EVAL-D', on: false, qty: 1, size: 'micro', lossLimit: null }] });
    await deliverAll(F, s, [live({ name: 'EVAL-D', trade: false })]);
    assert.ok(F.sent.some(m => m.type === 'copierFollowerRemove' && m.account === 'EVAL-D'), 'its follower removed');
    s.deliver({ type: 'copier', canRemove: true, armed: false, leader: null, followers: [] });
    await deliverAll(F, s, [live({ name: 'EVAL-D', trade: false })]);
    assert.equal(F.sent.filter(m => m.type === 'accountArchive').length, 0, 'never hidden again');
    assert.equal(F.feed.S.lifecycle.get('EVAL-D').step, 'shown');
  } finally { global.WebSocket = G; F.feed.stop(); }
});

test('review 4: the question reads the record Undo will use: a record of another mark is not promised', async () => {
  const marks = { 'EVAL-E': null };
  const F = await loadFeed(() => Object.keys(marks).map(n => ({ account: n, accountType: TYPE, outcome: marks[n] })), memStore());
  const G = global.WebSocket; global.WebSocket = F.FakeSocket;
  try {
    const s = await up(F);
    s.deliver({ type: 'groups', list: [] });
    s.deliver({ type: 'copier', canRemove: true, armed: false, leader: null, followers: [] });
    await deliverAll(F, s, [live({ name: 'EVAL-E' })]);
    marks['EVAL-E'] = 'promoted';
    await F.feed.setOutcome('EVAL-E', 'promoted');   // the record: ticked, for Promoted
    assert.equal(F.feed.priorOf('EVAL-E').ticked, true);
    deskSays(F, marks, 'EVAL-E', 'blown');   // The Desk changes it to Blown itself
    assert.equal(F.feed.priorOf('EVAL-E'), null, 'the Promoted record is not the Blown mark\'s');
    assert.match(AC.undoWords('EVAL-E', 'blown', F.feed.priorOf('EVAL-E')), /it stays unticked: this PC kept no record/);
    marks['EVAL-E'] = null;
    assert.equal((await F.feed.undoOutcome('EVAL-E')).prior, null, 'and Undo agrees');
  } finally { global.WebSocket = G; F.feed.stop(); }
});

test('review 5: a Hidden row carries the mark and Undo only, never Blown or Promoted (their question is not shown there)', () => {
  const js = read('live/accounts.js');
  assert.match(js, /const outcomeCell = \(name, markOnly\) => \{/);
  const cell = js.slice(js.indexOf('const outcomeCell = (name, markOnly)'), js.indexOf('const askOutcome = name'));
  assert.ok(cell.indexOf("if (markOnly) return '';") > cell.indexOf('if (d.outcome) return') && cell.indexOf("if (markOnly) return '';") < cell.indexOf('AC.OUTCOMES.map('), 'after the mark and Undo, before Blown and Promoted');
  assert.match(js, /S\.archived\.map\(a => row\('a\|' \+ a\.name, [^\n]*\$\{outcomeCell\(a\.name, true\)\}/, 'the Hidden rows ask for the mark only');
  assert.ok(!/S\.archived\.map\(a => row\('a\|' \+ a\.name, [^\n]*\$\{outcomeCell\(a\.name\)\}/.test(js));
});

/* ---------------- the panel's source: the Hidden section and Undo's controls */
test('1.65.0: the Hidden section is one line, Hidden (N), closed unless opened on this PC; Undo asks in the page; no browser dialog', () => {
  const js = read('live/accounts.js'), css = read('live/accounts.css');
  assert.match(js, /undoAsk: '', undoPending: new Set\(\), hiddenOpen: false \}/, 'closed by default');
  assert.match(js, /P\.hiddenOpen = o\.hidden === true;/, 'opened only when this PC remembered it open');
  assert.match(js, /const saveOpen = \(\) => swrite\(OPEN_KEY, \{ sim: P\.simOpen, all: P\.allOpen, hidden: P\.hiddenOpen \}\);/);
  assert.match(js, /else if \(a === 'hidden-toggle'\) \{ P\.hiddenOpen = !P\.hiddenOpen; saveOpen\(\); render\(\); \}/);
  assert.match(js, /ci\('Hidden \(' \+ S\.archived\.length \+ '\)', 'apg-stitle'/);
  assert.match(js, /\(P\.hiddenOpen \? S\.archived\.map\(a => row\('a\|' \+ a\.name/);
  assert.ok(!js.includes('<h3 class="apg-h">Hidden</h3>'), 'no always-open Hidden list');
  for (const k of ['data-act="outcome-undo"', 'data-act="undo-yes"', 'data-act="undo-no"', 'data-act="undo-close"', 'data-act="undo-join"']) assert.ok(js.includes(k), k);
  assert.ok(!/\b(alert|confirm|prompt)\(/.test(js.replace(/confirm: true/g, '')), 'no browser dialogs');
  assert.match(css, /\.apg-arch-g \.gr-row\.apg-ask, \.apg-arch-g \.gr-row\.apg-secrow \{ grid-template-columns: minmax\(0, 1fr\); \}/);
  for (const f of ['live/accounts.js', 'live/accounts.css', 'test/accounts-undo.test.js']) assert.ok(!/[\u2013\u2014]/.test(read(f)), f + ': no en or em dashes');
});
