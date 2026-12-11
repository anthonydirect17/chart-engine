/*
 * FlowPanel: the Flow panel on the chart grid (1.69.0, live/workspace.js mountFlow; the reset build's item 13b, Anthony
 * 2026-12-08; a panel, not a window, Anthony 2026-12-10). The logic is
 * live/flow-core.js (FlowCore); this file mounts the live chart, draws the flow over its candles and writes the five readouts.
 *
 *   const panel = FlowPanel.create({ feed, storage, els: { chart, side, root, tf, ind, sample } });
 *
 * The chart is a normal ChartLive chart (5 minutes, 15 minutes by default, 1 hour or 4 hours), mounted on the window's shared
 * feed (live/feed.js: one socket per instrument). Over its candles, on a canvas of its own redrawn with every frame the chart
 * draws (the engine's 'drawn'), it draws for every full session (18:00 to 17:00 ET) its value area and POC, the naked POCs
 * carried right, where size traded this session, and the 60 and 240 minute boxes. Beside it: value migration, who is in
 * control, the naked POCs, where size traded and the boxes, each saying what it stands on.
 *
 * Read only. Its data: the chart's own (ChartLive's data(): the session table, the delta table, the 1 minute bars and the
 * trades after them; read, never changed) and one weekProfile request a session, sent on a stand-in of the shared feed with
 * nothing else (FeedHub lets only subscribe, ping, htf and weekProfile out). No order, no request of its own.
 * Never animated: the readouts are live values.
 */
