'use strict';
// Guards on the heartbeat file (ChartBridge 0.8.0, ChartBridgeHeartbeat in nt8/ChartBridge.cs): a small JSON file written every 60 s
// while ChartBridge runs, which a watcher on the same PC reads (ServerWatch, Anthony 2026-12-09: an e-mail when NinjaTrader is
// closed, sits at its sign-in window or a connection drops). NinjaTrader cannot run here, so these check the code itself; the
// behaviour (the shape, names only, the replace, the off switch, a write error) runs under Mono in nt8/check/HeartbeatHarness.cs.
const test = require('node:test');
const assert = require('node:assert/strict');
const fs = require('node:fs');
const path = require('node:path');

const read = (...p) => fs.readFileSync(path.join(__dirname, '..', ...p), 'utf8');
const strip = src => src.split('\n').map(l => l.replace(/^\s*\/\/.*$/, '').replace(/([;{})])\s*\/\/.*$/, '$1')).join('\n');
const between = (s, a, b) => { const i = s.indexOf(a); assert.ok(i >= 0, 'not found: ' + a); const j = b ? s.indexOf(b, i + a.length) : s.length; return s.slice(i, j < 0 ? s.length : j); };
const raw = read('nt8', 'ChartBridge.cs');
const main = strip(raw);
const hb = strip(between(raw, 'public static class ChartBridgeHeartbeat', '// ------------------------------------------------------------------ end of the heartbeat file'));

test('heartbeat: config.txt heartbeatFile is read in Load, reset first, and documented', () => {
  const load = strip(between(raw, 'public static void Load()', '// ------------------------------------------------------------------ who may connect'));
  assert.match(load, /ChartBridgeHeartbeat\.ResetConfig\(\);/);
  assert.ok(load.indexOf('ChartBridgeHeartbeat.ResetConfig();') < load.indexOf('File.ReadAllLines(file)'), 'reset before the lines are read');
  assert.match(load, /else if \(ChartBridgeHeartbeat\.ReadConfig\(key, val\)\) \{ \}/);
  assert.match(raw, /\/\/ {3}heartbeatFile = off /, 'config.txt documented in the Load comment');
  const rc = between(hb, 'public static bool ReadConfig(', 'private static bool FullFilePath(');
  assert.match(rc, /if \(key != "heartbeatFile"\) return false;/, 'the one key, exact case');
  assert.match(rc, /v\.Equals\("off", StringComparison\.OrdinalIgnoreCase\)\) chosen = "";/, 'off, any case');
  assert.match(rc, /else if \(v\.Length == 0\) chosen = null;/, 'no value: the default');
  assert.match(rc, /else if \(FullFilePath\(v\)\) chosen = v;/, 'a full path only');
  assert.match(rc, /heartbeatFile must be a full path to a file, or off; the default /, 'anything else said, the default kept');
  assert.match(hb, /public static void ResetConfig\(\) \{ lock \(Sync\) configured = null; \}/, 'on at the default unless config.txt says otherwise');
});

test('heartbeat: the default path is NinjaTrader\'s own user data folder, never a typed user path', () => {
  assert.match(hb, /public static string DefaultPath \{ get \{ return Path\.Combine\(ChartBridgeConfig\.Folder, FileName\); \} \}/);
  assert.match(main, /get \{ return Path\.Combine\(NinjaTrader\.Core\.Globals\.UserDataDir, "ChartBridge"\); \}/);
  assert.match(hb, /FileName = "heartbeat\.json"/);
  for (const re of [/C:\\\\Users/i, /Documents\\\\/, /Environment\.GetFolderPath/, /USERPROFILE/]) assert.ok(!re.test(hb), 'no typed user path: ' + re);
});

test('heartbeat: the format, every 60 s, connection names and status only', () => {
  assert.match(hb, /public const string Format = "chartbridge\.heartbeat\/1"/);
  assert.match(hb, /public const int EveryMs = 60000,/);
  const json = between(hb, 'public static string Json(', 'public static string DiagJson()');
  assert.match(json, /new StringBuilder\("\{\\"format\\":"\);/);
  assert.match(json, /\.Append\(",\\"at\\":"\)\.Append\(at\.ToString\("0", CultureInfo\.InvariantCulture\)\);/);
  assert.match(json, /\.Append\(",\\"version\\":"\)\.Append\(CbJson\.Str\(version\)\)\.Append\(",\\"connections\\":\["\);/);
  assert.match(json, /b\.Append\("\{\\"name\\":"\)\.Append\(CbJson\.Str\(connections\[i\]\[0\]\)\)\.Append\(",\\"status\\":"\)\.Append\(CbJson\.Str\(connections\[i\]\[1\]\)\);/);
  assert.match(json, /",\\"price\\":"\)\.Append\(CbJson\.Str\(connections\[i\]\[2\]\)\)/);   // the price feed apart (PriceStatus)
  assert.match(between(hb, 'public static bool WriteNow()', 'public static List<string[]> Connections()'), /Json\(at, ChartBridgeServer\.Version, Connections\(\)\)/);
  // names only: Options.Name read by name, nothing else of Options; no account, no account list, no user name or password
  const names = between(hb, 'public static List<string[]> Connections()', 'public static string Json(');
  assert.match(names, /GetProperty\("Options"\)/);
  assert.match(names, /GetProperty\("Name"\)/);
  assert.match(names, /return c\.Status\.ToString\(\)\.ToLowerInvariant\(\);/);
  for (const re of [/UserName/, /Password/, /\bAccount\b/, /Account\.All/, /Accounts\b/, /Watched/, /\.Name\b/]) assert.ok(!re.test(names), 'never ' + re);
  for (const re of [/UserName/, /Password/, /Account\.All/, /Watched/]) assert.ok(!re.test(hb), 'never in the heartbeat: ' + re);
});

