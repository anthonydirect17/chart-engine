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
const STOP = ['STOP_ANTHONY', 'STOP_KILL', 'STOP_FLAG', 'STOP_RESTART', 'STOP_ROLL', 'STOP_LANE_CHANGE'];

test('lane/1: the contract file exists, is frozen and says it is not built yet', () => {
  assert.match(contract, /^# The lane contract \(`lane\/1`\)/);
  assert.match(contract, /\*\*Status: frozen as written, not yet built\.\*\*/);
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
  for (const c of all) if (!/^PLAN_/.test(c)) assert.ok([...ARM, ...GO, ...STOP, 'LANE_FILE', 'LANE_ARMED', 'GATE'].includes(c), 'no code outside the lists: ' + c);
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

test('lane/1: the open questions are listed, not decided', () => {
  const q = contract.slice(contract.indexOf('## 13. Open questions for Anthony'));
  assert.ok(q.length > 0);
  assert.strictEqual((q.match(/^\d+\. \*\*/gm) || []).length, 4);
});

test('lane/1 and PROTOCOL.md summary: plain hyphens only, nothing private', () => {
  for (const [name, text] of [['LANE_CONTRACT.md', contract], ['the summary', summary]]) {
    assert.doesNotMatch(text, /[–—]/, name + ': no em or en dashes');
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
