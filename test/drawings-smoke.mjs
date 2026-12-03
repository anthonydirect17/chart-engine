// Drawings per chart (chart 1.66.0, Anthony 2026-12-03: "moving a drawing on one chart, does not move it on the others ...
// what about the layer system we had, where we can turn on or off the drawing set per chart individually"), in Chromium,
// against the fake bridge and a made-up Desk served here (sample data and made-up drawings only):
//   - at the upgrade (a layout with no layers of its own) every named set The Desk shows is on, on both charts; a plain
//     drawing ("This chart only", Anthony 2026-12-03) only on the timeframe it was drawn on (NQ 1 min here, not NQ 1 hour);
//   - a price line of a named set dragged on the NQ 1 min chart moves on the NQ 1 hour chart at once (no read between);
//   - a drawing moved on "another PC" (The Desk changed here) shows within one poll (5 s);
//   - My levels from the pane's "..." menu and from the Indicators menu; 1.66.1: a selected drawing's set chip (its list, a new
//     set) and Sets (the ring's middle) switching a set on one chart;
//   - an HTF zone drawn on the 1 hour chart in a new layer shows there only; HTF pivots off on the 1 min chart only;
//   - the ring's Clear: every layer off on that chart only, nothing deleted; the layers kept with the layout over a reload;
//   - the fill hover: a fill with a tag, one without ("No tag on The Desk for this fill") and an older Desk (404); the click
//     fix lists the levels in the zone (levels_in_zone) and sends {exec_id, play, level}.
//   npm run smoke:drawings        (CHROMIUM_PATH=/path/to/chrome; DRAWINGS_SMOKE_PORT, DRAWINGS_SMOKE_DESK)
import { chromium } from 'playwright';
import { spawn } from 'node:child_process';
import { fileURLToPath } from 'node:url';
import http from 'node:http';
import path from 'node:path';
import fs from 'node:fs';
import { TEST_PIN, enterPin, ticketOnSim101 } from './smoke-pin.mjs';

const root = path.resolve(path.dirname(fileURLToPath(import.meta.url)), '..');
const out = path.join(root, 'test', 'out');
fs.mkdirSync(out, { recursive: true });
const PORT = +(process.env.DRAWINGS_SMOKE_PORT || 8986);
const DESK = +(process.env.DRAWINGS_SMOKE_DESK || 8987);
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
  { id: 'c1', type: 'chart', root: 'NQ', tf: 'm1', x: 0, y: 0, w: 5, h: 6 },
  { id: 'c2', type: 'chart', root: 'NQ', tf: 'h1', x: 5, y: 0, w: 5, h: 6 },
  { id: 'tk', type: 'ticket', x: 10, y: 0, w: 2, h: 6 }] } };

/* ---------------- a made-up Desk: the drawings and the setup tags, CORS for the page's origin only */
const desk = { drawings: [], layers: [], gets: 0, puts: [], retires: [], layerPuts: 0, tags: 'ok', fixes: [] };
const deskServer = http.createServer((req, res) => {
  const o = req.headers.origin;
  const cors = o === ORIGIN ? { 'Access-Control-Allow-Origin': o, 'Access-Control-Allow-Methods': 'GET, PUT, POST', 'Access-Control-Allow-Headers': 'Content-Type', Vary: 'Origin' } : {};
  const send = (code, body) => { res.writeHead(code, Object.assign({ 'Content-Type': 'application/json' }, cors)); res.end(JSON.stringify(body)); };
  if (req.method === 'OPTIONS') { res.writeHead(204, cors); return res.end(); }
  const u = new URL(req.url, 'http://x');
  let raw = '';
  req.on('data', d => { raw += d; });
  req.on('end', () => {
    const body = raw ? JSON.parse(raw) : null;
    if (u.pathname === '/api/chart-drawings' && req.method === 'GET') { desk.gets++; return send(200, { market: 'NQ', drawings: desk.drawings, layers: desk.layers }); }
    if (u.pathname === '/api/chart-drawings' && req.method === 'PUT') {
      desk.puts.push(body.drawing);
      const d = Object.assign({ made_utc: '2026-12-03T15:00:00Z' }, body.drawing);
      const i = desk.drawings.findIndex(x => x.id === d.id);
      if (i >= 0) desk.drawings[i] = Object.assign({}, desk.drawings[i], d); else desk.drawings.push(d);
      return send(200, d);
    }
    if (u.pathname === '/api/chart-drawings/retire') { desk.retires.push(body.id); desk.drawings = desk.drawings.filter(x => x.id !== body.id); return send(200, { retired: true }); }
    if (u.pathname === '/api/chart-layers') { desk.layerPuts++; return send(200, body); }
    if (u.pathname === '/api/chart-tags/fix') { desk.fixes.push(body); return send(200, { changed: 1, setup: { setup_id: 's2', name: 'Retest my zone', source: 'reviewed' } }); }
    if (u.pathname === '/api/chart-tags') {
      if (desk.tags === 'old') return send(404, { detail: 'Not Found' });
      return send(200, { root: u.searchParams.get('root'), zone_points: 5, tag_start: '2026-11-01', trades: [{
        direction: 'long', entry_exec_ids: ['x1'], exec_ids: ['x1'], setup: { setup_id: 's1', name: 'Retest ONH', source: 'tag' },
        levels_in_zone: [{ key: 'onh', label: 'ONH' }, { key: 'drawn:z1', label: 'HTF pivot zone' }],   // the Desk's contract of 2026-12-03
        tag: { value: 'retest@onh', level: 'onh', play: 'retest', ticks: 4, inside: false, zone_points: 5, confluence: [] } }] });
    }
    send(404, { detail: 'Not Found' });
  });
});
await new Promise(r => deskServer.listen(DESK, '127.0.0.1', r));

