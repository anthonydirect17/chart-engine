// The Flow panel (a panel on the chart grid from 1.69.0: + Add panel, Flow; the reset build, item 13b) against the fake bridge (sample data, never market data): the
// page behind the PIN, the chart, the flow drawn over its candles, the five readouts, read only (the bridge receives only
// subscribe, ping, htf and weekProfile), one socket per instrument, the bars switcher, and the sample-data tag.
//   npm run smoke:flow        (FLOW_SMOKE_PORT; SHOTS=dir)
// Screenshots: flow-15m, flow-1h (.png in test/out).
import { chromium } from 'playwright';
import { spawn } from 'node:child_process';
import { fileURLToPath } from 'node:url';
import path from 'node:path';
import fs from 'node:fs';
import { TEST_PIN, enterPin } from './smoke-pin.mjs';

const root = path.resolve(path.dirname(fileURLToPath(import.meta.url)), '..');
const SHOTS = path.resolve(process.env.SHOTS || path.join(root, 'test', 'out'));
fs.mkdirSync(SHOTS, { recursive: true });
const PORT = +(process.env.FLOW_SMOKE_PORT || 8971);
const errors = [];
let checks = 0;
const fail = m => { errors.push(m); console.error('  FAIL ' + m); };
const check = (ok, m) => { checks++; if (!ok) fail(m); else console.log('  ok   ' + m); };
const sleep = ms => new Promise(r => setTimeout(r, ms));
const control = async (what, q, method) => (await fetch(`http://127.0.0.1:${PORT}/test/${what}?` + new URLSearchParams(q || {}), { method: method || 'POST' })).json();

