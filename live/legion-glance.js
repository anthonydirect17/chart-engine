/*
 * The Agents panel, a view into Legion (chart 1.69.0). Anthony, structure review 2026-12-09, item 11: "I would like to maintain a
 * panel in my chart page that is a view into legion. Whats running, days performance, position, p&l. Just so at a glance from my
 * trading, I can also see the bots positions." Read only: no button that acts, the controls stay in Legion; its source is Legion,
 * not The Desk. On 2026-12-10 he chose the look: plain cards, one small card per running bot (its name, PC and lane, account
 * chip, Auto or Shadow or off, position: side, size, average; the day's P&L), plus a total line. Not the drone sky.
 *
 * Where it reads:
 *   - Legion's address: ChartBridge's own, the `legion` line in this PC's config.txt (the server's Legion, port 8861), read from ChartBridge's /diag
 *     (`legion.url`, ChartBridge 0.8.0; the same /diag the page reads The Desk's address from). Read when the panel first shows,
 *     then again every minute while it shows (a config.txt changed and F5 in NinjaTrader is picked up with no reload). No
 *     ChartBridge change. An older ChartBridge, or one with no `legion` line, says so in plain words.
 *   - The cards: Legion's GET /api/glance (Bot-Lab legion/glance.py, format legion.glance/1): every trading PC's bots as their
 *     ChartBridges send them to Legion. One poll every 2 s for the whole page (however many Agents panels it has), only while a
 *     panel is shown (not while the window is in the background, a view covers the layout or another panel is maximized over it),
 *     one at a time, 5 s time limit, no credentials. Legion answers CORS to this page's own origin (http://localhost:<port>).
 * A number Legion does not know says "not known", never a guess; a PC that stopped sending keeps its cards, greyed, with how long.
 * "Open Legion" is a plain link (a new window); nothing here sends anything to ChartBridge, Legion or The Desk but the two reads.
 *
 * Two parts, as agents-strip.js: LegionGlanceCore (pure: Node tests, test/legion-glance.test.js) and, in a browser, LegionGlance
 * (the panel's markup and the one poller).
 */
