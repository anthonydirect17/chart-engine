// The Profile tool (the reset build, item 13c; Anthony 2026-12-08), in Chromium, on the workspace against the fake bridge
// (sample data only, never market data):
//   - the ring's Profile (top left) arms it on that chart; a drag across a move makes one: the histogram from the span's
//     left edge with the POC row bright gold, the lines and tags, the tag box (MOVE PROFILE ... ESTIMATED);
//   - ESTIMATED from the 1 minute bars: every contract of the span counted;
//   - it is never a drawing (none on the chart, none on the other chart, nothing saved), and never on the other chart;
//   - Escape, its x and a new one clear it; a reload has none;
//   - the EXACT hook (setMoveSource's exact, made-up rows for the whole span): the tag says EXACT.
//   npm run smoke:profile        (CHROMIUM_PATH=/path/to/chrome; PROFILE_SMOKE_PORT)
// Screenshots: profile-estimated, profile-exact, profile-workspace (.png in test/out).
import { chromium } from 'playwright';
import { spawn } from 'node:child_process';
import { fileURLToPath } from 'node:url';
import path from 'node:path';
import fs from 'node:fs';
import { TEST_PIN, enterPin } from './smoke-pin.mjs';

const root = path.resolve(path.dirname(fileURLToPath(import.meta.url)), '..');
const out = path.join(root, 'test', 'out');
fs.mkdirSync(out, { recursive: true });
const PORT = +(process.env.PROFILE_SMOKE_PORT || 8976);
const ORIGIN = 'http://localhost:' + PORT;
const errors = [];
let checks = 0;
const fail = m => { errors.push(m); console.error('  FAIL ' + m); };
const check = (ok, m) => { checks++; if (!ok) fail(m); else console.log('  ok   ' + m); };
const wait = ms => new Promise(r => setTimeout(r, ms));
async function until(fn, what, ms) {
  const end = Date.now() + (ms || 15000);
  for (;;) { let v = null; try { v = await fn(); } catch (e) { v = null; } if (v) return v; if (Date.now() > end) { fail('timed out: ' + what); return null; } await wait(100); }
}
const LAYOUT = { Main: { panels: [
  { id: 'c1', type: 'chart', root: 'NQ', tf: 'm1', x: 0, y: 0, w: 8, h: 6 },
  { id: 'c2', type: 'chart', root: 'NQ', tf: 'm5', x: 8, y: 0, w: 4, h: 6 }] } };

const bridge = spawn(process.execPath, [path.join(root, 'test', 'fake-bridge.mjs'), String(PORT), '--v3', '--data-037', '--test-pin=' + TEST_PIN], { stdio: ['ignore', 'pipe', 'inherit'] });
await new Promise((res, rej) => { bridge.stdout.once('data', res); bridge.once('exit', c => rej(new Error('bridge exited ' + c))); });
const browser = await chromium.launch(process.env.CHROMIUM_PATH ? { executablePath: process.env.CHROMIUM_PATH } : {});

const C = (page, id) => ({
  mp: () => page.evaluate(i => window.workspace.chart(i).moveProfile(), id),
  tool: () => page.evaluate(i => window.workspace.chart(i).getTool(), id),
  drawings: () => page.evaluate(i => window.workspace.chart(i).getDrawings().length, id),
  xOf: i => page.evaluate(([c, k]) => window.workspace.chart(c).barToX(k), [id, i]),
  bars: () => page.evaluate(i => window.workspace.chart(i).bars().map(b => ({ t: b.t, h: b.h, l: b.l, v: b.v })), id),
  box: () => page.evaluate(i => { const r = document.querySelector(`.ws-panel[data-id="${i}"] canvas.ce-canvas`).getBoundingClientRect(); return { x: r.x, y: r.y, w: r.width, h: r.height }; }, id),
  panel: () => page.evaluate(i => { const r = document.querySelector(`.ws-panel[data-id="${i}"]`).getBoundingClientRect(); return { x: r.x, y: r.y, width: r.width, height: r.height }; }, id),
  xbox: () => page.evaluate(i => window.workspace.chart(i).moveProfileBox(), id),
});
/* pixels of the POC's bright gold (#E2C687) on a chart's canvas */
const goldPixels = (page, id) => page.evaluate(i => {
  const c = document.querySelector(`.ws-panel[data-id="${i}"] canvas.ce-canvas`), d = c.getContext('2d').getImageData(0, 0, c.width, c.height).data;
  let n = 0; for (let k = 0; k < d.length; k += 4) if (Math.abs(d[k] - 0xE2) < 10 && Math.abs(d[k + 1] - 0xC6) < 10 && Math.abs(d[k + 2] - 0x87) < 12) n++;
  return n;
}, id);

