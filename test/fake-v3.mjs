// Reference behaviour for ChartBridge protocol v3 (0.4.0): nt8/PROTOCOL.md, "Protocol v3 (ChartBridge 0.4.0)".
// The fake bridge runs it with --v3 (test/fake-bridge.mjs); test/fake-v3.test.js checks it. Everything is simulated:
// made-up accounts (Sim101, EVAL-A, EVAL-B, FUNDED-C, SIM-F1, SIM-F2), a made-up bot, sample prices; nothing reaches a
// broker. OrderDeskV3 extends the v2 OrderDesk (test/fake-orders.mjs, unchanged) with: account checkmarks and Gone,
// stop-limit and MIT, Order Strategies (allocation, a pair per target bucket per fill, breakeven, trailing), Merge,
// cancel from the Working orders tab, quote-only roots, the copier, the bot channel's rails and (ChartBridge 0.5.0, contract
// AGENT_CHANNEL v1, chart 1.17.0) the agent channel: any number of agents, each with its own rules and account, the owner lock,
// proposals that live until the plan's own expiry; the agent in the tests is the made-up "Demo Agent" (id demo). Anthony 2026-10-07: no switches
// (every v3 switch on unless options.switches names it false, as config.txt's off line), no Sim locks (a real follower is copied
// through every gate; the bot trades the account chosen with botAccount, None (null: nothing trades) by default since
// ChartBridge 0.5.7 (DECISION 2026-10-14e), Sim or LIVE; o.botAccount starts it on one, as if chosen).
import { OrderDesk, KEYS as V2_KEYS, allowedAccounts, onTickGrid } from './fake-orders.mjs';
import { createRequire } from 'node:module';
import { installGroups, GROUP_KEYS, GROUP_TYPES } from './fake-groups.mjs';   // 0.5.8: prop groups
const ENGINE = createRequire(import.meta.url)('../src/chart-engine.js');   // ChartBridgeCme is a port of the engine's CME calendar

export const SWITCHES = ['accountChecks', 'orderTypes', 'strategies', 'merge', 'cancelFromList', 'copier', 'bot'];
export const V3_ACCOUNTS = [
  { name: 'EVAL-A', sim: false, balance: 51240.5 }, { name: 'EVAL-B', sim: false, balance: 49870 },
  { name: 'FUNDED-C', sim: false, balance: 52010 }, { name: 'SIM-F1', sim: true, balance: 50000 },
  { name: 'SIM-F2', sim: true, balance: 50000 }, { name: 'Sim101', sim: true, balance: 100000 },
];
// quote-only markets (PROTOCOL.md "0.4.0 hardening and markets"): tick, point value, price format ("decimal", or "32nds" for
// ZN and ZB, as ChartBridge 0.4.0's hello says it); decimals only round the fake's prices (float noise), never on the wire;
// scale turns the sample feed (about 25,400) into a plausible price level. Sample data, never market data.
export const QUOTE_INSTR = {
  YM: { name: 'YM 12-26', tick: 1, pointValue: 5, scale: 1.817, priceFormat: 'decimal', decimals: 0 },
  RTY: { name: 'RTY 12-26', tick: 0.1, pointValue: 50, scale: 0.0964, priceFormat: 'decimal', decimals: 1 },
  GC: { name: 'GC 12-26', tick: 0.1, pointValue: 100, scale: 0.1554, priceFormat: 'decimal', decimals: 1 },
  SI: { name: 'SI 12-26', tick: 0.005, pointValue: 5000, scale: 0.001868, priceFormat: 'decimal', decimals: 3 },
  CL: { name: 'CL 12-26', tick: 0.01, pointValue: 1000, scale: 0.002439, priceFormat: 'decimal', decimals: 2 },
  '6E': { name: '6E 12-26', tick: 0.00005, pointValue: 125000, scale: 0.00004602, priceFormat: 'decimal', decimals: 5 },
  ZN: { name: 'ZN 12-26', tick: 0.015625, pointValue: 1000, scale: 0.004425, priceFormat: '32nds', decimals: 6 },
  ZB: { name: 'ZB 12-26', tick: 0.03125, pointValue: 1000, scale: 0.004621, priceFormat: '32nds', decimals: 5 },
};
for (const i of Object.values(QUOTE_INSTR)) i.quoteOnly = true;

/** A price as the page shows it (PROTOCOL.md "0.4.0 hardening and markets"): "32nds" is NinjaTrader's bond format, whole
 *  points, an apostrophe, the 32nds in two digits, and with a tick under 1/32 (ZN, 1/64) a third digit for the half:
 *  ZB 118.46875 is 118'15, ZN 104.109375 is 104'035. "decimal" shows the tick's decimals. */
export function formatPrice(p, priceFormat, tick) {
  if (priceFormat === '32nds') {
    const half = tick > 0 && tick < 1 / 32 - 1e-12, steps = Math.round(Math.abs(p) * (half ? 64 : 32));
    const whole = Math.floor(steps / (half ? 64 : 32)), rest = steps - whole * (half ? 64 : 32);
    const n32 = half ? Math.floor(rest / 2) : rest;
    return (p < 0 ? '-' : '') + whole + "'" + String(n32).padStart(2, '0') + (half ? (rest % 2 ? '5' : '0') : '');
  }
  const s = String(tick), i = s.indexOf('.');
  return p.toFixed(i < 0 ? 0 : s.length - i - 1);
}

/** The allocation rule (Order Strategies and Merge): q contracts over whole-percent shares, largest remainder, a tie
 *  to the later target, total exactly q. Returns one count per share (0 = that target is dropped). */
export function allocate(q, shares) {
  const raw = shares.map(s => q * s / 100), out = raw.map(x => Math.floor(x + 1e-9));
  let left = q - out.reduce((a, b) => a + b, 0);
  const order = raw.map((x, i) => ({ i, r: x - Math.floor(x + 1e-9) })).sort((a, b) => b.r - a.r || b.i - a.i);
  for (let k = 0; left > 0; k = (k + 1) % order.length, left--) out[order[k].i]++;
  return out;
}

// v3 keys (gate 8 extended); v2's for the rest
export const KEYS = Object.assign({}, V2_KEYS, {
  order: V2_KEYS.order.concat(['limitOffset', 'limitPrice', 'strategy']),
  cancel: V2_KEYS.cancel.concat(['from']),
  client: ['type', 'v'],
  accountTrade: ['type', 'cid', 'account', 'on'],
  accountArchive: ['type', 'cid', 'account', 'confirm'],
  accountUnarchive: ['type', 'cid', 'account'],                    // 0.5.1: Show
  merge: ['type', 'cid', 'account', 'root'],
  copierGet: ['type', 'cid'],
  copierSet: ['type', 'cid', 'leader', 'mode'],
  copierFollower: ['type', 'cid', 'account', 'on', 'qty', 'size', 'lossLimit'],
  copierRearm: ['type', 'cid'],
  copierFollowerRemove: ['type', 'cid', 'account'],               // 0.6.6 (WORK 2026-10-20)
  botMode: ['type', 'cid', 'mode'],
  botKill: ['type', 'cid', 'on'],
  botSeen: ['type', 'id', 'at'],
  botAnswer: ['type', 'cid', 'id', 'answer', 'at'],
  botRails: ['type', 'cid', 'size', 'maxTrades', 'maxLosses', 'dayLoss', 'dayProfit', 'root'],   // release 1 (1.6b): ChartBridgeBot.cs SetRails, all required
  botAccount: ['type', 'cid', 'account'],                          // Anthony 2026-10-07: the bot's account (ChartBridgeBot.cs SetAccount)
  // ChartBridge 0.5.0, the agent channel (contract AGENT_CHANNEL v1, section 7): flat keys only
  agentMode: ['type', 'cid', 'agent', 'mode'],
  agentKill: ['type', 'cid', 'agent', 'on'],
  agentSeen: ['type', 'agent', 'id', 'at'],
  agentAnswer: ['type', 'cid', 'agent', 'id', 'answer', 'at'],
  agentAccount: ['type', 'cid', 'agent', 'account', 'group', 'keepMode', 'league'],   // 0.6.0: group in place of account; 0.6.2: league (a league seat, Sim only)
  agentStandDownClear: ['type', 'cid', 'build', 'group'],   // 0.6.2 (SPEC CE-2): Anthony's Clear stand-down on the board
  agentRules: ['type', 'cid', 'agent', 'roots', 'maxQtyNQ', 'maxQtyMNQ', 'maxQtyES', 'maxQtyMES', 'entryFrom', 'entryUntil', 'flatAt', 'maxExpireSec', 'maxTrades', 'maxLosses', 'stopEntry'],   // 0.7.0: stopEntry (a page sends it only to ChartBridge 0.7.0 or later)
  // plan step 3.2 (Legion): Stop all automation and Kill all (no agent key), and "Flatten and turn him off" as one command
  agentStopAll: ['type', 'cid'],
  agentKillAllProp: ['type', 'cid'],
  agentFlattenOff: ['type', 'cid', 'agent'],
});
Object.assign(KEYS, GROUP_KEYS);   // 0.5.8: groupSave, groupDelete, accountGroup, accountLimits
export const STRATEGY_KEYS = ['name', 'stop', 'stopLimit', 't1', 't1Share', 't2', 't2Share', 't3', 't3Share', 'beAfter', 'bePlus', 'trailAfter', 'trailBy', 'trailStep', 'barTrail', 'barTrailOffset', 'barTrailType', 'barTrailSize', 'barTrailStart'];
export const BOOL_KEYS = { memberBench: ['benched'], accountTrade: ['on'], accountArchive: ['confirm'], copierFollower: ['on'], botKill: ['on'], agentKill: ['on'] };
const OPT_BOOL_KEYS = { agentAccount: ['league'], groupSave: ['noHedge'] };   // 0.6.7: noHedge optional in groupSave (check_groupSave asks it of an older ChartBridge)   // 0.6.2: true or false when present
export const BOT_KEYS = {
  botHello: ['type', 'name'], beat: ['type'], withdraw: ['type', 'id', 'reason'], flatten: ['type'],
  signal: ['type', 'id', 'action', 'side', 'kind', 'price', 'stopTicks', 'targetTicks', 'reason'],
};
const BOT_NONE_WHY = 'the bot\'s account is None: no bot entries until an account is chosen on the Bot tab';   // ChartBridge 0.5.7
export const AGENT_PAGE_TYPES = ['agentMode', 'agentKill', 'agentSeen', 'agentAnswer', 'agentAccount', 'agentRules', 'agentStandDownClear', 'agentStopAll', 'agentKillAllProp', 'agentFlattenOff'];
const V3_TYPES = GROUP_TYPES.concat(['accountTrade', 'accountArchive', 'accountUnarchive', 'merge', 'copierGet', 'copierSet', 'copierFollower', 'copierRearm', 'copierFollowerRemove', 'botMode', 'botKill', 'botSeen', 'botAnswer', 'botRails', 'botAccount']).concat(AGENT_PAGE_TYPES);
const SWITCH_OF = { accountTrade: 'accountChecks', accountArchive: null, accountUnarchive: null, merge: 'merge', copierGet: 'copier', copierSet: 'copier', copierFollower: 'copier', copierRearm: 'copier', copierFollowerRemove: 'copier', botMode: 'bot', botKill: 'bot', botSeen: 'bot', botAnswer: 'bot', botRails: 'bot', botAccount: 'bot' };

const isInt = v => typeof v === 'number' && Number.isInteger(v);
const BOT_SIBLING = { MNQ: 'NQ', NQ: 'MNQ', MES: 'ES', ES: 'MES' };   // ChartBridgeBot.cs Sibling
/* release 1 (1.6b): the bot's size is capped only by the hard ceiling (ChartBridgeAgents.HardCeiling), and the rails a made-up PC
   already set (the fake starts with them; botRails: null in the options starts with none set, as a fresh ChartBridge does) */
const BOT_CEILING = { NQ: 2, ES: 2, MNQ: 20, MES: 20 };
const BOT_RAILS_SET = { size: 1, maxTrades: 5, maxLosses: 3, dayLoss: 500, dayProfit: 500 };
const BOT_RAIL_WORDS = { size: 'the size', maxTrades: 'the trades a day', maxLosses: 'the losing trades a day', dayLoss: 'the day\'s loss stop', dayProfit: 'the day\'s profit stop' };
const BOT_MONEY = v => typeof v === 'number' && isFinite(v) && v > 0 && v <= 1000000 && Math.round(v * 100) === v * 100;
const WORKING = new Set(['working', 'partFilled']);
const isWorking = o => WORKING.has(o.state);
const isLeg = o => o.role === 'stop' || o.role === 'target';
const fmt = p => (p < 0 ? '-' : '') + Math.abs(p).toFixed(2).replace(/\B(?=(\d{3})+(?!\d))/g, ',');

/** Strict keys and value shapes for a v3 page message (gate 8 extended), or null when fine. text: the raw message. */
export function checkKeysV3(m, text) {
  if (text !== undefined && /\\/.test(text)) return 'The message has a backslash escape.';
  const allowed = KEYS[m.type];
  if (!allowed) return 'Unknown message type ' + m.type + '.';
  for (const k of Object.keys(m)) if (!allowed.includes(k) && !(m.type === 'flatten' && k === 'bracket') && !((m.type === 'groupPreview' || m.type === 'groupOrder') && k === 'strategy')) return 'Unknown key "' + k + '" in ' + m.type + '.';
  for (const [k, v] of Object.entries(m)) {
    if (v !== null && typeof v === 'object' && !(m.type === 'order' && (k === 'bracket' || k === 'strategy')) && !((m.type === 'groupPreview' || m.type === 'groupOrder') && (k === 'bracket' || k === 'strategy'))) return 'The message has an unexpected nested object or list.';
    if (typeof v === 'boolean' && !(BOOL_KEYS[m.type] || []).includes(k) && !(OPT_BOOL_KEYS[m.type] || []).includes(k)) return k + ' cannot be true or false.';
    if (typeof v === 'string' && v.length > 200) return k + ' is over 200 characters.';
  }
  for (const k of BOOL_KEYS[m.type] || []) if (typeof m[k] !== 'boolean') return k + ' must be true or false.';
  for (const k of OPT_BOOL_KEYS[m.type] || []) if (m[k] !== undefined && typeof m[k] !== 'boolean') return k + ' must be true or false.';
  if (m.bracket !== undefined && m.strategy !== undefined) return m.type === 'groupPreview' || m.type === 'groupOrder' ? 'bracket and strategy on one order are refused: send one of them' : 'An order takes a bracket or a strategy, not both.';   // 0.6.5: a group entry in ChartBridge's own words
  if (m.strategy !== undefined) {
    const s = m.strategy;
    if (s === null || typeof s !== 'object' || Array.isArray(s)) return 'A strategy must be one flat object.';
    for (const [k, v] of Object.entries(s)) {
      if (!STRATEGY_KEYS.includes(k)) return 'Unknown key "' + k + '" in strategy.';
      if (v !== null && typeof v === 'object') return 'A strategy must be one flat object.';
    }
  }
  if (m.bracket !== undefined && m.bracket !== null && typeof m.bracket === 'object' && !Array.isArray(m.bracket))
    for (const k of Object.keys(m.bracket)) if (k !== 'stop' && k !== 'target') return 'Unknown key "' + k + '" in bracket.';
  if (m.cid !== undefined && typeof m.cid !== 'string') return 'cid must be a string.';
  return null;
}

/** A strategy's rule check (PROTOCOL.md "Order Strategies"), or null. */
export function checkStrategy(s, maxB) {
  const whole = (k, min) => { const v = s[k]; if (!isInt(v) || v < min) return k + ' must be a whole number of ' + min + ' or more.'; if (maxB > 0 && v > maxB && !/Share$/.test(k)) return k + ' must be at most ' + maxB + ' (maxBracketTicks in config.txt).'; return null; };
  if (typeof s.name !== 'string' || !s.name.trim() || s.name.length > 40) return 'The strategy needs a name of 1 to 40 characters.';
  let why = whole('stop', 1); if (why) return why;
  if (s.stopLimit !== undefined && s.stopLimit !== null && (why = whole('stopLimit', 0))) return why;
  let n = 0, sum = 0;
  for (const i of [1, 2, 3]) {
    const t = s['t' + i], sh = s['t' + i + 'Share'];
    if (t === undefined && sh === undefined) continue;
    if (n !== i - 1) return 't' + i + ' needs t' + (i - 1) + '.';
    if ((why = whole('t' + i, 1))) return why;
    if (!isInt(sh) || sh < 1 || sh > 100) return 't' + i + 'Share must be a whole percent from 1 to 100.';
    n = i; sum += sh;
  }
  if (n && sum !== 100) return 'The target shares add up to ' + sum + '; they must add up to 100.';
  if ((s.beAfter === undefined) !== (s.bePlus === undefined)) return 'beAfter and bePlus go together.';
  if (s.beAfter !== undefined) {
    if ((why = whole('beAfter', 1)) || (why = whole('bePlus', 0))) return why;
    if (s.bePlus >= s.beAfter) return 'bePlus must be below beAfter.';
  }
  const tr = ['trailAfter', 'trailBy', 'trailStep'].filter(k => s[k] !== undefined).length;
  if (tr !== 0 && tr !== 3) return 'trailAfter, trailBy and trailStep go together.';
  if (tr) for (const k of ['trailAfter', 'trailBy', 'trailStep']) if ((why = whole(k, 1))) return why;
  // next build: the bar trail (ChartBridgeStrategies.cs ParseStrategy). The fake takes it and keeps its stop where it is: the
  // bar trail's moves (1 minute bars, at a close) are checked in the C# harness (check/StrategiesHarness.cs), not here.
  const hn = s.barTrail !== undefined, ho = s.barTrailOffset !== undefined;
  if (hn && (!isInt(s.barTrail) || s.barTrail < 1 || s.barTrail > 50)) return 'barTrail must be a whole number of bars from 1 to 50.';
  if (ho && (!isInt(s.barTrailOffset) || s.barTrailOffset < 0 || s.barTrailOffset > 100)) return 'barTrailOffset must be a whole number of ticks from 0 to 100.';
  if (hn !== ho) return 'barTrail and barTrailOffset go together.';
  if (hn && maxB > 0 && s.barTrailOffset > maxB) return 'barTrailOffset must be at most ' + maxB + ' (maxBracketTicks in config.txt).';
  if (hn && tr) return 'barTrail and trailAfter are refused together: one trail per strategy.';
  // Anthony 2026-11-01: the bar kind and the start (ParseStrategy's rules)
  const ht = s.barTrailType !== undefined, hz = s.barTrailSize !== undefined, hst = s.barTrailStart !== undefined;
  if ((ht || hz || hst) && !hn) return 'barTrailType, barTrailSize and barTrailStart need barTrail.';
  if (ht && s.barTrailType !== 'minute' && s.barTrailType !== 'range') return 'barTrailType must be "minute" or "range".';
  if (hz && !isInt(s.barTrailSize)) return 'barTrailSize must be a whole number.';
  if (ht !== hz) return 'barTrailType and barTrailSize go together.';
  if (ht && s.barTrailType === 'minute' && ![1, 2, 3, 4, 5, 6, 10, 12, 15, 20, 30, 60].includes(s.barTrailSize)) return 'barTrailSize for minute bars must be 1, 2, 3, 4, 5, 6, 10, 12, 15, 20, 30 or 60.';
  if (ht && s.barTrailType === 'range' && (s.barTrailSize < 1 || s.barTrailSize > 400)) return 'barTrailSize for range bars must be a whole number of ticks from 1 to 400.';
  if (hst && (!isInt(s.barTrailStart) || s.barTrailStart < 0 || s.barTrailStart > 2000)) return 'barTrailStart must be a whole number of ticks from 0 to 2000.';
  if (hst && maxB > 0 && s.barTrailStart > maxB) return 'barTrailStart must be at most ' + maxB + ' (maxBracketTicks in config.txt).';
  return null;
}
export const targetsOf = s => [1, 2, 3].filter(i => s['t' + i] !== undefined).map(i => ({ ticks: s['t' + i], share: s['t' + i + 'Share'] }));

export class OrderDeskV3 extends OrderDesk {
  /** extra options: switches {accountChecks, ...} (each on unless false: config.txt's off line), accountList [{name, sim,
   *  balance}], quoteRoots [roots], botRoot, graceMs (Gone after this long, default 10000), ownOrigin. */
  constructor(o) {
    super(o);
    this.sw = Object.fromEntries(SWITCHES.map(k => [k, !(o.switches && o.switches[k] === false)]));   // Anthony 2026-10-07: on by default
    this.graceMs = o.graceMs === undefined ? 10000 : o.graceMs;
    this.refuseFlatOff = new Map(); this.flatOffNoFill = false;   // plan step 3.2, the R12 delta X2: test controls only
    this.personalName = typeof o.personal === 'string' ? o.personal : '';   // 1.51.0 (ChartBridge 0.6.16, made up): the one personal account
    this.botConfigRoot = o.botRoot || 'MNQ';   // config.txt botRoot
    this.botRoot = this.botConfigRoot;          // the root in force: botRoot, or its micro or mini set from the page (bot-rails.txt)
    this.acct = new Map();
    const pre = allowedAccounts(this.config.tradeAccounts, (o.accountList || []).map(a => a.name));   // first start: tradeAccounts pre-checked
    for (const a of o.accountList || []) this.acct.set(a.name, { name: a.name, sim: !!a.sim, connection: 'connected', since: this.now(), trade: pre.includes(a.name),
      state: 'active', goneWhy: null, goneSince: null, archivedAt: null, balance: a.balance || 0, realized: 0, drawdown: a.drawdown === undefined ? null : a.drawdown });
    this.log = [];                 // accounts.log, copier.log and merges, as lines
    this.managed = new Map();      // entry id -> { entry, s, pairs, best, state, text }
    this.merges = { ok: 0, restored: 0, failed: 0, refused: 0, lastAtUtcMs: null };
    this.mergedSets = new Map();   // 'account|root' -> { stopId, targetIds } for a multi-target merge
    this.copier = { leader: 'Sim101', mode: 'executions', armed: false, standDownWhy: 'ChartBridge started: press Re-arm', followers: new Map(), drops: [], decisions: 0, skipped: 0, standDowns: 0, leaderMs: [] };
    this.botAccount = o.botAccount || null;      // the bot's account (botAccount; bot-account.txt); null is None (0.5.7: nothing trades until chosen)
    const rails = o.botRails === null ? { size: null, maxTrades: null, maxLosses: null, dayLoss: null, dayProfit: null } : Object.assign({}, BOT_RAILS_SET, o.botRails || {});
    this.bot = { connected: false, simulated: false, name: null, mode: 'shadow', killed: false, standDown: null, trades: 0, losses: 0, lastBeat: 0, lastSignal: null, conn: null, ...rails, dayStop: null,
      proposals: new Map(), signals: [], stats: { signals: 0, proposals: 0, answered: 0, notAnswered: 0, placed: 0, refused: 0, heartbeatLost: 0 } };
    this.agentsInit(o);
    this.groupsInit(o);   // 0.5.8
    this.refreshAccounts();
  }

