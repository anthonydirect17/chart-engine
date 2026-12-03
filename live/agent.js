/*
 * AgentDesk: the Agent tab (chart page 1.17.0; ChartBridge 0.5.0's agent channel, contract AGENT_CHANNEL v1,
 * docs/AGENT_TAB.md). Where Anthony watches and controls his AI trading agents (Manrae is the first; the tab serves any
 * number). The logic is live/agent-core.js (AgentCore); this file draws it. The look is Layout 5 Tron (chart 1.23.0,
 * DECISION 2026-10-14a; before it board F): panels framed by a thin glowing line with cut corners, Orbitron headers, Chakra
 * Petch controls, IBM Plex Sans words, JetBrains Mono numbers, orange only for his action, and one slow light that circles the
 * panels where the agent's attention is, in a colour that says what he is doing (AgentCore.lightState). The centre is the grid
 * (his five steps with today's tracker words feeding a point cloud, its lines funnelling into the decision: the canvas is
 * live/agent-grid.js, the tab's one frame loop) over his chart (about 60 %, with Maximize and its strip of figures). Every
 * stream row is a button that opens his full record of that decision in a drawer over the right column.
 *
 *   const desk = AgentDesk.create({ v3, headers, feed, storage, els: { tab, view }, ... });
 *
 * The workspace (live/index.html) creates one; the agent-only window (live/agent.html, for a third monitor) creates one with
 * { popout: true }. No connection of its own: the window's one v3 connection (o.v3, live/accounts.js createFeed), its
 * messages through v3.listen, its own few through v3.post.
 *
 * Safety (contract: AI is never in the order path):
 *   - The page never builds an order for an agent. Accept sends `agentAnswer` with the proposal's id; ChartBridge places the
 *     entry from the plan's own numbers, inside the agent's rules. The mode, the kill switch, the rules, the account and the
 *     answers are the only agent messages this page sends, and ChartBridge checks every one.
 *   - Kill: on in one click, always; release and Auto ask a second click within 4 s (as the Bot tab). A LIVE account asks once
 *     in the page, never with a browser dialog.
 *   - Motion (docs/MOTION.md R3): only the border light, the panels' glow and the grid canvas move or fade. The kill switch, the
 *     mode, Accept and Reject, the position, the P&L, the price, the chart and its strip change at once (data-no-motion; no
 *     transition, no count-up). The light is pure CSS (no per-frame script), drawn again only when a message arrives; the grid
 *     canvas (live/agent-grid.js) draws at most 30 frames a second. The Motion switch (Full, Off; kept in this browser) and the
 *     system's reduced motion stop both, and the glow stays, still. The ChartMotion kit is not used here.
 *   - Keys: no keydown handler on the document. Escape closes the drawer only from inside it, and restores a maximized chart
 *     only from inside the chart's panel; the trading hotkeys work as everywhere (a stream row is a button, not a box).
 *   - The heroes-on-duty board (chart 1.28.0, SPEC CE-1 piece 2; the strip's Board button, kept in this browser): a row per
 *     agent slot that is on or has an account or a group (AgentCore.boardRows), its own Kill (on in one click, as the Kill
 *     switch), KILL ALL AGENTS (agentKill on to every agent, one click), and a NO HERO row per group no agent trades with
 *     Assign hero: a free slot (an agent id on None and Off) gets agentAccount {group} (ChartBridge checks it; a LIVE member is
 *     asked once in the page), then the helper's POST /on with the group's default hero, in Shadow. Nothing else is new.
 *   - His figures (Layout 5): Session R, the R curve and open R only from his own fills and each plan's riskDollars (the plan
 *     his entry came from, AgentCore.entryRisk); heat only at his own working stop; what is not known says "not reported".
 */
