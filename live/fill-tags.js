/*
 * The setup tag on a fill (chart 1.63.0; Anthony 2026-12-02, "Yes. That was the plan"): hovering a fill on the chart says
 * the setup and tag The Desk gave its trade (the level within the zone at the entry and how it was played), and a click
 * on the fill offers the one-click fix: the levels that were in the zone at the entry, each with Breakout, Retest and
 * Fade, and No level. The fix is The Desk's Review one-click play (POST /api/chart-tags/fix).
 *
 * The Desk answers GET /api/chart-tags?root=&from=&to= with each trade's fills' execution ids: ChartBridge gives the page
 * and The Desk the same id for a fill, so a fill on the chart finds its trade. No account, no price, no trade id travels:
 * a trade is told by its fills' ids, a tag by level keys and ticks. 1.66.0 (Anthony 2026-12-03: "hovering a fill shows
 * nothing extra"): a fill The Desk gives no tag for says why on the hover (missText): The Desk not read yet, The Desk did
 * not answer (and what it said), or no tag on The Desk for this fill. The click still does nothing then. 1.67.2 (Anthony
 * 2026-12-04, "My hand trades, any account"): The Desk tags his own trades only, on any account, and names each other fill
 * of the window with why it has none (not_tagged: still open, the chart bot's, the copier's, an agent's, mixed, or not
 * marked his); the hover says that reason (missText's second argument). An older Desk sends no reasons: as 1.66.0.
 *
 * This file has two parts:
 *   FillTagsCore   pure: a tag in words, the fix's choices. No DOM; it loads in Node for test/fill-tags.test.js.
 *   createStore    the browser's: reads The Desk for the chart's window and sends a fix.
 *   mountMenu      the fix's small menu beside the fill.
 */