  /* ---------------- accounts (PROTOCOL.md "Accounts") */
  watched(name) { const a = this.acct.get(name); return !!a && a.state !== 'archived'; }
  connected(name) { const a = this.acct.get(name); return !!a && a.connection === 'connected'; }
  /** gate 2 for entries */
  refreshAccounts() {
    if (!this.sw.accountChecks) { this.accounts = allowedAccounts(this.config.tradeAccounts, [...this.acct.keys()]); return; }
    this.accounts = [...this.acct.values()].filter(a => a.trade && a.state === 'active' && a.connection === 'connected').map(a => a.name);
  }
  /** gate 2 for exits: watched, Connected, not Backtest or Playback (closing always works) */
  exitAllowed(name) { return this.accounts.includes(name) || (this.watched(name) && this.connected(name) && name !== 'Backtest' && !/^Playback/i.test(name)); }
  logLine(file, who, what) { this.log.push({ file, at: new Date(this.now()).toISOString(), who, what }); if (this.log.length > 500) this.log.shift(); }
  setConnection(name, connection) {
    const a = this.acct.get(name); if (!a || a.connection === connection) return;
    a.connection = connection; a.since = this.now();
    a.badSince = null;
    if (connection === 'connected' && a.state === 'gone') {   // 0.4.2: back with whatever checkmark it had
      a.state = 'active'; a.goneWhy = null; a.goneSince = null; this.logLine('accounts', name, 'active again: ' + (a.trade ? 'checked: entries are taken again' : 'not checked for trading'));
      this.broadcastV3({ type: 'status', level: 'info', text: name + ' is back (connected): ' + (a.trade ? 'its checkmark is kept, entries are taken again' : 'it is not checked for trading') });
    }
    if (connection !== 'connected') this.copierDrop(name);
    this.refreshAccounts(); this.sendAccounts();
  }
  /** every second (and in tests): the 10 s grace, then Gone; the checkmark is kept and NinjaTrader's drawdown never counts (0.4.2) */
  checkGone() {
    const t = this.now();
    for (const a of this.acct.values()) {
      if (a.state !== 'active') continue;
      const why = a.connection !== 'connected' ? (a.connection === 'disabled' ? 'disabled' : 'disconnected') : null;
      if (!why) { a.badSince = null; continue; }
      if (a.badSince == null) a.badSince = a.since;   // the grace runs from the connection change
      if (t - a.badSince < this.graceMs) continue;
      a.state = 'gone'; a.goneWhy = why; a.goneSince = t;   // the checkmark is kept (0.4.2)
      this.logLine('accounts', a.name, 'gone: ' + why + (a.trade ? '; the checkmark is kept: entries wait until it is back' : ''));
      this.broadcastV3({ type: 'status', level: 'warn', text: a.name + ' is gone (' + why + ' for ' + Math.round(this.graceMs / 1000) + ' s): entries wait until it is back' + (a.trade ? '; its checkmark is kept' : '') });
      this.refreshAccounts(); this.sendAccounts();
    }
  }
  room(a) { return a.drawdown === null ? null : +(a.drawdown + Math.min(0, this.pnl(a.name).today)).toFixed(2); }
  pnl(name) {
    const a = this.acct.get(name); let unreal = 0;
    for (const [k, p] of this.positions) {
      const [acc, root] = k.split('|'); if (acc !== name || !p.qty || !this.instruments[root]) continue;
      unreal += (this.last[root] - p.avgPrice) * p.qty * this.instruments[root].pointValue;
    }
    return { realized: +a.realized.toFixed(2), unrealized: +unreal.toFixed(2), today: +(a.realized + unreal).toFixed(2) };
  }
  accountMsg058(a) {
    const p = this.pnl(a.name), positions = [];
    for (const [k, x] of this.positions) { const [acc, root] = k.split('|'); if (acc === a.name && x.qty) positions.push({ root, name: this.instruments[root].name, qty: x.qty, avgPrice: x.avgPrice }); }
    const off = a.connection !== 'connected' ? 'the account is not connected' : null, room = this.room(a);
    return { name: a.name, sim: a.sim, connection: a.connection === 'disabled' ? 'disconnected' : a.connection, trade: this.sw.accountChecks ? a.trade : this.accounts.includes(a.name),
      tradable: this.config.trading && this.accounts.includes(a.name), state: a.state, goneWhy: a.goneWhy, goneSince: a.goneSince,
      balance: +(a.balance + p.realized).toFixed(2), pnlToday: p.today, realizedToday: p.realized, unrealized: p.unrealized, positions,
      roomDrawdown: off ? null : room, roomDrawdownWhy: off || (room === null ? 'NinjaTrader does not report a trailing drawdown for this account' : null),
      roomDailyLoss: null, roomDailyLossWhy: off || 'NinjaTrader does not report a daily loss limit for this account',
      canHide: this.hideWhy(a) === null, hideWhy: this.hideWhy(a) };
  }
  accountMsg(a) { return Object.assign(this.groupFields(a, this.accountMsg058(a)), { unserved: (a.unserved || []).slice() }); }   // 0.5.8: the group fields (test/fake-groups.mjs); 0.6.6: unserved (made-up contract names)
  /** ChartBridge 0.5.1's Hide rule (ChartBridgeAccounts.HideRefusal): flat, no working orders, not the bot's or the copier's */
  hideWhy(a) {
    if (!this.sw.accountChecks) return 'accountChecks is off';
    const busy = [...this.positions].some(([k, p]) => k.split('|')[0] === a.name && p.qty) || [...this.orders.values()].some(o => o.account === a.name && isWorking(o));
    if (busy) return a.name + ' has a position or working orders: only a flat account can be hidden (exits always work)';
    if (a.name === this.botAccount) return a.name + " is the bot's account (the Bot tab): it cannot be hidden";
    if (a.name === this.copier.leader) return a.name + " is the copier's leader: it cannot be hidden";
    if (this.copier.followers.has(a.name)) return a.name + ' is a copier follower: it cannot be hidden';
    const ag = this.chosenAgentOf && this.agents && this.chosenAgentOf(a.name);
    if (ag) return a.name + ' is agent ' + ag.id + "'s account (the Agent tab): it cannot be hidden";
    return null;
  }
  accountsMsg() {
    /* 0.6.10: an account NinjaTrader no longer lists (a.unlisted, /test/unlist-account) is not in the list; it is in notListed.
       1.51.0: with --personal=<name>, ChartBridge 0.6.16's flags: personalNamed, that account personal, every other live one prop */
    const p = this.personalName, flags = a => (p ? Object.assign(a, { personal: a.name === p, prop: !a.sim && a.name !== p }) : a);
    return Object.assign(p ? { personalNamed: true } : {}, { type: 'accounts', list: [...this.acct.values()].filter(a => a.state !== 'archived' && !a.unlisted).sort((x, y) => x.name < y.name ? -1 : 1).map(a => flags(this.accountMsg(a))),
      archived: [...this.acct.values()].filter(a => a.state === 'archived').map(a => ({ name: a.name, at: a.archivedAt })),
      notListed: [...this.acct.values()].filter(a => a.state !== 'archived' && a.unlisted).map(a => ({ name: a.name, trade: !!a.trade, lastConnected: a.since || null })) });
  }
  /** to v3 pages from the own origin, signed in or not */
  sendAccounts() { const m = this.accountsMsg(); for (const c of this.conns()) if (c.v3 && c.origin === this.origin()) this.send(c, m); if (this.gr) this.sendGroups(); }
  broadcastV3(msg) { for (const c of this.conns()) if (c.authed && c.v3) this.send(c, msg); }

  /** the page's `client` message */
  client(conn, m) {
    if (m.v !== 3 || Object.keys(m).some(k => k !== 'type' && k !== 'v')) return this.send(conn, { type: 'status', level: 'warn', text: 'ChartBridge refused a client message: v must be 3' });
    conn.v3 = true;
    if (conn.origin === this.origin()) this.send(conn, this.accountsMsg());
    if (conn.origin === this.origin() && this.gr.on) this.send(conn, this.groupsMsg());   // 0.5.8
  }

  /* ---------------- connection and auth: v3 pages see every watched account */
  tradingMsg(conn) {
    const m = super.tradingMsg(conn);
    if (conn.v3 && m.enabled) m.switches = Object.assign({}, this.sw);
    return m;
  }
  visible(account, conn) { return conn.v3 ? this.watched(account) : this.accounts.includes(account); }
  auth(conn, token) {
    const out = [];
    const send0 = this.send; this.send = (c, msg) => out.push(msg);
    try { super.auth(conn, token); } finally { this.send = send0; }
    /* a v3 page's snapshot covers every watched account: the positions of the accounts that are not trade accounts go right after
       the trade accounts' ones, and the orders list counts them all (ChartBridge 0.5.7: positions) */
    const extra = [];
    if (conn.authed && conn.v3) for (const [k, p] of this.positions) { const [account, root] = k.split('|'); if (p.qty && this.watched(account) && !this.accounts.includes(account)) extra.push({ type: 'position', account, root, qty: p.qty, avgPrice: p.avgPrice }); }
    let lastPos = -1;
    out.forEach((m, i) => { if (m.type === 'position') lastPos = i; else if (m.type === 'orders' && lastPos < 0) lastPos = i; });
    out.forEach((msg, i) => {
      if (msg.type === 'orders' && conn.v3) { msg.list = [...this.orders.values()].filter(o => isWorking(o) && this.watched(o.account) && this.instruments[o.root]).map(o => this.orderMsg(o, true)); msg.positions += extra.length; }
      this.send(conn, msg);
      if (i === lastPos) for (const m of extra) this.send(conn, m);
    });
    if (!conn.authed || !conn.v3) return;
    for (const x of this.managed.values()) this.send(conn, this.managedMsg(x));
    if (this.sw.copier) this.send(conn, this.copierMsg());
    if (this.sw.bot) this.send(conn, this.botMsg());
    this.agentsOnAuth(conn);                     // 0.5.0: every agent's state, its open proposals, last 200 notes and 50 plans
  }
  orderMsg(o, v3) {
    const m = super.orderMsg(o);
    if (o.kind === 'stopLimit' && o.limitPrice !== undefined) m.limitPrice = o.limitPrice;
    /* as ChartBridge 0.4.0 built it: `by` for a strategy's entry and legs (ChartBridgeStrategies.cs V3OrderFields, every
       page while strategies is on); review 2: on a v3 page only, `by: "bot"` for a bot entry and the legs the bot channel
       follows, `by: "copier"` for an order the copier placed on a follower (ChartBridgeV3.OrderBy via ChartBridgeAccounts.ForPage;
       an order that already says `by` keeps it). Merge marks nothing. `tradable` to a v3 page only. */
    if (o.by === 'strategy') m.by = o.by;
    else if (v3 && this.agentOfOrder(o)) {
      m.by = 'agent:' + this.agentOfOrder(o);   // 0.5.0: an agent's entry and its legs
      const plan = this.agentPlanOfOrder(o);    // 0.5.7: and the plan it came from (ChartBridgeAgents.PlanIdField)
      if (plan) m.planId = plan;
    }
    else if (v3 && this.isBotOrder(o)) m.by = 'bot';
    else if (v3 && (o.copier || o.by === 'copier')) m.by = 'copier';
    if (o.bucket && o.by === 'strategy') m.bucket = o.bucket;
    if (v3) m.tradable = this.accounts.includes(o.account);
    return m;
  }
  emitOrder(o) {
    if (!this.instruments[o.root] || this.instruments[o.root].quoteOnly) return;
    const msg = this.orderMsg(o), msg3 = this.orderMsg(o, true);
    for (const c of this.conns()) if (c.authed && this.visible(o.account, c)) this.send(c, c.v3 ? msg3 : msg);
    if (this.bot.conn && this.isBotOrder(o)) this.send(this.bot.conn, msg);     // the bot sees its own orders only
    const ag = this.agentOfOrder(o), a = ag ? this.agents.get(ag) : null;
    if (a && a.conn) this.send(a.conn, this.agentOrderMsg(o));                   // an agent sees its own orders only (with orderName)
  }
  isBotOrder(o) { return o.by === 'bot' || (o.parent && (this.orders.get(o.parent) || {}).by === 'bot'); }
  /** an order placed in NinjaTrader itself: not ChartBridge's (an agent's exec of it carries cbId null) */
  placeElsewhere(f) { return super.placeElsewhere(Object.assign({ elsewhere: true }, f)); }

  /* ---------------- page to server */
  handle(conn, m, text) {
    const ref = {};
    if (typeof m.cid === 'string') ref.cid = m.cid;
    if (typeof m.id === 'string') ref.id = m.id;
    if (m.type === 'botSeen') { const why = this.blocked(conn) || checkKeysV3(m, text) || this.check_botSeen(m); if (why) this.send(conn, Object.assign({ type: 'reject' }, ref, { reason: why })); else this.do_botSeen(m); return !why; }
    let why = this.checkAction(conn) || (GROUP_TYPES.includes(m.type) && !this.gr.on ? 'Unknown message type ' + m.type + '.' : null) || (this.gr && this.gr.on && !this.gr.perMember ? this.groupOldKeys(m) : null) || checkKeysV3(m, text);   // 0.6.5: groupRules false is a ChartBridge 0.5.8 to 0.6.4
    if (!why && V3_TYPES.includes(m.type) && SWITCH_OF[m.type] && !this.sw[SWITCH_OF[m.type]]) why = m.type + ' is off (' + SWITCH_OF[m.type] + ' = off in config.txt).';
    if (!why && (m.type === 'accountArchive' || m.type === 'accountUnarchive') && !this.sw.accountChecks) why = m.type + ' is off (accountChecks = off in config.txt).';
    if (!why && AGENT_PAGE_TYPES.includes(m.type)) why = this.agentPageCheck(m);
    if (!why) why = this['check_' + m.type](m);
    if (why) { this.send(conn, Object.assign({ type: 'reject' }, ref, { reason: why })); if (m.type === 'merge') this.merges.refused++; return false; }
    this['do_' + m.type](m, conn);
    return true;
  }
  /** ChartBridge 0.4.0's one early check (PROTOCOL.md "Quote-only markets"), with its exact words */
  quoteOnly(root) { return this.instruments[root] && this.instruments[root].quoteOnly ? root + ' is quote only: ChartBridge shows its prices on the Quote board and refuses every order for it (quoteRoots in config.txt)' : null; }
  checkEntryAccount(account) {
    if (this.sw.accountChecks && this.acct.has(account) && !this.accounts.includes(account)) {
      const a = this.acct.get(account);
      return a.state === 'gone' ? account + ' is gone: entries wait until it is back (its checkmark is kept).' : a.connection !== 'connected' ? account + ' is not connected.' : account + ' is not checked for trading (the Accounts tab).';
    }
    return null;
  }
  check_order(m) {
    const q = this.quoteOnly(m.root); if (q) return q;
    const e = this.checkEntryAccount(m.account); if (e) return e;
    const lock = this.agentLockFor(m.account, m.root, this._orderSource || 'page', m); if (lock) return lock;   // 0.5.0: the owner lock (section 6)
    const grp = this.groupEntryCheck(m); if (grp) return grp;   // 0.5.8: one direction per group (G3 a)
    if ((m.kind === 'stopLimit' || m.kind === 'mit') && !this.sw.orderTypes) return 'Stop-limit and MIT orders are off (orderTypes = off in config.txt).';
    if (m.strategy !== undefined && !this.sw.strategies) return 'Order Strategies are off (strategies = off in config.txt).';
    if ((m.limitOffset !== undefined || m.limitPrice !== undefined) && m.kind !== 'stopLimit') return 'limitOffset and limitPrice go on a stopLimit order only.';
    if (this.sw.copier && this.copier.armed && m.account === this.copier.leader && [...this.copier.followers.values()].some(f => f.on)) {
      const st = m.strategy ? m.strategy.stop : m.bracket ? m.bracket.stop : 0;
      if (!(st > 0)) return 'The copier needs a stop on every leader entry.';
    }
    const base = Object.assign({}, m, { kind: m.kind === 'stopLimit' ? 'stop' : m.kind === 'mit' ? 'limit' : m.kind });
    delete base.limitOffset; delete base.limitPrice; delete base.strategy;
    if (m.strategy !== undefined) {
      const why = m.strategy && typeof m.strategy === 'object' ? checkStrategy(m.strategy, this.config.maxBracketTicks) : 'A strategy must be one flat object.';
      if (why) return why;
      base.bracket = { stop: m.strategy.stop, target: 0 };
    }
    const v2 = super.check_order(base);
    if (v2) return v2.replace('Kind must be market, limit or stop.', 'Kind must be market, limit, stop, stopLimit or mit.');
    if (m.kind === 'mit' && m.price === this.last[m.root]) return 'An MIT at the last price would trigger at once; use a market order.';
    if (m.kind === 'stopLimit') {
      const tick = this.instruments[m.root].tick, buy = m.side === 'buy';
      if ((m.limitOffset === undefined) === (m.limitPrice === undefined)) return 'A stopLimit needs exactly one of limitOffset or limitPrice.';
      if (m.limitOffset !== undefined) {
        if (!isInt(m.limitOffset) || m.limitOffset < 0) return 'limitOffset must be a whole number of ticks, 0 or more.';
        if (this.config.maxBracketTicks > 0 && m.limitOffset > this.config.maxBracketTicks) return 'limitOffset must be at most ' + this.config.maxBracketTicks + ' (maxBracketTicks in config.txt).';
      } else {
        if (typeof m.limitPrice !== 'number' || !onTickGrid(m.limitPrice, tick)) return 'limitPrice is not on the ' + m.root + ' tick grid (' + tick + ').';
        if (buy ? m.limitPrice < m.price : m.limitPrice > m.price) return 'A ' + m.side + ' stop-limit\'s limit must be at or ' + (buy ? 'above' : 'below') + ' its stop.';
      }
    }
    return null;
  }
  do_order(m) {
    if (m.kind !== 'stopLimit' && m.kind !== 'mit' && !m.strategy) return super.do_order(m);
    const o = this.newOrder({ cid: m.cid, account: m.account, root: m.root, side: m.side, kind: m.kind, qty: m.qty, price: m.kind === 'market' ? null : m.price, role: 'entry', fromPage: true });
    if (m.kind === 'stopLimit') {
      const tick = this.instruments[m.root].tick, off = m.limitOffset !== undefined ? m.limitOffset : Math.round(Math.abs(m.limitPrice - m.price) / tick);
      o.limitOffset = off; o.limitPrice = +(m.price + (m.side === 'buy' ? 1 : -1) * off * tick).toFixed(10);
    }
    if (m.strategy) { o.strategy = Object.assign({}, m.strategy); o.bracket = { strategy: true }; o.by = 'strategy'; this.managed.set(o.id, { entry: o, s: o.strategy, pairs: [], best: null, state: 'waiting', text: null }); }
    else { const b = m.bracket; o.planned = { stopTicks: b && b.stop > 0 ? b.stop : null, targetTicks: b && b.target > 0 ? b.target : null }; }
    this.emitOrder(o);
    if (o.strategy) this.broadcastV3(this.managedMsg(this.managed.get(o.id)));
    this.matchOne(o, this.last[o.root], true);
  }
  check_change(m) {
    const o = this.orders.get(m.id);
    if (o && this.quoteOnly(o.root)) return this.quoteOnly(o.root);
    if (o && isWorking(o) && !this.accounts.includes(o.account)) {
      if (o.role === 'entry' || !this.exitAllowed(o.account)) return 'No working order ' + m.id + '.';
      return this.checkPrice(o.root, o.side, o.kind === 'limit' ? 'limit' : 'stop', m.price);
    }
    if (o && isWorking(o) && (o.kind === 'mit' || (o.kind === 'stopLimit' && o.limitOffset !== undefined))) return this.checkPrice(o.root, o.side, o.kind === 'mit' ? 'limit' : 'stop', m.price);
    return super.check_change(m);
  }
  do_change(m) {
    const o = this.orders.get(m.id);
    o.price = m.price;
    if (o.kind === 'stopLimit' && o.limitOffset !== undefined) o.limitPrice = +(m.price + (o.side === 'buy' ? 1 : -1) * o.limitOffset * this.instruments[o.root].tick).toFixed(10);
    this.emitOrder(o);
    if (o.role === 'stop') this.copierFollowStop(o);
    this.matchOne(o, this.last[o.root], true);
  }
  check_plan(m) {
    const o = this.orders.get(m.id);
    if (o && o.agentId && (m.stopTicks === null || m.stopTicks === 0 || m.targetTicks === null || m.targetTicks === 0)) return 'an agent\'s entry always has a stop and a target';   // 0.5.0 (lead's default)
    if (o && o.strategy) return 'A strategy entry has no planned stop and target to change; cancel it and place it again.';
    if (o && isWorking(o) && !this.accounts.includes(o.account)) return 'No working order ' + m.id + '.';
    return super.check_plan(m);
  }
  check_cancel(m) {
    const o = this.orders.get(m.id);
    if (m.from !== undefined && m.from !== 'list') return 'from must be "list".';
    if (m.from === 'list' && !this.sw.cancelFromList) return 'Cancel from the Working orders tab is off (cancelFromList = off in config.txt).';
    if (!o || !isWorking(o) || !this.watched(o.account) || !this.instruments[o.root] || this.instruments[o.root].quoteOnly) return 'No working order ' + m.id + '.';
    if (!this.exitAllowed(o.account)) return 'No working order ' + m.id + '.';
    return null;
  }
  check_flatten(m) {
    const q = this.quoteOnly(m.root); if (q) return q;
    if (!this.exitAllowed(m.account)) return 'Account ' + m.account + ' is not allowed to trade (tradeAccounts in config.txt).';
    if (!this.instruments[m.root]) return m.root + ' is not an instrument ChartBridge serves.';
    if (!(this.last[m.root] > 0)) return 'No last price for ' + m.root + ' yet.';
    return null;
  }
  do_flatten(m) { this.mergedSets.delete(m.account + '|' + m.root); super.do_flatten(m); }
  /* release 1 (1.6c): Cut half, an exit (the exit side of gate 2), refused on an agent's pair, as ChartBridge */
  check_cutHalf(m) {
    const why = this.check_flatten(m); if (why) return why;
    const owner = String((typeof this.ownerOf === 'function' && this.ownerOf(m.account, m.root)) || '');
    if (owner.startsWith('agent:')) return 'Cut half: ' + m.root + ' ' + m.account + ' belongs to agent ' + owner.slice(6) + ' (its stop and target are the agent\'s); use Flatten, or a market exit';
    return super.check_cutHalf(m);
  }

  check_accountTrade(m) {
    const a = this.acct.get(m.account);
    if (!a || a.state === 'archived') return 'No account ' + m.account + '.';
    if (!m.on) return null;
    if (a.name === 'Backtest' || /^Playback/i.test(a.name)) return a.name + ' can never trade.';
    if (a.state === 'gone') return a.name + ' is gone (' + a.goneWhy + '); it can be checked once it is back.';
    if (a.connection !== 'connected') return a.name + ' is not connected.';
    return null;
  }
  do_accountTrade(m) {
    const a = this.acct.get(m.account); a.trade = m.on;
    this.logLine('accounts', a.name, (m.on ? 'checked' : 'unchecked') + ' by the page');
    this.refreshAccounts(); this.sendAccounts();
    const t = { type: 'trading' };
    for (const c of this.conns()) if (c.authed) this.send(c, Object.assign(this.tradingMsg(c), t));
  }
  check_accountArchive(m) {
    const a = this.acct.get(m.account);
    if (!a || a.state === 'archived') return 'No account ' + m.account + '.';
    if (m.confirm !== true) return 'Archive needs confirm: true.';
    return this.hideWhy(a);   // 0.5.1: any flat account, Gone or not
  }
  do_accountArchive(m) {
    const a = this.acct.get(m.account); a.state = 'archived'; a.archivedAt = this.now(); a.trade = false;
    this.copier.followers.delete(a.name);
    if (this.gr && this.gr.members.has(a.name)) { this.gr.members.delete(a.name); this.gr.benched.delete(a.name); this.gr.own.delete(a.name); this.gr.peaks.delete(a.name); }   // 0.6.10: Hide leaves the group
    this.logLine('accounts', a.name, 'archived by the page');
    this.refreshAccounts(); this.sendAccounts();
  }
  check_accountUnarchive(m) {
    const a = this.acct.get(m.account);
    if (!a) return 'no account ' + m.account;
    return a.state === 'archived' ? null : a.name + ' is not archived';
  }
  /** 0.5.1 Show: back, active and unchecked */
  do_accountUnarchive(m) {
    const a = this.acct.get(m.account); a.state = 'active'; a.archivedAt = null; a.trade = false; a.goneWhy = null; a.goneSince = null; a.badSince = null;
    this.logLine('accounts', a.name, 'shown by the page; unchecked');
    this.refreshAccounts(); this.sendAccounts();
  }

