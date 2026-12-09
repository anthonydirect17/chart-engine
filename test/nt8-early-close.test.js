// ChartBridge 0.8.0, the reset build's order path items 10 to 12 (Bot-Lab notes/RESET_BUILD_PLAN_2026-12-08.md): the pins a
// source read can hold. The behaviour is proved on Mono by nt8/check/OrderPathHarness.cs (inside check/orders.sh).
//  10. ChartBridge's early sessions (ChartBridgeCme.SharedEarlyRows) are the shared CME calendar's rows of kind early and halt,
//      row for row, with its covered range. NinjaTrader compiles only the add-on's .cs files, so the rows are carried there; a new
//      shared calendar (market-data's original, copied whole into shared/ and pinned by test/shared-calendar.test.js) fails here
//      until the table is copied again.
//  11. the agent message "expected" and its keys; 12. the held list's bound.
'use strict';
const test = require('node:test');
const assert = require('node:assert');
const fs = require('node:fs');
const path = require('node:path');

const ROOT = path.join(__dirname, '..');
const read = f => fs.readFileSync(path.join(ROOT, f), 'utf8');

test('ChartBridge\'s early sessions are the shared calendar\'s early and halt rows, row for row', () => {
  const cal = JSON.parse(read('shared/cme_calendar.json'));
  const want = cal.rows.filter(r => r.kind === 'early' || r.kind === 'halt').map(r => r.date + ' ' + r.close_ny);
  const cb = read('nt8/ChartBridge.cs');
  const m = cb.match(/private static readonly string\[\] SharedEarlyRows = \{([\s\S]*?)\};/);
  assert.ok(m, 'SharedEarlyRows is in nt8/ChartBridge.cs');
  const got = [...m[1].matchAll(/"([^"]*)"/g)].map(x => x[1]);
  assert.deepStrictEqual(got, want);
  assert.ok(want.length > 30 && want.includes('2026-11-27 13:15') && want.includes('2026-04-03 09:15'));
  const range = cb.match(/CalendarFrom = new DateTime\((\d+), (\d+), (\d+)\), CalendarTo = new DateTime\((\d+), (\d+), (\d+)\);/);
  assert.ok(range, 'CalendarFrom and CalendarTo are in nt8/ChartBridge.cs');
  const iso = (y, mo, d) => y + '-' + String(mo).padStart(2, '0') + '-' + String(d).padStart(2, '0');
  assert.strictEqual(iso(range[1], range[2], range[3]), cal.covered_from);
  assert.strictEqual(iso(range[4], range[5], range[6]), cal.covered_to);
});

test('the cut is Bot-Lab\'s: the close less 5 minutes, entries a minute before that flat', () => {
  const ag = read('nt8/ChartBridgeAgents.cs');
  assert.match(ag, /public const int EarlyFlatMin = 5, EarlyUntilMin = 1;/);
  for (const f of ['public static bool InWindow(Rules r, DateTime et)', 'public static bool FlatHours(Rules r, DateTime et)']) {
    const at = ag.indexOf(f);
    assert.ok(at > 0, f);
    assert.match(ag.slice(at, at + 400), /r = ForSession\(r, et\);/, f + ' reads the cut');
  }
  assert.match(ag, /public static bool AtFlatTime\(Rules r, DateTime et\) \{ return SessionSec\(et\) >= Sm\(ForSession\(r, et\)\.FlatAt\) \* 60; \}/);
});

test('the runner\'s expected position: its keys, never counted as an action, never an order', () => {
  const ag = read('nt8/ChartBridgeAgents.cs');
  assert.match(ag, /\{ "expected", new\[\] \{ "type", "account", "root", "side", "qty" \} \},/);
  assert.match(ag, /if \(type != "beat" && type != "expected" && !ChartBridgeAgents\.RateOk\(Actions\)\)/);
  const at = ag.indexOf('private void OnExpected(');
  const end = ag.indexOf('// ---------------------------------------------------------- the agent\'s orders', at);
  const body = ag.slice(at, end);
  assert.ok(at > 0 && end > at);
  assert.doesNotMatch(body, /PlaceAgentEntry|StartFlatten|Cancel\(|CreateOrder|Submit|Change\(/, 'the expected position never acts');
});

test('the held list: bounded, on the feed, and its files have no em or en dashes', () => {
  const lg = read('nt8/ChartBridgeLegion.cs');
  assert.match(lg, /public const int MaxHeld = 50;/);
  assert.match(lg, /\.Append\(",\\"held\\":"\)\.Append\(HeldJson\(NowMs\(\)\)\)/);
  assert.match(read('nt8/ChartBridgeGroups.cs'), /ChartBridgeLegion\.NoteHeld\(who, a\.Name, root, opening, limit, why\);/);
  assert.match(read('nt8/check/orders.sh'), /check\/OrderPathHarness\.cs/);
  for (const f of ['nt8/check/OrderPathHarness.cs', 'nt8/ChartBridgeLegion.cs', 'test/nt8-early-close.test.js']) {
    assert.doesNotMatch(read(f), /[\u2013\u2014]/, f + ': no em or en dashes');
  }
});