const bridge = spawn(process.execPath, [path.join(root, 'test', 'fake-bridge.mjs'), String(PORT), '--v3', '--data-037', '--trading', '--test-pin=' + TEST_PIN,
  '--desk-url=http://127.0.0.1:' + DESK], { stdio: ['ignore', 'pipe', 'inherit'] });
await new Promise((res, rej) => { bridge.stdout.once('data', res); bridge.once('exit', c => rej(new Error('bridge exited ' + c))); });
const browser = ticketOnSim101(await chromium.launch(process.env.CHROMIUM_PATH ? { executablePath: process.env.CHROMIUM_PATH } : {}));

/* in the page: one chart's engine */
const C = (page, id) => ({
  drawings: () => page.evaluate(i => window.workspace.chart(i).getDrawings(), id),
  ids: () => page.evaluate(i => window.workspace.chart(i).getDrawings().map(d => d.id).sort().join(), id),
  bars: () => page.evaluate(i => { const b = window.workspace.chart(i).bars(); return b.slice(-60).map(x => ({ t: x.t, h: x.h, l: x.l, c: x.c })); }, id),
  y: p => page.evaluate(([i, q]) => window.workspace.chart(i).priceToY(q), [id, p]),
  price: y => page.evaluate(([i, q]) => window.workspace.chart(i).yToPrice(q), [id, y]),
  box: () => page.evaluate(i => { const r = document.querySelector(`.ws-panel[data-id="${i}"] canvas.ce-canvas`).getBoundingClientRect(); return { x: r.x, y: r.y, w: r.width, h: r.height }; }, id),
});
const savedLayers = page => page.evaluate(() => Object.fromEntries(JSON.parse(localStorage.getItem('live-workspace-v1')).layouts.Main.panels.filter(p => p.type === 'chart').map(p => [p.id, p.drawLayers || null])));
const panelOf = id => `.ws-panel[data-id="${id}"] .dw-panel`;
async function layerBox(page, id, name) {
  return page.evaluate(([s, n]) => { const l = [...document.querySelectorAll(s + ' .dw-layer')].find(x => x.textContent.trim() === n); return l ? l.querySelector('input').checked : null; }, [panelOf(id), name]);
}
async function setLayerBox(page, id, name, on) {
  const now = await layerBox(page, id, name);
  if (now === null) { fail('no layer box ' + name + ' on ' + id); return; }
  if (now !== on) await page.evaluate(([s, n]) => [...document.querySelectorAll(s + ' .dw-layer')].find(x => x.textContent.trim() === n).querySelector('input').click(), [panelOf(id), name]);
  await wait(150);
}