(function (root, factory) {
  if (typeof module === 'object' && module.exports) module.exports = factory();
  else root.LegionGlanceCore = factory();
})(typeof self !== 'undefined' ? self : this, function () {
'use strict';

const FORMAT = 'legion.glance/1';
const POLL_MS = 2000;
const DIAG_MS = 60000;
const TIMEOUT_MS = 5000;
const NOT_SET = 'Legion is not set on this PC\'s ChartBridge';
const NOT_SET_HINT = 'Add a legion line to ChartBridge\'s config.txt (Legion\'s address on the server, port 8861), then F5 in NinjaTrader when flat.';
const UNREACHABLE = 'Cannot reach the server';
const NO_DIAG = 'ChartBridge did not answer: Legion\'s address is not known yet';

const esc = s => String(s == null ? '' : s).replace(/[&<>"']/g, c => ({ '&': '&amp;', '<': '&lt;', '>': '&gt;', '"': '&quot;', "'": '&#39;' }[c]));
const num = x => (typeof x === 'number' && isFinite(x) ? x : null);
const isObj = x => !!x && typeof x === 'object' && !Array.isArray(x);
const arr = x => (Array.isArray(x) ? x.filter(isObj) : []);
const two = v => Math.abs(v).toLocaleString('en-US', { minimumFractionDigits: 2, maximumFractionDigits: 2 });

/** "+$1,234.50", "-$30.00", "$0.00"; null: "not known" */
function money(v) { v = num(v); return v == null ? 'not known' : (v > 0 ? '+' : v < 0 ? '-' : '') + '$' + two(v); }
const pnlClass = v => (num(v) == null ? 'nk' : v > 0 ? 'up' : v < 0 ? 'dn' : 'flat');
/** a price as the page shows one: 21,034.25; null: "not reported" */
function price(v) { v = num(v); return v == null ? 'not reported' : v.toLocaleString('en-US', { minimumFractionDigits: 2, maximumFractionDigits: 2 }); }
/** an age in plain words: 3s, 2m, 1h 5m */
function age(s) {
  s = num(s); if (s == null) return 'not known';
  s = Math.max(0, Math.round(s));
  if (s < 60) return s + 's';
  if (s < 3600) return Math.floor(s / 60) + 'm';
  return Math.floor(s / 3600) + 'h ' + Math.floor((s % 3600) / 60) + 'm';
}

/** Legion's address from ChartBridge's /diag JSON: its `legion.url` when the feed to Legion is set (http or https, a host and
 *  an optional port, no path), else '' (not set). null: /diag did not read. */
function legionUrl(diag) {
  if (!isObj(diag)) return null;
  const l = diag.legion;
  if (!isObj(l) || l.on === false || typeof l.url !== 'string') return '';
  const u = l.url.trim().replace(/\/+$/, '');
  return /^https?:\/\/[A-Za-z0-9.\-\[\]:]+$/.test(u) ? u : '';
}

/** the mode chip: [class, words] */
function modeOf(c) {
  if (c.state === 'auto') return ['auto', 'Auto'];
  if (c.state === 'copilot') return ['copilot', 'Copilot'];
  if (c.state === 'shadow') return ['shadow', 'Shadow'];
  if (c.state === 'off') return ['off', 'Off'];
  return ['nk', 'Mode not known'];
}

/** one position: "Long 2 MNQ @ 21,034.25" (the side word apart, for its colour) */
function posParts(p) {
  return { side: p.side === 'short' ? 'Short' : 'Long', cls: p.side === 'short' ? 'short' : 'long', rest: p.size + ' ' + p.root + (num(p.avg) == null ? ', average not reported' : ' @ ' + price(p.avg)) };
}

/** what a card says under its head: the PC and the lane */
function whereOf(c) {
  const lane = isObj(c.lane) ? c.lane.name + (c.lane.stage ? ' (' + c.lane.stage + ')' : '') : c.kind === 'bot' ? 'personal bot' : 'one account';
  return c.pc + ' · ' + lane;
}

/** a card's notes: why its day is not known, its runner, a stand down, a stale PC */
function notesOf(c, pc) {
  const out = [];
  if (c.stale) out.push({ cls: 'warn', text: 'No feed from ' + c.pc + (pc && pc.age_s != null ? ' for ' + age(pc.age_s) : '') + ': its last state' });
  if (c.state === 'auto' && !c.connected) out.push({ cls: 'warn', text: 'Auto, but its runner is not connected' });
  if (c.stand_down) out.push({ cls: 'warn', text: 'Stood down: ' + c.stand_down });
  if (c.pnl_why && num(c.pnl_today) == null) out.push({ cls: 'dim', text: 'Day ' + c.pnl_why });
  if (c.source === 'own' || c.source === 'mixed') out.push({ cls: 'dim', text: 'On the personal account: its own share only' });
  if (c.accounts_more) out.push({ cls: 'dim', text: '+' + c.accounts_more + ' more account' + (c.accounts_more === 1 ? '' : 's') + ' (on Legion)' });
  return out;
}

function cardHtml(c, pc) {
  const [mc, mw] = modeOf(c);
  const rows = arr(c.accounts).map(a => {
    const ps = arr(a.positions);
    const pos = ps.length ? ps.map(p => { const x = posParts(p); return '<span class="lg-pos"><span class="lg-side ' + x.cls + '">' + x.side + '</span> ' + esc(x.rest) + '</span>'; }).join('')
      : '<span class="lg-pos lg-flat">' + (a.listed === false ? 'not listed' : 'Flat') + '</span>';
    const tip = a.why ? ' title="' + esc(a.why) + '"' : '';
    return '<li><div class="lg-ar"><span class="lg-chip" title="' + esc(a.listed === false ? (a.why || 'not in this PC\'s accounts') : a.name) + '">' + esc(a.name) + (a.sim ? '<i>Sim</i>' : '') + '</span>' +
      '<span class="lg-pnl ' + pnlClass(a.pnl_today) + '"' + tip + '>' + esc(money(a.pnl_today)) + '</span></div><div class="lg-poss">' + pos + '</div></li>';
  }).join('');
  const notes = notesOf(c, pc).map(n => '<p class="lg-note ' + n.cls + '">' + esc(n.text) + '</p>').join('');
  return '<article class="lg-card' + (c.stale ? ' stale' : '') + '" data-key="' + esc(c.pc + ':' + (c.id || c.name)) + '">' +
    '<div class="lg-h"><b class="lg-name" title="' + esc(c.name) + '">' + esc(c.name) + '</b><span class="lg-mode ' + mc + '">' + mw + '</span></div>' +
    '<div class="lg-where">' + esc(whereOf(c)) + '</div>' +
    (rows ? '<ul class="lg-accts">' + rows + '</ul>' : '<p class="lg-note dim">No account</p>') +
    '<div class="lg-day"><span>Day</span><b class="lg-pnl ' + pnlClass(c.pnl_today) + '">' + esc(money(c.pnl_today)) + '</b></div>' + notes + '</article>';
}

/**
 * The panel's model from the poller's state { base ('' not set, null not known), diagOk, glance (the last good answer or null),
 * gotAt (ms), err (the last poll failed: words), nowMs }: { msg: {cls, text, hint} or null, total (html), pcs (html), cards
 * (html), stale (the cards are an old answer), empty (words when nothing runs) }.
 */
function view(st) {
  const g = st.glance && st.glance.format === FORMAT ? st.glance : null;
  const out = { msg: null, total: '', pcs: '', cards: '', stale: false, empty: '' };
  if (st.base === '') { out.msg = { cls: 'warn', text: NOT_SET, hint: NOT_SET_HINT }; return out; }
  if (st.base == null) { out.msg = st.diagOk === false ? { cls: 'warn', text: NO_DIAG, hint: '' } : { cls: 'dim', text: 'Reading Legion\'s address from ChartBridge...', hint: '' }; return out; }
  if (st.err) out.msg = { cls: 'warn', text: UNREACHABLE, hint: 'Legion did not answer (' + st.err + ')' + (g ? '; the cards below are its last answer, ' + age((st.nowMs - st.gotAt) / 1000) + ' old.' : '.') };
  if (!g) { if (!out.msg) out.msg = { cls: 'dim', text: 'Asking Legion...', hint: '' }; return out; }
  out.stale = !!st.err;
  const later = Math.max(0, (st.nowMs - st.gotAt) / 1000);
  const pcs = arr(g.pcs), byPc = Object.fromEntries(pcs.map(p => [p.name, Object.assign({}, p, { age_s: num(p.age_s) == null ? null : p.age_s + later })]));
  const t = isObj(g.total) ? g.total : {};
  const bots = arr(g.bots);
  // Anthony 2026-12-11: with no account there is nothing to sum ("none", never "not known"); a PC with no feed is said only
  // when one of its cards is in the sum (the total counts its last numbers)
  const none = !num(t.accounts) && !num(t.not_known);
  const stalePcs = [...new Set(bots.filter(c => byPc[c.pc] && byPc[c.pc].stale).map(c => c.pc))].length;
  out.total = '<span class="lg-tl">Today</span><b class="lg-pnl ' + (none ? '' : pnlClass(t.pnl_today)) + '">' + (none ? 'none' : esc(money(t.pnl_today))) + '</b>' +
    '<span class="lg-tn">' + (none ? 'no account in a lane' : (num(t.accounts) || 0) + ' account' + (t.accounts === 1 ? '' : 's') + (t.not_known ? ', not known for ' + t.not_known : '')) +
    (stalePcs ? ', includes ' + stalePcs + ' PC' + (stalePcs === 1 ? '' : 's') + ' with no feed now (its last numbers)' : '') + '</span>' +
    '<span class="lg-tn">' + (num(t.bots) || 0) + ' bot' + (t.bots === 1 ? '' : 's') + ', ' + (num(t.auto) || 0) + ' in Auto</span>';
  out.pcs = pcs.map(p => { const a = byPc[p.name].age_s; return '<span class="lg-pc' + (p.stale ? ' warn' : '') + '" title="' + esc(p.stale ? (p.why || 'no feed') : 'last feed ' + age(a) + ' ago') + '">' + esc(p.name) + ' ' + (p.stale ? 'no feed ' + age(a) : age(a)) + '</span>'; }).join('');
  out.cards = bots.map(c => cardHtml(c, byPc[c.pc])).join('') + (g.bots_more ? '<p class="lg-note dim lg-more">+' + g.bots_more + ' more on Legion</p>' : '');
  if (!bots.length) out.empty = pcs.length ? 'Nothing runs: no bot is placed or connected on ' + pcs.map(p => p.name).join(', ') + '.' : 'No trading PC is sending to Legion yet.';
  return out;
}

/**
 * The one poller of a page (env: fetch(url, opts), now() ms, every(fn, ms) -> stop, shown() true while a panel is shown,
 * changed(state) after each read). It reads /diag for Legion's address (again each minute), then Legion's /api/glance every
 * POLL_MS while shown(), one at a time.
 */
function createPoller(env) {
  const S = { base: null, diagOk: null, diagAt: -Infinity, glance: null, gotAt: 0, err: null, busy: false, polls: 0, diags: 0 };
  let stop = null;
  const timed = (url, opts) => {
    const ac = typeof AbortController === 'function' ? new AbortController() : null;
    const t = ac ? setTimeout(() => ac.abort(), TIMEOUT_MS) : null;
    return Promise.resolve().then(() => env.fetch(url, Object.assign({ cache: 'no-store', credentials: 'omit' }, opts, ac ? { signal: ac.signal } : {})))
      .finally(() => { if (t) clearTimeout(t); });
  };
  async function readDiag() {
    S.diags++; S.diagAt = env.now();
    try {
      const r = await timed('/diag', {});
      const j = r.ok ? await r.json() : null;
      const u = legionUrl(j);
      S.diagOk = u !== null;
      if (u !== null) { if (u !== S.base) { S.glance = null; S.err = null; } S.base = u; }
    } catch (e) { S.diagOk = false; }
  }
  async function tick() {
    if (S.busy || !env.shown()) return;
    S.busy = true;
    try {
      if (S.base == null || env.now() - S.diagAt >= DIAG_MS) await readDiag();
      if (S.base) {
        S.polls++;
        try {
          const r = await timed(S.base + '/api/glance', { mode: 'cors' });
          if (!r.ok) throw new Error('answered ' + r.status);
          const j = await r.json();
          if (!isObj(j) || j.format !== FORMAT) throw new Error('not a ' + FORMAT + ' answer');
          S.glance = j; S.gotAt = env.now(); S.err = null;
        } catch (e) { S.err = e && e.name === 'AbortError' ? 'no answer in ' + TIMEOUT_MS / 1000 + 's' : e && /answered|not a /.test(e.message) ? e.message : 'not reachable'; }
      }
    } finally { S.busy = false; env.changed(S); }
  }
  return {
    S,
    tick,
    start() { if (!stop) { stop = env.every(tick, POLL_MS); tick(); } },
    stop() { if (stop) { stop(); stop = null; } },
    running: () => !!stop,
  };
}

return { FORMAT, POLL_MS, DIAG_MS, TIMEOUT_MS, NOT_SET, NOT_SET_HINT, UNREACHABLE, NO_DIAG, esc, money, price, age, legionUrl, modeOf, posParts, whereOf, notesOf, cardHtml, view, createPoller };
});

/* ======================================================================== LegionGlance (browser only) */
if (typeof window !== 'undefined' && typeof document !== 'undefined') (function () {
'use strict';
const C = window.LegionGlanceCore;
const mounted = new Set();
/* shown: the window in front, no view over the layout (display none) and no panel maximized over it (visibility hidden) */
const shownEl = el => !document.hidden && el.isConnected && el.offsetParent !== null &&
  (typeof el.checkVisibility === 'function' ? el.checkVisibility({ visibilityProperty: true, checkVisibilityCSS: true }) : getComputedStyle(el).visibility !== 'hidden');
const poller = C.createPoller({
  fetch: (u, o) => window.fetch(u, o),
  now: () => Date.now(),
  every: (fn, ms) => { const id = setInterval(fn, ms); return () => clearInterval(id); },
  shown: () => [...mounted].some(m => shownEl(m.el)),
  changed: () => { for (const m of mounted) m.render(); },
});
/* back in front or shown again: read at once, not up to 2 s later */
document.addEventListener('visibilitychange', () => { if (!document.hidden && mounted.size) poller.tick(); });

function mount(body) {
  const el = document.createElement('div');
  el.className = 'lg-wrap';
  el.innerHTML = '<div class="lg-top"><span class="lg-total" aria-live="off"></span><span class="lg-pcs"></span><span class="lg-fill"></span>' +
    '<a class="lg-open" target="_blank" rel="noopener" hidden>Open Legion</a></div>' +
    '<div class="lg-msg" role="status" hidden><b></b><span></span></div><div class="lg-cards"></div><p class="lg-empty" hidden></p>';
  body.appendChild(el);
  const q = s => el.querySelector(s), top = q('.lg-top'), link = q('.lg-open'), msg = q('.lg-msg'), cards = q('.lg-cards'), empty = q('.lg-empty');
  const last = {};
  const put = (node, key, html) => { if (last[key] !== html) { last[key] = html; node.innerHTML = html; } };
  const m = {
    el,
    render() {
      const S = poller.S, v = C.view(Object.assign({}, S, { nowMs: Date.now() }));
      if (S.base) { if (link.getAttribute('href') !== S.base + '/') link.setAttribute('href', S.base + '/'); link.hidden = false; } else link.hidden = true;
      msg.hidden = !v.msg;
      if (v.msg) { msg.className = 'lg-msg ' + v.msg.cls; put(msg.firstChild, 'mt', C.esc(v.msg.text)); put(msg.lastChild, 'mh', C.esc(v.msg.hint || '')); }
      put(q('.lg-total'), 'total', v.total); put(q('.lg-pcs'), 'pcs', v.pcs); put(cards, 'cards', v.cards);
      top.hidden = !v.total && !v.pcs && !S.base;   // Legion not set: nothing to put on the total line
      cards.classList.toggle('old', v.stale);
      empty.hidden = !v.empty; if (v.empty) empty.textContent = v.empty;
    },
  };
  mounted.add(m);
  m.render();
  poller.start();
  return {
    render: () => m.render(),
    destroy() { mounted.delete(m); el.remove(); if (!mounted.size) poller.stop(); },
    state: () => ({ base: poller.S.base, polls: poller.S.polls, diags: poller.S.diags, err: poller.S.err, running: poller.running(), shown: shownEl(el),
      cards: [...cards.querySelectorAll('.lg-card')].map(c => ({ key: c.dataset.key, mode: c.querySelector('.lg-mode').textContent, stale: c.classList.contains('stale') })) }),
  };
}
window.LegionGlance = { mount, poller };
})();
