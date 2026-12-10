// The Agents panel, a view into Legion (chart 1.69.0; Anthony, structure review 2026-12-09, item 11; the plain cards he chose on
// 2026-12-10), against the fake bridge (its /diag names Legion: --legion-url) and a fake Legion made up here that answers GET
// /api/glance with a SAMPLE glance (made-up PCs, bots, accounts and numbers: no real PC, account or trade) and CORS as Legion's
// own (the chart page's localhost origin only). Every screenshot carries a "SAMPLE DATA" tag put on the page by this smoke.
//   npm run smoke:agents        (CHROMIUM_PATH=/path/to/chrome; SHOTS_DIR=dir for copies)
// Checks: + Add panel's Agents makes the cards; one card per running bot with its name, PC and lane, account chips, the mode,
// positions (side, size, average) and its day, the total line and each PC's feed age; a quiet PC's cards greyed; "Open Legion" a
// real link to ChartBridge's Legion address, a new window; Legion's address read from /diag; one GET every 2 s, with the page's
// own Origin, no credentials, never two at once, and none while the panel is not shown (another panel maximized over it, the
// window in the background); "Cannot reach the server" (the last answer kept, greyed); "Nothing runs"; "Legion is not set on this
// PC's ChartBridge"; no button in the panel and nothing sent to ChartBridge. Screenshots test/out/legion-glance-*.png.
import { chromium } from 'playwright';
import { spawn } from 'node:child_process';
import { fileURLToPath } from 'node:url';
import http from 'node:http';
import path from 'node:path';
import fs from 'node:fs';
import { TEST_PIN, enterPin } from './smoke-pin.mjs';

const root = path.resolve(path.dirname(fileURLToPath(import.meta.url)), '..');
const PORT = +(process.env.GLANCE_SMOKE_PORT || 8835), LP = PORT + 41;
const out = path.join(root, 'test', 'out');
fs.mkdirSync(out, { recursive: true });
const SHOTS = process.env.SHOTS_DIR || '';
if (SHOTS) fs.mkdirSync(SHOTS, { recursive: true });
const errors = [];
let checks = 0;
const fail = m => { errors.push(m); console.error('  FAIL ' + m); };
const check = (ok, m) => { checks++; if (!ok) fail(m); else console.log('  ok   ' + m); return ok; };
const wait = ms => new Promise(r => setTimeout(r, ms));
const until = async (fn, what, ms) => { const end = Date.now() + (ms || 10000); for (;;) { let v = null; try { v = await fn(); } catch (e) { v = null; } if (v) return v; if (Date.now() > end) { fail('timed out: ' + what); return null; } await wait(100); } };

