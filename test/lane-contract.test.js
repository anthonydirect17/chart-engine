// The lane contract (lane/1, nt8/LANE_CONTRACT.md) and its summary in nt8/PROTOCOL.md "The lane contract": frozen before the
// bot module is built, so these tests hold the two texts to each other (the states, the codes, the handshake) and hold the roll
// date the module disarms at to ChartBridge's own calendar roll (nt8/ChartBridgeRoll.cs, 0.8.3) and the shared CME calendar.
// Nothing here reads code that follows the contract yet: the module is a later release with its own review.
'use strict';
const test = require('node:test');
const assert = require('node:assert');
const fs = require('node:fs');
const path = require('node:path');
const S = require('../shared/shared_calendar.js');

const NT8 = path.join(__dirname, '..', 'nt8');
const read = f => fs.readFileSync(path.join(NT8, f), 'utf8');
const contract = read('LANE_CONTRACT.md');
const protocol = read('PROTOCOL.md');
const summary = protocol.slice(protocol.indexOf('### The lane contract (lane/1'), protocol.indexOf('### The calendar roll (0.8.3)'));

const STATES = ['empty', 'setting up', 'armed waiting', 'live', 'holding', 'flat time', 'day stopped', 'stood down', 'killed', 'held', 'stopped'];
const ARM = ['ARM_STRICT', 'LANE_UNKNOWN', 'CONTRACT', 'ARM_KILLED', 'ARM_EXPOSED', 'ARM_STAGE', 'ARM_SEAT', 'ARM_PICK', 'ARM_PICK_SHA', 'ARM_RULES', 'ARM_SIZE', 'ARM_ROLL', 'ARM_SAVE'];
const GO = ['GO_PICK', 'GO_HOLD', 'GO_SEAT', 'GO_RUNTIME', 'GO_SIZE'];
const STOP = ['STOP_ANTHONY', 'STOP_KILL', 'STOP_FLAG', 'STOP_RESTART', 'STOP_ROLL', 'STOP_LANE_CHANGE', 'STOP_PICK_CHANGED', 'STOP_RUNTIME_CHANGED'];

