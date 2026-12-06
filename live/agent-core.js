/*
 * AgentCore: the Agent tab's logic, with no page in it (chart page 1.17.0; ChartBridge 0.5.0's agent channel, contract
 * AGENT_CHANNEL v1, docs/AGENT_TAB.md). live/agent.js draws the Agent tab from it; the unit tests (test/agent.test.js) run
 * it in Node. One dependency-free file: a plain <script> sets window.AgentCore; Node requires it.
 *
 * The channel serves any number of agents (Manrae is the first). Everything here is per agent id.
 *
 * What lives here:
 *   agents      the `agent` messages by id, the picker's list and choice, the strip's words, the notices between two
 *   proposals   a copilot proposal's life on the page (`agentProposal`): shown (then `agentSeen` once), answered once
 *               (`agentAnswer`), its countdown to `expiresAt` (Accept closes 5 s before: ChartBridge refuses it as expired)
 *   feed        the agent's notes (`agentNote`) and plans (`agentPlan`), newest first, kept as ChartBridge keeps them
 *   rules       the rule set as `agent` carries it, the form's values and the page's change (`agentRules`, flat keys)
 *   account     the agent's account, the accounts it may take (never the bot's, the copier's or another agent's), the
 *               change (`agentAccount`; a LIVE one is asked once in the page). Chart 1.27.0 (ChartBridge 0.6.0): or a whole
 *               prop group (each member a seat): the picker lists None, then the groups, then single accounts
 *   the agent's which orders are the agent's: a v3 page's order message says `by: "agent:<id>"`
 *   orders
 *   copilot     the one handler of the workspace's `chart-copilot-key` event, shared by the Bot tab and the Agent tab:
 *   keys        the oldest open proposal across the bot and every agent is the one answered (lead's default)
 *   the light   board F (Anthony 2026-10-08): what the agent is doing now, from the messages the page gets (lightState: the
 *               phase, its colour, the panels lit), each stream row's tone and his record of it for the drawer
 *               (rowTone, decisionRecord), his session as a trail (sessionTrail), his account's room (roomLines) and the
 *               tab's Motion switch kept in this browser (motionPref)
 *   Layout 5    (chart 1.23.0, DECISION 2026-10-14a) the grid's step words (stepLines, ageText), his trades in R from each
 *               plan's own riskDollars (entryRisk, tradesR) and his heat at his own stop (heatNow)
 *   the board   chart 1.28.0 (SPEC CE-1, DECISION 2026-10-15k): the heroes-on-duty board's rows (boardRows): one per agent
 *               slot that is on or has an account or a group, and one "NO HERO" row per group no agent trades; chart 1.29.0
 *               (SPEC CE-2): a hero's stand-downs on a group (amber, Clear stand-down), a league seat's PROVING n of 100
 *
 * Nothing here sends an order. The page never builds an order for an agent: ChartBridge places every agent order itself,
 * from the plan's parameters, inside the agent's rules (AI is never in the order path).
 */