  /* ---------------- fills: realized P&L, strategies, the copier */
  fill(o, qty, price) {
    this.agentBeforeFill(o, qty, price);         // 0.5.0: an agent's trade, its realized dollars
    const p = this.pos(o.account, o.root), was = p.qty, avg = p.avgPrice, a = this.acct.get(o.account);
    const signed = o.side === 'buy' ? qty : -qty;
    if (a && was && Math.sign(was) !== Math.sign(signed)) {
      const closed = Math.min(Math.abs(was), qty);
      a.realized += (price - avg) * closed * Math.sign(was) * this.instruments[o.root].pointValue;
      if (o.by === 'bot' || this.isBotPosition(o)) this.botClosed((price - avg) * closed * Math.sign(was));
    }
    super.fill(o, qty, price);
    this.lastFillAt = this.now(); this.lastFillKey = o.account + '|' + o.root;
    if (!this.accounts.includes(o.account) && this.watched(o.account))
      for (const c of this.conns()) if (c.authed && c.v3) this.send(c, { type: 'position', account: o.account, root: o.root, qty: p.qty, avgPrice: p.qty ? p.avgPrice : null });
    if (this.bot.conn && this.isBotOrder(o)) {
      this.send(this.bot.conn, { type: 'exec', account: o.account, name: o.name, root: o.root, side: o.side, qty, p: price, t: +this.barTime().toFixed(3), u: this.now(), id: 'X' + this.execSeq, order: this.ntOrderId(o) });
      this.send(this.bot.conn, { type: 'position', account: o.account, root: o.root, qty: p.qty, avgPrice: p.qty ? p.avgPrice : null });
    }
    const ms = this.mergedSets.get(o.account + '|' + o.root);
    if (ms) this.mergedUpkeep(o, ms);
    if (o.role === 'entry' && o.by === 'bot' && o.filled === qty) this.bot.trades++;
    if (this.sw.copier) this.copierOnFill(o, qty, price, was);
    this.agentAfterFill(o, qty, price);
  }
  isBotPosition(o) { return o.account === this.botAccount && o.root === this.botRoot && this.bot.position; }
  bracketsAfterFill(entry, qty, price) {
    if (!entry.strategy) { super.bracketsAfterFill(entry, qty, price); this.copierAfterLeaderLegs(entry, qty, price); return; }
    const x = this.managed.get(entry.id), s = entry.strategy, tick = this.instruments[entry.root].tick, dir = entry.side === 'buy' ? 1 : -1, exit = entry.side === 'buy' ? 'sell' : 'buy';
    const tg = targetsOf(s), alloc = tg.length ? allocate(qty, tg.map(t => t.share)) : [qty];
    const stopPx = +(price - dir * s.stop * tick).toFixed(10), last = this.last[entry.root], where = entry.root + ' ' + entry.account;
    if (dir > 0 ? stopPx >= last : stopPx <= last) {
      const xo = this.newOrder({ cid: null, account: entry.account, root: entry.root, side: exit, kind: 'market', qty, price: null, role: 'other', parent: entry.id });
      this.broadcast({ type: 'status', level: 'error', text: where + ': price had already passed the stop level ' + fmt(stopPx) + ' (last ' + fmt(last) + '); exited ' + qty + ' at market' });
      this.emitOrder(xo); this.matchOne(xo, last, true);
      return;
    }
    const made = [];
    alloc.forEach((q, i) => {
      if (!q) return;                                  // a target that rounds to 0 is dropped
      const bucket = tg.length ? i + 1 : null, oco = tg.length ? 'cb-' + entry.id + '-f' + entry.filled + '-' + bucket : null;
      const st = this.newOrder({ cid: null, account: entry.account, root: entry.root, side: exit, kind: s.stopLimit != null ? 'stopLimit' : 'stop', qty, price: stopPx, role: 'stop', oco, parent: entry.id, by: 'strategy', bucket });
      st.qty = q;
      if (s.stopLimit != null) { st.limitOffset = s.stopLimit; st.limitPrice = +(stopPx - dir * s.stopLimit * tick).toFixed(10); }
      made.push(st);
      let tgo = null;
      if (tg.length) { tgo = this.newOrder({ cid: null, account: entry.account, root: entry.root, side: exit, kind: 'limit', qty: q, price: +(price + dir * tg[i].ticks * tick).toFixed(10), role: 'target', oco, parent: entry.id, by: 'strategy', bucket }); made.push(tgo); }
      x.pairs.push({ bucket: bucket || 1, qty: q, fill: price, stopId: st.id, stop: st.price, targetId: tgo ? tgo.id : null, target: tgo ? tgo.price : null, be: false, trailing: false, lastMove: 0 });
    });
    x.state = 'active'; if (x.best === null) x.best = price;
    for (const o of made) this.emitOrder(o);
    this.broadcastV3(this.managedMsg(x));
    for (const o of made) this.matchOne(o, this.last[o.root], true);
    this.copierAfterLeaderLegs(entry, qty, price);
  }
  /** a strategy stop-limit leg at the fake's simple matching: a stop that fills at its stop price */
  matchOne(o, price, placing) {
    if (!isWorking(o) || !(price > 0) || o.hold) return;          // o.hold (tests): an agent's close NinjaTrader holds, unfilled until let go
    const buy = o.side === 'buy';
    if (o.kind === 'mit') { if (buy ? price <= o.price : price >= o.price) this.fill(o, o.qty - o.filled, price); return; }
    if (o.kind === 'stopLimit' && o.limitPrice !== undefined) {
      if (!o.triggered && (buy ? price >= o.price : price <= o.price)) o.triggered = true;
      if (o.triggered && (buy ? price <= o.limitPrice : price >= o.limitPrice)) this.fill(o, o.qty - o.filled, price);
      return;
    }
    super.matchOne(o, price, placing);
  }
  managedMsg(x) {
    return { type: 'managed', id: x.entry.id, account: x.entry.account, root: x.entry.root, side: x.entry.side, name: x.s.name, strategy: x.s, state: x.state,
      pairs: x.pairs.map(p => ({ bucket: p.bucket, qty: p.qty, fill: p.fill, stopId: p.stopId, stop: p.stop, targetId: p.targetId, target: p.target, be: p.be, trailing: p.trailing })), best: x.best, text: x.text,
      ...(x.barTrail ? { barTrail: x.barTrail } : {}) };
  }
  /** next release, /test/bar-trail: ChartBridge's word on the bar trail ({ state, text }) for every live managed entry; '' takes it away */
  setBarTrailState(state, text) {
    for (const x of this.managed.values()) {
      if (x.state === 'done') continue;
      x.barTrail = state ? { state, text: text === null || text === undefined ? null : text } : null;
      this.broadcastV3(this.managedMsg(x));
    }
  }
  /** breakeven and trailing on every trade (PROTOCOL.md: never back, never through the last trade, 500 ms apart) */
  tick(root, price) {
    super.tick(root, price);
    for (const x of this.managed.values()) {
      if (x.entry.root !== root || x.state === 'done' || x.state === 'unmanaged' || !x.pairs.length) continue;
      const dir = x.entry.side === 'buy' ? 1 : -1, tick = this.instruments[root].tick, s = x.s;
      if (x.best === null || (price - x.best) * dir > 0) x.best = price;
      let changed = false, live = false;
      for (const p of x.pairs) {
        const st = this.orders.get(p.stopId);
        if (!st || !isWorking(st)) continue;
        live = true;
        const profit = Math.round((x.best - p.fill) * dir / tick);
        let level = null;
        if (s.beAfter !== undefined && profit >= s.beAfter) level = +(p.fill + dir * s.bePlus * tick).toFixed(10);
        if (s.trailAfter !== undefined && profit >= s.trailAfter) {
          const tr = +(x.best - dir * s.trailBy * tick).toFixed(10);
          if (level === null || (tr - level) * dir > 0) level = tr;
        }
        if (level === null || (level - st.price) * dir <= 0) continue;                       // never back
        if (s.trailAfter !== undefined && profit >= s.trailAfter && !(s.beAfter !== undefined && level === +(p.fill + dir * s.bePlus * tick).toFixed(10))
          && Math.round((level - st.price) * dir / tick) < s.trailStep) continue;          // steps of trailStep
        if ((level - price) * dir >= 0) continue;                                           // never at or through the last trade
        if (this.now() - p.lastMove < 500) continue;
        st.price = level; p.stop = level; p.lastMove = this.now();
        if (st.kind === 'stopLimit') st.limitPrice = +(level - dir * st.limitOffset * tick).toFixed(10);
        if (s.beAfter !== undefined && profit >= s.beAfter) p.be = true;
        if (s.trailAfter !== undefined && profit >= s.trailAfter) p.trailing = true;
        this.emitOrder(st); this.copierFollowStop(st); changed = true;
      }
      if (!live && x.entry.state === 'filled') { x.state = 'done'; changed = true; }
      if (changed) this.broadcastV3(this.managedMsg(x));
    }
  }
  /** a restart (F5) in the fake: resume when the managed record is there, else leave the stops (PROTOCOL.md) */
  simulateRestart(lostRecord) {
    /* the copier: copier.txt's leader (or none) and followers come back as saved; stood down until Re-arm (ChartBridge's StartWhy) */
    if (this.copier) { this.copier.armed = false; this.copier.standDownWhy = 'ChartBridge started: check the accounts and press Re-arm'; this.broadcastV3(this.copierMsg()); }
    /* 0.6.4: a position held at the start is the only one a missing trade record is put down to a restart for */
    if (this.agents) for (const a of this.agents.values()) for (const r of a.rules.roots) if (this.pos(a.account, r).qty) (a.heldAtStart || (a.heldAtStart = new Set())).add(r);
    if (this.agents) for (const a of this.agents.values()) {   // 0.5.0: every start is shadow; open proposals are gone with the old run
      a.mode = 'shadow'; a.connected = false; a.helloed = false; a.simulated = false;
      if (a.conn && typeof this.closeAgentConn === 'function') this.closeAgentConn(a.conn);
      a.conn = null;
      for (const p of this.agentOpenProposals(a)) { p.state = 'not answered'; this.broadcastV3(p); }
      this.agentNotify(a);
    }
    for (const x of this.managed.values()) {
      if (x.state === 'done' || !x.pairs.length) continue;
      if (lostRecord) { x.state = 'unmanaged'; x.text = 'breakeven and trailing could not be resumed after the restart; the stop stays where it is'; this.broadcastV3({ type: 'status', level: 'error', text: x.entry.root + ' ' + x.entry.account + ': ' + x.text + '. Manage it by hand' }); }
      else { x.state = 'resumed'; x.text = 'ChartBridge restarted; breakeven and trailing resumed'; }
      this.broadcastV3(this.managedMsg(x));
    }
  }

  /* ---------------- Merge (PROTOCOL.md "Merge stops and targets") */
  pairsOf(account, root) {
    const pairs = new Map();
    for (const o of this.orders.values()) {
      if (!isWorking(o) || !isLeg(o) || o.account !== account || o.root !== root) continue;
      const key = o.oco || o.id;
      if (!pairs.has(key)) pairs.set(key, { key, stop: null, target: null, seq: +o.id.slice(2) });
      pairs.get(key)[o.role] = o;
      pairs.get(key).seq = Math.min(pairs.get(key).seq, +o.id.slice(2));
    }
    return [...pairs.values()].sort((a, b) => a.seq - b.seq);
  }
  /** ChartBridge 0.6.4 MergeRefusal: with the copier on, Merge is refused on a follower that is ON, or one that is off while the
   *  copier still has something of its own there (a copier order that may fill, or a copier fill with the pair not flat); an
   *  off follower with nothing of the copier is the account's own (WORK 2026-10-19: every account is a follower row) */
  copierMergeRefusal(account) {
    if (!this.sw.copier) return null;
    const f = this.copier.followers.get(account);
    if (!f) return null;
    if (f.on) return account + ' is a copier follower: Merge is refused on it while the copier is on (the copier manages its orders).';
    const held = [...this.orders.values()].some(o => o.copier && o.account === account && (isWorking(o) || (o.filled > 0 && this.pos(account, o.root).qty)));
    return held ? account + ' is a copier follower (off) that still holds a copier position or orders: Merge is refused on it until the copier\'s part there is flat and done (the copier manages those orders).' : null;
  }
  check_merge(m) {
    const q = this.quoteOnly(m.root); if (q) return q;
    if (!this.exitAllowed(m.account)) return 'Account ' + m.account + ' is not allowed to trade.';
    const pos = this.pos(m.account, m.root).qty;
    if (!pos) return 'Nothing to merge: ' + m.account + ' is flat on ' + m.root + '.';
    { const why = this.copierMergeRefusal(m.account); if (why) return why; }
    for (const o of this.orders.values()) if (isWorking(o) && o.account === m.account && o.root === m.root && (o.role === 'entry' || (o.role === 'other' && (o.side === 'buy') === (pos > 0))))
      return 'Merge is refused while an entry is working on ' + m.account + ' ' + m.root + '.';
    if (this.now() - (this.lastFillAt || 0) < 2000 && this.lastFillKey === m.account + '|' + m.root) return 'Merge is refused while the position is changing; try again in a moment.';
    const pairs = this.pairsOf(m.account, m.root);
    if (pairs.length < 2) return 'Nothing to merge: the position has ' + pairs.length + ' stop and target pair(s).';
    const stops = pairs.reduce((s, p) => s + (p.stop ? p.stop.qty - p.stop.filled : 0), 0);
    if (stops !== Math.abs(pos)) return 'Merge is refused: the working stops cover ' + stops + ' of ' + Math.abs(pos) + ' contracts; let the legs check settle first.';
    const first = pairs[0].stop, last = this.last[m.root];
    if (!first) return 'Merge is refused: the first leg has no stop.';
    if (pos > 0 ? first.price >= last : first.price <= last) return 'Merge is refused: the first leg\'s stop ' + fmt(first.price) + ' is already through the market (last ' + fmt(last) + ').';
    return null;
  }
  do_merge(m, conn, failAt) {
    const pos = this.pos(m.account, m.root).qty, size = Math.abs(pos), pairs = this.pairsOf(m.account, m.root), dir = pos > 0 ? 1 : -1;
    const firstEntry = this.orders.get(pairs[0].stop.parent), strat = firstEntry && firstEntry.strategy, tg = strat ? targetsOf(strat) : [];
    const rec = strat && this.managed.get(firstEntry.id), firstFill = rec && rec.pairs.length ? rec.pairs[0].fill : null, tick = this.instruments[m.root].tick;
    // a strategy's targets at the FIRST leg's prices (its fill plus each target's ticks), the whole position allocated over the shares
    const targets = tg.length > 1 && firstFill !== null
      ? allocate(size, tg.map(t => t.share)).map((q, i) => ({ price: +(firstFill + dir * tg[i].ticks * tick).toFixed(10), qty: q })).filter(t => t.qty > 0)
      : pairs[0].target ? [{ price: pairs[0].target.price, qty: size }] : [];
    const stopPx = pairs[0].stop.price, before = pairs.length, done = (result, text, stop, tg) => {
      this.merges[result === 'merged' ? 'ok' : result]++; this.merges.lastAtUtcMs = this.now();
      this.logLine('merges', m.account, m.root + ' ' + result + ': ' + text);
      this.broadcastV3(Object.assign({ type: 'merge' }, m.cid ? { cid: m.cid } : {}, { account: m.account, root: m.root, result, stop, targets: tg, pairsBefore: before, text }));
    };
    if (failAt) {                                       // tests: a step not confirmed; the fake leaves the original brackets
      done('restored', 'The merge stopped (NinjaTrader did not confirm step ' + failAt + ' within 3 s); the original brackets are back', null, []);
      return;
    }
    const exit = pos > 0 ? 'sell' : 'buy';
    if (!(tg.length > 1 && firstFill !== null)) {
      // one target (or none): keep the first pair and grow it, newest pair first
      const keep = pairs[0];
      for (const p of pairs.slice(1).reverse()) {
        const q = p.stop.qty - p.stop.filled;
        this.cancel(p.stop);                            // the OCO takes its target
        keep.stop.qty += q; this.emitOrder(keep.stop);
        if (keep.target) { keep.target.qty += q; this.emitOrder(keep.target); }
      }
      done('merged', 'Merged ' + before + ' pairs into one stop for ' + size + ' contract(s) at ' + fmt(stopPx), { price: stopPx, qty: size }, keep.target ? [{ price: keep.target.price, qty: size }] : []);
      return;
    }
    // two or three targets: a new stop S with no OCO, grown as each pair goes (newest first), then the targets
    let S = null;
    for (const p of pairs.slice().reverse()) {
      const q = p.stop.qty - p.stop.filled;
      this.cancel(p.stop);
      if (!S) { S = this.newOrder({ cid: null, account: m.account, root: m.root, side: exit, kind: 'stop', qty: q, price: stopPx, role: 'stop', oco: null, parent: firstEntry.id, by: 'merge' }); }
      else S.qty += q;
      this.emitOrder(S);
    }
    const tids = targets.map((t, i) => { const o = this.newOrder({ cid: null, account: m.account, root: m.root, side: exit, kind: 'limit', qty: t.qty, price: t.price, role: 'target', oco: null, parent: firstEntry.id, by: 'merge', bucket: i + 1 }); this.emitOrder(o); return o.id; });
    this.mergedSets.set(m.account + '|' + m.root, { stopId: S.id, targetIds: tids });
    done('merged', 'Merged ' + before + ' pairs into one stop for ' + size + ' contract(s) at ' + fmt(stopPx) + ' and ' + targets.length + ' targets', { price: stopPx, qty: size }, targets);
  }
  /** a merged multi-target set: a target fill shrinks S to the position; S filling cancels the targets */
  mergedUpkeep(o, ms) {
    const S = this.orders.get(ms.stopId), pos = Math.abs(this.pos(o.account, o.root).qty);
    if (o.id === ms.stopId || !pos) { for (const id of ms.targetIds) { const t = this.orders.get(id); if (t) this.cancelOne(t); } this.mergedSets.delete(o.account + '|' + o.root); return; }
    if (ms.targetIds.includes(o.id) && S && isWorking(S) && S.qty - S.filled > pos) { S.qty = S.filled + pos; this.emitOrder(S); }
  }

  /* ---------------- the copier (PROTOCOL.md "Copier engine"): Sim or real followers, every account gate (no Sim lock) */
  followerRoot(leaderRoot, size) {
    const fam = { NQ: ['MNQ', 'NQ'], MNQ: ['MNQ', 'NQ'], ES: ['MES', 'ES'], MES: ['MES', 'ES'] }[leaderRoot];
    return fam ? fam[size === 'micro' ? 0 : 1] : null;
  }
  copierMsg() {
    const c = this.copier, la = this.acct.get(c.leader);
    const lpos = c.leader ? [...this.positions].find(([k, p]) => k.startsWith(c.leader + '|') && p.qty) : null;
    return { type: 'copier', enabled: this.sw.copier, simOnly: false, canRemove: true, armed: c.armed, standDownWhy: c.standDownWhy,
      leader: c.leader ? { account: c.leader, connection: la ? la.connection : 'disconnected', position: lpos ? { root: lpos[0].split('|')[1], qty: lpos[1].qty, avgPrice: lpos[1].avgPrice } : null } : null,
      mode: c.mode,
      followers: [...c.followers.values()].map(f => {
        const a = this.acct.get(f.account), root = f.root || this.followerRoot('MNQ', f.size), p = this.pos(f.account, root);
        return { account: f.account, sim: !!(a && a.sim), on: f.on, qty: f.qty, size: f.size, root, position: { qty: p.qty, avgPrice: p.qty ? p.avgPrice : null },
          lastAction: f.lastAction || null, lastAt: f.lastAt || null, slippageTicks: f.slippageTicks === undefined ? null : f.slippageTicks, skipped: f.skipped || null,
          lossLimit: f.lossLimit, pnlToday: a ? this.pnl(f.account).today : 0, connection: a ? a.connection : 'disconnected' };
      }) };
  }
  copierEvent(e) {
    this.copier.decisions++; if (e.action === 'skip') this.copier.skipped++;
    if (e.leaderMs != null) this.copier.leaderMs.push(e.leaderMs);
    const msg = Object.assign({ type: 'copierEvent', at: this.now(), account: null, action: null, root: null, qty: null, price: null, slippageTicks: null, leaderMs: null, fillMs: null, text: '' }, e);
    this.logLine('copier', msg.account || '-', msg.action + ': ' + msg.text);
    this.broadcastV3(msg);
  }
  check_copierGet() { return null; }
  do_copierGet(m, conn) { this.send(conn, this.copierMsg()); }
  check_copierSet(m) {
    if (m.leader === undefined && m.mode === undefined) return 'copierSet needs leader or mode.';
    if (m.mode !== undefined && m.mode !== 'executions' && m.mode !== 'orders') return 'mode must be executions or orders.';
    if (m.leader !== undefined && m.leader !== null && !this.watched(m.leader)) return 'No account ' + m.leader + '.';   // 0.4.3: null is no leader
    if (m.leader !== undefined && m.leader !== null && this.copier.followers.has(m.leader)) return m.leader + ' is a follower; the leader cannot be one.';
    if (m.leader !== undefined && m.leader !== null && this.chosenAgentOf(m.leader)) return m.leader + ' is agent ' + this.chosenAgentOf(m.leader).id + '\'s account: it cannot be the copier\'s leader.';
    const L = this.copier.leader;
    if (L && [...this.positions].some(([k, p]) => k.startsWith(L + '|') && p.qty)) return 'The copier cannot change while the leader ' + L + ' has a position.';
    return null;
  }
  do_copierSet(m) {
    if (m.leader !== undefined) this.copier.leader = m.leader;
    if (m.leader === null) { this.copier.armed = false; this.copier.standDownWhy = 'No leader is set.'; }   // 0.4.3: no leader: stood down
    if (m.mode !== undefined) this.copier.mode = m.mode;
    this.broadcastV3(this.copierMsg());
  }
  check_copierFollower(m) {
    for (const k of ['account', 'on', 'qty', 'size', 'lossLimit']) if (m[k] === undefined) return 'copierFollower needs ' + k + '.';
    const a = this.acct.get(m.account);
    if (!a || a.state === 'archived') return 'No account ' + m.account + '.';
    { const ag = this.chosenAgentOf(m.account); if (ag && (m.on === true || !this.copier.followers.has(m.account))) return m.account + ' is agent ' + ag.id + '\'s account: it cannot be a copier follower.'; }   // 0.5.0, section 6 (a chosen account; on: false too unless already listed)
    if (m.on === true && this.sw.bot && m.account === this.botAccount) return m.account + ' is the bot\'s account: it cannot be a copier follower while the bot trades it (choose another account for the bot on the Bot tab first).';
    if (m.account === this.copier.leader) return m.account + ' is the leader; it cannot be a follower.';
    if (!isInt(m.qty) || m.qty < 1 || m.qty > 9) return 'qty must be a whole number from 1 to 9.';
    if (m.size !== 'micro' && m.size !== 'mini') return 'size must be micro or mini.';
    if (m.lossLimit !== null && (!isInt(m.lossLimit) || m.lossLimit < 1)) return 'lossLimit must be whole dollars of 1 or more, or null for off.';
    return null;
  }
  do_copierFollower(m) {
    const f = this.copier.followers.get(m.account) || { account: m.account };
    Object.assign(f, { on: m.on, qty: m.qty, size: m.size, lossLimit: m.lossLimit, root: this.followerRoot('MNQ', m.size) });
    this.copier.followers.set(m.account, f);
    this.broadcastV3(this.copierMsg());
  }
  check_copierFollowerRemove(m) {   // 0.6.6: as ChartBridgeCopier.RemoveFollower
    const f = this.copier.followers.get(m.account);
    if (!f) return m.account + ' is not a copier follower.';
    if (f.on) return m.account + ' is a copier follower that is on: turn it off first, then remove it.';
    if ([...this.positions].some(([k, p]) => k.startsWith(m.account + '|') && p.qty && this.copier.held && this.copier.held.has(m.account))) return m.account + ' still holds a copier position or orders: it can be removed once the copier\'s part there is flat and done.';
    return null;
  }
  do_copierFollowerRemove(m) { this.copier.followers.delete(m.account); this.broadcastV3(this.copierMsg()); }
  check_copierRearm() {
    if (!this.connected(this.copier.leader)) return 'The leader ' + this.copier.leader + ' is not connected.';
    const down = [...this.copier.followers.values()].filter(f => !this.connected(f.account)).length;
    if (down >= 3) return down + ' followers are not connected.';
    return null;
  }
  do_copierRearm() { this.copier.armed = true; this.copier.standDownWhy = null; this.copierEvent({ action: 'rearm', text: 'Re-armed by the page' }); this.broadcastV3(this.copierMsg()); }
  copierDrop(name) {
    if (!this.sw.copier) return;
    const c = this.copier, t = this.now();
    if (name !== c.leader && !c.followers.has(name)) return;
    c.drops = c.drops.filter(d => t - d.at < 10000 && d.name !== name).concat([{ name, at: t }]);
    const followersDown = c.drops.filter(d => d.name !== c.leader).length;
    if (c.armed && (name === c.leader || followersDown >= 3)) {
      c.armed = false; c.standDowns++;
      c.standDownWhy = name === c.leader ? 'the leader ' + name + ' left Connected' : followersDown + ' followers left Connected within 10 s';
      this.copierEvent({ action: 'standDown', text: c.standDownWhy + ': the copier stands down until Re-arm' });
      this.broadcastV3(this.copierMsg());
    }
  }
  /** a leader fill: entries from the page are copied (executions mode: market at once); exits always (flatten or reduce) */
  copierOnFill(o, qty, price, was) {
    const c = this.copier;
    if (o.account !== c.leader || o.copier) return;
    const now = this.pos(o.account, o.root).qty, t0 = this.now();
    if (o.role === 'entry' && o.fromPage !== false && o.cid && Math.abs(now) > Math.abs(was)) {
      if (!c.armed) { this.copierEvent({ action: 'skip', root: o.root, text: 'the copier is stood down: entry not copied' }); return; }
      for (const f of c.followers.values()) {
        if (!f.on) continue;
        // 0.4.3 (Anthony 2026-10-07): a fixed quantity, once per leader entry, on its first fill (never per leader contract)
        o.copiedTo = o.copiedTo || new Set();
        if (o.copiedTo.has(f.account)) continue;
        o.copiedTo.add(f.account);
        const a = this.acct.get(f.account), root = this.followerRoot(o.root, f.size), fq = f.qty;
        f.root = root;
        let why = !a ? 'not connected' : this.sw.bot && f.account === this.botAccount ? 'bot account' : !this.connected(f.account) ? 'not connected' : a.state !== 'active' ? 'gone' : !this.accounts.includes(f.account) ? 'not checked for trading'
          : this.agents.size && String(this.ownerOf(f.account, root) || '').startsWith('agent:') ? 'agent'
          : f.lossLimit !== null && this.pnl(f.account).today <= -f.lossLimit ? 'loss limit' : this.exposure(f.account, root, o.side, fq) > this.capFor(root) ? 'position limit' : null;
        if (why) { f.skipped = why; f.lastAction = 'skip'; f.lastAt = this.now(); this.copierEvent({ action: 'skip', account: f.account, root, qty: fq, text: 'skipped: ' + why }); continue; }
        f.skipped = null;
        const fo = this.newOrder({ cid: null, account: f.account, root, side: o.side, kind: 'market', qty: fq, price: null, role: 'entry', by: 'copier', copier: true, leaderEntry: o.id });
        this.emitOrder(fo); this.matchOne(fo, this.last[root], true);
        const tick = this.instruments[root].tick, slip = fo.avgFill === null ? null : Math.round((fo.avgFill - price) / tick) * (o.side === 'buy' ? 1 : -1);
        f.slippageTicks = slip; f.lastAction = 'enter'; f.lastAt = this.now();
        this.copierEvent({ action: 'enter', account: f.account, root, qty: fq, price: fo.avgFill, slippageTicks: slip, leaderMs: this.now() - t0, fillMs: 0, text: 'entered ' + fq + ' ' + root + ' at market on the leader\'s fill' });
        (f.pending = f.pending || []).push({ fo, leaderEntry: o.id });
      }
      this.copierAfterLeaderLegs(o);                     // the leader's legs for this increment are placed by now
      this.broadcastV3(this.copierMsg());
    } else if (Math.abs(now) < Math.abs(was)) {
      for (const f of c.followers.values()) {
        const root = f.root || this.followerRoot(o.root, f.size), p = this.pos(f.account, root);
        if (!p.qty) continue;                             // a flat follower gets nothing
        if (now === 0) { this.followerFlatten(f, root, 'the leader is flat'); continue; }
        // 0.4.3 (Anthony 2026-10-07): the same share, nearest contract (half up), no minimum cut
        const keep = Math.min(Math.abs(p.qty), Math.round(Math.abs(p.qty) * Math.abs(now) / Math.abs(was)));
        const red = Math.abs(p.qty) - keep;
        if (red <= 0) continue;                           // less than half a contract of its share: it keeps what it holds
        if (keep <= 0) { this.followerFlatten(f, root, 'the leader scaled out'); continue; }
        const xo = this.newOrder({ cid: null, account: f.account, root, side: p.qty > 0 ? 'sell' : 'buy', kind: 'market', qty: red, price: null, role: 'other', by: 'copier', copier: true });
        this.emitOrder(xo); this.matchOne(xo, this.last[root], true);
        for (const s of this.orders.values()) if (isWorking(s) && s.copier && s.role === 'stop' && s.account === f.account && s.root === root && s.qty - s.filled > Math.abs(this.pos(f.account, root).qty)) { s.qty = s.filled + Math.abs(this.pos(f.account, root).qty); this.emitOrder(s); }
        f.lastAction = 'reduce'; f.lastAt = this.now();
        this.copierEvent({ action: 'reduce', account: f.account, root, qty: red, text: 'reduced by ' + red + ' (the leader\'s share)' });
      }
      this.broadcastV3(this.copierMsg());
    }
  }
  /** after the leader's legs for an increment: each follower's stop at the SAME PRICE as the leader's stop */
  copierAfterLeaderLegs(entry) {
    if (!this.sw.copier || entry.account !== this.copier.leader) return;
    const leaderStop = [...this.orders.values()].reverse().find(x => x.parent === entry.id && x.role === 'stop' && isWorking(x));
    for (const f of this.copier.followers.values()) {
      for (const pd of (f.pending || []).filter(x => x.leaderEntry === entry.id)) {
        if (!leaderStop || !pd.fo.filled) continue;
        const exit = pd.fo.side === 'buy' ? 'sell' : 'buy';
        const so = this.newOrder({ cid: null, account: f.account, root: pd.fo.root, side: exit, kind: 'stop', qty: pd.fo.filled, price: leaderStop.price, role: 'stop', by: 'copier', copier: true, leaderStop: leaderStop.id });
        this.emitOrder(so); this.matchOne(so, this.last[so.root], true);
        this.copierEvent({ action: 'stop', account: f.account, root: so.root, qty: so.qty, price: so.price, text: 'stop at the leader\'s stop price' });
      }
      f.pending = (f.pending || []).filter(x => x.leaderEntry !== entry.id);
    }
  }
  copierFollowStop(leaderStop) {
    if (!this.sw.copier || leaderStop.account !== this.copier.leader) return;
    for (const s of this.orders.values()) if (isWorking(s) && s.leaderStop === leaderStop.id && s.price !== leaderStop.price) {
      s.price = leaderStop.price; this.emitOrder(s);
      this.copierEvent({ action: 'move', account: s.account, root: s.root, price: s.price, text: 'stop moved with the leader\'s' });
    }
  }
  followerFlatten(f, root, why) {
    for (const o of [...this.orders.values()]) if (isWorking(o) && o.account === f.account && o.root === root) this.cancelOne(o);
    const p = this.pos(f.account, root);
    if (p.qty) { const xo = this.newOrder({ cid: null, account: f.account, root, side: p.qty > 0 ? 'sell' : 'buy', kind: 'market', qty: Math.abs(p.qty), price: null, role: 'other', by: 'copier', copier: true }); this.emitOrder(xo); this.matchOne(xo, this.last[root], true); }
    f.lastAction = 'flatten'; f.lastAt = this.now();
    this.copierEvent({ action: 'flatten', account: f.account, root, text: 'flattened: ' + why });
  }
  /** every second: copier orders left on a flat follower are cancelled */
  copierSweep() {
    for (const o of this.orders.values()) {
      if (!isWorking(o) || !o.copier || this.pos(o.account, o.root).qty) continue;
      if (o.role === 'entry' && o.leaderEntry && isWorking(this.orders.get(o.leaderEntry) || {})) continue;
      this.cancelOne(o);
      this.copierEvent({ action: 'sweep', account: o.account, root: o.root, text: 'cancelled a copier order left on a flat follower' });
    }
  }

