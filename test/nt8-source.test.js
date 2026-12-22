'use strict';
// Guards on the NinjaTrader add-on source. It cannot run here, so these check the code itself.
const test = require('node:test');
const assert = require('node:assert/strict');
const fs = require('node:fs');
const path = require('node:path');

const src = fs.readFileSync(path.join(__dirname, '..', 'nt8', 'ChartBridge.cs'), 'utf8');
// drop comments (whole-line, and trailing after ; { } or )) without touching "http://" inside strings
const code = src.split('\n').map(l => l.replace(/^\s*\/\/.*$/, '').replace(/([;{})])\s*\/\/.*$/, '$1')).join('\n');

test('ChartBridge is read only: no order placement, change, cancel or flatten calls', () => {
  const forbidden = [/\.Submit\s*\(/, /\.CreateOrder\s*\(/, /\.Change\s*\(/, /\.Flatten\s*\(/, /\.CancelAllOrders\s*\(/,
    /\bAtm\w*\.\w+\s*\(/, /\.Cancel\s*\(\s*new\s+\[\]/, /\bOrderAction\./, /\bStartAtmStrategy\b/];
  for (const re of forbidden) assert.ok(!re.test(code), 'found forbidden call: ' + re);
});

test('the per-client send loop never runs inline (0.1.0 deadlock), and runs on its own thread (0.4.0)', () => {
  assert.match(code, /Task sending = Task\.Factory\.StartNew\(\(\) => client\.SendLoop\(\), CancellationToken\.None, TaskCreationOptions\.LongRunning, TaskScheduler\.Default\);/);
  assert.ok(!/=\s*client\.SendLoop\(\)/.test(code), 'SendLoop called inline');
  // synchronous: an await would hand the rest of the loop (and its blocking wait on the outbox) to a pool thread
  const loop = bodyOf(code, 'public void SendLoop()');
  assert.ok(!/\bawait\b/.test(loop) && !/\bawait\b/.test(bodyOf(code, 'private bool SendOrderLane()')) && !/\bawait\b/.test(bodyOf(code, 'private bool SendText(string msg)')), 'no await in the send loop');
  assert.match(bodyOf(code, 'private bool SendText(string msg)'), /Task send = Socket\.SendAsync\(new ArraySegment<byte>\(bytes\), WebSocketMessageType\.Text, true, cts\.Token\);\s*for \(;;\)\s*\{\s*try \{ if \(send\.Wait\(1000\)\) break; \} catch \(AggregateException\) \{ break; \}\s*if \(cts\.IsCancellationRequested\) throw new OperationCanceledException\(cts\.Token\);\s*\}\s*send\.GetAwaiter\(\)\.GetResult\(\);/);
  // the order lane first, before every data entry and between the released trades, as before
  assert.match(loop, /foreach \(object item in outbox\.GetConsumingEnumerable\(cts\.Token\)\)\s*\{\s*if \(!SendOrderLane\(\)\) return;\s*if \(item == Wake\) continue;/);
  assert.match(loop, /foreach \(string msg in batch\)\s*\{\s*if \(!SendOrderLane\(\)\) return;/);
});

test('fill events read the instrument from e.Execution (ExecutionEventArgs has no Instrument)', () => {
  assert.ok(!/\be\.Instrument\b/.test(code.slice(code.indexOf('OnExecutionUpdate('))), 'e.Instrument used in OnExecutionUpdate');
});

test('the web server listens on localhost only', () => {
  const prefixes = code.match(/Prefixes\.Add\(([^)]*)\)/g) || [];
  assert.ok(prefixes.length > 0);
  for (const p of prefixes) assert.match(p, /http:\/\/localhost:/);
});

test('C# 5 only: no string interpolation or null-conditional operators', () => {
  assert.ok(!/\$"/.test(code), 'string interpolation');
  assert.ok(!/\?\.\w/.test(code), 'null-conditional ?.');
});

test('fills arrive two ways (event and a 2 second poll), each delivered once', () => {
  assert.match(code, /pollTimer = new System\.Threading\.Timer\(delegate \{ try \{ PollExecutions\(\); \}/);
  assert.match(code, /, null, 2000, 2000\)/);
  const onExec = code.slice(code.indexOf('private static void OnExecutionUpdate('));
  assert.match(onExec, /if \(!FirstTime\(ExecKey\(/, 'the event must skip executions the poll already delivered');
  const catchUp = code.slice(code.indexOf('private static int CatchUp('), code.indexOf('private static void PollExecutions('));
  assert.ok(catchUp.length > 0 && catchUp.length < 2000, 'CatchUp not found');
  assert.match(catchUp, /if \(!FirstTime\(ExecKey\(/, 'the poll must skip executions the event already delivered');
});

test('order and position events are only counted, never acted on', () => {
  const on = code.slice(code.indexOf('private static void OnOrderUpdate('), code.indexOf('private static string DiagJson('));
  assert.ok(!/Send|Queue|Deliver/.test(on), 'order/position handlers must only count');
});

test('/diag is served, and the clock re-anchors to the PC clock', () => {
  assert.match(code, /if \(path == "\/diag"\) \{ ServeText\(ctx, DiagJson\(\), "application\/json"\); return; \}/);
  assert.match(code, /RecheckEveryMs = 5000, StepIfOffByMs = 50/);
  assert.ok(!/ClockAnchor/.test(code), 'the fixed 0.1.x clock anchor is gone');
});

test('fills go to The Desk only when postFills is on', () => {
  const deliver = code.slice(code.indexOf('private static void Deliver('), code.indexOf('private static int CatchUp('));
  assert.ok(deliver.length > 0 && deliver.length < 1400, 'Deliver not found');   // 0.8.0: one listen-only line more (Legion's fills)
  assert.match(deliver, /if \(!ChartBridgeConfig\.PostFills\) return;[\s\S]*ChartBridgeDesk\.Queue\(desk\)/);
  assert.match(code, /public static bool PostFills = false;/);
});

test('The Desk queue: 10 s timeout, atomic file, clean reload, no duplicates, bad fills set aside', () => {
  const desk = code.slice(code.indexOf('public static class ChartBridgeDesk'), code.indexOf('public static class ChartBridgeServer'));
  assert.match(desk, /await Task\.WhenAny\(call, Task\.Delay\(TimeoutMs\)\)/);
  assert.match(desk, /req\.Abort\(\)/);
  assert.match(desk, /File\.Replace\(tmp, File_, null\)/);
  assert.match(desk, /PendingList\.Clear\(\); PendingSet\.Clear\(\);/);
  assert.match(desk, /if \(PendingSet\.Add\(fillJson\)\)/);
  assert.match(desk, /rejected_fills\.jsonl/);
  assert.match(desk, /lastFailed = false; \}\s*lastError = "";/, '/diag: lastError cleared after a successful send');
  assert.ok(!/QueueToday/.test(code));
});

test('a failed start does not leave timers or account subscriptions behind', () => {
  const start = code.slice(code.indexOf('public static bool Start()'), code.indexOf('public static void Stop()'));
  assert.match(start, /catch \(Exception ex\)[\s\S]*pollTimer\.Dispose\(\)[\s\S]*Unwatch\(\);/);
});

// ---- Step 2: every order path lives in ChartBridgeOrders.cs, behind its gates
const osrc = fs.readFileSync(path.join(__dirname, '..', 'nt8', 'ChartBridgeOrders.cs'), 'utf8');
const ocode = osrc.split('\n').map(l => l.replace(/^\s*\/\/.*$/, '').replace(/([;{})])\s*\/\/.*$/, '$1')).join('\n');
// every body of a function (overloads included), from its signature to its closing brace
const fnBodies = name => {
  const out = [], re = new RegExp('\\bstatic [\\w<>, ]+ ' + name + '\\(', 'g');
  let m;
  while ((m = re.exec(ocode))) {
    const start = m.index, i = ocode.indexOf('{', start);
    let depth = 0, end = ocode.length;
    for (let j = i; j < ocode.length; j++) { if (ocode[j] === '{') depth++; else if (ocode[j] === '}' && --depth === 0) { end = j + 1; break; } }
    out.push(ocode.slice(start, end));
  }
  assert.ok(out.length > 0, name + ' not found');
  return out;
};
const fnBody = name => fnBodies(name).join('\n');

test('order calls appear only in the gated functions and the bracket upkeep of ChartBridgeOrders.cs', () => {
  const fromPage = ['PlaceOrderLocked', 'ChangeOrder', 'CancelOrder', 'Flatten', 'CutHalf'];   // release 1 (1.6c): Cut half, the close and its legs' shrink
  const upkeep = ['PlaceLegs', 'KeepPartner', 'CancelLeftoverLegs', 'CheckLegs', 'GroupCancelLeftover', 'CutLegUpdate'];   // 0.5.8 Q-EXIT (b): a cancel only (checked below); release 1 (1.6c, R12 F2): Cut half's shrink again, cancel and change only
  const botClose = ['BotCloseCancel', 'BotCloseSend'];   // release 1 (decision 3a): the bot's close of its own share only (checked below)
  let rest = ocode;
  for (const f of fromPage.concat(upkeep, botClose)) for (const b of fnBodies(f)) rest = rest.replace(b, '');
  assert.ok(!/\.Submit\s*\(|\.CreateOrder\s*\(|\.Change\s*\(|\.Flatten\s*\(/.test(fnBody('BotCloseCancel')), 'BotCloseCancel only cancels');
  const bcs = fnBody('BotCloseSend');
  assert.match(bcs, /OrderType\.Market, OrderEntry\.Manual, TimeInForce\.Day, qty, 0, 0, "",\s*"CB#" \+ tag \+ " bot close"/, 'the bot\'s close: one market order, named for the bot\'s trade');
  assert.ok(bcs.indexOf('if (qty > cover) return') < bcs.indexOf('.CreateOrder('), 'never more than the position holds on the bot\'s side');
  assert.ok(!/\.Cancel\s*\(|\.Change\s*\(|\.Flatten\s*\(/.test(bcs), 'BotCloseSend only sends its close');
  for (const re of [/\.Submit\s*\(/, /\.CreateOrder\s*\(/, /\.Change\s*\(/, /\.Cancel\s*\(/, /\.Flatten\s*\(/])
    assert.ok(!re.test(rest), 'order call outside the gated functions: ' + re);
  assert.ok(!/CancelAllOrders|StartAtmStrategy|\bAtm\w*\./.test(ocode), 'no ATM or cancel-all calls');
  // only PlaceOrderLocked and PlaceLegs create orders; the rest of the upkeep only cancels or shrinks
  for (const f of ['ChangeOrder', 'PlanOrder', 'CancelOrder', 'Flatten', 'KeepPartner', 'CancelLeftoverLegs', 'CheckLegs', 'KeepBracket', 'ScanEntries', 'GroupCancelLeftover', 'CutLegUpdate'])
    assert.ok(!/\.CreateOrder\s*\(|\.Submit\s*\(/.test(fnBody(f)), f + ' creates orders');
  assert.match(fnBody('PlaceOrder'), /lock \(PlaceLock\) why = PlaceOrderLocked\(/);
  // 0.3.7: planned_brackets.txt is written outside PlaceLock, and only WritePlans touches it; NinjaTrader's paths only read memory
  assert.ok(!/WritePlans\(|File\./.test(fnBody('PlaceOrderLocked')), 'no file I/O inside PlaceLock');
  for (const f of ['KeepBracket', 'Recover', 'OrderJson', 'BracketFor', 'PlaceLegs', 'OnOrderUpdate'])
    assert.ok(!/WritePlans\(|LoadPlans|File\./.test(fnBody(f)), f + ' does file I/O');
  // legs are GTC and named for their bracket and fill increment; the upkeep touches ChartBridge's own legs only
  const legs = fnBody('PlaceLegs');
  assert.equal((legs.match(/TimeInForce\.Gtc/g) || []).length, 2);
  assert.match(legs, /"CB#" \+ br\.Tag \+ " stop" \+ mark/);
  assert.match(legs, /"CB#" \+ br\.Tag \+ " target" \+ mark/);
  assert.match(legs, /\(br\.EntryIsBuy \? sp >= last : sp <= last\)/);   // a stop through the market becomes a market exit
  // 0.3.8 (the ATM rule): legs are ticks from the actual fill; the market exit only on a recent trade through the stop
  assert.match(legs, /sp = Round\(br\.EntryIsBuy \? incPrice - br\.StopTicks \* tick : incPrice \+ br\.StopTicks \* tick, tick\);/);
  assert.match(legs, /if \(fresh && \(br\.EntryIsBuy \? sp >= last : sp <= last\)\)/);
  assert.ok(!/bool byFill|StopPx|Priced/.test(ocode), 'no price-anchored planned bracket left (0.3.7)');
  const keep = fnBody('KeepBracket');
  assert.match(keep, /if \(filled <= br\.Covered\) \{ GapSince\.Remove\(entry\); return; \}/);
  assert.match(keep, /Bracket rec = Recover\(entry, out pairs, out deferred\);\s*if \(deferred\)\s*\{\s*bool first;\s*lock \(Sync\) \{ first = !PlanDeferred\.ContainsKey\(entry\); if \(first\) PlanDeferred\[entry\] = true; \}[^\n]*\s*if \(first\)[^\n]*\s*return;\s*\}\s*lock \(Sync\)/);   // Recover reads account orders outside Sync; waits for the plan file
  // from an order event the legs are placed in full, never sized from a position read at fill time;
  // only the scan path (a gap that lasted SettleMs) reads the settled position
  assert.match(keep, /if \(fromScan\) \{ KeepBracketFromScan\(entry, br, now\); return; \}/);
  assert.match(keep, /PlaceLegs\(br, filled, inc, incPrice, where\);/);   // the event path places the full increment
  assert.ok(!/EffectivePosition/.test(keep), 'KeepBracket must not size legs from the fill-time ledger');
  // 0.3.7 final review P8: the read-finish pass places legs through the order-event path only for entries an order event
  // deferred; entries the scan found first are left to the scan path (which reads the listed position)
  assert.match(ocode, /waited = PlanDeferred\.Where\(kv => kv\.Value\)\.Select\(kv => kv\.Key\)\.ToList\(\);/);
  assert.match(fnBody('ScanEntries'), /if \(!PlanDeferred\.ContainsKey\(o\)\) PlanDeferred\[o\] = false;/);
  const scan = fnBody('KeepBracketFromScan');
  assert.match(scan, /if \(now - g\[1\] < SettleMs\) return;/);
  assert.match(scan, /int advance = steady \? inc : qty;/);   // never settles "no legs needed" on an unsteady connection
  assert.match(keep, /if \(Settled\.Contains\(entry\)\) return;/);
  assert.match(fnBody('CancelLeftoverLegs'), /IsWorking\(o\.OrderState\) \|\| !IsChartBridgeLeg\(o\)/);
  assert.match(fnBody('CancelLeftoverLegs'), /now - born < YoungMs/);
  assert.match(fnBody('CheckLegs'), /if \(!Steady\(a, now\)\) continue;[\s\S]*IsChartBridgeLeg\(o\)/);
  assert.match(fnBody('CheckLegs'), /if \(now - was\.Value < SettleMs\) return;/);
  assert.match(ocode, /SettleMs = 4000;/);
  assert.match(ocode, /SteadyMs = 30000;/);
  assert.match(fnBody('OnPositionUpdate'), /MarketPosition\.Flat && SignedPosition\(account, inst\) == 0 && Steady\(/);
});

test('bracket upkeep runs even with trading off; pages hear only about the accounts they may see', () => {
  const upd = fnBody('OnOrderUpdate');
  assert.match(upd, /^[^{]*\{\s*if \(account == null \|\| e\.Order == null\) return;/);
  assert.ok(upd.indexOf('KeepBracket(o)') < upd.indexOf('if (Enabled && root != null && ChartBridgeAccounts.Seen(account.Name))'), 'upkeep before the trading check');
  assert.ok(upd.indexOf('ChartBridgeAccounts.SendScoped(account, OrderJson(') < upd.indexOf('Forget(o)'), 'OrderJson before Forget (Forget drops the id)');
  assert.match(fnBody('OnPositionUpdate'), /if \(Enabled && root != null && ChartBridgeAccounts\.Seen\(account\.Name\)\)\s*ChartBridgeAccounts\.SendScoped\(account, PositionJson\(/);
  // 0.4.0: a v2 page (no client message) keeps v2's scope: the tradable accounts only
  const acc = fs.readFileSync(path.join(__dirname, '..', 'nt8', 'ChartBridgeAccounts.cs'), 'utf8');
  assert.match(acc, /public static bool Seen\(string name\) \{ return ChartBridgeOrders\.AccountTradable\(name\) \|\| \(Listed\(name\) && AnyV3Trader\(\)\); \}/);
  assert.match(acc, /if \(IsV3\(c\)\) \{ if \(listed\) [^\n]*\}\s*else if \(tradable\) ChartBridgeOrders\.NoteAndSend\(c, account, json, isOrder, o, root\);/);   // 0.5.1: noted for an open snapshot
  assert.match(acc, /return all\.Where\(a => v3 \? Listed\(a\.Name\) : ChartBridgeOrders\.AccountTradable\(a\.Name\)\)\.ToList\(\);/);
});

test('strict messages: known keys only, bracket must be an object', () => {
  assert.match(ocode, /\{ "order", new\[\] \{ "type", "cid", "account", "root", "side", "kind", "qty", "price", "bracket" \} \}/);
  assert.match(ocode, /\{ "change", new\[\] \{ "type", "cid", "id", "price" \} \}/);
  assert.match(ocode, /\{ "plan", new\[\] \{ "type", "cid", "id", "stopTicks", "targetTicks" \} \}/);   // 0.3.8: ticks
  assert.match(ocode, /\{ "cancel", new\[\] \{ "type", "cid", "id", "from" \} \}/);   // 0.4.0: from "list", refused unless cancelFromList is on
  assert.match(ocode, /\{ "flatten", new\[\] \{ "type", "cid", "account", "root" \} \}/);
  assert.match(ocode, /BracketKeys = \{ "stop", "target" \}/);
  const top = fnBody('TopLevel');
  assert.match(top, /if \(Has\(top, "bracket"\)\) \{ why =/);
  assert.match(top, /Duplicate\(top\)/);
  assert.match(top, /Unknown\(top, allowed\)/);
});

test('every order message passes the gate first; auth checks origin and token', () => {
  const on = fnBody('OnMessage');
  assert.match(on, /if \(type == "auth"\) \{ Auth\(client, text\); return; \}\s*string why = Gate\(client\);\s*string strategyBody = null;\s*if \(why == null && \(type == "order" \|\| type == "groupPreview" \|\| type == "groupOrder"\) && StrategiesOn\) why = CutStrategy\(ref text, out strategyBody\);[^\n]*\s*string bracketBody = null, top = why == null \? TopLevel\(type, text, out bracketBody, out why\) : null;\s*if \(why == null\) why = QuoteOnly\(top, id\);\s*if \(why == null && type != "flatten" && type != "merge" && type != "groupPreview" && type != "groupOrder"\) why = MergeFreezeWhy\(type, top, id\);[^\n]*\s*if \(why != null\) \{ Reject/);   // 0.4.0: a quote-only market is refused right after the gate; B1: a strategy is cut out only after the gate passed; 0.4.0 B4: then the Merge freeze
  const gate = fnBody('Gate');
  assert.match(gate, /if \(!Enabled\) return/);
  assert.match(gate, /if \(!client\.Trader \|\| !OriginAllowed\(client\.Origin\)\) return/);
  assert.match(gate, /MaxActionsPerSecond/);
  const auth = fnBody('Auth');
  assert.match(auth, /OriginAllowed\(client\.Origin\)/);
  assert.match(auth, /SlowEquals\(given, token\)/);
  assert.match(fnBody('OriginAllowed'), /"http:\/\/localhost:" \+ ChartBridgeConfig\.Port/);
});

test('accounts: off by default, exact names only, never Backtest or Playback', () => {
  assert.match(ocode, /public static bool Enabled;/);
  assert.match(fnBody('ResetConfig'), /Enabled = false; TradeAccounts\.Clear\(\); MaxQty\.Clear\(\);/);
  assert.match(fnBody('AccountTradable'), /if \(!Enabled \|\| string\.IsNullOrEmpty\(name\) \|\| IsNeverTradable\(name\)\) return false;/);
  assert.match(fnBody('ReadConfig'), /name\.Contains\("\*"\)\) continue;/);
  assert.match(ocode, /DefaultMaxQty = 1\b/);
  assert.match(fnBody('PlaceOrderLocked'), /Account account = FindAccount\(accountName, out why\);\s*if \(account == null\) return why;/);
  // 0.4.0: with accountChecks on, Flatten is an exit (watched, Connected, not Backtest or Playback); off, v2's FindAccount
  assert.match(fnBody('Flatten'), /Account account = ChartBridgeAccounts\.On \? ChartBridgeAccounts\.FindForExit\(accountName, out why\) : FindAccount\(accountName, out why\);\s*if \(account == null\) return why;/);
  assert.match(fnBody('AccountTradable'), /return false;\s*if \(ChartBridgeAccounts\.On\) return ChartBridgeAccounts\.Checked\(name\);/);
  const find = fnBody('FindAccount');
  assert.match(find, /if \(!AccountTradable\(name\)\)/);
  assert.match(find, /if \(status != "Connected"\)/);
  assert.match(find, /if \(!ChartBridgeServer\.EnsureWatched\(found\)\)/);
  for (const f of ['ChangeOrder', 'CancelOrder']) {
    // 0.4.0: an exit (a ChartBridge stop or target moved, any cancel with accountChecks on, a cancel from the list) needs a
    // watched, Connected account; everything else is v2's gate 2
    assert.match(fnBody(f), /!\(exit \? ChartBridgeAccounts\.ExitAllowed\(o\.Account, out \w+\) : AccountTradable\(o\.Account\.Name\)\)/);
    assert.match(fnBody(f), /ChartBridgeServer\.RootFor\(o\.Instrument\)/);
  }
  assert.match(fnBody('ChangeOrder'), /bool exit = ChartBridgeAccounts\.On && IsChartBridgeLeg\(o\);/);
  assert.match(fnBody('CancelOrder'), /string why = ChartBridgeAccounts\.CancelFromRefusal\(Has\(top, "from"\), Str\(top, "from"\)\);\s*if \(why != null\) return why;\s*bool exit = Has\(top, "from"\) \|\| ChartBridgeAccounts\.On;/);
  // the cap is on the position: current position (with fills not yet in it) plus orders that may fill on that side plus this order
  assert.match(fnBody('PlaceOrderLocked'), /pos = isBuyOrder\(top\) \? Math\.Max\(posNow, posEff\) : Math\.Min\(posNow, posEff\)/);   // the worse reading
  assert.match(fnBody('PendingOrders'), /MayFill\(o\.OrderState\)/);
  assert.match(fnBody('PendingOrders'), /foreach \(Order o in Ours\)/);
  assert.match(fnBody('PlaceOrderLocked'), /long worst = isBuy \? \(long\)pos \+ pendBuy \+ qty : \(long\)\(-pos\) \+ pendSell \+ qty;\s*if \(worst > cap\)/);
  assert.match(fnBody('PlaceOrderLocked'), /bool wantsLegs = stopTicks > 0 \|\| targetTicks > 0;/);
  assert.match(fnBody('PlaceOrderLocked'), /if \(wantsLegs && reduces\) return/);
  // 0.3.8: a move is never refused for its bracket (the ticks travel with the entry); a plan is ticks, 1 or more, or null
  assert.ok(!/planned stop|PlanLock|BracketFor/.test(fnBody('ChangeOrder')), 'ChangeOrder never looks at the planned bracket');
  assert.match(fnBody('TicksOf'), /if \(Int\(top, key, out v\) != 1 \|\| v < 1\) return -1;/);
  for (const f of ['ChangeOrder', 'PlanOrder']) {
    assert.match(fnBody(f), f === 'PlanOrder' ? /!AccountTradable\(o\.Account\.Name\)/ : /: AccountTradable\(o\.Account\.Name\)\)/);
    assert.match(fnBody(f), /ChartBridgeServer\.RootFor\(o\.Instrument\)/);
  }
  // a plan change that cannot be saved changes nothing
  // a plan is set in memory with the check that no fill waits, under Sync; the file is written afterwards, outside the locks
  assert.match(fnBody('PlanOrder'), /lock \(Sync\)\s*\{\s*waiting = o\.Filled - br\.Covered;\s*if \(waiting <= 0\) \{ br\.StopTicks = newSt; br\.TargetTicks = newTt;/);
  const plan = fnBody('PlanOrder');
  assert.ok(plan.indexOf('saveErr = WritePlans();') > plan.lastIndexOf('SetPlan(br.Tag, newSt, newTt);') && plan.lastIndexOf('SetPlan(') > 0, 'the file is written after the plan is set');
  assert.ok(plan.indexOf('saveErr = WritePlans();') > plan.indexOf('lock (PlanLock)') && /\}\s*ChartBridgeServer\.Log\("planned bracket set/.test(plan), 'and after PlanLock is released');
  assert.match(fnBody('ChangeOrder'), /OrderType\.StopLimit\) return/);
  assert.match(fnBody('PlaceOrderLocked'), /PriceProblem\(root, tick, kind, isBuy, price\)/);
  assert.match(fnBody('ChangeOrder'), /PriceProblem\(/);
});

test('the main file routes order messages only to ChartBridgeOrders, and ships both files', () => {
  assert.match(code, /ChartBridgeOrders\.OnMessage\(client, type, text\)/);
  assert.match(code, /type == "auth" \|\| type == "order" \|\| type == "change" \|\| type == "plan" \|\| type == "cancel" \|\| type == "flatten" \|\| type == "groupPreview" \|\| type == "groupOrder" \|\| type == "cutHalf"\)[^\n]*\s*ChartBridgeOrders\.OnMessage/);   // 0.3.7: plan; release 1 (1.6c): cutHalf
  // /session: the Host check, then (0.3.2) the PIN unlock, then the order sign-in token
  assert.match(code, /if \(path == "\/session"\)[^\n]*\n\s*\{\s*if \(ctx\.Request\.Headers\["Host"\] != "localhost:" \+ ChartBridgeConfig\.Port\) \{ ctx\.Response\.StatusCode = 403;[^\n]*\n\s*if \(!ChartBridgePin\.TokenValid\(ctx\.Request\.Headers\[ChartBridgePin\.Header\]\)\) \{ Refuse\(ctx\); return; \}[^\n]*\n\s*ServeText\(ctx, ChartBridgeOrders\.SessionJson\(\), "application\/json"\);/);
  assert.match(code, /ChartBridgeOrders\.WatchConnections\(\);\s*try \{ ChartBridgeOrders\.Resume\(\); \}/);
  assert.match(code, /ChartBridgeOrders\.UnwatchConnections\(\);/);
  assert.ok(!/Access-Control-Allow-Origin/.test(code + ocode), 'no CORS headers anywhere');
  // nt8/install.ps1 (and the updater, nt8/update-pc.ps1) copy what nt8/install-files.json lists
  const install = fs.readFileSync(path.join(__dirname, '..', 'nt8', 'install.ps1'), 'utf8');
  assert.match(install, /nt8\\install-files\.json/);
  const addons = JSON.parse(fs.readFileSync(path.join(__dirname, '..', 'nt8', 'install-files.json'), 'utf8')).addons;
  assert.ok(addons.includes('nt8/ChartBridgeOrders.cs') && addons.includes('nt8/ChartBridgePin.cs'));
  const check = fs.readFileSync(path.join(__dirname, '..', 'nt8', 'check', 'check.sh'), 'utf8');
  assert.match(check, /ChartBridgeOrders\.cs ChartBridgePin\.cs/);
  const orders = fs.readFileSync(path.join(__dirname, '..', 'nt8', 'check', 'orders.sh'), 'utf8');
  assert.match(orders, /ChartBridgePin\.cs[\s\S]*check\/PinHarness\.cs/);
});

test('the page cannot be framed, messages are capped, and the legs check runs', () => {
  const nf = code.slice(code.indexOf('private static void NoFraming('));
  assert.match(nf, /res\.AddHeader\("X-Frame-Options", "DENY"\);/);
  assert.match(nf, /res\.AddHeader\("Content-Security-Policy", "frame-ancestors 'none'"\);/);
  const serveText = code.slice(code.indexOf('private static void ServeText('), code.indexOf('private static void NoFraming('));
  const serveFile = code.slice(code.indexOf('private static void ServeFile('), code.indexOf('private static async Task RunClient('));
  assert.match(serveText, /NoFraming\(res\);/);
  assert.equal((serveFile.match(/NoFraming\(res\);/g) || []).length, 2, 'ServeFile: on the file and on the 404');
  assert.match(code, /private const int MaxMessageBytes = 65536;/);
  assert.match(code, /if \(size > MaxMessageBytes\) break;/);
  assert.match(code, /WebSocketCloseStatus\.MessageTooBig/);
  assert.match(code, /public static bool EnsureWatched\(Account a\)/);
  assert.match(code, /pollTimer = new System\.Threading\.Timer\(delegate \{[^\n]*ChartBridgeOrders\.CheckLegs\(\)/);
});

test('ChartBridgeOrders.cs is C# 5 too', () => {
  assert.ok(!/(^|[\s(=,+:?])\$"/m.test(ocode), 'string interpolation');   // a regex's end anchor $" inside a string is fine
  assert.ok(!/\?\.\w/.test(ocode), 'null-conditional ?.');
  assert.ok(!/\bnameof\(/.test(ocode), 'nameof');
});

// ---- 0.3.1: network access. HTTP.sys listens on every interface and matches only the Host header, so
// ChartBridge itself refuses anything not from this PC, first, on every path; and the read-only WebSocket
// takes browsers only from its own page or an allowOrigins entry.
const bodyOf = (text, signature) => {
  const start = text.indexOf(signature);
  assert.ok(start >= 0, signature + ' not found');
  const i = text.indexOf('{', start);
  let depth = 0;
  for (let j = i; j < text.length; j++) { if (text[j] === '{') depth++; else if (text[j] === '}' && --depth === 0) return text.slice(start, j + 1); }
  return text.slice(start);
};

test('every request is refused unless it comes from this PC, checked first, before any routing', () => {
  const handle = bodyOf(code, 'private static async Task Handle(HttpListenerContext ctx, CancellationToken token)');
  const check = handle.indexOf('if (!ChartBridgeAccess.IsLoopback(remote)) { ChartBridgeAccess.NoteRefusedAddress(remote, SafePath(ctx)); Refuse(ctx); return; }');
  assert.ok(check > 0, 'the address check is in the request handler and refuses');
  // nothing but reading the source address comes before it
  assert.match(handle, /^[^{]*\{\s*try\s*\{\s*IPEndPoint remote = RemoteOf\(ctx\);\s*if \(!ChartBridgeAccess\.IsLoopback\(remote\)\)/);
  for (const route of ['ctx.Request.Url', 'IsWebSocketRequest', 'Headers["Origin"]', '"/diag"', '"/session"', 'ServeFile(', 'ServeText(', 'AcceptWebSocketAsync(', 'RunClient(', 'DiagJson(', 'SessionJson('])
    assert.ok(handle.indexOf(route) > check, route + ' must come after the address check');
  // the handler is the only way in: the accept loop hands every request to it, and routing happens nowhere else
  const accept = bodyOf(code, 'private static async Task AcceptLoop(');
  assert.match(accept, /Task handling = Task\.Run\(\(\) => Handle\(c, token\)\);/);
  for (const re of [/\bAcceptWebSocketAsync\(/g, /\bRunClient\(ws|\bRunClient\(wsc/g, /\bServeFile\(ctx, path\)/g, /\bGetContextAsync\(/g])
    assert.equal((code.match(re) || []).length, 1, 'exactly one ' + re);
  assert.ok(accept.indexOf('GetContextAsync(') > 0, 'requests are taken only in AcceptLoop');
  // the WebSocket upgrade: address check, then the Origin check, then the upgrade
  const ws = handle.indexOf('if (path == "/ws" && ctx.Request.IsWebSocketRequest)');
  const origin = handle.indexOf('if (!ChartBridgeAccess.WsOriginAllowed(origin)) { ChartBridgeAccess.NoteRefusedOrigin(origin); Refuse(ctx); return; }');
  const upgrade = handle.indexOf('await ctx.AcceptWebSocketAsync(null)');
  assert.ok(check < ws && ws < origin && origin < upgrade, 'address check, then origin check, then the upgrade');
  // a missing or unreadable address is not loopback; mapped IPv4 is unwrapped before the test
  assert.match(bodyOf(code, 'private static IPEndPoint RemoteOf('), /try \{ return ctx\.Request\.RemoteEndPoint; \} catch \(Exception\) \{ return null; \}/);
  assert.match(code, /public static bool IsLoopback\(IPEndPoint remote\) \{ return remote != null && IsLoopback\(remote\.Address\); \}/);
  const loop = bodyOf(code, 'public static bool IsLoopback(IPAddress a)');
  assert.match(loop, /if \(a == null\) return false;/);
  assert.match(loop, /if \(a\.AddressFamily == AddressFamily\.InterNetworkV6 && a\.IsIPv4MappedToIPv6\) a = a\.MapToIPv4\(\);/);
  assert.match(loop, /catch \(Exception\) \{ return false; \}/);
  assert.match(bodyOf(code, 'private static void Refuse('), /ctx\.Response\.StatusCode = 403;/);
  // a refusal is logged at most once an hour per address
  assert.match(code, /RefusalLogEveryMs = 3600000;/);
  assert.match(bodyOf(code, 'public static void NoteRefusedAddress('), /int d = AddressLogDecision\(who, ChartBridgeTime\.NowUtcMs\(\)\);/);
  assert.match(bodyOf(code, 'public static void NoteRefusedOrigin('), /int d = OriginLogDecision\(o, ChartBridgeTime\.NowUtcMs\(\)\);/);
  assert.match(code, /AddressLog = new RefusalBudget\(\), OriginLog = new RefusalBudget\(\);/);   // separate budgets
});

test('the read-only WebSocket takes a browser only from ChartBridge\'s own page or allowOrigins', () => {
  const allowed = bodyOf(code, 'public static bool WsOriginAllowed(string origin)');
  assert.match(allowed, /if \(origin == null\) return true;/);                 // no Origin header: not a browser, still this PC only
  assert.match(allowed, /if \(o\.Length == 0 \|\| o == "null"\) return false;/);
  assert.match(allowed, /if \(o == OwnOrigin\) return true;/);
  assert.match(allowed, /return list != null && list\.Contains\(o\);/);        // exact matches only
  assert.ok(!/StartsWith|EndsWith|IndexOf|Regex|\*/.test(allowed.replace(/^[^{]*/, '')), 'no prefix, suffix or wildcard matching');
  assert.match(code, /public static string OwnOrigin \{ get \{ return "http:\/\/localhost:" \+ ChartBridgeConfig\.Port/);
  assert.match(code, /else if \(key == "allowOrigins"\) AllowOrigins = ChartBridgeAccess\.ParseOrigins\(val\);/);
  assert.match(bodyOf(code, 'public static void Load()'), /ChartBridgeOrders\.ResetConfig\(\);\s*AllowOrigins = new List<string>\(\);/);
  // /diag lists them (not secret)
  assert.match(bodyOf(code, 'private static string DiagJson()'), /b\.Append\(",\\"network\\":"\)\.Append\(ChartBridgeAccess\.DiagJson\(\)\);/);
  // trading keeps its stricter rule: an allowOrigins page can never trade
  assert.ok(!/AllowOrigins|WsOriginAllowed/.test(ocode), 'ChartBridgeOrders.cs never looks at allowOrigins');
});

test('the missing-stop alarm keeps its text and names a target lost with its stop; ChartBridge\'s own cancels do not count', () => {
  assert.match(ocode, /Alarm\(Where\(a, inst\) \+ ": the position is " \+ pos \+ " but ChartBridge's working stops cover " \+ stops \+ " contract\(s\)" \+ oco \+ "; check NinjaTrader and add a stop"\);/);
  assert.match(ocode, /"; the target was cancelled too \(OCO\)"/);
  assert.match(ocode, /"; the target was " \+ lostTarget\.FirstState \+ " and the stop was cancelled with it \(OCO\)"/);
  assert.match(ocode, /", so the position has no stop and no target"/);
  for (const f of ['CancelLeftoverLegs', 'Flatten']) {
    const b = fnBody(f);
    assert.ok(b.indexOf('NoteWeCancelSafe(') >= 0 && b.indexOf('NoteWeCancelSafe(') < b.search(/account\.(Cancel|Flatten)\(/), f + ': noted before cancelling');
    assert.ok(!/NoteWeCancel\(/.test(b), f + ': only the safe (try/catch) note before an order action');
  }
  assert.match(fnBody('CheckLegs'), /if \(cancel\.Count > 0\) \{ NoteWeCancelSafe\(\(\) => cancel, "cancel"\); account\.Cancel\(cancel\.ToArray\(\)\); \}/);
  const safe = fnBody('NoteWeCancelSafe');
  assert.match(safe, /try\s*\{[\s\S]*NoteWeCancel\(orders\(\)\);\s*\}\s*catch \(Exception ex\) \{ ChartBridgeServer\.Log\(/);
});

// ---- 0.3.2: the PIN on ChartBridge's own page (ChartBridgePin.cs). A kid lock with no lockout; it gates the own page's
// WebSocket and /session, before anything streams or signs in; nothing logs a PIN or a token.
const psrc = fs.readFileSync(path.join(__dirname, '..', 'nt8', 'ChartBridgePin.cs'), 'utf8');
const pcode = psrc.split('\n').map(l => l.replace(/^\s*\/\/.*$/, '').replace(/([;{})])\s*\/\/.*$/, '$1')).join('\n');

test('PIN: checked before the stream (before the WebSocket upgrade) and before /session', () => {
  const handle = bodyOf(code, 'private static async Task Handle(HttpListenerContext ctx, CancellationToken token)');
  const addr = handle.indexOf('if (!ChartBridgeAccess.IsLoopback(remote))');
  const origin = handle.indexOf('if (!ChartBridgeAccess.WsOriginAllowed(origin))');
  const pin = handle.indexOf('if (!ChartBridgePin.WsUnlocked(origin, ctx.Request.QueryString["unlock"])) { Refuse(ctx); return; }');
  const upgrade = handle.indexOf('await ctx.AcceptWebSocketAsync(null)');
  const run = handle.indexOf('await RunClient(');
  assert.ok(addr > 0 && addr < origin && origin < pin && pin < upgrade && upgrade < run, 'address, origin, PIN, then the upgrade and the stream');
  const sess = handle.indexOf('if (path == "/session")');
  const sessPin = handle.indexOf('if (!ChartBridgePin.TokenValid(ctx.Request.Headers[ChartBridgePin.Header])) { Refuse(ctx); return; }');
  assert.ok(sess > addr && sessPin > sess && sessPin < handle.indexOf('ChartBridgeOrders.SessionJson()'), '/session: the PIN before the order token');
  // the PIN endpoints come after the address check, and before the page files
  const route = handle.indexOf('if (path.StartsWith("/pin/")) { ChartBridgePin.Serve(ctx, path); return; }');
  assert.ok(route > addr && route < handle.indexOf('ServeFile(ctx, path)'), '/pin/ routed after the address check');
  // hello, execs and every stream message are only sent from RunClient, which runs only after the upgrade
  assert.equal((code.match(/client\.Send\(HelloJsonFor\(seen\)\)/g) || []).length, 1);
  assert.ok(bodyOf(code, 'private static async Task RunClient(').includes('client.Send(HelloJsonFor(seen));'));
  assert.ok(bodyOf(code, 'private static async Task RunClient(').includes('SettlementAfterHello(client, seen);'));   // 0.3.7: hello ends right
  // only the own page needs it; the comparison matches the WebSocket origin rule (trimmed, lower-cased)
  assert.match(bodyOf(pcode, 'public static bool IsOwnOrigin(string origin)'), /return origin != null && origin\.Trim\(\)\.ToLowerInvariant\(\) == ChartBridgeAccess\.OwnOrigin;/);
  assert.match(bodyOf(pcode, 'public static bool WsUnlocked(string origin, string unlock)'), /if \(!IsOwnOrigin\(origin\)\) return true;\s*return TokenValid\(unlock\);/);
});

test('PIN: salted PBKDF2-SHA256 (50,000, capped at 1,000,000), only the hash and a secret stored, tokens checked in constant time', () => {
  assert.match(pcode, /public const int DefaultIterations = 50000;/);
  assert.match(pcode, /public const int MinIterations = 1000, MaxIterations = 1000000;/);
  assert.match(pcode, /new Rfc2898DeriveBytes\(Encoding\.ASCII\.GetBytes\(pin\), salt, iterations, HashAlgorithmName\.SHA256\)/);
  assert.match(pcode, /SaltBytes = 16, HashBytes = 32, SecretBytes = 32/);
  assert.match(pcode, /new HMACSHA256\(secret\)/);
  assert.match(pcode, /RNGCryptoServiceProvider/);
  assert.ok(!/new Random\(/.test(pcode), 'no System.Random');
  const write = bodyOf(pcode, 'private static void Write(Stored s)');
  assert.match(write, /ToHex\(s\.Salt\) \+ " " \+ ToHex\(s\.Hash\) \+ " " \+ ToHex\(s\.Secret\)/);
  assert.ok(!/\bpin\b|Token/i.test(write.replace(/"[^"]*"/g, '').replace(/PinFile/g, '')), 'Write stores the hash record only');
  assert.match(bodyOf(pcode, 'private static bool TokenValid(string token, PinState st)'), /SlowEquals\(Mac\(s\.Secret, parts\[1\]\), FromHex\(parts\[2\]\)\)/);
  assert.match(bodyOf(pcode, 'private static bool Matches('), /SlowEquals\(Derive\(pin, s\.Salt, s\.Iterations\), s\.Hash\)/);
  // a PIN is exactly four ASCII digits (char.IsDigit would take other scripts' digits)
  assert.ok(!/IsDigit|\\d/.test(pcode), 'no char.IsDigit or \\d');
  // review B1: pin.txt has three states. The one copy in memory is the last good record, used only while the file
  // exists but cannot be read; it is set only from a good parse or a write and dropped whenever the file is missing,
  // so deleting pin.txt still takes effect at once.
  assert.match(pcode, /private static volatile Stored lastGood;/);
  const sets = pcode.match(/lastGood = [^;]+;/g) || [];
  assert.deepEqual([...new Set(sets)].sort(), ['lastGood = null;', 'lastGood = parsed;', 'lastGood = s;']);
  const load = bodyOf(pcode, 'private static PinState Load()');
  assert.match(load, /if \(!File\.Exists\(file\)\) \{ lastGood = null; return new PinState \{ State = FileState\.Missing \}; \}/);
  assert.match(load, /FileShare\.ReadWrite \| FileShare\.Delete/);
  assert.match(load, /catch \(Exception ex\) \{ return Broken\(/);
  assert.match(load, /if \(parsed == null\) return Broken\(/);
  // Set writes only over a missing file; Change only over one that reads; the write is flushed before the swap
  const set = bodyOf(pcode, 'public static Result Set(string pin)');
  assert.ok(set.indexOf('if (st.State != FileState.Missing) return Fail(409') > 0 && set.indexOf('if (st.State != FileState.Missing) return Fail(409') < set.indexOf('Write(s)'), 'Set writes only when pin.txt is missing');
  const change = bodyOf(pcode, 'public static Result Change(string pin, string newPin)');
  assert.ok(change.indexOf('if (st.State == FileState.Broken) return Unreadable(st);') > 0 && change.indexOf('if (st.State == FileState.Broken)') < change.indexOf('Write(n)'));
  const writeBody = bodyOf(pcode, 'private static void Write(Stored s)');
  assert.ok(writeBody.indexOf('fs.Flush(true);') > 0 && writeBody.indexOf('fs.Flush(true);') < writeBody.indexOf('File.Replace(tmp, file, null)'), 'flushed to disk before the swap');
  // /pin/status reads the file once
  const status = bodyOf(pcode, 'public static void Serve(HttpListenerContext ctx, string path)');
  assert.match(status, /PinState st = Load\(\);[^\n]*\n\s*if \(st\.State == FileState\.Broken && st\.Rec == null\) \{ Reply\(ctx, 503,/);
  assert.match(status, /bool unlocked = set && TokenValid\(req\.Headers\[Header\], st\);/);
});

test('PIN: no lockout, ever: a wrong PIN is refused and nothing is counted, delayed or blocked', () => {
  const unlock = bodyOf(pcode, 'public static Result Unlock(string pin)');
  assert.match(unlock, /if \(!Matches\(st\.Rec, pin\)\) return Fail\(403, "wrong PIN"\);/);
  assert.ok(!/Sleep|Delay|Interlocked|\+\+|--|\+=|\block\s*\(/.test(unlock), 'Unlock counts, waits or locks nothing');
  assert.ok(!/Thread\.Sleep|Task\.Delay|Interlocked|SemaphoreSlim|attempt|lockout|throttle|\bban/i.test(pcode.replace(/NO lockout/g, '')), 'no counters, delays or bans anywhere in ChartBridgePin.cs');
  // the only static state: constants, the regexes, the file lock and the iteration count for new hashes
  const statics = pcode.split('\n').filter(l => /^\s*(public|private|internal)?\s*static\s+(?!readonly\b|class\b)/.test(l) && !l.includes('(')).map(l => l.trim());
  assert.deepEqual(statics.map(x => x.trim()), ['public static int NewHashIterations = DefaultIterations;', 'private static volatile Stored lastGood;',
    'private static double brokenLoggedMs = double.NegativeInfinity;']);
  // review S2: nothing on the way to the PIN in ChartBridge.cs counts, waits or blocks either
  const handle = bodyOf(code, 'private static async Task Handle(HttpListenerContext ctx, CancellationToken token)');
  const route = handle.split('\n').filter(l => /\/pin\//.test(l)).map(l => l.trim());
  assert.deepEqual(route, ['if (path.StartsWith("/pin/")) { ChartBridgePin.Serve(ctx, path); return; }']);
  for (const [name, body] of [['Handle', handle], ['ServeText', bodyOf(code, 'public static void ServeText(HttpListenerContext ctx, int status, string text, string type)')],
    ['ChartBridgePin.Serve', bodyOf(pcode, 'public static void Serve(HttpListenerContext ctx, string path)')], ['Matches', bodyOf(pcode, 'private static bool Matches(')], ['Derive', bodyOf(pcode, 'private static byte[] Derive(')]])
    assert.ok(!/Sleep|Delay|Interlocked|\+\+|--|\+=|\block\s*\(|\.Wait\(|SemaphoreSlim|Count\b|Add\(/.test(body.replace(/Headers\["[^"]*"\]/g, '')), name + ' counts, waits or locks nothing');
  assert.ok(!/lockout|throttle|wrongPin|failedPin|pinAttempt|badPin/i.test(code + ocode), 'no PIN attempt counting anywhere in ChartBridge');
});

test('PIN endpoints: POST only, own page only (the exact orders Origin check), localhost, JSON, small bodies, strict keys', () => {
  const serve = bodyOf(pcode, 'public static void Serve(HttpListenerContext ctx, string path)');
  const order = ['if (req.HttpMethod != "POST")', 'if (req.Headers["Host"] != "localhost:" + ChartBridgeConfig.Port)', 'if (!ChartBridgeOrders.OriginAllowed(req.Headers["Origin"]))',
    'if (type != "application/json" && !type.StartsWith("application/json;"))', 'string body = ReadBody(req);', 'if (path == "/pin/status")'].map(x => serve.indexOf(x));
  assert.ok(order.every(i => i > 0) && order.every((v, i) => i === 0 || v > order[i - 1]), 'checks in order before any PIN work: ' + order.join(','));
  assert.match(pcode, /public const int MaxBodyBytes = 256;/);
  assert.match(bodyOf(pcode, 'private static string ReadBody('), /if \(req\.ContentLength64 > MaxBodyBytes\) return null;/);
  assert.match(serve, /ParseFlat\(body, new string\[\] \{ "pin" \}\)/);
  assert.match(serve, /ParseFlat\(body, new string\[\] \{ "pin", "newPin" \}\)/);
  assert.match(bodyOf(pcode, 'public static bool ValidPin(string pin)'), /if \(ch < '0' \|\| ch > '9'\) return false;/);
  assert.ok(!/Access-Control/.test(pcode), 'no CORS');
  // answers go through ServeText (no-store, no framing)
  assert.match(bodyOf(pcode, 'private static void Reply('), /ChartBridgeServer\.ServeText\(ctx, status, json, "application\/json"\);/);
  assert.match(bodyOf(code, 'public static void ServeText(HttpListenerContext ctx, int status, string text, string type)'), /NoFraming\(res\);/);
});

test('PIN: nothing logs a PIN, a hash, the secret or a token; /diag says only whether a PIN is set', () => {
  // every Log(...) argument in the three files, string literals dropped: no PIN, token or key material in it
  const logArgs = text => {
    const out = [], re = /\bLog\(/g;
    let m;
    while ((m = re.exec(text))) {
      let depth = 0, j = m.index + 3;
      for (; j < text.length; j++) { if (text[j] === '(') depth++; else if (text[j] === ')' && --depth === 0) break; }
      out.push(text.slice(m.index + 4, j));
    }
    return out;
  };
  const all = logArgs(code).concat(logArgs(ocode), logArgs(pcode));
  assert.ok(all.length > 30);
  const secretish = /\b(pin|newPin|pins|token|given|unlock|secret|salt|hash|body|Token|Secret|Salt|Hash|Stored|Read|MakeToken|Derive|Mac|SessionJson|QueryString|Headers)\b/;
  for (const a of all) {
    const bare = a.replace(/"(?:[^"\\]|\\.)*"/g, '""');
    assert.ok(!secretish.test(bare), 'a Log call may carry a secret: Log(' + a + ')');
  }
  assert.ok(!/Console\.|Debug\.|Trace\./.test(pcode), 'no other output in ChartBridgePin.cs');
  // SessionJson is the only place the order token is written, and the unlock token only goes back in a PIN answer
  assert.match(pcode, /public static string DiagJson\(\) \{ return "\{\\"set\\":" \+ \(IsSet \? "true" : "false"\) \+ "\}"; \}/);
  assert.match(bodyOf(code, 'private static string DiagJson()'), /b\.Append\(",\\"pin\\":"\)\.Append\(ChartBridgePin\.DiagJson\(\)\);/);
  // the WebSocket path the page connects with is never logged (the refusal log takes AbsolutePath, no query)
  assert.match(bodyOf(code, 'private static string SafePath('), /return ctx\.Request\.Url\.AbsolutePath;/);
});

test('ChartBridgePin.cs is C# 5 too', () => {
  assert.ok(!/(^|[\s(=,+:?])\$"/m.test(pcode), 'string interpolation');
  assert.ok(!/\?\.\w/.test(pcode), 'null-conditional ?.');
  assert.ok(!/\bnameof\(/.test(pcode), 'nameof');
  assert.ok(!/\{ get; \} =/.test(pcode), 'auto-property initializers');
  assert.ok(!/\) => [^{]*;$/m.test(pcode.split('\n').filter(l => /^\s*(public|private)/.test(l)).join('\n')), 'expression-bodied members');
});

// ---- 0.3.3: the seam between the backfill and the live trades (behaviour: nt8/check/SeamHarness.cs under Mono)
test('0.3.3: held live trades are matched against the backfill on NinjaTrader times before ready', () => {
  // held with NinjaTrader's time for the trade, the backfill's basis (never the PC clock)
  assert.match(bodyOf(code, 'private static void OnMarketData('), /c\.Pending\.Add\(new SeamTick \{ Time = e\.Time, Price = e\.Price, Volume = e\.Volume, Json = json, Side = side, Method = method, QCode = ChartBridgeSides\.QCode\(cat\) \}\)/);   // 0.3.8: and its q
  // 0.3.7: the by-date tick request (0.3.3 to 0.3.4.1) is gone; tick charts get the served window (0.3.5)
  assert.ok(!/RequestTickHistory|ByDateTickLoads/.test(code), 'the by-date tick load is removed');
  // ready and the held trades under the Pending lock, only for the page's latest subscribe, only those Dedupe releases
  const ready = bodyOf(code, 'private static void MarkReady(Load L, RawBars seam)');
  assert.match(ready, /lock \(client\.Pending\)\s*\{\s*if \(!Current\(L\)\) return;\s*SeamResult r = seam != null\s*\? ChartBridgeSeam\.Dedupe\(/);
  // 0.3.4: ready and the released trades as one outbox entry (a release of any size cannot close the page)
  assert.match(ready, /foreach \(SeamTick h in r\.Release\) burst\.Add\(h\.Json\);\s*client\.SendAll\(burst\);/);
  assert.ok(!/foreach \(SeamTick h in client\.Pending\)/.test(code), 'held trades only go out through Dedupe');
  // 0.6.8: under the book's lock then the Pending lock (OnMarketData's order), the minute book copied as the held trades are cleared
  assert.match(bodyOf(code, 'private static void StartLoad('), /lock \(book\.Sync\)\s*lock \(client\.Pending\)[^{]*\{\s*L\.Seq = \+\+client\.SubscribeSeq;\s*L\.Sub = [^;]+;\s*client\.Ready = false;\s*client\.Pending\.Clear\(\);\s*client\.Root = root;\s*client\.WantsProfile = profile;\s*(client\.WantsDelta = L\.Delta;\s*)?L\.Book = book\.Minutes\.Snap\(\);[^\n]*\s*\}/);   // 0.3.5: and whether it wants "profile"; 0.6.8: the minute book
  assert.match(bodyOf(code, 'private static string DiagJson()'), /b\.Append\(",\\"seams\\":"\)\.Append\(SeamsJson\(\)\);/);
  // review of 0.3.3: only trades held when NinjaTrader answered can match at T; every chunk checks the subscribe is current
  assert.match(ready, /client\.Pending, L\.HeldAtAnswer\)/);
  assert.match(bodyOf(code, 'private static void NoteAnswer('), /lock \(L\.Client\.Pending\) \{ if \(Current\(L\)\) L\.HeldAtAnswer = L\.Client\.Pending\.Count; \}/);
  assert.equal((bodyOf(code, 'private static void RequestTicks(').match(/NoteAnswer\(L\);/g) || []).length, 1);
  // re-review: the heldAtAnswer gate only at whole seconds; sub echoed as canonical digits
  assert.match(code, /if \(i < heldAtAnswer \|\| unit < Second\) \{ r\.DroppedSameTime\+\+; continue; \}/);
  assert.match(code, /long\.Parse\(sm\.Groups\[1\]\.Value, CultureInfo\.InvariantCulture\)\.ToString\(CultureInfo\.InvariantCulture\)/);
  for (const f of ['private static void SendBars(', 'private static void SendTicks(Load L, RawBars bars, int from)']) {
    const body = bodyOf(code, f);
    assert.equal((body.match(/L\.Client\.Send\(/g) || []).length, (body.match(/Current\(L\)/g) || []).length, f + ': a Current check for every send');
  }
  const orders = fs.readFileSync(path.join(__dirname, '..', 'nt8', 'check', 'orders.sh'), 'utf8');
  assert.match(orders, /check\/SeamHarness\.cs/);
  assert.match(fs.readFileSync(path.join(__dirname, '..', 'nt8', 'check', 'OrdersHarness.cs'), 'utf8'), /SeamHarness\.Run\(Check\);/);
});

// ---- 0.3.4: the side of every trade (behaviour: nt8/check/SidesHarness.cs under Mono, test/trade-sides.test.js)
test('0.3.4: every trade carries its side, additively, and the seam match ignores it', () => {
  assert.match(src, /^\/\/ ChartBridge for NinjaTrader 8 \(its version is ChartBridgeServer\.Version, below\)/);   // 0.5.5: the header names no version
  assert.match(code, /public const string Version = "0\.(3\.(4\.1|[5-9])|4\.[0-9]+|5\.[0-9]+|[6789]\.[0-9]+)";/);
  const md = bodyOf(code, 'private static void OnMarketData(');
  // Bid and Ask updates only move the quote: nothing is sent or held for them
  const quote = md.slice(0, md.indexOf('if (type != MarketDataType.Last) return;') + 45);
  assert.match(quote, /NoteQuote\(type == MarketDataType\.Bid, e\.Price, e\.Time\);[\s\S]*if \(type != MarketDataType\.Last\) return;/);
  assert.ok(!/Send\(|Pending/.test(quote), 'a quote update sends or holds nothing');
  // the live tick keeps 0.3.3's fields in order and adds s and sm at the end
  assert.match(md, /",\\"p\\":" \+ CbJson\.Num\(e\.Price\) \+ ",\\"v\\":" \+ e\.Volume\.ToString\(CultureInfo\.InvariantCulture\) \+\s*",\\"s\\":" \+ side\.ToString\(CultureInfo\.InvariantCulture\) \+ ",\\"sm\\":" \+ method\.ToString\(CultureInfo\.InvariantCulture\) \+ ChartBridgeSides\.QJson\(cat\) \+ "\}"/);   // 0.3.8: then q, when known
  // backfill trades: t, p, v first, then s and sm
  // (0.3.5: written by AppendTrade with no string per number; WindowHarness.cs checks the text is 0.3.4's)
  assert.match(bodyOf(code, 'private static void SendTicks(Load L, RawBars bars, int from)'), /AppendTrade\(b, bars, i, et(, L\.Delta)?\);/);
  assert.match(bodyOf(code, 'public static void AppendTrade(StringBuilder b, RawBars bars, int i, ChartBridgeTime.EtCache et, bool sides)'), /CbJson\.AppendNum3\(b, et\.Seconds\(bars\.Time\[i\]\)\);\s*b\.Append\(','\);\s*CbJson\.AppendNum\(b, bars\.Close\[i\]\);\s*b\.Append\(','\);\s*CbJson\.AppendLong\(b, bars\.Volume\[i\]\);\s*int q = bars\.QCode != null \? ChartBridgeSides\.QOf\(bars\.QCode\[i\]\) : ChartBridgeSides\.NoQ;\s*byte sc = sides && bars\.SideCode != null \? bars\.SideCode\[i\] : \(byte\)0;[\s\S]*else if \(q != ChartBridgeSides\.NoQ\) \{ b\.Append\(",null,null,"\); CbJson\.AppendLong\(b, q\); \}\s*b\.Append\(']'\);/);
  assert.match(code, /public static void AppendTrade\(StringBuilder b, RawBars bars, int i, ChartBridgeTime\.EtCache et\) \{ AppendTrade\(b, bars, i, et, false\); \}/, '0.6.25: sides only for a load that asked for the delta table');   // 0.3.7: [t, p, v] only (the sided by-date backfill is removed); 0.3.8: [t, p, v, null, null, q] when q is known
  // the seam's match key is still price and volume only
  assert.match(code, /private static string TradeKey\(double p, long v\)/);
  assert.match(code, /public struct SeamTick\s*\{\s*public DateTime Time;\s*public double Price;\s*public long Volume;\s*public string Json;/);
  assert.match(code, /string k = TradeKey\(backPrice\[i\], backVolume\[i\]\);/);
  // 0.3.7: no Bid or Ask history is asked any more (it went with the by-date load); the release is one outbox entry
  assert.ok(!/QuoteWaitMs|L\.Waiting|RequestQuotes/.test(code), 'the quote wait and requests are gone');
  // review 2 S1: two lanes; order traffic ahead of queued market data; a draining page is not closed at 5,000
  // review 3: a page more than 5 s behind is reconnected (no entry cap); a send racing a Close is dropped quietly
  assert.match(code, /private readonly BlockingCollection<object> outbox = new BlockingCollection<object>\(new ConcurrentQueue<object>\(\)\);/);
  assert.match(code, /public const int SoftCap = 5000;\s*public const double StuckMs = 2000, MaxLagMs = 5000;/);
  assert.match(code, /if \(age > MaxLagMs\) \{ NotKeepingUp\(age\); return true; \}/);
  assert.match(code, /catch \(InvalidOperationException\) \{ \}/);
  // review 4: a close always ends the connection; the page's own bulk sends are not lag; a load queues few chunks ahead
  assert.match(bodyOf(code, 'public void Close()'), /try \{ if \(Socket != null\) Socket\.Abort\(\); \} catch \(Exception\) \{ \}/);
  assert.match(code, /long waited = Stopwatch\.GetTimestamp\(\) - q\.At - \(Interlocked\.Read\(ref bulkSpent\) - q\.Bulk\);/);
  for (const f of ['private static void SendBars(', 'private static void SendTicks(Load L, RawBars bars, int from)']) assert.match(bodyOf(code, f), /if \(!L\.Client\.WaitForBulkRoom\(\)\) return;/);
  assert.match(code, /OrderLaneTypes = \{ "hello", "trading", "orders", "order", "position", "reject", "exec", "execs", "status", "pong", "accounts", "merge", "copier", "copierEvent",\s*"bot", "botSignal", "botProposal", "welcome", "botState", "answer", "managed", "pcClock", "groupPreview", "groupPlaced", "riskAlert" \};/);   // 0.6.6: riskAlert; 0.4.0: accounts (B2), merge (B4), copier (B5), the bot channel (B3) and managed (B1) in the order lane; 0.5.6: pcClock (after hello, in order)
  assert.match(code, /if \(outbox\.Count >= SoftCap && Stuck\(\)\) \{ NotKeepingUp\(null\); return true; \}/);
  // review 2 S2: a reset is never a trade; a Last without a real price never reaches the order code
  const md2 = bodyOf(code, 'private static void OnMarketData(');
  assert.ok(md2.indexOf('if (e.IsReset)') < md2.indexOf('ChartBridgeOrders.NoteLast('), 'IsReset handled before NoteLast');
  assert.match(md2, /if \(e\.IsReset\)[\s\S]*?ClearQuote\(\);[\s\S]*?return;\s*\}/);
  assert.ok(md2.indexOf('if (!(e.Price > 0)) return;') >= 0 && md2.indexOf('if (!(e.Price > 0)) return;') < md2.indexOf('ChartBridgeOrders.NoteLast('), 'price checked before NoteLast');
  // 0.3.7: no request ever asks for Bid or Ask history
  assert.ok(!/MarketDataType = (type|MarketDataType\.(Bid|Ask))/.test(code), 'no Bid or Ask request');
  assert.match(bodyOf(code, 'private static string DiagJson()'), /b\.Append\(",\\"sides\\":"\)\.Append\(SidesJson\(\)\);/);
  const orders = fs.readFileSync(path.join(__dirname, '..', 'nt8', 'check', 'orders.sh'), 'utf8');
  assert.match(orders, /check\/SidesHarness\.cs/);
  assert.match(fs.readFileSync(path.join(__dirname, '..', 'nt8', 'check', 'OrdersHarness.cs'), 'utf8'), /SidesHarness\.Run\(Check\);/);
});

// ---- 0.3.5: the served window and the session's volume at price (behaviour: nt8/check/WindowHarness.cs under Mono)
test('0.3.5: every tick chart gets the served window by count, one request at a time; the profile comes from the session table', () => {
  assert.match(src, /^\/\/ ChartBridge for NinjaTrader 8 \(its version is ChartBridgeServer\.Version, below\)/);   // 0.5.5: the header names no version   // 0.3.6 adds the daily bars on top
  assert.match(code, /public const string Version = "0\.(3\.[5-9]|4\.[0-9]+|5\.[0-9]+|[6789]\.[0-9]+)";/);
  assert.match(bodyOf(code, 'private static string HelloJsonFor('), /\\"features\\":\[\\"liveFirst\\",\\"profile\\",\\"settlement\\",\\"htf\\",\\"weekProfile\\",\\"v3\\",\\"cutHalf\\"(,\\"deltaTable\\")?\]/);   // 0.3.7 adds three; 0.4.0 v3; release 1 (1.6c) cutHalf
  // S6: every tick chart (liveFirst or not) gets the served window; 0.3.7: the by-date tick load is gone
  assert.match(bodyOf(code, 'private static void StartLoad('), /Window = tickHours > 0, /);
  assert.ok(!/ByDateTickLoads/.test(code));
  assert.match(bodyOf(code, 'private static void RequestTicks('), /if \(L\.Window\) \{ ServeWindow\(L\); return; \}/);
  // B2: one window request per instrument: loads wait on it; a failure is not re-asked for WindowRetryMs; two asks at most
  const serve = bodyOf(code, 'private static void ServeWindow(');
  assert.match(serve, /bool backoff = book\.WindowFailedMs >= 0 && nowMs - book\.WindowFailedMs < WindowRetryMs;/);
  assert.match(serve, /else if \(backoff\) none = true;/);
  // review 4 B1: a load never waits on a stuck gate (it goes live with the reason); S4: a gapped window is kept unless the ask can go now
  assert.match(serve, /if \(book\.WindowAsking && stuck == null\) \{ book\.WindowWaiters\.Add\(L\);/);
  assert.match(serve, /if \(stuck != null\) \{ none = true; if \(L\.Diag != null\) L\.Diag\.Error = StuckNote\(stuck\); NoteWindowLate\(L\); \}/);   // item 12: told once to load again when the late answer frees the gate
  assert.match(serve, /book\.CacheGap && stuck == null && !backoff && !book\.WindowAsking/);
  assert.match(bodyOf(code, 'private static bool ServeFromCache('), /view = book\.Cache\.Snapshot\(\); book\.Cache\.Served\+\+; L\.Client\.Pending\.Clear\(\);/);
  const askw = bodyOf(code, 'private static void AskWindow(');
  assert.match(askw, /new BarsRequest\(inst, count\)/);
  assert.match(askw, /GateEnqueue\(j\);/);
  // review 3 S-D: the second ask decided on the callback and queued before the gate goes on (windows before backfills)
  assert.match(askw, /round < 2;/);
  assert.match(askw, /if \(again\) AskWindow\(book, inst, gen, Math\.Min\(WindowMaxTicks, count \* 3\), round \+ 1\);\s*done\(\);/);
  // review 3 X1: a given-up request stays outstanding: nothing else goes; its late answer is dropped, not copied
  // review 4 S1: each request is claimed once (the answer or the timeout), by compare-and-swap
  assert.match(code, /private static bool Claim\(GateJob j\) \{ return Interlocked\.CompareExchange\(ref j\.State, 1, 0\) == 0; \}/);
  assert.match(bodyOf(code, 'private static void GateLoop('), /if \(!answered && Interlocked\.CompareExchange\(ref j\.State, 2, 0\) == 0\)/);
  // review 5 N2: the wait for an answer that claimed it at the limit is bounded; past it the gate shows it stuck
  assert.match(bodyOf(code, 'private static void GateLoop('), /else if \(!answered && !done\.Wait\(AnswerCopyMs, stop\)\)/);
  // review 5 N6: Stop() ends the gate's worker (joined, bounded) and cancels the backfill retries' timers
  // review 6 S2: Stop() waits only 250 ms for the worker on NinjaTrader's thread; the harness waits 5 s
  assert.match(bodyOf(code, 'public static void Stop('), /StopGate\(250\);/);
  assert.match(code, /public static void StopGate\(int joinMs = 5000\)/);
  assert.match(bodyOf(code, 'public static void StopGate('), /gateStopped = true;[\s\S]*stop\.Cancel\(\);[\s\S]*worker\.Wait\(joinMs\)/);
  // review 6 S1: after a stop nothing is queued, no worker starts, no tail goes, and a late answer is dropped uncopied
  assert.match(bodyOf(code, 'private static void GateEnqueue('), /stopped = gateStopped;[\s\S]*if \(!stopped && [^\n]*\.Add\(j\);[\s\S]*if \(stopped\) \{ Dropped\(j\); return; \}/);   // lf7 N1: its waiters answered
  assert.match(bodyOf(code, 'private static void GateKick('), /if \(gateStopped \|\| gateRunning/);
  assert.match(bodyOf(code, 'private static bool BeginTail('), /if \(gateStopped \|\| gateStuck != null/);
  assert.match(bodyOf(code, 'public static bool Start('), /StartGate\(\);/);
  assert.equal((code.match(/if \(j\.Stop\.IsCancellationRequested\) \{ try \{ req\.Dispose\(\); \} catch \(Exception\) \{ \} return; \}/g) || []).length, 3);   // window, backfill, 0.3.7 htf
  // lf7 N2, N3: a timeout after a stop never marks the gate stuck; a stop between taking a job and sending it sends nothing
  assert.match(bodyOf(code, 'private static void GateTimedOut('), /if \(j\.Stop\.IsCancellationRequested \|\| gateStopped\) return;/);
  assert.match(bodyOf(code, 'private static void GateLoop('), /lock \(GateLock\) stoppedNow = stop\.IsCancellationRequested \|\| gateStopped;\s*if \(stoppedNow\) \{ Dropped\(j\); return; \}\s*ManualResetEventSlim done/);
  // review 6 N1: only the request that made the gate stuck frees it; N2: the worker has its own thread
  assert.match(bodyOf(code, 'private static void GateUnstuck('), /if \(gateStuckJob != j\) backfills = null;/);
  assert.match(bodyOf(code, 'private static void GateKick('), /TaskCreationOptions\.LongRunning/);
  assert.match(code, /Task\.Delay\(BackfillRetryMs, ask\.Stop\)/);
  assert.match(bodyOf(code, 'private static void GateLoop('), /j\.Stop = stop;/);
  assert.doesNotMatch(bodyOf(code, 'private static void GateLoop('), /Thread\.Sleep/);
  assert.match(code, /public static int AnswerCopyMs = 30000;/);
  // review 5 S1: a queued retry waits too, and gets its state back
  assert.match(bodyOf(code, 'private static void BackfillWaits('), /book\.BackfillState\.StartsWith\("failed once", StringComparison\.Ordinal\)/);
  assert.match(bodyOf(code, 'private static void BackfillWaits('), /book\.BackfillState = book\.BackfillWaitWas \?\? "queued";/);
  assert.match(askw, /if \(!Claim\(j\)\) \{ try \{ req\.Dispose\(\); \} catch \(Exception\) \{ \} if \(LateAnswer\(j\)\) GateUnstuck\(j, "window " \+ book\.Root\); return; \}/);
  assert.match(bodyOf(code, 'private static void RunBackfill('), /if \(!Claim\(j\)\) \{ try \{ req\.Dispose\(\); \} catch \(Exception\) \{ \} if \(LateAnswer\(j\)\) GateUnstuck\(j, /);
  // review 5 (found in its race2 probe): a late answer during the marking never frees the gate before it is marked stuck
  assert.match(code, /private static bool LateAnswer\(GateJob j\) \{ return Interlocked\.CompareExchange\(ref j\.State, 4, 2\) != 2; \}/);
  assert.match(bodyOf(code, 'private static void GateLoop('), /GateTimedOut\(j\);\s*if \(Interlocked\.CompareExchange\(ref j\.State, 3, 2\) != 2\) GateUnstuck\(/);
  assert.match(askw, /j\.OnStuck = what => WindowFailed\(book, gen, StuckNote\(what\), false, true\);/);   // item 12: waitsOnNt
  assert.ok(!/RequestQuotes/.test(serve + askw + bodyOf(code, 'private static void OnWindowAnswer(') + bodyOf(code, 'private static void FinishWindow(')), 'no quote request for a window');
  // one tick request to NinjaTrader at a time: windows first, a backfill only with nothing else out (no minute tail either)
  const next = bodyOf(code, 'private static GateJob GateNext(');
  assert.match(next, /if \(gateStuck != null\) return null;/);
  // 0.3.6: with no backfill queued, a daily bars request goes last (no minute tail out, no page loading); else as 0.3.5
  // 0.3.7: higher-timeframe requests a page asked for go there too, ahead of daily bars
  assert.match(next, /if \(GateBackfills\.Count == 0\)\s*\{[\s\S]*?if \(\(GateHtfJobs\.Count == 0 && GateBarJobs\.Count == 0\) \|\| tailsOut > 0\) return null;\s*if \(PageLoading\(\)\) \{ wait = true; return null; \}[\s\S]*?\}\s*if \(tailsOut > 0\) return null;/);
  assert.match(bodyOf(code, 'private static void RequestTicks('), /if \(overdue \|\| !BeginTail\(\)\)/);
  // on NinjaTrader's callback thread only the copy (timed); the rest on a worker
  for (const f of ['private static void AskWindow(', 'private static void RunBackfill(']) {
    const b = bodyOf(code, f);
    assert.match(b, /Stopwatch sw = Stopwatch\.StartNew\(\);/);
    assert.match(b, /Task\.Run\(\(\) => /);
  }
  // the market data handler feeds the book and the pages under the book's lock (then Pending): snapshots are exact
  const md = bodyOf(code, 'private static void OnMarketData(');
  assert.match(md, /lock \(book\.Sync\)\s*\{\s*DateTime nowNt = book\.InTable\(e\.Time\) \? DateTime\.MinValue : NowNt\(\);[^\n]*\s*book\.OnTrade\(/);
  assert.ok(md.indexOf('book.OnTrade(') < md.indexOf('c.Pending.Add('), 'the book takes the trade before any page holds it');
  // S4: ready: the profile copied under the lock, formatted with none held; then ready, then the released trades
  const ready = bodyOf(code, 'private static void MarkReady(Load L, RawBars seam)');
  assert.match(ready, /snap = book\.Snap\(\);\s*(if \(L\.Delta[^\n]*\n\s*)?before = new List<SeamTick>\(client\.Pending\);\s*\}/);   // 0.6.25: the delta table copied in the same moment
  assert.match(ready, /profile = snap\.Json\(L\.Sub, early\.Release\);[\s\S]{0,400}?if \(L\.Delta\) delta = dsnap != null \? dsnap\.Json\(L\.Root, L\.Sub, early\.Release\)[^\n]*\s*\}\s*lock \(client\.Pending\)/);
  assert.match(ready, /if \(profile != null\) burst\.Add\(profile\);\s*(if \(delta != null\) burst\.Add\(delta\);\s*)?burst\.Add\("\{\\"type\\":\\"ready\\"/);
  // the one backfill: profileRoots only, not for a whole table, by date from the session start; one retry, then given up
  assert.match(code, /public static string\[\] ProfileRoots = new string\[\] \{ "MNQ", "NQ", "ES", "MES" \};/);
  assert.match(code, /public static bool BackfillOn = true;/);
  assert.match(bodyOf(code, 'private static void RunBackfill('), /if \(table == null \|\| table\.Whole \|\| book\.BackfillLive == null\)/);
  assert.match(bodyOf(code, 'private static void RunBackfill('), /new BarsRequest\(inst, table\.Start, /);
  const fin = bodyOf(code, 'private static void FinishBackfill(');
  assert.match(fin, /ChartBridgeSeam\.Dedupe\(raw\.Time, raw\.Close, raw\.Volume, raw\.Count, book\.BackfillLive, heldAtAnswer\)/);
  assert.match(fin, /retry = !ask\.Retry;/);
  // no older-history pull, no quote start, no 120 hour cap
  assert.ok(!/olderTicks|"more"|FillState|QuoteStart|TickHoursCap|lastWindowLoadMs/.test(code), 'the older history pull and its pieces are gone');
  assert.match(code, /int tickHours = hm\.Success \? Math\.Max\(0, Math\.Min\(48, /);
  assert.match(bodyOf(code, 'private static string DiagJson()'), /b\.Append\(",\\"books\\":"\)\.Append\(BooksJson\(\)\);/);
  const orders = fs.readFileSync(path.join(__dirname, '..', 'nt8', 'check', 'orders.sh'), 'utf8');
  assert.match(orders, /check\/WindowHarness\.cs/);
});

test('0.3.5: a HEAD request gets headers only (HttpListener refuses a body on a HEAD reply: it was a 500 and an Output line)', () => {
  // Mono's HttpListener drops such a body quietly, so the harness (PinHarness) cannot show the old failure: the source must
  // write a body in one place only, and never for HEAD.
  for (const f of ['ChartBridge.cs', 'ChartBridgeOrders.cs', 'ChartBridgePin.cs']) {
    const c = fs.readFileSync(path.join(__dirname, '..', 'nt8', f), 'utf8');
    const writes = c.match(/OutputStream\.Write\(/g) || [];
    assert.equal(writes.length, f === 'ChartBridge.cs' ? 1 : 0, f + ': body writes');
  }
  const wb = bodyOf(code, 'private static void WriteBody(');
  assert.match(wb, /res\.ContentLength64 = body\.Length;\s*if \(!IsHead\(ctx\)\) res\.OutputStream\.Write\(body, 0, body\.Length\);\s*res\.Close\(\);/);
  assert.match(bodyOf(code, 'private static bool IsHead('), /string\.Equals\(ctx\.Request\.HttpMethod, "HEAD", StringComparison\.OrdinalIgnoreCase\)/);
});

// ---- 0.3.7: quoteHours went with the by-date tick load (removed; 0.3.5 replaced it with the served window)
test('0.3.7: the by-date tick load and its Bid and Ask history are removed; a quoteHours line is only noted (0.5.5: as any unknown key)', () => {
  for (const gone of ['RequestTickHistory', 'RequestQuotes', 'BeginQuotes', 'QuoteAnswered', 'QuotesOutstanding', 'QuoteWindowHours', 'ParseQuoteHours', 'ByDateTickLoads', 'ClassifyLoad', 'ContinueSides', 'NoteSides', 'LastLoadSides', 'CopyTicks', 'TickToMargin;', 'ClassifyBackfill', 'QuoteSeries', 'ContinueTickRule', 'BackfillSides', 'QuoteEndSlack'])
    assert.ok(!code.includes(gone), gone + ' is gone');
  assert.ok(!/public static int QuoteHours/.test(code), 'no quoteHours setting');
  const load = bodyOf(code, 'public static void Load()');
  assert.ok(!/"quoteHours"|"accounts"/.test(load), '0.5.5: no special case for the retired quoteHours and accounts lines');
  assert.match(load, /else ChartBridgeServer\.Log\("config\.txt: " \+ key \+ " is not a ChartBridge setting; the line does nothing"\);/);
  const harness = fs.readFileSync(path.join(__dirname, '..', 'nt8', 'check', 'SidesHarness.cs'), 'utf8');
  assert.ok(!/QuoteHoursCases|ByDateTickLoads/.test(harness));
  // every tick chart load goes to the served window; minute and hour charts keep their 20,000 last trades for the forming minute
  const rt = bodyOf(code, 'private static void RequestTicks(');
  assert.match(rt, /if \(L\.Window\) \{ ServeWindow\(L\); return; \}/);
  assert.match(rt, /new BarsRequest\(L\.Inst, SeamTicksBack\)/);
});

// ---- 0.3.7 data side (behaviour: nt8/check/DataHarness.cs under Mono)
test('0.3.7: settlement only from NinjaTrader, higher-timeframe bars only through the gate, the weekly profile never asks', () => {
  const note = bodyOf(code, 'public static void NoteSettlement(string root, string contract,');
  assert.match(note, /!\(price > 0\)\) return;/, 'only a real price');
  assert.match(note, /DateTime\? day = SettlementDay\(ntTime, NowNt\(\), out provisional, root\);/, 'every value dated from NinjaTrader\'s time on it (0.3.8: and whether it is in the 16:00 to 17:00 buffer)');
  assert.match(bodyOf(code, 'private static void PriorSettlement(string root, DateTime nowNt, out DateTime day, out double p, out DateTime from)'), /day = ChartBridgeCme\.PreviousSession\(cur\);/);   // 0.6.26: cur is ChartBridgeCme.CurrentSession(...)
  assert.match(bodyOf(code, 'public static bool Start('), /LoadSettlementsSoon\(\);[^\n]*\n\s*SubscribeMarketData\(\);/);   // read off NinjaTrader's thread
  // review B2: answers built outside HtfLock, one waiter per page, the 15 s limit
  assert.match(code, /HtfTimeoutMs = 15000/);
  for (const f of ['private static void HtfAnswered(', 'private static void HtfFailed(', 'private static void HtfServe(']) {
    const b = bodyOf(code, f), lockAt = b.indexOf('lock (HtfLock)'), lockBody = b.slice(lockAt, b.indexOf('\n            }', lockAt));
    assert.ok(!/HtfJson\(|HtfBarsText\(/.test(lockBody), f + ' formats nothing under HtfLock');
  }
  assert.match(bodyOf(code, 'private static void AddWaiter('), /AddPage\(s\.Waiters, client, id\);/);   // 0.6.26: one list helper for the waiters and the re-ask's pages
  assert.match(bodyOf(code, 'private static void AddPage('), /if \(pages\[i\]\.Key == client\) \{ pages\[i\] = new KeyValuePair<ChartBridgeClient, string>\(client, id\); return; \}/);
  assert.match(bodyOf(code, 'private static void SubscribeMarketData('), /MarketDataEventArgs st = md\.Settlement;/);
  const md = bodyOf(code, 'private static void OnMarketData(');
  assert.ok(md.indexOf('if (e.IsReset)') < md.indexOf('MarketDataType.Settlement'), 'a reset is never a settlement');
  // the one BarsRequest of the htf code is in HtfRun, started by the gate's worker; the request is a FreesGate job
  for (const f of ['private static void OnHtfMessage(', 'private static void HtfServe(', 'private static void HtfAsk(', 'private static void HtfAnswered(', 'private static void HtfPush(', 'private static void HtfOnTrade('])
    assert.ok(!/new BarsRequest/.test(bodyOf(code, f)), f + ' asks NinjaTrader nothing');
  assert.match(bodyOf(code, 'private static void HtfAsk('), /new GateJob \{ Kind = "htf", Root = s\.Root \+ " " \+ s\.Tf, TimeoutMs = HtfTimeoutMs, FreesGate = true \};[\s\S]*j\.Start = done => HtfRun\(/);
  assert.match(bodyOf(code, 'private static void HtfRun('), /new BarsRequest\(inst, HtfBarsBack\)/);
  for (const f of ['private static void OnWeekProfileMessage(', 'public static string WeekProfileJson('])
    assert.ok(!/BarsRequest|GateEnqueue|GateKick/.test(bodyOf(code, f)), f + ' never asks NinjaTrader');
  // the new messages are strict and documented
  assert.match(bodyOf(code, 'private static void OnHtfMessage('), /ParseStrict\(text, new\[\] \{ "type", "root", "tf" \}, new\[\] \{ "id" \}, out why\)/);
  assert.match(bodyOf(code, 'private static void OnWeekProfileMessage('), /ParseStrict\(text, new\[\] \{ "type", "root" \}, new\[\] \{ "id" \}, out why\)/);
  const proto = fs.readFileSync(path.join(__dirname, '..', 'nt8', 'PROTOCOL.md'), 'utf8');
  for (const t of ['settlement', 'htf', 'htfBar', 'weekProfile']) assert.match(proto, new RegExp('\\| `' + t + '` \\|'), t + ' in PROTOCOL.md');
  assert.ok(!/[\u2013\u2014]/.test(proto), 'no em or en dashes in PROTOCOL.md');
});

test('0.3.8 q: the Time and Sales category comes from the side tagger\'s quote, with no request and no string made per trade', () => {
  // 0.8.0: the body is the overload that also gives the quote (the tick file's bid and ask); the shorter ones call it
  const tagAt = code.indexOf('out int method, out int cat, out double bid, out double ask)');
  const tag = code.slice(tagAt, code.indexOf('public string DiagJson()', tagAt));
  assert.match(tag, /int s = ChartBridgeSides\.Classify\(price, q \? b : double\.NaN, q \? a : double\.NaN[^\n]*\n\s*cat = q \? ChartBridgeSides\.Category\(price, b, a\) : ChartBridgeSides\.NoQ;/,
    'q is read from the very quote the side was classified by (b, a), unknown without one');
  assert.match(code, /\+ ChartBridgeSides\.QJson\(cat\) \+ "\}";/, 'the live tick ends with the q field from QJson');
  assert.match(code, /private static readonly string\[\] QFields = /, 'the five q fields are made once');
  assert.ok(!/cat\.ToString\(|QJson\([^)]*\)\.ToString|"\\"q\\":" \+/.test(code), 'no q string made per trade');
  assert.match(code, /cache\.Add\(h\.Time, h\.Price, h\.Volume, h\.QCode[,)]/, 'the held live trades keep their q in the served window');
  assert.match(code, /for \(int i = start; i < raw\.Count; i\+\+\) cache\.Add\(raw\.Time\[i\], raw\.Close\[i\], raw\.Volume\[i\]\);/, 'NinjaTrader\'s answer has no stored quote: unknown');
});

test('0.3.8 review: never legs from an estimated fill price; settlement updates on one queue', () => {
  assert.ok(!/can only estimate/.test(ocode), 'the estimate warning (legs placed from an estimate) is gone');
  const keep = ocode.slice(ocode.indexOf('private static void KeepBracket(Order entry, bool fromScan, double now)'), ocode.indexOf('private static bool NoPlan('));
  assert.ok(keep.indexOf('if (unknown) { PriceUnknownAlarm(br, inc, where); return; }') > 0 && keep.indexOf('if (unknown) { PriceUnknownAlarm(br, inc, where); return; }') < keep.indexOf('PlaceLegs('),
    'an unknown increment price returns before PlaceLegs (no legs, an error alarm)');
  assert.match(ocode, /if \(qty > 0 && unknown\) \{ PriceUnknownAlarm\(br, qty, where\); return; \}/, 'the scan path too');
  assert.match(ocode, /object\.ReferenceEquals\(x\.Order, entry\) \|\| \(!string\.IsNullOrEmpty\(id\) && x\.OrderId == id\)/, 'the price comes from the entry\'s own executions');
  assert.ok(!/Task\.Run\(\(\) => NoteSettlement/.test(code), 'no task per settlement update');
  assert.match(code, /QueueSettlement\(RootOf\(e\.Instrument\)/, 'updates go to the one queue');
});

// ---- 0.4.0 hardening and markets (behaviour: nt8/check/MarketsHarness.cs under Mono, inside check:orders)
const tsrc = fs.readFileSync(path.join(__dirname, '..', 'nt8', 'ChartBridgeTape.cs'), 'utf8');
const tcode = tsrc.split('\n').map(l => l.replace(/^\s*\/\/.*$/, '').replace(/([;{})])\s*\/\/.*$/, '$1')).join('\n');

test('0.4.0: the new file ships and is checked; it places no orders', () => {
  assert.ok(JSON.parse(fs.readFileSync(path.join(__dirname, '..', 'nt8', 'install-files.json'), 'utf8')).addons.includes('nt8/ChartBridgeTape.cs'));
  for (const f of ['check.sh', 'orders.sh']) assert.match(fs.readFileSync(path.join(__dirname, '..', 'nt8', 'check', f), 'utf8'), /ChartBridgeBars\.cs ChartBridgeTape\.cs/);
  assert.match(fs.readFileSync(path.join(__dirname, '..', 'nt8', 'check', 'orders.sh'), 'utf8'), /check\/MarketsHarness\.cs/);
  assert.match(fs.readFileSync(path.join(__dirname, '..', 'nt8', 'check', 'OrdersHarness.cs'), 'utf8'), /MarketsHarness\.Run\(Check\);/);
  const forbidden = [/\.Submit\s*\(/, /\.CreateOrder\s*\(/, /\.Change\s*\(/, /\.Flatten\s*\(/, /\.Cancel\s*\(/, /\bOrderAction\./, /ChartBridgeOrders\.\w+\s*\(/];
  for (const re of forbidden) assert.ok(!re.test(tcode), 'ChartBridgeTape.cs: ' + re);
});

test('0.4.0: quote-only markets are served for the Quote board and refused for every order', () => {
  assert.match(code, /public static string\[\] Roots = new string\[\] \{ "MNQ", "NQ", "MES", "ES" \};/, 'the traded roots stay MNQ, NQ, MES, ES');
  assert.match(tcode, /DefaultQuoteRoots\(\) \{ return new\[\] \{ "YM", "RTY", "GC", "SI", "CL", "6E", "ZN", "ZB" \}; \}/);
  assert.match(bodyOf(code, 'public static void Load()'), /else if \(key == "quoteRoots"\) QuoteRoots = /);
  // the order code's lookups never reach a quote-only contract; the data side has its own
  assert.match(bodyOf(code, 'public static Instrument InstrumentFor(string root)'), /if \(ChartBridgeConfig\.QuoteOnly\(root\)\) return null;/);
  assert.match(bodyOf(code, 'public static string RootFor(Instrument inst)'), /return ChartBridgeConfig\.QuoteOnly\(kv\.Key\) \? null : kv\.Key;/);
  assert.ok(!/ChartBridgeServer\.ServedInstrumentFor/.test(ocode), 'the order file never uses the data side\'s lookup');
  // one early check, right after the gate, with a plain reason; for change, plan and cancel the root of the order named
  const q = fnBody('QuoteOnly');
  assert.match(q, /ChartBridgeConfig\.QuoteOnly\(root\)/);
  assert.match(q, /ById\.TryGetValue\(id, out o\)/);
  assert.match(q, /is quote only: ChartBridge shows its prices on the Quote board and refuses every order for it/);
  // hello: quoteOnly and priceFormat before the settlement fields (pages that read the end keep working)
  assert.match(bodyOf(code, 'private static string HelloJsonFor('), /\\"pointValue\\":"\)[^\n]*\n\s*\.Append\(",\\"quoteOnly\\":"\)[^\n]*\n\s*\.Append\(",\\"priceFormat\\":"\)[^\n]*\n\s*\.Append\(SettlementHelloFields\(/);
  // the traded roots keep their roll: the index rule (ChartBridgeServer.FrontMonth) for any root not in the table, YM and RTY too
  assert.match(tcode, /if \(s == null \|\| s\.Roll == IndexRoll\) return ChartBridgeServer\.FrontMonth\(nowEt\);/);
  assert.match(tcode, /GetProperty\("RolloverCollection"\)/, 'NinjaTrader\'s own rollover list, by reflection');
});

test('0.4.0: the settlement snapshot goes through the one queue; error lines once a minute', () => {
  const sub = bodyOf(code, 'private static void SubscribeMarketData(');
  assert.match(sub, /QueueSettlement\(kv\.Key, kv\.Value\.FullName, st\.Price, st\.Time, "snapshot"\)/);
  assert.ok(!/NoteSettlement\(/.test(sub), 'no direct NoteSettlement at subscription');
  assert.match(code, /try \{ NoteSettlement\(\(string\)x\[0\], \(string\)x\[1\], \(double\)x\[2\], \(DateTime\)x\[3\], \(string\)x\[4\]\); \}/);
  for (const k of ['tick error', 'tick send error', 'history error']) {
    assert.match(code, new RegExp('CbLogLimit\\.Error\\("' + k + '", ex\\)'));
    assert.ok(!code.includes('Log("' + k + ': "'), k + ' no longer logged on every fault');
  }
  assert.match(tcode, /public const double EveryMs = 60000;/);
});

test('0.4.0: the tape counters run after the send, on their own, with no lock and nothing made per trade', () => {
  const md = bodyOf(code, 'private static void OnMarketData(');
  const tape = md.indexOf('ChartBridgeTape.OnPrint(');
  assert.ok(tape > md.indexOf('c.Send(json)') && tape > md.indexOf('ChartBridgeOrders.NoteLast(') && tape > md.indexOf('c.Pending.Add('), 'after the send and NoteLast');
  assert.match(md, /try \{ ChartBridgeTape\.OnPrint\(root, book\.Tick, ChartBridgeTime\.UtcMs\(utc\), rx, t, e\.Price\); \}\s*catch \(Exception tx\) \{ ChartBridgeTape\.Failed\(tx\); \}/);
  // outside the book lock: at the lock statement's own indent, after it (the lock's block has closed)
  const indentOf = at => { const ls = md.lastIndexOf('\n', at) + 1; return md.slice(ls, at).match(/^ */)[0].length; };
  assert.ok(tape > md.indexOf('lock (book.Sync)') && indentOf(tape) === indentOf(md.indexOf('lock (book.Sync)')) && tape < md.indexOf('HtfOnTrade('), 'outside the book lock, before the higher-timeframe bars');
  const onPrint = tcode.slice(tcode.indexOf('public void OnPrint(double uMs'), tcode.indexOf('public static class ChartBridgeTape'));
  assert.ok(!/\bnew\b|lock \(|\.ToString\(|string\.|Sort\(|OrderBy\(|\+ "/.test(onPrint), 'TapeRoot.OnPrint: no allocation, lock, string or sorting');
  assert.match(code, /b\.Append\(",\\"tape\\":"\)\.Append\(ChartBridgeTape\.DiagJson\(\)\);/);
  assert.match(code, /b\.Append\(",\\"health\\":"\)\.Append\(HealthJson\(\)\);/);
});

// ---- 0.4.0 accounts (behaviour: nt8/check/AccountsHarness.cs under Mono, inside check:orders)
test('0.4.0 accounts: ChartBridgeAccounts.cs ships, never places an order, and the v3 switches are ON by default (Anthony 2026-10-07)', () => {
  const asrc = fs.readFileSync(path.join(__dirname, '..', 'nt8', 'ChartBridgeAccounts.cs'), 'utf8');
  const acode = asrc.split('\n').map(l => l.replace(/^\s*\/\/.*$/, '').replace(/([;{})])\s*\/\/.*$/, '$1')).join('\n');
  const vsrc = fs.readFileSync(path.join(__dirname, '..', 'nt8', 'ChartBridgeV3.cs'), 'utf8');
  const vcode = vsrc.split('\n').map(l => l.replace(/^\s*\/\/.*$/, '').replace(/([;{})])\s*\/\/.*$/, '$1')).join('\n');
  const addons = JSON.parse(fs.readFileSync(path.join(__dirname, '..', 'nt8', 'install-files.json'), 'utf8')).addons;
  assert.ok(addons.includes('nt8/ChartBridgeAccounts.cs') && addons.includes('nt8/ChartBridgeV3.cs'));
  for (const f of ['check.sh', 'orders.sh']) assert.match(fs.readFileSync(path.join(__dirname, '..', 'nt8', 'check', f), 'utf8'), /ChartBridgeTape\.cs ChartBridgeV3\.cs ChartBridgeAccounts\.cs/);
  assert.match(fs.readFileSync(path.join(__dirname, '..', 'nt8', 'check', 'orders.sh'), 'utf8'), /check\/AccountsHarness\.cs/);
  assert.match(fs.readFileSync(path.join(__dirname, '..', 'nt8', 'check', 'OrdersHarness.cs'), 'utf8'), /Section\("accounts \(B2\)", AccountsHarness\.Run\);/);
  // no order call of any kind: closing goes through ChartBridgeOrders.cs's gated functions
  for (const [name, c] of [['ChartBridgeAccounts.cs', acode], ['ChartBridgeV3.cs', vcode]]) {
    for (const re of [/\.Submit\s*\(/, /\.CreateOrder\s*\(/, /\.Change\s*\(/, /\.Cancel\s*\(/, /\.Flatten\s*\(/, /CancelAllOrders/, /\bAtm\w*\./, /\bOrderAction\./])
      assert.ok(!re.test(c), name + ': ' + re);
    assert.ok(!/(^|[\s(=,+:?])\$"/m.test(c) && !/\?\.\w/.test(c) && !/\bnameof\(/.test(c), name + ': C# 5 only');
  }
  // the shared v3 helper the other lanes call (lead, 2026-10-07)
  for (const re of [/public static bool IsV3\(ChartBridgeClient c\)/, /public static string SwitchesJson\(\)/, /public static string Gate\(ChartBridgeClient client\) \{ return ChartBridgeOrders\.Gate\(client\); \}/,
    /public static Dictionary<string, string> Flat\(string text, string type, string\[\] allowed, out string why\)/, /public static bool OrderTypes \{ get/, /public static bool Bot \{ get/])
    assert.match(vcode, re);
  // never turns trading on or off, never changes a switch from inside
  assert.ok(!/Enabled\s*=/.test(acode) && !/TradeAccounts\.(Add|Clear|Remove)/.test(acode), 'never touches trading or tradeAccounts');
  // the switches (Anthony 2026-10-07: no switches): ON by default, at start and after every Reset; config.txt's off line turns one
  // off; on, true and 1 leave it on; nothing else sets them (no lane's ResetConfig touches a switch)
  assert.match(vcode, /private static readonly bool\[\] Values = Names\.Select\(n => true\)\.ToArray\(\);/);
  assert.match(vcode, /public static void Reset\(\) \{ lock \(Values\) for \(int i = 0; i < Values\.Length; i\+\+\) Values\[i\] = true; \}/);
  assert.match(vcode, /bool on = v\.Equals\("on", StringComparison\.OrdinalIgnoreCase\) \|\| v\.Equals\("true", StringComparison\.OrdinalIgnoreCase\) \|\| v == "1";/);
  assert.match(bodyOf(code, 'public static void Load()'), /ChartBridgeSwitches\.Reset\(\);[\s\S]*ChartBridgeSwitches\.Note\(key, val\);/);
  for (const f of ['ChartBridgeOrders.cs', 'ChartBridgeMerge.cs', 'ChartBridgeStrategies.cs', 'ChartBridgeCopier.cs', 'ChartBridgeBot.cs', 'ChartBridgeAccounts.cs', 'ChartBridge.cs']) {
    const c = fs.readFileSync(path.join(__dirname, '..', 'nt8', f), 'utf8').split('\n').map(l => l.replace(/^\s*\/\/.*$/, '').replace(/([;{})])\s*\/\/.*$/, '$1')).join('\n');
    assert.ok(!/ChartBridgeSwitches\.Note\(/.test(c.replace('ChartBridgeSwitches.Note(key, val);', '')), f + ': only config.txt sets a switch');
  }
  // trading = true stays the master switch: its default and its reading never changed
  assert.match(ocode, /public static void ResetConfig\(\) \{ Enabled = false;/);
  // the undocumented trailing drawdown is read by name (compiles on every NinjaTrader 8), and a 0 is not trusted until a value was seen
  assert.match(acode, /ItemNamed\("TrailingMaxDrawdown"\)/);
  assert.ok(!/AccountItem\.TrailingMaxDrawdown/.test(acode), 'TrailingMaxDrawdown only by name');
  assert.match(acode, /if \(v != 0\) DrawdownSeen\.Add\(a\.Name\);/);
  // the daily loss room is never estimated
  assert.match(acode, /\.Append\(",\\"roomDailyLoss\\":null"\)/);
  // accounts.txt: written whole via a temp file, never rewritten after a failed read; only from the timer or a page's thread
  assert.match(acode, /if \(!loaded \|\| readError != null \|\| !dirty\) return;/);
  assert.match(acode, /ChartBridgeFiles\.WriteWhole\(FilePath, text\);/, '0.6.3 (audit C3): through a temp file, write-through, the old copy kept');
  assert.ok(!/Save\(\)|FlushLog\(\)/.test(bodyOf(acode, 'public static void StartNow(')), 'no write at start (NinjaTrader\'s thread)');
  assert.match(acode, /public const double GraceMs = 10000;/);
  // the main file: client, accountTrade, accountArchive and accountUnarchive (0.5.1) go to ChartBridgeAccounts; "accounts" rides the order lane
  assert.match(code, /else if \(type == "client" \|\| type == "accountTrade" \|\| type == "accountArchive" \|\| type == "accountUnarchive" \|\| type == "accountPersonal"\)\s*ChartBridgeAccounts\.OnMessage\(client, type, text\);/);
  assert.match(code, /ChartBridgeAccounts\.Start\(\);[^\n]*\n[\s\S]*?WatchAccounts\(\);/);
});

// ---- 0.4.0 B4: Merge stops and targets (behaviour: nt8/check/MergeHarness.cs under Mono, inside check:orders)
const msrc = fs.readFileSync(path.join(__dirname, '..', 'nt8', 'ChartBridgeMerge.cs'), 'utf8');
const mcode = msrc.split('\n').map(l => l.replace(/^\s*\/\/.*$/, '').replace(/([;{})])\s*\/\/.*$/, '$1')).join('\n');
const mBody = name => {
  const re = new RegExp('\\bstatic [\\w<>\\[\\], ]+ ' + name + '\\('), m = re.exec(mcode);
  assert.ok(m, name + ' not found');
  const i = mcode.indexOf('{', m.index);
  let depth = 0;
  for (let j = i; j < mcode.length; j++) { if (mcode[j] === '{') depth++; else if (mcode[j] === '}' && --depth === 0) return mcode.slice(m.index, j + 1); }
  return mcode.slice(m.index);
};

test('0.4.0 B4: Merge ships, is checked, and is ON by default (the off line turns it off)', () => {
  assert.ok(JSON.parse(fs.readFileSync(path.join(__dirname, '..', 'nt8', 'install-files.json'), 'utf8')).addons.includes('nt8/ChartBridgeMerge.cs'));
  for (const f of ['check.sh', 'orders.sh']) assert.match(fs.readFileSync(path.join(__dirname, '..', 'nt8', 'check', f), 'utf8'), /ChartBridgeTape\.cs [^\n]*ChartBridgeMerge\.cs/);
  assert.match(fs.readFileSync(path.join(__dirname, '..', 'nt8', 'check', 'orders.sh'), 'utf8'), /check\/MergeHarness\.cs/);
  assert.match(fs.readFileSync(path.join(__dirname, '..', 'nt8', 'check', 'OrdersHarness.cs'), 'utf8'), /Section\("merge \(B4\)", MergeHarness\.Run\);/);
  // integration: one source of truth, the shared v3 switches (ChartBridgeV3.cs); the answer goes through the shared v3 send
  assert.match(mcode, /public static bool MergeOn \{ get \{ return ChartBridgeV3\.Merge; \} \}/);
  assert.ok(!/ChartBridgeSwitches/.test(mBody('MergeResetConfig')), 'the switch default (on) is ChartBridgeSwitches.Reset\'s only');
  assert.match(fnBody('ResetConfig'), /MergeResetConfig\(\);/);
  assert.match(mBody('MergeReadConfig'), /return key == "merge";/);
  assert.match(mBody('MergeSendToV3Pages'), /ChartBridgeV3\.SendToV3Traders\(json\);/);
  assert.ok(!/MergeOn = /.test(mcode), 'nothing sets MergeOn but config.txt');
  assert.match(mBody('MergeStart'), /^[^]*?\{\s*if \(!MergeOn\) return MergeRefuse\(/, 'the switch is the first check');
  assert.ok(!/MergeOn = true|Enabled = |trading/.test(mcode.replace(/trading off|trading is off/g, '')), 'Merge never turns a switch or trading on or off');
  // the hooks: the message, its keys, the freeze before every other order action, Flatten first ends the swap
  assert.match(fnBody('OnMessage'), /else if \(type == "merge"\) why = MergeStart\(client, top, cid\);/);
  // fix1 (F1): the swap ends only inside Flatten, after its gates, in one step with the flatten call
  assert.match(fnBody('OnMessage'), /else if \(type == "flatten"\) why = Flatten\(top\);/);
  assert.ok(!/MergeOnFlatten/.test(ocode + mcode), 'no Merge abort before Flatten is checked');
  const fl = fnBody('Flatten');
  assert.ok(fl.indexOf('if (account == null) return why;') < fl.indexOf('MergeFlattenSend(') && fl.indexOf('if (inst == null) return') < fl.indexOf('MergeFlattenSend('), 'the gates first');
  assert.match(fl, /MergeFlattenSend\(account, inst, \(\) => account\.Flatten\(new\[\] \{ inst \}\)\);/);
  assert.match(ocode, /\{ "merge", new\[\] \{ "type", "cid", "account", "root" \} \}/);
  assert.match(code, /else if \(type == "merge"\) ChartBridgeOrders\.OnMessage\(client, type, text\);/);
  assert.match(code, /if \(ChartBridgeOrders\.MergeOn\) b\.Append\(",\\"merges\\":"\)\.Append\(ChartBridgeOrders\.MergeDiagJson\(\)\);/);
});

test('0.4.0 B4: Merge sends order calls only from MergeAct (under the Flatten lock) and the merged-set upkeep', () => {
  let rest = mcode;
  for (const f of ['MergeAct', 'MergeKeepSet', 'MergeShrinkToHeld']) rest = rest.replace(mBody(f), '');
  for (const re of [/\.Submit\s*\(/, /\.Change\s*\(/, /\.Cancel\s*\(/, /\.Flatten\s*\(/]) assert.ok(!re.test(rest), 'order call outside MergeAct, MergeKeepSet and MergeShrinkToHeld: ' + re);
  assert.ok(!/\.Flatten\s*\(|\.Submit\s*\(|CreateOrder\s*\(/.test(mBody('MergeKeepSet')), 'the upkeep only shrinks and cancels');
  assert.ok(!/\.Flatten\s*\(|\.Submit\s*\(|\.Cancel\s*\(|CreateOrder\s*\(/.test(mBody('MergeShrinkToHeld')), 'fix1: the first-seen upkeep only shrinks');
  const act = mBody('MergeAct');
  assert.match(act, /lock \(MergeSendLock\)\s*\{\s*if \(s\.Aborted\) return "Flatten";/, 'nothing is sent after Flatten');
  assert.match(mBody('MergeFlattenSend'), /lock \(MergeSendLock\)\s*\{\s*foreach \(MergeSwapState s in hit\) s\.Aborted = true;[^\n]*\n\s*try \{ flatten\(\); \}/);
  // never over-protected: S grows only after the pair is confirmed cancelled, and only within the position
  const swap = mBody('MergeSwap');
  assert.ok(swap.indexOf('MergeCancelUnit(s, u)') < swap.indexOf('MergeGrowStop(s, u.Qty)'), 'cancel first, then grow');
  assert.match(swap, /if \(stops \+ u\.Qty > Math\.Abs\(s\.Pos\)\) return/);
  assert.match(mBody('MergeCheck'), /if \(MergeStopCover\(s\) > Math\.Abs\(s\.Pos\)\) return/);
  // the restore puts a pair back only for what the position still needs
  assert.match(mBody('MergePlaceAgain'), /qty = Math\.Min\(u\.Qty, pos - MergeStopCover\(s\)\)/);
  // C# 5
  assert.ok(!/(^|[\s(=,+:])\$"/m.test(mcode) && !/\?\.\w/.test(mcode) && !/\bnameof\(/.test(mcode), 'C# 5 only');   // a regex's "...)?$" end is fine
});

// ---- 0.4.0 copier engine (copier = on, off by default; behaviour: nt8/check/CopierHarness.cs under Mono, inside check:orders)
const csrc = fs.readFileSync(path.join(__dirname, '..', 'nt8', 'ChartBridgeCopier.cs'), 'utf8');
const ccode = csrc.split('\n').map(l => l.replace(/^\s*\/\/.*$/, '').replace(/([;{})])\s*\/\/.*$/, '$1')).join('\n');
const copierBodies = name => {
  const out = [], re = new RegExp('\\bstatic [\\w<>?, ]+ ' + name + '\\(', 'g');
  let m;
  while ((m = re.exec(ccode))) {
    const start = m.index, i = ccode.indexOf('{', start);
    let depth = 0, end = ccode.length;
    for (let j = i; j < ccode.length; j++) { if (ccode[j] === '{') depth++; else if (ccode[j] === '}' && --depth === 0) { end = j + 1; break; } }
    out.push(ccode.slice(start, end));
  }
  assert.ok(out.length > 0, name + ' not found in ChartBridgeCopier.cs');
  return out.join('\n');
};

test('0.4.0 copier: the file ships, is compiled and run by both checks, and is C# 5', () => {
  assert.ok(JSON.parse(fs.readFileSync(path.join(__dirname, '..', 'nt8', 'install-files.json'), 'utf8')).addons.includes('nt8/ChartBridgeCopier.cs'));
  for (const f of ['check.sh', 'orders.sh']) assert.match(fs.readFileSync(path.join(__dirname, '..', 'nt8', 'check', f), 'utf8'), /ChartBridgeTape\.cs [^\n]*ChartBridgeCopier\.cs [^\n]*check\/Nt8Stubs\.cs/);
  assert.match(fs.readFileSync(path.join(__dirname, '..', 'nt8', 'check', 'orders.sh'), 'utf8'), /check\/CopierHarness\.cs/);
  assert.match(fs.readFileSync(path.join(__dirname, '..', 'nt8', 'check', 'OrdersHarness.cs'), 'utf8'), /Section\("copier \(B5\)", CopierHarness\.Run\);/);
  assert.ok(!/(^|[\s(=,+:?])\$"/m.test(ccode), 'string interpolation');
  assert.ok(!/\?\.\w/.test(ccode), 'null-conditional ?.');
  assert.ok(!/\bnameof\(|\bout var\b/.test(ccode), 'nameof or out var');
});

test('0.4.0 copier: on by default (the off line turns it off), and it never turns trading or itself on or off', () => {
  // integration: one source of truth, the shared v3 switches (ChartBridgeV3.cs); the one v3 handshake and send (no stub left)
  assert.match(ccode, /public static bool Enabled \{ get \{ return ChartBridgeV3\.Copier; \} \}/);
  assert.ok(!/ChartBridgeSwitches/.test(copierBodies('ResetConfig')), 'the switch default (on) is ChartBridgeSwitches.Reset\'s only');
  assert.match(copierBodies('ReadConfig'), /return key == "copier";/);
  assert.match(copierBodies('IsV3'), /return ChartBridgeV3\.IsV3\(c\);/);
  assert.match(copierBodies('Broadcast'), /ChartBridgeV3\.SendToV3Traders\(json\);/);
  assert.ok(!/Stub|NoteV3/.test(ccode), 'no v3 stub left in the copier');
  assert.ok(!/ChartBridgeOrders\.Enabled\s*=|ReadConfig\("trading"|\bEnabled = true\b/.test(ccode), 'never sets trading or the switch');
  // every hook returns at once with the switch off
  for (const f of ['LeaderEntryCheck', 'LeaderEntryRegister', 'LeaderEntrySent', 'LeaderEntryDropped', 'LeaderFilled', 'OnOrderUpdate', 'OnPositionUpdate', 'Tick', 'Start'])
    assert.match(copierBodies(f), /if \(!Enabled[ )|]/, f + ' checks the switch first');
  assert.match(copierBodies('OnMessage'), /if \(why == null && !Enabled\) why = "The copier is off \(copier = off in config\.txt\)\.";/);
  assert.match(copierBodies('OnMessage'), /string why = ChartBridgeOrders\.CopierGate\(client\);/, 'gates 1, 4 and 7 first');
});

test('0.4.0 copier: the hooks in ChartBridge.cs and ChartBridgeOrders.cs are one marked line each', () => {
  for (const f of ['ChartBridge.cs', 'ChartBridgeOrders.cs']) {
    const lines = fs.readFileSync(path.join(__dirname, '..', 'nt8', f), 'utf8').split('\n').filter(l => /ChartBridgeCopier\.|CopierLeaderFill\(|copierWhy|partial class ChartBridgeOrders/.test(l));
    assert.ok(lines.length > 0, f);
    for (const l of lines) assert.match(l, /\/\/ 0\.4\.0 copier:/, f + ': unmarked hook: ' + l.trim());
  }
  const place = fnBody('PlaceOrderLocked');
  assert.ok(place.indexOf('ChartBridgeCopier.LeaderEntryCheck(account, stopTicks > 0)') < place.indexOf('account.Submit('), 'the stop rule is checked before the leader entry is sent');
  // review 2 finding 8: registered before Submit (a fill inside Submit is copied); dropped if Submit throws; orders-mode copies after
  assert.ok(place.indexOf('ChartBridgeCopier.LeaderEntryRegister(order, kind, price)') < place.indexOf('account.Submit('), 'the leader entry is registered before it is sent');
  assert.match(place, /try \{ account\.Submit\(new\[\] \{ order \}\); \}\s*catch \(Exception\) \{ lock \(Sync\) Ours\.Remove\(order\); if \(!bot\) ChartBridgeCopier\.LeaderEntryDropped\(order\); throw; \}/);
  assert.ok(place.indexOf('ChartBridgeCopier.LeaderEntrySent(order)') > place.indexOf('account.Submit('), 'the orders-mode copies go after it is sent');
});

test('0.4.0 copier: order calls only in its named functions; every one passes the account gates (no Sim lock, Anthony 2026-10-07)', () => {
  const placing = ['CopyIncrement', 'PlaceOrdersCopies', 'Send', 'PlaceStop', 'MoveFollowerEntries', 'CancelFollowerEntries', 'MoveStops', 'StartReduce', 'SendReduce', 'Flatten', 'SendClose', 'SubmitOne', 'CancelStuckClose', 'FlattenLate', 'TrimStops', 'Sweep', 'Recover', 'CancelOnFlat'];   // FlattenLate: review 2 finding 1; TrimStops: review 3 B; CancelOnFlat: minors (1); SendClose: 0.4.3
  let rest = ccode;
  for (const f of placing) rest = rest.split(copierBodies(f)).join('');
  for (const re of [/\.Submit\s*\(/, /\.CreateOrder\s*\(/, /\.Change\s*\(/, /\.Cancel\s*\(/, /\.Flatten\s*\(/])
    assert.ok(!re.test(rest), 'copier order call outside its named functions: ' + re);
  assert.ok(!/CancelAllOrders|StartAtmStrategy|\bAtm\w*\./.test(ccode), 'no ATM or cancel-all calls');
  // S1 (Anthony 2026-10-07): no Sim lock. Sim refuses nothing (it is only shown); every entry passes the account gates through
  // Eligible (connected, not Gone, gate 2: the checkmark or tradeAccounts, the cap), every exit through ExitAllowed (connected, watched)
  assert.ok(!/IsSim\(/.test(ccode.replace(copierBodies('StateJson'), '').replace(/public static Func<Account, bool> IsSim = ReadSim;/, '')), 'IsSim only marks a follower (StateJson)');
  assert.ok(!/not a Sim account/.test(ccode), 'no Sim refusal left');
  const elig = copierBodies('Eligible');
  for (const re of [/if \(!Up\(a\)\)/, /if \(IsGone\(a\)\)/, /if \(!ChartBridgeOrders\.AccountTradable\(a\.Name\)\)/, /ChartBridgeOrders\.CopierFindAccount\(a\.Name, out w\) == null/, /ChartBridgeOrders\.CopierCapProblem\(/, /if \(IsBotAccount\(a\)\)/])
    assert.match(elig, re, 'Eligible: ' + re);
  assert.match(copierBodies('ExitAllowed'), /if \(!Up\(c\.A\) \|\| !ChartBridgeServer\.EnsureWatched\(c\.A\)\)/);
  for (const f of ['CopyIncrement', 'PlaceOrdersCopies']) assert.match(copierBodies(f), /Eligible\(/, f + ' checks the follower');
  for (const f of ['StartReduce', 'SendReduce', 'Flatten', 'SendClose', 'FlattenLate']) assert.match(copierBodies(f), /ExitAllowed\(/, f + ' checks the exit');
  // the bot's account is never a follower that is on (both directions)
  assert.match(ccode, /if \(on\.Groups\[1\]\.Value == "true" && IsBotAccount\(a\)\)/);
  assert.match(copierBodies('BotEntryCheck'), /if \(isFollower\)/);
  // Sim is read from NinjaTrader's Provider, exactly "Simulator"; Backtest and Playback never (for the page's SIM or LIVE mark)
  assert.match(copierBodies('ReadSim'), /IsNeverTradable\(a\.Name \?\? ""\)\) return false;\s*return ProviderOf\(a\) == "Simulator";/);
  // entries are sent under PlaceLock (one order check and send at a time across all pages); legs are GTC stops, entries Day
  for (const f of ['CopyIncrement', 'PlaceOrdersCopies']) assert.match(copierBodies(f), /lock \(ChartBridgeOrders\.CopierPlaceLock\)/);
  assert.match(copierBodies('PlaceStop'), /OrderType\.StopMarket, OrderEntry\.Manual, TimeInForce\.Gtc, qty, 0, sp, ""/);
  // never cross zero (0.4.3, WORK 2026-10-07): never NinjaTrader's Flatten on a follower; a close cancels every order there that
  // may still fill, and SendClose sends only after NinjaTrader confirms, every fill there has come through, and both readings
  // agree (or, at the time limit, the smaller); a reduce is sent only after the stops are confirmed shrunk
  assert.ok(!/\.Flatten\s*\(/.test(ccode), 'the copier never calls NinjaTrader\'s Flatten');
  const fl = copierBodies('Flatten');
  assert.match(fl, /if \(FlatThrough\(c, ChartBridgeTime\.NowUtcMs\(\)\)\) \{ CloseDone\(c\); return; \}\s*if \(Flat\(c\.A, c\.Inst\)\) return;[^\n]*\n\s*lock \(Lk\) c\.CloseOwed = true;[\s\S]*List<Order> working = ChartBridgeOrders\.CopierMayFill\(c\.A, c\.Inst\);[\s\S]*c\.A\.Cancel\(working\.ToArray\(\)\);[\s\S]*CheckReduces\(now\);/);
  // second review (1): a close sent that may still fill counts as under way (never a second close on top of it)
  assert.match(fl, /running = Reduces\.Any\(x => x\.C == c && x\.Close\) \|\| \(c\.CloseOrder != null && !ChartBridgeOrders\.CopierDone\(c\.CloseOrder\)\);/);
  assert.ok(!/\.Submit\(/.test(fl), 'Flatten only cancels; the close is SendClose, after confirmation');
  assert.match(copierBodies('CheckReduces'), /string unnoted = done \? ChartBridgeOrders\.CopierUnnotedFill\(r\.C\.A, r\.C\.Inst, now\) : null;/);
  // second review (6): one refused order never stops the rest of the pass
  assert.match(copierBodies('CheckReduces'), /try \{ if \(r\.Close\) SendClose\(r, now\); else SendReduce\(r, now\); \}\s*catch \(Exception ex\)/);
  assert.match(copierBodies('Reconcile'), /try \{ ReconcileOne\(c, la, entries, now\); \}\s*catch \(Exception ex\)/);
  // third review (3): a leader exit too: each follower on its own
  assert.match(copierBodies('LeaderExit'), /try\s*\{\s*if \(nowAbs == 0\)[\s\S]*ScaleOut\(c, prevAbs, nowAbs, ts\);\s*\}\s*catch \(Exception ex\)/);
  // third review (1): a late fill is booked once NinjaTrader's position updates after it went late; followers looked at each second
  assert.match(ocode, /CopierSawPosition\(account, inst\);/);
  assert.match(ccode, /if \(ExecSeq\.TryGetValue\(o, out seqExec\) && seqNow > seqExec\) \{ NotedFilled\[o\] = o\.Filled;/);
  assert.match(copierBodies('Tick'), /WatchUnnoted\(now\);/);
  // third review (2): a close not done in 10 s is said once and cancelled; FlatThrough never clears an owed close beside a live one
  assert.match(copierBodies('ReconcileOne'), /if \(co != null && !ChartBridgeOrders\.CopierDone\(co\)\)[\s\S]*CancelStuckClose\(c, co\);/);
  assert.match(copierBodies('FlatThrough'), /\(co == null \|\| ChartBridgeOrders\.CopierDone\(co\)\)/);
  const sc = copierBodies('SendClose');
  // second review (2): what may still fill and the fills not through are read before the positions and again after; then a
  // fill not through waits (or, past the 3 s limit, nothing is sent: owed); an order that may still fill sends nothing
  const i1 = sc.indexOf('List<Order> still = ChartBridgeOrders.CopierMayFill('), i2 = sc.indexOf('string unnoted = ChartBridgeOrders.CopierUnnotedFill('),
        i3 = sc.indexOf('int l = ChartBridgeOrders.CopierListed('), i4 = sc.indexOf('List<Order> still2 = ChartBridgeOrders.CopierMayFill('),
        i5 = sc.indexOf('string unnoted2 = ChartBridgeOrders.CopierUnnotedFill('), i6 = sc.indexOf('SubmitOne(');
  assert.ok(i1 >= 0 && i1 < i2 && i2 < i3 && i3 < i4 && i4 < i5 && i5 < i6, 'SendClose: checks, positions, checks again, then the send');
  assert.match(sc, /if \(unnoted == null\) unnoted = unnoted2;\s*foreach \(Order o in still2\) if \(!still\.Contains\(o\)\) still\.Add\(o\);/);
  assert.match(sc, /if \(unnoted != null\)\s*\{\s*if \(now - r\.Since < ReduceConfirmMs\) \{[^}]*Reduces\.Add\(r\); return; \}\s*ChartBridgeOrders\.CopierAlarm\([^\n]*nothing was sent[^\n]*\n\s*Event\([^\n]*not closed: the fill of " \+ unnoted[^\n]*\n\s*return;\s*\}/);
  assert.match(sc, /if \(still\.Count > 0\)\s*\{\s*ChartBridgeOrders\.CopierAlarm\([^\n]*\n\s*Event\([^\n]*\n\s*return;\s*\}/);
  // second review (3): a late closing fill is taken off (never more than the readings less it); nothing when that leaves none
  assert.match(sc, /int dir = Math\.Sign\(l\), shows = Math\.Min\(Math\.Abs\(l\), Math\.Abs\(e\)\), late = dir > 0 \? lateSells : lateBuys, held = shows - late;/);
  assert.match(sc, /if \(held <= 0\)\s*\{\s*Event\([^\n]*\n\s*return;\s*\}/);
  // second review (1): owed until flat: the close sent is kept, the owed flag is not cleared on sending
  assert.match(sc, /SubmitOne\(c\.A, x\);[^\n]*\n[^\n]*\n\s*lock \(Lk\) \{ c\.CloseOrder = x; c\.CloseSentAt = now; c\.CloseCancelSent = false; \}/);
  assert.ok(!/CloseOwed = false/.test(sc), 'SendClose never clears the owed close itself (only CloseDone, when flat with every fill through)');
  assert.ok(!/\.Submit\(/.test(copierBodies('StartReduce')), 'StartReduce only shrinks stops; the reduce is SendReduce, after confirmation');
  // review 2 finding 2: the copier's own share only, and never more than leaves the working stops within the position;
  // second review (3): less any late closing fill
  assert.match(copierBodies('SendReduce'), /int held = Held\(c\.A, c\.Inst, c\.Dir\) - \(c\.Dir > 0 \? lateSells : lateBuys\), stops = StopsWorking\(c\.A, c\.Inst, c\.Dir\), k = Math\.Min\(r\.Cut, held - stops\);/);
  // second review (7): an owed copy record is never replaced
  assert.match(copierBodies('CopyFor'), /\(!c\.CloseOwed && c\.Intended <= 0/);
  // second review (4) and (5): the leader is blocked only while a close runs (both ways); owed but on the other side: handed over
  assert.match(copierBodies('ClearLeader'), /closing = Reduces\.Any\(r => r\.Close\); \}/);
  assert.match(copierBodies('SetLeader'), /if \(Reduces\.Any\(r => r\.Close\)\) return "a follower is still being closed; try again in a moment";/);
  assert.match(copierBodies('ReconcileOne'), /if \(owed && !Flat\(c\.A, c\.Inst\) && Held\(c\.A, c\.Inst, c\.Dir\) == 0\)[\s\S]*CloseDone\(c\);\s*ChartBridgeOrders\.CopierAlarm\([^\n]*on the other side/);
  assert.match(copierBodies('ScaleOut'), /basis = c\.Intended;\s*if \(basis <= 0\) return;/);
  // 0.4.3, Anthony 2026-10-07: the same share, nearest contract, no minimum cut (a small fixed follower is not taken out early)
  assert.match(copierBodies('ScaleOut'), /target = Math\.Min\(basis, Math\.Max\(0, \(int\)Math\.Round\(basis \* \(double\)nowAbs \/ prevAbs, MidpointRounding\.AwayFromZero\)\)\);/);
  assert.ok(!/Math\.Max\(1,/.test(copierBodies('ScaleOut')), 'no minimum cut of 1');
  // 0.4.3 (Anthony 2026-10-07): a FIXED quantity per follower, once per leader entry (never per leader contract)
  assert.match(copierBodies('CopyIncrement'), /lock \(Lk\) first = le\.Handled\.Add\(f\.Name\);\s*if \(!first\) continue;[\s\S]*int fq = f\.Qty;/);
  assert.match(copierBodies('PlaceOrdersCopies'), /int fq = f\.Qty;/);
  assert.ok(!/f\.Qty \*/.test(ccode), 'no quantity per leader contract left');
  // review 2 finding 1: a late fill on a follower the copier flattened is never protected as a new position; stops sized to what is held
  assert.match(copierBodies('ProtectFill'), /if \(exited != null\) \{ LateFill\(fe, mark, qty, price, fillTs, exited\); return; \}/);
  assert.match(copierBodies('PlaceStop'), /int room = Room\(c, late, out roomWhy\);/);
  // review 3: late judged by the per-contract flatten count (set before Flatten is sent); the stop at once, no wait list
  assert.match(copierBodies('Flatten'), /FlattenSeq\[key\] = seq \+ 1;[\s\S]*c\.A\.Cancel\(/);
  assert.match(copierBodies('ProtectFill'), /exited = fe\.Exited \?\? \(now != seq \?/);
  assert.ok(!/Settles|Unsettled/.test(ccode), 'no wait list for a follower stop');
  assert.match(copierBodies('Flatten'), /fe\.Exited = why;/);
  // /diag names no account
  assert.ok(!/Name|leader\b(?!MsMedian)/.test(copierBodies('DiagJson').replace(/LeaderMs/g, '')), '/diag copier has counts only');
});

// ---- 0.4.0 the bot channel (behaviour: nt8/check/BotHarness.cs under Mono, inside check:orders; test/fake-bot.test.js)
const bsrc = fs.readFileSync(path.join(__dirname, '..', 'nt8', 'ChartBridgeBot.cs'), 'utf8');
const bcode = bsrc.split('\n').map(l => l.replace(/^\s*\/\/.*$/, '').replace(/([;{})])\s*\/\/.*$/, '$1')).join('\n');

test('0.4.0 bot: the new file ships, is compile-checked and harnessed', () => {
  assert.ok(JSON.parse(fs.readFileSync(path.join(__dirname, '..', 'nt8', 'install-files.json'), 'utf8')).addons.includes('nt8/ChartBridgeBot.cs'));
  for (const f of ['check.sh', 'orders.sh']) assert.match(fs.readFileSync(path.join(__dirname, '..', 'nt8', 'check', f), 'utf8'), /ChartBridgeTape\.cs [^\n]*ChartBridgeBot\.cs/);
  assert.match(fs.readFileSync(path.join(__dirname, '..', 'nt8', 'check', 'orders.sh'), 'utf8'), /check\/BotHarness\.cs/);
  assert.match(fs.readFileSync(path.join(__dirname, '..', 'nt8', 'check', 'OrdersHarness.cs'), 'utf8'), /Section\("bot \(B3\)", BotHarness\.Run\);/);
});

test('0.4.0 bot: on by default, the account Anthony chooses (None until then, 0.5.7), 1 contract; orders only through ChartBridgeOrders.PlaceBotEntry', () => {
  // integration: one source of truth, the shared v3 switches (ChartBridgeV3.cs); the one v3 handshake and send (no stub left)
  assert.match(bcode, /public static bool Enabled \{ get \{ return ChartBridgeV3\.Bot; \} \}/);
  assert.match(bcode, /public static void ResetConfig\(\) \{ ConfigRoot = "MNQ";/, 'botRoot MNQ; the switch default (on) is ChartBridgeSwitches.Reset\'s only');
  assert.match(bcode, /if \(key == "bot"\) return true;/);
  assert.ok(!/Stub|SwitchOn/.test(bcode), 'no v3 stub or second switch parser left in the bot');
  assert.match(bodyOf(bcode, 'private static void ToPages(string json)'), /ChartBridgeV3\.SendToV3Traders\(json\);/);
  assert.match(bcode, /public const string DefaultAccount = ChartBridgeBranches\.None;/, '0.5.7 (DECISION 2026-10-14e): None until chosen');
  assert.match(bcode, /public static string BotAccount \{ get \{ lock \(Sync\) return account; \} \}/);
  assert.ok(!/account = /.test(bcode.replace(bodyOf(bcode, 'private static string SetAccount(Dictionary<string, Val> d)'), '').replace(bodyOf(bcode, 'private static void LoadAccount()'), '').replace(bodyOf(bcode, 'private static void Reset()'), '').replace(bodyOf(bcode, 'private static string GoNoneLocked(string by)'), '').replace(/private static string account = DefaultAccount;/, '')),
    'the bot\'s account changes only by botAccount (the page), bot-account.txt at start, the reset to None, or GoNone (the page\'s None or the 17:00 ET reset)');
  // botAccount: every gate, refused while the bot has a position or a working entry, never a copier follower or leader, a temp-file write
  const setAcc = bodyOf(bcode, 'private static string SetAccount(Dictionary<string, Val> d)');
  for (const re of [/string why = AccountProblemFor\(name, true\);/, /why = ChartBridgeCopier\.BotAccountRefusal\(name\);/, /if \(exposed \|\| WorkingEntries\(\)\.Count > 0\) return "the bot has a position or a working entry: choose its account when it is flat";/, /string err = SaveAccount\(name\);/])
    assert.match(setAcc, re, 'SetAccount: ' + re);
  assert.ok(setAcc.indexOf('SaveAccount(name)') > setAcc.indexOf('WorkingEntries()'), 'saved only after every refusal');
  assert.match(bodyOf(bcode, 'private static string SaveAccount(string name)'), /ChartBridgeFiles\.WriteLines\(AccountFile, /);
  const prob = bodyOf(bcode, 'private static string AccountProblemFor(string name, bool gates)');
  for (const re of [/IsNeverTradable\(name \?\? ""\)/, /if \(gates && !ChartBridgeOrders\.AccountTradable\(name\)\)/, /a\.Connection\.Status != ConnectionStatus\.Connected/]) assert.match(prob, re, 'AccountProblemFor: ' + re);
  // release 1 (1.6b, Anthony 2026-11-18 "Personal only, Sim later"): Sim refused for now, then the personal account only
  assert.match(prob, /if \(IsSim\(a\) \|\| ChartBridgeAccounts\.IsSim\(a\)\) return name \+ " is a Sim account: the bot trades the personal account only/);
  assert.match(prob, /string own = PersonalProblem\(name\);/);
  assert.match(bodyOf(bcode, 'private static string PersonalProblem(string name)'), /if \(!ChartBridgeBranches\.PersonalNamed\) return "no personal account is picked[^"]*";\s*if \(!ChartBridgeBranches\.IsPersonal\(name\)\)/);
  // release 1 (1.6b, "Bot tab + hard ceiling"): no fixed size, trades or losses; the size is capped only by the hard ceiling
  assert.ok(!/public const int MaxQty\b|MaxTradesLimit|MaxLossesLimit/.test(bcode), 'no fixed rail left');
  assert.match(bcode, /public const int RailCountMax = 100;/);
  assert.match(bodyOf(bcode, 'public static int EntryCap(string root, out string why)'), /return Math\.Min\(z, ceil\);/);
  // 0.8.0 (Anthony 2026-12-05): the bot's own ceiling (ChartBridgeAgents.BotCeiling: 2 minis, 20 micros, pinned in nt8-agents.test.js); the agents' HardCeiling rose to 4 and 40
  assert.match(bodyOf(bcode, 'public static int EntryCap(string root, out string why)'), /int z, ceil = ChartBridgeAgents\.BotCeiling\(root\);/);
  assert.ok(!/ChartBridgeAgents\.HardCeiling\(/.test(bcode), 'the bot never reads the agents\' hard ceiling (0.8.0)');
  assert.match(bcode, /public const double SilenceMs = 5000/);
  // never places, changes or flattens by itself: the only order calls are a cancel of a bot entry and the two ChartBridgeOrders entry points
  for (const re of [/\.Submit\s*\(/, /\.CreateOrder\s*\(/, /\.Change\s*\(/, /\.Flatten\s*\(/, /OrderAction\./, /\bAtm\w*\./]) assert.ok(!re.test(bcode), 'ChartBridgeBot.cs: ' + re);
  assert.equal((bcode.match(/\.Cancel\(/g) || []).length, 1, 'one cancel call');
  assert.match(bodyOf(bcode, 'private static bool Cancel(Order o)'), /!IsBotEntry\(o\)\) return false;/, 'it cancels only a bot entry, never a stop or target');
  // release 1 (decision 3a, 2026-11-18, "bot only"): the bot's close goes through ChartBridgeOrders' two close entry points (its own
  // orders cancelled, then one market close of its own share); NinjaTrader's Flatten of the whole root (FlattenForBot) is gone
  assert.deepEqual([...new Set(bcode.match(/ChartBridgeOrders\.(PlaceBotEntry|FlattenForBot|BotCloseCancel|BotCloseSend)/g))].sort(), ['ChartBridgeOrders.BotCloseCancel', 'ChartBridgeOrders.BotCloseSend', 'ChartBridgeOrders.PlaceBotEntry']);
  assert.ok(!/FlattenForBot/.test(ocode), 'no Flatten of the bot\'s whole root left');
  for (const [fn, re] of [['BotCloseCancel', /StartsWith\("CB#" \+ tag \+ " ", StringComparison\.Ordinal\) \|\| BotEntryNameRx\.IsMatch/], ['BotCloseSend', /if \(qty > cover\) return /]])
    assert.match(ocode.slice(ocode.indexOf('internal static ' + (fn === 'BotCloseCancel' ? 'int ' : 'string ') + fn + '(')), re, fn + ': only the bot\'s own orders, never more than the position holds');
  const share = bodyOf(bcode, 'private static string CloseShare(string root, out int kind, out int qty)');
  assert.match(share, /qty = Math\.Min\(Math\.Min\(left, Math\.Abs\(q\)\), cover\);/, 'the close: the smallest of what is left to prove, the ledger and the position');
  assert.match(share, /left = proof - used;/, 'R12 of decision 3, finding 1: the proof is a budget, what its legs and its closes filled is used up');
  assert.ok(share.indexOf('if (left <= 0) return') < share.indexOf('ChartBridgeOrders.BotCloseSend('), 'nothing left to prove: never closed again');
  assert.ok(share.indexOf('if (legs.Count > 0)') < share.indexOf('ChartBridgeOrders.BotCloseSend('), 'its legs cancelled before its close');
  assert.match(bodyOf(bcode, 'private static string RailsProblem()'), /return OwnerGuard\(FindAccount\(\), EffectiveRoot\(\)\);/, 'decision 3b: the owner guard');
  assert.match(ocode, /if \(bot\) \{ string guard = ChartBridgeBot\.OwnerGuard\(account, root\); if \(guard != null\) return guard; \}/, 'decision 3b: asked again under the order lock');
  assert.match(bodyOf(bcode, 'private static void OnBotFlatten()'), /if \(m != "auto"\) why = "flatten is for auto mode only";/, 'the bot\'s own flatten: auto only');
  assert.ok(!/ChartBridgeOrders\.BotClose/.test(bodyOf(bcode, 'private static void Lose(ChartBridgeClient c, string why, bool heartbeat)')), 'heartbeat loss never closes');
  assert.ok(!/trading = false|Enabled = true/.test(bcode), 'never turns trading or itself on or off');
  // the order is always built from the bot's account and root, quantity 1; a proposal is placed only on the account it named
  const place = bodyOf(bcode, 'private static string Place(Signal s, string forAccount, out Order placed)');
  assert.match(place, /string root, acct = BotAccount;/);
  assert.match(place, /"\{\\"type\\":\\"order\\",\\"account\\":" \+ CbJson\.Str\(acct\) \+ ",\\"root\\":\\"" \+ root \+/);
  assert.match(place, /if \(why == null && forAccount != null && forAccount != acct\) why = /);
  // the secret: never logged; constant time
  assert.ok(!/Log\([^;]*\+\s*(secret|given|givenSecret)\b/.test(bcode), 'the secret is never logged');
  assert.ok(!/Log\([^;]*\+\s*s\b(?!\.)/.test(bodyOf(bcode, 'private static void LoadSecret()')), 'nor the one just made');
  assert.match(bodyOf(bcode, 'private static bool SecretMatches(string given)'), /diff \|= s\[i\] \^ given\[i\];/);
  assert.match(bodyOf(bcode, 'public static int UpgradeCheck(string origin, string givenSecret, bool isWebSocket)'),
    /if \(!Enabled\) return 404;[\s\S]*if \(origin != null\) return 403;[\s\S]*if \(!SecretMatches\(givenSecret\)\) return 403;[\s\S]*if \(!isWebSocket\) return 400;[\s\S]*return 409;[\s\S]*return 101;/);
});

test('0.4.0 bot: the hooks in ChartBridge.cs and ChartBridgeOrders.cs', () => {
  assert.match(code, /if \(path == "\/bot" \|\| path == "\/bot-library"\) \{ await ChartBridgeBot\.Serve\(ctx, path, token\); return; \}/);
  const handle = code.slice(code.indexOf('private static async Task Handle('));
  assert.ok(handle.indexOf('ChartBridgeAccess.IsLoopback(remote)') < handle.indexOf('ChartBridgeBot.Serve('), 'the address check comes first');
  assert.match(code, /ChartBridgeBot\.ResetConfig\(\);/);
  assert.match(code, /else if \(ChartBridgeBot\.ReadConfig\(key, val\)\) \{ \}/);
  assert.match(code, /ChartBridgeOrders\.StartPlans\(\);[^\n]*\n(?:\s*ChartBridge\w+\.Start\(\);[^\n]*\n)*\s*ChartBridgeBot\.Start\(\);/);
  assert.match(code, /ChartBridgeBot\.Stop\(\);/);
  assert.match(code, /ChartBridgeBot\.OnTick\(json\);/);
  assert.match(code, /try \{ ChartBridgeBot\.OnExec\(account, inst, side, qty, price, orderId, json, ExecKey\(account, id, time, price, qty, orderId\), time\); \} catch/);   // release 1 (decision 3, R12 finding 2): with its key (the replay fence)
  assert.match(code, /ChartBridgeBot\.NoteWatched\(a\);[^\n]*n \+= CatchUp\(a\);/, 'the replay fence before the first catch-up');
  assert.match(code, /try \{ ChartBridgeBot\.OnPosition\(a, e\); \} catch/);
  assert.match(code, /if \(ChartBridgeBot\.Enabled\) b\.Append\(",\\"bot\\":"\)\.Append\(ChartBridgeBot\.DiagJson\(\)\);/);
  assert.ok(!/SendToV3Traders|IsV3Stub/.test(code), 'the main file has no v3 send of its own (ChartBridgeV3.cs has the one)');
  assert.match(ocode, /new Regex\("\^CB#\(\[0-9a-f\]\{8\}\)\(\?: bot\)\? s/);
  assert.match(ocode, /if \(bot\) cap = ChartBridgeBot\.EntryCap\(root, out capWhy\);/, 'release 1 (1.6b): the bot\'s cap is its size and the hard ceiling, never config.txt\'s maxQty');
  assert.match(ocode, /if \(agent != null\) cap = AgentEntryCap\(agent, root, out capWhy\);/, 'the agents\' cap unchanged');
  assert.match(ocode, /int cap = CapFor\(root\), pos = /, 'the ticket\'s cap unchanged');
  assert.match(ocode, /ChartBridgeBot\.AfterAuth\(client\);/);
  assert.match(ocode, /try \{ if \(ChartBridgeBot\.Watching\(o\)\) ChartBridgeBot\.OnOrderUpdate\(account, o, OrderJson\(o, failed/);
  // PlaceBotEntry reads its own message strictly and runs the quote-only check, then the page's path with bot = true
  assert.match(bodyOf(ocode, 'public static string PlaceBotEntry(string text, out Order placed)'), /TopLevel\("order", text, out bracketBody, out why\);\s*if \(why == null\) why = QuoteOnly\(top, null\);\s*return why \?\? PlaceOrder\(top, bracketBody, null, null, true, out placed\);/);   // integration: never a strategy (null strategy body)
  assert.match(fnBody('PlaceOrderLocked'), /if \(bot && \(NewKind\(kind\) \|\| strategyBody != null\)\) return "the bot places market, limit and stop entries with a plain stop and target only";/);
});

// ---- 0.4.0 integration: the order lanes together (behaviour: nt8/check/IntegrationHarness.cs under Mono, inside check:orders)
test('0.4.0 integration: exactly one v3 handshake and one v3 send; no lane keeps a stub', () => {
  const nt8 = path.join(__dirname, '..', 'nt8');
  const files = fs.readdirSync(nt8).filter(f => /^ChartBridge.*\.cs$/.test(f));
  const strip = t => t.split('\n').map(l => l.replace(/^\s*\/\/.*$/, '').replace(/([;{})])\s*\/\/.*$/, '$1')).join('\n');
  const all = files.map(f => [f, strip(fs.readFileSync(path.join(nt8, f), 'utf8'))]);
  for (const [f, c] of all) {
    assert.ok(!/\bStub\w*\s*\(|\w+Stub\b|NoteV3\(|V3ClientStub|MarkV3PageStub/.test(c), f + ': a v3 stub is left');
    if (f !== 'ChartBridgeV3.cs') assert.ok(!/static void SendToV3\w*\(|ConditionalWeakTable/.test(c), f + ': a v3 send or page table of its own');
  }
  // the one "client" dispatch, to the accounts lane, which marks the page through ChartBridgeV3.OnClient and tells the lanes
  const clientLines = code.split('\n').filter(l => /type == "client"/.test(l));
  assert.equal(clientLines.length, 1, 'one client dispatch: ' + clientLines.join(' | '));
  assert.match(code, /else if \(type == "client" \|\| type == "accountTrade" \|\| type == "accountArchive" \|\| type == "accountUnarchive" \|\| type == "accountPersonal"\)\s*ChartBridgeAccounts\.OnMessage\(client, type, text\);/);
  const acode = strip(fs.readFileSync(path.join(nt8, 'ChartBridgeAccounts.cs'), 'utf8'));
  assert.match(bodyOf(acode, 'private static void OnClient(ChartBridgeClient client, string text)'), /if \(!ChartBridgeV3\.OnClient\(client, text\)\) return;[\s\S]*ChartBridgeV3\.TellLanes\(client\);/);
  // every switch is read once, by ChartBridgeSwitches; each lane's Enabled reads it
  const ccode2 = strip(fs.readFileSync(path.join(nt8, 'ChartBridgeCopier.cs'), 'utf8'));
  const bcode2 = strip(fs.readFileSync(path.join(nt8, 'ChartBridgeBot.cs'), 'utf8'));
  const mcode2 = strip(fs.readFileSync(path.join(nt8, 'ChartBridgeMerge.cs'), 'utf8'));
  assert.match(ccode2, /public static bool Enabled \{ get \{ return ChartBridgeV3\.Copier; \} \}/);
  assert.match(bcode2, /public static bool Enabled \{ get \{ return ChartBridgeV3\.Bot; \} \}/);
  assert.match(mcode2, /public static bool MergeOn \{ get \{ return ChartBridgeV3\.Merge; \} \}/);
  // a bot entry is never a copier leader entry, and never on the copier's leader account
  const place = fnBody('PlaceOrderLocked');
  assert.match(place, /string copierWhy = bot \? ChartBridgeCopier\.BotEntryCheck\(account\) : ChartBridgeCopier\.LeaderEntryCheck\(account, stopTicks > 0\);/);
  assert.match(place, /if \(!bot\) ChartBridgeCopier\.LeaderEntryRegister\(order, kind, price\);/);
  assert.match(place, /if \(!bot\) ChartBridgeCopier\.LeaderEntrySent\(order\);/);
  assert.ok(place.indexOf('copierWhy') < place.indexOf('account.Submit('), 'the copier checks come before the order is sent');
  // Merge and Order Strategies: one leg-name rule, one allocation rule, one source of shares; breakeven paused for the swap
  const scode2 = strip(fs.readFileSync(path.join(nt8, 'ChartBridgeStrategies.cs'), 'utf8'));
  assert.ok(!/MergeLegRx|MergeAllocate|MergeSharesHook|ShareRx|managed\.txt"/.test(mcode2), 'Merge keeps no leg parser, allocation or shares reader of its own');
  assert.match(mcode2, /Match m = LegNameRx\.Match\(name\);\s*if \(m\.Success && m\.Groups\[2\]\.Value != "exit"\)/);
  assert.match(mcode2, /int\[\] qty = Allocate\(Math\.Abs\(s\.Pos\), s\.Shares\);/);
  assert.match(mcode2, /private static int\[\] MergeSharesFor\(string tag\) \{ return StrategyShares\(tag\); \}/);
  const start = bodyOf(mcode2, 'private static string MergeStart(');
  assert.ok(start.indexOf('PauseStrategies(account, inst, true);') >= 0 && start.indexOf('PauseStrategies(account, inst, true);') < start.indexOf('MergePlan(s)'), 'paused before the stop prices are read');
  assert.match(bodyOf(mcode2, 'private static void MergeRun('), /StrategiesMerged\(s\.Account, s\.Instrument,/);
  // the copier: each strategy fill increment once, with its stop; a bot order never with a strategy or a new kind
  assert.match(bodyOf(scode2, 'private static bool PlaceStrategyLegs('), /br\.Account\.Submit\(send\.ToArray\(\)\);[\s\S]*CopierLeaderFill\(br, filled, qty, incPrice, copierStop, sp\);/);
  assert.match(fnBody('PlaceOrderLocked'), /if \(bot && \(NewKind\(kind\) \|\| strategyBody != null\)\) return/);
  assert.match(scode2, /public static bool OrderTypesOn \{ get \{ return ChartBridgeV3\.OrderTypes; \} \}/);
  // the copier and Merge never act on one account (lead's default)
  assert.ok(bodyOf(mcode2, 'private static string MergeStart(').indexOf('ChartBridgeCopier.MergeRefusal(account)') < bodyOf(mcode2, 'private static string MergeStart(').indexOf('MergePlan(s)'), 'a follower is refused before anything is planned or sent');
  assert.match(ccode2, /if \(on\.Groups\[1\]\.Value == "true" && ChartBridgeOrders\.MergeRunningOn\(a\)\)/);
  assert.match(fs.readFileSync(path.join(nt8, 'check', 'OrdersHarness.cs'), 'utf8'), /Section\("cross-lane rules \(integration\)", IntegrationHarness\.Run\);/);
  assert.match(fs.readFileSync(path.join(nt8, 'check', 'orders.sh'), 'utf8'), /check\/IntegrationHarness\.cs/);
});

// ---- 0.4.0 lane B1: stop-limit and MIT entries, Order Strategies (behaviour: nt8/check/StrategiesHarness.cs under Mono, inside check:orders)
const ssrc = fs.readFileSync(path.join(__dirname, '..', 'nt8', 'ChartBridgeStrategies.cs'), 'utf8');
const scode = ssrc.split('\n').map(l => l.replace(/^\s*\/\/.*$/, '').replace(/([;{})])\s*\/\/.*$/, '$1')).join('\n');
const sBodies = name => {
  const out = [], re = new RegExp('\\bstatic [\\w<>, ]+ ' + name + '\\(', 'g');
  let m;
  while ((m = re.exec(scode))) {
    const i = scode.indexOf('{', m.index);
    let depth = 0, end = scode.length;
    for (let j = i; j < scode.length; j++) { if (scode[j] === '{') depth++; else if (scode[j] === '}' && --depth === 0) { end = j + 1; break; } }
    out.push(scode.slice(m.index, end));
  }
  assert.ok(out.length > 0, name + ' not found');
  return out.join('\n');
};

test('0.4.0 B1: ChartBridgeStrategies.cs ships, is checked, is C# 5 and the rest of ChartBridgeOrders', () => {
  assert.ok(JSON.parse(fs.readFileSync(path.join(__dirname, '..', 'nt8', 'install-files.json'), 'utf8')).addons.includes('nt8/ChartBridgeStrategies.cs'));
  for (const f of ['check.sh', 'orders.sh']) assert.match(fs.readFileSync(path.join(__dirname, '..', 'nt8', 'check', f), 'utf8'), /ChartBridgeTape\.cs [^\n]*ChartBridgeStrategies\.cs/);
  assert.match(fs.readFileSync(path.join(__dirname, '..', 'nt8', 'check', 'orders.sh'), 'utf8'), /check\/StrategiesHarness\.cs/);
  assert.match(fs.readFileSync(path.join(__dirname, '..', 'nt8', 'check', 'OrdersHarness.cs'), 'utf8'), /Section\("strategies \(B1\)", StrategiesHarness\.Run\);/);
  assert.match(osrc, /public static partial class ChartBridgeOrders/);
  assert.match(ssrc, /public static partial class ChartBridgeOrders/);
  assert.ok(!/(^|[\s(=,+:?])\$"/m.test(scode) && !/\?\.\w/.test(scode) && !/\bnameof\(/.test(scode), 'C# 5');
});

test('0.4.0 B1: switches on by default; the off line gives 0.3.8 (every hook is behind a switch)', () => {
  // integration: one source of truth, the shared v3 switches (ChartBridgeV3.cs); their default (on) is ChartBridgeSwitches.Reset's
  assert.ok(!/ChartBridgeSwitches/.test(sBodies('ResetV3Config')), 'ResetV3Config touches no switch');
  assert.match(scode, /public static bool OrderTypesOn \{ get \{ return ChartBridgeV3\.OrderTypes; \} \}/);
  assert.match(scode, /public static bool StrategiesOn \{ get \{ return ChartBridgeV3\.Strategies; \} \}/);
  assert.match(fnBody('ResetConfig'), /ResetV3Config\(\);/);
  assert.match(sBodies('ReadV3Config'), /return key == "orderTypes" \|\| key == "strategies";/);
  const on = fnBody('OnMessage');
  assert.match(on, /if \(why == null && \(type == "order" \|\| type == "groupPreview" \|\| type == "groupOrder"\) && StrategiesOn\) why = CutStrategy\(ref text, out strategyBody\);[^\n]*/);
  assert.match(fnBody('PlaceOrderLocked'), /!\(OrderTypesOn && NewKind\(kind\)\)\) return "kind must be market, limit or stop";/);
  assert.match(fnBody('PlaceOrderLocked'), /string newKind = OrderTypesOn \? NewKindProblem\(/);
  assert.match(scode, /private static string\[\] WithV3Keys\(string type, string\[\] allowed\)\s*\{\s*if \(type == "order" && OrderTypesOn\)/);
  assert.match(sBodies('MovesNewKind'), /\(OrderTypesOn && IsEntryName\(o\.Name\)\) \|\| \(StrategiesOn && IsStrategyLeg\(o\.Name\)\)/);
  assert.match(fnBody('NoteLast'), /if \(StrategiesOn\) StrategyTrade\(root, price, et\);/);   // next build: the trade's New York time (the bar trail)
  // the v3 message goes to v3 pages only
  // integration: the one v3 handshake and send (lane B2's ChartBridgeV3); no stub left
  assert.match(sBodies('ManagedChanged'), /ChartBridgeV3\.SendToV3Traders\(ManagedJson\(m\)\)/);
  assert.match(sBodies('SendManagedTo'), /if \(!client\.Trader \|\| !ChartBridgeV3\.IsV3\(client\)\) return;/);
  assert.ok(!/MarkV3PageStub|V3PagesStub|IsV3Page\(|SendToV3Pages\(/.test(scode), 'no v3 stub left');
  assert.ok(!/SendToTraders\(ManagedJson/.test(scode), 'managed never goes to a v2 page');
});

test('0.4.0 B1: order calls only where the gates and the upkeep are; legs GTC; never loosens', () => {
  let rest = scode;
  for (const f of ['PlaceStrategyLegs', 'SendMoves', 'MoveNewKind']) rest = rest.replace(sBodies(f), '');
  for (const re of [/\.Submit\s*\(/, /\.CreateOrder\s*\(/, /\.Change\s*\(/, /\.Cancel\s*\(/, /\.Flatten\s*\(/])
    assert.ok(!re.test(rest), 'order call outside PlaceStrategyLegs, SendMoves, MoveNewKind: ' + re);
  assert.ok(!/\.CreateOrder\s*\(|\.Submit\s*\(|\.Cancel\s*\(|\.Flatten\s*\(/.test(sBodies('SendMoves') + sBodies('MoveNewKind')), 'moves only change');
  assert.ok(!/CancelAllOrders|StartAtmStrategy|\bAtm\w*\./.test(scode), 'no ATM or cancel-all calls');
  const legs = sBodies('PlaceStrategyLegs');
  assert.equal((legs.match(/TimeInForce\.Gtc/g) || []).length, 2);
  assert.match(legs, /\(br\.EntryIsBuy \? sp >= last : sp <= last\)/, 'the stop-already-traded market exit');
  assert.match(legs, /"CB#" \+ br\.Tag \+ " stop" \+ mark/);
  assert.match(legs, /"cb-" \+ br\.Tag \+ "-f" \+ filled/);
  assert.match(fnBody('PlaceLegs'), /if \(PlaceStrategyLegs\(br, filled, qty, incPrice, where\)\) return;/);
  const due = sBodies('MoveDue');
  assert.match(due, /now - p\.LastMoveMs < MoveGapMs/);
  assert.match(due, /if \(m\.Buy \? !\(level < last - 1e-9\) : !\(level > last \+ 1e-9\)\) return false;/, 'never at or through the last trade');
  assert.match(due, /return Tighter\(m\.Buy, level, stopNow\);/, 'never loosens');
  assert.match(scode, /public const double MoveGapMs = 500/);
  // NinjaTrader's threads (the market data, the order events) never touch a file and never send an order on the data thread
  for (const f of ['StrategyTrade', 'MoveDue', 'PlaceStrategyLegs', 'StrategyOrderUpdate', 'RecoverStrategy', 'RecoverManaged', 'ManagedJson'])
    assert.ok(!/File\.|WriteManaged\(|LoadManaged\(/.test(sBodies(f)), f + ' does file I/O');
  assert.match(sBodies('StrategyTrade'), /else ThreadPool\.QueueUserWorkItem\(delegate \{ SendMoves\(due\); \}\);/);
  assert.ok(!/\.Change\s*\(/.test(sBodies('StrategyTrade')), 'no order call on the market data thread');
  // a plan on a strategy entry is refused; Flatten stops the moves first
  assert.match(fnBody('PlanOrder'), /if \(IsStrategyName\(o\.Name\)\) return "a plan on an Order Strategy entry is refused/);
  assert.ok(fnBody('Flatten').indexOf('StopManaging(account, inst);') < fnBody('Flatten').indexOf('account.Flatten('));
  // managed.txt: whole, through a temp file; never rewritten when it could not be read
  const w = sBodies('WriteManagedOnce');
  assert.match(w, /ChartBridgeFiles\.WriteLines\(ManagedFile, lines\.ToArray\(\)\);/);
  const files = bodyOf(fs.readFileSync(path.join(__dirname, '..', 'nt8', 'ChartBridge.cs'), 'utf8'), 'public static void WriteWhole(string path, string text)');
  assert.match(files, /FileOptions\.WriteThrough[\s\S]*fs\.Flush\(true\);[\s\S]*File\.Replace\(tmp, path, BackupOf\(path\), true\)/, '0.6.3 (audit C3): flushed to the disk before the replace, the old copy kept');
  assert.match(w, /if \(managedReadFailed\)/);
});

test('ChartBridge 0.5.1: connected accounts only; the accounts line no longer filters; accounts.txt keeps 0.5.0\'s format', () => {
  const asrc = fs.readFileSync(path.join(__dirname, '..', 'nt8', 'ChartBridgeAccounts.cs'), 'utf8');
  assert.match(code, /public const string Version = "0\.(5\.[1-8]|6\.([0-9]|1[0-9]|2[0-8])|7\.[0-2]|8\.[0-3]|9\.[0-4])";/);   // 0.8.3: the calendar roll (these lines unchanged); 0.8.1: the liquidity roll (these lines unchanged); 0.7.1: the engine's bars for the four roots; 0.6.28: the copy gate on WORK; 0.6.25: the combined release
  // the 10 s watch (fills to The Desk) takes only accounts seen Connected this NinjaTrader session
  assert.match(bodyOf(code, 'private static void WatchAccounts()'), /fresh = fresh\.Where\(ChartBridgeAccounts\.SeenConnected\)\.ToList\(\);/);
  // AccountAllowed is never Backtest or Playback and reads no list
  const allowed = bodyOf(code, 'public static bool AccountAllowed(string name)');
  assert.ok(!/OldAccounts|AccountAllow\b/.test(allowed), 'AccountAllowed reads no accounts list');
  assert.ok(!/\bAccountAllow\b/.test(code), 'the old watch list field is gone');
  // accounts.txt is written with exactly three fields per line (0.5.0's reader refuses any other line)
  assert.match(asrc, /b\.Append\(r\.State\)\.Append\('\\t'\)\.Append\(r\.ChangedMs\.ToString\(CultureInfo\.InvariantCulture\)\)\.Append\('\\t'\)\.Append\(r\.Name\)\.Append\('\\n'\);/);
  assert.match(asrc, /p\.Length != 3 \|\| \(p\[0\] != "trade" && p\[0\] != "off" && p\[0\] != "archived"\)/);
  // Show: accountUnarchive takes exactly type, cid and account
  assert.match(asrc, /type == "accountUnarchive" \? new\[\] \{ "type", "cid", "account" \}/);
  // still no order call in the accounts file
  for (const re of [/\.Submit\s*\(/, /\.Change\s*\(/, /\.Cancel\s*\(/, /\.Flatten\s*\(/]) assert.ok(!re.test(asrc.replace(/^\s*\/\/.*$/gm, '')), 'ChartBridgeAccounts.cs never ' + re);
});

test('ChartBridge 0.5.5: the accounts line\'s one-time conversion and notConnectedYet are gone; any unknown config.txt key is said', () => {
  const asrc = fs.readFileSync(path.join(__dirname, '..', 'nt8', 'ChartBridgeAccounts.cs'), 'utf8');
  for (const gone of ['OldAccounts', 'OnOldAccounts', 'OldAccountsNote', 'LogConverted', 'ConvertWindowMs', 'ConvertUnsure', 'offMarkPending', 'convertedMs', 'notConnectedYet'])
    assert.ok(!code.includes(gone) && !asrc.includes(gone), gone + ' is gone');
  assert.ok(!/\bConvert\(/.test(asrc), 'no Convert step in the 1 s check');
  const load = bodyOf(code, 'public static void Load()');
  // a key every reader turned down (and that is not a v3 switch) gets one Output line
  assert.match(load, /else if \(ChartBridgeOrders\.ReadConfig\(key, val\)\) \{ \}[^\n]*\n\s*else if \(Array\.IndexOf\(ChartBridgeSwitches\.Names, key\) >= 0\) \{ \}[^\n]*\n\s*else if \(key\.StartsWith\("maxQty\."\)\)[^\n]*\n\s*else ChartBridgeServer\.Log\(/);
  // a key ChartBridge reads itself is taken even when its value cannot be read (it is not "not a setting")
  for (const k of ['port', 'days', 'tickHours', 'rangeHours']) assert.match(load, new RegExp('key == "' + k + '"\\) \\{ if \\(int\\.TryParse\\(val, out n\\)\\)'));
});

test('ChartBridge 0.5.6: the time check (build list #77) only measures, on its own thread, and tells hello, the pages and /diag', () => {
  assert.match(code, /public const string Version = "0\.(5\.[6-8]|6\.([0-9]|1[0-9]|2[0-8])|7\.[0-2]|8\.[0-3]|9\.[0-4])";/);   // 0.8.3: the calendar roll (these lines unchanged); 0.8.1: the liquidity roll (these lines unchanged); 0.7.1: the engine's bars for the four roots; 0.6.28: the copy gate on WORK; 0.6.25: the combined release
  const clk = code.slice(code.indexOf('public static class ChartBridgeClock'));
  assert.ok(code.indexOf('public static class ChartBridgeClock') > code.indexOf('public static class ChartBridgeServer') && clk.length > 1000, 'ChartBridgeClock is the last class of ChartBridge.cs');
  // never sets the clock or a setting: no Win32 time call, no w32tm, no process, no registry, in any add-on file
  for (const f of fs.readdirSync(path.join(__dirname, '..', 'nt8')).filter(n => n.endsWith('.cs'))) {
    const s = fs.readFileSync(path.join(__dirname, '..', 'nt8', f), 'utf8');
    for (const re of [/SetSystemTime/, /SetLocalTime/, /SetSystemTimeAdjustment/, /w32tm/i, /Microsoft\.Win32\.Registry/, /\bProcess\.Start\b/])
      assert.ok(!re.test(s), f + ' never ' + re);
  }
  assert.ok(!/DllImport/.test(clk), 'no native call in the time check');
  // its own background thread, never the pool or NinjaTrader's: no Task.Run, ThreadPool or Timer in the class
  assert.match(bodyOf(clk, 'public static void Start()'), /new Thread\(Loop\) \{ IsBackground = true, Name = "ChartBridge time check", Priority = ThreadPriority\.BelowNormal \}/);
  assert.ok(!/Task\.Run|ThreadPool|System\.Threading\.Timer|Task\.Factory/.test(clk), 'no pool thread');
  // 5 minutes, 2 s timeouts, 500 ms warning, time.windows.com by default; the name lookup has its own timeout
  assert.match(clk, /public const int EveryMs = 300000;/);
  assert.match(clk, /public const int TimeoutMs = 2000;/);
  assert.match(clk, /public const double WarnMs = 500;/);
  assert.match(clk, /public const string DefaultServer = "time\.windows\.com";/);
  const ask = bodyOf(clk, 'public static bool Ask(');
  assert.match(ask, /IPAddress\[\] list = Dns\.GetHostAddresses\(server\);/, 'the lookup on its own thread, not a pool thread');
  assert.ok(!/BeginGetHostAddresses/.test(clk));
  // nothing leaves the loop as an exception (it would end NinjaTrader), and a fault still waits the full interval
  const loop = bodyOf(clk, 'private static void Loop(');
  assert.match(loop, /try \{ w\.WaitOne\(wait\); \} catch \(Exception\) \{ Thread\.Sleep\(wait\); \}\s*if \(Volatile\.Read\(ref gen\) != g\) return;\s*wait = EveryMs;\s*try\s*\{/);
  assert.match(loop, /catch \(Exception ex\)\s*\{\s*Interlocked\.Increment\(ref faults\);/);
  assert.match(ask, /s\.ReceiveTimeout = TimeoutMs; s\.SendTimeout = TimeoutMs;/);
  assert.match(ask, /double t0 = ChartBridgeTime\.NowUtcMs\(\);[\s\S]*double t3 = ChartBridgeTime\.NowUtcMs\(\);/, 'the clock rx is stamped with');
  // the SNTP four-timestamp formula, server minus PC
  const off = bodyOf(clk, 'public static bool Offset(');
  assert.match(off, /double r = \(t3 - t0\) - \(t2 - t1\);/);
  assert.match(off, /offset = \(\(t1 - t0\) \+ \(t2 - t3\)\) \/ 2;/);
  // config.txt timeServer, read in the chain before the unknown-key line
  const load = bodyOf(code, 'public static void Load()');
  assert.match(load, /ChartBridgeClock\.ResetConfig\(\);/);
  assert.match(load, /else if \(ChartBridgeAgents\.ReadConfig\(key, val\)\) \{ \}[^\n]*\n\s*else if \(ChartBridgeClock\.ReadConfig\(key, val\)\) \{ \}/);
  // started and stopped with ChartBridge; hello, the pages after hello, /diag; the PC clock's steps followed
  assert.match(bodyOf(code, 'public static bool Start()'), /ChartBridgeCopier\.Start\(\);\s*try \{ ChartBridgeBranches\.Poll\(\); \} catch \(Exception ex\) \{ Log\(\"daily reset error: \" \+ ex\.Message\); \}\s*ChartBridgeClock\.Start\(\);\s*return true;/);
  assert.match(bodyOf(code, 'public static void Stop()'), /ChartBridgeClock\.Stop\(\);/);
  assert.match(bodyOf(code, 'private static string HelloJsonFor('), /b\.Append\(",\\"pcClock\\":"\)\.Append\(ChartBridgeClock\.Json\(\)\);/);
  assert.match(bodyOf(code, 'private static async Task RunClient('), /int clockSeen = ChartBridgeClock\.Changes;\s*client\.Send\(HelloJsonFor\(seen\)\);[\s\S]*if \(ChartBridgeClock\.Changes != clockSeen\) client\.Send\(ChartBridgeClock\.MessageJson\(\)\);/);
  assert.match(bodyOf(code, 'private static string DiagJson()'), /\\"clockOffsetMs\\"[^\n]*\n\s*b\.Append\(",\\"pcClock\\":"\)\.Append\(ChartBridgeClock\.DiagJson\(\)\);/);
  assert.match(bodyOf(code, 'public static double NowUtcMs()'), /if \(stepped != 0\) ChartBridgeClock\.PcClockChanged\(stepped\);/);
  // the harness runs it (npm run check:orders); C# 5
  assert.match(fs.readFileSync(path.join(__dirname, '..', 'nt8', 'check', 'orders.sh'), 'utf8'), /check\/AgentHarness\.cs check\/ClockHarness\.cs( check\/\w+\.cs)* &&/);
  assert.match(fs.readFileSync(path.join(__dirname, '..', 'nt8', 'check', 'OrdersHarness.cs'), 'utf8'), /Section\("time check \(0\.5\.6\)", ClockHarness\.Run\);/);
  assert.ok(!/(^|[\s(=,+:?])\$"/m.test(clk) && !/\?\.\w/.test(clk) && !/\bnameof\(/.test(clk), 'C# 5');
  // documented
  const proto = fs.readFileSync(path.join(__dirname, '..', 'nt8', 'PROTOCOL.md'), 'utf8');
  assert.match(proto, /\| `pcClock` \|/);
  assert.match(proto, /### This PC's clock against a time server \(0\.5\.6\)/);
});

test('ChartBridge 0.5.8: ChartBridgeGroups.cs ships, never places an order, and every entry path asks its one-direction check', () => {
  const read = f => fs.readFileSync(path.join(__dirname, '..', 'nt8', f), 'utf8');
  const strip = s => s.split('\n').map(l => l.replace(/^\s*\/\/.*$/, '').replace(/([;{})])\s*\/\/.*$/, '$1')).join('\n');
  const g = strip(read('ChartBridgeGroups.cs'));
  const files = JSON.parse(read('install-files.json'));
  assert.ok(files.addons.includes('nt8/ChartBridgeGroups.cs'), 'install-files.json addons');
  assert.ok(/ChartBridgeGroups\.cs (ChartBridgeStops\.cs )?check\/Nt8Stubs\.cs/.test(read('check/check.sh')) && /ChartBridgeGroups\.cs (ChartBridgeStops\.cs )?check\/Nt8Stubs\.cs/.test(read('check/orders.sh')) && /check\/GroupsHarness\.cs/.test(read('check/orders.sh')), 'compile-checked and harnessed');
  for (const re of [/\.Submit\s*\(/, /\.CreateOrder\s*\(/, /\.Change\s*\(/, /\.Cancel\s*\(/, /\.Flatten\s*\(/, /CancelAllOrders/, /\bAtm\w*\./, /\bOrderAction\./])
    assert.ok(!re.test(g), 'ChartBridgeGroups.cs must never place, change or cancel an order: ' + re);
  assert.ok(!/\$@?"[^"\n]*\{/.test(g) && !/\?\.[A-Za-z]/.test(g), 'C# 5 only: no string interpolation or ?.');
  // PlaceOrderLocked: the check runs under PlaceLock, after every gate, before the order is made (pageReduces exits skip it)
  const o = strip(read('ChartBridgeOrders.cs'));
  const place = o.slice(o.indexOf('private static string PlaceOrderLocked('), o.indexOf('private static string PriceText('));
  const ig = place.indexOf('ChartBridgeGroups.EntryCheck(');
  assert.ok(ig > 0 && ig < place.indexOf('account.CreateOrder(') && ig < place.indexOf('account.Submit(') && ig > place.indexOf('bool wantsLegs ='), 'the group check comes before the order exists');
  assert.match(place, /string groupWhy = ChartBridgeGroups\.EntryCheck\(agent != null \? "agent:" \+ agent : bot \? "bot" : "page", account, root, isBuy, qty, wantsLegs, strat != null\);\s*if \(groupWhy != null\) return groupWhy;/);
  assert.match(o, /lock \(PlaceLock\) why = PlaceOrderLocked\(/);
  // the copier's Eligible (under the same lock) and the agent's plan check 10b
  const c = strip(read('ChartBridgeCopier.cs'));
  const elig = c.slice(c.indexOf('private static Account Eligible('), c.indexOf('private static void Skip('));
  assert.match(elig, /string grp = ChartBridgeGroups\.EntryCheck\("copier", a, fRoot, le\.Buy, fq, true, false\);[^\n]*\n\s*if \(grp != null\) \{ label = "group"; why = grp; return null; \}\s*double\? risk = [^\n]*\n\s*string hold = ChartBridgeOrders\.MachineHold\("the copier", "skipped", a, fRoot, fq, 0, risk\);\s*if \(hold != null\) \{ label = "limit"; why = hold; return null; \}\s*return a;/);   // 0.6.6: the firm's limits last
  const a = strip(read('ChartBridgeAgents.cs'));
  // plan step 3.5 (the R12 review, nit 3): check 10b asks the same rules through AdvisoryEntryCheck (no Output line there)
  assert.ok(a.indexOf('ChartBridgeGroups.AdvisoryEntryCheck("agent:" + Id') > a.indexOf('// 10. the owner lock') || /string groupWhy = ChartBridgeGroups\.AdvisoryEntryCheck\("agent:" \+ Id, a, root, p\.Side == "buy", p\.Qty, true, false\);/.test(a), 'check 10b');
  // accountState after the snapshot, from the 1 s pass and on every change; the end-of-day highs in the 17:00 ET break
  assert.match(a, /Snapshot\(served\);\s*lock \(Sync\) snapshotSent = true;[^\n]*\n\s*SendAccountState\(true\);/);
  assert.match(a, /SendState\(false\);[^\n]*\n\s*SendAccountState\(false\);/);
  const acc = strip(read('ChartBridgeAccounts.cs'));
  assert.match(acc, /bool inBreak = et\.Hour == 17;\s*if \(inBreak\) \{ try \{ ChartBridgeGroups\.EodMark\(\); \}/);
  assert.match(acc, /ChartBridgeGroups\.AppendAccountFields\(b, name, a\);/);
  assert.match(acc, /ChartBridgeGroups\.StartNow\(\);[^\n]*\n\s*if \(!On\) return;/, 'groups.txt is read whether or not accountChecks is on');
  // the page messages, through ChartBridge.cs's dispatch; strict keys
  assert.match(code, /else if \(ChartBridgeGroups\.Handles\(type\)\) ChartBridgeGroups\.OnMessage\(client, type, text\);/);
  assert.match(g, /\{ "groupSave", new\[\] \{ "type", "cid", "group", "name", "noHedge", "dailyLoss", "drawdown", "drawdownType", "target", "size", "lockAt", "consistency", "accountType", "hero", "riskPct" \} \}/);   // 0.6.5: riskPct
  // Q-EXIT (b): the one order call for the groups is in ChartBridgeOrders.cs (GroupCancelLeftover), a cancel only
  const oo = strip(read('ChartBridgeOrders.cs')), gc = oo.slice(oo.indexOf('internal static string GroupCancelLeftover('), oo.indexOf('private static string ChangeOrder('));
  assert.ok(gc.length > 0 && gc.length < 600 && /a\.Cancel\(new\[\] \{ o \}\)/.test(gc) && !/Submit|CreateOrder|\.Change\(|Flatten/.test(gc), 'GroupCancelLeftover only cancels');
  assert.match(g, /\{ "accountGroup", new\[\] \{ "type", "cid", "account", "group", "highClose", "size", "dailyLoss", "drawdown", "drawdownType", "lockAt", "target", "consistency", "maxMinis", "maxMicros", "typeId" \} \}/);   // 0.6.5: the member's own rules
  assert.match(g, /\{ "memberRules", new\[\] \{ "type", "cid", "account", "size", "dailyLoss", "drawdown", "drawdownType", "lockAt", "target", "consistency", "maxMinis", "maxMicros", "typeId" \} \}/);   // 0.6.5
  // accounts.txt keeps its 0.5.0 format: groups live in their own file
  assert.ok(!/groups/.test(acc.slice(acc.indexOf('private static void Save()'), acc.indexOf('private static void SaveDetails()'))), 'accounts.txt is not touched');
});


test('ChartBridge 0.6.6: the firm\'s limits (Anthony 2026-10-20): his entries the max only, the machines a known breach only, one shared check, never a flatten', () => {
  const read = f => fs.readFileSync(path.join(__dirname, '..', 'nt8', f), 'utf8');
  const strip = s => s.split('\n').map(l => l.replace(/^\s*\/\/.*$/, '').replace(/([;{})])\s*\/\/.*$/, '$1')).join('\n');
  const o = strip(read('ChartBridgeOrders.cs')), g = strip(read('ChartBridgeGroups.cs')), c = strip(read('ChartBridgeCopier.cs'));
  const place = o.slice(o.indexOf('private static string PlaceOrderLocked('), o.indexOf('private static string PriceText('));
  // one place in the order path for the page, the bot and every agent; only the part that opens or adds
  assert.match(place, /int closing = isBuy \? Math\.Max\(Math\.Max\(-posNow, -posEff\), 0\) : Math\.Max\(Math\.Max\(posNow, posEff\), 0\);\s*int opening = Math\.Max\(0, qty - closing\);\s*if \(opening > 0\)\s*\{\s*string limitWhy = bot \|\| agent != null\s*\? MachineHold\(bot \? "the bot" : "agent " \+ agent, "held", account, root, opening, closing, [^;]+\)\s*: FirmMaxWhy\(account, root, opening, closing\);\s*if \(limitWhy != null\) return limitWhy;\s*\}/, 'the review: closing by the larger reading, so an order that reduces by either is never checked');
  assert.ok(place.indexOf('int closing =') < place.indexOf('account.CreateOrder(') && place.indexOf('int closing =') > place.indexOf('bool reduces ='), 'before the order exists, after the reduce rule');
  // the page's check reads the max only (no room, no daily loss); the machines' adds the rooms and the daily loss reached
  const fmw = g.slice(g.indexOf('internal static string FirmMaxWhy('), g.indexOf('internal static string MachineHold('));
  assert.doesNotMatch(fmw, /RoomFloor|RoomDaily|DailyReached/);
  const mhw = g.slice(g.indexOf('internal static string MachineHoldWhy('), g.indexOf('// Review 1b: one group entry at a time'));
  assert.match(mhw, /FirmMaxWhy\(a, root, opening, closing\)/); assert.match(mhw, /DailyReached\(n\)/);
  assert.match(mhw, /if \(!entryRisk\.HasValue \|\| !n\.Balance\.HasValue \|\| n\.Balance\.Value <= 0\) return null;/, 'a risk or a balance not known lets it go');
  assert.match(mhw, /double openKnown = open\.HasValue \? open\.Value : 0;/, 'the review: the open risk not known, its own stop risk alone still holds it past a known room');
  // the copier's one copy, through the same check
  assert.match(c, /ChartBridgeOrders\.MachineHold\("the copier", "skipped", a, fRoot, fq, 0, risk\)/);
  // the alerts, and nothing that flattens
  assert.match(g, /SendToTraders\("\{\\"type\\":\\"riskAlert\\",\\"kind\\":" \+ CbJson\.Str\(kind\)/);
  assert.match(g, /try \{ DailyReached\(Read\(a\.Name, a, false\)\); \}/, 'the 1 s pass marks the daily loss reached');
  for (const re of [/\.Flatten\s*\(/, /FlattenFor/]) assert.ok(!re.test(g), 'nothing in the limits flattens: ' + re);
  for (const f of ['ChartBridgeGroups.cs', 'ChartBridgeOrders.cs', 'ChartBridgeCopier.cs', 'PROTOCOL.md', 'check/GroupsHarness.cs', 'check/CopierHarness.cs']) assert.doesNotMatch(read(f), /[\u2013\u2014]/, f + ': no em or en dashes');
});
test('ChartBridge 0.5.8: accountState carries the PROTOCOL table\'s fields, in its order', () => {
  const g = fs.readFileSync(path.join(__dirname, '..', 'nt8', 'ChartBridgeGroups.cs'), 'utf8');
  const proto = fs.readFileSync(path.join(__dirname, '..', 'nt8', 'PROTOCOL.md'), 'utf8');
  const body = g.slice(g.indexOf('public static string AccountStateJson('), g.indexOf('// ---------------------------------------------------------- messages from the page'));
  const keys = [...body.matchAll(/\\"([a-zA-Z]+)\\":/g)].map(m => m[1]);
  for (const k of ['type', 'account', 'sim', 'kind', 'group', 'groupId', 'groupSide', 'noHedge', 'rules', 'session', 'at']) assert.ok(keys.includes(k), 'accountState has ' + k);
  assert.match(g, /NumberKeys = \{ "balance", "pnlToday", "realizedToday", "unrealized", "floor", "roomFloor", "roomDaily", "targetLeft" \}/);
  const sec = proto.slice(proto.indexOf('### Prop groups and account state (0.5.8)'), proto.indexOf('### Tape timing and new `/diag` counters'));
  for (const k of ['account', 'sim', 'kind', 'group', 'groupId', 'groupSide', 'noHedge', 'rules', 'src', 'why', 'session', 'at', 'roomFloor', 'roomDaily', 'targetLeft'])
    assert.ok(sec.includes('`' + k + '`'), 'PROTOCOL names ' + k);
  for (const t of ['groupSave', 'groupDelete', 'accountGroup', 'accountLimits', 'highClose', 'groups.txt', 'account-marks.txt']) assert.ok(sec.includes(t), 'PROTOCOL: ' + t);
});

test('ChartBridge 0.6.6 (Anthony 2026-10-21): the stop record ships, is compile-checked and harnessed, and never touches an order', () => {
  const read = f => fs.readFileSync(path.join(__dirname, '..', 'nt8', f), 'utf8');
  assert.ok(JSON.parse(read('install-files.json')).addons.includes('nt8/ChartBridgeStops.cs'));
  assert.match(read('check/check.sh'), /ChartBridgeStops\.cs check\/Nt8Stubs\.cs/);
  assert.match(read('check/orders.sh'), /ChartBridgeStops\.cs check\/Nt8Stubs\.cs/);
  assert.match(read('check/orders.sh'), /check\/StopsHarness\.cs/);
  const src = read('ChartBridgeStops.cs');
  assert.doesNotMatch(src, /\.(Submit|Change|Cancel|Flatten|CreateOrder)\(/);
  assert.match(src, /"\/api\/stop-events"/);
  /* the review of b4bc612: nothing written or sent on NinjaTrader's event thread; the queue capped; a 404 stops it */
  const observe = src.slice(src.indexOf('public static void Observe('), src.indexOf('public static string EventJson('));
  assert.doesNotMatch(observe, /Save\(|Flush\(|File\./);
  assert.match(src, /public static int Cap = 20000;/);
  assert.match(src, /if \(code == 404\)/);
  const cb = read('ChartBridge.cs');
  assert.match(cb, /try \{ ChartBridgeOrders\.OnOrderUpdate\(a, e\); \} catch[^\n]*\n\s*try \{ ChartBridgeStops\.Observe\(a, e\); \} catch/, 'after the order path, never in its way');
  assert.match(cb, /else if \(ChartBridgeStops\.ReadConfig\(key, val\)\) \{ \}/);
});

// ---- 0.6.25: the delta table (behaviour: nt8/check/DeltaHarness.cs under Mono; the page: test/delta.test.js, test/delta-held-smoke.mjs)
test('0.6.25: the delta table is fed by every live trade under the book\'s lock with its tagged side, asks NinjaTrader for nothing, and goes only to a page that asks', () => {
  const md = bodyOf(code, 'private static void OnMarketData(');
  assert.match(md, /lock \(book\.Sync\)\s*\{[\s\S]*book\.OnTrade\([^;]*ChartBridgeSides\.QCode\(cat\), side, method\);/, 'OnTrade takes the side under the book\'s lock');
  assert.match(code, /if \(Delta != null && Delta\.Start == Table\.Start && !\(Delta\.Restored && [^\n]*\)\) Delta\.Add\(et, side, volume\);/);   // review round 2, item 5: a replayed trade of a read-back table is not counted twice
  const table = code.slice(code.indexOf('public class DeltaTable'), code.indexOf('public class LiveQuoteSide'));
  assert.ok(table.length > 1000 && !/BarsRequest|MarketDataType|File\./.test(table), 'the table and its message make no request and touch no file');
  for (const f of ['public static void SaveDeltas(', 'private static void ReadDelta(', 'public static void PushDelta('])
    assert.ok(!/BarsRequest|Account|Order/.test(bodyOf(code, f)), f + ': no NinjaTrader request, no order or account');
  assert.match(code, /DeltaRx = new Regex\("\\"deltaTable\\"\\\\s\*:\\\\s\*\(true\|1\)/);
  assert.match(bodyOf(code, 'private static string HelloJsonFor('), /\\"deltaTable\\"\]/);
  assert.match(code, /Delta = delta && !agent/, 'never to an agent: an agent\'s load is as before');
  assert.match(code, /Task\.Run\(\(\) => SaveDeltas\(\)\)/, 'written off the market data thread, on the 10 s timer');
});

test('review round 2, item 3: Stop writes every delta table to its last second after the feeds are unhooked and before the books go', () => {
  const stop = bodyOf(code, 'public static void Stop()');
  const unhook = stop.indexOf('md.Update -= OnMarketData'), save = stop.indexOf('SaveDeltas(true)'), clear = stop.indexOf('lock (Books) Books.Clear();');
  assert.ok(unhook > 0 && save > unhook && clear > save, 'unhook, then SaveDeltas(true), then Books.Clear()');
  assert.match(bodyOf(code, 'public static void SaveDeltas(bool final)'), /upTo = done \|\| final \|\| closedNow \|\| over \? d\.Hi : d\.Hi - 1;/);
});

test('R12 follow-up 1: a start clears the cut backs an earlier run in this process noted', () => {
  assert.match(bodyOf(code, 'public static bool Start()'), /lock \(DeltaCutBack\) DeltaCutBack\.Clear\(\);/);
  assert.match(bodyOf(code, 'private static void ReadDelta(RootBook book)'), /lock \(DeltaCutBack\) DeltaCutBack\.Remove\(f\);/);
});
