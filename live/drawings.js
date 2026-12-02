/*
 * Drawings across charts (chart 1.62.0; Anthony 2026-11-29: "I wanted to impliment the drawings across multiple charts ...
 * mark up my larger time frame pivot zones, with labels on them and if I turn them on, I want to see them on my execution
 * charts. I also want more options for line sizes, types, colors ext. Same for drawing zones or boxes. These elements can
 * also be listed and tracked like the ohlc levels are"; layers "Every chart of that market (Recommended)").
 *
 * The Desk keeps them (GET and PUT /api/chart-drawings, POST /api/chart-drawings/retire, PUT /api/chart-layers; The Desk's
 * thedesk/chart_drawings.py), one set a market: NQ and MNQ are one market, ES and MES another. So every chart of the
 * market, whatever its timeframe, pane or PC, shows the same drawings. A layer that is on shows on every chart; off, on
 * none. Each drawing also has its own on and off in "My levels". A drawing taken off is retired on The Desk, never
 * deleted: the date it was made and every trade tagged to it stay told. With The Desk out of reach the chart keeps this
 * browser's copy, as before 1.62.0, and says so; nothing is lost and it is sent once The Desk answers.
 *
 * This file has two parts:
 *   DrawingsCore   pure: The Desk's shape to the engine's and back, which drawings are shown, what changed. No DOM;
 *                  it loads in Node for test/drawings.test.js.
 *   createStore    the browser's: reads and writes The Desk, holds the market's drawings and layers.
 * No account, no order: a drawing is a price, two times and a style.
 */
