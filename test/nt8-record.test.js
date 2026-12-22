// ChartBridge 0.6.9 (Anthony 2026-10-24, Phase 2 of his stats suite): the order record, the decision id of a group entry and the
// 1 second bars ship, are compile-checked and harnessed, are documented, and change no order path (recording only).
const test = require('node:test');
const assert = require('node:assert');
const fs = require('fs');
const path = require('path');
const crypto = require('crypto');

const read = f => fs.readFileSync(path.join(__dirname, '..', 'nt8', f), 'utf8');
const body = (src, start) => { const i = src.indexOf(start); assert.ok(i >= 0, start); let d = 0, j = src.indexOf('{', i); for (let k = j; k < src.length; k++) { if (src[k] === '{') d++; else if (src[k] === '}' && --d === 0) return src.slice(i, k + 1); } return src.slice(i); };

test('0.6.9: the order record ships with the add-on, is compile-checked and harnessed, and never touches an order', () => {
  assert.ok(JSON.parse(read('install-files.json')).addons.includes('nt8/ChartBridgeOrderRecord.cs'));
  for (const f of ['check/check.sh', 'check/orders.sh']) assert.match(read(f), /ChartBridgeStrategies\.cs ChartBridgeOrderRecord\.cs ChartBridgeGroups\.cs ChartBridgeStops\.cs check\/Nt8Stubs\.cs/);
  assert.match(read('check/orders.sh'), /check\/RecordHarness\.cs/);
  assert.match(read('check/OrdersHarness.cs'), /Section\("order record \(0\.6\.9\)", RecordHarness\.Run\)/);
  const src = read('ChartBridgeOrderRecord.cs');
  assert.doesNotMatch(src, /\.(Submit|Change|Cancel|Flatten|CreateOrder)\(/);
  assert.match(src, /"\/api\/order-events"/);
  const observe = body(src, 'public static void Observe(');
  assert.doesNotMatch(observe, /File\.|Flush\(|Save|EventJson\(|WebRequest/, 'the event thread only enqueues');
  assert.match(src, /public static int Cap = 20000;/);
  assert.match(src, /if \(code == 404\)[\s\S]{0,1200}noDeskUntil = ChartBridgeTime\.NowUtcMs\(\) \+ NoDeskRetryMs;/, 'a 404 keeps the events and offers them again');
  const cb = read('ChartBridge.cs');
  assert.match(cb, /try \{ ChartBridgeOrders\.OnOrderUpdate\(a, e\); \} catch[^\n]*\n\s*try \{ ChartBridgeStops\.Observe\(a, e\); \} catch[^\n]*\n\s*try \{ ChartBridgeOrderRecord\.Observe\(a, e\); \} catch/, 'after the order path and the stop record, never in their way');
  assert.match(cb, /else if \(ChartBridgeOrderRecord\.ReadConfig\(key, val\)\) \{ \}/);
  assert.match(cb, /b\.Append\(",\\"orderRecord\\":"\)\.Append\(ChartBridgeOrderRecord\.DiagJson\(\)\);/);
  assert.match(cb, /try \{ ChartBridgeOrderRecord\.Flush\(\); \} catch \(Exception\) \{ \} try \{ ChartBridgeDecisions\.SaveIfDirty\(\); \} catch \(Exception\) \{ \}/, 'decisions.txt saved by the account timer itself (postOrders off too)');
  assert.doesNotMatch(observe, /RemoveAt\(|PendingList/, 'the event thread never moves the waiting lines');
  assert.match(src, /\.Append\(",\\"nt_order_id\\":"\)/);
});

test('0.6.9: recording only: the order files and the stop record are the 0.6.8 files, byte for byte (while ChartBridge is 0.6.9)', () => {
  if (!/public const string Version = "0\.6\.9";/.test(read('ChartBridge.cs'))) return;   // a later release may change them
  const want = {
    'ChartBridgeStops.cs': 'f2d74c58a904a5ba448ca5ebceb05f25b01d55642ddfdf1323b0c7dbf95f5d3c',
    // ChartBridgeOrders.cs: changed for 0.6.10 (the Placing mark, Sunday 11-01 item 10); the record code in it is untouched
    'ChartBridgeCopier.cs': 'dc9ee92ee64c98effc74cc4aa6cc4f5965ba50746c5fbd2c48b795334decaceb',
    'ChartBridgeBot.cs': '33ca2af1f1867f14ab188f659ad63210933801b62c951234255972111fef84b1',
    'ChartBridgeAgents.cs': 'e8d50518b699546240e3ab570168e1bb82edd2960951f1cda98d020ee5d5ecf2',
    'ChartBridgeStrategies.cs': '588a308895185587f795276a0479d41c9ebc1843bd53ad6d7c06c8aa935d386a',
    'ChartBridgeMerge.cs': '7aa31e37d38c1875eb236e1575d20f49ed31c1e2c08fc9d265d5aa7e0a32952c',
  };
  for (const [f, h] of Object.entries(want)) assert.strictEqual(crypto.createHash('sha256').update(read(f).replace(/\r/g, '')).digest('hex'), h, f + ' is the 0.6.8 file');
});

test('0.6.10: the files this release does not touch are still the 0.6.8 files, byte for byte (while ChartBridge is 0.6.10)', () => {
  if (!/public const string Version = "0\.6\.10";/.test(read('ChartBridge.cs'))) return;   // a later release may change them
  // 0.6.10 changed ChartBridgeOrders.cs (the Placing mark), ChartBridgeCopier.cs and ChartBridgeAgents.cs (the account lifecycle);
  // the order record code is untouched (the 0.6.9 guards above still hold)
  const want = {
    'ChartBridgeStops.cs': 'f2d74c58a904a5ba448ca5ebceb05f25b01d55642ddfdf1323b0c7dbf95f5d3c',
    'ChartBridgeBot.cs': '33ca2af1f1867f14ab188f659ad63210933801b62c951234255972111fef84b1',
    /* ChartBridgeStrategies.cs: the next build changes it (the bar trail), before its version is bumped */
    'ChartBridgeMerge.cs': '7aa31e37d38c1875eb236e1575d20f49ed31c1e2c08fc9d265d5aa7e0a32952c',
  };
  for (const [f, h] of Object.entries(want)) assert.strictEqual(crypto.createHash('sha256').update(read(f).replace(/\r/g, '')).digest('hex'), h, f + ' is the 0.6.8 file');
});

test('0.6.11: the add-on files this release does not touch are the 0.6.10 files, byte for byte (while ChartBridge is 0.6.11)', () => {
  if (!/public const string Version = "0\.6\.11";/.test(read('ChartBridge.cs'))) return;   // a later release may change them
  // 0.6.11 changed ChartBridge.cs (the version, the trade's time to the bar trail, its feed drop), ChartBridgeOrders.cs and
  // ChartBridgeStrategies.cs (the bar trail) and ChartBridgeBars.cs (the narrower 1 second request); every other add-on file is
  // the one Anthony compiled for 0.6.10
  const want = {
    'ChartBridgeAccounts.cs': 'fafc11f2257267a41d26863401261f92c8468d260de4d144a3b2d00b787e01ad',
    'ChartBridgeAgents.cs': '87f8f18b0f806ec3693aae385ec4228659df0bf8e93a267e4db871084d766e73',
    'ChartBridgeBot.cs': '33ca2af1f1867f14ab188f659ad63210933801b62c951234255972111fef84b1',
    'ChartBridgeCopier.cs': 'bb90a637610b3b56236c6cfba014c1a1db40110f2b821bbeecf7778f2f4e6e49',
    'ChartBridgeGroups.cs': '95baae61b5c8d135d0a1b84e5a0c7fd13e63ff936d22da76170259bc2e4610ff',
    'ChartBridgeMerge.cs': '7aa31e37d38c1875eb236e1575d20f49ed31c1e2c08fc9d265d5aa7e0a32952c',
    'ChartBridgeOrderRecord.cs': 'de33b77a1d774d2ce8d11a5f3a8e927f1ff085c7d8f47259ff6a542d18ccc1f1',
    'ChartBridgePin.cs': '8c6b28abf30cc716b7175fa3c1fd4e1cb9ca0c9407a19a03357830028481e3eb',
    'ChartBridgeStops.cs': 'f2d74c58a904a5ba448ca5ebceb05f25b01d55642ddfdf1323b0c7dbf95f5d3c',
    'ChartBridgeTape.cs': 'b5150cf7dbea2244da11d49511d163b4666a2403b9e21ebd10ea44a25da87fd1',
    'ChartBridgeTicks.cs': '83d962030e993e40280de8a8348da87baafdc661b56b9091da0e46137152cabe',
    'ChartBridgeV3.cs': '4ea9774ee3d30e619d1b849965b68565c24eed8f276194deaf93ee23242261dc',
  };
  const addons = JSON.parse(read('install-files.json')).addons.map(f => f.replace(/^nt8\//, ''));
  assert.deepStrictEqual(addons.filter(f => !want[f]).sort(), ['ChartBridge.cs', 'ChartBridgeBars.cs', 'ChartBridgeOrders.cs', 'ChartBridgeStrategies.cs'], 'every add-on file is checked or named as changed');
  for (const [f, h] of Object.entries(want)) assert.strictEqual(crypto.createHash('sha256').update(read(f).replace(/\r/g, '')).digest('hex'), h, f + ' is the 0.6.10 file');
});

test('0.6.12: the add-on files this release does not touch are the 0.6.11 files, byte for byte (while ChartBridge is 0.6.12)', () => {
  if (!/public const string Version = "0\.6\.12";/.test(read('ChartBridge.cs'))) return;   // a later release may change them
  // 0.6.12 changed ChartBridge.cs (the version, an execution handed to the Order Strategies) and ChartBridgeStrategies.cs (a fill's
  // session from its own execution, session: only for a bar trail); every other add-on file is the one Anthony compiled for 0.6.11
  const want = {
    'ChartBridgeAccounts.cs': 'fafc11f2257267a41d26863401261f92c8468d260de4d144a3b2d00b787e01ad',
    'ChartBridgeAgents.cs': '87f8f18b0f806ec3693aae385ec4228659df0bf8e93a267e4db871084d766e73',
    'ChartBridgeBars.cs': 'f214ccf22eccee42168bc5efc2b09215fbddba48fd2c660e52a1f7831595b91f',
    'ChartBridgeBot.cs': '33ca2af1f1867f14ab188f659ad63210933801b62c951234255972111fef84b1',
    'ChartBridgeCopier.cs': 'bb90a637610b3b56236c6cfba014c1a1db40110f2b821bbeecf7778f2f4e6e49',
    'ChartBridgeGroups.cs': '95baae61b5c8d135d0a1b84e5a0c7fd13e63ff936d22da76170259bc2e4610ff',
    'ChartBridgeMerge.cs': '7aa31e37d38c1875eb236e1575d20f49ed31c1e2c08fc9d265d5aa7e0a32952c',
    'ChartBridgeOrderRecord.cs': 'de33b77a1d774d2ce8d11a5f3a8e927f1ff085c7d8f47259ff6a542d18ccc1f1',
    'ChartBridgeOrders.cs': 'e1baf6f7237c5b0ce32cc3abdd6a227b3f98344aa44f94e3f49bc72841b291ac',
    'ChartBridgePin.cs': '8c6b28abf30cc716b7175fa3c1fd4e1cb9ca0c9407a19a03357830028481e3eb',
    'ChartBridgeStops.cs': 'f2d74c58a904a5ba448ca5ebceb05f25b01d55642ddfdf1323b0c7dbf95f5d3c',
    'ChartBridgeTape.cs': 'b5150cf7dbea2244da11d49511d163b4666a2403b9e21ebd10ea44a25da87fd1',
    'ChartBridgeTicks.cs': '83d962030e993e40280de8a8348da87baafdc661b56b9091da0e46137152cabe',
    'ChartBridgeV3.cs': '4ea9774ee3d30e619d1b849965b68565c24eed8f276194deaf93ee23242261dc',
  };
  const addons = JSON.parse(read('install-files.json')).addons.map(f => f.replace(/^nt8\//, ''));
  assert.deepStrictEqual(addons.filter(f => !want[f]).sort(), ['ChartBridge.cs', 'ChartBridgeStrategies.cs'], 'every add-on file is checked or named as changed');
  for (const [f, h] of Object.entries(want)) assert.strictEqual(crypto.createHash('sha256').update(read(f).replace(/\r/g, '')).digest('hex'), h, f + ' is the 0.6.11 file');
});

test('0.6.13: the add-on files this release does not touch are the 0.6.12 files, byte for byte (while ChartBridge is 0.6.13)', () => {
  if (!/public const string Version = "0\.6\.13";/.test(read('ChartBridge.cs'))) return;   // a later release may change them
  // 0.6.13 changed ChartBridge.cs (the version, the gate asks BarsTicket.MayStart before a request goes out), ChartBridgeBars.cs
  // (BarsTicket.MayStart and NotStarted) and ChartBridgeTicks.cs (the morning catch-up before 09:15, the raw deleted once packed);
  // every other add-on file is the one Anthony compiled for 0.6.12 (hashes from main 06af027)
  const want = {
    'ChartBridgeAccounts.cs': 'fafc11f2257267a41d26863401261f92c8468d260de4d144a3b2d00b787e01ad',
    'ChartBridgeAgents.cs': '87f8f18b0f806ec3693aae385ec4228659df0bf8e93a267e4db871084d766e73',
    'ChartBridgeBot.cs': '33ca2af1f1867f14ab188f659ad63210933801b62c951234255972111fef84b1',
    'ChartBridgeCopier.cs': 'bb90a637610b3b56236c6cfba014c1a1db40110f2b821bbeecf7778f2f4e6e49',
    'ChartBridgeGroups.cs': '95baae61b5c8d135d0a1b84e5a0c7fd13e63ff936d22da76170259bc2e4610ff',
    'ChartBridgeMerge.cs': '7aa31e37d38c1875eb236e1575d20f49ed31c1e2c08fc9d265d5aa7e0a32952c',
    'ChartBridgeOrderRecord.cs': 'de33b77a1d774d2ce8d11a5f3a8e927f1ff085c7d8f47259ff6a542d18ccc1f1',
    'ChartBridgeOrders.cs': 'e1baf6f7237c5b0ce32cc3abdd6a227b3f98344aa44f94e3f49bc72841b291ac',
    'ChartBridgePin.cs': '8c6b28abf30cc716b7175fa3c1fd4e1cb9ca0c9407a19a03357830028481e3eb',
    'ChartBridgeStops.cs': 'f2d74c58a904a5ba448ca5ebceb05f25b01d55642ddfdf1323b0c7dbf95f5d3c',
    'ChartBridgeStrategies.cs': '968179e96aa887424b9df26148f8ae65bc3c60238f6f9de90f238e7781ab9193',
    'ChartBridgeTape.cs': 'b5150cf7dbea2244da11d49511d163b4666a2403b9e21ebd10ea44a25da87fd1',
    'ChartBridgeV3.cs': '4ea9774ee3d30e619d1b849965b68565c24eed8f276194deaf93ee23242261dc',
  };
  const addons = JSON.parse(read('install-files.json')).addons.map(f => f.replace(/^nt8\//, ''));
  assert.deepStrictEqual(addons.filter(f => !want[f]).sort(), ['ChartBridge.cs', 'ChartBridgeBars.cs', 'ChartBridgeTicks.cs'], 'every add-on file is checked or named as changed');
  for (const [f, h] of Object.entries(want)) assert.strictEqual(crypto.createHash('sha256').update(read(f).replace(/\r/g, '')).digest('hex'), h, f + ' is the 0.6.12 file');
});

test('0.6.14: the add-on files this release does not touch are the 0.6.13 files, byte for byte (while ChartBridge is 0.6.14)', () => {
  if (!/public const string Version = "0\.6\.14";/.test(read('ChartBridge.cs'))) return;   // a later release may change them
  // 0.6.14 changed ChartBridge.cs (the version) and ChartBridgeTicks.cs (the tick day check rule, Anthony 2026-11-03); every other
  // add-on file is the one compiled for 0.6.13 (hashes from main 37b3a91)
  const want = {
    'ChartBridgeAccounts.cs': 'fafc11f2257267a41d26863401261f92c8468d260de4d144a3b2d00b787e01ad',
    'ChartBridgeAgents.cs': '87f8f18b0f806ec3693aae385ec4228659df0bf8e93a267e4db871084d766e73',
    'ChartBridgeBars.cs': 'a0bea9224dac8e2fb2dc33664d4e74159cde7c3a3f888bdfe6c92ea42b99fc9a',
    'ChartBridgeBot.cs': '33ca2af1f1867f14ab188f659ad63210933801b62c951234255972111fef84b1',
    'ChartBridgeCopier.cs': 'bb90a637610b3b56236c6cfba014c1a1db40110f2b821bbeecf7778f2f4e6e49',
    'ChartBridgeGroups.cs': '95baae61b5c8d135d0a1b84e5a0c7fd13e63ff936d22da76170259bc2e4610ff',
    'ChartBridgeMerge.cs': '7aa31e37d38c1875eb236e1575d20f49ed31c1e2c08fc9d265d5aa7e0a32952c',
    'ChartBridgeOrderRecord.cs': 'de33b77a1d774d2ce8d11a5f3a8e927f1ff085c7d8f47259ff6a542d18ccc1f1',
    'ChartBridgeOrders.cs': 'e1baf6f7237c5b0ce32cc3abdd6a227b3f98344aa44f94e3f49bc72841b291ac',
    'ChartBridgePin.cs': '8c6b28abf30cc716b7175fa3c1fd4e1cb9ca0c9407a19a03357830028481e3eb',
    'ChartBridgeStops.cs': 'f2d74c58a904a5ba448ca5ebceb05f25b01d55642ddfdf1323b0c7dbf95f5d3c',
    'ChartBridgeStrategies.cs': '968179e96aa887424b9df26148f8ae65bc3c60238f6f9de90f238e7781ab9193',
    'ChartBridgeTape.cs': 'b5150cf7dbea2244da11d49511d163b4666a2403b9e21ebd10ea44a25da87fd1',
    'ChartBridgeV3.cs': '4ea9774ee3d30e619d1b849965b68565c24eed8f276194deaf93ee23242261dc',
  };
  const addons = JSON.parse(read('install-files.json')).addons.map(f => f.replace(/^nt8\//, ''));
  assert.deepStrictEqual(addons.filter(f => !want[f]).sort(), ['ChartBridge.cs', 'ChartBridgeTicks.cs'], 'every add-on file is checked or named as changed');
  for (const [f, h] of Object.entries(want)) assert.strictEqual(crypto.createHash('sha256').update(read(f).replace(/\r/g, '')).digest('hex'), h, f + ' is the 0.6.13 file');
});

test('0.6.15: the add-on files this release does not touch are the 0.6.14 files, byte for byte; ChartBridge.cs and ChartBridgeTicks.cs change only in comments and the version (while ChartBridge is 0.6.15)', () => {
  if (!/public const string Version = "0\.6\.15";/.test(read('ChartBridge.cs'))) return;   // a later release may change them
  // 0.6.15 (Anthony 2026-11-03: everything is built from the ticks) retires the 1 second pull in ChartBridgeBars.cs; ChartBridge.cs
  // changes only its version and comments, ChartBridgeTicks.cs only comments (the tick capture and its final pull are the 0.6.14
  // code); every other add-on file, the whole order path among them, is the one compiled for 0.6.14 (hashes from main 91222fb)
  const want = {
    'ChartBridgeAccounts.cs': 'fafc11f2257267a41d26863401261f92c8468d260de4d144a3b2d00b787e01ad',
    'ChartBridgeAgents.cs': '87f8f18b0f806ec3693aae385ec4228659df0bf8e93a267e4db871084d766e73',
    'ChartBridgeBot.cs': '33ca2af1f1867f14ab188f659ad63210933801b62c951234255972111fef84b1',
    'ChartBridgeCopier.cs': 'bb90a637610b3b56236c6cfba014c1a1db40110f2b821bbeecf7778f2f4e6e49',
    'ChartBridgeGroups.cs': '95baae61b5c8d135d0a1b84e5a0c7fd13e63ff936d22da76170259bc2e4610ff',
    'ChartBridgeMerge.cs': '7aa31e37d38c1875eb236e1575d20f49ed31c1e2c08fc9d265d5aa7e0a32952c',
    'ChartBridgeOrderRecord.cs': 'de33b77a1d774d2ce8d11a5f3a8e927f1ff085c7d8f47259ff6a542d18ccc1f1',
    'ChartBridgeOrders.cs': 'e1baf6f7237c5b0ce32cc3abdd6a227b3f98344aa44f94e3f49bc72841b291ac',
    'ChartBridgePin.cs': '8c6b28abf30cc716b7175fa3c1fd4e1cb9ca0c9407a19a03357830028481e3eb',
    'ChartBridgeStops.cs': 'f2d74c58a904a5ba448ca5ebceb05f25b01d55642ddfdf1323b0c7dbf95f5d3c',
    'ChartBridgeStrategies.cs': '968179e96aa887424b9df26148f8ae65bc3c60238f6f9de90f238e7781ab9193',
    'ChartBridgeTape.cs': 'b5150cf7dbea2244da11d49511d163b4666a2403b9e21ebd10ea44a25da87fd1',
    'ChartBridgeV3.cs': '4ea9774ee3d30e619d1b849965b68565c24eed8f276194deaf93ee23242261dc',
  };
  // the code lines only (comment lines and trailing comments left out, the version emptied), as nt8-ticks.test.js strips them
  const codeOnly = src => src.replace(/\r/g, '').split('\n').map(l => l.replace(/^\s*\/\/.*$/, '').replace(/([;{})])\s*\/\/.*$/, '$1').replace(/\s+$/, '')).filter(l => l.length > 0).join('\n')
    .replace(/public const string Version = "[0-9.]+";/, 'public const string Version = "";');
  const code = {
    'ChartBridge.cs': 'd99231ee25cfe0a56d2ae1e9c71eb7976ba5badb07d71b669dd532d832c7804d',
    'ChartBridgeTicks.cs': '776a93d3cc8b5c21dae588307b2e1d00e8a303c9902cb6f1b9a7447f91cbf16f',
  };
  const addons = JSON.parse(read('install-files.json')).addons.map(f => f.replace(/^nt8\//, ''));
  assert.deepStrictEqual(addons.filter(f => !want[f] && !code[f]).sort(), ['ChartBridgeBars.cs'], 'every add-on file is checked or named as changed');
  for (const [f, h] of Object.entries(want)) assert.strictEqual(crypto.createHash('sha256').update(read(f).replace(/\r/g, '')).digest('hex'), h, f + ' is the 0.6.14 file');
  for (const [f, h] of Object.entries(code)) assert.strictEqual(crypto.createHash('sha256').update(codeOnly(read(f))).digest('hex'), h, f + ': the 0.6.14 code (comments and the version only changed)');
});

test('0.6.16: prop accounts: every add-on file but ChartBridge.cs, ChartBridgeAccounts.cs and ChartBridgeAgents.cs is the 0.6.15 file, byte for byte, the order path among them; the order, group, copier, bot, strategy and merge harnesses too (while ChartBridge is 0.6.16)', () => {
  if (!/public const string Version = "0\.6\.16";/.test(read('ChartBridge.cs'))) return;   // a later release may change them
  // 0.6.16 (Anthony 2026-11-10 and 2026-11-11: agents trade the prop accounts) touches the config reader and the files helper
  // (ChartBridge.cs), the reset's one exception and the accounts message (ChartBridgeAccounts.cs) and the agent's saved Auto
  // (ChartBridgeAgents.cs). The order path (ChartBridgeOrders.cs), groups, the copier, the bot, strategies and Merge are the
  // files compiled for 0.6.15 (hashes from main 70a95bb), so no manual order, hotkey, group entry, copied order or bot order
  // can behave differently.
  const want = {
    'ChartBridgeBars.cs': '7a9de59769499d804767461f67f8442c7a44a04b8b8bfae8cf6f4879b5186664',
    'ChartBridgeBot.cs': '33ca2af1f1867f14ab188f659ad63210933801b62c951234255972111fef84b1',
    'ChartBridgeCopier.cs': 'bb90a637610b3b56236c6cfba014c1a1db40110f2b821bbeecf7778f2f4e6e49',
    'ChartBridgeGroups.cs': '95baae61b5c8d135d0a1b84e5a0c7fd13e63ff936d22da76170259bc2e4610ff',
    'ChartBridgeMerge.cs': '7aa31e37d38c1875eb236e1575d20f49ed31c1e2c08fc9d265d5aa7e0a32952c',
    'ChartBridgeOrderRecord.cs': 'de33b77a1d774d2ce8d11a5f3a8e927f1ff085c7d8f47259ff6a542d18ccc1f1',
    'ChartBridgeOrders.cs': 'e1baf6f7237c5b0ce32cc3abdd6a227b3f98344aa44f94e3f49bc72841b291ac',
    'ChartBridgePin.cs': '8c6b28abf30cc716b7175fa3c1fd4e1cb9ca0c9407a19a03357830028481e3eb',
    'ChartBridgeStops.cs': 'f2d74c58a904a5ba448ca5ebceb05f25b01d55642ddfdf1323b0c7dbf95f5d3c',
    'ChartBridgeStrategies.cs': '968179e96aa887424b9df26148f8ae65bc3c60238f6f9de90f238e7781ab9193',
    'ChartBridgeTape.cs': 'b5150cf7dbea2244da11d49511d163b4666a2403b9e21ebd10ea44a25da87fd1',
    'ChartBridgeTicks.cs': 'def1e998f0e49dda1287d5422a6375ea8152646f62e86bc0c34d34b219cb7851',
    'ChartBridgeV3.cs': '4ea9774ee3d30e619d1b849965b68565c24eed8f276194deaf93ee23242261dc',
  };
  const addons = JSON.parse(read('install-files.json')).addons.map(f => f.replace(/^nt8\//, ''));
  assert.deepStrictEqual(addons.filter(f => !want[f]).sort(), ['ChartBridge.cs', 'ChartBridgeAccounts.cs', 'ChartBridgeAgents.cs'], 'every add-on file is checked or named as changed');
  for (const [f, h] of Object.entries(want)) assert.strictEqual(crypto.createHash('sha256').update(read(f).replace(/\r/g, '')).digest('hex'), h, f + ' is the 0.6.15 file');
  // the harnesses the plan names stay as they were: the existing order and group checks pass unchanged
  const harness = {
    'check/OrdersHarness.cs': '9467dda85c9cf43848d34ccc9c7d8482df41eaabe38b75e1e2511651c032c807',
    'check/GroupsHarness.cs': 'c9b37698b0c2643a28545b0631d2f820558f06bd8994056d8a10cce08c97a27a',
    'check/CopierHarness.cs': 'a14a4b5d06029af0932b53bc5e288c23d38ede2ba2e38577955b19435d1b74da',
    'check/BotHarness.cs': '3c386b128226e817f8c88e17174c6ff64a8826e86878cb4b07908cf78872487d',
    'check/StrategiesHarness.cs': '735be80f3fe11fba6ad72bab5efc115ef1b78bca13025374990c3c3f5fd428cf',
    'check/MergeHarness.cs': '23af52cfc7de7310e70a521fedb190180a8ef28710ad97d66970d52053c3c3cf',
    'check/IntegrationHarness.cs': '1bdca6796709285b9252d0929f66a5cd9216765c2aff6001dca61b68d7d38c96',
    'check/Nt8Stubs.cs': 'e5aa806364ceb7470d845238e6ee3adc552525f4171784be5caeaa46569777c1',
  };
  for (const [f, h] of Object.entries(harness)) assert.strictEqual(crypto.createHash('sha256').update(read(f).replace(/\r/g, '')).digest('hex'), h, f + ' is the 0.6.15 file');
});

test('0.6.17: Kill all for the prop accounts: every add-on file but ChartBridge.cs (its version) and ChartBridgeAgents.cs is the 0.6.16 file, byte for byte, the order path among them; the order, group, copier, bot, strategy and merge harnesses too (while ChartBridge is 0.6.17)', () => {
  if (!/public const string Version = "0\.6\.17";/.test(read('ChartBridge.cs'))) return;   // a later release may change them
  // 0.6.17 adds one page message to the agent channel (ChartBridgeAgents.cs): its flatten is the agent's own, as the flat
  // time's. The order path (ChartBridgeOrders.cs), the accounts and the reset (ChartBridgeAccounts.cs), groups, the copier, the
  // bot, strategies and Merge are the files compiled for 0.6.16.
  const want = {
    'ChartBridgeAccounts.cs': 'a4a777575ab85bb10de21e9da32b7d785e6d5b17e1484ec280e41baab7d22da3',
    'ChartBridgeBars.cs': '7a9de59769499d804767461f67f8442c7a44a04b8b8bfae8cf6f4879b5186664',
    'ChartBridgeBot.cs': '33ca2af1f1867f14ab188f659ad63210933801b62c951234255972111fef84b1',
    'ChartBridgeCopier.cs': 'bb90a637610b3b56236c6cfba014c1a1db40110f2b821bbeecf7778f2f4e6e49',
    'ChartBridgeGroups.cs': '95baae61b5c8d135d0a1b84e5a0c7fd13e63ff936d22da76170259bc2e4610ff',
    'ChartBridgeMerge.cs': '7aa31e37d38c1875eb236e1575d20f49ed31c1e2c08fc9d265d5aa7e0a32952c',
    'ChartBridgeOrderRecord.cs': 'de33b77a1d774d2ce8d11a5f3a8e927f1ff085c7d8f47259ff6a542d18ccc1f1',
    'ChartBridgeOrders.cs': 'e1baf6f7237c5b0ce32cc3abdd6a227b3f98344aa44f94e3f49bc72841b291ac',
    'ChartBridgePin.cs': '8c6b28abf30cc716b7175fa3c1fd4e1cb9ca0c9407a19a03357830028481e3eb',
    'ChartBridgeStops.cs': 'f2d74c58a904a5ba448ca5ebceb05f25b01d55642ddfdf1323b0c7dbf95f5d3c',
    'ChartBridgeStrategies.cs': '968179e96aa887424b9df26148f8ae65bc3c60238f6f9de90f238e7781ab9193',
    'ChartBridgeTape.cs': 'b5150cf7dbea2244da11d49511d163b4666a2403b9e21ebd10ea44a25da87fd1',
    'ChartBridgeTicks.cs': 'def1e998f0e49dda1287d5422a6375ea8152646f62e86bc0c34d34b219cb7851',
    'ChartBridgeV3.cs': '4ea9774ee3d30e619d1b849965b68565c24eed8f276194deaf93ee23242261dc',
  };
  const addons = JSON.parse(read('install-files.json')).addons.map(f => f.replace(/^nt8\//, ''));
  assert.deepStrictEqual(addons.filter(f => !want[f]).sort(), ['ChartBridge.cs', 'ChartBridgeAgents.cs'], 'every add-on file is checked or named as changed');
  for (const [f, h] of Object.entries(want)) assert.strictEqual(crypto.createHash('sha256').update(read(f).replace(/\r/g, '')).digest('hex'), h, f + ' is the 0.6.16 file');
  const codeOnly = src => src.replace(/\r/g, '').split('\n').map(l => l.replace(/^\s*\/\/.*$/, '').replace(/([;{})])\s*\/\/.*$/, '$1').replace(/\s+$/, '')).filter(l => l.length > 0).join('\n')
    .replace(/public const string Version = "[0-9.]+";/, 'public const string Version = "";');
  assert.strictEqual(crypto.createHash('sha256').update(codeOnly(read('ChartBridge.cs'))).digest('hex'), '23d9603f53f0e3dd79af59b20560b2a361230ee2c3f147528a762413481311ba', 'ChartBridge.cs: the 0.6.16 code (the version and its comment only changed)');
  const harness = {
    'check/OrdersHarness.cs': '9467dda85c9cf43848d34ccc9c7d8482df41eaabe38b75e1e2511651c032c807',
    'check/GroupsHarness.cs': 'c9b37698b0c2643a28545b0631d2f820558f06bd8994056d8a10cce08c97a27a',
    'check/CopierHarness.cs': 'a14a4b5d06029af0932b53bc5e288c23d38ede2ba2e38577955b19435d1b74da',
    'check/BotHarness.cs': '3c386b128226e817f8c88e17174c6ff64a8826e86878cb4b07908cf78872487d',
    'check/StrategiesHarness.cs': '735be80f3fe11fba6ad72bab5efc115ef1b78bca13025374990c3c3f5fd428cf',
    'check/MergeHarness.cs': '23af52cfc7de7310e70a521fedb190180a8ef28710ad97d66970d52053c3c3cf',
    'check/IntegrationHarness.cs': '1bdca6796709285b9252d0929f66a5cd9216765c2aff6001dca61b68d7d38c96',
    'check/Nt8Stubs.cs': 'e5aa806364ceb7470d845238e6ee3adc552525f4171784be5caeaa46569777c1',
  };
  for (const [f, h] of Object.entries(harness)) assert.strictEqual(crypto.createHash('sha256').update(read(f).replace(/\r/g, '')).digest('hex'), h, f + ' is the 0.6.16 file');
});

test('0.6.18: entry rules per trader: ChartBridgeOrders.cs differs from 0.6.17 in exactly two lines, the two that ask the agent\'s rules; every other add-on file but ChartBridge.cs (its version) and ChartBridgeAgents.cs is the 0.6.17 file byte for byte (while ChartBridge is 0.6.18)', () => {
  if (!/public const string Version = "0\.6\.18";/.test(read('ChartBridge.cs'))) return;   // a later release may change them
  const sha = t => crypto.createHash('sha256').update(t).digest('hex');
  const want = {
    'ChartBridgeAccounts.cs': 'a4a777575ab85bb10de21e9da32b7d785e6d5b17e1484ec280e41baab7d22da3',
    'ChartBridgeBars.cs': '7a9de59769499d804767461f67f8442c7a44a04b8b8bfae8cf6f4879b5186664',
    'ChartBridgeBot.cs': '33ca2af1f1867f14ab188f659ad63210933801b62c951234255972111fef84b1',
    'ChartBridgeCopier.cs': 'bb90a637610b3b56236c6cfba014c1a1db40110f2b821bbeecf7778f2f4e6e49',
    'ChartBridgeGroups.cs': '95baae61b5c8d135d0a1b84e5a0c7fd13e63ff936d22da76170259bc2e4610ff',
    'ChartBridgeMerge.cs': '7aa31e37d38c1875eb236e1575d20f49ed31c1e2c08fc9d265d5aa7e0a32952c',
    'ChartBridgeOrderRecord.cs': 'de33b77a1d774d2ce8d11a5f3a8e927f1ff085c7d8f47259ff6a542d18ccc1f1',
    'ChartBridgePin.cs': '8c6b28abf30cc716b7175fa3c1fd4e1cb9ca0c9407a19a03357830028481e3eb',
    'ChartBridgeStops.cs': 'f2d74c58a904a5ba448ca5ebceb05f25b01d55642ddfdf1323b0c7dbf95f5d3c',
    'ChartBridgeStrategies.cs': '968179e96aa887424b9df26148f8ae65bc3c60238f6f9de90f238e7781ab9193',
    'ChartBridgeTape.cs': 'b5150cf7dbea2244da11d49511d163b4666a2403b9e21ebd10ea44a25da87fd1',
    'ChartBridgeTicks.cs': 'def1e998f0e49dda1287d5422a6375ea8152646f62e86bc0c34d34b219cb7851',
    'ChartBridgeV3.cs': '4ea9774ee3d30e619d1b849965b68565c24eed8f276194deaf93ee23242261dc',
  };
  const addons = JSON.parse(read('install-files.json')).addons.map(f => f.replace(/^nt8\//, ''));
  assert.deepStrictEqual(addons.filter(f => !want[f]).sort(), ['ChartBridge.cs', 'ChartBridgeAgents.cs', 'ChartBridgeOrders.cs'], 'every add-on file is checked or named as changed');
  for (const [f, h] of Object.entries(want)) assert.strictEqual(sha(read(f).replace(/\r/g, '')), h, f + ' is the 0.6.17 file');
  const codeOnly = src => src.replace(/\r/g, '').split('\n').map(l => l.replace(/^\s*\/\/.*$/, '').replace(/([;{})])\s*\/\/.*$/, '$1').replace(/\s+$/, '')).filter(l => l.length > 0).join('\n')
    .replace(/public const string Version = "[0-9.]+";/, 'public const string Version = "";');
  assert.strictEqual(sha(codeOnly(read('ChartBridge.cs'))), '23d9603f53f0e3dd79af59b20560b2a361230ee2c3f147528a762413481311ba', 'ChartBridge.cs: the 0.6.17 code (the version and its comment only changed)');
  // the order path: the two lines that refused every agent market entry and every agent entry with no target now ask the agent's
  // rules (ChartBridgeAgents.MayMarket, MayNoTarget); with those two lines left out the file is the 0.6.17 file
  const lines = read('ChartBridgeOrders.cs').replace(/\r/g, '').split('\n');
  const asks = lines.map((l, i) => (/ChartBridgeAgents\.May(Market|NoTarget)\(agent\)/.test(l) ? i : -1)).filter(i => i >= 0);
  assert.strictEqual(asks.length, 2, 'two lines ask the rules');
  assert.match(lines[asks[0]], /^\s*if \(agent != null && \(\(kind != "limit" && kind != "stopLimit" && !\(kind == "market" && ChartBridgeAgents\.MayMarket\(agent\)\)\) \|\| strategyBody != null \|\| bracketBody == null\)\) return "an agent's entry is a limit or a stop-limit with a stop and a target";/);
  assert.match(lines[asks[1]], /^\s*if \(agent != null && \(stopTicks < 1 \|\| \(targetTicks < 1 && !ChartBridgeAgents\.MayNoTarget\(agent\)\)\)\) return "every agent entry needs a stop and a target";/, 'a stop always');
  assert.strictEqual(sha(lines.filter((l, i) => !asks.includes(i)).join('\n')), 'fb1cfabc8a3e26c89f39a95514e3e642b5ae76eba585213b01fa11c944e9342a', 'ChartBridgeOrders.cs: every other line is the 0.6.17 line');
  const harness = {
    'check/OrdersHarness.cs': '9467dda85c9cf43848d34ccc9c7d8482df41eaabe38b75e1e2511651c032c807',
    'check/GroupsHarness.cs': 'c9b37698b0c2643a28545b0631d2f820558f06bd8994056d8a10cce08c97a27a',
    'check/CopierHarness.cs': 'a14a4b5d06029af0932b53bc5e288c23d38ede2ba2e38577955b19435d1b74da',
    'check/BotHarness.cs': '3c386b128226e817f8c88e17174c6ff64a8826e86878cb4b07908cf78872487d',
    'check/StrategiesHarness.cs': '735be80f3fe11fba6ad72bab5efc115ef1b78bca13025374990c3c3f5fd428cf',
    'check/MergeHarness.cs': '23af52cfc7de7310e70a521fedb190180a8ef28710ad97d66970d52053c3c3cf',
    'check/IntegrationHarness.cs': '1bdca6796709285b9252d0929f66a5cd9216765c2aff6001dca61b68d7d38c96',
    'check/Nt8Stubs.cs': 'e5aa806364ceb7470d845238e6ee3adc552525f4171784be5caeaa46569777c1',
  };
  for (const [f, h] of Object.entries(harness)) assert.strictEqual(sha(read(f).replace(/\r/g, '')), h, f + ' is the 0.6.17 file');
});

test('0.7.0: the spec runner\'s plan fields: every add-on file but ChartBridge.cs, ChartBridgeAgents.cs, ChartBridgeStrategies.cs and ChartBridgeOrders.cs is the 0.6.28 file byte for byte; the order path differs from 0.6.28 (as from 0.6.27) in exactly four lines, listed (while ChartBridge is 0.7.0)', () => {
  if (!/public const string Version = "0\.7\.0";/.test(read('ChartBridge.cs'))) return;   // a later release may change them
  const sha = t => crypto.createHash('sha256').update(t).digest('hex');
  const want = {
    'ChartBridgeAccounts.cs': '38322aaa361ae75af38b03fc47f3b6ac4e4088895bcedbeabe9944f9efa93d88',
    'ChartBridgeBars.cs': '7a9de59769499d804767461f67f8442c7a44a04b8b8bfae8cf6f4879b5186664',
    'ChartBridgeBot.cs': 'aab143da2f351ed1862a91606d3fed5c01a9d952db07aa411276cbea293dcd2a',
    'ChartBridgeCopier.cs': '72e1782b10e6689de51cd2f39535c0791347ec363ffbca6dcf0d6fd83fe00412',
    'ChartBridgeGroups.cs': '1138f5c1f86a3edcec6ca586c1d6589e1ad9f7e7f057a8910527a432cd4b5f94',
    'ChartBridgeMerge.cs': 'c760c7b875ea5a318270958711107ac26faff88503323808f93e59bc37e1261a',
    'ChartBridgeOrderRecord.cs': 'de33b77a1d774d2ce8d11a5f3a8e927f1ff085c7d8f47259ff6a542d18ccc1f1',
    'ChartBridgePin.cs': '8c6b28abf30cc716b7175fa3c1fd4e1cb9ca0c9407a19a03357830028481e3eb',
    'ChartBridgeStops.cs': 'f2d74c58a904a5ba448ca5ebceb05f25b01d55642ddfdf1323b0c7dbf95f5d3c',
    'ChartBridgeTape.cs': 'b5150cf7dbea2244da11d49511d163b4666a2403b9e21ebd10ea44a25da87fd1',
    'ChartBridgeTicks.cs': 'def1e998f0e49dda1287d5422a6375ea8152646f62e86bc0c34d34b219cb7851',
    'ChartBridgeV3.cs': '4ea9774ee3d30e619d1b849965b68565c24eed8f276194deaf93ee23242261dc',
  };
  const addons = JSON.parse(read('install-files.json')).addons.map(f => f.replace(/^nt8\//, ''));
  assert.deepStrictEqual(addons.filter(f => !want[f]).sort(), ['ChartBridge.cs', 'ChartBridgeAgents.cs', 'ChartBridgeOrders.cs', 'ChartBridgeStrategies.cs'], 'every add-on file is checked or named as changed');
  for (const [f, h] of Object.entries(want)) assert.strictEqual(sha(read(f).replace(/\r/g, '')), h, f + ' is the 0.6.28 file');
  // the order path: the agent's kind and body line (a stop by its rules; a bracket or ChartBridge's own strategy, never both),
  // two refusals of an agent-only or a trailing strategy, and the agent's name (" mx" with managed exits); every other line is 0.6.27's
  const lines = read('ChartBridgeOrders.cs').replace(/\r/g, '').split('\n');
  const mark = l => /ChartBridgeAgents\.MayStop\(agent\)|strat\.AgentOnly && agent == null|agent != null && \(strat\.TrailAfter|\(strat != null \? " mx" : ""\)/.test(l);
  const at = lines.map((l, i) => (mark(l) ? i : -1)).filter(i => i >= 0);
  assert.strictEqual(at.length, 4, 'four lines');
  assert.match(lines[at[0]], /^\s*if \(agent != null && \(\(kind != "limit" && kind != "stopLimit" && !\(kind == "market" && ChartBridgeAgents\.MayMarket\(agent\)\) && !\(kind == "stop" && ChartBridgeAgents\.MayStop\(agent\)\)\) \|\| \(strategyBody == null\) == \(bracketBody == null\)\)\) return "an agent's entry is a limit or a stop-limit with a stop and a target";/);
  assert.match(lines[at[1]], /^\s*if \(strat\.AgentOnly && agent == null\) return "t1Qty, t2Qty, firstBe, stopAt and the R levels go on an agent's plan only/);
  assert.match(lines[at[2]], /^\s*if \(agent != null && \(strat\.TrailAfter > 0 \|\| strat\.BarTrail > 0 \|\| strat\.StopLimit >= 0\)\) return "an agent's managed exits are the split, thirds and break-even only";/);
  assert.match(lines[at[3]], /^\s*if \(agent != null\) \{ name = "CB#" \+ tag \+ " ag:" \+ agent \+ " s" \+ stopTicks \+ " t" \+ targetTicks \+ \(strat != null \? " mx" : ""\); ChartBridgeAgents\.NotePlan\(tag, agentPlan\); \}/);
  assert.strictEqual(sha(lines.filter((l, i) => !at.includes(i)).join('\n')), '9ef02fd6bc3b03aabc8afb1041efd20de8ec717065bb09c948df4a4f503a3ad0', 'ChartBridgeOrders.cs: every other line is the 0.6.27 line');
});

test('0.7.1: the engine\'s bars for NQ, MNQ, ES and MES only, and the order-free check: every add-on file but ChartBridge.cs and ChartBridgeStrategies.cs is the 0.7.0 file byte for byte (while ChartBridge is 0.7.1)', () => {
  if (!/public const string Version = "0\.7\.1";/.test(read('ChartBridge.cs'))) return;   // a later release may change them
  const sha = t => crypto.createHash('sha256').update(t).digest('hex');
  const want = {
    'ChartBridgeAccounts.cs': '38322aaa361ae75af38b03fc47f3b6ac4e4088895bcedbeabe9944f9efa93d88',
    'ChartBridgeAgents.cs': 'b463f87a26c91943724deba575f125143d41810b1212e03f2d9b446cc992a821',
    'ChartBridgeBars.cs': '7a9de59769499d804767461f67f8442c7a44a04b8b8bfae8cf6f4879b5186664',
    'ChartBridgeBot.cs': 'aab143da2f351ed1862a91606d3fed5c01a9d952db07aa411276cbea293dcd2a',
    'ChartBridgeCopier.cs': '72e1782b10e6689de51cd2f39535c0791347ec363ffbca6dcf0d6fd83fe00412',
    'ChartBridgeGroups.cs': '1138f5c1f86a3edcec6ca586c1d6589e1ad9f7e7f057a8910527a432cd4b5f94',
    'ChartBridgeMerge.cs': 'c760c7b875ea5a318270958711107ac26faff88503323808f93e59bc37e1261a',
    'ChartBridgeOrderRecord.cs': 'de33b77a1d774d2ce8d11a5f3a8e927f1ff085c7d8f47259ff6a542d18ccc1f1',
    'ChartBridgeOrders.cs': '4e01b0f56f802dd9430d1689fb12cdcde3a5d886daf1d88f7971a986f5c09d16',
    'ChartBridgePin.cs': '8c6b28abf30cc716b7175fa3c1fd4e1cb9ca0c9407a19a03357830028481e3eb',
    'ChartBridgeStops.cs': 'f2d74c58a904a5ba448ca5ebceb05f25b01d55642ddfdf1323b0c7dbf95f5d3c',
    'ChartBridgeTape.cs': 'b5150cf7dbea2244da11d49511d163b4666a2403b9e21ebd10ea44a25da87fd1',
    'ChartBridgeTicks.cs': 'def1e998f0e49dda1287d5422a6375ea8152646f62e86bc0c34d34b219cb7851',
    'ChartBridgeV3.cs': '4ea9774ee3d30e619d1b849965b68565c24eed8f276194deaf93ee23242261dc',
  };
  const addons = JSON.parse(read('install-files.json')).addons.map(f => f.replace(/^nt8\//, ''));
  assert.deepStrictEqual(addons.filter(f => !want[f]).sort(), ['ChartBridge.cs', 'ChartBridgeStrategies.cs'], 'every add-on file is checked or named as changed');
  for (const [f, h] of Object.entries(want)) assert.strictEqual(sha(read(f).replace(/\r/g, '')), h, f + ' is the 0.7.0 file');
  // the four roots, one set, and nothing builds the engine's bars or asks for their rebuild outside it
  const st = read('ChartBridgeStrategies.cs');
  assert.match(st, /internal static readonly HashSet<string> EngRoots = new HashSet<string>\(StringComparer\.Ordinal\) \{ "NQ", "MNQ", "ES", "MES" \};/);
  assert.match(st, /eng = engRoot \? EngOf\(root\) : null;\n\s*if \(eng != null && !\(had && d < was\)\)/);
  assert.strictEqual((st.match(/EngOf\(/g) || []).length, 2, 'EngOf: its definition and the one call behind EngRoot\'s answer');
  assert.strictEqual((st.match(/EngGapLocked\(/g) || []).length, 2, 'EngGapLocked: its definition and the one call inside the engine roots\' branch');
  assert.match(st, /if \(!EngRoot\(root\)\) return false;   \/\/ 0\.7\.1/, 'the welcome never says a root outside the four holds the bars');
  assert.match(st, /public const double EngMatchSec = 1;/); assert.match(st, /public const double EngMissMax = 0\.01;/);
  // the review of 1aba5f6: the 120 s checked, integer keys (no string per trade), the asks backed off and pulled from before the
  // gap, a hole long covered a failed check, EngRoot's answer kept per root
  assert.match(st, /public const double EngCheckSec = 120;/); assert.match(st, /public const double EngHoleOldSec = 600;/);
  // the review of 55fc527: a narrower pairing window around the skew, history kept only after a wait, cleared at a failed check
  assert.match(st, /public const double EngPairSec = 0\.3;/);
  assert.match(st, /if \(verdict != null && !verdict\.StartsWith\("failed"\)\)\n\s*\{\n\s*\/\/ S1: after a wait only/);
  assert.match(st, /f\.Kept = null; f\.KeptTo = double\.NaN;   \/\/ the review of 55fc527, S1/);
  assert.match(st, /foreach \(int q in tape\) at\.Trade\(/);
  assert.ok(!/EngKey\(/.test(st), 'no string key per trade');
  assert.match(st, /internal static double EngNextMs\(int asks\) \{ return asks <= 1 \? EngFillEveryMs : asks == 2 \? 2 \* EngFillEveryMs : asks == 3 \? 4 \* EngFillEveryMs : 900000; \}/);
  assert.match(st, /from = double\.IsNaN\(f\.KeptTo\) \? f\.OpenEt : f\.KeptTo;/);
  assert.match(st, /if \(open \|\| !had \|\| !EngRootIs\.TryGetValue\(root, out engRoot\)\) \{ engRoot = EngRoot\(root\); EngRootIs\[root\] = engRoot; \}/);
});

test('0.7.2: a page entry\'s fill says "page" to The Desk: every add-on file but ChartBridge.cs is the 0.7.1 file byte for byte (while ChartBridge is 0.7.2)', () => {
  if (!/public const string Version = "0\.7\.2";/.test(read('ChartBridge.cs'))) return;   // a later release may change them
  const sha = t => crypto.createHash('sha256').update(t).digest('hex');
  const want = {
    'ChartBridgeAccounts.cs': '38322aaa361ae75af38b03fc47f3b6ac4e4088895bcedbeabe9944f9efa93d88',
    'ChartBridgeAgents.cs': 'b463f87a26c91943724deba575f125143d41810b1212e03f2d9b446cc992a821',
    'ChartBridgeBars.cs': '7a9de59769499d804767461f67f8442c7a44a04b8b8bfae8cf6f4879b5186664',
    'ChartBridgeBot.cs': 'aab143da2f351ed1862a91606d3fed5c01a9d952db07aa411276cbea293dcd2a',
    'ChartBridgeCopier.cs': '72e1782b10e6689de51cd2f39535c0791347ec363ffbca6dcf0d6fd83fe00412',
    'ChartBridgeGroups.cs': '1138f5c1f86a3edcec6ca586c1d6589e1ad9f7e7f057a8910527a432cd4b5f94',
    'ChartBridgeMerge.cs': 'c760c7b875ea5a318270958711107ac26faff88503323808f93e59bc37e1261a',
    'ChartBridgeOrderRecord.cs': 'de33b77a1d774d2ce8d11a5f3a8e927f1ff085c7d8f47259ff6a542d18ccc1f1',
    'ChartBridgeOrders.cs': '4e01b0f56f802dd9430d1689fb12cdcde3a5d886daf1d88f7971a986f5c09d16',
    'ChartBridgePin.cs': '8c6b28abf30cc716b7175fa3c1fd4e1cb9ca0c9407a19a03357830028481e3eb',
    'ChartBridgeStops.cs': 'f2d74c58a904a5ba448ca5ebceb05f25b01d55642ddfdf1323b0c7dbf95f5d3c',
    'ChartBridgeStrategies.cs': '5540baeb3e1272a3a995cb2ff71330608e39351c2a636c2da451c435c59efffb',
    'ChartBridgeTape.cs': 'b5150cf7dbea2244da11d49511d163b4666a2403b9e21ebd10ea44a25da87fd1',
    'ChartBridgeTicks.cs': 'def1e998f0e49dda1287d5422a6375ea8152646f62e86bc0c34d34b219cb7851',
    'ChartBridgeV3.cs': '4ea9774ee3d30e619d1b849965b68565c24eed8f276194deaf93ee23242261dc',
  };
  const addons = JSON.parse(read('install-files.json')).addons.map(f => f.replace(/^nt8\//, ''));
  assert.deepStrictEqual(addons.filter(f => !want[f]).sort(), ['ChartBridge.cs'], 'every add-on file is checked or named as changed');
  for (const [f, h] of Object.entries(want)) assert.strictEqual(sha(read(f).replace(/\r/g, '')), h, f + ' is the 0.7.1 file');
});

test('0.8.0: the feed to Legion and its commands: every add-on file but ChartBridge.cs, ChartBridgeAccounts.cs (its bracket for Legion too), ChartBridgeGroups.cs (and its held list lines), ChartBridgeTicks.cs (the tick file for more roots, with the bid and ask: test/nt8-ticks.test.js) and the new ChartBridgeLegion.cs is the 0.7.2 file byte for byte, the order path among them, but the two pinned below for Anthony\'s size and flat rulings (while ChartBridge is 0.8.0)', () => {
  if (!/public const string Version = "0\.8\.0";/.test(read('ChartBridge.cs'))) return;   // a later release may change them
  const sha = t => crypto.createHash('sha256').update(t).digest('hex');
  const want = {
    // ChartBridgeAgents.cs and ChartBridgeBot.cs: 0.8.0's own (Anthony 2026-12-05, "A" and the 16:00 cutoff): the hard ceiling
    // minis 4, micros 40 and the agents' shipped MNQ cap 40 (each account's firm limit decides below it); the personal bot's own
    // BotCeiling and an agent's default size stay minis 2, micros 20; flatAt at the latest 16:00. ChartBridgeAgents.cs also has
    // the reset build's items 10 to 12 (bc9a0ae8... before them): the early close flat (ForSession), the runner's expected
    // position (a flag only) and an agent's ceiling and cap holds on Legion's held list (nt8/check/OrderPathHarness.cs,
    // test/nt8-early-close.test.js). Nothing else changed in them.
    'ChartBridgeAgents.cs': '7c59244492401de60117038d675644fcc7e13ffa191b7d05e421f2527cbcec0d',   // 2026-12-09: the size0 comment only (review C3)
    'ChartBridgeBars.cs': '7a9de59769499d804767461f67f8442c7a44a04b8b8bfae8cf6f4879b5186664',
    'ChartBridgeBot.cs': '22cf279f67321db64029c8b647c913674cfc208809aac48f5b96911998d8777b',   // 0.8.0: HardCeiling read as BotCeiling (the same 2 and 20), nothing else
    'ChartBridgeCopier.cs': '72e1782b10e6689de51cd2f39535c0791347ec363ffbca6dcf0d6fd83fe00412',
    'ChartBridgeMerge.cs': 'c760c7b875ea5a318270958711107ac26faff88503323808f93e59bc37e1261a',
    'ChartBridgeOrderRecord.cs': 'de33b77a1d774d2ce8d11a5f3a8e927f1ff085c7d8f47259ff6a542d18ccc1f1',
    'ChartBridgeOrders.cs': '4e01b0f56f802dd9430d1689fb12cdcde3a5d886daf1d88f7971a986f5c09d16',
    'ChartBridgePin.cs': '8c6b28abf30cc716b7175fa3c1fd4e1cb9ca0c9407a19a03357830028481e3eb',
    'ChartBridgeStops.cs': 'f2d74c58a904a5ba448ca5ebceb05f25b01d55642ddfdf1323b0c7dbf95f5d3c',
    'ChartBridgeStrategies.cs': '5540baeb3e1272a3a995cb2ff71330608e39351c2a636c2da451c435c59efffb',
    'ChartBridgeTape.cs': 'b5150cf7dbea2244da11d49511d163b4666a2403b9e21ebd10ea44a25da87fd1',
    // ChartBridgeTicks.cs: 0.8.0's own (Anthony 2026-12-08, Bot-Lab plan item 13d): tickFileRoots, the bid and ask, tickFileMorning
    'ChartBridgeV3.cs': '4ea9774ee3d30e619d1b849965b68565c24eed8f276194deaf93ee23242261dc',
  };
  const addons = JSON.parse(read('install-files.json')).addons.map(f => f.replace(/^nt8\//, ''));
  assert.deepStrictEqual(addons.filter(f => !want[f]).sort(), ['ChartBridge.cs', 'ChartBridgeAccounts.cs', 'ChartBridgeGroups.cs', 'ChartBridgeLegion.cs', 'ChartBridgeTicks.cs'], 'every add-on file is checked or named as changed');
  // ChartBridgeGroups.cs: the 0.7.2 file but its two Type lines (a group's Type may be live) and the held list's lines (the reset
  // build's item 12: MachineHold says which limit held an entry, the firm guards' words, the daily loss hit, each noted for Legion, read only). Pinned by the exact diff,
  // never by stripping lines: every added and changed line is listed word for word; undone, the file is the 0.7.2 file.
  const heldAdded = ["            string why = MachineHoldWhy(a, root, opening, closing, entryRisk, out limit);", "            ChartBridgeLegion.NoteHeld(who, a.Name, root, opening, limit, why);   // 0.8.0 (item 12): the held list on Legion's feed (read only)", "        // 0.8.0 (item 12): limit names the limit that held it: \"max\" (the firm's max contracts), \"dailyLoss\" (its daily loss reached", "        // today), \"floor\" (past its room to the floor) or \"daily\" (past its daily room); null when nothing holds it.", "        internal static string MachineHoldWhy(Account a, string root, int opening, int closing, double? entryRisk, out string limit)", "            limit = \"max\";", "            if (limit != null)", "        public static string AdvisoryEntryCheck(string source, Account a, string root, bool isBuy, int qty, bool wantsLegs, bool strategy, out string firmWord) { return EntryCheck(source, a, root, isBuy, qty, wantsLegs, strategy, true, out firmWord); }", "        public static string EntryCheck(string source, Account a, string root, bool isBuy, int qty, bool wantsLegs, bool strategy, bool advisory = false) { string ignored; return EntryCheck(source, a, root, isBuy, qty, wantsLegs, strategy, advisory, out ignored); }", "        public static string EntryCheck(string source, Account a, string root, bool isBuy, int qty, bool wantsLegs, bool strategy, bool advisory, out string firmWord)", "            firmWord = null;", "                RiskAlert(\"dailyLoss\", n.Name, hitText);", "                ChartBridgeLegion.NoteHeld(\"the account\", n.Name, \"\", 0, \"dailyLossHit\", hitText);   // 0.8.0 (item 12): the daily loss hit, on Legion's held list", "        // 0.8.0 (item 12): the held list's word for a firm guard's refusal (FirmEntryWhy's words): \"firmDirection\" (one direction per", "        // firm), \"firmPc\" (one PC per firm), \"firmUnknown\" (the firm not known: no reading or a stale one, no firm in the ledger, a prop", "        // account of no known firm holding against it, its positions not readable). Pinned on every form by check/OrderPathHarness.cs.", "        public static string FirmWord(string why) { return why == null ? null : why.StartsWith(\"Firm \", StringComparison.Ordinal) ? \"firmDirection\" : why.StartsWith(\"No new entry on \", StringComparison.Ordinal) ? \"firmPc\" : \"firmUnknown\"; }", "        // A real order attempt (not the plan check: the agent notes its own) by the bot, an agent or the copier goes on the held list; Anthony's own ticket never does.", "        private static string HeldFirm(string source, string account, string root, int qty, bool advisory, string why, out string word) { word = FirmWord(why); if (!advisory && source != null && source != \"page\") ChartBridgeLegion.NoteHeld(source.StartsWith(\"agent:\", StringComparison.Ordinal) ? \"agent \" + source.Substring(6) : source == \"bot\" ? \"the bot\" : source == \"copier\" ? \"the copier\" : source, account, root, qty, word, why); return why; }"];
  const heldChanged = [["            string limit;", "            string why = MachineHoldWhy(a, root, opening, closing, entryRisk);"], ["        internal static string MachineHoldWhy(Account a, string root, int opening, int closing, double? entryRisk) { string ignored; return MachineHoldWhy(a, root, opening, closing, entryRisk, out ignored); }", "        internal static string MachineHoldWhy(Account a, string root, int opening, int closing, double? entryRisk)"], ["            catch (Exception ex) { ChartBridgeServer.Log(\"limits: the numbers of \" + a.Name + \" could not be read (\" + ex.Message + \"): not known, the entry goes\"); limit = null; return null; }", "            catch (Exception ex) { ChartBridgeServer.Log(\"limits: the numbers of \" + a.Name + \" could not be read (\" + ex.Message + \"): not known, the entry goes\"); return null; }"], ["            limit = ChartBridgeGroups.DailyReached(n) ? \"dailyLoss\" : null;   // 0.8.0 (item 12)", "            if (ChartBridgeGroups.DailyReached(n))"], ["            if (n.RoomFloor.HasValue && total > n.RoomFloor.Value + 0.004) { limit = \"floor\"; return words + \" is more than \" + a.Name + \"'s room to the floor \" + Usd(n.RoomFloor.Value); }", "            if (n.RoomFloor.HasValue && total > n.RoomFloor.Value + 0.004) return words + \" is more than \" + a.Name + \"'s room to the floor \" + Usd(n.RoomFloor.Value);"], ["            if (n.RoomDaily.HasValue && total > n.RoomDaily.Value + 0.004) { limit = \"daily\"; return words + \" is more than \" + a.Name + \"'s daily room \" + Usd(n.RoomDaily.Value); }", "            if (n.RoomDaily.HasValue && total > n.RoomDaily.Value + 0.004) return words + \" is more than \" + a.Name + \"'s daily room \" + Usd(n.RoomDaily.Value);"], ["        // 0.8.0 (item 12): the plan check's form that also says which firm guard refused (FirmWord), null when none did", "        public static string EntryCheck(string source, Account a, string root, bool isBuy, int qty, bool wantsLegs, bool strategy, bool advisory = false)"], ["            if (firmWhy != null) return HeldFirm(source, a.Name, root, qty, advisory, firmWhy, out firmWord);   // 0.8.0 (item 12): its word, and Legion's held list", "            if (firmWhy != null) return firmWhy;"], ["                string hitText = n.Name + \" reached its daily loss\" + (limit > 0 ? \" limit of \" + Usd(limit) : \"\") + \" (daily room \" + Usd(n.RoomDaily.Value) +", "                RiskAlert(\"dailyLoss\", n.Name, n.Name + \" reached its daily loss\" + (limit > 0 ? \" limit of \" + Usd(limit) : \"\") + \" (daily room \" + Usd(n.RoomDaily.Value) +"], ["                          \"): the bot, the agents and the copier send no new entry on it until the next trading day (18:00 ET). Your own orders are not held, and nothing was flattened.\";", "                          \"): the bot, the agents and the copier send no new entry on it until the next trading day (18:00 ET). Your own orders are not held, and nothing was flattened.\");"]];
  let grpLines = read('ChartBridgeGroups.cs').replace(/\r/g, '').split('\n');
  for (const [now, was] of heldChanged) {
    assert.strictEqual(grpLines.filter(l => l === now).length, 1, 'a changed line is there once: ' + now.trim().slice(0, 80));
    grpLines = grpLines.map(l => (l === now ? was : l));
  }
  for (const a of heldAdded) {
    assert.strictEqual(grpLines.filter(l => l === a).length, 1, 'an added line is there once: ' + a.trim().slice(0, 80));
    grpLines.splice(grpLines.indexOf(a), 1);
  }
  const grp = grpLines.join('\n')
    .replace('if (t == "eval" || t == "funded" || t == "live") { v = t; return true; } return false; }   // 0.8.0: live (a Live lane: Anthony\'s own sub account, set by hand; the lane rule never moves one)', 'if (t == "eval" || t == "funded") { v = t; return true; } return false; }')
    .replace('"accountType must be eval, funded, live or - (not set)"', '"accountType must be eval, funded or - (not set)"');
  assert.strictEqual(sha(grp), '1138f5c1f86a3edcec6ca586c1d6589e1ad9f7e7f057a8910527a432cd4b5f94', 'ChartBridgeGroups.cs is the 0.7.2 file but its two Type lines');
  for (const [f, h] of Object.entries(want)) assert.strictEqual(sha(read(f).replace(/\r/g, '')), h, f + ' is the pinned file');
  // ChartBridgeAccounts.cs: the 0.7.2 file plus the one Legion line after the groups check
  const acc = read('ChartBridgeAccounts.cs').replace(/\r/g, '');
  const line = /\n {16}try \{ ChartBridgeLegion\.Tick\(all, now\); \} catch \(Exception ex\) \{ ChartBridgeServer\.Log\("Legion feed error: " \+ ex\.Message\); \}[^\n]*/;
  assert.match(acc, line);
  // and the one call for the account's bracket (Legion's stop-to-target bar), which ChartBridgeLegion.cs makes, read only
  const bracketCall = '\n             .Append(a != null ? ChartBridgeLegion.BracketField(a) : "")';
  assert.ok(acc.includes(bracketCall), 'the bracket field\'s one call');
  assert.strictEqual(sha(acc.replace(line, '').replace(bracketCall, '')), '38322aaa361ae75af38b03fc47f3b6ac4e4088895bcedbeabe9944f9efa93d88', 'ChartBridgeAccounts.cs is the 0.7.2 file but the one Legion line and the bracket call');
  // the feed never touches an order, and is read only at the fills
  const lg = read('ChartBridgeLegion.cs');
  assert.doesNotMatch(lg, /\.(Submit|Change|Cancel|Flatten|CreateOrder)\(|ChartBridgeOrders\.(Place|Submit|Flatten|Cancel)/);
  assert.doesNotMatch(lg.replace(/\/\/[^\n]*/g, ''), /Log\([^)]*[Tt]oken\b[^)]*\btok\b/, 'the token is never logged');
  const cb = read('ChartBridge.cs');
  assert.match(cb, /try \{ ChartBridgeOrders\.StrategyExecution\(account, execOrder, orderId, time\); \} catch[^\n]*\n\s*try \{ ChartBridgeLegion\.OnExec\(json\); \} catch \(Exception\) \{ \}/, 'after the order path, the bot, the agents and the strategies');
  assert.match(cb, /else if \(ChartBridgeLegion\.ReadConfig\(key, val\)\) \{ \}/);
  assert.match(cb, /b\.Append\(",\\"legion\\":"\)\.Append\(ChartBridgeLegion\.DiagJson\(\)\);/);
  for (const f of ['check/check.sh', 'check/orders.sh']) assert.match(read(f), /ChartBridgeStops\.cs check\/Nt8Stubs\.cs ChartBridgeLegion\.cs/);
  assert.match(read('check/orders.sh'), /check\/LegionHarness\.cs/);
  assert.match(read('check/OrdersHarness.cs'), /Section\("legion feed \(0\.8\.0\)", LegionHarness\.Run\)/);
  for (const f of ['ChartBridgeLegion.cs', 'check/LegionHarness.cs']) assert.doesNotMatch(read(f), /[\u2013\u2014]/, f + ': no em or en dashes');
  // the commands: a fixed list, never an order, a plan, a change or a cancel; ChartBridge's own handlers decide
  assert.match(lg, /public static readonly string\[\] Commands = \{ "agentMode", "agentPick", "agentAccount", "agentStopAll", "agentFlattenOff", "accountGroup", "memberBench", "agentRules", "groupSave" \};/);
  assert.match(lg, /if \(ChartBridgeGroups\.Handles\(type\)\) ChartBridgeGroups\.OnMessage\(page, type, full\);\n\s*else ChartBridgeAgents\.OnPageMessage\(page, type, full\);/);
  // botsOnly: a page's new entry refused before the order path; exits go
  assert.match(lg, /public static readonly string\[\] EntryTypes = \{ "order", "plan", "groupOrder" \};/);
  assert.match(cb, /else if \(ChartBridgeLegion\.PageRefusal\(type\) != null\) client\.Send\([^\n]*\n\s*else if \(type == "auth" \|\| type == "order"/);
});

test('0.8.1: the liquidity roll: only ChartBridge.cs, ChartBridgeBars.cs (FrontContract asks the roll, one line), ChartBridgeLegion.cs (the token file read again), ChartBridgeAccounts.cs and ChartBridgeAgents.cs (the bots-only prop rule), ChartBridgeGroups.cs (laneRule = leave) and the new ChartBridgeRoll.cs change; every other add-on file is the 0.8.0 file byte for byte, the order path among them', () => {
  if (!/public const string Version = "0\.8\.1";/.test(read('ChartBridge.cs'))) return;   // a later release may change them
  const sha = t => crypto.createHash('sha256').update(t).digest('hex');
  const want = {
    'ChartBridgeBot.cs': '22cf279f67321db64029c8b647c913674cfc208809aac48f5b96911998d8777b',
    'ChartBridgeCopier.cs': '72e1782b10e6689de51cd2f39535c0791347ec363ffbca6dcf0d6fd83fe00412',
    'ChartBridgeMerge.cs': 'c760c7b875ea5a318270958711107ac26faff88503323808f93e59bc37e1261a',
    'ChartBridgeOrderRecord.cs': 'de33b77a1d774d2ce8d11a5f3a8e927f1ff085c7d8f47259ff6a542d18ccc1f1',
    'ChartBridgeOrders.cs': '4e01b0f56f802dd9430d1689fb12cdcde3a5d886daf1d88f7971a986f5c09d16',
    'ChartBridgePin.cs': '8c6b28abf30cc716b7175fa3c1fd4e1cb9ca0c9407a19a03357830028481e3eb',
    'ChartBridgeStops.cs': 'f2d74c58a904a5ba448ca5ebceb05f25b01d55642ddfdf1323b0c7dbf95f5d3c',
    'ChartBridgeStrategies.cs': '5540baeb3e1272a3a995cb2ff71330608e39351c2a636c2da451c435c59efffb',
    'ChartBridgeTape.cs': 'b5150cf7dbea2244da11d49511d163b4666a2403b9e21ebd10ea44a25da87fd1',
    'ChartBridgeTicks.cs': '0825a417cf632d9430198609e3fd9931ee016e631948e1baddb5ad9529b25019',
    'ChartBridgeV3.cs': '4ea9774ee3d30e619d1b849965b68565c24eed8f276194deaf93ee23242261dc',
  };
  const addons = JSON.parse(read('install-files.json')).addons.map(f => f.replace(/^nt8\//, ''));
  assert.deepStrictEqual(addons.filter(f => !want[f]).sort(), ['ChartBridge.cs', 'ChartBridgeAccounts.cs', 'ChartBridgeAgents.cs', 'ChartBridgeBars.cs', 'ChartBridgeGroups.cs', 'ChartBridgeLegion.cs', 'ChartBridgeRoll.cs'], 'every add-on file is checked or named as changed');
  /* ChartBridgeAccounts.cs and ChartBridgeAgents.cs: the 0.8.0 files but the bots-only prop rule (Anthony 2026-12-09: new and promoted
     evals "automatically accepted" on the server): each change below put back gives the 0.8.0 file byte for byte */
  const was080 = { 'ChartBridgeAccounts.cs': '6df549d23b3878f3beab2c29ca5975ce1aa173cb603cfed3c01a076c61df68cc', 'ChartBridgeAgents.cs': '7c59244492401de60117038d675644fcc7e13ffa191b7d05e421f2527cbcec0d', 'ChartBridgeGroups.cs': '8b5a46993e59410a23645556904b094aaec92c41ef21e203562988d6559a9433' };
  const propPairs = {"ChartBridgeAccounts.cs": [["            // prop accounts: whether a personal account is picked; each row carries its own personal and prop\n            return b.Append(\"],\\\"personalNamed\\\":\").Append(ChartBridgeBranches.PersonalNamed ? \"true\" : \"false\")\n                    .Append(\",\\\"propBy\\\":\").Append(ChartBridgeBranches.PersonalNamed ? \"\\\"personal\\\"\" : ChartBridgeBranches.PropKnown ? \"\\\"ledger\\\"\" : \"null\")   // 0.8.1: what decides prop here\n                    .Append('}').ToString();\n", "            // prop accounts: whether a personal account is picked; each row carries its own personal and prop\n            return b.Append(\"],\\\"personalNamed\\\":\").Append(ChartBridgeBranches.PersonalNamed ? \"true\" : \"false\").Append('}').ToString();\n"], ["            ChartBridgeServer.Log(personal != null ? \"the personal account is picked (personal-account.txt): every other account that is not Sim, Backtest or Playback is prop\"\n                                  : ChartBridgeLegion.BotsOnly ? \"no personal account is picked on this bots-only PC: its prop accounts are The Desk's eval and funded accounts (its account ledger, read once a minute)\"\n                                  : \"no personal account is picked (the chart page's Accounts tab): no account is prop\");\n", "            ChartBridgeServer.Log(personal != null ? \"the personal account is picked (personal-account.txt): every other account that is not Sim, Backtest or Playback is prop\"\n                                                   : \"no personal account is picked (the chart page's Accounts tab): no account is prop\");\n"], ["        public static bool PersonalNamed { get { return personal != null; } }\n        // 0.8.1 (Anthony 2026-12-09: \"I would almost never pull the charting page up on HOMESERVER, as we dont trade from there, so\n        // new eval accounts or evals that promote to funded should be automatically accepted there\"): a bots-only PC\n        // (ChartBridgeLegion.BotsOnly) with no personal account picked takes its prop accounts from The Desk's account ledger: an\n        // account The Desk types eval or funded (ChartBridgeGroups.InLedger, read once a minute with the lane rule) is prop, with\n        // the same NinjaTrader tests as below. A personal pick, when one is made there, decides as on every other PC.\n        public static bool LedgerDecides { get { return personal == null && ChartBridgeLegion.BotsOnly; } }\n        // Whether prop can be told now: a personal account is picked, or the ledger decides and has been read.\n        public static bool PropKnown { get { return personal != null || (LedgerDecides && ChartBridgeGroups.LedgerKnown); } }\n        // Prop: a personal account is named (or, on a bots-only PC with none, The Desk's ledger types it eval or funded), and this account is not it, not Backtest or Playback (ChartBridgeOrders.IsNeverTradable),\n", "        public static bool PersonalNamed { get { return personal != null; } }\n        // Prop: a personal account is named, and this account is not it, not Backtest or Playback (ChartBridgeOrders.IsNeverTradable),\n"], ["            string p = personal;\n            if (string.IsNullOrEmpty(name) || IsNone(name)) return false;\n            if (p == null) { if (!ChartBridgeLegion.BotsOnly || !ChartBridgeGroups.InLedger(name)) return false; }   // 0.8.1: the ledger decides\n            else if (string.Equals(name, p, StringComparison.OrdinalIgnoreCase)) return false;\n", "            string p = personal;\n            if (p == null || string.IsNullOrEmpty(name) || IsNone(name)) return false;\n            if (string.Equals(name, p, StringComparison.OrdinalIgnoreCase)) return false;\n"], ["            if (LaneGroupKept(branch, account)) return true;   // 0.6.22: a lane trader keeps its lane group (A3)\n            if (!PropKnown || branch == null || !branch.StartsWith(\"agent:\", StringComparison.Ordinal)) return false;   // 0.8.1: or the ledger decides\n", "            if (LaneGroupKept(branch, account)) return true;   // 0.6.22: a lane trader keeps its lane group (A3)\n            if (!PersonalNamed || branch == null || !branch.StartsWith(\"agent:\", StringComparison.Ordinal)) return false;\n"]], "ChartBridgeAgents.cs": [["        {\n            if (!ChartBridgeBranches.PropKnown) return \"Kill all acts on prop accounts only, and no personal account is picked (the Accounts tab)\" + (ChartBridgeBranches.LedgerDecides ? \" and The Desk's account ledger has not been read yet\" : \"\") + \", so no account is prop: nothing was done\";\n", "        {\n            if (!ChartBridgeBranches.PersonalNamed) return \"Kill all acts on prop accounts only, and no personal account is picked (the Accounts tab), so no account is prop: nothing was done\";\n"], ["            lock (Sync) { m = mode; autoRestorePending = false; }\n            if (m == \"auto\" && ChartBridgeBranches.PropKnown && AllSeatsProp())   // 0.8.1: or the ledger decides (a bots-only PC)\n", "            lock (Sync) { m = mode; autoRestorePending = false; }\n            if (m == \"auto\" && ChartBridgeBranches.PersonalNamed && AllSeatsProp())\n"], ["                List<string> seats = SeatNames();\n                if (ChartBridgeBranches.LedgerDecides && !ChartBridgeGroups.LedgerKnown) return;   // 0.8.1: The Desk's ledger not read yet since the start: this pass does not decide\n                if (!ChartBridgeBranches.PropKnown) no = \"no personal account is picked\";\n", "                List<string> seats = SeatNames();\n                if (!ChartBridgeBranches.PersonalNamed) no = \"no personal account is picked\";\n"], ["            // prop accounts: a saved Auto intent is looked for only when a personal account is picked (no pick: as 0.6.15)\n            string intent = ChartBridgeBranches.PersonalNamed || ChartBridgeBranches.LedgerDecides ? ChartBridgeFiles.AutoIntent(AutoFile) : null;   // 0.8.1: or a bots-only PC (the ledger decides)\n", "            // prop accounts: a saved Auto intent is looked for only when a personal account is picked (no pick: as 0.6.15)\n            string intent = ChartBridgeBranches.PersonalNamed ? ChartBridgeFiles.AutoIntent(AutoFile) : null;\n"], ["            if (string.IsNullOrEmpty(name) || ChartBridgeBranches.IsNone(name)) return false;\n            if (!ChartBridgeBranches.PropKnown || ChartBridgeBranches.IsPersonal(name)) return false;   // 0.8.1: or the ledger decides\n", "            if (string.IsNullOrEmpty(name) || ChartBridgeBranches.IsNone(name)) return false;\n            if (!ChartBridgeBranches.PersonalNamed || ChartBridgeBranches.IsPersonal(name)) return false;\n"]], "ChartBridgeGroups.cs": [["        private static string laneLastError;\n        public static string LaneStatus { get { return !ChartBridgeConfig.LaneRule ? \"off (config.txt laneRule = off)\" : laneLastError ?? (ChartBridgeConfig.LaneJoin ? \"on\" : \"leave only (config.txt laneRule = leave)\"); } }\n", "        private static string laneLastError;\n        public static string LaneStatus { get { return !ChartBridgeConfig.LaneRule ? \"off (config.txt laneRule = off)\" : laneLastError ?? \"on\"; } }\n"], ["            if (cur != null || r.Kind == null || r.Outcome != null || r.Archived) return false;\n            if (!ChartBridgeConfig.LaneJoin) return false;   // 0.8.1: laneRule = leave: Anthony fills the lanes in Legion; nothing joins by itself\n", "            if (cur != null || r.Kind == null || r.Outcome != null || r.Archived) return false;\n"], ["            else { st = \"on\"; if (!ChartBridgeConfig.LaneJoin) why = \"leave only (config.txt laneRule = leave): accounts leave by the rule, you add them\"; }   // 0.8.1: still on, so the pages read The Desk's types as read\n", "            else st = \"on\";\n"], ["        // rule only. Read for Stop all and, on a bots-only PC with no personal account picked, for which accounts are prop (0.8.1,\n        // ChartBridgeBranches.IsProp); no rule here or in the lanes changes with it.\n", "        // rule only. Read for Stop all and nothing else: no rule here or in the lanes changes with it.\n"]]};
  for (const f of Object.keys(was080)) {
    let t = read(f).replace(/\r/g, '');
    for (const [now, was] of propPairs[f]) { assert.ok(t.split(now).length === 2, f + ': the 0.8.1 line once: ' + now.trim().slice(0, 60)); t = t.replace(now, () => was); }
    assert.strictEqual(sha(t), was080[f], f + ' is the 0.8.0 file but the bots-only prop rule and laneRule = leave');
  }
  // ChartBridgeLegion.cs: the 0.8.0 file but Token() (only a token that reads is kept) and the two comments about it
  const lg = read('ChartBridgeLegion.cs').replace(/\r/g, '');
  const lgPairs = [
    ['//     after 30 s, with the file read again (so a fixed file needs no restart); 0.8.1: a missing or empty file is read again at every\n//     try, so a token file put in place after the start works with no F5.\n', '//     after 30 s, with the file read again (so a fixed file needs no restart).\n'],
    ['        // 0.8.1: only a token that reads is kept; a missing, empty or unreadable file is read again at every try (and a refused token\n        // is forgotten, so the try after the 30 s wait reads the file again): a token file put in place after the start works with no F5.\n', ''],
    ['            lock (Sync) if (!string.IsNullOrEmpty(token)) return token;\n', '            lock (Sync) if (token != null) return token;\n'],
    ['            lock (Sync) token = t.Length > 0 ? t : null;\n', '            lock (Sync) token = t;\n'],
  ];
  let lg0 = lg;
  for (const [now, was] of lgPairs) { assert.ok(lg0.includes(now), 'the 0.8.1 token line: ' + now.trim().slice(0, 60)); lg0 = lg0.replace(now, was); }
  assert.strictEqual(sha(lg0), '77c6086f5880cc2ad99a30014fca63643b5a7c0a84aa8b712fe711a9d96e92df', 'ChartBridgeLegion.cs is the 0.8.0 file but the token file read');
  for (const [f, h] of Object.entries(want)) assert.strictEqual(sha(read(f).replace(/\r/g, '')), h, f + ' is the 0.8.0 file');
  // ChartBridgeBars.cs: the 0.8.0 file but FrontContract's one line asking the roll and its comment
  const bars = read('ChartBridgeBars.cs').replace(/\r/g, '');
  const line = '            if (ChartBridgeRoll.Handles(root)) return ChartBridgeRoll.SessionContract(root, session.Date);\n';
  const said = "        // (0.4.0: the root's own roll for a market that is not an equity index, ChartBridgeMarkets). 0.8.1: NQ, MNQ, ES and MES by the\n        // liquidity roll, per session (ChartBridgeRoll.SessionContract): a session before a roll's first session on the old contract,\n        // from it on the new one; with no roll recorded, the contract in use (or the date rule, 2 trading days before expiry).\n";
  assert.ok(bars.includes(line) && bars.includes(said), 'the one line and its comment');
  assert.strictEqual(sha(bars.replace(line, '').replace(said, "        // (0.4.0: the root's own roll for a market that is not an equity index, ChartBridgeMarkets; the same for MNQ, NQ, ES, MES).\n")),
    '7a9de59769499d804767461f67f8442c7a44a04b8b8bfae8cf6f4879b5186664', 'ChartBridgeBars.cs is the 0.8.0 file but that line and its comment');
  // the roll never touches an order: it reads positions, orders and modes only
  const roll = read('ChartBridgeRoll.cs');
  assert.doesNotMatch(roll, /\.(Submit|Change|Cancel|Flatten|CreateOrder)\(|ChartBridgeOrders\.(Place|Submit|Flatten|Cancel)/);
  assert.doesNotMatch(roll, /[\u2013\u2014]/, 'no em or en dashes');
  for (const f of ['check/check.sh', 'check/orders.sh']) assert.match(read(f), /ChartBridgeStops\.cs check\/Nt8Stubs\.cs ChartBridgeLegion\.cs ChartBridgeRoll\.cs/);
  assert.match(read('check/orders.sh'), /check\/RollHarness\.cs/);
  assert.match(read('check/OrdersHarness.cs'), /Section\("liquidity roll \(0\.8\.1\)", RollHarness\.Run\)/);
  const cb = read('ChartBridge.cs');
  assert.match(cb, /ChartBridgeRoll\.Load\(ChartBridgeRoll\.NowEt\(\)\);[^\n]*\n\s*ResolveInstruments\(\);/, 'the decision read before the contracts are resolved');
  assert.match(cb, /else if \(ChartBridgeRoll\.Handles\(root\)\) \{ name = ChartBridgeRoll\.LiveContract\(root\);/);
  assert.match(cb, /b\.Append\(",\\"roll\\":"\)\.Append\(ChartBridgeRoll\.DiagJson\(\)\);/);
});

test('0.8.3: the calendar roll: only ChartBridge.cs (its version), ChartBridgeRoll.cs (the rule), ChartBridgeLegion.cs (the roll block, one line) and ChartBridgeBars.cs (a comment) change; every other add-on file is the 0.8.2 file byte for byte, the order path among them', () => {
  if (!/public const string Version = "0\.8\.3";/.test(read('ChartBridge.cs'))) return;   // a later release may change them
  const sha = t => crypto.createHash('sha256').update(t).digest('hex');
  const want = {
    'ChartBridgeAccounts.cs': '6ba01a33e340e885d455d42fbb0a29fa078aca84918599a4598ace3c01db23df',
    'ChartBridgeAgents.cs': '64b1f981c9258a95842863fb43b5b54daacc6b210c4e19d9333e54e8705feae2',
    'ChartBridgeBot.cs': '22cf279f67321db64029c8b647c913674cfc208809aac48f5b96911998d8777b',
    'ChartBridgeCopier.cs': '72e1782b10e6689de51cd2f39535c0791347ec363ffbca6dcf0d6fd83fe00412',
    'ChartBridgeGroups.cs': 'cf1a49c5d54662c6cfb4d1d28a5dd5a6a1ee10ceb3c06365317c41317d44e9a1',
    'ChartBridgeMerge.cs': 'c760c7b875ea5a318270958711107ac26faff88503323808f93e59bc37e1261a',
    'ChartBridgeOrderRecord.cs': 'de33b77a1d774d2ce8d11a5f3a8e927f1ff085c7d8f47259ff6a542d18ccc1f1',
    'ChartBridgeOrders.cs': '4e01b0f56f802dd9430d1689fb12cdcde3a5d886daf1d88f7971a986f5c09d16',
    'ChartBridgePin.cs': '8c6b28abf30cc716b7175fa3c1fd4e1cb9ca0c9407a19a03357830028481e3eb',
    'ChartBridgeStops.cs': 'f2d74c58a904a5ba448ca5ebceb05f25b01d55642ddfdf1323b0c7dbf95f5d3c',
    'ChartBridgeStrategies.cs': '5540baeb3e1272a3a995cb2ff71330608e39351c2a636c2da451c435c59efffb',
    'ChartBridgeTape.cs': 'b5150cf7dbea2244da11d49511d163b4666a2403b9e21ebd10ea44a25da87fd1',
    'ChartBridgeTicks.cs': '0825a417cf632d9430198609e3fd9931ee016e631948e1baddb5ad9529b25019',
    'ChartBridgeV3.cs': '4ea9774ee3d30e619d1b849965b68565c24eed8f276194deaf93ee23242261dc',
  };
  const addons = JSON.parse(read('install-files.json')).addons.map(f => f.replace(/^nt8\//, ''));
  assert.deepStrictEqual(addons.filter(f => !want[f]).sort(), ['ChartBridge.cs', 'ChartBridgeBars.cs', 'ChartBridgeLegion.cs', 'ChartBridgeRoll.cs'], 'every add-on file is checked or named as changed');
  for (const [f, h] of Object.entries(want)) assert.strictEqual(sha(read(f).replace(/\r/g, '')), h, f + ' is the 0.8.2 file');
  // ChartBridgeLegion.cs: the 0.8.2 file but the feed's roll block (one line)
  const lg = read('ChartBridgeLegion.cs').replace(/\r/g, '');
  const lgNow = '             .Append(",\\"botsOnly\\":").Append(BotsOnly ? "true" : "false")\n             .Append(",\\"roll\\":").Append(ChartBridgeRoll.LegionJson());   // 0.8.3: the calendar roll per pair (held, loud, a stale pin, a leftover)\n';
  const lgWas = '             .Append(",\\"botsOnly\\":").Append(BotsOnly ? "true" : "false");\n';
  assert.ok(lg.split(lgNow).length === 2, 'the roll block line, once');
  assert.strictEqual(sha(lg.replace(lgNow, lgWas)), '04ff25ba5ba286c1cb7ac5ef71bce2d4ae76991895e8d1ce0a716e68a7a1edef', 'ChartBridgeLegion.cs is the 0.8.2 file but the roll block');
  // ChartBridgeBars.cs: the 0.8.2 file but FrontContract's comment (the calendar rule in place of the liquidity rule)
  const bars = read('ChartBridgeBars.cs').replace(/\r/g, '');
  const barsNow = "ChartBridgeMarkets). 0.8.3: NQ, MNQ, ES and MES by the\n        // calendar roll, per session (ChartBridgeRoll.SessionContract): a session before a roll's first session on the old contract,\n        // from it on the new one; with no roll recorded, the contract in use (or the date rule: the new contract from the session\n        // after the Friday a week before expiry).\n";
  const barsWas = "ChartBridgeMarkets). 0.8.1: NQ, MNQ, ES and MES by the\n        // liquidity roll, per session (ChartBridgeRoll.SessionContract): a session before a roll's first session on the old contract,\n        // from it on the new one; with no roll recorded, the contract in use (or the date rule, 2 trading days before expiry).\n";
  assert.ok(bars.split(barsNow).length === 2, 'the comment, once');
  assert.strictEqual(sha(bars.replace(barsNow, barsWas)), 'ce36bbd07d8df99f816fe6fc319d2b8ce8c7f14b002649a38d4d31ea22bd1aac', 'ChartBridgeBars.cs is the 0.8.2 file but the comment');
  // the roll: the calendar (a week before expiry, from 17:00 Friday), no volume watch, never an order
  const roll = read('ChartBridgeRoll.cs');
  assert.match(roll, /return x == DateTime\.MaxValue\.Date \? DateTime\.MaxValue : x\.AddDays\(-7\)\.AddHours\(17\);/, 'RollAt: 17:00 New York on the Friday a week before expiry');
  assert.doesNotMatch(roll, /DailyVolume|MarketDataType|OpenInterest/, 'no volume watch (0.8.1 subscribed to daily volume)');
  assert.doesNotMatch(roll, /\.(Submit|Change|Cancel|Flatten|CreateOrder)\(|ChartBridgeOrders\.(Place|Submit|Flatten|Cancel)/);
  assert.doesNotMatch(roll, /[–—]/, 'no em or en dashes');
  assert.match(read('check/OrdersHarness.cs'), /Section\("calendar roll \(0\.8\.3\)", RollHarness\.Run\)/);
  const cb = read('ChartBridge.cs');
  assert.match(cb, /ChartBridgeRoll\.Load\(ChartBridgeRoll\.NowEt\(\)\);[^\n]*\n\s*ResolveInstruments\(\);/, 'the decision (and a missed roll caught up) read before the contracts are resolved');
  assert.match(cb, /b\.Append\(",\\"roll\\":"\)\.Append\(ChartBridgeRoll\.DiagJson\(\)\);/);
});

test('0.9.0: the bot module (lane/1): only ChartBridge.cs (its version and one dispatch line), ChartBridgeAgents.cs and ChartBridgeLegion.cs (the bot side) and the new ChartBridgeLanes.cs change; every shared file is the 0.8.3 file byte for byte, the order path among them', () => {
  if (!/public const string Version = "0\.9\.0";/.test(read('ChartBridge.cs'))) return;   // a later release may change them
  const sha = t => crypto.createHash('sha256').update(t).digest('hex');
  const want = {
    'ChartBridgeAccounts.cs': '6ba01a33e340e885d455d42fbb0a29fa078aca84918599a4598ace3c01db23df',
    'ChartBridgeBars.cs': '8e6be0a8de33123c96614e6647c5f4494c61f788c2c41b4bc683263aba0fc693',
    'ChartBridgeBot.cs': '22cf279f67321db64029c8b647c913674cfc208809aac48f5b96911998d8777b',
    'ChartBridgeCopier.cs': '72e1782b10e6689de51cd2f39535c0791347ec363ffbca6dcf0d6fd83fe00412',
    'ChartBridgeGroups.cs': 'cf1a49c5d54662c6cfb4d1d28a5dd5a6a1ee10ceb3c06365317c41317d44e9a1',
    'ChartBridgeMerge.cs': 'c760c7b875ea5a318270958711107ac26faff88503323808f93e59bc37e1261a',
    'ChartBridgeOrderRecord.cs': 'de33b77a1d774d2ce8d11a5f3a8e927f1ff085c7d8f47259ff6a542d18ccc1f1',
    'ChartBridgeOrders.cs': '4e01b0f56f802dd9430d1689fb12cdcde3a5d886daf1d88f7971a986f5c09d16',
    'ChartBridgePin.cs': '8c6b28abf30cc716b7175fa3c1fd4e1cb9ca0c9407a19a03357830028481e3eb',
    'ChartBridgeRoll.cs': '1cd39102fd2e68f33a57413a10791006ab04db16d7e200fc4c579b6e359656e2',
    'ChartBridgeStops.cs': 'f2d74c58a904a5ba448ca5ebceb05f25b01d55642ddfdf1323b0c7dbf95f5d3c',
    'ChartBridgeStrategies.cs': '5540baeb3e1272a3a995cb2ff71330608e39351c2a636c2da451c435c59efffb',
    'ChartBridgeTape.cs': 'b5150cf7dbea2244da11d49511d163b4666a2403b9e21ebd10ea44a25da87fd1',
    'ChartBridgeTicks.cs': '0825a417cf632d9430198609e3fd9931ee016e631948e1baddb5ad9529b25019',
    'ChartBridgeV3.cs': '4ea9774ee3d30e619d1b849965b68565c24eed8f276194deaf93ee23242261dc',
  };
  const addons = JSON.parse(read('install-files.json')).addons.map(f => f.replace(/^nt8\//, ''));
  assert.deepStrictEqual(addons.filter(f => !want[f]).sort(), ['ChartBridge.cs', 'ChartBridgeAgents.cs', 'ChartBridgeLanes.cs', 'ChartBridgeLegion.cs'], 'every add-on file is checked or named as changed');
  for (const [f, h] of Object.entries(want)) assert.strictEqual(sha(read(f).replace(/\r/g, '')), h, f + ' is the 0.8.3 file');
  // ChartBridge.cs: the 0.8.3 file but its version line and the one dispatch line that sends the five lane messages to the agent handler
  const cb = read('ChartBridge.cs').replace(/\r/g, '');
  const vNow = /        public const string Version = "0\.9\.0";   \/\/ 0\.9\.0 [^\n]*? 0\.8\.3 \(Anthony/.exec(cb);
  assert.ok(vNow, 'the 0.9.0 version line, its note before 0.8.3\'s');
  const dNow = '            else if (type.StartsWith("agent", StringComparison.Ordinal) || Array.IndexOf(ChartBridgeLanes.MessageTypes, type) >= 0) ChartBridgeAgents.OnPageMessage(client, type, text);   // 0.5.0 agents (agentMode, agentKill, agentSeen, agentAnswer, agentAccount, agentRules); 0.9.0: the lane messages (laneArm, laneDisarm, laneSave, laneDelete, laneDemote) behind the same guards\n';
  const dWas = '            else if (type.StartsWith("agent", StringComparison.Ordinal)) ChartBridgeAgents.OnPageMessage(client, type, text);   // 0.5.0 agents: agentMode, agentKill, agentSeen, agentAnswer, agentAccount, agentRules\n';
  assert.ok(cb.split(dNow).length === 2, 'the dispatch line, once');
  const was = cb.replace(vNow[0], '        public const string Version = "0.8.3";   // 0.8.3 (Anthony').replace(dNow, dWas);
  assert.strictEqual(sha(was), '4afe80879b796bde7e66fea40f12ec540cf01c9a62125fc29869f9907c7efb44', 'ChartBridge.cs is the 0.8.3 file but the version line and the dispatch line');
  // the module never orders by itself: no Submit, Change, Cancel, Flatten or CreateOrder in ChartBridgeLanes.cs; it cancels and flattens
  // only through the agent's own CancelUnfilled and StartFlatten
  const lanes = read('ChartBridgeLanes.cs');
  assert.doesNotMatch(lanes, /\.(Submit|Change|Cancel|Flatten|CreateOrder)\(|ChartBridgeOrders\.(Place|Submit|Flatten|Cancel)/);
  assert.match(lanes, /CancelUnfilled\("lane " \+ Id \+ " disarmed/);
  assert.match(lanes, /StartFlatten\("lane " \+ Id \+ " disarmed with its flatten", false, null, false, true\)/);
  assert.doesNotMatch(lanes, /[–—]/, 'no em or en dashes');
  // the agent's plan checks gain one refusal for a lane (check 2), and keep every other line
  const ag = read('ChartBridgeAgents.cs');
  assert.match(ag, /string lane = LaneEntryProblem\(\);[^\n]*\n\s*if \(lane != null\) return lane;\n\s*if \(sd != null\) return sd;/);
  assert.match(read('check/AgentHarness.cs'), /Lanes\(\);\s+\/\/ 0\.9\.0/);
  assert.match(read('check/orders.sh'), /ChartBridgeLanes\.cs/);
  assert.match(read('check/orders.sh'), /check\/LaneHarness\.cs/);
});

test('0.9.1: Anthony\'s rulings of 2026-12-16 and the review of c5068d7: only ChartBridge.cs (its version, the calendar line in /diag), ChartBridgeLanes.cs (the bot module), ChartBridgeAgents.cs (the bot side), ChartBridgeLegion.cs (the calendar line in the feed), ChartBridgeBot.cs (an accepted proposal marked as his) and ChartBridgeGroups.cs (the firm reading\'s freshness, the short day line in EntryCheck and its rule) change; every other add-on file is the 0.9.0 file byte for byte, the order path among them', () => {
  if (!/public const string Version = "0\.9\.1";/.test(read('ChartBridge.cs'))) return;   // a later release may change them
  const sha = t => crypto.createHash('sha256').update(t).digest('hex');
  const want = {
    'ChartBridgeAccounts.cs': '6ba01a33e340e885d455d42fbb0a29fa078aca84918599a4598ace3c01db23df',
    'ChartBridgeBars.cs': '8e6be0a8de33123c96614e6647c5f4494c61f788c2c41b4bc683263aba0fc693',
    'ChartBridgeCopier.cs': '72e1782b10e6689de51cd2f39535c0791347ec363ffbca6dcf0d6fd83fe00412',
    'ChartBridgeMerge.cs': 'c760c7b875ea5a318270958711107ac26faff88503323808f93e59bc37e1261a',
    'ChartBridgeOrderRecord.cs': 'de33b77a1d774d2ce8d11a5f3a8e927f1ff085c7d8f47259ff6a542d18ccc1f1',
    'ChartBridgeOrders.cs': '4e01b0f56f802dd9430d1689fb12cdcde3a5d886daf1d88f7971a986f5c09d16',
    'ChartBridgePin.cs': '8c6b28abf30cc716b7175fa3c1fd4e1cb9ca0c9407a19a03357830028481e3eb',
    'ChartBridgeRoll.cs': '1cd39102fd2e68f33a57413a10791006ab04db16d7e200fc4c579b6e359656e2',
    'ChartBridgeStops.cs': 'f2d74c58a904a5ba448ca5ebceb05f25b01d55642ddfdf1323b0c7dbf95f5d3c',
    'ChartBridgeStrategies.cs': '5540baeb3e1272a3a995cb2ff71330608e39351c2a636c2da451c435c59efffb',
    'ChartBridgeTape.cs': 'b5150cf7dbea2244da11d49511d163b4666a2403b9e21ebd10ea44a25da87fd1',
    'ChartBridgeTicks.cs': '0825a417cf632d9430198609e3fd9931ee016e631948e1baddb5ad9529b25019',
    'ChartBridgeV3.cs': '4ea9774ee3d30e619d1b849965b68565c24eed8f276194deaf93ee23242261dc',
  };
  const addons = JSON.parse(read('install-files.json')).addons.map(f => f.replace(/^nt8\//, ''));
  assert.deepStrictEqual(addons.filter(f => !want[f]).sort(), ['ChartBridge.cs', 'ChartBridgeAgents.cs', 'ChartBridgeBot.cs', 'ChartBridgeGroups.cs', 'ChartBridgeLanes.cs', 'ChartBridgeLegion.cs'], 'every add-on file is checked or named as changed');
  for (const [f, h] of Object.entries(want)) assert.strictEqual(sha(read(f).replace(/\r/g, '')), h, f + ' is the 0.9.0 file');
  // ChartBridge.cs: the 0.9.0 file but its version line and the calendar line in /diag
  const cb = read('ChartBridge.cs').replace(/\r/g, '');
  const vNow = /        public const string Version = "0\.9\.1";   \/\/ 0\.9\.1 [^\n]*? 0\.9\.0 \(the rebuild's bot module[^\n]*\n/.exec(cb);
  assert.ok(vNow, 'the 0.9.1 version line, its note before 0.9.0\'s');
  const calNow = /            b\.Append\(",\\"calendarWarning\\":"\)\.Append\(ChartBridgeLanes\.CalendarWarningJson\(\)\);[^\n]*\n/.exec(cb);
  assert.ok(calNow, 'the calendar line in /diag');
  assert.strictEqual(sha(cb.replace(vNow[0], 'VERSIONLINE\n').replace(calNow[0], '')), '3d52558f011148824345fc9c5f7f445d0a272762e60aa1ebf8ba6964ecce829f', 'ChartBridge.cs is the 0.9.0 file but the version line and the calendar line');
  // ChartBridgeBot.cs: the 0.9.0 file but its accepted proposal placed as Anthony's own (the short day rule never holds it)
  const bt = read('ChartBridgeBot.cs').replace(/\r/g, '');
  const btNow = '            string why, withdrawn;\n            ChartBridgeGroups.HandAccepted = true;   // 0.9.1: Anthony accepted it on the page: his own choice, never held by the short day rule\n            try { why = Place(p.S, p.Account, out placed); }\n            finally { ChartBridgeGroups.HandAccepted = false; }\n';
  assert.ok(bt.split(btNow).length === 2, 'the accept, once');
  assert.strictEqual(sha(bt.replace(btNow, '            string why = Place(p.S, p.Account, out placed), withdrawn;\n')), '22cf279f67321db64029c8b647c913674cfc208809aac48f5b96911998d8777b', 'ChartBridgeBot.cs is the 0.9.0 file but the accept');
  // ChartBridgeLegion.cs: the 0.9.0 file but the calendar line in the feed
  const lg = read('ChartBridgeLegion.cs').replace(/\r/g, '');
  const lgNow = /(\.Append\(LaneAlertsJson\(\)\))(   \/\/ 0\.9\.0: one line per disarm or hold, for Legion's alerts)\n\s*\.Append\(",\\"calendarWarning\\":"\)\.Append\(ChartBridgeLanes\.CalendarWarningJson\(\)\);[^\n]*\n/.exec(lg);
  assert.ok(lgNow, 'the calendar line in the feed');
  assert.strictEqual(sha(lg.replace(lgNow[0], lgNow[1] + ';' + lgNow[2] + '\n')), '40f823ae312f9585d326087ca637e12e44ddb075650c564891e413001298145c', 'ChartBridgeLegion.cs is the 0.9.0 file but the calendar line');
  // ChartBridgeAgents.cs (the bot side): ArmedForCopy (22b), the pick before a lane's entry (22d), a self-disarmed lane's flatten,
  // a Copilot proposal and its accept as Anthony's own
  const ag = read('ChartBridgeAgents.cs').replace(/\r/g, '');
  assert.ok(ag.includes('internal bool ArmedForCopy() { bool armed; lock (Sync) armed = mode != "shadow" || autoRestorePending; return armed && !LaneFlatBetweenSessions(); }'));
  assert.match(ag, /PickAtEntry pickAt = LanePickRead\(\);[^\n]*\n\s*lock \(PlaceGate\)\n\s*\{\n\s*string acct;\n\s*string why = Checks\(p, forAccount, forAccount != null, out acct\);\n\s*if \(why != null\) return why;\n\s*why = LanePickRefusal\(pickAt\);/);
  assert.ok(ag.includes('string why = m != "auto" && !LaneMayClose() ? "flatten is for auto mode only" : k ? "the kill switch is on" : null;'));
  // ChartBridgeGroups.cs: the 0.9.0 file but three places, each listed: the freshness (rule 2), the short day line in EntryCheck and
  // its rule (rule 3); every other line of the order path is the 0.9.0 line
  const g = read('ChartBridgeGroups.cs').replace(/\r/g, '');
  const freshNow = /        public const double FirmFreshMs = 150 \* 1000;   \/\/ 0\.9\.1 [^\n]*\n/.exec(g);
  const lineNow = /            if \(source != "page" && source != "copier" && !HandAccepted && !ShortDayRuleOffForCheck\) \{[^\n]*\n/.exec(g);
  const ruleNow = /        \/\/ 0\.9\.1 \(Anthony's rule 3, 2026-12-16: no trades on short days\)[\s\S]*?\n        \}\n\n(?=        private static List<ChartBridgeOrders\.GroupHolding> Holdings)/.exec(g);
  assert.ok(freshNow && lineNow && ruleNow, 'the three 0.9.1 places in ChartBridgeGroups.cs');
  // the Live lane (Bot-Lab rules 5a): The Desk's live type (prop on a bots-only PC), our own account outside the firm guards
  const liveNow = [
    [/public bool Archived, HasRules, LiveTyped, Own; public Dictionary<string, string> Rules; \}   \/\/ Own \(0\.9\.1[^\n]*\n/, 'public bool Archived, HasRules; public Dictionary<string, string> Rules; }   // HighClose (unreleased, the floor fix): The Desk\'s highest close as its JSON text, null when it gives none\n'],
    [/                r\.LiveTyped = r\.Kind == "live";[^\n]*\n                r\.Own = r\.LiveTyped && B\("own"\);[^\n]*\n/, ''],
    [/ \|\| r\.LiveTyped\)\)/, '))'],
    [/            if \(OwnLive\(name\)\) return false;[^\n]*\n/, ''],
    [/        \/\/ 0\.9\.1 \(Bot-Lab notes\/RULES\.md section 5a, the Live lane\)[\s\S]*?\n\n(?=        \/\/ ONE PC PER FIRM)/, ''],
    [/        private static volatile HashSet<string> liveListed;[^\n]*\n/, ''],
    [/            \/\/ 0\.9\.1 \(Bot-Lab rules 5a\): the accounts The Desk lists as OUR OWN live accounts[^\n]*\n            \/\/ [^\n]*\n            liveListed = [^\n]*\n/, ''],
    [/            foreach \(string x in seats \?\? Enumerable\.Empty<string>\(\)\) \{ string lh = LiveHoldWhy\(x\);[^\n]*\n/, ''],
    [/(            bool his = source == "page" \|\| source == "copier";[^\n]*\n)            if \(!his\) \{ string lh = LiveHoldWhy\(name\);[^\n]*\n(            if \(!FirmScope\(name\)\) return null;\n            bool trader = [^\n]*\n)/, '$2$1'],
  ];
  let g0 = g;
  for (const [re, was] of liveNow) { assert.ok(re.test(g0), 'the Live lane place ' + re); g0 = g0.replace(re, was); }
  assert.strictEqual(sha(g0.replace(freshNow[0], '        public const double FirmFreshMs = 10 * 60 * 1000;\n').replace(lineNow[0], '').replace(ruleNow[0], '')),
                     'cf1a49c5d54662c6cfb4d1d28a5dd5a6a1ee10ceb3c06365317c41317d44e9a1', 'ChartBridgeGroups.cs is the 0.9.0 file but the three listed places');
  assert.doesNotMatch(ruleNow[0] + lineNow[0], /Flatten\(|Cancel\(|Submit\(|Change\(|CreateOrder\(/, 'the short day rule only refuses a new entry');
  // the module still never orders by itself
  const lanes = read('ChartBridgeLanes.cs');
  assert.doesNotMatch(lanes, /\.(Submit|Change|Cancel|Flatten|CreateOrder)\(|ChartBridgeOrders\.(Place|Submit|Flatten|Cancel)/);
  assert.doesNotMatch(lanes, /[\u2013\u2014]/, 'no em or en dashes');
  assert.match(lanes, /code = "GO_SHORT_DAY"; why = shortDay;/);
  assert.match(read('check/LaneHarness.cs'), /Lanes091\(rf, pickPath\);/);
});

test('0.9.2: three more of the engine\'s exits: only ChartBridge.cs (its version), ChartBridgeAgents.cs (the plan fields and their checks) and ChartBridgeStrategies.cs (the exits on the engine\'s own bars) change; every other add-on file is the 0.9.1 file byte for byte, the order path\'s ChartBridgeOrders.cs among them', () => {
  if (!/public const string Version = "0\.9\.2";/.test(read('ChartBridge.cs'))) return;   // a later release may change them
  const sha = t => crypto.createHash('sha256').update(t).digest('hex');
  const want = {
    'ChartBridgeAccounts.cs': '6ba01a33e340e885d455d42fbb0a29fa078aca84918599a4598ace3c01db23df',
    'ChartBridgeBars.cs': '8e6be0a8de33123c96614e6647c5f4494c61f788c2c41b4bc683263aba0fc693',
    'ChartBridgeBot.cs': 'af48407b93bf6ca286d74378cc51423021cc70a3e403369ac12ac93b9f30cffe',
    'ChartBridgeCopier.cs': '72e1782b10e6689de51cd2f39535c0791347ec363ffbca6dcf0d6fd83fe00412',
    'ChartBridgeGroups.cs': '7a69d0fbc37babfef52c1480b7fc5fd7f8ecfc3166ef10f2b530d004865e6fab',
    'ChartBridgeLanes.cs': '5085d3b3369e419ccdcbf0bb013dd43a60c2e8301303b9072d7617991cd98755',
    'ChartBridgeLegion.cs': '1cff0e4f3e1e4d2e43817bf87c905de675237136d24175a51f86e268f2208a05',
    'ChartBridgeMerge.cs': 'c760c7b875ea5a318270958711107ac26faff88503323808f93e59bc37e1261a',
    'ChartBridgeOrderRecord.cs': 'de33b77a1d774d2ce8d11a5f3a8e927f1ff085c7d8f47259ff6a542d18ccc1f1',
    'ChartBridgeOrders.cs': '4e01b0f56f802dd9430d1689fb12cdcde3a5d886daf1d88f7971a986f5c09d16',
    'ChartBridgePin.cs': '8c6b28abf30cc716b7175fa3c1fd4e1cb9ca0c9407a19a03357830028481e3eb',
    'ChartBridgeRoll.cs': '1cd39102fd2e68f33a57413a10791006ab04db16d7e200fc4c579b6e359656e2',
    'ChartBridgeStops.cs': 'f2d74c58a904a5ba448ca5ebceb05f25b01d55642ddfdf1323b0c7dbf95f5d3c',
    'ChartBridgeTape.cs': 'b5150cf7dbea2244da11d49511d163b4666a2403b9e21ebd10ea44a25da87fd1',
    'ChartBridgeTicks.cs': '0825a417cf632d9430198609e3fd9931ee016e631948e1baddb5ad9529b25019',
    'ChartBridgeV3.cs': '4ea9774ee3d30e619d1b849965b68565c24eed8f276194deaf93ee23242261dc',
  };
  const addons = JSON.parse(read('install-files.json')).addons.map(f => f.replace(/^nt8\//, ''));
  assert.deepStrictEqual(addons.filter(f => !want[f]).sort(), ['ChartBridge.cs', 'ChartBridgeAgents.cs', 'ChartBridgeStrategies.cs'], 'every add-on file is checked or named as changed');
  for (const [f, h] of Object.entries(want)) assert.strictEqual(sha(read(f).replace(/\r/g, '')), h, f + ' is the 0.9.1 file');
  // ChartBridge.cs: the 0.9.1 file but its version line
  const cb = read('ChartBridge.cs').replace(/\r/g, '');
  const vNow = /        public const string Version = "0\.9\.2";   \/\/ 0\.9\.2 [^\n]*? 0\.9\.1 \(Anthony's rulings[^\n]*\n/.exec(cb);
  assert.ok(vNow, 'the 0.9.2 version line, its note before 0.9.1\'s');
  assert.strictEqual(sha(cb.replace(vNow[0], 'VERSIONLINE\n')), 'bcea52dc98f5b806428f4f6dcc5d36bec5c4c002ad5683fa88e591ab72c51ed7', 'ChartBridge.cs is the 0.9.1 file but the version line');
  // the new plan fields reach the order path only as an agent's Order Strategy keys, which a page's order is refused
  const st = read('ChartBridgeStrategies.cs'), ag = read('ChartBridgeAgents.cs');
  assert.match(st, /"restBare", "t1Session", "t1Band", "emaTrail", "emaLength" \};/);
  assert.match(st, /public bool AgentOnly \{ get \{ return [^}]*FirstSession != null \|\| Band > 0 \|\| EmaTrail > 0; \} \}/);
  assert.match(ag, /string five = PiecesFiveProblem\(p, split\);   \/\/ 0\.9\.2/);
  for (const f of ['ChartBridge.cs', 'ChartBridgeAgents.cs', 'ChartBridgeStrategies.cs']) assert.doesNotMatch(read(f), /[\u2013\u2014]/, f + ': no em or en dashes');
  assert.match(read('check/AgentHarness.cs'), /PiecesFive\(wall, px, vol, n, prior, run, fresh\);/);
});

test('0.9.3: the raw guard: only ChartBridgeTicks.cs changes (and ChartBridge.cs\'s version line and its config comment); every other add-on file is the 0.9.2 file byte for byte, the order path\'s ChartBridgeOrders.cs among them', () => {
  if (!/public const string Version = "0\.9\.3";/.test(read('ChartBridge.cs'))) return;   // a later release may change them
  const sha = t => crypto.createHash('sha256').update(t).digest('hex');
  const want = {
    'ChartBridgeAccounts.cs': '6ba01a33e340e885d455d42fbb0a29fa078aca84918599a4598ace3c01db23df',
    'ChartBridgeAgents.cs': 'abb32590f761f495e7109057a286d5662c3152d45595451dd3ad5d65addfcca1',
    'ChartBridgeBars.cs': '8e6be0a8de33123c96614e6647c5f4494c61f788c2c41b4bc683263aba0fc693',
    'ChartBridgeBot.cs': 'af48407b93bf6ca286d74378cc51423021cc70a3e403369ac12ac93b9f30cffe',
    'ChartBridgeCopier.cs': '72e1782b10e6689de51cd2f39535c0791347ec363ffbca6dcf0d6fd83fe00412',
    'ChartBridgeGroups.cs': '7a69d0fbc37babfef52c1480b7fc5fd7f8ecfc3166ef10f2b530d004865e6fab',
    'ChartBridgeLanes.cs': '5085d3b3369e419ccdcbf0bb013dd43a60c2e8301303b9072d7617991cd98755',
    'ChartBridgeLegion.cs': '1cff0e4f3e1e4d2e43817bf87c905de675237136d24175a51f86e268f2208a05',
    'ChartBridgeMerge.cs': 'c760c7b875ea5a318270958711107ac26faff88503323808f93e59bc37e1261a',
    'ChartBridgeOrderRecord.cs': 'de33b77a1d774d2ce8d11a5f3a8e927f1ff085c7d8f47259ff6a542d18ccc1f1',
    'ChartBridgeOrders.cs': '4e01b0f56f802dd9430d1689fb12cdcde3a5d886daf1d88f7971a986f5c09d16',
    'ChartBridgePin.cs': '8c6b28abf30cc716b7175fa3c1fd4e1cb9ca0c9407a19a03357830028481e3eb',
    'ChartBridgeRoll.cs': '1cd39102fd2e68f33a57413a10791006ab04db16d7e200fc4c579b6e359656e2',
    'ChartBridgeStops.cs': 'f2d74c58a904a5ba448ca5ebceb05f25b01d55642ddfdf1323b0c7dbf95f5d3c',
    'ChartBridgeStrategies.cs': '56664c59347830dea32511c0e3149cf4bbb267f041a674010dae333e503ff0ad',
    'ChartBridgeTape.cs': 'b5150cf7dbea2244da11d49511d163b4666a2403b9e21ebd10ea44a25da87fd1',
    'ChartBridgeV3.cs': '4ea9774ee3d30e619d1b849965b68565c24eed8f276194deaf93ee23242261dc',
  };
  const addons = JSON.parse(read('install-files.json')).addons.map(f => f.replace(/^nt8\//, ''));
  assert.deepStrictEqual(addons.filter(f => !want[f]).sort(), ['ChartBridge.cs', 'ChartBridgeTicks.cs'], 'every add-on file is checked or named as changed');
  for (const [f, h] of Object.entries(want)) assert.strictEqual(sha(read(f).replace(/\r/g, '')), h, f + ' is the 0.9.2 file');
  // ChartBridge.cs: the 0.9.2 file but its version line's new start and three comment lines on the new settings
  let cb = read('ChartBridge.cs').replace(/\r/g, '');
  const vNow = /public const string Version = "0\.9\.3";   \/\/ 0\.9\.3 \(Infrastructure Directive 005 T1\.7[^\n]*?no order path change\. 0\.9\.2 \(/.exec(cb);
  assert.ok(vNow, 'the 0.9.3 version line, its note before 0.9.2\'s');
  cb = cb.replace(vNow[0], 'public const string Version = "0.9.2";   // 0.9.2 (');
  const cfg = /        \/\/   rawArchive = <full path>[^\n]*\n(        \/\/                                  [^\n]*\n){2}/.exec(cb);
  assert.ok(cfg, 'the three config comment lines');
  assert.strictEqual(sha(cb.replace(cfg[0], '')), '55976ed59ba72c3420435c6ca45ef03fa5d731450f9c5da34230c5f8caac762b', 'ChartBridge.cs is the 0.9.2 file but those lines');
  // the ticks file: the guard is on every delete of a file that holds trades, and it never orders
  const t = read('ChartBridgeTicks.cs');
  assert.doesNotMatch(t, /\.(Submit|Change|Cancel|Flatten|CreateOrder)\(|ChartBridgeOrders\./);
  assert.doesNotMatch(t, /Directory\.Delete\(/, 'never a folder deleted');
  for (const f of ['ChartBridge.cs', 'ChartBridgeTicks.cs', 'check/TicksHarness.cs']) assert.doesNotMatch(read(f), /[\u2013\u2014]/, f + ': no em or en dashes');
  assert.match(read('check/BarsHarness.cs'), /TicksRawGuard\(dir\);/);
});

test('0.9.4: an agent\'s own flatten, its own orders only: one call and its comment in ChartBridgeAgents.cs, and ChartBridge.cs\'s version line; every other add-on file is the 0.9.3 file byte for byte', () => {
  if (!/public const string Version = "0\.9\.4";/.test(read('ChartBridge.cs'))) return;   // a later release may change them
  const sha = t => crypto.createHash('sha256').update(t).digest('hex');
  const want = {
    'ChartBridgeAccounts.cs': '6ba01a33e340e885d455d42fbb0a29fa078aca84918599a4598ace3c01db23df',
    'ChartBridgeBars.cs': '8e6be0a8de33123c96614e6647c5f4494c61f788c2c41b4bc683263aba0fc693',
    'ChartBridgeBot.cs': 'af48407b93bf6ca286d74378cc51423021cc70a3e403369ac12ac93b9f30cffe',
    'ChartBridgeCopier.cs': '72e1782b10e6689de51cd2f39535c0791347ec363ffbca6dcf0d6fd83fe00412',
    'ChartBridgeGroups.cs': '7a69d0fbc37babfef52c1480b7fc5fd7f8ecfc3166ef10f2b530d004865e6fab',
    'ChartBridgeLanes.cs': '5085d3b3369e419ccdcbf0bb013dd43a60c2e8301303b9072d7617991cd98755',
    'ChartBridgeLegion.cs': '1cff0e4f3e1e4d2e43817bf87c905de675237136d24175a51f86e268f2208a05',
    'ChartBridgeMerge.cs': 'c760c7b875ea5a318270958711107ac26faff88503323808f93e59bc37e1261a',
    'ChartBridgeOrderRecord.cs': 'de33b77a1d774d2ce8d11a5f3a8e927f1ff085c7d8f47259ff6a542d18ccc1f1',
    'ChartBridgeOrders.cs': '4e01b0f56f802dd9430d1689fb12cdcde3a5d886daf1d88f7971a986f5c09d16',
    'ChartBridgePin.cs': '8c6b28abf30cc716b7175fa3c1fd4e1cb9ca0c9407a19a03357830028481e3eb',
    'ChartBridgeRoll.cs': '1cd39102fd2e68f33a57413a10791006ab04db16d7e200fc4c579b6e359656e2',
    'ChartBridgeStops.cs': 'f2d74c58a904a5ba448ca5ebceb05f25b01d55642ddfdf1323b0c7dbf95f5d3c',
    'ChartBridgeStrategies.cs': '56664c59347830dea32511c0e3149cf4bbb267f041a674010dae333e503ff0ad',
    'ChartBridgeTape.cs': 'b5150cf7dbea2244da11d49511d163b4666a2403b9e21ebd10ea44a25da87fd1',
    'ChartBridgeTicks.cs': '08ad8ccfc0552a7bc463fcb766272c96b337e098f53194d3df0312989d65baa9',
    'ChartBridgeV3.cs': '4ea9774ee3d30e619d1b849965b68565c24eed8f276194deaf93ee23242261dc',
  };
  const addons = JSON.parse(read('install-files.json')).addons.map(f => f.replace(/^nt8\//, ''));
  assert.deepStrictEqual(addons.filter(f => !want[f]).sort(), ['ChartBridge.cs', 'ChartBridgeAgents.cs'], 'every add-on file is checked or named as changed');
  for (const [f, h] of Object.entries(want)) assert.strictEqual(sha(read(f).replace(/\r/g, '')), h, f + ' is the 0.9.3 file');
  const back = (t, now, was) => { assert.strictEqual(t.split(now).length, 2, 'once: ' + now.slice(0, 60)); return t.replace(now, () => was); };
  let a = read('ChartBridgeAgents.cs').replace(/\r/g, '');
  a = back(a, 'StartFlatten("flatten from agent " + Id, false, seat, false, true)', 'StartFlatten("flatten from agent " + Id, false, seat)');
  a = back(a, ' 0.9.4 (Legion amendment 002): its own\n        // orders only, as Kill all: an order placed by hand, the bot\'s or the copier\'s stays.\n', '\n');
  assert.strictEqual(sha(a), 'abb32590f761f495e7109057a286d5662c3152d45595451dd3ad5d65addfcca1', 'ChartBridgeAgents.cs is the 0.9.3 file but that call');
  assert.match(a, /if \(flatHours\) StartFlatten\(AtFlatTime\(r, etNow\)[^\n]*, true, null, AtFlatTime\(r, etNow\)\);/, 'the flat time is unchanged');
  const cb = read('ChartBridge.cs').replace(/\r/g, '');
  const vNow = /public const string Version = "0\.9\.4";   \/\/ 0\.9\.4 \(Legion amendment 002[^\n]*?the flat time is unchanged\. 0\.9\.3 \(/.exec(cb);
  assert.ok(vNow, 'the 0.9.4 version line, its note before 0.9.3\'s');
  assert.strictEqual(sha(cb.replace(vNow[0], 'public const string Version = "0.9.3";   // 0.9.3 (')), '77de59d32b277b293c4303116e7371a8d5bce686d43b6f278ff484d7532711a0', 'ChartBridge.cs is the 0.9.3 file but that line');
});

/* the review of 93 (NOTE 10): a pin test that returns early reads "ok"; that is how 0.6.20 lost this one. A ChartBridge version
   this file does not know now FAILS, so each release re-pins on purpose (add the version below with its listed changes). */
test('the pin tests know this ChartBridge version (a new release re-pins on purpose)', () => {
  const v = (/public const string Version = "([0-9.]+)";/.exec(read('ChartBridge.cs')) || [])[1];
  assert.ok(['0.6.19', '0.6.20', '0.6.21', '0.6.22', '0.6.23', '0.6.24', '0.6.25', '0.6.26', '0.6.27', '0.6.28', '0.7.0', '0.7.1', '0.7.2', '0.8.0', '0.8.1', '0.8.2', '0.8.3', '0.9.0', '0.9.1', '0.9.2', '0.9.3', '0.9.4'].includes(v), 'ChartBridge ' + v + ' is not pinned here: re-pin test/nt8-record.test.js for it');
});

test('0.6.19: the day\'s profit stop: only ChartBridgeAgents.cs changed; every other add-on file but ChartBridge.cs (its version) is the 0.6.18 file byte for byte, the groups and the order path included', () => {
  if (!/public const string Version = "0\.6\.(19|2[01])";/.test(read('ChartBridge.cs'))) return;   // 0.6.20 and 0.6.21 hold the same pins (0.6.21 adds two lines to the groups file, listed below); a later release may change them
  const sha = t => crypto.createHash('sha256').update(t).digest('hex');
  const want = {
    'ChartBridgeAccounts.cs': 'a4a777575ab85bb10de21e9da32b7d785e6d5b17e1484ec280e41baab7d22da3',
    'ChartBridgeBars.cs': '7a9de59769499d804767461f67f8442c7a44a04b8b8bfae8cf6f4879b5186664',
    'ChartBridgeBot.cs': '33ca2af1f1867f14ab188f659ad63210933801b62c951234255972111fef84b1',
    'ChartBridgeCopier.cs': 'bb90a637610b3b56236c6cfba014c1a1db40110f2b821bbeecf7778f2f4e6e49',
    'ChartBridgeMerge.cs': '7aa31e37d38c1875eb236e1575d20f49ed31c1e2c08fc9d265d5aa7e0a32952c',
    'ChartBridgeOrderRecord.cs': 'de33b77a1d774d2ce8d11a5f3a8e927f1ff085c7d8f47259ff6a542d18ccc1f1',
    'ChartBridgeOrders.cs': '8e15e56a06b1f2597b5ff1ecebccba724b27a019819fa691b9f0a30c16bfaffd',
    'ChartBridgePin.cs': '8c6b28abf30cc716b7175fa3c1fd4e1cb9ca0c9407a19a03357830028481e3eb',
    'ChartBridgeStops.cs': 'f2d74c58a904a5ba448ca5ebceb05f25b01d55642ddfdf1323b0c7dbf95f5d3c',
    'ChartBridgeStrategies.cs': '968179e96aa887424b9df26148f8ae65bc3c60238f6f9de90f238e7781ab9193',
    'ChartBridgeTape.cs': 'b5150cf7dbea2244da11d49511d163b4666a2403b9e21ebd10ea44a25da87fd1',
    'ChartBridgeTicks.cs': 'def1e998f0e49dda1287d5422a6375ea8152646f62e86bc0c34d34b219cb7851',
    'ChartBridgeV3.cs': '4ea9774ee3d30e619d1b849965b68565c24eed8f276194deaf93ee23242261dc',
  };
  const addons = JSON.parse(read('install-files.json')).addons.map(f => f.replace(/^nt8\//, ''));
  assert.deepStrictEqual(addons.filter(f => !want[f]).sort(), ['ChartBridge.cs', 'ChartBridgeAgents.cs', 'ChartBridgeGroups.cs'], 'every add-on file is checked or named as changed');
  for (const [f, h] of Object.entries(want)) assert.strictEqual(sha(read(f).replace(/\r/g, '')), h, f + ' is the 0.6.18 file');
  // The review of 88 and its second look (F6, D2; B4: pinned by the exact diff, never by stripping lines): ChartBridgeGroups.cs
  // gains only the profit side of the day's number. Every added line and every changed line is listed here word for word;
  // undone, the file is the 0.6.18 file byte for byte, so the loss side (Realized and every room) cannot change unseen.
  const undo = (text, added, changed) => {
    let lines = text.replace(/\r/g, '').split('\n');
    for (const [now, was] of changed) {
      assert.strictEqual(lines.filter(l => l === now).length, 1, 'a changed line is there once: ' + now.trim().slice(0, 80));
      lines = lines.map(l => (l === now ? was : l));
    }
    for (const a of added) {
      const at = lines.indexOf(a);
      assert.ok(at >= 0, 'an added line is there: ' + a.trim().slice(0, 80));
      lines.splice(at, 1);
    }
    return lines.join('\n');
  };
  const groupsAdded = ["            // 0.6.19 (the review of 88, F6): the day's number for a PROFIT stop (realized plus open). After a late start (ChartBridge", "            // started after 18:02 ET) the realized part is the LARGER of ChartBridge's own figure and NinjaTrader's (Realized keeps the", "            // smaller, right for a loss limit); null, with ProfitWhy, when it is not known. Read by the agents' day stop only.", "            public double? ProfitPnl;", "            public string ProfitWhy;", "            // D2: in the first second after 18:00 ET, before the groups' tick rolls the day start, NinjaTrader's realized may", "            // still be yesterday's: while a day start of another session is held, the profit side is not known (never latched)", "            public const string RollPendingWhy = \"the new session's day start is not read yet (18:00 ET)\";", "            double? profitReal = null;   // F6", "            string profitWhy = null;     // the review of 88's second look (D2)", "            n.ProfitPnl = profitReal.HasValue && n.Unrealized.HasValue ? profitReal.Value + n.Unrealized.Value : (double?)null;", "            n.ProfitWhy = n.ProfitPnl.HasValue ? null : profitWhy ?? (profitReal.HasValue ? \"NinjaTrader gives no open P&L for this account\" : realWhy);"];
  const groupsChanged = [["                if (!late) { n.Realized = comp; realSrc = \"computed\"; profitReal = comp; }", "                if (!late) { n.Realized = comp; realSrc = \"computed\"; }"], ["                else if (ntReal.HasValue) { n.Realized = Math.Min(comp, ntReal.Value); realSrc = ntReal.Value < comp ? \"ninjatrader\" : \"computed\"; profitReal = Math.Max(comp, ntReal.Value); }", "                else if (ntReal.HasValue) { n.Realized = Math.Min(comp, ntReal.Value); realSrc = ntReal.Value < comp ? \"ninjatrader\" : \"computed\"; }"], ["            else if (ntReal.HasValue) { n.Realized = ntReal; realSrc = \"ninjatrader\"; realWhy = null; if (mark == null || mark.Session == n.Session) profitReal = ntReal; else profitWhy = Numbers.RollPendingWhy; }", "            else if (ntReal.HasValue) { n.Realized = ntReal; realSrc = \"ninjatrader\"; realWhy = null; }"]];
  // 0.6.21: accountState carries the profit side to the runner: two more added lines, both in AccountStateJson, word for word
  const v21 = /public const string Version = "0\.6\.21";/.test(read('ChartBridge.cs'));
  const groups21 = ["                b.Append(\",\\\"profitToday\\\":null,\\\"profitWhy\\\":\").Append(CbJson.Str(\"the agent's account is None\"));   // 0.6.21",
    "                b.Append(\",\\\"profitToday\\\":\").Append(Num(n.ProfitPnl)).Append(\",\\\"profitWhy\\\":\").Append(n.ProfitWhy == null ? \"null\" : CbJson.Str(n.ProfitWhy));   // 0.6.21: the day's number for a PROFIT stop and for the day's start (the larger realized figure after a late start), as the agents' day stop reads it; null with why when it is not known"];
  assert.strictEqual(sha(undo(read('ChartBridgeGroups.cs'), groupsAdded.concat(v21 ? groups21 : []), groupsChanged)), '95baae61b5c8d135d0a1b84e5a0c7fd13e63ff936d22da76170259bc2e4610ff', 'ChartBridgeGroups.cs: the 0.6.18 file but for the listed profit-side lines');
  if (v21) for (const l of groups21) assert.match(l, /^ {16}b\.Append\(",\\"profitToday\\":/, 'a 0.6.21 line only appends profitToday and profitWhy to the message');
  for (const [now, was] of groupsChanged) assert.strictEqual(now.replace(/ profitReal = [^;]+; \}$/, ' }').replace(/ if \(mark == null \|\| mark\.Session == n\.Session\) profitReal = ntReal; else profitWhy = Numbers\.RollPendingWhy; \}$/, ' }'), was, 'a changed line only adds the profit side: ' + was.trim());
  const codeOnly = src => src.replace(/\r/g, '').split('\n').map(l => l.replace(/^\s*\/\/.*$/, '').replace(/([;{})])\s*\/\/.*$/, '$1').replace(/\s+$/, '')).filter(l => l.length > 0).join('\n')
    .replace(/public const string Version = "[0-9.]+";/, 'public const string Version = "";');
  // the review of 90 (N6): the saved Auto file's second header line now says Auto ends at 17:00 ET (words only)
  const headerNow = '"# while this file names the agent\'s account and its trading day, Auto comes back once after a restart when flat; Auto ends at 17:00 ET and this file goes with it"';
  const header18 = '"# while this file names the agent\'s account, Auto is kept through the 17:00 ET reset and comes back once after a restart when flat"';
  assert.ok(read('ChartBridge.cs').includes(headerNow));
  // 0.6.20 added one line to ChartBridge.cs, the /roster route; taken out, the code is the 0.6.17 code still
  const route20 = '                if (path == "/roster") { ChartBridgeRoster.Serve(ctx); return; }   // 0.6.20 (C2): the Lab\'s roster files, read only (ChartBridgeAgents.cs)\n';
  const v19 = /public const string Version = "0\.6\.19";/.test(read('ChartBridge.cs'));
  if (!v19) assert.ok(read('ChartBridge.cs').replace(/\r/g, '').includes(route20), 'the /roster route is one line');
  assert.strictEqual(sha(codeOnly(read('ChartBridge.cs').replace(/\r/g, '').replace(route20, '').replace(headerNow, header18))), '23d9603f53f0e3dd79af59b20560b2a361230ee2c3f147528a762413481311ba', 'ChartBridge.cs: the 0.6.17 code still (the version and its comment only changed; since 0.6.20 the one /roster route line)');
  // the flatten is the trader's own (ChartBridgeAgents.cs): the groups file has no word of the day stop
  assert.ok(!/dayStop|DayStop|daystop/.test(read('ChartBridgeGroups.cs')) && !/dayStop|DayStop|daystop/.test(read('ChartBridgeOrders.cs')), 'nothing of the day stop in the groups or the order path');
  const harness = {
    'check/OrdersHarness.cs': '9467dda85c9cf43848d34ccc9c7d8482df41eaabe38b75e1e2511651c032c807',
    'check/CopierHarness.cs': 'a14a4b5d06029af0932b53bc5e288c23d38ede2ba2e38577955b19435d1b74da',
    'check/BotHarness.cs': '3c386b128226e817f8c88e17174c6ff64a8826e86878cb4b07908cf78872487d',
    'check/StrategiesHarness.cs': '735be80f3fe11fba6ad72bab5efc115ef1b78bca13025374990c3c3f5fd428cf',
    'check/MergeHarness.cs': '23af52cfc7de7310e70a521fedb190180a8ef28710ad97d66970d52053c3c3cf',
    'check/IntegrationHarness.cs': '1bdca6796709285b9252d0929f66a5cd9216765c2aff6001dca61b68d7d38c96',
    'check/Nt8Stubs.cs': 'e5aa806364ceb7470d845238e6ee3adc552525f4171784be5caeaa46569777c1',
  };
  if (!v19) delete harness['check/BotHarness.cs'];   // 0.6.20 and 0.6.21 add the /roster checks to it
  for (const [f, h] of Object.entries(harness)) assert.strictEqual(sha(read(f).replace(/\r/g, '')), h, f + ' is the 0.6.18 file');
  // GroupsHarness.cs gains only the checks of the profit side (F6, D2), listed word for word
  assert.strictEqual(sha(undo(read('check/GroupsHarness.cs'), ["        ChartBridgeGroups.Numbers pn = ChartBridgeGroups.Read(\"SIM-B\", simB, false);", "        Check(pn.Realized == -400 && pn.ProfitPnl == -150 && pn.ProfitWhy == null,", "              \"0.6.19 (the review of 88, F6): for a PROFIT stop the larger of the two (-100), plus open (-50): \" + pn.ProfitPnl + \"; the loss side keeps the smaller: \" + pn.Realized);", "        pn = ChartBridgeGroups.Read(\"SIM-B\", simB, false);", "        Check(!pn.ProfitPnl.HasValue && (pn.ProfitWhy ?? \"\").Contains(\"started mid-session\"), \"F6: no NinjaTrader realized after a late start: the profit side is not known, with why: \" + pn.ProfitWhy);", "        // D2 (the review of 88's second look): 18:00:00, before the tick rolls the day start: NinjaTrader's realized may still be", "        // yesterday's, so the profit side is not known (and never latched); the loss side reads as before", "        simB.Items[AccountItem.RealizedProfitLoss] = 700;", "        ClockEt(2026, 10, 16, 18, 0);", "        pn = ChartBridgeGroups.Read(\"SIM-B\", simB, false);", "        Check(!pn.ProfitPnl.HasValue && pn.ProfitWhy == ChartBridgeGroups.Numbers.RollPendingWhy && pn.Realized == 700,", "              \"D2: in the second after 18:00 before the day start rolls: no profit figure (\" + pn.ProfitWhy + \"); the loss side as before: \" + pn.Realized);", "        simB.Items[AccountItem.RealizedProfitLoss] = 0;"].concat(v21 ? ["        Check(st.Contains(\"\\\"pnlToday\\\":-450,\") && st.Contains(\"\\\"profitToday\\\":-150,\\\"profitWhy\\\":null\"),", "              \"0.6.21: accountState carries the profit side (-150) beside the loss side (-450), never the same number after a late start: \" + st);"] : []), [])), 'c9b37698b0c2643a28545b0631d2f820558f06bd8994056d8a10cce08c97a27a', 'check/GroupsHarness.cs: the 0.6.18 file but for the listed checks');
});

test('0.6.22: the lanes, the day\'s loss stop and the voice calls: the order path gains three listen-only lines, listed word for word; every other pinned file is the 0.6.18 file', () => {
  if (!/public const string Version = "0\.6\.2[2-5]";/.test(read('ChartBridge.cs'))) return;   // 0.6.23 holds the same pins (only ChartBridgeGroups.cs changes); 0.6.24 is release 1, whose changes (1.6b, 1.6c) are listed here; 0.6.25 holds the same pins (it changes ChartBridge.cs, ChartBridgeAgents.cs and ChartBridgeGroups.cs only, none pinned here); a later release re-pins on purpose
  const sha = t => crypto.createHash('sha256').update(t).digest('hex');
  const same = {
    'ChartBridgeBars.cs': '7a9de59769499d804767461f67f8442c7a44a04b8b8bfae8cf6f4879b5186664',
    // ChartBridgeBot.cs: release 1 step 1.6b (unreleased, the personal bot) changed it; its rules are BotHarness's (check:orders)
    // release 1 step 1.6c (unreleased, Cut half) re-pins these two: the copier gains CutHalfRefusal (a follower that is on is never
    // cut), Merge's freeze reads cutHalf's account and root as an order's; their rules are OrdersHarness's Cut half section (check:orders)
    // (the R12 review's changes to these two are listed in r12c below and put back before the pin is checked)
    'ChartBridgeCopier.cs': 'af309f8da530c682dd2a9e1a221dba5f52ae2fa887e9c6737ea01ebc26d7eabe',
    'ChartBridgeMerge.cs': 'ed51c05639cc48d0fde76f6cf4011159d5ac32d0b64785802d566805fd1f1956',
    'ChartBridgeOrderRecord.cs': 'de33b77a1d774d2ce8d11a5f3a8e927f1ff085c7d8f47259ff6a542d18ccc1f1',
    'ChartBridgePin.cs': '8c6b28abf30cc716b7175fa3c1fd4e1cb9ca0c9407a19a03357830028481e3eb',
    'ChartBridgeStops.cs': 'f2d74c58a904a5ba448ca5ebceb05f25b01d55642ddfdf1323b0c7dbf95f5d3c',
    'ChartBridgeTape.cs': 'b5150cf7dbea2244da11d49511d163b4666a2403b9e21ebd10ea44a25da87fd1',
    'ChartBridgeTicks.cs': 'def1e998f0e49dda1287d5422a6375ea8152646f62e86bc0c34d34b219cb7851',
    'ChartBridgeV3.cs': '4ea9774ee3d30e619d1b849965b68565c24eed8f276194deaf93ee23242261dc',
  };
  // release 1 step 1.6c, the R12 review of Cut half (F1 to F5): each block it changed, listed word for word as [the lines now, the 1.6c
  // lines they replaced]; put back, each file is its 1.6c pin. Their rules are OrdersHarness's R12 section (check:orders).
  const r12c = {
    'ChartBridgeOrders.cs': [
      [[
        "            lock (Sync) { PlanDeferred.Clear(); PlanWaitSince.Clear(); }",
        "            lock (Sync) { CutFlattened.Clear(); CutLegs.Clear(); }   // release 1 (1.6c)",
        "            MergeClear();   // 0.4.0 B4",
      ], [
        "            lock (Sync) { PlanDeferred.Clear(); PlanWaitSince.Clear(); }",
        "            lock (Sync) CutFlattened.Clear();   // release 1 (1.6c)",
        "            MergeClear();   // 0.4.0 B4",
      ]],
      [[
        "        // press or a stale page never cuts twice), under 2 contracts, a Cut half of this account and contract still filling, other",
        "        // exits working that Cut half does not shrink (an ATM or DOM bracket, a hand order, an agent's legs) which, with the close and",
        "        // ChartBridge's shrunk legs, could close more than the position (R12 F1), a stop or target to shrink that is being sent,",
        "        // changed or filled (R12 F2), an agent's pair (its legs are the agent's), a copier follower that is on or still holds copier",
        "        // positions or orders (the copier keeps its size), a Merge running there (checked again under PlaceLock, R12 F4). A cancel",
        "        // or change NinjaTrader refuses sends nothing more; a close it refuses changes the shrunk legs back (R12 F5). A leg whose",
        "        // change NinjaTrader does not make is shrunk again at once (CutLegUpdate, R12 F2).",
        "        private static readonly Regex CutNameRx = new Regex(\"^CB#([0-9a-f]{8}) exit cut q([0-9]{1,6})$\");",
      ], [
        "        // press or a stale page never cuts twice), under 2 contracts, a Cut half of this account and contract still filling, other",
        "        // exits already working that would close more than the position with it, an agent's pair (its legs are the agent's), a",
        "        // copier follower that is on (the copier keeps its size), a Merge running there.",
        "        private static readonly Regex CutNameRx = new Regex(\"^CB#([0-9a-f]{8}) exit cut q([0-9]{1,6})$\");",
      ]],
      [[
        "            if (owner != null) return \"Cut half: \" + where + \" belongs to agent \" + owner + \" (its stop and target are the agent's); use Flatten, or a market exit\";",
        "            string copier = ChartBridgeCopier.CutHalfRefusal(account);   // 0.4.0 copier: release 1 (1.6c): never on a follower that is on, or off and still holding (R12 F3)",
        "            if (copier != null) return copier;",
      ], [
        "            if (owner != null) return \"Cut half: \" + where + \" belongs to agent \" + owner + \" (its stop and target are the agent's); use Flatten, or a market exit\";",
        "            string copier = ChartBridgeCopier.CutHalfRefusal(account);   // 0.4.0 copier: release 1 (1.6c): never on a follower that is on",
        "            if (copier != null) return copier;",
      ]],
      [[
        "                bool buy = posNow < 0;   // the close buys back a short, sells a long",
        "                int cut = held / 2, keep = held - cut, pb, ps;",
        "                PendingOrders(account, inst, out pb, out ps);",
        "                // R12 F1: every exit on the closing side that may fill, each OCO group once at its largest (PendingOrders), less ChartBridge's",
        "                // own legs there by the same count (LegUnits): what is left is the exits Cut half does not shrink (an ATM or DOM bracket, a",
        "                // hand order or hand OCO, an agent's legs, a page exit). After the cut, those plus ChartBridge's legs (shrunk to keep, or",
        "                // fewer if they were fewer) and the close may never close more than the position: else a stop could flip the account.",
        "                List<Unit> units = LegUnits(WorkingLegs(account, inst));",
        "                int own = units.Where(u => u.Buy == buy).Sum(u => Math.Max(0, u.Left));",
        "                int other = Math.Max(0, (buy ? pb : ps) - own), ownAfter = Math.Min(own, keep);",
        "                if ((long)other + ownAfter + cut > held)",
        "                    return \"Cut half: \" + where + \" has other exits working for \" + other + \" of its \" + held + \" contracts (not ChartBridge's stop and target: an ATM or DOM bracket, a hand order, an agent's legs); with \" +",
        "                           cut + \" closed and ChartBridge's legs at \" + ownAfter + \" they could close more than the \" + keep + \" left, so nothing was sent (cancel them, or use Flatten)\";",
        "                // the legs to the size left, by the legs check's rule (cancel and change are only planned here)",
        "                List<Order> cancel = new List<Order>(), change = new List<Order>();",
        "                Dictionary<Order, int> was = new Dictionary<Order, int>();",
        "                foreach (Unit u in units) foreach (Order o in u.Legs) was[o] = o.Quantity;",
        "                ShrinkPlan(units, buy ? -keep : keep, cancel, change);",
        "                // R12 F2 (a): a leg being sent, changed or filled (breakeven or trailing moving it, a drag, a pair not yet accepted) may",
        "                // refuse the change: refused, nothing sent",
        "                Order busy = cancel.Concat(change).FirstOrDefault(o => o.OrderState != OrderState.Accepted && o.OrderState != OrderState.Working && o.OrderState != OrderState.TriggerPending);",
        "                if (busy != null)",
        "                {",
        "                    foreach (Order o in change) o.QuantityChanged = was[o];",
        "                    return \"Cut half: a stop or target on \" + where + \" is being sent, changed or filled (\" + busy.OrderState + \"); nothing was sent, try again\";",
        "                }",
        "                string tag = Guid.NewGuid().ToString(\"N\").Substring(0, 8);",
      ], [
        "                bool buy = posNow < 0;   // the close buys back a short, sells a long",
        "                int cut = held / 2, keep = held - cut, pb, ps, loneBuy, loneSell;",
        "                PendingOrders(account, inst, out pb, out ps, out loneBuy, out loneSell);",
        "                int lone = buy ? loneBuy : loneSell;   // exits already working there that are no bracket leg (a hand limit, a market exit)",
        "                if ((long)lone + cut > held)",
        "                    return \"Cut half: \" + where + \" has exits working for \" + lone + \" of its \" + held + \" contracts; closing \" + cut + \" more could pass the position, so nothing was sent (cancel them, or use Flatten)\";",
        "                // the legs to the size left, by the legs check's rule (cancel and change are only planned here)",
        "                List<Order> cancel = new List<Order>(), change = new List<Order>();",
        "                ShrinkPlan(LegUnits(WorkingLegs(account, inst)), buy ? -keep : keep, cancel, change);",
        "                string tag = Guid.NewGuid().ToString(\"N\").Substring(0, 8);",
      ]],
      [[
        "                    \"CB#\" + tag + \" exit cut q\" + cut.ToString(CultureInfo.InvariantCulture), NinjaTrader.Core.Globals.MaxDate, null);",
        "                lock (Sync)",
      ], [
        "                    \"CB#\" + tag + \" exit cut q\" + cut.ToString(CultureInfo.InvariantCulture), NinjaTrader.Core.Globals.MaxDate, null);",
        "                ChartBridgeGroups.NoteNewOrder(account, inst, close, buy);   // 0.5.8 Q-EXIT (b): an exit of the position, as any page order",
        "                lock (Sync)",
      ]],
      [[
        "                }",
        "                // R12 F4: the Merge check again, under PlaceLock with the close in Ours (a Merge that started since MergeFreezeWhy is",
        "                // seen here; one that plans from now on sees the close, or this count, and is refused)",
        "                string merging = MergeCutCheck(account, inst);",
        "                if (merging != null)",
        "                {",
        "                    foreach (Order o in change) o.QuantityChanged = was[o];",
        "                    lock (Sync) { Ours.Remove(close); DropId(close); }",
        "                    return merging;",
        "                }",
        "                ChartBridgeGroups.NoteNewOrder(account, inst, close, buy);   // 0.5.8 Q-EXIT (b): an exit of the position, as any page order",
        "                // R12 F2 (b): each changed leg's planned size, watched while the close works (CutLegUpdate)",
        "                lock (Sync) foreach (Order o in change) CutLegs[o] = new CutLeg { Close = close, Planned = o.QuantityChanged, Keep = keep, Buy = buy };",
        "                // R12 F5: a refused cancel or change sends nothing more (the close is not sent)",
        "                try",
        "                {",
        "                    if (cancel.Count > 0) { NoteWeCancelSafe(() => cancel, \"Cut half\"); account.Cancel(cancel.ToArray()); }",
        "                    if (change.Count > 0) account.Change(change.ToArray());",
        "                }",
        "                catch (Exception ex)",
        "                {",
        "                    lock (Sync) { Ours.Remove(close); DropId(close); foreach (Order o in change) CutLegs.Remove(o); }",
        "                    Alarm(where + \": Cut half could not shrink the stop and target (\" + ex.Message + \"), so its close of \" + cut + \" was NOT sent; the legs may be partly cancelled or changed: check the stop in NinjaTrader\");",
        "                    return \"Cut half: NinjaTrader refused the stop and target change (\" + ex.Message + \"); the close was not sent\";",
        "                }",
        "                try { account.Submit(new[] { close }); }",
      ], [
        "                }",
        "                if (cancel.Count > 0) { NoteWeCancelSafe(() => cancel, \"Cut half\"); account.Cancel(cancel.ToArray()); }",
        "                if (change.Count > 0) account.Change(change.ToArray());",
        "                try { account.Submit(new[] { close }); }",
      ]],
      [[
        "                {",
        "                    // nothing was sent: the shrunk legs go back to the position held",
        "                    lock (Sync) { Ours.Remove(close); foreach (Order o in change) CutLegs.Remove(o); }",
        "                    string back = \"\";",
        "                    if (change.Count > 0)",
        "                    {",
        "                        foreach (Order o in change) o.QuantityChanged = was[o];",
        "                        try { account.Change(change.ToArray()); back = \"; ChartBridge changed its \" + change.Count + \" shrunk leg(s) back\"; }",
        "                        catch (Exception ex2) { back = \"; changing its \" + change.Count + \" shrunk leg(s) back failed too (\" + ex2.Message + \")\"; }",
        "                    }",
        "                    Alarm(where + \": Cut half could not send its close of \" + cut + \" (\" + ex.Message + \")\" + back + (cancel.Count > 0 ? \"; \" + cancel.Count + \" leg(s) it cancelled are gone\" : \"\") +",
        "                          \"; the position holds \" + held + \": check its stop in NinjaTrader\");",
        "                    return \"Cut half: NinjaTrader refused the close (\" + ex.Message + \")\";",
      ], [
        "                {",
        "                    lock (Sync) Ours.Remove(close);",
        "                    Alarm(where + \": Cut half could not send its close of \" + cut + \" (\" + ex.Message + \"); the stop and target were already shrunk to \" + keep + \" while the position holds \" + held + \": check NinjaTrader and add a stop\");",
        "                    return \"Cut half: NinjaTrader refused the close (\" + ex.Message + \")\";",
      ]],
      [[
        "                return null;",
        "            }",
        "        }",
        "",
        "        // R12 F2 (b): a leg Cut half shrank, while its close may fill or has filled. NinjaTrader may refuse the change (breakeven or",
        "        // trailing changing the stop at that moment, a drag, a pair not yet accepted) and leave the leg at its old size, over the",
        "        // position once the close fills. Seen at its next event (an error, or settled above the planned size): an alarm, and the legs",
        "        // shrunk again at once by the same rule (no SettleMs wait), once per cut; a second miss is said and left to the legs check.",
        "        private class CutLeg { public Order Close; public int Planned, Keep; public bool Buy, Retried, Said; }",
        "        private static readonly Dictionary<Order, CutLeg> CutLegs = new Dictionary<Order, CutLeg>();",
        "        private static void CutLegUpdate(Account account, Order o, ErrorCode error, string where)",
        "        {",
        "            CutLeg w;",
        "            lock (Sync) if (!CutLegs.TryGetValue(o, out w)) return;",
        "            bool closeLive = w.Close.Filled > 0 || MayFill(w.Close.OrderState);",
        "            bool settled = o.OrderState == OrderState.Accepted || o.OrderState == OrderState.Working || o.OrderState == OrderState.TriggerPending;",
        "            bool missed = error != ErrorCode.NoError || (settled && o.Quantity > w.Planned);",
        "            if (IsDone(o.OrderState) || !closeLive || (!missed && settled)) { lock (Sync) CutLegs.Remove(o); return; }   // done, the close failed (CutUpdate), or confirmed",
        "            if (!missed) return;   // still changing",
        "            bool retry;",
        "            lock (Sync)",
        "            {",
        "                if (w.Said) return;",
        "                w.Said = true;",
        "                retry = !w.Retried;",
        "                CutLegs.Remove(o);",
        "            }",
        "            string role = RoleFor(o);",
        "            if (!retry)",
        "            {",
        "                Alarm(where + \": Cut half: NinjaTrader again did not shrink the \" + (role ?? \"leg\") + \" to \" + w.Planned + \" (it is \" + o.Quantity + (error != ErrorCode.NoError ? \", \" + error : \"\") +",
        "                      \"); the legs may cover more than the position: check the stop and target in NinjaTrader (the legs check tries again)\");",
        "                return;",
        "            }",
        "            Alarm(where + \": Cut half: NinjaTrader did not shrink the \" + (role ?? \"leg\") + \" to \" + w.Planned + \" (it is \" + o.Quantity + (error != ErrorCode.NoError ? \", \" + error : \"\") +",
        "                  \"); ChartBridge shrinks the legs to the position again now\");",
        "            Instrument inst = o.Instrument;",
        "            int posNow = SignedPosition(account, inst), posEff = EffectivePosition(account, inst);",
        "            if (posNow == 0 || posEff == 0 || (posNow < 0) != w.Buy || (posEff < 0) != w.Buy)",
        "            {",
        "                Alarm(where + \": Cut half: the position is \" + posNow + \" (\" + posEff + \" with the fills not yet in it), so ChartBridge leaves the legs to the legs check; check the stop and target in NinjaTrader\");",
        "                return;   // flat, flipped or changing: never cancel legs on a reading that may be stale",
        "            }",
        "            int target = (w.Buy ? -1 : 1) * Math.Min(w.Keep, Math.Min(Math.Abs(posNow), Math.Abs(posEff)));   // the size left, or less if the position is smaller",
        "            List<Order> cancel = new List<Order>(), change = new List<Order>();",
        "            ShrinkPlan(LegUnits(WorkingLegs(account, inst)), target, cancel, change);",
        "            lock (Sync) foreach (Order c in change) CutLegs[c] = new CutLeg { Close = w.Close, Planned = c.QuantityChanged, Keep = w.Keep, Buy = w.Buy, Retried = true };",
        "            try",
        "            {",
        "                if (cancel.Count > 0) { NoteWeCancelSafe(() => cancel, \"Cut half\"); account.Cancel(cancel.ToArray()); }",
        "                if (change.Count > 0) account.Change(change.ToArray());",
        "            }",
        "            catch (Exception ex)",
        "            {",
        "                lock (Sync) foreach (Order c in change) CutLegs.Remove(c);",
        "                Alarm(where + \": Cut half could not shrink the legs again (\" + ex.Message + \"); check the stop and target in NinjaTrader\");",
        "            }",
      ], [
        "                return null;",
        "            }",
      ]],
      [[
        "            try { CutUpdate(account, o, where); } catch (Exception ex) { ChartBridgeServer.Log(\"Cut half check error: \" + ex.Message); }   // release 1 (1.6c)",
        "            try { CutLegUpdate(account, o, e.Error, where); } catch (Exception ex) { Alarm(where + \": Cut half leg check error (\" + ex.Message + \"); check the stop and target in NinjaTrader\"); }   // R12 F2 (b)",
        "            if ((o.OrderState == OrderState.Rejected || o.OrderState == OrderState.Cancelled) && IsExit(o) && o.Filled < o.Quantity)",
      ], [
        "            try { CutUpdate(account, o, where); } catch (Exception ex) { ChartBridgeServer.Log(\"Cut half check error: \" + ex.Message); }   // release 1 (1.6c)",
        "            if ((o.OrderState == OrderState.Rejected || o.OrderState == OrderState.Cancelled) && IsExit(o) && o.Filled < o.Quantity)",
      ]],
    ],
    'ChartBridgeCopier.cs': [
      [[
        "",
        "        // Release 1 (1.6c): Cut half on a copier follower is refused by MergeRefusal's rule (the R12 review F3): one that is on (the copier",
        "        // sizes the follower from the leader, and its stops are the copier's), or one that is off while the copier still follows",
        "        // something of its own there. On the leader it goes as any exit there (every leader exit is copied).",
        "        public static string CutHalfRefusal(Account account)",
      ], [
        "",
        "        // Release 1 (1.6c): Cut half on a copier follower that is on is refused (the copier sizes the follower from the leader, and its",
        "        // stops are the copier's); on the leader it goes as any exit there (every leader exit is copied).",
        "        public static string CutHalfRefusal(Account account)",
      ]],
      [[
        "            if (!Enabled || account == null) return null;",
        "            bool on, held;",
        "            lock (Lk)",
        "            {",
        "                Follower f = FollowerNamed(account.Name);",
        "                if (f == null) return null;",
        "                on = f.On;",
        "                held = !on && CopierOnAccountLocked(account.Name);",
        "            }",
        "            if (on) return \"Cut half: \" + account.Name + \" is a copier follower (the copier keeps its size from the leader); cut the leader, or use Flatten\";",
        "            if (held) return \"Cut half: \" + account.Name + \" is a copier follower (off) that still holds a copier position or orders (the copier manages those orders); use Flatten, or wait until the copier's part there is flat and done\";",
        "            return null;",
        "        }",
      ], [
        "            if (!Enabled || account == null) return null;",
        "            bool isFollower;",
        "            lock (Lk) { Follower f = FollowerNamed(account.Name); isFollower = f != null && f.On; }",
        "            return isFollower ? \"Cut half: \" + account.Name + \" is a copier follower (the copier keeps its size from the leader); cut the leader, or use Flatten\" : null;",
        "        }",
      ]],
    ],
    'ChartBridgeMerge.cs': [
      [[
        "        private static readonly Dictionary<string, MergeSwapState> MergeSwaps = new Dictionary<string, MergeSwapState>();   // account|contract",
        "        // Release 1 (1.6c, the R12 review F4): one count per account|contract, raised under MergeLock by each Cut half that passed its",
        "        // Merge check (its close already in Ours). MergeStart reads it before its plan and refuses the freeze when it moved meanwhile,",
        "        // so a Cut half and a Merge on one account and contract never both go: the one that checks second is refused.",
        "        private static readonly Dictionary<string, long> MergeCutGen = new Dictionary<string, long>();",
        "        private static readonly Dictionary<string, double> MergeChangedAt = new Dictionary<string, double>();   // account|contract -> last fill or position event",
      ], [
        "        private static readonly Dictionary<string, MergeSwapState> MergeSwaps = new Dictionary<string, MergeSwapState>();   // account|contract",
        "        private static readonly Dictionary<string, double> MergeChangedAt = new Dictionary<string, double>();   // account|contract -> last fill or position event",
      ]],
      [[
        "                running.AddRange(MergeLateRunning);   // fix4 (G1): a late placement sends nothing more either",
        "                MergeSwaps.Clear(); MergeCutGen.Clear(); MergeChangedAt.Clear(); MergeSeenFilled.Clear(); MergeHeldAlarms.Clear(); MergeFirstSeen.Clear(); MergeLates.Clear(); MergeFlattenAt.Clear();",
        "                mergeMarkerRead = false;",
      ], [
        "                running.AddRange(MergeLateRunning);   // fix4 (G1): a late placement sends nothing more either",
        "                MergeSwaps.Clear(); MergeChangedAt.Clear(); MergeSeenFilled.Clear(); MergeHeldAlarms.Clear(); MergeFirstSeen.Clear(); MergeLates.Clear(); MergeFlattenAt.Clear();",
        "                mergeMarkerRead = false;",
      ]],
      [[
        "            lock (MergeLock) return MergeSwaps.Values.Any(s => s.Account == a);",
        "        }",
        "",
        "        private static long MergeCutGenLocked(string key) { long g; MergeCutGen.TryGetValue(key, out g); return g; }",
        "",
        "        // Release 1 (1.6c, the R12 review F4): Cut half's Merge check, inside its PlaceLock block with its close already in Ours. Null",
        "        // and the count raised when no swap runs there; else why it is refused (nothing was sent).",
        "        private static string MergeCutCheck(Account a, Instrument i)",
        "        {",
        "            string key = PosKey(a, i);",
        "            lock (MergeLock)",
        "            {",
        "                if (MergeSwaps.ContainsKey(key)) return \"a Merge started on \" + Where(a, i) + \"; cutHalf is refused until it ends (Flatten is always accepted)\";",
        "                MergeCutGen[key] = MergeCutGenLocked(key) + 1;",
        "            }",
        "            return null;",
        "        }",
      ], [
        "            lock (MergeLock) return MergeSwaps.Values.Any(s => s.Account == a);",
        "        }",
      ]],
      [[
        "            MergeSwapState s = new MergeSwapState { Account = account, Instrument = inst, Root = root, Key = PosKey(account, inst), Cid = cid, Client = client, Where = Where(account, inst) };",
        "            long cutGen;",
        "            lock (MergeLock) MergeCutGen.TryGetValue(s.Key, out cutGen);   // release 1 (1.6c, R12 F4): a Cut half sent from here on refuses the freeze",
        "            // Integration (lane B1): breakeven and trailing paused on this account and contract before the stop prices are read,",
      ], [
        "            MergeSwapState s = new MergeSwapState { Account = account, Instrument = inst, Root = root, Key = PosKey(account, inst), Cid = cid, Client = client, Where = Where(account, inst) };",
        "            // Integration (lane B1): breakeven and trailing paused on this account and contract before the stop prices are read,",
      ]],
      [[
        "                    else if (MergeLateRunning.Any(x => x.Key == s.Key)) why = MergeLateBusy;   // minors (4): checked with the freeze, under one lock",
        "                    else if (MergeCutGenLocked(s.Key) != cutGen) why = \"a Cut half was just sent on \" + s.Where + \"; try Merge again in a moment\";   // release 1 (1.6c, R12 F4)",
        "                    else MergeSwaps[s.Key] = s;                                         // the freeze (step 1)",
      ], [
        "                    else if (MergeLateRunning.Any(x => x.Key == s.Key)) why = MergeLateBusy;   // minors (4): checked with the freeze, under one lock",
        "                    else MergeSwaps[s.Key] = s;                                         // the freeze (step 1)",
      ]],
    ],
  };
  const back = (f, text) => {
    for (const [now, was] of r12c[f]) { const n = now.join('\n') + '\n'; assert.strictEqual(text.split(n).length, 2, f + ': the R12 block is there once: ' + now.find(l => l.trim()).trim().slice(0, 80)); text = text.replace(n, was.join('\n') + '\n'); }
    return text;
  };
  for (const [f, h] of Object.entries(same)) assert.strictEqual(sha(r12c[f] ? back(f, read(f).replace(/\r/g, '')) : read(f).replace(/\r/g, '')), h, f + ' is the pinned file (0.6.18, or release 1 where it says so)');
  const without = (f, lines) => {
    let text = read(f).replace(/\r/g, '');
    for (const l of lines) { assert.strictEqual(text.split(l + '\n').length, 2, f + ': the added line is there once: ' + l.trim().slice(0, 80)); text = text.replace(l + '\n', ''); }
    return text;
  };
  const orders = ['            if (kind == "stop") ChartBridgeVoice.OnStopMoved(o, price);   // 0.6.22: listen only (to its fill price: Break even set)',
    '            ChartBridgeVoice.NoteFlatten(account, inst);   // 0.6.22: listen only (its close says Position closed)'];
  const strategies = ['                    ChartBridgeVoice.OnStopMoved(stop, d.Value);   // 0.6.22: listen only (breakeven, never a trailing move: only at its fill price)'];
  // release 1 step 1.6b (unreleased, Anthony 2026-11-18 "Bot tab + hard ceiling"): one line of gate 3 changes, the bot's cap only, listed word for word
  const r1b = ['            if (bot) cap = ChartBridgeBot.EntryCap(root, out capWhy);   // release 1 (1.6b, Anthony 2026-11-18 "Bot tab + hard ceiling"): the bot\'s size and the hard ceiling only, on the order and the position (gate 3\'s own count); config.txt\'s maxQty no longer caps the bot (the ticket\'s and the agents\' caps are unchanged)',
               '            if (bot) cap = Math.Min(cap, ChartBridgeBot.MaxQty);   // 0.4.0 bot: the 1 contract rail, on the order and the position (gate 3\'s own count)'];
  // release 1 step 1.6b, review R12 round 2: one read-only helper for the bot's day stop (both position readings), listed word for word
  const r12 = ['        // Release 1 (1.6b, review R12 round 2): read only, for the bot\'s day stop before it sends its flatten again. NinjaTrader\'s position',
    '        // on inst by both readings (listed, and with the fills not yet in it): 0 means already flat, so only executions are late.',
    '        internal static bool FlatByBothReadings(Account a, Instrument inst) { return a != null && inst != null && SignedPosition(a, inst) == 0 && EffectivePosition(a, inst) == 0; }'];
  // release 1 decision 3 (R12, 2026-11-18, bot only and the owner guard; unreleased): ChartBridgeOrders.cs gains the owner guard's line
  // in gate 3 and the bot's close (BotOwnerExposure, BotCover, BotCloseCancel, BotOursById, BotCloseSend), and FlattenForBot's two lines are
  // replaced; each listed word for word as [the lines now, the lines before], put back before the pin is checked. Their rules are
  // BotHarness's OwnerGuardCase, OwnerShare and OwnerUntold (check:orders).
  const d3guard = "            if (bot) { string guard = ChartBridgeBot.OwnerGuard(account, root); if (guard != null) return guard; }   // release 1 (decision 3b): the owner guard, here under the order lock as well, so a page order cannot slip in between";
  const d3 = [
    [[
      "        // 0.4.0 bot: the bot's flatten was v2 Flatten on the bot's account and root (FlattenForBot). Release 1 (decision 3a, 2026-11-18):",
      "        // gone; the bot closes only its own contracts (BotCloseCancel, then BotCloseSend, below).",
    ], [
      "        // 0.4.0 bot: the bot's flatten (auto mode only, ChartBridgeBot.cs): v2 Flatten on the bot's account and root.",
      "        public static string FlattenForBot(string root) { return Flatten(\"{\\\"account\\\":\" + CbJson.Str(ChartBridgeBot.BotAccount) + \",\\\"root\\\":\\\"\" + root + \"\\\"}\"); }",
    ]],
    [[
      "",
      "        // Release 1 (decision 3, 2026-11-18, \"bot only\" and the owner guard): the personal bot shares the personal account with",
      "        // Anthony, so it closes only its own contracts and enters only where nothing of his is held or working. Read only, never",
      "        // under ChartBridgeBot's lock.",
      "        //",
      "        // What on the bot's account and root is not the bot's, in words, or null: the position on the bot's contract minus the",
      "        // bot's followed size (botQty, signed), by either reading (listed, or with the fills not yet in it); a position (or a fill",
      "        // not yet in one) on another contract month of the root; and any order there that may still fill (NinjaTrader's list and",
      "        // ChartBridge's own just sent) that isBot does not claim.",
      "        // strict (R12 of decision 3, Anthony's rulings A and B): a position on the bot's contract counts only when both readings agree",
      "        // (the smaller of the two); otherwise either reading counts (the entries' guard: the careful side).",
      "        internal static string BotOwnerExposure(Account a, string root, int botQty, Func<Order, bool> isBot) { return BotOwnerExposure(a, root, botQty, isBot, false); }",
      "        internal static string BotOwnerExposure(Account a, string root, int botQty, Func<Order, bool> isBot, bool strict)",
      "        {",
      "            if (a == null || string.IsNullOrEmpty(root)) return null;",
      "            Instrument inst = ChartBridgeServer.InstrumentFor(root);",
      "            Func<Instrument, bool> onRoot = i => i != null && ((i.MasterInstrument != null && string.Equals(i.MasterInstrument.Name, root, StringComparison.OrdinalIgnoreCase)) || ChartBridgeServer.RootFor(i) == root);",
      "            string where = a.Name + \" \" + root;",
      "            if (inst != null)",
      "            {",
      "                int listed = SignedPosition(a, inst) - botQty, eff = EffectivePosition(a, inst) - botQty, own = listed != 0 ? listed : eff;",
      "                if (strict) own = Math.Sign(listed) == Math.Sign(eff) ? Math.Sign(listed) * Math.Min(Math.Abs(listed), Math.Abs(eff)) : 0;",
      "                if (own != 0) return where + \" holds \" + Math.Abs(own) + \" contract\" + (Math.Abs(own) == 1 ? \"\" : \"s\") + (own > 0 ? \" long\" : \" short\") + \" that \" + (Math.Abs(own) == 1 ? \"is\" : \"are\") + \" not the bot's\";",
      "            }",
      "            List<Position> positions;",
      "            lock (a.Positions) positions = a.Positions.ToList();",
      "            foreach (Position p in positions)",
      "                if (onRoot(p.Instrument) && !SameInstrument(p.Instrument, inst) && p.MarketPosition != MarketPosition.Flat && p.Quantity != 0)",
      "                    return where + \" holds a position in \" + p.Instrument.FullName + \" that is not the bot's\";",
      "            List<Order> orders;",
      "            lock (a.Orders) orders = a.Orders.ToList();",
      "            lock (Sync) foreach (Order o in Ours) if (o.Account == a && !orders.Contains(o)) orders.Add(o);",
      "            foreach (Order o in orders)",
      "                if (onRoot(o.Instrument) && MayFill(o.OrderState) && !isBot(o))",
      "                    return where + \" has a working order that is not the bot's (\" + (IsBuy(o) ? \"buy \" : \"sell \") + KindText(o.OrderType) + \" \" + Math.Max(0, o.Quantity - o.Filled) + \")\";",
      "            double now = ChartBridgeTime.NowUtcMs();",
      "            string prefix = a.Name + \"|\" + root + \" \", mine = inst != null ? PosKey(a, inst) : null;",
      "            lock (Moves)",
      "                foreach (KeyValuePair<string, List<double[]>> kv in Moves)",
      "                    if (kv.Key != mine && kv.Key.StartsWith(prefix, StringComparison.OrdinalIgnoreCase) && kv.Value.Where(m => now - m[1] <= MoveTtlMs).Sum(m => m[0]) != 0)",
      "                        return where + \" has a fill in \" + kv.Key.Substring(a.Name.Length + 1) + \" that is not the bot's\";",
      "            return null;",
      "        }",
      "",
      "        // How many of the bot's contracts on its side (dir: 1 long, -1 short) NinjaTrader's position holds by BOTH readings: the",
      "        // smaller of the two when both are on that side, else 0. The bot's close never sends more.",
      "        internal static int BotCover(Account a, Instrument inst, int dir)",
      "        {",
      "            if (a == null || inst == null || dir == 0) return 0;",
      "            int listed = SignedPosition(a, inst), eff = EffectivePosition(a, inst);",
      "            return Math.Sign(listed) == dir && Math.Sign(eff) == dir ? Math.Min(Math.Abs(listed), Math.Abs(eff)) : 0;",
      "        }",
      "",
      "        // The bot's own stop, target and entries cancelled for its close (decision 3a): only orders named the bot's (its trade's tag,",
      "        // or a bot entry), whatever the caller passed. Just before: its bracket is marked (a later fill of its entry still gets legs,",
      "        // with the alarm, as after Flatten) and its pairs are noted as cancelled by ChartBridge (not a stop lost with its target).",
      "        // Only the bot's bracket (tag): Anthony's brackets and orders on the same contract are never marked or cancelled. Returns how",
      "        // many cancels were sent.",
      "        private static readonly Regex BotEntryNameRx = new Regex(\"^CB#[0-9a-f]{8} bot s[0-9]{1,9} t[0-9]{1,9}$\");",
      "        internal static int BotCloseCancel(Account a, Instrument inst, string tag, List<Order> orders)",
      "        {",
      "            if (a == null || string.IsNullOrEmpty(tag) || orders == null) return 0;",
      "            List<Order> mine = orders.Where(o => o != null && o.Account == a && ((o.Name ?? \"\").StartsWith(\"CB#\" + tag + \" \", StringComparison.Ordinal) || BotEntryNameRx.IsMatch(o.Name ?? \"\"))).ToList();",
      "            if (mine.Count == 0) return 0;",
      "            lock (Sync)",
      "                foreach (Bracket br in BracketOfEntry.Values)",
      "                    if (br.Account == a && SameInstrument(br.Instrument, inst) && br.Tag == tag) br.AfterFlatten = true;",
      "            NoteWeCancelSafe(() => mine.Where(IsChartBridgeLeg).ToList(), \"the bot's close\");",
      "            a.Cancel(mine.ToArray());",
      "            ChartBridgeServer.Log(\"the bot's close: cancel sent for \" + mine.Count + \" of its own order(s) on \" + a.Name + \" \" + (inst != null ? inst.FullName : \"\") + \" (CB#\" + tag + \")\");",
      "            return mine.Count;",
      "        }",
      "",
      "        // R12 of decision 3, finding 5: a bot order (an entry, or the bot's close) ChartBridge has just sent on this account that NinjaTrader",
      "        // does not list yet, by its order id; else null.",
      "        private static readonly Regex BotCloseNameRx = new Regex(\"^CB#[0-9a-f]{8} bot close$\");",
      "        internal static Order BotOursById(Account a, string orderId)",
      "        {",
      "            if (a == null || string.IsNullOrEmpty(orderId)) return null;",
      "            lock (Sync) foreach (Order o in Ours) if (o.Account == a && o.OrderId == orderId && (BotEntryNameRx.IsMatch(o.Name ?? \"\") || BotCloseNameRx.IsMatch(o.Name ?? \"\"))) return o;",
      "            return null;",
      "        }",
      "",
      "        // The bot's close: one market order of qty on the bot's account and contract, the other side of the bot's position (dir),",
      "        // named \"CB#<tag> bot close\" (the bot's tag, so the bot follows its fill; never an entry and never a bracket leg). An exit:",
      "        // the account as Flatten checks it (no checkmark needed). Under the order lock, NinjaTrader's position is read again",
      "        // first: never more than it holds on that side by both readings, never against its side. Null when sent, else why not.",
      "        // R12 of decision 3, finding 4 (Anthony's ruling 2 of 2026-11-18, close and warn): under the same lock, the other exits that may",
      "        // still fill on the closing side (the bot's own stop and target are done by now) are counted; when with this close they are more",
      "        // than the position, the close still goes and `over` names them, so the bot raises an error. His orders are never changed.",
      "        internal static string BotCloseSend(Account a, Instrument inst, string tag, int dir, int qty, out Order sent, out string over)",
      "        {",
      "            sent = null; over = null;",
      "            string why;",
      "            Account account = ChartBridgeAccounts.On ? ChartBridgeAccounts.FindForExit(a.Name, out why) : FindAccount(a.Name, out why);",
      "            if (account == null) return why;",
      "            if (qty < 1 || (dir != 1 && dir != -1)) return \"nothing to close\";",
      "            Order x;",
      "            lock (PlaceLock)",
      "            {",
      "                int cover = BotCover(account, inst, dir);",
      "                if (qty > cover) return \"NinjaTrader's \" + (ChartBridgeServer.RootFor(inst) ?? inst.FullName) + \" position on \" + account.Name + \" holds \" + cover + \" on the bot's side by both readings, less than the \" + qty + \" to close (its executions are late, or it changed meanwhile)\";",
      "                int pb, ps;",
      "                PendingOrders(account, inst, out pb, out ps);",
      "                int other = dir > 0 ? ps : pb;",
      "                if (other + qty > cover)",
      "                    over = \"Anthony's own exits there (\" + other + \" to \" + (dir > 0 ? \"sell\" : \"buy\") + \", working) are more than his own \" + (cover - qty) + \" left once the bot's \" + qty + \" is closed: if they fill they open a position the other way; ChartBridge does not change them: check them in NinjaTrader\";",
      "                x = account.CreateOrder(inst, dir > 0 ? OrderAction.Sell : OrderAction.Buy, OrderType.Market, OrderEntry.Manual, TimeInForce.Day, qty, 0, 0, \"\",",
      "                    \"CB#\" + tag + \" bot close\", NinjaTrader.Core.Globals.MaxDate, null);",
      "                lock (Sync) { IdFor(x); Ours.Add(x); }   // counted in gate 3 at once",
      "                try { account.Submit(new[] { x }); }",
      "                catch (Exception ex) { lock (Sync) Ours.Remove(x); return \"the close could not be sent (\" + ex.Message + \")\"; }",
      "            }",
      "            sent = x;",
      "            ChartBridgeServer.Log(\"the bot's close sent: \" + (dir > 0 ? \"sell \" : \"buy \") + qty + \" \" + inst.FullName + \" at market on \" + account.Name + \" (CB#\" + tag + \")\");",
      "            return null;",
      "        }",
    ], []],
  ];
  const backD3 = text => {
    for (const [now, was] of d3) { const n = now.join('\n') + '\n'; assert.strictEqual(text.split(n).length, 2, 'ChartBridgeOrders.cs: the decision 3 block is there once: ' + now.find(l => l.trim()).trim().slice(0, 80)); text = text.replace(n, was.length ? was.join('\n') + '\n' : ''); }
    return text;
  };
  const ordersNow = back('ChartBridgeOrders.cs', backD3(without('ChartBridgeOrders.cs', orders.concat(r12, [d3guard]))));
  assert.strictEqual(ordersNow.split(r1b[0] + '\n').length, 2, 'ChartBridgeOrders.cs: the 1.6b gate 3 line is there once');
  // release 1 step 1.6c (unreleased, Anthony 2026-11-17, Cut half) re-pins ChartBridgeOrders.cs: the cutHalf command (CutHalf, CutUpdate),
  // the legs check's shrink taken out unchanged as ShrinkPlan for both; its rules are OrdersHarness's Cut half section (check:orders).
  // Before 1.6c this was 8e15e56a06b1f2597b5ff1ecebccba724b27a019819fa691b9f0a30c16bfaffd.
  assert.strictEqual(sha(ordersNow.replace(r1b[0] + '\n', r1b[1] + '\n')), '2a0dfd4f49d06d0723d0083079eb26f9055267ab66f6e4b1344624131a722a15', 'ChartBridgeOrders.cs: the 1.6c file but for the two voice lines and the 1.6b gate 3 line');
  assert.strictEqual(sha(without('ChartBridgeStrategies.cs', strategies)), '968179e96aa887424b9df26148f8ae65bc3c60238f6f9de90f238e7781ab9193', 'ChartBridgeStrategies.cs: the 0.6.18 file but for the one voice line');
  // each voice entry the order path calls is off unless config says voice = on, and catches everything it does
  const main = read('ChartBridge.cs');
  for (const m of ['NoteFlatten(Account a, Instrument i)', 'OnStopMoved(Order leg, double price)', 'OnFill(Account a, Order o, MarketPosition mp)']) {
    const at = main.indexOf('public static void ' + m);
    assert.ok(at > 0, m);
    assert.match(main.slice(at, at + 400), /\{\s*if \(!On \|\| [^\n]*\) return;\s*try\b/, m + ': off by default, then all of it in a try');
  }
});

test('0.6.9: the decision id: the group entry\'s PlaceOrder call unchanged, set and cleared around it, noted before Submit', () => {
  const g = read('ChartBridgeGroups.cs');
  const loop = body(g, 'private static string GroupPlaceLocked(');
  assert.match(loop, /ChartBridgeDecisions\.Begin\(decision, s\.Account\);[^\n]*\n\s*try \{ why = MergeFreezeWhy\("order", one, null\) \?\? PlaceOrder\(one, bracketBody, cid != null \? cid \+ ":" \+ \(i \+ 1\) : null, strategyBody\); \}\n\s*catch \(Exception ex\) \{ why = "ChartBridge error: " \+ ex\.Message; \}\n\s*finally \{ ChartBridgeDecisions\.End\(\); \}/);
  assert.match(body(g, 'public static void NoteNewOrder('), /ChartBridgeDecisions\.NoteCreated\(a, o\);/);
  const rec = read('ChartBridgeOrderRecord.cs');
  assert.match(body(rec, 'public static void NoteCreated('), /string d = current;\s*if \(d == null \|\| o == null \|\| a == null\) return;/, 'a thread-local read for every other order');
  assert.match(read('ChartBridge.cs'), /FillBy\(account, orderId, order\) \+ ChartBridgeDecisions\.FillField\(account, orderId, order\) \+ "\}";/);
  assert.match(body(rec, 'public static string FillField('), /return d == null \? "" : ",\\"decision_id\\":" \+ CbJson\.Str\(d\);/, 'no key at all on any other fill');
  assert.match(read('check/GroupsHarness.cs'), /DecisionIds\(\);/);
});

test('0.6.9 to 0.6.14: the 1 second bars; retired in 0.6.15 (Anthony 2026-11-03: everything from the ticks), the 1-minute bars and the gate as they were', () => {
  const b = read('ChartBridgeBars.cs');
  for (const gone of ['private static bool Plan1s(', 'private static Outcome Fetch1s(', 'BuildSeconds(', 'class SecondsBuilder', 'public static class ChartBridgeBars1sQueue', '"/api/bars-1s"', 'Rows1sPerPart', 'DefaultRoots1s']) assert.ok(!b.includes(gone), 'gone: ' + gone);
  // the window and the time limit the tick file's final pull shares, unchanged
  assert.match(b, /public static TimeSpan StartMargin1s = TimeSpan\.FromMinutes\(10\);/);
  assert.match(body(b, 'public static bool In1sWindow('), /return tod >= new TimeSpan\(16, 15, 0\) && tod < TimeSpan\.FromHours\(18\);/);
  assert.match(b, /public static int Request1sTimeoutMs = 180000;/);
  // the 1-minute bars: the same request through the gate and the same message
  assert.match(body(b, 'private static Outcome Fetch('), /ChartBridgeServer\.GateBars\(j\.Key, inst, fromNt, toNt, RequestTimeoutMs, stopping, t\);/);
  assert.match(b, /\.Append\(",\\"tf\\":\\"1m\\",\\"stamp\\":\\"open\\",\\"bars\\":\["\);/);
  assert.match(b, /"\/api\/bars"\);/);
  assert.match(read('check/BarsHarness.cs'), /Retired1s\(dir\);/);
  const cb = read('ChartBridge.cs');
  assert.match(cb, /: new BarsPeriod \{ BarsPeriodType = BarsPeriodType\.Tick, Value = 1, MarketDataType = MarketDataType\.Last \};/);
});

test('0.6.9: PROTOCOL documents the three, with versions; the CHANGELOG says what changed and what did not', () => {
  const p = read('PROTOCOL.md');
  for (const h of ['### 1 second bars to The Desk (0.6.9 to 0.6.14, contract v2; retired in 0.6.15)', '### The order record to The Desk (0.6.9)', '### The decision id of a group entry (0.6.9)']) assert.ok(p.includes(h), h);
  for (const k of ['`POST /api/order-events`', '`/api/bars-1s`', '`decision_id`', '`bv`', '`sv`', '`sides.method`', '`setRows`', '`quote`', '`change`', '`start`, `seq`', 'decisions.txt', 'bars1s/']) assert.ok(p.includes(k), k);
  const cl = fs.readFileSync(path.join(__dirname, '..', 'CHANGELOG.md'), 'utf8');
  const sec = cl.split('\n## ').find(x => /^ChartBridge 0\.6\.9 /.test(x)) || '';   // 1.39.1: no longer the newest entry
  assert.match(sec, /^ChartBridge 0\.6\.9 \(2026-10-24\)/);
  assert.match(sec, /\*\*Needs a recompile \(F5\)\*\*/);
  for (const f of ['ChartBridgeOrderRecord.cs', 'check/RecordHarness.cs', 'PROTOCOL.md']) assert.doesNotMatch(read(f), /[–—]/, f + ': no em or en dashes');
});