  /* ---------------- the bot channel's rails (PROTOCOL.md "Bot channel") */
  botMsg() {
    const b = this.bot, p = this.pos(this.botAccount, this.botRoot);
    return { type: 'bot', enabled: this.sw.bot, connected: b.connected, name: b.name, mode: b.mode, account: this.botAccount, sim: this.botSim(), root: this.botRoot,
      position: { qty: b.position ? p.qty : 0, avgPrice: b.position && p.qty ? p.avgPrice : null }, pnlToday: +(b.pnl || 0).toFixed(2), trades: b.trades, maxTrades: b.maxTrades,
      losses: b.losses, maxLosses: b.maxLosses, maxQty: b.size, size: b.size, hardCeiling: BOT_CEILING[this.botRoot] || 0, dayLoss: b.dayLoss, dayProfit: b.dayProfit,
      railsMissing: this.botMissing(), dayStop: b.dayStop, personal: !!(this.botAccount && this.personalName && this.botAccount === this.personalName),
      killed: b.killed, standDown: this.botStandDown(), ownerWait: null, lastBeatMs: b.connected ? (b.simulated ? 400 : this.now() - b.lastBeat) : null, lastSignal: b.lastSignal };   // the simulated bot never misses a beat
  }
  /* release 1 (1.6b, ChartBridgeBot.cs): the rails not set (fail closed), and the stand-down's order: None, the personal account (only
     when the fake names one: --personal; without it the demo keeps its made-up bot account), a rail not set, a day stop, the losses */
  botMissing() { const b = this.bot; return ['size', 'maxTrades', 'maxLosses', 'dayLoss', 'dayProfit'].filter(k => !(typeof b[k] === 'number' && b[k] > 0)); }
  botMissingWhy() {
    const w = this.botMissing().map(k => BOT_RAIL_WORDS[k]);
    if (!w.length) return null;
    return 'the bot\'s rails are not set: ' + (w.length === 1 ? w[0] : w.slice(0, -1).join(', ') + ' and ' + w[w.length - 1]) + ' (set ' + (w.length === 1 ? 'it' : 'them') + ' on the Bot tab; until then the bot does not trade)';
  }
  botPersonalWhy(name) {
    if (!name || !this.personalName) return null;
    if (this.botSim(name)) return name + ' is a Sim account: the bot trades the personal account only (Sim comes back once the WORK check shows Lucid\'s accounts do not read as Simulator)';
    return name === this.personalName ? null : name + ' is not the personal account: the bot trades the personal account only (choose it on the Bot tab)';
  }
  botStandDown() {
    if (!this.botAccount) return BOT_NONE_WHY;
    return this.botPersonalWhy(this.botAccount) || this.botMissingWhy() || (this.bot.dayStop ? this.bot.dayStop.text : null) || this.bot.standDown;
  }
  botSim(name) { const a = this.acct.get(name || this.botAccount); return !!(a && a.sim); }
  botStateMsg() { const b = this.bot; return { type: 'botState', mode: b.mode, killed: b.killed, standDown: this.botStandDown(), trades: b.trades, losses: b.losses, dayStop: b.dayStop ? b.dayStop.kind : null }; }
  botNotify() { this.broadcastV3(this.botMsg()); if (this.bot.conn) this.send(this.bot.conn, this.botStateMsg()); }
  botClosed(pts) {
    const b = this.bot; b.pnl = (b.pnl || 0) + pts * this.instruments[this.botRoot].pointValue;
    if (pts < 0) { b.losses++; if (b.losses >= b.maxLosses) b.standDown = b.maxLosses + ' losing trades today: no new bot entries until 18:00 ET'; }
    if (!this.pos(this.botAccount, this.botRoot).qty) b.position = false;
    this.botNotify();
  }
  check_botMode(m) {
    if (!['shadow', 'copilot', 'auto'].includes(m.mode)) return 'mode must be shadow, copilot or auto.';
    if (m.mode === 'auto' && !this.botAccount) return 'auto refused: ' + BOT_NONE_WHY;
    if (m.mode === 'auto' && !this.accounts.includes(this.botAccount)) return 'auto refused: ' + this.botAccount + ' may not trade from the chart: the bot needs it tradable';
    if (m.mode !== 'shadow') { const why = this.botPersonalWhy(this.botAccount) || this.botMissingWhy() || (this.bot.dayStop ? this.bot.dayStop.text : null); if (why) return m.mode + ' refused: ' + why; }   // release 1 (1.6b)
    return null;
  }
  do_botMode(m) { this.bot.mode = m.mode; this.botNotify(); }
  check_botKill() { return null; }
  do_botKill(m) { this.bot.killed = m.on; if (m.on) this.botQuiet('the kill switch'); this.botNotify(); }
  /** heartbeat lost or the kill switch: cancel unfilled bot entries, keep the position's stop and target, never flatten */
  botQuiet(why) {
    for (const o of [...this.orders.values()]) if (isWorking(o) && o.by === 'bot' && o.role === 'entry') this.cancelOne(o);
    this.broadcastV3({ type: 'status', level: 'warn', text: 'Bot: ' + why + ': its unfilled entries are cancelled; any bot position keeps its stop and target' });
  }
  check_botSeen(m) { const p = this.bot.proposals.get(m.id); if (!p) return 'No proposal ' + m.id + '.'; if (!isInt(m.at) || m.at < 1) return 'at must be page UTC ms.'; return null; }
  do_botSeen(m) { const p = this.bot.proposals.get(m.id); if (p.seenAt === null) { p.seenAt = m.at; this.broadcastV3(p); } }
  check_botAnswer(m) {
    const p = this.bot.proposals.get(m.id);
    if (!p) return 'No proposal ' + m.id + '.';
    if (p.state !== 'open') return 'Proposal ' + m.id + ' is ' + p.state + '.';
    if (m.answer !== 'accept' && m.answer !== 'reject') return 'answer must be accept or reject.';
    if (!isInt(m.at) || m.at < 1) return 'at must be page UTC ms.';
    return null;
  }
  do_botAnswer(m) {
    const p = this.bot.proposals.get(m.id);
    p.answeredAt = m.at; this.bot.stats.answered++;
    if (m.answer === 'reject') { p.state = 'rejected'; this.broadcastV3(p); this.botAnswerToBot(p.id, 'rejected', 'rejected by the page'); return; }
    const why = p.account !== this.botAccount ? 'the bot\'s account changed from ' + p.account + ' to ' + this.botAccount + ' after this proposal: nothing placed'
      : this.botPlace(p);                               // the ORDER comes from the proposal's parameters, never from the page
    p.state = why ? 'rejected' : 'accepted';
    this.broadcastV3(p);
    this.botAnswerToBot(p.id, why ? 'refused' : 'accepted', why || 'placed on ' + p.account);
    if (why) this.broadcastV3({ type: 'status', level: 'warn', text: 'Bot proposal ' + p.id + ' was accepted but refused: ' + why });
  }
  /* botRails (release 1, step 1.6b; ChartBridgeBot.cs SetRails): every rail, all required: size 1 to the hard ceiling of the root,
     maxTrades and maxLosses 1 to 100, dayLoss and dayProfit dollars above 0 (2 decimals), root botRoot or its micro or mini sibling;
     refused while the bot has a position or a working entry; saved in bot-rails.txt, so a restart and a new day keep them */
  check_botRails(m) {
    const b = this.bot, root = typeof m.root === 'string' ? m.root.toUpperCase() : '', sib = BOT_SIBLING[this.botConfigRoot];
    if (root !== this.botConfigRoot && root !== sib) return 'root must be ' + this.botConfigRoot + (sib ? ' or ' + sib : '') + ' (botRoot and its micro/mini sibling)';
    if (!this.instruments[root] || this.instruments[root].quoteOnly) return 'instrument ' + root + ' is not traded by ChartBridge';
    const ceil = BOT_CEILING[root] || 0;
    if (!isInt(m.size) || m.size < 1 || m.size > ceil) return 'size must be a whole number from 1 to ' + ceil + ' for ' + root + ' (the hard ceiling: 2 minis or 20 micros, raised only by a new ChartBridge build)';
    if (!isInt(m.maxTrades) || m.maxTrades < 1 || m.maxTrades > 100) return 'maxTrades must be a whole number from 1 to 100';
    if (!isInt(m.maxLosses) || m.maxLosses < 1 || m.maxLosses > 100) return 'maxLosses must be a whole number from 1 to 100';
    if (!BOT_MONEY(m.dayLoss)) return 'dayLoss must be dollars above 0, at most 1000000, at most 2 decimals (the day\'s loss stop, realized plus open)';
    if (!BOT_MONEY(m.dayProfit)) return 'dayProfit must be dollars above 0, at most 1000000, at most 2 decimals (the day\'s profit stop, realized plus open)';
    if (b.position || [...this.orders.values()].some(o => isWorking(o) && o.by === 'bot' && o.role === 'entry')) return 'the bot has a position or a working entry: change its rails when it is flat';
    return null;
  }
  do_botRails(m) {
    const b = this.bot;
    b.size = m.size; b.maxTrades = m.maxTrades; b.maxLosses = m.maxLosses; b.dayLoss = m.dayLoss; b.dayProfit = m.dayProfit; this.botRoot = m.root.toUpperCase();
    if (b.losses >= b.maxLosses && !b.standDown) b.standDown = b.losses + ' losing trades today: no new bot entries until 18:00 ET';
    if (b.losses < b.maxLosses && b.standDown && /losing trades today/.test(b.standDown)) b.standDown = null;
    this.logLine('bot', this.botAccount, 'rails set by the page: size ' + b.size + ' ' + this.botRoot + ', ' + b.maxTrades + ' trades, ' + b.maxLosses + ' losing trades, day loss stop $' + b.dayLoss + ', day profit stop $' + b.dayProfit);
    if (b.conn) this.send(b.conn, this.welcomeMsg());   // so the bot knows its root and rails
    this.botNotify();
  }
  /* botAccount (Anthony 2026-10-07; ChartBridgeBot.cs SetAccount): the bot trades the account Anthony chooses, Sim or LIVE.
     Refused unless it passes the account gates now (watched, tradable, connected), while the copier uses it (a follower that is
     on, or the leader), and while the bot has a position or a working entry. Open proposals expire (they were for the old one). */
  check_botAccount(m) {
    const name = m.account, a = typeof name === 'string' ? this.acct.get(name) : null;
    const exposed = () => this.bot.position || [...this.orders.values()].some(o => isWorking(o) && o.by === 'bot' && o.role === 'entry');
    if (name === null) return exposed() ? 'the bot has a position or a working entry: choose None when it is flat' : null;   // 0.5.7: None
    if (typeof name !== 'string' || !name || name.trim() !== name || name === '-') return 'account must be an account name, or null for None';
    if (/^(Backtest|Playback)/i.test(name)) return name + ' is a Backtest or Playback account: the bot never trades one';
    { const own = a ? this.botPersonalWhy(name) : null; if (own) return own; }   // release 1 (1.6b): the personal account only (with --personal)
    const ag = this.agentOfAccount && this.chosenAgentOf(name); if (ag) return name + ' is agent ' + ag.id + '\'s account: the bot trades an account of its own';   // 0.5.0, section 6 (a chosen account only)
    if (!a || a.state === 'archived') return name + ' is not in NinjaTrader';
    if (!this.config.trading) return 'trading is off in config.txt';
    if (!this.accounts.includes(name)) return (this.checkEntryAccount(name) || name + ' may not trade from the chart (tradeAccounts in config.txt)') + ': the bot needs it tradable';
    if (!this.connected(name)) return name + ' is not connected';
    if (this.sw.copier && this.copier.leader === name) return name + ' is the copier\'s leader: the bot cannot trade the leader\'s account while the copier is on (its exits would be copied to the followers).';
    const f = this.copier.followers.get(name);
    if (this.sw.copier && f && f.on) return name + ' is a copier follower: the bot does not trade while the copier copies to its account (turn that follower off on the page).';
    if (this.bot.position || [...this.orders.values()].some(o => isWorking(o) && o.by === 'bot' && o.role === 'entry')) return 'the bot has a position or a working entry: choose its account when it is flat';
    return null;
  }
  do_botAccount(m) {
    const b = this.bot, old = this.botAccount;
    if (m.account === old) { this.botNotify(); return; }
    this.botAccount = m.account;
    for (const p of b.proposals.values()) if (p.state === 'open') { p.state = 'not answered'; b.stats.notAnswered++; this.broadcastV3(p); this.botAnswerToBot(p.id, 'not answered', 'the bot\'s account changed to ' + m.account); }
    this.logLine('bot', m.account || '-', m.account === null ? 'account None (nothing trades), was ' + (old || '-') + ', set by the page' : 'account ' + m.account + ' (' + (this.botSim() ? 'Sim' : 'LIVE') + '), was ' + (old || '-') + ', set by the page');
    if (b.conn) this.send(b.conn, this.welcomeMsg());
    this.botNotify();
  }
  botAnswerToBot(id, answer, text) { if (this.bot.conn) this.send(this.bot.conn, { type: 'answer', id, answer, text }); }
  /** the rails, then every v2 gate; returns why it was refused or null */
  botPlace(s) {
    const b = this.bot;
    if (!this.botAccount) return BOT_NONE_WHY;   // 0.5.7: None
    if (b.killed) return 'the kill switch is on';
    { const sd = this.botStandDown(); if (sd) return sd; }   // release 1 (1.6b): the personal account, a rail not set, a day stop
    if (b.trades >= b.maxTrades) return 'The bot has made ' + b.maxTrades + ' trades today (the limit).';
    if (!(s.stopTicks >= 1)) return 'every bot entry needs a stop';
    if (!this.config.trading) return 'Trading is off.';
    const acct = this.botAccount, f = this.copier.followers.get(acct);
    if (this.sw.copier && f && f.on) return acct + ' is a copier follower: the bot does not trade while the copier copies to its account (turn that follower off on the page).';
    const qty = Math.min(b.size, BOT_CEILING[this.botRoot] || 0);   // release 1 (1.6b): the Bot tab's size, the hard ceiling only
    const m = { type: 'order', account: acct, root: this.botRoot, side: s.side, kind: s.kind, qty, bracket: { stop: s.stopTicks, target: s.targetTicks || 0 } };
    if (s.kind !== 'market') m.price = s.price;
    this._orderSource = 'bot';                       // the owner lock names the bot's refusal as ChartBridge does
    let why;
    try { why = this.checkEntryAccount(acct) || (this.accounts.includes(acct) ? null : acct + ' may not trade from the chart (tradeAccounts in config.txt)') || this.check_order(m); } finally { this._orderSource = null; }
    if (why) { b.stats.refused++; return why; }
    const o = this.newOrder({ cid: null, account: acct, root: this.botRoot, side: s.side, kind: s.kind, qty, price: s.kind === 'market' ? null : s.price, role: 'entry', by: 'bot', botId: s.id });
    if (s.kind === 'market') o.bracket = { stop: s.stopTicks, target: s.targetTicks || 0 };
    else o.planned = { stopTicks: s.stopTicks, targetTicks: s.targetTicks || null };
    b.position = true; b.stats.placed++;
    this.emitOrder(o); this.matchOne(o, this.last[o.root], true);
    return null;
  }
  /** a bot message (the /bot WebSocket, or the fake's simulated bot); returns a reject reason or null */
  botMessage(m, text) {
    const b = this.bot;
    b.lastBeat = this.now();
    const keys = BOT_KEYS[m && m.type];
    if (!keys || (text !== undefined && /\\/.test(text))) return 'Unknown bot message.';
    for (const k of Object.keys(m)) if (!keys.includes(k)) return 'Unknown key "' + k + '" in ' + m.type + '.';
    if (m.type === 'beat') return null;
    if (m.type === 'botHello') { b.name = String(m.name || '').slice(0, 40); b.connected = true; if (b.conn) this.send(b.conn, this.welcomeMsg()); this.botNotify(); return null; }
    if (m.type === 'withdraw') {
      const p = b.proposals.get(m.id);
      if (p && p.state === 'open') { p.state = 'not answered'; b.stats.notAnswered++; this.broadcastV3(p); this.botAnswerToBot(p.id, 'not answered', 'withdrawn by the bot: ' + m.reason); this.logLine('bot', this.botAccount, m.id + ' not answered'); }
      for (const o of [...this.orders.values()]) if (isWorking(o) && o.by === 'bot' && o.botId === m.id && o.role === 'entry') this.cancelOne(o);
      return null;
    }
    if (m.type === 'flatten') { if (b.mode !== 'auto') return 'flatten is for auto mode only.'; this.do_flatten({ account: this.botAccount, root: this.botRoot }); return null; }
    // signal
    b.stats.signals++;
    const sig = { type: 'botSignal', id: m.id, at: this.now(), action: m.action, side: m.side || null, kind: m.kind || null, price: m.price === undefined ? null : m.price,
      stopTicks: m.stopTicks === undefined ? null : m.stopTicks, targetTicks: m.targetTicks === undefined ? null : m.targetTicks, reason: m.reason, result: 'skipped' };
    if (m.action === 'fired') {
      if (b.mode === 'shadow') sig.result = 'shadow';
      else if (b.mode === 'copilot') {
        sig.result = 'proposed'; b.stats.proposals++;
        b.proposals.set(m.id, { type: 'botProposal', id: m.id, at: sig.at, account: this.botAccount, sim: this.botSim(), root: this.botRoot, side: m.side, kind: m.kind, price: sig.price, qty: b.size,
          stopTicks: m.stopTicks, targetTicks: sig.targetTicks, reason: m.reason, state: 'open', seenAt: null, answeredAt: null });
      } else { const why = this.botPlace(Object.assign({}, m)); sig.result = why ? 'refused: ' + why : 'placed'; if (why && b.conn) this.send(b.conn, { type: 'reject', id: m.id, reason: why }); }
    }
    b.lastSignal = sig; b.signals.push(sig); if (b.signals.length > 100) b.signals.shift();
    this.broadcastV3(sig);
    if (b.proposals.has(m.id) && sig.result === 'proposed') this.broadcastV3(b.proposals.get(m.id));
    this.botNotify();
    return null;
  }
  welcomeMsg() {
    /* as ChartBridgeBot.cs WelcomeJson builds it: the bot's own root only */
    const i = this.instruments[this.botRoot];
    return { type: 'welcome', version: '0.4.0', mode: this.bot.mode, account: this.botAccount, sim: this.botSim(), root: this.botRoot, rails: { maxQty: this.bot.size, size: this.bot.size, maxTrades: this.bot.maxTrades, maxLosses: this.bot.maxLosses, dayLoss: this.bot.dayLoss, dayProfit: this.bot.dayProfit },
      instruments: i ? [{ root: this.botRoot, name: i.name, tick: i.tick, pointValue: i.pointValue, quoteOnly: false }] : [] };
  }
  /** every second: the heartbeat (5 s), the copier's sweep, Gone */
  everySecond() {
    this.checkGone();
    this.agentsEverySecond();
    if (this.sw.copier) this.copierSweep();
    const b = this.bot;
    if (this.sw.bot && b.connected && !b.simulated && this.now() - b.lastBeat > 5000) {
      b.connected = false; b.stats.heartbeatLost++;
      this.botQuiet('no heartbeat for 5 s');
      this.botNotify();
    }
  }
  diag() {
    const med = a => { if (!a.length) return null; const s = a.slice().sort((x, y) => x - y); return s[s.length >> 1]; };
    return Object.assign({ merges: this.merges, copier: { decisions: this.copier.decisions, skipped: this.copier.skipped, standDowns: this.copier.standDowns, leaderMsMedian: med(this.copier.leaderMs) }, bot: this.bot.stats },
      this.agents.size ? { agents: this.agentsDiag() } : {});
  }
}

/* ======================================================================== the agent channel (ChartBridge 0.5.0)
   Contract AGENT_CHANNEL v1 (docs/AGENT_TAB.md has the page's side). Any number of agents (`agents` in config.txt, here the
   option agents: ['demo']), each with its own account (agent-<id>-account.txt; no file: Sim101), its own rules
   (agent-<id>-rules.txt; no file: the defaults below, Manrae's), its own day. AI is never in the order path: the fake, as
   ChartBridge, places every agent entry itself from the plan's numbers, inside the agent's rules. Every start puts every
   agent in shadow. The agent here is made up ("Demo Agent", id demo); nothing reaches a broker. */
export const AGENT_KEYS = {
  agentHello: ['type', 'name', 'build'], beat: ['type'], subscribe: ['type', 'root', 'days', 'tickHours', 'sub'],
  plan: ['type', 'id', 'root', 'side', 'kind', 'price', 'limitPrice', 'qty', 'stopTicks', 'targetTicks', 'expireSec', 'riskDollars', 'setup', 'reason', 'confidence',
    'firstTicks', 'firstQty', 'secondTicks', 'secondQty', 'beTicks', 'timeStopSec', 'stopPrice', 'targetR', 'firstR', 'secondR', 'beR'],   // ChartBridge 0.7.0: the managed exits, the time stop and the stop at a price (each optional)
  skip: ['type', 'id', 'setup', 'reason'], withdraw: ['type', 'id', 'reason'], note: ['type', 'kind', 'text'], flatten: ['type'],
};
/* the size ceiling (a ChartBridge constant: raising it is a code change and a review): minis 4, micros 40 from 0.8.0 (2 and 20
   before); an agent with no maxQty for a root has the default size, minis 2, micros 20 (ChartBridgeAgent.DefaultQty) */
export const AGENT_CEILING = { NQ: 4, ES: 4, MNQ: 40, MES: 40 };
export const AGENT_DEFAULT_QTY = { NQ: 2, ES: 2, MNQ: 20, MES: 20 };
/* ChartBridge 0.5.3 (Anthony 2026-10-10, ChartBridgeAgents.ShippedConfigCap): gate 3's config cap for an agent's MNQ entry is
   20, whatever config.txt's maxQty.MNQ says (that line caps the page, the bot and the copier only); other roots: config.txt's */
export const AGENT_SHIPPED_CAP = { MNQ: 40 };   // 0.8.0: the hard ceiling (20 before)
export const AGENT_DEFAULT_RULES = { roots: ['NQ', 'MNQ'], maxQty: { NQ: 2, MNQ: 20 }, entryFrom: '09:45', entryUntil: '15:00', flatAt: '15:55', maxExpireSec: 1800, maxTrades: null, maxLosses: null };
export const AGENT_NOTE_KINDS = ['look', 'thinking', 'lesson', 'notebook', 'status'];
/* ChartBridge 0.7.0: the plan's managed exits and time stop, checked in ChartBridge's order and words (ChartBridgeAgent.ManagedProblem).
   This fake checks and names them (the entry " mx"); it does not run the managed legs themselves (the split's buckets, the moves,
   the time stop's close): its legs stay the plain bracket at targetTicks. nt8/check/AgentHarness.cs (PlanFields028) proves those. */
