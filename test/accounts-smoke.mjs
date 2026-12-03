// Smoke for the Account page and the Quote board's quote-only markets (chart 1.16.0, live/accounts.js; Anthony's spec,
// chart page section 1, items 14, 15 and 20) against the fake bridge's protocol v3 (test/fake-bridge.mjs --v3). Sample data
// and made-up accounts only (Sim101, EVAL-A, EVAL-B, FUNDED-C, SIM-F1, SIM-F2); The Desk's GET /api/chart-accounts is
// answered by the test (a made-up firm's limits and commission).
//
//   1. every switch on: the Accounts tab with the checkmarks (one checked from the page), EVAL-B Gone after the grace and
//      hidden through the in-page confirm (Keep first), shown again from the Hidden list and hidden again; Hide on an active
//      account once flat (FUNDED-C) and Show (ChartBridge 0.5.1); no Hide on the bot's account or a follower, FUNDED-C amber from The Desk's trailing drawdown and the chart's
//      warning on it, Positions, Working orders with Cancel, Today's trades (gross and net), the Copier tab (Re-arm, a
//      follower's quantity), the Log; the Quote board's rows NQ, ES, then YM to ZB with ZN and ZB in 32nds
//   2. every off line written (--v3-off=...; the switches are on by default since 2026-10-07): no checkbox, no Hide or Show, no Cancel, no Copier tab, no box or list at all on the page
//   3. ChartBridge 0.3.8 (no v3): the page says what it needs, opens no connection of its own; the Quote board NQ and ES only
//   6. 1.40.0: Blown in the drawer (an in-page confirm, The Desk's PUT, out of its group, hidden), a refused step shown, and the
//      accounts NinjaTrader does not list (Not in NinjaTrader now: Remove from group, the follower off and removed)
//   1.65.0: Hidden is one line, Hidden (N), closed until opened (remembered on this PC); Undo Blown from the Hidden list (asked in
//      the page, The Desk's PUT with no outcome, Show and the tick as before the mark, Put back in its group offered, never sent)
// Screenshots in test/out/accounts-*.png.
import { chromium } from 'playwright';
import { spawn } from 'node:child_process';
import { fileURLToPath } from 'node:url';
import path from 'node:path';
import fs from 'node:fs';
import { TEST_PIN, enterPin } from './smoke-pin.mjs';

const root = path.resolve(path.dirname(fileURLToPath(import.meta.url)), '..');
const out = path.join(root, 'test', 'out');
fs.mkdirSync(out, { recursive: true });
const PORT = +(process.env.ACCOUNTS_SMOKE_PORT || 8961), OFF_PORT = PORT + 1, OLD_PORT = PORT + 2;
const errors = [];
let checks = 0;
const fail = m => { errors.push(m); console.error('  FAIL ' + m); };
const check = (ok, m) => { checks++; if (!ok) fail(m); else console.log('  ok   ' + m); };
const wait = ms => new Promise(r => setTimeout(r, ms));
async function until(fn, what, ms) {
  const end = Date.now() + (ms || 10000);
  for (;;) { let v = null; try { v = await fn(); } catch (e) { v = null; } if (v) return v; if (Date.now() > end) { fail('timed out: ' + what); return null; } await wait(100); }
}
const bridges = [];
async function startBridge(port, flags) {
  const child = spawn(process.execPath, [path.join(root, 'test', 'fake-bridge.mjs'), String(port)].concat(flags), { stdio: ['ignore', 'pipe', 'inherit'] });
  bridges.push(child);
  await new Promise(r => child.stdout.once('data', r));
}
const control = async (port, what, q) => (await fetch(`http://127.0.0.1:${port}/test/${what}?` + new URLSearchParams(q || {}), { method: 'POST' })).json();
const v3 = port => control(port, 'v3');

const LAYOUT = [
  { id: 'c1', type: 'chart', root: 'MNQ', tf: 'm1', x: 0, y: 0, w: 4, h: 3 },
  { id: 'tk', type: 'ticket', x: 4, y: 0, w: 2, h: 3 },
  { id: 'qb', type: 'quotes', x: 0, y: 3, w: 3, h: 3 },
  { id: 'ap', type: 'accounts', x: 6, y: 0, w: 6, h: 6 },
  { id: 'ma', type: 'multi', x: 3, y: 3, w: 3, h: 3 },   // 1.37.0: the copier is the Multi-Account panel's Copier tab
];
function seed([layouts]) {
  try { if (!localStorage.getItem('live-workspace-v1')) localStorage.setItem('live-workspace-v1', JSON.stringify({ v: 1, layouts })); } catch (e) { /* blocked */ }
}
/* The Desk (made-up numbers): FUNDED-C's trailing drawdown 15,000, so ChartBridge's room 2,500 is 83 percent used: amber;
   Sim101's commission for the net column */
const DESK = { accounts: [
  { account: 'FUNDED-C', firm: 'Firm A', archived: false, daily_loss_limit: null, trailing_drawdown: 15000, account_size: 50000, source: {} },
  { account: 'EVAL-A', firm: 'Firm A', archived: false, daily_loss_limit: 100000, trailing_drawdown: null, account_size: 50000, source: {} },
  { account: 'Sim101', firm: null, archived: false, daily_loss_limit: null, trailing_drawdown: null, account_size: null, source: {}, commission: { MNQ: 0.5, NQ: 2 } },
] };
/* 1.35.0: The Desk's floors (made-up numbers, sample data): EVAL-A's, one ChartBridge does not list, and The Desk's own skip */
const FLOORS = { accounts: [
  { account: 'EVAL-A', prop: 'Sample 50K', floor: 49600, basis: 'net', source: 'the firm dashboard on 2026-10-13, then 2 tracked round trips (sample)', note: null },
  { account: 'NOPE-X', prop: 'NOPE-X', floor: 48000, source: 'sample' }],
  skipped: [{ account: null, prop: 'Sample 150K', why: 'not linked to a fills account on The Desk\'s Prop screen' }] };
async function openWs(ctx, port, layout) {
  const page = await ctx.newPage();
  page.on('pageerror', e => fail('page error: ' + e.message));
  await page.route('http://localhost:8800/api/chart-accounts', r => r.fulfill({ status: 200, contentType: 'application/json', headers: { 'Access-Control-Allow-Origin': 'http://localhost:' + port }, body: JSON.stringify(DESK) }));
  await page.route('http://localhost:8800/api/chart-floors', r => r.fulfill({ status: 200, contentType: 'application/json', headers: { 'Access-Control-Allow-Origin': 'http://localhost:' + port }, body: JSON.stringify(FLOORS) }));
  await page.goto(`http://localhost:${port}/live/?layout=${layout}`);
  await page.waitForSelector('.cb-pin-key', { timeout: 15000 });
  await enterPin(page, TEST_PIN);
  await page.waitForFunction(() => document.getElementById('wsConn').classList.contains('live'), null, { timeout: 40000 });
  return page;
}
const AP = '.ws-panel[data-id="ap"]';
const MAC = '.ws-panel[data-id="ma"] .ma-cop';   // 1.37.0: the copier, on the Multi-Account panel
const tab = async (page, id) => { await page.click(`${AP} .ac-tab[data-tab="${id}"]`); await wait(150); };
const rows = (page, sel) => page.$$eval(`${AP} ${sel} .gr-row:not(.gr-h)`, els => els.map(e => ({ k: e.dataset.k, text: e.textContent, cls: e.className })));
const quoteRows = page => page.$$eval('.ws-panel[data-id="qb"] [data-root]', els => els.map(e => ({ root: e.dataset.root, cls: e.className, last: e.querySelector('[data-q="last"]').textContent, chg: e.querySelector('[data-q="chg"]').textContent })));
/* 1.26.0: the Group dropdown and My floor and My daily have no config switch (ChartBridge 0.5.8 has none for groups): not counted here */
const controlsOnPage = page => page.$$eval(`${AP} .ac-list input:not([data-act^="my-"]):not([data-act="label"]), ${AP} .ac-list select:not(.apg-grp), ${AP} .ac-list button[data-act="archive"], ${AP} .ac-list button[data-act="unarchive"], ${AP} .ac-list button[data-act="cancel"], ${AP} .ac-list button[data-act="rearm"], ${AP} .ac-list button[data-act="mode"]`, els => els.length);