try {
  const ctx = await browser.newContext({ viewport: { width: 1600, height: 900 }, deviceScaleFactor: 1 });
  await ctx.route(/fonts\.(googleapis|gstatic)\.com/, r => r.abort());
  await ctx.addInitScript(l => { try { if (!localStorage.getItem('live-workspace-v1')) localStorage.setItem('live-workspace-v1', JSON.stringify({ v: 1, layouts: l })); } catch (e) { /* blocked */ } }, LAYOUT);
  const page = await ctx.newPage();
  page.on('pageerror', e => fail('page error: ' + e.message));
  const load = async () => {
    await page.goto(`${ORIGIN}/live/?layout=Main`);
    await page.waitForSelector('.cb-pin-key', { timeout: 15000 }); await enterPin(page, TEST_PIN);
    await page.waitForFunction(() => document.getElementById('wsConn').classList.contains('live'), null, { timeout: 40000 });
    await until(() => page.evaluate(() => ['c1', 'c2'].every(i => window.workspace.chart(i) && window.workspace.chart(i).bars().length > 60)), 'both charts have bars');
    await wait(1500);
  };
  await load();
  const c1 = C(page, 'c1'), c2 = C(page, 'c2');
  const storeBefore = await page.evaluate(() => JSON.stringify(Object.keys(localStorage).sort().map(k => [k, localStorage.getItem(k)])));
  const drawn0 = [await c1.drawings(), await c2.drawings()];

  /* 1. the ring's Profile, then a drag across a move */
  const bx = await c1.box();
  await page.mouse.move(bx.x + bx.w * 0.5, bx.y + bx.h * 0.4); await page.mouse.down({ button: 'middle' }); await page.mouse.up({ button: 'middle' }); await wait(200);
  check(await page.isVisible('#wsRing [data-ring="profile"]'), 'the ring offers Profile');
  await page.click('#wsRing [data-ring="profile"]');
  check(await c1.tool() === 'profile' && await c2.tool() === null, 'Profile armed on that chart only');
  const bars = await c1.bars(), n = bars.length, i0 = n - 70, i1 = n - 30;
  const xa = bx.x + await c1.xOf(i0), xb = bx.x + await c1.xOf(i1), y = bx.y + bx.h * 0.55;
  await page.mouse.move(xa, y); await page.mouse.down(); await page.mouse.move((xa + xb) / 2, y + 20, { steps: 5 }); await page.mouse.move(xb, y - 10, { steps: 5 }); await page.mouse.up();
  await wait(300);
  let m = await c1.mp();
  check(!!m, 'a drag across the move makes one');
  check(m && m.from === bars[i0].t && m.to === bars[i1].t + 60, 'its span: whole bars, the first bar\'s start to the last bar\'s end (' + (m && [m.from, m.to]) + ')');
  check(await c1.tool() === null, 'the tool is off after one');
  check(m && m.exact === false, 'ESTIMATED (no EXACT source on this page yet)');
  const want = bars.slice(i0, i1 + 1).reduce((s, b) => s + b.v, 0);
  check(m && Math.abs(m.total - want) < 1e-6, 'every contract of the span counted from the 1 minute bars (' + (m && m.total) + ' of ' + want + ')');
  const hi = Math.max(...bars.slice(i0, i1 + 1).map(b => b.h)), lo = Math.min(...bars.slice(i0, i1 + 1).map(b => b.l));
  check(m && m.high === hi && m.low === lo && m.points === Math.round((hi - lo) / 0.25) * 0.25, 'the move high to low (' + (m && m.points) + ' pts)');
  check(m && m.val <= m.poc && m.poc <= m.vah, 'the POC inside the value area');
  check(await goldPixels(page, 'c1') > 200, 'the POC drawn in bright gold (' + await goldPixels(page, 'c1') + ' pixels)');
  check(await c2.mp() === null && await goldPixels(page, 'c2') === 0, 'never on the other chart');
  check((await c1.drawings()) === drawn0[0] && (await c2.drawings()) === drawn0[1], 'never a drawing, on either chart');
  const storeAfter = await page.evaluate(() => JSON.stringify(Object.keys(localStorage).sort().map(k => [k, localStorage.getItem(k)])));
  check(!/MOVE|moveProfile|"profile"/.test(storeAfter.replace(storeBefore, '')) && !/"type":"profile"/.test(storeAfter), 'nothing of it saved in this browser');
  await page.mouse.move(bx.x + 10, bx.y + 10);
  await wait(200);
  await page.screenshot({ path: path.join(out, 'profile-workspace.png') });
  await page.screenshot({ path: path.join(out, 'profile-estimated.png'), clip: await c1.panel() });

  /* 2. Escape, its x, a new one */
  await page.keyboard.press('Escape'); await wait(150);
  check(await c1.mp() === null, 'Escape clears it');
  const draw = async (a, b) => {
    await page.mouse.move(bx.x + bx.w * 0.5, bx.y + bx.h * 0.4); await page.mouse.down({ button: 'middle' }); await page.mouse.up({ button: 'middle' }); await wait(150);
    await page.click('#wsRing [data-ring="profile"]');
    const xa2 = bx.x + await c1.xOf(a), xb2 = bx.x + await c1.xOf(b);
    await page.mouse.move(xa2, y); await page.mouse.down(); await page.mouse.move(xb2, y, { steps: 6 }); await page.mouse.up(); await wait(250);
  };
  await draw(n - 50, n - 20);
  const x = await c1.xbox();
  check(!!(x && x.x), 'its x is drawn');
  await page.mouse.click(bx.x + x.x.x + x.x.w / 2, bx.y + x.x.y + x.x.h / 2); await wait(150);
  check(await c1.mp() === null, 'its x clears it');
  await draw(n - 80, n - 60);
  const first = await c1.mp();
  await draw(n - 40, n - 25);
  const second = await c1.mp();
  check(first && second && second.from === bars[n - 40].t, 'drawing a new one replaces it');

  /* 3. the EXACT hook, with made-up rows for the whole span */
  // made-up rows over the span's own range (a bell around 60% of it), never market data
  await page.evaluate(() => window.workspace.chart('c1').setMoveSource({ exact: span => {
    const bs = window.workspace.chart('c1').bars().filter(b => b.t >= span.from && b.t < span.to), rows = [];
    const lo = Math.min(...bs.map(b => b.l)), hi = Math.max(...bs.map(b => b.h)), n = Math.round((hi - lo) / 0.25), top = n * 0.6;
    for (let k = 0; k <= n; k++) rows.push([lo + k * 0.25, Math.round(300 * Math.exp(-(k - top) * (k - top) / (2 * Math.pow(n / 6, 2)))) + 4]);
    return Promise.resolve({ whole: true, rows });
  } }));
  await draw(n - 45, n - 15);
  await until(async () => { const q = await c1.mp(); return q && q.exact; }, 'EXACT once the page answers', 3000);
  m = await c1.mp();
  check(m && m.exact === true, 'a whole answer from the page: EXACT (' + (m && m.total) + ' contracts, POC ' + (m && m.poc) + ')');
  await page.mouse.move(bx.x + 10, bx.y + 10); await wait(200);
  await page.screenshot({ path: path.join(out, 'profile-exact.png'), clip: await c1.panel() });

  /* 4. a reload: gone */
  await load();
  check(await C(page, 'c1').mp() === null, 'gone on reload');
  await ctx.close();
} catch (e) {
  fail('smoke threw: ' + (e && e.stack || e));
} finally {
  await browser.close();
  bridge.kill();
}
if (errors.length) { console.error('FAIL (' + errors.length + ' of ' + checks + ')\n' + errors.join('\n')); process.exit(1); }
console.log('profile smoke: ok (' + checks + ' checks)');