(function (root, factory) {
  if (typeof module === 'object' && module.exports) module.exports = factory();
  else root.FillTags = factory();
})(typeof self !== 'undefined' ? self : this, function () {
  'use strict';
  const DESK_DEFAULT = 'http://localhost:8800';
  const ROOTS = ['NQ', 'MNQ', 'ES', 'MES'];
  const DAY_S = 86400;
  const MAX_DAYS = 30;                 // The Desk answers 31 days at most: the chart asks for its newest 30, padded a day
  const POLL_MS = 60000;
  const TICK = 0.25;
  /** Short names as the chart labels the levels (The Desk's thedesk/tags.py TAG_NAMES). */
  const TAG_NAMES = {
    pdh: 'PDH', pdl: 'PDL', pc: 'prior close', onh: 'ONH', onl: 'ONL', orh: 'OR high', orl: 'OR low', vwap: 'VWAP',
    vah: 'VAH', val: 'VAL', poc: 'prior POC', ibh: 'IBH', ibl: 'IBL', rthh: 'RTH high', rthl: 'RTH low', dpoc: 'dev POC',
    drawn: 'my level',
  };
  const PLAYS = [['breakout', 'Breakout'], ['retest', 'Retest'], ['fade', 'Fade']];
  const PLAY_NAMES = { breakout: 'Breakout', retest: 'Retest', fade: 'Fade', at: 'At' };
  const SOURCES = { reviewed: 'your pick', tag: 'automatic', auto: 'named setup', reviewed_none: 'no setup (your pick)' };

  /** A level as the hover says it: a session level by its short name; a drawing as "my level" or "my zone" and its label. */
  function levelName(key, drawing) {
    if (key === 'drawn' && drawing) {
      const what = drawing.kind === 'zone' ? 'my zone' : 'my level';
      return drawing.label ? what + ' "' + drawing.label + '"' : what;
    }
    return TAG_NAMES[key] || key;
  }
  const points = ticks => { const p = Math.abs(ticks) * TICK; return Number.isInteger(p) ? String(p) : String(Math.round(p * 100) / 100); };

  /** The hover's words for one trade of GET /api/chart-tags: its setup, then the tag in plain words. */
  function tagText(t) {
    if (!t) return '';
    const s = t.setup || {};
    const head = 'Setup: ' + (s.name || 'none') + (SOURCES[s.source] ? ' (' + SOURCES[s.source] + ')' : '');
    const g = t.tag;
    if (!g) {
      if (t.untagged === 'before_start') return head + '\nNot tagged: before tagging started.';
      if (t.untagged === 'root') return head + '\nNot tagged: this contract is not tagged.';
      if (t.waiting) return head + '\nTag: waiting for bars.';
      return head + '\nNo tag' + (t.bar_note ? ': ' + t.bar_note : '.');
    }
    if (g.value === 'none') return head + '\nTag: No level within ' + g.zone_points + ' points of the entry.';
    const lv = levelName(g.level || '', g.drawing);
    const where = g.inside ? 'inside ' + lv : points(g.ticks || 0) + ' points ' + ((g.ticks || 0) >= 0 ? 'above ' : 'below ') + lv;
    const lines = [head, 'Tag: ' + (PLAY_NAMES[g.play] || g.play) + ' ' + lv + ', entry ' + where + '.'];
    const c = g.confluence || [];
    if (c.length) lines.push('Also in the zone: ' + c.slice(0, 3).map(x => levelName(x.level, x.drawing) + ' ' + points(x.ticks)).join(', ')
      + ' pts' + (c.length > 3 ? ', +' + (c.length - 3) + ' more' : '') + '.');
    lines.push('Click the fill to change it.');
    return lines.join('\n');
  }

  /** 1.67.2: The Desk's reason for a fill it gives no tag (GET /api/chart-tags not_tagged[].why), in words. */
  const WHY_TEXT = {
    open: 'Tag: comes when this trade closes (the position is still open).',
    bot: 'No tag: the chart bot placed this trade. Tags are for your own trades.',
    copier: 'No tag: the copier placed this trade. Tags are for your own trades.',
    agent: 'No tag: an agent placed this trade. Tags are for your own trades.',
    mixed: 'No tag: a bot, an agent or the copier placed part of this trade. Tags are for your own trades.',
    not_his: 'No tag: The Desk cannot tell you placed this trade (its fills do not say who placed them). Tags are for your own trades.',
  };

  /** The hover's words for a fill with no tag from The Desk (1.66.0), from the store's state(): why, never nothing. 1.67.2: `why`,
   *  the store's whyOf(id), The Desk's own reason when it gave one. */
  function missText(st, why) {
    if (st && st.untagged) return 'No tag: The Desk tags NQ, MNQ, ES and MES fills only.';
    if (!st || st.ok === null) return 'Tag: not read from The Desk yet (read once the chart has its bars, then every minute).';
    if (st.ok === false) return /^it said /.test(st.error || '') ? 'Tag: The Desk did not give the tags (' + st.error + ').' : 'Tag: The Desk did not answer.';
    if (why && Object.prototype.hasOwnProperty.call(WHY_TEXT, why)) return WHY_TEXT[why];
    return 'No tag on The Desk for this fill (The Desk has no trade with this fill\'s execution id).';
  }

  /** The fix's choices: each level that was in the zone (the named one first, every drawing as one "my level"), with its
   *  three plays, then No level. [{group, options: [{value, text}]}] */
  function choices(t) {
    const g = t && t.tag;
    const out = [];
    /* 1.66.0 (the coordinator's contract with The Desk, 2026-12-03): a Desk that lists the trade's levels in the zone
       (levels_in_zone: [{key, label}], nearest first, his drawings by their label) lets him pick the LEVEL too: each level
       with its three plays, sent as {exec_id, play, level}. An older Desk (no levels_in_zone): the plays as before. */
    if (t && Array.isArray(t.levels_in_zone)) {
      for (const lv of t.levels_in_zone) {
        if (!lv || typeof lv.key !== 'string' || !lv.key) continue;
        const label = typeof lv.label === 'string' && lv.label ? lv.label : (TAG_NAMES[lv.key] || lv.key);
        out.push({ group: 'At ' + label, options: PLAYS.map(([p, w]) => ({ value: { play: p, level: lv.key }, text: w + ' ' + label })) });
      }
      out.push({ group: 'No level', options: [{ value: 'none', text: 'No level' }] });
      return out;
    }
    const levels = g && g.level ? [{ level: g.level, drawing: g.drawing }].concat(g.confluence || []) : [];
    const drawn = levels.filter(x => x.level === 'drawn').length;
    const seen = new Set();
    for (const x of levels) {
      if (seen.has(x.level)) continue;
      seen.add(x.level);
      const name = x.level === 'drawn' && drawn > 1 ? 'my levels' : levelName(x.level, x.drawing);
      out.push({ group: 'At ' + name, options: PLAYS.map(([p, w]) => ({ value: p + '@' + x.level, text: w + ' ' + (TAG_NAMES[x.level] || x.level) })) });
    }
    out.push({ group: 'No level', options: [{ value: 'none', text: 'No level' }] });
    return out;
  }

  /** The window The Desk is asked for: the chart's bars' first and last times (exchange wall-clock seconds), its newest 30
   *  days, padded a day each side (wall-clock against UTC is hours apart), as UTC ms. */
  function windowOf(firstT, lastT) {
    if (!(isFinite(firstT) && isFinite(lastT)) || lastT < firstT) return null;
    const from = Math.max(firstT, lastT - MAX_DAYS * DAY_S) - DAY_S;
    return { from: Math.round(from * 1000), to: Math.round((lastT + DAY_S) * 1000) };
  }

  /** The browser's store. env: { fetch } */
  function createStore(env) {
    const f = env.fetch || ((u, o) => fetch(u, o));
    let base = null, byExec = new Map(), whyExec = new Map(), asked = '', timer = null, state = { ok: null, error: '', untagged: false };
    const deskBase = () => base || (base = Promise.resolve().then(() => f('/diag', { cache: 'no-store' }))
      .then(r => (r.ok ? r.json() : null)).then(j => {
        const u = j && j.desk && typeof j.desk.deskUrl === 'string' ? j.desk.deskUrl : '';
        return /^https?:\/\/[^\s"'<>]+$/.test(u) ? u.replace(/\/+$/, '') : DESK_DEFAULT;
      }, () => { base = null; return DESK_DEFAULT; }));
    const call = (method, path, body) => deskBase().then(url => f(url + path, Object.assign({ method, mode: 'cors', credentials: 'omit', cache: 'no-store' },
      body ? { headers: { 'Content-Type': 'application/json' }, body: JSON.stringify(body) } : {})))
      .then(r => r.json().catch(() => ({})).then(j => {
        if (!r.ok) throw new Error('it said ' + r.status + (j && typeof j.detail === 'string' ? ' ' + j.detail.slice(0, 120) : '') + (r.status === 404 ? ': an older Desk, without the setup tag?' : ''));
        return j;
      }), err => { throw new Error(/^it said /.test(err && err.message) ? err.message : 'no answer'); });

    /** Reads the root's trades for the window. Resolves true when The Desk answered. */
    function load(rootName, win) {
      const r = String(rootName || '').toUpperCase();
      if (!ROOTS.includes(r) || !win) { byExec = new Map(); whyExec = new Map(); asked = ''; state = { ok: null, error: '', untagged: !!r && !ROOTS.includes(r) }; return Promise.resolve(false); }
      const key = r + '|' + win.from + '|' + win.to;
      asked = key;
      return call('GET', '/api/chart-tags?root=' + r + '&from=' + win.from + '&to=' + win.to).then(j => {
        if (asked !== key) return false;                   // another root or window was asked meanwhile
        const m = new Map();
        for (const t of j.trades || []) for (const id of t.exec_ids || []) m.set(String(id), t);
        const w = new Map();                               // 1.67.2: each fill The Desk gave no tag, with why
        for (const n of Array.isArray(j.not_tagged) ? j.not_tagged : []) {
          if (!n || typeof n.why !== 'string') continue;
          for (const id of Array.isArray(n.exec_ids) ? n.exec_ids : []) if (!m.has(String(id))) w.set(String(id), n.why);
        }
        byExec = m;
        whyExec = w;
        state = { ok: true, error: '', untagged: false, trades: (j.trades || []).length };
        return true;
      }, err => {
        if (asked !== key) return false;
        state = { ok: false, error: err.message, untagged: false };   // the trades read before stay until The Desk answers
        return false;
      });
    }
    return {
      load,
      /** 1.66.0: { ok: null (not read yet) | true | false, error, untagged, trades } */
      state: () => Object.assign({}, state),
      tradeOf: execId => byExec.get(String(execId)) || null,
      /** 1.67.2: The Desk's reason this fill has no tag ("open", "bot", "copier", "agent", "mixed", "not_his"), or null */
      whyOf: execId => whyExec.get(String(execId)) || null,
      /** pick: a play as before ("retest@onh", "none"), or 1.66.0 {play, level} (a level of the trade's levels_in_zone) */
      fix: (execId, pick) => call('POST', '/api/chart-tags/fix', pick && typeof pick === 'object'
        ? { exec_id: String(execId), play: String(pick.play), level: String(pick.level) } : { exec_id: String(execId), play: pick }),
      poll(again) {
        if (timer) clearInterval(timer);
        timer = setInterval(again, POLL_MS);
        return () => { if (timer) clearInterval(timer); timer = null; };
      },
    };
  }

  /** The fix's menu beside a fill. env: { doc, host }. open(x, y, trade, onPick) */
  function mountMenu(env) {
    const doc = env.doc;
    const box = doc.createElement('div');
    box.className = 'ft-menu';
    box.setAttribute('role', 'menu');
    box.hidden = true;
    env.host.append(box);
    const close = () => { box.hidden = true; box.replaceChildren(); };
    doc.addEventListener('keydown', e => { if (e.key === 'Escape' && !box.hidden) close(); });
    doc.addEventListener('pointerdown', e => { if (!box.hidden && !box.contains(e.target)) close(); }, true);
    function open(x, y, trade, onPick) {
      box.replaceChildren();
      const title = doc.createElement('div');
      title.className = 'ft-title';
      title.textContent = 'Change the tag: ' + ((trade.setup && trade.setup.name) || 'none');
      box.append(title);
      for (const g of choices(trade)) {
        const head = doc.createElement('div');
        head.className = 'ft-group';
        head.textContent = g.group;
        box.append(head);
        for (const o of g.options) {
          const b = doc.createElement('button');
          b.type = 'button';
          b.className = 'ft-opt';
          b.setAttribute('role', 'menuitem');
          b.textContent = o.text;
          b.addEventListener('click', () => { close(); onPick(o.value, o.text); });
          box.append(b);
        }
      }
      box.style.left = Math.max(4, Math.round(x)) + 'px';
      box.style.top = Math.max(4, Math.round(y)) + 'px';
      box.hidden = false;
      const first = box.querySelector('button');
      if (first) first.focus();
    }
    return { open, close, isOpen: () => !box.hidden, destroy() { box.remove(); } };
  }

  return { TAG_NAMES, ROOTS, WHY_TEXT, levelName, tagText, missText, choices, windowOf, createStore, mountMenu };
});