(function () {
'use strict';
if (typeof window === 'undefined' || typeof document === 'undefined' || !window.FlowCore) return;
const FC = window.FlowCore;
const VERSION = '1.0.0';
const TFS = [['m5', '5m', 300], ['m15', '15m', 900], ['h1', '1h', 3600], ['h4', '4h', 14400]];
const ROOTS = ['NQ', 'MNQ', 'ES', 'MES'];
const KEY = 'live-flow-v1';
const WEEK_EVERY_MS = 30 * 60 * 1000;   // the last sessions again every 30 minutes, and at once when a session ends
const FOOTPRINTS = 12;

const esc = s => String(s === undefined || s === null ? '' : s).replace(/[&<>"']/g, c => ({ '&': '&amp;', '<': '&lt;', '>': '&gt;', '"': '&quot;', "'": '&#39;' }[c]));
const isNum = v => typeof v === 'number' && isFinite(v);
const COL = {
  va: 'rgba(201, 165, 92, 0.09)', vaRun: 'rgba(201, 165, 92, 0.14)', vaEdge: 'rgba(201, 165, 92, 0.45)', poc: '#E2C687',
  npoc: 'rgba(226, 198, 135, 0.9)', npocDim: 'rgba(166, 161, 150, 0.6)', label: '#ECE9E2', labelBg: 'rgba(5, 5, 6, 0.82)',
  fp: 'rgba(75, 156, 211, 0.30)', fpEdge: 'rgba(143, 180, 232, 0.85)', box60: 'rgba(236, 233, 226, 0.55)', box240: 'rgba(166, 161, 150, 0.6)',
};

function create(o) {
  o = o || {};
  const els = o.els || {};
  const storage = o.storage || { getItem: () => null, setItem: () => {} };
  const S = { root: 'NQ', tf: 'm15', chart: null, over: null, offDrawn: null, week: null, weekAt: 0, weekId: 0, weekRoot: '', weekNote: 'asking ChartBridge for the last 5 sessions',
    V: null, hello: null, model: null, sig: '', destroyed: false, todayFrom: null, info: new Set() };   // info: the cards whose i is open
  const key = typeof o.key === 'string' && o.key ? o.key : KEY;   // 1.69.0: each Flow panel on the grid keeps its own instrument and bars
  try { const v = JSON.parse(storage.getItem(key)); if (v && ROOTS.includes(v.root)) S.root = v.root; if (v && TFS.some(t => t[0] === v.tf)) S.tf = v.tf; } catch (e) { /* none */ }
  const save = () => storage.setItem(key, JSON.stringify({ root: S.root, tf: S.tf }));

  /* ---------------- the header: instrument and bars */
  if (els.root) {
    els.root.value = S.root;
    els.root.addEventListener('change', () => { if (!ROOTS.includes(els.root.value)) return; S.root = els.root.value; save(); S.week = null; S.weekNote = 'asking ChartBridge for the last 5 sessions'; S.model = null; S.sig = ''; if (S.chart) S.chart.setView({ root: S.root }); openWeek(); refresh(true); });
  }
  if (els.tf) {
    els.tf.innerHTML = TFS.map(t => '<button type="button" data-tf="' + t[0] + '" aria-pressed="' + (t[0] === S.tf) + '">' + t[1] + '</button>').join('');
    els.tf.addEventListener('click', e => {
      const b = e.target.closest('button[data-tf]'); if (!b) return;
      S.tf = b.getAttribute('data-tf'); save();
      for (const x of els.tf.querySelectorAll('button')) x.setAttribute('aria-pressed', String(x === b));
      if (S.chart) S.chart.setView({ tf: S.tf });
    });
  }

  /* ---------------- the chart */
  function mountChart() {
    if (!window.ChartLive || !o.feed || !els.chart) return;
    S.chart = window.ChartLive.mount(els.chart, {
      feed: o.feed, paneId: 'flow', storagePrefix: '', toolbar: false, compact: true, view: { root: S.root, tf: S.tf },
      trade: { pressOff: () => 'The Flow chart is for reading: it takes no orders.', place: () => {}, move: () => {}, cancel: () => {} },
    });
    if (els.ind) { els.ind.append(S.chart.indicators, S.chart.chips); if (S.chart.badge) els.ind.append(S.chart.badge); }
    const host = S.chart.element.querySelector('.ce-host');
    const cv = host ? host.querySelector('.ce-canvas') : null;
    if (host && cv) {
      S.over = document.createElement('canvas');
      S.over.className = 'fl-over'; S.over.setAttribute('aria-hidden', 'true');
      cv.after(S.over);                                  // over the candles, under the chart's own buttons
      S.offDrawn = S.chart.chart.on('drawn', paint);
    }
  }

  /* The chart page's colors (Anthony 2026-12-08: the same as the rest): the chart is mounted with the workspace's storage
     keys (storagePrefix ''), so it opens on the candle colors, background and indicator colors chosen there; its own paneId
     keeps its indicators and drawings apart. A change made in another window comes as a storage event, as the workspace's
     own windows take it (live/workspace.js). */
  const COLOR_KEYS = ['live-colors-v1', 'live-indicator-colors-v1'];
  const onStorage = e => { if (S.chart && e && COLOR_KEYS.includes(e.key)) { try { S.chart.refreshColors(); } catch (err) { /* gone */ } } };
  window.addEventListener('storage', onStorage);

  /* ---------------- the last sessions: one weekProfile request on a stand-in of the shared feed */
  function openWeek() {
    if (S.V) { const V = S.V; S.V = null; V.onmessage = V.onclose = null; try { V.close(); } catch (e) { /* closed */ } }
    if (!o.feed || S.destroyed) return;
    const root = S.root, V = o.feed.open(root);
    S.V = V;
    V.onmessage = ev => {
      const m = ev && ev.message;
      if (!m || V !== S.V) return;
      if (m.type === 'hello') { S.hello = m; sampleTag(); askWeek(true); return; }
      if (m.type === 'weekProfile' && m.root === S.root && m.id === S.weekId) {
        if (m.error) { S.weekNote = 'ChartBridge did not give the last sessions: ' + String(m.error).slice(0, 140); S.week = null; }
        else { S.week = m; S.weekAt = Date.now(); S.weekNote = ''; }
        refresh(true);
      }
    };
    V.onclose = () => { if (V !== S.V || S.destroyed) return; S.V = null; setTimeout(() => { if (!S.V && !S.destroyed) openWeek(); }, 3000); };
  }
  function askWeek(force) {
    const V = S.V;
    if (!V || V.readyState !== 1) return;
    const f = S.hello && Array.isArray(S.hello.features) ? S.hello.features : [];
    if (!f.includes('weekProfile')) { S.weekNote = 'This ChartBridge does not serve the last sessions (it needs 0.3.7): only the session before this one is shown.'; refresh(true); return; }
    if (!force && Date.now() - S.weekAt < WEEK_EVERY_MS) return;
    S.weekId++; S.weekRoot = S.root; S.weekAt = Date.now();
    V.send({ type: 'weekProfile', root: S.root, id: S.weekId });
  }
  function sampleTag() {
    if (!els.sample) return;
    const v = S.hello && typeof S.hello.version === 'string' ? S.hello.version : '';
    els.sample.hidden = !/^fake/i.test(v);
  }

  /* ---------------- the model, from the chart's data (read only) */
  function liveAfter(D, at) {
    const out = [], T = D && D.ticks;
    if (!T || !isNum(at)) return out;
    for (let i = Math.max(0, at); i < T.length; i++) out.push({ t: T.time(i), p: T.price(i), v: T.volume(i), s: T.side(i) });
    return out;
  }
  function refresh(force) {
    if (!S.chart || S.destroyed) return;
    let D = null;
    try { D = S.chart.data(); } catch (e) { D = null; }
    if (!D || D.root !== S.root) { S.model = null; renderSide(); return; }
    const T = D.table, dt = D.dtab;
    const sig = [D.ready, D.ticks ? D.ticks.length : 0, T ? T.from + ':' + T.rows.length : '', dt ? dt.n : '', S.week ? S.weekId : '', D.m1 && D.m1.bars ? D.m1.bars.length : 0,
      D.m1 && D.m1.last ? D.m1.last.c : ''].join('|');
    if (!force && sig === S.sig) return;
    S.sig = sig;
    const tick = isNum(D.tick) && D.tick > 0 ? D.tick : 0.25;
    const tableLive = T ? liveAfter(D, T.at) : [];
    const sessions = FC.sessionsOf({ week: S.week && S.week.root === S.root ? S.week : null, table: T, live: tableLive, tick });
    // a new session started since the last answer: the one that ended is in ChartBridge's tables now
    if (T && isNum(T.from) && S.todayFrom !== null && T.from !== S.todayFrom) askWeek(true);
    if (T && isNum(T.from)) S.todayFrom = T.from;
    const bars = D.m1 && Array.isArray(D.m1.bars) ? D.m1.bars : [];
    S.model = {
      tick, root: D.root, ready: !!D.ready, table: T || null, sessions,
      ladder: FC.ladder(sessions), naked: FC.nakedPocs(sessions),
      control: FC.control(dt, dt ? liveAfter(D, dt.at) : []),
      cells: T ? FC.heavyCells(T.rows, tableLive, tick, FOOTPRINTS) : [],
      prints: FC.largestPrints(dt, 3),
      boxes: FC.boxes(bars),
      m1: bars,
      last: bars.length ? bars[bars.length - 1].c : null,
    };
    renderSide();
    if (S.chart && S.chart.chart) paint();
  }

  /* ---------------- drawing over the candles */
  function paint() {
    const c = S.chart, cv = S.over;
    if (!c || !cv || !cv.parentNode) return;
    const E = c.chart, host = cv.parentNode;
    const w = host.clientWidth, h = host.clientHeight, dpr = window.devicePixelRatio || 1;
    const pw = Math.round(w * dpr), ph = Math.round(h * dpr);
    if (cv.width !== pw || cv.height !== ph) { cv.width = pw; cv.height = ph; cv.style.width = w + 'px'; cv.style.height = h + 'px'; }
    const g = cv.getContext('2d');
    g.setTransform(dpr, 0, 0, dpr, 0, 0);
    g.clearRect(0, 0, w, h);
    const M = S.model, B = E.bars();
    if (!M || !B.length || typeof E.plotBox !== 'function') return;
    const box = E.plotBox(), tick = M.tick;
    const tf = TFS.find(t => t[0] === S.tf), sec = tf ? tf[2] : 900;
    const sp = B.length > 1 ? E.barToX(1) - E.barToX(0) : 8;
    const lb = t => { let lo = 0, hi = B.length; while (lo < hi) { const m = (lo + hi) >> 1; if (B[m].t <= t) lo = m + 1; else hi = m; } return lo - 1; };
    const xAt = t => {                                   // a time to x: inside its bar by its share of the bar, past the ends by bar widths
      const k = lb(t);
      if (k < 0) return E.barToX(0) - sp / 2 - (B[0].t - t) / sec * sp;
      const f = Math.max(0, Math.min(1, (t - B[k].t) / sec));
      if (k === B.length - 1 && t - B[k].t > sec) return E.barToX(k) + sp / 2 + (t - B[k].t - sec) / sec * sp;
      return E.barToX(k) - sp / 2 + f * sp;
    };
    const Y = p => E.priceToY(p * tick);
    const right = box.w;
    const lastEnd = B[B.length - 1].t + sec;
    g.save();
    g.beginPath(); g.rect(0, 0, box.w, box.h); g.clip();
    // the value areas and POCs, each over its own session
    for (const s of M.sessions) {
      if (s.missing || !s.sum) continue;
      const x0 = Math.max(-10, xAt(s.from)), x1 = Math.min(right + 10, s.running ? xAt(Math.min(s.end, lastEnd)) : xAt(s.end));
      if (x1 <= 0 || x0 >= right || x1 - x0 < 1) continue;
      const yH = Y(s.sum.vah + 0.5), yL = Y(s.sum.val - 0.5), yP = Y(s.sum.poc);
      g.fillStyle = s.running ? COL.vaRun : COL.va; g.fillRect(x0, yH, x1 - x0, yL - yH);
      g.strokeStyle = COL.vaEdge; g.lineWidth = 1; g.setLineDash(s.whole || s.running ? [] : [2, 3]);
      g.beginPath(); g.moveTo(x0, Math.round(yH) + 0.5); g.lineTo(x1, Math.round(yH) + 0.5); g.moveTo(x0, Math.round(yL) + 0.5); g.lineTo(x1, Math.round(yL) + 0.5); g.stroke();
      g.setLineDash([]); g.strokeStyle = COL.poc; g.lineWidth = 2;
      g.beginPath(); g.moveTo(x0, Math.round(yP)); g.lineTo(x1, Math.round(yP)); g.stroke();
    }
    // where size traded this session: the heaviest half hour cells, a circle by volume
    const maxV = M.cells.length ? M.cells[0].v : 0;
    for (const cl of M.cells) {
      // on the chart bar that traded its price in its half hour (FC.cellBar; Anthony 2026-12-11: it printed on the wrong bar)
      const k = FC.cellBar(cl, B, M.m1, sec, tick);
      if (k < 0) continue;
      const x = E.barToX(k), y = Y(cl.p), r = 3 + 9 * Math.sqrt(cl.v / maxV);
      if (x < -r || x > right + r) continue;
      g.fillStyle = COL.fp; g.strokeStyle = COL.fpEdge; g.lineWidth = 1;
      g.beginPath(); g.arc(x, y, r, 0, Math.PI * 2); g.fill(); g.stroke();
    }
    // the 60 and 240 minute boxes
    for (const b of M.boxes) {
      if (b.state === 'not enough') continue;
      const x0 = xAt(b.from), x1 = xAt(b.to + 60), y0 = Y(b.hi / tick), y1 = Y(b.lo / tick);
      g.strokeStyle = b.minutes === 60 ? COL.box60 : COL.box240; g.lineWidth = 1; g.setLineDash(b.minutes === 60 ? [] : [5, 4]);
      g.strokeRect(Math.round(x0) + 0.5, Math.round(y0) + 0.5, Math.max(1, x1 - x0), y1 - y0);
      g.setLineDash([]);
      g.fillStyle = b.minutes === 60 ? COL.box60 : COL.box240; g.font = '500 10px "IBM Plex Sans Condensed", "IBM Plex Sans", sans-serif';
      g.fillText(b.minutes + 'm box', Math.round(x0) + 4, b.minutes === 60 ? y1 - 4 : y0 - 4);
    }
    g.restore();
    // the naked POCs: dashed from their session's end to the plot's right edge, each labelled at the edge (labels kept apart)
    g.save();
    g.beginPath(); g.rect(0, 0, box.w, box.h); g.clip();
    const tags = [];
    for (const n of M.naked) {
      const y = Y(n.poc);
      if (y < -4 || y > box.h + 4) continue;
      const x0 = Math.max(0, xAt(n.end));
      if (x0 >= right) continue;
      g.strokeStyle = n.state === 'naked' ? COL.npoc : COL.npocDim; g.lineWidth = 1.25; g.setLineDash([6, 4]);
      g.beginPath(); g.moveTo(x0, Math.round(y) + 0.5); g.lineTo(right, Math.round(y) + 0.5); g.stroke();
      g.setLineDash([]);
      tags.push({ y, text: 'nPOC ' + n.label + ' ' + FC.price(n.poc, tick) + (n.state === 'naked' ? '' : ' ?'), dim: n.state !== 'naked' });
    }
    tags.sort((a, b) => a.y - b.y);
    g.font = '500 11px "IBM Plex Mono", ui-monospace, monospace';
    let lastY = -Infinity;
    for (const t of tags) {
      const y = Math.max(t.y, lastY + 15); lastY = y;
      const tw = g.measureText(t.text).width + 10, x = right - tw - 4;
      g.fillStyle = COL.labelBg; g.fillRect(x, y - 8, tw, 15);
      g.fillStyle = t.dim ? COL.npocDim : COL.npoc; g.fillText(t.text, x + 5, y + 3.5);
    }
    g.restore();
  }

  /* ---------------- the readouts */
  // A card: its title, a pill, its body, the words that explain it (behind the i, Anthony 2026-12-11: "use the little i icon to
  // click for explanatory info") and a data line that stays on it (what was counted and from when).
  const card = (title, pill, body, note, data) => {
    const open = S.info.has(title);
    return '<section class="fl-piece fl-card"><div class="fl-ph"><span class="fl-t">' + esc(title) + '</span>' +
      (note ? '<button type="button" class="fl-i' + (open ? ' on' : '') + '" data-info="' + esc(title) + '" title="What this is" aria-expanded="' + open + '">i</button>' : '') +
      (pill ? '<span class="fl-r">' + pill + '</span>' : '') + '</div><div class="fl-pb">' +
      (note && open ? '<p class="fl-note">' + note + '</p>' : '') + body + (data ? '<p class="fl-data">' + data + '</p>' : '') + '</div></section>';
  };
  const pts = (a, b, tick) => ((a - b) * tick).toFixed(2);
  function renderSide() {
    if (!els.side) return;
    const M = S.model;
    if (!M) { put('<section class="fl-piece fl-card"><div class="fl-pb"><p class="fl-note">Waiting for ' + esc(S.root) + ' from ChartBridge.</p></div></section>'); return; }
    const tick = M.tick, out = [];
    // 1. value migration
    const L = M.ladder.slice(-6);
    const priced = L.filter(x => isNum(x.val));
    const lo = priced.length ? Math.min(...priced.map(x => x.val)) : 0, hi = priced.length ? Math.max(...priced.map(x => x.vah)) : 1, span = Math.max(1, hi - lo);
    const rows = L.map(x => {
      if (!isNum(x.val)) return '<div class="fl-lad fl-dim"><span class="fl-lab">' + esc(x.label) + '</span><span class="fl-lbar"></span><span class="fl-move">' + esc(x.missing && x.missing.startsWith('no table') ? 'no table' : x.missing) + '</span></div>';
      const l = (x.val - lo) / span * 100, wd = Math.max(1.5, (x.vah - x.val) / span * 100), pc = (x.poc - lo) / span * 100;
      const cls = x.move === 'higher' || x.move === 'overlap higher' ? 'up' : x.move === 'lower' || x.move === 'overlap lower' ? 'dn' : '';
      return '<div class="fl-lad' + (x.running ? ' fl-run' : '') + '" title="' + esc(x.label + ' ' + x.date + ': value ' + FC.price(x.val, tick) + ' to ' + FC.price(x.vah, tick) + ', POC ' + FC.price(x.poc, tick) + (x.whole === false && !x.running ? ' (partial)' : '')) + '">' +
        '<span class="fl-lab">' + esc(x.label) + '</span><span class="fl-lbar"><i style="left:' + l.toFixed(1) + '%;width:' + wd.toFixed(1) + '%"></i><b style="left:' + pc.toFixed(1) + '%"></b></span>' +
        '<span class="fl-move ' + cls + '">' + esc(x.move || (x.running ? '' : 'first')) + (x.whole === false && !x.running ? ' *' : '') + '</span></div>';
    }).join('');
    const today = M.ladder.length ? M.ladder[M.ladder.length - 1] : null;
    out.push(card('Value migration', today && today.move ? '<span class="fl-pill">' + esc('Today: ' + today.move) + '</span>' : '',
      '<div class="fl-ladder">' + rows + '</div>',
      'Each full session\'s value area (70% of its volume, 18:00 to 17:00 ET) against the one before. Higher or lower: the whole value area moved; overlap: the two overlap, said by where the POC went. * partial: ChartBridge does not hold that whole session.',
      [L.some(x => x.whole === false && !x.running) ? '* partial sessions shown' : '', S.weekNote ? esc(S.weekNote) : ''].filter(Boolean).join(' · ')));
    // 2. who is in control
    const C = M.control;
    if (!C) out.push(card('Who is in control', '', '<p class="fl-faint">Not shown: it needs ChartBridge 0.6.25\'s delta table (this session\'s buying and selling from 18:00 ET).</p>'));
    else {
      const n0 = v => Math.round(v).toLocaleString('en-US');
      const row = a => '<div class="fl-ctl"><span class="fl-lab">' + esc(a.label) + '</span><span class="fl-cbar"><i style="width:' + (isNum(a.buyPct) ? a.buyPct.toFixed(1) : 50) + '%"></i></span>' +
        '<span class="fl-num pos">' + n0(a.buy) + '</span><span class="fl-num neg">' + n0(a.sell) + '</span>' +
        '<span class="fl-num ' + (a.delta > 0 ? 'pos' : a.delta < 0 ? 'neg' : '') + '">' + FC.signed(a.delta) + '</span><span class="fl-num fl-faint">' + (isNum(a.buyPct) ? Math.round(a.buyPct) + '%' : '-') + '</span></div>';
      const head = '<div class="fl-ctl fl-ctl-h"><span class="fl-lab"></span><span></span><span>Bought</span><span>Sold</span><span>Delta</span><span>Buy</span></div>';
      const word = C.side === 'buyers' ? '<b class="pos">Buyers</b>' : C.side === 'sellers' ? '<b class="neg">Sellers</b>' : '<b>Even</b>';
      out.push(card('Who is in control', '<span class="fl-pill">' + word + ' now</span>',
        head + C.windows.map(row).join('') +
        '<p class="fl-flip">' + (C.flip ? 'Last change of hands: <b class="' + (C.flip.to === 'buyers' ? 'pos' : 'neg') + '">' + (C.flip.to === 'buyers' ? 'buyers' : 'sellers') + '</b> took the last 15 minutes at <span class="mono">' + FC.hm(C.flip.at) + ' ET</span>' : 'No change of hands yet this session.') + '</p>',
        'Bought: contracts traded at the offer (a buyer lifted it); sold: at the bid. Delta: bought less sold; Buy: bought as a share of both. Each window ends at the newest trade. The bar: the buy share. A change of hands: the newest minute where the rolling 15 minute delta changed sign. This session only: ChartBridge keeps the buying and selling of the running session.',
        'Counted ' + (isNum(C.from) && M.table && C.from > M.table.from + 1 ? 'since ' + FC.hm(C.from) + ' ET' : 'from 18:00 ET') + (C.missed > 0 ? ' · ' + Math.round(C.missed) + ' s missed' : ' · none missed')));
    }
    // 3. naked POCs
    const N = M.naked.slice().reverse();
    out.push(card('Naked POCs', '<span class="fl-pill">' + N.filter(n => n.state === 'naked').length + ' open</span>',
      N.length ? N.map(n => '<div class="fl-np' + (n.state === 'naked' ? '' : ' fl-dim') + '"' + (n.why ? ' title="' + esc('Could not tell: ' + n.why) + '"' : '') + '><span class="fl-lab">' + esc(n.label) + '</span><span class="fl-num">' + FC.price(n.poc, tick) + '</span>' +
        '<span class="fl-num fl-faint">' + (isNum(M.last) ? Math.abs(n.poc * tick - M.last).toFixed(2) + (n.poc * tick > M.last ? ' above' : ' below') : '') + '</span>' + (n.state === 'naked' ? '' : '<span class="fl-faint">could not tell</span>') + '</div>').join('')
        : '<p class="fl-faint">None: every earlier session\'s POC has traded since.</p>',
      'A finished session\'s POC no later session has traded at. "Could not tell": a session after it is missing or partial.'));
    // 4. where size traded
    const top = M.cells.slice(0, 5);
    out.push(card('Where size traded', '<span class="fl-pill">This session</span>',
      (top.length ? '<div class="fl-cells">' + top.map(c => '<div class="fl-cell"><span class="fl-num">' + FC.price(c.p, tick) + '</span><span class="fl-faint mono">' + FC.hm(c.t) + ' to ' + FC.hm(c.t + 1800) + '</span><span class="fl-num">' + Math.round(c.v).toLocaleString('en-US') + '</span><span class="fl-faint">' + (c.share * 100).toFixed(1) + '%</span></div>').join('') + '</div>' : '<p class="fl-faint">No session table yet.</p>') +
      (M.prints.length ? '<div class="fl-sub">Largest single trades</div>' + M.prints.map(p => '<div class="fl-cell"><span class="fl-faint mono">' + FC.hm(p.t) + ' ET</span><span class="fl-num">' + Math.round(p.size).toLocaleString('en-US') + ' contracts</span></div>').join('') : ''),
      'The prices and half hours with the most volume (ChartBridge\'s session table, exact from 18:00 ET), drawn as circles on the chart.'));
    // 5. the boxes
    out.push(card('60 and 240 minute boxes', '', M.boxes.map(b => {
      if (b.state === 'not enough') return '<div class="fl-box fl-dim"><span class="fl-lab">' + b.minutes + ' min</span><span class="fl-faint">not enough minutes yet</span></div>';
      const word = b.state === 'above' ? '<b class="pos">above</b>' : b.state === 'below' ? '<b class="neg">below</b>' : '<b>inside</b>';
      return '<div class="fl-box"><span class="fl-lab">' + b.minutes + ' min</span><span class="fl-num">' + b.lo.toFixed(2) + ' to ' + b.hi.toFixed(2) + '</span><span class="fl-faint">' + (b.hi - b.lo).toFixed(2) + ' pts</span>' + word +
        '<span class="fl-pos"><i style="left:' + b.at.toFixed(1) + '%"></i></span></div>';
    }).join(''), 'The high and low of the last 60 and 240 minutes before this one, from the 1 minute bars, and where the last price is in them.'));
    put(out.join(''));
  }
  let sideHtml = '';
  function put(html) { if (html !== sideHtml) { sideHtml = html; els.side.innerHTML = html; } }
  // the i on a card opens or closes its words (kept across the side's redraws, this panel only)
  function onInfo(e) {
    const b = e.target && e.target.closest ? e.target.closest('[data-info]') : null;
    if (!b || !els.side.contains(b)) return;
    const t = b.getAttribute('data-info');
    if (S.info.has(t)) S.info.delete(t); else S.info.add(t);
    sideHtml = ''; renderSide();
  }
  if (els.side && els.side.addEventListener) els.side.addEventListener('click', onInfo);

  /* ---------------- start */
  mountChart();
  openWeek();
  const timer = setInterval(() => { refresh(false); askWeek(false); }, 1000);
  refresh(true);
  return {
    VERSION,
    model: () => S.model,
    view: () => ({ root: S.root, tf: S.tf }),
    refresh: () => refresh(true),
    destroy() {
      S.destroyed = true; clearInterval(timer); window.removeEventListener('storage', onStorage);
      if (els.side && els.side.removeEventListener) els.side.removeEventListener('click', onInfo);
      if (S.offDrawn) S.offDrawn();
      if (S.V) { const V = S.V; S.V = null; V.onmessage = V.onclose = null; try { V.close(); } catch (e) { /* closed */ } }
      if (S.chart) { try { S.chart.destroy(); } catch (e) { /* gone */ } S.chart = null; }
    },
  };
}

window.FlowPanel = { create, VERSION };
})();