/* ------------------------------------------------------------------ the fake Legion: a SAMPLE glance, CORS as legion/glance.py */
const acct = (name, pnl, pos, extra) => Object.assign({ name, source: 'broker', sim: false, listed: true, positions: pos || [], pnl_today: pnl, realized: pnl, open: 0, why: pnl == null ? 'NinjaTrader gave no P&L today' : null }, extra || {});
const long = (root, size, avg) => ({ root, side: 'long', size, avg });
const short = (root, size, avg) => ({ root, side: 'short', size, avg });
function sample() {
  return {
    format: 'legion.glance/1', now: Date.now() / 1000,
    pcs: [{ name: 'SAMPLE-WORK', version: '0.8.1', age_s: 1.2, stale: false, why: null, idle: 2 }, { name: 'SAMPLE-HOME', version: '0.8.1', age_s: 48, stale: true, why: 'no feed from SAMPLE-HOME', idle: 0 }],
    bots: [
      { pc: 'SAMPLE-WORK', kind: 'agent', id: 'a1', name: 'Sample Opening Fade', lane: { name: 'Eval lane A', stage: 'Eval' }, state: 'auto', connected: true, stand_down: null, stale: false, source: 'broker',
        accounts: [acct('SAMPLE-EVAL-01', 212.5, [long('MNQ', 4, 21034.25)]), acct('SAMPLE-EVAL-02', 187.0, [long('MNQ', 4, 21034.5)])], accounts_more: 0, pnl_today: 399.5, pnl_why: null },
      { pc: 'SAMPLE-WORK', kind: 'agent', id: 'a2', name: 'Sample Value Break', lane: { name: 'Funded lane A', stage: 'Funded' }, state: 'auto', connected: true, stand_down: null, stale: false, source: 'broker',
        accounts: [acct('SAMPLE-FUNDED-01', -142.0, [short('NQ', 1, 21061.0)])], accounts_more: 0, pnl_today: -142.0, pnl_why: null },
      { pc: 'SAMPLE-WORK', kind: 'agent', id: 'a3', name: 'Sample Range Rider', lane: { name: 'Eval lane B', stage: 'Eval' }, state: 'shadow', connected: true, stand_down: null, stale: false, source: 'broker',
        accounts: [acct('SAMPLE-EVAL-03', 0, []), acct('SAMPLE-EVAL-04', null, [])], accounts_more: 0, pnl_today: null, pnl_why: 'not known for SAMPLE-EVAL-04' },
      { pc: 'SAMPLE-WORK', kind: 'agent', id: 'a4', name: 'Sample Late Fade', lane: null, state: 'off', connected: false, stand_down: 'the day\'s loss stop', stale: false, source: 'broker',
        accounts: [acct('SAMPLE-SOLO-01', -310.25, [], { sim: true })], accounts_more: 0, pnl_today: -310.25, pnl_why: null },
      { pc: 'SAMPLE-HOME', kind: 'bot', id: 'bot', name: 'Sample Personal Bot', lane: null, state: 'shadow', connected: true, stand_down: null, stale: true, source: 'own',
        accounts: [acct('SAMPLE-PERSONAL', 45.0, [], { source: 'own', open: null })], accounts_more: 0, pnl_today: 45.0, pnl_why: null },
    ],
    bots_more: 0,
    total: { pnl_today: -7.75, accounts: 5, not_known: 1, bots: 5, auto: 2, stale_pcs: 1 },
  };
}
const legion = { mode: 'cards', log: [], open: 0, maxOpen: 0 };
const ORIGIN = /^http:\/\/(localhost|127\.0\.0\.1):[0-9]{1,5}$/;
const srv = http.createServer((req, res) => {
  const origin = req.headers.origin || '';
  legion.log.push({ t: Date.now(), method: req.method, url: req.url, origin, cookie: !!req.headers.cookie });
  if (legion.mode === 'down') { req.socket.destroy(); return; }
  legion.open++; legion.maxOpen = Math.max(legion.maxOpen, legion.open);
  setTimeout(() => {
    legion.open--;
    const h = { 'Content-Type': 'application/json', 'Cache-Control': 'no-store', Vary: 'Origin' };
    if (ORIGIN.test(origin)) h['Access-Control-Allow-Origin'] = origin;
    if (req.method !== 'GET' || req.url !== '/api/glance') { res.writeHead(404, h); res.end('not here'); return; }
    const g = sample();
    if (legion.mode === 'empty') { g.bots = []; g.total = { pnl_today: null, accounts: 0, not_known: 0, bots: 0, auto: 0, stale_pcs: 0 }; g.pcs.forEach(p => { p.stale = false; p.why = null; p.age_s = 2; }); }
    res.writeHead(200, h); res.end(JSON.stringify(g));
  }, 150);
});
await new Promise(r => srv.listen(LP, '127.0.0.1', r));
const LEGION = `http://127.0.0.1:${LP}`;
const glances = () => legion.log.filter(x => x.url === '/api/glance');

const bridge = spawn(process.execPath, [path.join(root, 'test', 'fake-bridge.mjs'), String(PORT), '--v3', '--trading', '--test-controls', '--agents=demo',
  '--test-pin=' + TEST_PIN, '--legion-url=' + LEGION], { stdio: ['ignore', 'pipe', 'inherit'] });