try {
  /* 1. the prices of the sample data, then The Desk's drawings as they were before 1.66.0 */
  let ctx = await browser.newContext({ viewport: { width: 1600, height: 900 }, deviceScaleFactor: 1 });
  await ctx.route(/fonts\.(googleapis|gstatic)\.com/, r => r.abort());
  await ctx.addInitScript(l => { try { if (!localStorage.getItem('live-workspace-v1')) localStorage.setItem('live-workspace-v1', JSON.stringify({ v: 1, layouts: l })); } catch (e) { /* blocked */ } }, LAYOUT);
  let page = await ctx.newPage();
  page.on('pageerror', e => fail('page error: ' + e.message));
  const load = async () => {
    await page.goto(`${ORIGIN}/live/?layout=Main`);
    await page.waitForSelector('.cb-pin-key', { timeout: 15000 }); await enterPin(page, TEST_PIN);
    await page.waitForFunction(() => document.getElementById('wsConn').classList.contains('live'), null, { timeout: 40000 });
    await until(() => page.evaluate(() => ['c1', 'c2'].every(i => window.workspace.chart(i) && window.workspace.chart(i).bars().length > 20)), 'both charts have bars');
  };
  await load();
  const b1 = await C(page, 'c1').bars();
  const hi = Math.max(...b1.map(b => b.h)), lo = Math.min(...b1.map(b => b.l)), mid = Math.round((hi + lo) / 2 / 0.25) * 0.25;
  const span = Math.max(4, Math.round((hi - lo) / 0.25) * 0.25);
  const t0 = b1[0].t, t1 = b1[b1.length - 1].t;
  await ctx.close();
  desk.drawings = [
    { id: 'h1', kind: 'hline', layer: 'HTF levels', label: '4h supply', tf: 'm5', price: mid + Math.round(span * 0.25 / 0.25) * 0.25, style: { width: 2 }, made_utc: '2026-12-01T14:00:00Z' },
    { id: 'p1', kind: 'hline', layer: 'My levels', label: 'my entry line', tf: 'm1', price: mid + Math.round(span * 0.1 / 0.25) * 0.25, style: { color: '#e0b84a', dash: 'dashed' }, made_utc: '2026-12-02T14:00:00Z' },
    { id: 'z1', kind: 'zone', layer: 'HTF pivots', label: 'HTF pivot zone', tf: '1D', a: { t: t0, p: mid - span * 0.35 }, b: { t: t1, p: mid - span * 0.2 },
      style: { color: '#4b9cd3', fill: 0.18, extend: true }, made_utc: '2026-12-01T14:05:00Z' }];
  desk.layers = [{ name: 'HTF pivots', shown: true }, { name: 'HTF levels', shown: true }, { name: 'My levels', shown: true }];

  /* 2. the upgrade: a layout with no layers of its own */
  ctx = await browser.newContext({ viewport: { width: 1600, height: 900 }, deviceScaleFactor: 1 });
  await ctx.route(/fonts\.(googleapis|gstatic)\.com/, r => r.abort());
  await ctx.addInitScript(l => { try {
    if (!localStorage.getItem('live-workspace-v1')) localStorage.setItem('live-workspace-v1', JSON.stringify({ v: 1, layouts: l }));
    if (!localStorage.getItem('live-indicators-v2')) localStorage.setItem('live-indicators-v2', JSON.stringify({ c1: { ind: { fills: { on: true, shown: true, pin: false } } } }));   // the fills on MNQ 1 min
  } catch (e) { /* blocked */ } }, LAYOUT);
  page = await ctx.newPage();
  page.on('pageerror', e => fail('page error: ' + e.message));
  await load();
  const c1 = C(page, 'c1'), c2 = C(page, 'c2');
  await until(async () => (await c1.ids()) === 'h1,p1,z1' && (await c2.ids()) === 'h1,z1', 'The Desk\'s drawings on both charts');
  check((await c1.ids()) === 'h1,p1,z1' && (await c2.ids()) === 'h1,z1', 'at the upgrade every named set The Desk shows is on, on both charts (NQ 1 min and NQ 1 hour)');
  check((await c1.ids()).includes('p1') && !(await c2.ids()).includes('p1'), 'a plain drawing (This chart only, drawn on 1 min) only on NQ 1 min');
  const sl = await savedLayers(page);
  check(sl.c1 && sl.c1.on.NQ['HTF pivots'] === true && sl.c2 && sl.c2.on.NQ['My levels'] === true, 'each chart\'s view saved with the layout: ' + JSON.stringify(sl));

  /* 3. drag the price line on the 1 min chart: the 1 hour chart follows at once */
  const bx = await c1.box(), line0 = (await c1.drawings()).find(d => d.id === 'h1').price;
  const y0 = await c1.y(line0), x = bx.x + bx.w * 0.35;
  const getsBefore = desk.gets;
  await page.mouse.move(x, bx.y + y0); await page.mouse.down(); await page.mouse.move(x, bx.y + y0 + 20, { steps: 4 }); await page.mouse.move(x, bx.y + y0 + 40, { steps: 4 }); await page.mouse.up();
  const t0ms = Date.now();
  const line1 = (await c1.drawings()).find(d => d.id === 'h1').price;
  check(line1 < line0, 'the HTF levels line dragged down on NQ 1 min (' + line0 + ' to ' + line1 + ')');
  const followed = await until(async () => (await c2.drawings()).find(d => d.id === 'h1').price === line1, 'the 1 hour chart follows', 3000);
  const took = Date.now() - t0ms;
  check(!!followed && took < 1500, 'NQ 1 hour moved with it at once (' + took + ' ms; The Desk read ' + (desk.gets - getsBefore) + ' time(s) meanwhile, its poll is 5 s)');
  await until(() => desk.puts.some(d => d.id === 'h1' && d.price === line1), 'the move sent to The Desk', 4000);
  check(desk.puts.some(d => d.id === 'h1' && d.price === line1), 'the move sent to The Desk (PUT /api/chart-drawings)');

  /* 4. another PC moves it: within one poll */
  const other = line1 - 2;
  desk.drawings = desk.drawings.map(d => (d.id === 'h1' ? Object.assign({}, d, { price: other, changed_utc: '2026-12-03T16:00:00Z' }) : d));
  const t1ms = Date.now();
  await until(async () => (await c1.drawings()).find(d => d.id === 'h1').price === other && (await c2.drawings()).find(d => d.id === 'h1').price === other, 'another PC\'s move', 9000);
  check(Date.now() - t1ms < 7000, 'another PC\'s move shows on both charts within one poll (' + (Date.now() - t1ms) + ' ms)');

  /* 5. My levels from the 1 hour pane's "..." menu; new drawings there go to a new layer, HTF zones */
  await page.click('.ws-panel[data-id="c2"] [data-act="more"]');
  await page.waitForSelector('#wsMore:not([hidden])');
  check(await page.isVisible('#wsMore [data-do="levels"]'), 'the pane\'s "..." menu offers My levels');
  await page.screenshot({ path: path.join(out, 'drawings-more-menu.png') });
  await page.click('#wsMore [data-do="levels"]');
  await page.waitForSelector(panelOf('c2') + ':not([hidden])');
  check(/My levels: NQ 1h/.test(await page.textContent(panelOf('c2') + ' .dw-head')), 'its My levels names the chart (' + (await page.textContent(panelOf('c2') + ' .dw-head b')) + ')');
  await page.fill(panelOf('c2') + ' input[aria-label="The layer new drawings go to"]', 'HTF zones');
  await page.press(panelOf('c2') + ' input[aria-label="The layer new drawings go to"]', 'Enter');
  await page.evaluate(s => document.querySelector(s + ' input[aria-label="The layer new drawings go to"]').dispatchEvent(new Event('change')), panelOf('c2'));
  await page.click(panelOf('c2') + ' .dw-head .btn');
  /* the ring on the 1 hour chart: Zone, dragged */
  const bx2 = await c2.box();
  const rx = bx2.x + bx2.w * 0.45, ry = bx2.y + bx2.h * 0.35;
  await page.mouse.move(rx, ry); await page.mouse.down({ button: 'middle' }); await page.mouse.up({ button: 'middle' }); await wait(200);
  check(await page.isVisible('#wsRing [data-ring="sets"]'), 'the ring has Sets in its middle, its four tools in their places');
  await page.screenshot({ path: path.join(out, 'drawings-ring.png'), clip: { x: rx - 90, y: ry - 90, width: 180, height: 180 } });
  await page.click('#wsRing [data-ring="zone"]');
  await page.mouse.click(bx2.x + bx2.w * 0.2, bx2.y + bx2.h * 0.18);   // two corners, as h1-smoke draws one
  await page.mouse.click(bx2.x + bx2.w * 0.55, bx2.y + bx2.h * 0.28);
  await wait(300);
  const zone = (await c2.drawings()).find(d => d.type === 'zone' && d.id !== 'z1');
  check(!!zone && zone.layer === 'HTF zones', 'an HTF zone drawn on NQ 1 hour, in the new layer HTF zones');
  check(!!zone && !(await c1.drawings()).some(d => d.id === zone.id), 'a new layer shows only where it was drawn: not on MNQ 1 min');
  await until(() => desk.puts.some(d => zone && d.id === zone.id && d.layer === 'HTF zones'), 'the zone on The Desk', 4000);
  /* 6. My levels from the 1 min chart's Indicators menu; HTF pivots off there only */
  await page.click('.ws-panel[data-id="c1"] .ind-btn');
  await page.waitForSelector('.ws-panel[data-id="c1"] .ind-panel:not([hidden])');
  check(await page.isVisible('.ws-panel[data-id="c1"] .ind-levels'), 'the Indicators menu offers My levels (every host shows it)');
  await page.click('.ws-panel[data-id="c1"] .ind-levels');
  await page.waitForSelector(panelOf('c1') + ':not([hidden])');
  check((await layerBox(page, 'c1', 'HTF zones')) === false && (await layerBox(page, 'c1', 'HTF pivots')) === true, 'MNQ 1 min: HTF zones off, HTF pivots on');
  await setLayerBox(page, 'c1', 'HTF pivots', false);
  check(!(await c1.drawings()).some(d => d.id === 'z1') && (await c2.drawings()).some(d => d.id === 'z1'), 'HTF pivots off on MNQ 1 min only; still on NQ 1 hour');
  check(desk.layerPuts === 0, 'a chart\'s switch is never sent to The Desk');
  /* the 1 hour chart's panel open too, from its "..." menu */
  await page.click('.ws-panel[data-id="c2"] [data-act="more"]'); await page.click('#wsMore [data-do="levels"]');
  await page.waitForSelector(panelOf('c2') + ':not([hidden])');
  check((await layerBox(page, 'c2', 'HTF zones')) === true && (await layerBox(page, 'c2', 'HTF pivots')) === true, 'NQ 1 hour: HTF zones on, HTF pivots on');
  await page.mouse.move(5, 5); await wait(300);
  await page.screenshot({ path: path.join(out, 'drawings-per-chart.png') });
  /* 7. turn HTF zones on for the execution chart ("if I turn them on, I want to see them on my execution charts") */
  await setLayerBox(page, 'c1', 'HTF zones', true);
  check((await c1.drawings()).some(d => d.id === zone.id), 'HTF zones turned on for MNQ 1 min: the zone shows there');
  await setLayerBox(page, 'c1', 'HTF zones', false);
  await page.click(panelOf('c1') + ' .dw-head .btn'); await page.click(panelOf('c2') + ' .dw-head .btn');
  await page.mouse.move(5, 5); await wait(300);
  await page.screenshot({ path: path.join(out, 'drawings-two-panes.png') });   // HTF pivots and HTF zones off on 1 min, on on 1 hour
  const kept = await savedLayers(page);
  check(kept.c1.on.NQ['HTF pivots'] === false && kept.c1.on.NQ['HTF zones'] === false && kept.c2.on.NQ['HTF zones'] === true && kept.c2.draw === 'HTF zones',
    'saved with the layout, each chart its own: ' + JSON.stringify(kept));

  /* 7b. 1.66.1, the two everyday actions: the chip on a selected drawing moves it to a set; Sets switches a set on a chart */
  const pY = await c1.y((await c1.drawings()).find(d => d.id === 'p1').price), bxc = await c1.box();
  await page.mouse.click(bxc.x + bxc.w * 0.3, bxc.y + pY); await wait(250);
  const chipSel = '.ws-panel[data-id="c1"] .dw-chip';
  check(await page.isVisible(chipSel) && (await page.textContent(chipSel)) === 'This chart only', 'a selected drawing shows its set on a chip: ' + JSON.stringify(await page.textContent(chipSel)));
  await page.screenshot({ path: path.join(out, 'drawings-chip.png') });
  await page.click(chipSel);
  const chipList = '.ws-panel[data-id="c1"] .dw-chip-list';
  await page.waitForSelector(chipList + ':not([hidden])');
  const chipOpts = await page.$$eval(chipList + ' .dw-chip-opt', els => els.map(e => e.textContent));
  check(chipOpts[0] === 'This chart only' && chipOpts.includes('HTF levels') && chipOpts.includes('HTF zones') && (await page.$$(chipList + ' input')).length === 1,
    'its list: This chart only, every set, one New set box: ' + JSON.stringify(chipOpts));
  await page.screenshot({ path: path.join(out, 'drawings-chip-list.png') });
  await page.fill(chipList + ' input', 'Execution levels'); await page.press(chipList + ' input', 'Enter'); await wait(300);
  check((await page.textContent(chipSel)) === 'Execution levels' && (await c1.drawings()).find(d => d.id === 'p1').layer === 'Execution levels', 'Enter: the drawing is in the new set at once');
  await until(() => desk.puts.some(d => d.id === 'p1' && d.layer === 'Execution levels'), 'the new set on The Desk', 4000);
  check(!(await c2.ids()).includes('p1'), 'NQ 1 hour does not show it until switched on there');
  await page.keyboard.press('Escape'); await page.mouse.click(bxc.x + 30, bxc.y + bxc.h - 60); await wait(200);
  await page.mouse.move(rx, ry); await page.mouse.down({ button: 'middle' }); await page.mouse.up({ button: 'middle' }); await wait(200);
  await page.click('#wsRing [data-ring="sets"]');
  const setsSel = '.ws-panel[data-id="c2"] .dw-sets';
  await page.waitForSelector(setsSel + ':not([hidden])');
  const setRows = await page.$$eval(setsSel + ' .dw-sets-row', els => els.map(e => (e.querySelector('input').checked ? '+' : '-') + e.textContent.trim()));
  check(setRows.includes('+This chart only') && setRows.includes('-Execution levels') && setRows.includes('+HTF zones'), 'Sets (the ring\'s middle): every set for NQ 1 hour, ticked where on: ' + JSON.stringify(setRows));
  await page.evaluate(s => [...document.querySelectorAll(s + ' .dw-sets-row')].find(r => r.textContent.trim() === 'Execution levels').querySelector('input').click(), setsSel);
  await wait(200);
  check((await c2.ids()).includes('p1'), 'ticked: my entry line shows on NQ 1 hour too');
  await page.screenshot({ path: path.join(out, 'drawings-sets.png') });
  await page.keyboard.press('Escape');

  /* 8. the fill hover on MNQ 1 min (the fake bridge's Sim101 fills x1, x2; The Desk tags x1 only): the 1 min chart to MNQ
     (one market with NQ: the same drawings) */
  await page.evaluate(() => { document.getElementById('wsAlerts').style.display = 'none'; });   // the fake bridge's account alert would cover the header
  await page.click('.ws-panel[data-id="c1"] .ws-view');
  await page.click('#wsView [data-root="MNQ"]'); await page.keyboard.press('Escape');
  await until(() => page.evaluate(() => window.workspace.panels().find(p => p.id === 'c1').root === 'MNQ' && window.workspace.chart('c1').getMarkers().length > 0), 'the 1 min chart on MNQ with its fills', 20000);
  check((await c1.ids()) === 'h1,p1', 'MNQ 1 min: the same market\'s drawings (its plain one, HTF levels)');
  const fillPt = id => page.evaluate(i => {
      const ch = window.workspace.chart('c1'), m = ch.getMarkers().find(x => x.id === i);
      if (!m) return null;
      const bs = ch.bars(); let lo = 0, hi = bs.length - 1;
      while (lo < hi) { const md = (lo + hi + 1) >> 1; if (bs[md].t <= m.t) lo = md; else hi = md - 1; }
      const r = document.querySelector('.ws-panel[data-id="c1"] canvas.ce-canvas').getBoundingClientRect();
      return { x: r.x + ch.barToX(lo), y: r.y + ch.priceToY(m.price) + (m.side === 'buy' ? 3 : -3) };
    }, id);
  const tipAt = async id => {
    const pt = await fillPt(id);
    if (!pt) return null;
    await page.mouse.move(pt.x + 1, pt.y); await page.mouse.move(pt.x, pt.y); await wait(100);
    return page.evaluate(() => document.querySelector('.ws-panel[data-id="c1"] canvas.ce-canvas').title);
  };
  const tip1 = await until(async () => { const t = await tipAt('x1'); return t && /Setup: Retest ONH/.test(t) ? t : null; }, 'the tagged fill\'s hover', 8000);
  check(!!tip1, 'a fill The Desk tagged: ' + JSON.stringify(tip1));
  const tip2 = await tipAt('x2');
  check(tip2 === 'No tag on The Desk for this fill (The Desk has no trade with this fill\'s execution id).', 'a fill with no tag says so: ' + JSON.stringify(tip2));
  /* the one-click fix picks the level too (levels_in_zone) */
  const p1 = await fillPt('x1');
  await page.mouse.click(p1.x, p1.y);
  await page.waitForSelector('.ws-panel[data-id="c1"] .ft-menu:not([hidden])', { timeout: 5000 }).catch(() => fail('the fix menu did not open'));
  const groups = await page.$$eval('.ws-panel[data-id="c1"] .ft-menu .ft-group', els => els.map(e => e.textContent));
  check(JSON.stringify(groups) === '["At ONH","At HTF pivot zone","No level"]', 'the fix menu lists each level in the zone with its plays: ' + JSON.stringify(groups));
  await page.screenshot({ path: path.join(out, 'drawings-fill-fix.png') });
  await page.click('.ws-panel[data-id="c1"] .ft-menu .ft-opt:text-is("Retest HTF pivot zone")');
  await until(() => desk.fixes.length, 'the fix sent', 4000);
  check(JSON.stringify(desk.fixes[0]) === '{"exec_id":"x1","play":"retest","level":"drawn:z1"}', 'sent with the level: ' + JSON.stringify(desk.fixes[0]));

  /* 9. a reload: each chart's layers as left; an older Desk's tags say so */
  desk.tags = 'old';
  await load();
  await until(async () => (await c2.ids()).split(',').length === 4, 'the reload');   // HTF levels, HTF pivots, HTF zones, and Execution levels (switched on in 7b)
  check(!(await c1.drawings()).some(d => d.id === 'z1' || d.id === zone.id) && (await c1.drawings()).some(d => d.id === 'h1'), 'after a reload MNQ 1 min still has HTF pivots and HTF zones off');
  check((await c2.drawings()).some(d => d.id === zone.id) && (await c2.drawings()).some(d => d.id === 'z1'), 'and NQ 1 hour still shows both');
  const tip3 = await until(async () => { const t = await tipAt('x1'); return t && /^Tag: /.test(t) ? t : null; }, 'the older Desk\'s hover', 8000);
  check(/^Tag: The Desk did not give the tags \(it said 404 Not Found: an older Desk, without the setup tag\?\)\.$/.test(tip3 || ''), 'an older Desk: the hover says so: ' + JSON.stringify(tip3));

  /* 10. the ring's Clear on NQ 1 hour: every layer off there only, nothing deleted */
  const retires0 = desk.retires.length, n0 = desk.drawings.length;
  await page.mouse.move(rx, ry); await page.mouse.down({ button: 'middle' }); await page.mouse.up({ button: 'middle' }); await wait(200);
  await page.click('#wsRing [data-ring="clear"]'); await wait(300);
  check((await c2.ids()) === '', 'Clear: nothing shown on NQ 1 hour');
  check((await c1.ids()) === 'h1,p1', 'MNQ 1 min unchanged');
  check(desk.retires.length === retires0 && desk.drawings.length === n0 && desk.layerPuts === 0, 'no drawing retired, nothing sent');
  const note = await page.textContent('#wsNote');
  check(/only; the drawings stay\. Sets \(the middle of the ring, or this chart's \.\.\. menu\) turns them on again\./.test(note), 'the note says where to turn them on: ' + JSON.stringify(note));
  await page.screenshot({ path: path.join(out, 'drawings-clear.png') });
  await ctx.close();
} catch (e) {
  fail('smoke threw: ' + (e && e.stack || e));
} finally {
  await browser.close();
  bridge.kill();
  deskServer.close();
}
console.log(checks + ' checks, ' + errors.length + ' failed');
process.exit(errors.length ? 1 : 0);
