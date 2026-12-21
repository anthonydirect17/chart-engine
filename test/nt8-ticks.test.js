'use strict';
// Guards on ChartBridgeTicks.cs (the NQ tick file to The Desk, the Sunday 11-01 build) and its hooks in ChartBridge.cs and
// ChartBridgeBars.cs. NinjaTrader cannot run here, so these check the code itself; the behaviour (the queue's bound, the raw
// lines, the chunks, the check, the final pull through the gate) runs under Mono in nt8/check/BarsHarness.cs (npm run check:orders).
const test = require('node:test');
const assert = require('node:assert/strict');
const fs = require('node:fs');
const path = require('node:path');

const read = (...p) => fs.readFileSync(path.join(__dirname, '..', ...p), 'utf8');
const strip = src => src.split('\n').map(l => l.replace(/^\s*\/\/.*$/, '').replace(/([;{})])\s*\/\/.*$/, '$1')).join('\n');
const between = (s, a, b) => { const i = s.indexOf(a); assert.ok(i >= 0, 'not found: ' + a); const j = b ? s.indexOf(b, i + a.length) : s.length; return s.slice(i, j < 0 ? s.length : j); };
const ticks = strip(read('nt8', 'ChartBridgeTicks.cs'));
const main = strip(read('nt8', 'ChartBridge.cs'));
const bars = strip(read('nt8', 'ChartBridgeBars.cs'));

