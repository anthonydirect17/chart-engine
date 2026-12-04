// The per-PC updater (nt8/update-pc.ps1): the rules its files must keep, and its PowerShell tests
// (test/pc-updater.tests.ps1), run here with Windows PowerShell 5.1 on Windows (as on the trading PCs) or pwsh
// elsewhere; skipped when neither is installed.
const test = require('node:test');
const assert = require('node:assert');
const fs = require('node:fs');
const path = require('node:path');
const { spawnSync } = require('node:child_process');

const root = path.resolve(__dirname, '..');
const read = f => fs.readFileSync(path.join(root, f), 'utf8');
const manifest = JSON.parse(read('nt8/install-files.json'));
const compat = JSON.parse(read('live/COMPAT.json'));
const updater = read('nt8/update-pc.ps1');
const install = read('nt8/install.ps1');
const cbVersion = /public const string Version = "([^"]+)"/.exec(read('nt8/ChartBridge.cs'))[1];
const ver = v => v.split('.').map(Number);
const cmp = (a, b) => { const x = ver(a), y = ver(b); for (let i = 0; i < 3; i++) { if ((x[i] || 0) !== (y[i] || 0)) return (x[i] || 0) - (y[i] || 0); } return 0; };
// code only: PowerShell comment blocks and line comments may name the rules they keep
const code = text => text.replace(/<#[\s\S]*?#>/g, m => '\n'.repeat(m.split('\n').length - 1)).split('\n').map(l => l.replace(/(^|\s)#.*$/, '')).join('\n');

test('install-files.json: one list, every file there, the add-ons are exactly nt8/*.cs', () => {
  for (const f of manifest.www) assert.ok(fs.existsSync(path.join(root, f.from)), f.from);
  for (const f of manifest.addons) assert.ok(fs.existsSync(path.join(root, f)), f);
  const cs = fs.readdirSync(path.join(root, 'nt8')).filter(f => f.endsWith('.cs')).map(f => 'nt8/' + f).sort();
  assert.deepStrictEqual([...manifest.addons].sort(), cs);
  const to = manifest.www.map(f => f.to);
  assert.strictEqual(new Set(to).size, to.length, 'no target twice');
  assert.ok(to.includes('update-notice.js') && to.includes('index.html') && to.includes('src/chart-engine.js'));
  assert.ok(manifest.www.some(f => f.from === 'live/single.html' && f.to === 'single.html'), '1.22.0: single.html stays installed, as a stub that opens the workspace');
  assert.ok(!to.includes('update.json'), 'update.json is the updater\'s own file');
  assert.ok(manifest.www.every(f => !f.to.endsWith('.cs') && !f.from.endsWith('.cs')), 'no .cs file goes to www');
  // every page file the workspace (index.html) loads is installed (1.22.0: the single chart page is gone)
  for (const page of ['index.html']) {
    for (const src of read('live/' + page).match(/<(?:script|link)[^>]+(?:src|href)="([^":]+)"/g).map(t => /(?:src|href)="([^"]+)"/.exec(t)[1])) {
      const target = src.replace(/^\.\.\//, '');
      assert.ok(to.includes(target), page + ' loads ' + src + ', which is not installed');
    }
  }
});

test('install.ps1 and update-pc.ps1 read that list; install.ps1 names no file itself', () => {
  assert.match(install, /install-files\.json/);
  assert.match(updater, /\$script:ManifestPath = 'nt8\/install-files\.json'/);
  for (const f of manifest.www.concat(manifest.addons.map(a => ({ from: a })))) {
    assert.ok(!code(install).includes(path.basename(f.from)), 'install.ps1 names ' + f.from);
    // the updater names only the files it orders (Get-PageOrder) and the one it reads the version from
    const named = ['nt8/ChartBridge.cs', 'live/index.html', 'live/live.js', 'live/update-notice.js', 'live/workspace.js'];
    assert.ok(!code(updater).includes(path.basename(f.from)) || named.includes(f.from), 'update-pc.ps1 names ' + f.from);
  }
});

test('COMPAT.json follows package.json and the ChartBridge in this commit', () => {
  const pkg = JSON.parse(read('package.json'));
  assert.strictEqual(compat.page, pkg.version, 'COMPAT.json page = package.json version');
  assert.match(compat.minChartBridge, /^\d+\.\d+\.\d+$/);
  assert.ok(cmp(compat.minChartBridge, cbVersion) <= 0, `the page needs ChartBridge ${compat.minChartBridge}, newer than this commit's ${cbVersion}`);
  assert.deepStrictEqual({ page: compat.history[0].page, minChartBridge: compat.history[0].minChartBridge }, { page: compat.page, minChartBridge: compat.minChartBridge }, 'history starts with the current line');
});

test('add-on files are copied only by -InstallChartBridge and rollback-chartbridge -Flat after Anthony confirms, and by the scheduled check through its copy gate (plan step 5)', () => {
  const src = code(updater);
  const fnAt = i => src.slice(src.lastIndexOf('function ', i), src.lastIndexOf('function ', i) + 40).split(/[\s(]/)[1];
  // release 1 (the audit): rollback-chartbridge is the second hand path; plan step 5 (Anthony 2026-11-29): the scheduled
  // check's own copy (Invoke-SelfCopy) is the only other one
  const calls = [...src.matchAll(/Install-AddOnFiles\s+\$/g)];
  assert.deepStrictEqual(calls.map(m => fnAt(m.index)), ['Invoke-InstallChartBridge', 'Invoke-SelfCopy', 'Invoke-RollbackChartBridge'], 'one call in each path');
  const allow = [...src.matchAll(/\$script:AddOnWriteAllowed = \$true/g)];
  assert.deepStrictEqual(allow.map(m => fnAt(m.index)), ['Invoke-InstallChartBridge', 'Invoke-SelfCopy', 'Invoke-RollbackChartBridge']);
  const body = src.slice(src.indexOf('function Invoke-InstallChartBridge'), src.indexOf('function Invoke-Repair'));
  assert.ok(body.indexOf('Read-Host') < body.indexOf('$script:AddOnWriteAllowed = $true'), 'asks first (unless -Yes)');
  // the rollback: -Flat (Anthony's word that he is flat) before anything, then the set checked, then asked (unless -Yes)
  const rb = src.slice(src.indexOf('function Invoke-RollbackChartBridge'), src.indexOf('function Invoke-Pause'));
  const flat = rb.indexOf("if (-not $Flat) { return (Write-Verdict $false 'rollback-chartbridge needs -Flat");
  const lock = rb.indexOf('$lock = Enter-Lock'), chk = rb.indexOf('$set = Get-RollbackSet $state'), ask = rb.indexOf('Read-Host'), go = rb.indexOf('$script:AddOnWriteAllowed = $true');
  assert.ok(flat > 0 && lock > flat && chk > lock && ask > chk && go > ask, '-Flat, the lock, the set checked, asked, then copied: ' + [flat, lock, chk, ask, go].join(','));
  assert.match(rb, /if \(-not \$set\.ok\) \{ return \(Write-Verdict \$false \$set\.why\) \}/, 'a set that fails its check: nothing changed');
  assert.match(rb, /if \(Get-Field \$state\['chartBridge'\] 'mixed'\) \{ Save-State \$state; return \(Write-Verdict \$false/, 'never over a mix');
  assert.match(rb, /Install-AddOnFiles \$set\.stage \$state \$set\.backup/, 'through the same all-or-nothing copy, which keeps the files it replaces first');
  assert.ok(!/Copy-Item|Move-FileAtomic|Remove-Item|Remove-Dir/.test(rb.replace(/Install-AddOnFiles/g, '')), 'rollback-chartbridge writes AddOns only through Install-AddOnFiles');
  const rset = src.slice(src.indexOf('function Get-RollbackSet'), src.indexOf('function Invoke-RollbackChartBridge'));
  assert.ok(rset.length > 0 && !/Copy-Item|Move-|Write-[^L]|Set-Content|Remove-Item|Remove-Dir|Replace\(|Save-State/.test(rset), 'Get-RollbackSet only reads');
  for (const why of ['is incomplete', 'does not match the sha256 recorded when it was kept', 'has no record of the set it replaced', 'is no longer there']) assert.ok(rset.includes(why), 'refuses: ' + why);
  // the R12 review of the cut: AddOns must hold what the last install wrote, and the kept set must differ from it
  for (const why of ['AddOns changed since the last install: ', 'the kept set is the same as the files in AddOns: nothing to go back to; nothing changed']) assert.ok(rset.includes(why), 'refuses: ' + why);
  assert.match(src, /backup = \$kept; backupHashes = \$keptSums; afterHashes = \$copy\.after \}/, 'each install records what it kept and what it wrote');
  assert.match(src, /if \(\(Test-SameHashes \$copy\.before \$copy\.after\) -and/, 'the same files copied again keep the earlier kept set');
  const cp = src.slice(src.indexOf('function Install-AddOnFiles'), src.indexOf('function New-InstalledRecord'));
  assert.ok(cp.indexOf('Copy-Item -LiteralPath (Join-Path $Source $n) -Destination $tmpFile -Force') < cp.indexOf("(Get-FileSha256 $tmpFile) -ne $after[$n]) { throw") && cp.indexOf("(Get-FileSha256 $tmpFile) -ne $after[$n]) { throw") < cp.indexOf('Move-FileAtomic (Join-Path $script:P.AddOns "$n.upd-tmp")'), 'each copied file is checked again before any replace');
  assert.strictEqual([...src.matchAll(/= New-InstalledRecord \$(cp|mx)/g)].length, 2, 'a copy found whole later keeps its rollback record');
  assert.match(src, /\[ValidateSet\([^\n]*'rollback-chartbridge'\)\]/);
  assert.match(src, /'rollback-chartbridge' \{ return \(Invoke-RollbackChartBridge\) \}/);
  assert.match(src, /function Install-AddOnFiles\([^\n]*\) \{\n  if \(-not \$script:AddOnWriteAllowed\) \{ throw/);
  // the only place anything is written under AddOns is Install-AddOnFiles; Get-AddOnVersion only reads
  const uses = [...src.matchAll(/\$script:P\.AddOns/g)].map(m => fnAt(m.index));
  assert.deepStrictEqual([...new Set(uses)].sort(), ['Get-AddOnHashes', 'Get-AddOnVersion', 'Get-RetiredAddOns', 'Install-AddOnFiles', 'Invoke-InstallChartBridge', 'Invoke-RollbackChartBridge', 'Get-RollbackSet'].sort());   // Get-RollbackSet lists AddOns (only reads, below)
  const retired = src.slice(src.indexOf('function Get-RetiredAddOns'), src.indexOf('function Install-AddOnFiles'));
  assert.ok(retired.length > 0 && !/Copy-Item|Move-|Write-[^L]|Set-Content|Remove-Item|Replace\(/.test(retired), 'Get-RetiredAddOns only reads');
  assert.match(retired, /'\^ChartBridge\[A-Za-z0-9_\]\*\\\.cs\$'/, 'only ChartBridge*.cs files are ever taken out');
  const reader = src.slice(src.indexOf('function Get-AddOnVersion'), src.indexOf('function Get-LowerVersion'));
  assert.ok(!/Copy-Item|Move-|Write|Set-Content|Remove-Item|Replace\(/.test(reader), 'Get-AddOnVersion only reads');
  const hashes = src.slice(src.indexOf('function Get-AddOnHashes'), src.indexOf('function Test-SameHashes'));
  assert.ok(hashes.length > 0 && !/Copy-Item|Move-|Write|Set-Content|Remove-Item|Replace\(/.test(hashes), 'Get-AddOnHashes only reads');
  // all or nothing: a failed replace puts back every file already replaced, and a mix is never left unsaid
  const copy = src.slice(src.indexOf('function Install-AddOnFiles'), src.indexOf('function Update-MixedAddOns'));
  assert.match(copy, /\$State\['chartBridge'\]\['copying'\] = [\s\S]*Save-State \$State[\s\S]*foreach \(\$n in \$names\) \{\s*Move-FileAtomic/, 'the copy is recorded before the first replace');
  assert.match(copy, /\} catch \{[\s\S]*foreach \(\$n in @\(\$replaced\)\)[\s\S]*Move-FileAtomic "\$dest\.upd-restore" \$dest/, 'a failure puts the replaced files back');
  // 0.3.7 (review bars1 N2): a file the commit drops is backed up and taken out inside the same copy, and put back with the rest
  assert.match(copy, /\$retired = @\(Get-RetiredAddOns \$State \$names\)\s*\$all = @\(\$names\) \+ @\(\$retired\)/);
  assert.match(copy, /Save-State \$State\s*foreach \(\$n in \$retired\) \{\s*Remove-Item -LiteralPath \(Join-Path \$script:P\.AddOns \$n\) -Force[^\n]*\s*\[void\]\$replaced\.Add\(\$n\)/, 'taken out after the record, counted as replaced (so a failure puts it back)');
  const inst = src.slice(src.indexOf('function Invoke-InstallChartBridge'), src.indexOf('function Complete-AddOnFailure'));
  assert.ok(!/Copy-Item|Move-FileAtomic/.test(inst.replace(/Install-AddOnFiles|Install-PinnedUpdater|Install-PageFiles/g, '')), '-InstallChartBridge writes AddOns only through Install-AddOnFiles');
});

test('ChartBridge copies itself (plan step 5): only through the copy gate, asked again before the first replace; could not tell waits; F5 stays Anthony\'s', () => {
  const src = code(updater);
  const body = (a, b) => { const i = src.indexOf(a), j = src.indexOf(b, i + 1); assert.ok(i > 0 && j > i, a + ' .. ' + b); return src.slice(i, j); };
  const sc = body('function Invoke-SelfCopy', 'function Invoke-Repair');
  // only the update run calls it, never check (the dry run), status, repair, rollback or a hand command
  assert.strictEqual([...src.matchAll(/Invoke-SelfCopy \$/g)].length, 1, 'one caller');
  const upd = body('function Invoke-Update(', 'function Invoke-Status');
  assert.match(upd, /if \(\$DryRun\) \{[\s\S]*\} else \{\s*\$sc = Invoke-SelfCopy \$state \$r\s*if \(\$sc\.done\) \{ return \$sc\.code \}\s*\$r = \$sc\.r\s*\[void\]\(Complete-Run \$state \$r\)/, 'the update run, after the pass and before Complete-Run');
  // the pass reached its page step on a green commit it staged now, and the notice says ready (newer than the compiled one)
  assert.match(sc, /if \(\(@\('needs_chartbridge', 'up_to_date', 'updated'\) -notcontains \$Pass\.outcome\) -or -not \$Pass\.stage -or -not \$Pass\.compiled\) \{ return \$out \}/);
  assert.match(sc, /if \(-not \$notice\.ready\) \{/);
  // every no before the gate, then the gate; the write switch only inside if ($gate.ok), the gate asked again in the copy
  const order = ["Test-StagedIntact $stage", "New-GateAnswer 'held'", "New-GateAnswer 'f5_pending'", "$Pass.compiled.source -ne 'diag'", '$gate = Get-CopyGate', 'if ($gate.ok) {', '$script:AddOnWriteAllowed = $true', "Install-AddOnFiles $stage $State '' $script:SelfCopyWho { Get-CopyGate }", '$script:AddOnWriteAllowed = $false'].map(t => sc.indexOf(t));
  assert.ok(order.every((v, i) => v > 0 && (i === 0 || v > order[i - 1])), 'checks, gate, then the copy: ' + order.join(','));
  assert.ok(!/Copy-Item|Move-FileAtomic|Remove-Item|Remove-Dir|Install-PinnedUpdater|Update-PinnedFromStage|Invoke-TaskMigration|Install-PageFiles|Register-|Set-ScheduledTask/.test(sc.replace(/Install-AddOnFiles/g, '')), 'it writes AddOns only through Install-AddOnFiles, and never the task, its updater or the page');
  assert.match(sc, /if \(-not \$copy\.ok -and \$copy\.waited\) \{ \$gate = \$copy\.waited \}/, 'a no at the second ask is a wait');
  assert.match(sc, /Complete-AddOnFailure \$State \$stage \$copy \$Pass/, 'a failed copy: the same put-back and the same STOP words as by hand');
  assert.match(sc, /backup = \$kept; backupHashes = \$keptSums; afterHashes = \$copy\.after; by = 'self' \}/, 'recorded for rollback-chartbridge, as by hand');
  // the second ask inside the copy: after every temporary file is checked, before the copy record and the first replace
  const cp = body('function Install-AddOnFiles', 'function New-InstalledRecord');
  const ask = cp.indexOf('$g = & $Recheck'), tmp = cp.indexOf("(Get-FileSha256 $tmpFile) -ne $after[$n]) { throw"), rec = cp.indexOf("$State['chartBridge']['copying'] = "), mv = cp.indexOf('Move-FileAtomic (Join-Path $script:P.AddOns "$n.upd-tmp")');
  assert.ok(tmp > 0 && ask > tmp && rec > ask && mv > rec, 'checked files, the second ask, the record, the replaces: ' + [tmp, ask, rec, mv].join(','));
  assert.match(cp, /if \(\$waited -and \$replaced\.Count -eq 0\) \{[\s\S]*?return @\{ ok = \$false; waited = \$waited/, 'a wait replaces nothing');
  // every result of a failed copy carries waited (Invoke-SelfCopy reads it; strict mode refuses a key that is not there): CI of #127
  for (const m of cp.matchAll(/return @\{ ok = \$false;[^\n]*/g)) assert.match(m[0], /\bwaited = /, 'a failed copy says waited: ' + m[0]);
  // the gate: read only; every field read or could not tell; the editor read from outside NinjaTrader
  const gate = body('function Get-CopyGate', 'function Get-GateLine');
  assert.ok(!/Write-|Save-State|Set-Content|Out-File|Copy-Item|Move-|Remove-|Install-|\$script:\w+ =/.test(gate), 'Get-CopyGate only reads');
  for (const k of ['listed', 'notKnown', 'positions', 'working', 'agentsArmed']) assert.ok(gate.includes("'" + k + "'"), 'reads the count ' + k);
  for (const t of ["if (-not $d.ok) { return (New-GateAnswer 'unknown'", "if (-not ($g -is [System.Collections.IDictionary])) {\n    return (New-GateAnswer 'unknown'", "if ($null -eq $c) { return (New-GateAnswer 'unknown'",
    "if (-not ($bot -is [bool])) { return (New-GateAnswer 'unknown'", "if ($n['listed'] -lt 1) { return (New-GateAnswer 'unknown'", "if ($null -ne $seen.why) { return (New-GateAnswer 'unknown'", "if ($seen.lost -gt 0) { return (New-GateAnswer 'unknown'",
    "if (-not $e.known) { return (New-GateAnswer 'unknown'"]) assert.ok(gate.includes(t), 'could not tell waits: ' + t);
  // 2026-12-04 (WORK, about 100 old accounts never connected): copyGate's notKnown is read but no longer holds the copy by itself;
  // an account seen Connected in this NinjaTrader session (a row of /diag's accounts) that is not Connected now holds it,
  // whatever its rows say, and that list not readable is could not tell; before any not_flat answer
  assert.ok(!/\$n\['notKnown'\] -gt 0\) \{ return/.test(gate), 'notKnown alone never waits');
  const seen = body('function Get-SeenNotConnected(', 'function Get-EditorWord(');
  assert.match(seen, /if \(\$Doc -is \[System\.Collections\.IDictionary\] -and \$Doc\.Contains\('accounts'\)\) \{ \$list = \$Doc\['accounts'\] \}\n  if \(-not \(\$list -is \[System\.Array\]\)\) \{ return @\{ lost = 0; rows = 0; why = /, 'no list: could not tell');
  assert.ok(!/Get-Field \$Doc 'accounts'/.test(seen), 'the list read straight, never through Get-Field (an empty list would unroll to nothing)');
  assert.match(seen, /if \(-not \(\$a -is \[System\.Collections\.IDictionary\]\)\) \{ return @\{ lost = 0; rows = 0; why = /, 'a row not readable: could not tell');
  assert.match(seen, /if \(-not \(\$c -is \[string\]\) -or -not \$c\) \{ return @\{ lost = 0; rows = 0; why = /, 'a row without its connection: could not tell');
  assert.match(seen, /if \(\$c -ceq 'Connected'\) \{ continue \}\n    \$lost\+\+/, 'every row not exactly Connected counts, whatever its rows say');
  assert.ok(!/Write-|Save-State|Set-Content|Out-File|\$script:\w+ =|\['name'\]|'name'/.test(seen), 'read only, and never a name');
  const seenOrder = ["if ($n['listed'] -lt 1)", '$seen = Get-SeenNotConnected $d.doc', "if ($null -ne $seen.why)", "if ($seen.lost -gt 0)", "New-GateAnswer 'not_flat'"].map(t => gate.indexOf(t));
  assert.ok(seenOrder.every((v, i) => v > 0 && (i === 0 || v > seenOrder[i - 1])), 'listed, then the accounts seen this session, then not flat: ' + seenOrder.join(','));
  // review 2 item 3: the editor read twice, both must say closed: ChartBridge's own window list (copyGate editor) and the titles
  // from outside; either open waits as editor_open, the field missing or not "closed" (or the titles not read) waits as unknown
  assert.ok(gate.includes('$d = Read-Diag -CopyGate'), 'the gate asks /diag with the flag');
  const rd = body('function Read-Diag(', 'function Get-DiagVersion');
  assert.match(rd, /if \(\$CopyGate\) \{ \$url \+= '\?copyGate=1' \}/, 'the flag is ?copyGate=1');
  assert.strictEqual([...src.matchAll(/Read-Diag -CopyGate/g)].length, 1, 'only the copy gate asks for the editor read');
  // ChartBridge reads the editor (its UI thread) only for /diag?copyGate=1; a plain /diag says "not asked"
  const cb = read('nt8/ChartBridge.cs');
  assert.match(cb, /if \(path == "\/diag" && ctx\.Request\.QueryString\["copyGate"\] == "1"\) \{ ServeText\(ctx, DiagJsonForGate\(\), "application\/json"\); return; \}/);
  assert.match(cb, /CopyGateJson\(diagAsksEditor\)/);
  assert.match(cb, /CbJson\.Str\(askEditor \? EditorState\(\) : "not asked"\)/);
  assert.strictEqual([...cb.matchAll(/(?<!string )EditorState\(\)/g)].length, 1, 'one call of the editor read (besides its own definition)');
  const edOrder = ["$ed = Get-Field $g 'editor' $null", "if (($ed -is [string]) -and $ed -eq 'open') { return (New-GateAnswer 'editor_open'",
    "if ($e.known -and $e.open) { return (New-GateAnswer 'editor_open'", "if (-not (($ed -is [string]) -and $ed -ceq 'closed')) { return (New-GateAnswer 'unknown'",
    "if (-not $e.known) { return (New-GateAnswer 'unknown'", "return (New-GateAnswer ''"].map(t => gate.indexOf(t));
  assert.ok(edOrder.every((v, i) => v > 0 && (i === 0 || v > edOrder[i - 1])), 'the editor: inside, outside, then yes only at the end: ' + edOrder.join(','));
  assert.strictEqual([...gate.matchAll(/New-GateAnswer ''/g)].length, 1, 'one way to yes');
  // chart 1.65.0 (WORK 2026-12-03): both editor reads happen at every ask, before any answer, whatever the accounts say; the answer
  // carries the editor in one word, and status and check (Get-GateLine) name it beside the accounts' answer
  const top = body('function Get-CopyGate {', 'function Get-CopyGateAnswer(');
  const topOrder = ['$d = Read-Diag -CopyGate', "$ed = Get-Field $g 'editor' $null", '$e = Get-EditorState', '$a = Get-CopyGateAnswer $d $g $ed $e', '$w = Get-EditorWord $ed $e', "$a['editor'] = $w.word", 'return $a'].map(t => top.indexOf(t));
  assert.ok(topOrder.every((v, i) => v > 0 && (i === 0 || v > topOrder[i - 1])), 'read the editor both ways first, then the answer, then the editor word: ' + topOrder.join(','));
  assert.ok(!/New-GateAnswer|return \(/.test(top), 'no early answer before the editor is read');
  assert.strictEqual([...src.matchAll(/= Get-EditorState\b/g)].length, 1, 'the outside read once, in Get-CopyGate');
  const ew = body('function Get-EditorWord(', 'function Get-GateLine');
  assert.match(ew, /return @\{ word = 'open'/); assert.match(ew, /\$Ed -ceq 'closed'\) -and \$E\.known -and -not \$E\.open\) \{ return @\{ word = 'closed'/, 'closed only when both say closed');
  assert.match(ew, /return @\{ word = 'unknown'; why = \$why \}\n\}/, 'else unknown');
  const gl = body('function Get-GateLine', '$script:EditorTitle = ');
  assert.match(gl, /\$ed = "; the NinjaScript Editor: \$\(\$g\.editor\) \(\$\(\$g\.editorWhy\)\)"/);
  assert.match(gl, /if \(\$g\.ok\) \{ return "yes: \$\(\$g\.why\)\$ed" \}\s*return "waits \(\$\(\$g\.code\)\): \$\(\$g\.why\)\$ed"/, 'yes or waits, the editor beside it');
  // ChartBridge 0.6.28: the editor read first and said in every answer, an error too; a listed account not Connected is not known
  // only when ChartBridge knows it as trading (KnownNotConnected, Anthony 2026-12-03 "Ignore unticked accounts")
  const cg = cb.slice(cb.indexOf('internal static string CopyGateJson('), cb.indexOf('internal static string EditorState()'));
  assert.ok(cg.indexOf('string editor = ",\\"editor\\":" + CbJson.Str(askEditor ? EditorState() : "not asked");') > 0 && cg.indexOf('string editor') < cg.indexOf('try'), 'the editor read before the accounts');
  assert.match(cg, /catch \(Exception ex\) \{ return "\{\\"error\\":" \+ CbJson\.Str\(ex\.Message\) \+ editor \+ "\}"; \}/, 'an error says the editor too');
  assert.match(cg, /if \(ChartBridgeAccounts\.ConnectionText\(a\) != "connected"\) continue;/, 'a listed account not connected is not counted by itself');
  assert.match(cg, /int notKnown = ChartBridgeAccounts\.KnownNotConnected\(connected\);/);
  assert.ok(!/notKnown\+\+/.test(cg), 'no other way into notKnown');
  const acc = read('nt8/ChartBridgeAccounts.cs');
  const knc = acc.slice(acc.indexOf('public static int KnownNotConnected('), acc.indexOf('public static void ExposureForCopy('));
  assert.match(knc, /foreach \(Rec r in Recs\.Values\) if \(r\.State == "trade"\) known\.Add\(r\.Name\);/, 'ticked only');
  assert.match(knc, /known\.UnionWith\(EverConnected\);/); assert.match(knc, /ChartBridgeGroups\.SeatAccounts\(out seatsUnread\)/); assert.match(knc, /ChartBridgeBranches\.PersonalPick/);
  assert.match(knc, /if \(!On\) known\.UnionWith\(ChartBridgeOrders\.TradeAccounts\.ToArray\(\)\);/, 'accountChecks off: tradeAccounts is gate 2');
  assert.match(knc, /&& !connected\.Contains\(n\)\) \+ unread;/, 'known and not Connected now, listed or not');
  assert.ok(!/KnownNotListed/.test(acc + cb), 'the 0.6.27 name is gone');
  const ed = body('function Get-EditorState', '$script:WindowListSource = ');
  assert.ok(!/Write-|Save-State|Set-Content|Out-File|Copy-Item|Move-|Remove-|Stop-Process|SendMessage|PostMessage/.test(ed), 'the editor check only reads');
  assert.match(ed, /if \(-not \$script:IsWin\) \{ return @\{ known = \$false/);
  assert.match(ed, /if \(\$named\.Count -eq 0\) \{ return @\{ known = \$false/, 'no titled window read: not known');
  assert.match(src, /\$script:EditorTitle = 'NinjaScript Editor'/);
  assert.match(updater, /\[DllImport\("user32\.dll", SetLastError = true\)\] private static extern bool EnumWindows/);
  assert.ok(!/SendMessage|PostMessage|WM_GETTEXT/.test(updater), 'no message is sent to NinjaTrader\'s windows');
  // the page gets the wait's code only (www is served); a rollback holds that version back until Anthony's own install
  assert.match(src, /mixed = \$Notice\.mixed; wait = \$Notice\.wait \}/, 'update.json: the code');
  assert.ok(!/waitWhy/.test(body('function Write-UpdateDoc', 'function Write-Status')), 'no words of the reason in update.json');
  assert.match(body('function Invoke-RollbackChartBridge', 'function Invoke-Pause'), /Join-SelfCopyHold \$state\['chartBridge'\] \(\[string\]\$set\.from\)/);
  // review 2 item 4: a hold set but not readable as a version holds every version, until a hand -InstallChartBridge
  const held = body('function Get-SelfCopyHeld', 'function Join-SelfCopyHold');
  assert.match(held, /if \(-not \(\(\$Cbs -is \[System\.Collections\.IDictionary\]\) -and \$Cbs\.Contains\('selfCopyHold'\)\)\) \{ return '' \}/, 'no hold only when none is recorded');
  assert.match(held, /if \(-not \$hv\) \{ return "a rollback-chartbridge hold is recorded but cannot be read/, 'a hold not read holds');
  assert.match(sc, /\$held = Get-SelfCopyHeld \$cbs \$sv/);
  assert.match(body('function Join-SelfCopyHold', 'function Invoke-SelfCopy'), /if \(-not \$Cbs\.Contains\('selfCopyHold'\) -or \(\$hv -and \(-not \$fv -or \$fv -gt \$hv\)\)\)/, 'a hold not read stays; a from not read holds everything');
  assert.match(body('function Invoke-InstallChartBridge', 'function Complete-AddOnFailure'), /foreach \(\$k in @\('selfCopyHold', 'selfCopy'\)\)/);
});

test('no PowerShell command strings (Norton on WORK blocks -EncodedCommand): scripts run with -File', () => {
  const flag = /(^|\s)[-/](ec|e|en|enc|enco|encod|encode|encoded|encodedc\w*|c|co|com|comm|comma|comman|command)(\s|$)/i;
  for (const f of ['nt8/update-pc.ps1', 'nt8/install.ps1', 'test/pc-updater.tests.ps1']) {
    const text = code(read(f));
    text.split('\n').forEach((line, i) => {
      if (/powershell|pwsh|-ExecutionPolicy|-NoProfile/i.test(line)) assert.ok(!flag.test(line.replace(/['"(),@]/g, ' ')), `${f}:${i + 1}: ${line.trim()}`);
    });
    assert.ok(!/Invoke-Expression|\biex\b|EncodedCommand|FromBase64String|ToBase64String/i.test(text), f + ' builds or runs a command string');
  }
  assert.match(updater, /'-NoProfile -NonInteractive -WindowStyle Hidden -ExecutionPolicy Bypass -File ' \+ \(Format-Arg \$Script\) \+ ' update -Repo ' \+ \(Format-Arg \$RepoDir\)/);
});

test('the automatic path never moves Anthony\'s clone, and git never asks anything', () => {
  const src = code(updater);
  // one entry point with a runtime allow-list of subcommands that only read or fetch into refs/remotes
  const allowed = eval('[' + /\$script:GitAllowed = @\(([^)]*)\)/.exec(src)[1] + ']');
  assert.deepStrictEqual([...allowed].sort(), ['archive', 'cat-file', 'config', 'credential', 'fetch', 'hash-object', 'ls-tree', 'merge-base', 'remote', 'rev-list', 'rev-parse', 'show', 'symbolic-ref'].sort());
  assert.match(src, /\$refused = Test-GitArgs \$ArgList\s+if \(\$refused\) \{ throw \$refused \}/);
  assert.match(src, /if \(\$script:GitAllowed -notcontains \$sub\) \{ return/);
  // the five subcommands with a writing form are checked in full (credential: fill only, never approve or reject;
  // config: only the read of credential.useHttpPath for a GitHub URL)
  for (const sub of ['symbolic-ref', 'remote', 'hash-object', 'credential', 'config']) assert.match(src, new RegExp("if \\(\\$sub -eq '" + sub + "'\\) \\{"), sub);
  // every call, written @( or (@(, starts with a literal subcommand from that list; git runs nowhere else
  const calls = [...src.matchAll(/Invoke-Git\s+\(?@\(\s*([^,)]+)/g)].map(m => m[1].trim());
  assert.ok(calls.length >= 12, calls.join(','));
  for (const c of calls) assert.ok(/^'[a-z-]+'$/.test(c) && allowed.includes(c.slice(1, -1)), 'Invoke-Git ' + c);
  assert.strictEqual([...src.matchAll(/Invoke-Git\b/g)].length, calls.length + 1, 'no Invoke-Git call built from a variable');
  assert.strictEqual([...src.matchAll(/Invoke-Native \$git\b/g)].length, 1, 'git runs only through Invoke-Git');
  for (const v of ["'GIT_TERMINAL_PROMPT'] = '0'", "'GCM_INTERACTIVE'] = 'never'", "'GIT_ASKPASS'] = ''", "'SSH_ASKPASS'] = ''", "'GIT_SSH_COMMAND'] = 'ssh -o BatchMode=yes'"]) assert.ok(src.includes(v), v);
  assert.match(src, /'-c', 'credential\.interactive=never', '-c', 'core\.sshCommand=ssh -o BatchMode=yes', '-c', 'core\.askPass=',\s*'-c', 'gc\.auto=0', '-c', 'maintenance\.auto=false'/);
  assert.match(src, /-WorkingDirectory \$script:P\.Bin/);
  assert.match(src, /\$src = Get-PinSource \$state/);
});

test('going private, step A (Anthony 2026-11-04): either required set, and this PC\'s chart-engine token only read and only sent to the API', () => {
  const src = code(updater);
  assert.match(src, /\$script:RequiredChecks = @\('unit \(ubuntu-latest\)', 'unit \(windows-latest\)'\)/, 'today\'s pair');
  assert.match(src, /\$script:BoxCheck = 'unit-windows'/, 'the HOMESERVER job, as Bot-Lab names it');
  assert.match(src, /\$script:RequiredSets = @\(@\{ jobs = \$script:RequiredChecks \}, @\{ jobs = @\(\$script:BoxCheck\) \}\)/);
  assert.match(src, /if \(\$rest\.Count -ne 1 -or \$rest\[0\] -ne 'fill'\) \{ return/, 'git credential runs only as fill');
  assert.ok(!/approve|reject/.test(src.replace(/never approve, reject or store/g, '')), 'credential approve or reject is never named in code');
  assert.strictEqual([...src.matchAll(/Invoke-Git @\('credential', 'fill'\)/g)].length, 1, 'one place asks for the login');
  assert.strictEqual([...src.matchAll(/Authorization/g)].length, 1, 'one place sends it');
  const tok = src.slice(src.indexOf('function Get-GitHubToken'), src.indexOf('function Hide-Token'));
  assert.ok(tok.length > 0 && !/Write-|Save-State|Set-Content|Out-File|\$script:/.test(tok), 'Get-GitHubToken writes nothing and keeps nothing');
  // SERVER_RULES.md rule 8.5 (Anthony 2026-11-04): a fine-grained token for chart-engine only, never the whole login
  const hp = tok.indexOf("Invoke-Git @('config', '--bool', '--get-urlmatch', 'credential.useHttpPath', $url) 15");
  const fill = tok.indexOf("Invoke-Git @('credential', 'fill') 15 \"protocol=https`nhost=github.com`npath=$Slug.git`n`n\"");
  assert.ok(hp > 0 && fill > hp, 'useHttpPath is read first, then one ask with the repo path, 15 s at most');
  assert.strictEqual([...tok.matchAll(/protocol=https/g)].length, 1, 'never the host alone');
  assert.match(tok, /if \(-not \$pw\.StartsWith\('github_pat_'\)\) \{ return @\{ token = ''/, 'a fine-grained token only');
  assert.match(src, /\$script:GitAllowed[^\n]*'config'/);
  assert.match(src, /if \(\$sub -eq 'config'\) \{\s*if \(\$rest\.Count -ne 4 -or \$rest\[0\] -ne '--bool' -or \$rest\[1\] -ne '--get-urlmatch' -or \$rest\[2\] -ne 'credential\.useHttpPath'/, 'git config only as that read');
  // a public repo never sees the token: asked without one first, the token read only after a 404 or 401
  const ci = src.slice(src.indexOf('function Get-CiState'), src.indexOf('function Format-Jobs'));
  const first = ci.indexOf("try { $res = Read-CiResults $Slug $Sha '' }"), read = ci.indexOf('Get-GitHubToken $Slug');
  assert.ok(first > 0 && read > first && /if \(\$code -ne 404 -and \$code -ne 401\) \{ return/.test(ci.slice(first, read)), 'without a token first; the token only after a 404 or 401');
  // with the token, the Actions API (fine-grained tokens cannot read check runs), into the same gate
  assert.ok(ci.indexOf('try { $res = Read-ActionsResults $Slug $Sha $token }') > read, 'the private path reads the Actions API');
  assert.strictEqual([...src.matchAll(/Read-ActionsResults \$Slug/g)].length, 1);
  const act = src.slice(src.indexOf('function Read-ActionsResults'), src.indexOf('function Get-WebCode'));
  assert.match(act, /\/actions\/runs\?head_sha=\$Sha&per_page=100&page=\$page/);
  assert.match(act, /\/actions\/runs\/\$id\/jobs\?filter=latest&per_page=100&page=\$page/, 'the latest attempt');
  assert.match(act, /if \(\$id -notmatch '\^\\d\+\$'\) \{ throw/, 'a run id is a plain number');
  assert.match(act, /\/commits\/\$Sha\/status\?per_page=100/, 'the statuses as before');
  assert.ok(!/check-runs/.test(act), 'no check runs call on the private path');
  assert.match(ci, /return \(Resolve-CiState \$res\.checks \$res\.statuses\)/, 'one gate for both paths');
});

test('the task moves to the hidden launcher at -InstallChartBridge (after the re-pin); the automatic run only warns (Anthony 2026-10-23)', () => {
  const src = code(updater);
  const icb = src.slice(src.indexOf('function Invoke-InstallChartBridge'), src.indexOf('function Complete-AddOnFailure'));
  const pin = icb.indexOf('Update-PinnedFromStage $stage'), mig = icb.indexOf('$migLines = @(Invoke-TaskMigration)');
  assert.ok(pin > 0 && mig > pin, 'after the pinned copy is updated');
  assert.match(icb, /foreach \(\$l in \$migLines\) \{ Write-Host \$l \}/, 'it prints what it kept');
  const tm = src.slice(src.indexOf('function Invoke-TaskMigration'), src.indexOf('function Write-TaskStartWarning'));
  assert.match(tm, /if \(-not \$task -or \(Get-TaskLauncherPath \$task\)\) \{ return @\(\) \}/, 'a task on its own launcher is left alone');
  assert.match(tm, /\$keep = Resolve-TaskOptions \$task @\{\}/, "register's own keeping of -Repo");
  assert.ok(tm.indexOf('Write-TaskLauncher $pinned') < tm.indexOf('Register-HiddenTask'), 'the launcher before the task');
  assert.match(tm, /\} catch \{\s*\$line = "the scheduled task was not moved to the hidden launcher: /, 'a failure never stops -InstallChartBridge');
  // review of #66: a failed move changes nothing; refused from an elevated window or as another user
  assert.ok(tm.indexOf('Register-HiddenTask $me $pinned $local') < tm.indexOf('Set-PinTimes $pin $times'), 'pinned.json only after the task');
  assert.match(tm, /elseif \(Test-Elevated\)/);
  assert.match(tm, /elseif \(-not \(Test-SameUser \$taskUser \$me\)\)/);
  assert.match(tm, /if \(-not \(Test-SamePath \(\[string\]\$o\['#script'\]\) \$pinned\)\)/);
  const upd = src.slice(src.indexOf('function Invoke-Update('), src.indexOf('$r = Invoke-Pass -DryRun:$DryRun -State $state'));
  assert.match(upd, /if \(-not \$DryRun\) \{\s+\$mig = Invoke-AutoTaskMigration[^\n]*\s+Save-TriggerCheck \$state \(Sync-DailyTrigger\)\s+if \(-not \$mig\) \{ Write-TaskStartWarning \}\s+\}/);
  // 2026-10-23 (WORK's 0.6.8 install): the task's own run moves a task behind a hand-made launcher in
  // C:\SchwabDesk_bulk\hidden, through the same Invoke-TaskMigration, only when this run is the pinned copy
  const auto = src.slice(src.indexOf('function Invoke-AutoTaskMigration'), src.indexOf('function Test-HandLauncher'));
  assert.match(auto, /if \(-not \$task -or \(Get-TaskLauncherPath \$task\)\) \{ return '' \}/);
  assert.match(auto, /if \(-not \$cmd\.launcher -or -not \(Test-HandLauncher \$cmd\.launcher\)\) \{ return '' \}/, 'a plain powershell.exe task is left to -InstallChartBridge or register');
  assert.match(auto, /if \(-not \(Test-SamePath \$script:UpdaterSelf \(Join-Path \$script:P\.Bin 'update-pc\.ps1'\)\)\) \{ return '' \}/);
  assert.match(auto, /Invoke-TaskMigration "the task's own run"/);
  assert.ok(!/Register-ScheduledTask|Set-ScheduledTask|Write-TaskLauncher/.test(auto), 'only through Invoke-TaskMigration');
  assert.match(src, /\$script:HandLauncherDir = 'C:\\SchwabDesk_bulk\\hidden'/);
  const warn = src.slice(src.indexOf('function Write-TaskStartWarning'), src.indexOf('function Invoke-Register'));
  assert.ok(!/Register-ScheduledTask|Set-ScheduledTask|Unregister-ScheduledTask|Write-TaskLauncher/.test(warn), 'the automatic run changes nothing');
});

test('the automatic run may add a missing daily trigger (Anthony 2026-10-23: 09:00 and 17:00), a schedule change only, in the task\'s own run', () => {
  const src = code(updater);
  const sync = src.slice(src.indexOf('function Sync-DailyTrigger'), src.indexOf('function Get-DailyTimes'));
  // the schedule only: never the action, the launcher, the pinned copy or a new task
  assert.ok(!/Register-ScheduledTask|New-ScheduledTaskAction|Unregister-ScheduledTask|Write-TaskLauncher|Write-HiddenLauncher|Install-PinnedUpdater|Write-JsonAtomic/.test(sync), 'Sync-DailyTrigger changes the triggers only');
  assert.strictEqual([...sync.matchAll(/Set-ScheduledTask /g)].length, 1, 'one Set-ScheduledTask, with -Trigger only');
  assert.match(sync, /Set-ScheduledTask -TaskName \$TaskName -Trigger \(@\(\$plan\.others\) \+ @\(\$plan\.local \| ForEach-Object \{ New-DailyTrigger \$_ \}\)\) \| Out-Null/);
  // an add goes through the own-run guards first
  const add = sync.indexOf("if ($plan.action -eq 'add') {"), guard = sync.indexOf('$why = Get-AddTriggerProblem $task'), set = sync.indexOf('Set-ScheduledTask ');
  assert.ok(add > 0 && guard > add && set > guard, 'the guards before the change');
  // every change (a move too, Anthony 2026-10-23) only in the task's own run; an add also needs its own launcher
  const own = src.slice(src.indexOf('function Get-OwnRunProblem'));
  const ownBody = own.slice(0, own.indexOf('\n}\n'));
  for (const s of ["Test-SamePath ([string]$o['#script']) $pinned", 'Test-SamePath $script:UpdaterSelf $pinned', 'Test-Elevated', 'Test-SameUser $u $me', "$lt = Get-TaskLogonType $Task", "$lt -ne 'Interactive'"]) assert.ok(ownBody.includes(s), 'guard: ' + s);
  assert.match(src, /elseif \(\(Get-TaskLogonType \$task\) -ne 'Interactive'\)/, 'the move refuses a task that is not Interactive (review C3 of #68)');
  const g = src.slice(src.indexOf('function Get-AddTriggerProblem'));
  const body = g.slice(0, g.indexOf('\n}\n'));
  assert.ok(body.includes('Get-TaskLauncherPath $Task') && body.includes('return (Get-OwnRunProblem $Task)'), 'the add: its own launcher, then the own-run guards');
  const mv = sync.indexOf('} else {\n      $why = Get-OwnRunProblem $task');
  assert.ok(mv > add && mv < set, 'a move goes through the own-run guards first');
  // the update run takes updater.lock before the trigger check: two triggers never run an update at once
  const upd = src.slice(src.indexOf('function Invoke-Update('), src.indexOf('function Invoke-Status'));
  assert.ok(upd.indexOf('$lock = Enter-Lock') < upd.indexOf('Sync-DailyTrigger'), 'the lock first');
  assert.match(src, /\[IO\.File\]::Open\(\$script:P\.Lock, 'OpenOrCreate', 'ReadWrite', 'None'\)/);
});

test('no message sends Anthony to install.ps1 (it copies .cs files without the prompt); recovery is update-pc.ps1 repair', () => {
  const src = code(updater);
  assert.ok(!/install\.ps1/i.test(src), 'update-pc.ps1 names install.ps1 outside comments');
  assert.match(src, /update-pc\.ps1 repair/);
  const readme = read('README.md');
  const section = readme.slice(readme.indexOf('### Keep this PC up to date'), readme.indexOf('## Trading from the chart'));
  assert.ok(!/install\.ps1/.test(section), 'the README section names install.ps1');
});

test('the schedule (Anthony, 2026-09-30; 09:00 and 17:00 since 2026-10-23): at sign-in and twice a day at 09:00 and 17:00 New York time, nothing repeating, no late start', () => {
  const src = code(updater);
  assert.match(src, /\[string\[\]\]\$DailyAt = '09:00,17:00'/);
  assert.match(src, /\$script:DailyAtDefault = '09:00,17:00'/);
  assert.match(src, /\$script:DailyAtBefore = @\('17:05', '09:00'\)/);
  assert.ok(!/'17:05'/.test(src.replace("$script:DailyAtBefore = @('17:05', '09:00')", '')), 'no 17:05 left in the code (only the old default, read in an old pin)');
  assert.strictEqual(src.split('$script:DailyAtBefore').length - 1, 2, 'the old defaults: their definition and the one use (Get-PinTimes)');
  // every read of the pin's times goes through Get-PinTimes (the migration reads dailyAt once more, only to say what it was)
  assert.strictEqual([...src.matchAll(/Get-Field \$\w+ 'dailyAt'/g)].length, 2, 'dailyAt read in Get-PinTimes and the migration note');
  assert.strictEqual([...src.matchAll(/\['dailyAt'\] = /g)].length, 1, 'dailyAt written by Set-PinTimes alone');
  assert.match(src, /New-ScheduledTaskTrigger -AtLogOn -User \$User/);
  assert.match(src, /\$logon\.Delay = 'PT2M'/);
  assert.match(src, /\$daily = @\(\$Local \| ForEach-Object \{ New-DailyTrigger \$_ \}\)/);
  // local wall-clock time with no UTC offset: Task Scheduler then keeps 17:05 on this PC's clock across DST
  assert.match(src, /function New-DailyTrigger[\s\S]{0,120}New-ScheduledTaskTrigger -Daily -At \$Local\s+\$t\.StartBoundary = \$Local\.ToString\('yyyy-MM-ddTHH:mm:ss'/);
  assert.strictEqual([...src.matchAll(/New-ScheduledTaskTrigger -Daily/g)].length, 1, 'every daily trigger is made by New-DailyTrigger');
  assert.match(src, /-Trigger \(@\(\$logon\) \+ \$daily\)/);
  assert.ok(!/RepetitionInterval|StartWhenAvailable|\$Hours/.test(src), 'no repetition, no late start of a missed run');
  assert.match(src, /-MultipleInstances IgnoreNew/);
  assert.match(src, /-ExecutionTimeLimit \(New-TimeSpan -Minutes 30\)/);
});

test('the task starts hidden (Anthony, 2026-10-22): wscript.exe //B on a one-line ASCII launcher that waits, never powershell.exe itself', () => {
  const src = code(updater);
  const reg = src.slice(src.indexOf('function Register-HiddenTask'), src.indexOf('function Invoke-Register'));
  assert.match(reg, /New-ScheduledTaskAction -Execute \(Get-SystemExe 'System32\\wscript\.exe'\) -Argument \('\/\/B "' \+ \$launcher \+ '"'\) -WorkingDirectory \$script:P\.Bin/);
  assert.strictEqual([...src.matchAll(/New-ScheduledTaskAction/g)].length, 1, 'one task action, the hidden one');
  // the launcher is written before the task, and a failure stops register (never a visible task instead)
  assert.ok(reg.indexOf('Write-TaskLauncher $Pinned') > 0 && reg.indexOf('Write-TaskLauncher $Pinned') < reg.indexOf('Register-ScheduledTask'));
  const wtl = src.slice(src.indexOf('function Write-TaskLauncher'), src.indexOf('function Register-HiddenTask'));
  assert.match(wtl, /Write-HiddenLauncher[\s\S]*catch \{ throw "the hidden launcher could not be written, the task was not changed/);
  // review N2: in register the launcher comes first (read back); 1.39.1 (the hidden-register review): then the task, and the
  // pinned copy and pinned.json only after it (Invoke-PinForTask runs register's task before Install-PinnedUpdater)
  const ir = src.slice(src.indexOf('function Invoke-Register'), src.indexOf('function Unregister-HiddenTask'));
  const order = ['Resolve-TaskOptions (Get-ScheduledTask', 'Save-LauncherBackup $launcher', 'Write-TaskLauncher $want', 'Invoke-PinForTask $DailyAt { Register-HiddenTask $user $want $local', 'Restore-LauncherBackup $backup'].map((t, i) => (i === 4 ? ir.lastIndexOf(t) : ir.indexOf(t)));   // the last put-back: after the task (one before it too, for the launcher's read-back)
  assert.ok(order.every((v, i) => v > 0 && (i === 0 || v > order[i - 1])), 'keep, launcher kept, launcher, task then pin, put back on failure: ' + order.join(','));
  const pin = src.slice(src.indexOf('function Invoke-PinForTask'), src.indexOf('# ------------------------------------------------------------------------------------------------ hidden start'));
  assert.ok(pin.indexOf('$null = & $Register') > 0 && pin.indexOf('$null = & $Register') < pin.indexOf('Install-PinnedUpdater') && pin.indexOf('Install-PinnedUpdater') < pin.indexOf('Write-JsonAtomic $pj $pin'), 'the task, then the pinned copy, then pinned.json');
  assert.match(src, /\.Run\("' \+ \$cmd\.Replace\('"', '""'\) \+ '", 0, True\)'/);
  assert.match(src, /\[IO\.File\]::WriteAllText\(\$Path, \$text, \[Text\.Encoding\]::ASCII\)/);
  assert.match(src, /\$script:HiddenLauncherName = 'update-pc\.hidden\.vbs'/);
  assert.match(src, /function Get-HiddenLauncherPath \{ return \(Join-Path \$script:P\.Bin \$script:HiddenLauncherName\) \}/);
  assert.match(src, /Remove-HiddenLauncher @\(\(Get-HiddenLauncherPath\), \$named\)/, 'unregister removes the launcher');
});

test('the scripts suit Windows PowerShell 5.1: ASCII only, no PowerShell 7 syntax; no dashes Anthony does not use', () => {
  for (const f of ['nt8/update-pc.ps1', 'nt8/install.ps1', 'test/pc-updater.tests.ps1', 'nt8/install-files.json', 'live/COMPAT.json']) {
    const t = read(f);
    assert.ok(/^[\x00-\x7F]*$/.test(t), f + ' is not ASCII (5.1 reads a file without a BOM as ANSI)');
    assert.ok(!/\?\?|\?\.[A-Za-z]|&&|\|\|/.test(code(t).replace(/'[^']*'|"[^"]*"/g, '')), f + ' uses syntax Windows PowerShell 5.1 lacks');
  }
  for (const f of ['live/update-notice.js', 'test/update-notice-smoke.mjs', 'test/pc-updater.test.js', 'README.md', 'CHANGELOG.md']) {
    assert.ok(!/[\u2013\u2014]/.test(read(f)), f + ' has an en or em dash');
  }
});

test('ChartBridge answers /diag to a program on this PC: no PIN, no Origin, only the loopback check before it', () => {
  const cs = read('nt8/ChartBridge.cs');
  const handle = cs.slice(cs.indexOf('private static async Task Handle('), cs.indexOf('private static IPEndPoint RemoteOf('));
  const diag = handle.indexOf('if (path == "/diag")');
  assert.ok(diag > 0 && handle.indexOf('IsLoopback(remote)') < diag, 'the loopback check comes first');
  assert.match(handle, /if \(path == "\/diag"\) \{ ServeText\(ctx, DiagJson\(\), "application\/json"\); return; \}/);
  assert.match(cs, /b\.Append\("\\"version\\":"\)\.Append\(CbJson\.Str\(Version\)\)/);
  assert.match(updater, /\[System\.Net\.HttpWebRequest\]::Create\(\$url\)/);
  assert.match(updater, /"http:\/\/localhost:\$\(Get-ChartBridgePort\)\/diag"/, 'Host localhost:<port>, as HttpListener\'s prefix wants');
});

test('the page notice never reloads, navigates or sends anything, and only the workspace loads it', () => {
  const js = read('live/update-notice.js');
  assert.ok(!/location\.(reload|assign|replace|href\s*=)|window\.open|\.submit\(|WebSocket|method:\s*'POST'/.test(js));
  assert.deepStrictEqual([...js.matchAll(/fetch\(([^,)]+)/g)].map(m => m[1]), ["'update.json'"]);
  assert.match(js, /cache: 'no-store'/);
  for (const page of ['live/index.html']) {
    const html = read(page);
    assert.ok(html.indexOf('update-notice.js') > html.indexOf('live.js'), page + ': after live.js');
  }
  assert.ok(!read('live/live.js').includes('update-notice'), 'a mounted chart (The Desk) does not load it');
});

test('the PowerShell tests (test/pc-updater.tests.ps1)', t => {
  const git = spawnSync('git', ['--version'], { encoding: 'utf8' });
  const ps = process.platform === 'win32' ? 'powershell.exe' : 'pwsh';     // Windows PowerShell 5.1, as on the trading PCs
  if (git.error) { t.skip('no git here'); return; }
  // PowerShell 7's module path (CI's default shell) breaks modules in Windows PowerShell 5.1: start it as a scheduled
  // task does, with its own
  const env = Object.assign({}, process.env);
  if (process.platform === 'win32') delete env.PSModulePath;
  const r = spawnSync(ps, ['-NoProfile', '-NonInteractive', '-ExecutionPolicy', 'Bypass', '-File', path.join(root, 'test', 'pc-updater.tests.ps1')],
    { encoding: 'utf8', timeout: 600000, maxBuffer: 16 * 1024 * 1024, env });
  if (r.error && r.error.code === 'ENOENT') { t.skip('no ' + ps + ' here'); return; }
  const out = (r.stdout || '') + (r.stderr || '');
  const summary = /pc-updater: (\d+) passed, (\d+) failed, (\d+) skipped/.exec(out);
  t.diagnostic(summary ? summary[0] + ' (' + ps + ')' : 'no summary');
  for (const line of out.split(/\r?\n/).filter(l => /^OK: scheduled task|^pc-updater (dst|xml):/.test(l))) t.diagnostic(line.trim());
  assert.ok(summary, 'the PowerShell tests ran to the end:\n' + out.slice(-4000));
  assert.strictEqual(+summary[2], 0, out.split('\n').filter(l => /FAIL/.test(l)).join('\n'));
  assert.ok(+summary[1] >= 25, 'ran them all');
  assert.strictEqual(r.status, 0, out.slice(-2000));
});