test('lane/1: the contract file exists, is frozen and says it is built in 0.9.0, not installed', () => {
  assert.match(contract, /^# The lane contract \(`lane\/1`\)/);
  assert.match(contract, /\*\*Status: frozen as written; built in ChartBridge 0\.9\.0, not installed\.\*\*/);
  assert.match(contract, /A change to anything below is\s+`lane\/2`, never an edit of `lane\/1`/);
  assert.ok(summary.length > 500, 'PROTOCOL.md carries the summary, before the calendar roll');
  assert.match(summary, /`nt8\/LANE_CONTRACT\.md` is the whole text and wins over this summary/);
});

test('lane/1: the fixed list of states, in the order they are reported, in both texts', () => {
  const table = STATES.map(s => '| `' + s + '` |');
  for (const row of table) assert.ok(contract.includes(row), 'the state table has ' + row);
  assert.ok(contract.replace(/\s+/g, ' ').includes('in the order ' + ['killed', 'stopped', 'held', 'stood down', 'day stopped', 'flat time', 'holding', 'live', 'armed waiting', 'setting up', 'empty'].map(s => '`' + s + '`').join(', ')));
  assert.ok(summary.replace(/\s+/g, ' ').includes(STATES.map(s => '`' + s + '`').join(', ')), 'the summary lists the same states');
});

test('lane/1: every code is in the contract\'s Arm checks, its held and stopped lists, its code table and the summary', () => {
  ARM.forEach((c, i) => assert.ok(contract.includes((i + 1) + '. `' + c + '`'), 'Arm check ' + (i + 1) + ' is ' + c));
  for (const c of GO) assert.match(contract, new RegExp('- `' + c + '`: '), c + ' is a pre-session check');
  for (const c of STOP) assert.match(contract, new RegExp('\\| `' + c + '` \\| '), c + ' disarms');
  const codeTable = contract.slice(contract.indexOf('## 10. Coded errors'), contract.indexOf('## 11.'));
  for (const c of [...ARM, ...GO, ...STOP, 'LANE_FILE', 'LANE_ARMED', 'GATE']) {
    assert.ok(codeTable.includes('`' + c + '`'), c + ' is in the code table');
    if (c !== 'LANE_FILE' && c !== 'LANE_ARMED') assert.ok(summary.includes('`' + c + '`'), c + ' is in the summary');
  }
  const all = new Set(contract.match(/`[A-Z][A-Z0-9_]+`/g).map(s => s.slice(1, -1)).filter(s => /_|^GATE$|^CONTRACT$/.test(s)));
  // ARM_OFF and ARM_APPLY: the two refusals the build defined beside the 13 (section 15, the review of 8181a69)
  for (const c of all) if (!/^PLAN_/.test(c)) assert.ok([...ARM, ...GO, ...STOP, 'LANE_FILE', 'LANE_ARMED', 'GATE', 'ARM_OFF', 'ARM_APPLY', 'GO_SHORT_DAY'].includes(c), 'no code outside the lists: ' + c);
  for (const c of ['ARM_OFF', 'ARM_APPLY']) assert.ok(contract.indexOf('`' + c + '`') > contract.indexOf('## 15. Defined at the build'), c + ' only in section 15');
  // 0.9.1 (Anthony's rule 3, 2026-12-16): GO_SHORT_DAY, the one hold added since, only in section 16, beside its one sentence
  assert.ok(contract.indexOf('`GO_SHORT_DAY`') > contract.indexOf('## 16. Added in ChartBridge 0.9.1'), 'GO_SHORT_DAY only in section 16');
  assert.ok(contract.replace(/\s+/g, ' ').includes('"No new entry today: a short day (an early close or a holiday halt); exits, flattens and stops still work"'));
  assert.ok(read('ChartBridgeGroups.cs').includes('public const string ShortDayWords = "No new entry today: a short day (an early close or a holiday halt); exits, flattens and stops still work";'), 'the contract\'s sentence is the code\'s');
});

test('lane/1: an Arm stands until stopped, every bot comes back disarmed, the roll disarms the lanes and the roll never disarms', () => {
  assert.match(contract, /This\s+replaces "Auto ends at 17:00 ET every day" \(0\.6\.18\)/);
  assert.match(contract, /\*\*Every bot comes back disarmed after a restart\*\* \(Anthony: "yes, I agree"\)/);
  assert.match(contract, /There is no restore/);
  assert.match(contract, /the module disarms every armed lane\s+whose pick trades a root of that pair: `stopped`, `STOP_ROLL`/);
  assert.match(contract, /the roll never disarms anyone itself/);
  assert.match(contract, /16:00 at the latest/);
  // the handshake
  assert.match(contract, /`agentHello` gains `contract` \(`lane\/1`\)/);
  assert.match(contract, /`welcome` gains `contract`/);
  assert.match(summary, /`agentHello` and `welcome` gain `contract` \(`lane\/1`\)/);
});

test('lane/1: a changed pick file or runtime build disarms (Anthony 2026-12-16, "Disarm, you re-arm"), never holds', () => {
  const s5 = contract.slice(contract.indexOf('## 5. An Arm stands until stopped'), contract.indexOf('## 6. Messages'));
  const flat = s5.replace(/\s+/g, ' ');
  assert.ok(flat.includes('**A changed pick or a changed runtime disarms** (Anthony 2026-12-16: "Disarm, you re-arm")'));
  assert.ok(flat.includes('the lane is disarmed (`STOP_PICK_CHANGED`, `STOP_RUNTIME_CHANGED`), never held, and Legion alerts'));
  assert.ok(flat.includes('It trades again only after Anthony checks and presses Arm'));
  assert.ok(flat.includes('checked before each session and at every `agentHello`'));
  // the held checks no longer hold on a sha or a build: each names the disarm instead
  assert.match(flat, /- `GO_PICK`: [^-]*sha256 is not the Arm's `pickSha` disarms, `STOP_PICK_CHANGED`/);
  assert.match(flat, /- `GO_RUNTIME`: [^-]*`build` is not the Arm's `runtime` disarms, `STOP_RUNTIME_CHANGED`/);
  assert.doesNotMatch(flat, /`GO_PICK`: the pick file is served and its sha256 is still/);
  // the change list and the summary
  const s11 = contract.slice(contract.indexOf('## 11. What changes from 0.8.3'), contract.indexOf('## 12.')).replace(/\s+/g, ' ');
  assert.ok(s11.includes('6. **A changed pick or runtime build disarms** (`STOP_PICK_CHANGED`, `STOP_RUNTIME_CHANGED`) and Legion alerts.'));
  const nums = contract.slice(contract.indexOf('## 11. What changes from 0.8.3'), contract.indexOf('## 12.')).match(/^\d+(?=\. \*\*)/gm).map(Number);
  assert.deepStrictEqual(nums, [1, 2, 3, 4, 5, 6, 7, 8, 9, 10, 11, 12], 'twelve changes, numbered in order');
  const sum = summary.replace(/\s+/g, ' ');
  assert.ok(sum.includes('a pick file or runtime build not the Arm\'s (`STOP_PICK_CHANGED`, `STOP_RUNTIME_CHANGED`; Anthony 2026-12-16, "Disarm, you re-arm": never held, Legion alerts'));
  assert.doesNotMatch(sum, /runtime's contract and build and the size/);
});

test('lane/1: the answered and the open questions', () => {
  const ans = contract.slice(contract.indexOf('## 13. Answered'), contract.indexOf('## 14.'));
  assert.match(ans, /"Disarm, you re-arm"/);
  assert.match(ans, /"Refuse the Arm"/);
  assert.match(ans.replace(/\s+/g, ' '), /the roll code never disarms; the bot module disarms its own lanes at `rollAt`/);
  const q = contract.slice(contract.indexOf('## 14. Open questions for Anthony'));
  assert.ok(contract.indexOf('## 14. Open questions for Anthony') > 0);
  assert.strictEqual((q.match(/^\d+\. \*\*/gm) || []).length, 2);
  assert.match(q, /This reading stands unless\s+Anthony says otherwise/);
});

test('lane/1 and PROTOCOL.md summary: plain hyphens only, nothing private', () => {
  for (const [name, text] of [['LANE_CONTRACT.md', contract], ['the summary', summary]]) {
    assert.doesNotMatch(text, /[\u2013\u2014]/, name + ': no em or en dashes');
    assert.doesNotMatch(text, /[A-Za-z0-9._%+-]+@[A-Za-z0-9.-]+\.[a-z]{2,}/, name + ': no e-mail address');
    assert.doesNotMatch(text, /\b(10|192\.168|172\.(1[6-9]|2\d|3[01]))\.\d+\.\d+/, name + ': no private address');
  }
});

// The roll date the lanes disarm at: the calendar roll's own rule (nt8/ChartBridgeRoll.cs), computed here from the shared CME
// calendar every PC carries. A pair is due from 17:00 New York on the Friday a week before expiry (the third Friday); its first
// session on the new contract is the first session after that Friday, which opens at 18:00 on the Sunday of expiry week.
const D = s => new Date(s + 'T00:00:00Z');
const iso = d => d.toISOString().slice(0, 10);
const addDays = (s, n) => iso(new Date(D(s).getTime() + n * 86400000));
function expiry(y, m) { let d = D(y + '-' + String(m).padStart(2, '0') + '-01'); while (d.getUTCDay() !== 5) d = new Date(d.getTime() + 86400000); return addDays(iso(d), 14); }

test('the roll date: the C# rule is the one the contract names (third Friday, due from the Friday a week before at 17:00)', () => {
  const roll = read('ChartBridgeRoll.cs');
  assert.match(roll, /while \(d\.DayOfWeek != DayOfWeek\.Friday\) d = d\.AddDays\(1\);\s*return d\.AddDays\(14\);/);
  assert.match(roll, /x\.AddDays\(-7\)\.AddHours\(17\)/);
  assert.match(roll, /NextSessionDay\(x\.AddDays\(-7\)\)/);
  assert.match(read('check/RollHarness.cs'), /RollAt\("03-27"\) == Et\(2027, 3, 12, 17, 0\) && ChartBridgeRollPair\.RollSession\("03-27"\) == D\(2027, 3, 15\)/);
});

test('the roll date from the shared CME calendar: March 2027 rolls at the Sunday 2027-03-14 18:00 open of its expiry week', () => {
  const cal = S.loadCalendar();
  const rows = [];
  for (const [y, m] of [[2026, 3], [2026, 6], [2026, 9], [2026, 12], [2027, 3], [2027, 6], [2027, 9], [2027, 12]]) {
    const x = expiry(y, m);
    const due = addDays(x, -7);                     // a Friday, 17:00 New York
    const first = cal.nextSession(due);             // the first session dated after it
    const opens = addDays(first, -1);               // a session opens 18:00 the evening before its date
    assert.strictEqual(D(due).getUTCDay(), 5, 'due on a Friday: ' + due);
    assert.ok(cal.isSession(x), 'expiry is a session: ' + x);
    assert.ok(first > due && first <= x, 'the first new session is in expiry week: ' + first);
    rows.push([y + '-' + m, x, due, first, opens]);
  }
  const mar27 = rows.find(r => r[0] === '2027-3');
  assert.deepStrictEqual(mar27.slice(1), ['2027-03-19', '2027-03-12', '2027-03-15', '2027-03-14']);
  assert.strictEqual(D(mar27[4]).getUTCDay(), 0, 'the new contract opens on a Sunday');
  assert.ok(contract.includes('due from 2027-03-12 17:00; the session of 2027-03-15, opening Sunday 2027-03-14 18:00,\n  is on 06-27'));
  const dec26 = rows.find(r => r[0] === '2026-12');
  assert.deepStrictEqual(dec26.slice(1), ['2026-12-18', '2026-12-11', '2026-12-14', '2026-12-13'], 'December 2026, as PROTOCOL.md says');
});

// 0.9.0: what the build defined where lane/1 left a shape open (section 15), held to the code that builds it
test('lane/1 as built (0.9.0): the feed row, the fills cursor, the handshake and the codes in the code', () => {
  const s15 = contract.slice(contract.indexOf('## 15. Defined at the build')).replace(/\s+/g, ' ');
  assert.ok(s15.includes('`seats` is `{"count": n, "groups": [group ids]}`'));
  assert.ok(s15.includes('carries `rulesSha` and `sizes`'));
  assert.ok(s15.includes('a line `#fillsFrom<TAB><id>`') && s15.includes('a top-level `"fillsFrom": <id>`'));
  assert.ok(s15.includes('with no cursor (a Legion that sends none) or one from another run, the last 24 hours as before'));
  const lanes = read('ChartBridgeLanes.cs'), legion = read('ChartBridgeLegion.cs'), agents = read('ChartBridgeAgents.cs');
  // the 13 Arm codes in the code, in the contract's order
  const at = ARM.map(c => lanes.indexOf('"' + c + '"', lanes.indexOf('// 1. ARM_STRICT')));
  assert.ok(at.every(i => i > 0), 'every Arm code is in laneArm');
  const order = ['ARM_STRICT', 'LANE_UNKNOWN', 'CONTRACT'].map(c => lanes.indexOf('code = "' + c + '"') >= 0 || lanes.indexOf('"' + c + '", "') >= 0);
  assert.ok(order.every(Boolean));
  const checks = ['// 4. ARM_KILLED', '// 5. ARM_EXPOSED', '// 6. ARM_STAGE', '// 7. ARM_SEAT', '// 8. ARM_PICK', '// 10. ARM_RULES', '// 11. ARM_SIZE', '// 12. ARM_ROLL', '// 13. ARM_SAVE'].map(c => lanes.indexOf(c));
  assert.ok(checks.every((x, i) => x > 0 && (i === 0 || x > checks[i - 1])), 'checks 4 to 13 in order in the code');
  for (const c of [...GO, ...STOP, 'LANE_FILE', 'LANE_ARMED']) assert.ok(lanes.includes('"' + c + '"'), c + ' is in the module');
  for (const st of STATES) assert.ok(lanes.includes('st = "' + st + '"'), 'the state ' + st + ' is reported');
  assert.match(legion, /"format\\":\\"legion\.pc\/1\\",\\"contract\\":\\"lane\/1\\"/);
  assert.match(legion, /"laneArm", "laneDisarm", "laneSave", "laneDelete", "laneDemote"/);
  assert.match(legion, /"\^#fillsFrom\\t\(/);
  assert.match(lanes, /\\"seats\\":\{\\"count\\":/);
  assert.match(lanes, /\\"groups\\":\[/);
  assert.match(agents, /\{ "agentHello", new\[\] \{ "type", "name", "build", "contract" \} \}/);
  assert.match(lanes, /public const string Contract = "lane\/1";/);
  // the review of 8181a69: no flag lets a page message past the lane guards; the guards run under the placement gate
  assert.doesNotMatch(lanes + agents, /laneApplying/);
  for (const t of ['agentPick', 'agentMode', 'agentRules']) assert.match(agents, new RegExp('lock \\(PlaceGate\\) return LaneGuard\\("' + t + '", d\\) \\?\\? Set'));
  assert.match(agents, /why = LaneGuard\("agentAccount", d\) \?\? SetAccountLocked\(d\);/);
  assert.match(lanes, /code = "ARM_OFF"/);
  assert.match(lanes, /code = "ARM_APPLY"/);
  assert.match(lanes, /RulesShaNow\(\) != a\.RulesSha\) \{ code = "STOP_LANE_CHANGE"/);
  assert.match(legion, /ChartBridgeRoster\.JsonMember\(answer, "fillsFrom"\)/);
});