const br = spawn(process.execPath, [path.join(root, 'test', 'fake-bridge.mjs'), String(PORT), '--live-first', '--delta-table', '--data-037', '--test-controls', '--test-pin=' + TEST_PIN], { stdio: ['ignore', 'pipe', 'inherit'] });
await new Promise((res, rej) => { br.stdout.once('data', res); br.once('exit', c => rej(new Error('bridge exited ' + c))); });
const browser = await chromium.launch(process.env.CHROMIUM_PATH ? { executablePath: process.env.CHROMIUM_PATH } : {});
try {
  const page = await browser.newPage({ viewport: { width: 1600, height: 900 }, deviceScaleFactor: 2 });
  page.on('pageerror', e => fail('page error: ' + e.message));
  let unlocked = false;   // before the PIN is typed, the pad's own status checks are refused (403): that is the PIN working
  page.on('console', m => { if (unlocked && m.type() === 'error' && !/favicon|ERR_CONNECTION_REFUSED/.test(m.text())) fail('console error: ' + m.text()); });
  // Anthony's own chart look (2026-12-08): Black and gold candles on a black ground, chosen on the chart page
  const LOOK = { up: '#D4B06A', down: '#B8B1A3', bg: '#000000' };
  await page.addInitScript(look => { try { if (!sessionStorage.getItem('flow-smoke-look')) { localStorage.setItem('live-colors-v1', JSON.stringify(look)); sessionStorage.setItem('flow-smoke-look', '1'); } } catch (e) { /* none */ } }, LOOK);
  await page.goto(`http://localhost:${PORT}/live/index.html`);
  await page.waitForSelector('.cb-pin #cbPinKeys:not([hidden])', { timeout: 15000 });
  check(await page.textContent('#cbPinTitle') === 'Enter PIN', 'behind the PIN');
  await enterPin(page, TEST_PIN);
  await page.waitForFunction(() => !document.querySelector('.cb-pin'), null, { timeout: 15000 });
  unlocked = true;
  check(await page.$('#wsFlow') === null, 'no Flow button in the top bar: Flow is a panel');
  // the default layout is full: close two of its charts to make room, as Anthony would
  for (let i = 0; i < 2; i++) await page.click('.ws-panel.chart:last-of-type [data-act="close"]').catch(async () => {
    const btns = await page.$$('.ws-panel.chart [data-act="close"]'); if (btns.length) await btns[btns.length - 1].click(); });
  const wsBefore = ((await control('received')).urls || []).filter(u => /\/ws/.test(u)).length;
  await page.click('#wsAdd');
  await page.click('#wsAddMenu [data-add="flow"]');
  await page.waitForFunction(() => document.querySelectorAll('.ws-panel .fl-side .fl-card').length === 5, null, { timeout: 30000 });
  check(true, 'Flow added from + Add panel: a panel on the grid');
  check(true, 'the five readouts are on screen');
  await page.waitForFunction(() => window.flowPanel && window.flowPanel.model() && window.flowPanel.model().sessions.length >= 2, null, { timeout: 30000 }).catch(() => null);
  await sleep(2500);
  const m = await page.evaluate(() => { const M = window.flowPanel.model(); return M && { sessions: M.sessions.map(s => [s.label, !!s.missing, !!s.sum, s.running]), naked: M.naked.length, cells: M.cells.length, control: !!M.control, boxes: M.boxes.map(b => b.state), ladder: M.ladder.map(x => x.move) }; });
  console.log('  model', JSON.stringify(m));
  check(m && m.sessions.length >= 3 && m.sessions.some(s => s[3]), 'the running session and the earlier ones from the week answer');
  check(m && m.sessions.some(s => s[1]), 'a session ChartBridge has no table for shows as missing (the fake lists one)');
  check(m && m.control, 'who is in control, from the delta table');
  check(m && m.cells > 0, 'where size traded, from the session table');
  // Anthony 2026-12-17: on Windows the side column's scrollbar takes about 17 px, and the control table's right columns were
  // cut off. Every row of it fits with a 20 px gutter taken from the side column.
  const ctlFit = await page.evaluate(() => {
    const side = document.querySelector('.fl-side'); if (!side) return null;
    const was = side.style.paddingRight; side.style.paddingRight = '20px';
    const rows = [...document.querySelectorAll('.fl-ctl')];
    const over = rows.filter(r => r.scrollWidth > r.clientWidth + 1).length;
    side.style.paddingRight = was;
    return { rows: rows.length, over };
  });
  check(ctlFit && ctlFit.rows >= 7 && ctlFit.over === 0, 'who is in control fits beside a Windows scrollbar (' + JSON.stringify(ctlFit) + ')');
  const titles = await page.$$eval('.fl-side .fl-t', a => a.map(x => x.textContent));
  check(JSON.stringify(titles) === JSON.stringify(['Value migration', 'Who is in control', 'Naked POCs', 'Where size traded', '60 and 240 minute boxes']), 'the readouts in order: ' + titles.join(', '));
  const painted = await page.evaluate(() => {
    const cv = document.querySelector('.fl-over'); if (!cv) return -1;
    const d = cv.getContext('2d').getImageData(0, 0, cv.width, cv.height).data;
    let n = 0; for (let i = 3; i < d.length; i += 4) if (d[i] > 0) n++;
    return n;
  });
  check(painted > 2000, 'the flow is drawn over the candles (' + painted + ' pixels)');
  check(await page.isVisible('[data-act="flsample"]'), 'the fake bridge: SAMPLE DATA is on screen');
  const rec = await control('received');
  const types = Object.keys(rec.types || {});
  check(types.includes('weekProfile'), 'the last sessions were asked for (weekProfile)');
  // on the chart page the bridge also gets the page's own messages (its accounts' auth): nothing that trades, and the Flow panel
  // sends only subscribe and weekProfile on the page's shared feed (flow.test.js holds its code to that)
  check(types.every(t => ['subscribe', 'ping', 'htf', 'weekProfile', 'auth'].includes(t)), 'read only: the bridge received only ' + types.join(', '));
  const ws = (rec.urls || []).filter(u => /\/ws/.test(u)).length;
  check(ws - wsBefore <= 1, 'the Flow panel opens at most its instrument\'s one socket on the shared feed (' + (ws - wsBefore) + ' new)');
  const theme = await page.evaluate(() => { try { return window.flowPanel && document.querySelector('.fl-chart .chart-live') ? JSON.parse(localStorage.getItem('live-colors-v1')) : null; } catch (e) { return null; } });
  check(theme && theme.up === LOOK.up && theme.bg === LOOK.bg, 'the chart page\'s saved colors are the ones it reads');
  const bgPx = await page.evaluate(() => { const c = document.querySelector('.fl-chart .ce-canvas'); const g = c.getContext('2d'); const d = g.getImageData(Math.floor(c.width * 0.02), Math.floor(c.height * 0.5), 1, 1).data; return [d[0], d[1], d[2]]; });
  check(bgPx[0] < 12 && bgPx[1] < 12 && bgPx[2] < 12, 'the chart is drawn on the chosen black ground (' + bgPx.join(',') + ')');
  await page.screenshot({ path: path.join(SHOTS, 'flow-15m.png') });
  await page.click('[data-act="fltf"] button[data-tf="h1"]');
  await sleep(4000);
  check(await page.evaluate(() => window.flowPanel.view().tf === 'h1'), 'the bars switch to 1 hour');
  await page.screenshot({ path: path.join(SHOTS, 'flow-1h.png') });
} finally {
  await browser.close();
  br.kill();
}
console.log(errors.length ? `\nFLOW SMOKE FAILED: ${errors.length} of ${checks}` : `\nflow smoke: all ${checks} checks passed`);
process.exit(errors.length ? 1 : 0);