test('tick file: C# 5 only', () => {
  assert.ok(!/(^|[\s(=,+:?])\$"/m.test(ticks), 'string interpolation');
  assert.ok(!/\?\.\w/.test(ticks), 'null-conditional ?.');
  assert.ok(!/\bnameof\(/.test(ticks), 'nameof');
  assert.ok(!/\{ get; \} =/.test(ticks), 'auto-property initializers');
  assert.ok(!/\bout var\b/.test(ticks), 'out var');
});

test('tick file: never an order, never the order lane, never an account in a message', () => {
  const forbidden = [/\.Submit\s*\(/, /\.CreateOrder\s*\(/, /\.Change\s*\(/, /\.Flatten\s*\(/, /\.Cancel\s*\(/, /CancelAllOrders/, /\bAtm\w*\./,
    /\bOrderAction\./, /ChartBridgeOrders\./, /\.Send\(|SendData\(|SendAll\(|SendToTraders\(|OrderLane/, /Account\./, /\.Name\b/];
  for (const re of forbidden) assert.ok(!re.test(ticks), 'found in ChartBridgeTicks.cs: ' + re);
});

test('tick file: the hot path is one counter and one enqueue, a full queue drops and counts', () => {
  const hot = between(ticks, 'public static void OnTrade(', 'public static void NoteFeedDrop(');
  assert.match(hot, /if \(!capturing \|\| root == null \|\| Array\.IndexOf\(roots, root\) < 0\) return;/, 'the roots of tickFileRoots only (NQ by default), nothing while off');
  assert.match(hot, /if \(Interlocked\.Increment\(ref queued\) > QueueMax\)\s*\{\s*Interlocked\.Decrement\(ref queued\);\s*Interlocked\.Increment\(ref droppedQueue\);/);
  assert.match(hot, /Queue\.Enqueue\(/);
  for (const re of [/\block\s*\(/, /File\./, /FileStream/, /Wait\(/, /Sleep\(/, /Log\(/, /UtcNow/, /NowUtcMs/]) assert.ok(!re.test(hot), 'the hot path must not ' + re);
});

test('tick file: hooked in OnMarketData after the pages and the tape, in its own try; started, stopped, in /diag', () => {
  const md = between(main, 'private static void OnMarketData(', '// ---------------------------------------------------------- history backfill');
  const pages = md.indexOf('c.Send(json)'), tape = md.indexOf('ChartBridgeTape.OnPrint('), cap = md.indexOf('ChartBridgeTicks.OnTrade(');
  assert.ok(pages > 0 && tape > pages && cap > tape, 'after the pages and the tape counters');
  assert.match(md, /try \{ ChartBridgeTicks\.OnTrade\([^;]*\); \}\s*catch \(Exception\) \{ \}/);
  assert.match(main, /ChartBridgeTicks\.Start\(\);/);
  assert.match(main, /ChartBridgeTicks\.Stop\(\);/);
  assert.match(main, /b\.Append\(",\\"tickFile\\":"\)\.Append\(ChartBridgeTicks\.DiagJson\(\)\);/);
  assert.match(main, /ChartBridgeTicks\.ResetConfig\(\);/);
  assert.match(main, /else if \(ChartBridgeTicks\.ReadConfig\(key, val\)\) \{ \}/);
  assert.match(between(main, 'private static void FeedDropped(', 'HtfFeedDropped(root);'), /if \(MarketClosedNow\(\)\)[^\n]*\n\s*ChartBridgeTicks\.NoteFeedDrop\(\);/);
});

test('tick file: the final pull goes through the gate, only in its start window, at most one request a pass', () => {
  const plan = between(ticks, 'public static bool PlanDay(', 'public static TickCheckResult FinishDay(string key');
  assert.match(plan, /if \(!InDayStartWindow\(nowEt\)\) \{ dayState = DayWaitText; return false; \}/);
  assert.match(plan, /ChartBridgeServer\.GateBars\("ticks " \+ key, inst, fromNt, toNt, ChartBridgeBars\.Request1sTimeoutMs, stopping, t, bars => BuildTickDay\(/);
  assert.ok(!/new BarsRequest/.test(ticks), 'no request goes around the gate');
  // 0.6.15: the 1 second pull is retired, so the final pull follows the pass's 1-minute bars without waiting for a pass it asked nothing in
  assert.match(between(bars, 'public static void PlanOnce(', 'public static string Retired1sLeftovers('), /catchUpDone = true;\s*waitingForGate = null;\s*state = "idle";\s*if \(!stopping\(\)\) ChartBridgeTicks\.PlanDay\(stopping\);\s*\}/);
  // the raw is deleted only when the check passed and The Desk stored and packed the day
  assert.match(between(ticks, 'private static void DayTaken(', '// ----'), /if \(stored && packed && passed\)/);
  // chunks and days never go through a proxy
  assert.match(between(ticks, 'private static Sent2 Post(', 'catch (Exception ex)'), /req\.Proxy = null;/);
});

test('tick file: installed, compiled by the checks, no em or en dashes', () => {
  assert.ok(JSON.parse(read('nt8', 'install-files.json')).addons.includes('nt8/ChartBridgeTicks.cs'));
  for (const f of ['check.sh', 'orders.sh']) assert.match(read('nt8', 'check', f), /ChartBridgeTicks\.cs/);
  for (const f of [['nt8', 'ChartBridgeTicks.cs'], ['nt8', 'check', 'BarsHarness.cs'], ['nt8', 'check', 'TicksHarness.cs'], ['nt8', 'PROTOCOL.md']])
    assert.doesNotMatch(read(...f), /[–—]/, f.join('/') + ': no em or en dashes');
});

test('0.6.15: the 1 second pull is retired; what the tick file shares with it (the window, the time limit, the gate) stays as it was', () => {
  for (const gone of ['Plan1s', 'Fetch1s', 'BuildSeconds', 'SecondsBuild', 'SecondBar', 'Messages1s', 'ChartBridgeBars1sQueue', 'OneSecondOn', 'Roots1s', 'Diag1sJson', 'NarrowFrom1s', 'Wide1s', 'Rows1sPerPart', '/api/bars-1s'])
    assert.ok(!bars.includes(gone) && !main.includes(gone) && !ticks.includes(gone), 'gone from the code: ' + gone);
  // the evening window and the time limit, exactly as 0.6.14 had them (the names kept, so ChartBridgeTicks.cs is unchanged)
  assert.match(bars, /public static TimeSpan StartMargin1s = TimeSpan\.FromMinutes\(10\);/);
  assert.match(between(bars, 'public static bool In1sStartWindow(', 'public static bool In1sWindow('), /if \(!In1sWindow\(et\)\) return false;\s*if \(et\.DayOfWeek == DayOfWeek\.Saturday\) return true;\s*return et\.TimeOfDay < TimeSpan\.FromHours\(18\) - StartMargin1s;/);
  assert.match(between(bars, 'public static bool In1sWindow(', 'public static long OpenUtcMs('), /if \(et\.DayOfWeek == DayOfWeek\.Saturday\) return true;\s*if \(et\.DayOfWeek == DayOfWeek\.Sunday\) return tod < TimeSpan\.FromHours\(18\);\s*return tod >= new TimeSpan\(16, 15, 0\) && tod < TimeSpan\.FromHours\(18\);/);
  assert.match(bars, /public static int Request1sTimeoutMs = 180000;/);
  // the gate's tick request with a build, the one the final pull uses
  assert.match(main, /: new BarsPeriod \{ BarsPeriodType = BarsPeriodType\.Tick, Value = 1, MarketDataType = MarketDataType\.Last \};/);
  assert.match(main, /else if \(req\.Bars != null && build != null\) \{ Stopwatch bw = Stopwatch\.StartNew\(\); t\.Built = build\(req\.Bars\); t\.BuildMs = bw\.Elapsed\.TotalMilliseconds; \}/);
  assert.match(bars, /public object Built;/);
  // an old config line is taken (never "not a ChartBridge setting") and said; the leftovers are said once a start, never touched
  assert.match(bars, /public static readonly string\[\] RetiredKeys = \{ "bars1s", "bars1sRoots" \};/);
  assert.match(between(bars, 'public static bool ReadConfig(', 'private static string CleanPc('), /if \(Array\.IndexOf\(RetiredKeys, key\) >= 0\) \{ ChartBridgeServer\.Log\(RetiredKeyText\(key\)\); return true; \}/);
  const left = between(bars, 'public static string Retired1sLeftovers(', 'private static void Later(');
  assert.ok(!/File\.(Delete|Move|Write|Append|Replace|Open|Read)|Directory\.Delete|WebRequest/.test(left), 'the leftovers are only looked at');
  assert.match(between(bars, 'private static void Run(', 'private static bool Nap('), /string left = Retired1sLeftovers\(\);[^\n]*\n\s*if \(left != null\) ChartBridgeServer\.Log\(left\);/);
  assert.ok(!/oneSecond/.test(between(bars, 'public static string DiagJson(', 'public class BarsTicket')), '/diag bars has no oneSecond');
  assert.match(read('nt8', 'check', 'BarsHarness.cs'), /Retired1s\(dir\);/);
});

test('tick file (Anthony 2026-11-03): the morning catch-up before 09:15 ET is the tick day pull\'s own; the evening window is not widened', () => {
  const win = between(ticks, 'public static TimeSpan MorningEnd', 'public static bool PlanDay(');
  assert.match(win, /public static TimeSpan MorningEnd = new TimeSpan\(9, 15, 0\);/);
  assert.match(win, /if \(et\.DayOfWeek == DayOfWeek\.Saturday \|\| et\.DayOfWeek == DayOfWeek\.Sunday\) return false;\s*return et\.TimeOfDay >= MorningStart && et\.TimeOfDay < MorningEnd;/);
  // review LOW 1, pending Anthony's answer: the window's start is one named line, 00:00 today (the behaviour unchanged)
  assert.match(ticks, /public static TimeSpan MorningStart = new TimeSpan\(0, 0, 0\);/);
  assert.match(win, /public static bool InDayStartWindow\(DateTime et\) \{ return ChartBridgeBars\.In1sStartWindow\(et\) \|\| \(Morning && InMorningWindow\(et\)\); \}/);
  // dayState says when the next pull can go
  assert.match(win, /string morning = MorningStart == TimeSpan\.Zero \? "before " \+ Hm\(MorningEnd\) : Hm\(MorningStart\) \+ " to " \+ Hm\(MorningEnd\);\s*return "waiting: the final pull goes 16:15 to 17:50 ET on weekdays, " \+ morning \+ " ET on weekday mornings, and on the weekend";/);
  // the window is checked by the gate as it sends (none starts at 09:15 or later); one already out is never cut
  const plan = between(ticks, 'public static bool PlanDay(', 'public static TickCheckResult FinishDay(string key');
  assert.match(plan, /if \(morning\) t\.MayStart = \(\) => InMorningWindow\(NowEt\(\)\) && Morning;/);
  assert.match(plan, /if \(t\.NotStarted\) \{ dayState = DayWaitText; return true; \}\s*if \(t\.Error != null\) \{ LaterDay\(/, 'not started is not a try');
  const run = between(main, 'private static void RunBars(', 'req0.Request(');
  assert.ok(run.indexOf('t.MayStart') >= 0 && run.indexOf('t.MayStart') < run.indexOf('new BarsRequest('), 'MayStart is asked before the request is made');
  // the evening window (In1sStartWindow, In1sWindow) and the day's sends keep their own window
  assert.ok(!/InMorningWindow|InDayStartWindow|MorningEnd/.test(bars), 'ChartBridgeBars.cs does not use the morning window');
  assert.match(between(ticks, 'public static int SendDays(', 'private static string DayKeyOf('), /if \(!ChartBridgeBars\.In1sWindow\(/);
});

test('tick file (2026-11-03): the raw deleted once packed: only the last part kept, asked at most once a day in the windows, a failed day never', () => {
  const taken = between(ticks, 'private static void DayTaken(', '// ---------------------------------------------------------- the raw deleted once packed');
  assert.match(taken, /if \(passed && !packed\)/, 'only a passed day not packed keeps its last part');
  assert.match(taken, /File\.ReadAllLines\(file\)\.LastOrDefault\(/, 'the very last part sent');
  assert.match(taken, /if \(stored && packed && passed\) DeleteRaw\(key\);/);
  const ask = between(ticks, 'public static int AskPacked(', '// ---------------------------------------------------------- the folder');
  assert.match(ask, /if \(!InPackAskWindow\(nowEt\)\) return 0;/);
  assert.match(ask, /d\.Stored && !d\.Packed && TickCheck\.IsPassed\(d\.Check\)/, 'a failed day is never asked');
  assert.match(ask, /if \(last == today \|\| mem == today\) continue;/, 'at most once a New York day (the file or, review LOW 4, memory)');
  assert.ok((ask.match(/NoteAsked\(d\.Key, today\);/g) || []).length === 2, 'a refusal and an answer not packed both note the day asked (memory and file)');
  assert.match(ask, /if \(stored && packed\)\s*\{\s*lock \(Sync\) d\.Packed = true;\s*SaveDays\(\);\s*DeleteRaw\(d\.Key\);/);
  assert.match(ticks, /public static bool InPackAskWindow\(DateTime et\) \{ return ChartBridgeBars\.In1sWindow\(et\) \|\| InMorningWindow\(et\); \}/);
  assert.match(between(ticks, 'private static void SenderLoop(', '// ----'), /SendDays\(stopping\);\s*AskPacked\(stopping\);/);
});

test('tick file (review LOW 3): the raw deleted before the key is forgotten; no ghost key; a chunk whose raw is gone never throws', () => {
  const del = between(ticks, 'private static string DeleteFiles(', '// On the sender thread. Returns how many days were asked.');
  assert.match(del, /lock \(Sync\)/, 'the delete runs under the tick file lock');
  assert.match(del, /new\[\] \{ raw, LastPartFile\(key\), AskedFile\(key\), state \}/, 'the raw first, the state last');
  assert.ok(del.indexOf('File.Delete(f)') < del.indexOf('Keys.Remove(key)'), 'the files before the key');
  const scan = between(ticks, 'private static void ScanFolder()', 'private static void RecountDisk()');
  assert.match(scan, /packed = Days\.TryGetValue\(key, out d\) && d\.Packed && TickCheck\.IsPassed\(d\.Check\);/, 'a passed day noted packed is not registered; a failed one keeps its raw');
  assert.match(scan, /first = ScanDeleteSaid\.Add\(key\);\s*if \(first\) ChartBridgeServer\.Log\(/, 'a delete that fails is said once a run for each key');
  assert.match(scan, /if \(!File\.Exists\(Path\.Combine\(Folder, name \+ "\.raw"\)\)\) continue;/, 'a state with no raw is not registered');
  assert.match(between(ticks, 'private static void SenderLoop(', '// ----'), /LoadDays\(\); ScanFolder\(\);/, 'the days are read before the folder');
  const send = between(ticks, 'public static int SendChunks(', 'private static async Task<WebResponse> PostAsync(');
  assert.match(send, /if \(cuts\.Count > 0 && !File\.Exists\(k\.Raw\)\) \{ RawGone\(k, null\); continue; \}/);
});

test('tick file (Anthony 2026-11-03, 0.6.14): the day check fails only on no history or history under 90 percent; short passes; holes never fail', () => {
  const chk = between(ticks, 'public static class TickCheck', 'public class TickDayBuild');
  assert.match(chk, /public const int ThinSharePercent = 90;/);
  assert.match(chk, /public const int HoleMinMs = 60000;/);
  assert.match(chk, /public const int HoleMarginMs = 1000;/);
  assert.match(chk, /public static bool IsPassed\(string status\) \{ return status == "exact" \|\| status == "filled" \|\| status == "short"; \}/);
  assert.match(chk, /bool thin = r\.CoveredLive > 0 && r\.CoveredHist \* 100 < r\.CoveredLive \* ThinSharePercent;\s*if \(r\.HistTicks == 0 \|\| thin\) r\.Status = "failed";\s*else if \(r\.SecondsHistShort > 0\) r\.Status = "short";\s*else if \(r\.SecondsLiveMissed > 0\) r\.Status = "filled";\s*else r\.Status = "exact";/);
  assert.ok(!/Holes[^;\n]*Status|Status[^;\n]*Holes/.test(chk), 'holes never decide the status');
  assert.match(ticks, /public bool Passed \{ get \{ return TickCheck\.IsPassed\(Status\); \} \}/);
  // every place that treats a day as passed asks IsPassed, never the names one by one
  const rest = ticks.slice(ticks.indexOf('public class TickDayBuild'));
  assert.ok(!/"exact"|"filled"|"short"/.test(rest), 'no status compared by name outside TickCheck');
  assert.match(between(ticks, 'private static void DayTaken(', '// ----'), /bool passed = TickCheck\.IsPassed\(d\.Check\);/);
  assert.equal((ticks.match(/TickCheck\.IsPassed\(d\.Check\)/g) || []).length, 4, 'DayTaken, AskPacked, ScanFolder, /diag packWait');
  // the summary: the counts kept (information only), the share, the covered counts, the holes
  const parts = between(ticks, 'private static List<string> DayParts(KeyFiles k', 'private static readonly Regex StoredRx');
  for (const k of ['secondsHistShort', 'ticksHistShort', 'secondsLiveMissed', 'ticksLiveMissed', 'liveLost', 'liveGaps', 'rule', 'coveredLive', 'coveredHist', 'historyShare', 'holes'])
    assert.ok(parts.includes('\\"' + k + '\\":'), 'the check has ' + k);
  assert.match(parts, /c\.Append\("\{\\"from\\":"\)\.Append\(chk\.Holes\[i\]\[0\]\)\.Append\(",\\"to\\":"\)\.Append\(chk\.Holes\[i\]\[1\]\)\.Append\(",\\"live\\":"\)\.Append\(chk\.Holes\[i\]\[2\]\)/);
  // the known capture gaps go to the check
  assert.match(ticks, /TickCheckResult chk = TickCheck\.Compare\(live, hist\.Ticks, KnownGaps\(k\), OpenMsOf\(k\.Session, true\), OpenMsOf\(k\.Session, false\)\);/);
});

test('tick file (0.6.14): a day failed under the old rule with its raw kept is checked again once (tickrule.txt)', () => {
  const load = between(ticks, 'private static void LoadDays()', 'private static void SaveRule()');
  assert.match(load, /foreach \(DayRec d in Days\.Values\) if \(MayRecheck\(d\.Key\)\) Recheck\.Add\(d\.Key\);/);
  assert.match(load, /write = !there \|\| !listed\.SetEquals\(Recheck\);/, 'the record is written again when it lists other days');
  assert.match(load, /return Days\.TryGetValue\(key, out d\) && d\.Check == "failed" && d\.Rule < 2 && File\.Exists\(Path\.Combine\(Folder, BaseOf\(key\) \+ "\.raw"\)\);/, 'only a rule 1 failed day with its raw');
  // the rule column (a 0.6.13 line of four fields reads as rule 1)
  assert.match(load, /if \(f\.Length != 4 && f\.Length != 5\) continue;\s*int rule = 1;/);
  assert.match(ticks, /\+ "\\t" \+ d\.Rule\.ToString\(Inv\)\)\.ToList\(\);/);
  assert.match(ticks, /public static bool IsDayDone\(string key\) \{ lock \(Sync\) return Days\.ContainsKey\(key\) && !Recheck\.Contains\(key\); \}/);
  assert.match(between(ticks, 'private static TickCheckResult FinishDay(KeyFiles k', 'private static string ShareText('), /again = Recheck\.Remove\(k\.Key\);[\s\S]*if \(again\) SaveRule\(\);/);
  // the same windows and tries as any final pull: DaysToPull keeps MaxTries and RetryAtDay
  assert.match(between(ticks, 'public static List<string> DaysToPull(', 'private static void LaterDay('), /if \(IsDayDone\(k\.Key\) \|\| !File\.Exists\(k\.Raw\)\) continue;[\s\S]*if \(tries >= MaxTries\) continue;/);
});

test('tick file (0.6.14 review): the span floor, the skew trim, inGap holes, and a set aside that never loops', () => {
  const chk = between(ticks, 'public static class TickCheck', 'public class TickDayBuild');
  assert.match(chk, /public const int MinCoveredSeconds = 600;/);
  assert.match(chk, /public const int MinCoveredLive = 1000;/);
  assert.match(chk, /public const int SkewEarlyMs = 4, SkewLateMs = 106;/);
  assert.ok(!/EdgeEarlyMaxMs|EdgeLateMinMs|HoleMinSeconds/.test(chk), 'no edge trim, no whole seconds for holes (third re-review)');
  assert.match(chk, /else if \(r\.CoveredSeconds < MinCoveredSeconds \|\| r\.CoveredLive < MinCoveredLive\) \{ Cover\(r, by, liveFrom, liveTo, null\); r\.SpanWhole = true; \}/);
  // a hole is bounded by history trades, in ms, with the skew margin (third re-review)
  const holes = between(ticks, 'private static void FindHoles(', 'private static long Between(');
  assert.match(holes, /for \(int i = openMs == long\.MinValue \? 1 : 0; i < hu\.Length; i\+\+\)/, 'from the open to the first history trade, then between history trades');
  assert.match(holes, /if \(b - a < HoleMinMs\) continue;/);
  assert.match(holes, /if \(inGap \|\| Between\(lu, a \+ HoleMarginMs, b - HoleMarginMs\) > 0\) r\.Holes\.Add\(new long\[\] \{ a, b, Between\(lu, a, b\), inGap \? 1 : 0 \}\);/);
  // the close: live evidence only, never inGap (third re-review LOW 1)
  assert.match(holes, /if \(closeMs != long\.MinValue && closeMs - last >= HoleMinMs && Between\(lu, last \+ HoleMarginMs, closeMs - HoleMarginMs\) > 0\)\s*r\.Holes\.Add\(new long\[\] \{ last, closeMs, Between\(lu, last, closeMs\), 0 \}\);/);
  // every start lists every failed rule 1 day with its raw (re-review LOW B)
  assert.match(between(ticks, 'private static void LoadDays()', 'private static bool MayRecheck('), /foreach \(DayRec d in Days\.Values\) if \(MayRecheck\(d\.Key\)\) Recheck\.Add\(d\.Key\);\s*HashSet<string> listed/);
  const parts = between(ticks, 'private static List<string> DayParts(KeyFiles k', 'private static readonly Regex StoredRx');
  for (const k of ['coveredSeconds', 'spanWhole', 'inGap']) assert.ok(parts.includes('\\"' + k + '\\":'), 'the check has ' + k);
  const aside = between(ticks, 'private static void SetAside(', 'private static string DayKeyOf(');
  assert.match(aside, /try \{ if \(File\.Exists\(to\)\) File\.Delete\(to\); File\.Move\(file, to\); \}/);
  assert.match(aside, /lock \(Sync\) AsideFailed\.Add\(file\);/);
  assert.match(between(ticks, 'public static int SendDays(', 'private static string DayKeyOf('), /lock \(Sync\) if \(AsideFailed\.Contains\(file\)\) continue;/);
  assert.ok(!/File\.Move\(file, file \+ "\.(refused|unstored)"\)/.test(ticks), 'every set aside goes through SetAside');
  const finish = between(ticks, 'private static TickCheckResult FinishDay(KeyFiles k', 'private static string ShareText(');
  assert.match(finish, /new\[\] \{ "\.day\.sent", "\.day\.jsonl\.refused", "\.day\.jsonl\.unstored" \}/);
  assert.match(finish, /DayAgainAt\.Remove\(file\); DayAgainTries\.Remove\(file\); AsideFailed\.Remove\(file\);/);
});

test('tick file (0.8.0, Bot-Lab plan item 13d): a list of roots, NQ by default; each chunk and day says its contract\'s root', () => {
  assert.match(ticks, /private static volatile string\[\] roots = new string\[\] \{ Root \};/);
  assert.match(ticks, /public const string Root = "NQ";/);
  assert.match(between(ticks, 'public static void ResetConfig()', 'public static bool ReadConfig('), /roots = new string\[\] \{ Root \};/, 'a reload goes back to NQ only');
  assert.match(between(ticks, 'public static bool ReadConfig(', 'public static string[] ParseRoots('), /if \(key == "tickFileRoots"\) \{ roots = ParseRoots\(val\); return true; \}/);
  assert.match(between(ticks, 'public static string[] ParseRoots(', 'public static string RootOfContract('), /return list\.Count > 0 \? list\.ToArray\(\) : new string\[\] \{ Root \};/, 'an empty list is NQ only');
  assert.ok(!/"root\\":\\"NQ\\"/.test(ticks), 'no message hard-codes root NQ');
  const chunk = between(ticks, 'public static string ChunkJson(', 'private static void AppendTicks(');
  assert.match(chunk, /\.Append\(",\\"root\\":"\)\.Append\(CbJson\.Str\(RootOfContract\(k\.Contract\)\)\)/);
  const parts = between(ticks, 'private static List<string> DayParts(KeyFiles k', 'private static readonly Regex StoredRx');
  assert.match(parts, /\.Append\(",\\"root\\":"\)\.Append\(CbJson\.Str\(RootOfContract\(k\.Contract\)\)\)/);
  assert.match(ticks, /public static string KeyOf\(string session, string contract\) \{ return session \+ " " \+ contract; \}/, 'files keyed by session and contract');
  assert.match(read('nt8', 'ChartBridge.cs'), /tickFileRoots = NQ, ES/, 'config.txt documented');
  assert.match(between(ticks, 'public static string DiagJson()', '\n    }\n}'), /\\"byRoot\\":\{/);
  // each contract's final pull goes one at a time through the gate: one key a pass
  const plan = between(ticks, 'public static bool PlanDay(', 'public static TickCheckResult FinishDay(string key');
  assert.match(plan, /string key = due\[0\];/);
  assert.equal((plan.match(/ChartBridgeServer\.GateBars\(/g) || []).length, 1);
});

test('tick file (0.8.0): the bid and ask the side used, in the raw line (u,p,v,s,m,b,a), and with tickFileQuotes = on in the chunk and the day (cols u,p,v,s,b,a), never checked', () => {
  const md = between(main, 'private static void OnMarketData(', '// ---------------------------------------------------------- history backfill');
  assert.match(md, /int side = SideTagger\(root\)\.Tag\(e\.Price, e\.Time, e\.Bid, e\.Ask, out method, out cat, out qBid, out qAsk\);/);
  assert.match(md, /ChartBridgeTicks\.OnTrade\([^;]*side, method, qBid, qAsk\); \}/);
  assert.match(main, /bid = q \? b : double\.NaN; ask = q \? a : double\.NaN;/, 'the quote the side rule used, none when it had none');
  const write = between(ticks, 'private static int WriteBatch()', '// ---------------------------------------------------------- 2. chunks');
  assert.match(write, /if \(QuoteKnown\(r\.B\)\) b\.Append\(r\.B\.ToString\("R", Inv\)\);/);
  assert.match(write, /if \(QuoteKnown\(r\.A\)\) b\.Append\(r\.A\.ToString\("R", Inv\)\);/);
  assert.match(between(ticks, 'public static bool ParseLine(', 'public static List<TickRec> ReadAllLive('), /if \(f\.Length != 5 && f\.Length != 7\) return false;/, 'an earlier release\'s line still reads');
  assert.match(between(ticks, 'private static int CutLocked()', 'private static string CutLine('), /while \(j < i && commas < 4\)/, 'the side counts read the method field, not the last one');
  // review D1: tickFileQuotes (off by default) picks the columns; off is 0.7.x's four, byte for byte
  assert.match(ticks, /private const string ColsPlain = ",\\"cols\\":\[\\"u\\",\\"p\\",\\"v\\",\\"s\\"\],\\"ticks\\":\[";/);
  assert.match(ticks, /private const string ColsQuotes = ",\\"cols\\":\[\\"u\\",\\"p\\",\\"v\\",\\"s\\",\\"b\\",\\"a\\"\],\\"ticks\\":\[";/);
  assert.match(between(ticks, 'public static string ChunkJson(', 'private const string ColsPlain'), /\.Append\(Quotes \? ColsQuotes : ColsPlain\);\s*AppendTicks\(b, t, 0, t\.Count, Quotes\);/);
  const parts = between(ticks, 'private static List<string> DayParts(KeyFiles k', 'private static readonly Regex StoredRx');
  assert.match(parts, /bool quotes = Quotes;/);
  assert.match(parts, /\.Append\(quotes \? ColsQuotes : ColsPlain\);\s*AppendTicks\(b, t, p \* per, Math\.Min\(t\.Count, \(p \+ 1\) \* per\), quotes\);/);
  assert.match(between(ticks, 'public static void ResetConfig()', 'public static bool ReadConfig('), /quotesOn = false;/, 'off by default, and after a reload');
  assert.match(between(ticks, 'private static void AppendTicks(', '// ---------------------------------------------------------- sending'), /if \(quotes\)\s*\{/, 'four values a trade unless quotes');
  assert.match(read('nt8', 'ChartBridge.cs'), /tickFileQuotes = on/, 'config.txt documented');
  // history's own stored bid and ask at each trade, from BuildTickDay; the check (TickCheck) never reads B or A
  assert.match(between(ticks, 'public static object BuildTickDay(', 'public static List<string> DaysToPull('), /B = QuoteKnown\(bid\) \? bid : double\.NaN, A = QuoteKnown\(ask\) \? ask : double\.NaN/);
  assert.ok(!/\.B\b|\.A\b/.test(between(ticks, 'public static class TickCheck', 'public class TickDayBuild')), 'the check never reads b or a');
  assert.match(between(ticks, 'private static void AppendTicks(', '// ---------------------------------------------------------- sending'), /QuoteKnown\(t\[i\]\.B\) \? CbJson\.Num\(t\[i\]\.B\) : "null"/);
});

test('tick file (0.8.0): tickFileMorning = off turns off the weekday morning catch-up only; on by default', () => {
  assert.match(between(ticks, 'public static void ResetConfig()', 'public static bool ReadConfig('), /morningOff = false;/);
  assert.match(between(ticks, 'public static bool ReadConfig(', 'public static string[] ParseRoots('), /if \(key == "tickFileMorning"\)/);
  assert.match(ticks, /public static bool InPackAskWindow\(DateTime et\) \{ return ChartBridgeBars\.In1sWindow\(et\) \|\| InMorningWindow\(et\); \}/, 'the packed ask (no NinjaTrader request) keeps its windows');
  assert.match(read('nt8', 'ChartBridge.cs'), /tickFileMorning = off/, 'config.txt documented');
  assert.match(read('nt8', 'check', 'BarsHarness.cs'), /TicksMorningSwitch\(dir\);/);
  assert.match(read('nt8', 'check', 'orders.sh'), /check\/TicksHarness\.cs/);
});

test('tick file (0.8.0 review D7): ES never costs NQ data: the other roots\' own queue count, budget and drops; their refused or old files pruned, NQ never', () => {
  const hot = between(ticks, 'public static void OnTrade(string root, string contract, double tick, double utcMs, double price, long volume, int side, int method, double bid, double ask)', 'public static void NoteFeedDrop(');
  assert.match(hot, /bool other = root != Root;/);
  assert.match(hot, /if \(Interlocked\.Increment\(ref queuedOther\) > OtherQueueMax\)/, 'the other roots queue on their own count');
  assert.ok(hot.indexOf('ref queuedOther') < hot.indexOf('ref queued)'), 'NQ\'s count is never taken by another root');
  const write = between(ticks, 'private static int WriteBatch()', '// ---------------------------------------------------------- 2. chunks');
  assert.match(write, /bool nqFull = total - oth > MaxBytes - \(OtherLane\(\) \? budget : 0\);/);
  assert.match(write, /bool otherFull = oth > budget \|\| total > MaxBytes;/);
  assert.match(ticks, /public static long OtherBudget \{ get \{ return Math\.Min\(OtherMaxBytes, MaxBytes \/ 2\); \} \}/);
  assert.match(ticks, /string key = other \? session \+ " other" : session;/, 'drops per session and lane');
  assert.match(ticks, /DropsOf\(s, false\)\[1\]\+\+; DropsOf\(s, true\)\[1\]\+\+;/, 'a feed drop flags both lanes');
  const prune = between(ticks, 'public static int PruneOthers()', 'private static readonly HashSet<string> PrunedSaid');
  assert.match(prune, /if \(!m\.Success \|\| m\.Groups\[2\]\.Value\.ToUpperInvariant\(\) == Root\) continue;/, 'NQ is never pruned');
  assert.match(prune, /\.day\.jsonl\.refused/);
  assert.match(prune, /age > OtherKeepDays/);
  assert.match(ticks, /public static int OtherKeepDays = 14;/);
  assert.match(between(ticks, 'private static void SenderLoop(', '// ----'), /ScanFolder\(\); PruneOthers\(\); CutOnce\(gen\);/);
  assert.match(read('nt8', 'check', 'BarsHarness.cs'), /TicksOtherLane\(dir\);/);
});

test('tick file (0.9.3, Directive 005 T1.7): the raw guard: every File.Delete of the tick file is listed here with what it deletes; each one of a file that holds trades with no other copy asks the archive for a receipt first', () => {
  const raw = read('nt8', 'ChartBridgeTicks.cs');
  // each method that deletes or moves a file of the ticks folder, and how many such calls it has (a new one fails this test on purpose:
  // it must be listed in the PR and here, guarded or said why not)
  const where = {};
  let fn = null;
  for (const line of raw.split('\n')) {
    const m = /^        (?:public |private )?static [^=(]*? (\w+)\(/.exec(line);
    if (m) fn = m[1];
    const n = (line.match(/File\.(Delete|Move|Replace)\(/g) || []).length;
    if (n) where[fn] = (where[fn] || 0) + n;
  }
  assert.deepStrictEqual(where, {
    SaveRule: 2,        // tickrule.txt put in place whole (File.Replace or the first File.Move): a record, not trades
    SaveDays: 2,        // tickdays.txt the same
    FinishDay: 3,       // the new .day.jsonl put in place; the day's earlier set (.day.sent, .refused, .unstored) replaced by this newer set of the same day
    SetAside: 3,        // a day file moved aside (.refused, .unstored), an older set of the same day under that name first; its .day.sent
    DayTaken: 5,        // .day.sent after a try; .day.last put in place; the .day.jsonl and its .day.sent once The Desk answered stored
    DeleteFiles: 1,     // the raw, .day.last, .day.asked and the state: GUARDED (the raw and the state)
    PruneOthers: 1,     // every file of another root's old or refused day: GUARDED (raw, state, day, refused, unstored)
    ProbeArchive: 2,    // its own two check markers (tickguard.<guid>.probe, never a tick file's name), deleted at once
    CleanProbes: 1,     // at the sender's start: its own markers of a run cut short, over an hour old, by their exact name form only
  }, 'the deletes and moves of the ticks folder, by method');
  assert.doesNotMatch(raw, /Directory\.Delete\(/);
  const ticks2 = strip(raw);
  const del = between(ticks2, 'private static string DeleteFiles(', '// On the sender thread. Returns how many days were asked.');
  assert.ok(del.indexOf('Guard(new[] { raw, state }, checkedAs)') >= 0 && del.indexOf('Guard(') < del.indexOf('File.Delete(f)'), 'DeleteFiles: the receipts before any delete');
  assert.ok(del.indexOf('held = ChangedSinceChecked(new[] { raw, state }, checkedAs)') < del.indexOf('File.Delete(f)'), 'DeleteFiles: each still as checked, inside the lock');
  assert.match(del, /if \(held == null\)\s*\{\s*try \{ foreach \(string f in new\[\] \{ raw, LastPartFile\(key\), AskedFile\(key\), state \}\)/, 'DeleteFiles: nothing deleted while held');
  const prune = between(ticks2, 'public static int PruneOthers()', 'private static string PruneWhy(');
  assert.ok(prune.indexOf('string held = Guard(mine, checkedAs);') >= 0 && prune.indexOf('Guard(mine') < prune.indexOf('File.Delete(f)'), 'PruneOthers: the receipts before any delete');
  assert.match(prune, /if \(held == null\)\s*foreach \(string f in mine\)/, 'PruneOthers: nothing deleted while held');
  assert.match(ticks2, /GuardedEnds = \{ "\.raw", "\.state", "\.day\.jsonl", "\.day\.jsonl\.refused", "\.day\.jsonl\.unstored" \};/, 'the files that need a receipt');
  // the receipt: the archive's file named as the file, or as it plus "." and 8 hex digits; never .part or .sha256; never the file itself
  const nr = between(ticks2, 'private static string NoReceipt(', 'private static string Guard(');
  // the review's B1: the archive's identity is probed both ways before any receipt is read
  const probe = between(ticks2, 'private static string ProbeArchive(', 'private static bool SeenUnder(');
  assert.match(probe, /if \(SeenUnder\(set, inTicks\) \|\| SeenUnder\(Folder, inArch\)\)/);
  assert.match(ticks2, /public const string ProbePrefix = "tickguard\.";/);
  assert.match(ticks2, /return Directory\.GetFiles\(folder, name, SearchOption\.AllDirectories\)\.Length > 0;/);
  assert.match(nr, /cn != name && !\(cn\.Length == name\.Length \+ 9 && cn\[name\.Length\] == '\.' && Hex8\(/);
  assert.match(nr, /string\.Equals\(Path\.GetFullPath\(c\), Path\.GetFullPath\(path\), StringComparison\.OrdinalIgnoreCase\)\) continue;/);
  assert.match(nr, /if \(Sha256Hex\(c\.FullName\) == sha\)/, 'the archive copy hashed by ChartBridge itself');
  assert.match(nr, /if \(why != null\) Verdicts\[path\] = new Verdict \{ Sig = sig, Why = why \}; else Verdicts\.Remove\(path\);/, 'only a refusal is kept (N2)');
  const g = between(ticks2, 'private static string Guard(', 'private static string ChangedSinceChecked(');
  assert.ok(g.indexOf('NoReceipt(f, arch, true,') < g.indexOf('NoReceipt(f, arch, false,'), 'the cheap answers before any hash (R2)');
  assert.ok(g.indexOf('again = ProbeArchive(arch);') > g.indexOf('NoReceipt(f, arch, false,'), 'the identity looked at again right before a delete is allowed (R1)');
  assert.match(ticks2, /if \(archiveFor == set && archiveWhy != null && /, 'only a refusal kept for the minute (R1)');
  assert.match(ticks2, /new Regex\("\^tickguard\\\\\.\[0-9a-f\]\{32\}\\\\\.probe\$"\)/, 'the markers cleaned by their exact name form');
  assert.match(ticks2, /it is the ticks folder or inside it \(a file would be its own receipt\)/);
  // rawArchive not set: nothing that holds trades is deleted; rawGuard = off: no receipt asked
  assert.match(ticks2, /if \(set == null\) \{ archiveSeen = "not set"; return "no-archive: /);
  assert.match(between(ticks2, 'private static string Guard(', 'private static string ChangedSinceChecked('), /if \(guardOff\) return null;/);
  // held files never against the capture's budget; the alerts never delete
  assert.match(ticks2, /if \(bs != null && hb\.Contains\(bs\)\) \{ held \+= len; seen\.Add\(bs\); continue; \}/);
  assert.doesNotMatch(between(ticks2, 'private static void GuardAfterCount(', 'private static string GuardDiagJson('), /File\.Delete|File\.Move/);
  // the ledger: append only, never deleted; never the archive's path on /diag
  assert.match(ticks2, /public const string LedgerName = "tickledger\.txt";/);
  assert.doesNotMatch(between(ticks2, 'private static string GuardDiagJson(', 'private static void ResetGuardRun('), /Str\(archiveSet|Str\(arch\b|Str\(set\b/);
  assert.match(read('nt8', 'check', 'BarsHarness.cs'), /TicksRawGuard\(dir\);/);
});