(function (root, factory) {
  if (typeof module === 'object' && module.exports) module.exports = factory();
  else root.AgentCore = factory();
})(typeof self !== 'undefined' ? self : this, function () {
'use strict';

const VERSION = '1.0.0';
/* the oldest ChartBridge the Agent tab works with: 0.5.0 has the agent channel, but 0.5.0 and 0.5.1 refuse every
   agentAccount (keepMode, always sent since 1.21.0); 0.5.2 is the page's minimum (live/COMPAT.json) */
const MIN_BRIDGE = '0.5.2';
const MODES = ['shadow', 'copilot', 'auto'];
const MODE_NAME = { shadow: 'Shadow', copilot: 'Copilot', auto: 'Auto' };
const NOTE_KINDS = ['look', 'thinking', 'lesson', 'notebook', 'status'];
const NOTE_NAME = { look: 'Look', thinking: 'Thinking', lesson: 'Lesson', notebook: 'Notebook', status: 'Status' };
const PROPOSAL_STATES = ['open', 'accepted', 'rejected', 'withdrawn', 'not answered', 'expired'];
/* the roots that have a size ceiling in the contract (section 3), and the ceiling: a ChartBridge constant */
const RULE_ROOTS = ['NQ', 'MNQ', 'ES', 'MES'];
const CEILING = Object.freeze({ NQ: 4, ES: 4, MNQ: 40, MES: 40 });   // ChartBridge 0.8.0 (Anthony 2026-12-05, "A"): 4 minis, 40 micros (2 and 20 before); each account's firm limit decides below it
/* section 3's limits */
const DEFAULT_QTY = Object.freeze({ NQ: 2, ES: 2, MNQ: 20, MES: 20 });   // an agent's default size (ChartBridgeAgent.DefaultQty), unchanged by 0.8.0
const LIMITS = Object.freeze({ sessionOpen: '18:00', lastFlat: '16:00', expireMin: 60, expireMax: 1800, tradesMax: 50, lossesMax: 20 });
/* ChartBridge 0.5.2: the window in session time, minutes since the 18:00 New York open (18:00 is 0, midnight 360, 17:00 1380) */
const sessionMin = m => ((m - 18 * 60) % 1440 + 1440) % 1440;
/* Manrae's defaults (contract section 3); ChartBridge's `agent` message carries the rules in force */
const DEFAULT_RULES = Object.freeze({ roots: ['NQ', 'MNQ'], maxQty: { NQ: 2, MNQ: 20 }, entryFrom: '09:45', entryUntil: '15:00', flatAt: '15:55', maxExpireSec: 1800, maxTrades: null, maxLosses: null });
/* Accept closes this long before expiresAt: ChartBridge refuses an accept with under 5 s left (contract section 4) */
const LATE_MS = 5000;
/* the second click that confirms Auto and the kill switch's release (as the Bot tab) */
const CONFIRM_MS = 4000;
const NOTES_MAX = 200, PLANS_MAX = 50;
const DEFAULT_ACCOUNT = '';   // None: nothing trades until Anthony chooses an account (DECISION 2026-10-14e; was Sim101)
const NONE_LABEL = 'None';

const isInt = v => typeof v === 'number' && Number.isInteger(v);
const isNum = v => typeof v === 'number' && isFinite(v);
const plainObj = v => !!v && typeof v === 'object' && !Array.isArray(v);
const str = v => (typeof v === 'string' ? v : '');
/** An agent id as the contract allows: 1 to 12 characters, a to z and 0 to 9, starting with a letter. */
const validId = id => typeof id === 'string' && /^[a-z][a-z0-9]{0,11}$/.test(id);

/* ======================================================================== versions */
/* plan step 3.2 (the R12 delta, X3): ONE rule for ChartBridge's version in agent-core.js, fleet.js and legion.js (the same text
   in each; test/legion.test.js holds them equal): exactly a.b.c, as ChartBridge.cs writes its Version. Anything else ("0.6.25-rc1",
   "v0.6.25", "fake-0.5.4", "0.7") is no version, so every gate that asks for one fails closed. */
function parseVersion(v) { const m = /^(\d+)\.(\d+)\.(\d+)$/.exec(typeof v === 'string' ? v : ''); return m ? [+m[1], +m[2], +m[3]] : null; }
/** Is version a at least b? A version that is not a.b.c is false. */
function atLeast(a, b) {
  const x = parseVersion(a), y = parseVersion(b);
  if (!x || !y) return false;
  for (let i = 0; i < 3; i++) if (x[i] !== y[i]) return x[i] > y[i];
  return true;
}
/**
 * What the tab says when it has no agent to show. o: { v3 (true, false, null: not known yet), version (hello's), signedIn,
 * trading (the `trading` answer), agents (how many are known) }. '' when there is an agent to show. The version is read
 * for this text only: a v3 ChartBridge before MIN_BRIDGE (0.4.x has no agent channel) is told to update, not to name
 * agents in config.txt.
 */
function offText(o) {
  const x = o || {};
  if (x.agents > 0) return '';
  if (x.v3 === null || x.v3 === undefined) return 'Connecting to ChartBridge...';
  if (x.v3 === false || !atLeast(x.version, MIN_BRIDGE)) return 'No agents on this ChartBridge (' + MIN_BRIDGE + ' or later).';
  if (!x.trading) return 'Signing in to ChartBridge...';
  if (!x.trading.enabled) return 'Trading is not enabled in ChartBridge on this PC, so the agent channel is off.';
  return 'No agents on this ChartBridge: none is named in its config.txt (agents = ...).';
}

/* ======================================================================== agents */
/**
 * The `agent` messages by id. update(m) keeps the latest and returns { id, prev, next } (prev null the first time), or null
 * for a message that is not one. list() is every agent in id order; get(id); ids(); clear() (ChartBridge went away).
 */
function createAgents() {
  const map = new Map();
  function update(m) {
    if (!plainObj(m) || !validId(m.agent)) return null;
    const prev = map.get(m.agent) || null;
    map.set(m.agent, m);
    return { id: m.agent, prev, next: m };
  }
  const list = () => [...map.values()].sort((a, b) => (a.agent < b.agent ? -1 : a.agent > b.agent ? 1 : 0));
  return { update, list, get: id => map.get(id) || null, ids: () => list().map(a => a.agent), size: () => map.size, clear: () => map.clear() };
}
/** The agent the tab shows: the one asked for when it is known, else the first in id order, else ''. */
function pickAgent(ids, wanted) {
  const list = Array.isArray(ids) ? ids : [];
  return list.includes(wanted) ? wanted : list[0] || '';
}
/** The agent's name, as ChartBridge gives it (the agent's own hello), else its id. */
const agentName = a => (a && typeof a.name === 'string' && a.name ? a.name : a && a.agent ? a.agent : 'Agent');

/* ======================================================================== the rules (contract section 3) */
const TIME_RX = /^([01]\d|2[0-3]):([0-5]\d)$/;
const minutes = t => (TIME_RX.test(t) ? +t.slice(0, 2) * 60 + +t.slice(3) : null);
/** "none" (null), a whole number, from a value ChartBridge or the form gives ('', 0, null, 'none' are none). */
function noneOrInt(v) {
  if (v === null || v === undefined || v === 0 || v === '' || v === 'none') return null;
  if (typeof v === 'string' && /^\s*(\d{1,9})\s*$/.test(v)) { const n = +v.trim(); return n === 0 ? null : n; }
  return v;
}
/**
 * The rules from an `agent` message, in one shape: { roots: [ROOT], maxQty: {ROOT: n}, entryFrom, entryUntil, flatAt,
 * maxExpireSec, maxTrades (null: none), maxLosses (null: none) }. Tolerant of the forms the contract leaves open (roots as
 * "NQ,MNQ" or a list; maxQty as an object or as flat maxQtyNQ keys; none as null, 0 or "none"). null when there are none.
 */
function parseRules(r) {
  if (!plainObj(r)) return null;
  const roots = (Array.isArray(r.roots) ? r.roots : str(r.roots).split(',')).map(x => String(x).trim().toUpperCase()).filter(Boolean);
  const maxQty = {};
  const mq = plainObj(r.maxQty) ? r.maxQty : {};
  for (const k of Object.keys(mq)) if (isInt(mq[k])) maxQty[k.toUpperCase()] = mq[k];
  for (const k of Object.keys(r)) { const m = /^maxQty([A-Z]{1,4})$/.exec(k); if (m && isInt(r[k])) maxQty[m[1]] = r[k]; }
  return {
    roots, maxQty, entryFrom: str(r.entryFrom), entryUntil: str(r.entryUntil), flatAt: str(r.flatAt),
    maxExpireSec: isInt(r.maxExpireSec) ? r.maxExpireSec : null, maxTrades: noneOrInt(r.maxTrades), maxLosses: noneOrInt(r.maxLosses),
    /* ChartBridge 0.6.18: what this trader's entries may be (each key is sent only when on) */
    marketEntry: r.marketEntry === true, noTarget: r.noTarget === true,
    /* ChartBridge 0.7.0: a stop entry (sent only when on) */
    stopEntry: r.stopEntry === true,
  };
}
/** The rules in a few lines for the panel: [[label, value]]. */
function rulesLines(rules) {
  const r = parseRules(rules);
  if (!r) return [];
  return [
    ['Roots', r.roots.join(', ') || '-'],
    ['Size at most', r.roots.map(x => (isInt(r.maxQty[x]) ? r.maxQty[x] + ' ' + x : x + ' -')).join(', ') || '-'],
    ['New entries', (r.entryFrom || '-') + ' to ' + (r.entryUntil || '-') + ' ET'],
    ['Flat at', (r.flatAt || '-') + ' ET'],
    ['Entry lives', isInt(r.maxExpireSec) ? 'at most ' + durationText(r.maxExpireSec) : '-'],
    ['Trades a day', r.maxTrades === null ? 'no limit' : 'at most ' + r.maxTrades],
    ['Losing trades', r.maxLosses === null ? 'no limit' : 'stand down at ' + r.maxLosses],
  ].concat(r.marketEntry ? [['Market entry', 'allowed']] : [], r.noTarget ? [['No target', 'allowed (a stop always)']] : [], r.stopEntry ? [['Stop entry', 'allowed']] : []);
}
/** 1800 s is "30 min", 90 s "1 min 30 s". */
function durationText(s) {
  if (!isInt(s) || s < 0) return '-';
  const m = Math.floor(s / 60), r = s % 60;
  return m ? m + ' min' + (r ? ' ' + r + ' s' : '') : r + ' s';
}
/** The form's starting values (strings, as the inputs hold them) from the rules in force. */
function rulesForm(rules) {
  const r = parseRules(rules) || parseRules(DEFAULT_RULES);
  const f = { roots: r.roots.slice(), entryFrom: r.entryFrom, entryUntil: r.entryUntil, flatAt: r.flatAt,
    maxExpireSec: isInt(r.maxExpireSec) ? String(r.maxExpireSec) : '', maxTrades: r.maxTrades === null ? '0' : String(r.maxTrades), maxLosses: r.maxLosses === null ? '0' : String(r.maxLosses), maxQty: {}, marketEntry: r.marketEntry, noTarget: r.noTarget, stopEntry: r.stopEntry };
  for (const x of RULE_ROOTS) f.maxQty[x] = isInt(r.maxQty[x]) ? String(r.maxQty[x]) : String(DEFAULT_QTY[x]);   // a root not in the rules: the default size, never the ceiling
  return f;
}
/**
 * Can the rules be changed now? ChartBridge refuses `agentRules` while the agent has a position, a working entry or an open
 * proposal (section 3); the page offers the change only when it sees none. ctx: { workingEntry (bool), openProposals (n) }.
 * Returns { ok, why }.
 */
function rulesChangeable(agent, ctx) {
  const a = agent || {}, c = ctx || {};
  if (a.position && isNum(a.position.qty) && a.position.qty !== 0) return { ok: false, why: agentName(a) + ' has a position: change its rules when it is flat.' };
  if (c.workingEntry) return { ok: false, why: agentName(a) + ' has a working entry: change its rules when none is working.' };
  if (c.openProposals > 0) return { ok: false, why: agentName(a) + ' has an open proposal: change its rules when it is answered or gone.' };
  return { ok: true, why: '' };
}
/* ChartBridge 0.5.4 (Anthony 2026-10-10, DECISION ag: "I do not want to be locked out of changing the time ... during live
   trading"): the window may change while the agent holds a position, a working entry or an open proposal */
const WINDOW_ANYTIME = '0.5.4';
/**
 * Can the rules form be used now? Flat with nothing working or open: every rule ({ ok, windowOnly: false }). Otherwise, with
 * ChartBridge 0.5.4 or later, the window alone ({ ok, windowOnly: true, why }); with an older one, nothing (rulesChangeable).
 * The account follows rulesChangeable: it still waits until flat. ctx: { workingEntry, openProposals, version }.
 */
function rulesEditable(agent, ctx) {
  const can = rulesChangeable(agent, ctx);
  if (can.ok) return { ok: true, windowOnly: false, why: '' };
  if (!atLeast((ctx || {}).version, WINDOW_ANYTIME)) return { ok: false, windowOnly: false, why: can.why };
  return { ok: true, windowOnly: true, why: can.why.replace(/change its rules when.*$/, 'only the window (entries from, until, flat at) can change now.') };
}
/**
 * Does a window put the agent in its flat hours now while it holds a position (ChartBridge then flattens it at once, by its
 * rules)? As ChartBridge's FlatHours: from flatAt until the next entryFrom, in session order from 18:00. now: ms.
 */
function windowFlattensNow(agent, from, flat, now) {
  const a = agent || {};
  if (!(a.position && isNum(a.position.qty) && a.position.qty !== 0)) return false;
  const f = minutes(from), l = minutes(flat);
  if (f === null || l === null || !isNum(now)) return false;
  const t = etParts(now), s = sessionMin(t.h * 60 + t.mi);
  return s >= sessionMin(l) || s < sessionMin(f);
}
/**
 * The page's change of the rules (`agentRules`, contract section 7, flat keys): checked against section 3's allowed values
 * first, so nothing ChartBridge would refuse for its values is sent. agent: the `agent` message; form: the inputs' values
 * (rulesForm's shape); ctx: { roots (the roots this ChartBridge serves and trades: not quote only), workingEntry,
 * openProposals }. Returns { msg } or { error } (said on the page; nothing is sent). ChartBridge checks it all again.
 */
function rulesChange(agent, form, ctx, cid) {
  const a = agent || {}, f = form || {}, c = ctx || {};
  if (!validId(a.agent)) return { error: 'No agent chosen: nothing was sent.' };
  const can = rulesEditable(a, c);
  if (!can.ok) return { error: can.why + ' Nothing was sent.' };
  const served = Array.isArray(c.roots) ? c.roots : RULE_ROOTS;
  const roots = RULE_ROOTS.filter(x => (f.roots || []).includes(x));
  if (!roots.length) return { error: 'Choose at least one root: nothing was sent.' };
  for (const x of roots) if (!served.includes(x)) return { error: x + ' is not traded on this ChartBridge (served, not quote only): nothing was sent.' };
  const whole = v => (typeof v === 'string' && /^\s*\d{1,9}\s*$/.test(v) ? +v.trim() : v);
  const qty = {};
  for (const x of roots) {
    const n = whole((f.maxQty || {})[x]);
    if (!isInt(n) || n < 1 || n > CEILING[x]) return { error: 'Size for ' + x + ' must be a whole number from 1 to ' + CEILING[x] + ' (ChartBridge\'s ceiling): nothing was sent.' };
    qty[x] = n;
  }
  const from = str(f.entryFrom).trim(), until = str(f.entryUntil).trim(), flat = str(f.flatAt).trim();
  for (const [name, t] of [['New entries from', from], ['New entries until', until], ['Flat at', flat]]) if (minutes(t) === null) return { error: name + ' must be a New York time such as 09:45: nothing was sent.' };
  /* ChartBridge 0.5.2: in session order (the session runs from 18:00 to 17:00 New York time), as ChartBridge checks */
  const sf = sessionMin(minutes(from)), su = sessionMin(minutes(until)), sl = sessionMin(minutes(flat));
  if (sl > sessionMin(minutes(LIMITS.lastFlat))) return { error: 'Flat at is ' + LIMITS.lastFlat + ' at the latest (the session runs from 18:00 to 17:00 New York time): nothing was sent.' };
  if (!(sf < su)) return { error: 'New entries must start before they end in the session, which runs from 18:00 to 17:00 New York time (' + from + ' to ' + until + ' goes the wrong way round): nothing was sent.' };
  if (!(sl > su)) return { error: 'Flat at must be after new entries end (' + until + '), in the session from 18:00: nothing was sent.' };
  const exp = whole(f.maxExpireSec);
  if (!isInt(exp) || exp < LIMITS.expireMin || exp > LIMITS.expireMax) return { error: 'An entry\'s life must be a whole number of seconds from ' + LIMITS.expireMin + ' to ' + LIMITS.expireMax + ': nothing was sent.' };
  const tr = whole(f.maxTrades === '' || f.maxTrades === undefined ? '0' : f.maxTrades), lo = whole(f.maxLosses === '' || f.maxLosses === undefined ? '0' : f.maxLosses);
  if (!isInt(tr) || tr < 0 || tr > LIMITS.tradesMax) return { error: 'Trades a day must be 0 (no limit) or a whole number from 1 to ' + LIMITS.tradesMax + ': nothing was sent.' };
  if (!isInt(lo) || lo < 0 || lo > LIMITS.lossesMax) return { error: 'Losing trades must be 0 (no limit) or a whole number from 1 to ' + LIMITS.lossesMax + ': nothing was sent.' };
  const cur = parseRules(a.rules);
  /* ChartBridge 0.6.18: Market entry and No target (an older ChartBridge refuses the keys, so they are sent only to one that knows them) */
  const me = f.marketEntry === true, nt = f.noTarget === true, knows = atLeast(c.version, '0.6.18');
  if ((me || nt) && !knows) return { error: 'Market entry and No target need ChartBridge 0.6.18 or later: nothing was sent.' };
  /* ChartBridge 0.7.0: Stop entry, the same way (an older ChartBridge refuses the key) */
  const se = f.stopEntry === true, knowsStop = atLeast(c.version, '0.7.0');
  if (se && !knowsStop) return { error: 'Stop entry needs ChartBridge 0.7.0 or later: nothing was sent.' };
  const sameRest = !!cur && cur.roots.join(',') === roots.join(',') && roots.every(x => cur.maxQty[x] === qty[x]) && cur.maxExpireSec === exp && (cur.maxTrades || 0) === tr && (cur.maxLosses || 0) === lo && cur.marketEntry === me && cur.noTarget === nt && cur.stopEntry === se;
  if (sameRest && cur.entryFrom === from && cur.entryUntil === until && cur.flatAt === flat) return { error: 'Nothing to change.' };
  if (can.windowOnly && !sameRest) return { error: can.why.replace(/\.$/, '') + ': the other rules wait until it is flat. Nothing was sent.' };
  const msg = { type: 'agentRules' };
  if (cid) msg.cid = cid;
  msg.agent = a.agent;
  msg.roots = roots.join(',');
  for (const x of roots) msg['maxQty' + x] = qty[x];
  Object.assign(msg, { entryFrom: from, entryUntil: until, flatAt: flat, maxExpireSec: exp, maxTrades: tr, maxLosses: lo });
  if (knows) Object.assign(msg, { marketEntry: me, noTarget: nt });
  if (knowsStop) msg.stopEntry = se;
  const flattens = windowFlattensNow(a, from, flat, isNum(c.now) ? c.now : Date.now());
  return flattens ? { msg, ask: 'This window puts ' + agentName(a) + ' in his flat hours now (flat at ' + flat + ', new entries from ' + from + '): ChartBridge flattens his position at once, by his rules. Set it?' } : { msg };
}

/* ======================================================================== the account (contract sections 6 and 7) */
/** SIM or LIVE: SIM only when ChartBridge says `sim: true`; anything else is LIVE (the careful side, as the Bot tab). */
const accountMark = sim => (sim === true ? 'SIM' : 'LIVE');
/** "Group Lucid: SIM-A, SIM-B, SIM-C" (the picker's words for a group). */
function groupLabel(name, members) { const m = Array.isArray(members) ? members : []; return 'Group ' + (name || '?') + ': ' + (m.length ? m.join(', ') : 'no accounts'); }
const validGroupId = id => typeof id === 'string' && /^g[1-9][0-9]{0,8}$/.test(id);
/** The agent's account from its `agent` message: { name, value, sim, mark, none, label, group, seats }; None (account null, or
 *  before ChartBridge says) is name '' with label "None". value is what the picker holds: the account's name, '' for None, or
 *  "group:<id>" for a group (ChartBridge 0.6.0: `group` {id, name} and `seats` on the strip; name is '' then, seats the
 *  accounts it trades now, in seat order). */
function agentAccount(agent) {
  const a = agent || {};
  if (a.group && validGroupId(a.group.id)) {
    const seats = Array.isArray(a.seats) ? a.seats.filter(x => x && typeof x.account === 'string' && x.seat !== false).map(x => x.account) : [];
    const gname = typeof a.group.name === 'string' && a.group.name ? a.group.name : a.group.id;
    return { name: '', value: 'group:' + a.group.id, group: { id: a.group.id, name: gname }, seats, sim: a.sim === true, mark: typeof a.sim === 'boolean' ? accountMark(a.sim) : '', none: false, label: groupLabel(gname, seats) };
  }
  const name = typeof a.account === 'string' && a.account ? a.account : DEFAULT_ACCOUNT;
  if (!name) return { name: '', value: '', sim: false, mark: '', none: true, label: NONE_LABEL, league: false };   // account null: None, label what the page shows
  /* chart 1.29.0 (ChartBridge 0.6.2): a league seat, its one Sim account (the strip's league true): value "league:<name>" */
  const league = a.league === true;
  return { name, value: league ? 'league:' + name : name, sim: a.sim === true, mark: typeof a.sim === 'boolean' ? accountMark(a.sim) : '', none: false, label: league ? 'League seat: ' + name : name, league };
}
/* The accounts the agent may never take, with why: the bot's, the copier's leader or a follower, another agent's account and
   (0.6.0) every seat of another agent's group. Map name -> why. */
function takenAccounts(others, me) {
  const o = others || {}, taken = new Map();
  const botAcc = o.bot && o.bot.enabled !== false && typeof o.bot.account === 'string' ? o.bot.account : '';
  const cp = o.copier && o.copier.enabled !== false ? o.copier : null;
  const leader = cp && cp.leader && typeof cp.leader.account === 'string' ? cp.leader.account : '';
  for (const x of Array.isArray(o.agents) ? o.agents : []) {
    if (!x || x.agent === me) continue;
    if (typeof x.account === 'string' && x.account) taken.set(x.account, agentName(x) + '\'s account');
    for (const s of Array.isArray(x.seats) ? x.seats : []) if (s && typeof s.account === 'string' && s.account) taken.set(s.account, 'a seat of ' + agentName(x));
  }
  for (const f of cp && Array.isArray(cp.followers) ? cp.followers : []) if (f && f.account) taken.set(f.account, 'a copier follower');
  if (leader) taken.set(leader, 'the copier\'s leader');
  if (botAcc) taken.set(botAcc, 'the bot\'s account');
  return taken;
}
/**
 * The accounts the agent may take: every account in the v3 `accounts` list that ChartBridge says is tradable now, with its
 * SIM or LIVE mark, Sim first, then by name; the agent's own account always listed (current). An account the agent may
 * never have is listed with why (lead's default: shown, not offered): the bot's, the copier's leader or a follower (on or
 * off), another agent's. others: { bot (the `bot` message), copier (the `copier` message), agents (every `agent` message) }.
 * Each: { name, sim, mark, tradable, current, why, ok }.
 */
function accountChoices(accountsMsg, agent, others) {
  const acc0 = agentAccount(agent), cur = acc0.league ? '' : acc0.name, me = agent && agent.agent;   // 1.29.0: a league seat's account is current as a league seat, not here
  const list = accountsMsg && Array.isArray(accountsMsg.list) ? accountsMsg.list : [];
  const taken = takenAccounts(others, me);
  const out = [];
  for (const a of list) {
    if (!a || typeof a.name !== 'string' || !a.name) continue;
    const current = a.name === cur, tradable = a.tradable === true && a.state !== 'gone';
    if (!current && !tradable) continue;
    const why = taken.get(a.name) || '';
    out.push({ kind: 'account', value: a.name, name: a.name, sim: a.sim === true, mark: accountMark(a.sim), tradable, current, why, ok: tradable && !why && !current });
  }
  return out.sort((x, y) => (x.sim !== y.sim ? (x.sim ? -1 : 1) : x.name < y.name ? -1 : x.name > y.name ? 1 : 0));
}
/**
 * Chart 1.27.0 (ChartBridge 0.6.0): the groups the agent may trade as a whole, from the `groups` message: each { kind 'group',
 * id, name, members, value ("group:<id>"), label ("Group Lucid: SIM-A, SIM-B"), sim (every member Sim), mark, live (its LIVE
 * members), tradable (a member tradable now), current, why, ok }. A group with a member that cannot be taken (the bot's, the
 * copier's, another agent's, not in ChartBridge's accounts), or with no accounts, is listed with why, not offered. A member
 * that is not tradable or connected now is no reason: it sits out each trade until it is (ChartBridge says why).
 */
function groupChoices(groupsMsg, accountsMsg, agent, others) {
  const me = agent && agent.agent, cur = agentAccount(agent).group, taken = takenAccounts(others, me);
  const accs = new Map((accountsMsg && Array.isArray(accountsMsg.list) ? accountsMsg.list : []).filter(x => x && typeof x.name === 'string').map(x => [x.name, x]));
  const out = [];
  for (const g of groupsMsg && Array.isArray(groupsMsg.list) ? groupsMsg.list : []) {
    if (!g || !validGroupId(g.id)) continue;
    const members = Array.isArray(g.members) ? g.members.filter(x => typeof x === 'string' && x) : [];
    let why = members.length ? '' : 'it has no accounts';
    for (const m of members) {
      if (why) break;
      if (taken.has(m)) why = m + ' is ' + taken.get(m);
      else if (!accs.has(m)) why = m + ' is not in ChartBridge\'s accounts';
    }
    const current = !!cur && cur.id === g.id, live = members.filter(m => !(accs.get(m) && accs.get(m).sim === true));
    const name = typeof g.name === 'string' && g.name ? g.name : g.id;
    out.push({ kind: 'group', id: g.id, name, members, value: 'group:' + g.id, label: groupLabel(name, members), sim: members.length > 0 && !live.length, mark: accountMark(members.length > 0 && !live.length), live,
      tradable: members.some(m => accs.get(m) && accs.get(m).tradable === true && accs.get(m).state !== 'gone'), current, why, ok: !why && !current });
  }
  return out;
}
/**
 * Chart 1.29.0 (ChartBridge 0.6.2, SPEC CE-2): a league seat on each account ChartBridge lists as tradable: { kind 'league',
 * value ("league:<name>"), name, sim, mark, tradable, current, why (another's account), simWhy (not Sim: a league seat is a Sim
 * account only, shown with the reason, never offered), ok }. ChartBridge checks Sim again at agentAccount, at plan check 2 and at
 * every placement.
 */
function leagueChoices(accountsMsg, agent, others) {
  const acc = agentAccount(agent), me = agent && agent.agent, taken = takenAccounts(others, me);
  const out = [];
  for (const a of accountsMsg && Array.isArray(accountsMsg.list) ? accountsMsg.list : []) {
    if (!a || typeof a.name !== 'string' || !a.name) continue;
    const current = acc.league && a.name === acc.name, tradable = a.tradable === true && a.state !== 'gone';
    if (!current && !tradable) continue;
    const sim = a.sim === true, why = taken.get(a.name) || '', simWhy = sim ? '' : 'a league seat is a Sim account only (' + a.name + ' is LIVE)';
    out.push({ kind: 'league', value: 'league:' + a.name, name: a.name, sim, mark: accountMark(a.sim), tradable, current, why, simWhy, ok: tradable && sim && !why && !current });
  }
  return out.sort((x, y) => (x.sim !== y.sim ? (x.sim ? -1 : 1) : x.name < y.name ? -1 : x.name > y.name ? 1 : 0));
}
/**
 * The Agent tab's one picker (Anthony 2026-10-15): None first, then the groups ("Group Lucid: SIM-A, SIM-B, SIM-C"), then single
 * accounts, each with text (the option's words) and value ('' None, "group:<id>", or the account's name). One that cannot be
 * taken shows why and is not offered (ok false). Chart 1.29.0: then a league seat on each account ("League seat: SIM-A (SIM)";
 * a LIVE one listed with the reason, not offered).
 */
function pickerChoices(accountsMsg, groupsMsg, agent, others) {
  const none = agentAccount(agent).none;
  const head = { kind: 'none', value: '', name: '', label: NONE_LABEL, text: NONE_LABEL + ' (nothing trades)' + (none ? ', now' : ''), sim: true, mark: '', tradable: true, current: none, why: '', ok: !none };
  const groups = groupChoices(groupsMsg, accountsMsg, agent, others).map(g => Object.assign(g, { text: g.label + ' (' + (g.live.length ? 'LIVE' : 'SIM') + ')' + (g.current ? ', now' : g.why ? ', cannot be taken: ' + g.why : '') }));
  const singles = accountChoices(accountsMsg, agent, others).map(c => Object.assign(c, { label: c.name, text: c.name + ' (' + c.mark + ')' + (c.current ? ', now' : c.why ? ', ' + c.why : c.tradable ? '' : ', not tradable') }));
  const league = leagueChoices(accountsMsg, agent, others).map(c => Object.assign(c, { label: 'League seat: ' + c.name,
    text: 'League seat: ' + c.name + ' (' + c.mark + ')' + (c.current ? ', now' : c.simWhy ? ', cannot be: ' + c.simWhy : c.why ? ', ' + c.why : c.tradable ? '' : ', not tradable') }));
  return [head].concat(groups, singles, league);
}
/**
 * Chart 1.27.0: the Agent tab's seats table for a group, from the strip's `seats` (ChartBridge 0.6.0) and the `accounts` message
 * (each account's daily room and room to its floor, ChartBridge's own numbers, null when not reported): { rows, total }. A row:
 * { account, mark (SIM or LIVE), seat (false: it left the group and still holds his trade), position (words), size (the last
 * plan's on it, null for none), pnl (today there), lastPnl, risk, r (its last trade's dollars over its own risk), daily, floor,
 * out (why it is not in the last trade, '' when it is) }. The total: the dollars summed, the sizes summed, the group's R (the
 * dollars summed over the risk summed, only seats with both), and the tightest daily room and floor room, with whose they are.
 */
function seatRows(agent, accountsMsg, fmtPrice) {
  const a = agent || {}, seats = Array.isArray(a.seats) ? a.seats : [];
  const accs = new Map((accountsMsg && Array.isArray(accountsMsg.list) ? accountsMsg.list : []).filter(x => x && typeof x.name === 'string').map(x => [x.name, x]));
  const rows = seats.filter(x => x && typeof x.account === 'string' && x.account).map(x => {
    const acc = accs.get(x.account) || {}, risk = isNum(x.risk) && x.risk > 0 ? x.risk : null, lastPnl = isNum(x.lastPnl) ? x.lastPnl : null;
    return { account: x.account, mark: accountMark(x.sim), seat: x.seat !== false, position: positionText(x.position, fmtPrice), size: isInt(x.size) && x.size > 0 ? x.size : null,
      pnl: isNum(x.pnlToday) ? x.pnlToday : null, lastPnl, risk, r: risk !== null && lastPnl !== null ? lastPnl / risk : null,
      daily: isNum(acc.roomDaily) ? acc.roomDaily : null, floor: isNum(acc.roomFloor) ? acc.roomFloor : null, out: str(x.out) };
  });
  const both = rows.filter(x => x.r !== null), riskSum = both.reduce((t, x) => t + x.risk, 0);
  const least = k => rows.filter(x => x[k] !== null).reduce((m, x) => (m === null || x[k] < m[k] ? x : m), null);
  const ld = least('daily'), lf = least('floor');
  const total = { pnl: rows.some(x => x.pnl !== null) ? Math.round(rows.reduce((t, x) => t + (x.pnl || 0), 0) * 100) / 100 : null, size: rows.some(x => x.size) ? rows.reduce((t, x) => t + (x.size || 0), 0) : null,
    r: riskSum > 0 ? both.reduce((t, x) => t + x.lastPnl, 0) / riskSum : null, daily: ld ? ld.daily : null, dailyOf: ld ? ld.account : '', floor: lf ? lf.floor : null, floorOf: lf ? lf.account : '' };
  return { rows, total };
}
/** Is any seat of a group tradable now (Auto needs one)? seats: the account names. */
function groupTradable(accountsMsg, trading, seats) { return (Array.isArray(seats) ? seats : []).some(n => accountTradable(accountsMsg, trading, n)); }
/**
 * The page's change of the agent's account: { error } or { msg, live, confirm }. confirm, for a LIVE account, is the one
 * question the page asks first, in the page ("Agent demo will trade LIVE account X in Auto. Continue?"). ChartBridge checks
 * every rule again (section 6). ctx: { workingEntry, openProposals, roots, version (ChartBridge's hello), askedMode (the mode
 * the shown question named; the agent's mode when no question was asked) }.
 * ChartBridge 0.5.2 and its review: the agent keeps its mode only when the message says which mode the page showed
 * (keepMode) and that is still its mode. Chart 1.21.0 needs ChartBridge 0.5.2, so keepMode always goes (until 1.21.0 it
 * went only to 0.5.2 or later, and the question said Shadow for an older one).
 */
function accountChange(agent, name, choices, ctx, cid) {
  const a = agent || {}, cur = agentAccount(a), c = ctx || {};
  if (!validId(a.agent)) return { error: 'No agent chosen.' };
  if (typeof name !== 'string') return { error: 'Choose an account, or None.' };
  if (name === cur.value) return { error: (name ? cur.label : NONE_LABEL) + ' is already ' + agentName(a) + '\'s account.' };
  const asked0 = MODES.includes(c.askedMode) ? c.askedMode : MODES.includes(a.mode) ? a.mode : 'shadow';
  if (name.startsWith('group:')) {   // chart 1.27.0 (ChartBridge 0.6.0): a whole group, each member a seat
    const id = name.slice(6), g = (choices || []).find(x => x && x.kind === 'group' && x.id === id);
    if (!g) return { error: 'There is no group ' + id + ' on this ChartBridge.' };
    if (g.why) return { error: 'Group ' + g.name + ' cannot be taken: ' + g.why + '.' };
    const can1 = rulesChangeable(a, c);
    if (!can1.ok) return { error: can1.why.replace('change its rules', 'choose its account') };
    const gm = { type: 'agentAccount' };
    if (cid) gm.cid = cid;
    gm.agent = a.agent; gm.group = id; gm.keepMode = asked0;
    return { msg: gm, live: g.live.length > 0, confirm: g.live.length ? liveQuestion(Object.assign({}, a, { mode: asked0 }), name, g) : '', mode: asked0 };
  }
  if (!name) {   // None (DECISION 2026-10-14e): nothing trades; ChartBridge refuses it only while the agent is exposed
    const can0 = rulesChangeable(a, c);
    if (!can0.ok) return { error: can0.why.replace('change its rules', 'choose None') };
    const none = { type: 'agentAccount' };
    if (cid) none.cid = cid;
    none.agent = a.agent; none.account = null; none.keepMode = asked0;
    return { msg: none, live: false, confirm: '', mode: asked0 };
  }
  if (name.startsWith('league:')) {   // chart 1.29.0 (ChartBridge 0.6.2): a league seat, one Sim account (never LIVE, never a group)
    const acct = name.slice(7), lc = (choices || []).find(x => x && x.kind === 'league' && x.name === acct);
    if (!lc || !lc.tradable) return { error: acct + ' is not tradable in ChartBridge now (its checkmark on the Accounts tab, Connected).' };
    if (lc.simWhy) return { error: 'A league seat is a Sim account only: ' + acct + ' is LIVE.' };
    if (lc.why) return { error: acct + ' is ' + lc.why + ': an agent trades an account of its own.' };
    const can2 = rulesChangeable(a, c);
    if (!can2.ok) return { error: can2.why.replace('change its rules', 'choose its account') };
    const lm = { type: 'agentAccount' };
    if (cid) lm.cid = cid;
    lm.agent = a.agent; lm.account = acct; lm.league = true; lm.keepMode = asked0;
    return { msg: lm, live: false, confirm: '', mode: asked0 };
  }
  const ch = (choices || []).find(x => x.name === name && x.kind !== 'league');
  if (!ch || !ch.tradable) return { error: name + ' is not tradable in ChartBridge now (its checkmark on the Accounts tab, Connected).' };
  if (ch.why) return { error: name + ' is ' + ch.why + ': an agent trades an account of its own.' };
  const can = rulesChangeable(a, c);
  if (!can.ok) return { error: can.why.replace('change its rules', 'choose its account') };
  const msg = { type: 'agentAccount' };
  if (cid) msg.cid = cid;
  msg.agent = a.agent; msg.account = name;
  const asked = MODES.includes(c.askedMode) ? c.askedMode : MODES.includes(a.mode) ? a.mode : 'shadow';
  msg.keepMode = asked;
  return { msg, live: !ch.sim, confirm: ch.sim ? '' : liveQuestion(Object.assign({}, a, { mode: asked }), name), mode: asked };
}
/** The open LIVE question stands only while the agent is still in the mode it named when it opened (the 0.5.2 re-review): the
 *  question is never redrawn with another mode. null while it stands; else the note that closes it (nothing is sent, and Set
 *  asks again, naming the mode then). */
function askStale(askedMode, agent) {
  const a = agent || {};
  if (!MODES.includes(askedMode) || a.mode === askedMode) return null;
  return (validId(a.agent) ? a.agent : agentName(a)) + ' went to ' + (MODE_NAME[a.mode] || 'Shadow') + ' while the question said ' + MODE_NAME[askedMode] + ': nothing was sent. Choose Set to be asked again.';
}
/** The one question before an agent takes a LIVE account: it names the mode the agent will be in (ChartBridge 0.5.2, Anthony
 *  2026-10-08: an account change keeps the mode; the review's S5). Not confirmed: nothing is sent, the account stays. */
function liveQuestion(a, name, group) {
  const g = group && group.kind === 'group' ? group : null;
  const who = 'Agent ' + (a && validId(a.agent) ? a.agent : agentName(a)) + (g ? ' will trade group ' + g.name + ' (' + g.members.join(', ') + '), with LIVE account' + (g.live.length > 1 ? 's ' : ' ') + g.live.join(', ') + ',' : ' will trade LIVE account ' + name);
  const mode = MODE_NAME[a && a.mode] || 'Shadow';
  return who + ' in ' + mode + (mode === 'Shadow' ? ' (nothing is placed until you choose Copilot or Auto)' : '') + '. Continue?';
}

/* ======================================================================== modes */
/** Which modes the panel offers: shadow and copilot always; auto only with the agent's account tradable (ChartBridge says
 *  so again). o: { tradable, account }. { shadow, copilot, auto } of { ok, why }. */
function modesAllowed(o) {
  const x = o || {};
  return { shadow: { ok: true, why: '' }, copilot: { ok: true, why: '' },
    auto: x.tradable ? { ok: true, why: '' } : !x.account ? { ok: false, why: 'The agent\'s account is None: choose its account first (nothing trades on None).' } : { ok: false, why: 'Auto needs ' + x.account + ' to be tradable in ChartBridge.' } };
}
/** Whether an account can trade now: the v3 `accounts` list (tradable), else the `trading` answer's accounts. */
function accountTradable(accountsMsg, trading, name) {
  const n = name || DEFAULT_ACCOUNT;
  if (!n) return false;   // None
  const list = accountsMsg && Array.isArray(accountsMsg.list) ? accountsMsg.list : null;
  if (list) { const a = list.find(x => x && x.name === n); if (a) return !!a.tradable && a.state !== 'gone'; }
  return !!(trading && trading.enabled && Array.isArray(trading.accounts) && trading.accounts.includes(n));
}
/** The page's mode and kill messages (cid optional). */
const modeMsg = (agent, mode, cid) => (MODES.includes(mode) && validId(agent) ? Object.assign({ type: 'agentMode' }, cid ? { cid } : {}, { agent, mode }) : null);
const killMsg = (agent, on, cid) => (validId(agent) ? Object.assign({ type: 'agentKill' }, cid ? { cid } : {}, { agent, on: !!on }) : null);

/* ======================================================================== proposals (contract sections 4 and 7) */
/**
 * The countdown to a proposal's expiresAt (UTC ms): { ms (left, never below 0), text ("4:32", "0:07"), late (Accept is
 * closed: under 5 s left), over (expired) }.
 */
function countdown(expiresAt, now) {
  if (!isNum(expiresAt)) return { ms: null, text: '-', late: false, over: false };
  const ms = Math.max(0, expiresAt - now), s = Math.ceil(ms / 1000);
  return { ms, text: Math.floor(s / 60) + ':' + String(s % 60).padStart(2, '0'), late: ms < LATE_MS, over: ms <= 0 };
}
/**
 * Copilot proposals on this page, every agent's, keyed by agent and id. update(m) takes every `agentProposal`:
 *   { act: 'show', p }        a new open one: show it now (then shown(agent, id, at))
 *   { act: 'update', p }      still open (seenAt filled in, say)
 *   { act: 'end', p, why }    ended: accepted, rejected, withdrawn, not answered or expired
 *   { act: 'none' }           nothing to do (an unknown shape, an end already handled, one that ended before it showed)
 * shown() gives the `agentSeen` message once per proposal; answer() the `agentAnswer` message once, only while it is open
 * here (an accept with under 5 s left is refused here: ChartBridge would refuse it as expired). Times are UTC ms, whole.
 */
function createProposals() {
  const map = new Map();
  const key = (agent, id) => agent + '|' + id;
  const ok = p => plainObj(p) && validId(p.agent) && typeof p.id === 'string' && p.id.length >= 1 && p.id.length <= 40 && typeof p.state === 'string';
  function update(p) {
    if (!ok(p)) return { act: 'none' };
    const k = key(p.agent, p.id), had = map.get(k);
    if (!had) {
      const e = { p, seen: false, answered: '', ended: p.state !== 'open' };
      map.set(k, e);
      return p.state === 'open' ? { act: 'show', p } : { act: 'none' };
    }
    had.p = p;
    if (had.ended) return { act: 'none' };
    if (p.state === 'open') return { act: 'update', p };
    had.ended = true;
    return { act: 'end', p, why: p.state };
  }
  function shown(agent, id, at) {
    const e = map.get(key(agent, id));
    if (!e || e.ended || e.seen || e.p.state !== 'open') return null;
    e.seen = true;
    return { type: 'agentSeen', agent, id, at: Math.round(at) };
  }
  function answer(agent, id, ans, at, cid) {
    const e = map.get(key(agent, id));
    if (ans !== 'accept' && ans !== 'reject') return { error: 'The answer must be accept or reject.' };
    if (!e) return { error: 'No proposal ' + id + '.' };
    if (e.ended || e.p.state !== 'open') return { error: 'That proposal is ' + e.p.state + ': nothing was sent.' };
    if (e.answered) return { error: 'Already answered (' + e.answered + '): nothing was sent.' };
    if (ans === 'accept' && !isNum(e.p.expiresAt)) return { error: 'No expiry known for this proposal: Accept is refused. Nothing was sent.' };
    if (ans === 'accept' && countdown(e.p.expiresAt, at).late) return { error: 'Too late to accept: under 5 s left (ChartBridge would refuse it as expired). Nothing was sent.' };
    e.answered = ans;
    const msg = { type: 'agentAnswer' };
    if (cid) msg.cid = cid;
    msg.agent = agent; msg.id = id; msg.answer = ans; msg.at = Math.round(at);
    return { msg };
  }
  /** ChartBridge refused this page's answer (a `reject` with its cid): it may be answered again while open. */
  function refused(agent, id) { const e = map.get(key(agent, id)); if (e && !e.ended) e.answered = ''; }
  /** the open ones (one agent's, or every agent's), oldest first */
  const open = agent => [...map.values()].filter(e => !e.ended && e.p.state === 'open' && (!agent || e.p.agent === agent)).map(e => e.p).sort((a, b) => (a.at || 0) - (b.at || 0));
  const get = (agent, id) => (map.has(key(agent, id)) ? map.get(key(agent, id)).p : null);
  const answered = (agent, id) => (map.has(key(agent, id)) ? map.get(key(agent, id)).answered : '');
  /** A dropped connection: every proposal is gone from the page (ChartBridge sends the open ones again on sign-in). */
  function clear() { const was = open(); map.clear(); return was; }
  return { update, shown, answer, refused, open, get, answered, clear };
}
/** How a proposal ended, in words for its card and the notices. */
function endText(why, name, account) {
  const n = name || 'The agent';
  return { accepted: 'Accepted: ChartBridge placed it on ' + (account || 'its account') + '.', rejected: 'Rejected.',
    withdrawn: 'Withdrawn: ' + n + ' took it back; nothing was sent.', 'not answered': 'Not answered: it ended unanswered; nothing was sent.',
    expired: 'Expired: its entry time ran out; nothing was sent.' }[why] || 'Ended (' + why + ').';
}
/** Stop and target prices from the plan's own numbers (the stop and target go around each fill: these are at the entry
 *  price), as { stop, target } (null when the price is not known). */
function legPrices(p, tick) {
  const x = p || {}, t = isNum(tick) && tick > 0 ? tick : 0.25, dir = x.side === 'buy' ? 1 : -1;
  const at = x.kind === 'stopLimit' && isNum(x.limitPrice) ? x.limitPrice : isNum(x.price) ? x.price : null;
  return { stop: at !== null && isInt(x.stopTicks) ? at - dir * x.stopTicks * t : null, target: at !== null && isInt(x.targetTicks) ? at + dir * x.targetTicks * t : null };
}

/* ======================================================================== the feed: notes and plans */
/**
 * The agent's notes and plans as ChartBridge keeps them (the last 200 notes and 50 plans per agent; a page that signs in
 * later gets them again, so a repeat is dropped). note(m) takes an `agentNote`, plan(m) an `agentPlan` (the same id again
 * replaces it: its result). items(agent) is both, newest first: { type: 'note' | 'plan', at, m }. clear() (ChartBridge went
 * away: it sends them again).
 */
function createFeed() {
  const per = new Map();
  const of = id => { if (!per.has(id)) per.set(id, { notes: [], noteKeys: new Set(), plans: new Map() }); return per.get(id); };
  function note(m) {
    if (!plainObj(m) || !validId(m.agent) || !NOTE_KINDS.includes(m.kind) || typeof m.text !== 'string' || !isNum(m.at)) return false;
    const f = of(m.agent), k = m.at + '|' + m.kind + '|' + m.text;
    if (f.noteKeys.has(k)) return false;
    f.noteKeys.add(k); f.notes.push(m);
    f.notes.sort((a, b) => a.at - b.at);
    while (f.notes.length > NOTES_MAX) { const x = f.notes.shift(); f.noteKeys.delete(x.at + '|' + x.kind + '|' + x.text); }
    return true;
  }
  /* the same id again replaces it (its result), except that a refused plan never replaces one that was not refused (a
     duplicate id the agent sent): that one is kept as its own line (the review's S2) */
  const refused = m => /^refused/.test(str(m.result));
  function plan(m) {
    if (!plainObj(m) || !validId(m.agent) || typeof m.id !== 'string' || !m.id) return false;
    const f = of(m.agent), had = f.plans.get(m.id);
    const key = had && !refused(had) && refused(m) ? m.id + '\u0000refused\u0000' + m.at : m.id;
    if (f.plans.has(key) && f.plans.get(key) === m) return false;
    f.plans.delete(key); f.plans.set(key, m);
    if (f.plans.size > PLANS_MAX) { const old = [...f.plans.entries()].sort((a, b) => (a[1].at || 0) - (b[1].at || 0))[0]; f.plans.delete(old[0]); }
    return true;
  }
  function items(agent, filter) {
    const f = per.get(agent);
    if (!f) return [];
    const out = [];
    if (!filter || filter === 'all' || filter === 'notes' || NOTE_KINDS.includes(filter)) for (const m of f.notes) if (!NOTE_KINDS.includes(filter) || m.kind === filter) out.push({ type: 'note', at: m.at, m });
    if (!filter || filter === 'all' || filter === 'plans') for (const m of f.plans.values()) out.push({ type: 'plan', at: isNum(m.at) ? m.at : 0, m });
    return out.sort((a, b) => b.at - a.at);
  }
  const counts = agent => { const f = per.get(agent); return f ? { notes: f.notes.length, plans: f.plans.size } : { notes: 0, plans: 0 }; };
  return { note, plan, items, counts, clear: () => per.clear() };
}
/** A plan for the feed and the strip: { title, tone ('ok', 'skip', 'bad', 'shadow'), result (words), side }. */
function planLine(p) {
  const x = p || {};
  const side = x.side === 'buy' ? 'Buy' : x.side === 'sell' ? 'Sell' : '';
  const res = str(x.result);
  if (x.action === 'skip' || res === 'skipped') return { title: 'Skipped' + (x.setup ? ' · ' + x.setup : ''), tone: 'skip', result: 'skipped', side: '' };
  const words = /^refused/.test(res) ? 'refused' : { shadow: 'shadow (nothing placed)', proposed: 'proposed to you', placed: 'placed' }[res] || res || 'planned';
  return { title: (side + ' ' + (isInt(x.qty) ? x.qty + ' ' : '') + str(x.root)).trim() + (x.setup ? ' · ' + x.setup : ''), tone: /^refused/.test(res) ? 'bad' : res === 'shadow' ? 'shadow' : 'ok',
    result: words + (/^refused: /.test(res) ? ': ' + res.slice(9) : ''), side: x.side || '' };
}

/* ======================================================================== the agent's orders */
/** The agent an order is marked for (`by: "agent:<id>"` on a v3 page), or ''. */
function agentOfOrder(o) { const m = o && typeof o.by === 'string' ? /^agent:([a-z][a-z0-9]{0,11})$/.exec(o.by) : null; return m ? m[1] : ''; }
/** Is this order the agent's? Its mark, and (when the agent's account is known) on that account. Nothing else counts:
 *  Anthony's own orders on the agent's account and root stay his. */
function isAgentMark(o, agent) {
  const a = agent || {};
  if (!validId(a.agent) || agentOfOrder(o) !== a.agent) return false;
  return !(typeof a.account === 'string' && a.account && o.account !== a.account);
}
const WORKING = ['working', 'partFilled'];
/** The agent's working entries among orders (an iterable of order messages). */
function workingEntries(orders, agent) {
  const out = [];
  for (const o of orders || []) if (isAgentMark(o, agent) && WORKING.includes(o.state) && (o.role === 'entry' || !o.role)) out.push(o);
  return out;
}
/** The owner-lock badge: "owns Sim101 MNQ" while ChartBridge says the agent holds the lock (`owns`), else ''. The root is
 *  the position's, else a working entry's. */
function ownsText(agent, orders) {
  const a = agent || {};
  if (a.owns !== true) return '';
  const root = a.position && a.position.root ? a.position.root : (workingEntries(orders, a)[0] || {}).root || '';
  return ('owns ' + agentAccount(a).name + ' ' + root).trim();
}

/**
 * The agent that owns (account, root) by ChartBridge's owner lock, or '' (1.17.0, ChartBridge 0.5.0 as built). An agent owns
 * the pair while ChartBridge says it holds the lock (`owns`) and the pair is its: its position's root, or a root where one
 * of its own orders (entry, stop or target) works on its account. agents: the `agent` messages; orders: order messages.
 */
function pairOwner(agents, orders, account, root) {
  for (const a of agents || []) {
    if (!a || a.owns !== true || agentAccount(a).name !== account) continue;
    if (a.position && a.position.root === root && a.position.qty) return a.agent;
    for (const o of orders || []) if (agentOfOrder(o) === a.agent && o.account === account && o.root === root && WORKING.includes(o.state)) return a.agent;
  }
  return '';
}
/** The only page order that passes an agent's lock (as built): MARKET, the other side of the position, at most its size, with
 *  no bracket and no strategy (an exit). o: { kind, side, qty, bracket, strategy }; posQty: the position on that pair. */
function pageExitPasses(o, posQty) {
  const x = o || {}, q = isNum(posQty) ? posQty : 0;
  return x.kind === 'market' && !x.bracket && !x.strategy && q !== 0 && (x.side === 'buy') === (q < 0) && isInt(x.qty) && x.qty >= 1 && x.qty <= Math.abs(q);
}
/** Which agent a ChartBridge `status` line is about (or ''): the id at its start ("demo flattened at 15:55 by its rules",
 *  "Agent demo: ...") or "agent <id>" anywhere in it, in any case ("agent demo had an open trade on ...", "SIM-AG1 MNQ is no
 *  longer agent demo's", "SIM-AG1 MNQ: agent demo's 1 closed; ..."; ChartBridge 0.5.0 as built, agent-channel 4d4a81f). */
function statusAgent(text, ids) {
  if (typeof text !== 'string' || !text) return '';
  for (const id of ids || []) {
    if (!validId(id)) continue;
    if (new RegExp('^(agent )?' + id + '\\b', 'i').test(text) || new RegExp('\\bagent ' + id + '\\b', 'i').test(text)) return id;
  }
  return '';
}
/** The kill switch on: a second press within KILL_REPEAT_MS of the first is the same press (a double click) and sends
 *  nothing more (ChartBridge has not answered yet, so the page still shows it off). last: when the last kill-on went. */
const KILL_REPEAT_MS = 1000;
const killOnRepeat = (last, now) => isNum(last) && now - last >= 0 && now - last < KILL_REPEAT_MS;
/** ChartBridge's words for the page's refused order on an agent's pair. */
const lockText = (account, root, id) => account + ' ' + root + ' belongs to agent ' + id + ': use Flatten, or move its stop or target';

/* ======================================================================== the strip and its words */
function fmtUsd(v) {
  if (!isNum(v)) return '';
  const s = Math.abs(v).toFixed(2).replace(/\B(?=(\d{3})+(?!\d))/g, ',');
  return (+Math.abs(v).toFixed(2) === 0 ? '' : v > 0 ? '+' : '-') + '$' + s;
}
/** The position in words: 'Flat', 'Long 2 MNQ @ 24,901.25'. */
function positionText(pos, fmtPrice) {
  const q = pos && isNum(pos.qty) ? pos.qty : 0;
  if (!q) return 'Flat';
  const px = isNum(pos.avgPrice) ? ' @ ' + (typeof fmtPrice === 'function' ? fmtPrice(pos.avgPrice, pos.root) : pos.avgPrice) : '';
  return (q > 0 ? 'Long ' : 'Short ') + Math.abs(q) + (pos.root ? ' ' + pos.root : '') + px;
}
/** The heartbeat's age: '0.4 s ago', '-' when not connected. */
function beatText(a) { return a && a.connected && isNum(a.lastBeatMs) ? (a.lastBeatMs / 1000).toFixed(1) + ' s ago' : '-'; }
/** What the agent is doing, in a few words. */
function statusText(a) {
  if (!a) return 'Not known yet';
  if (a.enabled === false) return 'Off in ChartBridge';
  if (a.killed) return 'Kill switch on: no agent orders';
  if (a.standDown) return 'Stood down: ' + a.standDown;
  if (!a.connected) return 'Not connected: no agent program running';
  if (isNum(a.lastBeatMs) && a.lastBeatMs > 5000) return 'Heartbeat late (' + (a.lastBeatMs / 1000).toFixed(1) + ' s)';
  return 'Watching';
}
/** state for the strip's color: 'on', 'off', 'killed', 'standDown', 'lost' */
function stateOf(a) { return !a || a.enabled === false ? 'off' : a.killed ? 'killed' : a.standDown ? 'standDown' : !a.connected ? 'lost' : 'on'; }
/**
 * The agent strip's model: { name, build, state, connected, beat, mode, account, accountMark, position, pnl, pnlTone,
 * trades, losses, killed, standDown, owns, last }.
 */
function stripModel(a, orders, fmtPrice) {
  const x = a || {}, acc = agentAccount(x), r = parseRules(x.rules) || {};
  const last = x.lastPlan ? planLine(x.lastPlan) : null;
  return {
    name: agentName(x), build: str(x.build), state: stateOf(x), connected: !!x.connected, beat: beatText(x), mode: MODE_NAME[x.mode] || '-',
    account: acc.label, accountMark: acc.mark, position: positionText(x.position, fmtPrice),
    pnl: isNum(x.pnlToday) ? fmtUsd(x.pnlToday) || '$0.00' : '-', pnlTone: isNum(x.pnlToday) ? (x.pnlToday > 0 ? 'pos' : x.pnlToday < 0 ? 'neg' : '') : '',
    trades: (isInt(x.trades) ? x.trades : 0) + (isInt(r.maxTrades) ? ' of ' + r.maxTrades : ''), losses: (isInt(x.losses) ? x.losses : 0) + (isInt(r.maxLosses) ? ' of ' + r.maxLosses : ''),
    killed: !!x.killed, killedWhen: x.killed ? sdWhen(x.killedAt) : '', standDown: str(x.standDown), owns: ownsText(x, orders),   /* 1.31.0 (audit C5): the kill switch is kept through a restart; since when */
    last: last ? 'Last plan ' + (isNum(x.lastPlan.at) ? etClock(x.lastPlan.at) + ' ' : '') + last.title + ': ' + last.result : 'No plan yet today',
  };
}
/**
 * What deserves a corner notice between two `agent` messages of one agent (prev may be null): an entry or exit, a
 * stand-down, the heartbeat lost or back, the kill switch, the owner lock. Returns [{ kind, text, level }].
 */
function noticesFrom(prev, next, fmtPrice) {
  const out = [];
  if (!prev || !next) return out;
  const a = prev, b = next, nm = agentName(b);
  const qa = a.position && isNum(a.position.qty) ? a.position.qty : 0, qb = b.position && isNum(b.position.qty) ? b.position.qty : 0;
  if (!qa && qb) out.push({ kind: 'entry', level: '', text: nm + ': entered ' + positionText(b.position, fmtPrice).toLowerCase() });
  else if (qa && !qb) out.push({ kind: 'exit', level: '', text: nm + ': exited; today ' + (fmtUsd(b.pnlToday) || '$0.00') });
  if (!a.standDown && b.standDown) out.push({ kind: 'standDown', level: 'red', text: nm + ' stood down: ' + b.standDown });
  if (a.connected && !b.connected) out.push({ kind: 'heartbeat', level: 'red', text: nm + ': heartbeat lost. ChartBridge cancelled its unfilled entries; a position keeps its stop and target.' });
  else if (!a.connected && b.connected) out.push({ kind: 'heartbeat', level: '', text: nm + ' is connected' });
  if (!a.killed && b.killed) out.push({ kind: 'kill', level: 'red', text: nm + ': kill switch on, no agent orders until it is released' });
  else if (a.killed && !b.killed) out.push({ kind: 'kill', level: '', text: nm + ': kill switch released' });
  if (a.mode !== b.mode && MODE_NAME[b.mode]) out.push({ kind: 'mode', level: b.mode === 'auto' ? 'amber' : '', text: nm + ' is in ' + MODE_NAME[b.mode] });
  if (a.account !== b.account && b.account) out.push({ kind: 'account', level: b.sim === true ? '' : 'amber', text: nm + ' now trades ' + b.account + ' (' + accountMark(b.sim) + ')' });
  return out;
}

/* ======================================================================== times (New York) */
const ET = (() => { try { return new Intl.DateTimeFormat('en-US', { timeZone: 'America/New_York', hourCycle: 'h23', hour: '2-digit', minute: '2-digit', second: '2-digit' }); } catch (e) { return null; } })();
function etParts(ms) {
  if (!ET) { const d = new Date(ms); return { h: d.getUTCHours(), mi: d.getUTCMinutes(), s: d.getUTCSeconds() }; }
  const o = {};
  for (const p of ET.formatToParts(new Date(ms))) o[p.type] = p.value;
  return { h: +o.hour % 24, mi: +o.minute, s: +o.second };
}
const p2 = n => (n < 10 ? '0' : '') + n;
const etClock = ms => { const t = etParts(ms); return p2(t.h) + ':' + p2(t.mi); };
const etClockSec = ms => { const t = etParts(ms); return p2(t.h) + ':' + p2(t.mi) + ':' + p2(t.s); };

/* ======================================================================== the light (board F, Anthony 2026-10-08) */
/*
 * One slow light circles the borders of the panels where the agent's attention is, in a colour that says what he is doing.
 * Everything here comes from the messages the page already gets (contract section 7: `agent`, `agentPlan`, `agentNote`,
 * `agentProposal`, the agent's own orders and fills, ChartBridge's refusals); nothing is guessed. The page draws it with CSS
 * only and works it out again only when a message arrives (ChartBridge sends `agent` once a second while connected, so a
 * state older than its hold goes back to watching on the next one).
 */
/** The colours of the light: a step of the tracker, or an outcome. */
const LIGHT = Object.freeze({
  screen: '#5df2ff',     // Screen: watching
  eyes: '#8f7bff',       // Eyes: a look
  judgment: '#c81fe0',   // Judgment: a plan (Anthony 2026-10-08: deeper magenta)
  checks: '#ffd23f',     // Checks: his rules being checked
  bridge: '#3dff9a',     // ChartBridge: placing, filled, a go, a trade in profit, a target
  passed: '#ff8a2a',     // he passed, a plan expired or was rejected
  no: '#ff3b5c',         // a hard no (refused), a trade under water
});
/** The tracker's five steps, in order: [key, label, what it does]. */
const STEPS = Object.freeze([['screen', 'Screen', 'bars, delta, levels'], ['eyes', 'Eyes', 'worth a look?'], ['judgment', 'Judgment', 'plan or skip'], ['checks', 'Checks', 'his rules'], ['bridge', 'ChartBridge', 'places it']]);
/** The panels the light may circle. */
const PANELS = Object.freeze(['acct', 'pipe', 'chart', 'prop', 'stream', 'pnl']);
/** How long a state holds with nothing newer (ms): a look, his thinking or a Shadow plan; an outcome (passed, refused, a go, an exit). */
const LIGHT_HOLD = Object.freeze({ look: 120000, outcome: 30000 });
/** A lap of the light: while he decides, and in a trade (Anthony 2026-10-08: 13 s and 9 s). */
const LAP_MS = Object.freeze({ slow: 13000, fast: 9000 });

const refusedResult = r => /^refused/.test(str(r));
/** The tone of one proposal's end: accepted is a go, anything else ended it without a trade. */
const endTone = s => (s === 'accepted' ? 'bridge' : 'passed');
const END_WORDS = { accepted: 'Accepted', rejected: 'Rejected', withdrawn: 'Withdrawn', 'not answered': 'Not answered', expired: 'Expired' };

/** The events that light the tracker, from his notes, plans, the proposals this window saw end and his flat exits (x as
 *  lightState): [{ at, hold, r: [phase, tone, panels, step, said] }], any age (lightState keeps those inside their hold,
 *  stepLines the newest of each step). */
function lightEvents(x) {
  const o = x || {};
  const ev = [];
  for (const n of Array.isArray(o.notes) ? o.notes : []) {
    if (!n || !isNum(n.at)) continue;
    if (n.kind === 'look') ev.push({ at: n.at, hold: LIGHT_HOLD.look, r: ['look', 'eyes', ['pipe', 'stream'], 1, 'A look'] });
    else if (n.kind === 'thinking') ev.push({ at: n.at, hold: LIGHT_HOLD.look, r: ['think', 'judgment', ['pipe', 'stream'], 2, 'Thinking'] });
  }
  const ends = new Map((Array.isArray(o.ends) ? o.ends : []).filter(e => e && typeof e.id === 'string').map(e => [e.id, e]));
  for (const m of Array.isArray(o.plans) ? o.plans : []) {
    if (!m || !isNum(m.at)) continue;
    const res = str(m.result), what = (m.setup ? ': ' + m.setup : '');
    if (m.action === 'skip' || res === 'skipped') ev.push({ at: m.at, hold: LIGHT_HOLD.outcome, r: ['passed', 'passed', ['prop', 'stream'], 2, 'He passed' + what] });
    else if (refusedResult(res)) ev.push({ at: m.at, hold: LIGHT_HOLD.outcome, r: ['refused', 'no', ['acct', 'prop'], 3, 'Refused by ChartBridge: ' + res.replace(/^refused:?\s*/, '')] });
    else if (res === 'shadow') ev.push({ at: m.at, hold: LIGHT_HOLD.look, r: ['plan', 'judgment', ['pipe', 'prop'], 2, 'A plan in Shadow'] });
    else if (res === 'placed') ev.push({ at: m.at, hold: LIGHT_HOLD.outcome, r: ['go', 'bridge', ['prop', 'stream'], 4, 'Placed by ChartBridge'] });
    else if (res === 'proposed' && ends.has(m.id)) {
      const e = ends.get(m.id), at = isNum(e.at) ? e.at : m.at;
      ev.push({ at, hold: LIGHT_HOLD.outcome, r: [e.state === 'accepted' ? 'go' : 'passed', endTone(e.state), ['prop', 'stream'], e.state === 'accepted' ? 4 : 2, 'Plan ' + (END_WORDS[e.state] || e.state).toLowerCase()] });
    }
  }
  for (const e of Array.isArray(o.exits) ? o.exits : []) {
    if (!e || !isNum(e.at)) continue;
    const p = isNum(e.pnl) ? e.pnl : null;
    ev.push({ at: e.at, hold: LIGHT_HOLD.outcome, r: ['exit', p !== null && p < 0 ? 'no' : 'bridge', ['pipe', 'pnl'], 4, 'Out of the trade' + (p !== null ? ': ' + (fmtUsd(p) || '$0.00') : '')] });
  }
  return ev;
}
/**
 * What the agent is doing now, for the light. x:
 *   agent         its `agent` message (mode, enabled, connected, killed, standDown, position)
 *   notes, plans  its `agentNote` and `agentPlan` messages (any order)
 *   open          its open proposals (`agentProposal` state open), each with answered ('accept', 'reject' or ''): this page's
 *                 answer while it waits for ChartBridge
 *   ends          proposals this window saw end: [{ id, state, at }]
 *   workingEntry  ChartBridge works an entry of its own (by "agent:<id>")
 *   exits         its flat exits this window saw: [{ at, pnl }] (pnl: the change in its P&L today, or null)
 *   openPnl       its open P&L in dollars (null: not known)
 *   now           UTC ms
 * Returns { phase, tone, color, panels, fast, lapMs, step, said, at }: phase one of quiet, stopped, trade, placed, check,
 * plan, look, think, passed, refused, go, exit, watch; tone a key of LIGHT; panels the ones lit (PANELS' names); step the
 * tracker's step now (0 to 4, -1 for none); said the line under "What he is doing now"; at the event's time (or null).
 */
function lightState(x) {
  const o = x || {}, a = o.agent || null, now = isNum(o.now) ? o.now : 0;
  const out = (phase, tone, panels, step, said, at) => ({ phase, tone, color: LIGHT[tone], panels, fast: phase === 'trade', lapMs: phase === 'trade' ? LAP_MS.fast : LAP_MS.slow, step, said, at: isNum(at) ? at : null });
  if (!a) return out('quiet', 'screen', [], -1, 'No agent to show', null);
  const q = a.position && isNum(a.position.qty) ? a.position.qty : 0;
  if (q) {                                             // a position: the light goes to the chart and the P&L, its colour the open P&L
    const p = isNum(o.openPnl) ? o.openPnl : null;
    const pos = (q > 0 ? 'long ' : 'short ') + Math.abs(q) + (a.position.root ? ' ' + a.position.root : '');
    /* plain facts only (Anthony 2026-10-08): the light's colour and the P&L figure say how it is going */
    return out('trade', p === null ? 'screen' : p >= 0 ? 'bridge' : 'no', ['chart', 'pnl'], 4, 'In a trade, ' + pos, null);
  }
  if (a.enabled === false) return out('quiet', 'screen', [], -1, 'Off in ChartBridge', null);
  if (a.killed) return out('stopped', 'no', ['acct'], -1, 'Kill switch on: no agent orders', null);
  if (a.standDown) return out('stopped', 'no', ['acct'], -1, 'Stood down: ' + a.standDown, null);
  if (o.workingEntry) return out('placed', 'bridge', ['prop', 'chart'], 4, 'Entry placed, waiting for a fill', null);
  const open = (Array.isArray(o.open) ? o.open : []).filter(p => p && p.state === 'open');
  const accepting = open.find(p => p.answered === 'accept');
  if (accepting) return out('check', 'checks', ['acct', 'prop'], 3, 'Accepted, checking his rules', accepting.at);
  if (open.length) return out('plan', 'judgment', ['pipe', 'prop'], 2, open.length > 1 ? open.length + ' plans are waiting for you' : 'A plan is waiting for you', open[0].at);
  if (!a.connected) return out('quiet', 'screen', [], -1, 'Not connected: no agent program running', null);
  /* the newest event still inside its hold */
  const ev = lightEvents(o);
  const live = ev.filter(e => now - e.at <= e.hold).sort((p, r) => r.at - p.at);
  if (live.length) { const r = live[0].r; return out(r[0], r[1], r[2], r[3], r[4], live[0].at); }
  return out('watch', 'screen', ['pipe'], 0, 'Watching', null);
}

/* ======================================================================== the stream and its decision drawer */
/**
 * The tone (a key of LIGHT) and the tag of one stream row. row: { type: 'note' | 'plan' | 'fill' | 'exit', m, end (a proposal's
 * end this window saw: { state }), waiting (its proposal is open here) }.
 */
function rowTone(row) {
  const r = row || {}, m = r.m || {};
  if (r.type === 'note') return { tone: { look: 'eyes', thinking: 'judgment' }[m.kind] || 'screen', tag: (NOTE_NAME[m.kind] || 'Note').toUpperCase() };
  if (r.type === 'fill') return { tone: 'bridge', tag: 'FILL' };
  if (r.type === 'exit') return { tone: isNum(m.pnl) && m.pnl < 0 ? 'no' : 'bridge', tag: 'EXIT' };
  const res = str(m.result);
  if (m.action === 'skip' || res === 'skipped') return { tone: 'passed', tag: 'PASS' };
  if (refusedResult(res)) return { tone: 'no', tag: 'REFUSED' };
  if (res === 'placed') return { tone: 'bridge', tag: 'PLAN' };
  if (res === 'proposed' && r.end) return { tone: endTone(r.end.state), tag: 'PLAN' };
  return { tone: 'judgment', tag: 'PLAN' };
}
/**
 * His full record of one decision, for the drawer: { tag, tone, time, title, words, facts: [[label, value]], words2 } with only
 * what the channel carries (a field it does not carry is left out, never filled in). o: { fmtPx(price, root), tick(root),
 * pointValue(root), sideWord }. The contract has no "for and against", no notebook rule cited by a plan, and no time or cost
 * of his thinking: none of those is shown.
 */
function decisionRecord(row, o) {
  const r = row || {}, m = r.m || {}, f = o || {};
  const px = (p, root) => (isNum(p) ? (typeof f.fmtPx === 'function' ? f.fmtPx(p, root) : String(p)) : '');
  const tk = root => (typeof f.tick === 'function' && f.tick(root) > 0 ? f.tick(root) : 0.25);
  const t = rowTone(r), facts = [];
  const add = (k, v) => { if (v !== '' && v !== null && v !== undefined) facts.push([k, String(v)]); };
  const time = isNum(m.at) ? etClockSec(m.at) : isNum(m.t) ? etClockSec(m.t) : '';
  if (r.type === 'note') {
    add('Logged', time ? time + ' ET' : '');
    return { tag: t.tag, tone: t.tone, time, title: { look: 'A look', thinking: 'His thinking', lesson: 'A lesson', notebook: 'His notebook', status: 'Status' }[m.kind] || 'A note', words: str(m.text), pre: m.kind === 'notebook', facts };
  }
  if (r.type === 'fill') {
    add('Filled', (m.side === 'buy' ? 'Bought ' : 'Sold ') + m.qty + ' ' + str(m.root) + ' at ' + px(m.p, m.root));
    add('Time', time ? time + ' ET' : '');
    add('Account', str(m.account));
    return { tag: t.tag, tone: t.tone, time, title: (m.side === 'buy' ? 'Bought ' : 'Sold ') + m.qty + ' ' + str(m.root) + ' at ' + px(m.p, m.root), words: '', facts };
  }
  if (r.type === 'exit') {
    const dir = m.dir > 0 ? 'Long' : 'Short';
    add('Trade', dir + ' ' + m.qty + ' ' + str(m.root));
    add('In', px(m.pIn, m.root) + (isNum(m.tIn) ? ' at ' + etClockSec(m.tIn) : ''));
    add('Out', px(m.pOut, m.root) + (isNum(m.tOut) ? ' at ' + etClockSec(m.tOut) : ''));
    add('Result', isNum(m.pnl) ? (fmtUsd(m.pnl) || '$0.00') + ' before fees' : '');
    if (isNum(m.tIn) && isNum(m.tOut) && m.tOut >= m.tIn) add('Held', durationText(Math.round((m.tOut - m.tIn) / 1000)));
    return { tag: t.tag, tone: t.tone, time: isNum(m.tOut) ? etClockSec(m.tOut) : time, title: 'Out of ' + dir.toLowerCase() + ' ' + m.qty + ' ' + str(m.root) + (isNum(m.pnl) ? ', ' + (fmtUsd(m.pnl) || '$0.00') : ''), words: '', facts };
  }
  /* a plan or a skip */
  const line = planLine(m), res = str(m.result), root = str(m.root);
  if (m.action === 'skip' || res === 'skipped') {
    add('Decision', 'skip, no trade');
    add('Setup', str(m.setup));
    return { tag: t.tag, tone: t.tone, time, title: 'He passed' + (m.setup ? ': ' + m.setup : ''), words: str(m.reason), facts };
  }
  const lp = legPrices(m, tk(root));
  const at = m.kind === 'stopLimit' ? 'stop-limit ' + px(m.price, root) + ', limit ' + px(m.limitPrice, root) : isNum(m.price) ? 'limit ' + px(m.price, root) : '';
  add('Entry', at ? (m.side === 'buy' ? 'Buy ' : m.side === 'sell' ? 'Sell ' : '') + (isInt(m.qty) ? m.qty + ' ' : '') + root + ', ' + at : '');
  add('Stop', isInt(m.stopTicks) ? m.stopTicks + ' ticks' + (lp.stop !== null ? ', ' + px(lp.stop, root) : '') : '');
  add('Target', isInt(m.targetTicks) ? m.targetTicks + ' ticks' + (lp.target !== null ? ', ' + px(lp.target, root) : '') : '');
  add('Risk', isNum(m.riskDollars) ? fmtUsd(m.riskDollars).replace(/^\+/, '') + (isInt(m.stopTicks) && isInt(m.targetTicks) && m.stopTicks ? ', reward ' + (m.targetTicks / m.stopTicks).toFixed(2) + ' to 1' : '') : '');
  add('Entry lives', isInt(m.expireSec) ? durationText(m.expireSec) : '');
  add('Setup', str(m.setup));
  add('Confidence', isNum(m.confidence) ? m.confidence.toFixed(2) : '');
  add('His rules', refusedResult(res) ? 'refused by ChartBridge: ' + res.replace(/^refused:?\s*/, '') : res === 'shadow' ? 'passed ChartBridge\'s checks (Shadow: nothing placed)' : res === 'proposed' || res === 'placed' ? 'passed ChartBridge\'s checks' : '');
  if (res === 'proposed' || r.proposal) {
    const p = r.proposal || {};
    add('Proposal', r.waiting ? 'waiting for you' : r.end ? (END_WORDS[r.end.state] || r.end.state) : 'proposed');
    if (isNum(p.seenAt)) add('You saw it', etClockSec(p.seenAt) + ' ET');
    if (isNum(p.answeredAt)) add('You answered', etClockSec(p.answeredAt) + ' ET' + (isNum(p.seenAt) ? ', in ' + ((p.answeredAt - p.seenAt) / 1000).toFixed(1) + ' s' : ''));
    else if (r.end && r.end.react) add('You answered', r.end.react.replace(/^ in /, 'in '));
    if (isNum(p.expiresAt)) add('Open until', etClockSec(p.expiresAt) + ' ET');
  }
  if (res === 'placed') add('ChartBridge', 'placed it (Auto)');
  return { tag: t.tag, tone: t.tone, time, title: line.title || 'A plan', words: str(m.reason), facts };
}

/* ======================================================================== the session trail and the room */
/**
 * His session as a trail from the rules' entryFrom to flatAt (09:45 to 15:55 by default; ChartBridge 0.5.2: in session time, so 18:00
 * to 15:55 runs across midnight), New York time. now and each event
 * in UTC ms; events [{ at, mark, tone, title }]. Returns { from, to, nowPct (0 to 100, null outside the trading day's
 * clock), hours: [{ label, pct }], marks: [{ pct, mark, tone, title }] } (marks outside the session are left out).
 */
function sessionTrail(rules, now, events) {
  const r = parseRules(rules) || {};
  const from = minutes(r.entryFrom) !== null ? r.entryFrom : DEFAULT_RULES.entryFrom, to = minutes(r.flatAt) !== null ? r.flatAt : DEFAULT_RULES.flatAt;
  /* in session time (ChartBridge 0.5.2), so a session from 18:00 runs across midnight to its flat time */
  const a = sessionMin(minutes(from)), b = sessionMin(minutes(to)), span = Math.max(1, b - a);
  const minOf = ms => { const t = etParts(ms); return sessionMin(t.h * 60 + t.mi + t.s / 60); };
  const pct = m => Math.round(Math.min(100, Math.max(0, (m - a) / span * 100)) * 100) / 100;
  const hours = [{ label: from, pct: 0 }], step = Math.max(1, Math.ceil(span / 60 / 8));   // at most about 8 hour marks
  for (let h = Math.floor(a / 60) + 1; h * 60 < b; h++) if (h % step === 0 && h * 60 - a >= 30 && b - h * 60 >= 30) hours.push({ label: p2((h + 18) % 24) + ':00', pct: pct(h * 60) });
  hours.push({ label: to, pct: 100 });
  const marks = [];
  for (const e of Array.isArray(events) ? events : []) {
    if (!e || !isNum(e.at)) continue;
    const m = minOf(e.at);
    if (m < a || m > b) continue;
    marks.push({ pct: pct(m), mark: str(e.mark).slice(0, 1) || '.', tone: LIGHT[e.tone] ? e.tone : 'screen', title: str(e.title) });
  }
  const n = isNum(now) ? minOf(now) : null;
  return { from, to, nowPct: n === null ? null : pct(n), hours, marks };
}
/**
 * His account's room, from the Account page's limit state (AccountsCore.limitState: ChartBridge's roomDrawdown and
 * roomDailyLoss, The Desk's limits): [{ key, label, room, limit, leftPct (0 to 100 or null), why, said }]. Never estimated: a
 * room not reported shows "not reported" (why), with ChartBridge's own words (said) for its tooltip. The channel carries no
 * profit target, so there is no "to target" line.
 */
function roomLines(account, limit) {
  const a = account || {}, s = limit || {};
  const line = (key, label, x, why, said) => {
    const room = x && isNum(x.room) ? x.room : null, lim = x && isNum(x.limit) && x.limit > 0 ? x.limit : null;
    return { key, label, room, limit: lim, leftPct: room !== null && lim ? Math.round(Math.min(100, Math.max(0, room / lim * 100))) : null, why: room === null ? why : '', said: room === null ? said : '' };
  };
  return [
    line('dd', 'Max loss room', s.dd, 'not reported', str(a.roomDrawdownWhy)),
    line('dl', 'Daily limit left', s.dl, 'not reported', str(a.roomDailyLossWhy)),
  ];
}

/* ======================================================================== the heroes-on-duty board (chart 1.28.0) */
/** "+1.40 R", "-0.60 R", "0.00 R"; null: "not reported" (never estimated). */
const rWords = v => (isNum(v) ? (+Math.abs(v).toFixed(2) === 0 ? '' : v > 0 ? '+' : '-') + Math.abs(v).toFixed(2) + ' R' : 'not reported');
/** His position in the board's words: one account's, or a group's summed per root over its seats ("LONG 5 MNQ", "FLAT"). */
function boardPosition(a) {
  const x = a || {}, seats = Array.isArray(x.seats) && x.group ? x.seats : null, by = new Map();
  for (const p of seats ? seats.map(s => s && s.position) : [x.position]) if (p && isNum(p.qty) && p.qty) by.set(p.root || '', (by.get(p.root || '') || 0) + p.qty);
  const parts = [...by].filter(([, q]) => q).map(([r, q]) => (q > 0 ? 'LONG ' : 'SHORT ') + Math.abs(q) + (r ? ' ' + r : ''));
  const sum = [...by.values()].reduce((t, q) => t + q, 0);
  return { text: parts.length ? parts.join(' · ') : 'FLAT', tone: !parts.length ? '' : sum > 0 ? 'pos' : sum < 0 ? 'neg' : '' };
}
/**
 * The room bar for the accounts he trades (ChartBridge's own numbers from the `accounts` message, as accountState's): the
 * tightest daily room among them and its limit (the group's daily loss limit, or the account's own My daily), and the tightest
 * room to the floor, with whose. { pct (daily room over its limit, 0 to 100, or null), daily, limit, floor, of, text, why }.
 */
function boardRoom(names, accountsMsg, group) {
  const accs = new Map((accountsMsg && Array.isArray(accountsMsg.list) ? accountsMsg.list : []).filter(x => x && typeof x.name === 'string').map(x => [x.name, x]));
  const list = (names || []).map(n => accs.get(n)).filter(Boolean);
  const least = k => list.filter(x => isNum(x[k])).reduce((m, x) => (m === null || x[k] < m[k] ? x : m), null);
  const ld = least('roomDaily'), lf = least('roomFloor');
  const limit = ld ? (group && isNum(group.dailyLoss) && group.dailyLoss > 0 ? group.dailyLoss : isNum(ld.myDailyLoss) && ld.myDailyLoss > 0 ? ld.myDailyLoss : null) : null;
  const usd = v => fmtUsd(v).replace(/^\+/, '') || '$0.00';
  const multi = names && names.length > 1;
  const bits = [];
  if (ld) bits.push('daily room ' + usd(ld.roomDaily) + (limit ? ' of ' + usd(limit) : '') + (multi ? ' (' + ld.name + ')' : ''));
  if (lf) bits.push('floor ' + usd(lf.roomFloor) + ' away' + (multi ? ' (' + lf.name + ')' : ''));
  /* fix round 1: why a number is not reported comes from the tightest seat (by the number that is known), else from a seat that
     says why, never just the first */
  const whyOf = (x, k) => (x && x.why && typeof x.why[k] === 'string' ? x.why[k] : '');
  const ws = ld || lf || list.find(x => whyOf(x, 'roomDaily') || whyOf(x, 'roomFloor')) || null;
  if (!ld && lf && whyOf(ws, 'roomDaily')) bits.unshift('daily room not reported (' + whyOf(ws, 'roomDaily') + ')');
  const why = !list.length || !ws ? 'not reported' : whyOf(ws, 'roomDaily') || whyOf(ws, 'roomFloor') || 'not reported';
  return { pct: ld && limit ? Math.round(Math.max(0, Math.min(100, ld.roomDaily / limit * 100))) : null, daily: ld ? ld.roomDaily : null, limit, floor: lf ? lf.roomFloor : null,
    of: ld ? ld.name : lf ? lf.name : '', text: bits.length ? bits.join(', ') : 'room ' + (why === 'not reported' ? 'not reported' : 'not reported: ' + why), why: bits.length ? '' : why, whyOf: ws ? ws.name : '' };
}
/* chart 1.29.0 (SPEC CE-2): when a stand-down was raised, in New York time ("Oct 16, 10:42 ET"); '' when not known */
function sdWhen(at) {
  if (!isNum(at)) return '';
  try { return new Intl.DateTimeFormat('en-US', { timeZone: 'America/New_York', month: 'short', day: 'numeric', hour: '2-digit', minute: '2-digit', hourCycle: 'h23' }).format(new Date(at)) + ' ET'; }
  catch (e) { return new Date(at).toISOString().slice(0, 16).replace('T', ' ') + ' UTC'; }
}
/* one stand-down for the board: { build, group, name (the group's), kind, why, at, when } */
function sdRow(s, build, groups) {
  const g = (groups || []).find(y => y && y.id === s.group);
  return { build: str(build), group: str(s.group), name: g && typeof g.name === 'string' && g.name ? g.name : typeof s.name === 'string' && s.name ? s.name : str(s.group), kind: str(s.kind), why: str(s.why), at: isNum(s.at) ? s.at : null, when: sdWhen(s.at) };
}
/**
 * The board (SPEC CE-1 piece 2): { heroes, noHero }. o: { agents (every `agent` message), groups (the `groups` message),
 * accounts (the `accounts` message), status and reach (the PC helper's GET /status), rOf (a => his R today, or null), AH
 * (AgentHelper: tierChip, tierFit, tierOf) }. A hero row per agent slot that is on (the helper says so, or he is connected) or
 * has an account or a group: { agent, name, build, chip, fit, kind ('group', 'account', 'none'), group, accounts, where, sub,
 * mode, position, posTone, r, rText, room, killed, standDown, connected, on, off (seated but Off: the warning), startBuild,
 * noHeroOn (a group whose only hero is Off) }. A NO HERO row per group no agent trades:
 * { id, name, members, accountType, hero (the default hero's build), heroName }.
 * Chart 1.29.0 (ChartBridge 0.6.2, SPEC CE-2): o.standDowns is the `agentStandDowns` message. A hero row adds league (a league
 * seat), proving ("PROVING n of 100", AH.proving from his build row's liveN) and standDowns (each of his build's stand-downs,
 * from his `agent` message's standDowns: { build, group, name, kind, why, at, when }). The result adds standDowns (those no hero
 * row shows: a hero not connected or not seated) and sdError (agent-standdowns.txt cannot be read: every agent entry is refused).
 */
function boardRows(o) {
  const x = o || {}, AH = x.AH || null, st = x.status || null, reach = x.reach || '';
  const agents = (Array.isArray(x.agents) ? x.agents : []).filter(a => a && validId(a.agent)).sort((a, b) => (a.agent < b.agent ? -1 : a.agent > b.agent ? 1 : 0));
  const groups = x.groups && Array.isArray(x.groups.list) ? x.groups.list.filter(g => g && validGroupId(g.id)) : [];
  const builds = st && Array.isArray(st.builds) ? st.builds : [];
  const buildRow = b => builds.find(r => r && r.build === b) || null;
  const heroes = [];
  for (const a of agents) {
    const h = st && st.agents ? st.agents[a.agent] || null : null, acc = agentAccount(a), on = !!(h && h.on) || !!a.connected;
    if (!on && acc.none) continue;
    const g = acc.group ? groups.find(y => y.id === acc.group.id) || null : null;
    const build = (h && (h.runningBuild || h.build)) || str(a.build).split(' ')[0] || '';
    const row = build ? buildRow(build) : null, type = g ? g.accountType || '' : '';
    const chip = AH ? AH.tierChip(row, reach) : { text: 'tier unknown', tone: 'unknown', title: '' };
    const fit = AH && acc.group ? AH.tierFit(AH.tierOf(row), type) : { warn: '', note: '' };
    const accounts = acc.group ? acc.seats : acc.none ? [] : [acc.name];
    const pos = boardPosition(a), r = typeof x.rOf === 'function' ? x.rOf(a) : null;
    const league = acc.league === true && !acc.group;
    const proving = league ? (AH && typeof AH.proving === 'function' ? AH.proving(row) : { n: null, text: 'PROVING (live trades not reported)', title: '' }) : null;
    const sds = (Array.isArray(a.standDowns) ? a.standDowns : []).filter(s => s && validGroupId(s.group)).map(s => sdRow(s, a.build, groups));
    heroes.push({ agent: a.agent, name: (h && h.hero) || agentName(a), build, chip, fit, kind: acc.group ? 'group' : acc.none ? 'none' : 'account',
      group: acc.group ? { id: acc.group.id, name: acc.group.name, accountType: type || null } : null, accounts,
      where: acc.group ? acc.group.name : acc.none ? NONE_LABEL : acc.name,
      sub: acc.group ? (accounts.length ? 'leads ' + accounts.length + (accounts.length === 1 ? ' account: ' : ' accounts: ') + accounts.join(', ') : 'no accounts') + (g ? ' · ' + (type === 'eval' ? 'Evals' : type === 'funded' ? 'Funded' : 'type not set') : '')
        : acc.none ? 'nothing trades' : (acc.mark || 'one account') + (acc.league ? ' · league seat (Sim only)' : ' · one account'),
      mode: MODES.includes(a.mode) ? a.mode : '', modeName: MODE_NAME[a.mode] || '-', position: pos.text, posTone: pos.tone, r: isNum(r) ? r : null, rText: rWords(isNum(r) ? r : null),
      room: acc.none ? { pct: null, text: 'None: nothing trades', why: '' } : boardRoom(accounts, x.accounts, g), killed: !!a.killed, killedWhen: a.killed ? sdWhen(a.killedAt) : '', standDown: str(a.standDown), connected: !!a.connected, on,
      /* fix round 1: seated (a group or an account) but Off: not started, nothing trades; Start in Shadow with this build (his
         last, else the group's default hero); on a group the group still has no hero on duty */
      off: !on && !acc.none ? 'Off: not started (nothing trades)' : '',
      /* fix round 2: on a group, its default hero when the helper offers that build, else his last build */
      startBuild: !on && !acc.none ? (g && typeof g.hero === 'string' && buildRow(g.hero) ? g.hero : build) : '', noHeroOn: !on && !!acc.group,
      league, proving, standDowns: sds });
  }
  const taken = new Set(agents.filter(a => a.group && validGroupId(a.group.id)).map(a => a.group.id));
  const noHero = groups.filter(g => !taken.has(g.id)).map(g => {
    const hr = g.hero ? buildRow(g.hero) : null;
    return { id: g.id, name: typeof g.name === 'string' && g.name ? g.name : g.id, members: Array.isArray(g.members) ? g.members.filter(m => typeof m === 'string') : [],
      accountType: g.accountType || null, hero: typeof g.hero === 'string' ? g.hero : null, heroName: hr && hr.hero ? String(hr.hero) : '' };
  });
  const sdMsg = x.standDowns && typeof x.standDowns === 'object' ? x.standDowns : null;
  const shown = new Set([].concat(...heroes.map(h => h.standDowns.map(s => s.build + '\t' + s.group))));
  const standDowns = (sdMsg && Array.isArray(sdMsg.list) ? sdMsg.list : []).filter(s => s && typeof s.build === 'string' && s.build && validGroupId(s.group) && !shown.has(s.build + '\t' + s.group)).map(s => sdRow(s, s.build, groups));
  return { heroes, noHero, standDowns, sdError: sdMsg ? str(sdMsg.error) : '' };
}
/** Chart 1.29.0: Anthony's Clear stand-down (one click on the board): { type: 'agentStandDownClear', build, group }. ChartBridge
 *  checks it and logs it "cleared on the page"; the agent can never clear one. */
function standDownClearMsg(build, group) {
  if (typeof build !== 'string' || !build || build.length > 40 || !validGroupId(group)) return null;
  return { type: 'agentStandDownClear', build, group };
}

/* ======================================================================== Layout 5 (DECISION 2026-10-14a): the grid, R, heat */
/**
 * The grid's five steps (Layout 5): each step's words and when, today's tracker words only (the light's own events, x as
 * lightState): the newest event that lights that step, whatever its hold, and the state now on its own step ("A plan is
 * waiting for you", "In a trade, long 1 MNQ", "Watching" on Screen while nothing newer is). A step with nothing yet has words
 * '' (no invented words) and no time; no scores. Returns [{ words, at }] in STEPS' order (at: UTC ms or null).
 */
function stepLines(x) {
  const o = x || {}, out = STEPS.map(() => ({ words: '', at: null }));
  if (!o.agent) return out;
  for (const e of lightEvents(o)) {
    const k = e.r[3];
    if (k >= 0 && k < out.length && (!out[k].words || e.at > out[k].at)) out[k] = { words: e.r[4], at: e.at };
  }
  const L = lightState(o);
  if (L.step >= 0 && L.said) out[L.step] = { words: L.said, at: L.at };
  return out;
}
/** How long ago, short: "8s", "4m", "2h" (null or a time ahead: ''). */
function ageText(at, now) {
  if (!isNum(at) || !isNum(now) || now < at - 1000) return '';
  const s = Math.max(0, Math.round((now - at) / 1000));
  return s < 60 ? s + 's' : s < 3600 ? Math.floor(s / 60) + 'm' : Math.floor(s / 3600) + 'h';
}
const sameNum = (a, b) => isNum(a) && isNum(b) && Math.abs(a - b) < 1e-7;
/**
 * The risk in dollars of the plan an agent's entry order came from (Layout 5: R only from each plan's own riskDollars, the
 * lead's ruling). ChartBridge 0.5.7 and newer say which plan it is: the order's `planId` (DECISION 2026-10-14d, phase 2), and
 * that plan's riskDollars is taken (his plans of that id placed or proposed, never a skip or a refusal: a refused plan may
 * repeat an id; null when they differ). With no planId (an older ChartBridge), or none of his plans of that id here, the plan
 * is found by what both carry: the agent's plans placed or proposed (never a skip or a refusal) with the entry's root, side, kind, size and price (its limit price too for a
 * stop-limit, when the order carries one), its stop ticks and its target ticks (the entry's `planned`, which ChartBridge puts on
 * every working entry it placed). Their riskDollars when every such plan says the same one; null when none matches, they
 * differ, or the entry does not say its stop ticks (a lookalike plan with another stop must never lend its risk; review of
 * 84893d0: an order's `name` is the instrument, so it carries no ticks). order: an `order` message (role entry); plans: his
 * `agentPlan` messages.
 */
function entryRisk(order, plans) {
  const o = order || {};
  if (o.role !== 'entry' || !isInt(o.qty) || !(o.qty > 0)) return null;
  const mine = (Array.isArray(plans) ? plans : []).filter(p => p && p.action !== 'skip' && (p.result === 'placed' || p.result === 'proposed') && isNum(p.riskDollars));
  if (typeof o.planId === 'string' && o.planId) {
    const byId = mine.filter(p => p.id === o.planId);
    if (byId.length) return byId.some(p => p.riskDollars !== byId[0].riskDollars) ? null : byId[0].riskDollars;
  }
  const pl = plainObj(o.planned) ? o.planned : {};
  if (!isInt(pl.stopTicks) || !(pl.stopTicks > 0)) return null;
  const st = pl.stopTicks, tt = isInt(pl.targetTicks) ? pl.targetTicks : null;
  const c = mine.filter(p => p.root === o.root && p.side === o.side && p.kind === o.kind && p.qty === o.qty && sameNum(p.price, o.price) &&
    (o.kind !== 'stopLimit' || !isNum(o.limitPrice) || sameNum(p.limitPrice, o.limitPrice)) && p.stopTicks === st && (tt === null || p.targetTicks === tt));
  if (!c.length || c.some(p => p.riskDollars !== c[0].riskDollars)) return null;
  return c[0].riskDollars;
}
/**
 * His trades today in R (Layout 5): fills [{ id, root, side, qty, p, u, key }] (his own, as the page claimed them; u UTC ms,
 * key the risk key of the page order the ledger claimed the fill for: account, page order id and when the page first saw it;
 * '' or null for any order but his entry), risks: Map or object key -> { risk, qty } (an entry's plan riskDollars and the
 * entry's size), pointValue(root). Per root in time order, as BotCore.trips: a trade opens with a fill from flat and ends
 * flat. Its result before fees from its own fills (the cash out and in, times the point value); its risk the sum over its entry
 * orders of risk x the contracts this trade took from that order / its size; its R the result over the risk, null when the
 * risk of any of its entry orders is not known (or the point value). Returns { trades: [{ root, dir, at, pnl, risk, r }]
 * (closed, oldest first), open: [{ root, dir, qty, risk }] (risk null when not known), total (the sum of R; null when any
 * trade's R is not known; 0 with no trade), curve: [the sum of R after each trade] (empty when total is null) }.
 */
function tradesR(fills, risks, pointValue) {
  const get = id => (risks instanceof Map ? risks.get(id) : risks ? risks[id] : null) || null;
  const pv = r => { const v = typeof pointValue === 'function' ? pointValue(r) : 0; return isNum(v) && v > 0 ? v : 0; };
  const riskOf = ent => {
    let risk = 0;
    for (const [id, q] of ent) { const x = id ? get(id) : null; if (!x || !isNum(x.risk) || !(x.qty > 0)) return null; risk += x.risk * q / x.qty; }
    return ent.size ? Math.round(risk * 100) / 100 : null;
  };
  const list = (Array.isArray(fills) ? fills : []).filter(f => f && (f.side === 'buy' || f.side === 'sell') && f.qty > 0 && isNum(f.p) && isNum(f.u));
  const trades = [], open = [];
  for (const root of [...new Set(list.map(f => f.root))]) {
    let pos = 0, cash = 0, ent = new Map();
    for (const f of list.filter(x => x.root === root).sort((a, b) => a.u - b.u)) {
      let q = f.side === 'buy' ? f.qty : -f.qty;
      if (pos && Math.sign(q) !== Math.sign(pos)) {
        const closing = Math.min(Math.abs(q), Math.abs(pos)), d = Math.sign(q) * closing;
        cash -= d * f.p; pos += d; q -= d;
        if (!pos) {
          const v = pv(root), risk = riskOf(ent), pnl = v ? Math.round(cash * v * 100) / 100 : null;
          trades.push({ root, dir: -Math.sign(d), at: f.u, pnl, risk, r: pnl !== null && risk !== null && risk > 0 ? pnl / risk : null });
          cash = 0; ent = new Map();
        }
      }
      if (q) { cash -= q * f.p; pos += q; const k = typeof f.key === 'string' ? f.key : ''; ent.set(k, (ent.get(k) || 0) + Math.abs(q)); }
    }
    if (pos) open.push({ root, dir: Math.sign(pos), qty: Math.abs(pos), risk: riskOf(ent) });
  }
  trades.sort((a, b) => a.at - b.at);
  const known = trades.every(t => t.r !== null), curve = [];
  let sum = 0;
  if (known) for (const t of trades) { sum += t.r; curve.push(sum); }
  return { trades, open, total: known ? sum : null, curve };
}
/**
 * His heat now (Layout 5): the dollars his open position loses at his own working stops (by "agent:<id>", role stop, on its
 * root): from the position's average price to each stop's price for that stop's open size, times the point value; a stop past
 * the entry (a gain locked) counts 0. Flat: 0. Stops that do not cover the whole position, a price not known or no point value:
 * null (not reported, never estimated). agent: his `agent` message; orders: the page's working orders.
 */
function heatNow(agent, orders, pointValue) {
  const a = agent || {}, pos = a.position;
  if (!pos || !isNum(pos.qty) || !pos.qty) return 0;
  const v = typeof pointValue === 'function' ? pointValue(pos.root) : 0;
  if (!(isNum(v) && v > 0) || !isNum(pos.avgPrice)) return null;
  const openQty = o => (isNum(o.qty) ? o.qty : 0) - (isNum(o.filled) ? o.filled : 0);
  const stops = [...(orders || [])].filter(o => o && o.role === 'stop' && o.root === pos.root && WORKING.includes(o.state) && isAgentMark(o, a) && isNum(o.price) && openQty(o) > 0);
  let left = Math.abs(pos.qty), loss = 0;
  for (const o of stops) {
    if (!left) break;
    const q = Math.min(left, openQty(o));
    left -= q;
    loss += Math.max(0, pos.qty > 0 ? pos.avgPrice - o.price : o.price - pos.avgPrice) * q * v;
  }
  return left ? null : Math.round(loss * 100) / 100;
}

/* ======================================================================== the motion switch */
const MOTION_KEY = 'live-agent-motion-v1';
/** The tab's Motion switch as kept in this browser: 'full' (the default) or 'off'. storage may be null or throw. */
function motionPref(storage) { try { return storage && storage.getItem(MOTION_KEY) === 'off' ? 'off' : 'full'; } catch (e) { return 'full'; } }
function setMotionPref(storage, v) { try { if (storage) storage.setItem(MOTION_KEY, v === 'off' ? 'off' : 'full'); } catch (e) { /* blocked: kept for this page only */ } return v === 'off' ? 'off' : 'full'; }

/* ======================================================================== copilot keys: one handler for the bot and every agent */
/* After a key answer the keys rest this long; a proposal must have been on screen this long before a key may answer it
   (the review of 19e9ef0, B1: a double press must never answer a second, different proposal). */
const KEY_LOCK_MS = 1000, KEY_MIN_SHOWN_MS = 1000;
const KEY_SAY = {
  many: 'More than one proposal is open: click the one you mean',
  locked: 'Key ignored: one copilot answer a second',
  fresh: 'That proposal has just appeared: press again in a moment, or click it',
  late: 'Under 5 s left: the key does not answer it; click it if you mean to',
  arming: 'The bot\'s proposal has just come into the corner: press again in a moment',
};
/**
 * The workspace's hotkeys fire one cancelable `chart-copilot-key` event (detail.answer 'accept' or 'reject'). The Bot tab
 * and the Agent tab each give the router their open proposals (an answered one waiting for ChartBridge included: it stays
 * the key's target, so a second press can only find it again). Which one a key answers (lead's default, the review's S1):
 *   - The Agent tab open: only the shown agent's proposals, the oldest of those not in its last 5 s. The bot's and the other
 *     agents' are not shown on the tab (only counted, under the proposal), so no key answers them there; with no agent shown
 *     (the tab's "no agents" card) no key answers anything.
 *   - Elsewhere, no agent proposal open: the bot's oldest, exactly as 1.16.0 (no other rule touches it).
 *   - Elsewhere, an agent proposal open: exactly one proposal open (the bot's and every agent's) is answered; more than one,
 *     none is, and the page says "More than one proposal is open: click the one you mean".
 *     (The Agent tab gives the router its proposals only while it is shown, the only place an agent's proposal is a card:
 *     the re-review of c47a8a1. So on the page, elsewhere is the bot's alone, as 1.16.0.)
 *   And for every key answer but the bot's own 1.16.0 path: the keys rest 1 s after an answer, a proposal must have been on
 *   screen 1 s, and one in its last 5 s (or with no expiry) is never answered by a key.
 * Sources: add(name, { kind ('bot' or 'agents'; 'bot' for the name 'bot'), open: () => [{ id, agent, shownAt, answered,
 * expiresAt, name, ready (the bot's: false while its card is arming or not whole in the window), answer: ans => bool }], focus: () => the agent shown in the Agent tab, true while the tab is open with no agent shown, or '' })
 * -> remove().
 * decide(ans) is { act: 'answer', entry } or { act: 'say', text } or { act: 'none' } (nothing open: the event is left alone,
 * so the workspace says "no copilot proposal to answer here"); handle(ans) acts on it and returns it.
 */
function createCopilotRouter(clock) {
  const now = typeof clock === 'function' ? clock : () => Date.now();
  const sources = [];
  let lockUntil = 0;
  function add(name, src) { const s = { name: String(name), kind: (src && src.kind) || (name === 'bot' ? 'bot' : 'agents'), src }; sources.push(s); return () => { const i = sources.indexOf(s); if (i >= 0) sources.splice(i, 1); }; }
  const late = (x, t) => !isNum(x.expiresAt) || x.expiresAt - t < LATE_MS;
  function decide(ans) {
    if (ans !== 'accept' && ans !== 'reject') return { act: 'none' };
    const t = now(), bot = [], agents = [];
    let focus = '';
    for (const s of sources) {
      let list = [];
      try { list = s.src && typeof s.src.open === 'function' ? s.src.open() || [] : []; } catch (e) { list = []; }
      for (const x of list) if (x && isNum(x.shownAt) && typeof x.answer === 'function') (s.kind === 'bot' ? bot : agents).push(Object.assign({ source: s.name, kind: s.kind }, x));
      if (s.kind !== 'bot' && s.src && typeof s.src.focus === 'function') focus = s.src.focus() || focus;   // an agent's id, or true
    }
    const byAge = (a, b) => a.shownAt - b.shownAt;
    bot.sort(byAge); agents.sort(byAge);
    const gate = x => {
      if (t < lockUntil) return { act: 'say', text: KEY_SAY.locked };
      if (t - x.shownAt < KEY_MIN_SHOWN_MS) return { act: 'say', text: KEY_SAY.fresh };
      if (x.kind !== 'bot' && late(x, t)) return { act: 'say', text: KEY_SAY.late };
      return { act: 'answer', entry: x };
    };
    if (focus) {                                       // the Agent tab is open: its agent's proposals only (none with no agent shown)
      const mine = focus === true ? [] : agents.filter(x => x.agent === focus);
      if (!mine.length) return bot.length || agents.length ? { act: 'say', text: 'With the Agent tab open the keys answer only ' + (focus === true ? 'the shown agent' : focus) + '\'s proposals: open the Bot tab or that agent for the others' } : { act: 'none' };
      return gate(mine.find(x => !late(x, t)) || mine[0]);
    }
    if (!agents.length) {                              // the bot alone: 1.16.0 (its oldest, the card it shows), once ready
      if (!bot.length) return { act: 'none' };
      return bot[0].ready === false ? { act: 'say', text: KEY_SAY.arming } : { act: 'answer', entry: bot[0] };
    }
    if (bot.length + agents.length > 1) return { act: 'say', text: KEY_SAY.many };
    return gate(agents[0]);
  }
  function handle(ans) {
    const d = decide(ans);
    if (d.act === 'answer') { lockUntil = now() + KEY_LOCK_MS; d.entry.answer(ans); }
    return d;
  }
  return { add, decide, handle, size: () => sources.length, locked: () => now() < lockUntil };
}
/** The one router of a document, with its one `chart-copilot-key` listener (made on first use). What it says (more than one
 *  open, too soon) goes back on the event (detail.said) for the workspace to show. */
function copilotRouter(doc) {
  if (!doc) return null;
  if (doc.__copilotRouter) return doc.__copilotRouter;
  const r = createCopilotRouter();
  doc.addEventListener('chart-copilot-key', e => {
    const d = r.handle(e && e.detail ? e.detail.answer : '');
    if (d.act === 'none') return;                      // nothing open: the workspace says so
    e.preventDefault();
    if (d.act === 'say' && e.detail) e.detail.said = d.text;
  });
  doc.__copilotRouter = r;
  return r;
}

/* ======================================================================== Praetorian (chart 1.51.0)
 * Anthony 2026-11-11: the Agent tab and the Bot tab as one tab, Praetorian, "focused on the personal (not prop business)
 * accounts"; "They already have all the rules and safety's built in". The two desks are mounted as they are; this is the one
 * thing neither had: a gate on the connection they are handed (live/workspace.js praetorianLink), so that from Praetorian
 * nothing reaches a prop account. It hears ChartBridge's own `accounts`, `agent` and `bot` messages, and `hello` (the version)
 * and `groups` (a group trader's home; laneRule, whether ChartBridge has read The Desk's account types: prAutoWhy), and answers,
 * for each message a desk would post, '' (it may go) or why not. It passes:
 *   - a kill switch turned ON (agentKill or botKill with on: true): it only stops a trader, so it is never held back; and a
 *     trader's or the bot's Shadow (agentMode or botMode to exactly 'shadow'), a stop too (the review of 102, F2; 03:30);
 *   - the two acknowledgements (agentSeen, botSeen): they change nothing;
 *   - every other agent or bot message only when the trader (or the bot) is on your personal account, a Sim account or None,
 *     and an account change only to one of those (a league seat is a Sim account, and ChartBridge checks Sim again).
 * Everything else is refused by name: a group (groups are on Legion), a prop account, a live account the page cannot
 * tell, a trader ChartBridge has not described yet, and every message type not named above. Sim is offered because it can
 * never reach a prop account and the Agent and Bot tabs are where a trader is tried on Sim (to confirm).
 * Auto on a Sim account (Anthony 2026-11-19): an account The Desk's ledger types eval or funded needs ChartBridge GOLIVE_MIN
 * (0.6.25) or later for Auto, whatever NinjaTrader calls it (it may list it as Sim); a true Sim account (the ledger types it
 * neither) keeps Auto on any version. prAutoWhy below; the stops, Shadow and Copilot never wait for it.
 * Personal is ChartBridge's own flag (0.6.16: personal: true on the one account picked on the Accounts tab, with
 * personalNamed), read by FleetCore.kindOf, the reader Legion uses. With no pick, before the first accounts message, or with no
 * FleetCore on the page, no account is personal and only a kill switch ON gets through (the careful side). It lives here, in
 * a file every PC already installs, and reads FleetCore when asked (fleet.js loads after this file).
 */
const fleetCore = () => {
  if (typeof module === 'object' && module.exports && typeof require === 'function') { try { return require('./fleet.js'); } catch (e) { return null; } }
  return (typeof self !== 'undefined' && self.FleetCore) || null;
};
const PR_AGENT_TYPES = new Set(['agentMode', 'agentKill', 'agentRules', 'agentAnswer', 'agentAccount', 'agentSeen']);
const PR_BOT_TYPES = new Set(['botMode', 'botKill', 'botRails', 'botAnswer', 'botAccount', 'botSeen']);
const PR_ACKS = new Set(['agentSeen', 'botSeen']);
/* plan step 3.2: "Flatten and turn him off" as one ChartBridge command (agentFlattenOff: Shadow, his saved Auto removed, his unfilled
   entries cancelled, his own flatten, Copilot and Auto refused until his program ends). The ChartBridge that knows it is 0.6.25 (chart 1.58.0's
   release); ChartBridge is installed by hand after the page, so until a PC runs 0.6.25 the desks use the page's own three steps as
   before. It is a stop like Shadow: both gates pass it for any trader ChartBridge has described, with exactly the
   keys type, cid and agent. */
const FLATOFF_MIN = '0.6.25';
/* round 4: Auto on a prop account (Legion's desks and Armed) and Go live need the ChartBridge that carries the firm and GO-size
   guards (0.6.25), so a PC rolled back to an older ChartBridge can never run a trader past them. The same strict version rule as
   every gate; held equal to FleetCore.GOLIVE_MIN and LegionCore.GOLIVE_MIN by test/nt8-agents.test.js */
const GOLIVE_MIN = '0.6.25';
const goLiveWhy = version => (atLeast(version, GOLIVE_MIN) ? '' : 'Auto on a prop account needs ChartBridge ' + GOLIVE_MIN + ' or later (its firm and GO-size guards); this one is ' + (typeof version === 'string' && version ? version.slice(0, 40) : 'not known'));
const flatOffOk = (m, s) => Object.keys(m).every(k => k === 'type' || k === 'cid' || k === 'agent') && s.agents instanceof Map && typeof m.agent === 'string' && s.agents.has(m.agent);
const PR_WHERE = 'it is set up from Legion\'s trader desk; from here you can only stop it';   // the review of 102 (F5): the words say the truth until Legion's trader desk is in

/**
 * Every account one trader (its `agent` message) is on, for both gates (the review of 103, b F2): its `account` (a non-empty
 * string) and the account of EVERY seat it has, a group's or a leftover one (ChartBridge keeps a seat that still holds its trade
 * when the trader goes to None). Null when the page cannot read the shape: an `account` that is neither null nor a non-empty
 * string, a `group` that is neither null nor a plain object, `seats` that are not a list, or a seat without a string account.
 * Not known is refused (only the stops go). FleetCore.traderAccounts and accountsReadable (Legion's strip and lanes,
 * live/fleet.js) read the same rule; test/fleet.test.js ("answers 27, 104-E") feeds both the same shapes.
 */
function gateAccounts(agentMsg) {
  if (!plainObj(agentMsg)) return null;
  const a = agentMsg, out = [];
  if (!('account' in a)) return null;   // the review of 102 and 103, round 2 (F2): only null is None; a missing key is not known
  if (a.account !== null) { if (typeof a.account !== 'string' || !a.account) return null; out.push(a.account); }
  if (a.group !== undefined && a.group !== null && !plainObj(a.group)) return null;
  if (a.seats !== undefined && a.seats !== null) {
    if (!Array.isArray(a.seats)) return null;
    for (const x of a.seats) { if (!plainObj(x) || typeof x.account !== 'string' || !x.account) return null; if (!out.includes(x.account)) out.push(x.account); }
  }
  return out;
}
const GATE_SHAPE = 'the page cannot tell its accounts (ChartBridge sent a shape the page does not know)';
/**
 * A trader on None that still has a seat (answers B4-3, item 3): ChartBridge keeps a seat that still holds its trade when the
 * trader goes to None. That is not a personal (or prop) trader: on both desks only the stops go (kill switch, Shadow, and
 * the flatten of that seat) until ChartBridge drops the seat. '' when it is not that case; else the words.
 */
function leftoverWhy(agentMsg, accountsMsg) {
  if (!plainObj(agentMsg) || agentMsg.account !== null || plainObj(agentMsg.group) || !Array.isArray(agentMsg.seats) || !agentMsg.seats.length) return '';
  const names = gateAccounts(agentMsg) || [];
  const FC = fleetCore(), rows = plainObj(accountsMsg) && Array.isArray(accountsMsg.list) ? accountsMsg.list : [];
  const kinds = names.map(n => { const row = rows.find(r => plainObj(r) && r.name === n); return row && FC && typeof FC.kindOf === 'function' ? FC.kindOf(row) : ''; });
  const named = plainObj(accountsMsg) && accountsMsg.personalNamed === true;
  const one = new Set(kinds).size === 1 ? kinds[0] : 'mixed';
  const where = one === 'sim' ? 'a Sim account' : !named || one === '' ? 'an account the page cannot tell' : one === 'personal' ? 'your personal account' : one === 'prop' ? 'a prop account' : 'more than one kind of account';
  return 'a leftover position on ' + where + ': stop and flatten it first';
}

/**
 * A trader with no home (the coordinator's decision, answers B4-2 item 5): its accounts fit neither desk (a group that holds
 * your personal account or is Sim only, a group or account that mixes kinds, an account the page cannot tell). Both desks
 * say so in the same words; either may send it the stops, and move it to None while ChartBridge says it is flat. '' when it
 * has a home, or when the page cannot tell yet (no accounts message, no personal pick, a group not heard, an odd shape).
 */
const NO_HOME_TAIL = '; stop it, then fix its account or group';
function noHomeWhy(agentMsg, accountsMsg, groupsMsg) {
  const FC = fleetCore();
  if (!FC || typeof FC.kindOf !== 'function' || typeof FC.seatsKind !== 'function') return '';
  if (!plainObj(agentMsg) || !plainObj(accountsMsg) || accountsMsg.personalNamed !== true || agentMsg.league === true) return '';
  const accts = gateAccounts(agentMsg);
  if (!accts || leftoverWhy(agentMsg, accountsMsg)) return '';   // a leftover position is its own case (answers B4-3, item 3)
  const isGroup = plainObj(agentMsg.group);
  let names = accts.slice();
  if (isGroup) {
    if (!plainObj(groupsMsg)) return '';
    const g = (Array.isArray(groupsMsg.list) ? groupsMsg.list : []).find(x => plainObj(x) && x.id === agentMsg.group.id) || null;
    if (!g) return '';
    for (const m of Array.isArray(g.members) ? g.members : []) if (typeof m === 'string' && m && !names.includes(m)) names.push(m);
  }
  if (!names.length) return '';
  const rows = Array.isArray(accountsMsg.list) ? accountsMsg.list : [];
  const kinds = names.map(n => { const row = rows.find(r => plainObj(r) && r.name === n); return row ? FC.kindOf(row) : 'unlisted'; });
  const k = FC.seatsKind(kinds);
  if (isGroup ? LG_GROUP_KINDS.has(k) : k === 'prop' || k === 'personal' || k === 'sim') return '';
  if (kinds.some(x => x === '' || x === 'unlisted')) return 'no home: the page cannot tell ' + (isGroup ? 'an account in its group' : 'its account') + NO_HOME_TAIL;
  if (isGroup && k === 'personal') return 'no home: its group holds your personal account, and Praetorian takes no group' + NO_HOME_TAIL;
  return 'no home: its account mixes kinds' + NO_HOME_TAIL;
}
/** ChartBridge says the trader is flat: it owns nothing (owns exactly false), no position, and no seat owns or holds one. */
function traderFlat(agentMsg) {
  const a = agentMsg;
  const flatPos = p => p === null || p === undefined || (plainObj(p) && p.qty === 0);
  if (!plainObj(a) || a.owns !== false || !flatPos(a.position)) return false;
  if (a.seats !== undefined && a.seats !== null) {
    if (!Array.isArray(a.seats)) return false;
    for (const x of a.seats) if (!plainObj(x) || x.owns !== false || !flatPos(x.position)) return false;   // round 2, F8: a seat says it owns nothing
  }
  return true;
}
/**
 * A move to None for a trader with no home: '' (it goes, as a stop) only when ChartBridge says he is flat; else why not.
 * Null when the trader has a home (the desk's own rules apply).
 */
function noHomeMoveWhy(m, agentMsg, accountsMsg, groupsMsg, who) {
  if (!noHomeWhy(agentMsg, accountsMsg, groupsMsg)) return null;
  if (!plainObj(m) || m.type !== 'agentAccount' || m.account !== null || m.group !== undefined || m.league !== undefined) return null;
  return traderFlat(agentMsg) ? '' : 'Not sent from ' + who + ': flatten first (a trader with no home goes to None only while ChartBridge says it is flat, with no working order).';
}

/** Whether Praetorian may reach the account `name`: your personal account (ChartBridge's own flag, with a pick made) or a Sim
 *  account (ChartBridge's sim flag). Not known is no. */
function prIsPersonal(name, accountsMsg) {
  const FC = fleetCore();
  if (!FC || typeof FC.kindOf !== 'function') return false;
  if (typeof name !== 'string' || !name || !plainObj(accountsMsg)) return false;
  const row = (Array.isArray(accountsMsg.list) ? accountsMsg.list : []).find(r => plainObj(r) && r.name === name);
  if (!row) return false;
  const k = FC.kindOf(row);
  return k === 'sim' || (k === 'personal' && accountsMsg.personalNamed === true);
}

/** Words for an account that is not personal: what it is, or that the page cannot tell. */
function prNotPersonalWhy(name, accountsMsg) {
  const FC = fleetCore();
  if (!FC || typeof FC.kindOf !== 'function') return 'the page cannot tell its accounts here (fleet.js is not served)';
  if (!plainObj(accountsMsg)) return 'ChartBridge has not listed its accounts yet';
  const row = (Array.isArray(accountsMsg.list) ? accountsMsg.list : []).find(r => plainObj(r) && r.name === name);
  if (!row) return name + ' is not in ChartBridge\'s accounts now';
  const k = FC.kindOf(row);
  if (k === 'prop') return name + ' is a prop account: ' + PR_WHERE;
  if (accountsMsg.personalNamed !== true) return name + ' is a live account and no personal account is picked yet (pick it on the Accounts tab)';
  return name + ' is an account the page cannot tell';
}

/**
 * Where one trader (its `agent` message) may be reached from: '' when every account it is on (its account and every seat,
 * gateAccounts) is personal or Sim (None with no seat counts as none); else why not. A group is never personal; a shape the
 * page cannot read is refused.
 */
function prTraderWhy(agentMsg, accountsMsg, groupsMsg) {
  if (!plainObj(agentMsg)) return 'ChartBridge has not described this trader yet';
  const name = typeof agentMsg.name === 'string' && agentMsg.name ? agentMsg.name : String(agentMsg.agent || 'this trader');
  const home = noHomeWhy(agentMsg, accountsMsg, groupsMsg);
  if (plainObj(agentMsg.group)) return name + (home ? ': ' + home : ' trades a group: groups are on Legion, ' + PR_WHERE);
  const accts = gateAccounts(agentMsg);
  if (!accts) return name + ': ' + GATE_SHAPE;
  const left = leftoverWhy(agentMsg, accountsMsg);
  if (left) return name + ': ' + left;
  for (const a of accts) if (!prIsPersonal(a, accountsMsg)) return name + ': ' + (home || prNotPersonalWhy(a, accountsMsg));
  return '';
}

/** The bot slot (its `bot` message): '' on your personal account or on None; else why not. */
const BOT_SHAPE = 'the page cannot tell its account (ChartBridge sent a shape the page does not know)';
/** The bot's account: '' for None (null only), the name, or null when the page cannot read it (round 2, F2). */
function botAccountOf(botMsg) {
  if (!plainObj(botMsg) || !('account' in botMsg)) return null;
  if (botMsg.account === null) return '';
  return typeof botMsg.account === 'string' && botMsg.account ? botMsg.account : null;
}
function prBotWhy(botMsg, accountsMsg) {
  const acct = botAccountOf(botMsg);
  if (acct === null) return 'The bot: ' + BOT_SHAPE;
  if (!acct) return '';
  return prIsPersonal(acct, accountsMsg) ? '' : 'The bot: ' + prNotPersonalWhy(acct, accountsMsg);
}

/**
 * Auto from Praetorian on a Sim account (Anthony 2026-11-19): "Any account The Desk's ledger types as eval or funded needs
 * ChartBridge 0.6.25 or later for Auto in Praetorian, whatever NinjaTrader calls it"; a true Sim account (one the ledger does
 * not type as prop) keeps Auto testing. names: the trader's accounts (gateAccounts) or the bot's one. '' when Auto may go;
 * else the words. Only a Sim account is held here (the personal account and None never are; a prop account is refused before).
 *  - Below GOLIVE_MIN only ChartBridge's own words can tell the page what the ledger says, and none carries the whole ledger:
 *    the groups message's laneRule.outside (0.6.23) names only the typed accounts in no lane, with no outcome and not
 *    archived. An account it names is refused as prop; every other Sim account is refused too, since the page cannot read
 *    its type (Anthony 2026-11-19, "Yes, update to test": the words say that 0.6.25 lets a true Sim account test).
 *  - From GOLIVE_MIN ChartBridge reads the ledger itself (FirmScope: an account the lane ledger types or The Desk gives a firm
 *    is under the firm and GO-size guards, a Sim-listed one too), but only once it has read The Desk's lane-accounts: until
 *    then (and after a failed read) it takes a Sim-listed prop account for plain Sim. The page sees that read in laneRule
 *    (ChartBridgeGroups.LaneRuleJson): `outside` is null until the first read since the start, and it is set in the same step
 *    as the ledger Stop all and the firm guards read (NoteTyped); `state` is 'on' only while the last read worked ('off':
 *    laneRule = off or no deskUrl, so no read; 'error': the last read failed, or lane-hand.txt does not read, which also hides
 *    a failed read). So Auto on a Sim account goes only with state 'on' and an `outside` list (the coordinator, 2026-11-19:
 *    the careful side).
 */
const SIM_AUTO_UPDATE = '. Update ChartBridge to ' + GOLIVE_MIN + ' or later and a true Sim account (one the ledger does not type eval or funded) can test in Auto';
/** Whether ChartBridge (GOLIVE_MIN or later) has read The Desk's account types and its last read worked: '' when so, else
 *  the words (the groups message's laneRule; see prAutoWhy). */
function ledgerReadWhy(groupsMsg) {
  const lr = plainObj(groupsMsg) && plainObj(groupsMsg.laneRule) ? groupsMsg.laneRule : null;
  const why = lr && typeof lr.why === 'string' && lr.why ? ' (' + lr.why.slice(0, 200) + ')' : '';
  if (!plainObj(groupsMsg)) return 'ChartBridge has not read The Desk\'s account types yet (it has not sent its groups)';
  if (!lr) return 'ChartBridge has not read The Desk\'s account types yet (its groups message says nothing of them)';
  if (lr.state === 'off') return 'ChartBridge does not read The Desk\'s account types' + why;
  if (lr.state === 'error') return 'ChartBridge\'s last read of The Desk\'s account types did not work' + why;
  if (lr.state !== 'on' || !Array.isArray(lr.outside)) return 'ChartBridge has not read The Desk\'s account types yet' + why;
  return '';
}
function prAutoWhy(names, accountsMsg, groupsMsg, version) {
  const FC = fleetCore(), rows = plainObj(accountsMsg) && Array.isArray(accountsMsg.list) ? accountsMsg.list : [];
  const lr = plainObj(groupsMsg) && plainObj(groupsMsg.laneRule) ? groupsMsg.laneRule : null;
  const outside = lr && Array.isArray(lr.outside) ? lr.outside : [];
  const same = (a, b) => typeof a === 'string' && typeof b === 'string' && a.toLowerCase() === b.toLowerCase();   // ChartBridge's names ignore case
  const newer = atLeast(version, GOLIVE_MIN), read = newer ? ledgerReadWhy(groupsMsg) : '';
  if (newer && !read) return '';
  for (const n of Array.isArray(names) ? names : []) {
    if (typeof n !== 'string' || !n) continue;
    const row = rows.find(r => plainObj(r) && r.name === n);
    if (!row || !FC || typeof FC.kindOf !== 'function' || FC.kindOf(row) !== 'sim') continue;   // only a Sim account is held here
    const shown = n.slice(0, 40);
    if (newer) return read + ', so it cannot tell whether ' + shown + ' is a prop account NinjaTrader lists as Sim: Auto on a Sim account waits until it has read them';
    const typed = outside.find(x => plainObj(x) && same(x.account, n) && (x.kind === 'eval' || x.kind === 'funded'));
    if (typed) return shown + ' is typed ' + typed.kind + ' on The Desk\'s ledger, though NinjaTrader lists it as Sim: ' + goLiveWhy(version);
    return 'The Desk\'s ledger may type ' + shown + ' eval or funded (NinjaTrader lists it as Sim) and this ChartBridge cannot say: ' + goLiveWhy(version) + SIM_AUTO_UPDATE;
  }
  return '';
}

/**
 * One message a desk would post, against what ChartBridge has said: '' (it may go) or why not.
 * st: { agents: Map(id -> agent message), bot (the bot message), accounts (the accounts message), groups (the groups message),
 *   version (hello's, for Auto on a Sim account: prAutoWhy) }.
 */
function prCheck(m, st) {
  const s = st || {};
  if (!plainObj(m) || typeof m.type !== 'string') return 'Not a message.';
  const t = m.type;
  if ((t === 'agentKill' || t === 'botKill') && m.on === true) return '';
  /* the review of 102 (F2): Shadow is a stop too (it places nothing new): agentMode to exactly 'shadow' goes for any trader
     ChartBridge has described, so "Flatten and turn off" works on a prop trader. Nothing else for one. */
  if (t === 'agentMode' && m.mode === 'shadow' && s.agents instanceof Map && typeof m.agent === 'string' && s.agents.has(m.agent)) return '';
  if (t === 'agentFlattenOff') return flatOffOk(m, s) ? '' : 'Not sent from Praetorian: ChartBridge has not described trader ' + String(m.agent || '') + ' yet.';   // plan step 3.2: a stop
  /* the coordinator, 03:30: the bot's Shadow is a stop too, with the same exact check, once ChartBridge has described the bot */
  if (t === 'botMode' && m.mode === 'shadow' && plainObj(s.bot)) return '';
  if (PR_ACKS.has(t)) return '';
  if (PR_AGENT_TYPES.has(t)) {
    const a = s.agents instanceof Map && typeof m.agent === 'string' ? s.agents.get(m.agent) || null : null;
    if (!a) return 'Not sent from Praetorian: ChartBridge has not described trader ' + String(m.agent || '') + ' yet.';
    const nh = noHomeMoveWhy(m, a, s.accounts, s.groups, 'Praetorian');
    if (nh !== null) { if (nh) return nh; if (!s.preMove && a.mode !== 'shadow') return 'Not sent from Praetorian: an account or group change goes only while the trader is in Shadow (the page sends Shadow first, then the change).'; return ''; }
    const why = prTraderWhy(a, s.accounts, s.groups);
    if (why) return 'Not sent from Praetorian: ' + why + '.';
    if (t === 'agentMode' && m.mode === 'auto') { const no = prAutoWhy(gateAccounts(a), s.accounts, s.groups, s.version); if (no) return 'Not sent from Praetorian: ' + no + '.'; }   // Anthony 2026-11-19
    if (t === 'agentAccount') {
      if (!s.preMove && a.mode !== 'shadow') return 'Not sent from Praetorian: an account or group change goes only while the trader is in Shadow (the page sends Shadow first, then the change).';
      if (m.group !== undefined) return 'Not sent from Praetorian: groups are on Legion, ' + PR_WHERE + '.';
      if (m.account !== null && !prIsPersonal(m.account, s.accounts)) return 'Not sent from Praetorian: ' + prNotPersonalWhy(m.account, s.accounts) + '.';
    }
    return '';
  }
  if (PR_BOT_TYPES.has(t)) {
    if (!plainObj(s.bot)) return 'Not sent from Praetorian: ChartBridge has not described the bot yet.';
    const why = prBotWhy(s.bot, s.accounts);
    if (why) return 'Not sent from Praetorian: ' + why + '.';
    if (t === 'botMode' && m.mode === 'auto') { const no = prAutoWhy([botAccountOf(s.bot)], s.accounts, s.groups, s.version); if (no) return 'Not sent from Praetorian: ' + no + '.'; }   // Anthony 2026-11-19
    if (t === 'botAccount' && m.account !== null && !prIsPersonal(m.account, s.accounts)) return 'Not sent from Praetorian: ' + prNotPersonalWhy(m.account, s.accounts) + '.';
    if (t === 'botAccount' && !s.preMove && s.bot.mode !== 'shadow') return 'Not sent from Praetorian: the bot changes account only in Shadow (the page sends Shadow first, then the change).';
    return '';
  }
  return 'Not sent from Praetorian: it does not send ' + t.slice(0, 40) + '.';
}

/**
 * The Agent desk's one picker on Praetorian (pickerChoices' list): None as it is; a group listed, never offered (groups are the
 * prop business); a single account or a league seat offered only when ok(name) says Praetorian may reach it, else listed with
 * the reason. Never adds a choice and never offers one pickerChoices did not.
 */
function prChoices(list, ok, opts) {
  /* opts (1.52.0, Legion's trader desk): { name ('Praetorian' by default), groupOk (a group id's test; none: no group is
     offered), notHere (the reason words for a single account) }. Praetorian passes none of them and is unchanged. */
  const x = opts || {}, name = typeof x.name === 'string' && x.name ? x.name : 'Praetorian';
  const notHere = typeof x.notHere === 'string' && x.notHere ? x.notHere : 'a prop account or one the page cannot tell';
  return (Array.isArray(list) ? list : []).map(c => {
    if (!c || c.kind === 'none') return c;
    if (!c.ok && !c.current) return c;   // not offered by the desk already: its own reason stands (a league seat on a LIVE account, a taken account)
    if (c.kind === 'group') {
      if (typeof x.groupOk === 'function' && x.groupOk(c.id) === true) return c;
      return Object.assign({}, c, { ok: false, text: c.label + (c.current ? ', now' : '') + ', not on ' + name + ': ' + (typeof x.groupOk === 'function' ? 'a group that holds your personal account or an account the page cannot tell' : 'groups are on Legion, ' + PR_WHERE) });
    }
    if (typeof ok === 'function' && ok(c.name) === true) return c;
    return Object.assign({}, c, { ok: false, text: (c.kind === 'league' ? 'League seat: ' : '') + c.name + (c.mark ? ' (' + c.mark + ')' : '') + (c.current ? ', now' : '') + ', not on ' + name + ': ' + notHere });
  });
}
/** The bot's picker on Praetorian or Legion (BotCore.accountChoices' list): the same rule, for the bot slot. */
function prBotChoices(list, ok, opts) {
  const x = opts || {}, name = typeof x.name === 'string' && x.name ? x.name : 'Praetorian';
  const notHere = typeof x.notHere === 'string' && x.notHere ? x.notHere : 'a prop account or one the page cannot tell';
  return (Array.isArray(list) ? list : []).map(c => (!c || (typeof ok === 'function' && ok(c.name) === true) ? c : Object.assign({}, c, { tradable: false, praetorian: 'not on ' + name + ': ' + notHere })));
}
/**
 * The connection a desk is handed on Praetorian, built in ONE place for the page (live/workspace.js) and both pop-out windows
 * (live/agent.html, live/bot.html; the review of 102, F1): a gate hears `feed` first (it is added to the feed's listeners
 * before the desk exists), and the frozen object posts only what the gate passes. It has no send and no sendOrder. onHear(m)
 * (optional) is told of each message and of a drop (null). Null with no feed: the desk then gets no connection (careful).
 */
function praetorianLink(feed, onHear, opts) {
  if (!feed || typeof feed.listen !== 'function' || typeof feed.post !== 'function') return null;
  const L = gatedLink(praetorianGate(), feed, onHear, opts);
  return Object.freeze({ personal: true, listen: L.listen, post: L.post, limit: L.limit, why: L.why, traderWhy: L.traderWhy,
    noHome: L.noHome, botWhy: L.botWhy, accountOk: L.accountOk, named: L.named });
}
/**
 * What both links share (chart 1.52.0): the gate hears `feed` first; post(m) sends only what the gate passes. An account or
 * group change (agentAccount, botAccount) for a trader or the bot not in Shadow is never sent as it is (the coordinator's
 * decision, answers B4-2 item 6: None is shared by both desks, and a mode must not travel with a move): the link sends
 * Shadow first (a stop), keeps the change, and posts it with keepMode 'shadow' only once ChartBridge's own message shows
 * Shadow and the gate passes it again; a change not sent within MOVE_MS, or a drop, forgets it. Auto or Copilot is then set
 * again on the desk the trader now belongs to.
 */
const MOVE_MS = 10000;
function gatedLink(gate, feed, onHear, opts) {
  const o = opts || {};
  const now = typeof o.now === 'function' ? o.now : () => Date.now();
  const moveMs = typeof o.moveMs === 'number' && o.moveMs > 0 ? o.moveMs : MOVE_MS;
  const told = m => { if (typeof onHear === 'function') { try { onHear(m); } catch (e) { /* the page's own redraw */ } } };
  const pending = new Map();
  const parts = new Set();   // the desks' own listeners (listen), told when a kept move is not made (round 2, F7)
  const isMove = m => plainObj(m) && (m.type === 'agentAccount' || m.type === 'botAccount');
  const say = (p, why) => {
    const who = p.m.type === 'agentAccount' ? String(p.m.agent) : 'the bot';
    const note = { type: 'linkMove', agent: p.m.type === 'agentAccount' ? p.m.agent : undefined, bot: p.m.type === 'botAccount',
      text: 'The move was not made: ' + why + '; ' + who + ' stays in Shadow.' };
    for (const part of [...parts]) { try { if (part && typeof part.message === 'function') part.message(note); } catch (e) { /* a desk's own redraw */ } }
  };
  const flush = () => {
    const t = now();
    for (const [k, p] of [...pending]) {
      if (t - p.at > moveMs) { pending.delete(k); say(p, 'ChartBridge did not show Shadow within ' + Math.round(moveMs / 1000) + ' s'); continue; }   // too old: never posted
      if (gate.check(p.m) === '') { pending.delete(k); feed.post(p.m); continue; }
      const other = gate.check(p.m, true);
      if (other) { pending.delete(k); say(p, other.replace(/^Not sent from \w+: /, '').replace(/\.$/, '')); }   // refused for another reason: not made, said
    }
  };
  const listener = { message: m => { gate.hear(m); if (pending.size && plainObj(m) && (m.type === 'agent' || m.type === 'bot')) flush(); told(m); }, closed: () => { gate.lost(); pending.clear(); told(null); } };
  const off = feed.listen(listener);
  const post = m0 => {
    const m = plainObj(m0) && m0.type === 'agentAccount' ? Object.assign({}, m0, { keepMode: 'shadow' }) : m0;   // round 2, F5: a move never keeps a mode
    if (gate.check(m) === '') return feed.post(m) === true;
    if (!isMove(m) || gate.check(m, true) !== '') return false;
    const shadow = m.type === 'agentAccount' ? { type: 'agentMode', agent: m.agent, mode: 'shadow' } : { type: 'botMode', mode: 'shadow' };
    if (gate.check(shadow) !== '' || feed.post(shadow) !== true) return false;
    pending.set(m.type === 'agentAccount' ? 'agent:' + m.agent : 'bot', { m: Object.assign({}, m), at: now() });
    if (typeof setTimeout === 'function') { const tm = setTimeout(flush, moveMs + 50); if (tm && typeof tm.unref === 'function') tm.unref(); }   // said even if ChartBridge goes quiet
    return true;
  };
  const why = m => { const w = gate.check(m); return w && isMove(m) && gate.check(m, true) === '' ? '' : w; };
  const listen = part => {
    if (part) parts.add(part);
    const offPart = feed.listen(part);
    return () => { parts.delete(part); if (typeof offPart === 'function') offPart(); };
  };
  return { listen, post, why, limit: name => (typeof feed.limit === 'function' ? feed.limit(name) : null),
    traderWhy: id => gate.traderWhy(id), noHome: id => gate.noHome(id), botWhy: () => gate.botWhy(), accountOk: name => gate.accountOk(name),
    groupOk: id => (typeof gate.groupOk === 'function' ? gate.groupOk(id) : false), named: () => gate.state().personalNamed,
    moving: () => pending.size, unlisten: () => { if (typeof off === 'function') { try { off(); } catch (e) { /* gone */ } } } };
}
/**
 * The gate the two desks' connection goes through: hear(m) every message ChartBridge sends, lost() when the connection drops
 * (everything heard is forgotten, so nothing is passed on an old word), check(m) as above, state() for the tests.
 */
function praetorianGate() {
  const S = { agents: new Map(), bot: null, accounts: null, groups: null, version: '' };
  return {
    hear(m) {
      if (!plainObj(m)) return;
      if (m.type === 'hello') S.version = typeof m.version === 'string' ? m.version : '';   // Anthony 2026-11-19: Auto on a Sim account (prAutoWhy)
      else if (m.type === 'accounts') S.accounts = m;
      else if (m.type === 'groups') S.groups = m;   // 1.52.0: to say when a group trader has no home; 2026-11-19: laneRule.outside (prAutoWhy)
      else if (m.type === 'agent' && typeof m.agent === 'string') S.agents.set(m.agent, m);
      else if (m.type === 'bot') S.bot = m;
    },
    lost() { S.agents.clear(); S.bot = null; S.accounts = null; S.groups = null; S.version = ''; },
    check: (m, preMove) => prCheck(m, preMove ? Object.assign({}, S, { preMove: true }) : S),
    traderWhy: id => prTraderWhy(S.agents.get(id) || null, S.accounts, S.groups),
    noHome: id => noHomeWhy(S.agents.get(id) || null, S.accounts, S.groups),
    botWhy: () => (plainObj(S.bot) ? prBotWhy(S.bot, S.accounts) : 'ChartBridge has not described the bot yet'),
    accountOk: name => prIsPersonal(name, S.accounts),
    state: () => ({ agents: S.agents.size, bot: !!S.bot, accounts: !!S.accounts, personalNamed: !!(S.accounts && S.accounts.personalNamed === true) }),
  };
}

/* ======================================================================== Legion's trader desk (chart 1.52.0)
 * The review of 102 (F5) and the coordinator's decision (answers B4-1, section 2): what the Agent and Bot tabs did for prop
 * traders, groups and the bot on a prop account goes to Legion, as the SAME two desks behind Praetorian's gate turned round.
 * It passes, for anyone ChartBridge has described: a kill switch ON, a trader's Shadow (exactly 'shadow'), and the two
 * acknowledgements. Any other agent or bot message only for a trader on a prop account, on a group whose seats are prop (or
 * prop and Sim), or on None; the bot on a prop account or None. An account change only to a prop account, such a group, or
 * None; a group's Clear stand-down only for such a group. Refused by name: your personal account, a Sim account alone, a
 * league seat, a group that holds your personal account, a live account the page cannot tell, an undescribed trader, and
 * every other message type. "Prop" is ChartBridge's own flag (0.6.16), read by FleetCore.kindOf, and needs a personal pick
 * (with none, no account is prop: nothing but the stops goes). Its tests: test/legion-desk.test.js.
 */
const LG_WHERE = 'it is set up from Praetorian (your personal account and single Sim accounts); from here you can only stop it';
/* 1.53.0 (Anthony 2026-11-13: "I dont see any downside to sim and prop sharing a lane"): a group of prop accounts, of Sim accounts
   only (HOME's blocker), or of both. Never one that holds your personal account or an account the page cannot tell. */
const LG_GROUP_KINDS = new Set(['prop', 'propsim', 'sim']);
const lgRows = accountsMsg => (plainObj(accountsMsg) && Array.isArray(accountsMsg.list) ? accountsMsg.list : []);
/** Whether Legion's desk may reach the account `name`: a prop account, by ChartBridge's own flag (with a pick made). */
function lgAccountOk(name, accountsMsg) {
  const FC = fleetCore();
  if (!FC || typeof FC.kindOf !== 'function' || typeof name !== 'string' || !name || !plainObj(accountsMsg) || accountsMsg.personalNamed !== true) return false;
  const row = lgRows(accountsMsg).find(r => plainObj(r) && r.name === name);
  return !!row && FC.kindOf(row) === 'prop';
}
/** The kind of a set of accounts as Legion counts them ('prop', 'propsim', 'mixed', 'personal', 'sim', 'unlisted', ''). */
function lgKind(names, accountsMsg) {
  const FC = fleetCore();
  if (!FC || typeof FC.kindOf !== 'function' || typeof FC.seatsKind !== 'function' || !plainObj(accountsMsg) || accountsMsg.personalNamed !== true) return '';
  return FC.seatsKind(names.map(n => { const row = lgRows(accountsMsg).find(r => plainObj(r) && r.name === n); return row ? FC.kindOf(row) : 'unlisted'; }));
}
/** A group (by id, from the `groups` message) Legion's desk may reach: it has accounts and every one is prop or Sim (1.53.0: Sim only too). */
function lgGroupWhy(id, groupsMsg, accountsMsg) {
  if (!plainObj(groupsMsg)) return 'ChartBridge has not listed its groups yet';
  const g = (plainObj(groupsMsg) && Array.isArray(groupsMsg.list) ? groupsMsg.list : []).find(x => plainObj(x) && x.id === id) || null;
  if (!g) return 'there is no group ' + String(id || '').slice(0, 40) + ' on this ChartBridge';
  const members = (Array.isArray(g.members) ? g.members : []).filter(x => typeof x === 'string' && x);
  if (!members.length) return 'group ' + (g.name || g.id) + ' has no accounts';
  const k = lgKind(members, accountsMsg);
  if (LG_GROUP_KINDS.has(k)) return '';
  return 'group ' + (g.name || g.id) + (k === 'mixed' || k === 'personal' ? ' holds your personal account' : k === 'sim' ? ' is Sim accounts only' : ' holds an account the page cannot tell');
}
/**
 * Where one trader may be reached from Legion's desk: '' on a prop account, a prop group (or prop and Sim) it has heard of
 * in the `groups` message, or None with no seat; else why not. Every seat counts (gateAccounts); a group trader is judged by
 * its seats AND by the group as last heard (the review of 103, b F1: ChartBridge sends `groups` at once, the seats on its
 * next tick, so the careful side wins whichever comes first); a group with no seats now is not None (B6).
 */
function lgTraderWhy(agentMsg, accountsMsg, groupsMsg) {
  if (!plainObj(agentMsg)) return 'ChartBridge has not described this trader yet';
  const name = typeof agentMsg.name === 'string' && agentMsg.name ? agentMsg.name : String(agentMsg.agent || 'this trader');
  const home = noHomeWhy(agentMsg, accountsMsg, groupsMsg);
  if (agentMsg.league === true) return name + ' is on a league seat (Sim): ' + LG_WHERE;
  const accts = gateAccounts(agentMsg);
  if (!accts) return name + ': ' + GATE_SHAPE;
  const isGroup = plainObj(agentMsg.group);
  if (isGroup) {
    const gw = lgGroupWhy(agentMsg.group.id, groupsMsg, accountsMsg);
    if (gw) return name + ': ' + (home || 'no home yet: ' + gw + '; from here you can only stop it');   // round 2, F9: never "set up from Praetorian" for a group
    if (!accts.length) return name + ': no home yet: its group has no seats now, so the page cannot tell it; from here you can only stop it';
  }
  const left = leftoverWhy(agentMsg, accountsMsg);
  if (left) return name + ': ' + left;
  if (!accts.length) return '';
  const k = lgKind(accts, accountsMsg);
  if (k === 'prop' || (isGroup && LG_GROUP_KINDS.has(k))) return '';
  if (!plainObj(accountsMsg)) return name + ': ChartBridge has not listed its accounts yet';
  if (accountsMsg.personalNamed !== true) return name + ': no personal account is picked yet, so no account is prop (pick it on the Accounts tab)';
  if (home) return name + ': ' + home;
  return name + (k === 'personal' || k === 'mixed' ? ' trades your personal account' : k === 'sim' || k === 'propsim' ? ' trades a Sim account' : ' trades an account the page cannot tell') + ': ' + LG_WHERE;
}
/** The bot slot on Legion's desk: '' on a prop account or None; else why not. */
function lgBotWhy(botMsg, accountsMsg) {
  const acct = botAccountOf(botMsg);
  if (acct === null) return 'The bot: ' + BOT_SHAPE;   // round 2, F2: only null is None
  if (!acct) return '';
  return lgAccountOk(acct, accountsMsg) ? '' : 'The bot is on ' + acct + ', not a prop account: ' + LG_WHERE;
}
/** One message a desk would post from Legion: '' or why not. st: { agents, bot, accounts, groups }. */
function lgCheck(m, st) {
  const s = st || {};
  if (!plainObj(m) || typeof m.type !== 'string') return 'Not a message.';
  const t = m.type;
  if ((t === 'agentKill' || t === 'botKill') && m.on === true) return '';
  if (t === 'agentMode' && m.mode === 'shadow' && s.agents instanceof Map && typeof m.agent === 'string' && s.agents.has(m.agent)) return '';
  if (t === 'agentFlattenOff') return flatOffOk(m, s) ? '' : 'Not sent from Legion: ChartBridge has not described trader ' + String(m.agent || '') + ' yet.';   // plan step 3.2: a stop
  if (t === 'botMode' && m.mode === 'shadow' && plainObj(s.bot)) return '';   // the coordinator, 03:30: Shadow is a stop on both desks
  if (PR_ACKS.has(t)) return '';
  if (t === 'agentStandDownClear') {
    const why = typeof m.group === 'string' ? lgGroupWhy(m.group, s.groups, s.accounts) : 'no group named';
    return why ? 'Not sent from Legion: ' + why + '.' : '';
  }
  /* round 4 (GOLIVE_MIN): every trader on Legion's desk is on a prop account, so Auto there waits for the ChartBridge that guards it */
  if ((t === 'agentMode' || t === 'botMode') && m.mode === 'auto' && goLiveWhy(s.version)) return 'Not sent from Legion: ' + goLiveWhy(s.version) + '.';
  if (PR_AGENT_TYPES.has(t)) {
    const a = s.agents instanceof Map && typeof m.agent === 'string' ? s.agents.get(m.agent) || null : null;
    if (!a) return 'Not sent from Legion: ChartBridge has not described trader ' + String(m.agent || '') + ' yet.';
    const nh = noHomeMoveWhy(m, a, s.accounts, s.groups, 'Legion');
    if (nh !== null) { if (nh) return nh; if (!s.preMove && a.mode !== 'shadow') return 'Not sent from Legion: an account or group change goes only while the trader is in Shadow (the page sends Shadow first, then the change).'; return ''; }
    const why = lgTraderWhy(a, s.accounts, s.groups);
    if (why) return 'Not sent from Legion: ' + why + '.';
    if (t === 'agentAccount') {
      if (!s.preMove && a.mode !== 'shadow') return 'Not sent from Legion: an account or group change goes only while the trader is in Shadow (the page sends Shadow first, then the change).';
      if (m.league !== undefined) return 'Not sent from Legion: a league seat is a Sim account: ' + LG_WHERE + '.';
      if (m.group !== undefined) { const gw = typeof m.group === 'string' ? lgGroupWhy(m.group, s.groups, s.accounts) : 'no group named'; return gw ? 'Not sent from Legion: ' + gw + '.' : ''; }
      if (m.account !== null && !lgAccountOk(m.account, s.accounts)) return 'Not sent from Legion: ' + String(m.account).slice(0, 40) + ' is not a prop account: ' + LG_WHERE + '.';
    }
    return '';
  }
  if (PR_BOT_TYPES.has(t)) {
    if (!plainObj(s.bot)) return 'Not sent from Legion: ChartBridge has not described the bot yet.';
    const why = lgBotWhy(s.bot, s.accounts);
    if (why) return 'Not sent from Legion: ' + why + '.';
    if (t === 'botAccount' && m.account !== null && !lgAccountOk(m.account, s.accounts)) return 'Not sent from Legion: ' + String(m.account).slice(0, 40) + ' is not a prop account: ' + LG_WHERE + '.';
    if (t === 'botAccount' && !s.preMove && s.bot.mode !== 'shadow') return 'Not sent from Legion: the bot changes account only in Shadow (the page sends Shadow first, then the change).';
    return '';
  }
  return 'Not sent from Legion: it does not send ' + t.slice(0, 40) + '.';
}
/** The gate of Legion's desk: as praetorianGate, and it hears `groups` too (a group's members). */
function legionGate() {
  const S = { agents: new Map(), bot: null, accounts: null, groups: null, version: '' };
  return {
    hear(m) {
      if (!plainObj(m)) return;
      if (m.type === 'hello') S.version = typeof m.version === 'string' ? m.version : '';   // round 4: GOLIVE_MIN
      else if (m.type === 'accounts') S.accounts = m;
      else if (m.type === 'groups') S.groups = m;
      else if (m.type === 'agent' && typeof m.agent === 'string') S.agents.set(m.agent, m);
      else if (m.type === 'bot') S.bot = m;
    },
    lost() { S.agents.clear(); S.bot = null; S.accounts = null; S.groups = null; S.version = ''; },
    check: (m, preMove) => lgCheck(m, preMove ? Object.assign({}, S, { preMove: true }) : S),
    traderWhy: id => lgTraderWhy(S.agents.get(id) || null, S.accounts, S.groups),
    noHome: id => noHomeWhy(S.agents.get(id) || null, S.accounts, S.groups),
    botWhy: () => (plainObj(S.bot) ? lgBotWhy(S.bot, S.accounts) : 'ChartBridge has not described the bot yet'),
    accountOk: name => lgAccountOk(name, S.accounts),
    groupOk: id => lgGroupWhy(id, S.groups, S.accounts) === '',
    state: () => ({ agents: S.agents.size, bot: !!S.bot, accounts: !!S.accounts, groups: !!S.groups, personalNamed: !!(S.accounts && S.accounts.personalNamed === true) }),
  };
}
/** The connection Legion's desk hands both desks: as praetorianLink, named Legion, groups allowed (only prop ones). */
function legionLink(feed, onHear, opts) {
  if (!feed || typeof feed.listen !== 'function' || typeof feed.post !== 'function') return null;
  const L = gatedLink(legionGate(), feed, onHear, opts);
  return Object.freeze({ name: 'Legion', groups: true, notHere: 'your personal account, Sim, or one the page cannot tell: set up from Praetorian',
    listen: L.listen, post: L.post, limit: L.limit, why: L.why, traderWhy: L.traderWhy, noHome: L.noHome, botWhy: L.botWhy, accountOk: L.accountOk,
    groupOk: L.groupOk, named: L.named, close: L.unlisten });   // close: LegionDesk.destroy() takes the gate off the feed (the review of 103, b F7)
}

return {
  VERSION, MIN_BRIDGE, MODES, MODE_NAME, NOTE_KINDS, NOTE_NAME, PROPOSAL_STATES, RULE_ROOTS, CEILING, LIMITS, DEFAULT_RULES, LATE_MS, CONFIRM_MS, NOTES_MAX, PLANS_MAX, DEFAULT_ACCOUNT, NONE_LABEL,
  validId, parseVersion, atLeast, offText,
  createAgents, pickAgent, agentName,
  parseRules, rulesLines, rulesForm, rulesChangeable, rulesEditable, windowFlattensNow, WINDOW_ANYTIME, rulesChange, durationText,
  accountMark, agentAccount, accountChoices, accountChange, liveQuestion, askStale, groupLabel, groupChoices, pickerChoices, groupTradable, seatRows,
  modesAllowed, accountTradable, modeMsg, killMsg,
  countdown, createProposals, endText, legPrices,
  createFeed, planLine,
  agentOfOrder, isAgentMark, workingEntries, ownsText, pairOwner, pageExitPasses, lockText, statusAgent, KILL_REPEAT_MS, killOnRepeat,
  fmtUsd, positionText, beatText, statusText, stateOf, stripModel, noticesFrom, etClock, etClockSec,
  createCopilotRouter, copilotRouter, KEY_LOCK_MS, KEY_MIN_SHOWN_MS, KEY_SAY,
  boardRows, boardRoom, boardPosition, rWords, leagueChoices, standDownClearMsg, sdWhen,
  LIGHT, STEPS, PANELS, LIGHT_HOLD, LAP_MS, lightEvents, lightState, stepLines, ageText, entryRisk, tradesR, heatNow, rowTone, decisionRecord, sessionTrail, roomLines, MOTION_KEY, motionPref, setMotionPref,
  gateAccounts, leftoverWhy, botAccountOf, noHomeWhy, traderFlat, gatedLink, MOVE_MS, prChoices, prBotChoices, praetorianLink, lgAccountOk, lgGroupWhy, lgTraderWhy, lgBotWhy, lgCheck, legionGate, legionLink, FLATOFF_MIN, GOLIVE_MIN, goLiveWhy, PR_AGENT_TYPES, PR_BOT_TYPES, prIsPersonal, prNotPersonalWhy, prTraderWhy, prBotWhy, prAutoWhy, ledgerReadWhy, prCheck, praetorianGate
};
});
