/*
 * Drawings across charts (chart 1.62.0; Anthony 2026-11-29: "I wanted to impliment the drawings across multiple charts ...
 * mark up my larger time frame pivot zones, with labels on them and if I turn them on, I want to see them on my execution
 * charts. I also want more options for line sizes, types, colors ext. Same for drawing zones or boxes. These elements can
 * also be listed and tracked like the ohlc levels are"; layers "Every chart of that market (Recommended)").
 *
 * The Desk keeps them (GET and PUT /api/chart-drawings, POST /api/chart-drawings/retire, PUT /api/chart-layers; The Desk's
 * thedesk/chart_drawings.py), one set a market: NQ and MNQ are one market, ES and MES another. So every chart of the
 * market, whatever its timeframe, pane or PC, shows the same drawings. 1.66.0: which layers a chart shows is that chart's
 * own (see "layers per chart" below); a drawing's own on and off in "My levels" stays on every chart. A move, a style or a
 * label made on one chart shows on every chart of the page at once (one copy a page, createHub) and on another PC within
 * a few seconds (The Desk read every 5 s while the page is in view). A drawing taken off is retired on The Desk, never
 * deleted: the date it was made and every trade tagged to it stay told. With The Desk out of reach the chart keeps this
 * browser's copy, as before 1.62.0, and says so; nothing is lost and it is sent once The Desk answers.
 *
 * This file has two parts:
 *   DrawingsCore   pure: The Desk's shape to the engine's and back, which drawings are shown, what changed. No DOM;
 *                  it loads in Node for test/drawings.test.js.
 *   createHub      the page's (one a page, pageHub): reads and writes The Desk, holds each market's drawings and layers.
 *   createStore    one chart's: its view of the layers, what it shows, its edits.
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
  const POLL_MS = 5000;                // 1.66.0: was 30 s per chart; now once a market a page, while it is in view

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
  function shownOf(all, layers, tf) {
    const off = new Set((layers || []).filter(l => l && l.shown === false).map(l => l.name));
    return all.filter(e => !off.has(e.layer || DEFAULT_LAYER) && e.hidden !== true && (tf === undefined || ownHere(e, tf)));
  }
  /* 1.66.0 (Anthony 2026-12-03, "Only on that chart (Recommended)": "A plain drawing stays on the chart you drew it on (that
     market and timeframe, e.g. NQ 1 hour, on every PC). To share it, put it in a named set (like 'HTF zones') and switch
     that set on for other charts. Today's existing drawings stay on the timeframe they were drawn on."): a drawing of the
     default layer ("This chart only" on screen; "My levels" on The Desk, as before) shows only on charts of its timeframe
     (its recorded tf, "Drawn on"); a named set's drawings on any chart where the set is on. A plain drawing with no
     recorded timeframe (the page always records one; only another writer to The Desk could leave it out) shows on every
     chart of its market and is flagged in My levels. */
  /* A Range chart records its size (range40): a plain drawing recorded as bare "range" (before its size was recorded) shows
     on every Range chart of its market, flagged in My levels as the no-timeframe case is. */
  const ownHere = (e, tf) => (e.layer || DEFAULT_LAYER) !== DEFAULT_LAYER || !e.tf || e.tf === tf
    || (e.tf === 'range' && /^range\d*$/.test(String(tf)));
  const PLAIN_WORDS = 'This chart only';
  /** A layer as the page names it: the default layer is "This chart only". */
  const layerWords = name => (!name || name === DEFAULT_LAYER ? PLAIN_WORDS : name);
  /** What was typed in a layer box, as kept: "This chart only" (or the old "My levels") is the default layer. */
  const layerOfWords = v => { const n = layerName(v); return !n || n.toLowerCase() === PLAIN_WORDS.toLowerCase() ? DEFAULT_LAYER : n; };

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

  /* ---------------- 1.66.0, layers per chart (Anthony 2026-12-03: "what about the layer system we had, where we can turn on or
     off the drawing set per chart individually"; a new layer "Only where drawn"). The layers and their drawings stay The
     Desk's, shared by every chart and PC; which layers a chart shows is that chart's own VIEW, saved with the workspace
     layout (a single chart: with its page): { on: { NQ: { <layer>: true | false }, ES: {...} }, draw: <the layer new
     drawings go to> }. A chart's first read of a market (every chart at the upgrade, and a new chart) takes each layer as
     The Desk shows it, so nothing seen before 1.66.0 goes away; a layer that turns up after that starts off on every chart
     but the one it was drawn on. A drawing's own on and off ("hidden") stays The Desk's, on every chart. */
  const MAX_VIEW_LAYERS = 1000;   // 1.66.1: any number of sets (The Desk keeps at most 500 drawings a market, so far fewer can exist)
  const VIEW_MARKETS = ['NQ', 'ES'];
  const layerName = v => {
    if (typeof v !== 'string') return '';
    const s = v.split(/\s+/).filter(Boolean).join(' ');
    return s.length && s.length <= 24 && !/[\u0000-\u001f\u007f]/.test(s) ? s : '';
  };

  /** A chart's view as kept: bad shapes dropped; null when nothing is left. Never throws. */
  function cleanView(v) {
    if (!v || typeof v !== 'object' || Array.isArray(v)) return null;
    const out = { on: {} };
    const on = v.on && typeof v.on === 'object' && !Array.isArray(v.on) ? v.on : {};
    for (const m of VIEW_MARKETS) {
      const src = on[m];
      if (!src || typeof src !== 'object' || Array.isArray(src)) continue;
      const one = {};
      let n = 0;
      for (const [k, val] of Object.entries(src)) {
        const name = layerName(k);
        if (!name || name !== k || typeof val !== 'boolean' || n >= MAX_VIEW_LAYERS) continue;
        one[name] = val; n++;
      }
      out.on[m] = one;
    }
    const draw = layerName(v.draw);
    if (draw) out.draw = draw;
    if (v.start === 'default') out.start = 'default';   // a chart added after 1.66.0: only the default layer on at its first read
    return Object.keys(out.on).length || out.draw || out.start ? out : null;
  }

  /** The market's layers as The Desk tells them: [{name, shown}], the default layer and every drawing's layer included. */
  function deskLayers(all, layers) {
    const out = new Map([[DEFAULT_LAYER, { name: DEFAULT_LAYER, shown: true }]]);
    for (const l of layers || []) if (l && l.name) out.set(l.name, { name: l.name, shown: l.shown !== false });
    for (const e of all || []) { const n = e.layer || DEFAULT_LAYER; if (!out.has(n)) out.set(n, { name: n, shown: true }); }
    return [...out.values()];
  }

  /** The view after The Desk's layers were read (layers: deskLayers). The market's first read takes every layer as The Desk
   *  shows it; a layer not seen before starts off, unless it is in `mine` (drawn on this chart: on). { view, changed } */
  function adopt(view, market, layers, mine) {
    const v = cleanView(view) || { on: {} };
    const own = mine || new Set();
    let changed = false;
    if (!v.on[market]) {
      v.on[market] = {};
      /* a chart's first read of the market: as The Desk shows each layer (every chart at the upgrade), or, for a chart added
         after 1.66.0 (start: 'default', Anthony 2026-12-03), only "My levels" on */
      for (const l of layers) v.on[market][l.name] = v.start === 'default' ? l.name === DEFAULT_LAYER : l.shown !== false;
      changed = true;
    }
    const on = v.on[market];
    for (const l of layers) if (!(l.name in on)) { on[l.name] = false; changed = true; }
    for (const n of own) if (on[n] !== true) { on[n] = true; changed = true; }
    const names = Object.keys(on);
    if (names.length > MAX_VIEW_LAYERS) {                // too many kept: the names no longer on The Desk go first
      const live = new Set(layers.map(l => l.name));
      for (const n of names) { if (Object.keys(on).length <= MAX_VIEW_LAYERS) break; if (!live.has(n)) delete on[n]; }
      changed = true;
    }
    return { view: v, changed };
  }

  /** The layers as this chart shows them: [{name, shown}]. Without a view of the market yet, as The Desk shows them. */
  function paneLayers(view, market, layers) {
    const on = view && view.on && view.on[market];
    const fresh = !!view && view.start === 'default';
    return layers.map(l => ({ name: l.name, shown: on && typeof on[l.name] === 'boolean' ? on[l.name] : fresh ? l.name === DEFAULT_LAYER : l.shown !== false }));
  }

  /** One page's drawings (1.66.0): every chart of a market on the page shares one copy, so a change made on one chart shows
   *  on the others at once; The Desk is read once a market every POLL_MS (5 s, only while the page is in view), and a
   *  change made in another window of this PC is read at once (a BroadcastChannel, env.broadcast). env: { fetch, pollMs,
   *  broadcast, doc } */
  function createHub(env) {
    const f = env.fetch || ((u, o) => fetch(u, o));
    const pollMs = env.pollMs || POLL_MS;
    const doc = env.doc || null;
    let base = null, timer = null;
    const deskBase = () => base || (base = Promise.resolve().then(() => f('/diag', { cache: 'no-store' }))
      .then(r => (r.ok ? r.json() : null)).then(j => {
        const u = j && j.desk && typeof j.desk.deskUrl === 'string' ? j.desk.deskUrl : '';
        return /^https?:\/\/[^\s"'<>]+$/.test(u) ? u.replace(/\/+$/, '') : DESK_DEFAULT;
      }, () => { base = null; return DESK_DEFAULT; }));
    const call = (method, path, body) => deskBase().then(url => f(url + path, Object.assign({ method, mode: 'cors', credentials: 'omit', cache: 'no-store' },
      body ? { headers: { 'Content-Type': 'application/json' }, body: JSON.stringify(body) } : {})))
      .then(r => r.json().catch(() => ({})).then(j => { if (!r.ok) throw new Error(j && j.detail ? j.detail : 'The Desk said ' + r.status); return j; }));
    const entries = new Map();
    function entry(m) {
      let e = entries.get(m);
      if (!e) { e = { market: m, all: [], layers: [], read: false, reachable: null, stores: new Set(), busy: 0, seq: 0, sig: null, inflight: null }; entries.set(m, e); }
      return e;
    }
    const chan = env.broadcast === true && typeof BroadcastChannel === 'function' ? new BroadcastChannel('chart-drawings-v1')
      : env.broadcast && typeof env.broadcast.postMessage === 'function' ? env.broadcast : null;
    const notify = e => { for (const s of [...e.stores]) s.publish(); };
    const tell = (e, words) => { for (const s of [...e.stores]) s.say(words); };

    /** Reads the market. Resolves { ok, applied, changed, err }: applied false when an edit here began meanwhile (the
     *  next read takes it), changed when The Desk's answer differs from the last one taken. */
    function read(m) {
      const e = entry(m);
      if (e.inflight) return e.inflight;
      const seq = e.seq;
      const was = e.reachable;
      e.inflight = call('GET', '/api/chart-drawings?market=' + encodeURIComponent(m)).then(j => {
        e.inflight = null;
        e.reachable = true;
        if (was === false) tell(e, '');
        if (e.busy || seq !== e.seq) return { ok: true, applied: false, changed: false };
        const sig = JSON.stringify([j.drawings || [], j.layers || []]);
        const changed = sig !== e.sig;
        e.all = (j.drawings || []).map(toEngine);
        e.layers = (j.layers || []).map(l => ({ name: l.name, shown: l.shown !== false }));
        e.read = true; e.sig = sig;
        return { ok: true, applied: true, changed };
      }, err => {
        e.inflight = null;
        e.reachable = false;
        return { ok: false, applied: false, changed: false, err };
      });
      return e.inflight;
    }

    /** Sends an edit made here; the other windows of this PC read again once it is stored. */
    function write(e, jobs) {
      e.busy++;
      return Promise.all(jobs.map(j => call(j[0], j[1], j[2]))).then(() => {
        e.reachable = true; tell(e, '');
        if (chan) { try { chan.postMessage({ market: e.market }); } catch (err) { /* another window reads at its next poll */ } }
        return true;
      }, err => { e.reachable = false; tell(e, 'Drawings: not saved on The Desk (' + err.message + ').'); return false; })
        .then(ok => { e.busy--; return ok; });
    }

    function refresh(m) {
      const e = entries.get(m);
      if (!e || !e.stores.size || e.busy) return Promise.resolve(null);
      const was = e.reachable;
      return read(m).then(r => {
        if (r.ok && r.applied && r.changed) notify(e);
        if (!r.ok && r.err && was !== false) tell(e, 'Drawings: The Desk did not answer (' + r.err.message + '). This browser\'s copy is shown.');   // once, not every poll
        return r;
      });
    }
    if (chan) chan.onmessage = ev => { const m = ev && ev.data && ev.data.market; if (typeof m === 'string' && entries.has(m)) refresh(m); };

    let polling = 0;
    const visible = () => !doc || doc.visibilityState !== 'hidden';
    const tick = () => { if (visible()) for (const m of entries.keys()) refresh(m); };
    const onVis = () => { if (visible()) tick(); };
    function startPoll() {
      polling++;
      if (!timer) {
        timer = setInterval(tick, pollMs);
        if (doc && doc.addEventListener) doc.addEventListener('visibilitychange', onVis);
      }
      let done = false;
      return () => {
        if (done) return;
        done = true;
        if (--polling <= 0 && timer) { clearInterval(timer); timer = null; if (doc && doc.removeEventListener) doc.removeEventListener('visibilitychange', onVis); }
      };
    }
    return { entry, read, write, refresh, startPoll, call };
  }

  let pageHubOne = null;
  /** The page's one hub (the browser's): every chart of the page shares it. */
  function pageHub() {
    if (!pageHubOne) pageHubOne = createHub({ broadcast: true, doc: typeof document !== 'undefined' ? document : null });
    return pageHubOne;
  }

  /** One chart's store. env: { hub (else its own), fetch, root, view (this chart's layers), onView(view), onShown(list),
   *  onState(words) } */
  function createStore(env) {
    const hub = env.hub || createHub({ fetch: env.fetch, pollMs: env.pollMs });
    let market = marketOf(env.root), e = null, shown = [], view = cleanView(env.view) || { on: {} };
    const mine = new Set();                              // layers drawn here before this chart had read The Desk
    const saveView = () => { if (env.onView) env.onView(JSON.parse(JSON.stringify(view))); };
    const desk = () => (e ? deskLayers(e.all, e.layers) : []);
    const here = () => paneLayers(view, market, desk());
    const self = {
      say(w) { if (env.onState) env.onState(w); },
      publish() {
        if (!e) { shown = []; if (env.onShown) env.onShown([]); return; }
        if (e.read) {
          const r = adopt(view, market, desk(), mine);
          if (r.changed) { view = r.view; saveView(); }
          mine.clear();
        }
        shown = shownOf(e.all, here(), env.tf ? env.tf() : undefined);
        if (env.onShown) env.onShown(shown.map(x => Object.assign({}, x)));
      },
    };
    function attach(m) {
      if (e && e.market === m) return;
      if (e) e.stores.delete(self);
      e = m ? hub.entry(m) : null;
      if (e) e.stores.add(self);
    }
    attach(market);
    /** This chart now shows layer `name` (drawn here, or a drawing moved to it here). */
    function mark(name) {
      if (e && e.read && view.on[market]) view.on[market][name] = true; else mine.add(name);
    }
    const isOnHere = name => { const l = here().find(x => x.name === name); return !!l && l.shown; };

    function load(root) {
      market = marketOf(root);
      attach(market);
      if (!market) { self.publish(); return Promise.resolve(false); }
      const m = market;
      if (e.read) self.publish();                         // another chart of the page has it already: at once
      return hub.read(m).then(r => {
        if (m !== market) return false;                   // another instrument was chosen meanwhile
        if (!r.ok) { self.say('Drawings: The Desk did not answer (' + r.err.message + '). This browser\'s copy is shown.'); return false; }
        self.say('');
        if (r.applied && r.changed) { for (const s of [...e.stores]) if (s !== self) s.publish(); }
        self.publish();
        return true;
      });
    }

    /** The chart's list after an edit (the engine's 'drawings'): every chart of the page shows it at once, and what changed
     *  goes to The Desk. ctx: the layer and the timeframe a new drawing gets. */
    function changed(list, ctx) {
      if (!market || !e) return Promise.resolve();
      const now = (list || []).map(x => Object.assign({ layer: (ctx && ctx.layer) || view.draw || DEFAULT_LAYER, tf: (ctx && ctx.tf) || '' }, x));
      const d = diff(shown, now);
      if (!d.put.length && !d.retire.length) return Promise.resolve();
      const before = JSON.stringify(view);
      const byId = new Map(e.all.map(x => [String(x.id), x]));
      for (const x of d.put) {
        const old = byId.get(String(x.id)), L = x.layer || DEFAULT_LAYER;
        if ((!old || (old.layer || DEFAULT_LAYER) !== L) && !isOnHere(L)) mark(L);
        byId.set(String(x.id), x);
      }
      for (const id of d.retire) byId.delete(id);
      e.all = [...byId.values()]; e.seq++; e.sig = null;
      for (const s of [...e.stores]) s.publish();
      if (JSON.stringify(view) !== before) saveView();
      return hub.write(e, d.put.map(x => ['PUT', '/api/chart-drawings', { market, drawing: toDesk(x) }])
        .concat(d.retire.map(id => ['POST', '/api/chart-drawings/retire', { market, id }])));
    }

    /** A layer on or off on THIS chart only (1.66.0); saved with the chart's view. */
    function setLayer(name, on) {
      if (!market) return Promise.resolve();
      if (!view.on[market]) view = adopt(view, market, desk(), mine).view;
      view.on[market][name] = !!on;
      saveView();
      self.publish();
      return Promise.resolve();
    }

    /** A drawing's own change from "My levels" (its on and off, label, style, layer): every chart, then The Desk. */
    function patch(id, change) {
      const x = e && e.all.find(y => String(y.id) === String(id));
      if (!x) return Promise.resolve();
      const before = JSON.stringify(view);
      Object.assign(x, change);
      if (change && change.layer && !isOnHere(change.layer)) mark(change.layer);
      e.seq++; e.sig = null;
      for (const s of [...e.stores]) s.publish();
      if (JSON.stringify(view) !== before) saveView();
      return hub.write(e, [['PUT', '/api/chart-drawings', { market, drawing: toDesk(x) }]]);
    }

    function retire(id) {
      if (!e) return Promise.resolve();
      e.all = e.all.filter(y => String(y.id) !== String(id)); e.seq++; e.sig = null;
      for (const s of [...e.stores]) s.publish();
      return hub.write(e, [['POST', '/api/chart-drawings/retire', { market, id: String(id) }]]);
    }

    /** The page reads The Desk again every POLL_MS (once a market, however many charts), so a drawing made or moved on
     *  another PC shows here within seconds. Returns the undo (this chart stops listening). */
    function poll() {
      const stop = hub.startPoll();
      return () => { stop(); if (e) e.stores.delete(self); e = null; };
    }

    return {
      load, changed, setLayer, patch, retire, poll,
      setRoot(r) { env.root = r; market = marketOf(r); attach(market); },
      /** This browser's own copy, shown on the chart before The Desk answers (live.js resetData): kept in the page's copy
       *  while The Desk has not been read, so another chart's change never takes it off this chart. */
      seed(list) {
        if (!e || e.read) return;
        const ids = new Set(e.all.map(x => String(x.id)));
        const own = x => Object.assign({ layer: DEFAULT_LAYER, tf: env.tf ? env.tf() : '' }, x);   // this chart's own copy: its timeframe
        for (const x of Array.isArray(list) ? list : []) if (x && x.id != null && !ids.has(String(x.id))) e.all.push(own(x));
        shown = (Array.isArray(list) ? list : []).map(own);
      },
      /** 1.66.0: this chart's timeframe changed: its own plain drawings are another set */
      retf() { if (e) self.publish(); },
      setDraw(name) { view.draw = layerOfWords(name); saveView(); },
      drawLayer: () => view.draw || DEFAULT_LAYER,
      view: () => JSON.parse(JSON.stringify(view)),
      list: () => (e ? e.all.map(x => Object.assign({}, x)) : []),
      layers: () => here(),
      reachable: () => (e ? e.reachable : null),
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

  let panels = 0;
  /** env: { doc, host (an element), chart, store, layerNow(), setLayerNow(name), tf() (1.66.1: this chart's timeframe), fmt(price), title() (this chart's name, as
   *  "MNQ 1m") }. Returns { open(), close(), toggle(), select(id), refresh(), isOpen(), destroy() }. Every change is the
   *  chart's own (updateDrawing) or the store's. 1.66.0: the layer switches are this chart's own. */
  function mountPanel(env) {
    const doc = env.doc, chart = env.chart, st = env.store, fmt = env.fmt || (x => String(x));
    const box = el(doc, 'div', { class: 'dw-panel', role: 'dialog', 'aria-label': 'My levels', hidden: true });
    const listId = 'dw-layers-' + (++panels);
    env.host.append(box);
    let selected = null, pending = false;
    /* 1.66.0: The Desk is read every 5 s; a box being typed in is never drawn over: the panel is drawn again when it is left */
    const typing = () => { const a = doc.activeElement; return !!a && box.contains(a) && (a.tagName === 'SELECT' || (a.tagName === 'INPUT' && a.type !== 'checkbox' && a.type !== 'range')); };
    box.addEventListener('focusout', () => setTimeout(() => { if (pending && !box.hidden && !typing()) { pending = false; draw(); } }, 0));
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
      const layer = el(doc, 'input', { type: 'text', maxlength: '24', value: layerWords(e.layer), 'aria-label': 'Layer: This chart only, or a named set to share it', list: listId });
      /* 1.66.1: "This chart only" ties the drawing to the chart this panel is open on (its timeframe or Range size), as the chip */
      layer.addEventListener('change', () => { const L = layerOfWords(layer.value); set(L === DEFAULT_LAYER && env.tf ? { layer: L, tf: env.tf() } : { layer: L }); });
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
      const newLayer = el(doc, 'input', { type: 'text', maxlength: '24', value: layerWords(env.layerNow()), list: listId, 'aria-label': 'The layer new drawings go to' });
      newLayer.addEventListener('change', () => { const v = newLayer.value.trim(); if (v) env.setLayerNow(v); });
      const mk = st.market() || 'this market', here = env.title ? env.title() : '';
      box.replaceChildren(
        el(doc, 'div', { class: 'dw-head' }, el(doc, 'b', null, 'My levels' + (here ? ': ' + here : '')), el(doc, 'span', { class: 'dw-fine' },
          st.reachable() === false ? 'The Desk did not answer: this browser\'s copy.' : 'A drawing in This chart only stays on ' + mk + ' ' + (here.split(' ')[1] || 'this timeframe') + '; a named set is shared with every chart of ' + mk + ' where you tick it.'),
          el(doc, 'button', { type: 'button', class: 'btn', onclick: () => close() }, 'Close')),
        el(doc, 'datalist', { id: listId }, names.map(n => el(doc, 'option', { value: layerWords(n) }))),
        sel ? styleRow(sel) : el(doc, 'p', { class: 'dw-fine' }, 'Select a drawing on the chart to change its label, colour, width, line type or layer.'),
        el(doc, 'div', { class: 'dw-layers' }, el(doc, 'span', { class: 'dw-fine' }, 'Layers on this chart:'),
          names.map(n => { const on = (layers.find(l => l.name === n) || { shown: true }).shown !== false;
            const c = el(doc, 'input', { type: 'checkbox', checked: on, 'aria-label': n + ' on this chart' });
            c.addEventListener('change', () => { st.setLayer(n, c.checked).then(draw); });
            return el(doc, 'label', { class: 'dw-layer', 'data-on': String(on) }, c, ' ', layerWords(n)); }),
          el(doc, 'label', { class: 'dw-fine' }, 'New drawings go to ', newLayer)),
        all.length ? el(doc, 'table', { class: 'dw-list' },
          el(doc, 'thead', null, el(doc, 'tr', null, ['On', 'Label', 'Kind', 'Price', 'Layer', 'Drawn on', 'Made', ''].map(t => el(doc, 'th', { scope: 'col', title: t === 'On' ? 'A drawing\'s own switch: on or off on every chart' : null }, t)))),
          el(doc, 'tbody', null, all.map(e => {
            const on = el(doc, 'input', { type: 'checkbox', checked: e.hidden !== true, 'aria-label': 'Show ' + (e.label || KIND_WORDS[e.type]) + ' on every chart' });
            on.addEventListener('change', () => { st.patch(e.id, { hidden: on.checked ? undefined : true }).then(draw); });
            const name = el(doc, 'input', { type: 'text', maxlength: '40', value: e.label || '', placeholder: 'no label', 'aria-label': 'Rename' });
            name.addEventListener('change', () => { st.patch(e.id, { label: name.value.trim() }).then(draw); });
            const out = el(doc, 'button', { type: 'button', class: 'btn', title: 'Take it off every chart (kept on The Desk with its date)' }, 'Retire');
            out.addEventListener('click', () => { if (out.dataset.sure) st.retire(e.id).then(draw); else { out.dataset.sure = '1'; out.textContent = 'Retire it?'; } });
            return el(doc, 'tr', { 'data-id': e.id }, el(doc, 'td', null, on), el(doc, 'td', null, name), el(doc, 'td', null, KIND_WORDS[e.type] || e.type),
              el(doc, 'td', { class: 'dw-num' }, priceWords(e, fmt)), el(doc, 'td', null, layerWords(e.layer)), el(doc, 'td', null, (e.layer || DEFAULT_LAYER) !== DEFAULT_LAYER ? e.tf || ''
                : !e.tf ? el(doc, 'span', { class: 'dw-flag', title: 'No timeframe recorded: shown on every chart of the market' }, 'none: every chart')
                : e.tf === 'range' ? el(doc, 'span', { class: 'dw-flag', title: 'No Range size recorded: shown on every Range chart of the market' }, 'range: every Range chart')
                : e.tf),
              el(doc, 'td', null, (e.made || '').slice(0, 10)), el(doc, 'td', null, out));
          })))
          : el(doc, 'p', { class: 'dw-fine' }, 'No drawing on this market yet. Draw a price line, a trend line or a zone.'));
    }
    function open() { box.hidden = false; pending = false; draw(); }
    function close() { box.hidden = true; }
    function refresh() { if (box.hidden) return; if (typing()) { pending = true; return; } pending = false; draw(); }
    return {
      open, close, toggle() { if (box.hidden) open(); else close(); },
      select(id) { selected = id; refresh(); },
      refresh, isOpen: () => !box.hidden,
      destroy() { box.remove(); },
    };
  }

  /* ---------------- 1.66.1 (Anthony 2026-12-03: "each drawing on a chart lives on its own chart. If I make a drawing to a chart
     and want to add it to a layer group, we have a simple and easy way to do that, not a million menu's or options. Then we
     have the option to turn that layer on whatever chart we want"): the two everyday actions without My levels.
     mountChip: a selected drawing gets one small chip beside it naming its set; a click lists the sets, "This chart only"
     and a "New set" box; a pick moves the drawing at once.
     mountSets: one checklist of every set for THIS chart, ticked where it is on. */
  function popClose(doc, box, close, opener) {
    doc.addEventListener('keydown', e => { if (e.key === 'Escape' && !box.hidden) { e.stopPropagation(); close(); } }, true);
    doc.addEventListener('pointerdown', e => { if (!box.hidden && !box.contains(e.target) && !(opener && opener.contains(e.target))) close(); }, true);
  }
  /** The sets of the market, named ones only, in The Desk's order. */
  const namedSets = st => [...new Set(st.layers().map(l => l.name).concat(st.list().map(e => e.layer || DEFAULT_LAYER)))].filter(n => n !== DEFAULT_LAYER);

  /** env: { doc, host (the chart's element), canvas, chart, store, tf() (this chart's timeframe) } */
  function mountChip(env) {
    const doc = env.doc, chart = env.chart, st = env.store;
    const chip = el(doc, 'button', { type: 'button', class: 'dw-chip', hidden: true, title: 'This drawing\'s set: click to move it' });
    const list = el(doc, 'div', { class: 'dw-chip-list', role: 'menu', 'aria-label': 'Move the drawing to', hidden: true });
    env.host.append(chip, list);
    let id = null, at = null;
    const where = e => { const h = env.host.getBoundingClientRect(); return { x: e.clientX - h.left, y: e.clientY - h.top }; };
    const note = e => { if (e.target === env.canvas && e.button === 0) at = where(e); };
    env.canvas.addEventListener('pointerdown', note, true);
    env.canvas.addEventListener('pointerup', note, true);
    const closeList = () => { list.hidden = true; list.replaceChildren(); };
    function place() {
      const d = id && chart.selectedDrawing ? chart.selectedDrawing() : null;
      if (!d || !at) { chip.hidden = true; closeList(); return; }
      chip.textContent = layerWords(d.layer);
      chip.style.left = Math.round(at.x + 14) + 'px';
      chip.style.top = Math.max(4, Math.round(at.y - 30)) + 'px';
      chip.hidden = false;
    }
    function move(layer) {
      const d = chart.selectedDrawing && chart.selectedDrawing();
      closeList();
      if (!d) return;
      /* "This chart only" from the chip means THIS chart: the drawing takes this chart's timeframe */
      chart.updateDrawing(d.id, layer === DEFAULT_LAYER ? { layer, tf: env.tf() } : { layer });
      place();
    }
    function openList() {
      const d = chart.selectedDrawing && chart.selectedDrawing();
      if (!d) return;
      const cur = d.layer || DEFAULT_LAYER;
      const pick = (name, words) => el(doc, 'button', { type: 'button', role: 'menuitemradio', class: 'dw-chip-opt', 'aria-checked': String(name === cur), onclick: () => move(name) }, words);
      const box = el(doc, 'input', { type: 'text', maxlength: '24', placeholder: 'New set: type a name, Enter', 'aria-label': 'New set' });
      box.addEventListener('keydown', e => {
        if (e.key !== 'Enter') return;
        e.preventDefault();
        const n = layerOfWords(box.value);
        if (layerName(box.value)) move(n);
      });
      list.replaceChildren(pick(DEFAULT_LAYER, PLAIN_WORDS), ...namedSets(st).map(n => pick(n, n)), box);
      list.style.left = chip.style.left;
      list.style.top = (parseInt(chip.style.top, 10) + 26) + 'px';
      list.hidden = false;
      box.focus();
    }
    chip.addEventListener('click', () => { if (list.hidden) openList(); else closeList(); });
    popClose(doc, list, closeList, chip);
    const offs = [chart.on('drawingSelect', x => { id = x; place(); }), chart.on('drawings', () => { if (id) place(); })];
    env.canvas.addEventListener('wheel', () => { chip.hidden = true; closeList(); }, { passive: true });
    return {
      isOpen: () => !list.hidden, shown: () => !chip.hidden, text: () => chip.textContent,
      destroy() { for (const off of offs) off(); env.canvas.removeEventListener('pointerdown', note, true); env.canvas.removeEventListener('pointerup', note, true); chip.remove(); list.remove(); },
    };
  }

  /** env: { doc, host, store }: open() shows the checklist of every set for THIS chart. */
  function mountSets(env) {
    const doc = env.doc, st = env.store;
    const box = el(doc, 'div', { class: 'dw-sets', role: 'dialog', 'aria-label': 'Sets on this chart', hidden: true });
    env.host.append(box);
    const close = () => { box.hidden = true; };
    function draw() {
      const on = new Map(st.layers().map(l => [l.name, l.shown !== false]));
      const row = (name, words) => {
        const c = el(doc, 'input', { type: 'checkbox', checked: on.has(name) ? on.get(name) : name === DEFAULT_LAYER, 'aria-label': words + ' on this chart' });
        c.addEventListener('change', () => { st.setLayer(name, c.checked); });
        return el(doc, 'label', { class: 'dw-sets-row' }, c, ' ', words);
      };
      const named = namedSets(st);
      box.replaceChildren(el(doc, 'div', { class: 'dw-sets-head' }, el(doc, 'b', null, 'Sets on this chart'),
        el(doc, 'button', { type: 'button', class: 'btn', onclick: close }, 'Close')),
      row(DEFAULT_LAYER, PLAIN_WORDS), ...named.map(n => row(n, n)),
      ...(named.length ? [] : [el(doc, 'p', { class: 'dw-fine' }, 'No set yet: select a drawing and click its chip to put it in one.')]));
    }
    popClose(doc, box, close);
    return { open() { draw(); box.hidden = false; }, close, isOpen: () => !box.hidden, refresh() { if (!box.hidden) draw(); }, destroy() { box.remove(); } };
  }


  return { MARKETS, DEFAULT_LAYER, STYLE, POLL_MS, MAX_VIEW_LAYERS, marketOf, toEngine, toDesk, shownOf, diff, cleanView, deskLayers, adopt, paneLayers,
    createHub, pageHub, createStore, mountPanel, mountChip, mountSets };
});