(function () {
'use strict';
if (typeof window === 'undefined' || typeof document === 'undefined' || !window.AgentCore || !window.BotCore) return;
const AC = window.AgentCore, BC = window.BotCore, AH = window.AgentHelper || null;   // AgentHelper: On/Off, spend, picker (agent-helper.js)
const VERSION = '1.0.0';

const esc = s => String(s === undefined || s === null ? '' : s).replace(/[&<>"']/g, c => ({ '&': '&amp;', '<': '&lt;', '>': '&gt;', '"': '&quot;', "'": '&#39;' }[c]));
const isNum = v => typeof v === 'number' && isFinite(v);
const put = (el, k, v) => { if (el && el[k] !== v) el[k] = v; };
const attr = (el, k, v) => { if (!el) return; const s = v === null || v === undefined ? null : String(v); if (s === null) { if (el.hasAttribute(k)) el.removeAttribute(k); } else if (el.getAttribute(k) !== s) el.setAttribute(k, s); };
const tog = (el, cls, on) => { if (el && el.classList.contains(cls) !== !!on) el.classList.toggle(cls, !!on); };
const setHtml = (el, html) => { if (el && el.dataset.html !== html) { el.dataset.html = html; el.innerHTML = html; } };
const TF_NAMES = { s15: '15 sec', s30: '30 sec', m1: '1 min', m5: '5 min', m15: '15 min' };
const KEYS = { board: 'live-agent-board-v1', chosen: 'live-agent-chosen-v1', chart: 'live-agent-chart-v1', fills: 'live-agent-fills-v1', feed: 'live-agent-feed-v1', risk: 'live-agent-risk-v1' };   // the Motion switch: AgentCore.MOTION_KEY
const FILTERS = [['all', 'All'], ['plans', 'Plans'], ['notes', 'Notes'], ['thinking', 'Thinking'], ['lesson', 'Lessons']];
let drawerSeq = 0;
/* a panel the light may circle: its light, drawn only while the panel is lit: the line (four 3 px strips along the border) and
   its halo (four soft strips across it), each turning one small conic gradient on the compositor (live/agent.css) */
const EDGES = ['t', 'r', 'b', 'l'];
const LIGHT_HTML = '<div class="ag-light" data-parity="LT02" aria-hidden="true">' + EDGES.map(e => '<i class="ag-edge e-' + e + '"><b></b><b></b></i>').join('') +
  EDGES.map(e => '<i class="ag-edge ag-h e-' + e + '"><b></b><b></b></i>').join('') + '</div>';

/* the R12 delta of plan step 3.2, B1r: the traders a desk is turning off (Flatten and turn off under way, and its Off until that
   answers), so Legion's Armed never puts one of them in Auto meanwhile (FleetCore.lanes reads AgentDesk.turningOff). Each desk is
   read at the moment it is asked (never a copy made at a render), and the R12 delta X4 shares the list with every window of this
   origin (AgentHelper.createTurnShare: a browser entry per trader with a short life, and a BroadcastChannel) */
const TURNING = new Map();   // desk -> () => [{ id, hold }]: the traders it is turning off now (hold: kept only for a failed Off, S2)
const SHARE = AH && typeof AH.createTurnShare === 'function' ? AH.createTurnShare({
  storage: () => window.localStorage,
  channel: () => (typeof BroadcastChannel === 'function' ? new BroadcastChannel('live-agent-turning-v1') : null) }) : null;
/* id -> held (true only while every desk keeps him for a failed Off alone) */
function localTurning() {
  const out = new Map();
  for (const f of TURNING.values()) { try { for (const e of f()) if (e && e.id) out.set(e.id, out.has(e.id) ? out.get(e.id) && !!e.hold : !!e.hold); } catch (e) { /* a desk gone */ } }
  return out;
}
/* this window's list, written for the others: at once when it changes, and again each second while it is not empty */
let shareTimer = 0, shareSig = '', shareGone = false;
function shareSync(force) {
  if (shareGone) return;                                  // the window is going (pagehide): nothing written again
  const m = localTurning(), ids = [...m.keys()], held = ids.filter(id => m.get(id)), sig = ids.slice().sort().join(',') + '|' + held.slice().sort().join(',');
  if (SHARE && (force || sig !== shareSig)) { try { SHARE.set(ids, held); } catch (e) { /* never in the way */ } }
  shareSig = sig;
  clearTimeout(shareTimer); shareTimer = 0;
  if (ids.length) shareTimer = setTimeout(() => shareSync(true), 1000);
}
/* round 4, S1: a window closed (or put in the back-forward cache) clears its own entries at once, never left for TURN_TTL_MS. The
   desks' own list (TURNING) is kept: a window brought back from that cache writes it again (pageshow), so a job still under way is
   never dropped from Armed's list */
if (typeof window.addEventListener === 'function') {
  window.addEventListener('pagehide', () => { clearTimeout(shareTimer); shareTimer = 0; shareSig = ''; shareGone = true; if (SHARE) { try { SHARE.set([]); } catch (e) { /* going anyway */ } } });
  window.addEventListener('pageshow', e => { if (e && e.persisted) { shareGone = false; shareSync(true); } });
}
/** The traders a desk of any window of this origin is turning off: [ids], with .held (not enumerable): the ones kept only because
 *  their Off failed (round 4, S2: Armed then says so). */
function turningOff() {
  const all = localTurning();
  if (SHARE) { try { const s = SHARE.list(), h = new Set(s.held || []); for (const id of s) all.set(id, all.has(id) ? all.get(id) && h.has(id) : h.has(id)); } catch (e) { /* this window's own only */ } }
  const ids = [...all.keys()];
  return AH && typeof AH.heldList === 'function' ? AH.heldList(ids, ids.filter(id => all.get(id))) : ids;
}
function create(o) {
  o = o || {};
  const els = o.els || {};
  const storage = o.storage || { getItem: () => null, setItem: () => {} };
  const popout = !!o.popout;
  /* 1.52.0 (the review of 103, a F-B1 and b F3): a second copy inside the page (Legion's trader desk): no Pop out, nothing of
     the page's own (its top bar's parity tags, the Bot tab's card, the corner line, the alert band), shown only when its
     owner says so (showTab, from LegionDesk.show), and a proposal acknowledged only while its card is really on screen.
     keyPrefix: this copy's own names for what it keeps in the browser (the trader chosen, the board, the chart, the filter). */
  const embedded = !popout && !!o.embedded;
  const KP = embedded && typeof o.keyPrefix === 'string' ? o.keyPrefix : '';
  const K = { board: KP + KEYS.board, chosen: KP + KEYS.chosen, chart: KP + KEYS.chart, fills: KEYS.fills, feed: KP + KEYS.feed, risk: KEYS.risk };
  /* the card whole in the window, under the top bar (the Bot desk's own test, bot.js inView) */
  const inView = el => { const r = el.getBoundingClientRect(), bar = document.querySelector('.ws-top'), top = Math.max(0, bar ? bar.getBoundingClientRect().bottom : 0); return r.height > 0 && r.top >= top - 1 && r.bottom <= innerHeight + 1 && r.left >= -1 && r.right <= innerWidth + 1; };
  const onScreen = el => !!el && el.isConnected && el.getClientRects().length > 0 && (typeof el.checkVisibility !== 'function' || el.checkVisibility({ checkOpacity: true, checkVisibilityCSS: true, opacityProperty: true, visibilityProperty: true }));   // round 2, F3: visibility and opacity too
  const agents = AC.createAgents(), props = AC.createProposals(), feed = AC.createFeed();
  const readJson = k => { try { return JSON.parse(storage.getItem(k)); } catch (e) { return null; } };
  const writeJson = (k, v) => { try { storage.setItem(k, JSON.stringify(v)); } catch (e) { /* blocked */ } };

  const S = {
    v3: null, version: '', instruments: {}, trading: null, signedIn: false, accounts: null, groups: null, standDowns: null, bot: null, copier: null,
    chosen: String(readJson(K.chosen) || ''), shown: popout, layout: '', cidSeq: 0,
    orders: new Map(), pending: new Map(), propEnds: [],
    keys: { accept: '', reject: '', notes: [], from: '' },
    killConfirm: 0, autoConfirm: 0, rulesEdit: false, rulesWindowOnly: false, rulesAsk: null, acctEdit: false, acctAsk: '', acctAskMode: '', feedFilter: 'all', rows: null,
    chart: null, chartRoot: '', chartTf: 'm1', contract: '',
    motion: AC.motionPref(storage), drawer: '', exits: new Map(), lightSig: '', lightColor: '', lightSlot: 0,
    max: false,                                   // Layout 5: the chart maximized over the centre column (never kept: each open starts with the grid)
    board: readJson(K.board) === true,         // 1.28.0: the heroes-on-duty board in place of the desk (kept in this browser)
  };
  /* 1.28.0: Assign hero (the board): B.pick, a build to pick for a group with no default hero ({ gid, agent }); B.ask, the one
     LIVE question ({ gid, agent, build, msg, text }); B.job, under way ({ agent, group, groupName, build, until }); B.line, the
     board's last word */
  const B = { pick: null, ask: null, job: null, start: null, line: '', lineAt: 0, starting: false };
  /* On/Off (live/agent-helper.js): H.ask, the open "Flatten and turn him off?" for one agent ({ agent, text }), closed when
     another agent is shown (choose); H.job, a Flatten-and-off under way for one agent (Shadow, Flatten, Off), its line in
     H.lines[agent] until it ends (a give-up's until the next On or Off for that agent) */
  /* 1.29.1: H.okAt, H.misses, H.slow: the missed-poll grace (AgentHelper.pollStep): one missed GET /status keeps the last good
     answer, slow true, and nothing starts on it */
  const api0 = {};                                  // this desk, as TURNING knows it
  /* H.hold: the trader whose Off a Flatten-and-off sent, kept in TURNING until that Off answers ok (a failed Off: until the next
     On or Off for him), so Armed never takes him between the job's end and his program's end (the R12 delta, nit) */
  const H = { reach: '', why: '', status: null, okAt: 0, misses: 0, slow: false, pick: {}, busy: false, ask: null, job: null, hold: '', holdFailed: false, lines: {}, said: '', saidAt: 0, setFilled: '' };
  TURNING.set(api0, () => [H.job && { id: H.job.agent, hold: false }, H.hold && { id: H.hold, hold: H.holdFailed && !(H.job && H.job.agent === H.hold) }]);
  { const v = readJson(K.chart); if (v && TF_NAMES[v.tf]) S.chartTf = v.tf; }
  { const v = readJson(K.feed); if (v && FILTERS.some(f => f[0] === v.filter)) S.feedFilter = v.filter; }

  /* ---------------- the DOM: built once, written only where it changed */
  const view = els.view, tabBtn = els.tab;
  const DRAWER_ID = 'agDrawer' + (++drawerSeq);
  const q = sel => (view ? view.querySelector(sel) : null);
  /* the Bot tab's corner (its proposals): hidden while this tab is shown. An agent's proposal is never a card outside this
     tab: off it, one line in the corner counts them (cornerLine), each name opening this tab on that agent */
  const propBox = embedded ? null : document.querySelector('.bt-props');
  const cornerLine = view && !popout && !embedded ? (() => { const d = document.createElement('div'); d.className = 'ag-cornerline'; d.setAttribute('role', 'region'); d.setAttribute('aria-label', 'Agent proposals open'); d.hidden = true; document.body.appendChild(d); return d; })() : null;
  const notes = document.querySelector('.bt-notes') || (() => { const d = document.createElement('div'); d.className = 'ag-notes'; d.setAttribute('aria-live', 'polite'); document.body.appendChild(d); return d; })();
  if (view) build();
  /* Layout 5: the grid panel's canvas (live/agent-grid.js), the tab's one frame loop: 30 frames a second at most, paused while
     hidden, with Motion Off and with reduced motion; it is told what to draw (renderGrid) and when a plan fires (firePlan) */
  const GRID = view && window.AgentGrid ? window.AgentGrid.create(q('[data-k="gridcv"]'), { steps: () => [...q('[data-k="steps"]').children], decision: () => q('[data-k="decision"]') }) : null;
  /* data-parity: the parity test's stable hooks (test/agent-parity-smoke.mjs, test/agent-parity.json). Each item's id on the
     element that carries it, whatever the layout; a part of an item as <id>-<part>, a state as LT01-lit, W02-alert,
     W02-waiting or P17 (an ended card). Besides: view (the tab), glow (a panel whose glow may fade though it never lights)
     and SS-controls, SS-right, SS-centre, SS-foot (the regions the small screens are measured by). No style reads them. */
  if (tabBtn) tabBtn.dataset.parity = 'W01 W02';
  if (cornerLine) cornerLine.dataset.parity = 'CO01';
  notes.dataset.parity = 'N02';
  if (popout) for (const [sel, t] of [['.ws-top .ws-title', 'PO01 PO01-title'], ['.ws-top .ws-clock', 'PO01 PO01-clock'], ['.ws-top .ws-note', 'PO01 PO01-note']]) { const el = document.querySelector(sel); if (el) el.dataset.parity = t; }

  function build() {
    view.classList.add('ag-view');
    view.dataset.parity = 'view SS01 SS02 SS03 PO02';
    view.innerHTML =
      '<div class="ag-off" data-k="off" data-parity="OF01" hidden><div class="ag-off-card"><span class="ag-ttl">Agents</span><p data-k="offText" data-parity="OF01-text"></p>' +
        '<div class="ag-others" data-k="others" data-where="off" data-parity="O04" aria-label="Proposals open elsewhere"></div></div></div>' +
      /* narrower than 1100 px: ChartBridge's line and the notices, pinned at the top in a band of their own (agent.css) */
      '<div class="ag-tray" data-k="tray" data-parity="N04" aria-label="ChartBridge and notices"></div>' +
      /* 1.28.0 (SPEC CE-1 piece 2): the heroes-on-duty board, in place of the desk while it is open */
      '<section class="ag-board" data-k="board" data-no-motion aria-label="Heroes on duty" hidden>' +
        '<div class="ag-bhead"><h2 class="ag-btitle">Heroes on duty</h2><span class="ag-bnote">One hero per group: one brain, every account of the group. Every start is Shadow.</span><span class="ag-fill"></span>' +
          '<button type="button" class="ag-btn" data-act="boardClose" title="Back to the agent shown">Desk</button>' +
          '<button type="button" class="ag-bkillall" data-act="killAll" title="The kill switch on for every agent, in one click: ChartBridge cancels their unfilled entries and places nothing more for them; a position keeps its stop and target">Kill all agents</button></div>' +
        '<p class="ag-why ag-bline" data-k="bLine" role="status"></p>' +
        '<div class="ag-bgrid ag-bcols" aria-hidden="true"><span>Hero</span><span>Tier</span><span>Group and accounts</span><span>Mode</span><span>Position</span><span>Today</span><span>Room left</span><span class="r">Control</span></div>' +
        '<div class="ag-brows" data-k="bRows" role="list"></div>' +
      '</section>' +
      '<div class="ag-main" data-k="main" hidden>' +
      /* the strip: who (his disc and name only: DECISION 2026-10-09 v), how it is, what it holds; one line of a fixed height */
      '<header class="ag-strip ag-panel" data-k="strip" data-parity="glow" data-no-motion>' +
        '<span class="ag-badge" data-k="initials" data-parity="ST01" aria-hidden="true"></span>' +
        '<span class="ag-brand"><span class="ag-name" data-k="name" data-parity="ST02"></span> <span class="ag-desk" data-parity="ST03">// AGENT DESK</span></span><span class="ag-chip ag-build" data-k="build" data-parity="ST04" title="The build the agent runs, as it says in its hello"></span>' +
        '<span class="ag-conn" data-k="conn" data-parity="ST05"><i></i><span data-k="connText"></span></span>' +
        '<span class="ag-chip ag-mode" data-k="modeChip" data-parity="ST06"></span>' +
        '<span class="ag-kv ag-stat l" data-parity="ST07"><span class="ag-lbl">Account</span><span class="ag-acctv"><span class="mono" data-k="sAccount" data-parity="ST07-account"></span> <span class="bt-acct ag-mark" data-k="sMark" data-parity="ST08"></span></span></span>' +
        '<span class="ag-chip ag-owns" data-k="sOwns" data-parity="ST10" hidden title="The owner lock: while the agent has a position or a working entry here, ChartBridge refuses every new entry from anyone else. Your Flatten, cancels and stop or target moves always work."></span>' +
        '<span class="ag-chip ag-bad" data-k="sState" data-parity="ST11" hidden></span>' +
        '<span class="ag-fill"></span>' +
        '<span class="ag-kv ag-stat" data-parity="ST09"><span class="ag-lbl">Position</span><span class="mono" data-k="sPos" data-parity="ST09-pos"></span></span>' +
        '<span class="ag-kv ag-stat ag-st-today"><span class="ag-lbl">Today</span><span class="mono" data-k="hToday">-</span></span>' +
        '<span class="ag-kv ag-stat"><span class="ag-lbl">Session R</span><span class="mono" data-k="hR" title="His closed trades today in R: each trade\'s result before fees over the risk of the plan it came from">-</span></span>' +
        '<label class="ag-pick" data-k="pickWrap" data-parity="ST12" hidden><span class="ag-lbl" data-k="pickN" data-parity="ST12-n">Agents</span><select class="ag-sel" data-k="pick" data-parity="ST12-pick" aria-label="Agent shown"></select></label>' +
        '<span class="ag-motion" data-parity="ST13" role="group" aria-label="Motion of the light" title="The light around the panels and the grid: Full moves them, Off keeps them still (kept in this browser). Your system\'s reduced motion keeps them still too."><span class="ag-lbl">Motion</span>' +
          '<button type="button" data-motion="full" data-parity="ST13-full" aria-pressed="true">Full</button><button type="button" data-motion="off" data-parity="ST13-off" aria-pressed="false">Off</button></span>' +
        '<button type="button" class="ws-btn ag-boardbtn" data-act="board" title="Heroes on duty: every agent slot, every group, Kill all agents">Board</button>' +
        (popout || embedded ? '' : '<button type="button" class="ws-btn ag-popbtn" data-act="popout" data-parity="ST14" title="Open this desk in its own window (for a third monitor)">Pop out</button>') +
      '</header>' +
      /* the newest word of each step, still (the grid's words in one line); empty steps say nothing */
      '<div class="ag-nowline" data-k="nowline" aria-label="The newest word of each step">' + AC.STEPS.map((x, i) => '<span class="t-' + x[0] + '"><b>' + x[1] + '</b><span class="ag-nw" data-k="nw' + i + '"></span></span>').join('') + '</div>' +
      '<div class="ag-grid" data-k="grid">' +
      /* left: control, his account, his rules (four cards; the light circles the whole column) */
      '<aside class="ag-col ag-left ag-panel" data-panel="acct" data-parity="LT01 SS-controls" aria-label="Agent controls">' + LIGHT_HTML + '<div class="ag-scroll">' +
        /* On/Off (DECISION 2026-10-09 v): the PC helper starts and stops his runner; Off is $0 of model calls. The spend next to
           it counts the live agent only. The picker: heroes, and in Shadow on Sim the builds over the bar (DECISION w) */
        '<div class="ag-sec ag-card ag-onoff" data-no-motion data-k="hSec" data-parity="OH01"><div class="ag-sechead"><span class="ag-ttl">Agent</span><span class="ag-lbl" data-k="hNote" data-parity="OH13"></span></div>' +
          '<label class="ag-hpick"><span class="ag-lbl">Build</span><select class="ag-sel" data-k="hPick" data-parity="OH02" aria-label="The build he runs"></select></label>' +
          '<div class="ag-hrow"><div class="ag-modes ag-onoffbtns" role="group" aria-label="Agent on or off" data-k="hBtns">' +
            '<button type="button" data-onoff="on" data-parity="OH03" aria-pressed="false" title="Start him with the build picked: the PC helper starts his program, no window">On</button>' +
            '<button type="button" data-onoff="off" data-parity="OH04" aria-pressed="false" title="End his program: no model calls, no spend. Your Flatten first if he holds a position (you are asked)">Off</button></div>' +
            '<div class="ag-spend" title="API dollars of the live agent only (never training or exams): this session (18:00 to 17:00 New York) and overall, on this PC">' +
              '<span data-parity="OH05"><span class="ag-lbl">Session</span> <span class="mono" data-k="hSess" data-parity="OH05-value">-</span></span><span data-parity="OH06"><span class="ag-lbl">Overall</span> <span class="mono" data-k="hAll" data-parity="OH06-value">-</span></span></div></div>' +
          '<p class="ag-why" data-k="hWhy" data-parity="OH07 OH09" role="status"></p>' +
          '<div class="ag-ask" data-k="hAsk" data-parity="OH08" role="alertdialog" aria-label="Flatten and turn him off" hidden><span data-k="hAskText" data-parity="OH08-text"></span>' +
            '<button type="button" class="ag-btn ag-live-go" data-act="hFlatOff" data-parity="OH08-flat">Flatten and turn off</button><button type="button" class="ag-btn" data-act="hAskNo" data-parity="OH08-no">Keep him on</button></div>' +
          '<details class="ag-hset"><summary class="ag-lbl" data-parity="OH10">Auto-On and daily cap</summary><div class="ag-hform" data-parity="OH14">' +
            '<label><span>Auto-On</span><input class="ag-in" data-k="hAuto" data-parity="OH14-auto" maxlength="5" inputmode="numeric" placeholder="none" aria-label="Auto-On, New York time HH:MM (empty for none)"></label>' +
            '<label><span>Daily cap $</span><input class="ag-in" data-k="hCap" data-parity="OH14-cap" type="number" min="0" max="1000" step="0.5" placeholder="none" aria-label="Daily dollar cap (empty for none)"></label>' +
            '<button type="button" class="ag-btn" data-act="hSave" data-parity="OH14-set">Set</button></div><p class="ag-why" data-k="hSetWhy" data-parity="OH14-why"></p></details>' +
        '</div>' +
        '<div class="ag-sec ag-card" data-no-motion><div class="ag-sechead"><span class="ag-ttl">Mode</span><span class="ag-lbl" data-k="modeAcct" data-parity="LM01"></span></div>' +
          '<div class="ag-modes" role="group" aria-label="Agent mode" data-k="modes">' + AC.MODES.map(m => '<button type="button" data-mode="' + m + '" data-parity="LM02 LM02-' + m + (m === 'shadow' ? '' : ' OH11') + ' OH09" aria-pressed="false">' + AC.MODE_NAME[m] + '</button>').join('') + '</div>' +
          '<p class="ag-why" data-k="modeWhy" data-parity="LM03" hidden></p>' +
          '<p class="ag-why ag-prwhy" data-k="prWhy" role="note" hidden></p>' +   // 1.51.0 Praetorian: why this trader is held back here
          '<button type="button" class="ag-kill" data-act="kill" data-k="kill" data-parity="LM04">Kill switch</button>' +
          '<div class="ag-pgrid"><span>Status</span><span data-k="status" data-parity="LM05">-</span><span>Heartbeat</span><span class="mono" data-k="beat" data-parity="LM06">-</span><span>Last plan</span><span data-k="last" data-parity="LM07">-</span><span>Build</span><span class="mono" data-k="buildRow" data-parity="LM08" title="The build id and stamp, as his hello says them">-</span></div>' +
        '</div>' +
        '<div class="ag-sec ag-card" data-no-motion><div class="ag-sechead"><span class="ag-ttl">His account</span><span class="ag-lbl">Room left</span></div>' +
          '<div class="ag-pgrid"><span>Trades on</span><span data-parity="LA01"><span class="mono" data-k="account">None</span> <span class="bt-acct ag-mark" data-k="accountMark"></span></span></div>' +
          '<div class="ag-room" data-k="room"></div>' +
          '<div class="ag-edit" data-k="acctEdit" data-parity="LA05" hidden><select class="ag-sel" data-k="acctSel" data-parity="LA05-sel" aria-label="The agent\'s account"></select>' +
            '<button type="button" class="ag-btn primary" data-act="acctSave" data-parity="LA05-set">Set</button><button type="button" class="ag-btn" data-act="acctCancel" data-parity="LA05-cancel">Cancel</button></div>' +
          '<div class="ag-ask" data-k="acctAsk" data-parity="LA06" role="alertdialog" aria-label="Trade a LIVE account" hidden><span data-k="acctAskText" data-parity="LA06-text"></span>' +
            '<button type="button" class="ag-btn ag-live-go" data-act="acctYes" data-parity="LA06-yes">Continue</button><button type="button" class="ag-btn" data-act="acctNo" data-parity="LA06-no">Cancel</button></div>' +
          '<div class="ag-row"><button type="button" class="ag-btn" data-act="acctOpen" data-k="acctOpen" data-parity="LA04" title="Any account ChartBridge says is tradable, except the bot\'s, the copier\'s and another agent\'s; only while the agent is flat">Change account</button></div>' +
          '<p class="ag-why" data-k="acctWhy" data-parity="LA07 OH11"></p>' +
        '</div>' +
        /* the Rules card takes the column's last room; when its lines are more than that, they scroll inside it with "more
           below" at its foot (the column itself never cuts a line off: review of 84893d0, Anthony at 1600 x 900). Change the
           rules sits in its header, so it is in sight at every size without scrolling the card (review of #43: at 1366 x 768
           it was under "more below") */
        '<div class="ag-sec ag-card ag-rulescard"><div class="ag-sechead"><span class="ag-ttl">Rules</span>' +
          '<button type="button" class="ag-btn" data-act="rulesOpen" data-k="rulesOpen" data-parity="LR02">Change the rules</button></div><div class="ag-rbody" data-k="rbody">' +
          '<div class="ag-pgrid ag-rules" data-k="rules" data-parity="LR01"></div>' +
          '<div class="ag-rform" data-k="rulesEdit" hidden>' +
            '<div class="ag-rroots" data-k="rRoots" data-parity="LR03"></div>' +
            '<label><span>New entries from</span><input class="ag-in" data-r="entryFrom" data-parity="LR04 LR04-from" maxlength="5" inputmode="numeric" placeholder="09:45" aria-label="New entries from, New York time"></label>' +
            '<label><span>New entries until</span><input class="ag-in" data-r="entryUntil" data-parity="LR04 LR04-until" maxlength="5" inputmode="numeric" placeholder="15:00" aria-label="New entries until, New York time"></label>' +
            '<label><span>Flat at</span><input class="ag-in" data-r="flatAt" data-parity="LR04 LR04-flat" maxlength="5" inputmode="numeric" placeholder="15:55" aria-label="Flat at, New York time"></label>' +
            '<label><span>Entry lives, s</span><input class="ag-in" type="number" min="60" max="1800" step="1" data-r="maxExpireSec" data-parity="LR05 LR05-expire" aria-label="An entry lives at most, seconds (60 to 1800)"></label>' +
            '<label><span>Trades a day</span><input class="ag-in" type="number" min="0" max="50" step="1" data-r="maxTrades" data-parity="LR05 LR05-trades" aria-label="Trades a day, 0 for no limit"></label>' +
            '<label><span>Losing trades</span><input class="ag-in" type="number" min="0" max="20" step="1" data-r="maxLosses" data-parity="LR05 LR05-losses" aria-label="Losing trades before it stands down, 0 for no limit"></label>' +
            '<label class="ag-rflag" data-k="rMarket" title="Allow this trader a market entry. Off: limit and stop-limit entries only. For plain-code bots that enter at market; a stop is always needed"><input type="checkbox" data-r="marketEntry" aria-label="Allow a market entry"><span>Market entry</span></label>' +
            '<label class="ag-rflag" data-k="rNoTarget" title="Allow this trader an entry with a stop and no target. Off: every entry needs a stop and a target"><input type="checkbox" data-r="noTarget" aria-label="Allow an entry with no target"><span>No target</span></label>' +
            '<label class="ag-rflag" data-k="rStop" title="Allow this trader a stop entry (a stop market at its price). Off: no stop entry. For plain-code bots whose backtest enters on a stop"><input type="checkbox" data-r="stopEntry" aria-label="Allow a stop entry"><span>Stop entry</span></label>' +
            '<p class="ag-help" data-parity="LR06">New York time · 0 = no limit</p>' +
            '<div class="ag-row"><button type="button" class="ag-btn primary" data-act="rulesSave" data-parity="LR07 LR07-set">Set</button><button type="button" class="ag-btn" data-act="rulesCancel" data-parity="LR07 LR07-cancel">Cancel</button></div>' +
          '</div>' +
          '<div class="ag-ask" data-k="rulesAsk" data-parity="LR08" role="alertdialog" aria-label="A window that flattens him now" hidden><span data-k="rulesAskText" data-parity="LR08-text"></span>' +
            '<button type="button" class="ag-btn ag-live-go" data-act="rulesYes" data-parity="LR08-yes">Set it</button><button type="button" class="ag-btn" data-act="rulesNo" data-parity="LR08-no">Cancel</button></div>' +
          '<p class="ag-why" data-k="rulesWhy" data-parity="LR09"></p>' +
          '<div class="ag-rmore" aria-hidden="true">more below</div></div>' +
        '</div>' +
      '</div></aside>' +
      /* centre: the grid (what he is doing now: his five steps feed the sphere, its lines funnel into the decision; the canvas
         is live/agent-grid.js), then the chart (a normal live chart: never animated, takes no orders), about 60 % of the column */
      '<section class="ag-col ag-centre" data-k="centre" data-parity="SS-centre" aria-label="What the agent is doing, and its chart">' +
        '<div class="ag-panel ag-pipe" data-panel="pipe" data-parity="LT01">' + LIGHT_HTML +
          '<canvas class="ag-gridcv" data-k="gridcv" aria-hidden="true"></canvas>' +
          '<div class="ag-pipehead"><span class="ag-ttl">The grid</span><span class="ag-fill"></span><span class="ag-k2" data-parity="C01">What he is doing now</span><span class="ag-said" data-k="said" data-parity="C02" role="status"></span></div>' +
          '<ol class="ag-steps" data-k="steps">' + AC.STEPS.map((x, i) => '<li class="ag-step t-' + x[0] + '" data-step="' + i + '"><div class="ag-stepline"><span class="ag-stephead" data-parity="C03"><span class="ag-node mono">' + (i + 1) + '</span><span class="ag-stepname">' + x[1] + '</span></span>' +
            '<span class="ag-stepage" data-k="age"></span></div><div class="ag-stepw" data-k="words"></div></li>').join('') + '</ol>' +
          '<div class="ag-decision ag-card" data-k="decision"><span class="ag-lbl">Decision</span><div class="ag-dline" data-k="decT"></div><div class="ag-dres" data-k="decR"></div></div>' +
        '</div>' +
        '<div class="ag-panel ag-chartpanel" data-panel="chart" data-k="chartPanel" data-parity="LT01">' + LIGHT_HTML +
          '<div class="ag-charthead" data-k="charthead"><span class="ag-ttl" data-k="chartName" data-parity="CH01" title="The agent\'s trades today: triangles in, dots out; its working entry, stop and target as lines. ChartBridge marks the agent\'s orders, so your own orders on its account do not show here.">Chart</span>' +
            '<select class="ag-sel ag-small" data-k="chartRoot" data-parity="CH02" aria-label="Root"></select>' +
            '<select class="ag-sel ag-small" data-k="tf" data-parity="CH03" aria-label="Bars">' + Object.keys(TF_NAMES).map(k => '<option value="' + k + '">' + TF_NAMES[k] + '</option>').join('') + '</select>' +
            '<span class="chart-live ws-lv" data-k="ind" data-parity="CH04"></span>' +
            '<span class="ag-fill"></span>' +
            '<span class="ag-cposwrap"><span class="ag-cpos mono" data-k="cPos" data-parity="CH05" data-no-motion></span><span class="ag-cpnl mono" data-k="cPnl" data-parity="CH06" data-no-motion title="Open P&L: NinjaTrader\'s for the agent\'s account, else from the chart\'s last price"></span></span>' +
            '<button type="button" class="ag-btn ag-maxbtn" data-act="chartMax" aria-pressed="false" title="The chart over the whole centre column (or double-click this bar); Escape inside it, or Restore, brings the grid back">Maximize</button>' +
            '</div>' +
          '<div class="ag-cstrip" data-k="cstrip" data-no-motion hidden></div>' +
          '<div class="ag-chart" data-k="chart" data-no-motion data-parity="CH07 CH08 CH09"><div class="ag-over" data-k="over" data-parity="CH10"></div></div>' +
        '</div>' +
      '</section>' +
      /* right: the proposal (the shown agent's own, in its slot; the others only counted, in one line under it), then his
         stream; his decision's drawer slides over both */
      '<aside class="ag-col ag-right" data-parity="SS-right" aria-label="Proposals and his stream">' +
        '<div class="ag-panel ag-proppanel" data-panel="prop" data-parity="LT01" data-no-motion>' + LIGHT_HTML +
          '<div class="ag-sechead"><span class="ag-ttl" data-parity="P01">Proposal · copilot</span><span class="ag-lbl" data-k="propCount" data-parity="P19"></span></div>' +
          '<div class="ag-slot" data-k="slot" data-parity="P02"><div class="ag-plist" data-k="plist"></div><p class="ag-empty" data-k="pempty" data-parity="P02-empty">None open</p></div>' +
          '<div class="ag-others" data-k="others" data-parity="O01" aria-label="Other proposals open"></div></div>' +
        '<div class="ag-panel ag-feedwrap" data-panel="stream" data-parity="LT01">' + LIGHT_HTML +
          '<div class="ag-loghead"><span class="ag-ttl" data-parity="SM01">His stream</span><span class="ag-lbl" data-k="feedCount" data-parity="SM01-count"></span></div>' +
          '<div class="ag-filters" role="tablist" data-k="filters">' + FILTERS.map(f => '<button type="button" role="tab" data-filter="' + f[0] + '" data-parity="SM02 SM02-' + f[0] + '" aria-selected="false">' + f[1] + '</button>').join('') + '</div>' +
          '<div class="ag-feed" data-k="feed"></div></div>' +
        '<section class="ag-drawer" data-k="drawer" data-parity="D01" id="' + DRAWER_ID + '" role="dialog" aria-label="His decision" hidden></section>' +
      '</aside>' +
      '</div>' +
      /* the footer: today's dollars, trades and losses, his session as a trail, his R curve, his heat (five cards) */
      '<footer class="ag-panel ag-foot" data-panel="pnl" data-parity="LT01 SS-foot">' + LIGHT_HTML +
        '<div class="ag-card ag-fbox ag-big" data-no-motion><span class="mono ag-today" data-k="sPnl" data-parity="F01">-</span><span class="ag-lbl" data-k="todayNote" data-parity="F02">Today</span></div>' +
        '<div class="ag-card ag-fbox ag-fpair" data-no-motion>' +
          '<div class="ag-big" data-parity="F03"><span class="mono ag-count" data-k="sTrades" data-parity="F03-value">0</span><span class="ag-lbl">Trades</span></div>' +
          '<div class="ag-big" data-parity="F04"><span class="mono ag-count ag-losses" data-k="sLosses" data-parity="F04-value">0</span><span class="ag-lbl">Losses</span></div></div>' +
        '<div class="ag-card ag-fbox ag-trail" data-k="trail" data-parity="F05" aria-label="His session"></div>' +
        '<div class="ag-card ag-fbox ag-rbox" data-no-motion title="His closed trades today in R, one point a trade: each result before fees over the risk of the plan it came from"><span class="ag-lbl">R curve</span>' +
          '<svg data-k="rcurve" viewBox="0 0 200 30" preserveAspectRatio="none" aria-hidden="true"></svg><span class="ag-rsay" data-k="rsay" hidden></span></div>' +
        '<div class="ag-card ag-fbox" data-no-motion title="Heat: what his open position loses at his own stop (flat: $0). If accepted: the risk of his proposal open now"><span class="ag-lbl">Heat · if accepted</span><span class="ag-big2 mono" data-k="heat">$0.00</span></div>' +
        '</footer>' +
      '</div>';
  }

  /* ---------------- the window's v3 connection */
  const V3 = o.v3 || null;
  const sendRaw = m => !!V3 && V3.post(m);
  /* 1.51.0 (Praetorian): the connection the workspace hands this desk says why a message would not go (a trader on a prop
     account, a group, an account the page cannot tell) and what to hold back; the pop-out window's connection has neither,
     and there nothing changes */
  const refusal = m => (V3 && typeof V3.why === 'function' ? V3.why(m) || '' : '');
  /* Anthony 2026-11-19 (Arm claims the firm's PC): on Legion's trader desk o.claim(traders, say) -> Promise<{ ok, why, words }> runs
     before a trader's Auto goes (live/legion-castra-core.js createClaimer): this PC becomes the firm's PC on The Desk, and the Auto
     goes once ChartBridge here shows it. A failed claim sends nothing. Praetorian (your personal account) and the Bot desk never claim */
  const claimHook = typeof o.claim === 'function' ? o.claim : null;
  let claimSeq = 0, claiming = null;                         // { agent, words, seq } while a claim waits
  const endClaim = () => { if (!claiming) return; claimSeq++; claiming = null; if (typeof o.claimCancel === 'function') { try { o.claimCancel(); } catch (e) { /* its own */ } } };
  const heldWhy = id => (V3 && typeof V3.traderWhy === 'function' ? V3.traderWhy(id) || '' : '');
  /* 1.52.0 (answers B4-2, item 5): a trader with no home (its accounts fit neither Praetorian nor Legion): held back like any
     other, but Change account stays offered with None only; the gate lets None go only while ChartBridge says he is flat */
  /* 1.52.0 (the review of 103, a F-B7): on Legion a group it refuses (not all prop, or prop and Sim) is held back up front on
     the board too, with the reason, as F6 on Praetorian: '' when Legion may reach it (or on any other desk) */
  const lgNoGroup = gid => (gated && !praetorian && V3 && typeof V3.groupOk === 'function' && !V3.groupOk(gid) ? 'Not on Legion: a group that is not all prop accounts (or prop and Sim); stop its hero here, set it up in Settings, Account groups' : '');
  const noHome = id => (V3 && typeof V3.noHome === 'function' ? V3.noHome(id) || '' : '');
  const praetorian = !!(V3 && V3.personal === true);
  /* 1.52.0 (Legion's trader desk): the same desk behind the gate turned round (AgentCore.legionLink): its name in every line,
     groups offered where its gate allows them, Assign hero and Clear stand-down there. o.keys false: the copilot keys never
     reach this copy (the page's Praetorian desk answers them where its tab is shown) */
  const gated = praetorian || !!(V3 && typeof V3.accountOk === 'function');
  const tabName = gated && V3 && typeof V3.name === 'string' && V3.name ? V3.name : 'Praetorian';
  const cid = () => 'ag' + (++S.cidSeq).toString(36) + Math.random().toString(36).slice(2, 6);
  function lost() {
    if (claiming) { claimSeq++; claiming = null; }             // the claimer says so itself (its lost); nothing is armed
    S.signedIn = false; S.trading = null; S.orders.clear(); ledger.clear(); unclaimed.clear(); riskKeys.clear();
    agents.clear(); feed.clear();
    for (const p of props.clear()) { const x = cards.get(keyOf(p.agent, p.id)); if (x) removeCard(x); }
    botProps.clear();
    S.pending.clear();
    render();
  }
  function onMessage(m) {
    switch (m && m.type) {
      case 'hello':
        S.version = typeof m.version === 'string' ? m.version : '';
        S.instruments = {};
        for (const i of m.instruments || []) if (i && i.root) S.instruments[i.root] = i;
        S.v3 = Array.isArray(m.features) && m.features.includes('v3');
        render(); return;
      case 'trading': S.trading = m; S.signedIn = !!m.enabled; render(); return;
      case 'accounts': S.accounts = m; renderPanel(); renderLive(); return;
      case 'bot': S.bot = m; return;
      case 'botProposal': botProps.update(m); renderOthers(); return;   // counted under the proposal while the tab is shown
      case 'copier': S.copier = m; return;
      case 'agentStandDowns': S.standDowns = m; renderBoard(); return;   // 1.29.0 (ChartBridge 0.6.2): every stand-down in force, a hero not connected too
      case 'groups': S.groups = m; renderPanel(); return;   // 1.27.0: the picker's groups (ChartBridge 0.6.0); 1.28.0: the board's too (renderPanel draws it)
      case 'agent': onAgent(m); if (H.job && m.agent === H.job.agent) jobStep(); if (B.job && m.agent === B.job.agent) assignTick(); if (B.start && m.agent === B.start.agent) startTick(); return;
      case 'agentProposal': onProposal(m); return;
      case 'agentPlan': if (feed.plan(m)) { firePlan(m); renderFeed(); renderStrip(); renderLive(); } return;
      case 'agentNote': if (feed.note(m)) { renderFeed(); renderLive(); } return;
      case 'orders': S.orders.clear(); for (const x of m.list || []) noteOrder(x); reclaim(); renderChartLines(); renderPanel(); renderLive(); return;
      case 'order': noteOrder(m); reclaim(); renderChartLines(); renderPanel(); renderLive(); return;
      case 'exec': onExec(m); return;
      case 'execs': for (const x of m.list || []) onExec(x, true); renderTrips(); renderFeed(); renderLive(); return;
      case 'reject': onReject(m); return;
      case 'status': onStatus(m); return;
      case 'linkMove':   // 1.52.0 (round 2, F7): the page's own link: a move kept until Shadow was not made, said, never silent
        if (typeof m.agent === 'string' && typeof m.text === 'string') { notice({ kind: 'account', level: 'amber', text: m.text }); if (m.agent === S.chosen) put(q('[data-k="acctWhy"]'), 'textContent', m.text); }
        return;
    }
  }

  /* ---------------- the agents */
  const cur = () => agents.get(S.chosen);
  function onAgent(m) {
    const r = agents.update(m);
    if (!r) return;
    const want = AC.pickAgent(agents.ids(), S.chosen);
    if (want !== S.chosen) choose(want, true);
    if (r.prev) for (const n of AC.noticesFrom(r.prev, r.next, (p, root) => fmtPx(p, root))) notice(n);
    if (r.prev && (r.prev.account !== m.account)) renderTrips();
    const gid = x => (x && x.group && x.group.id) || '';
    if (r.prev && gid(r.prev) !== gid(m)) delete H.pick[m.agent];   // 1.28.0: a new group: its default hero is preselected again
    /* a flat exit this window saw: the light shows how it went, then goes back to the tracker */
    const qa = r.prev && r.prev.position && isNum(r.prev.position.qty) ? r.prev.position.qty : 0, qb = m.position && isNum(m.position.qty) ? m.position.qty : 0;
    if (qa && !qb) {
      const list = S.exits.get(m.agent) || [];
      list.push({ at: Date.now(), pnl: isNum(r.prev.pnlToday) && isNum(m.pnlToday) ? Math.round((m.pnlToday - r.prev.pnlToday) * 100) / 100 : null });
      S.exits.set(m.agent, list.slice(-20));
    }
    render();
  }
  function choose(id, quiet) {
    if (S.chosen === id) return;
    H.ask = null;                                  // the Off question is for the agent it was asked about only
    S.chosen = id; S.othersQuiet = true; S.rulesEdit = false; S.acctEdit = false; S.acctAsk = ''; S.killConfirm = 0; S.autoConfirm = 0; S.drawer = ''; S.lightSig = '';
    for (const k of ['rulesWhy', 'acctWhy']) put(q('[data-k="' + k + '"]'), 'textContent', '');
    writeJson(K.chosen, id);
    placeCards();
    seenNow();
    if (!quiet) render();
  }

  /* ---------------- the agents' own orders and fills: `by: "agent:<id>"` (AgentCore.isAgentMark); a fill is claimed against
     those orders' filled contracts (BotCore.botFillLedger with the agent's mark), kept for the trading day on this PC */
  const ledgers = new Map();
  const ledgerOf = id => { if (!ledgers.has(id)) ledgers.set(id, BC.botFillLedger(AC.isAgentMark)); return ledgers.get(id); };
  const ledger = { clear: () => ledgers.clear() };
  const unclaimed = new Map();
  function noteOrder(x) {
    if (!x || typeof x.id !== 'string') return;
    const id = AC.agentOfOrder(x), a = id ? agents.get(id) : null;
    if (a) ledgerOf(id).order(x, a);
    if (a && x.role === 'entry') keepRisk(x, id);
    if (id && (x.state === 'working' || x.state === 'partFilled')) S.orders.set(x.id, x); else S.orders.delete(x.id);
  }
  function reclaim() { let any = false; for (const f of [...unclaimed.values()]) if (claim(f)) { unclaimed.delete(f.id); keepFill(f); any = true; } if (any) { renderTrips(); renderFeed(); renderLive(); } }
  function claim(f) {
    for (const a of agents.list()) if (ledgerOf(a.agent).claim(f)) {
      const oid = ledgerOf(a.agent).orderOf(f.id);
      f.agent = a.agent; f.riskKey = oid && riskKeys.has(oid) ? riskKeys.get(oid) : '';   // his entry's risk key; '' for any other order
      return true;
    }
    return false;
  }
  function onExec(f, quiet) {
    if (!f || typeof f.id !== 'string') return;
    if (!claim(f)) { unclaimed.set(f.id, f); if (unclaimed.size > 500) unclaimed.delete(unclaimed.keys().next().value); return; }
    keepFill(f);
    if (!quiet) { renderTrips(); renderFeed(); renderLive(); }
  }
  function fillsDay() { const v = readJson(K.fills), day = BC.tradeDay(Date.now()); return v && v.day === day && Array.isArray(v.list) ? v : { day, list: [] }; }
  function keepFill(f) {
    const v = fillsDay();
    if (v.list.some(x => x.id === f.id)) return;
    v.list.push({ id: f.id, agent: f.agent, side: f.side, qty: f.qty, p: f.p, t: f.t, u: isNum(f.u) ? f.u : null, root: f.root, account: f.account, key: f.riskKey || null });
    if (v.list.length > 400) v.list.splice(0, v.list.length - 400);
    writeJson(K.fills, v);
  }
  /* Layout 5: the risk of each of his entries, from the plan it came from (AgentCore.entryRisk: each plan's own riskDollars),
     kept for the trading day on this PC (live-agent-risk-v1: a filled entry is not sent again after a reload); his trades in R
     (AgentCore.tradesR) and his heat (AgentCore.heatNow) are worked out from it. Not known: "not reported", never estimated.
     A fill's own `order` is NinjaTrader's OrderId, never the page's (nt8/PROTOCOL.md), so a fill is linked to his entry the way
     the bot's are: the ledger claims it against that order's filled contracts and says which page order it was (orderOf).
     The page's order ids ("o12") start over when NinjaTrader restarts, so an entry's risk is kept under a key of its own:
     account, page order id and the moment this page first saw it (riskKeys, in memory, cleared when ChartBridge goes away), so
     an old risk is never handed to a new order of the same id (review of 84893d0). */
  const riskKeys = new Map();                  // page order id -> its risk key, for this connection
  function riskKeyOf(o) {
    if (!riskKeys.has(o.id)) riskKeys.set(o.id, [o.account || '', o.id, Date.now()].join('|'));
    return riskKeys.get(o.id);
  }
  function risksDay() { const v = readJson(K.risk), day = BC.tradeDay(Date.now()); return v && v.day === day && v.map && typeof v.map === 'object' ? v : { day, map: {} }; }
  function keepRisk(o, agent) {
    const key = riskKeyOf(o), v = risksDay();
    if (v.map[key]) return;
    const plans = feed.items(agent, 'all').filter(x => x.type === 'plan').map(x => x.m), risk = AC.entryRisk(o, plans);
    if (risk === null) return;
    v.map[key] = { risk, qty: o.qty, agent };
    const ids = Object.keys(v.map); if (ids.length > 400) for (const k of ids.slice(0, ids.length - 400)) delete v.map[k];
    writeJson(K.risk, v);
  }
  function rNow(a, fills, risks) { return AC.tradesR((fills || fillsDay()).list.filter(x => x.agent === a.agent), (risks || risksDay()).map, pointValue); }
  function trips() { const a = cur(); if (!a) return []; return BC.trips(fillsDay().list.filter(x => x.agent === a.agent && x.root === S.chartRoot).sort((x, y) => x.t - y.t)); }
  /* the agent's fills today and its closed trades, on the clock (each fill's `u`, UTC ms), for the stream and the trail */
  const pointValue = r => (S.instruments[r] && +S.instruments[r].pointValue > 0 ? +S.instruments[r].pointValue : 0);
  function dayTrades(id, day) {
    const fills = (day || fillsDay()).list.filter(x => x.agent === id && isNum(x.u)), exits = [];
    for (const r of [...new Set(fills.map(f => f.root))]) {
      const list = fills.filter(f => f.root === r).map(f => Object.assign({}, f, { t: f.u })).sort((x, y) => x.t - y.t);
      for (const t of BC.trips(list)) {
        if (t.tOut === null) continue;
        const pv = pointValue(r);
        exits.push({ root: r, dir: t.dir, qty: t.qty, pIn: t.pIn, pOut: t.pOut, tIn: t.tIn, tOut: t.tOut, at: t.tOut, pnl: pv ? Math.round((t.pOut - t.pIn) * t.dir * t.qty * pv * 100) / 100 : null });
      }
    }
    return { fills, exits };
  }

  /* 1.36.0, read only: one agent's glance for the Agents strip (see the desk's glance below); fills and risks: the day's, read once by the caller */
  function glanceOf(id, fills, risks) {
    const a = agents.get(id);
    if (!a) return null;
    const stream = streamRows(a).slice(0, 12).map(r => ({ key: r.key, at: r.at, time: AC.etClockSec(r.at), tag: AC.rowTone(r).tag, text: rowText(r), full: r.type === 'note' ? r.m.text : rowText(r) }));
    const t = dayTrades(id, fills), rr = rNow(a, fills, risks), pos = a.position && isNum(a.position.qty) && a.position.qty ? a.position : null;
    let sinceText = '', sinceAt = null;
    if (pos) {
      const list = fills.list.filter(x => x.agent === id && x.root === pos.root && isNum(x.u)).map(f => Object.assign({}, f, { t: f.u })).sort((x, y) => x.t - y.t);
      const open = BC.trips(list).find(x => x.tOut === null);
      if (open && isNum(open.tIn)) { sinceText = AC.etClockSec(open.tIn); sinceAt = open.tIn; }   // 1.38.0: sinceAt (ms) places the Drone sky's tether
    }
    const op = pos ? rr.open.find(x => x.root === pos.root) : null;
    const orders = [...S.orders.values()].filter(o => AC.isAgentMark(o, a) && (o.state === 'working' || o.state === 'partFilled'))
      .map(o => ({ role: o.role === 'stop' || o.role === 'target' ? o.role : 'entry', side: o.side, kind: typeof o.kind === 'string' ? o.kind : '', price: isNum(o.price) ? o.price : null, qty: isNum(o.qty) ? o.qty : null, root: o.root }));
    const h = helperOf(id);
    return { agent: Object.assign({}, a), stream, exits: t.exits.map(e => ({ pnl: e.pnl, at: e.at })), totalR: rr.total, openRisk: op && isNum(op.risk) ? op.risk : null, sinceText, sinceAt,
      orders, spend: h && h.spend ? { session: h.spend.session, overall: h.spend.overall } : null, helperOn: !!(h && h.on) };
  }

  /* ---------------- proposals: a card only in the tab, for the agent shown; counted everywhere else */
  const cards = new Map();                     // agent|id -> { inline, p, shownAt, ended }
  const botProps = BC.createProposals();       // the bot's, only to count them under the proposal (live/bot.js shows and answers them)
  const keyOf = (a, id) => a + '|' + id;
  function onProposal(p) {
    const r = props.update(p);
    if (r.act === 'show') { showProposal(r.p); renderChartLines(); }
    else if (r.act === 'update') { const x = cards.get(keyOf(p.agent, p.id)); if (x) x.p = p; else showProposal(p); }
    else if (r.act === 'end') endProposal(r.p, r.why);
    renderPanel(); renderFeed(); renderLive(); renderOthers();
  }
  const sideWord = s => (s === 'buy' ? 'Buy' : s === 'sell' ? 'Sell' : '');
  const tickOf = r => { const i = S.instruments[r]; return i && +i.tick > 0 ? +i.tick : 0.25; };
  const decOf = r => { const s = String(tickOf(r)), i = s.indexOf('.'); return i < 0 ? 0 : Math.min(6, s.length - i - 1); };
  const fmtPx = (p, r) => (isNum(p) ? p.toFixed(decOf(r || 'MNQ')).replace(/\B(?=(\d{3})+(?!\d))/g, ',') : '-');
  const markHtml = (m, parity) => (m ? '<span class="bt-acct ag-mark ' + (m === 'LIVE' ? 'live' : 'sim') + '"' + (parity ? ' data-parity="' + parity + '"' : '') + ' data-no-motion>' + esc(m) + '</span>' : '');
  const confHtml = c => (isNum(c) ? '<span class="ag-cm" data-parity="P07 P07-conf"><span class="ag-meter"><b style="width:' + Math.max(0, Math.min(100, c * 100)).toFixed(0) + '%"></b></span><span class="mono">' + c.toFixed(2) + '</span></span>' : '-');
  function entryText(p) {
    const r = p.root;
    return p.kind === 'stopLimit' ? 'stop-limit ' + fmtPx(p.price, r) + ', limit ' + fmtPx(p.limitPrice, r) : 'limit ' + fmtPx(p.price, r);
  }
  function propHtml(p) {
    const a = agents.get(p.agent) || { agent: p.agent }, r = p.root, lp = AC.legPrices(p, tickOf(r));
    const acc = { name: p.group && p.group.name ? 'Group ' + p.group.name : p.account || AC.agentAccount(a).name, mark: AC.accountMark(p.sim) };   // no sim: LIVE, as an unknown account anywhere; 1.27.0: a group's proposal names the group
    const kc = k => (k ? ' <span class="bt-keycap" data-parity="K02">' + esc(k) + '</span>' : '');
    /* Layout 5: the head (who, his account's mark), the big line, setup and confidence, stop, target, risk, open until and the
       account (a label over each figure), his reason; the foot: ChartBridge's words and the countdown, then Accept and Reject */
    return '<div class="ag-prop-h"><span class="ag-ttl" data-parity="P04 P04-name" title="Copilot proposal from ' + esc(AC.agentName(a)) + '">' + esc(AC.agentName(a)) + '</span><span class="ag-lbl ag-id" data-parity="P04 P04-id">' + esc(p.agent) + '</span>' + markHtml(acc.mark, 'P04 P04-mark') + '</div>' +
      '<div class="ag-prop-big mono" data-parity="P06"><span class="' + (p.side === 'buy' ? 'pos' : 'neg') + '">' + sideWord(p.side) + ' ' + esc(p.qty) + ' ' + esc(r) + '</span> <span class="ag-soft">' + esc(entryText(p)) + '</span></div>' +
      '<div class="ag-prop-setup"><span class="ag-chip" data-parity="P07 P07-setup">' + esc(p.setup || 'no setup name') + '</span><span class="ag-lbl">confidence</span>' + confHtml(p.confidence) + '</div>' +
      '<div class="ag-pfacts">' +
        '<div><span>Stop</span><span data-parity="P09">' + esc(p.stopTicks) + ' ticks' + (lp.stop !== null ? ' (' + fmtPx(lp.stop, r) + ')' : '') + '</span></div>' +
        '<div><span>Target</span><span data-parity="P10">' + esc(p.targetTicks) + ' ticks' + (lp.target !== null ? ' (' + fmtPx(lp.target, r) + ')' : '') + '</span></div>' +
        '<div><span>Risk</span><span data-parity="P11">' + esc(AC.fmtUsd(p.riskDollars).replace(/^\+/, '') || '-') + (isNum(p.stopTicks) && isNum(p.targetTicks) && p.stopTicks ? ', reward ' + (p.targetTicks / p.stopTicks).toFixed(2) + ' to 1' : '') + '</span></div>' +
        '<div><span>Open until</span><span data-parity="P12">' + (isNum(p.expiresAt) ? esc(AC.etClockSec(p.expiresAt)) + ' ET' : '-') + '</span></div>' +
        '<div class="ag-wide"><span>Account</span><span data-parity="P13">' + esc(acc.name) + ' ' + markHtml(acc.mark) + '</span></div></div>' +
      '<div class="ag-quote" data-parity="P08">' + esc(p.reason || '') + '</div>' +
      /* the foot: ChartBridge's words (a refusal, the last 5 s, "Waiting for ChartBridge") and the countdown right above Accept and
         Reject, so all stay in sight together while the proposal's words scroll (the foot is sticky in the tab) */
      '<div class="ag-prop-foot"><div class="ag-prop-msgrow"><div class="ag-prop-msg" data-k="msg" data-parity="P14" role="status"></div><span class="ag-prop-cd"><span class="ag-lbl" title="Open until the plan\'s own expiry">ends in</span> <span class="mono ag-cd" data-k="cd" data-parity="P05">-</span></span></div>' +
      '<div class="ag-prop-btns"><button type="button" class="ag-acc" data-agans="accept" data-no-motion data-parity="P15">Accept' + kc(S.keys.accept) + '</button><button type="button" class="ag-rej" data-agans="reject" data-no-motion data-parity="P16">Reject' + kc(S.keys.reject) + '</button></div></div>';
  }
  function makeCard(p) {
    const el = document.createElement('div');
    el.className = 'ag-prop inline';
    el.dataset.agent = p.agent; el.dataset.id = p.id; el.dataset.parity = 'P03';
    el.setAttribute('role', 'alertdialog');
    el.setAttribute('data-no-motion', '');
    el.setAttribute('aria-label', 'Copilot proposal from ' + AC.agentName(agents.get(p.agent) || { agent: p.agent }) + ': ' + sideWord(p.side) + ' ' + p.qty + ' ' + p.root);
    el.innerHTML = propHtml(p);
    return el;
  }
  function showProposal(p) {
    const k = keyOf(p.agent, p.id);
    if (cards.has(k)) return;
    const x = { inline: makeCard(p), p, shownAt: Date.now(), ended: false };
    for (const y of [...cards.values()]) if (y.p.agent === p.agent && y.ended) removeCard(y);   // its agent's ended ones make way
    cards.set(k, x);
    placeCards();
    if (p.agent === S.chosen && q('[data-k="slot"]')) q('[data-k="slot"]').scrollTop = 0;   // the new proposal from its top
    seenNow();
    tick();
  }
  /* Each card in its place (Anthony, 2026-10-08): the agent shown in the tab has its proposals in the tab's slot, a box of a
     fixed height at the top of the proposal panel, reserved whenever the tab is shown ("None open" in it when it is empty),
     so its arrival, ending and going move nothing and its Accept and Reject are always in sight. No other proposal shows on
     the tab as a card: the corner (the Bot tab's, with the bot's proposals, or this window's own) is hidden while the tab is
     shown (hideBox), and one line of a fixed height under the slot counts what is open elsewhere, each name a link to the
     tab where it is answered (renderOthers). Off the tab no agent's proposal is a card anywhere (the re-review of c47a8a1:
     two agents' cards and the bot's ran the corner over the top bar): one line in the corner counts them, each name opening
     the tab on that agent, and the copilot keys answer an agent's proposal only in the tab. The slot is written only when
     its cards changed: a button taken out of the page loses its focus and a press held on it (review of fc3101a). */
  const mineNow = () => [...cards.values()].filter(x => x.p.agent === S.chosen);
  /* "None open" in the slot while the shown agent has nothing there (the slot keeps its height either way) */
  function placeEmpty() { put(q('[data-k="pempty"]'), 'hidden', !!q('[data-k="plist"] .ag-prop')); }
  function placeCards() {
    setTimeout(placeDrawer, 0);                                // a proposal came or went: the drawer keeps clear of it (setTimeout passes no argument)
    const list = q('[data-k="plist"]');
    const mine = mineNow(), want = mine.map(x => x.inline);
    if (list && (list.children.length !== want.length || want.some((el, i) => list.children[i] !== el))) list.replaceChildren(...want);
    const n = mine.filter(x => !x.ended).length;
    put(q('[data-k="propCount"]'), 'textContent', n ? n + ' open' : '');
    hideBox(); placeEmpty(); renderOthers();
  }
  /* the Bot tab's corner, hidden while the tab is shown: no proposal but the shown agent's is a card on the tab. While agents
     are known (and the tab is not shown) the corner keeps the room of the agents' line under it (agent.css body.ag-agents),
     so that line coming and going moves none of the bot's cards. */
  function hideBox() {
    if (propBox) tog(propBox, 'ag-hide', !!(S.shown && view));
    if (cornerLine) tog(document.body, 'ag-agents', agents.size() > 0 && !S.shown);
  }
  /* The line under the slot: how many proposals are open elsewhere, by whose ("Bot: 1 proposal · Second Demo: 2"), each name a
     button to where they are answered (the Bot tab; another agent in this tab). It keeps its one line's height with nothing
     open ("No other proposals"), has no Accept or Reject, and never moves: a count that rises is marked at once, still, for
     8 s (R3: no motion). */
  const UP_MS = 8000;
  const lineIn = { up: new Map(), last: new Map() }, lineOut = { up: new Map(), last: new Map() };   // the tab's line, the corner's
  let othersTimer = 0;
  /* open proposals by whose: the bot's (with `bot`), then each agent's but `but`'s, in the agents' order */
  function openCounts(bot, but) {
    const out = [], by = new Map();
    if (bot && BC.botSwitchOn(S.trading)) { const n = botProps.open().length; if (n) out.push({ key: 'bot', name: 'Bot', n }); }
    for (const x of cards.values()) if (!x.ended && x.p.agent !== but) by.set(x.p.agent, (by.get(x.p.agent) || 0) + 1);
    for (const id of [...agents.ids().filter(i => by.has(i)), ...[...by.keys()].filter(i => !agents.get(i))]) out.push({ key: 'agent:' + id, id, name: AC.agentName(agents.get(id) || { agent: id }), n: by.get(id) });
    return out;
  }
  const otherCounts = () => openCounts(true, S.chosen);
  /* a line's words: "Name: 1 proposal · Name: 2", each name a button (data-goto), a risen count marked (st: its counts) */
  function lineHtml(list, st, now, quiet, title) {
    const seen = new Set(list.map(x => x.key));
    for (const x of list) { if (!quiet && x.n > (st.last.get(x.key) || 0)) st.up.set(x.key, now + UP_MS); st.last.set(x.key, x.n); }
    for (const k of [...st.last.keys()]) if (!seen.has(k)) { st.last.delete(k); st.up.delete(k); }
    if (quiet) st.up.clear();
    const bot = typeof o.openBot === 'function';
    return list.map((x, i) => {
      const up = (st.up.get(x.key) || 0) > now;
      const name = x.key === 'bot' && !bot ? '<span class="ag-oname" data-parity="O02" title="Answered on the Bot tab of the workspace">' + esc(x.name) + '</span>'
        : '<button type="button" class="ag-olink" data-goto="' + esc(x.key) + '" data-parity="O02" title="' + esc(title(x)) + '">' + esc(x.name) + '</button>';
      return '<span class="ag-oitem' + (up ? ' up' : '') + '"' + (up ? ' data-parity="O03"' : '') + ' data-key="' + esc(x.key) + '" data-n="' + x.n + '">' + name + ': <span class="mono">' + x.n + '</span>' + (i ? '' : x.n === 1 ? ' proposal' : ' proposals') + '</span>';
    }).join('<span class="ag-osep" aria-hidden="true"> · </span>');
  }
  /* write a line, keeping the focus on its name if it had it */
  function writeLine(el, html) {
    const had = el.contains(document.activeElement) && document.activeElement.dataset ? document.activeElement.dataset.goto : '';
    setHtml(el, html);
    if (had) { const b = el.querySelector('[data-goto="' + CSS.escape(had) + '"]'); if (b && document.activeElement !== b) b.focus({ preventScroll: true }); }
  }
  function renderOthers() {
    if (!view) return;
    clearTimeout(othersTimer); othersTimer = 0;
    const now = Date.now(), quiet = !!S.othersQuiet, list = otherCounts();
    S.othersQuiet = false;
    const html = lineHtml(list, lineIn, now, quiet, x => (x.key === 'bot' ? 'Open the Bot tab: its proposals are answered there' : 'Show ' + x.name + ' in this tab: its proposals are answered here then')) || '<span class="ag-onone">No other proposals</span>';
    for (const el of view.querySelectorAll('[data-k="others"]')) {
      writeLine(el, html);
      put(el, 'hidden', el.dataset.where === 'off' && !list.length);   // the "no agents" card says it only when there is some
    }
    /* the corner's line, off the tab: every agent's open proposals (the bot's are its own cards there) */
    if (cornerLine) {
      const all = openCounts(false, ''), on = !S.shown && all.length > 0;
      writeLine(cornerLine, lineHtml(all, lineOut, now, false, x => 'Open Praetorian on ' + x.name + ' (Legion, Cohorts): its proposals are answered there'));
      put(cornerLine, 'hidden', !on);
    }
    const next = Math.min(...[...lineIn.up.values(), ...lineOut.up.values()].filter(t => t > now));
    if (isFinite(next)) othersTimer = setTimeout(renderOthers, next - now + 20);
  }
  /* a name in a line: the Bot tab (the workspace's), or that agent shown in this tab (the tab opened from the corner) */
  function goTo(key) {
    if (key === 'bot') { if (typeof o.openBot === 'function') o.openBot(); return; }
    const id = key.slice(6);
    if (!key.startsWith('agent:') || !agents.get(id)) return;
    if (S.chosen !== id) { choose(id); unmountChart(); }
    if (typeof o.openAgent === 'function') { o.openAgent(id); return; }   // plan step 3.2: the chart page's copy opens Legion's Praetorian on him
    if (S.shown) render(); else showTab(true);
  }
  if (cornerLine) cornerLine.addEventListener('click', e => { const b = e.target.closest('button[data-goto]'); if (b) goTo(b.dataset.goto); });
  /* agentSeen the moment it shows, in a window Anthony can see (as the Bot tab's botSeen): only in the tab, for the agent
     shown (elsewhere it is only counted); the keys count its time on screen from then */
  function seenNow() {
    if (document.visibilityState === 'hidden' || !S.shown || !view) return;
    if (embedded && !onScreen(view)) return;   // 1.52.0: a folded or hidden copy acknowledges nothing
    const at = Date.now();
    for (const x of cards.values()) {
      if (x.ended || x.p.agent !== S.chosen) continue;
      if (embedded && (!onScreen(x.inline) || !inView(x.inline))) continue;   // round 2, F3: a card scrolled off screen is not seen
      const seen = props.shown(x.p.agent, x.p.id, at);
      if (seen) { x.shownAt = at; sendRaw(seen); }
    }
  }
  document.addEventListener('visibilitychange', seenNow);
  const both = (x, fn) => fn(x.inline);
  function setMsg(x, t) { both(x, el => put(el.querySelector('[data-k="msg"]'), 'textContent', t)); }
  function endProposal(p, why) {
    const x = cards.get(keyOf(p.agent, p.id)), a = agents.get(p.agent);
    const react = isNum(p.seenAt) && isNum(p.answeredAt) ? ' in ' + ((p.answeredAt - p.seenAt) / 1000).toFixed(1) + ' s' : '';
    S.propEnds.push({ agent: p.agent, id: p.id, at: Date.now(), state: why, react, side: p.side, qty: p.qty, root: p.root });
    if (S.propEnds.length > 100) S.propEnds.shift();
    const text = AC.endText(why, AC.agentName(a), p.account);
    notice({ kind: 'proposal', level: why === 'accepted' || why === 'rejected' ? '' : 'amber', text: AC.agentName(a) + ': ' + text });
    renderFeed();
    if (!x) return;
    x.ended = true;
    both(x, el => { el.classList.add('ag-ended'); el.dataset.parity = 'P03 P17'; for (const b of el.querySelectorAll('button')) b.disabled = true; });
    setMsg(x, text);
    setTimeout(() => dropProposal(p.agent, p.id), why === 'accepted' || why === 'rejected' ? 1500 : 3000);
  }
  function dropProposal(agent, id) { const x = cards.get(keyOf(agent, id)); if (x) removeCard(x); }
  function removeCard(x) {
    x.inline.remove(); cards.delete(keyOf(x.p.agent, x.p.id)); placeCards();
  }
  function onCardClick(e) {
    const b = e.target.closest('button[data-agans]'); if (!b) return;
    const card = b.closest('.ag-prop');
    if (card) answer(card.dataset.agent, card.dataset.id, b.dataset.agans);
  }
  if (view) view.addEventListener('click', onCardClick);
  function answer(agent, id, ans) {
    const x = cards.get(keyOf(agent, id));
    if (!x || x.ended) return false;
    const c = cid(), r = props.answer(agent, id, ans, Date.now(), c);
    if (r.error) { setMsg(x, r.error); return false; }
    const no = refusal(r.msg);
    if (no) { props.refused(agent, id); setMsg(x, no); return false; }   // 1.51.0: said as it is, never as "not connected"
    if (!sendRaw(r.msg)) { props.refused(agent, id); setMsg(x, 'Not sent: not connected to ChartBridge.'); return false; }
    S.pending.set(c, { kind: 'answer', agent, id });
    both(x, el => { for (const btn of el.querySelectorAll('button')) btn.disabled = true; });
    setMsg(x, (ans === 'accept' ? 'Accept' : 'Reject') + ' sent. Waiting for ChartBridge.');
    renderLive();
    return true;
  }
  /* the countdowns, twice a second while a proposal is shown; Accept closes 5 s before expiresAt */
  let timer = 0;
  function tick() {
    clearTimeout(timer); timer = 0;
    if (!cards.size && !(S.killConfirm > Date.now()) && !(S.autoConfirm > Date.now())) return;
    const now = Date.now();
    for (const x of cards.values()) {
      if (x.ended) continue;
      const cd = AC.countdown(x.p.expiresAt, now), answered = props.answered(x.p.agent, x.p.id);
      both(x, el => {
        const t = el.querySelector('[data-k="cd"]');
        put(t, 'textContent', cd.text); tog(t, 'late', cd.ms !== null && cd.ms < 60000);
        const acc = el.querySelector('[data-agans="accept"]');
        if (!answered) put(acc, 'disabled', cd.late);
      });
      if (cd.late && !answered) setMsg(x, cd.over ? 'Expired: waiting for ChartBridge to close it.' : 'Under 5 s left: too late to accept. Reject still goes.');
    }
    timer = setTimeout(tick, 500);
  }
  /* one handler for the copilot key across the Bot tab and every agent (AgentCore.copilotRouter): the oldest open proposal */
  const ROUTER = AC.copilotRouter(document);
  /* the router's view of this tab: only while the tab is shown (an agent's proposal is a card nowhere else, so off the tab
     the keys answer the bot's alone, as 1.16.0), every proposal not ended (an answered one waiting for ChartBridge stays the
     key's target), and the agent shown: the keys then answer its proposals only, never the bot's or another agent's (not
     shown on the tab); open on its "no agents" card (true), none at all */
  const unroute = o.keys === false ? () => {} : ROUTER.add('agents', { kind: 'agents',
    open: () => (S.shown && view ? [...cards.values()] : []).filter(x => !x.ended).map(x => ({ id: x.p.agent + ':' + x.p.id, agent: x.p.agent, shownAt: x.shownAt, answered: !!props.answered(x.p.agent, x.p.id),
      expiresAt: x.p.expiresAt, answer: ans => answer(x.p.agent, x.p.id, ans) })),
    focus: () => (S.shown && view ? (cur() ? S.chosen : true) : '') });
  function loadKeys() {
    if (typeof o.copilotKeys !== 'function') { S.keys = { accept: '', reject: '', notes: [], from: 'window' }; return; }
    const doc = o.copilotKeys();
    if (!doc) { S.keys = { accept: '', reject: '', notes: [], from: 'none' }; return; }
    S.keys = Object.assign(BC.answerKeys(doc, typeof o.tradingKeys === 'function' ? o.tradingKeys() : {}, window.OrderTicket ? window.OrderTicket.hotkeyRefused : null), { from: 'desk' });
  }

  /* ---------------- refusals and ChartBridge's words */
  function onReject(m) {
    const x = m && m.cid ? S.pending.get(m.cid) : null;
    if (!x) return;
    S.pending.delete(m.cid);
    const why = 'Refused by ChartBridge: ' + (m.reason || '');
    if (x.kind === 'answer') {
      props.refused(x.agent, x.id);
      const c = cards.get(keyOf(x.agent, x.id));
      if (c && !c.ended) { both(c, el => { for (const b of el.querySelectorAll('button')) b.disabled = false; }); setMsg(c, why); }
      renderLive();
    } else if (x.kind === 'rules') rulesWhy(why, 'refused');
    else if (x.kind === 'account') put(q('[data-k="acctWhy"]'), 'textContent', why);
    else if (x.kind === 'mode' || x.kind === 'kill') { modeWhy(why); if (S.board) boardSay(why); }
    else if (x.kind === 'sdClear') boardSay(why + ' The stand-down stays.');   // 1.29.0
    else if (x.kind === 'startShadow') { if (B.start && B.start.cid === m.cid) { B.start = null; B.starting = false; } boardSay(why + ' He was not put in Shadow, so nothing was started.'); }
    else if (x.kind === 'assign') { if (B.job && B.job.cid === m.cid) B.job = null; boardSay(why + ' Nothing was started.'); }
    else if (x.kind === 'flatoff') {
      /* the R12 delta X2: agentFlattenOff refused (the action rate, no such agent, an error): his job ends here, and the line says
         nothing was done; he stays as he is, in the mode ChartBridge last said */
      const id = x.agent || (H.job && H.job.cid === m.cid ? H.job.agent : '');
      if (H.job && H.job.cid === m.cid) { H.job = null; clearTimeout(flatTimer); }
      if (id && !(H.job && H.job.agent === id)) {
        const a = agents.get(id);
        H.lines[id] = 'Refused by ChartBridge: ' + String(m.reason || 'no reason given').replace(/\.+$/, '') + '. Nothing was flattened; he stays on (' + AH.modeWord(a && a.mode) + ').';
      }
      renderPanel();
    }
    else notice({ kind: 'refused', level: 'amber', text: why });
  }
  function onStatus(m) {
    if (!m || typeof m.text !== 'string' || (m.level !== 'info' && document.getElementById('wsAlert'))) return;   // warn and error: the workspace's own line shows them
    const id = AC.statusAgent(m.text, agents.ids());          // "agent <id>" anywhere, in any case (ChartBridge 0.5.0 as built)
    if (id) notice({ kind: 'status', level: m.level === 'error' ? 'red' : m.level === 'warn' ? 'amber' : '', text: m.text });
  }
  function notice(n) {
    if (!agents.size()) return;
    const d = document.createElement('div');
    d.className = 'ag-note' + (n.level ? ' ' + n.level : '');
    d.dataset.parity = 'N01';
    d.setAttribute('role', n.level === 'red' ? 'alert' : 'status');
    d.innerHTML = '<span class="ag-ttl">' + esc({ entry: 'Entry', exit: 'Exit', standDown: 'Stand-down', heartbeat: 'Heartbeat', kill: 'Kill switch', proposal: 'Copilot', status: 'ChartBridge', refused: 'Refused', account: 'Account', mode: 'Mode' }[n.kind] || 'Agent') + '</span><span>' + esc(n.text) + '</span>';
    d.addEventListener('click', () => d.remove());
    notes.prepend(d);
    while (notes.children.length > 4) notes.lastChild.remove();
    setTimeout(() => d.remove(), n.level === 'red' ? 12000 : 6000);
  }

  /* ---------------- drawing */
  function render() {
    const a = cur(), off = !a;
    if (tabBtn) {
      put(tabBtn, 'hidden', S.v3 !== true && !S.shown);           // a ChartBridge that speaks v3 has an Agent tab (it says what it lacks)
      tog(document.body, 'ag-has-tab', !tabBtn.hidden);
      attr(tabBtn, 'aria-pressed', String(S.shown));
      const bad = agents.list().some(x => x.killed || x.standDown || (x.enabled !== false && !x.connected && x.name));
      tog(tabBtn, 'ag-alert', bad);
      tog(tabBtn, 'ag-waiting', !S.shown && [...cards.values()].some(x => !x.ended));
      put(tabBtn.dataset, 'parity', 'W01 W02' + (bad ? ' W02-alert' : '') + (tabBtn.classList.contains('ag-waiting') ? ' W02-waiting' : ''));
      attr(tabBtn, 'title', off ? 'Agents: ' + AC.offText(offCtx()) : 'Praetorian: ' + agents.size() + (agents.size() === 1 ? ' agent' : ' agents'));
    }
    if (view) {
      put(q('[data-k="off"]'), 'hidden', !off); put(q('[data-k="main"]'), 'hidden', off || S.board); put(q('[data-k="board"]'), 'hidden', off || !S.board);
      put(q('[data-k="offText"]'), 'textContent', AC.offText(offCtx()));
      if (off) unmountChart(); else if (S.shown) mountChart();
      if (GRID) GRID.set({ shown: !off && S.shown && !S.board });   // 1.28.0: the board in place of the desk: the grid's loop rests
    }
    placeCards(); placeNotes();
    renderStrip(); renderPanel(); renderFeed(); renderChartLines(); renderLive();
  }
  const offCtx = () => ({ v3: S.v3, version: S.version, trading: S.trading, agents: agents.size() });
  function renderStrip() {
    if (!view) return;
    const a = cur(); if (!a) return;
    const list = agents.list(), pick = q('[data-k="pick"]');
    put(q('[data-k="pickWrap"]'), 'hidden', list.length < 2);
    put(q('[data-k="pickN"]'), 'textContent', list.length + ' agents');
    const opts = list.map(x => '<option value="' + esc(x.agent) + '">' + esc(AC.agentName(x)) + (AC.agentName(x) !== x.agent ? ' (' + esc(x.agent) + ')' : '') + '</option>').join('');
    if (pick.dataset.html !== opts) { pick.dataset.html = opts; pick.innerHTML = opts; }
    put(pick, 'value', S.chosen);
    const m = AC.stripModel(a, S.orders.values(), (p, r) => fmtPx(p, r));
    put(q('[data-k="initials"]'), 'textContent', m.name.replace(/[^A-Za-z0-9 ]/g, '').split(/\s+/).filter(Boolean).map(w => w[0]).join('').slice(0, 2).toUpperCase() || 'AG');
    put(q('[data-k="name"]'), 'textContent', m.name);
    /* DECISION 2026-10-09 v: the header shows his name (a hero's, or the build id of a build that is not a hero); the build
       id and stamp stay in the details (the Build row under Status) */
    const b = q('[data-k="build"]'); put(b, 'textContent', ''); put(b, 'hidden', true);
    put(q('[data-k="buildRow"]'), 'textContent', m.build || '-');
    const conn = q('[data-k="conn"]');
    put(conn, 'className', 'ag-conn ' + (m.state === 'on' ? 'ok' : m.state === 'off' ? 'off' : 'bad'));
    put(q('[data-k="connText"]'), 'textContent', m.connected ? 'CONNECTED · ' + m.beat : a.name ? 'NOT CONNECTED' : 'NO AGENT PROGRAM YET');
    const mc = q('[data-k="modeChip"]'); put(mc, 'textContent', m.mode.toUpperCase()); put(mc, 'className', 'ag-chip ag-mode m-' + (a.mode || ''));
    put(q('[data-k="sAccount"]'), 'textContent', m.account);
    for (const k of ['sMark', 'accountMark']) { const el = q('[data-k="' + k + '"]'); put(el, 'textContent', m.accountMark); put(el, 'className', 'bt-acct ag-mark' + (m.accountMark === 'LIVE' ? ' live' : m.accountMark ? ' sim' : '')); put(el, 'hidden', !m.accountMark); }
    put(q('[data-k="sPos"]'), 'textContent', m.position);
    const ow = q('[data-k="sOwns"]'); put(ow, 'hidden', !m.owns); put(ow, 'textContent', m.owns.toUpperCase());
    const st = q('[data-k="sState"]');
    const stText = m.killed ? 'KILLED' + (m.killedWhen ? ' since ' + m.killedWhen + ' (kept through a restart until you release it)' : '') : m.standDown ? 'STOOD DOWN: ' + m.standDown : '';
    put(st, 'hidden', !stText); put(st, 'textContent', stText); attr(st, 'title', stText || null);
    put(q('[data-k="last"]'), 'textContent', m.last); attr(q('[data-k="last"]'), 'title', m.last);   // one line in the column, the whole of it here
  }
  function renderPanel() {
    shareSync();
    renderBoard();                                // 1.28.0: the board follows the same messages (accounts, groups, the helper)
    if (!view) return;
    const a = cur(); if (!a) return;
    const acc = AC.agentAccount(a), accWord = acc.group ? acc.label : acc.name;   // 1.27.0: a group: Auto needs one seat tradable
    const tradable = acc.group ? AC.groupTradable(S.accounts, S.trading, acc.seats) : AC.accountTradable(S.accounts, S.trading, acc.name), allowed = AC.modesAllowed({ tradable, account: accWord });
    const hb = AH ? AH.modeBlock(helperOf(a.agent), a) : {};    // DECISION w: a build that is not a hero stays in Shadow on Sim (fails closed)
    if (H.job && H.job.agent === a.agent) for (const m of AC.MODES) allowed[m] = { ok: false, why: 'Turning him off (Shadow, Flatten, Off): the mode waits until that ends.' };
    for (const m of ['copilot', 'auto']) if (hb[m] && allowed[m].ok && a.mode !== m) allowed[m] = { ok: false, why: hb[m] };
    /* 1.51.0 (Praetorian): a trader on a prop account, a group or an account the page cannot tell is shown here and can only be
       stopped (its kill switch on, and Off); everything else about it is held back, said in one line (the gate refuses it too) */
    const held = heldWhy(a.agent);
    if (held) for (const m of AC.MODES) allowed[m] = { ok: false, why: 'Held back on ' + tabName + ': ' + held };
    const pw = q('[data-k="prWhy"]'); put(pw, 'hidden', !held); put(pw, 'textContent', held ? 'On ' + tabName + ' this trader can only be stopped (Kill switch, Off): ' + held + '.' : '');
    const now = Date.now();
    for (const btn of q('[data-k="modes"]').children) {
      const m = btn.dataset.mode, x = allowed[m];
      attr(btn, 'aria-pressed', String(a.mode === m));
      put(btn, 'disabled', !x.ok || !S.signedIn);
      attr(btn, 'title', x.ok ? (m === 'auto' ? 'ChartBridge places ' + AC.agentName(a) + '\'s plans on ' + accWord + (acc.mark ? ' (' + acc.mark + ')' : '') + ' by itself, inside its rules' : m === 'copilot' ? 'Each plan is a proposal for ' + accWord + ': you accept or reject it' : 'Plans are shown and logged; nothing is placed') : x.why);
      put(btn, 'textContent', m === 'auto' && claiming && claiming.agent === a.agent ? 'Claiming...' : m === 'auto' && S.autoConfirm > now ? 'Confirm' : AC.MODE_NAME[m]);
    }
    const ma = q('[data-k="modeAcct"]'); put(ma, 'textContent', acc.label + (acc.mark ? ' · ' + acc.mark : ''));
    const why = q('[data-k="modeWhy"]');
    if (claiming && claiming.agent === a.agent && !why.dataset.refused) { put(why, 'hidden', false); put(why, 'textContent', claiming.words); tog(why, 'live', false); }
    else if (!why.dataset.refused) { put(why, 'hidden', !(S.autoConfirm > now)); put(why, 'textContent', S.autoConfirm > now ? 'Click Confirm within 4 s: Auto on ' + accWord + (acc.mark === 'LIVE' ? ', a LIVE account.' : '.') : ''); tog(why, 'live', acc.mark === 'LIVE'); }
    const kill = q('[data-k="kill"]');
    put(kill, 'textContent', a.killed ? (S.killConfirm > now ? 'Release: click again' : 'Kill switch on · Release') : 'Kill switch');
    tog(kill, 'on', !!a.killed); put(kill, 'disabled', !S.signedIn || (!!a.killed && !!held)); attr(kill, 'aria-pressed', String(!!a.killed));   // 1.51.0: on always; the release held back
    put(q('[data-k="status"]'), 'textContent', AC.statusText(a)); attr(q('[data-k="status"]'), 'title', AC.statusText(a));   // one line in the column, the whole of it here
    const beat = q('[data-k="beat"]'); put(beat, 'textContent', AC.beatText(a)); put(beat, 'className', 'mono ' + (!a.connected ? 'neg' : a.lastBeatMs > 2500 ? 'warn' : 'pos'));
    put(q('[data-k="account"]'), 'textContent', acc.label);
    renderRoom(a);
    renderHelper(a);
    const work = AC.workingEntries(S.orders.values(), a).length > 0, open = props.open(a.agent).length;
    const can = AC.rulesChangeable(a, { workingEntry: work, openProposals: open });
    put(q('[data-k="acctOpen"]'), 'disabled', !S.signedIn || !can.ok || (!!held && !noHome(a.agent)));   // 1.52.0: no home: None only
    attr(q('[data-k="acctOpen"]'), 'title', can.ok ? 'Any account ChartBridge says is tradable, except the bot\'s, the copier\'s and another agent\'s; only while the agent is flat' : can.why.replace('change its rules', 'choose its account'));
    /* the 0.5.2 re-review: the question names the mode the agent had when it opened, and is never redrawn with another one; the
       mode changed meanwhile (another page): it closes with a note, nothing sent, and Set asks again */
    if (S.acctAsk) { const stale = AC.askStale(S.acctAskMode, a); if (stale) { S.acctAsk = ''; S.acctAskMode = ''; put(q('[data-k="acctWhy"]'), 'textContent', stale); } }
    put(q('[data-k="acctEdit"]'), 'hidden', !S.acctEdit || !!S.acctAsk);
    put(q('[data-k="acctAsk"]'), 'hidden', !S.acctAsk);
    if (S.acctAsk) put(q('[data-k="acctAskText"]'), 'textContent', AC.liveQuestion(Object.assign({}, a, { mode: gated ? 'shadow' : S.acctAskMode }), S.acctAsk, choicesFor(a).find(x => x.value === S.acctAsk)));   // 1.52.0: gated, a move goes in Shadow   // keepMode: the mode this question names; 1.27.0: a group names its LIVE members
    setHtml(q('[data-k="rules"]'), AC.rulesLines(a.rules).map(([k, v]) => '<span>' + esc(k) + '</span><span class="mono">' + esc(v) + '</span>').join('') || '<span>Rules</span><span>not known yet</span>');
    /* ChartBridge 0.5.4 (DECISION 2026-10-10 ag): in a trade, or with an entry or a proposal open, the window alone may change */
    const ce = AC.rulesEditable(a, { workingEntry: work, openProposals: open, version: S.version });
    const ro = q('[data-k="rulesOpen"]');
    put(ro, 'disabled', !S.signedIn || !ce.ok || !!held);
    put(ro, 'textContent', ce.windowOnly ? 'Change the window' : 'Change the rules');
    attr(ro, 'title', ce.ok ? (ce.windowOnly ? ce.why : 'Every rule while the agent is flat with no working entry and no open proposal; the window at any time') : ce.why);
    if (S.rulesEdit && S.rulesWindowOnly !== ce.windowOnly) { S.rulesEdit = false; S.rulesAsk = null; }   // flat or not changed under the open form: open it again
    put(q('[data-k="rulesEdit"]'), 'hidden', !S.rulesEdit || !!S.rulesAsk);
    put(q('[data-k="rulesAsk"]'), 'hidden', !S.rulesAsk);
    if (S.rulesAsk) put(q('[data-k="rulesAskText"]'), 'textContent', S.rulesAsk.ask);
    /* why the rules cannot change now, at the card's foot (written here: data-auto), unless ChartBridge's own words are there */
    const rw = q('[data-k="rulesWhy"]');
    if (!ce.ok || ce.windowOnly) {
      if (!ce.ok && S.rulesEdit) S.rulesEdit = false, put(q('[data-k="rulesEdit"]'), 'hidden', true);
      if (rw.dataset.kind !== 'refused') { put(rw, 'textContent', ce.why); rw.dataset.kind = 'auto'; }
    } else if (rw.dataset.kind === 'auto') { put(rw, 'textContent', ''); rw.dataset.kind = ''; }
    put(ro, 'hidden', S.rulesEdit);                             // the form has its own Set and Cancel
    rulesMore();
  }
  const servedRoots = () => AC.RULE_ROOTS.filter(r => S.instruments[r] && !S.instruments[r].quoteOnly);

  /* ---------------- On/Off, spend and the picker: the PC helper (Bot-Lab manrae/helper.py) on localhost:8767, behind this
     page's PIN unlock (AgentHelper). It never sends an order or a Flatten: Flatten-and-off is ChartBridge's agentFlattenOff, or on an
     older ChartBridge Shadow and a flatten by hand, then Off (the R12 delta: the page's own Flatten, o.flatten, is gone) */
  const HC = AH && typeof fetch === 'function' ? AH.createClient({ fetch: (u, i) => fetch(u, i), headers: () => (typeof o.headers === 'function' ? o.headers() : {}) }) : null;
  function helperOf(id) { return H.status && H.status.agents ? H.status.agents[id] || null : null; }
  /* the group he trades as the groups message has it (its Type and default hero), or null */
  function groupOf(a) { const id = a && a.group && a.group.id; return id && S.groups && Array.isArray(S.groups.list) ? S.groups.list.find(g => g && g.id === id) || null : null; }
  async function pollHelper() {
    if (!HC || !S.shown) return;
    const r = await HC.status();
    /* 1.29.1: one miss (a timeout, no connection, a 5xx) keeps the last good answer for one poll; the second in a row is down.
       401, 403, 400, 409 and every good answer are taken as they come, as before */
    const st = AH.pollStep(H, r, Date.now());
    H.reach = st.reach; H.status = st.status; H.why = st.why; H.okAt = st.okAt; H.misses = st.misses; H.slow = st.slow;
    /* round 5, S1: a failed Off's hold ends when the helper itself says he is off and not running (done from another window) */
    if (AH.holdClears(H.hold, H.holdFailed, st.reach, helperOf(H.hold))) { H.hold = ''; H.holdFailed = false; shareSync(); }
    renderPanel();
  }
  /* asked every few seconds while the tab is shown (a timeout set again each time: no interval on this page) */
  let helperTimer = 0;
  function helperLoop() { clearTimeout(helperTimer); if (!HC) return; helperTimer = setTimeout(() => { pollHelper().then(helperLoop, helperLoop); }, AH.POLL_MS); }
  helperLoop();
  /* 1.29.1: the reach for a check that starts something (Assign hero's free slot): 'slow' in the missed-poll grace, so an old
     answer never passes it */
  function helperReach() { return H.slow ? 'slow' : H.reach; }
  const SLOW_SENT = 'The PC helper is slow to answer: nothing was sent. Try again in a moment.';
  function helperSay(t) { H.said = t || ''; H.saidAt = Date.now(); }
  function renderHelper(a) {
    const sec = q('[data-k="hSec"]'); if (!sec) return;
    put(sec, 'hidden', !HC);
    if (!HC) return;
    const h = helperOf(a.agent), reach = H.reach === 'ok' && !h ? 'none' : H.reach, mine = H.job && H.job.agent === a.agent;
    /* 1.28.0 (SPEC CE-1 piece 3): on a group, every hero listed with its tier fit for the group's Type, and the group's default
       hero preselected (the picker stays: he can pick another) */
    const grp = groupOf(a), rows = AH.pickerRows(H.status, a.mode, a.sim, grp ? { accountType: grp.accountType || '' } : undefined), sel = q('[data-k="hPick"]');
    const want = AH.preselect(rows, H.pick[a.agent], h, grp && grp.hero);
    const opts = rows.map(r => '<option value="' + esc(r.build) + '" title="' + esc(r.title) + '">' + esc(r.label) + '</option>').join('') ||
      '<option value="">' + (H.reach === 'ok' ? 'No build to offer' : '-') + '</option>';
    if (sel.dataset.html !== opts) { sel.dataset.html = opts; sel.innerHTML = opts; }
    if (rows.some(r => r.build === want)) put(sel, 'value', want);
    const running = !!(h && h.running);
    put(sel, 'disabled', !h || running || H.busy || mine);
    attr(sel, 'title', running ? 'Turn him Off to change the build' : null);
    const selRow = rows.find(r => r.build === sel.value);
    put(q('[data-k="hNote"]'), 'textContent', H.reach === 'ok' ? (H.slow ? AH.SLOW_TEXT : (selRow && selRow.warn) || AH.pickerNote(H.status, a.mode, a.sim)) : '');
    const on = !!(h && h.on), asking = !!(H.ask && H.ask.agent === a.agent);
    for (const b of q('[data-k="hBtns"]').children) {
      const isOn = b.dataset.onoff === 'on';
      attr(b, 'aria-pressed', String(isOn === on && !!h));
      /* 1.29.1: in the missed-poll grace On waits for a fresh answer (nothing starts on an old one); Off stays as the last good
         answer allows (it ends only the agent shown, and the helper itself answers it) */
      put(b, 'disabled', !h || H.busy || mine || asking || (isOn ? on || !sel.value || H.slow : !on) || (isOn && !!heldWhy(a.agent)));   // 1.51.0: On held back on Praetorian; Off never
    }
    const sp = AH.spendText(h && h.spend);
    put(q('[data-k="hSess"]'), 'textContent', sp.session); put(q('[data-k="hAll"]'), 'textContent', sp.overall);
    const fresh = H.said && Date.now() - H.saidAt < 8000;
    /* the helper not answering comes first; then a Flatten-and-off's line (kept until it ends, a give-up's until the next On or
       Off); then a word just said; then the helper's state */
    const unreachable = ['down', 'locked', 'forbidden'].includes(H.reach);
    put(q('[data-k="hWhy"]'), 'textContent', unreachable ? AH.stateText(h, reach, H.why) : H.lines[a.agent] || (fresh ? H.said : AH.stateText(h, reach, H.why)));
    put(q('[data-k="hAsk"]'), 'hidden', !asking);
    if (asking) put(q('[data-k="hAskText"]'), 'textContent', H.ask.text);
    put(q('[data-act="hFlatOff"]'), 'disabled', H.busy || !!H.job);
    /* the settings form shows the helper's values until edited here */
    const sig = h ? (h.autoOn || '') + '|' + (h.cap === null || h.cap === undefined ? '' : h.cap) : '';
    if (h && sig !== H.setFilled && !q('.ag-hform').contains(document.activeElement)) {
      H.setFilled = sig; put(q('[data-k="hAuto"]'), 'value', h.autoOn || ''); put(q('[data-k="hCap"]'), 'value', h.cap === null || h.cap === undefined ? '' : String(h.cap));
    }
  }
  async function helperOn(a) {
    const build = q('[data-k="hPick"]').value;
    if (!build) return;
    const held = heldWhy(a.agent); if (held) { helperSay('Not started from ' + tabName + ': ' + held + '.'); renderPanel(); return; }   // 1.51.0
    if (H.slow) { helperSay(SLOW_SENT); renderPanel(); return; }   // 1.29.1: never on an old answer; the press is told why
    delete H.lines[a.agent];
    if (H.hold === a.agent) { H.hold = ''; H.holdFailed = false; }               // On pressed: he is not being turned off any more
    H.busy = true; helperSay('Asking the PC helper to start him...'); renderPanel();
    const r = await HC.on(a.agent, build, a.mode, a.sim);
    H.busy = false;
    helperSay(r.reach === 'ok' ? 'On: he starts once NinjaTrader is connected.' : r.body && r.body.error ? r.body.error : AH.stateText(null, r.reach));
    await pollHelper();
  }
  /* the Off of a Flatten-and-off: he stays in TURNING until it answers ok (H.hold) */
  function offAfter(id, after) { H.hold = id; H.holdFailed = false; return helperOff(id, after); }
  async function helperOff(id, after) {
    H.busy = true; helperSay('Turning him off...'); renderPanel();
    const r = await HC.off(id);
    H.busy = false;
    if (H.hold === id) { if (r.reach === 'ok') { H.hold = ''; H.holdFailed = false; } else H.holdFailed = true; }   // S2: a failed Off is said as one
    const said = r.reach === 'ok' ? (after || '') + 'Off: his program ends, no more model calls.' : 'Off was not done: ' + (r.body && r.body.error ? r.body.error : AH.stateText(null, r.reach, H.why));
    if (r.reach === 'ok') { delete H.lines[id]; helperSay(said); } else H.lines[id] = said;   // a failure stays until the next On or Off
    await pollHelper();
  }
  function offPressed(a) {
    delete H.lines[a.agent];
    if (H.hold === a.agent) { H.hold = ''; H.holdFailed = false; }               // a new Off for him: the one that failed is not waited for any more
    if (AH.offStep(a) === 'ask') { H.ask = { agent: a.agent, text: AH.offQuestion(a, AC.agentName(a)) }; renderPanel(); const y = q('[data-act="hAskNo"]'); if (y) y.focus(); return; }
    helperOff(a.agent);
  }
  /* "Flatten and turn off", for the agent the question was asked about only (H.ask.agent), his position read again now. No desk
     sends a Flatten of its own (none is given one since plan step 3.2: the chart page, Legion and the pop-out): ChartBridge's one
     command when it knows it, else Shadow first and a flatten by hand, then Off once flat. */
  function flattenThenOff() {
    const ask = H.ask; H.ask = null;
    const a = ask ? agents.get(ask.agent) : null;
    if (!a || a.agent !== S.chosen) { renderPanel(); return; }
    /* plan step 3.2: with a ChartBridge that knows it, one command (agentFlattenOff): ChartBridge puts him in Shadow and flattens what
       he owns itself, and refuses Copilot and Auto for him until his program ends, so this page closing half way leaves nothing half
       done. This page then sends the helper's Off once ChartBridge says he is flat, as before (the same wait and the same lines). */
    if (AC.FLATOFF_MIN && AC.atLeast(S.version, AC.FLATOFF_MIN)) {
      if (AH.flat(a)) { offAfter(a.agent); return; }
      const fm = { type: 'agentFlattenOff', agent: a.agent }, no = refusal(Object.assign({ cid: 'x' }, fm));
      const c = sendAgent(fm, 'flatoff');
      if (!c) { H.lines[a.agent] = (no || 'Flatten and turn off could not be sent (not signed in to ChartBridge).') + ' Nothing was flattened and he stays on.'; renderPanel(); return; }
      /* the R12 delta X2: the job keeps the command's cid (a refusal ends it, onReject) and says Shadow only once ChartBridge says it */
      H.job = Object.assign(AH.flatOffStart(a, Date.now(), true).job, { cid: c });
      H.lines[a.agent] = AH.FO_SENT;
      jobStep(); flatLoop(); return;
    }
    /* the R12 review of plan step 3.2, B1: an older ChartBridge: the stop half still goes (Shadow first, nothing more placed for
       him), he is flattened by hand (where: the line, from his seats or his account), and Off goes once he is flat, in Shadow */
    const st = AH.flatOffStart(a, Date.now());
    if (st.error) { H.lines[a.agent] = st.error; renderPanel(); return; }
    if (st.action === 'off') { offAfter(a.agent); return; }
    H.job = st.job;
    if (st.action === 'shadow') {
      const sm = AC.modeMsg(a.agent, 'shadow'), no = refusal(sm);   // 1.51.0 (the review of 102, F2): the gate's own words, never "not signed in"
      if (!sendAgent(sm, 'mode')) { H.job = null; H.lines[a.agent] = no ? no + ' Nothing was flattened and he stays on.' : 'Shadow could not be sent (not signed in to ChartBridge): nothing was flattened and he stays on.'; renderPanel(); return; }
    } else H.lines[a.agent] = AH.handLine(st.job);   // in Shadow already: the wait at once
    jobStep(); flatLoop();
  }
  /* each second, and at each `agent` message, while a Flatten-and-off is under way */
  let flatTimer = 0;
  function flatLoop() { clearTimeout(flatTimer); if (H.job) flatTimer = setTimeout(() => { jobStep(); flatLoop(); }, 1000); }
  function jobStep() {
    const j = H.job; if (!j) return;
    const r = AH.flatOffStep(j, agents.get(j.agent) || null, Date.now());
    H.job = r.job; H.lines[j.agent] = r.line;
    if (r.action === 'off') { H.job = null; offAfter(j.agent, 'Flat. '); }
    if (H.job) flatLoop();
    renderPanel();
  }
  async function helperSave(a) {
    const held = heldWhy(a.agent); if (held) { put(q('[data-k="hSetWhy"]'), 'textContent', 'Not set from ' + tabName + ': ' + held + '.'); return; }   // 1.51.0: an Auto-On time starts him
    const r = AH.settingsBody(a.agent, q('[data-k="hAuto"]').value, q('[data-k="hCap"]').value);
    if (r.error) { put(q('[data-k="hSetWhy"]'), 'textContent', r.error); return; }
    const x = await HC.settings(r.body);
    put(q('[data-k="hSetWhy"]'), 'textContent', x.reach === 'ok' ? 'Set. A new cap takes effect at his next start.' : x.body && x.body.error ? x.body.error : AH.stateText(null, x.reach));
    H.setFilled = '';
    await pollHelper();
  }

  /* ---------------- the heroes-on-duty board (chart 1.28.0, SPEC CE-1 piece 2): AgentCore.boardRows draws from ChartBridge's
     agent, groups and accounts messages and the PC helper's GET /status; nothing here moves (R3) */
  function boardSay(t) { B.line = t || ''; B.lineAt = Date.now(); renderBoard(); }
  function boardModel() { return AC.boardRows({ agents: agents.list(), groups: S.groups, accounts: S.accounts, standDowns: S.standDowns, status: H.status, reach: H.reach, rOf: a => rNow(a).total, AH }); }
  function renderBoard() {
    if (!view || !S.board || !agents.size()) return;
    const M = boardModel(), can = S.signedIn;
    const heroHtml = r => '<div class="ag-bgrid ag-brow' + (r.killed ? ' ag-bkilled' : '') + '" role="listitem" data-brow="hero" data-agent="' + esc(r.agent) + '">' +
      '<div class="ag-bcell"><span class="ag-bname">' + esc(r.name) + '</span><span class="ag-bsub mono">' + esc(r.build || 'no build') + ' · ' + esc(r.agent) + '</span>' +
        (r.noHeroOn ? '<span class="ag-tier tier-unknown ag-bnohero" title="Its only agent is Off: no hero is on duty for this group">No hero on duty</span>' : '') + '</div>' +
      '<div class="ag-bcell"><span class="ag-tier tier-' + esc(r.chip.tone) + '" title="' + esc(r.chip.title) + '">' + esc(r.chip.text) + '</span>' +
        (r.proving ? '<span class="ag-tier tier-league" data-k="proving" title="' + esc(r.proving.title) + '">' + esc(r.proving.text) + '</span>' : '') + (r.fit.warn ? '<span class="ag-bwarn">' + esc(r.fit.warn) + '</span>' : r.fit.note && r.kind === 'group' ? '<span class="ag-bsub">' + esc(r.fit.note) + '</span>' : '') + '</div>' +
      '<div class="ag-bcell"><span class="ag-bwhere">' + esc(r.where) + '</span><span class="ag-bsub">' + esc(r.sub) + '</span></div>' +
      '<div class="ag-bcell"><span class="ag-chip ag-mode m-' + esc(r.mode) + '">' + esc(r.modeName) + '</span>' + (r.off ? '<span class="ag-bwarn ag-boff">' + esc(r.off) + '</span>' : '') + (r.killed ? '<span class="ag-bwarn" title="Kept through a restart of ChartBridge or NinjaTrader until you release it on his desk">kill switch on' + (r.killedWhen ? ' since ' + esc(r.killedWhen) : '') + '</span>' : r.standDown ? '<span class="ag-bwarn">stood down</span>' : !r.connected ? '<span class="ag-bsub">not connected</span>' : '') + '</div>' +
      '<div class="ag-bcell mono ag-bbig ' + r.posTone + '">' + esc(r.position) + '</div>' +
      '<div class="ag-bcell mono ag-bbig ' + (r.r > 0 ? 'pos' : r.r < 0 ? 'neg' : '') + '" title="His closed trades today in R, from each plan\'s own risk (this browser\'s record of his fills)">' + esc(r.rText) + '</div>' +
      '<div class="ag-bcell">' + (r.off ? '<span class="ag-bsub">Start him in Shadow, or set None on his desk to free the slot.</span>' : '') + (r.room.pct !== null ? '<div class="ag-meter2"><i style="width:' + r.room.pct + '%"></i></div>' : '') + '<span class="ag-bsub mono">' + esc(r.room.text) + '</span></div>' +
      '<div class="ag-bcell ag-bctl">' + (r.off ? '<button type="button" class="ag-btn primary" data-act="bStart" data-agent="' + esc(r.agent) + '" data-build="' + esc(r.startBuild) + '"' + (!HC || H.reach !== 'ok' || H.slow || !r.startBuild || B.starting ? ' disabled' : '') +
        ' title="' + esc(r.startBuild ? 'Shadow first, then the PC helper starts him with ' + r.startBuild + '. To free the slot instead, set None on his desk.' : 'No build known: pick one on his desk. To free the slot instead, set None on his desk.') + '">Start in Shadow</button>' : '') +
        '<button type="button" class="ag-btn" data-act="bOpen" data-agent="' + esc(r.agent) + '" title="His desk">Open</button>' +
        '<button type="button" class="ag-bkill" data-act="bKill" data-agent="' + esc(r.agent) + '"' + (r.killed || !can ? ' disabled' : '') + ' title="' + (r.killed ? 'His kill switch is on: release it on his desk (two clicks)' : 'His kill switch on, in one click') + '">' + (r.killed ? 'Killed' : 'Kill') + '</button></div></div>' +
      r.standDowns.map(s => sdHtml(s, r.name)).join('');
    /* 1.29.0 (ChartBridge 0.6.2, SPEC CE-2): a stand-down, amber: the hero, the group, the kind and why, since when, and Clear
       stand-down (one click; ChartBridge logs it "cleared on the page"; the agent can never clear one) */
    const sdHtml = (s, who) => '<div class="ag-brow ag-bsd" role="listitem" data-brow="standdown" data-build="' + esc(s.build) + '" data-gid="' + esc(s.group) + '">' +
      '<span class="ag-bsdtag">Stood down</span><div class="ag-bsdtext"><span class="ag-bsdwhat">' + esc((who || 'Build ' + s.build) + ' on ' + s.name) + '</span>' + (who ? '<span class="ag-bsub mono">build ' + esc(s.build) + '</span>' : '') +
      '<span class="ag-bsdwhy">' + esc(s.kind + ': ' + s.why) + '</span><span class="ag-bsub">' + esc((s.when ? 'Since ' + s.when + '. ' : '') + 'No new trades from this hero on ' + s.name + ' until you clear it; exits, stops and targets always work.') + '</span></div>' +
      '<button type="button" class="ag-btn ag-bsdclear" data-act="bSdClear" data-build="' + esc(s.build) + '" data-gid="' + esc(s.group) + '"' + (!can || praetorian || lgNoGroup(s.group) ? ' disabled' : '') + ' title="' + (praetorian ? 'Not on Praetorian: a stand-down is on a group, and groups are on Legion, set up from Legion\'s trader desk' : lgNoGroup(s.group) ? esc(lgNoGroup(s.group)) : 'Clear it: new trades from this hero on ' + esc(s.name) + ' may go again (a later re-rating may stand him down again)') + '">Clear stand-down</button></div>';
    const pickHtml = g => {
      const rows = assignRows(g);
      return '<div class="ag-bpick"><select class="ag-sel" data-k="bPickSel" aria-label="The hero for ' + esc(g.name) + '">' + rows.map(r => '<option value="' + esc(r.build) + '">' + esc(r.label) + '</option>').join('') + '</select>' +
        '<button type="button" class="ag-btn primary" data-act="bPickGo" data-gid="' + esc(g.id) + '"' + (rows.length ? '' : ' disabled') + '>Start in Shadow</button><button type="button" class="ag-btn" data-act="bCancel">Cancel</button></div>';
    };
    const noHeroHtml = g => '<div class="ag-bgrid ag-brow ag-bnone" role="listitem" data-brow="none" data-gid="' + esc(g.id) + '">' +
      '<div class="ag-bcell"><span class="ag-bname ag-dim">No hero</span></div><div class="ag-bcell"></div>' +
      '<div class="ag-bcell"><span class="ag-bwhere">' + esc(g.name) + '</span><span class="ag-bsub">' + esc(g.members.length + (g.members.length === 1 ? ' account' : ' accounts') + (g.members.length ? ': ' + g.members.join(', ') : '')) + ' · ' + (g.accountType === 'eval' ? 'Evals' : g.accountType === 'funded' ? 'Funded' : 'type not set') + '</span></div>' +
      '<div class="ag-bcell ag-bspan">' + (B.pick && B.pick.gid === g.id ? pickHtml(g) : B.ask && B.ask.gid === g.id ? '<div class="ag-ask" role="alertdialog" aria-label="Trade a LIVE account"><span>' + esc(B.ask.text) + '</span><button type="button" class="ag-btn ag-live-go" data-act="bYes">Continue</button><button type="button" class="ag-btn" data-act="bCancel">Cancel</button></div>'
        : '<span class="ag-bsub">Pick a hero for this group, or leave it to you and the ticket. Default hero: ' + esc(g.hero ? (g.heroName ? g.heroName + ' (' + g.hero + ')' : g.hero) : 'none (Settings, Account groups)') + '.</span>') + '</div>' +
      '<div class="ag-bcell ag-bctl"><button type="button" class="ag-btn ag-bassign" data-act="bAssign" data-gid="' + esc(g.id) + '"' + (!can || B.job || praetorian || lgNoGroup(g.id) ? ' disabled' : '') + (praetorian ? ' title="Not on Praetorian: groups are on Legion, set up from Legion\'s trader desk."' : lgNoGroup(g.id) ? ' title="' + esc(lgNoGroup(g.id)) + '"' : '') + '>Assign hero</button></div></div>';
    const sdErr = M.sdError ? '<div class="ag-brow ag-bsd" role="listitem" data-brow="sderror"><span class="ag-bsdtag">Stand-downs</span><div class="ag-bsdtext"><span class="ag-bsdwhy">' + esc(M.sdError) + '</span></div></div>' : '';
    const html = sdErr + M.heroes.map(heroHtml).join('') + M.standDowns.map(s => sdHtml(s, '')).join('') + M.noHero.map(noHeroHtml).join('') || '<p class="ag-empty">No agent is on and no group is made: turn an agent On on his desk, or make a group in Settings.</p>';
    const box = q('[data-k="bRows"]');
    if (box.dataset.html !== html) { const keep = box.querySelector('[data-k="bPickSel"]'), v = keep ? keep.value : ''; box.dataset.html = html; box.innerHTML = html; const ns = box.querySelector('[data-k="bPickSel"]'); if (ns && v && [...ns.options].some(o => o.value === v)) ns.value = v; }
    const kAll = q('[data-act="killAll"]'), live = agents.list().filter(a => !a.killed);
    put(kAll, 'disabled', !can || !live.length); put(kAll, 'textContent', live.length ? 'Kill all agents' : 'All agents killed');
    put(q('[data-k="bLine"]'), 'textContent', B.line);
  }
  /* the heroes the helper offers for Shadow on group g (every hero, with its tier fit for the group's Type) */
  function assignRows(g) {
    const raw = S.groups && Array.isArray(S.groups.list) ? S.groups.list.find(x => x && x.id === g.id) : null;
    const accs = S.accounts && Array.isArray(S.accounts.list) ? S.accounts.list : [], sim = !!raw && raw.members.length > 0 && raw.members.every(m => (accs.find(x => x && x.name === m) || {}).sim === true);
    return AH ? AH.pickerRows(H.status, 'shadow', sim, { accountType: (raw && raw.accountType) || '' }).filter(r => r.hero) : [];
  }
  function killAll() {
    const list = agents.list().filter(a => !a.killed);
    if (!list.length) { boardSay('Every agent\'s kill switch is on already.'); return; }
    let n = 0;
    for (const a of list) if (sendAgent(AC.killMsg(a.agent, true), 'kill')) n++;
    boardSay(n ? 'Kill switch on sent for ' + list.slice(0, n).map(a => AC.agentName(a)).join(', ') + '. Release each on his desk (two clicks).' : 'Not sent: not signed in to ChartBridge.');
  }
  function assignPressed(gid) {
    const raw = S.groups && Array.isArray(S.groups.list) ? S.groups.list.find(x => x && x.id === gid) : null;
    if (!AH || !HC) { boardSay('This page has no PC helper client: Assign hero needs it.'); return; }
    if (!raw) { boardSay('That group is not on this ChartBridge any more.'); return; }
    if (H.slow) { boardSay(SLOW_SENT); return; }   // 1.29.1: never on an old answer
    B.pick = null; B.ask = null;
    const g = { id: raw.id, name: raw.name, hero: raw.hero || null, members: raw.members || [] };
    const st = AH.assignStart(g, agents.list(), H.status, helperReach(), assignRows(g));
    if (st.error) { boardSay(st.error); return; }
    if (st.need === 'pick') { B.pick = { gid, agent: st.agent, killed: !!st.killed }; boardSay(g.hero ? 'The default hero ' + g.hero + ' is not on this PC\'s helper: pick a hero for agent ' + st.agent + '.' : 'Group ' + g.name + ' has no default hero: pick one for agent ' + st.agent + '.'); return; }
    assignGo(gid, st.agent, st.build, !!st.killed);
  }
  function assignGo(gid, id, build, killed) {
    const a = agents.get(id), raw = S.groups && S.groups.list ? S.groups.list.find(x => x && x.id === gid) : null;
    if (H.slow) { boardSay(SLOW_SENT); return; }   // 1.29.1: the pick stays; nothing goes on an old answer
    if (!a || !raw || !build) { B.pick = null; boardSay('Nothing was sent: the agent or the group changed.'); return; }
    const r = AC.accountChange(a, 'group:' + gid, choicesFor(a), Object.assign(ctxNow(a), { askedMode: 'shadow' }));   // every start is Shadow
    if (r.error) { B.pick = null; boardSay(r.error); return; }
    if (r.confirm) { B.pick = null; B.ask = { gid, agent: id, build, msg: r.msg, text: r.confirm, killed }; renderBoard(); return; }   // a LIVE member: asked once, in the page
    assignSend(gid, id, build, r.msg, killed);
  }
  let assignTimer = 0;
  function assignSend(gid, id, build, msg, killed) {
    B.pick = null; B.ask = null;
    const raw = S.groups.list.find(x => x && x.id === gid), c = cid();
    const m = Object.assign({ type: msg.type, cid: c }, msg);
    const no = refusal(m); if (no) { boardSay(no); return; }   // 1.51.0
    if (!S.signedIn || !sendRaw(m)) { boardSay('Not sent: not signed in to ChartBridge.'); return; }
    S.pending.set(c, { kind: 'assign' }); setTimeout(() => S.pending.delete(c), 15000);
    B.job = { agent: id, group: gid, groupName: raw ? raw.name : gid, build, until: Date.now() + AH.ASSIGN_WAIT_MS, cid: c, killed: !!killed };
    assignTick();
  }
  function assignTick() {
    clearTimeout(assignTimer);
    const j = B.job; if (!j) return;
    const r = AH.assignStep(j, agents.get(j.agent), Date.now());
    if (r.action === 'on') { B.job = null; boardSay(r.line); assignOn(j); return; }
    if (r.action === 'giveup') { B.job = null; boardSay(r.line); return; }
    boardSay(r.line);
    assignTimer = setTimeout(assignTick, 1000);
  }
  /* fix round 1: a seated slot that is Off (the helper refused On, or the wait ran out): Start in Shadow. Fix round 2: really in
     Shadow: ChartBridge keeps his mode across runner stops, so the existing agentMode shadow goes first and the helper's POST /on
     only once his agent message shows Shadow (AgentHelper.startBegin, startStep: the desk's wait and words); not confirmed:
     nothing is started. The On is the desk's own: his mode (Shadow then) and his sim, so the helper's heroes-only check runs as
     for the desk's On */
  let startTimer = 0;
  function boardStart(id, build) {
    const a = agents.get(id);
    if (!a || !build || !HC) { boardSay('Nothing was sent: no build known for agent ' + id + '. Pick one on his desk, or set None there to free the slot.'); return; }
    const held = heldWhy(id); if (held) { boardSay('Nothing was started from ' + tabName + ': ' + held + '.'); return; }   // 1.51.0
    if (B.start) return;
    if (H.slow) { boardSay(SLOW_SENT); return; }   // 1.29.1: never on an old answer
    const st = AH.startBegin(a, build, Date.now());
    B.start = st.job; B.starting = true;
    if (st.action === 'shadow') {
      const c = cid(), m = Object.assign({ type: 'agentMode', cid: c }, AC.modeMsg(id, 'shadow'));
      if (!S.signedIn || !sendRaw(m)) { B.start = null; B.starting = false; boardSay('Shadow could not be sent (not signed in to ChartBridge): nothing was started.'); return; }
      S.pending.set(c, { kind: 'startShadow' }); setTimeout(() => S.pending.delete(c), 15000);
      B.start.cid = c;
    }
    startTick();
  }
  function startTick() {
    clearTimeout(startTimer);
    const j = B.start; if (!j) return;
    const r = AH.startStep(j, agents.get(j.agent), Date.now());
    boardSay(r.line);
    if (r.action === 'on') { B.start = null; startOn(j); return; }
    if (r.action === 'giveup') { B.start = null; B.starting = false; renderBoard(); return; }
    startTimer = setTimeout(startTick, 1000);
  }
  async function startOn(j) {
    const held = heldWhy(j.agent); if (held) { B.starting = false; boardSay('Nothing was started from ' + tabName + ': ' + held + '.'); return; }   // 1.51.0 (the review of 102, F3): checked again after the Shadow wait
    const a = agents.get(j.agent), gate = AH.onGate(a);
    if (gate) { B.starting = false; boardSay(gate); return; }
    const r = await HC.on(a.agent, j.build, a.mode, a.sim);   // the desk's own On (helperOn): his mode, Shadow here, and his sim
    B.starting = false;
    boardSay(r.reach === 'ok' ? 'Agent ' + j.agent + ' starts with ' + j.build + ', in Shadow.' + (a.killed ? ' His kill switch is on: nothing trades until you release it on his desk (two clicks).' : '')
      : 'The PC helper did not start agent ' + j.agent + ': ' + (r.body && r.body.error ? r.body.error : AH.stateText(null, r.reach)) + '. He stays Off; set None on his desk to free the slot.');
    await pollHelper();
  }
  async function assignOn(j) {
    const held = heldWhy(j.agent); if (held) { boardSay('Nothing was started from ' + tabName + ': ' + held + '.'); return; }   // 1.51.0 (F3), as startOn
    const a = agents.get(j.agent), gate = AH.onGate(a);   // round 3: as startOn: only in Shadow, his own mode and sim
    if (gate) { boardSay('Agent ' + j.agent + ' is on ' + j.groupName + ', but ' + gate.charAt(0).toLowerCase() + gate.slice(1)); return; }
    const r = await HC.on(a.agent, j.build, a.mode, a.sim);
    boardSay(r.reach === 'ok' ? 'Agent ' + j.agent + ' is on ' + j.groupName + ' with ' + j.build + ', in Shadow. ' + (j.killed || (a && a.killed) ? 'His kill switch is on: nothing trades until you release it on his desk (two clicks).' : 'Auto is one click (and Confirm) on his desk.')
      : 'Agent ' + j.agent + ' is on ' + j.groupName + ', but the PC helper did not start him: ' + (r.body && r.body.error ? r.body.error : AH.stateText(null, r.reach)) + '. Nothing trades: he is Off.');
    await pollHelper();
  }

  /* ---------------- his stream: notes, plans, fills and exits, newest first; each row a button that opens his record */
  const hashOf = t => { let h = 5381; const x = String(t); for (let i = 0; i < x.length; i++) h = ((h << 5) + h + x.charCodeAt(i)) | 0; return (h >>> 0).toString(36); };
  /* every row of the shown agent (all of them, whatever the filter), by key: { key, type, at, m, end, waiting, proposal } */
  function streamRows(a) {
    const rows = [];
    for (const x of feed.items(a.agent, 'all')) {
      if (x.type === 'note') rows.push({ key: 'n' + x.m.at + x.m.kind + hashOf(x.m.text), type: 'note', at: x.at, m: x.m });
      else {
        const m = x.m, card = cards.get(keyOf(m.agent, m.id)), end = S.propEnds.find(e => e.agent === m.agent && e.id === m.id) || null;
        rows.push({ key: 'p' + hashOf(m.id + '|' + m.at + '|' + m.result), type: 'plan', at: x.at, m, end, waiting: !!(card && !card.ended), proposal: props.get(m.agent, m.id) });
      }
    }
    const t = dayTrades(a.agent);
    for (const f of t.fills) rows.push({ key: 'f' + hashOf(f.id), type: 'fill', at: f.u, m: Object.assign({ at: f.u }, f) });
    for (const e of t.exits) rows.push({ key: 'x' + e.root + e.tOut, type: 'exit', at: e.tOut, m: e });
    return rows.sort((x, y) => y.at - x.at);
  }
  const inFilter = (r, f) => f === 'all' ? true : f === 'plans' ? r.type === 'plan' : f === 'notes' ? r.type === 'note' : r.type === 'note' && r.m.kind === f;
  function rowText(r) {
    const m = r.m;
    if (r.type === 'note') return m.text.length > 160 ? m.text.slice(0, 160) + '...' : m.text;
    if (r.type === 'fill') return (m.side === 'buy' ? 'Bought ' : 'Sold ') + m.qty + ' ' + m.root + ' at ' + fmtPx(m.p, m.root);
    if (r.type === 'exit') return 'Out of ' + (m.dir > 0 ? 'long ' : 'short ') + m.qty + ' ' + m.root + (isNum(m.pnl) ? ', ' + (AC.fmtUsd(m.pnl) || '$0.00') : '');
    const line = AC.planLine(m);
    let res = line.result;
    if (m.result === 'proposed') res = r.end ? r.end.state + r.end.react : r.waiting ? 'waiting for you' : 'proposed';
    return line.title + ': ' + res;
  }
  function rowHtml(r) {
    const t = AC.rowTone(r), sel = S.drawer === r.key;
    const label = t.tag + ' at ' + AC.etClockSec(r.at) + ': ' + (sel ? 'close his record' : 'open his record');
    const tagHook = { note: 'SM04', plan: 'SM05', fill: 'SM06', exit: 'SM07' }[r.type] || '';
    return '<button type="button" data-parity="SM03" class="ag-rowb t-' + t.tone + (r.type === 'note' && r.m.kind === 'status' ? ' sys' : '') + (sel ? ' sel' : '') + '" data-row="' + esc(r.key) + '" aria-expanded="' + sel + '" aria-controls="' + DRAWER_ID + '" aria-label="' + esc(label) + '">' +
      '<span class="ag-t mono">' + esc(AC.etClockSec(r.at)) + '</span><span class="ag-tag" data-parity="' + tagHook + '">' + esc(t.tag) + '</span>' +
      '<span class="ag-tx' + (r.type === 'note' && r.m.kind === 'notebook' ? ' mono' : '') + '">' + esc(rowText(r)) + '</span><span class="ag-chev" aria-hidden="true">›</span></button>';
  }
  function renderFeed() {
    if (!view) return;
    const a = cur(); if (!a) return;
    for (const b of q('[data-k="filters"]').querySelectorAll('[data-filter]')) attr(b, 'aria-selected', String(b.dataset.filter === S.feedFilter));
    const rows = streamRows(a), shown = rows.filter(r => inFilter(r, S.feedFilter));
    S.rows = new Map(rows.map(r => [r.key, r]));
    const c = feed.counts(a.agent);
    put(q('[data-k="feedCount"]'), 'textContent', c.notes + (c.notes === 1 ? ' note' : ' notes') + ' · ' + c.plans + (c.plans === 1 ? ' plan' : ' plans'));
    const box = q('[data-k="feed"]');
    const had = box.contains(document.activeElement) && document.activeElement.dataset ? document.activeElement.dataset.row : '';
    setHtml(box, shown.length ? shown.map(rowHtml).join('') : '<p class="ag-empty" data-parity="SM08">' + (a.connected ? 'Nothing yet' : 'Nothing yet · not connected') + '</p>');
    if (had) { const b = box.querySelector('[data-row="' + CSS.escape(had) + '"]'); if (b && document.activeElement !== b) b.focus({ preventScroll: true }); }
    renderDrawer();
  }

  /* ---------------- the decision drawer: his full record of one row, over the right column, in that decision's colour */
  function openDrawer(key) {
    S.drawer = S.drawer === key ? '' : key;                  // the same row again closes it
    renderFeed();
    if (S.drawer) { placeDrawer(true); const x = q('[data-k="drawer"] [data-act="drawerClose"]'); if (x) x.focus({ preventScroll: true }); }
  }
  function closeDrawer() {
    const key = S.drawer;
    if (!key) return;
    S.drawer = '';
    renderFeed();
    const b = q('[data-k="feed"] [data-row="' + CSS.escape(key) + '"]');
    if (b) b.focus({ preventScroll: true });
  }
  function renderDrawer() {
    const d = q('[data-k="drawer"]'); if (!d) return;
    const r = S.drawer && S.rows ? S.rows.get(S.drawer) : null;
    if (S.drawer && !r) S.drawer = '';                         // its row is gone (another agent, a new day)
    if (!r) { put(d, 'hidden', true); setHtml(d, ''); placeDrawer(); return; }   // closed: the stream's rows start at its top again
    const x = AC.decisionRecord(r, { fmtPx, tick: tickOf });
    const html = '<div class="ag-dhead"><div><div class="ag-lbl" data-parity="D02 D02-when">' + esc(x.time) + ' · ' + esc(x.tag) + '</div><div class="ag-dtitle" data-parity="D02 D02-title">' + esc(x.title) + '</div></div>' +
      '<button type="button" class="ag-dclose" data-act="drawerClose" data-parity="D03" aria-label="Close his decision">Close</button></div>' +
      (x.words ? '<div class="ag-dsec"><div class="ag-lbl">In his words</div><div class="ag-dquote' + (x.pre ? ' pre mono' : '') + '" data-parity="D04">' + esc(x.words) + '</div></div>' : '') +
      (x.facts.length ? '<div class="ag-dsec"><div class="ag-lbl">The facts</div>' + x.facts.map(f => '<div class="ag-fact" data-parity="D05"><span>' + esc(f[0]) + '</span><span class="mono">' + esc(f[1]) + '</span></div>').join('') + '</div>' : '') +
      '<div class="ag-dmore" data-parity="D06" aria-hidden="true">more below</div>';
    put(d, 'className', 'ag-drawer t-' + x.tone + (d.classList.contains('ag-more') ? ' ag-more' : ''));
    setHtml(d, html);
    put(d, 'hidden', false);
    placeDrawer();
  }
  /* where the drawer sits over the right column: never over an open proposal (its Accept and Reject stay in sight), and
     above the last part of the stream when there is room, so the row it shows stays in sight and a second click on it
     closes it. Worked out when it opens, when a proposal comes or goes and when the column changes size (no timer). */
  function placeDrawer(reveal) {
    const d = q('[data-k="drawer"]'), col = q('.ag-right'), prop = q('[data-panel="prop"]'), feedBox = q('[data-k="feed"]');
    if (!d || d.hidden || !col) { if (feedBox && feedBox.style.paddingTop) feedBox.style.paddingTop = ''; return; }
    const H = col.clientHeight, open = [...cards.values()].some(x => x.p.agent === S.chosen && !x.ended);
    const top = open && prop ? prop.offsetTop + prop.offsetHeight + 8 : 0;
    let bottom = Math.max(150, Math.round(H * 0.38));
    if (H - top - bottom < 220) bottom = 0;
    d.style.top = top + 'px'; d.style.bottom = bottom + 'px';
    const row = feedBox && S.drawer ? feedBox.querySelector('[data-row="' + CSS.escape(S.drawer) + '"]') : null;
    /* the stream's rows start below the drawer while it is open, so even the newest row (or a short list) can be in sight */
    const fr = feedBox ? feedBox.getBoundingClientRect() : null, dr = d.getBoundingClientRect();
    const under = fr && bottom ? Math.max(0, Math.round(dr.bottom + 4 - fr.top)) : 0;
    if (feedBox) feedBox.style.paddingTop = under ? under + 'px' : '';
    if (reveal === true && row && bottom) {                    // on opening or a new size: the row in sight, below the drawer
      const rr = row.getBoundingClientRect(), from = Math.max(fr.top, dr.bottom + 4);
      if (rr.top < from || rr.bottom > fr.bottom) feedBox.scrollTop += rr.top - from;
    }
    moreBelow();
  }
  /* "more below" at the Rules card's foot while its lines are more than it shows (its scroll and size, no timer) */
  function rulesMore() { const b = q('[data-k="rbody"]'); if (b) tog(b, 'ag-more', b.scrollTop + b.clientHeight < b.scrollHeight - 2); }
  /* "more below" while the drawer holds more than it shows (its scroll, no timer) */
  function moreBelow() { const d = q('[data-k="drawer"]'); if (d) tog(d, 'ag-more', !d.hidden && d.scrollTop + d.clientHeight < d.scrollHeight - 2); }
  /* While the tab is shown, what floats over the page sits over its chart, the one part of the tab with no control of its own
     (the chart takes no orders): the corner notices (the page's, or the Bot tab's when it is there) stack in its lower left,
     above its time axis, and the workspace's ChartBridge line (its warnings and errors, until dismissed) lies across its top.
     So neither covers a control, the rules, the proposal, its Accept and Reject, the stream or the footer at any size (a
     phone too: they scroll with the chart), and a ChartBridge line coming or going moves nothing in the tab (it pushed the
     whole tab down 46 px before). Both go back where the page keeps them when the tab closes. Moved only when needed. */
  const alertsEl = popout || embedded ? null : document.getElementById('wsAlerts');
  const alertsHome = alertsEl ? { parent: alertsEl.parentNode, next: alertsEl.nextSibling } : null;
  if (alertsEl) alertsEl.dataset.parity = 'N03';
  /* Narrower than 1100 px the chart sits far down the tab (the review of 7bca487: the line at 989 px at 1000 x 800, 1299 px on
     a phone), so there both are pinned at the top instead, in a band of a fixed height above the tab's scrolling part (the
     tray): always in sight, covering nothing, and their coming and going moves nothing.
     The board (1.28.0) has no chart: in the page's place, fixed under the top bar, the line lay over the board's Desk and Kill
     all agents (a "no heartbeat" warning, just when Kill all is wanted). So while it is open both sit in the tray at every
     width (Anthony 2026-10-22: the band above the board). */
  const NARROW = typeof matchMedia === 'function' ? matchMedia('(max-width: 1100px)') : null;
  function placeNotes() {
    if (embedded) return;   // 1.52.0: the page's notes and alert band are placed by the page's own Agent desk, never by a second copy
    const board = view ? q('[data-k="board"]') : null, onBoard = !!(board && !board.hidden);
    const over = view ? q((NARROW && NARROW.matches) || onBoard ? '[data-k="tray"]' : '[data-k="over"]') : null, main = view ? q('[data-k="main"]') : null;
    const inTab = !!(S.shown && over && ((main && !main.hidden) || onBoard));
    const host = inTab ? over : document.body;
    if (notes.parentElement !== host) host.appendChild(notes);
    tog(notes, 'ag-in-tab', inTab);
    if (alertsEl) {
      if (inTab && alertsEl.parentElement !== over) over.prepend(alertsEl);
      else if (!inTab && alertsEl.parentElement !== alertsHome.parent) alertsHome.parent.insertBefore(alertsEl, alertsHome.next && alertsHome.next.parentNode === alertsHome.parent ? alertsHome.next : null);
      tog(alertsEl, 'ag-in-tab', inTab);
    }
  }
  if (view && NARROW) { if (NARROW.addEventListener) NARROW.addEventListener('change', placeNotes); else if (NARROW.addListener) NARROW.addListener(placeNotes); }
  let resizeObs = null, rulesObs = null;
  if (view && typeof ResizeObserver === 'function') {
    resizeObs = new ResizeObserver(() => placeDrawer(true));   // a new size: the open row back in sight
    for (const el of [q('.ag-right'), q('[data-panel="prop"]')]) if (el) resizeObs.observe(el);
    const rb = q('[data-k="rbody"]');
    if (rb) { rulesObs = new ResizeObserver(rulesMore); rulesObs.observe(rb); rb.addEventListener('scroll', rulesMore, { passive: true }); }
  }

  /* ---------------- the light, the tracker, the chart's position and the footer: worked out again on each message */
  /* the open P&L: NinjaTrader's unrealized for the agent's own account (when it holds nothing else there), else from the chart's
     last price on the position's root; null when neither is known (never estimated further) */
  function openPnl(a) {
    const pos = a && a.position; if (!pos || !isNum(pos.qty) || !pos.qty) return null;
    const accs = S.accounts && Array.isArray(S.accounts.list) ? S.accounts.list : [], acc = accs.find(x => x && x.name === AC.agentAccount(a).name);
    if (acc && isNum(acc.unrealized) && (!Array.isArray(acc.positions) || acc.positions.every(p => p && p.root === pos.root))) return acc.unrealized;
    const c = S.chart && S.chartRoot === pos.root && S.chart.chart && typeof S.chart.chart.bars === 'function' ? S.chart.chart.bars() : null;
    const last = c && c.length ? c[c.length - 1].c : null, pv = pointValue(pos.root);
    return isNum(last) && isNum(pos.avgPrice) && pv ? Math.round((last - pos.avgPrice) * pos.qty * pv * 100) / 100 : null;
  }
  function lightNow(a) { return AC.lightState(lightInput(a)); }
  function renderLive() {
    if (!view) return;
    const a = cur(); if (!a) return;
    const L = lightNow(a), main = q('[data-k="main"]');
    /* the light: its colour on the tab (a registered colour, so the change fades), the lit panels, its lap */
    const sig = [L.phase, L.tone, L.panels.join(','), L.lapMs, L.step, L.said].join('|');
    if (sig !== S.lightSig) {
      S.lightSig = sig;
      /* the colour goes only on what draws with it (agent.css: not inherited), so a change restyles a few elements */
      if (L.color !== S.lightColor) {
        S.lightSlot = S.lightColor ? 1 - S.lightSlot : 0; S.lightColor = L.color;
        for (const p of view.querySelectorAll('.ag-panel[data-panel]')) p.style.setProperty('--ag-to', L.color);   // the glow fades to it (--ag-pc)
        for (const l of view.querySelectorAll('.ag-light')) { l.style.setProperty('--ag-c' + S.lightSlot, L.color); tog(l, 'ag-c1', S.lightSlot === 1); }   // the light crossfades: the new colour in its other copy
        q('[data-k="said"]').style.setProperty('--ag-tone', L.color);   // the tracker's words: at once
      }
      main.style.setProperty('--ag-lap', L.lapMs + 'ms');
      attr(main, 'data-phase', L.phase); attr(main, 'data-tone', L.tone);
      for (const el of view.querySelectorAll('.ag-panel[data-panel]')) { tog(el, 'lit', L.panels.includes(el.dataset.panel)); put(el.dataset, 'parity', (el.dataset.parity || '').replace(/ LT01-lit\b/g, '') + (L.panels.includes(el.dataset.panel) ? ' LT01-lit' : '')); }
      put(q('[data-k="said"]'), 'textContent', L.said);
      for (const li of q('[data-k="steps"]').children) { const i = +li.dataset.step, h = li.querySelector('.ag-stephead'); for (const el of [li, h]) { tog(el, 'done', L.step >= 0 && i < L.step); tog(el, 'now', i === L.step); } attr(h, 'aria-current', i === L.step ? 'step' : null); }
    }
    renderGrid(a, L);
    /* the chart's header: the position and its open P&L, at once (R3) */
    const pos = a.position && isNum(a.position.qty) && a.position.qty ? a.position : null, op = pos ? openPnl(a) : null;
    put(q('[data-k="cPos"]'), 'textContent', pos ? AC.positionText(pos, (p, r) => fmtPx(p, r)).toLowerCase() : 'flat');
    const cp = q('[data-k="cPnl"]'); put(cp, 'textContent', pos ? (op === null ? '-' : AC.fmtUsd(op) || '$0.00') : '');
    put(cp, 'className', 'ag-cpnl mono' + (op === null ? '' : op >= 0 ? ' pos' : ' neg'));
    renderFoot(a, pos, op);
    renderFigures(a, pos, op);
  }
  /* ---------------- Layout 5: the grid (his five steps with today's tracker words and how long ago, the decision, the canvas) */
  function lightInput(a) {
    const open = props.open(a.agent).map(p => Object.assign({}, p, { answered: props.answered(p.agent, p.id) }));
    const items = feed.items(a.agent, 'all');
    return { agent: a, notes: items.filter(x => x.type === 'note').map(x => x.m), plans: items.filter(x => x.type === 'plan').map(x => x.m), open,
      ends: S.propEnds.filter(e => e.agent === a.agent), workingEntry: AC.workingEntries(S.orders.values(), a).length > 0,
      exits: S.exits.get(a.agent) || [], openPnl: openPnl(a), now: Date.now() };
  }
  /* the newest plan's line and how it stands (as its stream row says it) */
  function planResult(m) {
    const line = AC.planLine(m);
    if (m.result !== 'proposed') return { title: line.title, result: line.result };
    const end = S.propEnds.find(e => e.agent === m.agent && e.id === m.id), card = cards.get(keyOf(m.agent, m.id));
    return { title: line.title, result: end ? end.state + end.react : card && !card.ended ? 'waiting for you' : 'proposed' };
  }
  function renderGrid(a, L) {
    const now = Date.now(), lines = AC.stepLines(lightInput(a));
    for (const li of q('[data-k="steps"]').children) {
      const i = +li.dataset.step, x = lines[i] || { words: '', at: null };
      put(li.querySelector('[data-k="words"]'), 'textContent', x.words);
      put(li.querySelector('[data-k="age"]'), 'textContent', x.words && a.connected ? AC.ageText(x.at, now) : '');   // refreshed with each agent message; none while he is not connected (it would go stale)
      tog(li, 'lit', !!x.words);
      const nw = q('[data-k="nw' + i + '"]'); put(nw, 'textContent', x.words);
    }
    const plan = feed.items(a.agent, 'all').find(x => x.type === 'plan'), waiting = [...cards.values()].some(x => x.p.agent === a.agent && !x.ended);
    const pr = plan ? planResult(plan.m) : null;
    put(q('[data-k="decT"]'), 'textContent', pr ? pr.title : 'No plan yet today');
    put(q('[data-k="decR"]'), 'textContent', pr ? (isNum(plan.m.at) ? AC.etClock(plan.m.at) + ' · ' : '') + pr.result : '');
    tog(q('[data-k="decision"]'), 'act', waiting);
    if (GRID) GRID.set({ steps: AC.STEPS.map((x, i) => ({ color: AC.LIGHT[x[0]], lit: !!lines[i].words, now: i === L.step })), decision: !!plan, motion: S.motion, shown: !!(S.shown && view && !q('[data-k="main"]').hidden) });
  }
  /* an agentPlan arriving now (not one sent again at sign-in): the grid's orange beam, for the agent shown */
  function firePlan(m) {
    if (!GRID || !m || m.agent !== S.chosen || m.action === 'skip' || /^refused/.test(String(m.result || '')) || !isNum(m.at) || Math.abs(Date.now() - m.at) > 15000) return;
    GRID.fire(m.at);
  }
  /* ---------------- Layout 5: his figures from real data only (R from each plan's riskDollars, heat at his own stop), at once (R3) */
  const usd = v => (AC.fmtUsd(v) || '$0.00').replace(/^\+/, '');
  function renderFigures(a, pos, op) {
    const R = rNow(a), m = AC.stripModel(a, S.orders.values(), (p, r) => fmtPx(p, r));
    const rText = R.total === null ? 'not reported' : BC.fmtR(R.total, 2) || '0.00 R';
    const hr = q('[data-k="hR"]'); put(hr, 'textContent', rText); put(hr, 'className', 'mono' + (R.total > 0 ? ' pos' : R.total < 0 ? ' neg' : ''));
    const ht = q('[data-k="hToday"]'); put(ht, 'textContent', m.pnl); put(ht, 'className', 'mono ' + m.pnlTone);
    /* the R curve: one point a closed trade, from 0 */
    const svg = q('[data-k="rcurve"]'), say = q('[data-k="rsay"]');
    put(say, 'hidden', R.total !== null); put(say, 'textContent', R.total === null ? 'not reported' : '');
    const pts = [0, ...R.curve], lo = Math.min(-1, ...pts), hi = Math.max(1, ...pts), y = v => (28 - (v - lo) / (hi - lo) * 26).toFixed(1);
    const xs = i => (pts.length < 2 ? 0 : i / (pts.length - 1) * 200).toFixed(1);
    setHtml(svg, R.total === null ? '' : '<line x1="0" x2="200" y1="' + y(0) + '" y2="' + y(0) + '" stroke="rgba(93,242,255,.25)" stroke-width="1" vector-effect="non-scaling-stroke"/>' +
      (pts.length > 1 ? '<polyline fill="none" stroke="#5df2ff" stroke-width="1.5" vector-effect="non-scaling-stroke" points="' + pts.map((v, i) => xs(i) + ',' + y(v)).join(' ') + '"/>' : ''));
    /* heat now, and if his open proposal is accepted */
    const heat = AC.heatNow(a, S.orders.values(), pointValue), op1 = props.open(a.agent)[0];
    put(q('[data-k="heat"]'), 'textContent', (heat === null ? 'not reported' : usd(heat)) + ' · ' + (op1 && isNum(op1.riskDollars) ? usd(op1.riskDollars) : '-'));
    if (!S.max) return;
    /* the chart's strip while maximized: position, entry, stop, target, open R, session, heat, room */
    const r = pos ? pos.root : S.chartRoot, mine = [...S.orders.values()].filter(o => AC.isAgentMark(o, a) && o.root === r);
    const legOf = role => { const o = mine.find(x => x.role === role && isNum(x.price)); return o ? fmtPx(o.price, r) : '-'; };
    let entry = '-', stop = '-', target = '-';
    const w = AC.workingEntries(S.orders.values(), a)[0], p1 = props.open(a.agent)[0];
    if (pos) { entry = fmtPx(pos.avgPrice, r); stop = legOf('stop'); target = legOf('target'); }
    else if (w) {
      const pl = w.planned || {}, lp = AC.legPrices({ side: w.side, kind: w.kind, price: w.price, stopTicks: pl.stopTicks, targetTicks: pl.targetTicks }, tickOf(w.root));
      entry = fmtPx(w.price, w.root) + ' (working)'; stop = lp.stop !== null ? fmtPx(lp.stop, w.root) : '-'; target = lp.target !== null ? fmtPx(lp.target, w.root) : '-';
    } else if (p1) { const lp = AC.legPrices(p1, tickOf(p1.root)); entry = fmtPx(p1.price, p1.root) + ' (proposed)'; stop = lp.stop !== null ? fmtPx(lp.stop, p1.root) : '-'; target = lp.target !== null ? fmtPx(lp.target, p1.root) : '-'; }
    const ot = pos ? R.open.find(x => x.root === pos.root) : null;
    const openR = !pos ? '-' : ot && isNum(ot.risk) && ot.risk > 0 && op !== null ? BC.fmtR(op / ot.risk, 2) || '0.00 R' : 'not reported';
    const name = AC.agentAccount(a).name, accs = S.accounts && Array.isArray(S.accounts.list) ? S.accounts.list : [], acc = accs.find(x => x && x.name === name) || null;
    const lim = V3 && typeof V3.limit === 'function' ? V3.limit(name) : acc && window.AccountsCore ? window.AccountsCore.limitState(acc, null) : null;
    const dl = AC.roomLines(acc, lim).find(l => l.key === 'dl');
    const facts = [['Position', m.position], ['Entry', entry], ['Stop', stop], ['Target', target], ['Open R', openR], ['Session', m.pnl + ' · ' + rText], ['Heat', heat === null ? 'not reported' : usd(heat)], ['Room', dl && dl.room !== null ? usd(dl.room) : 'not reported']];
    setHtml(q('[data-k="cstrip"]'), facts.map(f => '<span>' + esc(f[0]) + ' <b>' + esc(f[1]) + '</b></span>').join(''));
  }
  function renderFoot(a, pos, op) {
    const m = AC.stripModel(a, S.orders.values(), (p, r) => fmtPx(p, r));
    const pnl = q('[data-k="sPnl"]'); put(pnl, 'textContent', m.pnl); put(pnl, 'className', 'mono ag-today ' + m.pnlTone);
    put(q('[data-k="todayNote"]'), 'textContent', pos ? 'Today · open ' + (op === null ? '-' : AC.fmtUsd(op) || '$0.00') : 'Today');
    const of = (el, t) => { const i = String(t).indexOf(' of '); setHtml(el, i < 0 ? esc(t) : esc(t.slice(0, i)) + ' <small>of ' + esc(t.slice(i + 4)) + '</small>'); };
    of(q('[data-k="sTrades"]'), m.trades); of(q('[data-k="sLosses"]'), m.losses);
    renderTrail(a);
  }
  /* his session as a light trail, entryFrom to flatAt: his fills (F in, X out, green or red by the trade's result) */
  function renderTrail(a) {
    const t = dayTrades(a.agent), exitAt = new Map(t.exits.map(e => [e.tOut, e]));
    const ev = [];
    for (const f of t.fills) {
      const x = exitAt.get(f.u);
      ev.push(x ? { at: f.u, mark: 'X', tone: isNum(x.pnl) && x.pnl < 0 ? 'no' : 'bridge', title: 'Out of ' + x.qty + ' ' + x.root + ' at ' + fmtPx(x.pOut, x.root) + (isNum(x.pnl) ? ', ' + (AC.fmtUsd(x.pnl) || '$0.00') : '') }
        : { at: f.u, mark: 'F', tone: 'bridge', title: (f.side === 'buy' ? 'Bought ' : 'Sold ') + f.qty + ' ' + f.root + ' at ' + fmtPx(f.p, f.root) });
    }
    const T = AC.sessionTrail(a.rules, Date.now(), ev), now = T.nowPct === null ? 0 : T.nowPct;
    setHtml(q('[data-k="trail"]'), '<div class="ag-track" data-parity="F05-track"><div class="ag-base"></div><div class="ag-done" data-parity="F05-done" style="width:' + now + '%"></div>' +
      T.hours.map((h, i) => '<span class="ag-hour mono' + (i && i < T.hours.length - 1 ? ' mid' : '') + '" data-parity="F05-hour" style="left:' + h.pct + '%">' + esc(h.label) + '</span>').join('') +
      '<span class="ag-head" data-parity="F05-head" style="left:' + now + '%" title="Now"></span>' +            // under the marks: a fill a moment ago still shows
      T.marks.map(x => '<span class="ag-ev t-' + x.tone + ' mono" data-parity="F06" style="left:' + x.pct + '%" title="' + esc(x.title) + '">' + esc(x.mark) + '</span>').join('') + '</div>');
  }
  /* his account's room (the Account page's figures: ChartBridge's, else The Desk's limits; never estimated) */
  function renderRoom(a) {
    if (AC.agentAccount(a).group || (Array.isArray(a.seats) && a.seats.length)) { renderSeats(a); return; }   // 1.27.0: a group: its seats table
    const name = AC.agentAccount(a).name, accs = S.accounts && Array.isArray(S.accounts.list) ? S.accounts.list : [], acc = accs.find(x => x && x.name === name) || null;
    const lim = V3 && typeof V3.limit === 'function' ? V3.limit(name) : acc && window.AccountsCore ? window.AccountsCore.limitState(acc, null) : null;
    const lines = AC.roomLines(acc, lim);
    setHtml(q('[data-k="room"]'), lines.map(l => '<div class="ag-roomline" data-parity="' + (l.key === 'dl' ? 'LA03' : 'LA02') + '" data-no-motion><div class="ag-roomrow"><span>' + esc(l.label) + '</span><span class="mono ag-hot">' +
      (l.room !== null ? esc(AC.fmtUsd(l.room).replace(/^\+/, '')) + (l.limit ? ' <small>of ' + esc(AC.fmtUsd(l.limit).replace(/^\+/, '')) + '</small>' : '') : '<small' + (l.said ? ' title="' + esc(l.said) + '"' : '') + '>' + esc(l.why) + '</small>') + '</span></div>' +
      (l.leftPct !== null ? '<div class="ag-meter2' + (l.key === 'dl' ? ' pu' : '') + '"><i style="width:' + l.leftPct + '%"></i></div>' : '') + '</div>').join(''));
  }
  /* 1.27.0 (ChartBridge 0.6.0): a group's seats: each account, SIM or LIVE, position, the last plan's size on it, P&L today, R of
     its last trade (its own dollars over its own risk), daily room, room to its floor, and why it is not in the last trade; then
     the group's total (the dollars summed, the group's R, the tightest room and whose it is). ChartBridge's numbers only. */
  function renderSeats(a) {
    const t = AC.seatRows(a, S.accounts, (p, r) => fmtPx(p, r));
    const money = v => (v === null ? '-' : esc(AC.fmtUsd(v) || '$0.00'));
    const plain = v => (v === null ? 'not reported' : esc((AC.fmtUsd(v) || '$0.00').replace(/^\+/, '')));
    const tone = v => (v === null ? '' : v > 0 ? ' pos' : v < 0 ? ' neg' : '');
    const rT = v => (v === null ? '-' : esc(BC.fmtR(v, 2) || '0.00 R'));
    /* the column is narrow: four columns (account, the last plan's size, P&L today, R), and under each seat a small line with
       SIM or LIVE, its position and both rooms, then why it is not in the trade */
    const head = '<tr><th>Account</th><th class="r">Size</th><th class="r">P&amp;L</th><th class="r">R</th></tr>';
    const rows = t.rows.map(x => '<tr data-seat="' + esc(x.account) + '"' + (x.out ? ' class="ag-out"' : '') + '><td class="mono">' + esc(x.account) + '</td>' +
      '<td class="mono r">' + (x.size || '-') + '</td><td class="mono r' + tone(x.pnl) + '">' + money(x.pnl) + '</td><td class="mono r' + tone(x.r) + '">' + rT(x.r) + '</td></tr>' +
      '<tr class="ag-seatsub"><td colspan="4">' + markHtml(x.mark) + ' ' + esc(x.position) + (x.seat ? '' : ' · left the group: his trade until flat') + ' · daily room ' + plain(x.daily) + ' · to floor ' + plain(x.floor) + '</td></tr>' +
      (x.out ? '<tr class="ag-outwhy"><td colspan="4">Not in this trade: ' + esc(x.out) + '</td></tr>' : '')).join('');
    const tot = '<tr class="ag-total"><td>Group</td><td class="mono r">' + (t.total.size || '-') + '</td><td class="mono r' + tone(t.total.pnl) + '">' + money(t.total.pnl) + '</td><td class="mono r' + tone(t.total.r) + '">' + rT(t.total.r) + '</td></tr>' +
      '<tr class="ag-seatsub"><td colspan="4">Tightest: daily room ' + plain(t.total.daily) + (t.total.dailyOf ? ' (' + esc(t.total.dailyOf) + ')' : '') + ' · to floor ' + plain(t.total.floor) + (t.total.floorOf ? ' (' + esc(t.total.floorOf) + ')' : '') + '</td></tr>';
    setHtml(q('[data-k="room"]'), t.rows.length ? '<table class="ag-seats" data-k="seats" aria-label="His seats">' + head + rows + tot + '</table>' : '<p class="ag-why">The group has no accounts: nothing trades.</p>');
  }
  /* the Motion switch: Full moves the light, Off keeps it still (the glow stays); the system's reduced motion keeps it still too */
  function renderMotion() {
    if (!view) return;
    tog(view, 'ag-still', S.motion === 'off');
    if (GRID) GRID.set({ motion: S.motion });
    for (const b of view.querySelectorAll('button[data-motion]')) attr(b, 'aria-pressed', String(b.dataset.motion === S.motion));
  }

  /* the words at the Rules card's foot: kind 'refused' (ChartBridge's own, kept until the next try), 'auto' (why it cannot change
     now, written by renderPanel), or '' (this page's: an error before sending, or "Sent.") */
  function rulesWhy(t, kind) { const w = q('[data-k="rulesWhy"]'); if (!w) return; w.dataset.kind = kind || ''; put(w, 'textContent', t); }
  function modeWhy(t) { const w = q('[data-k="modeWhy"]'); if (!w) return; w.dataset.refused = '1'; put(w, 'hidden', false); put(w, 'textContent', t); setTimeout(() => { delete w.dataset.refused; renderPanel(); }, 6000); }

  /* ---------------- actions */
  function sendAgent(m, kind) {
    if (!m) return false;
    const c = cid();
    m = Object.assign({ type: m.type, cid: c }, m);            // the contract's order: type, cid, then the message's own keys
    const no = refusal(m);
    if (no) { notice({ kind: 'refused', level: 'amber', text: no }); return false; }   // 1.51.0: Praetorian's gate, said as it is
    if (!S.signedIn || !sendRaw(m)) { notice({ kind: 'refused', level: 'amber', text: 'Not sent: not signed in to ChartBridge.' }); return false; }
    S.pending.set(c, { kind, agent: typeof m.agent === 'string' ? m.agent : '' });
    setTimeout(() => S.pending.delete(c), 15000);
    return c;                                                  // its cid (truthy): a job keeps it to match a refusal (X2)
  }
  /* a short "Sent." under a button, gone after a few seconds unless something else was written there since */
  function sentLine(k, t) {
    const el = q('[data-k="' + k + '"]'); if (!el) return;
    put(el, 'textContent', t);
    setTimeout(() => { if (el.textContent === t) put(el, 'textContent', ''); }, 6000);
  }
  function others() { return { bot: S.bot, copier: S.copier, agents: agents.list() }; }
  /* 1.27.0: the one picker's choices: None, the groups, single accounts (AC.pickerChoices) */
  function choicesFor(a) {
    const c = AC.pickerChoices(S.accounts, S.groups, a, others());
    if (gated && a && noHome(a.agent)) return c.map(x => (!x || x.kind === 'none' || x.current ? x : Object.assign({}, x, { ok: false, text: (x.text || x.label || x.name || x.value) + ': not while it has no home (None only)' })));   // 1.52.0, item 5
    return praetorian ? AC.prChoices(c, n => V3.accountOk(n)) : gated ? AC.prChoices(c, n => V3.accountOk(n), { name: tabName, groupOk: id => V3.groupOk(id), notHere: V3.notHere }) : c;   // 1.51.0: Praetorian offers your personal account, Sim and None only
  }
  function ctxNow(a) { return { workingEntry: AC.workingEntries(S.orders.values(), a).length > 0, openProposals: props.open(a.agent).length, roots: servedRoots(), version: S.version, askedMode: S.acctAsk ? S.acctAskMode : a.mode }; }
  /* DECISION w: while a build that is not a hero runs, no LIVE account (it fails closed: his hello says so without the helper) */
  function liveBlocked(a, name) {
    if (!name) return '';   // None trades nothing: never blocked (DECISION 2026-10-14e)
    const ch = choicesFor(a).find(x => x.value === name);   // 1.27.0: a group is Sim only when every member is
    return AH ? AH.accountBlock(a, helperOf(a.agent), ch ? ch.sim : undefined) : '';
  }
  function sendAccount(name) {
    const a = cur(); if (!a) return;
    const blocked = liveBlocked(a, name);
    if (blocked) { S.acctAsk = ''; put(q('[data-k="acctWhy"]'), 'textContent', blocked); renderPanel(); return; }
    const r = AC.accountChange(a, name, choicesFor(a), ctxNow(a));
    if (r.error) { put(q('[data-k="acctWhy"]'), 'textContent', r.error); return; }
    /* 1.52.0 (answers B4-2, item 6): on Praetorian and Legion a move goes only in Shadow: the link sends Shadow first */
    const viaShadow = gated && a.mode !== 'shadow';
    if (sendAgent(r.msg, 'account')) { S.acctEdit = false; S.acctAsk = ''; sentLine('acctWhy', viaShadow ? 'Sent: Shadow first, then the change once ChartBridge shows Shadow; set its mode again after.' : 'Sent: its mode (' + AC.MODE_NAME[r.msg.keepMode] + ') is kept.'); }
    renderPanel();
  }
  function openRules() {
    const a = cur(); if (!a) return;
    const f = AC.rulesForm(a.rules), served = servedRoots();
    q('[data-k="rRoots"]').innerHTML = AC.RULE_ROOTS.map(r => {
      const on = served.includes(r);
      return '<label class="ag-rroot' + (on ? '' : ' off') + '" title="' + (on ? r + ': at most ' + AC.CEILING[r] + ' (ChartBridge\'s ceiling)' : r + ' is not traded on this ChartBridge') + '"><input type="checkbox" data-root="' + r + '" data-parity="LR03-root"' + (f.roots.includes(r) ? ' checked' : '') + (on ? '' : ' disabled') + '>' +
        '<span class="mono">' + r + '</span><input class="ag-in ag-qty" type="number" min="1" max="' + AC.CEILING[r] + '" step="1" data-qty="' + r + '" data-parity="LR03-qty" value="' + esc(f.maxQty[r]) + '"' + (on ? '' : ' disabled') + ' aria-label="' + r + ' size at most (1 to ' + AC.CEILING[r] + ')"><span class="ag-lbl">max ' + AC.CEILING[r] + '</span></label>';
    }).join('');
    for (const k of ['entryFrom', 'entryUntil', 'flatAt', 'maxExpireSec', 'maxTrades', 'maxLosses']) q('[data-r="' + k + '"]').value = f[k];
    /* ChartBridge 0.6.18: Market entry and No target, shown only to a ChartBridge that knows them */
    const flags = AC.atLeast(S.version, '0.6.18');
    for (const [k, r] of [['rMarket', 'marketEntry'], ['rNoTarget', 'noTarget']]) { q('[data-k="' + k + '"]').hidden = !flags; q('[data-r="' + r + '"]').checked = flags && f[r] === true; }
    /* ChartBridge 0.6.28: Stop entry, shown only to a ChartBridge that knows it */
    const stopFlag = AC.atLeast(S.version, '0.6.28');
    q('[data-k="rStop"]').hidden = !stopFlag; q('[data-r="stopEntry"]').checked = stopFlag && f.stopEntry === true;
    /* the window alone (0.5.4, in a trade): every other input shows its value, closed */
    const wo = AC.rulesEditable(a, ctxNow(a)).windowOnly;
    for (const el of q('[data-k="rulesEdit"]').querySelectorAll('input')) if (!['entryFrom', 'entryUntil', 'flatAt'].includes(el.dataset.r)) el.disabled = wo || el.disabled;
    if (!wo) for (const el of q('[data-k="rulesEdit"]').querySelectorAll('input[data-r]')) el.disabled = false;
    S.rulesEdit = true; S.rulesWindowOnly = wo; S.rulesAsk = null; rulesWhy('');
    renderPanel();
    const first = q('[data-k="rRoots"] input'); if (first) first.focus();
  }
  function saveRules() {
    const a = cur(); if (!a) return;
    const form = { roots: [...q('[data-k="rRoots"]').querySelectorAll('input[data-root]')].filter(x => x.checked).map(x => x.dataset.root), maxQty: {} };
    for (const x of q('[data-k="rRoots"]').querySelectorAll('input[data-qty]')) form.maxQty[x.dataset.qty] = x.value;
    for (const k of ['entryFrom', 'entryUntil', 'flatAt', 'maxExpireSec', 'maxTrades', 'maxLosses']) form[k] = q('[data-r="' + k + '"]').value;
    for (const k of ['marketEntry', 'noTarget', 'stopEntry']) form[k] = q('[data-r="' + k + '"]').checked;   // ChartBridge 0.6.18; 0.6.28: stopEntry
    const r = AC.rulesChange(a, form, ctxNow(a));
    if (r.error) { rulesWhy(r.error); return; }
    if (r.ask) { S.rulesAsk = r; renderPanel(); const y = q('[data-act="rulesNo"]'); if (y) y.focus(); return; }   // asked once, in the page
    sendRules(r.msg);
  }
  function sendRules(msg) {
    S.rulesAsk = null;
    if (sendAgent(msg, 'rules')) { S.rulesEdit = false; rulesWhy(''); sentLine('rulesWhy', 'Sent.'); }
    renderPanel();
  }
  function onViewClick(e) {
    const t = e.target, a = cur();
    const mode = t.closest('[data-mode]'), act = t.closest('[data-act]'), flt = t.closest('[data-filter]'), row = t.closest('button[data-row]'), mo = t.closest('button[data-motion]');
    const go = t.closest('button[data-goto]'), oo = t.closest('button[data-onoff]');
    if (go) { goTo(go.dataset.goto); return; }
    if (oo && a && HC && !oo.disabled) {
      if (oo.dataset.onoff === 'on') { helperOn(a); return; }
      offPressed(a); return;
    }
    if (flt) { S.feedFilter = flt.dataset.filter; writeJson(K.feed, { filter: S.feedFilter }); renderFeed(); return; }
    if (row) { openDrawer(row.dataset.row); return; }
    if (mo) { S.motion = AC.setMotionPref(storage, mo.dataset.motion); renderMotion(); return; }
    if (act && act.dataset.act === 'drawerClose') { closeDrawer(); return; }
    /* 1.28.0: the board */
    if (act && ['board', 'boardClose', 'killAll', 'bOpen', 'bKill', 'bAssign', 'bPickGo', 'bYes', 'bCancel', 'bStart', 'bSdClear'].includes(act.dataset.act)) {
      const k = act.dataset.act;
      if (k === 'board' || k === 'boardClose') { S.board = k === 'board'; writeJson(K.board, S.board); render(); }
      else if (k === 'killAll') killAll();
      else if (k === 'bOpen') { S.board = false; writeJson(K.board, false); choose(act.dataset.agent, true); unmountChart(); render(); }
      else if (k === 'bKill') { const x = agents.get(act.dataset.agent); if (x && !x.killed) { if (sendAgent(AC.killMsg(x.agent, true), 'kill')) boardSay('Kill switch on sent for ' + AC.agentName(x) + '.'); } }
      else if (k === 'bAssign') { if (praetorian) boardSay('Not on Praetorian: groups are on Legion, set up from Legion\'s trader desk.'); else if (lgNoGroup(act.dataset.gid)) boardSay(lgNoGroup(act.dataset.gid)); else assignPressed(act.dataset.gid); }   // 1.51.0
      else if (k === 'bPickGo') { const sel = q('[data-k="bPickSel"]'); if (B.pick && sel) assignGo(B.pick.gid, B.pick.agent, sel.value, B.pick.killed); }
      else if (k === 'bYes') { if (B.ask && H.slow) boardSay(SLOW_SENT); else if (B.ask) { const x = B.ask; const ag = agents.get(x.agent); const why = AH.slotFree(ag || { agent: x.agent }, H.status, helperReach()); if (!ag || why) { B.ask = null; boardSay('Nothing was sent: ' + (why || 'that agent is gone') + '. Press Assign hero again.'); } else assignSend(x.gid, x.agent, x.build, x.msg, x.killed); } }   // fix round 1: the free slot asked again at Continue
      else if (k === 'bCancel') { B.pick = null; B.ask = null; boardSay('Nothing was sent.'); }
      else if (k === 'bStart') boardStart(act.dataset.agent, act.dataset.build);
      else if (k === 'bSdClear') { const m = AC.standDownClearMsg(act.dataset.build, act.dataset.gid); if (m && sendAgent(m, 'sdClear')) boardSay('Clear stand-down sent for ' + act.dataset.build + '.'); }   // 1.29.0: one click
      return;
    }
    if (!a) return;
    if (mode && !mode.disabled) {
      const m = mode.dataset.mode;
      if (claiming && claiming.agent === a.agent) {
        if (m === 'auto') { modeWhy('Still claiming the firm for this PC: wait for it, or press Shadow to cancel.'); return; }
        endClaim(); modeWhy('Claim cancelled: nothing was armed.'); renderPanel(); if (a.mode === m) return;
      }
      if (a.mode === m) return;
      if (m === 'auto') {
        // a second click within 4 s confirms; one under 400 ms after the first is the same double-click and is ignored
        const step = BC.confirmStep(S.autoConfirm ? { at: S.autoAt, until: S.autoConfirm } : null, Date.now());
        if (step === 'ignore') return;
        if (step === 'arm') { S.autoConfirm = Date.now() + AC.CONFIRM_MS; S.autoAt = Date.now(); renderPanel(); tick(); setTimeout(renderPanel, AC.CONFIRM_MS + 100); return; }
      }
      S.autoConfirm = 0;
      if (m === 'auto' && claimHook && !praetorian) {
        if (claiming) { modeWhy('Still claiming the firm for ' + claiming.agent + ': wait for it, or press its Shadow to cancel.'); return; }
        const probe = AC.modeMsg(a.agent, 'auto'), no = probe ? refusal(Object.assign({ type: probe.type, cid: 'claim' }, probe)) : 'Not sent: no message.';
        if (no) { notice({ kind: 'refused', level: 'amber', text: no }); modeWhy(no); return; }   // the gate first: a refused Auto claims nothing
        const id = a.agent, seq = ++claimSeq;
        claiming = { agent: id, words: 'Claiming the firm for this PC: asking The Desk...', seq };
        renderPanel();
        Promise.resolve().then(() => claimHook([{ name: AC.agentName(a), seats: AC.gateAccounts(a) || [] }], t => { if (claiming && claiming.seq === seq) { claiming.words = String(t || ''); renderPanel(); } }))
          .then(r => r, e => ({ ok: false, why: 'The claim failed (' + String(e && e.message ? e.message : e).slice(0, 200) + '): nothing was armed.' }))
          .then(r => {
            if (!claiming || claiming.seq !== seq) return;          // cancelled meanwhile
            claiming = null;
            if (!r || r.ok !== true) { const w = (r && r.why) || 'The claim failed: nothing was armed.'; notice({ kind: 'refused', level: 'amber', text: w }); modeWhy(w); renderPanel(); return; }
            const now = agents.get(id);
            if (!now || now.mode === 'auto') { renderPanel(); return; }
            const c = sendAgent(AC.modeMsg(id, 'auto'), 'mode');   // checked again by the gate as it goes
            if (c && r.words) modeWhy(r.words + ' Auto sent.');
            renderPanel();
          });
        return;
      }
      sendAgent(AC.modeMsg(a.agent, m), 'mode');
      renderPanel();
      return;
    }
    if (!act) return;
    const k = act.dataset.act;
    if (k === 'kill') {
      /* N1 (the R12 review): the kill switch ends any claim that waits on this page, so no Auto follows it */
      if (claiming) { endClaim(); modeWhy('Claim cancelled by the kill switch: nothing was armed.'); }
      else if (typeof o.claimCancel === 'function') { try { o.claimCancel(); } catch (x) { /* its own */ } }
      // instant on, always; release with a second click within 4 s (it lets the agent trade again). A click within 1 s of a
      // kill-on is the same press (a double click): nothing more is sent, and it never arms the release either
      if (AC.killOnRepeat(S.killOnAt, Date.now())) return;
      if (!a.killed) { S.killOnAt = Date.now(); sendAgent(AC.killMsg(a.agent, true), 'kill'); return; }
      const step = BC.confirmStep(S.killConfirm ? { at: S.killAt, until: S.killConfirm } : null, Date.now());
      if (step === 'ignore') return;
      if (step === 'arm') { S.killConfirm = Date.now() + AC.CONFIRM_MS; S.killAt = Date.now(); renderPanel(); setTimeout(renderPanel, AC.CONFIRM_MS + 100); return; }
      S.killConfirm = 0;
      sendAgent(AC.killMsg(a.agent, false), 'kill');
      renderPanel();
    } else if (k === 'acctOpen') {
      S.acctEdit = true; S.acctAsk = ''; put(q('[data-k="acctWhy"]'), 'textContent', '');
      /* 1.27.0 (Anthony 2026-10-15): one list: None first (DECISION 2026-10-14e: nothing trades on it), then the groups, then
         single accounts; one that cannot be taken shows why and is not offered */
      const sel = q('[data-k="acctSel"]'), list = choicesFor(a);
      sel.replaceChildren(...list.map(c => { const op = new Option(c.text, c.value); op.disabled = !c.ok && !c.current; return op; }));
      sel.value = AC.agentAccount(a).value;
      if (gated && noHome(a.agent)) put(q('[data-k="acctWhy"]'), 'textContent', 'It has no home: only None is offered here, and it goes only while ChartBridge says it is flat.');   // 1.52.0, item 5
      else if (!list.some(c => c.ok && c.kind !== 'none')) put(q('[data-k="acctWhy"]'), 'textContent', 'No other account or group is free and tradable: check one on the Accounts tab.');
      renderPanel(); sel.focus();
    } else if (k === 'acctCancel' || k === 'acctNo') { S.acctEdit = false; S.acctAsk = ''; put(q('[data-k="acctWhy"]'), 'textContent', ''); renderPanel(); }
    else if (k === 'acctSave') {
      const name = q('[data-k="acctSel"]').value;
      const blocked = liveBlocked(a, name);
      if (blocked) { put(q('[data-k="acctWhy"]'), 'textContent', blocked); return; }
      const r = AC.accountChange(a, name, choicesFor(a), ctxNow(a));
      if (r.error) { put(q('[data-k="acctWhy"]'), 'textContent', r.error); return; }
      if (r.live) { S.acctAsk = name; S.acctAskMode = a.mode; put(q('[data-k="acctWhy"]'), 'textContent', ''); renderPanel();   // the mode recorded once, as the question opens
        const y = q('[data-act="acctYes"]'); if (y) y.focus(); return; }   // asked once, in the page
      sendAccount(name);
    } else if (k === 'acctYes') {
      if (!S.acctAsk) return;
      const stale = AC.askStale(S.acctAskMode, a);   // checked again at the click (an agent message may not have redrawn yet)
      if (stale) { S.acctAsk = ''; S.acctAskMode = ''; put(q('[data-k="acctWhy"]'), 'textContent', stale); renderPanel(); return; }
      sendAccount(S.acctAsk);
    }
    else if (k === 'hFlatOff') flattenThenOff();
    else if (k === 'hAskNo') { H.ask = null; helperSay('He stays on. Nothing was sent.'); renderPanel(); }
    else if (k === 'hSave') helperSave(a);
    else if (k === 'rulesOpen') openRules();
    else if (k === 'rulesCancel') { S.rulesEdit = false; S.rulesAsk = null; rulesWhy(''); renderPanel(); }
    else if (k === 'rulesYes') { if (S.rulesAsk) sendRules(S.rulesAsk.msg); }
    else if (k === 'rulesNo') { S.rulesAsk = null; renderPanel(); }
    else if (k === 'rulesSave') saveRules();
    else if (k === 'popout') popOut();
    else if (k === 'chartMax') setMax(!S.max);
  }
  /* Layout 5: the chart maximized over the whole centre column (the grid makes way) with its strip of figures; the controls and
     the proposal never move and are never covered. The button, a double click on the chart's head bar (a double click in the
     chart itself keeps the chart's own: it resets the view), or Escape with the focus inside the chart's panel (no page-wide key
     handler, as the drawer) */
  function setMax(on) {
    if (!view || S.max === !!on) return;
    S.max = !!on;
    tog(q('[data-k="centre"]'), 'ag-maxed', S.max);
    const b = q('[data-act="chartMax"]'); attr(b, 'aria-pressed', String(S.max)); put(b, 'textContent', S.max ? 'Restore' : 'Maximize');
    put(q('[data-k="cstrip"]'), 'hidden', !S.max);
    renderLive();
  }
  function popOut() {
    const w = window.open('agent.html', 'chartbridge-agent', 'popup=yes,width=1500,height=920');
    if (w) { try { w.focus(); } catch (e) { /* another window */ } } else notice({ kind: 'status', level: 'amber', text: 'The browser blocked the new window: allow pop-ups for this page.' });
  }
  if (view) {
    view.addEventListener('click', onViewClick);
    view.addEventListener('change', e => {
      if (e.target.closest('[data-k="pick"]')) { choose(e.target.value); unmountChart(); render(); return; }
      if (e.target.closest('[data-k="hPick"]')) { const a = cur(); if (a) H.pick[a.agent] = e.target.value; renderPanel(); return; }
      if (e.target.closest('[data-k="tf"]')) { S.chartTf = TF_NAMES[e.target.value] ? e.target.value : 'm1'; writeJson(K.chart, { tf: S.chartTf }); if (S.chart) S.chart.setView({ tf: S.chartTf }); renderChartHead(); return; }
      if (e.target.closest('[data-k="chartRoot"]')) { S.wantRoot = e.target.value; unmountChart(); if (S.shown) mountChart(); }
    });
    /* Escape closes the drawer only while the focus is inside it: no keydown handler on the document, so the page's order
       hotkeys and its own Escape (menus, dialogs) are never touched */
    const dr = q('[data-k="drawer"]');
    if (dr) dr.addEventListener('scroll', moreBelow, { passive: true });
    if (dr) dr.addEventListener('keydown', e => { if (e.key === 'Escape' && !e.defaultPrevented && !e.isComposing) { e.preventDefault(); closeDrawer(); } });
    view.addEventListener('keydown', e => { if (e.key === 'Enter' && e.target.closest('.ag-rform input')) { e.preventDefault(); saveRules(); } });
    const cp = q('[data-k="chartPanel"]'), ch = q('[data-k="charthead"]');
    if (cp) cp.addEventListener('keydown', e => { if (e.key === 'Escape' && S.max && !e.defaultPrevented && !e.isComposing) { e.preventDefault(); setMax(false); } });
    if (ch) ch.addEventListener('dblclick', e => { if (!e.target.closest('button, select, input, .chart-live')) setMax(!S.max); });
  }

  /* ---------------- the Agent tab's chart: a normal live chart on the window's feed, never animated, takes no orders */
  const chartHost = { pressOff: () => 'His desk\'s chart is for watching: it takes no orders. Its lines are the agent\'s own working orders.', place: () => {}, move: () => {}, cancel: () => {} };
  /* the chart's root: the one picked here, else the position's, else a working entry's, else the agent's first root */
  function rootFor(a) {
    const roots = (AC.parseRules(a && a.rules) || { roots: [] }).roots.filter(r => S.instruments[r] || !Object.keys(S.instruments).length);
    if (S.wantRoot && roots.includes(S.wantRoot)) return S.wantRoot;
    if (a && a.position && a.position.root) return a.position.root;
    const w = a ? AC.workingEntries(S.orders.values(), a)[0] : null;
    if (w) return w.root;
    const p = a ? props.open(a.agent)[0] : null;
    if (p && p.root) return p.root;
    return a && a.lastPlan && roots.includes(a.lastPlan.root) ? a.lastPlan.root : roots[0] || 'MNQ';
  }
  function mountChart() {
    if (!view || S.chart || !window.ChartLive || !o.feed || !cur()) return;
    const body = q('[data-k="chart"]');
    S.chartRoot = rootFor(cur());
    S.chart = window.ChartLive.mount(body, {
      feed: o.feed, paneId: 'agent', storagePrefix: (o.storagePrefix || '') + KP, toolbar: false, compact: true, trade: chartHost,
      view: { root: S.chartRoot, tf: S.chartTf },
      onStatus: s => { if (s.state === 'live') { S.contract = typeof s.contract === 'string' ? s.contract : ''; renderChartHead(); } },
    });
    q('[data-k="ind"]').append(S.chart.indicators, S.chart.chips);
    if (S.chart.badge) q('[data-k="ind"]').append(S.chart.badge);
    q('[data-k="tf"]').value = S.chartTf;
    renderChartHead(); renderChartLines(true); renderTrips();
  }
  function unmountChart() {
    if (!S.chart) return;
    const c = S.chart; S.chart = null; linesSig = '';
    try { c.destroy(); c.indicators.remove(); c.chips.remove(); if (c.badge) c.badge.remove(); } catch (e) { /* gone */ }
  }
  function renderChartHead() {
    if (!view) return;
    put(q('[data-k="chartName"]'), 'textContent', (S.contract && S.contract.split(' ')[0] === S.chartRoot ? S.contract : S.chartRoot || 'MNQ') + ' · ' + TF_NAMES[S.chartTf]);
    const a = cur(), roots = (AC.parseRules(a && a.rules) || { roots: [] }).roots, sel = q('[data-k="chartRoot"]');
    const html = roots.map(r => '<option value="' + esc(r) + '">' + esc(r) + '</option>').join('');
    if (sel.dataset.html !== html) { sel.dataset.html = html; sel.innerHTML = html; }
    put(sel, 'value', S.chartRoot); put(sel, 'hidden', roots.length < 2);
  }
  let linesSig = '';
  function renderChartLines(force) {
    if (!S.chart) { linesSig = ''; return; }
    const a = cur();
    if (!a) return;
    if (S.chartRoot !== rootFor(a)) { unmountChart(); if (S.shown) mountChart(); return; }
    const r = S.chartRoot, list = [...S.orders.values()].filter(x => x.root === r && AC.isAgentMark(x, a));
    const pos = a.position && a.position.root === r && a.position.qty ? { qty: a.position.qty, avgPrice: a.position.avgPrice } : null;
    const sig = JSON.stringify([list, pos, a.account, r]);
    if (sig === linesSig && force !== true) return;
    linesSig = sig;
    const OT = window.OrderTicket, out = [];
    for (const x of list) { out.push(x); if (OT && OT.plannedLines && x.planned) { try { for (const l of OT.plannedLines(x, tickOf(r)).lines) out.push(l); } catch (e) { /* older order-ticket.js */ } } }
    S.chart.setTrade({ root: r, account: a.account || '', live: false, orders: out, position: pos, pointValue: (S.instruments[r] && +S.instruments[r].pointValue) || 0, qty: 1 });
    renderChartHead();
  }
  function renderTrips() { if (S.chart && S.chart.chart) { S.chart.chart.setLayers({ trades: true }); S.chart.chart.setTrades(trips()); } }

  /* ---------------- the tab */
  function showTab(on) {
    on = !!on || popout;
    if (on === S.shown) return;
    S.shown = on;
    if (GRID) GRID.set({ shown: on });
    if (typeof o.onTab === 'function') o.onTab(on);
    if (!on) unmountChart();
    render();
    placeNotes();
    seenNow();
    if (on) pollHelper();
  }
  if (tabBtn) tabBtn.addEventListener('click', () => showTab(!S.shown));

  if (popout) S.shown = true;
  renderMotion();
  const unlisten = V3 ? V3.listen({ message: onMessage, closed: () => lost() }) : () => {};
  render();
  placeNotes();
  loadKeys();
  if (S.shown) pollHelper();

  const api = {
    VERSION,
    /** the workspace's hello (its order connection's): with an older ChartBridge the v3 connection never opens, so the tab
        says what it lacks from this one */
    hello(m) {
      if (m && Array.isArray(m.features) && m.features.includes('v3')) return;
      S.v3 = false; S.version = m && typeof m.version === 'string' ? m.version : ''; render();
    },
    keysChanged() {
      loadKeys();
      for (const x of cards.values()) if (!x.ended) both(x, el => {
        const n = el.querySelector('[data-k="msg"]'), t = n ? n.textContent : '';
        el.innerHTML = propHtml(x.p);
        if (t) put(el.querySelector('[data-k="msg"]'), 'textContent', t);
        if (props.answered(x.p.agent, x.p.id)) for (const b of el.querySelectorAll('button')) b.disabled = true;   // answered: waiting for ChartBridge
      });
      tick();
    },
    showTab, shown: () => S.shown, seenCheck: () => seenNow(),   // 1.52.0: Legion's desk asks again when its fold opens
    /** agents are known: the copilot keys work for them too */
    on: () => agents.size() > 0,
    layoutChanged(name) { S.layout = String(name || ''); if (S.shown && !popout) showTab(false); },
    choose: id => { choose(id); unmountChart(); render(); },
    /** the agent that owns (account, root) by ChartBridge's owner lock, or '' (the order ticket refuses a resting order there) */
    ownerOf: (account, root) => AC.pairOwner(agents.list(), S.orders.values(), account, root),
    answer: (agent, id, ans) => answer(agent, id, ans),
    /** 1.36.0, read only: the agents ChartBridge lists, and what the Agents strip (live/agents-strip.js) shows of one, from what
        this tab already holds (his `agent` message, his stream newest first, his closed trades today, his open position's first
        fill and its risk, his working orders, the PC helper's spend as last read). Sends nothing. */
    glanceIds: () => agents.ids(),
    glance: id => glanceOf(id, fillsDay(), risksDay()),
    /** every agent's glance from ONE read of the day's fills and risks (the Agents strip reads it once a second) */
    glances: () => { const f = fillsDay(), r = risksDay(); return agents.ids().map(id => glanceOf(id, f, r)).filter(Boolean); },

    /* read only, for the tests and the console */
    state: () => ({ v3: S.v3, version: S.version, signedIn: S.signedIn, shown: S.shown, chosen: S.chosen, agents: agents.list().map(a => Object.assign({}, a)),
      proposals: [...cards.values()].map(x => ({ agent: x.p.agent, id: x.p.id, ended: !!x.ended })),
      others: otherCounts().map(x => ({ key: x.key, name: x.name, n: x.n })), corner: cornerLine && !cornerLine.hidden ? cornerLine.textContent : '', offText: AC.offText(offCtx()),
      feed: S.chosen ? feed.counts(S.chosen) : { notes: 0, plans: 0 }, light: cur() ? lightNow(cur()) : null, drawer: S.drawer, motion: S.motion, chart: !!S.chart, chartRoot: S.chartRoot, orders: [...S.orders.values()].map(x => ({ id: x.id, by: x.by, role: x.role, root: x.root, planId: x.planId })), trips: trips() }),
    chart: () => (S.chart ? S.chart.chart : null),
    /** 1.28.0, read only (tests): the board's rows and its line */
    board: () => Object.assign({ shown: S.board, line: B.line, job: B.job ? Object.assign({}, B.job) : null }, boardModel()),
    /** Layout 5, read only (tests): the grid canvas, the chart maximized, his trades in R, his heat */
    layout5: () => { const a = cur(); return { grid: GRID ? GRID.state() : null, max: S.max, r: a ? rNow(a) : null, heat: a ? AC.heatNow(a, S.orders.values(), pointValue) : null, risks: risksDay().map }; },
    destroy() { TURNING.delete(api0); shareSync(); if (GRID) GRID.destroy(); unlisten(); unroute(); unmountChart(); if (resizeObs) resizeObs.disconnect(); if (rulesObs) rulesObs.disconnect(); clearTimeout(othersTimer); clearTimeout(helperTimer); clearTimeout(flatTimer); clearTimeout(assignTimer); clearTimeout(startTimer); S.shown = false; placeNotes(); if (propBox) propBox.classList.remove('ag-hide'); if (cornerLine) document.body.classList.remove('ag-agents'); if (cornerLine) cornerLine.remove(); clearTimeout(timer); },
  };
  return api;
}

window.AgentDesk = { create, VERSION, turningOff };
})();