await new Promise(r => bridge.stdout.once('data', r));
const browser = await chromium.launch(process.env.CHROMIUM_PATH ? { executablePath: process.env.CHROMIUM_PATH } : {});
const PANEL = '.ws-panel.agents';
const LABEL = 'SAMPLE DATA: a made-up Legion answer, not real bots, accounts or trades';
const LAYOUT = { v: 1, layouts: { Accounts: { panels: [{ id: 'ap', type: 'accounts', x: 0, y: 0, w: 12, h: 3 }, { id: 'tk', type: 'ticket', x: 9, y: 3, w: 3, h: 3 }] } } };
async function open(ctx) {
  await ctx.route(/fonts\.(googleapis|gstatic)\.com/, r => r.abort());
  await ctx.addInitScript(layout => {
    window.__sent = [];
    const send = WebSocket.prototype.send;
    WebSocket.prototype.send = function (d) { try { const m = JSON.parse(d); if (['order', 'change', 'cancel', 'flatten', 'plan', 'groupOrder'].includes(m.type) || /^(agent|bot)[A-Z]/.test(m.type || '')) window.__sent.push(m); } catch (e) { /* not JSON */ } return send.call(this, d); };
    try { if (!localStorage.getItem('live-workspace-v1')) localStorage.setItem('live-workspace-v1', JSON.stringify(layout)); } catch (e) { /* blocked */ }
  }, LAYOUT);
  const p = await ctx.newPage();
  p.on('pageerror', e => fail('pageerror: ' + e.message));
  await p.goto(`http://localhost:${PORT}/live/?layout=Accounts`);
  await p.waitForSelector('.cb-pin-key', { timeout: 15000 }); await enterPin(p, TEST_PIN);
  await p.waitForFunction(() => document.getElementById('wsConn').classList.contains('live'), null, { timeout: 40000 });
  return p;
}
async function shot(p, name, panelOnly) {
  await p.evaluate(t => { const h = document.querySelector('.ws-panel.agents .ws-head'); if (h && !h.querySelector('.smoke-sample')) { const s = document.createElement('span'); s.className = 'smoke-sample'; s.textContent = t; s.style.cssText = 'font:10.5px var(--ws-mono);color:#FFC266;border:1px dashed #FFC266;padding:1px 6px;border-radius:3px;margin-left:8px;white-space:nowrap;overflow:hidden;text-overflow:ellipsis;min-width:0'; h.insertBefore(s, h.querySelector('.ws-fill')); } }, LABEL);
  await p.evaluate(() => { const b = document.getElementById('wsAlertClose'); if (b && b.offsetParent) b.click(); });   // the fake bridge's own alerts, not this panel's
  const file = path.join(out, name);
  if (panelOnly) await p.locator(PANEL).screenshot({ path: file }); else await p.screenshot({ path: file });
  if (SHOTS) fs.copyFileSync(file, path.join(SHOTS, name));
}
try {
  const ctx = await browser.newContext({ viewport: { width: 1906, height: 1014 } });
  const p = await open(ctx);
  check(glances().length === 0, 'no panel, no read of Legion');
  await p.click('#wsAdd');
  check((await p.$eval('#wsAddMenu [data-add="agents"]', b => b.textContent)) === 'Agents', '+ Add panel offers Agents');
  await p.click('#wsAddMenu [data-add="agents"]');
  await until(() => p.$$eval(PANEL + ' .lg-card', c => c.length === 5), 'five cards from the sample glance', 15000);
  check(await p.$eval(PANEL + ' .ws-name', e => e.textContent) === 'Agents', 'the panel keeps its name, Agents');
  check(await p.$eval(PANEL + ' .ws-head .ws-acct', e => e.textContent) === 'read only, from Legion', 'its header says read only, from Legion');
  const cards = await p.$$eval(PANEL + ' .lg-card', cs => cs.map(c => ({ name: c.querySelector('.lg-name').textContent, mode: c.querySelector('.lg-mode').textContent, where: c.querySelector('.lg-where').textContent,
    chips: [...c.querySelectorAll('.lg-chip')].map(x => x.textContent), pos: [...c.querySelectorAll('.lg-pos')].map(x => x.textContent), day: c.querySelector('.lg-day b').textContent, stale: c.classList.contains('stale') })));
  const fade = cards.find(c => c.name === 'Sample Opening Fade');
  check(fade && fade.mode === 'Auto' && fade.where === 'SAMPLE-WORK · Eval lane A (Eval)', 'a card: its name, mode, PC and lane: ' + JSON.stringify(fade && [fade.mode, fade.where]));
  check(fade && fade.chips.join(',') === 'SAMPLE-EVAL-01,SAMPLE-EVAL-02', 'its account chips by their names (sample names)');
  check(fade && fade.pos[0] === 'Long 4 MNQ @ 21,034.25', 'its position: side, size, average: ' + (fade && fade.pos[0]));
  check(fade && fade.day === '+$399.50', 'its day: ' + (fade && fade.day));
  const brk = cards.find(c => c.name === 'Sample Value Break');
  check(brk && brk.pos[0] === 'Short 1 NQ @ 21,061.00' && brk.day === '-$142.00', 'a short and a losing day');
  const rr = cards.find(c => c.name === 'Sample Range Rider');
  check(rr && rr.mode === 'Shadow' && rr.day === 'not known', 'Shadow; a day not known says so, never a guess');
  const late = cards.find(c => c.name === 'Sample Late Fade');
  check(late && late.mode === 'Off' && late.chips[0] === 'SAMPLE-SOLO-01Sim', 'Off; a Sim account marked');
  const bot = cards.find(c => c.name === 'Sample Personal Bot');
  check(bot && bot.stale && bot.where === 'SAMPLE-HOME · personal bot', 'a quiet PC\'s card greyed');
  const colors = await p.evaluate(() => {
    const c = s => getComputedStyle(document.querySelector(s)).color;
    return { long: c('.lg-side.long'), short: c('.lg-side.short'), up: c('.lg-card .lg-pnl.up'), dn: c('.lg-card .lg-pnl.dn'), auto: getComputedStyle(document.querySelector('.lg-mode.auto')).backgroundImage };
  });
  check(colors.long === colors.up && colors.short === colors.dn && colors.long !== colors.short, 'green and red only for the side and P&L: ' + JSON.stringify(colors));
  check(/gradient/.test(colors.auto), 'Auto in gold');
  const total = await p.$eval(PANEL + ' .lg-total', e => e.textContent);
  check(/^Today-\$7\.755 accounts, not known for 15 bots, 2 in Auto$/.test(total), 'the total line: ' + total);
  const pcs = await p.$$eval(PANEL + ' .lg-pc', es => es.map(e => [e.textContent, e.classList.contains('warn')]));
  check(pcs.length === 2 && /^SAMPLE-WORK \d+s$/.test(pcs[0][0]) && /^SAMPLE-HOME no feed \d+s$/.test(pcs[1][0]) && pcs[1][1], 'each PC\'s feed age, a quiet one in amber: ' + JSON.stringify(pcs));
  const link = await p.$eval(PANEL + ' a.lg-open', a => ({ href: a.getAttribute('href'), target: a.target, rel: a.rel, text: a.textContent, hidden: a.hidden }));
  check(link.href === LEGION + '/' && link.target === '_blank' && /noopener/.test(link.rel) && link.text === 'Open Legion' && !link.hidden, '"Open Legion" a real link to ChartBridge\'s Legion address, a new window: ' + JSON.stringify(link));
  check((await p.$$(PANEL + ' .ws-body button')).length === 0, 'no button in the panel: nothing that acts');
  const g0 = glances();
  check(g0.every(x => x.method === 'GET' && x.origin === `http://localhost:${PORT}` && !x.cookie), 'GET with the page\'s own origin and no credentials: ' + JSON.stringify(g0[0]));
  await shot(p, 'legion-glance-page-1906.png');
  await shot(p, 'legion-glance-cards-1906.png', true);
  /* one poll every 2 s, never two at once */
  const n0 = glances().length; await wait(8200); const n1 = glances().length;
  check(n1 - n0 >= 3 && n1 - n0 <= 5, 'one read every 2 s while shown (' + (n1 - n0) + ' in 8 s)');
  check(legion.maxOpen === 1, 'never two reads at once');
  check(legion.log.filter(x => x.url !== '/api/glance').length === 0, 'Legion is asked only for the glance');
  /* not shown: another panel maximized over it, then the window in the background */
  await p.$eval('.ws-panel.accounts [data-act="max"]', b => b.click());
  await wait(600); const m0 = glances().length; await wait(5000); const m1 = glances().length;
  check(m1 === m0, 'no read while another panel is maximized over it (' + (m1 - m0) + ')');
  await p.$eval('.ws-panel.accounts [data-act="max"]', b => b.click());
  await until(async () => glances().length > m1, 'reads again once shown', 5000);
  await p.evaluate(() => { Object.defineProperty(document, 'hidden', { configurable: true, get: () => true }); document.dispatchEvent(new Event('visibilitychange')); });
  await wait(600); const h0 = glances().length; await wait(5000); const h1 = glances().length;
  check(h1 === h0, 'no read while the window is in the background (' + (h1 - h0) + ')');
  await p.evaluate(() => { delete document.hidden; document.dispatchEvent(new Event('visibilitychange')); });
  await until(async () => glances().length > h1, 'reads again in front', 5000);
  /* the server not reachable: the last answer kept, greyed, with the words */
  legion.mode = 'down';
  await until(() => p.$eval(PANEL + ' .lg-msg', e => !e.hidden && e.querySelector('b').textContent === 'Cannot reach the server'), '"Cannot reach the server"', 12000);
  check(await p.$eval(PANEL + ' .lg-cards', e => e.classList.contains('old') && e.children.length === 5), 'the last answer kept, greyed');
  await shot(p, 'legion-glance-unreachable-1906.png', true);
  legion.mode = 'empty';
  await until(() => p.$eval(PANEL + ' .lg-empty', e => !e.hidden && /^Nothing runs: no bot is placed or connected on SAMPLE-WORK, SAMPLE-HOME\.$/.test(e.textContent)), '"Nothing runs"', 12000);
  check(await p.$eval(PANEL + ' .lg-msg', e => e.hidden), 'reachable again: the warning goes');
  await shot(p, 'legion-glance-empty-1906.png', true);
  legion.mode = 'cards';
  await until(() => p.$$eval(PANEL + ' .lg-card', c => c.length === 5), 'the cards back', 8000);
  /* a narrow window: the cards wrap, no side scroll in the panel */
  await p.setViewportSize({ width: 1100, height: 900 }); await wait(2500);
  const sw = await p.$eval(PANEL + ' .lg-cards', e => e.scrollWidth - e.clientWidth);
  check(sw <= 0, 'narrow: the cards wrap, no side scroll (' + sw + ')');
  await shot(p, 'legion-glance-narrow-1100.png', true);
  check((await p.evaluate(() => window.__sent.length)) === 0, 'nothing sent to ChartBridge: no order and no agent or bot message');
  const st = await p.evaluate(() => window.workspace.agentsGlance());
  check(st && st.running && st.base === LEGION && st.diags >= 1, 'the panel\'s state: ' + JSON.stringify(st && { base: st.base, polls: st.polls, diags: st.diags }));
  /* closing the panel stops the poller */
  await p.$eval(PANEL + ' [data-act="close"]', b => b.click());
  await wait(600); const c0 = glances().length; await wait(4500);
  check(glances().length === c0, 'the panel closed: no more reads');
  await ctx.close();

  /* Legion not set on this PC's ChartBridge: /diag's legion off (as ChartBridge 0.8.0 says it with no legion line) */
  const ctx2 = await browser.newContext({ viewport: { width: 1906, height: 1014 } });
  await ctx2.route(/\/diag$/, async r => { const res = await r.fetch(); const j = await res.json(); j.legion = { on: false, url: '', state: 'off', why: 'config.txt names no legion', lastOk: null, sent: 0, failed: 0, held: 0 }; r.fulfill({ response: res, json: j }); });
  const before = glances().length;
  const q = await open(ctx2);
  await q.click('#wsAdd'); await q.click('#wsAddMenu [data-add="agents"]');
  await until(() => q.$eval(PANEL + ' .lg-msg b', e => e.textContent === 'Legion is not set on this PC\'s ChartBridge'), '"Legion is not set on this PC\'s ChartBridge"', 12000);
  check(await q.$eval(PANEL + ' a.lg-open', a => a.hidden), 'no link while Legion is not set');
  await wait(3000);
  check(glances().length === before, 'Legion is never asked while it is not set');
  await shot(q, 'legion-glance-notset-1906.png', true);
  await ctx2.close();
} catch (e) {
  fail('error: ' + (e && e.stack || e));
} finally {
  await browser.close();
  bridge.kill();
  srv.close();
}
console.log(errors.length ? `\n${errors.length} of ${checks} checks failed` : `\nall ${checks} checks passed`);
process.exit(errors.length ? 1 : 0);