export const AGENT_MANAGED_KEYS = ['firstTicks', 'firstQty', 'secondTicks', 'secondQty', 'beTicks', 'timeStopSec'];
export const AGENT_PRICE_KEYS = ['stopPrice', 'targetR', 'firstR', 'secondR', 'beR'];   // 0.7.0: the stop at a price, the levels in R from it (numbers)
export const AGENT_TIME_STOP = { min: 60, max: 82800 };
export function agentManagedProblem(m, maxBracket, strategies) {
  for (const k of AGENT_MANAGED_KEYS) if (m[k] !== undefined && (!isInt(m[k]) || m[k] < 1)) return isInt(m[k]) ? k + ' must be a whole number of 1 or more (leave it out for none)' : k + ' must be a whole number';
  for (const k of AGENT_PRICE_KEYS) if (m[k] !== undefined && !(typeof m[k] === 'number' && Number.isFinite(m[k]) && m[k] > 0 && (k === 'stopPrice' || m[k] <= 100))) return k + (k === 'stopPrice' ? ' must be a price above 0' : ' must be a number above 0 and at most 100 (R)');
  const has = k => m[k] !== undefined, priceStop = has('stopPrice');
  const v = k => m[k] || 0, split = v('firstTicks') > 0 || v('firstQty') > 0, thirds = v('secondTicks') > 0 || v('secondQty') > 0, managed = v('firstTicks') > 0 || v('beTicks') > 0 || priceStop;
  if ((managed || v('timeStopSec') > 0) && m.kind === 'stopLimit') return 'managed exits and a time stop go on a limit, stop or market plan (not a stop-limit)';
  if (split) {
    if (v('firstTicks') < 1 || v('firstQty') < 1) return 'firstTicks and firstQty go together (a split: both whole numbers of 1 or more)';
    if (m.targetTicks < 1) return 'a split needs a target for the rest (targetTicks 1 or more)';
    if (thirds && (v('secondTicks') < 1 || v('secondQty') < 1)) return 'secondTicks and secondQty go together (thirds: both whole numbers of 1 or more)';
    if (thirds && v('secondTicks') <= v('firstTicks')) return 'secondTicks must be beyond firstTicks';
    if (m.targetTicks <= (thirds ? v('secondTicks') : v('firstTicks'))) return 'targetTicks must be beyond ' + (thirds ? 'secondTicks' : 'firstTicks') + ' (the rest\'s target is the farthest)';
    const need = v('firstQty') + (thirds ? v('secondQty') : 0);
    if (m.qty <= need) return 'a split needs more contracts than its first targets take (' + need + '): a size of ' + m.qty + ' leaves none for the rest';
    if (v('beTicks') > 0) return 'beTicks goes on a plan without a split (a split moves the other stops to their fills when the first target fills)';
  } else if (thirds) return 'secondTicks and secondQty need firstTicks and firstQty (thirds are a split)';
  const anyR = has('targetR') || has('firstR') || has('secondR') || has('beR');
  if (anyR && !priceStop) return 'targetR, firstR, secondR and beR go with stopPrice (R is the fill\'s distance to the stop\'s price)';
  if (priceStop) {
    if (m.kind === 'stopLimit') return 'stopPrice goes on a limit, stop or market plan (not a stop-limit)';
    const buy = m.side === 'buy';
    if (!(buy ? m.stopPrice < m.price : m.stopPrice > m.price)) return 'stopPrice must be ' + (buy ? 'below' : 'above') + ' the plan\'s price (the stop is on the loss side)';
    if (has('targetR') && !(m.targetTicks >= 1)) return 'targetR needs targetTicks (its planned distance)';
    if (has('firstR') && v('firstTicks') < 1) return 'firstR needs firstTicks (its planned distance)';
    if (has('secondR') && v('secondTicks') < 1) return 'secondR needs secondTicks (its planned distance)';
    if (has('beR') && v('beTicks') < 1) return 'beR needs beTicks (its planned distance)';
    if (has('firstR') && has('secondR') && !(m.secondR > m.firstR)) return 'secondR must be beyond firstR';
    const inner = has('secondR') ? m.secondR : m.firstR;
    if (inner !== undefined && has('targetR') && !(m.targetR > inner)) return 'targetR must be beyond ' + (has('secondR') ? 'secondR' : 'firstR') + ' (the rest\'s target is the farthest)';
    if (v('firstTicks') > 0 && (has('firstR') !== has('targetR') || (v('secondTicks') > 0 && has('secondR') !== has('firstR')))) return 'with stopPrice a split\'s targets are all in R or all in ticks (firstR, secondR and targetR together)';
  }
  if (managed && !strategies) return 'managed exits need Order Strategies on (strategies = on in config.txt)';
  if (maxBracket > 0 && (v('firstTicks') > maxBracket || v('secondTicks') > maxBracket || v('beTicks') > maxBracket)) return 'firstTicks, secondTicks and beTicks must be at most ' + maxBracket + ' (maxBracketTicks in config.txt)';
  if (v('timeStopSec') > 0 && (v('timeStopSec') < AGENT_TIME_STOP.min || v('timeStopSec') > AGENT_TIME_STOP.max)) return 'timeStopSec must be from ' + AGENT_TIME_STOP.min + ' to ' + AGENT_TIME_STOP.max + ' seconds';
  return null;
}
const AGENT_ID_RX = /^[a-z][a-z0-9]{0,11}$/;
/* ChartBridge 0.5.0 as built (agent-channel 4d4a81f, nt8/ChartBridgeAgents.cs): a cancel not confirmed slows to every 30 s after
   10 tries and stops after 30 minutes; the flatten's NOT FLAT error every 10 s (every 60 s while the market is shut); the
   market trading in fact is a trade on that root in the last 5 s; a close that ended unfilled waits 30 s with the stop back;
   the lost-trade error every 60 s; 0.6.4: the no-trade-record error once that state has held 5 s on every pass */
export const AGENT_TIMING = Object.freeze({ orphanConfirmMs: 5000, cancelEveryMs: 3000, cancelSlowAfter: 10, cancelSlowMs: 30000, cancelGiveUpMs: 30 * 60000, flatErrorEveryMs: 10000,
  shutErrorEveryMs: 60000, tradingFreshMs: 5000, closeRetryHoldMs: 30000, lostTradeEveryMs: 60000, flatRetryMs: 3000, refusedEveryMs: 1000 });
const NY_DAY = new Intl.DateTimeFormat('en-US', { timeZone: 'America/New_York', hourCycle: 'h23', weekday: 'short', hour: '2-digit' });
/** The market is shut (ChartBridge sends no flatten order): 17:00 to 18:00 New York time Monday to Thursday, and Friday 17:00
 *  to Sunday 18:00 (fixed times, as built: NinjaTrader's trading hours are not read and holidays are not known). */
export function marketShut(ms) {
  const o = {}; for (const x of NY_DAY.formatToParts(new Date(ms))) o[x.type] = x.value;
  const h = +o.hour % 24;
  return o.weekday === 'Sat' ? true : o.weekday === 'Sun' ? h < 18 : o.weekday === 'Fri' ? h >= 17 : h >= 17 && h < 18;
}
const numText = v => String(+(+v).toFixed(8));   // as CbJson.Num: 25386, 25386.25
const TIME_RX = /^([01]\d|2[0-3]):([0-5]\d)$/;
const hhmm = t => +t.slice(0, 2) * 60 + +t.slice(3);
const NY = new Intl.DateTimeFormat('en-US', { timeZone: 'America/New_York', hourCycle: 'h23', hour: '2-digit', minute: '2-digit' });
/** minutes after midnight in New York of a UTC ms time */
export function nyMinutes(ms) { const o = {}; for (const x of NY.formatToParts(new Date(ms))) o[x.type] = x.value; return (+o.hour % 24) * 60 + +o.minute; }
/* ChartBridge 0.5.2: the agent window in session time, minutes since the 18:00 New York open (18:00 is 0, midnight 360, 17:00 1380),
   and closed when ChartBridgeCme.Closed says (the break, the weekend, a CME holiday, a holiday halt or early close) */
export const sessionMinute = m => ((m - 18 * 60) % 1440 + 1440) % 1440;
const NY_WALL = new Intl.DateTimeFormat('en-US', { timeZone: 'America/New_York', hourCycle: 'h23', year: 'numeric', month: '2-digit', day: '2-digit', hour: '2-digit', minute: '2-digit', second: '2-digit' });
/** New York wall-clock seconds stored as if UTC (the engine's time), of a UTC ms time */
export function nyWallSeconds(ms) { const o = {}; for (const x of NY_WALL.formatToParts(new Date(ms))) o[x.type] = x.value; return Date.UTC(+o.year, +o.month - 1, +o.day, +o.hour % 24, +o.minute, +o.second) / 1000; }
export const agentMarketClosed = ms => ENGINE.util.cmeClosed(nyWallSeconds(ms));
/** ChartBridge 0.5.2's rules check for the window (ChartBridgeAgent.RulesProblem), in its order and words */
export function agentWindowProblem(from, until, flat) {
  const f = sessionMinute(hhmm(from)), u = sessionMinute(hhmm(until)), fl = sessionMinute(hhmm(flat));
  if (fl > sessionMinute(hhmm('16:00'))) return 'flatAt must be 16:00 at the latest (the session runs from 18:00 to 17:00 New York time)';
  if (f >= u) return 'entryFrom must be before entryUntil in the session, which runs from 18:00 to 17:00 New York time (' + from + ' to ' + until + ' goes the wrong way round)';
  if (fl <= u) return 'flatAt must be after entryUntil in the session, which runs from 18:00 to 17:00 New York time';
  return null;
}
const pad2 = n => String(n).padStart(2, '0');
const NY_DATE = new Intl.DateTimeFormat('en-US', { timeZone: 'America/New_York', hourCycle: 'h23', year: 'numeric', month: '2-digit', day: '2-digit', hour: '2-digit' });
/** the trading day of a UTC ms time: 'YYYY-MM-DD' of the session's end (a new day at 18:00 New York) */
export function tradingDay(ms) {
  const o = {}; for (const x of NY_DATE.formatToParts(new Date(ms))) o[x.type] = x.value;
  let d = Date.UTC(+o.year, +o.month - 1, +o.day); if (+o.hour % 24 >= 18) d += 86400000;
  return new Date(d).toISOString().slice(0, 10);
}
const hm = m => pad2(Math.floor(m / 60)) + ':' + pad2(m % 60);

/** The strict parser for an agent's message (gate 8 as the contract says it): one flat object, no unknown or duplicate keys,
 *  plain strings (no backslash, no control characters) of at most 200 characters, except note.text (at most 1,000). */