const browser = await chromium.launch(process.env.CHROMIUM_PATH ? { executablePath: process.env.CHROMIUM_PATH } : {});
try {
  await startBridge(PORT, ['--v3', '--trading', '--test-controls', '--data-037', '--gone-grace-ms=1500', '--max-qty=MNQ:9,NQ:4', '--test-pin=' + TEST_PIN]);
  /* ================================================================ 1. every switch on */
  console.log('every v3 switch on');
  const ctx = await browser.newContext({ viewport: { width: 1600, height: 900 } }).then(async c => { await c.addInitScript(() => { try { if (!localStorage.getItem('live-acc-open-v1')) localStorage.setItem('live-acc-open-v1', JSON.stringify({ sim: true, all: true })); } catch (e) { /* none */ } }); return c; });
  await ctx.addInitScript(seed, [{ Acc: { panels: LAYOUT } }]);
  const page = await openWs(ctx, PORT, 'Acc');
  const feed = await until(() => page.evaluate(() => { const f = window.workspace.accountFeed(); return f && f.enabled && f.switches.copier ? f : null; }), 'the Account page signed in with the switches', 20000);
  check(feed && feed.v3 && Object.values(feed.switches).every(Boolean), 'the Account page\'s own connection: v3, signed in, every switch named on');
  // Accounts tab
  await until(async () => (await rows(page, '.apg-acc-g')).length >= 5, 'the Accounts tab rows');
  const acc = await rows(page, '.apg-acc-g');
  check(['EVAL-A', 'FUNDED-C', 'SIM-F1', 'SIM-F2', 'Sim101'].every(n => acc.some(r => r.k === n)), 'Accounts: a row per watched account (' + acc.map(r => r.k).join(', ') + ')');
  const checked = await page.$$eval(`${AP} input[data-act="trade"]`, els => Object.fromEntries(els.map(e => [e.dataset.id, e.checked])));
  check(checked['EVAL-A'] === true && checked.Sim101 === true && checked['FUNDED-C'] === false, 'checkmarks: tradeAccounts pre-checked (EVAL-A, Sim101), FUNDED-C not (' + JSON.stringify(checked) + ')');
  await page.click(`${AP} input[data-act="trade"][data-id="FUNDED-C"]`);
  await until(async () => (await v3(PORT)).accounts.list.find(a => a.name === 'FUNDED-C').trade === true, 'FUNDED-C checked through ChartBridge');
  await until(() => page.$eval(`${AP} input[data-act="trade"][data-id="FUNDED-C"]`, e => e.checked), 'the checkmark shows what ChartBridge says');
  check(true, 'a checkmark set from the page: accountTrade, then shown as ChartBridge says');
  // the limit warning: The Desk's trailing drawdown 15,000 and ChartBridge's room 2,500: 83 percent used
  await until(async () => (await rows(page, '.apg-acc-g')).find(r => r.k === 'FUNDED-C' && /apg-amber/.test(r.cls)), 'FUNDED-C amber');
  const fc = (await rows(page, '.apg-acc-g')).find(r => r.k === 'FUNDED-C');
  const fcTip = await page.$eval(`${AP} .gr-row[data-k="FUNDED-C"] .apg-rtext [title]`, e => e.title).catch(() => '');
  check(fc && /DD \$2,500/.test(fc.text) && /AMBER: 83% of the room used/.test(fcTip), 'FUNDED-C amber at 83 percent of the room used, the percent in the hover (1.40.0: the cell shows the rooms only): ' + (fc && fc.text));
  // the chart's warning, on the ticket's account
  await until(() => page.evaluate(() => window.workspace.ticket().held), 'the ticket held');
  await until(() => page.$eval('.ws-panel[data-id="tk"] [data-tk-id="oAcct"]', s => [...s.options].some(o => o.value === 'FUNDED-C')), 'FUNDED-C in the ticket\'s accounts');
  await page.selectOption('.ws-panel[data-id="tk"] [data-tk-id="oAcct"]', 'FUNDED-C');
  await until(async () => (await page.evaluate(() => window.workspace.ticket().account)) === 'FUNDED-C', 'the ticket on FUNDED-C');
  const badge = await until(() => page.$$eval('.ws-limit', els => { const t = els.map(e => e.className + '|' + e.textContent); return t.length && t.every(x => /amber\|Limit 83%/.test(x)) ? t : null; }), 'every chart warns of FUNDED-C\'s limit');
  check(!!badge, 'the charts trading FUNDED-C show its limit warning (' + JSON.stringify(badge) + ')');
  await page.screenshot({ path: path.join(out, 'accounts-1-accounts.png') });
  await page.selectOption('.ws-panel[data-id="tk"] [data-tk-id="oAcct"]', 'Sim101');
  await until(() => page.$$eval('.ws-limit', els => els.every(e => !e.textContent)), 'the warning goes with an account not near its limit');
  // Gone and Hide (the in-page confirm), then Show (ChartBridge 0.5.1)
  await until(() => page.$(`${AP} .apg-gone-g [data-k="g|EVAL-B"]`), 'EVAL-B in the Gone list after the grace', 8000);
  check(!(await rows(page, '.apg-acc-g')).some(r => r.k === 'EVAL-B'), 'a Gone account leaves the active rows');
  const hideButtons = await page.$$eval(`${AP} .apg-acc-g button[data-act="archive"]`, els => els.map(e => e.dataset.id).sort());
  const canHide = (await v3(PORT)).accounts.list.filter(a => a.state === 'active' && a.canHide).map(a => a.name).sort();
  check(hideButtons.join() === canHide.join() && !hideButtons.includes('Sim101') && !hideButtons.includes('EVAL-A') && !hideButtons.includes('SIM-F1'), 'Hide shows only on an active account ChartBridge says may be hidden: not the bot\'s Sim101, a copier follower or one with a position or working order (' + (hideButtons.join(', ') || 'none') + ')');
  await page.click(`${AP} button[data-act="archive"][data-id="EVAL-B"]`);
  const ask = await page.$eval(`${AP} .apg-confirm`, e => e.textContent).catch(() => '');
  check(/Hide EVAL-B\? It leaves every list until you Show it; its history stays\./.test(ask), 'Hide asks in the page first (' + ask + ')');
  check((await page.$('dialog[open]')) === null, 'no browser dialog for it');
  await page.click(`${AP} button[data-act="archive-no"]`);
  check((await v3(PORT)).accounts.archived.length === 0 && (await page.$(`${AP} .apg-confirm`)) === null, 'Keep: nothing sent, the question goes');
  await page.click(`${AP} button[data-act="archive"][data-id="EVAL-B"]`);
  await page.click(`${AP} button[data-act="archive-yes"]`);
  await until(async () => (await v3(PORT)).accounts.archived.some(a => a.name === 'EVAL-B'), 'EVAL-B archived through ChartBridge');
  /* 1.65.0 (Anthony 2026-12-03): Hidden is one line, Hidden (N), closed until opened; opened, the list as before, remembered on this PC */
  const hidLine = await until(() => page.$eval(`${AP} .apg-arch-g [data-k="hid-head"]`, e => e.textContent).catch(() => null), 'the Hidden line');
  check(/^Hidden \(1\)\s*Open$/.test(hidLine || '') && !(await page.$(`${AP} .apg-arch-g [data-k="a|EVAL-B"]`)) && !(await page.$(`${AP} .apg-h`)),
    '1.65.0: Hidden closed by default: the one line "Hidden (1)" with Open, no account rows under it: ' + JSON.stringify(hidLine));
  await page.locator(AP).screenshot({ path: path.join(out, 'accounts-1c-hidden-closed.png') });
  await page.click(`${AP} button[data-act="hidden-toggle"]`);
  check(await page.evaluate(() => JSON.parse(localStorage.getItem('live-acc-open-v1') || '{}').hidden === true), '1.65.0: the Hidden section open is remembered on this PC (live-acc-open-v1 hidden)');
  await until(async () => (await page.$(`${AP} .apg-arch-g [data-k="a|EVAL-B"] button[data-act="unarchive"]`)) && !(await page.$(`${AP} [data-k="g|EVAL-B"]`)), 'EVAL-B out of every list, under Hidden with a Show button');
  check(true, 'Hide after the confirm: accountArchive with confirm true; EVAL-B leaves the lists');
  await page.screenshot({ path: path.join(out, 'accounts-1b-hidden.png') });
  await page.locator(AP).screenshot({ path: path.join(out, 'accounts-1d-hidden-open.png') });
  await page.click(`${AP} button[data-act="unarchive"][data-id="EVAL-B"]`);
  await until(async () => { const a = (await v3(PORT)).accounts; return !a.archived.length && a.list.some(x => x.name === 'EVAL-B' && x.trade === false); }, 'Show: EVAL-B back through ChartBridge, unchecked');
  await until(async () => !(await page.$(`${AP} .apg-arch-g`)) && (await page.$(`${AP} [data-k="g|EVAL-B"], ${AP} .apg-acc-g [data-k="EVAL-B"]`)), 'Show: EVAL-B listed again, the Hidden list gone');
  check(true, 'Show: accountUnarchive; EVAL-B back in the list, unchecked');
  await until(() => page.$(`${AP} .apg-gone-g button[data-act="archive"][data-id="EVAL-B"]`), 'EVAL-B Gone again (still disconnected)', 8000);
  await page.click(`${AP} button[data-act="archive"][data-id="EVAL-B"]`);
  await page.click(`${AP} button[data-act="archive-yes"]`);
  await until(async () => (await v3(PORT)).accounts.archived.some(a => a.name === 'EVAL-B'), 'EVAL-B hidden again');
  // Positions
  await tab(page, 'pos');
  const pos = await rows(page, '.apg-pos-g');
  check(pos.some(r => r.k === 'EVAL-A|MNQ' && /\+2/.test(r.text)), 'Positions: EVAL-A long 2 MNQ (' + pos.map(r => r.text).join(' / ') + ')');
  // Working orders, Cancel (cancelFromList on)
  await tab(page, 'ord');
  const ord = await rows(page, '.apg-ord-g');
  check(ord.some(r => /FUNDED-C/.test(r.text) && /Buy limit/.test(r.text)) && ord.some(r => /EVAL-A/.test(r.text) && /Sell limit/.test(r.text)), 'Working orders: every account\'s (' + ord.map(r => r.text).join(' / ') + ')');
  const fcOrder = ord.find(r => /FUNDED-C/.test(r.text));
  check(await page.$(`${AP} button[data-act="cancel"]`) !== null, 'Cancel shows with cancelFromList on');
  await page.click(`${AP} button[data-act="cancel"][data-id="${fcOrder.k}"]`);
  await until(async () => !(await rows(page, '.apg-ord-g')).some(r => r.k === fcOrder.k), 'the FUNDED-C order cancelled from the list');
  check(true, 'Cancel from the Working orders tab: cancel with from "list"');
  await tab(page, 'acc');
  // Hide on an active, connected account now flat (its order cancelled), then Show; checked again after
  await page.click(`${AP} .apg-acc-g button[data-act="archive"][data-id="FUNDED-C"]`);
  const ask2 = await page.$eval(`${AP} .apg-acc-g .apg-confirm`, e => e.textContent).catch(() => '');
  check(/Hide FUNDED-C\? It leaves every list until you Show it/.test(ask2), 'Hide on an active row asks in the page first (' + ask2 + ')');
  await page.click(`${AP} .apg-acc-g button[data-act="archive-yes"]`);
  await until(async () => (await v3(PORT)).accounts.archived.some(a => a.name === 'FUNDED-C') && !(await rows(page, '.apg-acc-g')).some(r => r.k === 'FUNDED-C'), 'FUNDED-C hidden: out of the active rows');
  await page.click(`${AP} button[data-act="unarchive"][data-id="FUNDED-C"]`);
  await until(async () => (await rows(page, '.apg-acc-g')).some(r => r.k === 'FUNDED-C') && !(await page.$(`${AP} [data-k="a|FUNDED-C"]`)), 'FUNDED-C shown: back in the active rows');
  check(!(await page.$eval(`${AP} input[data-act="trade"][data-id="FUNDED-C"]`, e => e.checked)), 'Show brings FUNDED-C back unchecked');
  await page.click(`${AP} input[data-act="trade"][data-id="FUNDED-C"]`);
  await until(async () => (await v3(PORT)).accounts.list.find(a => a.name === 'FUNDED-C').trade === true, 'FUNDED-C checked again');
  // Today's trades: a Sim101 round trip in NinjaTrader (the fake's "elsewhere"), gross and net
  await control(PORT, 'elsewhere', { account: 'Sim101', root: 'MNQ', side: 'buy', kind: 'market', qty: 2 });
  await wait(300);
  await control(PORT, 'elsewhere', { account: 'Sim101', root: 'MNQ', side: 'sell', kind: 'market', qty: 2 });
  await tab(page, 'trd');
  const trd = await until(async () => { const r = await rows(page, '.apg-trd-g'); return r.some(x => /Sim101/.test(x.k) && !/open/.test(x.text)) ? r : null; }, 'the Sim101 round trip');
  const heads = await page.$$eval(`${AP} .apg-gh`, els => els.map(e => e.textContent));
  const simHead = heads.find(t => /^Sim101/.test(t)) || '';
  check(/gross [+-]?\$[\d,.]+ · net [+-]?\$[\d,.]+/.test(simHead), 'Today\'s trades: Sim101 gross and net, net with The Desk\'s commission (' + simHead + ')');
  const tr = (trd || []).find(x => /Sim101/.test(x.k));
  check(tr && (tr.text.match(/\$/g) || []).length >= 2, 'a round trip row has gross and net in two columns (' + (tr && tr.text) + ')');
  check(await page.$eval(`${AP} .apg-trd-g .gr-row.apg-link`, e => /^\d{4}-\d\d-\d\d$/.test(e.dataset.review)).catch(() => false), 'each row opens The Desk\'s Review of its session');
  await page.click(`${AP} .apg-seg button[data-v="fills"]`);
  check((await rows(page, '.apg-fil-g')).length >= 2, 'the Fills view lists the day\'s fills');
  await page.screenshot({ path: path.join(out, 'accounts-2-trades.png') });
  // Copier (1.37.0: the Multi-Account panel's Copier tab, exactly as the Account page had it; the Account page has none)
  check(!(await page.$(`${AP} .ac-tab[data-tab="cop"]`)), '1.37.0: the Account page has no Copier tab');
  await page.click('.ws-panel[data-id="ma"] .ma-tabs [data-tab="copier"]');
  await until(() => page.$(`${MAC} .apg-cop-g`), 'the copier in the Multi-Account panel');
  const cop = await page.$$eval(`${MAC} .apg-cop-g .gr-row:not(.gr-h)`, els => els.map(e => ({ k: e.dataset.k, text: e.textContent, cls: e.className })));
  check(cop.map(r => r.k).join() === 'f|EVAL-A|LIVE|,f|FUNDED-C|LIVE|,f|SIM-F1|SIM|s,f|SIM-F2|SIM|s', 'Copier (Anthony 2026-10-07: no Sim lock): a row per account but the leader, Sim or LIVE (' + cop.map(r => r.k).join(', ') + ')');
  /* 1.34.0: a saved follower row also carries a "follower" mark (counted apart) */
  const fmarks = await page.$$eval(`${MAC} .apg-cop-g .apg-fmark`, els => els.length);
  check(fmarks === 2, '1.34.0: the two saved followers (SIM-F1, SIM-F2) are marked "follower": ' + fmarks);
  const marks0 = await page.$$eval(`${MAC} .apg-cop-g .apg-mark:not(.apg-fmark)`, els => els.map(e => e.textContent + (e.classList.contains('live') ? ':' + getComputedStyle(e).backgroundColor : '')));
  check(marks0.join() === 'LIVE:rgb(201, 165, 92),LIVE:rgb(201, 165, 92),SIM,SIM', 'each follower marked SIM or LIVE, LIVE in the house gold (1.39.0, V2; crimson before): ' + marks0.join(', '));
  check(/Sim or LIVE followers/.test(await page.$eval(`${MAC} .apg-sim`, e => e.textContent)), 'the Copier tab no longer says Sim accounts only');
  check(!(await page.$eval(`${MAC} [data-follower="EVAL-A"] input[data-act="f-on"]`, e => e.disabled)), 'a LIVE account can be turned on as a follower');
  check(/STOOD DOWN/.test(await page.$eval(`${MAC} .apg-arm`, e => e.textContent)), 'the copier starts stood down');
  await page.click(`${MAC} button[data-act="rearm"]`);
  await until(async () => (await v3(PORT)).copier.armed === true, 'Re-arm through ChartBridge');
  await until(async () => /ARMED/.test(await page.$eval(`${MAC} .apg-arm`, e => e.textContent)) && !(await page.$(`${MAC} button[data-act="rearm"]`)), 'ARMED, Re-arm gone');
  check(true, 'Re-arm after the stand-down');
  await page.selectOption(`${MAC} [data-follower="SIM-F1"] select[data-act="f-qty"]`, '2');
  await until(async () => (await v3(PORT)).copier.followers.find(x => x.account === 'SIM-F1').qty === 2, 'SIM-F1 quantity 2 through copierFollower');
  check(true, 'a follower\'s quantity set from its dropdown');
  const ll = await page.$eval(`${MAC} [data-follower="SIM-F1"] input[data-act="f-ll-on"]`, e => e.checked);
  check(ll === false, 'the daily loss option is off by default');
  await page.click(`${MAC} [data-follower="SIM-F1"] input[data-act="f-ll-on"]`);
  await page.fill(`${MAC} [data-follower="SIM-F1"] input[data-act="f-ll"]`, '400');
  await page.press(`${MAC} [data-follower="SIM-F1"] input[data-act="f-ll"]`, 'Tab');
  await until(async () => (await v3(PORT)).copier.followers.find(x => x.account === 'SIM-F1').lossLimit === 400, 'SIM-F1 daily loss 400');
  check(true, 'a follower\'s daily loss limit: a flat dollar amount');
  await page.click(`${MAC} [data-follower="EVAL-A"] input[data-act="f-on"]`);
  await until(async () => { const f = (await v3(PORT)).copier.followers.find(x => x.account === 'EVAL-A'); return f && f.on === true && f.sim === false; }, 'EVAL-A (LIVE) on as a follower through copierFollower');
  check(true, 'a LIVE follower turned on from its checkbox (ChartBridge\'s gates decide each copy)');
  await page.screenshot({ path: path.join(out, 'accounts-3-copier.png') });
  // Log
  await tab(page, 'log');
  const log = await page.$eval(`${AP} .apg-log`, e => e.textContent).catch(() => '');
  check(/EVAL-B: archived/.test(log) && /Copier: Re-armed by the page/.test(log), 'the Log: the archive and the copier\'s decisions (' + log.slice(0, 200) + ')');
  // the Quote board: NQ, ES, then the quote-only markets; ZN and ZB in 32nds
  const qb = await until(async () => { const r = await quoteRows(page); return r.length === 10 && r.every(x => x.last && x.last !== '-') ? r : null; }, 'the Quote board\'s 10 rows with prices');
  check(qb && qb.map(r => r.root).join() === 'NQ,ES,YM,RTY,GC,SI,CL,6E,ZN,ZB', 'Quote board rows: NQ, ES, then YM, RTY, GC, SI, CL, 6E, ZN, ZB (' + (qb || []).map(r => r.root).join() + ')');
  check(qb && qb.slice(2).every(r => /qb-q/.test(r.cls)) && qb.slice(0, 2).every(r => !/qb-q/.test(r.cls)), 'the quote-only rows are compact');
  const zn = (qb || []).find(r => r.root === 'ZN'), zb = (qb || []).find(r => r.root === 'ZB');
  check(zn && /^\d{2,3}'\d\d[05]$/.test(zn.last), 'ZN in 32nds with the half (' + (zn && zn.last) + ')');
  check(zb && /^\d{2,3}'\d\d$/.test(zb.last), 'ZB in 32nds (' + (zb && zb.last) + ')');
  check(zn && (zn.chg === '' || /^[+-]?\d+'\d\d[05]$/.test(zn.chg)), 'ZN\'s change in 32nds too (' + (zn && zn.chg) + ')');
  check(await page.$$eval('.ws-panel[data-id="tk"] [data-tk-id="root"] option', os => os.map(o => o.value).join()) === 'MNQ,NQ,MES,ES', 'no order control for a quote-only market (the ticket\'s instruments)');
  await page.screenshot({ path: path.join(out, 'accounts-4-quotes.png') });
  await ctx.close();

  /* ================================================================ 2. every switch off */
  console.log('every v3 switch off');
  await startBridge(OFF_PORT, ['--v3', '--v3-off=accountChecks,orderTypes,strategies,merge,cancelFromList,copier,bot', '--trading', '--test-controls', '--data-037', '--gone-grace-ms=1500', '--test-pin=' + TEST_PIN]);
  const ctx2 = await browser.newContext({ viewport: { width: 1600, height: 900 } }).then(async c => { await c.addInitScript(() => { try { if (!localStorage.getItem('live-acc-open-v1')) localStorage.setItem('live-acc-open-v1', JSON.stringify({ sim: true, all: true })); } catch (e) { /* none */ } }); return c; });
  await ctx2.addInitScript(seed, [{ Acc: { panels: LAYOUT } }]);
  const p2 = await openWs(ctx2, OFF_PORT, 'Acc');
  const f2 = await until(() => p2.evaluate(() => { const f = window.workspace.accountFeed(); return f && f.enabled ? f : null; }), 'signed in (switches off)', 20000);
  check(f2 && Object.values(f2.switches).every(x => x === false), 'every switch named off');
  await until(async () => (await rows(p2, '.apg-acc-g')).length >= 4, 'the Accounts tab rows (read only)');
  await until(() => p2.$(`${AP} .apg-gone-g`), 'EVAL-B Gone', 8000);
  for (const t of ['acc', 'pos', 'ord', 'trd', 'log']) { await tab(p2, t); check(await controlsOnPage(p2) === 0, 'switches off: no new control on the ' + t + ' tab'); }
  check(!(await p2.$(`${AP} .ac-tab[data-tab="cop"]`)), 'switches off: no Copier tab (1.37.0: none on the Account page at all)');
  await p2.click('.ws-panel[data-id="ma"] .ma-tabs [data-tab="copier"]');
  check(/The copier is off: config\.txt has copier = false/.test(await until(() => p2.$eval(`${MAC}`, e => e.textContent), 'the Copier tab with the copier off') || '') && !(await p2.$(`${MAC} input, ${MAC} select`)), 'switches off: the Multi-Account panel\'s Copier tab says the copier is off, with no control');
  await tab(p2, 'acc');
  const marks = await rows(p2, '.apg-acc-g');
  check(marks.some(r => r.k === 'Sim101' && /✓/.test(r.text)), 'the checkmark shows read only (gate 2 is tradeAccounts)');
  check(/read only \(accountChecks = off in config\.txt/.test(await p2.$eval(`${AP} .apg-foot`, e => e.textContent)), 'the foot says why');
  await tab(p2, 'ord');
  check((await rows(p2, '.apg-ord-g')).length >= 1 && !(await p2.$(`${AP} button[data-act="cancel"]`)), 'Working orders listed with no Cancel');
  await p2.screenshot({ path: path.join(out, 'accounts-5-switches-off.png') });
  await ctx2.close();

  /* ================================================================ 4. ChartBridge 0.5.8: groups (1.26.0, Anthony 2026-10-14) */
  {   // a block of its own: its names never meet the sections above
  console.log('ChartBridge 0.5.8: groups, at 1366 x 768');
  const GP_PORT = PORT + 3;
  await startBridge(GP_PORT, ['--v3', '--trading', '--test-controls', '--data-037', '--groups', '--test-pin=' + TEST_PIN]);
  const ctx4 = await browser.newContext({ viewport: { width: 1366, height: 768 } }).then(async c => { await c.addInitScript(() => { try { if (!localStorage.getItem('live-acc-open-v1')) localStorage.setItem('live-acc-open-v1', JSON.stringify({ sim: true, all: true })); } catch (e) { /* none */ } }); return c; });
  await ctx4.addInitScript(seed, [{ Acc: { panels: [{ id: 'ap', type: 'accounts', x: 0, y: 0, w: 12, h: 6 }] } }]);
  const p4 = await openWs(ctx4, GP_PORT, 'Acc');
  await until(async () => (await p4.$$(`${AP} select.apg-grp`)).length >= 3, 'the Group dropdowns');
  const heads4 = await p4.$$eval(`${AP} .apg-acc-g .gr-h [role="columnheader"]`, els => els.map(e => e.textContent));
  /* 1.34.0: Group on the row; the dropdown, type and Limits in each account's drawer (open here: "Settings for every account") */
  const dl4 = await p4.$$eval(`${AP} .apg-acc-g .apg-dlbl`, els => [...new Set(els.map(e => e.textContent))]);
  check(heads4.includes('Group') && dl4.includes('Group') && dl4.includes('Limits'), 'the Accounts tab gets Group, and the drawer Group and Limits (' + heads4.join(', ') + ' / ' + dl4.join(', ') + ')');
  const grp = await p4.$eval(`${AP} select.apg-grp[data-id="EVAL-A"]`, e => ({ v: e.value, opts: [...e.options].map(o => o.textContent) }));
  check(grp.v === 'g1' && grp.opts.join() === 'None,Lucid,Apex', 'EVAL-A in Lucid; the dropdown offers None and every group (' + JSON.stringify(grp) + ')');
  /* 1.34.0: the row shows the tightest room in whole dollars with a bar; its tooltip every room (daily, floor, target) */
  const roomA = await p4.$eval(`${AP} .gr-row[data-k="EVAL-A"] .apg-rtext`, e => ({ text: e.textContent, tip: (e.querySelector('[title]') || {}).title || '', tight: [...e.querySelectorAll('.apg-tight')].map(x => x.textContent) }));
  check(/^DD \$[\d,]+ · D \$[\d,]+$/.test(roomA.text) && roomA.tight.length === 1 && /daily · .* to floor · .* to target/.test(roomA.tip), '1.40.0: the room from ChartBridge\'s own numbers: both on one line, DD then D, the tighter marked; daily, to floor, to target in its tooltip (' + JSON.stringify(roomA) + ')');
  check(!!(await p4.$(`${AP} .gr-row[data-k="EVAL-A"] .apg-track .apg-bar`)), '1.34.0: a bar of the room used under it');
  check(await p4.$(`${AP} .gr-row[data-k="dr|Sim101"] input[data-act="my-floor"]`) !== null && await p4.$(`${AP} .gr-row[data-k="dr|EVAL-A"] input[data-act="my-floor"]`) === null, 'My floor and My daily only for an account in no group (in its drawer)');
  // G2 (b): putting SIM-F1 in Lucid asks for its highest close once, prefilled
  await p4.selectOption(`${AP} select.apg-grp[data-id="SIM-F1"]`, 'g1');
  const ask = await until(() => p4.$(`${AP} .apg-join`), 'the highest close question');
  const pre = ask ? await p4.$eval(`${AP} [data-act="join-high"]`, e => e.value) : '';
  check(pre === '50000', 'the highest close so far, prefilled with the larger of the size and the balance (' + pre + ')');
  await p4.screenshot({ path: path.join(out, 'accounts-6-groups-1366.png') });
  /* the R12 review of f02fbb6 (B1): a figure typed in one join's box never lands in another join's box when the join is replaced
     (another account, or another group for the same account); each join shows its own prefill */
  const joinBox = name => `${AP} [data-act="join-high"][aria-label*="for ${name},"]`;
  await p4.fill(`${AP} [data-act="join-high"]`, '50500');
  await p4.selectOption(`${AP} select.apg-grp[data-id="SIM-F2"]`, 'g1');
  const f2 = await until(() => p4.$eval(joinBox('SIM-F2'), e => e.value).catch(() => null), 'SIM-F2\'s join');
  check(f2 === '50000', 'B1: SIM-F1\'s typed 50500, then Lucid chosen for SIM-F2: its box shows its own prefill (' + f2 + ')');
  await p4.fill(joinBox('SIM-F2'), '50777');
  await p4.selectOption(`${AP} select.apg-grp[data-id="SIM-F1"]`, 'g2');
  const f1 = await until(() => p4.$eval(joinBox('SIM-F1'), e => e.value).catch(() => null), 'SIM-F1\'s join to Apex');
  check(f1 === '50000', 'B1: SIM-F2\'s typed 50777, then Apex chosen for SIM-F1: its box shows its own prefill (' + f1 + ')');
  await p4.selectOption(`${AP} select.apg-grp[data-id="SIM-F1"]`, 'g1');
  await until(() => p4.$eval(joinBox('SIM-F1'), e => e.value === '50000').catch(() => null), 'SIM-F1\'s join to Lucid again');
  check(((await control(GP_PORT, 'received')).types.accountGroup || 0) === 0, 'B1: nothing sent while the joins were only chosen');
  await p4.fill(`${AP} [data-act="join-high"]`, '50500');
  await p4.click(`${AP} [data-act="join-yes"]`);
  await until(async () => (await p4.$eval(`${AP} select.apg-grp[data-id="SIM-F1"]`, e => e.value)) === 'g1', 'SIM-F1 in Lucid');
  const r4 = await control(GP_PORT, 'received');
  check(r4.types.accountGroup === 1, 'one accountGroup sent');
  // My floor on a personal account
  await p4.fill(`${AP} input[data-act="my-floor"][data-id="Sim101"]`, '95000');
  await p4.press(`${AP} input[data-act="my-floor"][data-id="Sim101"]`, 'Enter');
  await p4.click(`${AP} .apg-foot`);
  await until(async () => /^DD \$/.test(await p4.$eval(`${AP} .gr-row[data-k="Sim101"] .apg-room`, e => e.textContent)), 'Sim101\'s room to its own floor');
  // 1.37.0: Settings has no Account groups (1.26.0 to 1.36.0): a group is made, set and deleted on the Multi-Account panel (smoke:multi-account)
  await p4.click('#wsSet');
  check(!(await p4.$('#wsGroupsSec')) && !(await p4.$('#wsGroups')), 'Settings has no Account groups section (the Multi-Account panel has them)');
  /* 1.31.0 (audit C6): ChartBridge drops: the rows stay, dimmed, as of the drop; Conn unknown; the group columns stay */
  await p4.keyboard.press('Escape');   // Settings closed again
  const gpBridge = bridges[bridges.length - 1];
  gpBridge.kill();
  await until(() => p4.$(`${AP} .apg-acc-g.apg-stale`), 'the Accounts rows marked stale after the drop');
  const st = await p4.evaluate(ap => {
    const q = s => document.querySelector(ap + ' ' + s);
    const heads = [...document.querySelectorAll(ap + ' .apg-acc-g .gr-h [role="columnheader"]')].map(e => e.textContent);
    const row = q('.gr-row[data-k="EVAL-A"]'), cells = row ? [...row.querySelectorAll('[role="cell"]')].map(e => e.textContent) : [];
    const dr = q('.gr-row[data-k="dr|EVAL-A"]');
    return { heads, cells, drawer: dr ? dr.textContent : '', unk: !!(row && row.querySelector('.apg-dot.unk')), note: (q('.apg-stalenote') || {}).textContent || '', foot: (q('.apg-foot') || {}).textContent || '', op: row ? getComputedStyle(row).opacity : '' };
  }, AP);
  check(st.heads.includes('Group') && st.cells.includes('not known') && (st.drawer.match(/not known \(not connected\)/g) || []).length >= 2,
    'after the drop the Group column stays ("not known"), and the drawer\'s Group and Limits say "not known (not connected)" (' + JSON.stringify(st.cells) + ' / ' + st.drawer + ')');
  check(st.unk && +st.op < 0.9, '1.34.0: the connection dot says not known and the row is dimmed (opacity ' + st.op + ')');
  check(/^As of \d\d:\d\d:\d\d ET \(not connected\)/.test(st.note) && /As of \d\d:\d\d:\d\d ET \(not connected\): ChartBridge's last balances, positions and orders, not current\./.test(st.foot),
    'the note and the footer say as of when, not connected (' + st.foot + ')');
  await p4.screenshot({ path: path.join(out, 'accounts-9-dropped-1366.png') });
  await ctx4.close();
  }

  /* ================================================================ 5. 1.34.0 (Anthony 2026-10-20): the clean Accounts tab, with
     ChartBridge 0.6.6 (the firm's minimum seeds the floor; NinjaTrader's own figure beside the room). A fresh browser: nothing
     folded open, as Anthony first sees it */
  {
  console.log('1.34.0: the clean Accounts tab, ChartBridge 0.6.6, at 1366 x 768');
  const CL_PORT = PORT + 4;
  await startBridge(CL_PORT, ['--v3', '--trading', '--test-controls', '--data-037', '--groups', '--firm-floor', '--version=0.6.6', '--test-pin=' + TEST_PIN]);
  const ctx5 = await browser.newContext({ viewport: { width: 1366, height: 768 } });
  await ctx5.addInitScript(seed, [{ Acc: { panels: [{ id: 'ap', type: 'accounts', x: 0, y: 0, w: 12, h: 6 }] } }]);
  const p5 = await openWs(ctx5, CL_PORT, 'Acc');
  await until(async () => (await rows(p5, '.apg-acc-g')).some(r => r.k === 'EVAL-A'), 'the Accounts rows');
  const heads5 = await p5.$$eval(`${AP} .apg-acc-g .gr-h [role="columnheader"]`, els => els.map(e => e.textContent));
  check(heads5.join('|') === 'Account|Balance|Today|Position|Room|Group|Trade|', 'the row\'s columns: Account, Balance, Today, Position, Room, Group, Trade and ⋯ (no Conn; Position kept): ' + heads5.join(', '));
  const r5 = await rows(p5, '.apg-acc-g');
  check(r5.some(r => r.k === 'sec|g|g1') && r5.some(r => r.k === 'sec|sim') && !r5.some(r => r.k === 'Sim101'), 'rows by group, then the Sim accounts, folded (' + r5.map(r => r.k).join(', ') + ')');
  const inRows = await p5.$$eval(`${AP} .apg-acc-g .gr-row.apg-acc`, els => els.map(e => e.querySelectorAll('select, input:not([data-act="trade"]), button:not([data-act="drawer"])').length));
  check(inRows.length > 0 && inRows.every(n => n === 0), 'no select, box or button on a row but Trade and ⋯ (the settings are in the drawer)');
  await p5.click(`${AP} button[data-act="sim-toggle"]`);
  await until(async () => (await rows(p5, '.apg-acc-g')).some(r => r.k === 'Sim101'), 'Show: the Sim accounts');
  await p5.screenshot({ path: path.join(out, 'accounts-10-clean-1366.png') });
  // the drawer
  await p5.click(`${AP} button[data-act="drawer"][data-id="EVAL-A"]`);
  const dr = await until(() => p5.$eval(`${AP} .gr-row[data-k="dr|EVAL-A"]`, e => [...e.querySelectorAll('.apg-dlbl')].map(x => x.textContent)), 'EVAL-A\'s drawer');
  check(dr && ['Group', 'Limits', 'Firm minimum', 'Label'].every(x => dr.includes(x)) && !!(await p5.$(`${AP} .gr-row[data-k="dr|EVAL-A"] select.apg-grp`)), 'the drawer: Group (its dropdown), Limits, Firm minimum, Label: ' + JSON.stringify(dr));
  check((await p5.$$(`${AP} .apg-drawerrow`)).length === 1, 'one drawer open at a time');
  // a label, kept in this browser
  await p5.fill(`${AP} input[data-act="label"][data-id="EVAL-A"]`, 'e50');
  await p5.press(`${AP} input[data-act="label"][data-id="EVAL-A"]`, 'Enter');
  await p5.click(`${AP} .apg-foot`);
  const lab = await until(async () => { const x = await p5.$eval(`${AP} .gr-row[data-k="EVAL-A"] .apg-name .b`, e => ({ t: e.textContent, tip: e.title })); return x.t === 'e50' ? x : null; }, 'EVAL-A shown as e50');
  check(lab && /^EVAL-A/.test(lab.tip), 'the label on the row, the full name in its tooltip: ' + JSON.stringify(lab));
  // NinjaTrader's own figure differs from the computed room: the amber flag says so
  await control(CL_PORT, 'nt-room', { account: 'EVAL-A', v: '1885.5' });
  const flag = await until(() => p5.$eval(`${AP} .gr-row[data-k="EVAL-A"] .apg-flag:not(.off)`, e => e.title).catch(() => null), 'EVAL-A\'s flag');
  check(/NinjaTrader shows \$1,886 to the floor, ChartBridge \$[\d,]+ \(from the firm's rules\)/.test(flag || ''), 'an amber flag when NinjaTrader\'s figure differs, its words in the tooltip: ' + flag);
  // the firm's minimum seeds the floor
  const before = await control(CL_PORT, 'received');
  await p5.fill(`${AP} input[data-act="firm-min"][data-id="EVAL-A"]`, '49500');
  /* Anthony's pause between typing and Set, while the flag is up and EVAL-A's room ticks with its open position: the box keeps
     what he typed (the list was rebuilt each second, emptying it, so Set sent nothing: the 1.58.0 release flake) */
  await p5.evaluate(() => { const l = document.querySelector('.ws-panel[data-id="ap"] [data-list]'); window.__reb = 0; new MutationObserver(() => { window.__reb++; }).observe(l, { childList: true }); });
  await wait(2500);
  const typed = await p5.$eval(`${AP} input[data-act="firm-min"][data-id="EVAL-A"]`, e => e.value);
  check(typed === '49500', 'the typed minimum stays in its box while the room ticks (box ' + JSON.stringify(typed) + ', list rebuilt ' + await p5.evaluate(() => window.__reb) + ' times in 2.5 s)');
  await p5.click(`${AP} button[data-act="firm-min-set"][data-id="EVAL-A"]`);
  const fl = await until(async () => { const a = (await v3(CL_PORT)).accounts.list.find(x => x.name === 'EVAL-A'); return a && a.floor === 49500 ? a : null; }, 'EVAL-A\'s floor from the firm\'s minimum');
  check(!!fl && fl.src.roomFloor === 'computed', 'firmMinimum: ChartBridge\'s floor is the firm\'s 49,500, the room computed from it (' + JSON.stringify(fl && { floor: fl.floor, roomFloor: fl.roomFloor, nt: fl.roomFloorNt }) + ')');
  const after = await control(CL_PORT, 'received');
  check((after.types.firmMinimum || 0) === (before.types.firmMinimum || 0) + 1, 'one firmMinimum sent');
  /* 1.35.0 (G): once the firm minimum is set, NinjaTrader's figure (it never locks) is no flag; it stays in the Room's hover */
  const gone = await until(async () => { const t = await p5.$eval(`${AP} .gr-row[data-k="EVAL-A"] .apg-flag`, e => e.title).catch(() => ''); return !/NinjaTrader shows/.test(t) ? 'gone' : null; }, 'the NinjaTrader flag goes once the minimum is set', 8000);
  check(gone === 'gone', '1.35.0: no "NinjaTrader shows X to the floor" flag once the firm minimum is set');
  const roomHover = await p5.$eval(`${AP} .gr-row[data-k="EVAL-A"] .apg-rtext [title]`, e => e.title);
  check(/NinjaTrader shows \$1,885\.50 to the floor \(its own trailing figure, which never locks\); the firm minimum \$49,500\.00 was set from this page/.test(roomHover), 'NinjaTrader\'s figure stays in the Room\'s hover: ' + roomHover.split('\n').pop());
  /* 1.35.0 (C): Update floors from The Desk: shown first, nothing sent until Send, then ChartBridge's own firmMinimum */
  const before2 = await control(CL_PORT, 'received');
  await p5.click(`${AP} button[data-act="floors-desk"]`);
  const fpanel = await until(() => p5.$eval(`${AP} .apg-floors`, e => /Send 1 floor to ChartBridge/.test(e.textContent) ? e.textContent : null).catch(() => null), 'the floors from The Desk');
  check(!!fpanel && /e50 EVAL-A · The Desk: Sample 50K: floor \$49,600\.00 ChartBridge now \$49,500\.00/.test(fpanel), 'each floor as The Desk has it, beside ChartBridge\'s: ' + fpanel);
  check(/NOPE-X: skipped, ChartBridge does not list it on this PC/.test(fpanel) && /Sample 150K: skipped, not linked to a fills account/.test(fpanel), 'every skip says why');
  await p5.screenshot({ path: path.join(out, 'accounts-12-floors-desk-1366.png') });
  check(((await control(CL_PORT, 'received')).types.firmMinimum || 0) === (before2.types.firmMinimum || 0), 'nothing sent before the confirm');
  await p5.click(`${AP} button[data-act="floors-send"]`);
  const fl2 = await until(async () => { const a = (await v3(CL_PORT)).accounts.list.find(x => x.name === 'EVAL-A'); return a && a.floor === 49600 ? a : null; }, 'EVAL-A\'s floor from The Desk');
  check(!!fl2, 'Send: ChartBridge\'s floor is The Desk\'s 49,600');
  check(((await control(CL_PORT, 'received')).types.firmMinimum || 0) === (before2.types.firmMinimum || 0) + 1, 'one firmMinimum for the one account');
  const setRow = await until(() => p5.$eval(`${AP} .apg-floors`, e => /\(sample\) set/.test(e.textContent) && /Read again/.test(e.textContent) ? e.textContent : null).catch(() => null), 'the row says set', 8000);
  check(!!setRow, 'the row says set, and Read again repeats it' + (setRow ? '' : ': ' + await p5.$eval(`${AP} .apg-floors`, e => e.textContent).catch(() => 'no panel')));
  await p5.screenshot({ path: path.join(out, 'accounts-13-floors-sent-1366.png') });
  await p5.click(`${AP} button[data-act="floors-close"]`);
  // column widths: drag the Account column 80 px wider; kept after a reload; a double-click gives its default back
  const wOf = () => p5.$eval(`${AP} .apg-acc-g .gr-h [role="columnheader"]:nth-child(1)`, e => Math.round(e.getBoundingClientRect().width));
  // the list re-renders as the firm minimum's accounts come back: the handle is read once it is laid out
  const hb = await until(() => p5.$eval(`${AP} .apg-rs[data-col="0"]`, e => { const r = e.getBoundingClientRect(); return r.width > 0 ? { x: r.x + r.width / 2, y: r.y + r.height / 2 } : null; }).catch(() => null), 'the Account column\'s edge laid out');
  const w0 = await until(async () => (await wOf()) || null, 'the Account column laid out');
  await p5.mouse.move(hb.x, hb.y); await p5.mouse.down(); await p5.mouse.move(hb.x + 40, hb.y, { steps: 4 }); await p5.mouse.move(hb.x + 80, hb.y, { steps: 4 }); await p5.mouse.up();
  const w1 = await until(async () => { const w = await wOf(); return Math.abs(w - (w0 + 80)) <= 3 ? w : null; }, 'the Account column 80 px wider');
  check(w1 !== null, 'a column dragged wider at its header\'s edge: ' + w0 + ' to ' + w1 + ' px');
  await p5.reload();
  await p5.waitForSelector('.cb-pin-key', { timeout: 15000 }); await enterPin(p5, TEST_PIN);
  await until(async () => (await rows(p5, '.apg-acc-g')).some(r => r.k === 'EVAL-A'), 'the rows after a reload');
  const w2 = await wOf();
  check(Math.abs(w2 - w1) <= 3 && (await p5.$eval(`${AP} .gr-row[data-k="EVAL-A"] .apg-name .b`, e => e.textContent)) === 'e50' && (await rows(p5, '.apg-acc-g')).some(r => r.k === 'Sim101'),
    'after a reload: the width, the label and the open Sim section kept in this browser (' + w2 + ' px)');
  await p5.dblclick(`${AP} .apg-rs[data-col="0"]`);
  const w3 = await until(async () => { const w = await wOf(); return Math.abs(w - w0) <= 3 ? w : null; }, 'the default width again');
  check(w3 !== null, 'a double-click on the edge: the default width again (' + w3 + ' px)');
  check(await p5.evaluate(() => document.documentElement.scrollWidth <= innerWidth), 'no sideways scroll at 1366');
  await p5.screenshot({ path: path.join(out, 'accounts-11-clean-drawer-1366.png') });
  await ctx5.close();
  }

  /* ================================================================ 6. 1.40.0 (Anthony 2026-10-30, the account lifecycle): Blown in
     the drawer (asks in the page, then The Desk's PUT), ChartBridge brought into line (out of its group, hidden), a refusal shown
     once, and the accounts NinjaTrader no longer lists (the fake's /test/unlist-account) with Remove from group and the follower's
     Turn off and Remove. Made-up accounts and The Desk's rows made up here */
  {
  console.log('1.40.0: the account lifecycle and the accounts NinjaTrader does not list, ChartBridge 0.6.10, at 1366 x 768');
  const LC_PORT = PORT + 5;
  await startBridge(LC_PORT, ['--v3', '--trading', '--test-controls', '--bench', '--bench-groups', '--version=0.6.10', '--max-qty=MNQ:9,NQ:9',
    '--trade-accounts=SIM-A,SIM-B,SIM-C,SIM-D,SIM-E,SIM-F,SIM-G,SIM-H,SIM-F1,SIM-F2', '--test-pin=' + TEST_PIN]);
  const lucid = (id, name) => ({ id, firm: 'Lucid', name, version: 1, status: 'checked' });
  const outcome = new Map();   // The Desk's outcomes, as its PUT sets them
  const desk6 = () => ({ accounts: [
    { account: 'SIM-A', firm: 'Lucid', archived: false, accountType: lucid('sample-lucid-150k', 'Flex 150K Eval'), source: {}, outcome: outcome.get('SIM-A') || null },
    { account: 'SIM-B', firm: 'Lucid', archived: false, accountType: lucid('sample-lucid-50k', 'Flex 50K Eval'), source: {}, outcome: outcome.get('SIM-B') || null },
    { account: 'SIM-C', firm: 'Lucid', archived: false, accountType: lucid('sample-lucid-25k-daily', 'Flex 25K Daily'), source: {}, outcome: null },
    { account: 'EVAL-A', firm: 'Firm A', archived: false, accountType: null, source: { trailing_drawdown: 'prop' }, outcome: outcome.get('EVAL-A') || null },
    { account: 'SIM-G', firm: 'Lucid', archived: false, accountType: null, source: {}, outcome: null },
  ] });
  const puts = [];
  const ctx6 = await browser.newContext({ viewport: { width: 1366, height: 768 } });
  await ctx6.addInitScript(seed, [{ Acc: { panels: [{ id: 'ap', type: 'accounts', x: 0, y: 0, w: 12, h: 6 }] } }]);
  const p6 = await ctx6.newPage();
  p6.on('pageerror', e => fail('page error: ' + e.message));
  const cors = { 'Access-Control-Allow-Origin': 'http://localhost:' + LC_PORT, 'Access-Control-Allow-Methods': 'GET, PUT, OPTIONS', 'Access-Control-Allow-Headers': 'Content-Type' };
  await p6.route('http://localhost:8800/api/chart-accounts', r => r.fulfill({ status: 200, contentType: 'application/json', headers: cors, body: JSON.stringify(desk6()) }));
  await p6.route(/http:\/\/localhost:8800\/api\/accounts\/[^/]+\/outcome$/, r => {
    if (r.request().method() === 'OPTIONS') return r.fulfill({ status: 204, headers: cors });
    const name = decodeURIComponent(r.request().url().split('/api/accounts/')[1].split('/')[0]), body = JSON.parse(r.request().postData() || '{}');
    puts.push({ name, body, method: r.request().method() });
    outcome.set(name, body.outcome);
    return r.fulfill({ status: 200, contentType: 'application/json', headers: cors, body: JSON.stringify({ account: name, outcome: body.outcome }) });
  });
  /* Sunday item A: the fake Desk's PUT /api/chart-accounts/listed (with its OPTIONS), as The Desk answers it */
  const listedPuts = [];
  await p6.route('http://localhost:8800/api/chart-accounts/listed', r => {
    if (r.request().method() === 'OPTIONS') return r.fulfill({ status: 204, headers: cors });
    const body = JSON.parse(r.request().postData() || '{}');
    listedPuts.push({ method: r.request().method(), body, type: r.request().headers()['content-type'] });
    return r.fulfill({ status: 200, contentType: 'application/json', headers: cors, body: JSON.stringify({ kept: body.accounts || [], left_out: [] }) });
  });
  await p6.goto(`http://localhost:${LC_PORT}/live/?layout=Acc`);
  await p6.waitForSelector('.cb-pin-key', { timeout: 15000 }); await enterPin(p6, TEST_PIN);
  await p6.waitForFunction(() => document.getElementById('wsConn').classList.contains('live'), null, { timeout: 40000 });
  await until(async () => (await rows(p6, '.apg-acc-g')).some(r => r.k === 'SIM-B'), 'SIM-B on the Accounts tab');
  const lp = await until(() => listedPuts[0], 'the listed accounts to The Desk');
  const ln = lp && Array.isArray(lp.body.accounts) ? lp.body.accounts : [];
  check(lp && lp.method === 'PUT' && /application\/json/.test(lp.type || '') && ln.includes('EVAL-A') && !ln.some(n => /^\s*(sim|playback)/i.test(n)) && ln.join() === ln.slice().sort().join(),
    'Sunday A: PUT /api/chart-accounts/listed with the accounts ChartBridge lists, Sim and Playback left out, sorted: ' + JSON.stringify(lp && lp.body));
  await wait(400);
  check(listedPuts.length === 1, 'Sunday A: sent once (the list unchanged): ' + listedPuts.length);
  await p6.click(`${AP} button[data-act="sim-toggle"]`).catch(() => {});
  // the drawer: Blown and Promoted only for an account with a prop account on The Desk
  await p6.click(`${AP} button[data-act="drawer"][data-id="SIM-B"]`);
  const btns = await until(() => p6.$$eval(`${AP} .gr-row[data-k="dr|SIM-B"] button[data-act="outcome"]`, els => els.length ? els.map(e => e.textContent) : null), 'Blown and Promoted in SIM-B\'s drawer');
  check(btns && btns.join(',') === 'Blown,Promoted', '1.40.0: the drawer of an account with a prop account on The Desk: Blown and Promoted (' + JSON.stringify(btns) + ')');
  await p6.click(`${AP} button[data-act="drawer"][data-id="SIM-G"]`);
  await until(() => p6.$(`${AP} .gr-row[data-k="dr|SIM-G"]`), 'SIM-G\'s drawer');
  check(!(await p6.$(`${AP} .gr-row[data-k="dr|SIM-G"] button[data-act="outcome"]`)), '1.40.0: no prop account on The Desk (no type, no prop number): no Blown or Promoted');
  await p6.click(`${AP} button[data-act="drawer"][data-id="SIM-B"]`);
  await p6.click(`${AP} .gr-row[data-k="dr|SIM-B"] button[data-act="outcome"][data-v="blown"]`);
  const ask = await until(() => p6.$eval(`${AP} .gr-row[data-k="out|SIM-B|blown"]`, e => e.textContent), 'the in-page confirm');
  check(/^Mark SIM-B Blown on The Desk\? It leaves its group and the copier and is hidden on this page; its trades, fees and history stay on The Desk\./.test(ask || '') && puts.length === 0, '1.40.0: Blown asks first, in the page; nothing sent yet: ' + ask);
  await p6.screenshot({ path: path.join(out, 'accounts-14-blown-ask-1366.png') });
  /* 1.40.0 (Anthony 2026-10-29): the Room cell, both limits on one line (SIM-C: its own daily and drawdown) */
  const roomC = await p6.$eval(`${AP} .gr-row[data-k="SIM-C"] .apg-rtext`, e => ({ text: e.textContent, tight: [...e.querySelectorAll('.apg-tight')].map(x => x.textContent), one: e.getBoundingClientRect().height < 24 }));
  check(/^DD \$[\d,]+ · D \$[\d,]+$/.test(roomC.text) && roomC.tight.length === 1 && roomC.one, '1.40.0: the Room cell: "DD $x · D $y" on one line, the tighter in amber: ' + JSON.stringify(roomC));
  await p6.locator(`${AP} .apg-acc-g`).screenshot({ path: path.join(out, 'accounts-17-room-cell-1366.png') });
  const g0 = ((await control(LC_PORT, 'received')).groupMsgs || []).length;
  await p6.click(`${AP} button[data-act="outcome-yes"][data-id="SIM-B"]`);
  await until(() => puts.length === 1, 'the PUT to The Desk');
  check(puts[0] && puts[0].method === 'PUT' && puts[0].name === 'SIM-B' && JSON.stringify(puts[0].body) === '{"outcome":"blown"}', '1.40.0: Mark Blown: PUT /api/accounts/SIM-B/outcome {"outcome":"blown"}: ' + JSON.stringify(puts[0]));
  const leave = await until(async () => ((await control(LC_PORT, 'received')).groupMsgs || []).slice(g0).find(m => m.type === 'accountGroup' && m.account === 'SIM-B'), 'SIM-B out of Lucid');
  check(leave && leave.group === null, '1.40.0: then out of its group (accountGroup with no group): ' + JSON.stringify(leave));
  const hid = await until(async () => (await v3(LC_PORT)).accounts.archived.some(a => a.name === 'SIM-B') ? true : null, 'SIM-B hidden');
  await until(() => p6.$(`${AP} button[data-act="hidden-toggle"]`), 'the Hidden line');
  check(!(await p6.$(`${AP} .apg-arch-g [data-k="a|SIM-B"]`)), '1.65.0: a new PC (this context): Hidden closed');
  await p6.click(`${AP} button[data-act="hidden-toggle"]`);
  /* the page re-renders after ChartBridge's accounts message: wait for it (review: checked at once, this was flaky) */
  const shown = hid && await until(async () => !(await rows(p6, '.apg-acc-g')).some(r => r.k === 'SIM-B') && !!(await p6.$(`${AP} .apg-arch-g [data-k="a|SIM-B"]`)), 'SIM-B out of the rows and under Hidden');
  check(!!shown, '1.40.0: then hidden: out of the rows, under Hidden');
  /* 1.65.0 (Anthony 2026-12-03: "there should be a way to undo a blown mark"): Undo beside the mark in Hidden, asked in the page;
     The Desk's mark goes, SIM-B is shown and ticked again (it was ticked before the mark), Put back in Lucid offered, never sent by itself */
  {
    const undoBtn = await until(() => p6.$(`${AP} .apg-arch-g [data-k="a|SIM-B"] button[data-act="outcome-undo"]`), 'Undo Blown beside SIM-B in Hidden');
    check(!!undoBtn && /BLOWN/.test(await p6.$eval(`${AP} .apg-arch-g [data-k="a|SIM-B"]`, e => e.textContent)), '1.65.0: SIM-B under Hidden with its BLOWN mark and Undo Blown');
    const pu = puts.length, r0 = (await control(LC_PORT, 'received')).types, g1 = ((await control(LC_PORT, 'received')).groupMsgs || []).length;
    await p6.click(`${AP} button[data-act="outcome-undo"][data-id="SIM-B"]`);
    const uask = await until(() => p6.$eval(`${AP} .gr-row[data-k="undo|SIM-B"]`, e => e.textContent).catch(() => null), 'the Undo question');
    check(/^Undo Blown on SIM-B\? The Desk's Blown mark is taken away, SIM-B comes out of Hidden, and it is ticked to trade again, as it was before the mark\. It was in Lucid: it does not rejoin by itself/.test(uask || '') && /No order is placed, changed or cancelled\./.test(uask) && puts.length === pu && (await p6.$('dialog[open]')) === null,
      '1.65.0: Undo asks first, in the page; nothing sent yet: ' + uask);
    await p6.$eval(`${AP} .gr-row[data-k="undo|SIM-B"]`, e => e.scrollIntoView({ block: 'end' }));
    await p6.screenshot({ path: path.join(out, 'accounts-18-undo-ask-1366.png') });
    await p6.click(`${AP} button[data-act="undo-yes"][data-id="SIM-B"]`);
    await until(() => puts.length === pu + 1, 'the Undo PUT');
    check(puts[pu] && puts[pu].name === 'SIM-B' && JSON.stringify(puts[pu].body) === '{"outcome":null}', '1.65.0: Undo: PUT /api/accounts/SIM-B/outcome {"outcome":null}: ' + JSON.stringify(puts[pu]));
    const back = await until(async () => { const a = (await v3(LC_PORT)).accounts; return !a.archived.some(x => x.name === 'SIM-B') && a.list.some(x => x.name === 'SIM-B' && x.trade === true) ? a : null; }, 'SIM-B shown and ticked again on ChartBridge');
    check(!!back, '1.65.0: then Show and the tick, as before the mark (accountUnarchive, then accountTrade on)');
    const offer = await until(async () => (await rows(p6, '.apg-acc-g')).some(r => r.k === 'SIM-B') && await p6.$(`${AP} .apg-undo button[data-act="undo-join"][data-id="SIM-B"]`), 'SIM-B back in the rows, Put back in Lucid offered');
    await until(() => p6.$eval(`${AP} input[data-act="trade"][data-id="SIM-B"]`, e => e.checked).catch(() => false), 'SIM-B ticked on the page');
    const r1 = (await control(LC_PORT, 'received')).types, g2 = ((await control(LC_PORT, 'received')).groupMsgs || []).slice(g1);
    const orderish = ['order', 'change', 'plan', 'cancel', 'flatten', 'merge', 'copierFollower', 'copierSet', 'copierFollowerRemove', 'accountArchive'];
    check(!!offer && orderish.every(t => (r1[t] || 0) === (r0[t] || 0)) && !g2.some(m => m.account === 'SIM-B') && (r1.accountUnarchive || 0) === (r0.accountUnarchive || 0) + 1 && (r1.accountTrade || 0) === (r0.accountTrade || 0) + 1,
      '1.65.0: Undo sent one Show and one tick, no order, no copier, no group message; Put back in Lucid is offered, not sent: ' + JSON.stringify(g2));
    await p6.screenshot({ path: path.join(out, 'accounts-19-undone-1366.png') });
    await p6.click(`${AP} button[data-act="undo-join"][data-id="SIM-B"]`);
    const jrow = await until(() => p6.$(`${AP} .gr-row[data-k^="join|SIM-B|"]`), 'Put back in Lucid: the Group list\'s own join step');
    check(!!jrow && !((await control(LC_PORT, 'received')).groupMsgs || []).slice(g1).some(m => m.account === 'SIM-B'), '1.65.0: Put back in Lucid opens the join step (the highest close asked), nothing sent until Put in');
    await p6.click(`${AP} button[data-act="join-no"][data-id="SIM-B"]`);
    await p6.click(`${AP} button[data-act="undo-close"][data-id="SIM-B"]`);
    await until(async () => !(await p6.$(`${AP} .apg-undo`)), 'the Undo line closed');
  }
  // a step ChartBridge would refuse (EVAL-A holds a position): shown, nothing sent
  const a0 = ((await control(LC_PORT, 'received')).types.accountArchive || 0);
  await p6.click(`${AP} button[data-act="drawer"][data-id="EVAL-A"]`);
  await p6.click(`${AP} .gr-row[data-k="dr|EVAL-A"] button[data-act="outcome"][data-v="promoted"]`);
  await p6.click(`${AP} button[data-act="outcome-yes"][data-id="EVAL-A"]`);
  const box = await until(() => p6.$eval(`${AP} .apg-life`, e => /EVAL-A \(Promoted on The Desk\): not hidden yet: EVAL-A has a position or working orders/.test(e.textContent) ? e.textContent : null).catch(() => null), 'EVAL-A\'s refusal shown');
  check(!!box && ((await control(LC_PORT, 'received')).types.accountArchive || 0) === a0, '1.40.0: a step ChartBridge would refuse is shown above the rows, nothing sent: ' + box);
  await p6.screenshot({ path: path.join(out, 'accounts-15-lifecycle-1366.png') });
  /* 1.40.0 (review): a Promoted eval in a group trade stays in its group (a group Close or Flatten still covers it) until it is flat
     with no working orders; the box says it waits; once flat it leaves by itself */
  await control(LC_PORT, 'elsewhere', { account: 'SIM-A', root: 'MNQ', side: 'buy', kind: 'market', qty: 1 });
  await until(async () => (await v3(LC_PORT)).accounts.list.some(a => a.name === 'SIM-A' && (a.positions || []).some(x => x.qty)), 'SIM-A long 1 MNQ');
  const ga = ((await control(LC_PORT, 'received')).groupMsgs || []).length;
  await p6.click(`${AP} button[data-act="drawer"][data-id="SIM-A"]`);
  await p6.click(`${AP} .gr-row[data-k="dr|SIM-A"] button[data-act="outcome"][data-v="promoted"]`);
  await p6.click(`${AP} button[data-act="outcome-yes"][data-id="SIM-A"]`);
  const wbox = await until(() => p6.$eval(`${AP} .apg-life`, e => /SIM-A \(Promoted on The Desk\): out of its group: waits until SIM-A is flat with no working orders/.test(e.textContent) ? e.textContent : null).catch(() => null), 'SIM-A waits until flat');
  await wait(500);
  const early = ((await control(LC_PORT, 'received')).groupMsgs || []).slice(ga).filter(m => m.type === 'accountGroup' && m.account === 'SIM-A');
  check(!!wbox && early.length === 0, '1.40.0: a Promoted member in a trade stays in its group, the box says it waits until flat, nothing sent: ' + wbox);
  await control(LC_PORT, 'elsewhere', { account: 'SIM-A', root: 'MNQ', side: 'sell', kind: 'market', qty: 1 });
  const lateA = await until(async () => ((await control(LC_PORT, 'received')).groupMsgs || []).slice(ga).find(m => m.type === 'accountGroup' && m.account === 'SIM-A'), 'SIM-A leaves Lucid once flat');
  check(lateA && lateA.group === null, '1.40.0: flat again: it leaves its group by itself: ' + JSON.stringify(lateA));
  // the accounts NinjaTrader no longer lists: a member and a follower that is on
  await control(LC_PORT, 'unlist-account', { name: 'SIM-C' });
  await control(LC_PORT, 'unlist-account', { name: 'SIM-F1' });
  const nl = await until(async () => { const r = await rows(p6, '.apg-nl-g'); return r.some(x => x.k === 'nl|SIM-C') && r.some(x => x.k === 'nl|SIM-F1') ? r : null; }, 'Not in NinjaTrader now');
  check(nl && /in Lucid/.test(nl.find(x => x.k === 'nl|SIM-C').text) && /copier follower \(on\)/.test(nl.find(x => x.k === 'nl|SIM-F1').text), '1.40.0 (audit 8): Not in NinjaTrader now lists the member (in Lucid) and the follower (on): ' + JSON.stringify(nl && nl.map(x => x.text)));
  check(!!(await p6.$(`${AP} [data-k="nl|SIM-C"] button[data-act="nl-leave"]`)) && !!(await p6.$(`${AP} [data-k="nl|SIM-F1"] button[data-act="nl-foff"]`)) && !!(await p6.$(`${AP} [data-k="nl|SIM-C"] button[data-act="outcome"]`)),
    '1.40.0: Remove from group, Turn follower off, and Blown and Promoted for the one with a prop account');
  await p6.screenshot({ path: path.join(out, 'accounts-16-not-listed-1366.png') });
  await p6.click(`${AP} button[data-act="nl-leave"][data-id="SIM-C"]`);
  await until(async () => !(await rows(p6, '.apg-nl-g')).some(x => x.k === 'nl|SIM-C'), 'SIM-C out of Lucid (and out of the section)');
  const rmc = ((await control(LC_PORT, 'received')).groupMsgs || []).filter(m => m.type === 'accountGroup' && m.account === 'SIM-C');
  check(rmc.length === 1 && rmc[0].group === null, '1.40.0: Remove from group: accountGroup with no group, and SIM-C leaves the section (ChartBridge\'s groups no longer hold it)');
  await p6.click(`${AP} button[data-act="nl-foff"][data-id="SIM-F1"]`);
  await until(() => p6.$(`${AP} button[data-act="nl-fremove"][data-id="SIM-F1"]`), 'Remove follower once it is off');
  await p6.click(`${AP} button[data-act="nl-fremove"][data-id="SIM-F1"]`);
  await until(async () => !(await rows(p6, '.apg-nl-g')).some(x => x.k === 'nl|SIM-F1'), 'SIM-F1 removed as a follower');
  check(!(await v3(LC_PORT)).copier.followers.some(f => f.account === 'SIM-F1'), '1.40.0: Turn follower off, then Remove follower: SIM-F1 is no follower on ChartBridge');
  check(await p6.evaluate(() => document.documentElement.scrollWidth <= innerWidth), 'no sideways scroll at 1366');
  await p6.setViewportSize({ width: 900, height: 768 }); await wait(400);
  /* the workspace's top bar is wider than 900 px of its own; the new rows must fit their panel */
  const fits = await p6.$eval(AP, e => { const R = e.getBoundingClientRect().right; return [...e.querySelectorAll('.apg-life, .apg-nl-g, .apg-nl-g .gr-row, .apg-nl-g button')].every(x => x.getBoundingClientRect().right <= R + 1); });
  check(fits, '1.40.0: at 900 px the box and the Not in NinjaTrader now rows fit inside the panel');
  await ctx6.close();
  }

  /* ================================================================ 3. ChartBridge 0.3.8: no v3 */
  console.log('ChartBridge 0.3.8 (no v3)');
  await startBridge(OLD_PORT, ['--trading', '--test-controls', '--data-037', '--version=0.3.8', '--test-pin=' + TEST_PIN]);
  const ctx3 = await browser.newContext({ viewport: { width: 1600, height: 900 } }).then(async c => { await c.addInitScript(() => { try { if (!localStorage.getItem('live-acc-open-v1')) localStorage.setItem('live-acc-open-v1', JSON.stringify({ sim: true, all: true })); } catch (e) { /* none */ } }); return c; });
  await ctx3.addInitScript(seed, [{ Acc: { panels: LAYOUT } }]);
  const p3 = await openWs(ctx3, OLD_PORT, 'Acc');
  await until(async () => /needs ChartBridge 0\.4\.0 or newer/.test(await p3.$eval(AP, e => e.textContent)), 'the Account page says it needs 0.4.0');
  const f3 = await p3.evaluate(() => window.workspace.accountFeed());
  check(f3 && f3.v3 === false && f3.open === false, 'no connection of its own with an older ChartBridge');
  const recv = await control(OLD_PORT, 'received');
  check(!recv.types.client, 'no client message sent to an older ChartBridge');
  const q3 = await quoteRows(p3);
  check(q3.map(r => r.root).join() === 'NQ,ES', 'the Quote board: NQ and ES only');
  await ctx3.close();
} catch (e) {
  fail('smoke threw: ' + (e && e.stack || e));
} finally {
  await browser.close();
  for (const b of bridges) b.kill();
}
console.log(errors.length ? `\n${errors.length} of ${checks} checks FAILED` : `\nall ${checks} checks passed`);
process.exit(errors.length ? 1 : 0);