(function (root, factory) {
  if (typeof module === 'object' && module.exports) module.exports = factory();
  else root.DeskDrawings = factory();
})(typeof self !== 'undefined' ? self : this, function () {
  'use strict';
  const MARKETS = { NQ: 'NQ', MNQ: 'NQ', ES: 'ES', MES: 'ES' };
  const DESK_DEFAULT = 'http://localhost:8800';
  const DEFAULT_LAYER = 'My levels';
  const STYLE = ['color', 'width', 'dash', 'fill', 'border', 'extend', 'hidden'];
  const ZONE_ONLY = ['fill', 'border'];
  const POLL_MS = 30000;

  const marketOf = root => MARKETS[String(root || '').toUpperCase()] || null;

  /** The Desk's drawing to the engine's: {id, type, price | a, b, label, layer, tf, made, and its style fields}. */
  function toEngine(d) {
    const e = { id: d.id, type: d.kind, label: d.label || '', layer: d.layer || DEFAULT_LAYER, tf: d.tf || '', made: d.made_utc || '' };
    if (d.kind === 'hline') e.price = d.price; else { e.a = { t: d.a.t, p: d.a.p }; e.b = { t: d.b.t, p: d.b.p }; }
    const st = d.style || {};
    for (const k of STYLE) if (st[k] !== undefined) e[k] = st[k];
    return e;
  }

  /** The engine's drawing to The Desk's body: what the store keeps (its style, label, layer and timeframe). */
  function toDesk(e) {
    const d = { id: String(e.id), kind: e.type, layer: e.layer || DEFAULT_LAYER, label: String(e.label || '').slice(0, 40), tf: String(e.tf || '').slice(0, 8) };
    if (e.type === 'hline') d.price = e.price; else { d.a = { t: e.a.t, p: e.a.p }; d.b = { t: e.b.t, p: e.b.p }; }
    const style = {};
    for (const k of STYLE) {
      if (e[k] === undefined || e[k] === null) continue;
      if (ZONE_ONLY.includes(k) && e.type !== 'zone') continue;
      style[k] = e[k];
    }
    d.style = style;
    return d;
  }

  /** The drawings the chart draws: those of a layer that is on, not hidden one by one. layers: [{name, shown}]. */
  function shownOf(all, layers) {
    const off = new Set((layers || []).filter(l => l && l.shown === false).map(l => l.name));
    return all.filter(e => !off.has(e.layer || DEFAULT_LAYER) && e.hidden !== true);
  }

  const same = (x, y) => JSON.stringify(toDesk(x)) === JSON.stringify(toDesk(y));

  /** What changed between the shown drawings the chart had and the list it gives now: put (made or changed) and retire
   *  (ids taken off the chart). A drawing kept by a layer that is off is never in either list. */
  function diff(before, now) {
    const was = new Map((before || []).map(e => [String(e.id), e]));
    const put = [], seen = new Set();
    for (const e of now || []) {
      const id = String(e.id);
      seen.add(id);
      const old = was.get(id);
      if (!old || !same(old, e)) put.push(e);
    }
    const retire = [...was.keys()].filter(id => !seen.has(id));
    return { put, retire };
  }

  /** The browser's store. env: { fetch, root, onShown(list), onState(words), now } */
  function createStore(env) {
    const f = env.fetch || ((u, o) => fetch(u, o));
    let base = null, market = marketOf(env.root), all = [], layers = [], shown = [], reachable = null, busy = 0, timer = null;
    const deskBase = () => base || (base = Promise.resolve().then(() => f('/diag', { cache: 'no-store' }))
      .then(r => (r.ok ? r.json() : null)).then(j => {
        const u = j && j.desk && typeof j.desk.deskUrl === 'string' ? j.desk.deskUrl : '';
        return /^https?:\/\/[^\s"'<>]+$/.test(u) ? u.replace(/\/+$/, '') : DESK_DEFAULT;
      }, () => { base = null; return DESK_DEFAULT; }));
    const call = (method, path, body) => deskBase().then(url => f(url + path, Object.assign({ method, mode: 'cors', credentials: 'omit', cache: 'no-store' },
      body ? { headers: { 'Content-Type': 'application/json' }, body: JSON.stringify(body) } : {})))
      .then(r => r.json().catch(() => ({})).then(j => { if (!r.ok) throw new Error(j && j.detail ? j.detail : 'The Desk said ' + r.status); return j; }));
    const say = w => { if (env.onState) env.onState(w); };
    const publish = () => { shown = shownOf(all, layers); if (env.onShown) env.onShown(shown.map(e => Object.assign({}, e))); };

    function load(root) {
      market = marketOf(root);
      if (!market) { all = []; layers = []; publish(); return Promise.resolve(false); }
      const m = market;
      return call('GET', '/api/chart-drawings?market=' + encodeURIComponent(m)).then(j => {
        if (m !== market) return false;                               // another instrument was chosen meanwhile
        all = (j.drawings || []).map(toEngine);
        layers = (j.layers || []).map(l => ({ name: l.name, shown: l.shown !== false }));
        reachable = true; say(''); publish(); return true;
      }, err => { reachable = false; say('Drawings: The Desk did not answer (' + err.message + '). This browser\'s copy is shown.'); return false; });
    }

    /** The chart's list after an edit (the engine's 'drawings'): what changed goes to The Desk. ctx: the layer and the
     *  timeframe a new drawing gets. */
    function changed(list, ctx) {
      if (!market) return Promise.resolve();
      const now = (list || []).map(e => Object.assign({ layer: (ctx && ctx.layer) || DEFAULT_LAYER, tf: (ctx && ctx.tf) || '' }, e));
      const d = diff(shown, now);
      const byId = new Map(all.map(e => [String(e.id), e]));
      for (const e of d.put) byId.set(String(e.id), e);
      for (const id of d.retire) byId.delete(id);
      all = [...byId.values()];
      shown = shownOf(all, layers);
      busy++;
      const jobs = d.put.map(e => call('PUT', '/api/chart-drawings', { market, drawing: toDesk(e) }))
        .concat(d.retire.map(id => call('POST', '/api/chart-drawings/retire', { market, id })));
      return Promise.all(jobs).then(() => { reachable = true; say(''); }, err => { reachable = false; say('Drawings: not saved on The Desk (' + err.message + ').'); })
        .then(() => { busy--; });
    }

    function setLayer(name, on) {
      const l = layers.find(x => x.name === name);
      if (l) l.shown = !!on; else layers.push({ name, shown: !!on });
      publish();
      return call('PUT', '/api/chart-layers', { market, name, shown: !!on }).catch(err => say('Layers: not saved on The Desk (' + err.message + ').'));
    }

    /** A drawing's own change from "My levels" (its on and off, label, style, layer): stored, then the chart drawn again. */
    function patch(id, change) {
      const e = all.find(x => String(x.id) === String(id));
      if (!e) return Promise.resolve();
      Object.assign(e, change);
      publish();
      return call('PUT', '/api/chart-drawings', { market, drawing: toDesk(e) }).catch(err => say('Drawings: not saved on The Desk (' + err.message + ').'));
    }

    function retire(id) {
      all = all.filter(x => String(x.id) !== String(id));
      publish();
      return call('POST', '/api/chart-drawings/retire', { market, id: String(id) }).catch(err => say('Drawings: not retired on The Desk (' + err.message + ').'));
    }

    /** Read The Desk again every POLL_MS while idle(), so a drawing made on another chart or PC shows here too. */
    function poll(idle) {
      if (timer) clearInterval(timer);
      timer = setInterval(() => { if (!busy && market && (!idle || idle())) load(env.root && marketOf(env.root) ? env.root : market); }, POLL_MS);
      return () => clearInterval(timer);
    }

    return {
      load, changed, setLayer, patch, retire, poll,
      setRoot(r) { env.root = r; },
      list: () => all.map(e => Object.assign({}, e)),
      layers: () => layers.map(l => Object.assign({}, l)),
      reachable: () => reachable,
      market: () => market,
    };
  }

  /* ---------------- the panel (browser only): "My levels" and the selected drawing's style */
  const DASH_WORDS = { solid: 'Solid', dashed: 'Dashed', dotted: 'Dotted' };
  const KIND_WORDS = { hline: 'Price line', trend: 'Trend line', zone: 'Zone' };
  function el(doc, tag, attrs, ...kids) {
    const e = doc.createElement(tag);
    for (const [k, v] of Object.entries(attrs || {})) {
      if (v == null || v === false) continue;
      if (k === 'class') e.className = v; else if (k.startsWith('on')) e.addEventListener(k.slice(2), v); else e.setAttribute(k, v === true ? '' : v);
    }
    for (const c of kids.flat()) if (c != null) e.append(c.nodeType ? c : doc.createTextNode(String(c)));
    return e;
  }
  const priceWords = (e, fmt) => e.type === 'hline' ? fmt(e.price)
    : fmt(Math.min(e.a.p, e.b.p)) + (e.type === 'zone' ? ' to ' : ', ') + fmt(Math.max(e.a.p, e.b.p));

  /** env: { doc, host (an element), chart, store, layerNow(), setLayerNow(name), fmt(price) }. Returns { open(), close(),
   *  toggle(), select(id), destroy() }. Every change is the chart's own (updateDrawing) or the store's. */
  function mountPanel(env) {
    const doc = env.doc, chart = env.chart, st = env.store, fmt = env.fmt || (x => String(x));
    const box = el(doc, 'div', { class: 'dw-panel', role: 'dialog', 'aria-label': 'My levels', hidden: true });
    env.host.append(box);
    let selected = null;
    function styleRow(e) {
      const set = change => { chart.updateDrawing(e.id, change); };
      const label = el(doc, 'input', { type: 'text', maxlength: '40', value: e.label || '', placeholder: 'Label', 'aria-label': 'Label' });
      label.addEventListener('change', () => set({ label: label.value.trim() }));
      const color = el(doc, 'input', { type: 'color', value: /^#[0-9a-f]{6}$/i.test(e.color || '') ? e.color : '#c9a227', 'aria-label': 'Colour' });
      color.addEventListener('change', () => set({ color: color.value.toLowerCase() }));
      const width = el(doc, 'select', { 'aria-label': 'Line width' }, [1, 2, 3, 4].map(w => el(doc, 'option', { value: String(w), selected: (e.width || 1) === w }, w + ' px')));
      width.addEventListener('change', () => set({ width: Number(width.value) }));
      const dash = el(doc, 'select', { 'aria-label': 'Line type' }, Object.keys(DASH_WORDS).map(k => el(doc, 'option', { value: k, selected: (e.dash || 'solid') === k }, DASH_WORDS[k])));
      dash.addEventListener('change', () => set({ dash: dash.value === 'solid' ? undefined : dash.value }));
      const layer = el(doc, 'input', { type: 'text', maxlength: '24', value: e.layer || DEFAULT_LAYER, 'aria-label': 'Layer', list: 'dw-layers' });
      layer.addEventListener('change', () => { const v = layer.value.trim(); if (v) set({ layer: v }); });
      const zone = e.type !== 'zone' ? [] : [
        el(doc, 'label', null, 'Fill ', (() => { const r = el(doc, 'input', { type: 'range', min: '0', max: '1', step: '0.05', value: String(typeof e.fill === 'number' ? e.fill : 0.1), 'aria-label': 'Fill strength' }); r.addEventListener('change', () => set({ fill: Number(r.value) })); return r; })()),
        el(doc, 'label', null, (() => { const c = el(doc, 'input', { type: 'checkbox', checked: e.border !== false }); c.addEventListener('change', () => set({ border: c.checked ? undefined : false })); return c; })(), ' Border'),
        el(doc, 'label', null, (() => { const c = el(doc, 'input', { type: 'checkbox', checked: e.extend === true }); c.addEventListener('change', () => set({ extend: c.checked || undefined })); return c; })(), ' Extend right')];
      return el(doc, 'div', { class: 'dw-style' }, el(doc, 'b', null, KIND_WORDS[e.type] || 'Drawing'), label, color, width, dash, layer, ...zone);
    }
    function draw() {
      const all = st.list(), layers = st.layers();
      const names = [...new Set([DEFAULT_LAYER, ...layers.map(l => l.name), ...all.map(e => e.layer || DEFAULT_LAYER)])];
      const sel = selected && chart.selectedDrawing ? chart.selectedDrawing() : null;
      const newLayer = el(doc, 'input', { type: 'text', maxlength: '24', value: env.layerNow(), list: 'dw-layers', 'aria-label': 'The layer new drawings go to' });
      newLayer.addEventListener('change', () => { const v = newLayer.value.trim(); if (v) env.setLayerNow(v); });
      box.replaceChildren(
        el(doc, 'div', { class: 'dw-head' }, el(doc, 'b', null, 'My levels'), el(doc, 'span', { class: 'dw-fine' },
          st.reachable() === false ? 'The Desk did not answer: this browser\'s copy.' : 'On every chart of ' + (st.market() || 'this market') + '.'),
          el(doc, 'button', { type: 'button', class: 'btn', onclick: () => close() }, 'Close')),
        el(doc, 'datalist', { id: 'dw-layers' }, names.map(n => el(doc, 'option', { value: n }))),
        sel ? styleRow(sel) : el(doc, 'p', { class: 'dw-fine' }, 'Select a drawing on the chart to change its label, colour, width, line type or layer.'),
        el(doc, 'div', { class: 'dw-layers' }, el(doc, 'span', { class: 'dw-fine' }, 'Layers:'),
          names.map(n => { const on = (layers.find(l => l.name === n) || { shown: true }).shown !== false;
            const c = el(doc, 'input', { type: 'checkbox', checked: on });
            c.addEventListener('change', () => { st.setLayer(n, c.checked).then(draw); });
            return el(doc, 'label', { class: 'dw-layer', 'data-on': String(on) }, c, ' ', n); }),
          el(doc, 'label', { class: 'dw-fine' }, 'New drawings go to ', newLayer)),
        all.length ? el(doc, 'table', { class: 'dw-list' },
          el(doc, 'thead', null, el(doc, 'tr', null, ['On', 'Label', 'Kind', 'Price', 'Layer', 'Drawn on', 'Made', ''].map(t => el(doc, 'th', { scope: 'col' }, t)))),
          el(doc, 'tbody', null, all.map(e => {
            const on = el(doc, 'input', { type: 'checkbox', checked: e.hidden !== true, 'aria-label': 'Show ' + (e.label || KIND_WORDS[e.type]) });
            on.addEventListener('change', () => { st.patch(e.id, { hidden: on.checked ? undefined : true }).then(draw); });
            const name = el(doc, 'input', { type: 'text', maxlength: '40', value: e.label || '', placeholder: 'no label', 'aria-label': 'Rename' });
            name.addEventListener('change', () => { st.patch(e.id, { label: name.value.trim() }).then(draw); });
            const out = el(doc, 'button', { type: 'button', class: 'btn', title: 'Take it off every chart (kept on The Desk with its date)' }, 'Retire');
            out.addEventListener('click', () => { if (out.dataset.sure) st.retire(e.id).then(draw); else { out.dataset.sure = '1'; out.textContent = 'Retire it?'; } });
            return el(doc, 'tr', { 'data-id': e.id }, el(doc, 'td', null, on), el(doc, 'td', null, name), el(doc, 'td', null, KIND_WORDS[e.type] || e.type),
              el(doc, 'td', { class: 'dw-num' }, priceWords(e, fmt)), el(doc, 'td', null, e.layer || DEFAULT_LAYER), el(doc, 'td', null, e.tf || ''),
              el(doc, 'td', null, (e.made || '').slice(0, 10)), el(doc, 'td', null, out));
          })))
          : el(doc, 'p', { class: 'dw-fine' }, 'No drawing on this market yet. Draw a price line, a trend line or a zone.'));
    }
    function open() { box.hidden = false; draw(); }
    function close() { box.hidden = true; }
    return {
      open, close, toggle() { if (box.hidden) open(); else close(); },
      select(id) { selected = id; if (!box.hidden) draw(); },
      refresh() { if (!box.hidden) draw(); },
      destroy() { box.remove(); },
    };
  }

  return { MARKETS, DEFAULT_LAYER, STYLE, marketOf, toEngine, toDesk, shownOf, diff, createStore, mountPanel };
});