export function checkAgentMessage(m, text) {
  if (!m || typeof m !== 'object' || Array.isArray(m)) return 'The message is not one JSON object.';
  if (text !== undefined && /\\/.test(text)) return 'The message has a backslash escape.';
  const keys = AGENT_KEYS[m.type];
  if (!keys) return 'Unknown message type ' + JSON.stringify(m.type) + '.';
  if (text !== undefined) { const seen = new Set(); for (const x of text.matchAll(/"([^"]*)"\s*:/g)) { if (seen.has(x[1])) return 'Key "' + x[1] + '" twice.'; seen.add(x[1]); } }
  for (const [k, v] of Object.entries(m)) {
    if (!keys.includes(k)) return 'Unknown key "' + k + '" in ' + m.type + '.';
    if (v !== null && typeof v === 'object') return 'The message has a nested object or list.';
    if (typeof v === 'boolean') return k + ' cannot be true or false.';
    if (typeof v === 'string' && (/[\u0000-\u001f\u007f]/.test(v) || v.length > (m.type === 'note' && k === 'text' ? 1000 : 200))) return k + ' is not a plain string of at most ' + (m.type === 'note' && k === 'text' ? '1,000' : '200') + ' characters.';
  }
  return null;
}

Object.assign(OrderDeskV3.prototype, {
  /** options: agents [ids] (config.txt `agents`), agentAccounts {id: account} (agent-<id>-account.txt), agentRules {id: rules},
   *  agentAnyTime (tests and smokes only: no entry window and no flat time, so they run at any hour). */
  agentsInit(o) {
    this.agents = new Map();
    this.unlisted = new Set();
    this.agentAnyTime = !!o.agentAnyTime;
    this.marketShutForce = null;                     // /test/agent-market-shut: true or false; null: the fixed hours (any time: open)
    for (const id of o.agents || []) {   // 0.5.7: an agent with no account file is on None (account null)
      if (!AGENT_ID_RX.test(id) || this.agents.has(id)) continue;
      const r = (o.agentRules || {})[id] || AGENT_DEFAULT_RULES;
      this.agents.set(id, { id, name: null, build: null, connected: false, simulated: false, conn: null, mode: 'shadow', killed: false, standDown: null,
        trades: 0, losses: 0, pnl: 0, account: (o.agentAccounts || {})[id] || null, chosen: !!(o.agentAccounts || {})[id], rules: JSON.parse(JSON.stringify(r)), lastBeat: 0, lastPlan: null,
        plans: [], notes: [], planIds: new Set(), proposals: new Map(), trade: null, msgTimes: [], flatJob: null, day: tradingDay(this.now()),
        refusedShownAt: -1e18, refusedHeld: 0, heldPlan: null, stuckCancels: 0, lost: new Map(), stateSent: '', welcomeRules: '',
        stats: { plans: 0, proposals: 0, placed: 0, refused: 0, heartbeatLost: 0, flattenedAt: null } });
    }
  },
  agentLogLine(a, what) { this.logLine('agent-' + a.id, a.account, what); },
  agentOfAccount(name) { for (const a of this.agents.values()) if (a.account === name) return a; return null; },
  /** the agent an order belongs to: its own mark, or its parent's (a leg) */
  agentOfOrder(o) { if (!o) return ''; if (o.agentId) return o.agentId; const p = o.parent ? this.orders.get(o.parent) : null; return p && p.agentId ? p.agentId : ''; },
  /** 0.5.7: the plan id of an agent's entry, its legs and its flat close ('' when not known) */
  agentPlanOfOrder(o) { if (!o) return ''; if (o.agentId) return o.planId || ''; const p = o.parent ? this.orders.get(o.parent) : null; return p && p.agentId ? p.planId || '' : ''; },
  agentRootsOf(a) { return a.rules.roots.slice(); },
  agentSim(a) { const x = this.acct.get(a.account); return !!(x && x.sim); },
  agentWorkingEntries(a) { return [...this.orders.values()].filter(o => isWorking(o) && o.agentId === a.id && o.role === 'entry'); },
  agentOpenProposals(a) { return [...a.proposals.values()].filter(p => p.state === 'open'); },
  agentPosition(a) {
    if (!a.trade) return null;
    const p = this.pos(a.account, a.trade.root);
    return p.qty ? { root: a.trade.root, qty: p.qty, avgPrice: p.avgPrice } : null;
  },
  /** the owner of (account, root): 'agent:<id>', 'bot', 'copier', 'page', or null (flat, no entry working) */
  ownerOf(account, root) {
    for (const a of this.agents.values()) if (a.account === account && ((a.trade && a.trade.root === root && this.pos(account, root).qty) || this.agentWorkingEntries(a).some(o => o.root === root) || this.agentSticky(a, root))) return 'agent:' + a.id;
    const entry = [...this.orders.values()].find(o => isWorking(o) && o.account === account && o.root === root && o.role === 'entry');
    if (entry) return entry.by === 'bot' ? 'bot' : entry.copier ? 'copier' : 'page';
    if (this.pos(account, root).qty) return 'page';
    return null;
  },
  agentOwns(a) { for (const r of new Set(this.agentRootsOf(a).concat(a.trade ? [a.trade.root] : []))) if (this.ownerOf(a.account, r) === 'agent:' + a.id) return true; return false; },
  /** the owner lock for a new entry (section 6): while an agent owns (account, root) every entry from another source is
   *  refused; a page order that only reduces the position is an exit and passes */
  /* As built (review A-S5): a page order that only reduces passes as an exit, and only a MARKET order with no bracket and no
     strategy, the other side of the position, at most its size; a resting page limit, stop or MIT is refused (it could
     outlive the position and open one with no stop). Other sources: "until it is flat". m: the order message. */
  agentLockFor(account, root, source, m) {
    if (!this.agents || !this.agents.size) return null;
    const owner = this.ownerOf(account, root);
    if (!owner || !owner.startsWith('agent:') || owner === source) return null;
    const p = this.pos(account, root).qty, x = m || {};
    if (source === 'page') {
      if (x.kind === 'market' && x.bracket === undefined && x.strategy === undefined && p && (x.side === 'buy') === (p < 0) && x.qty <= Math.abs(p)) return null;
      return account + ' ' + root + ' belongs to agent ' + owner.slice(6) + ': use Flatten, or move its stop or target';
    }
    return account + ' ' + root + ' belongs to agent ' + owner.slice(6) + ' until it is flat';
  },
  /** only a chosen account is the agent's (as built): the bot, the copier and other agents refuse only an account chosen on
   *  the page (agent-<id>-account.txt); an agent on its unchosen default Sim101 claims it against nobody */
  chosenAgentOf(name) { if (!name) return null; for (const a of this.agents.values()) if (a.chosen && a.account === name) return a; return null; },
  /** an account clash stands the AGENT down, in plain words (as built): the bot's account and the copier's leader and
   *  followers whatever the switches; another agent's chosen account, or two agents both on their unchosen default */
  agentClash(a) {
    const acct = a.account, tail = ': choose an account for agent ' + a.id + ' on the Agent tab (an agent never shares an account)';
    if (!acct) return null;   // 0.5.7: None clashes with nobody
    if (acct === this.botAccount) return acct + ' is also the bot\'s account' + tail;
    if (acct === this.copier.leader) return acct + ' is also the copier\'s leader' + tail;
    if (this.copier.followers.has(acct)) return acct + ' is also a copier follower' + tail;
    for (const b of this.agents.values()) if (b !== a && b.account === acct && (b.chosen || !a.chosen)) return acct + ' is also agent ' + b.id + '\'s account' + tail;
    return null;
  },
  agentStoodDown(a) { return (a.account || a.groupView ? null : 'agent ' + a.id + '\'s account is None: no new entries until an account is chosen on the Agent tab') || this.agentSdWords(a) || this.agentClash(a) || a.standDown; },
  /* ChartBridge 0.6.2 (SPEC CE-2, agent-standdowns.txt), simulated: stand-downs per build and group; the agent raises, the page clears */
  agentGroupOf(a) { return a.groupView ? a.groupView.group.id : this.gr && a.account ? this.gr.members.get(a.account) || null : null; },
  agentSdWords(a) {
    const gid = this.agentGroupOf(a), s = gid ? (this.standDowns || []).find(x => x.build === a.build && x.group === gid) : null;
    const g = s && this.gr ? this.gr.list.get(gid) : null;
    return s ? 'build ' + s.build + ' stands down on group ' + (g ? g.name : gid) + ' (' + s.kind + ': ' + s.why + '): no new entries from it on that group until Anthony clears it on the Agent tab\'s Board (exits always work)' : null;
  },
  standDownsMsg() { return { type: 'agentStandDowns', list: (this.standDowns || []).map(s => ({ build: s.build, group: s.group, name: this.gr && this.gr.list.get(s.group) ? this.gr.list.get(s.group).name : null, why: s.why, kind: s.kind, at: s.at })), error: null }; },
  /** the runner's standDown {group, kind, why} (the fake bridge's /test/agent-standdown stands in for it) */
  agentStandDown(a, group, kind, why) {
    this.standDowns = this.standDowns || [];
    if (!this.standDowns.some(x => x.build === a.build && x.group === group)) this.standDowns.push({ build: a.build, group, kind, why, at: this.now() });
    const g = this.gr ? this.gr.list.get(group) : null;
    this.broadcastV3({ type: 'status', level: 'warn', text: 'Agent ' + a.id + ' stood down build ' + a.build + ' on group ' + (g ? g.name : group) + ' (' + kind + ': ' + why + '): no new entries from it on ' + (g ? g.name : group) + ' until Anthony clears it on the Agent tab\'s Board; exits always work' });
    this.broadcastV3(this.standDownsMsg());
    for (const x of this.agents.values()) this.agentNotify(x);
  },
  check_agentStandDownClear(m) {
    if (typeof m.build !== 'string' || !m.build || m.build.length > 40) return 'build must be the build\'s name (1 to 40 characters)';
    if (typeof m.group !== 'string' || !/^g[1-9][0-9]{0,8}$/.test(m.group)) return 'group must be a group id (a plain string such as g1)';
    return (this.standDowns || []).some(x => x.build === m.build && x.group === m.group) ? null : 'no stand-down of build ' + m.build + ' on group ' + m.group;
  },
  do_agentStandDownClear(m) {
    const was = this.standDowns.find(x => x.build === m.build && x.group === m.group), g = this.gr ? this.gr.list.get(m.group) : null;
    this.standDowns = this.standDowns.filter(x => x !== was);
    this.log.push({ file: 'agent-standdowns.txt', line: 'stand-down of build ' + m.build + ' on group ' + (g ? g.name : m.group) + ' (' + m.group + ') cleared on the page' });
    this.broadcastV3({ type: 'status', level: 'info', text: 'Agent stand-down of build ' + m.build + ' on group ' + (g ? g.name : m.group) + ' (' + m.group + ') cleared on the page (it was ' + was.kind + ': ' + was.why + '); new entries from it may go there again' });
    this.broadcastV3(this.standDownsMsg());
    for (const x of this.agents.values()) this.agentNotify(x);
  },
  /** NinjaTrader lists the account (the fake: known, not archived, not hidden with /test/agent-unlist) */
  agentListed(name) { const x = this.acct.get(name); return !!x && x.state !== 'archived' && !this.unlisted.has(name); },
  agentOutside(a, t) {
    if (this.agentAnyTime) return false;
    if (agentMarketClosed(t)) return true;
    const s = sessionMinute(nyMinutes(t));
    return s < sessionMinute(hhmm(a.rules.entryFrom)) || s >= sessionMinute(hhmm(a.rules.entryUntil));
  },
  agentFlatHours(a, t) {
    if (a.forceFlatHours) return true;
    if (this.agentAnyTime) return false;
    if (agentMarketClosed(t)) return true;
    const s = sessionMinute(nyMinutes(t));
    return s >= sessionMinute(hhmm(a.rules.flatAt)) || s < sessionMinute(hhmm(a.rules.entryFrom));
  },
  agentRulesOut(a) { const r = a.rules; return Object.assign({ roots: r.roots.slice(), maxQty: Object.assign({}, r.maxQty), entryFrom: r.entryFrom, entryUntil: r.entryUntil, flatAt: r.flatAt, maxExpireSec: r.maxExpireSec, maxTrades: r.maxTrades, maxLosses: r.maxLosses }, r.stopEntry ? { stopEntry: true } : {}); },   // 0.7.0: stopEntry only when on
  agentMsg(a) {
    const m = { type: 'agent', agent: a.id, name: a.name, build: a.build, enabled: true, connected: a.connected, mode: a.mode, account: a.account, sim: this.agentSim(a),
      league: !!a.league && !a.groupView, rules: this.agentRulesOut(a),   // 0.6.2: league, in ChartBridge's order
      position: this.agentPosition(a), pnlToday: +a.pnl.toFixed(2), trades: a.trades, losses: a.losses, killed: a.killed, standDown: this.agentStoodDown(a),
      standDowns: (this.standDowns || []).filter(s => s.build === a.build).map(s => ({ group: s.group, why: s.why, kind: s.kind, at: s.at })), owns: this.agentOwns(a),   // 0.6.2
      lastBeatMs: a.connected ? (a.simulated ? 400 : this.now() - a.lastBeat) : null, lastPlan: a.lastPlan };
    // ChartBridge 0.6.0 (group trading): a sample group view set by the smoke's /test/agent-group (made-up numbers): account
    // null, group, seatsRev and each seat, as ChartBridgeAgents.cs's strip carries them
    return a.groupView ? Object.assign(m, { account: null, sim: true, group: a.groupView.group, seatsRev: a.groupView.rev, seats: a.groupView.seats }) : m;
  },
  /** agentState (section 10, as built): with its session (the day file's, rolled at 18:00 ET); sent after every hello and
   *  again whenever a field changed */
  agentStateMsg(a) { return { type: 'agentState', mode: a.mode, killed: a.killed, standDown: this.agentStoodDown(a), trades: a.trades, losses: a.losses, pnlToday: +a.pnl.toFixed(2), owns: this.agentOwns(a), session: a.day }; },
  agentSendState(a, force) { if (!a.conn || !a.helloed) return; const m = this.agentStateMsg(a), j = JSON.stringify(m); if (force || j !== a.stateSent) { a.stateSent = j; this.send(a.conn, m); } },
  /** the roots ChartBridge serves now (the fake: those it has an instrument for), in the rules' order */
  agentServed(a) { return a.rules.roots.filter(r => this.instruments[r]); },
  /** gate 3's config cap for an agent's entry (0.5.3, ChartBridgeOrders.AgentCap): AGENT_SHIPPED_CAP where one ships, else config.txt's */
  agentCapFor(root) { return AGENT_SHIPPED_CAP[root] || this.capFor(root); },
  /** gate 3 (0.5.3 review, ChartBridgeOrders.AgentExitCap): a page market order that only reduces an agent's position (the owner
   *  lock's exit) skips the per-order qty check, and the position count is held to the agent's cap (or the position when that is
   *  larger), never below the page's; working orders on that side still count. Anything else: config.txt's cap, as before */
  orderCap(m) {
    if (this._orderSource === 'bot') return [Math.min(this.bot.size || 0, BOT_CEILING[m.root] || 0), 'the bot\'s size on the Bot tab; the hard ceiling for ' + m.root + ' is ' + (BOT_CEILING[m.root] || 0), false];   // release 1 (1.6b): never config.txt's
    const page = [this.capFor(m.root), 'maxQty.' + m.root + ' in config.txt', false];
    if (!this.agents || !this.agents.size || this._orderSource) return page;
    const owner = this.ownerOf(m.account, m.root), p = this.pos(m.account, m.root).qty;
    if (!owner || !owner.startsWith('agent:') || m.kind !== 'market' || m.bracket !== undefined || m.strategy !== undefined || !p || (m.side === 'buy') !== (p < 0) || m.qty > Math.abs(p)) return page;
    const a = this.agents.get(owner.slice(6)), r = m.root, held = Math.abs(p);
    const own = Math.min(a.rules.maxQty[r] === undefined ? AGENT_DEFAULT_QTY[r] || 0 : a.rules.maxQty[r], AGENT_CEILING[r] || 0), conf = this.agentCapFor(r);
    const ac = Math.min(own, conf), cap = Math.max(ac, held);
    if (cap <= page[0]) return [page[0], page[1], true];
    return [cap, 'an exit from agent ' + a.id + '\'s position: ' + (ac < held ? 'its ' + held + ' contracts' : conf < own ? 'maxQty.' + r + ' in config.txt' : this.agentCapWords(a, r, own)), true];
  },
  /** 0.5.3 re-review (ChartBridgeOrders.PlaceOrderLocked): an exit, with the page's exits still working on that side (orders
   *  that are no bracket leg), closes at most the position, so two quick exits never flip it; null when it may go on */
  exitOver(m) {
    const held = Math.abs(this.pos(m.account, m.root).qty), owner = this.ownerOf(m.account, m.root);
    let lone = 0;
    for (const o of this.orders.values()) if (isWorking(o) && o.account === m.account && o.root === m.root && o.side === m.side && !o.oco && o.role !== 'stop' && o.role !== 'target') lone += o.qty - o.filled;
    if (lone + m.qty <= held) return null;
    return 'This exit would close ' + (lone + m.qty) + ' ' + m.root + ' contracts (working exits ' + lone + ', this order ' + m.qty + ') of agent ' + owner.slice(6) + '\'s position of ' + held + ': an exit closes at most the position (use Flatten to close it all).';
  },
  /** the words for the agent's cap that applied (0.5.3 review, ChartBridgeAgents.CapWords): its own rule when below the hard
   *  ceiling, else the hard ceiling (a rule is never above it) */
  agentCapWords(a, root, rule) { return rule < AGENT_CEILING[root] ? 'agent ' + a.id + '\'s maxQty for ' + root : 'the hard ceiling of ' + AGENT_CEILING[root] + ' for ' + root; },
  /** welcome.rules (section 10, as built): the caps really enforced: per root the smallest of the agent's rule, the ceiling
   *  and config.txt's gate 3 cap; config.txt's maxBracketTicks and maxTicksAway (null when not set). The pages' `agent`
   *  message keeps the agent's own rules. */
  agentEnforcedRules(a) {
    const r = this.agentRulesOut(a);
    r.maxQty = Object.fromEntries(r.roots.map(x => [x, Math.min(a.rules.maxQty[x] === undefined ? AGENT_DEFAULT_QTY[x] : a.rules.maxQty[x], AGENT_CEILING[x] || 0, this.agentCapFor(x))]));
    r.maxBracketTicks = this.config.maxBracketTicks > 0 ? this.config.maxBracketTicks : null;
    r.maxTicksAway = this.config.maxTicksAway > 0 ? this.config.maxTicksAway : null;
    return r;
  },
  agentWelcome(a) {
    const rules = this.agentEnforcedRules(a); a.welcomeRules = JSON.stringify(rules);
    return { type: 'welcome', version: '0.5.0', agent: a.id, mode: a.mode, account: a.account, sim: this.agentSim(a), strategies: this.sw.strategies !== false, rules,
      instruments: this.agentServed(a).map(r => ({ root: r, name: this.instruments[r].name, tick: this.instruments[r].tick, pointValue: this.instruments[r].pointValue })) };
  },
  agentNotify(a) { this.broadcastV3(this.agentMsg(a)); this.agentSendState(a); },
  agentToAgent(a, msg) { if (a.conn) this.send(a.conn, msg); },
  agentAnswer(a, id, answer, text) { this.agentToAgent(a, { type: 'answer', id, answer, text }); },
  /** a v3 page that signs in gets every agent's `agent`, its open proposals, its last 200 notes and last 50 plans */
  agentsOnAuth(conn) {
    if (!conn.v3 || !conn.authed) return;
    this.send(conn, this.standDownsMsg());   // 0.6.2: every stand-down in force
    for (const a of this.agents.values()) {
      this.send(conn, this.agentMsg(a));
      for (const p of this.agentOpenProposals(a)) this.send(conn, p);
      for (const n of a.notes) this.send(conn, n);
      for (const p of a.plans) this.send(conn, p);
    }
  },
  /** once a second (the fake bridge): `agent` to the pages while connected */
  agentsBeat() { for (const a of this.agents.values()) if (a.connected) this.broadcastV3(this.agentMsg(a)); },
  agentsDiag() {
    const out = {};
    for (const a of this.agents.values()) out[a.id] = { connected: a.connected, mode: a.mode, killed: a.killed, plans: a.stats.plans, proposals: a.stats.proposals, placed: a.stats.placed,
      refused: a.stats.refused, heartbeatLost: a.stats.heartbeatLost, flattenedAt: a.stats.flattenedAt, secretFile: 'ok', league: !!a.league && !a.groupView };   // 0.6.2
    return out;
  },

  /* ---------------- page to server (section 7) */
  agentPageCheck(m) {
    if (!this.agents.size) return m.type + ' is refused: there are no agents on this ChartBridge (agents in config.txt).';
    if (m.type === 'agentStandDownClear') return null;   // 0.6.2: no agent key (a stand-down is the build's on the group)
    if (m.type === 'agentStopAll' || m.type === 'agentKillAllProp') return null;   // plan step 3.2: no agent key (every trader)
    if (typeof m.agent !== 'string' || !this.agents.has(m.agent)) return 'No agent ' + m.agent + '.';
    return null;
  },
  check_agentMode(m) {
    const a = this.agents.get(m.agent);
    if (!['shadow', 'copilot', 'auto'].includes(m.mode)) return 'mode must be shadow, copilot or auto.';
    const acc = this.acct.get(a.account);
    if (m.mode === 'auto' && !a.account) return 'auto refused: ' + this.agentStoodDown(a);   // 0.5.7: None
    if (m.mode === 'auto' && this.agentClash(a)) return 'auto refused: ' + this.agentClash(a);
    if (m.mode === 'auto' && !(this.accounts.includes(a.account) && this.connected(a.account) && acc && acc.state !== 'gone')) return 'auto refused: ' + a.account + ' is not tradable now (its checkmark, Connected): ' + a.id + ' needs it tradable';
    return null;
  },
  do_agentMode(m) {
    const a = this.agents.get(m.agent), was = a.mode;
    if (was === m.mode) { this.agentNotify(a); return; }
    if (was === 'copilot') this.agentExpireProposals(a, 'not answered', 'the mode left copilot');
    if (was === 'auto') this.agentCancelEntries(a, 'expired', 'the mode left auto');
    a.mode = m.mode;
    this.agentLogLine(a, 'mode ' + m.mode + ' (was ' + was + '), set by the page');
    this.agentToAgent(a, this.agentWelcome(a));
    this.agentNotify(a);
  },
  /* plan step 3.2 (Legion's header). The fake bridge knows no prop account and no account ledger (sample data only), so both
     answer with ChartBridge's status line and touch no trader; a test that wants the effect reads nt8/check (AgentHarness.cs). */
  /* round 4 (ChartBridge 0.6.25, PressStatus): the press's cid after the text when it sent one; pressCid off (a ChartBridge before
     0.6.25, set by the fake bridge from its --version) leaves it out, as an older ChartBridge does */
  pressStatus(m, text) { return Object.assign({ type: 'status', level: 'warn', text }, this.pressCid && m && typeof m.cid === 'string' ? { cid: m.cid } : {}); },
  check_agentStopAll() { return null; },
  do_agentStopAll(m) { this.broadcastV3(this.pressStatus(m, 'Stop all automation: no bot or agent is on a prop account: nothing was done (the fake bridge knows no prop account and no ledger)')); },
  check_agentKillAllProp() { return null; },
  do_agentKillAllProp(m) { this.broadcastV3(this.pressStatus(m, 'Kill all (prop accounts): no agent is on prop accounts: nothing was done (the fake bridge knows no prop account)')); },
  /* plan step 3.2: Shadow, its unfilled entries cancelled, its Copilot proposals expired, then its own flatten (as ChartBridge) */
  /* the R12 delta X2: a refusal set by the test control /test/agent-refuse-flatoff (once), as ChartBridge's action rate refuses */
  check_agentFlattenOff(m) {
    const why = this.refuseFlatOff.get(m.agent);
    if (why) { this.refuseFlatOff.delete(m.agent); return why; }
    return null;
  },
  do_agentFlattenOff(m) {
    const a = this.agents.get(m.agent), was = a.mode;
    a.mode = 'shadow';
    this.agentCancelEntries(a, 'expired', 'Flatten and turn off');
    this.agentExpireProposals(a, 'not answered', 'Flatten and turn off');
    if (!this.flatOffNoFill) this.agentFlatten(a, 'Flatten and turn off');   // /test/agent-flatoff-nofill: Shadow, and no fill
    this.broadcastV3({ type: 'status', level: 'warn', text: 'Agent ' + a.id + ': Flatten and turn off: mode shadow' + (was !== 'shadow' ? ' (was ' + was + ')' : '') });
    this.agentToAgent(a, this.agentWelcome(a));
    this.agentNotify(a);
  },
  check_agentKill(m) { return typeof m.on === 'boolean' ? null : 'on must be true or false.'; },
  do_agentKill(m) {
    const a = this.agents.get(m.agent);
    a.killed = m.on;
    if (m.on) {
      this.agentCancelEntries(a, 'expired', 'the kill switch');
      this.agentExpireProposals(a, 'not answered', 'the kill switch');
      this.broadcastV3({ type: 'status', level: 'warn', text: 'Agent ' + a.id + ': the kill switch: its unfilled entries are cancelled; any position keeps its stop and target' });
    }
    this.agentLogLine(a, 'kill switch ' + (m.on ? 'on' : 'off') + ' by the page');
    this.agentNotify(a);
  },
  check_agentSeen(m) {
    const a = this.agents.get(m.agent), p = a.proposals.get(m.id);
    if (!p) return 'No proposal ' + m.id + ' from ' + a.id + '.';
    if (!isInt(m.at) || m.at < 1) return 'at must be page UTC ms.';
    return null;
  },
  do_agentSeen(m) { const a = this.agents.get(m.agent), p = a.proposals.get(m.id); if (p.seenAt === null) { p.seenAt = m.at; this.broadcastV3(p); } },
  check_agentAnswer(m) {
    const a = this.agents.get(m.agent), p = a.proposals.get(m.id);
    if (!p) return 'No proposal ' + m.id + ' from ' + a.id + '.';
    if (p.state !== 'open') return 'Proposal ' + m.id + ' is ' + p.state + '.';
    if (m.answer !== 'accept' && m.answer !== 'reject') return 'answer must be accept or reject.';
    if (!isInt(m.at) || m.at < 1) return 'at must be page UTC ms.';
    return null;
  },
  do_agentAnswer(m, conn) {
    const a = this.agents.get(m.agent), p = a.proposals.get(m.id);
    p.answeredAt = m.at;
    if (m.answer === 'reject') { p.state = 'rejected'; this.broadcastV3(p); this.agentAnswer(a, p.id, 'rejected', 'rejected by the page'); this.agentLogLine(a, p.id + ' rejected'); return; }
    const left = p.expiresAt - this.now();
    if (left < 5000) {                              // accepted with under 5 s left: refused as expired
      p.state = 'expired'; this.broadcastV3(p); this.agentAnswer(a, p.id, 'expired', 'accepted with under 5 s left');
      this.send(conn, Object.assign({ type: 'reject' }, m.cid ? { cid: m.cid } : {}, { reason: 'Proposal ' + p.id + ' expired: under 5 s were left when it was accepted' }));
      return;
    }
    const why = this.agentPlanChecks(a, p, { placing: p.id });   // every check again at this moment
    if (why) {
      p.state = 'rejected'; a.stats.refused++; this.broadcastV3(p); this.agentAnswer(a, p.id, 'refused', why);
      this.agentLogLine(a, p.id + ' accepted but refused: ' + why);
      this.send(conn, Object.assign({ type: 'reject' }, m.cid ? { cid: m.cid } : {}, { reason: 'Proposal ' + p.id + ' was accepted but refused: ' + why }));
      return;
    }
    p.state = 'accepted'; this.broadcastV3(p);
    this.agentAnswer(a, p.id, 'accepted', 'accepted by the page');
    const po = this.agentPlace(a, p, p.expiresAt);
    this.agentAnswer(a, p.id, 'placed', 'placed on ' + a.account + ' as order ' + po.id + '; it works until ' + new Date(po.expiresAt).toISOString());
    this.agentNotify(a);
  },
  /* agentAccount (sections 6 and 7) */
  check_agentAccount(m) {
    const a = this.agents.get(m.agent), name = m.account, x = typeof name === 'string' ? this.acct.get(name) : null;
    if (m.keepMode !== undefined && !['shadow', 'copilot', 'auto'].includes(m.keepMode)) return 'keepMode must be shadow, copilot or auto (the mode the page\'s question named)';
    /* ChartBridge 0.6.0: a whole group (simulated: its members become his seats, nothing more is checked than this) */
    if (m.league === true && m.group !== undefined) return 'a league seat is one Sim account, never a group';   // 0.6.2
    if (m.league === true && name === null) return 'a league seat needs its Sim account (league goes with an account, never None)';
    if (m.group !== undefined) {
      if (m.account !== undefined) return 'agentAccount takes account or group, never both';
      const g = this.gr && typeof m.group === 'string' ? this.gr.list.get(m.group) : null;
      if (!g) return 'no group ' + m.group;
      if (![...this.gr.members.values()].includes(g.id)) return 'group ' + g.name + ' has no accounts';
      if (a.groupView && a.groupView.group.id === g.id) return 'group ' + g.name + ' is already ' + a.id + '\'s';
      if (a.trade || this.agentWorkingEntries(a).length || this.agentOpenProposals(a).length) return a.id + ' has a position, a working entry or a proposal: choose its account when it is flat';
      return null;
    }
    if (name === null) return a.trade || this.agentWorkingEntries(a).length || this.agentOpenProposals(a).length ? a.id + ' has a position, a working entry or a proposal: choose None when it is flat' : null;   // 0.5.7: None
    if (typeof name !== 'string' || !name || name.trim() !== name || name === '-') return 'account must be an account name, or null for None';
    if (/^(Backtest|Playback)/i.test(name)) return name + ' is a Backtest or Playback account: an agent never trades one';
    if (!x || x.state === 'archived') return name + ' is not in NinjaTrader';
    if (name === a.account && (m.league === true) === !!a.league) return name + ' is already ' + a.id + '\'s account';
    if (m.league === true && !(x && x.sim)) return 'agent ' + a.id + ' is a league seat: Sim accounts only (' + name + ' is not NinjaTrader\'s simulator)';   // 0.6.2
    /* the bot's and the copier's accounts whether or not those switches are on (lead's default) */
    if (name === this.botAccount) return name + ' is the bot\'s account: an agent trades an account of its own';
    if (name === this.copier.leader) return name + ' is the copier\'s leader: an agent trades an account of its own';
    if (this.copier.followers.has(name)) return name + ' is a copier follower: an agent trades an account of its own';
    const other = this.chosenAgentOf(name); if (other && other !== a) return name + ' is agent ' + other.id + '\'s account: an agent trades an account of its own';
    if (!this.config.trading || !this.accounts.includes(name) || !this.connected(name) || x.state === 'gone') return name + ' is not tradable now (its checkmark on the Accounts tab, Connected)';
    if (a.trade || this.agentWorkingEntries(a).length || this.agentOpenProposals(a).length) return a.id + ' has a position, a working entry or a proposal: choose its account when it is flat';
    for (const acc of [a.account, name]) for (const r of this.agentRootsOf(a)) {
      if (this.pos(acc, r).qty || [...this.orders.values()].some(o => isWorking(o) && o.account === acc && o.root === r))
        return (acc === name ? name : a.id + '\'s account ' + acc) + ' holds a position or a working order on ' + r + ': choose ' + a.id + '\'s account when both accounts are flat on ' + a.rules.roots.join(' and ');
    }
    return null;
  },
  do_agentAccount(m) {
    const a = this.agents.get(m.agent), old = a.account;
    if (m.group !== undefined) {   // 0.6.0, simulated: the group's members as his seats (sample view, no trade)
      const g = this.gr.list.get(m.group), members = [...this.gr.members].filter(([, id]) => id === g.id).map(([x]) => x).sort();
      a.groupView = { group: { id: g.id, name: g.name }, rev: 1, seats: members.map(x => ({ account: x, owns: false, position: null, pnlToday: 0, trades: 0, sim: !!(this.acct.get(x) || {}).sim, seat: true, out: null, lastPlan: null, size: null, risk: null, lastPnl: null })) };
      a.account = null; a.chosen = true; a.league = false;
      if (!(m.keepMode !== undefined && m.keepMode === a.mode)) a.mode = 'shadow';
      this.agentLogLine(a, 'group ' + g.name + ', was ' + (old || '-') + ', set by the page');
      this.agentToAgent(a, this.agentWelcome(a));
      this.agentNotify(a);
      return;
    }
    a.groupView = null;
    a.account = m.account; a.chosen = m.account !== null; a.league = m.league === true && m.account !== null;   // 0.6.2: league<TAB><account>   // written to agent-<id>-account.txt: now the agent's (None: "-", claiming nothing)
    /* ChartBridge 0.5.2 (Anthony 2026-10-08, and its review): the mode is kept only when the page says which mode its question
       named (keepMode) and that is the mode now; without it (a page before 1.18.1) or when another page changed the mode since,
       shadow, as until 0.5.1 */
    const was = a.mode, kept = m.keepMode !== undefined && m.keepMode === was;
    if (!kept) a.mode = 'shadow';
    const modeSay = kept ? 'mode ' + was + ' kept' : was === 'shadow' ? 'mode shadow'
      : 'mode shadow (was ' + was + (m.keepMode === undefined ? ': the page did not say which mode it showed' : ': the page\'s question named ' + m.keepMode) + ')';
    this.agentLogLine(a, (m.account === null ? 'account None (nothing trades)' : 'account ' + m.account + ' (' + (this.agentSim(a) ? 'Sim' : 'LIVE') + ')') + ', was ' + (old || '-') + ', set by the page; ' + modeSay);
    this.agentToAgent(a, this.agentWelcome(a));
    this.agentNotify(a);
  },
  /* agentRules (sections 3 and 7): flat keys */
  check_agentRules(m) {
    const a = this.agents.get(m.agent);
    if (typeof m.roots !== 'string' || !m.roots) return 'roots must be a comma list such as NQ,MNQ';
    const roots = m.roots.split(',').map(x => x.trim());
    if (new Set(roots).size !== roots.length) return 'roots names a root twice';
    for (const r of roots) {
      if (!AGENT_CEILING[r]) return r + ' cannot be an agent\'s root (NQ, MNQ, ES or MES)';
      if (!this.instruments[r] || this.instruments[r].quoteOnly) return r + ' is not traded by ChartBridge (served, not quote only)';
      const q = m['maxQty' + r] === undefined ? AGENT_CEILING[r] : m['maxQty' + r];   // left out: its hard ceiling (as built)
      if (!isInt(q) || q < 1 || q > AGENT_CEILING[r]) return 'maxQty' + r + ' must be a whole number from 1 to ' + AGENT_CEILING[r] + ' (the ceiling)';
    }
    for (const r of Object.keys(AGENT_CEILING)) if (!roots.includes(r) && m['maxQty' + r] !== undefined && m['maxQty' + r] !== 0) return 'maxQty' + r + ' is for a root not in roots (only 0 is taken there)';
    for (const k of ['entryFrom', 'entryUntil', 'flatAt']) if (typeof m[k] !== 'string' || !TIME_RX.test(m[k])) return k + ' must be a New York time HH:MM';
    { const w = agentWindowProblem(m.entryFrom, m.entryUntil, m.flatAt); if (w) return w; }   // 0.5.2: session order
    if (!isInt(m.maxExpireSec) || m.maxExpireSec < 60 || m.maxExpireSec > 1800) return 'maxExpireSec must be a whole number from 60 to 1800';
    if (!isInt(m.maxTrades) || m.maxTrades < 0 || m.maxTrades > 50) return 'maxTrades must be 0 (none) or a whole number from 1 to 50';
    if (!isInt(m.maxLosses) || m.maxLosses < 0 || m.maxLosses > 20) return 'maxLosses must be 0 (none) or a whole number from 1 to 20';
    if (m.stopEntry !== undefined && typeof m.stopEntry !== 'boolean') return 'stopEntry must be true or false';   // 0.7.0
    if (a.trade || this.agentWorkingEntries(a).length || this.agentOpenProposals(a).length) {
      /* ChartBridge 0.5.4 (SameButWindow): the window alone may change; the roots, each size, maxExpireSec, maxTrades, maxLosses wait */
      const cur = a.rules, q = r => (m['maxQty' + r] === undefined ? AGENT_CEILING[r] : m['maxQty' + r]);
      const same = cur.roots.join(',') === roots.join(',') && roots.every(r => cur.maxQty[r] === q(r)) && cur.maxExpireSec === m.maxExpireSec && (cur.maxTrades || 0) === m.maxTrades && (cur.maxLosses || 0) === m.maxLosses;
      if (!same) return a.id + ' has a position, a working entry or an open proposal: only its window (entries from, until, flat at) can change now; change its other rules when it is flat';
    }
    return null;
  },
  do_agentRules(m) {
    const a = this.agents.get(m.agent), roots = m.roots.split(',').map(x => x.trim());
    a.rules = { roots, maxQty: Object.fromEntries(roots.map(r => [r, m['maxQty' + r] === undefined ? AGENT_CEILING[r] : m['maxQty' + r]])), entryFrom: m.entryFrom, entryUntil: m.entryUntil, flatAt: m.flatAt, maxExpireSec: m.maxExpireSec,
      maxTrades: m.maxTrades || null, maxLosses: m.maxLosses || null, stopEntry: m.stopEntry === true };   // 0.7.0: left out, off
    /* a tighter rule can stand the agent down now; a rules change never lifts a stand-down (only 18:00 ET does: lead's default) */
    if (a.rules.maxLosses && a.losses >= a.rules.maxLosses && !a.standDown) a.standDown = a.losses + ' losing trades today: no new entries until 18:00 ET';
    this.agentLogLine(a, 'rules set by the page: ' + JSON.stringify(this.agentRulesOut(a)));
    this.agentToAgent(a, this.agentWelcome(a));
    this.agentNotify(a);
  },

  /* ---------------- agent to server (section 4) */
  /** connect a simulated agent (tests and smokes) or note a real one's socket; returns the agent or null */
  agentConnect(id, conn) {
    const a = this.agents.get(id); if (!a) return null;
    a.conn = conn || null; a.simulated = !conn; a.lastBeat = this.now(); a.connAt = this.now(); a.helloed = false;
    return a;
  },
  agentDrop(id, why) {
    const a = this.agents.get(id); if (!a || (!a.connected && !a.conn)) return;
    a.connected = false; a.conn = null; a.simulated = false; a.helloed = false; a.stats.heartbeatLost++;
    this.agentCancelEntries(a, 'expired', why);
    this.agentExpireProposals(a, 'not answered', why);
    this.broadcastV3({ type: 'status', level: 'warn', text: 'Agent ' + a.id + ': ' + why + ': its unfilled entries are cancelled, its proposals not answered; any position keeps its stop and target' });
    this.agentLogLine(a, 'heartbeat lost: ' + why);
    this.agentNotify(a);
  },
  /** one message from agent id; returns the reject's reason, or null */
  agentMessage(id, m, text) {
    const a = this.agents.get(id);
    if (!a) return 'No agent ' + id + '.';
    /* the hello first (contract section 2): anything earlier is refused before it is even read, is no heartbeat, and never
       reaches the pages (lead's default) */
    if (!a.helloed && !(m && typeof m === 'object' && m.type === 'agentHello')) return 'send agentHello first';
    a.lastBeat = this.now();
    /* the rate is counted first (as built): every message but beat, malformed and refused ones included */
    if (!(m && m.type === 'beat')) {
      const t = this.now(); a.msgTimes = a.msgTimes.filter(x => t - x < 1000); a.msgTimes.push(t);
      if (a.msgTimes.length > 10) return 'More than 10 messages in one second. Slow down.';
    }
    const strict = checkAgentMessage(m, text);
    if (strict) { if (m && m.type === 'plan' && typeof m.id === 'string') this.agentRefusePlan(a, m, strict); return strict; }
    switch (m.type) {
      case 'beat': return null;
      case 'agentHello': {
        if (typeof m.name !== 'string' || !m.name || m.name.length > 40 || typeof m.build !== 'string' || !m.build || m.build.length > 40) return 'agentHello needs name and build of 1 to 40 characters';
        a.name = m.name; a.build = m.build; a.connected = true; a.helloed = true;
        this.agentToAgent(a, this.agentWelcome(a)); this.agentSendState(a, true);
        this.agentSnapshot(a);
        this.agentLogLine(a, 'hello ' + m.name + ' ' + m.build);
        this.agentNotify(a);
        return null;
      }
      case 'subscribe': this.agentToAgent(a, { type: 'ready', root: m.root }); return null;   // the fake keeps no history for an agent (lead's default)
      case 'note': {
        if (!AGENT_NOTE_KINDS.includes(m.kind)) return 'kind must be look, thinking, lesson, notebook or status';
        if (typeof m.text !== 'string' || !m.text) return 'text must be 1 to 1,000 characters';
        const n = { type: 'agentNote', agent: a.id, at: this.now(), kind: m.kind, text: m.text };
        a.notes.push(n); if (a.notes.length > 200) a.notes.shift();
        this.broadcastV3(n);
        return null;
      }
      case 'skip': {
        if (typeof m.id !== 'string' || !m.id || m.id.length > 40) return 'id must be 1 to 40 characters';
        if (typeof m.reason !== 'string' || !m.reason) return 'reason must be 1 to 200 characters';
        /* a skip carries every plan key, null where a skip has none (as built) */
        const p = Object.assign({ type: 'agentPlan', agent: a.id, id: m.id, at: this.now(), action: 'skip' }, { root: null, side: null, kind: null, price: null, qty: null, stopTicks: null, targetTicks: null,
          expireSec: null, riskDollars: null, setup: m.setup === undefined ? null : m.setup, reason: m.reason, confidence: null, result: 'skipped' });
        this.agentKeepPlan(a, p); this.agentLogLine(a, m.id + ' skipped: ' + m.reason);
        return null;
      }
      case 'withdraw': {
        const p = a.proposals.get(m.id);
        if (p && p.state === 'open') { p.state = 'withdrawn'; this.broadcastV3(p); this.agentAnswer(a, p.id, 'withdrawn', 'withdrawn: ' + m.reason); }
        for (const o of this.agentWorkingEntries(a)) if (o.planId === m.id && !o.cancelPending) this.agentCancelEntry(a, o, 'withdrawn', 'withdrawn: ' + m.reason);
        this.agentLogLine(a, m.id + ' withdrawn: ' + m.reason);
        this.agentNotify(a);
        return null;
      }
      case 'flatten': {
        if (a.mode !== 'auto') return 'flatten is for auto mode only';
        if (a.killed) return 'the kill switch is on';
        this.agentFlatten(a, 'the agent asked');
        return null;
      }
      case 'plan': return this.agentPlan(a, m);
    }
    return 'Unknown message.';
  },
  /* a plan to the pages and the agent's last 50. A refused plan with the id of one that was not refused (a duplicate id)
     never replaces it: both are kept and shown, and lastPlan stays the first (lead's default) */
  /** the snapshot after every agentHello (as built, section 10): one `position` per root of welcome.instruments on its
   *  account, a flat one too, then one `order` per working order of its own on those roots, as the agent gets them, ending
   *  with {type: 'snapshot', roots} (the same roots) */
  agentSnapshot(a) {
    const served = this.agentServed(a);
    for (const r of served) { const p = this.pos(a.account, r); this.agentToAgent(a, { type: 'position', account: a.account, root: r, qty: p.qty, avgPrice: p.qty ? p.avgPrice : null }); }
    for (const o of this.orders.values()) if (isWorking(o) && this.agentOfOrder(o) === a.id && served.includes(o.root)) this.agentToAgent(a, this.agentOrderMsg(o));
    this.agentToAgent(a, { type: 'snapshot', roots: served });
  },
  /** an order as its agent gets it (section 10, as built): the v2 page's message with orderName, NinjaTrader's own name of the
   *  order (an entry `CB#<tag> ag:<id> s<n> t<n>`, its legs v2's `CB#<tag> stop|target f<n> q<n> p<price>`, the flat close
   *  `CB#<tag> ag:<id> flat`, the stop placed again `CB#<tag> ag:<id> stop p<price>`), and the agent's roles: `flat` for the
   *  flat close, `stop` for the stop placed again */
  agentOrderMsg(o) {
    const m = this.orderMsg(o);
    m.orderName = this.agentOrderName(o);
    if (o.agentRole) m.role = o.agentRole;
    return m;
  },
  agentOrderName(o) {
    if (o.tag) return o.tag;
    const p = o.parent ? this.orders.get(o.parent) : null;
    if (p && p.agentId) return 'CB#' + p.id.toLowerCase() + ' ' + o.role + ' f' + (p.filled || 0) + ' q' + o.qty + ' p' + numText(o.price);
    return null;
  },
  /** the role an exec carries to the agent: its own order's (entry, stop, target, flat), `other` for every other order */
  agentExecRole(o, a) { return this.agentOfOrder(o) === a.id ? (o.agentRole || (['entry', 'stop', 'target'].includes(o.role) ? o.role : 'other')) : 'other'; },
  agentKeepPlan(a, p) {
    /* refused plans reach the pages at most once a second per agent (as built, review B-S1): the next one shown says how many
       were held; every one is still answered to the agent and logged */
    if (/^refused/.test(p.result)) {
      const t = this.now();
      if (t - a.refusedShownAt < 1000) { a.refusedHeld++; a.heldPlan = p; return; }
      a.refusedShownAt = t;
      if (a.refusedHeld > 0) p.result += ' (and ' + a.refusedHeld + ' more refused plan' + (a.refusedHeld === 1 ? '' : 's') + ' in the second before, not shown)';
      a.refusedHeld = 0; a.heldPlan = null;
    }
    this.agentShowPlan(a, p);
  },
  /** the timer's flush (as built, reviewer B): refused plans held back are told within about a second even when no plan
   *  follows: the latest of them, with the count of the rest */
  agentFlushRefused(a, t) {
    if (!a.heldPlan || t - a.refusedShownAt < 1000) return;
    const p = a.heldPlan, others = a.refusedHeld - 1;
    a.heldPlan = null; a.refusedHeld = 0; a.refusedShownAt = t;
    if (others > 0) p.result += ' (and ' + others + ' more refused plan' + (others === 1 ? '' : 's') + ' in the second before, not shown)';
    this.agentShowPlan(a, p);
  },
  agentShowPlan(a, p) {
    const dup = /^refused/.test(p.result) && a.plans.some(x => x.id === p.id && !/^refused/.test(x.result));
    if (!dup) a.plans = a.plans.filter(x => x.id !== p.id);
    a.plans.push(p); if (a.plans.length > 50) a.plans.shift();
    if (!dup) a.lastPlan = p;
    this.broadcastV3(p);
  },
  agentPlanFields(m) {
    const f = { root: m.root, side: m.side, kind: m.kind, price: m.price };
    if (m.limitPrice !== undefined) f.limitPrice = m.limitPrice;
    Object.assign(f, { qty: m.qty, stopTicks: m.stopTicks, targetTicks: m.targetTicks, expireSec: m.expireSec, riskDollars: m.riskDollars, setup: m.setup, reason: m.reason, confidence: m.confidence });
    for (const k of AGENT_MANAGED_KEYS.concat(AGENT_PRICE_KEYS)) if (m[k] !== undefined) f[k] = m[k];   // 0.7.0: each only when the plan has it
    return f;
  },
  agentRefusePlan(a, m, why) {
    a.stats.refused++;
    if (typeof m.id === 'string' && m.id.length >= 1 && m.id.length <= 40) a.planIds.add(m.id);   // any plan id seen today is used, refused or not
    this.agentToAgent(a, { type: 'reject', id: typeof m.id === 'string' ? m.id : null, reason: why });
    this.agentKeepPlan(a, Object.assign({ type: 'agentPlan', agent: a.id, id: m.id, at: this.now(), action: 'plan' }, this.agentPlanFields(m), { result: 'refused: ' + why }));
    this.agentLogLine(a, m.id + ' refused: ' + why);
    return why;
  },
  /** the checks on a plan, in the contract's order (section 4); returns why, or null. o.placing: the id of an accepted
   *  proposal being placed (its own id and its own open proposal do not count against it) */
  agentPlanChecks(a, m, o) {
    const placing = o && o.placing;
    const str = (v, max) => typeof v === 'string' && v.length >= 1 && v.length <= max;
    // 1. strict message; id new today
    if (!str(m.id, 40)) return 'id must be 1 to 40 characters';
    if (!placing && a.planIds.has(m.id)) return 'plan id ' + m.id + ' was used today';
    if (m.side !== 'buy' && m.side !== 'sell') return 'side must be buy or sell';
    for (const k of ['price', 'qty', 'stopTicks', 'targetTicks', 'expireSec', 'riskDollars', 'confidence']) if (typeof m[k] !== 'number' || !isFinite(m[k])) return k + ' must be a number';
    if (m.kind === 'stopLimit' && typeof m.limitPrice !== 'number') return 'a stop-limit plan needs limitPrice';
    if (m.kind !== 'stopLimit' && m.limitPrice !== undefined) return 'limitPrice goes on a stop-limit plan only';
    if (!str(m.setup, 40)) return 'setup must be 1 to 40 characters';
    if (!str(m.reason, 200)) return 'reason must be 1 to 200 characters';
    if (m.confidence < 0 || m.confidence > 1) return 'confidence must be from 0 to 1';
    // 2. not killed, not stood down, the account tradable now (and an account of its own: lead's default)
    if (a.killed) return 'the kill switch is on';
    if (this.agentStoodDown(a)) return this.agentStoodDown(a);
    if (!this.config.trading) return 'trading is off in config.txt';
    if (!this.agentListed(a.account)) return a.account + ' is not listed by NinjaTrader';
    const acc = this.acct.get(a.account);
    if (!acc || !this.accounts.includes(a.account) || !this.connected(a.account) || acc.state === 'gone') return a.account + ' is not tradable now (its checkmark, Connected)';
    // 3. root and kind
    if (!a.rules.roots.includes(m.root)) return m.root + ' is not one of ' + a.id + '\'s roots (' + a.rules.roots.join(', ') + ')';
    if (!this.instruments[m.root] || this.instruments[m.root].quoteOnly) return m.root + ' is not traded by ChartBridge';
    if (m.kind !== 'limit' && m.kind !== 'stopLimit' && !(m.kind === 'stop' && a.rules.stopEntry === true)) return 'an agent\'s entry is a limit or a stop-limit (' + m.kind + ' refused)' + (m.kind === 'stop' ? ': a stop entry is not allowed by agent ' + a.id + '\'s rules (Stop entry, on the Agent tab)' : '');   // 0.7.0: a stop entry when its rules allow it
    if (m.kind === 'stopLimit' && !this.sw.orderTypes) return 'stop-limit orders are off (orderTypes = off in config.txt)';
    // 4. quantity, stop and target
    const own = Math.min(a.rules.maxQty[m.root], AGENT_CEILING[m.root] || 0), conf = this.agentCapFor(m.root), cap = Math.min(own, conf);   // the agent's, the ceiling and gate 3's config cap (0.5.3: MNQ 20, never maxQty.MNQ)
    if (!isInt(m.qty) || m.qty < 1 || m.qty > cap) return 'qty must be a whole number from 1 to ' + cap + ' (' + (conf < own ? 'maxQty.' + m.root + ' in config.txt' : this.agentCapWords(a, m.root, own)) + ')';   // 0.5.3 review: the cap that applied
    if (!isInt(m.stopTicks) || m.stopTicks < 1 || !isInt(m.targetTicks) || m.targetTicks < 1) return 'stopTicks and targetTicks must be whole numbers of 1 or more';
    if (this.config.maxBracketTicks > 0 && (m.stopTicks > this.config.maxBracketTicks || m.targetTicks > this.config.maxBracketTicks)) return 'stopTicks and targetTicks must be at most ' + this.config.maxBracketTicks + ' (maxBracketTicks in config.txt)';
    { const mx = agentManagedProblem(m, this.config.maxBracketTicks, this.sw.strategies !== false); if (mx) return mx; }   // 0.7.0
    // 5. risk
    const ins = this.instruments[m.root], risk = m.stopTicks * ins.tick * ins.pointValue * m.qty;
    if (Math.abs(m.riskDollars - risk) > 0.01 + 1e-9) return 'riskDollars ' + m.riskDollars + ' is not stopTicks x tick x point value x qty (' + risk.toFixed(2) + ')';
    // 6. expiry
    if (!isInt(m.expireSec) || m.expireSec < 60 || m.expireSec > a.rules.maxExpireSec) return 'expireSec must be from 60 to ' + a.rules.maxExpireSec;
    // 7. the entry window
    if (this.agentOutside(a, this.now())) return agentMarketClosed(this.now()) ? 'the market is closed now (the 17:00 to 18:00 break, the weekend, a CME holiday or a holiday halt): no entry for agent ' + a.id
      : 'outside agent ' + a.id + '\'s entry window (' + a.rules.entryFrom + ' to ' + a.rules.entryUntil + ' New York time)';   // ChartBridge's words (WindowRefusal)
    // 8. one at a time
    if (a.trade) return a.id + ' has a position: one at a time';
    if (this.agentWorkingEntries(a).length) return a.id + ' has a working entry: one at a time';
    if (this.agentOpenProposals(a).some(p => p.id !== placing)) return a.id + ' has an open proposal: one at a time';
    // 9. trades and losing trades
    if (a.rules.maxTrades && a.trades >= a.rules.maxTrades) return a.id + ' has made ' + a.rules.maxTrades + ' trades today (its rules)';
    if (a.rules.maxLosses && a.losses >= a.rules.maxLosses) return a.losses + ' losing trades today (its rules)';
    // 10. the owner lock
    const owner = this.ownerOf(a.account, m.root);
    if (owner && owner !== 'agent:' + a.id) return a.account + ' ' + m.root + ' belongs to ' + (owner.startsWith('agent:') ? 'agent ' + owner.slice(6) : owner === 'page' ? 'your own trading' : 'the ' + owner) + ' until it is flat';
    // 11. price
    const last = this.last[m.root], tick = ins.tick;
    if (!onTickGrid(m.price, tick) || (m.kind === 'stopLimit' && !onTickGrid(m.limitPrice, tick))) return 'the price is not on the ' + m.root + ' tick grid (' + tick + ')';
    if (!(last > 0) || !(this.now() - (this.lastAt[m.root] || -Infinity) <= 300000)) return 'the last trade on ' + m.root + ' is over 300 s old';
    const buy = m.side === 'buy';
    if (m.kind === 'limit') { if (buy ? m.price > last : m.price < last) return 'a ' + m.side + ' limit must be at or ' + (buy ? 'below' : 'above') + ' the last trade (' + fmt(last) + ')'; }
    else if (m.kind === 'stop') { if (buy ? !(m.price > last) : !(m.price < last)) return 'a ' + (buy ? 'buy' : 'sell') + ' stop must be ' + (buy ? 'above' : 'below') + ' the last price ' + fmt(last); }   // 0.7.0: ChartBridge's gate 5 words
    else {
      if (buy ? !(m.price > last) : !(m.price < last)) return 'a ' + m.side + ' stop-limit\'s price must be ' + (buy ? 'above' : 'below') + ' the last trade (' + fmt(last) + ')';
      const off = Math.round((m.limitPrice - m.price) / tick) * (buy ? 1 : -1);
      if (off < 0 || off > 20) return 'a ' + m.side + ' stop-limit\'s limitPrice must be from its price to 20 ticks ' + (buy ? 'above' : 'below') + ' it';
    }
    return null;
  },
  agentPlan(a, m) {
    a.stats.plans++;
    const why = this.agentPlanChecks(a, m);
    if (why) return this.agentRefusePlan(a, m, why);
    a.planIds.add(m.id);
    const at = this.now(), fields = this.agentPlanFields(m);
    const out = Object.assign({ type: 'agentPlan', agent: a.id, id: m.id, at, action: 'plan' }, fields, { result: a.mode === 'shadow' ? 'shadow' : a.mode === 'copilot' ? 'proposed' : 'placed' });
    if (a.mode === 'shadow') { this.agentKeepPlan(a, out); this.agentLogLine(a, m.id + ' shadow'); this.agentNotify(a); return null; }
    if (a.mode === 'copilot') {
      a.stats.proposals++;
      const p = Object.assign({ type: 'agentProposal', agent: a.id, id: m.id, at, account: a.account, sim: this.agentSim(a) }, fields, { expiresAt: at + m.expireSec * 1000, state: 'open', seenAt: null, answeredAt: null });
      a.proposals.set(m.id, p);
      this.agentKeepPlan(a, out);
      this.broadcastV3(p);
      this.agentAnswer(a, m.id, 'proposed', 'proposed to the page');
      this.agentLogLine(a, m.id + ' proposed');
      this.agentNotify(a);
      return null;
    }
    this.agentKeepPlan(a, out);
    const po = this.agentPlace(a, Object.assign({ id: m.id }, fields), at + m.expireSec * 1000);
    this.agentAnswer(a, m.id, 'placed', 'placed on ' + a.account + ' as order ' + po.id + '; it works until ' + new Date(po.expiresAt).toISOString());
    this.agentNotify(a);
    return null;
  },
  /** ChartBridge places the entry from the plan's own numbers: limit or stop-limit, Day, its stop and target from each fill */
  agentPlace(a, p, expiresAt) {
    const o = this.newOrder({ cid: null, account: a.account, root: p.root, side: p.side, kind: p.kind, qty: p.qty, price: p.price, role: 'entry', agentId: a.id, planId: p.id, expiresAt });
    if (p.kind === 'stopLimit') { o.limitPrice = p.limitPrice; o.limitOffset = Math.round(Math.abs(p.limitPrice - p.price) / this.instruments[p.root].tick); }
    o.planned = { stopTicks: p.stopTicks, targetTicks: p.targetTicks };
    o.tag = 'CB#' + o.id.toLowerCase() + ' ag:' + a.id + ' s' + p.stopTicks + ' t' + p.targetTicks + (p.firstTicks || p.beTicks || p.stopPrice !== undefined ? ' mx' : '');   // 0.7.0: " mx", managed exits
    a.stats.placed++;
    this.agentLogLine(a, p.id + ' placed: ' + o.tag);
    this.emitOrder(o); this.matchOne(o, this.last[o.root], true);
    return o;
  },
  agentCancelEntries(a, answer, why) {
    for (const o of this.agentWorkingEntries(a)) if (!o.cancelPending) this.agentCancelEntry(a, o, answer, why);
  },
  agentCancelEntry(a, o, answer, why) { this.agentAnswer(a, o.planId, answer, 'entry cancelled: ' + why); this.agentTryCancel(a, o, why); },
  /* a cancel NinjaTrader does not confirm (the fake: /test/agent-stuck-cancel) is sent again every 3 s while the order is
     working (as built, agent-channel 4d4a81f): a status warning at the second try; at the tenth (about 30 s) an error, and
     one try every 30 s from then; nothing is sent while the account is not connected (the tries go on when it is); after
     30 minutes the tries stop with a final error */
  agentTryCancel(a, o, why) {
    const t = this.now(), c = o.cancelPending || (o.cancelPending = { why, tries: 0, first: t, last: 0, gaveUp: false });
    c.tries++; c.last = t;
    const name = (o.tag || o.name) + ' on ' + o.account;
    if (c.tries === 2) this.broadcast({ type: 'status', level: 'warn', text: 'Agent ' + a.id + ': the cancel of its entry ' + name + ' was not confirmed in 3 s (' + c.why + '); ChartBridge sends it again every 3 s until it is done; check NinjaTrader' });
    if (c.tries === AGENT_TIMING.cancelSlowAfter) this.broadcast({ type: 'status', level: 'error', text: 'Agent ' + a.id + ': the cancel of its entry ' + name + ' is still not confirmed after ' + c.tries + ' tries (' + c.why + '); ChartBridge tries again every 30 s; cancel it in NinjaTrader now' });
    if (a.stuckCancels > 0) { a.stuckCancels--; return; }
    this.cancelOne(o); o.cancelPending = null;
  },
  /** every pass: a cancel whose order still works goes again (every 3 s, every 30 s from the tenth try), never while the account
   *  is not connected; after 30 minutes no more tries, with a final error */
  agentResendCancel(a, o, t) {
    const c = o.cancelPending;
    if (c.gaveUp) return;
    if (t - c.first >= AGENT_TIMING.cancelGiveUpMs) {
      c.gaveUp = true;
      this.broadcast({ type: 'status', level: 'error', text: 'Agent ' + a.id + ': the cancel of its entry ' + (o.tag || o.name) + ' on ' + o.account + ' was never confirmed in 30 minutes (' + c.tries + ' tries); ChartBridge stops trying: cancel it in NinjaTrader now' });
      return;
    }
    if (!this.connected(o.account)) return;
    if (t - c.last >= (c.tries >= AGENT_TIMING.cancelSlowAfter ? AGENT_TIMING.cancelSlowMs : AGENT_TIMING.cancelEveryMs)) this.agentTryCancel(a, o, c.why);
  },
  agentExpireProposals(a, state, why) {
    for (const p of this.agentOpenProposals(a)) { p.state = state; this.broadcastV3(p); this.agentAnswer(a, p.id, state, why); this.agentLogLine(a, p.id + ' ' + state + ': ' + why); }
  },
  /* ---------------- the agent's trade: its own ledger (as built: what its own fills hold; a close never crosses zero) */
  /** fills: an agent's trade opens with the first fill of its entry and holds what its entry's fills add; a fill the other way
   *  (its leg, its flat close, Anthony's Flatten, a close in NinjaTrader) takes off at most what the trade holds, booked at that
   *  fill's price against the trade's average; at zero the trade is closed. A fill bigger than the trade closes it, and the rest
   *  is not the agent's: the lost-trade error (as built, reviews A3 and D5). While the agent owns a pair, every fill there
   *  reaches it, its own or not (role `other`; cbId null for an order ChartBridge did not place). */
  agentBeforeFill(o) {
    if (!this.agents || !this.agents.size) return;
    o.agentOwnedBefore = [...this.agents.values()].filter(a => this.ownerOf(o.account, o.root) === 'agent:' + a.id).map(a => a.id);   // ownership read before the fill is booked
  },
  agentAfterFill(o, qty, price) {
    if (!this.agents || !this.agents.size) return;
    const mine = this.agentOfOrder(o), a0 = mine ? this.agents.get(mine) : null, signed = o.side === 'buy' ? qty : -qty, pv = this.instruments[o.root].pointValue;
    if (a0 && o.role === 'entry' && (!a0.trade || a0.trade.root === o.root)) {
      if (!a0.trade) { a0.trade = { root: o.root, qty: 0, avg: 0, pnl: 0, tag: o.id.toLowerCase() }; a0.trades++; }
      const tr = a0.trade, n = Math.abs(tr.qty);
      tr.avg = (tr.avg * n + price * qty) / (n + qty); tr.qty += signed;
    }
    for (const a of this.agents.values()) {
      const tr = a.trade;
      let crossed = 0;
      if (tr && a.account === o.account && tr.root === o.root && !(a === a0 && o.role === 'entry') && tr.qty && Math.sign(signed) !== Math.sign(tr.qty)) {
        const part = Math.min(qty, Math.abs(tr.qty));
        tr.pnl += (price - tr.avg) * part * Math.sign(tr.qty) * pv;
        tr.qty += Math.sign(signed) * part;
        crossed = qty - part;
        const j = a.flatJob; if (j && o === j.close) j.closedQty += part;
      }
      if (a.conn && (a === a0 || (o.agentOwnedBefore || []).includes(a.id))) {
        this.send(a.conn, { type: 'exec', account: o.account, name: o.name, root: o.root, side: o.side, qty, p: price, t: +this.barTime().toFixed(3), u: this.now(), id: 'X' + this.execSeq, order: this.ntOrderId(o),
          cbId: o.elsewhere ? null : o.id, role: this.agentExecRole(o, a), planId: o.planId || (tr && tr.planId) || null, commission: null });   // 0.7.0: the plan of the trade it went to; no commission here (null: not known)
      }
      if (a.conn && a.account === o.account && a.rules.roots.includes(o.root)) { const p = this.pos(o.account, o.root); this.send(a.conn, { type: 'position', account: o.account, root: o.root, qty: p.qty, avgPrice: p.qty ? p.avgPrice : null }); }
      if (tr && tr.qty === 0) {
        a.trade = null; a.pnl += tr.pnl;
        if (tr.pnl < 0) { a.losses++; if (a.rules.maxLosses && a.losses >= a.rules.maxLosses) a.standDown = a.losses + ' losing trades today: no new entries until 18:00 ET'; }
        this.agentLogLine(a, 'trade closed: ' + tr.pnl.toFixed(2));
      }
      if (crossed > 0) this.agentTradeLost(a, o.root);
      if (a === a0 || a.account === o.account) this.agentNotify(a);
    }
  },
  /** the lost-trade error (as built, review A3): every 60 s until that pair is flat; `say` for the no-trade-record words (D1);
   *  orphan (0.6.4): that error, which clears once a trade record follows there (the pair stays the agent's: its stop protects it) */
  agentTradeLost(a, root, say, orphan) {
    const text = say || 'agent ' + a.id + ' had an open trade on ' + a.account + ' ' + root + ' and its legs are gone; ChartBridge no longer treats the position as the agent\'s: flatten or protect it by hand';
    a.lost.set(root, { at: this.now(), text, orphan: !!orphan });
    if (!orphan && a.flatJob && a.flatJob.root === root) a.flatJob.unstuck = true;   // no longer the agent's pair
    this.agentLogLine(a, text);
    this.broadcast({ type: 'status', level: 'error', text });
  },
  agentRepeatLost(a, t) {
    for (const [root, x] of [...a.lost]) {
      const flat = !this.pos(a.account, root).qty, recorded = x.orphan && a.trade && a.trade.root === root;
      if (flat || recorded) {
        a.lost.delete(root);
        if (x.orphan) {   // 0.6.4: said once, as info
          const text = 'agent ' + a.id + ': the no-trade-record error on ' + a.account + ' ' + root + ' is cleared: ' + (recorded ? 'ChartBridge follows its trade ' + a.trade.tag + ' there now' : 'the pair is flat');
          this.agentLogLine(a, text);
          this.broadcast({ type: 'status', level: 'info', text });
        }
        continue;
      }
      if (t - x.at >= AGENT_TIMING.lostTradeEveryMs) { x.at = t; this.broadcast({ type: 'status', level: 'error', text: x.text }); }
    }
  },
  /** 0.6.4 (ChartBridge's WarnHeldByStopOnly): a position on one of its roots with no trade record whose only working orders are
   *  the agent's own stop and target: the error once that has held on every pass for orphanConfirmMs (a fresh fill looks the
   *  same until its execution opens the record), naming what the account holds, "ChartBridge restarted" only for a position
   *  that was there at the start (simulateRestart), else "opened while ChartBridge was running" */
  agentWarnOrphan(a, t) {
    const since = a.orphanSince || (a.orphanSince = new Map());
    for (const root of a.rules.roots) {
      const q = this.pos(a.account, root).qty;
      if (!q && a.heldAtStart) a.heldAtStart.delete(root);
      const working = [...this.orders.values()].filter(o => isWorking(o) && o.account === a.account && o.root === root);
      const legsOnly = working.length > 0 && working.every(o => this.agentOfOrder(o) === a.id && (o.role === 'stop' || o.role === 'target'));
      if ((a.trade && a.trade.root === root) || a.lost.has(root) || !q || !legsOnly) { since.delete(root); continue; }
      if (!since.has(root)) { since.set(root, t); continue; }
      if (t - since.get(root) < AGENT_TIMING.orphanConfirmMs) continue;
      since.delete(root);
      const why = a.heldAtStart && a.heldAtStart.has(root) ? 'ChartBridge restarted' : 'opened while ChartBridge was running';
      this.agentTradeLost(a, root, 'agent ' + a.id + ' holds ' + q + ' on ' + a.account + ' ' + root + ' with no trade record (' + why + '); only its own stop protects it: ChartBridge keeps that stop and closes the position at its flat time; check NinjaTrader', true);
      this.agentNotify(a);
    }
  },
  /** /test/agent-lose-trade: the trade record gone while the account holds the position. restart: the executions read again
   *  after a restart did not give it back (the position counts as held at the start), and its own stop still protects it: the
   *  every-second check raises "holds <n> ... with no trade record (ChartBridge restarted)" after 5 s. Without restart: the
   *  legs-gone error at once, as before */
  agentLoseTrade(a, restart) {
    const root = a.trade ? a.trade.root : a.rules.roots.find(r => this.pos(a.account, r).qty) || a.rules.roots[0], q = this.pos(a.account, root).qty;
    a.trade = null;
    if (!q) return null;
    if (restart) (a.heldAtStart || (a.heldAtStart = new Set())).add(root);
    else this.agentTradeLost(a, root, null);
    this.agentNotify(a);
    return root;
  },
  /** the 18:00 ET roll: trades, losing trades, P&L today, a loss stand-down and the plan ids start over (contract section 5;
   *  a trade still open goes on into the new day) */
  agentNewDay(a, t) {
    const day = tradingDay(t);                     // a.day: the trading day the agent's counts belong to, from its start
    if (a.day === day) return;
    a.day = day; a.trades = 0; a.losses = 0; a.pnl = 0; a.standDown = null; a.planIds.clear();
    for (const [id, p] of a.proposals) if (p.state !== 'open') a.proposals.delete(id);   // the roll drops ended proposals
    this.agentLogLine(a, 'a new trading day: ' + day);
    this.agentNotify(a);
  },
  /** every second: the heartbeat, expiry, the entry window, the flat time, the held refused plans, the lost trades and the
   *  caps of welcome (ChartBridge's own timers, the agent gone or not) */
  agentsEverySecond() {
    if (!this.agents || !this.agents.size) return;
    const t = this.now();
    for (const a of this.agents.values()) {
      this.agentNewDay(a, t);
      /* 5 s of silence, or a socket that never says hello in 5 s: closed (contract section 2) */
      if (a.conn && !a.simulated && (a.helloed ? t - a.lastBeat > 5000 : t - (a.connAt || 0) > 5000)) {
        const c = a.conn;
        if (a.helloed) this.agentDrop(a.id, 'no heartbeat for 5 s'); else { a.conn = null; a.helloed = false; this.agentLogLine(a, 'closed: no agentHello within 5 s'); }
        if (c && typeof this.closeAgentConn === 'function') this.closeAgentConn(c);
      }
      for (const p of this.agentOpenProposals(a)) if (p.expiresAt <= t) { p.state = 'expired'; this.broadcastV3(p); this.agentAnswer(a, p.id, 'expired', 'the plan\'s entry time ran out'); this.agentLogLine(a, p.id + ' expired'); this.agentNotify(a); }
      for (const o of this.agentWorkingEntries(a)) {
        if (o.cancelPending) { this.agentResendCancel(a, o, t); continue; }
        if (o.expiresAt <= t) { this.agentCancelEntry(a, o, 'expired', 'the entry\'s time ran out'); this.agentNotify(a); }
      }
      /* the backstop (as built, review A-S2): no agent entry works while the agent is killed, in shadow, stood down or outside
         its window, however it came to be working; outside the window an open proposal expires */
      const outside = this.agentOutside(a, t), stop = a.killed ? 'the kill switch' : a.mode === 'shadow' ? 'shadow' : this.agentStoodDown(a) ? 'stood down' : outside ? 'outside its window' : '';
      if (stop) for (const o of this.agentWorkingEntries(a)) if (!o.cancelPending) { this.agentCancelEntry(a, o, 'expired', stop); this.agentNotify(a); }
      if (outside && this.agentOpenProposals(a).length) { this.agentExpireProposals(a, 'expired', 'outside its window'); this.agentNotify(a); }
      this.agentFlushRefused(a, t);
      this.agentWarnOrphan(a, t);
      this.agentRepeatLost(a, t);
      if (a.conn && a.helloed && JSON.stringify(this.agentEnforcedRules(a)) !== a.welcomeRules) this.agentToAgent(a, this.agentWelcome(a));   // a cap enforced changed
      this.agentSendState(a);
      this.agentFlatJob(a, t);
    }
  },

  /* ---------------- the flatten (as built, agent-channel 4d4a81f): the flat hours from flatAt to the next entryFrom, and the
     agent's own `flatten` in auto. A job per agent on its trade's root (or a root with its orders working). On each pass:
     nothing goes to an account NinjaTrader does not list (NOT FLAT? every 10 s from 10 s after the start, the job resumes when
     the account is back); the pair is asked again (back from missing, or a position not what the job started with): no longer
     the agent's, the job ends with a warning and nothing is closed; while the market is shut nothing is sent, its stop and
     target stay (or, its legs already cancelled, its stop goes back at its own price) and NOT FLAT every 60 s; before its legs
     are cancelled the market must have traded on that root in the last 5 s (NOT FLAT "market not trading" every 10 s); a close
     never exceeds what the agent's trade holds, and when its part is closed and the account holds more, the job ends with a
     warning; not flat 10 s after the start, NOT FLAT every 10 s. */
  agentMarketShut(t) { return this.marketShutForce !== null ? this.marketShutForce : this.agentAnyTime ? false : marketShut(t) || agentMarketClosed(t); },   // 0.5.2 review: the calendar's halts too (ChartBridgeCme.Closed)
  agentTradingNow(root, t) { return t - (this.lastAt[root] || -Infinity) <= AGENT_TIMING.tradingFreshMs; },
  agentOwnsPair(a, root) { return this.ownerOf(a.account, root) === 'agent:' + a.id; },
  /** why an account takes no exit (ChartBridgeAccounts.ExitAllowed's words), or null */
  exitWhy(name) {
    const x = this.acct.get(name);
    if (!name || name === 'Backtest' || /^Playback/i.test(name)) return 'account ' + (name || '(none)') + ' may not trade from the chart (never Backtest or Playback)';
    if (x && x.state === 'archived') return 'account ' + name + ' is archived';
    if (!this.watched(name)) return 'account ' + name + ' is not watched (accounts in config.txt)';
    if (!this.connected(name)) return 'account ' + name + ' is not connected (' + (x && x.connection === 'disabled' ? 'Disabled' : 'Disconnected') + ')';
    return null;
  },
  /** a pair its flatten owns stays the agent's until flat (as built: cancelling its own legs or closing its part never hands it
   *  away); a lost trade or a dropped job ends that */
  agentSticky(a, root) { const j = a.flatJob; return !!(j && j.owned && !j.unstuck && j.root === root && this.pos(a.account, root).qty); },
  agentOrdersOn(a, root) { return [...this.orders.values()].filter(o => isWorking(o) && this.agentOfOrder(o) === a.id && o.account === a.account && o.root === root); },
  agentFlatError(a, j, t, text) { j.lastErr = t; this.broadcast({ type: 'status', level: 'error', text }); },
  agentStartJob(a, why, byRules) {
    const root = a.trade ? a.trade.root : (this.agentRootsOf(a).find(r => this.pos(a.account, r).qty && this.agentOwnsPair(a, r)) || this.agentRootsOf(a).find(r => this.agentOrdersOn(a, r).length));
    if (!root) return null;
    const p = this.pos(a.account, root).qty, stops = this.agentOrdersOn(a, root).filter(o => o.role === 'stop' && o.parent && o.price > 0);
    const near = stops.length ? stops.reduce((x, y) => (p > 0 ? (y.price > x.price ? y : x) : (y.price < x.price ? y : x))) : null;   // the stop nearest the market
    const j = a.flatJob = { root, why, start: this.now(), lastErr: -1e18, owned: this.agentOwnsPair(a, root), startQty: p, legQty: stops.reduce((n, o) => n + o.qty - o.filled, 0),
      stopPx: near ? near.price : 0, wasMissing: !this.agentListed(a.account), cancelsSent: false, gateAgain: false, close: null, closeCounted: false, closeHandled: false,
      closedQty: 0, reStop: null, reStopTried: false, reStopSay: null, holdUntil: 0, lastCancel: -1e18, lastClose: -1e18 };
    const text = byRules ? why : 'Agent ' + a.id + ': ' + why + ': ' + root + ' on ' + a.account;
    this.agentLogLine(a, text);
    this.broadcast({ type: 'status', level: 'info', text });
    this.agentNotify(a);
    return j;
  },
  agentEndJob(a, j, t) { a.flatJob = null; a.stats.flattenedAt = t; this.agentLogLine(a, 'flat on ' + j.root + ' ' + a.account + ' (' + j.why + ')'); this.agentNotify(a); },
  agentDropJob(a, j, say) {
    a.flatJob = null;
    const text = say || a.account + ' ' + j.root + ' is no longer agent ' + a.id + '\'s: ChartBridge did not close it';
    this.agentLogLine(a, text + ' (its flatten: ' + j.why + ')');
    this.broadcast({ type: 'status', level: 'warn', text });
    this.agentNotify(a);
  },
  /** the agent's own `flatten` (auto): a job like the flat time's, stepped at once */
  agentFlatten(a, why) {
    if (!a.flatJob && !this.agentStartJob(a, why, false)) return false;
    this.agentFlatStep(a, this.now());
    return true;
  },
  /** the stop placed again (as built, review A C1, D1): a stop market at the agent's own stop price for what it holds (never
   *  more than its trade), unless its close still works or that price is through the last trade; says what it did */
  agentReStop(a, j, p) {
    if (j.close && isWorking(j.close)) return 'its market close still works, so its stop is not placed again beside it; act in NinjaTrader now';
    if (!j.owned || !p) return 'its stop and target were already cancelled; act in NinjaTrader now';
    if (!(j.stopPx > 0)) return 'its stop and target were already cancelled and ChartBridge knows no stop price for it; act in NinjaTrader now';
    const last = this.last[j.root], dir = Math.sign(p);
    if (last > 0 && (dir > 0 ? j.stopPx >= last : j.stopPx <= last)) return 'its stop and target were already cancelled and its stop price ' + numText(j.stopPx) + ' is through the last trade ' + numText(last) + ', so it was not placed again; act in NinjaTrader now';
    const qty = Math.min(Math.abs(p), this.agentCloseCap(a, j));
    if (qty <= 0) return 'its stop and target were already cancelled; act in NinjaTrader now';
    const x = this.newOrder({ cid: null, account: a.account, root: j.root, side: dir > 0 ? 'sell' : 'buy', kind: 'stop', qty, price: j.stopPx, role: 'stop', agentId: a.id, agentRole: 'stop' });
    x.tag = 'CB#' + x.id.toLowerCase() + ' ag:' + a.id + ' stop p' + numText(j.stopPx);
    this.emitOrder(x);
    j.reStop = x; j.gateAgain = true;
    this.agentLogLine(a, 'flatten: its legs were cancelled and its close cannot go now: stop ' + x.side + ' ' + qty + ' ' + j.root + ' at ' + numText(j.stopPx) + ' placed again');
    return 'its stop and target had been cancelled: ChartBridge placed its stop again at ' + numText(j.stopPx) + ' for ' + qty;
  },
  /** never more than the agent's own trade holds; with no trade followed, what its stop legs covered at the start, less each close */
  agentCloseCap(a, j) { return a.trade && a.trade.root === j.root && a.trade.qty ? Math.abs(a.trade.qty) : Math.max(0, j.legQty - j.closedQty); },
  agentFlatJob(a, t) {
    if (!a.flatJob) {
      if (!this.agentFlatHours(a, t)) return;
      const busy = !!this.agentPosition(a) || [...this.orders.values()].some(o => isWorking(o) && this.agentOfOrder(o) === a.id);
      if (!busy) return;
      const atFlat = sessionMinute(nyMinutes(t)) >= sessionMinute(hhmm(a.rules.flatAt)), closed = agentMarketClosed(t);   // 0.5.2: from flatAt to the session's end
      if (!this.agentStartJob(a, atFlat ? a.id + ' flattened at ' + a.rules.flatAt + ' by its rules'
        : a.id + ' held a position outside its trading hours (' + a.rules.flatAt + ' to ' + a.rules.entryFrom + (closed ? ', or the market closed' : '') + '): flattened by its rules', true)) return;
      a.flatJob.why = atFlat ? 'flat time' : 'outside its trading hours';
    }
    this.agentFlatStep(a, t);
  },
  agentFlatStep(a, t) {
    const j = a.flatJob; if (!j) return;
    const since = Math.round((t - j.start) / 1000) + ' s after its flatten (' + j.why + ')', shut = this.agentMarketShut(t);
    const errDue = every => t - j.start >= AGENT_TIMING.flatErrorEveryMs && t - j.lastErr >= every;
    if (!this.agentListed(a.account)) {               // nothing goes to an account NinjaTrader does not list: the job waits
      j.wasMissing = true;
      if (errDue(shut ? AGENT_TIMING.shutErrorEveryMs : AGENT_TIMING.flatErrorEveryMs)) this.agentFlatError(a, j, t, 'Agent ' + a.id + ': NOT FLAT? its flatten (' + j.why + ') waits: ' + a.account + ' (account not listed by NinjaTrader); it goes on when the account is back; check NinjaTrader now');
      return;
    }
    let p = this.pos(a.account, j.root).qty;
    /* asked again (review A1): back from missing, or the position not what the job started with */
    if (j.owned && p && (j.wasMissing || p !== j.startQty)) {
      j.wasMissing = false;
      const flipped = j.startQty && Math.sign(p) !== Math.sign(j.startQty);
      if (flipped || !this.agentOwnsPair(a, j.root)) return this.agentDropJob(a, j);
    }
    j.wasMissing = false;
    if (j.close && !j.closeCounted && !isWorking(j.close)) j.closeCounted = true;
    if (shut) {                                       // review A2: no order at all while the market is shut
      if (!p || !j.owned) { if (this.agentOrdersOn(a, j.root).some(o => o !== j.close)) return; return this.agentEndJob(a, j, t); }
      let say = 'its stop and target stay';
      if (j.cancelsSent) {
        const stopWorks = this.agentOrdersOn(a, j.root).some(o => o.role === 'stop'), closeStill = j.close && isWorking(j.close);
        if (closeStill && !stopWorks) say = 'its stop and target were cancelled and its market close still works (it may fill at the open), so its stop is not placed again beside it; act in NinjaTrader now';
        else if (stopWorks) say = j.reStop && isWorking(j.reStop) ? 'ChartBridge placed its stop again at ' + numText(j.stopPx) : 'its stop stays';
        else if (!j.reStopTried) { j.reStopTried = true; j.reStopSay = this.agentReStop(a, j, p); say = j.reStopSay; }
        else say = j.reStopSay || 'its stop and target were already cancelled; act in NinjaTrader now';
      }
      if (errDue(AGENT_TIMING.shutErrorEveryMs)) this.agentFlatError(a, j, t, 'Agent ' + a.id + ': NOT FLAT ' + since + ': ' + j.root + ' on ' + a.account + ' still shows ' + p +
        '; the market is shut, so ChartBridge sends no close until it opens; ' + say + (/act in NinjaTrader/.test(say) ? '' : '; act in NinjaTrader if you need to'));
      return;
    }
    j.reStopTried = false;
    /* review D3: a close that ended unfilled in open hours: its stop back at once, the next try in 30 s */
    if (j.owned && j.close && !j.closeHandled && !isWorking(j.close)) {
      j.closeHandled = true;
      if (j.close.filled < j.close.qty && p) {
        const say = this.agentReStop(a, j, p);
        j.holdUntil = t + AGENT_TIMING.closeRetryHoldMs;
        this.agentFlatError(a, j, t, 'Agent ' + a.id + ': NOT FLAT: its market close on ' + j.root + ' ' + a.account + ' ended unfilled (' + j.close.state + '); ' + say + '; ChartBridge tries again in 30 s');
      }
    }
    if (t < j.holdUntil) return;
    /* review A C1, E2: before its legs (or its stop placed again) are cancelled, the market must be trading in fact */
    if (j.owned && p && (!j.cancelsSent || j.gateAgain) && !this.agentTradingNow(j.root, t)) {
      if (errDue(AGENT_TIMING.flatErrorEveryMs)) this.agentFlatError(a, j, t, 'Agent ' + a.id + ': NOT FLAT ' + since + ': ' + j.root + ' on ' + a.account + ' still shows ' + p + '; market not trading: ' +
        (j.gateAgain ? 'its stop placed again at ' + numText(j.stopPx) + ' stays; ChartBridge tries again when it trades' : 'the stop and target stay; ChartBridge tries again when it trades'));
      return;
    }
    const up = this.exitAllowed(a.account);
    /* not its pair: only its own orders, and never its stop placed again while the account holds a position there (review D1) */
    const others = this.agentOrdersOn(a, j.root).filter(o => o !== j.close && (j.owned || !(o === j.reStop && p)));
    if (up && others.length && t - j.lastCancel >= AGENT_TIMING.flatRetryMs) {
      j.lastCancel = t; j.cancelsSent = true; j.gateAgain = false;
      for (const o of others) { this.cancelOne(o); o.cancelPending = null; }   // the fake: NinjaTrader confirms at once
    }
    if (j.close && j.close.hold && !a.holdClose) { j.close.hold = false; this.matchOne(j.close, this.last[j.root], true); }   // a close held (tests) goes now
    p = this.pos(a.account, j.root).qty;
    const closeWorks = j.close && isWorking(j.close), left = this.agentOrdersOn(a, j.root).filter(o => o !== j.close && (j.owned || !(o === j.reStop && p)));
    if (up && !left.length && !closeWorks) {
      if (!p || !j.owned) return this.agentEndJob(a, j, t);
      if (t - j.lastClose >= AGENT_TIMING.flatRetryMs) {
        if (!this.agentOwnsPair(a, j.root)) return this.agentDropJob(a, j);   // asked again before every close (review A1)
        const cap = this.agentCloseCap(a, j);
        if (cap <= 0 && j.closedQty > 0) return this.agentDropJob(a, j, a.account + ' ' + j.root + ': agent ' + a.id + '\'s ' + j.closedQty + ' closed; the rest (' + p + ') is not agent ' + a.id + '\'s: ChartBridge did not close it');
        const qty = Math.min(Math.abs(p), cap);
        if (qty > 0) {
          j.lastClose = t; j.closeCounted = false; j.closeHandled = false;
          const x = j.close = this.newOrder({ cid: null, account: a.account, root: j.root, side: p > 0 ? 'sell' : 'buy', kind: 'market', qty, price: null, role: 'other', agentId: a.id, agentRole: 'flat' });
          x.tag = 'CB#' + x.id.toLowerCase() + ' ag:' + a.id + ' flat';
          this.emitOrder(x);
          if (a.rejectClose) { x.state = 'rejected'; this.emitOrder(x); }   // tests: a close NinjaTrader rejects
          else if (a.holdClose) x.hold = true;                              // tests: it stays working, as NinjaTrader may leave it
          else this.matchOne(x, this.last[j.root], true);
        }
      }
    }
    p = this.pos(a.account, j.root).qty;
    if ((!p || !j.owned) && !this.agentOrdersOn(a, j.root).some(o => o !== j.close)) return this.agentEndJob(a, j, t);
    /* as built: both position readings (p2: with fills NinjaTrader shows ahead of the position; the fake's tests set
       a.fillsAhead) and why the account takes no exit (ChartBridgeAccounts.ExitAllowed) */
    const p2 = p + (a.fillsAhead || 0);
    if (p && j.owned && errDue(AGENT_TIMING.flatErrorEveryMs)) this.agentFlatError(a, j, t, 'Agent ' + a.id + ': NOT FLAT ' + since + ': ' + j.root + ' on ' + a.account + ' still shows ' + p +
      (p2 !== p ? ' (or ' + p2 + ' with fills not yet in the position)' : '') + (up ? '' : '; the account is not connected (' + this.exitWhy(a.account) + ')') + '; act in NinjaTrader now');
  },
});

/* ---------------- tape timing counters, as ChartBridge 0.4.0 built them (PROTOCOL.md "/diag additions", `tape`): per root
   this session's 15-minute slots (from 18:00 ET) and the last session's; medians and p95 read from fixed log buckets (each
   about 41 percent wider than the last; the value is the bucket's upper edge), `max` exact; shares of the prints. */
const SLOTS = 96, NB = 40;
/** bucket 0 holds values below `unit` (and 0, negatives); bucket k holds [unit * 2^((k-1)/2), unit * 2^(k/2)) */
export function bucketOf(v, unit = 1, count = NB) {
  if (!(v >= unit)) return 0;
  const k = 1 + Math.floor(2 * Math.log2(v / unit));
  return k < count - 1 ? k : count - 1;
}
/** the upper edge of the bucket holding quantile q, or null when empty */
export function quantile(counts, q, unit = 1) {
  const n = counts.reduce((a, b) => a + b, 0); if (!n) return null;
  let want = Math.ceil(q * n), k = 0;
  for (; k < counts.length; k++) { want -= counts[k]; if (want <= 0) break; }
  return +(unit * Math.pow(2, k / 2)).toFixed(3);
}
const p2 = n => String(n).padStart(2, '0');
const etText = (et, withDay) => { const d = new Date(et * 1000); return (withDay ? d.getUTCFullYear() + '-' + p2(d.getUTCMonth() + 1) + '-' + p2(d.getUTCDate()) + ' ' : '') + p2(d.getUTCHours()) + ':' + p2(d.getUTCMinutes()); };
/** the session start (18:00 ET, bar-time seconds) of a trade at bar time t */
export const sessionStart = t => { const day = Math.floor(t / 86400) * 86400; return t - day >= 64800 ? day + 64800 : day - 86400 + 64800; };
function newSession(start) {
  const z = () => new Array(SLOTS).fill(0);
  return { start, prints: z(), pairs: z(), peak: z(), secAt: z(), secN: z(), sameU: z(), sameRx: z(), j: [z(), z(), z(), z()], gap: Array.from({ length: SLOTS }, () => new Array(NB).fill(0)),
    gapMax: z(), delay: Array.from({ length: SLOTS }, () => new Array(NB).fill(0)), neg: z() };
}
function sessionJson(s) {
  if (!s) return null;
  const slots = []; let prints = 0;
  for (let k = 0; k < SLOTS; k++) {
    const n = s.prints[k]; if (n <= 0) continue;
    prints += n;
    const pairs = s.pairs[k], jumps = s.j[0][k] + s.j[1][k] + s.j[2][k] + s.j[3][k], share = (a, b) => b > 0 ? +(a / b).toFixed(3) : null;
    slots.push({ at: etText(s.start + k * 900), prints: n, perSec: +(n / 900).toFixed(3), peakPerSec: s.peak[k],
      gapMs: { p50: quantile(s.gap[k], 0.5), p95: quantile(s.gap[k], 0.95), max: pairs > 0 ? s.gapMax[k] : null },
      sameMsU: share(s.sameU[k], pairs), sameMsRx: share(s.sameRx[k], pairs),
      jumpTicks: { 0: share(s.j[0][k], jumps), 1: share(s.j[1][k], jumps), 2: share(s.j[2][k], jumps), '3+': share(s.j[3][k], jumps) },
      delayMs: { p50: quantile(s.delay[k], 0.5), p95: quantile(s.delay[k], 0.95), below0: s.neg[k] } });
  }
  return { from: etText(s.start, true), slots, prints };
}
export class TapeStats {
  constructor() { this.roots = {}; this.failed = 0; }
  /** one live trade: t bar time (s), p price, u NinjaTrader's time (UTC ms), rx ChartBridge's receipt (UTC ms) */
  add(root, t, p, u, rx, tick) {
    try {
      const r = this.roots[root] = this.roots[root] || { late: 0, cur: null, last: null, prev: null };
      const start = sessionStart(t);
      if (r.cur && start < r.cur.start) { r.late++; return; }
      if (!r.cur || start > r.cur.start) { r.last = r.cur; r.cur = newSession(start); r.prev = null; }
      const s = r.cur, k = Math.min(SLOTS - 1, Math.floor((t - start) / 900)), sec = Math.floor(t);
      s.prints[k]++;
      if (s.secAt[k] !== sec) { s.secAt[k] = sec; s.secN[k] = 0; }
      s.peak[k] = Math.max(s.peak[k], ++s.secN[k]);
      const d = rx - u;
      if (d < 0) s.neg[k]++; else s.delay[k][bucketOf(d)]++;
      if (r.prev) {
        const gap = Math.max(0, u - r.prev.u);
        s.pairs[k]++; s.gap[k][bucketOf(gap)]++; s.gapMax[k] = Math.max(s.gapMax[k], gap);
        if (Math.floor(u) === Math.floor(r.prev.u)) s.sameU[k]++;
        if (Math.floor(rx) === Math.floor(r.prev.rx)) s.sameRx[k]++;
        const jt = Math.round(Math.abs(p - r.prev.p) / tick); s.j[Math.min(3, jt)][k]++;
      }
      r.prev = { u, rx, p };
    } catch (e) { this.failed++; }
  }
  diag() {
    const roots = {};
    for (const root of Object.keys(this.roots).sort()) { const r = this.roots[root]; roots[root] = { late: r.late, session: sessionJson(r.cur), last: sessionJson(r.last) }; }
    return { failed: this.failed, roots };
  }
}
installGroups(OrderDeskV3);   // 0.5.8