test('heartbeat: written whole beside it, then replaced; never throws; said once', () => {
  const w = between(hb, 'public static bool WriteNow()', 'public static List<string[]> Connections()');
  assert.match(w, /if \(Interlocked\.CompareExchange\(ref writing, 1, 0\) != 0\) return false;/, 'one write at a time');
  assert.match(w, /string tmp = file \+ "\.tmp";\s*File\.WriteAllText\(tmp, json, new UTF8Encoding\(false\)\);\s*if \(File\.Exists\(file\)\) File\.Replace\(tmp, file, null\);\s*else File\.Move\(tmp, file\);/,
    'a temp file in the same folder, then File.Replace (File.Move the first time)');
  assert.match(w, /catch \(Exception ex\) \{ error = ex\.GetType\(\)\.Name \+ ": " \+ ex\.Message; \}/);
  assert.match(w, /else \{ sayFail = lastError == null; lastError = error; failures\+\+; \}/, 'said once per failing run of writes');
  assert.match(w, /catch \(Exception\) \{ return false; \}\s*finally \{ Interlocked\.Exchange\(ref writing, 0\); \}/, 'never throws');
});

test('heartbeat: started with ChartBridge (last), stopped with it, and on /diag; the Legion feed unchanged', () => {
  const start = between(main, 'public static bool Start()', 'public static void Stop()');
  assert.match(start, /ChartBridgeTicks\.Start\(\);[^\n]*\n\s*ChartBridgeHeartbeat\.Start\(\);/, 'once the listener and the data side started');
  assert.match(start, /accountTimer = null; pollTimer = null; htfTimer = null;\s*ChartBridgeHeartbeat\.Stop\(\);/, 'a failed start stops it');
  assert.match(between(main, 'ChartBridgeClock.Stop();', 'lock (Books) Books.Clear();'), /^\s*ChartBridgeHeartbeat\.Stop\(\);/m, 'ChartBridgeServer.Stop stops it');
  assert.match(main, /b\.Append\(",\\"legion\\":"\)\.Append\(ChartBridgeLegion\.DiagJson\(\)\);\s*b\.Append\(",\\"heartbeat\\":"\)\.Append\(ChartBridgeHeartbeat\.DiagJson\(\)\);/);
  const diag = between(hb, 'public static string DiagJson()', null);
  for (const k of ['on', 'path', 'everySec', 'running', 'lastWrite', 'lastError', 'writes', 'failures']) assert.ok(diag.includes('\\"' + k + '\\":'), '/diag heartbeat has ' + k);
  assert.match(diag, /shown = configured == null \? "default" : file;/, '/diag never shows the default path (the Windows user name)');
  assert.ok(!/ChartBridgeHeartbeat/.test(read('nt8', 'ChartBridgeLegion.cs')), 'the Legion feed does not carry it');
});

test('heartbeat: never an order; C# 5 only; no em or en dashes; harnessed in check:orders', () => {
  assert.match(hb, /lock \(Sync\) timer = new System\.Threading\.Timer\(delegate \{ try \{ WriteNow\(\); \} catch \(Exception\) \{ \} \}, null, 0, EveryMs\);/, 'the first write at once, then every 60 s');
  for (const re of [/\.Submit\s*\(/, /\.CreateOrder\s*\(/, /\.Change\s*\(/, /\.Flatten\s*\(/, /\.Cancel\s*\(/, /ChartBridgeOrders\./, /\bOrderAction\./]) assert.ok(!re.test(hb), 'found ' + re);
  assert.ok(!/(^|[\s(=,+:?])\$"/m.test(hb), 'string interpolation');
  assert.ok(!/\?\.\w/.test(hb), 'null-conditional ?.');
  assert.ok(!/\bnameof\(/.test(hb), 'nameof');
  assert.ok(!/\{ get; \} =/.test(hb), 'auto-property initializers');
  assert.ok(!/\bout var\b/.test(hb), 'out var');
  for (const f of [['nt8', 'check', 'HeartbeatHarness.cs'], ['test', 'nt8-heartbeat.test.js']]) assert.doesNotMatch(read(...f), /[\u2013\u2014]/, f.join('/') + ': no em or en dashes');
  assert.doesNotMatch(between(raw, '// ------------------------------------------------------------------ 0.8.0: the heartbeat file', '// ------------------------------------------------------------------ end of the heartbeat file'), /[\u2013\u2014]/);
  assert.match(read('nt8', 'check', 'orders.sh'), /check\/HeartbeatHarness\.cs/);
  assert.match(read('nt8', 'check', 'OrdersHarness.cs'), /Section\("heartbeat file \(0\.8\.0\)", HeartbeatHarness\.Run\)/);
  assert.match(read('nt8', 'PROTOCOL.md'), /### The heartbeat file \(0\.8\.0\)/);
});
