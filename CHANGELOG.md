# Changelog

## ChartBridge 0.9.4 (2026-12-22): an agent's own flatten leaves other orders alone, built, not installed

Legion amendment 002: "Agents cannot manage, modify, cancel or otherwise interfere with discretionary positions or orders."
Anthony, 2026-12-22: yes. Built on 0.9.3. Order path, so an independent review and Anthony's OK come before any merge or install.

- **An agent's `flatten` message** cancels only the agent's own orders before it closes, as Kill all, the day stops and the time
  stop already do. An order placed by hand, the bot's or the copier's stays, and can still fill. Before, every order on that
  account and contract was cancelled. The pages get one line naming what stays.
- **Never closed twice** (the independent review): when a market close by hand is already on its way, the agent's close waits for it,
  3 s at most. This also covers Kill all, Stop all, the day stops, the time stop and a lane's flatten, which had the same race.
- **Unchanged:** the flat time (and a position held outside the hours or from an earlier session) still cancels every order
  there first, when ChartBridge's own pass starts it. An agent that flattened itself just before owns nothing there any more, so an order
  by hand then stays. The close still takes the agent's whole ledger on that contract, a contract added by hand included (F7, Anthony
  2026-11-11: "When the bot is trading the account, its the bots account for that day. I would never touch it.").
- **What follows from it:** while an order by hand rests there, the agent's next entry is refused by the owner lock, as for any
  other order there. In a No hedging group an exit left by hand is still cancelled once the account is flat, so it cannot open a
  position (`ChartBridgeGroups.cs`, Anthony 2026-10-15); outside such a group nothing cancels it.
- Only `ChartBridgeAgents.cs` changes, and `ChartBridge.cs`'s version line. The page is unchanged:
  `live/COMPAT.json` `minChartBridge` stays 0.6.2.

## ChartBridge 0.9.3 (2026-12-21): the raw guard, built, not installed

Infrastructure Directive 005, T1.7: "Design protection against raw deletion before verified archival, including refusal and
early-pruning paths. A nightly copy alone cannot guarantee preservation." ChartBridge 0.9.3 deletes no file of its tick folder that
holds trades with no other copy it made itself (`.raw`, `.state`, a waiting `.day.jsonl`, a set aside `.day.jsonl.refused` or
`.day.jsonl.unstored`) until the folder `rawArchive` names holds a copy of it of the same size and sha256, read by ChartBridge
itself at that moment. It is BUILT, NOT INSTALLED, built on 0.9.2 (itself staged, not yet compiled on every PC); it goes to an
independent review (deletion logic) and then to its install card (by hand on each trading PC while flat, outside market hours).
Only `ChartBridgeTicks.cs` changes, and `ChartBridge.cs`'s version line and three comment lines; every other add-on file, the
order path's included, is the 0.9.2 file byte for byte (`test/nt8-record.test.js`). The page is unchanged: `live/COMPAT.json` `minChartBridge` stays 0.6.2.

1. **Every delete path guarded:** the raw deleted once packed, the files left of a packed day, the prune of another root's day
   older than 14 days or refused by The Desk. Without a receipt for each such file, nothing of that session and contract is
   deleted: kept, said once a reason in the Output window and in `ticks/tickledger.txt`, counted on `/diag` `tickFile.rawGuard`,
   tried again at each look at the folder. A file that changes between its check and the delete is not deleted.
2. **The disk:** held files never count against `tickFileMaxMB` (the capture never loses a trade to the guard); over
   `rawHeldMaxMB` (2048) of held files, or under `rawMinFreeMB` (20480) free, an alert, and still nothing is deleted.
3. **Not set:** with no `rawArchive` line, nothing that holds trades is deleted, and one Output line at the start says so.
   **A PC with no archive yet (WORK today) sets `rawGuard = off` in its config.txt before its F5**, so it never holds every
   delete by surprise. `rawGuard = off` keeps 0.9.2's deletes and Output words and writes no ledger. What still differs from
   0.9.2 with it off: `/diag` gains `tickFile.rawGuard` (saying it is off); a batch the disk refuses is counted in `droppedDisk`
   (it was lost unseen); the sender's start deletes the guard's own check markers of a run cut short (none exist with it off).
4. **The archive's identity** (the independent review, B1): an archive that is the ticks folder under another name (a link, a
   junction, subst, a mapped drive, a local share, a short name), inside it, or holding it, is refused. ChartBridge writes a
   marker in each folder (`tickguard.<id>.probe`) and looks for it in the other, then deletes both, at every check and again
   right before a delete is allowed (only a refusal is kept a minute, so a share that does not answer costs one wait a minute).
   The archive is a writable folder, never a drive's root. A held day costs a folder listing a look; a sha256 is read only when
   every file has a copy of its size.
5. **`ticks/tickledger.txt`**, the capture-quality design's append-only ledger (its section 4.1), starts here with the events of
   this release only (`held`, `raw-deleted`, `pruned`, `held-gone`, `alert`, `alert-over`); its other lines come with that design's
   release.

The cases written before 0.9.3 run with `rawGuard = off` and pass unchanged; `check/TicksHarness.cs` `TicksRawGuard` and
`TicksRawGuardPaths` run the guard on every path (`npm run check:orders`), the review's cases included (a linked archive, the
packed ask, a refused day's immediate prune, a held day's waiting day file).

## ChartBridge 0.9.2 (2026-12-18): three more of the engine's exits, built, not installed

Anthony 2026-12-18, "Teach ChartBridge exits": of the builds the pyramid cannot trade live, about 79% use an exit ChartBridge did
not run. ChartBridge 0.9.2 runs three more of Bot-Lab's backtest engine exits on an agent's plan, each as the engine runs it
(`teststudio/engine.py`, `leveltarget.py`, `barindicators.py`) on the session's own bars and levels ChartBridge already builds
for the live pieces 4. It is BUILT, NOT INSTALLED, built on 0.9.1 (itself not installed): it goes to the independent review of
the batch with Bot-Lab's side and to the install card (by hand on each trading PC while flat). Money and orders, said plainly:
`ChartBridgeOrders.cs` is the 0.9.1 file byte for byte, and so is every other add-on file but `ChartBridge.cs` (its version line),
`ChartBridgeAgents.cs` (the plan fields and their checks) and `ChartBridgeStrategies.cs` (`test/nt8-record.test.js`).
`ChartBridgeStrategies.cs` is the same `ChartBridgeOrders` partial class, the Order Strategy machinery: it changes how an order
is placed only when a plan sets one of the new fields, in two places: the EMA trail's first stop price, and a stop with no
target when the middle band is not a tick beyond the fill. Its one change for every trail is the catch-up below (item 4). The
page is unchanged: `live/COMPAT.json` `minChartBridge` stays 0.6.2.

1. **The whole target at the nearest level** (`level_target` E6, `named_target`): `targetLevels` (up to ten prior-day prices),
   `targetSession` (which of ONH, ONL, IBH, IBL, VWAP and dPOC count; left out: all six), `targetMinR`, `targetCapR`. The plan's
   one target is picked at each fill by the first target's rule of 0.7.0 (`leveltarget._pick`): the nearest candidate strictly
   beyond the fill, 2 ticks in front of it on the tick, more than a tick and at least `targetMinR` R beyond the fill, when nearer
   than `targetCapR` R; else `targetCapR` R (to the tick beyond). A level not known at the fill gives the cap.
2. **The middle band target** (the Bollinger fade's `band_mid`): `bandMidMinutes` 1 or 5. At each fill the 20 close middle of
   the last bar of that size ended by the fill's trade, rounded to the tick a half up; the target there when at least a tick
   beyond the fill, else (or before 20 bars) no target, said once in the Output window.
3. **The EMA trail** (`trail_stop`): `emaTrailMinutes` 1 or 5, `emaTrailLength` 2 to 200. The first stop at the fill is the EMA
   of the last bar ended by the fill's trade, to the tick away from the trade, never nearer than 8 ticks (an EMA not known or on
   the wrong side: exactly 8 ticks); then at each later bar's completion the stop to that bar's EMA, only the trade's way and
   strictly on the stop's side of the bar's close, 500 ms between moves as the other trails. No target, alone. Kept in
   `managed.txt` through a restart; after a feed drop the rebuild's catch-up replays the bars it missed, as the ATR trail.
4. **A trail's first bar when the execution comes late** (the independent review): the trade that finishes the fill's own bar
   can reach ChartBridge before the execution does, so the ATR or EMA trail never saw that bar's completion and missed the move
   the engine makes at its end. Now, when the legs are placed and the last finished bar of the trail's size ended after the
   fill, that bar's trail step runs once for the new legs by the same rule (the ATR trail's best from the fill to that bar's
   end), and the move goes at the next trade by the usual rules (500 ms apart, never at or through the last trade). This fixes
   the 0.7.0 ATR trail too.

Each refused in one plain sentence at check 4 (with a split, `targetR`, the other target fields, a stop-limit, a plan with no
target for the two targets, `stopPrice` for the EMA trail, Order Strategies off, a tick that is not 0.25), and by name while the
session's bars or levels it reads are not ChartBridge's own. The order strategy carries them as an agent's own keys (`t1Session`,
`t1MinR` on one target alone, `t1Band`, `emaTrail`, `emaLength`), refused from the page. PROTOCOL.md "Plan fields for the spec
runner (0.7.0)" gains its 0.9.2 part. Proved in `check/AgentHarness.cs` (`PiecesFive`) against the engine's rules ported there a
second time: every EMA and middle band on the engine cases' tape to the last bit, the first stop and every move of the EMA trail
through the order path, the band and the nearest level at the fill, each refusal, a feed drop and a restart.
`nt8/check/check.sh` compiles `ChartBridgeLanes.cs` again (left out of its list since 0.9.0, so it failed to compile on its own).

## Chart 1.72.2 (2026-12-17): the Flow panel's control table fits (page only)

Anthony 2026-12-17: "the numbers in the right column are cut off" (the Flow tab's Who is in control). On Windows the side
column's scrollbar takes about 17 pixels, and the table's fixed columns were 6 pixels inside the card without it, so the Delta
and Buy columns were cut. The buy share bar now gives up its width first (to none) and the label column is 4 pixels narrower, so
the numbers keep theirs. `test/flow-smoke.mjs` checks every row fits with a 20 pixel gutter taken from the side column. No
ChartBridge change; `minChartBridge` stays 0.6.2.

## ChartBridge 0.9.1 and chart 1.72.1 (2026-12-16): Anthony's rulings on the bot module, built, not installed

ChartBridge 0.9.1 is BUILT, NOT INSTALLED, built on 0.9.0 (itself not installed): it goes with 0.9.0 to the independent review and
the install card. Items 1, 2, 4, 5 and 6 touch the order path or the update gate and are listed one by one for the review. The page
(1.72.1) is unchanged and works with any ChartBridge from 0.6.2: `live/COMPAT.json` `minChartBridge` stays 0.6.2.

### ChartBridge 0.9.1

1. **One PC per firm, the takeover gap** (Anthony's rule 2: "a PC that cannot confirm it still owns the firm takes no new
   entries"): a trader's new entry, pick, Auto and its restore on a prop account need The Desk's account ledger read in the last
   150 seconds (`ChartBridgeGroups.FirmFreshMs`; two missed reads of the once a minute poll, which is timed from its start while a
   reading is stamped at its answer; 10 minutes before). Exits always go; Anthony's own ticket and the copier use the last reading
   whatever its age, as before.
2. **No trades on short days** (Anthony's rule 3): on a session the shared CME calendar closes early (an early close or a holiday
   halt) the order path (`ChartBridgeGroups.EntryCheck`, after an exit has passed) refuses every new entry of the bot, an agent
   and a lane all session: "No new entry today: a short day (an early close or a holiday halt); exits, flattens and stops still
   work". A date the shared calendar does not cover is never guessed a full session: no new entry. Anthony's own trading is
   never held by it: his ticket, his copier (Anthony at the review: "Copier keeps copying") and a Copilot proposal he accepts. The
   0.8.0 early close flat stays as the backstop for a position carried in. An armed lane is held for the session with
   `GO_SHORT_DAY` (`nt8/LANE_CONTRACT.md` section 16), the Arm standing, and so is an Arm made on such a session.
3. **Plain words**: every code that refuses an Arm, holds a lane or disarms it (`ARM_*`, `GO_*`, `STOP_*`, `CONTRACT`,
   `LANE_UNKNOWN`, `LANE_ARMED`, `LANE_FILE`) carries one plain sentence with no code names, the disarm's status line too; the code
   and the technical detail go to the Output window. No check or code removed.
4. **The pick before every entry and once a minute** (ruling 22d; Anthony at the review: "a check every half second is
   excessive"): the armed pick file is read right before every new entry of the lane and in the background once a minute (one
   read at a time a lane, never on the agents' pass, which never waits on it); another sha256 than the Arm's, or the file gone,
   disarms (`STOP_PICK_CHANGED`) and refuses that entry. A file whose size and last write time match its last good read is not
   hashed again.
5. **An update between sessions** (ruling 22b, "after an update ALWAYS re-arm by hand"): an armed lane flat between sessions (the
   market closed, not within 5 minutes of the open, nothing of its own open, every seat idle) no longer counts in `/diag`
   `copyGate` `agentsArmed`, so the PC updater may copy a new ChartBridge then; the restart brings every lane back disarmed
   (`STOP_RESTART`).
6. **A late runner** (ruling 23f): a lane held `GO_RUNTIME` for no runtime at the check near the open is released by itself when
   a `lane/1` runtime says hello later that session; the check runs again and the lane's words in Legion's feed say it was
   released and when.
7. **Closing after a self disarm** (Anthony at the review): a lane that disarmed itself while in a trade (its pick or runtime build
   changed, its accounts changed, the roll) may still close that position by its own exit logic: its runner's `flatten` is taken
   while it holds something of its own. Never a new entry; its stop and target stay; once flat, nothing more. Not after Anthony's
   Stop, the kill switch, Legion's Demote or a restart.
8. **The calendar's end said early**: from 30 days before the shared CME calendar ends (2027-12-31), `/diag` and Legion's feed
   carry `calendarWarning`, one plain line; never a block before the end.

9. **A pyramid version as a lane's pick** (the live hookup): `GET /roster` serves `pyramid.version/1` files, checked whole, and
   `laneArm` takes one as the pick with the same sha256 pin, the same check before every entry and once a minute, and the same
   disarm on a change; a malformed one is listed with why and cannot be armed; a version not made for the lane's stage is refused
   (`ARM_PICK`). A lane's plan may be a limit entry, a stop entry (`stopEntry`) or carry no fixed target (`noTarget`), as every
   agent's: nothing new was needed there, the harness now shows it for a lane.
10. **The Live lane** (Bot-Lab rules 5a): a lane of stage `live` on a firm's Live account or one of Anthony's own live accounts
   (its group typed `live`), sized like any lane up to the hard ceiling, never the personal account. No consistency rule on a
   Live account; our own account (listed by The Desk as live, with no firm) is outside one PC per firm and one direction per
   firm, so a stale ledger cannot hold it, while a firm's Live account keeps its firm's rules; one The Desk has not listed yet
   (or whose list could not be read) holds: no Arm, no new entry by the bot, an agent or a lane; on a bots-only PC, an account The Desk types `live`
   is prop. Every eval and funded answer is unchanged.
Harness: `nt8/check/AgentHarness.cs` (rule 2), `nt8/check/OrderPathHarness.cs` (rule 3 on every source, the copier and an
accepted proposal free, the backstop flat), `nt8/check/LaneHarness.cs` `Lanes091` (`GO_SHORT_DAY` at the check and at the Arm,
22d, the close after a self disarm, 22b and the 5 minutes, 23f, the calendar's end, the words); each new check fails on the build
before it and passes on 0.9.1.

## ChartBridge 0.9.0 and chart 1.72.0 (2026-12-16): the bot module (lane/1), built, not installed

ChartBridge 0.9.0 is BUILT, NOT INSTALLED: it waits for its own independent review and its own install card (new behaviour on the
order side of the bot channel). The page (1.72.0) is unchanged and works with any ChartBridge from 0.6.2: `live/COMPAT.json`
`minChartBridge` stays 0.6.2.

### ChartBridge 0.9.0

- **The lane contract, `lane/1`** (`nt8/LANE_CONTRACT.md`, summary in `nt8/PROTOCOL.md` "The lane contract"), written first and
  now built in the new `nt8/ChartBridgeLanes.cs`: a lane is one object with one file (`lane-<id>.txt`) on an agent of
  config.txt's agents line, its runner connecting as today.
- **One Arm, all or nothing** (`laneArm`): the 13 checks in order, each with its code (`ARM_STRICT` to `ARM_SAVE`); a refusal
  leaves the lane exactly as it was; then the pick and Auto in one step under the agent's placement gate. The Arm record
  (pick, its sha256, the rules' sha256, seats and sizes, stage, ChartBridge's version, contract, runtime) is in the lane file.
- **An Arm stands until stopped**: no end at 17:00 ET and no reset to None for a lane; checked before each session
  (`GO_PICK`, `GO_HOLD`, `GO_SEAT`, `GO_RUNTIME`, `GO_SIZE`: held for that session, the Arm stands). The flat times are
  unchanged.
- **Disarmed** by a Stop (`STOP_ANTHONY`), the kill switch (`STOP_KILL`), Legion's Demote (`STOP_FLAG`), a restart
  (`STOP_RESTART`: every lane comes back disarmed, the saved Auto is never written or read for a lane), the roll at `rollAt`
  (`STOP_ROLL`; the roll code itself is unchanged and never disarms), a change of its seats or their stage
  (`STOP_LANE_CHANGE`), a changed pick file (`STOP_PICK_CHANGED`) and a changed runtime build (`STOP_RUNTIME_CHANGED`).
  A disarm cancels the lane's own unfilled entries and keeps its position with its stop and target.
- **`maxQty` below a lane's size refuses the Arm** (`ARM_SIZE`, Anthony 2026-12-15, "Refuse the Arm"), never a silent cap.
- **The handshake**: `agentHello` takes `contract`; `welcome` carries `contract` and `lane`; no common contract is a
  `reject` with `code` `CONTRACT` and the connection closes; a runner with no `contract` is served as before and never
  trades a lane.
- **Legion's feed** carries `contract` beside `format`, `lanes` (per lane its state, code, words, seats as counts and group
  ids, pick, `rulesSha`, per-seat `sizes`, `armedAt`, `armedFor`) and `laneAlerts`, and the fills by change (`fillsFrom`,
  `fillsTo`; a Legion that sends no cursor gets the full list as before). Legion's commands gain the five lane types.
- **The order path is unchanged**: a lane's plan goes through plan checks 1 to 12, the owner lock, the shared gates and the
  order path as every agent's; the module adds one refusal in plan check 2 for a lane that may not enter. Every shared file
  but `ChartBridge.cs` (its version and one dispatch line for the lane messages) is the 0.8.3 file byte for byte
  (`test/nt8-record.test.js`). Harness: `nt8/check/LaneHarness.cs`.
- **The independent review's fixes (of 8181a69)**: a refused Arm leaves the pick and its file exactly as they were (`ARM_OFF`
  while Flatten and turn off waits, `ARM_APPLY` for a failed apply); the lane guards run under the placement gate and nothing
  lets a page message past them; the rules in force must be the Arm's (`STOP_LANE_CHANGE`); the watcher decides under the
  gate and only for the Arm it read; the before-session check also runs from 30 minutes before the open, holding
  `GO_RUNTIME` with no runtime; a flatten that cannot start is FAILED and an alarm; Legion's acks carry the code; the fills
  cursor is read from a top-level key only; one group-seat lane in the harness (`nt8/LANE_CONTRACT.md` section 15).

## ChartBridge 0.8.3 and chart 1.71.0 (2026-12-16): the calendar roll

ChartBridge 0.8.3 is copied by the PC updater and needs F5 in NinjaTrader once flat. The page (1.71.0) is unchanged and works
with any ChartBridge from 0.6.2: `live/COMPAT.json` `minChartBridge` stays 0.6.2.

### ChartBridge 0.8.3

- **The calendar roll replaces the liquidity roll** (Anthony 2026-12-15, after neither trading PC moved to 03-27): NQ with MNQ
  and ES with MES roll from 17:00 New York on the Friday a week before expiry, in that weekend break, so the Sunday 18:00 open
  trades the new contract on every PC. No volume watch and no F5 (`nt8/PROTOCOL.md`, The calendar roll (0.8.3)).
- **A blocked roll is loud and retried:** a position, a working order or a trader in Auto holds it, said at once with why;
  an error from 30 minutes before the open; a session on the old contract says so; tried again at every break. It never
  touches an order.
- **A PC off at the roll catches up** at its first look where nothing holds it, the market open too; a roll that was held
  stays held through a restart. After every roll, anything left in the old contract is said loudly and left as it is.
- **An account that may trade but is not connected holds the roll** (it lists nothing, so it is never read as flat).
- **A pin the calendar has rolled past is said** (page, `/diag`, Legion), with how to remove it.
- **Legion's feed carries a `roll` block** per pair (counts only, never an account's name) for its alerts.
- The order path is the 0.8.2 file byte for byte (`test/nt8-record.test.js`). Two harness checks that pinned the version
  number by hand (left at 0.8.1 by 0.8.2) now follow the current version.

### Installing on a pinned PC

Both trading PCs are pinned to 03-27 for NQ, MNQ, ES and MES by hand. After 0.8.3 is in: remove the four `contract.` lines
from config.txt, press F5 in the 17:00 to 18:00 break with nothing open, and check `/diag` `roll`: `current` 03-27 for both
pairs, `pinned` empty, `pinWarning` null.

## ChartBridge 0.8.2 and chart 1.70.0 (2026-12-11): Flow on the right bar, Legion's panel only without a token

ChartBridge 0.8.2 is copied by the PC updater and needs F5 in NinjaTrader once flat. The page (1.70.0) works with any
ChartBridge from 0.6.2: `live/COMPAT.json` `minChartBridge` stays 0.6.2.

### The page (chart 1.70.0)

- **Flow's "Where size traded" circles sit on the bar that traded them** (Anthony 2026-12-11): a cell is a half hour's
  heaviest price and was drawn at the half hour's middle (on a 15 minute chart, the edge between two bars). `FC.cellBar`
  puts it on the chart bar of its half hour where the 1 minute bars holding its price traded the most volume; a price no
  bar of its half hour traded is not drawn.
- **The words under each Flow card go behind an i** (click to open); what was counted and from when stays on the card.
- **Who is in control** has the last 5, 15 and 30 minutes, hour, 4 hours and the session, each with bought, sold, delta
  and the buy share.
- **The Agents panel's total**: no account to sum reads "none, no account in a lane"; a PC with no feed is named in the
  total only when one of its cards is in it.

### ChartBridge 0.8.2

- **A `legion` line with no `legionTokenFile` is the page's Legion panel only**: `/diag` says `"panel only"`, nothing is
  sent and nothing counts as a failed send (HOME 2026-12-10 counted 116 "failed sends" that never left the PC). No order
  path change (`nt8/check/LegionHarness.cs`).

## ChartBridge 0.8.1 and chart 1.69.0 (2026-12-10): the liquidity roll, Flow on the chart grid, the move profile drags

ChartBridge 0.8.1 is copied by the PC updater and needs F5 in NinjaTrader once flat. The page (1.69.0) works with any
ChartBridge from 0.6.2: `live/COMPAT.json` `minChartBridge` stays 0.6.2.

### The page (chart 1.69.0)

- **Flow is a panel on the chart grid** (Anthony 2026-12-10: "it was supposed to be build as I intended, as an actual panel
  we can just add to the chart grid"): + Add panel offers Flow; it mounts in the workspace (`live/workspace.js` mountFlow)
  on the page's own shared feed, its instrument, bars and indicator menu in the panel's header, the chart and its five
  readouts in the body, each Flow panel its own instrument and bars, saved with the layout. The Flow window (`flow.html`)
  and its top bar button are gone. The Flow files (`flow-core.js`, `flow.js`, `flow.css`) are on the PC install list
  (`nt8/install-files.json`) at last: they never were, which is why the Flow window did not open on WORK.
- **The move profile drags** (Anthony 2026-12-10: "the ability to click and drag expand shrink and move it"; what changes:
  "Its measured span"; the colours stay as they are): drag an edge to widen or narrow the span, or the histogram or the tag
  box to slide it, in whole bars; while dragged it is drawn ESTIMATED, on release it is measured again and EXACT asked
  again. Its edges and grips show only under the mouse; a press elsewhere on the span still pans; Shift and Ctrl never
  grab it; a cancelled drag leaves it as it was (`test/move-profile.test.js`, `npm run smoke:profile`).
- **The Agents panel is a view into Legion** (Anthony, structure review 2026-12-09, item 11: "I would like to maintain a panel
  in my chart page that is a view into legion. Whats running, days performance, position, p&l. Just so at a glance from my
  trading, I can also see the bots positions"; 2026-12-10: plain cards, not the drone sky): + Add panel, Agents shows one small
  card per running bot on every trading PC (its name, PC and lane, account chips by their real names, Auto, Copilot, Shadow or
  Off, each account's position: side, size and average, and the day's P&L) and a total line (today's P&L of every account
  Legion knows, each PC's feed age). Read only, no button that acts: "Open Legion" is a plain link (a new window), the controls
  stay in Legion. Its source is Legion's new `GET /api/glance` (Bot-Lab `legion/glance.py`, branch `claude/legion-glance`),
  read every 2 s, one read a page, only while the panel is shown, with no credentials; Legion's address is ChartBridge's own
  (`legion` in config.txt), read from `/diag` `legion.url` (ChartBridge 0.8.0: no ChartBridge change). Plain words when Legion
  is not set on this PC's ChartBridge, when the server cannot be reached (the last answer kept, greyed) and when nothing runs;
  a number Legion does not know says "not known". New `live/legion-glance.js` and `live/legion-glance.css` (installed); the
  panel no longer mounts the Drone sky: `agents-sky.js` and `agents-strip.css` are no longer loaded and are kept, installed,
  until their removal is proven (`agents-strip.js` stays loaded: the quote line uses its `cleanBar`). Tests:
  `test/legion-glance.test.js`, `npm run smoke:agents` (`test/legion-glance-smoke.mjs`, a made-up Legion labelled SAMPLE DATA;
  the fake bridge's new `--legion-url`; screenshots `test/out/legion-glance-*.png`); `npm run smoke:agents-strip` is retired
  with the sky.

### ChartBridge 0.8.1

On 2026-12-10 a trading PC restarted and rolled NQ, MNQ, ES and MES to 03-27 by the old rule (8 days before expiry) while the
12-26 contracts (expiry Friday 2026-12-18) still held the liquidity; 03-27 barely traded on that feed, so every chart was
choppy. Anthony: "We should not be auto rolling this early as a rule of thumb, usually 3 days before or so is where I will
roll." and "Its not always a firm day here or there, I follow the liquidity." Both PCs are pinned to 12-26 in config.txt for
now; with this release the pins can come out.

- **Watch both contracts** (`nt8/ChartBridgeRoll.cs`): from 14 days before expiry ChartBridge also reads the next contract's
  daily volume (and open interest, for `/diag` only), quietly, from its own timer.
- **Roll when the liquidity has moved:** the next contract's daily volume above the current one's at every look (once a
  minute) through one full session, 18:00 to 17:00 New York. One odd hour never flips it. MNQ follows NQ, MES follows ES: a
  pair never splits.
- **Only in the session break, and only when nothing is open:** no position and no working order in the pair on any
  account, no agent in Auto, the personal bot in Shadow on the pair. Otherwise it waits and says why on the page, in the
  Output window and in `/diag`.
- **The backstop:** at the latest 2 trading days before expiry (for 12-26: from the session of 2026-12-16), still only when
  safe; held past it, it says so loudly (an error on the page).
- **contract.<ROOT> still wins** for that root. With every served root of a pair pinned, nothing is watched.
- **One line when it rolls,** on the page and in the Output window: `Rolled NQ and MNQ to 03-27: daily volume 03-27 412k vs
  12-26 388k`. The switch reconnects every page, as a restart would.
- **The same on every PC** (only the feed's numbers and the CME calendar decide), and **kept** in `contract-roll.txt`: a
  restart keeps the contract it had and never rolls early; a decision for an expired contract is cleared.
- **Bars per session:** the 1-minute bars to The Desk use the old contract for a session before the roll and the new one from
  it on; the tick file already keys each session by the contract it traded.
- `/diag` `roll`: both contracts' daily volume, the crossover time, what is due, pending or held (counts, never an account).
- Nothing in the order path changes for the roll (`ChartBridgeOrders.cs` and every other add-on file but `ChartBridge.cs`,
  one line of `ChartBridgeBars.cs`, the token file read in `ChartBridgeLegion.cs` and the prop rule below in
  `ChartBridgeAccounts.cs` and `ChartBridgeAgents.cs` are the 0.8.0 files, `test/nt8-record.test.js`). YM and RTY keep the index date rule.
- **The server takes new and promoted evals by itself** (Anthony 2026-12-09: "I would almost never pull the charting page up
  on HOMESERVER, as we dont trade from there, so new eval accounts or evals that promote to funded should be automatically
  accepted there"): on a bots-only PC (`botsOnly = true`) with no personal account picked, an account is prop when The
  Desk's account ledger types it eval or funded (the list ChartBridge already reads once a minute with the lane rule), with
  the same NinjaTrader tests (listed, never Sim, Backtest or Playback). A new or promoted eval is prop at the next read,
  with nothing done on the PC. Until the ledger is read nothing is prop, and a saved Auto waits for it instead of being
  dropped. A personal pick, if one is made there, decides as on every PC; every other PC is unchanged. The accounts message
  gains `propBy` (`personal`, `ledger` or null). Harness checks in `nt8/check/AgentHarness.cs`; 5881 pass.
- **You fill the lanes** (Anthony 2026-12-10, "You fill the lanes (Recommended)", over the lane rule of 2026-11-13):
  `laneRule = leave` in `config.txt` keeps the rule's once-a-minute read of The Desk (so new and promoted evals show as
  prop, and a bots-only PC's ledger works) and its leave moves (blown, passed, archived, the other lane's kind), and never
  joins an account to a lane by itself: Anthony adds accounts in Legion. `laneRule = on` (the default) and `off` are as
  before. The groups message's `laneRule` state stays `on` (The Desk is read) and its `why` says `leave only`. Harness check in `nt8/check/GroupsHarness.cs`.
- **The review of 0.8.1:** a position or a working order in the contract the pair rolls TO no longer holds the roll (only
  the old contract's can be left behind by a switch); once the old contract's expiry session has ended, the roll is made
  at the next break whatever holds it, said as an error (nothing can still trade in an expired contract); a roll's hold
  names the personal account as "the personal account", never by its name; `contract.<ROOT>` pins and `laneRule` are
  reset on every read of `config.txt`, so a line taken out goes. Harness checks in `nt8/check/RollHarness.cs`.
- Tests: `nt8/check/RollHarness.cs` (in `npm run check:orders`): a replay of 2026-12-01 to 2026-12-18, a crossover that
  reverses, holds for a position, a working order and Auto, pins, restarts, the backstop, two PCs, per session, the switch.

Also in 0.8.1, the feed to Legion's token file (`nt8/ChartBridgeLegion.cs`): a `legionTokenFile` that was missing or empty at
the start used to stay empty until the next F5. Now only a token that reads is kept, and a missing or empty file is read
again at every try (a refused token was already read again after 30 s), so a token file put in place after ChartBridge
started works with no F5. The token is still never logged, shown on `/diag` or put in a message (`nt8/check/LegionHarness.cs`).

## ChartBridge 0.8.0 and chart 1.68.0 (2026-12-09): the reset build: the feed to Legion, the order path, ES and the bid and ask, the heartbeat, Flow and Profile

- **The old Legion page and the shadow league are retired** (PR 135): Legion is its own app in Bot-Lab now, and the chart
  page's agent strip has no shadow league button. Their smoke scripts are gone with them.

ChartBridge 0.8.0 is the ChartBridge side of the reset build (Bot-Lab's Legion, Anthony 2026-12-05: one build, nothing left
out). `ChartBridgeOrders.cs` is the 0.7.2 file: Legion's controls reach the order path only through the page's own handlers
and their checks. Two of Anthony's rulings of 2026-12-05 (Bot-Lab law 2.43, item 185) change an agent's limits, below. It is copied by the PC updater and needs F5 in NinjaTrader once
flat, with the rest of the reset build. `live/COMPAT.json` `minChartBridge` stays 0.6.2.

In plain words: Legion, the command page on the server, shows every trading PC's lanes, accounts and bots on one page. Each
PC's ChartBridge now tells it what its own pages already see, once a second when something changed and every 5 seconds as a
heartbeat, so a quiet PC and a dead one look different.

- **The size ceiling (Anthony 2026-12-05, "I lean A"):** an agent's hard ceiling is 4 minis or 40 micros (2 and 20 before),
  a backstop: each account's own firm limit (its group rules' max minis and micros, 10 micros one mini, checked on every
  entry since 0.6.6) decides below it, so a 50K account trades the size its tests used. The agents' shipped MNQ cap is 40
  (20 before). An agent's default size, with no maxQty line, stays 2 minis or 20 micros; the personal bot keeps its own
  ceiling of 2 and 20 (`BotCeiling`). The chart page's Agent tab takes 1 to 4 and 1 to 40 (`live/agent-core.js`).
- **16:00 is the hard cutoff (Anthony 2026-12-05):** an agent's flat time may be 16:00 at the latest (15:59 before), the
  builds' own cutoff; anything later is refused, on the page and in ChartBridge.
- **`agentRules` and `groupSave` are Legion commands:** Legion's Arm sends the build's own rules from its roster file (Bot-Lab
  `specrunner/cbrules.py`, Anthony 2026-12-05: ChartBridge adopts the rules that come with the build), through the page's
  own handler and every one of its checks, before the pick and Auto. `groupSave` makes a new lane (Legion sends a new group
  only, named and typed eval, funded or live; Legion's add an account is the existing `accountGroup` with The Desk's rules).
- **The feed (`nt8/ChartBridgeLegion.cs`):** from the account timer, never NinjaTrader's event thread: the accounts message,
  the groups message, every agent's strip and the bot's strip exactly as the pages get them, the fills of the last 24 hours
  as the pages got them (at most 1000, newest kept), and the last NQ and MNQ prices (null when none is under a minute old),
  as one `POST <legion>/api/pc/feed` (format `legion.pc/1`) with the PC's name (config.txt's `pc`, else the computer name).
  One send at a time, 3 s time limit, at most 4 MB.
- **config.txt:** `legion = http://<server>:8861` turns it on (off by default; anything but http or https leaves it off and
  says so); `legionTokenFile` names the file whose first line is this PC's token, sent only in the `X-Legion-Token` header,
  never logged, never on `/diag`, never in a message. A refused token (401 or 403) waits 30 s and the file is read again, so
  a fixed file needs no restart. A missing file sends nothing and says so.
- **`/diag` `legion`:** on, the address, the state (`off`, `sent`, `refused`, `down`) with why, the last good send, counts.
  One Output line when the state changes, never one a second.
- **Fills:** one listen-only line in the fills delivery (`ChartBridgeLegion.OnExec`), after the order path, the bot, the
  agents and the Order Strategies, never in their way.
- **Legion's commands (the controls):** Legion's answer to a feed may carry presses, one a line after `legion.commands/1`
  (`<id>` tab `<message>`), each from a fixed list: a bot's mode (`agentMode`: Stop new trades is Shadow, its unfilled
  entries cancelled and an open trade keeping its stop and target; Arm and Resume are Auto naming its roster file and that
  file's sha256), its pick (`agentPick`), its lane (`agentAccount`), Stop all automation (`agentStopAll`, Hold: flatten
  and stop), Flatten and turn off (`agentFlattenOff`), a member's lane and bench (`accountGroup`, `memberBench`). Each runs
  through the page's own handler and every check it has, as a signed-in v3 page of its own for that one command, its cid
  the command's id; an order, a plan, a change or a cancel is never one. Each id runs once. Its outcome (refused with why,
  or done with its status line) goes back in the next feeds as `acks` until one carrying it was taken. The heartbeat is 1 s,
  so a press reaches the PC within about a second.
- **`botsOnly = true`** (config.txt, off by default; the server, Anthony 2026-12-05): no person trades from this PC. A
  page's new entry (`order`, `plan`, `groupOrder`) is refused before the order path, and the copier and the personal bot's
  page messages are refused; every exit (flatten, cancel, cut half, a moved stop or target) and Legion's commands go.
- **A group's Type may be `live`** (a Live lane: Anthony's own sub account, set by hand; the lane rule never moves one). An
  older ChartBridge cannot read a groups.txt holding a live group: do not go back past 0.8.0 with one saved.
- Tests: `nt8/check/LegionHarness.cs` (off, the address check, no token, the token in the header only, the heartbeat, a change
  at once, a refusal and the file read again, a slow Legion, the timer's own build, the fills and the prices, the commands
  (the head, the list, each id once, no cid of its own, the page's own handler deciding, the acks), botsOnly, the live Type; in
  `check/orders.sh`). The harness checks 0.7.2 left behind are brought up to it: the page's fill says `page`
  (`AgentHarness`, `GroupsHarness`), and the 1-minute bars' version check reads 0.8.0 (`BarsHarness`).

### The heartbeat file (Anthony 2026-12-09: an e-mail when NinjaTrader is down on the server)

NinjaTrader on the server needs a sign-in by hand after a crash or a restart. ServerWatch, on the same PC, e-mails Anthony when
NinjaTrader is closed, sits at its sign-in window, or a connection drops; it cannot see inside NinjaTrader, so ChartBridge now
writes a small file it reads. Read only: `ChartBridgeOrders.cs` is unchanged and the feed to Legion is unchanged.

- **The file (`ChartBridgeHeartbeat` in `nt8/ChartBridge.cs`):** every 60 s while ChartBridge runs (the first at once),
  `{"format":"chartbridge.heartbeat/1","at":<UTC ms>,"version":"0.8.0","connections":[{"name","status","price"}]}`: each of
  NinjaTrader's connections by its own name (never an account, a user name or a password) with its status in lower case
  (`connected`, `connecting`, `connectionlost`, `disconnecting`, `disconnected`), and its price feed apart (`price`, the same
  words: orders up with prices down reads status `connected`, price `connectionlost`). Written whole to a temp file beside it, then
  replaced, so a reader never sees half a file. No add-on runs at NinjaTrader's sign-in window, so a stale file means NinjaTrader
  is not running, not signed in, or ChartBridge did not start.
- **config.txt:** the default is `<NinjaTrader's user data folder>\ChartBridge\heartbeat.json`; `heartbeatFile = <full path>`
  moves it, `heartbeatFile = off` turns it off. A failed write is said once in the Output window and never stops ChartBridge.
- **`/diag` `heartbeat`:** the path in use, the last write, the last error, counts.
- **PROTOCOL.md** "The heartbeat file (0.8.0)" says all of it.
- **Tests:** `nt8/check/HeartbeatHarness.cs` (in `check:orders`: the exact shape, names only, the replace over a half temp file,
  the off switch, a full path elsewhere, a write error that never throws and is said once, the timer started and stopped,
  `/diag`), `test/nt8-heartbeat.test.js` (the config key, the default path, the hooks, C# 5).

### The order path: the early close flat, the runner's expected position and the held list (Bot-Lab plan items 10 to 12)

In plain words: on a day the CME closes early (the day after Thanksgiving and Christmas Eve at 13:15, a holiday halt at 13:00)
a bot now goes flat 5 minutes before the close and takes no new entry in the minute before that, as the backtests do. A bot's
runner can tell ChartBridge the position it expects on each account, and Legion shows it beside what the broker shows, so a
difference is seen; a difference is a flag only and never sends an order. And every entry ChartBridge held back because of a
limit (the firm's max contracts, the daily loss, the room left, or a bot's size ceiling) goes to Legion as a short list, so
it can raise a risk alert. `ChartBridgeOrders.cs` is unchanged (the 0.7.2 file); the order path's decisions are the same
except the early close's earlier times.

- **The early close flat (item 10; Anthony 2026-12-06, "Five minutes early (Recommended)"):** an agent's flat on a session the
  shared CME calendar closes early is the close less 5 minutes (when earlier than its `flatAt`), and its entries end 1 minute
  before that flat (when earlier than its `entryUntil`): Bot-Lab's `teststudio/engine.py` `_effective_flat_ms` and
  `_effective_until_ms`, minute for minute (13:15: entries to 13:09, flat 13:10; 13:00: 12:54 and 12:55; Good Friday 2026's
  09:15: 09:09 and 09:10). `ChartBridgeAgent.ForSession` cuts a copy for the entry window, the flat hours and the flat time;
  the rules as set never change. The early sessions are the shared calendar's own rows (`shared/cme_calendar.json`, kinds
  early and halt), carried in `ChartBridgeCme.SharedEarlyRows` because NinjaTrader compiles only `.cs` files, held to the
  file row for row by `test/nt8-early-close.test.js`; past the calendar's end (2027-12-31) nothing is cut, as Bot-Lab's
  engine and runner. The refusal and the flatten's status say the cut; the strip gains `earlyClose` on such a session and
  `/diag` `agents.<id>.earlyClose` says today's close and the calendar's end.
- **The runner's expected position (item 11):** a new agent message, `{"type":"expected","account","root","side","qty"}`
  (side long, short or flat; qty 0 to 1000, 0 exactly when flat), one seat and root each, the latest kept (at most 100),
  cleared when the runner connects or goes, not counted in the 10 a second. The agent's strip (the pages and Legion's
  feed) gains `expected`: each with the broker's position, `match`, and `flag` once a mismatch has lasted 5 s (one Output
  and agent-log line when it starts and when it ends). A flag only: nothing is placed, changed, cancelled or closed.
  `/diag` counts them (`stated`, `mismatched`, `flagged`). Bot-Lab's runner does not send it yet.
- **The held list (item 12, Legion checklist 2.13):** the feed gains `held`, every entry held back by a limit: the firm's
  limits on the bot's, an agent's or the copier's entry (`MachineHold`: `max`, `dailyLoss`, `floor`, `daily`) and an agent's
  plan over its size ceiling or this PC's cap (`ceiling`, `cap`; once per plan, not in shadow), each with who, the account
  (or the group), root, size, the limit and the refusal's own words. The same hold folds into its row (`n`, `last`). At
  most 50 rows, newest kept, 24 hours each (why 50: PROTOCOL.md). `/diag` `legion.held` is the count. Read only.
  Widened (the coordinator, for checklist 2.13, display only), each with its own word: the go-live guards (`firmDirection`,
  `firmPc`, `firmUnknown`, `ChartBridgeGroups.FirmWord`; an agent's plan check and each group seat it sits out, and the real
  order attempt of the bot, an agent or the copier, never Anthony's own ticket), the day's profit and loss stops (`dayStop`,
  `dayLoss`), a group seat sized 0 (`size0`) and an account's daily loss hit (`dailyLossHit`, once a trading day). The strip's
  `earlyClose` says `covered` (false, with the times null, on a session past the shared calendar).
- Tests: `nt8/check/OrderPathHarness.cs` (run inside `AgentHarness`, in `check/orders.sh`): the calendar's rows, the cut on
  every kind of session (an overnight window, rules already earlier, Good Friday), an agent's plan refused at 13:09:30 and
  placed at 13:08, its flatten at 13:10 and not at 13:09:59; every refusal of `expected`, the strip's rows, the flag after
  5 s and said once, the match again, nothing sent to NinjaTrader, the feed, the runner gone; the held list's fold, bound,
  age and feed, an agent's ceiling and cap holds, each firm guard's word and the bot's attempt (Anthony's ticket left out), the
  day's loss and profit stops, a seat sized 0 (`GroupTrading`), the strip's `covered` false in 2028. `GroupsHarness` checks
  each firm's-limit hold on the list and the daily loss hit once. The 0.5.2
  review's halt checks (a position held into a holiday halt or an early close is never closed into the halted market, and
  closes at the open) moved from 2026's sessions to 2028's, past the shared calendar where nothing is cut: on 2026's an agent
  is now flat 5 minutes before the halt, so a position reaches the halt only when that flatten could not run.
  `test/nt8-early-close.test.js` pins the calendar's rows, the cut's constants, the message's keys and the list's bound;
  `test/nt8-record.test.js`'s 0.8.0 pins name `ChartBridgeAgents.cs` and `ChartBridgeGroups.cs` as changed for these items
  (the groups file by its exact diff), and `test/nt8-agents.test.js`'s source pins follow the plan check's new lines.
- PROTOCOL.md: "The reset build's order path: the early close flat, the expected position and the held list (0.8.0)", and
  the feed's `held`.

### The tick file for more roots, with the bid and ask at each trade (Anthony 2026-12-08, Bot-Lab plan item 13d)

In plain words: the tick file that sends each session's NQ trades to The Desk can now record ES (or any root named) as well,
each contract on its own, and each trade it records carries the bid and ask its side was judged by. A PC that sets nothing
records NQ only, exactly as before. The Desk's side (taking ES and the new columns) is a separate change to The Desk; it is installed
first, then this ChartBridge.

- **`tickFileRoots = NQ, ES`** (config.txt; default NQ only): the roots whose trades are captured. Files, cuts, chunks and the
  final day were already keyed by session and contract, so each contract keeps its own; a chunk's and a day part's `root` now
  comes from its contract (`"ES 12-26"` is `ES`), never a fixed `NQ`. Each contract's final pull (the evening window, 16:15 to
  17:50 ET, the weekend, and the morning catch-up) runs one after another through the same gate, one a pass, oldest key
  first, each with its own check and retries.
- **The bid and ask at each trade:** the side tagger (`LiveSideTagger.Tag`) now also gives the quote it judged the side by
  (none when it had none or it was stale), and the tick file writes it: the raw line is `u,p,v,s,m,b,a` (b and a empty when
  not known), and with `tickFileQuotes = on` a chunk's `cols` are `["u","p","v","s","b","a"]` (null when not known). A raw line
  of an earlier release still reads. A cut's side counts read each line's method field, not its last. With the switch on the
  final pull's day parts carry them too (the
  coordinator for Anthony, 2026-12-09: the bid and ask are for the master days): `cols` `["u","p","v","s","b","a"]`, each trade's
  bid and ask as NinjaTrader's history stored them (`BuildTickDay`), null where it has none. The history check is unchanged: it
  compares the trades only; b and a are carried, never checked. The Desk still reads day parts and chunks with the four old cols
  (earlier releases send them).
- **`tickFileQuotes = on`** (config.txt; **OFF by default**, review D1): off, chunks and day parts are 0.7.x's four columns
  `u,p,v,s`, byte for byte, so a Desk or a caretaker that reads only those never refuses them (a refused day is set aside and
  stays there); the raw line keeps b and a on the PC either way. On, the six columns. The install card turns it on once The
  Desk and the caretaker 1.7.0 that read the six are installed. `/diag` `tickFile.quotes` says which.
- **ES never costs NQ data** (review D7): the roots other than NQ are a lane of their own. They queue on their own count
  (100,000; NQ keeps its 200,000), have their own budget inside `tickFileMaxMB` (`tickFileOtherMB`, default 512, at most half),
  and over it drop only their own trades; NQ's budget is `tickFileMaxMB` less theirs while another root is listed or has files
  (the whole of it otherwise, as before). Their lost trades never flag NQ's files. A root other than NQ keeps no day The Desk
  refused and nothing of a session over 14 days old (twice rawOld's 7: every retry and a week of packed asks are past by then):
  its files are deleted and the Output window says why. NQ is never pruned.
- **`tickFileMorning = off`** (config.txt; default on): no weekday morning catch-up of the final pull, for a PC whose bots trade
  the overnight session (the server). The evening window and the weekend stay; `dayState` says so; the packed asks keep their
  windows (they never ask NinjaTrader anything).
- **`/diag` `tickFile`:** `roots`, `morning`, `quotes`, the other roots' lane (`queueOther`, `droppedQueueOther`,
  `droppedDiskOther`, `otherMB`, `otherMaxMB`, `otherKeepDays`, `pruned`), and `byRoot` (per root: trades written this run, files, bytes, chunks, sent, days,
  packed). The Output window's lines say "the tick file" instead of "the NQ tick file".
- **PROTOCOL.md** "The NQ tick file to The Desk" (its name kept) says all of it.
- Tests: `nt8/check/TicksHarness.cs` (run inside `BarsHarness`, in `check/orders.sh`): the roots list and the capture gate,
  each contract its own files and chunk root, `/diag` per root, the tagger's quote, the raw line and the chunk with and
  without a bid and ask, an old raw line, the side counts, the day parts with history's bid and ask (and the check that never
  reads them), `tickFileQuotes` off (chunks and day parts byte for byte the six less b and a, 0.7.x's form) and on, the other
  roots' lane (their own queue count and budget, NQ never dropped or flagged for them, their refused or old files pruned and
  NQ's never; `TicksOtherLane`), each contract's final pull through the gate (one waiting never holding the other), the morning switch (pure, through the pull, and turned off while a pull waits at
  the gate). `BarsHarness` and `test/nt8-ticks.test.js` brought up to the new raw line, chunk and gate.

### The Flow panel (the reset build, item 13b; Anthony 2026-12-08)

Anthony, 2026-12-08: "map flows a little bit better": its own panel on the chart page, live, a 15 minute chart by default
(5 minutes, 1 hour and 4 hours one click away), full sessions. `live/flow.html` (the workspace's new **Flow** link, or
http://localhost:8765/flow.html), `live/flow.js`, `live/flow.css`, the pure part `live/flow-core.js`.

- **On the chart,** over the candles: each full session's (18:00 to 17:00 ET) value area (70% of its volume) and POC; the
  naked POCs (a finished session's POC no later session has traded at) dashed to the right edge with their price; where size
  traded this session (each half hour's heaviest price, as circles by volume); the 60 and 240 minute boxes.
- **Beside it,** five readouts: value migration (each session's value against the one before: higher, lower, overlap higher
  or lower, inside, outside), who is in control (buying less selling over the last 15 minutes, the last hour and the session,
  and the last change of hands), the naked POCs with their distance from the last price, where size traded (and the session's
  largest single trades), and the boxes (above, below or inside, and where in them).
- **Its data is ChartBridge's own, exact:** the session table (0.3.5) and its live trades, the last 5 sessions' tables
  (`weekProfile`, 0.3.7, never a NinjaTrader request), the delta table (0.6.25) and the 1 minute bars. A session ChartBridge
  holds no table for says "no table", a partial one says so, and a naked POC behind either is "could not tell", never guessed.
  Who is in control is this session's only: ChartBridge keeps buying and selling for the running session.
- **Read only:** the shared feed (`live/feed.js`) lets a panel send `weekProfile` (its own keys only, `weekProfileOf`) beside
  subscribe, ping and htf; the panel sends it on the instrument's one socket. A chart (`live/live.js`) still sends only
  subscribe, ping and htf.
- **The chart page's colors** (Anthony 2026-12-08: the same as the rest): the Flow chart reads the chart page's saved candle
  colors, background and indicator colors (the workspace's storage keys; its own pane for indicators and drawings), and a
  change made in another window reaches it at once.
- **The engine:** `plotBox()`, the plot's size as last drawn (read only), so the panel draws inside the candles' area.
- Tests: `test/flow.test.js` (the value area, the sessions, migration, naked POCs, control, size, the boxes, read only, the
  words), `npm run smoke:flow` (the page against the fake bridge: the PIN, the five readouts, the drawing, read only, one
  socket, the chart page's colors, the bars switch; screenshots `flow-15m`, `flow-1h`).

### The Profile tool: measuring a move (the reset build, item 13c; Anthony 2026-12-08)

Anthony, 2026-12-08 (Bot-Lab plan item 13c, the mockup: "yes looks good"): a Profile drawing tool for measuring a move.

- **In the drawing ring** (middle-click a chart: Profile in its top left corner, beside Trend line, Price line and Zone), or
  `chart.setTool('profile')` on any host. A drag across the move (or a click at each end) picks whole bars; only the time
  span matters, every price inside it counts.
- **What it draws** (CHART_STYLE.md, Drawing, "Profile"): the volume at each price as a histogram from the span's left edge
  (the POC row 45% of the span's width; the POC row bright gold `#E2C687`, the value area rows gold, the rest grey), behind
  the candles; over them the POC as a solid gold line across the span, the 70% value area's high and low dashed, tags
  "POC 25,251.75", "VAH ...", "VAL ..." at the span's right edge on a dark pill, and a tag box above the span (under it where
  there is no room above): MOVE PROFILE, the span's times in New York, the move in points (high to low), the POC and value
  area, the contracts, EXACT or ESTIMATED, and an x that clears it. Value area: from the POC, the larger neighbouring row a
  step (a tie up) until 70% of the volume.
- **Temporary:** one at a time on that chart; Escape, its x or drawing a new one clears it. It is never a drawing: not in
  `getDrawings()`, never on `'drawings'`, so never saved to The Desk, never on another chart (not part of
  `live/drawings.js`'s shared drawings), gone on reload. A change of instrument clears it.
- **Its volume:** ESTIMATED from the chart's 1 minute bars, each minute's volume spread evenly over its high to low in ticks,
  on any loaded span (else from the chart's own bars, where the 1 minute bars do not reach back that far: a 4 hour, daily or
  weekly chart's older bars). EXACT through a hook, `setMoveSource({ exact })` (the mount's `moveExact({ root, from, to,
  tick })`): when it answers `{ whole: true, rows: [[price, volume], ...] }` for the whole span (sync or a Promise), the
  profile uses it and says EXACT; any other answer keeps the estimate and says ESTIMATED. Nothing provides it yet: it is the
  seam for ChartBridge 0.8.0's per minute session table (README, "Move profile").
- **The engine:** `setTool('profile')`, `moveProfile()`, `clearMoveProfile()`, `on('moveProfile')`, `setMoveSource({ minutes,
  exact })`, `moveProfileBox()` (for tests); the pure parts `util.moveRows` and `util.moveProfile`. Still one dependency-free
  file. A mounted chart's own toolbar has no Profile button: with it the toolbar wraps at 1920 wide (`npm run
  smoke:noscroll`), so the tool is in the ring, where the workspace's drawing tools are.
- Tests: `test/move-profile.test.js` (the spread, the POC and its tie, the value area and its ties, the hook, the tool on a
  stand-in canvas), `npm run smoke:profile` (the workspace against the fake bridge: the ring, the drag, every contract of the
  span counted, the gold POC, never a drawing or on the other chart or saved, Escape, the x, a new one, EXACT, a reload;
  screenshots `profile-estimated`, `profile-exact`, `profile-workspace`).

## ChartBridge 0.7.2 and chart 1.67.2 (2026-12-04): a page entry's fill says it is Anthony's; the hover says why a fill has no tag

ChartBridge 0.7.2 is copied by the PC updater and needs F5 in NinjaTrader once flat. The page part (the hover) needs no F5.
`live/COMPAT.json` `minChartBridge` stays 0.6.2. With The Desk's change of the same day (its own pull request).

In plain words: on 2026-12-04 Anthony closed a hand trade on a prop account (sell 1, sell 1, buy 2 on MNQ) and the chart's
fill hover still said "No tag on The Desk for this fill". The Desk had the trade (the prop calendar listed it), but its setup
tags count only his own trades on the accounts ticked for Stats, and with his personal account named a trade on any other
account is his only when its fills say so (The Desk's ruling E of 2026-11-18). ChartBridge never said so: its fills to The
Desk named the bot, the copier and the agents, and nothing for his own orders. Anthony 2026-12-04: "My hand trades, any
account", placed from "The chart page's ticket", counted in Stats too.

- **ChartBridge 0.7.2:** a fill whose order is an entry the chart page's ticket placed goes to The Desk with `"by":"page"`
  (`PageBy`, read from the order's own name, `PageEntryRx`: `CB#<tag>`, ` atm` when resting, ` s<stop> t<target>` or a
  strategy's ` sg s<stop>`, then ` sl` or ` mit`), only when ChartBridge names no agent, bot or copier for it. A group entry's
  member orders are his too (the same name). The ticket's plain market exit is named like an entry (`CB#<tag> s0 t0`), so
  it says `page` too, for example when Anthony sells part of an agent's position: The Desk reads a `page` exit of a trade
  an agent, the bot or the copier opened as his hand closing it, and the trade stays theirs (the review of 2026-12-04).
  Legs, stops, targets, ChartBridge's own exits (exit, cut half, merge) and every automated order never say `page`.
  NinjaTrader keeps the order names, so after F5 the session's fills sent again say `page` and The Desk adds it to the fills
  it already has (`_add_by`). The order path's own source (`ChartBridgeV3.SourceOf`) is unchanged; nothing else changes.
- **Chart 1.67.2:** a fill with no tag says The Desk's reason on the hover: still open ("Tag: comes when this trade closes"),
  the chart bot's, the copier's, an agent's, mixed, or not marked his (`GET /api/chart-tags` `not_tagged`). An older Desk
  sends no reasons and the hover says what 1.66.0 said.
- Tests: `test/fill-tags.test.js` (the name rule on every ChartBridge order name, the reasons, an older Desk).

## ChartBridge 0.7.1 and chart 1.67.1 (2026-12-04): the engine's bars for NQ, MNQ, ES and MES only; the rebuild's check in any order within a second

ChartBridge only: the page is unchanged (its version moves with the release, as 1.64.1 did). ChartBridge 0.7.1 is copied
by the PC updater and needs F5 in NinjaTrader once flat; until then 0.7.0 keeps doing both things below. `live/COMPAT.json`
`minChartBridge` stays 0.6.2.

### The engine's own bars for the agent channel's four roots only

In plain words: on a trading PC on 2026-12-04 at 08:36:49 New York the chart page showed a banner: "ZB: the engine's own bars
from NinjaTrader's history did not match the live trades (... history 105.84375 x 1 at 08:31:24, live 105.9375 x 5); asked
again in 120 s with the live trades after it (ask 3 of 15); until then the Range 40 trail, the ATR trail and the first target
at the nearest level stay refused, and a running trail keeps its stop". No agent trades ZB (an agent may trade NQ, MNQ, ES and
MES only), so the banner was noise, and each ask pulled ZB's whole session from NinjaTrader through the shared bars gate.

- **Cause:** ChartBridge 0.7.0 built the engine's own bars (the Range 40 bars, the 1 and 5 minute bars with their ATR and the
  session's levels, all on a 0.25 tick) for every root it serves, ZB, YM, GC and RTY included, and after a start part way into
  the session asked NinjaTrader for each root's history every 2 minutes, up to 15 times, with a warning each time and the
  session's alarm at the 15th.
- **Fix:** one set of the engine's roots, NQ, MNQ, ES and MES (`EngRoots`), and (belt and braces) the served contract's tick
  0.25 when it is at hand. Any other root builds no engine bars and asks nothing: no rebuild, no warning, no alarm, and
  `rangeBars` and `sessionBars` false (the pieces refused by name, as for a tick that is not 0.25). The bar trail of the Order
  Strategies is not these bars and is unchanged. Nothing changes for NQ, MNQ, ES and MES.

### The rebuild's check pairs the trades in any order within a second

In plain words: on the same PC, around the 08:30 jobs report, the rebuild's check failed on the roots that matter: at 08:38:44
ES ("at 08:31:28: history 7393.5 x 1 at 08:31:28, live 7393.25 x 1", ask 4 of 15) and at 08:41:03 MNQ ("at 08:30:49: history
27301.5 x 1 at 08:30:49, live 27299.75 x 1", ask 5 of 15). The trades were the same; NinjaTrader's history and the live feed put
a fast second's trades in a different order. 0.7.0 asked for the same trades in the same order, each within 150 ms, so in a
fast market it failed every ask, and at the 15th the pieces would have been refused for NQ and MNQ for the whole session.

- **The check now** (`EngMatch`): over the first 120 s of the overlap (the history after the gap is never used: the bars are the
  history's to the gap and the live trades' after it), every live trade is paired, one to one, with a distinct history trade of
  the same price and the same volume, in any order across prices and volumes, within 0.3 s of the live trade's time plus the two
  feeds' skew. The skew (the history's time less the live feed's) is the mean of the middle half over trades whose price and
  volume occur once within the second, held within 0.3 s. Why 0.3 s: the history stamps a trade 4 ms early to 106 ms late against
  the live feed (measured), a spread of 110 ms around its middle; 0.3 s is about three times that for a news rush, and the
  reshuffles seen (both live cases above inside one second) are between different prices, which pair separately. A live trade
  within 1 s of the history's end is not asked to pair (it may be beyond the history asked for).
- **How the pairs are made** (the review of 55fc527, S2: the nearest-twin rule of that commit took a neighbour's twin at 200 and
  500 trades a second with jitter, and refused good histories): two trades of one price and volume cannot be told apart, so for
  each price and volume its live trades in time order take its history trades in time order, each the earliest free one in the
  window (from a given start, the most pairs any pairing can make). Its start, among its 16 history trades nearest its first live
  trade, is the one that leaves the fewest live trades unpaired and whose pairs' mean offset is nearest the skew: a start one
  trade early or late shifts every pair by a trade's spacing, which shows over all of them even when such trades come a few ms
  apart. The engine's tape to the gap is every history trade before its price and volume's start (and, for one the checked live
  trades never had, before the first live trade's twin), so a second reshuffled across the gap is neither counted twice nor lost:
  with the live feed 50 ms late and each trade +-50 ms, at 200 and 500 trades a second, the tape is exactly the history's trades
  before the gap.
- **Fast enough for a news rush** (the review of 1aba5f6, B1: at 500 trades a second over 5 minutes, 155 s on mono, tens of
  millions of strings): each trade's key is an integer made once (its price in ticks and its volume), only the first 120 s are
  checked, and each price and volume is paired in one pass from each of its few starts: the same case now takes under 0.1 s.
- **Still refused:** a live trade with no history twin (a history one trade a tick off, another contract month at any offset);
  history trades with no live twin over 1 percent of the history's trades checked (the wrong contract or a broken history; the
  evidence is trades out of order, not missing, and more would let spurious prints through; a few the live feed missed are
  allowed, as the history is the engine's tape and a dropped trade is the live feed's); a price off the 0.25 tick in either; and
  the history must still reach 60 s past the first live trade. The bars are then the history's to the gap and the live trades'
  after, as before. A live trade missed in the first overlap no longer costs a warning and an ask: it is a history trade with no
  live twin, held at the first ask when under 1 percent.
- **History not caught up is not a failed check** (the same morning, ask 8 of 15 on several roots: NQ at 08:46:43 "at 08:32:06:
  history 27303 x 2 at 08:31:31, live 27255.25 x 1", the history's trade 35 s before the live one and 48 points away: NinjaTrader's
  history had not reached the live trades during the rush; SI and YM the same). Only the time the history covers is checked: a
  live trade within 1 s of the history's end or past it is not asked to pair, and a hole in the history where the live feed
  traded (two history trades more than 2 s apart with a live trade more than 1 s from both) means not caught up. Such an answer,
  like a history not had or not yet 60 s long, keeps the live trades and is asked again, and does not count against the 15
  checks (a failed check does); answers that decide nothing are counted on their own, and after 12 (about two and a half hours
  with the asks backed off: a history that has not caught up by then is not a rush's lag) it is the session's alarm too. A hole
  more than 10 minutes older than the history's end will not fill (a busted or filtered print the live feed had; the review of
  1aba5f6, S2): that is a failed check, so the next ask has a fresh overlap instead of waiting hours on it. The safety rules are
  unchanged: the pieces stay refused until the bars hold, and a running trail keeps its stop.
- **Fewer and smaller asks** (the review of 1aba5f6, S1: up to 45 pulls of the whole session through the shared bars gate, for
  up to 4 roots): the asks back off, 2, 4 and 8 minutes apart, then every 15 minutes; and after an answer that waits an ask pulls
  only from a minute before the gap to now, the history before it kept. The history of a failed check is never kept (the review
  of 55fc527, S1: a first pull wrong before the gap could otherwise become the bars once a later partial pull passed): after a
  failed check the next ask pulls the whole session again.
- **Quiet notes, one banner** (Anthony trading live: a banner every 2 minutes per root was a nuisance): a failed check and an
  answer that waits are now a `NOTE:` line in NinjaTrader's Output window only, no banner on the pages; the one banner left is
  the alarm "... could not be rebuilt from NinjaTrader's history ... this session", once per root. The per-entry notice that a
  running trail's bars are lost stays a banner, once per entry, because it is about an open trade.
- **Smaller:** whether a root is one of the four (and its tick 0.25) is read at its first trade and at each session's open and
  kept, not read from ChartBridge's instrument list at every trade.
- **Bot-Lab:** its model of this code (`tests/chartbridge_model.py`, `match`) still has 0.7.0's in-order rule; it is not changed
  here. The pinned cases file (`nt8/check/engine-cases.txt`) is unchanged; its row for a live trade missed in the first overlap
  (held from trade 13335 after a warning) is now read as held at the first ask (12524, the row with nothing missed), with no warning.

- **Tests:** `nt8/check/AgentHarness.cs`: ZB (at the banner's 105.84375) and YM trading beside NQ make no history ask, no rebuild
  and no warning or alarm, keep no engine bars, never say `rangeBars` or `sessionBars` (in the 17:00 to 18:00 break NQ's welcome
  still does), and NQ asks, holds from the same trade and has the very same bars and levels as with NQ alone; MNQ on a 0.5 tick
  builds none. The check: the same trades in order (held), a burst of 20 trades in one second in the reverse order live (held), the
  ES and MNQ shapes above (held), one history trade the live feed missed (held), 15 of 200 missed (refused), a history one trade a
  tick off (refused), another contract month (refused), a price off the tick in the history or live (refused), a twin 1.2 s away
  (refused), under 60 s of history (waits), a history 35 s short of the live trades or with a 35 s hole where the live feed traded
  (waits), live trades past the history's end (held on the covered part), 3 of 200 history trades with no live twin (refused
  at 1 percent), a 35 s hole that the history still has 5 minutes on (waits) and 10 minutes on (a failed check), and 500 trades a
  second with 150,000 live trades (held at the gap in under 0.1 s, under a 10 s bound), the live feed 50 ms late with each trade
  +-50 ms at 200 and 500 trades a second (held, the tape exactly the trades before the gap), and at 500 a second the live feed
  0.9 s off, another tape and another month (refused; one trade a tick off in a stream that dense reads as one trade each feed
  missed, under the 1 percent, and is refused in the sparse tape); a first pull wrong before the gap that fails, then right
  ones (held at the next ask, the bars and levels the whole session's own); end to end, a 35 s hole at two asks in a
  row waits quietly (three notes, no banner, no failed check) and holds at the fourth ask, the asks 2, 4 and 8 minutes apart and
  every one after the first pulling from a minute before the gap; a history that differs at every ask over four hours gives 14
  quiet notes and the alarm at the 15th failed check, the one banner. Run against 0.7.0's code, the roots checks, the held
  cases, the waits and the quiet notes fail; run against the first 0.7.1 commit (1aba5f6), the speed, back-off, partial pull,
  1 percent and old-hole checks fail; run against 55fc527, the jitter and failed-check history checks fail.
  `test/nt8-record.test.js`: every add-on file but ChartBridge.cs and ChartBridgeStrategies.cs is the 0.7.0 file; the four roots
  in one set and the one call of each. Version pins moved to 0.7.1 and 1.67.1.

## Unreleased (2026-12-04): the copy gate counts only accounts connected in this NinjaTrader session (WORK's 100 old accounts)

`nt8/update-pc.ps1`, its tests and docs only (no page change, no ChartBridge change, no version bump, as the 2026-11-04
updater entry). ChartBridge 0.7.0 stays as it is and needs no F5 for this.

In plain words: on WORK the copy gate never said yes. Its `check` answered "copy gate waits (unknown): could not tell: 100
account(s) not connected now", and the update run "ChartBridge 0.7.0 waits to copy itself", the same with ChartBridge 0.6.27
and 0.6.28, so Anthony copied by hand. WORK's NinjaTrader lists about 100 old accounts whose connections are not connected.
ChartBridge 0.6.28 stopped counting the unticked ones, but `copyGate`'s `notKnown` still counts every one it knows as
trading (ticked in `accounts.txt`, which keeps a checkmark for good; a group seat; the personal pick), and the updater
waited on any `notKnown` above 0. HOME (11 accounts, all connected) never met it.

**What an account that is not connected can hold, read from the code.** Two kinds, and the updater now tells them apart:

- **Never Connected in this NinjaTrader session** (WORK's 100): ChartBridge's order path refuses an account that is not
  Connected, so nothing was placed on it in this session; ChartBridge watches an account only once NinjaTrader has shown
  it Connected in this session (PROTOCOL.md, Accounts, "Which accounts"), so it follows nothing on it in memory; and
  NinjaTrader reads positions and orders from the broker only over a connection, so it has read none of its in this
  session. A recompile drops only ChartBridge's own memory, and there is nothing of this account in it: the copy cannot
  disturb it. **It is not counted, ticked or not.** This goes past Anthony's ruling of 2026-12-03 ("Ignore unticked
  accounts": "only ticked ones it can't see do"): a ticked account never connected in this session no longer holds the
  copy either. Anthony, 2026-12-04, asked whether an account that has not connected at all since NinjaTrader started
  should stop blocking the copy even when ticked, chose "Yes, ignore never-connected (Recommended)".
- **Connected earlier in this NinjaTrader session and not Connected now** (lost, connecting, disconnected, or with no
  connection): it can still carry an open position (a connection lost mid-trade keeps the trade at the broker), what
  NinjaTrader shows for it is its last view, not now, and ChartBridge's own work on it (its stops, trails, time stops and
  plans) lives in memory a recompile drops. **It still holds the copy, whatever positions or orders it shows**, one with
  none too (the careful reading: a row count that says nothing open is not known to be true while it is not connected).

- **The gate** (`Get-CopyGateAnswer`, new `Get-SeenNotConnected`): after "NinjaTrader lists no account" and before "not
  flat", it reads `/diag`'s `accounts` list (one row for every account ChartBridge watches, that is every account seen
  Connected in this NinjaTrader session, kept through a recompile; each with `connection`, NinjaTrader's status word, and
  its `positions` and `orders` row counts). A row whose `connection` is not exactly `Connected` waits: "could not tell: N
  account(s) connected earlier in this NinjaTrader session not connected now (lost, connecting or disconnected; M of them
  with a position or an order NinjaTrader last showed, or a count not read), so their positions and orders now are not
  known". The list missing or not a list, a row that is not an object or does not say its connection: could not tell, it
  waits. `notKnown` is still read and must be a count (else it waits), but no longer holds the copy by itself; when it is
  above 0 the yes says so: "every account flat with no working order (112 listed; 100 not connected in this NinjaTrader
  session, not counted), no bot armed, the NinjaScript Editor closed". Unchanged: a position or a working order on any
  connected account (ticked or not) waits as `not_flat`, the personal bot or an agent armed waits, the editor open or not
  read waits, `/diag` not answering waits, and the gate is asked again just before the first replace. Counts only, never a
  name: the rows' names are not read.
- **Docs:** README (ChartBridge copies itself) and PROTOCOL.md (`/diag` `copyGate`: what the updater asks).
- **Tests:** `test/pc-updater.tests.ps1`: WORK's shape (112 listed, 100 not known, 12 connected and flat) says yes, and the
  update run copies ChartBridge with it (the "every answer yes" test now runs on that shape); a connected account with a
  position or a working order beside the 100 waits (`not_flat`); one connected earlier and lost with a position row,
  disconnected with order rows, connecting with no row, lost with a count not read, and with no connection object each
  waits (`unknown`); a connection word not exactly `Connected` waits; the `accounts` list missing, a word, one object, a row
  that is not an object, a row without its connection, and no `/diag` each wait; AddOns unchanged by every wait. The older
  cases that used `notKnown` 1 for "not connected" now use a row lost in this session. `test/pc-updater.test.js`:
  `notKnown` alone never waits, the list read and every way it cannot be read waits, every row not exactly `Connected`
  counts, never a name, and the order: listed, then the accounts seen this session, then not flat. The PowerShell tests
  were not run in the cloud (no pwsh there); the CI runs them.
- **Rollout:** the scheduled task runs its pinned copy, which changes only at `register` or `-InstallChartBridge`. On WORK,
  once this is on `main` and green: bring the clone up to date, then `update-pc.ps1 register` with the `-DailyAt` WORK
  uses (`status` names the commit the task's copy is from). The next ChartBridge after 0.7.0 then copies itself on WORK
  when every connected account is flat, no bot is armed and the editor is closed. HOME needs nothing (it may re-pin the
  same way at any time).

## Unreleased (2026-11-04): getting ready to go private: the PC updater accepts the box job and reads a chart-engine token; placeholders

`nt8/update-pc.ps1` and docs only (no page change, no version bump, as the 2026-10-23 updater entries). Anthony decided
(2026-11-04) to make chart-engine private, with its Windows CI on HOMESERVER's self-hosted runner (SERVER_RULES.md rule
6.1). Two steps, so the updaters on WORK and HOME never get stuck; this is step A, merged while the repo is public and
`.github/workflows/test.yml` unchanged. Step B (later): test.yml moves the Windows job to the box runner as
`unit-windows` after the HOMESERVER coordinator's runner card, then Anthony makes the repo private.

- **Either required set** (`Resolve-CiState`): `unit (ubuntu-latest)` and `unit (windows-latest)` green (today), or the
  box job `unit-windows` green (`$script:BoxCheck`, named as Bot-Lab's box job), with every other check and status
  finished green as before. A Linux job that runs on pull requests only (skipped or absent on `main` after step B) is
  not counted. A set that ran with a job not green (failed, skipped) is a failure unless the other set is green; with
  neither set there it waits, naming both, and after 24 hours the "was a required job renamed?" note names both sets.
- **This PC's chart-engine token, only for a private repo** (Anthony 2026-11-04, SERVER_RULES.md rule 8.5: a
  fine-grained, read-only token for chart-engine only, never the whole-account login). GitHub's API is asked without a
  token first, always, through the check runs as before, so a public repo never sees one. Only a 404 or 401 then
  reads the token (`Get-GitHubToken`) and asks again through GitHub's Actions API (`Read-ActionsResults`, below):
  only when `credential.useHttpPath` is true for `https://github.com/<owner>/<repo>.git` (`git config --bool
  --get-urlmatch`, git's own URL matching), one `git credential fill` with `protocol=https`, `host=github.com` and
  `path=<owner>/<repo>.git` (never the host alone), and only a fine-grained token (`github_pat_`); any other stored
  login is left unused. Never interactive (`GIT_TERMINAL_PROMPT=0`, `GCM_INTERACTIVE=never`,
  `credential.interactive=never`, no askpass), 15 seconds at most. The token is sent as `Authorization: Bearer`; it is
  never logged, printed, saved or put in an error text (`Hide-Token`). `git credential` runs only as `fill` and
  `git config` only as that one read: the updater never runs approve or reject itself.
- **Truthful states:** a 404 or 401 without a token reads "the repo is private (or not found at <owner>/<repo>) and this
  PC has no GitHub token for it: nothing installed", with the reason (useHttpPath not set, no token stored, or a stored
  login that is not a fine-grained token) (CI unknown, never failure, nothing installed). A token GitHub refuses (401,
  403 that is not the rate limit, 404) says so, and is never green: the private repo stays unknown. 403 and 429 rate
  limits keep their message. A fetch that fails for want of a token ("could not read Username ... terminal prompts
  disabled") or with a refused one now says so plainly.
- **Placeholders** (the first commit): The Desk's real-looking hostname and Tailscale address in the docs, test strings
  and one `ChartBridge.cs` example comment are now `desk.example.com` and `100.64.0.10`; CLAUDE.md cites SERVER_RULES.md
  by rule number (and now 4.1's overnight check, `register -DailyAt 03:45`, as a move with the code default unchanged,
  and 8.5). ChartBridge stays 0.6.14: the comment change needs no recompile.
- **Rollout:** the scheduled task runs its pinned copy, which changes only at `-InstallChartBridge` or `register`, so
  both PCs re-pin with `register` (with the `-DailyAt` that PC uses) before step B (`status` names the commit the task's
  copy is from); a copy pinned before this change would wait on the missing `unit (windows-latest)` and cannot read a
  private repo. After step B and going private, the clone is brought up to date before any `register`. The README has
  the token setup (fine-grained, chart-engine only, Actions, Commit statuses and Contents read, `useHttpPath` for the
  repo URL, Token typed in Git Credential Manager).
- **The private path reads the Actions API** (`Read-ActionsResults`): GitHub's docs list the check runs call ("List
  check runs for a Git reference") for GitHub App tokens only, not fine-grained personal access tokens, while "List
  workflow runs for a repository" and "List jobs for a workflow run" take one with Actions read. With the token: every
  workflow run for the commit (`/actions/runs?head_sha=`, all pages), the jobs of each run's latest attempt
  (`/actions/runs/{id}/jobs?filter=latest`), and the combined statuses as before, turned into the same records the
  check runs give, so `Resolve-CiState` is the one gate: a run or job not completed, or no runs yet, is pending; a job
  that ended other than success, skipped or neutral, or a run that ended failure, cancelled, timed_out,
  action_required or startup_failure, is a failure; the required jobs by name, with success; statuses as today. The
  public path stays on the check runs, exactly as it was. The token's permissions (README): Actions, Commit statuses
  and Contents read (Metadata comes with it).
- Tests: `test/pc-updater.tests.ps1`: either set (today's pair; the box job green with Linux skipped or absent; the
  box job failed, skipped or queued; neither there, and its 24 hour note), the token through a stand-in credential
  helper (never asked without `useHttpPath` for the URL, which git's own URL matching decides; one ask with the repo
  path, never interactively even from a window that allows prompts; an OAuth login refused; none stored),
  `credential approve`, `reject` and `store` and other `git config` forms refused, a public repo that never sees the
  token, the token sent as Bearer only after a 404 and found in no output, log, state, status, update.json or error
  text, the 404 and 401 messages, a refused token (401, 403, 404) and the rate limits, the plain fetch messages, and
  the Actions path (green, the box job, pending, no runs yet, failed, cancelled and the other failed run endings, a
  re-run whose latest attempt passed, a missing required job, statuses, the public path untouched) with the same
  verdicts as the check runs path for the same scenarios.
  `test/pc-updater.test.js`: the allowed git subcommands, the box job's name, useHttpPath read before the one ask, the
  token only after a 404 or 401 and then through the Actions API, one place that asks for it and one that sends it.

## ChartBridge 0.7.0 and chart 1.67.0 (2026-12-03): plan fields for the spec runner: a stop entry, managed exits, a time stop, the stop at a price, the engine's trails and nearest level, each fill by plan id

In plain words: Bot-Lab's spec runner trades only what ChartBridge can place exactly as the backtest does (Bot-Lab law 9.2,
"What trades live"). Its round 2 found that most of the library's builds need four things the agent channel did not have:
a stop entry, a split exit (part of the size off at a first target, the rest's stop moved to its fill), break-even, and a time
stop. ChartBridge now places and runs each of them itself, as plain code inside the trader's rules; the runner still only
sends plans (law 9A.5, "No AI in the order path"), never flattens and never moves a stop. And every fill reaches the agent
with its plan id and its commission, so the runner works out its own trade's result after commissions (Anthony 2026-12-03,
"Backtest's way"). Nothing about how orders are sized changes, and Kill all is untouched. ChartBridge 0.7.0 is copied by
the PC updater and needs F5 when flat; the page works with any ChartBridge from 0.6.2 (`live/COMPAT.json` `minChartBridge`
stays 0.6.2).

- **A stop entry** (`kind: "stop"`): a stop market at the plan's `price`, its stop and target ticks from each fill as a
  limit's, its `expireSec` as every entry's. A new trader rule, `stopEntry`, off by default and set on the page only (the
  Agent tab's Stop entry switch, shown with ChartBridge 0.7.0 or later), as `marketEntry` is: without it the plan is refused
  ("a stop entry is not allowed by agent <id>'s rules"), and the order path refuses it by itself too (`MayStop`). The market
  already at or through the stop is refused at check 11, v2's gate 5 ("a buy stop must be above the last price ..."): the
  runner skips that entry (the backtest would fill at once; a stop through the market is no order NinjaTrader takes).
- **Managed exits** on a plan, each optional and checked at check 4 against the channel's limits: `firstTicks` and
  `firstQty` (the split: the first `firstQty` contracts of each seat's entry, in fill order, get their target `firstTicks`
  from their fill, the rest `targetTicks`; once a first target fills, every other stop of the entry moves to its own fill
  price), `secondTicks` and `secondQty` (thirds: the next contracts' target), and `beTicks` (break-even alone: the stop to
  its fill once a trade is `beTicks` or more in the trade's favour). Refused in plain words: a field that is not a whole
  number of 1 or more, half of a pair, targets not going outward, a size with no contract left for the rest (ChartBridge
  never resizes), break-even with a split, a stop-limit plan, over `maxBracketTicks`, and Order Strategies off. ChartBridge
  places such a plan as its own agent Order Strategy entry (`CB#<tag> ag:<id> s<n> t<n> mx`): the per-pair legs, OCO, the
  stop moves (never loosened, never at or through the last trade, 500 ms apart, a rejected move tried once more), the flat
  rule and `managed.txt` across a restart are the Order Strategies' own. The strategy keys it uses for this, `t1Qty`,
  `t2Qty`, `firstBe`, `stopAt` and the R levels, are refused from the page.
- **The stop at a price** (Anthony 2026-12-03, "At the backtest's prices": "The stop stays exactly beyond the level and the
  target at the backtest's price, as the build scored them. A slipped fill carries a little more or less risk on that
  trade, but the levels the build is about stay where they are."): `stopPrice` puts the stop at that price (on its tick,
  the loose side) instead of `stopTicks` from each fill, and `targetR`, `firstR`, `secondR` and `beR` put the target, the
  split's targets and break-even that many R from each fill, R being the fill's distance to `stopPrice` (a level between two
  ticks to the tick beyond, away from the entry). The tick fields stay the planned distances every check reads, so the
  size rule is unchanged. A fill at or through `stopPrice` goes out at market at once (no stop through the market), as the
  backtest's stop goes out on its next trade. A plan with `stopPrice` is a managed entry (Order Strategies on).
- **A time stop** (`timeStopSec`, 60 to 82800): the plan's position on each seat is closed this many seconds after that
  seat's trade opened (its first fill), by the trader's own flatten on that seat (its own orders cancelled, then a market
  close), once per trade, its clock the opening execution's own time (a restart's replay never starts it late), a trade
  reopened on the same entry its own clock, and done only once its flatten started or the trade closed (a flatten that
  starts nothing is tried again). The day file keeps it (`#tstop`, `#tstopFill`, `#tstopDone`: comments to an older
  ChartBridge), so a restart keeps the clock and never fires it twice. The agent's `welcome` says `strategies` (Order
  Strategies on or off), so a runner knows before it sends a managed plan. The flat time, the kill switch and every other exit work as before; every
  agent flatten now stops the managed entries' moves on that contract before it cancels their legs.
- **Each fill to the agent** carries `planId` (the plan of the trade ChartBridge booked the fill to, a close made by hand on
  that trade included; null for a fill on no plan's trade) and `commission` (NinjaTrader's, null when not known). The
  pages' `exec` is unchanged.
- **The page** (chart 1.67.0): the Agent tab's rules gain the Stop entry switch, sent only to ChartBridge 0.7.0 or later.
- **Tests**: `nt8/check/AgentHarness.cs` (`PlanFields028`: every refusal, the stop entry and its legs, the split, thirds with
  a part fill, break-even, the time stop alone and on a split, the stop at a price with its targets, split and break-even in
  R from a slipped fill and a fill through it, each fill's plan id and commission, the agent channel restarting with a
  managed entry open); `test/nt8-agents.test.js` (the source guards); `test/nt8-record.test.js` (every add-on file but
  ChartBridge.cs, ChartBridgeAgents.cs, ChartBridgeStrategies.cs and ChartBridgeOrders.cs is the 0.6.28 file, and the order
  path differs from 0.6.28 in exactly four listed lines); `test/agent.test.js` (the Stop entry switch); the
  fake bridge (`test/fake-v3.mjs`) checks the new fields with ChartBridge's words (it does not run the managed legs).
- **The live pieces 4, the exact way** (Anthony 2026-12-03, "Exact, but keep 500 ms": "Same, but the Range 40 trail keeps
  ChartBridge's 500 ms minimum between stop moves (a small live timing difference from the backtest, accepted)."): the Range
  40 trail (`rangeTicks`, `rangeBehind`), the ATR trail (`atrBarMinutes`, `atrMult`) and the split's first target at the
  nearest level (`firstLevels`, `firstMinR`, `firstCapR`), each run as Bot-Lab's engine runs it. ChartBridge builds the engine's
  own Range 40 bars (drawn edges, phantom bars counted), the session's 1 and 5 minute bars with NinjaTrader's ATR(14) and the
  session's own levels (VWAP, developing POC, overnight, initial balance) from the trades it sees, and refuses a plan by name
  while it does not hold them (the minute bars and levels need the session's open seen and every trade since; `welcome`'s
  `instruments` say `rangeBars` and `sessionBars`). A split's rest may trail with no target. The stop moves keep the Order
  Strategies' rules, the 500 ms between moves included. Proved against made-up cases from Bot-Lab's model of this code
  (`nt8/check/engine-cases.txt`, pinned by sha256; `AgentHarness.cs` `PiecesFour`: every bar, ATR, level and pick, and each
  trail's stop moves through the order path), the model proved there against the engine trade for trade.
- **The rebuild from NinjaTrader's history** (Anthony 2026-12-03: "why would we refuse it for the rest of the day just bc of a
  restart or a disconnection?"): after a start part way into a session or a feed drop, ChartBridge asks NinjaTrader for the
  session's trades from its open (the tick history the NQ tick file is checked against), and trusts it only when the live
  trades since the gap are its very trades (price and volume in order, each time within 150 ms, over at least 60 seconds);
  then it builds the engine's bars and levels from the history to the gap and the live trades after, outside the strategies'
  lock (asked every 2 minutes, 15 times at most, then an alarm). Until then a running trail keeps its stop (a note per entry) and the pieces
  stay refused by name; a failed check is a warning and the next ask checks a fresh overlap (the live trades after it against a
  new pull of the history), the alarm and a refusal for the session only when the 15 asks are used up; once it passes, every running trail takes the
  moves it missed. A new `welcome` goes to every agent whenever a root's `rangeBars` or `sessionBars` changes, and a ChartBridge
  started before 18:00 holds the session's bars from its first trade.
- **The review's follow-up, fixed**: the catch-up arms a trail only from the trades it replays (a bar finished before the arm
  never moves the stop; a split's runner only from a trade after its first target's execution by R3's rule; after a restart
  armed only when the best saved in `managed.txt` had reached the arm, never this run's trades before the legs were read back)
  (B1); no second ask of the history while an answer is being dealt with; the rebuild no longer holds the strategies' lock while it builds (B2); the check is on
  the trades themselves, so the history's times may run 4 ms early to 106 ms late (R1); the first trade opens the session's
  bars only with no feed drop since the run began and within 5 seconds of 18:00 (R2); a split's runner reads a bar finished
  within 0.2 s before its first target's execution only when its finishing trade is at or through that target (R3); a new
  `welcome` right after a rebuild holds. The order harness's storm case (`check/GapHarness.cs` Storm) raced itself under load:
  RTY's first minute answer is kept off NinjaTrader's thread after `ready`, and when it landed during the reload, within the
  harness's 1 ms `OverdueReaskMs` of RTY's new load, that load took it as fresh and asked NinjaTrader nothing (a crash, a
  `.First` with no match). The harness now waits for the keep and starts the reload well after it, and gives NQ and ES a 60 s
  limit so only RTY's 1.5 s limit can pass. Not a race in ChartBridge: a kept answer that fresh is meant to be used.
- **The order path's review of round 4, fixed**: a trail move let go keeps its level and is tried again (S1); a split's runner
  reads the Range bars from its first target's own execution time (S2); the start before 18:00 and the new welcome (S3); a
  fill's time from its execution (else the last trade's), and the ATR trail's best from the trades at or after it (N1, c); the
  pieces refused on a root whose tick is not 0.25 (N2); one note per entry when its trail's bars are lost (N3).
- **Not built here, and why**: a stop-limit with managed exits, a trail for an agent other than the engine's three above, an ATR
  trail on a split's runner, a Range trail of another size, and a split by share: the spec runner has no build that needs them.

## chart 1.66.1 (2026-12-03): a set chip on a selected drawing, and one Sets checklist a chart (page only, no F5)

In plain words (Anthony 2026-12-03: "lets keep it simple - default chart drawings stay as is. each drawing on a chart lives on
its own chart. If I make a drawing to a chart and want to add it to a layer group, we have a simple and easy way to do that,
not a million menu's or options. Then we have the option to turn that layer on whatever chart we want, we can make as many
layers as we want / need"): the rule is 1.66.0's; the two everyday actions no longer need My levels.

- **The set chip** (`live/drawings.js` `mountChip`): select a drawing on the chart (the same click as before) and one small
  chip appears beside it, naming its set: "This chart only" or the set's name. Click it: a short list of "This chart only",
  every set of the market, and one "New set" box (type a name, Enter). A pick moves the drawing there at once (sent to The
  Desk) and shows it on this chart; other charts show it once that set is on there. "This chart only" from the chip ties the
  drawing to THIS chart's timeframe (or Range size); "This chart only" typed in My levels' Layer box now does the same for
  the chart that panel is open on (in 1.66.0 it kept the timeframe the drawing was drawn on). Escape or a click away closes
  the list. Nothing else is in it.
- **Sets** (`mountSets`): one checklist of every set for THIS chart, ticked where it is on; a tick switches it on that chart
  only, as 1.66.0's layer switches. In each workspace pane's "..." menu, and in the middle of the drawing ring (where My
  levels was; My levels stays in the "..." menu and the Indicators menu for the full list, styles and retiring). The ring's
  Clear note now points to Sets.
- **Any number of sets:** a chart's view keeps up to 1000 (was 60), above anything The Desk can hold: The Desk keeps at most
  500 drawings a market that are not retired, and a set name is plain text of 1 to 24 characters.
- Smoke data with realistic labels ("HTF pivot zone", "4h supply", "my entry line").
- `live/COMPAT.json` `minChartBridge` stays 0.6.2. ChartBridge unchanged.
- Tests: `test/drawings.test.js` (the chip: shown on a selection, its list, a new set, a set, back to This chart only, Escape
  and a click away; the Sets checklist: every set ticked where on, a tick on this chart only, nothing sent; any number of
  sets), `test/workspace.test.js` (Sets in the menu and the ring), `test/lifecycle.test.js` and `test/agent.test.js` (the
  version); `npm run smoke:drawings` (screenshots `drawings-chip.png`, `drawings-chip-list.png`, `drawings-sets.png`).

## chart 1.66.0 (2026-12-03): drawings per chart: a move follows on every chart, each chart its own layers, My levels in reach (page only, no F5)

In plain words (Anthony 2026-12-03, a screenshot of his MNQ 1 min, NQ 1 hour and NQ 5 min panes: "hovering a fill shows
nothing extra also, in addition, moving a drawing on one chart, does not move it on the others, how does this square? what
about the layer system we had, where we can turn on or off the drawing set per chart individually"; earlier that day "where
are the new features in the chart we shipped?"): a drawing moved, restyled, relabelled or retired on one chart now moves on
every chart of the page at once and on the other PC within about 5 seconds; each chart has its own on and off for every
layer, saved with the workspace layout; a new layer shows only on the chart it was drawn on ("Only where drawn", his
answer: "A new layer shows only on the chart it was drawn on; you switch it on for the other charts (like turning your HTF
zones on for your execution charts)"); and My levels opens from every chart.

- **Why a move did not follow (the causes):** the drag was sent to The Desk on release, but each chart pane had its own
  copy of the market's drawings and its own 30 s read of The Desk, and nothing told the other panes of the page. A pane's
  read was also skipped while it had a drawing selected or a tool armed (a moved drawing stays selected), so the other
  panes changed up to 30 s later, or not at all while a drawing was selected there.
- **One copy a page** (`live/drawings.js` `createHub`, `pageHub`): every chart of a market on the page shares it, so a
  change made on one chart is drawn on the others the moment it is made (no read in between). The Desk is read once a
  market every 5 s (was once a chart every 30 s; three panes of NQ now ask once), only while the page is in view and with
  no edit of this page on its way; another workspace window of this PC reads at once after an edit (a BroadcastChannel). A
  read that began before an edit here is never taken, so a slow answer never puts a drawing back where it was.
- **The engine** (`src/chart-engine.js`): `setDrawings(list, { keep: true })` keeps the selection while its drawing is
  still there, a drawing being dragged on that chart (its own until let go) and one half drawn; `drawingBusy()`. Without
  `keep` it is as before. A drawing's label is always drawn left-aligned from its start (it could take the alignment
  of the text drawn before it and run off the left edge, so "ON high" showed as "h"). Nothing else in the look or the
  motion changed.
- **A plain drawing stays on its own chart** (Anthony 2026-12-03, "Only on that chart (Recommended)": "A plain drawing stays
  on the chart you drew it on (that market and timeframe, e.g. NQ 1 hour, on every PC). To share it, put it in a named set
  (like 'HTF zones') and switch that set on for other charts. Today's existing drawings stay on the timeframe they were
  drawn on."): the default layer is shown as "This chart only" (still "My levels" on The Desk) and its drawings show only
  on charts of their market and recorded timeframe ("Drawn on"), on every PC. Typing a named set in a drawing's Layer box
  shares it; typing "This chart only" ties it to its drawn timeframe again. New drawings go to "This chart only" unless the
  chart picks a set ("New drawings go to"; the one choice every chart shared before 1.66.0 is no longer read). A plain
  drawing with no recorded timeframe (the page always records one; only another writer to The Desk could leave it out)
  shows on every chart of its market, flagged "none: every chart" in My levels. Switching a chart's timeframe switches its
  plain drawings with it. A Range chart records its size with it (`range40`): a Range 20 and a Range 40 chart are two
  charts; a plain drawing recorded as bare `range` (before 1.66.0) shows on every Range chart of its market, flagged
  "range: every Range chart".
- **Layers per chart:** which layers a chart shows is the chart's own view, kept with the workspace layout (the panel's
  `drawLayers`; another page's chart: in this browser), and so is the layer its new drawings go to. The layers and their
  drawings stay The Desk's, shared by every chart and PC. A layer seen for the first time after a chart has its view
  starts off on it; the chart it was drawn on (or a drawing moved to it on) shows it. A drawing's own On in My levels
  stays The Desk's, on every chart (it does not conflict: a drawing shows where its layer is on and it is not off itself).
  The Desk's old layer switch (`PUT /api/chart-layers`) is no longer sent.
- **At the upgrade nothing goes away:** each chart's first read of a market takes every existing layer as The Desk shows it
  today (a named set that was on stays on, on every chart; plain drawings now show on the timeframe they were drawn on, as
  Anthony accepted). From then on each chart keeps its own. A chart pane added to the workspace from 1.66.0 on starts with
  no named set on (its own timeframe's plain drawings only); he switches sets on per chart (Anthony 2026-12-03).
- **My levels in reach:** every chart mounts without its toolbar, where the Levels button was, so My levels could not be
  opened on any page. Now: in every chart's Indicators menu (every host: the workspace, the Bot tab, the Agent tab, Legion),
  in each workspace pane's "..." menu, and in the middle of the drawing ring (its four tools keep their places). The panel
  names the chart ("My levels: NQ 1h") and its switches are "Layers on this chart". The Markup Studio's blind charts pass
  `levels: false` (its list shows dates).
- **Clear on the ring:** with The Desk's drawings it switches every layer off on THAT chart only, remembered with the
  layout; no drawing is retired, nothing is sent, no other chart changes; the note says where to turn them on again (the
  middle of the ring, or the chart's "..." menu).
- **The fill hover** (`live/fill-tags.js` `missText`, `state`): a fill The Desk gives no tag for now says why instead of
  nothing: "Tag: not read from The Desk yet", "Tag: The Desk did not answer.", "Tag: The Desk did not give the tags (it
  said 404 ...: an older Desk, without the setup tag?)" or "No tag on The Desk for this fill (The Desk has no trade with
  this fill's execution id)". The tags are read as soon as the chart's bars are in (they waited up to a minute when the
  bars came after the 1.5 s first try). The click fix uses the same lookup; it still opens only for a fill that has a tag.
- **The one-click fix picks the level too** (the same small menu): with a Desk that lists the trade's levels in the zone
  (`levels_in_zone: [{key, label}]` in `GET /api/chart-tags`, nearest first, his drawings by their label), each level is a
  group with Breakout, Retest and Fade, sent as `POST /api/chart-tags/fix {exec_id, play, level}`; No level is sent as
  before (`{exec_id, play: "none"}`). With an older Desk (no `levels_in_zone`) the menu and what it sends are as in 1.63.0.
- `live/COMPAT.json` `minChartBridge` stays 0.6.2. ChartBridge unchanged.
- Tests: `test/drawings.test.js` (plain drawings on their own timeframe, a named set shared, one copy a page, the poll once a market, a stale read not taken, layers per chart at the
  upgrade and after, Clear on one chart only, the ways in, a chart's own copy before The Desk answers),
  `test/h1.test.js` (`setDrawings` with keep), `test/fill-tags.test.js` (the hover's reasons, the level pick against a
  made-up Desk), `test/workspace.test.js`
  (the layout keeps a chart's layers; the "..." menu and the ring), `test/lifecycle.test.js` and `test/agent.test.js` (the
  version and the COMPAT history); `npm run smoke:drawings` (the workspace with two panes, screenshots in `test/out/`).

## ChartBridge 0.6.28 and chart 1.65.0 (2026-12-03): the copy gate on the first real PC; the Hidden accounts folded, and Undo for a Blown or Promoted mark

One release of two parts. ChartBridge 0.6.28 (the copy gate on the first real PC, below) needs F5 once in NinjaTrader;
on WORK it goes in by hand, as its last part says. The page part (the Hidden accounts folded, and Undo for a Blown or
Promoted mark) is page only, no F5: the PC updater installs it by itself beside the ChartBridge each PC runs today.
`live/COMPAT.json` `minChartBridge` stays 0.6.2.

### ChartBridge 0.6.28: the copy gate on the first real PC (F5 once)

In plain words: WORK was the first PC to run the copy gate (its report of 2026-12-03, counts only). NinjaTrader there lists
112 accounts, and 100 of them are old or inactive accounts that are not connected. ChartBridge 0.6.27 counted every listed
account that is not connected as "not known", so the gate answered "waits (unknown): could not tell: 100 account(s) not
connected now (or no longer listed), so their positions and orders are not known", and nothing would ever copy itself on
WORK. And because that answer came first, the NinjaScript Editor was never read, so the editor check could not be tried.

Anthony's ruling of 2026-12-03 applies, word for word. Asked how old accounts should be handled, he chose "Ignore unticked
accounts": "An account unticked on ChartBridge's Accounts tab (off, not trading) never holds the copy; only ticked ones it
can't see do. Less upkeep; a little less strict." The last round applied it only to accounts NinjaTrader does not list;
this one applies it the same way to accounts NinjaTrader lists but has not Connected now. This part changes no page code;
the page works with any ChartBridge from 0.6.2 (`live/COMPAT.json` `minChartBridge` stays 0.6.2). ChartBridge 0.6.28 needs
F5 once; the updater can copy it by itself only once the gate says yes, so on WORK it goes in by hand (below).

- **ChartBridge 0.6.28** (`nt8/ChartBridge.cs` `CopyGateJson`, `nt8/ChartBridgeAccounts.cs` `KnownNotConnected`, which
  replaces 0.6.27's `KnownNotListed`): `copyGate`'s `notKnown` counts an account that is not listed and Connected now, listed
  or not, only when ChartBridge knows it as trading: ticked to trade in `accounts.txt` (with `accountChecks` off: named in
  `tradeAccounts` in `config.txt`, gate 2 then), a group seat, the personal pick, or seen Connected this run. An unticked one,
  or one in no file at all and in no seat or pick and not seen Connected this run, never counts; archived never does; an
  unreadable `accounts.txt`, `groups.txt` or `personal-account.txt` still adds one each. A listed and Connected account is
  counted for its positions and working orders as before, ticked or not: a position on any connected account still holds
  the copy. When the updater asks (`/diag?copyGate=1`), the NinjaScript Editor is read first and said in every answer,
  whatever the accounts answer, an error too (`{"error": ..., "editor": ...}`); a plain `/diag` still never reads it ("not
  asked"). Counts only, never a name; read only, no order path change.
- **The updater** (`nt8/update-pc.ps1`, chart 1.65.0): `Get-CopyGate` reads the editor both ways (ChartBridge's own window
  list and the window titles from outside) at every ask, before the answer, and its answer carries the editor in one word
  (`Get-EditorWord`: open when either read says open, closed only when both say closed, else unknown). `status` ("copy
  gate:") and `check` ("copy gate now") name it beside the accounts' answer, with both reads, for example "waits (unknown):
  could not tell: 1 account(s) not connected now ...; the NinjaScript Editor: open (inside NinjaTrader (ChartBridge): open;
  from outside: ...)". The gate's order and its codes are unchanged: any part that says wait, waits.
- **Tests:** `nt8/check/CopyGateHarness.cs` (check:orders): WORK's shape, 100 listed unticked accounts not connected (half
  off in `accounts.txt`, half in no file) and 12 connected flat ones: nothing not known, so the gate says yes with the
  editor closed and no bot armed; a ticked listed account not connected waits, and so does a group seat, the personal pick,
  an account named in `tradeAccounts` with `accountChecks` off, and one seen Connected this run and then lost; a new run
  forgets that last one; a position or a working order on a connected account in no file still holds the copy; the editor
  read and said open, closed or unknown while the accounts say wait, and in an error answer. `test/pc-updater.tests.ps1`:
  112 listed with none not known says yes; `status` and `check` name the editor open, closed or unknown while the accounts
  say wait, in each mix of the two reads, with an error answer and with no `/diag`; the code stays the accounts'.
  `test/pc-updater.test.js`: the editor read both ways before any answer, the editor word, the gate line, and
  ChartBridge's `KnownNotConnected`. The PowerShell tests were not run in the cloud (no pwsh there); the CI runs them.
- **What WORK does, once** (no trade involved): while flat in every account, run `update-pc.ps1 -InstallChartBridge` by
  hand, then press F5 in NinjaTrader. Then the editor check, open and closed: open the NinjaScript Editor, open
  `http://localhost:<port>/diag?copyGate=1` in a browser (it must say `"editor":"open"`) and run `update-pc.ps1 status`
  ("copy gate:" must end "the NinjaScript Editor: open (...)"); close the editor and look again (`"editor":"closed"`, and
  "the NinjaScript Editor: closed (...)"). With the editor closed and every account flat, "copy gate:" should now say
  "yes" (or name a ticked account it cannot see: tick it off on the Accounts tab if it is old). A plain `/diag` (without
  `?copyGate=1`) always says "not asked"; that is expected.

### The page: the Hidden accounts folded, and Undo for a Blown or Promoted mark (page only, no F5)

In plain words (Anthony 2026-12-03, two screenshots of the Accounts panel: "they say hidden, but they are rigth here clearly on
the list. I dont want to see them unless I open a collapsible tab in this panel"; "there should be a way to undo a blown mark ...
now it starts in that hidden tab and I have to pull it out and re-tick its box"): the hidden accounts are one line, Hidden (N),
until you open it; and an account marked Blown or Promoted has Undo beside its mark, which takes the mark away, brings it out of
Hidden and ticks it to trade again if it was ticked before the mark.

- **Hidden folded** (`live/accounts.js`, `live/accounts.css`): the Hidden list is one line, `Hidden (N)` with Open, closed by
  default. Open shows the list as before (each account with Show). Open or closed is remembered on this PC with the panel's
  other choices (`live-acc-open-v1`, now `{ sim, all, hidden }`); a PC that never opened it sees it closed. The Sim section is
  a different part of the panel and is unchanged.
- **Undo Blown, Undo Promoted:** beside the BLOWN or PROMOTED mark, in the account's settings (⋯), in its Hidden row and in
  Not in NinjaTrader now. A Hidden row carries only the mark and its Undo (Blown and Promoted are marked from the account's
  settings or Not in NinjaTrader now). It asks first, in the page (never a browser dialog), and says what it will do. Then, in order:
  The Desk's mark is taken away (`PUT /api/accounts/{account}/outcome` with `{"outcome": null}`, the same call as The Desk's
  own Undo, so the Prop card comes back there); ChartBridge is asked to Show the account (`accountUnarchive`, once); and, only
  if the account was ticked to trade before the mark, to tick it (`accountTrade` on, once, when it is listed and connected).
  A refusal is shown on the Accounts tab and in the Log and never sent again. An Undo acts only in its own run, after its own
  confirm: once it is done (shown, and ticked if it was ticked before) or the account is marked again, it is finished and
  never sends anything again, so a later untick, Hide or new mark by hand is never undone by the page. The Accounts tab
  keeps one line per Undo (what was done, what waits, what was left) until it is closed.
- **The record of the tick:** when this page marks an account Blown or Promoted it first notes, in this browser, how the
  account stood: ticked or not, its group, its copier follower (`live-acc-outcome-prior-v1`). Undo reads it and then forgets
  it; a mark taken away on The Desk forgets it too, so a later mark never reuses it. Only the record of the mark The Desk
  shows now is read, in the question and by Undo. Each window reads the records again before it uses or writes them, so
  two windows never lose each other's. **A mark made before this release, on another PC or on The Desk has no record: Undo Shows the account and leaves it
  unticked (the careful side), and says so.** The account in Anthony's report is such a mark: after Undo, tick it once by hand.
- **What Undo never does:** it places, changes or cancels no order, arms nothing, and sends no group and no copier message.
  Marking takes an account out of its group (and its bench place and own rules with it) and out of the copier; Undo does
  not put it back by itself, because a join asks the highest close (a money number) and a follower turned on would arm the
  copier. Instead the Undo line says the group it was in and offers **Put back in <group>**, which opens the Group list's own
  join step (the rules and the highest close, asked as always); a copier follower is named, to add on the Copier tab. The
  lane rule (ChartBridge 0.6.22) may put a typed eval or funded account back in its lane by itself once The Desk shows no
  mark, unless it was taken out by hand (`lane-hand.txt`, 0.6.23); the line then says where it is. The self-copy gate's
  ticked set is the trade ticks, so the tick restores it.
- **A Show after the mark stays shown in that window:** once a window has seen a marked account hidden, the lifecycle never
  hides it again in that page load (only Hide: while it is marked, a group or a copier follower given it by hand is still
  left) (before, a window opened after the hide would hide it again at once when it was Shown by
  hand). With the mark still on The Desk, a reload hides it again, as before: Undo is the way to bring it back for good.
- **Tests:** `test/accounts-undo.test.js` (new: the record, its reading, the question's words, each next step, the feed end to
  end with Show and the tick each sent once and never a group, copier or order message, no record, a refused Show, the window
  that saw it hidden, the panel's source); `test/accounts-page.test.js` (the Show button's place); `test/accounts-smoke.mjs`
  (Hidden closed, then opened and remembered; Undo Blown from Hidden in Chromium: the question, the PUT with no outcome, Show
  and the tick on the fake ChartBridge, Put back in Lucid offered and opened, nothing else sent). Screenshots:
  `accounts-1c-hidden-closed.png`, `accounts-1d-hidden-open.png`, `accounts-18-undo-ask-1366.png`, `accounts-19-undone-1366.png`.

## ChartBridge 0.6.27 and chart 1.64.0 (2026-12-02): ChartBridge copies itself; F5 is Anthony's one hand step

In plain words (Anthony 2026-11-29: "I am okay with the F5 being the only part that is not automated. but the rest of this
was/ should be . Usually chartbridge downloads itself and I just f5"; plan step 5): until now the PC updater installed the
chart page by itself but only staged a new ChartBridge, and copying it into NinjaTrader was a hand command
(`update-pc.ps1 -InstallChartBridge`). Now the scheduled check copies it by itself when it can tell that is safe, and
otherwise waits for its next check, saying why. It never compiles: the page then says "ChartBridge x.y.z copied: press F5
in NinjaTrader when flat" until the compiled version is the new one. ChartBridge 0.6.27 is one hand install, the last one
done by hand (an older ChartBridge cannot answer the gate); the page works with any ChartBridge from 0.6.2
(`live/COMPAT.json` `minChartBridge` stays 0.6.2).

- **The copy gate** (`nt8/update-pc.ps1`, `Get-CopyGate`). Every answer must be read and say yes; anything it cannot read
  is "could not tell", and could not tell always waits, never copies:
  - every account flat with no working order, and no bot armed: ChartBridge's own `/diag` `copyGate` (below). NinjaTrader
    listing no account, or an account not connected now, is could not tell. Not connected now (review 2) counts every
    account ChartBridge knows that NinjaTrader does not list, not only those seen this run: a connection that never came up
    after a start or an F5 lists none of its accounts, so an account ticked to trade in `accounts.txt`, the group seats in
    `groups.txt` and the personal pick count too, and so does one of those files that could not be read. Anthony
    2026-12-03 chose "Ignore unticked accounts": "An account unticked on ChartBridge's Accounts tab (off, not trading) never
    holds the copy; only ticked ones it can't see do. Less upkeep; a little less strict." So an account only off in
    `accounts.txt`, or known only from `accounts-detail.txt`, never counts, and an archived one never does. Armed: the personal bot in any mode but Shadow, or an agent (a lane's trader, the runner) in any mode but Shadow
    or about to get a saved Auto back;
  - the NinjaScript Editor closed (an open editor compiles as soon as a file in AddOns changes), read twice, and both must
    say closed (review 2): from inside NinjaTrader, ChartBridge's own window list (`copyGate` `editor`, below, asked for
    with `/diag?copyGate=1`; anything but exactly "closed", "not asked" or the field missing included, is could not tell); and from outside, the titles of the top-level windows of
    NinjaTrader's process (`EnumWindows` and `GetWindowText`, which reads another process's title without asking its
    thread), where any window titled NinjaScript Editor, hidden ones too, is open, and not Windows, NinjaTrader not
    running, its windows not readable, or none titled is could not tell. Either read saying open waits as `editor_open`.
- **The copy itself** (`Invoke-SelfCopy`, only in `update`, the task's run; never in `check`, `status`, `repair` or a hand
  command): only when this check staged a green commit of main whose ChartBridge is newer than the one compiled here
  (read from `/diag` now), nothing copied earlier still waits for F5, AddOns is not mixed, updates are not paused, and no
  `rollback-chartbridge` holds that version back. It goes through the same all-or-nothing copy as `-InstallChartBridge`
  (`Install-AddOnFiles`: the files it replaces kept in `previous-addons\` and recorded for `rollback-chartbridge`, every file
  checked against its sha256, a failure puts every file back, a mix that could not be put back says DO NOT press F5). The
  gate is asked again inside the copy, after every temporary file is checked and before the first replace: a no there
  replaces nothing, removes the temporary files and that copy's own kept set, and waits. Unlike `-InstallChartBridge` it
  changes nothing else: not the task's own copy of the updater, not the task, not the page files.
- **Saying why** (`update.log`, `status.json`'s reason and `chartBridge.waitWhy`, counts only, never a name; `www\update.json`
  gets the code alone, `chartBridge.wait`: `not_flat`, `bot_armed`, `editor_open`, `held`, `f5_pending` or `unknown`).
  `status` prints what the gate says now ("copy gate:") and why the last check waited; `check` prints the gate too. One
  Windows notification when it is ready, one when it copied itself.
- **After a rollback** (`rollback-chartbridge -Flat`): the version gone back from, and anything older, never copies itself
  again (`selfCopyHold`, the highest such); a newer one on main does, and `-InstallChartBridge` by hand ends the hold. A
  hold that is recorded but cannot be read as a version (review 2) holds every version, newer ones too, until that hand
  install; `status` says so.
- **ChartBridge 0.6.27** (`nt8/ChartBridge.cs` `CopyGateJson` and `EditorState`, with `ChartBridgeAccounts.KnownNotListed`
  and `ExposureForCopy`, `ChartBridgeGroups.SeatAccounts`, `ChartBridgeBot.ArmedForCopy`, `ChartBridgeAgents.ArmedCount`):
  `/diag` gains `copyGate`, counts only, never a name: `listed`, `notKnown`, `positions` (a position in any contract: long,
  short or a quantity), `working` (an order in any state that is not done), `botArmed`, `agentsArmed`, and `editor`
  ("open", "closed" or "unknown": its own window list, WPF's `Application.Windows` and NinjaTrader's `Globals.AllWindows`
  when it has one, read on its UI thread for at most a second, and only when asked, `/diag?copyGate=1`, the updater's
  ask; a plain `/diag`, the page's once a minute, never touches the UI thread and says "not asked"; a window is the editor by its type, a NinjaScript class
  named Editor, or by its title, NinjaScript Editor; reached by reflection, so the file needs no new reference); a failure
  reads `{"error": ...}`. Read only: no order path change, nothing placed, changed or cancelled by asking, no window
  opened, closed or sent anything (`nt8/PROTOCOL.md`, Diagnostics).
- **The page** (`live/update-notice.js`): "ChartBridge x.y.z waits to copy itself: not flat" (or: a bot is armed; close the
  NinjaScript Editor; held after a rollback (install it by hand); could not tell (run update-pc.ps1 status)), from the code
  only; "ChartBridge x.y.z copied: press F5 in NinjaTrader when flat" once copied, by itself or by hand (it goes as soon as
  the connected ChartBridge says x.y.z, as since 1.16.0). An updater older than this one writes no code, and the page
  keeps its words "ready to install (flat, then F5)".
- **Tests:** `nt8/check/CopyGateHarness.cs` (check:orders: every count, every order state, a lost connection, an account no
  longer listed, the bot in copilot and auto, an agent in auto or about to get Auto back, no name in the answer; review 2:
  an account ticked in `accounts.txt`, a group seat or the personal pick and not listed after a start counts; one unticked,
  archived or only in `accounts-detail.txt` does not; a listed one not yet Connected counted once; each saved file
  unreadable; the editor by type,
  by title, a window or the list not read, "unknown" where there is no WPF, and a plain `/diag` reading no window);
  `test/pc-updater.tests.ps1` (could not tell in each form waits, each no waits with its code, the second ask replaces
  nothing, every yes copies once and records the kept set, a held file puts every file back and the next check copies it,
  the rollback hold, a hold that cannot be read holds every version, an older or the same ChartBridge never copies, the
  editor's window titles, `copyGate` `editor` missing, unknown, not asked, not exactly closed or open, either read open,
  every gate read asked with `?copyGate=1`; Windows: the window list compiles and reads); `test/pc-updater.test.js` (the copy only through the gate and only from the update run, the second
  ask before the first replace, the gate only reads, the served file carries the code only); `test/update-notice.test.js`.
- **Before the first unattended copy, one check on each PC** (by hand, no trade involved; the editor test has only ever met
  made-up windows): after the hand install of 0.6.27 and F5, with NinjaTrader open and flat, open the NinjaScript Editor and
  open `http://localhost:<port>/diag?copyGate=1` in a browser: `copyGate` must say `"editor":"open"`; run `update-pc.ps1 status`:
  "copy gate:" must say "the NinjaScript Editor is open (... ChartBridge sees its window in NinjaTrader)". Close the editor
  and look again: `/diag?copyGate=1` must say `"editor":"closed"`, and "copy gate:" must no longer name the editor. If `/diag` says
  `"unknown"` or `"closed"` while the editor is open, ChartBridge copies nothing by itself on that PC until this is fixed
  (it waits, or the outside title read alone stands between the editor and a copy): tell Claude what it said.

## chart 1.63.1 (2026-12-02): the Bot tab back in line in the top bar (page only, no F5)

In plain words (Anthony 2026-12-02, a screenshot of the top bar): the Bot tab sat lower than Chart and Legion and hung out
under their pill. It now sits in the same row, at the same height, inside the pill.

- **The cause** (`live/agent.css`): the Bot button's group kept a two-row grid from 1.51.0, an 11 px row for Praetorian's
  caption over its two sides. The caption and the Agent side left the chart page with plan step 3.2, but the empty row
  stayed, so the Bot button sat 11 px low and the group made the pill 37 px tall.
- **The fix:** the group is one row (`.pr-tabs` a flex row, 26 px), the Bot button at the row's height. The thin line
  before it and the button's own states (pressed, the alert) are unchanged. Measured in Chromium against the fake bridge
  at 1920 and 1366 px: the Bot button's top now matches Chart's, and the pill is 32 px.
- **Not in this release:** the new Bot tab (Eval, Funded and Personal rows) from the closing-the-loop plan replaces this
  button in the next batch.

## chart 1.63.0 (2026-12-02): the setup tag on a fill, from The Desk (page only, no F5)

In plain words (Anthony 2026-12-02, "Yes. That was the plan"): hovering a fill on the chart says the setup and the tag
The Desk gave its trade (the level within the zone at the entry and how it was played: Breakout, Retest, Fade, At, or No
level, with the other levels in the zone), and a plain click on the fill opens a small menu to change it in one click:
each level that was in the zone with its three plays, and No level. The change is The Desk's own Review one-click play.

- `live/fill-tags.js` (new, on the install list and loaded with `drawings.js` by every page with a chart): the words and
  the choices (pure, `test/fill-tags.test.js`), the store and the menu. It reads `GET /api/chart-tags?root=&from=&to=`
  for the chart's newest 30 days when the instrument is chosen and every minute, and sends `POST /api/chart-tags/fix`
  `{exec_id, play}`. ChartBridge gives the page and The Desk the same execution id for a fill, so a fill finds its trade.
  No account, no price and no trade id travels.
- `live/live.js`: each fill keeps its execution id; the hover and the click on any chart page with fills (hosted or
  not); a group's fill keeps its own tip and gets no tag. Escape or a click elsewhere closes the menu; a drawing tool, a
  drag or a key held (the order clicks) never opens it.
- With an older Desk the hover says nothing more than before and the click does nothing.
- `live/COMPAT.json` `minChartBridge` stays 0.6.2. ChartBridge unchanged.
- Tests: `test/fill-tags.test.js`, `test/lifecycle.test.js` and `test/agent.test.js` (the version and the COMPAT history).

## chart 1.62.0 (2026-12-02): drawings across charts, kept by The Desk (page only, no F5)

In plain words (Anthony 2026-11-29: "mark up my larger time frame pivot zones, with labels on them and if I turn them
on, I want to see them on my execution charts"): a price line, trend line or zone drawn on any chart of a market shows
on every chart of that market, on every PC, because The Desk keeps them (NQ and MNQ are one market, ES and MES one).

- The store (`live/drawings.js`, new, on the install list and loaded by every page with a chart): reads
  `GET /api/chart-drawings?market=` when the instrument is chosen and every 30 s while nothing is being drawn or
  selected; each edit sends only what changed (`PUT /api/chart-drawings`, `POST /api/chart-drawings/retire`). A drawing
  taken off is retired on The Desk, never deleted, so a trade tagged at it keeps its tag. The first time The Desk has
  none for a market, this browser's own drawings go up. With a Desk that does not answer (or an older one), the page
  says so and shows this browser's copy, as before.
- The engine (`src/chart-engine.js`): a drawing's label, width (1 to 4 px), line type (solid, dashed, dotted) and colour,
  and a zone's fill, border and extend (runs on to the right edge); `updateDrawing(id, change)`,
  `selectedDrawing()` and the `drawingSelect` event. A drawing without them draws exactly as before.
- My levels (the Levels button in the drawing bar): every drawing of the market with its label, layer, on and off,
  and the style of the selected one; layers (`PUT /api/chart-layers`) turn a set of drawings on or off on every chart.
  Clear turns every layer of the market off (My levels turns them on again) instead of deleting.
- The Desk's side is its migration 047 and `thedesk/chart_drawings.py`; its setup tag reads the drawings as "my level"
  (no hindsight: only a drawing on the chart at the entry, with the shape it had then).
- `live/COMPAT.json` `minChartBridge` stays 0.6.2. ChartBridge unchanged.
- Tests: `test/drawings.test.js` (the market, the shapes to and from The Desk, the diff, the layers, the store against
  a made-up Desk), `test/lifecycle.test.js` and `test/agent.test.js` (the version and the COMPAT history).

## chart 1.61.2 (2026-12-02): a fill on the daily and weekly charts sits on its own session's candle (page only, no F5)

In plain words: a 1D or 1W bar starts at 00:00 of its trading day (ChartBridge's `HtfStart`), while the session opens at
18:00 the evening before. The page put a fill on the last bar starting at or before it, so a fill taken in the evening
landed on the prior day's candle (Anthony 2026-11-30: "its showing on air over the prior candle"). On 1D and 1W only, a
fill is now placed six hours later (`SESSION_LEAD_S`, `live/live.js` `applyMarkers`), for its bar only; its time and
price are unchanged, and 4h and every intraday chart are as before. `live/COMPAT.json` `minChartBridge` stays 0.6.2.

- Tests: `test/lifecycle.test.js` (the version, the COMPAT history, and the shift on 1D and 1W only).

## ChartBridge 0.6.26 and chart 1.61.1 (2026-11-27): after a cold start, the higher-timeframe bars and the tick charts come back by themselves; the Quote board after a holiday

In plain words: HOME started cold at 09:39 ET on 2026-11-27, NinjaTrader at 09:42 with no session data. The Range 40 chart got
no tick history and the 1D and 4h charts said NinjaTrader had not answered an earlier request; nothing asked again, even
after NinjaTrader's late answer at 09:49:08, until a page reload (HOME's report FROM_HOME_2026-11-27_chartbridge_htf_no_retry,
ChartBridge 0.6.25). Now ChartBridge asks again by itself. And on the day after Thanksgiving the Quote board's change was
blank for NQ and ES because CME made no index settlement on 11-26; it now measures from 11-25's and says so on the row.
ChartBridge 0.6.26 is one hand install (compile in NinjaTrader); the page works with any ChartBridge from 0.6.2
(`live/COMPAT.json` `minChartBridge` stays 0.6.2).

- **The 4h, 1D and 1W bars are asked again by ChartBridge** (`HtfReask`, `ArmRetry`): a page answered with no bars and a
  reason (a stuck gate, "not asked: the chart's own requests kept NinjaTrader busy", a timeout, a refusal) is asked again
  once for it: at once when NinjaTrader's late answer frees the gate (the failure was "NinjaTrader has not answered an
  earlier request (...) yet; asked again once it has", which 0.6.25 promised and never did), otherwise 60 s after the
  failure (checked every second with the forming-bar push). The request goes through the gate as every htf request does
  (last, never beside a chart load), only for pages still connected, with each page's latest id so the page takes the
  answer. No storm: each page request that failed arms one re-ask; a re-ask that fails is not asked again by ChartBridge
  until a page asks again. A failure on a stuck gate no longer starts the 60 s wait (NinjaTrader was never asked for that
  series). `/diag` `htf` per series gains `reaskArmed` ("when the gate frees", "60 s after the failure" or null), `reasks` and
  `reaskedAtUtcMs`. The page's own retry 60 s after a failure is unchanged.
- **A tick chart left with no tick history is told to load again in trading hours too** (`WindowLateRetry`): when
  NinjaTrader's late tick answer frees the gate, a Range or seconds load that got no history while it waited is told once
  (`historyLate`) from 09:25 to 16:00 New York on a weekday as well. **This reverses item 12's quiet time of 2026-11-01**
  (0.6.10 to 0.6.25 never told a page then, "no new tick request in trading hours from this"): the one new ask is the one a
  hand reload makes, it goes through the gate one tick request at a time, and at most once a page and instrument in 5
  minutes, only for the load still the page's. The history note says "(inside 09:25 to 16:00 ET, 0.6.26)".
- **The prior settlement falls back to the latest one kept** (`PriorSettlement`): when the prior session's day has no
  settlement (Thanksgiving 2026-11-26: the shared CME calendar's `halt` row, "CME derives no settlement prices that day",
  its trades booked to the next trade date, so the 11-27 session measures from 11-25), the latest settlement ChartBridge
  keeps for a day before the session running now is the value, and it is said: hello's `settlementDate` is that day and
  `settlementMissing` the prior session's day; the `settlement` message's `date` and `missing` the same; `/diag`
  `settlements.<root>.prior` keeps its own day with `p` null and adds `fallback` (`date`, `p`). A market that settled that
  day (GC and SI on 11-26) keeps its own; with none kept the value is null as before, never an estimate. The calendar copy
  in `shared/` is unchanged.
- **The Quote board says so on the row** (chart 1.61.1, `live/workspace.js`): "vs 11-25 settle" under the row (and "from the
  2026-11-25 settlement (none for 2026-11-26)" in its tooltip) when the change is from an earlier settlement than the prior
  session's (`settleNote`). With an older ChartBridge nothing changes.
- **The Quote board's prices fit** (`live/workspace.css`): NQ's and ES's last and high were cut ("26,305...") on a board just
  over 400 px. The wide rows now give the prices the room (9, 9, 7, 9, 9 against five equal columns: the change can be as wide as a price, -3,672.75), and a 2-column board
  under 240 px (`gr-slim`) gives the name and the gaps less: measured with IBM Plex Mono at 1240, 1300, 1366, 1650 and 1700
  px screens, no NQ or ES figure is cut on a board of 200 px or more (below 200 px, 1100 px screens, they still are).
- Tests: `nt8/check/DataHarness.cs` `HtfReaskAfterColdStart` (HOME's sequence: the window not answered, 1D and 4h failed on
  the stuck gate, asked again while stuck, then the late answer: both asked again at once and answered with the page's ids;
  fails on 0.6.25), `HtfReaskNoStorm` (taken back after its time in the queue, asked again once 60 s later, a failed re-ask
  not asked again, a page gone asks nothing) and `SettlementFallback` (Thanksgiving: 11-25's for MNQ with `missing`, a root
  settled on 11-26 keeps its own, none kept is null, told once at the 18:00 roll, a later 11-26 value replaces it);
  `nt8/check/WindowHarness.cs` (the late answer at 11:00, 09:28 and 09:49:08 ET tells the page once);
  `test/h1.test.js` (`settleNote`); `test/h1-smoke.mjs` (the row's note against the fake bridge's new `missing`).

## chart 1.61.0 (2026-11-27): the chart page installs as an app window, Aureus Imperium with the gold A (page only, no F5)

In plain words: the workspace (ChartBridge's page, `live/index.html`) can be installed once on each PC as its own app
window with its own icon, the gold A on black, named Aureus Imperium (plan step 7). ChartBridge is unchanged;
`live/COMPAT.json` `minChartBridge` stays 0.6.2.

- **The manifest** (`live/manifest.json`): name Aureus Imperium, short name Aureus, its own window (`standalone`),
  black (#050506) behind it, and `id`, `start_url` and `scope` all `./`, so it names no host or port. It is a `.json`
  file on purpose: ChartBridge already serves `.json` as JSON and `.png` as PNG, so no add-on change is needed.
- **The icons** (`live/icons/`): 192 and 512 (the tile with its gold trim), a maskable 512 (full bleed, the A inside the
  safe circle) and a 32 px favicon for the tab, all made by `tools/app_icons.py` from the page's own Cinzel Bold.
  `index.html` links the manifest and the favicon; the window title stays the page's own.
- **Updates reach the installed app by themselves:** ChartBridge sends every page file with `Cache-Control: no-cache`,
  and the browser checks the manifest again on its own, so a later icon or name change shows in the installed app
  (Chromium browsers may ask once to accept it). There is no service worker: nothing keeps an old copy of the page.
- **On the install list** (`nt8/install-files.json`): the manifest and the four icons, so the PC updater puts them in
  `www` with the page.
- **Once per PC (Anthony):** open the workspace in Brave and install it (the install button at the right of the address
  bar, or the install item in the browser's menu). It opens in its own window from then on.

## chart 1.60.0 (2026-11-19): finished prop accounts hidden on Legion; Arm claims the firm's PC (page only, no F5)

In plain words: Legion stops showing the old dead prop accounts, and pressing Arm (Auto) for a trader on a firm's prop
accounts makes this PC that firm's PC first, so Anthony never sets a firm's PC by hand. ChartBridge is unchanged (0.6.25 is
installed by hand); `live/COMPAT.json` `minChartBridge` stays 0.6.2. The Desk's half is TheDesk's branch of the same name
(`finished_accounts` on `GET /api/legion/cohorts`).

- **Finished accounts hidden** (Anthony 2026-11-19: "i really dont want to see the old dead prop accounts either"): The
  Desk's cohorts answer marks each account it lists that is finished (`finished_accounts`: its card blown or promoted on
  Fleet, or the account archived as gone). The Cohorts tab leaves them out of the cohorts' chips and "In no cohort", Castra
  leaves them out of Needs you ("N prop accounts in no cohort") and Today's rows (its total still counts them, and says
  "The total includes N hidden finished accounts" when it does), and Fleet's lists on
  Legion (the prop accounts table, Unassigned, Legion Live's rows) leave them out; each place says "N finished prop accounts
  hidden" (the names in the Cohorts line's tooltip). **Display only:** every check still counts them (a cohort in Auto, a
  drag's refusals, Armed, Kill all), The Desk still lists them in `prop_accounts` for ChartBridge's go-live guards, and one
  that ChartBridge says holds a position is never hidden (it shows, marked). With no list from The Desk (an older Desk)
  nothing is hidden.
- **Arm claims the firm's PC** (Anthony's design, 2026-11-19): Armed (the lanes) and the trader desk's Auto on Legion first
  ask the page's claimer (`LegionCastraCore.createClaimer`). **The Desk decides** (the R12 review, B1): before every Auto
  the page reads The Desk's cohorts (`GET /api/legion/cohorts`), because ChartBridge's own reading (`groups.firmGuard`,
  0.6.25) can be a minute old and still say "here" for a firm another PC has just claimed. Every firm whose PC on The Desk
  is not this PC's name is claimed, whatever ChartBridge says: `PUT /api/legion/firm-pc` `{version, firm, pc}` with this
  PC's name as ChartBridge gives it (`firmGuard.pc`; a stale version is read again once), "Claiming Firm A for this PC
  (PC-TWO)...", and the Auto goes once this PC's ChartBridge shows the firm `"here": true`. The Auto goes at once only when
  The Desk already says this PC and ChartBridge shows `"here": true` with its state on. **A takeover** (the firm was another
  PC's on The Desk) also waits until 75 s after the write, for that PC's next read, with the time it goes: "Taking Firm A
  over from PC-ONE: its bots there stop taking new entries within about a minute ...; Auto goes at 09:41:07". A claim waits
  120 s at most; past that, or when The Desk is not reached or refuses, or ChartBridge does not know this PC's name, nothing
  is armed and the trader stays in Shadow, said in plain words (a write The Desk did not answer in time: "this PC may not
  have claimed Firm A"). Shadow (the desk), a press on Armed, Kill all, a trader's kill switch and Stop all automation cancel
  a claim that waits. A claim cancelled after its write leaves the firm on this PC on The Desk. A trader whose prop accounts
  are of two firms claims nothing. Only a trader's Auto claims: Armed off, Shadow, Copilot, Praetorian (your personal
  account), the Bot desk, the ticket and the copier never do.
- **The other PC:** the Cohorts tab says where each firm's bots trade from, from this PC ("its bots trade from PC-ONE (this
  PC)", or "its bots now trade from PC-ONE: new entries here (PC-TWO) by its traders are refused. Nothing here is closed
  or cancelled."), and during the minute before ChartBridge's next read it says so. Castra's Needs you names a trader in Auto
  here on a firm that now trades from another PC.
- **Gated on ChartBridge 0.6.25:** the claim needs `firmGuard`, which only 0.6.25 sends; with no firmGuard heard it claims
  nothing and sends nothing. Below 0.6.25 Auto on a prop account is refused before the claim anyway (`GOLIVE_MIN`).
- Tests: `test/legion-claim.test.js` (finished marks, firm lines, Needs you, the claimer with a stand-in Desk and clock,
  the wiring), `test/fleet.test.js` (Armed with a claim, cancelled, failed, a dropped connection; the hidden rows), and the
  smoke `npm run smoke:legion-claim` (the trader desk's claim end to end; the hidden line on Cohorts and Castra).

## chart 1.59.0 (2026-11-19): Centurion's veto and undo on Castra (page only, no F5)

In plain words: Castra's card VII, Centurion's week, gains a Veto on each change of the week's Saturday report and an Undo
on each applied change, as the contract "Centurion's veto" (v1, 2026-11-19, section 6) sets out. It does nothing until The
Desk answers with its veto version 1, and Centurion applies nothing until Bot-Lab's one-line switch after this page and
The Desk's routes are live (the contract's section 7). ChartBridge is unchanged; `live/COMPAT.json` `minChartBridge` stays
0.6.2.

- **Acts only on The Desk's veto version 1** (`veto.built === true && veto.version === 1` in `GET /api/legion/centurion`).
  Any other answer (today's Desk, `built: false`, another version) is read only, as before, and says "The Desk's veto is not
  one this page knows: read only."
- **The week:** the report's summary and findings, labelled "In-sample: nothing here is proven, and no change here trades.",
  then a table: Setting, From, To, Why, Then. Then is "Refused by the allow-list: never applied" for a refused change,
  "Vetoed", the applied log's outcome in words, or, while The Desk says the window is `open`, a Veto button. Under it The
  Desk's own words for the window and when it closes, in New York time (`Intl.DateTimeFormat`, `America/New_York`). The page
  never decides the window: it shows The Desk's state, and The Desk refuses whatever is late.
- **Applied changes:** the applied log's newest lines (setting, from, to, when, in New York time), Undo on each whose undo
  is "none", "Undo asked: done at the start of the next night's run", "Undone", "Undo refused: <why>", and "and N older".
  A log that does not read shows nothing from it and offers no Undo.
- **The question** (Anthony 2026-11-19: keep the Yes for both; a veto is never taken back): a click opens it in the card,
  as Legion's Stop all question: a real click on Yes only, no answer in the first 600 ms, gone after 8 s, Escape and Cancel
  close it. Yes sends one POST of exactly `{ run_id, name }` to `POST /api/legion/centurion/veto` or `/undo`; the button
  reads "Sending..." and nothing else is sent until the answer.
- **Answers:** The Desk's words, then a read again at once; a refusal is "Refused: " and The Desk's own words; a timeout or
  no answer is "The Desk did not answer: the veto may or may not be recorded. Reading again.", never failed or done.
- **The Desk unreachable:** the last answer stays with the stale note, no Veto or Undo is drawn, and one line says no veto
  or undo can be sent now and that if Sunday night's run cannot read the veto list it applies nothing that week.
- **Never the seal or the undo list:** Castra uses three of The Desk's routes for Centurion (the read, the veto, the undo);
  the seal and the undo list are Bot-Lab's night run's, on the box. A test pins it.
- `deskClient` gains `post(path, body)` beside `put`. Tests: `test/legion-castra.test.js` (the core, made-up weeks only) and
  `npm run smoke:castra` (open, the question, closed, sealed, unreachable, the empty states and a phone; screenshots
  `castra-veto-*.png`). Every sample week says sample on screen.

## ChartBridge 0.6.25 and chart 1.58.0 (2026-11-19): Legion as its own app with Castra and the Ludus, the go-live guards, the delta table, the floor fix, the shared calendar and clock

In plain words: the page goes first, by itself; ChartBridge 0.6.25 is one hand install, later, while flat. Legion becomes
its own page (Castra, Cohorts with the cohort model, the Colosseum, the Ludus, Go live) with Stop all automation in its
header; ChartBridge 0.6.25 adds the go-live guards (one direction per firm, one PC per firm, the GO size is the file's),
Stop all and Flatten and turn off, the delta table (the Cum Delta no longer resets on a timeframe, ticker or layout switch)
and the floor fix (every prop account's highest close kept); the page and ChartBridge read the shared CME calendar's Good
Friday 2026 (an abbreviated session to 09:15 ET). Praetorian holds Auto on a Sim account until ChartBridge can tell eval
and funded accounts from true Sim ones. `live/COMPAT.json` `minChartBridge` stays 0.6.2, so the PC updater installs this
page beside the ChartBridge each PC runs today.

### Installing: the page first, ChartBridge by hand

- **The page (tonight, by itself).** Once `main` is green the PC updater installs chart 1.58.0 at its overnight check
  (03:45 New York where `register -DailyAt 03:45` was run). `minChartBridge` is 0.6.2, so it installs beside 0.6.23 (what
  `main` carried until now) or 0.6.24 (release 1, if a PC has it). ChartBridge is never installed by the updater.
  `update-pc.ps1 rollback` puts the previous page back.
- **Before it: The Desk's hotkey change** (release 1's note, unchanged): The Desk must know `cutHalf`, or every hotkey save
  from the page is refused (nothing else is held by it).
- **What the page does with an older ChartBridge** (every gate reads ChartBridge's version as exactly a.b.c; anything else
  counts as no version, so each gate fails closed):
  - **Go live and Auto on a prop account** need 0.6.25 (`GOLIVE_MIN` in `agent-core.js`, `fleet.js` and `legion.js`): below
    it Legion's Armed is not offered, its desks refuse Auto, and the Go live tab says "Go live needs ChartBridge 0.6.25 or
    later (its firm and GO-size guards); this one is <version>". Copilot, Shadow and every stop still go.
  - **Praetorian's Auto on a Sim account** waits below 0.6.25, every Sim account, with the words that updating to 0.6.25
    lets a true Sim account test (an older ChartBridge cannot say which Sim-listed accounts the ledger types eval or funded).
  - **Stop all automation** (Legion's header) and **Kill all** (Cohorts) send Kill all (prop accounts), `agentKillAllProp`,
    on 0.6.17 to 0.6.24; the question says so: by ChartBridge's own prop rule only, so an eval or funded account
    NinjaTrader lists as Sim is NOT stopped. `agentStopAll` goes only to 0.6.25.
  - **Flatten and turn off**: below 0.6.25 the desk sends Shadow first and turns the trader off once he is flattened by hand
    (NinjaTrader, or Flatten on the chart page's ticket). `agentFlattenOff` goes only to 0.6.25.
  - **Cut half** needs 0.6.24 (`cutHalf` in hello's features): on 0.6.23 the button greys and says so; nothing is sent.
  - **The personal bot** on a ChartBridge before 0.6.24 (no `railsMissing`): Copilot and Auto are refused, Shadow stays, and
    the Bot tab says "This ChartBridge (before 0.6.24) has the old fixed rails ...: install 0.6.24 to arm the bot". A change
    of the rails there is refused by ChartBridge itself (its strict key list: `unknown key "size" in botRails`) and the old
    fixed rails stay; nothing is misread.
  - **The delta table** is asked for only when hello's `features` lists `deltaTable` (0.6.25): with an older one the Cum
    Delta counts as before (from the load, so it still starts again on a switch).
  - **The floor fix's page half** reads `highEod` only when ChartBridge sends it (0.6.25): with an older one the join's
    highest close is prefilled as before (the larger of the account size and the balance), and the join row warns when the
    floor must start at the account size, with the firm's dashboard as the way to type the real highest close. The kept
    highs themselves are ChartBridge 0.6.25's: until then a leave, a deleted group or Hide still forgets them.
  - **Castra, the cohort model and the Ludus** read The Desk only (the cohort model's drag and drop writes only The Desk's
    `PUT /api/legion/cohorts/members`); none sends ChartBridge anything, so the version does not matter to them. They need
    The Desk's Legion routes (TheDesk #112, and #120 for Castra's "could not tell" line); a route The Desk does not have
    yet reads as a failed read, in plain words.
  - Legion's page itself (`live/legion.html` and its files) is served by any ChartBridge from its www folder.
- **ChartBridge 0.6.25 (by hand, when Anthony says go and he is flat in every account):** `update-pc.ps1
  -InstallChartBridge`, then F5 in the NinjaScript Editor while flat; the card is `docs/CUTOVER_chartbridge_0_6_25_golive.md`
  (first: The Desk's plan step 3.1 with `GET /api/legion/cohorts`, every prop account's type, each firm's PC). From 0.6.23
  it also brings release 1's ChartBridge (0.6.24): the personal bot does not trade until every rail is set on the Bot tab.
  The way back is `update-pc.ps1 rollback-chartbridge -Flat`, to the ChartBridge that install replaced (0.6.23 or 0.6.24),
  then F5; the page keeps its guards for it as above.

### Release 2: the shared CME calendar and New York clock copies, Good Friday 2026 follows CME (2026-11-18)

Release 2's numbers are this release's (chart 1.58.0, ChartBridge 0.6.25). Three parts, each merged whole into `claude/release2`:
the shared calendar copy (Bot-Lab plan step 1.5), the shared clock copy (step 1.6), and Good Friday 2026.

**The shared CME calendar and contract values, an exact copy (plan step 1.5).** `shared/` and tests only. `shared/`
holds market-data's four files byte for byte: `cme_calendar.json` (CME Globex equity index holidays and early closes for
2024 to 2027, a CME source and a check on every row; the 2024 and 2025 rows from Bot-Lab's build
`claude/build-1-5-calendar-2024-2025`, byte-identical across the repos), `contracts.json` (NQ, MNQ, ES, MES: point value
and tick size) and their JS and Python loaders. Never edit them here: market-data holds the originals.

- `test/shared-calendar.test.js` pins the four files by sha256 and proves the page's own calendar (`cmeSessionDay`,
  `nyseHolidays`, `nyseEarlyCloses`, `cmeShortSessions`, `cmeClosed`) agrees with the copy on every day of 2024 to 2027:
  the sessions, the 13:00 halts and 13:15 early closes, each abbreviated session's close (`cmeShortSessions` holds the
  copy's close time for every day it lists), and every session day's close from 18:00 the evening before. One day
  differs and is pinned by name (`KNOWN_PAGE_DIFFERENCES`), never hidden: 2025-01-09, the national day of mourning, when
  CME's equity session closed at 09:30 New York and the page keeps a full session to 17:00. Good Friday 2026 now agrees
  (below).
- `test/test_markup_shared_contracts.py`: the Markup Studio's instrument table matches the shared contract values.

**The shared New York clock and session date, an exact copy (plan step 1.6).** `shared/` and tests only. `shared/` adds
market-data's three clock files byte for byte: `ny_clock.js` (one rule: a session runs 18:00 New York the evening before
to 17:00, from 17:00 a moment is dated the next day, a weekend rolls to Monday; now in New York, the session date, the
session's start and end, in session, the weekend; the US daylight-saving rules in code, never the browser's own zone),
its Python twin `ny_clock.py`, and `ny_clock_cases.json`, the table both are proved by (the copy from the same Bot-Lab
build). Never edit them here: market-data holds the originals. It reads the shared calendar for holiday evenings.

- `test/ny-clock.test.js` pins the three files by sha256, computes every value of the table again through the
  runtime's own America/New_York zone, and holds the module to it. Nothing in the page, the live pages, Legion or
  ChartBridge reads it yet. It pins where the page stands: the league's `sessionToday` and `sessionOfBar` agree on every
  row; `tradeDay(t, 18:00)` and the bot's `tradeDay` (18:00, no weekend roll) differ only in the 17:00 to 18:00 break
  and at weekends; `cmeClosed` agrees with the calendar's in-session answer on every row it covers, Good Friday 2026
  included.
- `test/shared-calendar.test.js`: its file list names the three new files.
- After its review: every date in the table is chosen clear of both fences (market-data and Bot-Lab test that); a
  moment must be a whole number of UTC ms from 2007-01-01T00:00Z up to the start of the year 2100 (seconds or
  microseconds passed as ms are refused), and session dates the same range; the US rules answer from the end of
  daylight time in 2006, so the first session of 2007 opens as in Python.

**Good Friday 2026 is CME's abbreviated session to 09:15 ET, not a closed day.** Anthony ruled on 2026-11-18: "Good
Friday 2026: follow CME, an abbreviated equity session (The Desk's cme_closed and the chart's cmeClosed change to match,
each in a reviewed change)". CME's Globex equity index session on Good Friday 2026 ran from 18:00 the evening before to
09:15 New York, the shared CME calendar's row (`shared/cme_calendar.json`: kind "early", close 09:15).

- **The page** (`src/chart-engine.js`): `cmeShortSessions()` (new in `util`) lists the sessions the rule gets wrong, one
  row, Good Friday 2026 at 09:15. `cmeClosures(2026)` no longer holds it, `cmeSessionDay` is true for it, and `cmeClosed`
  is open from 18:00 the evening before to 09:15 and closed from 09:15. `overnightRange` on that day forms and locks as
  on Thanksgiving instead of `closed`. `rthDay`, `nyseHolidays` and the IB are unchanged (no stock market session that
  day). Good Friday in every other year is still a full closure.
- **ChartBridge** (`nt8/ChartBridge.cs`, `ChartBridgeCme`, the C# twin): the same row (`ShortClose`), so `Closed`,
  `SessionDay`, `SessionClose` (09:15) and `FinishedSessions` (the week profile now counts that session) match the page.
  CME did not settle equity index futures that day (its clearing memo: the April 2 settlement was used), so
  `SettledDay` passes over it: no settlement is dated to it, and the prior settlement is Thursday's in that session,
  after it and on Monday (before, on the day itself it was Wednesday's). `nt8/check/DataHarness.cs` follows.
- Docs: `CHART_STYLE.md` (the overnight range), `nt8/PROTOCOL.md` (closed, the prior settlement).

### Plan step 3.2: Legion as its own app

Page and ChartBridge (`ChartBridgeAgents.cs` only; `ChartBridge.cs` untouched, its version raised at the release).

- **Legion is its own page** (`live/legion.html`, `legion.js`, `legion-tabs.js`, `legion.css`), behind the same PIN, served by
  ChartBridge from its www folder: Castra, Cohorts (the cohorts' FleetView and Praetorian's Agent desk), Colosseum, Ludus and
  Go live, with Stop all automation in its header on every tab. Castra, Ludus and Go live are placeholders that say they are not
  built yet; no sample numbers.
- **Stop all automation** (`agentStopAll`, new): ChartBridge stops every bot and agent on a prop account by its own rule and
  the account ledger, flattens what each owns and latches a mixed trader's prop seats until 18:00 ET. An older ChartBridge (0.6.17
  or later) gets Kill all (prop accounts) instead, said beside the button.
- **Kill all on Cohorts** sends `agentStopAll` on a ChartBridge that knows it (the same command as the header's Stop all, so it
  also reaches the ledger's eval and funded accounts NinjaTrader lists as Sim, and a mixed trader's prop seats); older ones
  `agentKillAllProp` as before. On an older ChartBridge the header's question itself says the ledger's accounts are not covered.
- **Flatten and turn off** (`agentFlattenOff`, new): one ChartBridge command puts the trader in Shadow and flattens what he owns;
  the page says Shadow only once ChartBridge says it, ends the job with ChartBridge's words when it refuses the command, and turns
  him off only in Shadow and flat. On an older ChartBridge the desk sends Shadow first and turns him off once he is flattened by
  hand (in NinjaTrader, or Flatten on the chart page's ticket). No desk sends a Flatten of its own any more. Legion's Armed
  leaves out a lane whose trader a desk in any window of this browser is turning off, until his Off answers.
- **One version rule:** ChartBridge's version is read as exactly a.b.c on every gate (Stop all, Kill all, Flatten and turn off);
  anything else counts as no version.
- **Go live and Auto on a prop account need ChartBridge 0.6.25** (`GOLIVE_MIN` in `agent-core.js`, `fleet.js` and `legion.js`,
  pinned together): below it Armed is not offered, Legion's desks refuse Auto (Copilot and every stop still go), and the Go live
  tab says so, each with a plain line naming the version. A PC rolled back to an older ChartBridge never runs a trader past its
  firm and GO-size guards.
- **Answers matched by cid:** ChartBridge 0.6.25 puts the press's cid on its Stop all and Kill all status lines; the header and
  Kill all then take a line only for their own pending press (another window's goes to the alert line). A line with no cid (an
  older ChartBridge) is matched by its opening words as before.
- **The turning-off list across windows** keeps an entry 90 s (longer than a hidden window's throttled timer) and a closing window
  clears its own at once (pagehide). A lane held out of Armed only because an Off failed says "Off was not done on a desk: press
  Off (or On) for X there".
- **The chart page** keeps Chart, the Bot tab, the bot strip and a small Legion link (shown with a v3 ChartBridge, opening
  `legion.html` in its own window). Legion, the Colosseum and Praetorian's Agent tab left it, and so did its league read: the
  Drone sky shows the agents and the bot only, and a chart's ⋯ has no League trades switch. The Agent desk stays on the chart page
  with no tab for the ticket's owner check, the copilot switch, the Agents panel's cards and its corner line; a name in the line
  opens Praetorian on Legion on that trader. Old addresses (`?tab=legion`, `fleet`, `league` with its day, `colosseum`, `agent`,
  `praetorian`) forward to Legion; `?tab=praetorian` opens the Bot tab when that was the side used last.
- **Copilot keys** stay on the chart page (they answer the bot); on Legion a proposal is answered with its buttons.
- **COMPAT:** the release that ships this page raises `live/COMPAT.json` minChartBridge to the ChartBridge that knows
  agentStopAll and agentFlattenOff (`FLATOFF_MIN` in `agent-core.js` and `STOPALL_MIN` in `legion.js`, pinned to one version by
  `test/nt8-agents.test.js`).
  **At this release (1.58.0) it is not raised:** `minChartBridge` stays 0.6.2, so the PC updater installs the page beside
  the ChartBridge each PC runs until Anthony installs 0.6.25 by hand (Anthony's GO of 2026-11-19: the page first). The two
  commands are never sent below 0.6.25: `FLATOFF_MIN`, `STOPALL_MIN` and `GOLIVE_MIN` (still pinned to one version) fall back
  or refuse with their own words, as above and in Installing.

### Plan steps 3.3 and 3.4: Castra, the cohort model and the Ludus (the page only)

Legion's Castra and Ludus tabs, built where the 3.2 page had "Not built yet" (Go live still says it). Each is mounted in its
own guard in `live/legion-tabs.js`, reads The Desk through its one address (`AccountsPage.deskBase`) only while its tab is
shown, sends ChartBridge nothing, and reads what only the trading PC knows (the traders, the prop accounts' room and day)
from FleetView's own state, never a second reader. Every simulated number is labelled simulated; a figure with no sample
reads "not enough data yet". New files: `live/legion-castra-core.js`, `legion-castra.js`, `legion-castra.css`,
`legion-cohorts.js`, `ludus-core.js`, `ludus.js`, `ludus.css` (on the install list).

- **Castra** (plan step 3.3, Legion's home tab): ROI first, real money against simulated money per roster build with the
  money alarm (law 9.2: real profit per $1 under the low end of the Prop Sim's range for the same number of evals shows as
  tripped; it never trips until that range is served; it decides nothing by itself: the stop is step 3.5's; beside each
  build's real profit per $1, The Desk's words when it could not tell which account the card had when an entry was booked
  (TheDesk #120; the number is still shown), and one line for the ledger under the money; a Desk from before #120 gets
  no line);
  who goes in today (each build's profit per $1, days to pass and payout speed; the split by zone and regime stays off);
  running now; Needs you (the one place a decision waits; it keeps its last answer, tells a pending read from a failed one,
  and is never all clear while a read is pending); last night; today (live only). Centurion's week shows its report; the
  veto is the next step, and until it ships Centurion changes nothing (Anthony 2026-11-19: Castra ships as built). What is
  not built says so: Centurion's veto, the dollars per funded slot, a cohort's direction today. The Desk's reads time out
  after 15 s, in plain words.
- **The cohort model** (plan step 3.3, on top of Cohorts): each prop account group with its stage, firm, the one PC its
  firm runs on and its roster pick, the account chips with their live room to the floor and today, and drag and drop (or
  "Move to", for a phone and the keyboard) to The Desk's `PUT /api/legion/cohorts/members` with the version it read. A move
  is refused on the page, in plain words, before The Desk is asked: while the cohort or the one it leaves is in Auto, when
  the account holds a position, and whenever Auto cannot be told (the traders not heard yet, a trader that cannot be read,
  an account of the tray under Auto). A move that timed out is read again at once and never called unmoved. Under it the
  Agents strip and the Drone sky.
- **Kill all at the top of Cohorts** (Anthony 2026-11-19: "Yes, Kill all at the top"): the lanes' head (Armed, Kill all and
  their questions) comes first, where the tab opens, then the cohort model and the Drone sky, then the lanes. No question
  can be covered by Legion's floating alert lines, and the lines are never hidden (Stop all's answer and ChartBridge's
  errors stay in view): Kill all's and Armed's rows and their question stack above the lines, and the lines take the
  lowest band of the window clear of those rows and of every question open on the page, scrolling inside it; at 360 px
  and narrower Kill all, Yes and Cancel keep one row (`CHART_STYLE.md`). The lines also keep clear of the trader desk's
  and Praetorian's Kill switch, Off and "Flatten and turn off" wherever they are in view, so a phone with many lines up
  never covers a stop.
- **The Ludus** (plan step 3.4): Pipeline (stations I to VII from the loop's board), Board (the line of 30 and every build,
  best first, each leading with profit per $1, pass rate, days to pass and payout per funded account beside its sample,
  each half of the line with its own; with no board the builds come from The Desk's ledger and the page says why),
  Builder, Seeds and Agents (read only; each edge with its sample, under 20 trades "not enough data yet"), and the build
  page (per account type its best eval and funded playbooks, the plain-code checks, its trades 20 a page, and one trade on
  chart-engine's own chart: its own bars first, from Bot-Lab, checked as The Desk checks them, else The Desk's stored bars
  of its session, said plainly). It reads only The Desk's Legion routes (`/api/legion/board`, `lab`, `ledger`, `roster`,
  `build/<id>/trades`, `bars`; TheDesk #112), which give Legion's page CORS; no Lab route. The address keeps the view.
- Tests: `test/legion-castra.test.js`, `test/ludus.test.js`, `npm run smoke:castra`, `npm run smoke:ludus` (made-up data
  only); `test/legion.test.js` and `npm run smoke:legion` now expect Castra and the Ludus mounted.

### The delta table (ChartBridge and the page; Anthony 2026-11-19)

Anthony, 2026-11-19: "When I switch between chart timeframes or tickers, my Cum Delta resets. That should not be: once the
data is in there, it should be there." `nt8/PROTOCOL.md`, "The delta table".

- **ChartBridge keeps the session's sides:** per instrument, the buy, sell and unknown volume per second of New York time,
  and each second's largest single trade (Anthony, "Yes, add it": the Data Box's largest print on bars built from the
  table), from 18:00 ET (or from ChartBridge's first trade of the session, said as "start" or "feed"), with the missed
  seconds of open market. It asks NinjaTrader for nothing new and the order path is not touched.
- **Saved per session** (`delta-<ROOT>-<day>.txt`, kept 14 days, written off the market data thread every 10 s) and read
  back at a start, so a reload or a NinjaTrader restart keeps the count. The R12 review's fixes: the file never doubles
  after a restart, a trade that comes while a pass writes is kept, a cut last line is cut back, and missed seconds stay with
  their session.
- **The `deltaTable` message:** sent right before `ready` to a subscribe that asks with `deltaTable` (the page asks when
  hello's `features` lists `deltaTable`; never an agent's load), with the held-trade seam of the `profile` message, so the
  table plus every trade after `ready` is the session's, every trade once. A load that asked also gets the served window's
  live trades with their sides.
- **The page:** the Cum Delta is built from the table and the trades after it, the same on every load, timeframe, ticker,
  layout or reload; the pane says "since 18:00 ET" (or from when ChartBridge started, or that the data connection was down
  at 18:00) and the missed seconds. Range bars use the window's sided trades. An older ChartBridge: as before.
- Tests: `nt8/check/DeltaHarness.cs` (`npm run check:orders`), `test/delta.test.js`, `npm run smoke:delta-held`,
  `test/perf-delta-load.mjs`.

### Plan step 3.5, the ChartBridge half: the go-live guards

Released here: `Version` in `nt8/ChartBridge.cs` is 0.6.25 (`test/lifecycle.test.js` pins it). `live/COMPAT.json`
`minChartBridge` stays 0.6.2: the page needs nothing new from these guards, and no other part of the release needs it
raised (see Installing). ChartBridge only
(`ChartBridgeGroups.cs`, `ChartBridgeAgents.cs`), and on the page Praetorian's rule for Auto on a Sim account (below). Law 9.2 and 9.3 (Anthony 2026-11-17, items 78,
111, 113 and 114). Bot-Lab's half (the GO and half size, the account type, the alarms, the funded scaling step in the
runner's size check) is Bot-Lab's plan step 3.5 build. `nt8/PROTOCOL.md`, "One direction per firm, one PC per firm and
the GO size"; the cutover card's text with its rollback: `docs/CUTOVER_chartbridge_0_6_25_golive.md`.

- **The firms:** each prop account's firm and each firm's trading PC, read once a minute from The Desk's
  `GET /api/legion/cohorts` (`prop_accounts`, The Desk's plan step 3.1), strictly; never from NinjaTrader's provider name.
- **One direction per firm:** every prop account of a firm on this PC, grouped or not, one way, with NQ, MNQ, ES and MES
  as one market. A new entry against the firm's open direction is refused and logged, from every source; nothing is
  closed or cancelled, an exit of the account's own position always goes, and the personal account is never bound.
- **One PC per firm:** a trader's pick, Auto, its restore after a restart and every new entry on a prop account need its
  prop seats to be of one firm and that firm to run on this PC (`config.txt` `pc`, else the computer name).
- **Not known:** a trader's or the bot's new entry on a prop account waits for a firm read in the last 10 minutes;
  Anthony's own ticket and the copier go, and are checked whenever the firm is known.
- **The GO size is the file's:** a roster file whose GO size is not its playbook's is not served, so it cannot be picked
  or armed.
- **`groups` gains `firmGuard`:** each firm, its PC, whether that is this PC, its accounts and its direction.
- **The R12 review of 2f1ddb3:** a prop account with no firm in the ledger counts against a trader's or the bot's entry on
  the same market (B1: its firm cannot be known, so it is never taken as another firm's); a GO key (live, playbook, bots,
  stage, risk_dollars, the stage's playbook) written twice or with an escape refuses the roster file (nit 1); The Desk's
  answer is checked as whole JSON first (nit 2); the advisory plan check 10b writes no Output line (a trader's refusal is
  in its own log; nit 3).
- **From the Legion review (ChartBridge side of step 3.2's commands):** Stop all's and Kill all's status lines carry the
  press's `cid`; `agentFlattenOff` is never refused for the action rate; a failure of Flatten and turn off after Shadow is
  a status line saying what was and was not done, not a bare reject.
- Tests: `check/AgentHarness.cs` `GoLive35`; the older agent parts run with a made-up firm per account on this PC; two
  exact `groups` message checks in `check/GroupsHarness.cs` allow `firmGuard`.
- **Praetorian, Auto on a Sim account (the page; Anthony 2026-11-19):** an account The Desk's ledger types eval or funded
  needs ChartBridge 0.6.25 or later for Auto, whatever NinjaTrader calls it. Below 0.6.25 every Sim account waits (no older
  ChartBridge says the whole ledger), and the line says that updating to 0.6.25 lets a true Sim account test. On 0.6.25 a
  Sim account waits until ChartBridge has read The Desk's account types (the groups message's `laneRule`: `state` on with an
  `outside` list), since before that read it takes a Sim-listed prop account for plain Sim. After that true Sim accounts
  test in Auto freely. Copilot is not held, nor the stops, Shadow, the personal account or None (`AgentCore.prAutoWhy`,
  `ledgerReadWhy`; `test/praetorian.test.js`, `test/praetorian-smoke.mjs`).

### The floor fix (2026-11-18): every prop account's highest close kept (ChartBridge and the page)

Anthony's ruling (2026-11-18): ChartBridge showed a 50K account's floor at the account size less the drawdown where the
firm's was higher, from a close above the size before the join.
A join with no highest close started the highs at the larger of the account size and the balance, the lane rule's join
never sent a highest close, and leaving a group, deleting a group or Hide forgot the highs, so a rejoin started over at
the size. Fixed in `nt8/ChartBridgeGroups.cs`, `live/groups.js`, `live/accounts.js` and `live/multi-account.js`
(nt8/PROTOCOL.md "The floor's highest close kept").

- **Every prop account's end-of-day high is kept at every close, in a group or not** (`EodMark`): in the 17:00 to 18:00
  ET break a prop account (ChartBridge's own rule, `IsProp`) with no high starts one at that close, then rises as a
  member's does. Kept in `account-marks.txt` as today (the same line, no new field).
- **Kept through a leave, a deleted group, Hide and a restart** (`ForgetHighs` now forgets only an account that is not
  prop: a Sim or personal account forgets them as before). The restart and missed-close rules (0.6.3) are unchanged.
- **A join with no highest close** starts from the larger of the kept end-of-day high, the account size and the balance
  now. A highest close typed on the page is still taken as given (the correction path, with the firm's minimum).
- **The lane rule's join carries The Desk's highest close** (`highClose` in `/api/lane-accounts`, from The Desk's floor
  plus the drawdown), raised to the kept high when that is higher; the lane line says where the high started, and says
  to check the firm's dashboard when it had to start at the account size. A Desk that sends none: the kept high or the
  size, as above.
- **The page**: the `accounts` entry's new `highEod`; the join's highest close is prefilled never below it (also above
  The Desk's seed when that is lower), and the join row (the Accounts tab and the Multi-Account panel) warns once when
  the join must start at the account size, unless NinjaTrader's own figure is within $25 (`AccountsCore.sizeStartWarn`,
  the same `FLOOR_GAP` as the floor flag).
- **The R12 review's changes**: a high started at a close marks the closes before it as not known (`eodMissed`), so an
  account in no group with the firm's rules applied keeps a null floor and NinjaTrader's own room (the review's probe: a
  1,800 stop against a room of 1,700 is still held after the first close), with "no end-of-day high is known from before
  <day>"; the kept high still counts in a join, which clears the mark. With no personal account picked nothing changes at
  all (no kept high in a join or a move, `highEod` only for a prop account). A lane join never starts below the balance
  now: The Desk's highest close can only raise the start. PROTOCOL says how a kept high is lowered after a firm reset that
  keeps the name (a typed highest close or the firm's minimum) and that a `highClose` the reader cannot take as a number
  (`NaN`, a negative) leaves the whole lane answer unread for that minute.
- **The delta re-review's change**: a prop account that leaves a group (by hand, the lane rule, a deleted group or Hide)
  keeps its highs with its earlier closes marked as not known (the empty `eodMissed` and `intradayMissed` set), so in no
  group with the firm's rules it keeps NinjaTrader's room until its minimum balance is given (the review's P5 and P4a: a
  1,800 entry against a room of 1,700 is held after the leave); a join or the firm's minimum clears the marks. A group
  member with no high gets none started at a close (its words stay "no end-of-day high is known for this account").
- **Unchanged**: an account whose floor is not known trades as before ("Let them through"); payouts; the order path.
- Tests: `nt8/check/GroupsHarness.cs` `FloorHighs` (the case itself: a close above the account size, then a join at a
  lower balance gives the floor from that close, not from the size; a leave and rejoin; a restart; a deleted group; Hide; a missed close; the
  lane rule with The Desk's highest close, without it, below the kept high, with neither, and not a number); 25 of its
  checks fail on the code before the fix; the review's probes (BLOCKER 1, SHOULD 1, SHOULD 2) fail on 04c741c. `test/floor-highs.test.js` (the prefill, the warning, the join steps).

### A fix on the Accounts tab (the page only)

- Accounts: a typed firm minimum or highest close is no longer cleared while a figure in the open drawer moves (a figure
  moving about once a second used to rebuild the list, so Set could read an empty box). The drawer's flag text is now a
  value updated in place (`live/accounts.js`), and a box with no value of its own in the list (the firm minimum, the
  join's highest close) keeps what was typed if the list is rebuilt, only into the same box: a join's box is keyed by its
  account, group and mode, and a join replaced by another (another account or group chosen) shows its own prefill. Main had it too; found by an intermittent
  `test/accounts-smoke.mjs` failure, which now waits 2.5 s after typing and checks the box still holds the minimum.

### A fix on the order ticket (the page only)

- The managed line ("Runner 3T managing: 3 pairs · Bar trail not proven yet") stays inside the ticket's panel at 1366 x 768
  again (the rule of 1.42). Release 1's grid of three (B/E, Flatten, Cut half, Cancel all and Merge) added a second row of
  buttons, and in the default 2 x 3 panel the line, with the bar trail warning, went below the panel. A ticket panel under
  400 px tall (the default 2 x 3 at 1366 x 768) is now compact: its controls 24 px high and 4 px apart (28 px and 6 px
  elsewhere). It follows the panel's size only, never what the ticket shows, so nothing moves when a trade opens. A taller
  panel (1920 x 1080) and the mini ticket are unchanged. Found by `test/strategies-smoke.mjs` (3 of its 137 checks failed
  from release 1 on).

### Tests

- The version pins follow the release: `package.json`, `src/chart-engine.js` (header and `VERSION`), `live/COMPAT.json`
  (page 1.58.0, `minChartBridge` 0.6.2, its history line), `nt8/ChartBridge.cs` `Version` 0.6.25; the tests that hold a
  ChartBridge version range now reach 0.6.25 (`test/lifecycle.test.js`, `nt8-bars`, `history-gap`, `multi-account`,
  `nt8-agents`, `nt8-source`, `nt8-record`: 0.6.25 changes none of the files it pins), and `nt8/check/BarsHarness.cs` S2
  names 0.6.25.
- `npm test` (Linux): 1,293 tests, 1,292 pass, 1 skipped (Windows only). `npm run test:markup`: 173 pass.
  `npm run check:orders` (Mono): 5,170 checks pass; `npm run check:nt8` compiles. The PowerShell tests
  (`test/pc-updater.tests.ps1`) run on the Windows job only.

## ChartBridge 0.6.24 and chart 1.57.1 (2026-11-18): release 1: the start guard, the personal bot, Cut half and the mini ticket, the way back

In plain words: one hand install for the whole of release 1 (Anthony's answer 2 of 2026-11-17: the personal bot and the mini
ticket ride with the first part). The page starts the charts and the ticket before anything else; the personal bot trades
only the personal account, only on the limits Anthony sets on the Bot tab; Cut half closes half the position in one step;
the mini ticket sits on a chart; and the PC updater gains a command that puts the last ChartBridge back. Plan steps 1.1,
1.6b and 1.6c (Bot-Lab `notes/BUILD_PLAN_2026-11-16_the_move.md`). ChartBridge 0.6.24 is a recompile (`-InstallChartBridge`,
then F5 while flat).

**Install The Desk's hotkey change first.** The page sends The Desk its whole hotkey list, and The Desk accepts only its own
exact list. The Desk must know `cutHalf` (thedesk branch `claude/desk-hotkeys-cut-half`, installed by the SERVER session)
with or before this release, or every hotkey save from the page is refused. The PC updater installs a page by itself once
`main` is green, so The Desk's change goes in before this release is merged.

### The personal bot (step 1.6b; ChartBridge, the Bot tab)

Anthony's answers of 2026-11-17 (Q6, Q7) and 2026-11-18. The order path changes for the bot only: one line of gate 3 in
`ChartBridgeOrders.cs`; the ticket's, the copier's and the agents' caps are unchanged. Full rules: `nt8/PROTOCOL.md`, "The
personal bot (release 1, step 1.6b)".

- **The personal account only** ("Personal only, Sim later"): `botAccount`, arming (copilot, auto) and every bot entry are
  refused unless the bot's account is the personal account picked on the chart page's Accounts tab; with no pick nothing
  trades. A prop account is refused. A Sim account is refused for now; Sim comes back only after the WORK check shows Lucid's
  accounts do not read as Simulator (a planned change in PROTOCOL.md, not built).
- **Fails closed, every rail on the Bot tab**: `botRails` carries the size, trades, losing trades, the day's loss stop and the
  day's profit stop, all required. Nothing has a default: a rail not set, 0, none or unreadable refuses arming and every
  entry, each named. The fixed 1 contract, 5 trades and 3 losing trades are gone.
- **The hard ceiling**: the size is the Bot tab's, capped only by 2 minis or 20 micros (`ChartBridgeAgents.HardCeiling`),
  raised only by a new ChartBridge build. `config.txt`'s `maxQty` no longer caps the bot; the Output line about
  `maxQty.MNQ` says so.
- **The day stops latch the day** (realized plus open): reached, the bot's own contracts are closed at once (even with the
  kill switch on; only the bot's, below), the day is latched in `bot-day.txt` until 18:00 ET and the mode drops to Shadow.
  Anthony arms it again himself; ChartBridge never re-arms it, and a day stop reached while the page arms the bot refuses the
  arming. The close is tried again while the bot still holds a trade, at most once every 5 seconds, never twice at once and
  never while a close may still fill. A late fill of a bot entry whose trade had closed is followed again and counted. A
  ChartBridge before 0.6.24 stands the bot down on a latched `bot-day.txt` (it does not understand the line).
- **Bot only** (decision 3a, 2026-11-18; Anthony "whatever you think", the coordinator's call): the bot shares the personal
  account with Anthony, so a day stop, and the bot's own `flatten` in Auto, cancel only the bot's own working orders (its
  entry, stop and target) and close only the bot's own contracts; Anthony's own contracts and working orders on the same
  account and root are never touched. Its stop and target are cancelled first, and the close waits until none of them can
  fill; then one market order (`CB#<tag> bot close`) of the smallest of what its own stop and target proved and is not closed
  yet, the bot's followed size, and NinjaTrader's position on its side by both readings. Net long 3 with the bot's 1: it sells 1.
  NinjaTrader's Flatten of the whole root is no longer used for the bot. The proof is a budget for the whole close (the R12 review
  of decision 3): once the contracts its stop and target proved are closed, nothing more is ever closed for that trade, and an
  error says so. The bot's ledger follows its own share: an execution that is not the bot's (a hand order, a Flatten, a Cut half)
  changes the bot's share only where the position can no longer hold it, so Anthony's own contracts go first; a sell of his
  beyond his own contracts closes the bot's (Anthony's ruling 1 of 2026-11-18: the bot alone long 2, he sells 1: the bot then
  holds 1, its stop and target follow 1, and its day counts that contract closed at his price). When the bot's size cannot be
  told, only what its own stop and target prove is closed; with nothing to prove it (no leg left, or a trade open in
  `bot-day.txt` that is not followed) nothing is closed, the pages get an error, and the bot stays stood down. A bot close that
  goes unfilled is an error (its stop and target were cancelled for it) and is sent again within 5 seconds.
- **After the R12 review of decision 3 and Anthony's rulings of 2026-11-18**:
  - **The replay fence**: executions already in an account when the bot starts, or when the account is first watched (a
    NinjaScript recompile delivers the whole session again), and any execution timed before this run began (a connection may
    add the day's past executions later), are never counted again by the bot; its own fills of this run always are. The
    times are compared in UTC, whatever NinjaTrader's time zone setting (Tools > Options > General), with 30 seconds of room
    for the broker's clock and the PC's to differ.
  - **A close that cannot go** is an error to the pages after 15 seconds, naming the order or the reason, again every 60
    seconds until the bot is flat, each time with the voice call `BotNotClosed` (ruling 3; the voice calls of 0.6.22, on only
    with `voice = on`; `BotNotClosed.wav` ships with this release, below). The day stop's words say
    "being closed", "were NOT closed" or "were closed", whichever is true.
  - **His own exits too big** after the bot's close (ruling 2): the bot's close goes and an error names his exits; his orders
    are never changed.
  - **Pause and cancel** (ruling A): his own position or working order on the bot's account and root cancels a bot entry still
    resting there (within about a second); the bot's filled contracts and its stop and target stay.
  - **The standing line** (ruling B): while the owner guard blocks entries in Copilot or Auto, the Bot tab shows, in Anthony's
    words, "Waiting: you're in this market." (`bot`'s `ownerWait`); the refusals and ChartBridge's own words stay in the log.
  - Anthony's share starts at the owner guard's own last read (under the order lock), and the guard waits 2 seconds after a
    fill of his that changed his share, so NinjaTrader's position shows it; a bot order's fill is found before NinjaTrader lists
    it; a page order ChartBridge has just sent counts for the guard.
- **The voice files ship with this release** (Anthony's rulings of 2026-11-18): the nine calls ChartBridge can say (voice 4,
  Sonia: `LongFilled`, `ShortFilled`, `StopFilled`, `TargetFilled`, `TargetOneFilled`, `TargetTwoFilled`, `PositionClosed`,
  `BreakEvenSet`, `BotNotClosed`) are in `live/voice` (eight byte-copies of HOME's 2026-11-03 set; `BotNotClosed` made in the
  cloud on 2026-11-18 with the same voice, settings and effect; `live/voice/README.txt` has each file's words, bytes and
  sha256). The page updater installs them into ChartBridge's `www\voice`, now ChartBridge's default voice folder (before:
  `Documents\NinjaTrader 8\sounds_voice4`). Nothing is made on a PC any more. A `voiceFolder` line in `config.txt` still wins,
  so a PC that set one keeps its old folder until the line is removed. The calls still play only with `voice = on` (off by
  default). The set ships in this public repo by Anthony's choice, knowing the edge-tts terms are unclear.
- **The owner guard** (decision 3b, 2026-11-18): no new bot entry while Anthony holds his own position (the root's position
  minus the bot's followed size, by both readings, any contract month) or has his own working order on the bot's account and
  root. Named, like the agents' owner lock ("OWN-1 MNQ holds 2 contracts long that are not the bot's: no bot entry while Anthony
  holds his own position or working orders on the bot's account and root (the owner guard; ...)"). Checked for a copilot
  proposal, an auto entry and an accepted proposal, and again under the order lock. Copilot and Auto stay armed and make no
  entry until the account is clear; Shadow is unaffected.
- **A restart follows a bot trade again only by its own legs**: a trade open in `bot-day.txt` after a restart or a recompile
  is followed again only while a stop or target named for that trade is still working on the bot's account and contract;
  its size and side come from those legs, and its price from the bot's own entry fill. A position with no such leg (one
  Anthony opened by hand) is never taken: copilot, auto and new bot entries stay refused, named, until 18:00 ET. While a Cut
  half close may still fill there, the restore waits.
- **The day file keeps an open trade's dollars** (R12 of 1.6b, the day file): the open trade's line in `bot-day.txt` holds
  its dollars closed so far, its size and its price, and is saved on every fill (a part exit, a Cut half, a late entry fill,
  its close). After a restart the day stops count those dollars. Dollars from a part exit before 18:00 ET stay with that
  day; a trade still open goes on into the new one. When the dollars cannot be told after a restart (the size changed while
  ChartBridge was not following the trade, for example a close that filled while it was down), copilot, auto and new bot
  entries are refused, named, until 18:00 ET. A day file that does not read, or a missing `bot-day.txt` with today's copy
  left by a cut-off save, refuses them for that run; the refusal names the files to delete to start the day over
  (`bot-day.txt` and `bot-day.txt.bak`). A ChartBridge before this build does not understand the new line and stands the
  bot down, never writing over the file.
- **The Bot tab**: Set the rails asks for every rail; the panel shows the size, both day stops, the rails not set and a day
  stop reached; Change account offers the personal account only.
- **The Bot tab fails closed on an older ChartBridge** (the R12 review of the cut): a ChartBridge before 0.6.24 sends no
  `railsMissing`, size or day stops and would trade the bot on its old fixed rails. Before the F5, and after a rollback,
  Copilot and Auto are refused (Shadow stays) and the panel says: "This ChartBridge (before 0.6.24) has the old fixed rails
  (1 contract, 5 trades, 3 losing trades, no day stops): install 0.6.24 to arm the bot". With no bot message yet they are
  refused too.

### Cut half and the mini ticket (step 1.6c; ChartBridge, the ticket, the charts)

Anthony 2026-11-17 (the mockup, and his answers that night: Cut half only; the smaller part on an odd size; compact by
default with an arrow; Close renamed Flatten; Cut half with Armed off; no picker when compact; one Armed switch; Merge in
both views; a hotkey for Cut half). Full rules: `nt8/PROTOCOL.md`, "Cut half (release 1, step 1.6c)".

- **Cut half, one new ChartBridge command** (`cutHalf`, one per account; `hello` lists the feature `cutHalf`): half the
  position closed at market, the smaller part on an odd size (3 closes 1, 5 closes 2), and ChartBridge's stops and targets
  there shrunk to the size left in the same step: first, by the legs check's own rule (`ShrinkPlan`, taken out of
  `CheckLegs` unchanged), at once instead of after its 4 seconds, then the close. An exit like Flatten (no checkmark, Armed
  off works). Refused, nothing sent: under 2 contracts, the position not what the page showed or its two readings apart, a
  Cut half close still filling, working exits that would pass the position with it, an agent's pair, an active copier
  follower, a Merge running. A close NinjaTrader rejects after the legs were shrunk raises an error at once.
- **After the R12 review of Cut half**: every exit on the closing side that Cut half does not shrink counts (an ATM's or the
  DOM's bracket, a hand OCO, an agent's legs): with ChartBridge's legs at the size left and the close they may never close
  more than the position, or it is refused. A stop or target to shrink that is being changed or not yet accepted refuses it.
  A shrink NinjaTrader does not make raises an error and is shrunk again at once. A refused cancel or change sends no close;
  a close whose submit throws changes the shrunk legs back. A copier follower that is off but still holds the copier's
  position or orders is refused (Merge's rule). The Merge check runs again under the order lock, and a Merge that plans
  while a Cut half is sent there is refused. A Flatten that cancels a Cut half close still filling raises nothing.
- **The ticket**: Cut half beside Flatten (greyed at 1 contract and when flat, never dimmed by Armed); on a group each member
  is cut on its own size, and a member at 1 is left alone and named in the note. B/E, Flatten, Cut half, Cancel all and
  Merge sit in a grid of three. With an older ChartBridge (no `cutHalf` feature) the button greys and says it needs 0.6.24.
- **Close is renamed Flatten** (the button, the "Also open" rows and the hotkey; the hotkey's saved id stays `close`, so a key
  already set keeps working). Flatten all is unchanged.
- **The Cut half hotkey** (Settings, Keys; `cutHalf` in `live-hotkeys-v1` and in The Desk's hotkeys document). Like Buy, Sell
  and B/E it goes to the ticket's window; it works under a covering tab, as Flatten does (it only reduces). The Hotkeys help
  says Flatten, and that Cut half goes to the ticket's window with Armed off.
- **The mini ticket**, an indicator (Indicators, Trades, Mini ticket; listed only on the workspace's charts): dragged anywhere
  by its grip, its spot kept per chart (`live-mini-ticket-v1`); compact (Armed, Qty, Buy MKT, Sell MKT, Flatten, Cut half,
  Merge, the position) with an arrow that shows every control of the ticket, the account or group picker included. Not a
  second ticket: in the ticket's window it is the ticket's own controls wired a second time to the same TradeCore (the same
  account or group, Armed, Qty, bracket, strategy, order path and checks); in another window its order buttons are forwarded
  to the ticket's window like the ticket's chart clicks (TicketLink), Flatten goes from that window as the Flatten key does,
  and Armed, the account, Qty, the bracket and the strategy are shown and set in the ticket's window. On a chart not on the
  ticket's instrument it says so and sends nothing.

### The first part (step 1.1; page and docs, nothing on the order path)

The non-order parts of release 1 (the lock of 2026-11-15, topic 2).

- **The start guard** (`live/workspace.js` `startGuard`, `start`): the layout, the ticket's connection and the ticket open
  first; then the Bot, Agent, Colosseum and Legion tabs start, each inside its own guard, and are told the layout the
  charts opened on; then the tab in the address. A tab that throws is named in the note line ("The Bot tab did not start:
  the charts and the ticket work; reload this window to try it again.") and in the console, its top bar button stays
  hidden, and the charts, the ticket and the other tabs run on. The tabs' share of ChartBridge's hello (after the
  ticket's), a layout change (after the charts and the ticket are placed), Praetorian's link and Legion's helper status
  go through the same guard.
- **The old Account panel is removed** (1.15.0; not offered since 1.34.0). A saved layout that still holds one opens
  without it, quietly, the rest as saved. The Account page has its figures.
- **ChartKit off the PC install list**: `kit.css`, `kit.js` and `kit.html` leave `nt8/install-files.json` (kept in the
  repo as the design reference for Legion). The PC updater drops them from a PC's page folder at its next page install.
  The fonts they name stay installed.
- **The agent board F snapshot is removed** (`live/kits/agent-board-f/` and `test/agent-kit.test.js`); commit aabb2cb on
  main (chart 1.57.0) still holds both.
- **The Studio's work folder** in the examples is `C:\Data\Studio\work` (the task script and `docs/MARKUP_STUDIO.md`; the
  code sets no default, `--work` is required).

### The way back: `update-pc.ps1 rollback-chartbridge -Flat` (step 1.1, the audit)

- **What it does**: copies the ChartBridge files the last `-InstallChartBridge` replaced (kept in
  `updater\previous-addons\<time>\`, as before) back over AddOns, then says to press F5 in the NinjaScript Editor while flat.
  It uses the install's own all-or-nothing copy: a file that cannot be replaced puts back every file already replaced; a
  file the install added is taken out, and a file it took out comes back.
- **Nothing is lost**: the files it replaces are kept first, in a new `previous-addons\` folder with their own record, so
  running it again goes forward again. The set it goes back to, and the set the last install kept, are never pruned.
- **Checked first**: every `-InstallChartBridge` and every rollback now records the set it kept, each kept file's sha256 and
  each file it wrote (`chartBridge.installed.backup`, `backupHashes` and `afterHashes` in `state.json`), and so does a copy
  that a later run finds whole after it was cut off. The rollback refuses, with a plain reason and nothing changed, when no
  install is recorded, the set has no record (kept by an older updater), the set is gone, a file is missing, a file does not
  match its sha256, AddOns changed since the last install (a file not as it wrote it, or a ChartBridge file in neither set),
  or the kept set is the same as AddOns. It never runs over a recorded mix of files (DO NOT press F5).
- **An install run twice keeps the way back**: the same files copied again keep the earlier record's kept set.
- **The copy checks again**: each file written beside AddOns is read back and must have the sha256 it was checked with
  (the staged commit's, or the kept set's), before any file in AddOns is replaced; for an install too.
- The log lines of a copy name the command that made it (`-InstallChartBridge` or `rollback-chartbridge`).
- **Flat**: `-Flat` is Anthony's word that he is flat in every account; without it nothing is done. The updater has no check
  of NinjaTrader's positions that counts while NinjaTrader is closed, so no other check is made for now. Then it asks once
  (type `y`, or `-Yes`), as `-InstallChartBridge` does. `status` says when a put back ChartBridge waits for F5.
- The page files are not changed (`update-pc.ps1 rollback` puts the previous page back).

### Tests

`nt8/check/BotHarness.cs` moves from Sim101 to a made-up live personal account and adds FailClosed, SizeCeiling, DayStops,
LateFill, ReArmRace, OpenAtRestart, CutAtRestart and the day file checks, and for decision 3 OwnerGuardCase, OwnerShare (the loss
and profit stops, long and short on both sides, Anthony's 2 by hand and his own stop untouched) and OwnerUntold (untold, not followed,
no leg left, a ledger above its legs' proof, a close rejected, the proof used up) and Review3 (the replay fence, a stuck close
and its voice call, his oversized exits, the races, rulings A and B, and the re-review's L1, L2 and M8); `test/bot.test.js` (the
standing line); `test/voice-files.test.js` (every call has its file in the install list, each file mono 16-bit PCM WAV at
48000 Hz, the README's sha256); `nt8/check/OrdersHarness.cs` (Cut half: even, odd 3 and 5, a short,
pairs per fill, a Merge set, 1 contract and flat, a stale page, readings apart, a second press, working exits, strict keys
and the gates, a group's members, a rejected close, trading off, and the R12 section), `nt8/check/AgentHarness.cs` (Cut half
on an agent's pair), `nt8/check/DataHarness.cs` (the feature); `test/start-guard.test.js` and `npm run smoke:start-guard`,
`test/cut-half.test.js`, `test/mini-ticket-smoke.mjs` (`npm run smoke:mini-ticket`), `test/bot.test.js`,
`test/fake-v3.test.js`, `test/nt8-source.test.js` and `test/nt8-record.test.js` (each order path change listed word for
word); `test/pc-updater.tests.ps1` (rollback-chartbridge: the record, -Flat, every refusal, a held file, back and forward
again) and `test/pc-updater.test.js` (two hand paths only, each asking first).

## chart 1.57.0 (2026-11-13): the Colosseum's leaderboard, bots and agents mingled (page only, no F5)

In plain words: the Colosseum opens with one ranked table of every bot and every agent that traded lately, so Anthony sees
what performs better each day. Bots and agents sit in the same table, told apart by the BOT and AGENT tags used on the other
pages. Assignment part F (Anthony 2026-11-13) and the coordinator's answers F1 to F4.

- **The rows:** every program that posted a trading day to The Desk lately (The Desk's new `GET /api/chart-colosseum`:
  agent days and the trading add-on's bot records), and the shadow league's three seats.
- **Columns:** name and kind, status, today's trades and R, the last 5 and last 20 days' R, projected, the API cost (an
  agent's today, this month and per trade) and decision time.
- **Today / Multi-day:** Today ranks everyone by today's R. Multi-day ranks by the last 20 days' R. The league's seats keep R
  per trade (week and month means), so on Multi-day they rank after the Desk's rows and show their own numbers, labelled;
  the two measures are never added together. A seat's results count as today's only when the league's day is today's session.
- **Projected:** "too early" under 5 days; a bot's backtest pace is not on the roster cards yet ("no backtest pace yet",
  builder 1's fields to come); an agent has none ("no backtest").
- **A click on a row** opens its trades of the day and, for an agent, its thoughts in a fold (an agent's diary, or a league
  seat's decision log).
- **No chart on the Colosseum** (Anthony 2026-11-13, asked whether the league's chart stays: "I dont think its necessary").
  The tab is the leaderboard, then the watch, the seats' day with the week and month table, and the decision log, side by
  side (one column when narrow). Opening it subscribes to nothing. The league's marks still go on any NQ or MNQ chart through
  that chart's ⋯ switch ("League trades (faint)"), as before. Nothing on the tab sends anything.
- The league view keeps its rule of no green or red: R shows with its sign.

Checked in `test/league.test.js` and `test/league-smoke.mjs` (sample programs on the stand-in Desk). Needs The Desk's PR for
`/api/chart-colosseum`; with an older Desk the table says so and the league's seats still show.

## ChartBridge 0.6.23 and chart 1.56.0 (2026-11-13): a hand move is the move

In plain words: when Anthony takes an account out of a lane himself, it stays out; the lane rule no longer puts it back a
minute later. The same holds for an account he moves from a lane into a group of his own (his Group Trader or Copier) and
then takes out of it: it stays out until he adds it. Putting it in a group by hand undoes that. Every lane card now says
whether the lane rule is on, off or not working, even a lane with no trader, and lists the accounts kept out by hand. A third
row, Unassigned, lists every eval and funded account outside the lanes, marked with where it is. Anthony's rulings of
2026-11-13: "If I make a move, that's the move"; "stay out until I add it - there should be 3 rows, eval, funded and
unassigned"; "show them in unassigned marked in copier".

- **ChartBridge 0.6.23** (rule 12; `ChartBridgeGroups.cs`, and one dispatch line in `ChartBridge.cs` for the copier's messages):
  - A removal from any group by hand (the page's Remove, or Hide) is kept in `lane-hand.txt` (its own file: a ChartBridge
    before 0.6.23 never sees it): a lane, or a group of his own with no Type (its line's type is `-`). The lane rule skips
    that account and says so once on the lane. A restart keeps the list.
  - An account he moves by hand into a group of his own stays there: the rule never moves it into a lane, and a retyped
    account stays in his group (only a lane follows The Desk's type).
  - **Deleting a group** is a hand removal of each member: they all go on the hand list.
  - **The lifecycle rule in his own groups** (Anthony 2026-11-13, "also removed"): a blown, passed or archived account in his
    Copier or Group Trader group (a group with no Type) leaves it once flat, as from a lane. It is the lifecycle rule, not a
    hand move, so the hand list is not touched. The flat check now runs under ChangeGate with the leave.
  - **The copier's accounts are placed:** a copier follower (on or off) or its leader is never joined to a lane, and the lane
    says so once. Letting one go by hand (a follower row removed, or the leader changed) while it is in no group puts it on
    the hand list ("from the copier"). Every copier page message (`copierFollower` too) now runs under ChangeGate
    (`ChartBridgeGroups.CopierMessage`), so a rule join never slips between them. `ChartBridgeCopier.cs` is unchanged.
  - The lane rule's leave (a lane, or the lifecycle rule in his own group) is decided again inside `AccountGroup`, under
    GroupEntryLock and PlaceLock, so no group trader's entry goes in between the flat check and the leave (the re-check of 111).
  - A hand move from a group of his own into a lane happens only when the account is flat with no working order, checked
    the same way under the same locks (Anthony 2026-11-13, 21:35Z); otherwise it is refused with why.
  - Putting the account in any group by hand clears it. The rule's own moves never touch the list.
  - The rule still takes an account out once flat when The Desk marks it blown, passed or archived. Any outcome now leaves
    (the review of 0.6.22, item 1).
  - A list that does not read: the rule adds nobody, and says why. A list that cannot be saved reads as an error on every
    lane card (a restart would forget it).
  - No race with a hand move (the review of 0.6.23): the rule reads the account's group and the hand list again under
    ChangeGate before it joins or takes out, so a hand Remove or a hand move that finished a moment before is never undone.
  - The `groups` message gains `laneRule`: the rule's state (on, off or error, with why), the accounts kept out by hand,
    and `outside`: every account The Desk types eval or funded that is in no lane, with the group of his it is in, what
    the copier has it as (a follower or the leader, in the copier's own words; `ChartBridgeCopier.cs` is unchanged), and whether it is kept out by hand (null until The Desk's rows are read).
- **The page** (chart 1.56.0):
  - Every lane card, with a trader or without, says "Lane rule: on", "Lane rule: off (why)" or "Lane rule: not working:
    why", and "Kept out by hand: ..." when there are any. With ChartBridge 0.6.22 it says the bridge does not say; older
    ones need 0.6.22.
  - With ChartBridge 0.6.23 every account in a lane's list has Remove, asked once ("Yes, remove X: it stays out until you
    add it by hand"), through the lane's own panel as before. "Add a Sim account" reads "Add an account by hand".
  - **Three rows: Eval, Funded and Unassigned.** Unassigned lists `laneRule.outside`, each account marked with where it is
    ("kept out by hand", "in no group", "in <his group>", "in the copier"). **Add to the eval lane** (or funded) opens the
    lane's own Multi-Account panel at its join step (the panel's new `join`: its checks, its rules, its highest close and
    its Put in), so the add is his hand add and clears the hand list. An account in a group of his own has **Move to the
    eval lane** instead (Anthony 2026-11-13, "1. a"): asked once, naming both groups ("Yes, move X out of Copier into the
    eval lane"), then one `accountGroup` straight into the lane through the panel's new `moveIn` (the join's checks, its
    rules from the account's type and its highest close from The Desk's seed or the larger of size and balance; the narrow
    feed lets it through only when the other group's own lock is free). Only when flat: an account that holds a position is greyed with why ("Holds a
    position (long 2 MNQ): moves once flat"), and the panel's `moveIn` refuses one with a working order before it sends.
- **A note on 0.6.22's day loss stop** (its review, item 2): a later plan without `dayLossDollars` turns the loss stop off
  for the rest of the session, as the profit stop does. Said in PROTOCOL.md.

Checked: `check/AgentHarness.cs` ("0.6.23 hand" and "0.6.23 own group": an eval in a lane moved by hand into his Copier
group stays there through rule passes; taken out of it by hand it stays in no group, a restart included; `outside` with a
group, the copier and the hand mark; a deleted group's member on the hand list across a restart; blown and archived
accounts leave his group once flat, the hand list untouched; a copier follower never joined, and on the hand list once its
row is removed; copierFollower waits for ChangeGate; a position taken after the leave's early check keeps it; Move refused
while busy, then made once flat; 4537 checks in all pass, and each new check fails with its fix taken out), `test/fleet.test.js`, `test/fleet-smoke.mjs` (the three
rows) and `test/lane-panels-smoke.mjs` (the panel's `join`).
ChartBridge 0.6.23 is a recompile (`-InstallChartBridge`, then F5 while flat).

## chart 1.55.0 (2026-11-13): a Legion lane's account list, each account benched or traded from it (page only, no F5)

In plain words: a click on a lane's account count lists its accounts, each with Bench or Trade, and Remove for a Sim
account. New accounts join a lane on the bench (ChartBridge 0.6.22), and this is where Anthony takes one off it. The
coordinator's answers on D1 to D3 (2026-11-13).

- **The list** (D1, D2): each account shows Trading or On the bench, its today, and a **Bench / Trade** toggle (the
  per-account arm). A **Sim account** (added by hand: Sim carries no type) has **Remove**, asked once ("Yes, remove
  ..."). An account the lane rule owns (one that is not Sim) has no Remove: its line says "Leaves when The Desk marks it
  blown, passed or archived", because a hand remove would come back within a minute. A remove that sticks is on Anthony's
  list for ChartBridge 0.6.23 if he wants it.
- **Every move goes through the lane's own Multi-Account panel** (its new `bench` and `remove`, which run its own checks,
  its lock, its narrow feed and its answer). The list sends nothing itself, and the tab's own connection still passes only
  its three messages. While the lane is in Auto, holds something, or is not known, each button is greyed with the reason,
  and a click sends nothing.
- **Add a Sim account** opens the panel itself, in place, for a join by hand.
- **Stood down** (D3): a lane whose trader is stood down (a day stop or a loss stop reached) says so as its status word.

Checked in `test/fleet.test.js` (with a stand-in panel: what is sent and what is never sent) and
`test/lane-panels-smoke.mjs` (32 checks, the real panel: Bench on the list reaches ChartBridge as `memberBench`, nothing
else).

## chart 1.54.0 (2026-11-13): Legion simpler, and Anthony's names for his bots (page only, no F5)

In plain words: Legion's two lane cards say less and say it bigger. Each shows the bot picked, a status word, how many
accounts it has and what the lane rule last did; everything else waits behind a small "?". A bot Anthony named at
promotion shows his name. Nothing new is sent to ChartBridge. Assignment parts D and G (2026-11-13).

- **A lane card** (Anthony 2026-11-13, "Legion simpler: yes"): the title, one status word (`Trading`, `In a trade`,
  `Off`, `Not ready`, `No bot`, `No trader`) and its "?"; SIM, PROP or PROP + SIM; the bot picked with today on the
  lane's accounts; "N accounts (k on the bench)", which opens the lane's own Multi-Account panel in place; and the lane
  rule's last three lines (ChartBridge 0.6.22's `laneLog`, newest first, New York time). Behind the "?": the goal, the
  trader, its group and mode, Ready or not and why, the files not offered and why, the runner, the lane rule's earlier
  lines and how the lanes work. Nothing is dropped, only folded.
- **Other connections left Legion.** The traders on no lane show on the Colosseum's watch box (those in Shadow) and on
  Praetorian. One in Auto on a prop account is still named in the line under the title, and Kill all still stops it.
- **Words for 0.6.22:** the lane with no trader says that from ChartBridge 0.6.22 a lane keeps its trader through the
  17:00 reset, and Today says accounts join their lane by themselves, on the bench.
- **Anthony's bot names** (part G): a bot's roster file may carry `display_name` (Bot-Lab's roster format, set at
  Approve). It shows on the lane card, in the pick list and on the roster, the built name small beneath. A name that
  breaks Bot-Lab's rule (plain words, 40 at most) is not shown, with why, and neither is a lineup file that carries one
  (the lineup format has none).

Checked in `test/fleet.test.js`, `test/fleet-smoke.mjs` (174 checks) and `test/lane-panels-smoke.mjs` (29 checks).

## ChartBridge 0.6.22 and chart 1.53.1 (2026-11-13): the lanes run themselves, the day's loss stop, the voice calls

In plain words: nothing changes on the chart or for hand trading, and the page is unchanged. ChartBridge learns three
things: Legion's lanes fill and empty by themselves, a runner can send a day's loss stop with its plan, and ChartBridge can
say its own fills in the voice Anthony picked. Build answers 30 and 31, and Anthony's rulings of 2026-11-13. Every part is
in `nt8/PROTOCOL.md` (0.6.22).

- **The lanes run themselves** (Anthony's standing rule, 2026-11-13). Once a minute ChartBridge reads The Desk's
  `GET /api/lane-accounts` (The Desk's PR for it comes with this release). A prop account whose type on The Desk is eval
  or funded, with no outcome, not archived and with its rules known, and that is in no group, joins the one group whose
  Type is the same, **on the bench** (disarmed until Anthony takes it off). A lane member that is blown, passed
  (promoted), archived or of the other kind now leaves **once flat** with no working orders. Nothing changes an account's
  type. A Sim account carries no type, so it is added by hand as before; Sim and prop may share a lane. Two lanes of one
  Type, or none: nothing joins, and that is said. Every move and every refusal is a line in the `groups` message
  (`laneLog`, only when there is one) and the Output window. `config.txt` `laneRule = off` stops it.
- **A lane keeps its trader through the 17:00 ET reset**, said once; Auto still ends with the trading day.
- **The day's loss stop** (answers 31): a plan's optional `dayLossDollars`. Reached (the day at or below minus it,
  realized plus open), the account takes no new entry from any trader until 18:00 ET, and where the trader holds
  something there, its own flatten and a stand-down until the roll. The mirror of the 0.6.19 profit stop. A runner that
  sends none behaves as before; the account's own daily loss limit stays beside it.
- **The voice calls** (answers 30): `LongFilled`, `ShortFilled`, `StopFilled`, `TargetFilled`, `TargetOneFilled`,
  `TargetTwoFilled`, `PositionClosed` and `BreakEvenSet`, from `.wav` files in `voiceFolder` (default
  `Documents\NinjaTrader 8\sounds_voice4`). **Off unless `voice = on`.** Listen and play only: a queue of 8, one
  background thread, 5 s a call, NinjaTrader's thread never waits.
- **The order path** gains three listen-only lines (two in `ChartBridgeOrders.cs`, one in `ChartBridgeStrategies.cs`),
  pinned word for word in `test/nt8-record.test.js`; each entry it calls is off by default and catches everything.

Checked in `check/AgentHarness.cs` (`PropAccounts` lane rule part, `DayLoss`, `Voice`): 4461 checks pass. ChartBridge
0.6.22 is a recompile (`-InstallChartBridge`, then F5 while flat). The page is unchanged.

## chart 1.53.0 (2026-11-13): Sim lanes on Legion, and the trader desk no longer sits on "Connecting" (page only, no F5)

HOME's evening test of 2026-11-12 stopped on both (FROM_HOME_2026-11-12_evening_plumbing.md); the research is in
FROM_BUILD4_2026-11-13_lanes_research.md. Rule 12 for the gate change (what Legion lets through to an account change).

- **Sim and prop may share a lane** (Anthony 2026-11-13: "I dont see any downside to sim and prop sharing a lane"):
  Legion's gate (`AgentCore.lgGroupWhy`, `LG_GROUP_KINDS`) now takes a group of Sim accounts only, as well as prop and
  prop plus Sim. A group that holds your personal account, or an account the page cannot tell, is still refused, and a
  single Sim account still belongs to Praetorian. A trader on a Sim-only group is no longer "no home"; one on a group
  that holds your personal account keeps those words. Praetorian still takes no group; its words now say "groups are
  on Legion".
- **Every lane says what it trades** in big plain words: SIM, PROP or PROP + SIM (`lanes()` `kindText`).
- **A part that listens late is handed the latest state** (live/accounts.js `listen`): the feed keeps the last
  `hello`, `trading`, `accounts`, `groups`, `copier`, `agentStandDowns`, `bot` and each trader's last `agent` on the
  connection, and hands them to a part that starts listening after they came, on the next tick, never over a newer one
  it has heard since, never after a drop. Root cause of the Traders fold's Agents and Bot tabs sitting on "Connecting
  to ChartBridge...": Legion mounts its desk when the fold first opens, after `hello` and `trading` have gone by, and
  the desks learn that ChartBridge is there only from them. The fleet smoke now opens the fold late and checks it.
- The lane's reason for no trader says where a group is given now (Legion's Traders section; New group on the
  Multi-Account panel), not the Agent tab and Settings.

## chart 1.52.3 (2026-11-13): each lane card names the files not offered and why (page only, no F5)

- **Legion's lane cards** (`FleetCore.waitingChoices`, live/fleet.js): under the pick list, one line names the roster
  files the list does not offer because they do not run live, each with its card's own `why_not`, at most five and then
  how many more (the Roster says why). A sweep build reads "runs live after 10 matching nights (n so far)" there until
  its roster card says it runs live (the coordinator's answers of 2026-11-13, 02:00 UTC). The pick list is unchanged:
  it still offers only what runs live. Display only.

## chart 1.52.2 (2026-11-13): Flatten and turn off refuses a flatten it cannot tie to a seat; two lane shapes not known (page only, no F5)

Rule 12 (orders): N1. Answers B4-9 and the stack's final review (N1 to N4), opened under the 2026-11-13 freeze.

- **N1 (defensive):** "Flatten and turn off" for a trader whose message has a seats list where no seat the page can read
  holds his trade, while his `position` says he holds one, sends nothing: "Which account holds his trade is not known:
  nothing was sent. Flatten in NinjaTrader, then press Off." Its question says the seats do not say on which account
  (`AgentHelper.seatsUnclear`). The desk's own Flatten by his account is refused while his message has a seats list.
- **N2 (test):** the lane's own trader's accounts outside its group (a seat left over) are held by a test.
- **N3:** a lane whose group came without its `members`, or another group trader whose seats are missing or empty, is
  not known, so the lane is not armed (as groupLock reads the same shapes).
- **N4 (words):** a group trader's seat on a lane's account is "a seat" (it may be a leftover one); "Cannot tell its
  accounts (the page reads EVAL-A, not the rest)".

## chart 1.52.1 (2026-11-12): Legion Setup's Traders fold, Legion's trader desk mounted (page only, no F5)

- **Legion Setup's Traders fold (build answers B4-1, section 3):** one mount of builder 4's Legion trader desk
  (chart-engine 103, `live/legion-desk.js`) in a folded section under the lanes, closed by default, handed the page's
  own feed (the desk puts Legion's gate round it). Mounted the first time it is opened, then told it is shown or hidden
  with the fold (it counts as shown only then: no "seen", no polling while shut), and taken down when the tab closes and
  on destroy. Until the desk is on the page, the fold says where it will show. It merges together with 102 and 103; the
  page loads `live/legion-desk.js` and the install copies it (`nt8/install-files.json`).
- **A trader's accounts are its account and every seat it has** (`FleetCore.traderAccounts`, builder 4's note on 103's
  review): a seat left over after a move counts in what Kill all and Armed say; a trader whose account fields the page
  cannot read is "cannot tell", and a lane of it is never armable (`FleetCore.accountsReadable`).
- **With 103 merged in:** the page loads `live/legion-desk.js` (after agent.js) and the install copies it. Two lines of
  the Colosseum's tests follow what is merged now: an account of `''` is "the page cannot tell yet", never None (answers
  28, R4-1, the gates' own reader); builder 1's two box tokens are defined in `workspace.css` since 97 merged.
- **Answers 27 and 34:** the Live sub-page tells the desk it is hidden, and Setup shows it again (104-A); the line
  beside Kill all names a trader in Auto whose accounts the page cannot read (104-B); a one-account trader with a prop
  seat left over is said as such, not "a group", Armed's reasons say Kill all will NOT stop a trader on the personal
  account and a prop one, and a trader's row lists every account (104-D); one rule with the gates' reader,
  `AgentCore.gateAccounts`, held by one test of the same shapes, a missing `account` key now "cannot tell" (104-E); a
  trader in any mode the page cannot read locks the lanes (A33-1), with its own words (`NOT_READABLE`, A33-2); a test
  that the page loads the desk and the install copies it (104-C).
- **Answers B4-8 (rule 12):** no lane is armed while any other trader is on, or may be on, one of its accounts (its
  group's members and every account of its own trader), in any mode: a trader the page cannot read, a trader on one of
  them as its own account, or with a seat of its own group or a seat left over on one. The reason names the trader and
  the place, never the account (F2). A trader whose accounts the page cannot read shows "Cannot tell its accounts" on
  its row, never None or only the seats it can read (F1), and Armed's reason for one in Auto outside the lanes says the
  page cannot read its accounts (F4).

## chart 1.52.0 (2026-11-12): Legion's trader desk, the Agent and Bot desks behind Praetorian's gate turned round (page only, no F5)

Rule 12. The review of Praetorian (chart-engine 102, F5) found that, once the Agent and Bot desks are behind Praetorian's
gate, everything they did for prop traders, groups and the bot on a prop account had no home on the page. The decision
(reuse first): the same two desks, mounted a second time for Legion. No control is written again.

- **Legion's trader desk** (`live/legion-desk.js`, `LegionDesk.mount(el, o)`): the Agent desk and the Bot desk with a
  two-way switch (Agents, Bot) and one line on what it reaches. Builder 1 places it once, folded, in Legion Setup; this
  release adds the file and its tests only, nothing on the page loads it yet.
- **The gate turned round** (`AgentCore.legionGate`, `legionLink`, `live/agent-core.js`): kill switch ON, a trader's
  Shadow and the two acknowledgements for anyone ChartBridge has described; any other agent or bot message only for a
  trader on a prop account, on a group whose seats are prop (or prop and Sim), or on None, and the bot on a prop account
  or None; an account change only to a prop account, such a group, or None; a group's Clear stand-down only for such a
  group. Refused by name: your personal account, Sim alone, a league seat, a group that holds your personal account, an
  account the page cannot tell, an undescribed trader, every other type. Prop needs ChartBridge 0.6.16's pick: with
  none, no account is prop. It hears `groups` too, and forgets everything on a drop. Praetorian and Legion never both
  pass the same message for a described trader except the stops and a trader on None (a test proves it).
- **A second copy on one page** (`live/agent.js`, `live/bot.js`): `keys: false` (the copilot keys never reach it) and,
  for the bot, `floating: false` (its proposal card stays inside the desk, placed after the desk is drawn). The desks'
  words name the tab they are on; their pickers offer groups only where the gate allows them
  (`AgentCore.prChoices` and `prBotChoices` take a name, a group test and the words; Praetorian passes none and is
  unchanged).
- **Embedded, not a pop-out** (the reviews of 103): `embedded: true` hides Pop out and leaves the page's own things alone
  (its top bar, the Bot tab's floating card, the corner line, the notes and the alert band). The copy counts as shown only
  while `LegionDesk.show(true)` says so (builder 1's fold and Legion's tab call it; it starts closed), and a proposal is
  acknowledged (`agentSeen`, `botSeen`) only while its card is really on screen: a closed fold acknowledges nothing.
  `keyPrefix` gives it its own browser keys (`legion-...`), so a reload never mixes the two copies; `destroy()` takes the
  gate off the feed.
- **What a trader is on** (both gates): every account counts, its own and every seat, a group's or a leftover one; a shape
  the page cannot read is refused (only the stops go). A group trader is judged by the group as last heard too, so a group
  that now holds your personal account is refused at once, before ChartBridge moves his seats; a group with no seats now
  is not None.
- **No home** (the coordinator's decision): a trader whose accounts fit neither desk (a group that holds your personal
  account or is Sim only, a mix of kinds, an account the page cannot tell) says so on both desks, in the same words ("no
  home: ...; stop it, then fix its account or group"). Either desk sends it the stops, and moves it to None only while
  ChartBridge says it is flat (no position, no working order, no seat holding one); its picker offers None only.
- **A move goes in Shadow** (the coordinator's decision: None is shared by both desks and a mode must not travel): an
  account or group change for a trader or the bot not in Shadow is never sent as it is. The link sends Shadow first (a
  stop), and the change, with keepMode Shadow, only once ChartBridge's own message shows Shadow (forgotten after 10 s or
  on a drop). The LIVE question names Shadow; Auto or Copilot is set again on the desk the trader now belongs to. This
  holds on Praetorian too.
- **Round 2 of the review:** a move the link kept until Shadow and then could not make (refused once Shadow shows, or
  Shadow not shown within 10 s) is said on the desk ("The move was not made: <why>; <trader> stays in Shadow"), never
  silent; every move the link posts keeps Shadow; a seat must say it owns nothing for a trader to count as flat; a group
  trader whose group the page cannot tell yet says "no home yet", never "set up from Praetorian"; the bot's account and a
  trader's missing account key follow "only null is None" on Legion too; a leftover position is stops only on both desks;
  "on screen" counts visibility and opacity, and the agent card must be in view like the bot's; the desks' live charts
  keep their view under Legion's own prefix.
- **Round 3:** "in view" (both desks, the cards' acknowledgement and the copilot keys) is measured from the window's top
  edge or the top bar, whichever is lower, so a card scrolled up past the window no longer counts as in view (a smoke step
  scrolls the agent card away: no agentSeen); a leftover seat is flattened from Legion's desk too (a smoke step).
- **The board on Legion:** Assign hero, a group trader's Start in Shadow and a group's Clear stand-down work there; for a
  group Legion refuses, Assign hero and Clear stand-down are held back up front with the reason. The words no longer say
  Legion's trader desk is "being built".
- **Tests:** `test/legion-desk.test.js` (the gate as Praetorian's is tested; the shapes, a changing group, no home and the
  flat move, the move in Shadow and the reviewer's sequence; deliberate breaks, each caught);
  `test/legion-desk-smoke.mjs` (`npm run smoke:legion-desk`, 37 checks: both copies on one page, a prop and a personal
  trader each way, forced controls, the picker, the bot's card, the copilot key, the fold and the acknowledgements, the
  bot's Shadow and hold-back on each desk, a move in Shadow); `test/agent-board-smoke.mjs` runs the board's flows on
  Legion's desk (`test/legion-desk-page.html`, a test page until builder 1's mount is in).

## chart 1.51.0 (2026-11-12): Praetorian, the Agent tab and the Bot tab as one tab for the personal account (page only, no F5)

Anthony's direction of 2026-11-11: "The bot and agent tabs ... should be rolled into ... a way to trade any of these bots
or agents we are training, on the personal account ... They already have all the rules and safety's built in, so there's
no need to trash then, but they dont need 2 tabs, they can be one, and focused on the personal (not prop business)
accounts". The name is his: "Praetorian is good". Rule 12: this changes what the Agent and Bot desks can send. The map is
`docs/COLOSSEUM_PRAETORIAN_reuse_map.md`.

- **One tab, both desks as they were** (`live/index.html`, `live/workspace.js`, `live/agent.css`): Praetorian in the top
  tabs, its two sides the Agent desk's and the Bot desk's own buttons (their listeners, their states and the Bot's red
  alert kept, so an alert is never behind a closed tab). Praetorian opens the side used last (kept in this browser); its
  title says whether a personal account is picked. No head row of its own: the Agent desk's Layout 5 needs the height
  (test/agent-l5-smoke.mjs). Every rule and safety of both desks is the same code:
  Auto's and a release's second click, the LIVE question, Accept sending only the proposal's id, tighten-only rails, R3.
- **The gate** (`AgentCore.praetorianGate`, `live/agent-core.js`): both desks are handed a connection that posts only what
  the gate passes, built in one place (`AgentCore.praetorianLink`, frozen, no send or sendOrder) for the page and for both
  pop-out windows (`agent.html`, `bot.html`, which are Praetorian too). A kill switch ON always goes (it only stops a
  trader), and so does a trader's or the bot's Shadow (`agentMode` or `botMode` to exactly `shadow`: it places nothing
  new, so "Flatten and turn off" works on a prop trader, and the bot's Shadow button stays offered when the bot is held
  back); the two acknowledgements go; any other agent or bot message goes only for a trader (or
  the bot) on your personal account (ChartBridge 0.6.16's own flag, read by `FleetCore.kindOf`), a Sim account or None,
  and an account change only to one of those. Refused by name: a group (the prop business), a prop
  account, a live account the page cannot tell, a trader ChartBridge has not described yet, and every other message type.
  The gate hears ChartBridge before the desks and forgets everything when the connection drops.
- **Every account a trader is on counts** (`AgentCore.gateAccounts`, the review of 103): its account and every seat it
  has, a group's or a leftover one (ChartBridge keeps a seat that still holds its trade when a trader goes to None). A
  shape the page cannot read (an account that is not null or a name, a group that is not an object, a seat without an
  account) is "the page cannot tell": only the stops go. Only null is None: a missing account key, for a trader or the
  bot, is "the page cannot tell" too. A trader on None that still has a seat (a leftover position) is no one's: only the
  stops go, with "a leftover position on <kind>: stop and flatten it first"; Off then asks, and "Flatten and turn off"
  sends Shadow and the page's Flatten for that seat only, as for a group's seats (`live/agent-helper.js`).
  Any trader whose seats list holds his trade goes by those seats, whatever his own account says (ChartBridge fills his
  position from that seat without naming the account), so his own account is never flattened for a trade held elsewhere.
- **Held back on screen, said in one line:** a trader on a prop account, a group or an account the page cannot tell shows
  all its readings; its modes, Change account, Change the rules, the helper's On and Auto-On time, and its kill switch's
  release are off, with "On Praetorian this trader can only be stopped (Kill switch, Off)" and why: "it is set up from
  Legion's trader desk". Its Kill switch ON, Off and "Flatten and turn off" stay. The bot the same. The
  board's Assign hero and a group's Clear stand-down are held back (groups are the prop business). The helper's On, its
  Auto-On time and the board's Start (calls to the PC helper, not ChartBridge messages) are guarded in the desk, and Start
  and Assign check again right before the helper's On, after the wait for Shadow.
- **The pickers** (`AgentCore.prChoices`, `prBotChoices`): your personal account, Sim and None offered; a prop account or
  one the page cannot tell listed with "not on Praetorian"; a group never offered. Never a choice the desk did not offer.
- **Said as it is:** a message the gate refuses is never reported as "not signed in": each desk shows the gate's reason.
- **Where the prop controls go:** a prop trader's release, rules, account and Copilot answers, Assign hero, Clear
  stand-down and the bot on a prop account are set up from Legion's trader desk (the next pull request: these same desks
  behind the gate turned round). Until it is in, they are not on the page; nobody has prop accounts on it today.
- **Unchanged:** `?tab=agent` and `?tab=bot`
  open Praetorian on that side, `?tab=praetorian` on the side used last; the hotkey note names Praetorian, and Accept
  still answers only under the tab that shows its proposal.
- **To confirm with Anthony:** Sim accounts are offered on Praetorian (they never reach a prop account, and the Agent and
  Bot tabs are where a trader is tried on Sim); a trader on a group of Sim accounts is held back like any group.

## chart 1.50.0 (2026-11-12): the top tabs and the Colosseum (page only, no F5)

Anthony's direction of 2026-11-11 (the loop, amendment 1, section 5): four top tabs, Chart, Legion, Colosseum and
Praetorian, and the League tab becomes the Colosseum, research on the live market. The map of what each part reuses is
`docs/COLOSSEUM_PRAETORIAN_reuse_map.md`. Praetorian (the Agent and Bot tabs as one, for the personal account) comes in
its own release; until then the Agent and Bot buttons stay in the top bar after the row, unchanged.

- **The top tabs** (`live/index.html`, `live/workspace.js`, `live/workspace.css`): each tab's own button, with its own
  listener and its own rule for when it is offered, moved into one row in Anthony's order: Chart, Legion, Colosseum.
  Chart is new and small: it is pressed while no tab covers the grid (it reads the tabs' own body classes, so a tab
  opened or closed any way moves it) and a click closes whichever tab is open. The row shows only while another tab
  is offered (alone, Chart would take the top bar's room from the status line and its clock warning at 1366 px). The
  chosen look's pills, the open one in gold, and the Agent and Bot buttons at the same tighter padding. Nothing animates.
- **The Colosseum** (`live/league.js`, `live/league.css`): the League tab, renamed, with everything it showed (the
  shadow league's chart and marks, the seats' day, the spend, the week and month table, the decision log, a past day).
  Its name in the title font, gold, with what the tab is in one line: "Nothing here sends an order or changes a
  trader's mode."
- **The watch** (new, small): ChartBridge's own traders that are in Shadow now (`FleetCore.traders`, read only), each
  with its build, what it is doing and what it is on. Which bots the loop is watching, and their score against the
  bar, is not built yet (the loop's step 3), and the box says so; nothing is shown in its place. A trader in Auto or
  Copilot is not listed, and one whose mode is not known is not guessed at.
- **Nothing on the Colosseum can send.** The view is handed `{ listen }` and nothing else (frozen): no post, no send,
  no sendOrder. A test checks the object's keys and that `league.js` calls no post; the smoke checks nothing was sent.
- **Old links:** `?tab=league` (and `&day=`, The Desk's Agent Stats links) opens the Colosseum on that day; the address
  then reads `?tab=colosseum`. The hotkey note names the Colosseum tab.
## chart 1.49.0 (2026-11-12): Legion Live, assembled from the page's own parts (page only, no F5)

In plain words: Legion's Live page shows the day: four numbers on top, one chart with each lane's fills on it, each lane's
trader, and the prop accounts as the Accounts tab shows them. Kill all and Armed stay exactly where they are on Setup.

- **The four tiles** (`FleetCore.liveTiles`): today on every prop account, on the eval lane and on the funded lane, each
  ChartBridge's own realized plus open (`pnlToday`); one account with no number makes the sum "not known" (never a sum of
  the rest). The business so far needs The Desk (the payouts and the fees), which Legion does not read yet: the tile says
  "not built yet".
- **Today on one chart:** a real chart, mounted the way the League tab mounts its own (no toolbar, no ticket: it takes no
  orders), with each lane's fills drawn by the League tab's overlay (`LeagueOverlay.attach`, its generic marks since
  1.47.0): a circle where a fill opens or adds, a diamond where one reduces or closes, E in eval blue and F in funded gold
  (`FleetCore.laneMarks`, from ChartBridge's `exec` and `execs` on the lane's accounts since 18:00 New York). Stop and
  target lines are not drawn: the page does not hold a lane's planned stop.
- **By trader** (`FleetCore.traderDays`): each lane's trader, its mode, today, ChartBridge's count of its trades today, in a
  trade or flat; not said is "not known". The live record against its test comes from The Desk and says "not enough data
  yet" until Legion reads it.
- **Accounts live:** the Accounts tab's own rows (`workspace.accountRows`, the rows-only mount of 1.47.0), the prop
  accounts only, one section a group, read only. Legion's own Prop accounts table is drawn only where the page has no
  Accounts part (accounts.js not served).
- The chart and the rows are mounted only while Live is open, and taken down on Setup and when the tab closes.

## chart 1.48.1 (2026-11-12): each Legion lane says what the PC helper says of its runner (page only, no F5)

In plain words: Bot-Lab's PC helper now keeps each lane's runner going by itself (Bot-Lab B4), and each lane on Legion says
whether it runs, why not, and how often it stopped today.

- **One line a lane** (`FleetCore.laneRunner`): "Its runner runs.", "Its runner is not running: <the helper's reason>.", and
  "It stopped n times this session (last: <reason>)." when it has. Not known is said as not known: the helper not
  answering, the page not unlocked with the PIN, or the helper keeping no runner for that trader ("lanes" in its
  helper.json); a helper that runs the trader as the other lane says so.
- **A read only.** The page hands Legion the helper client's status call (`helperStatus`), never the client, so On and
  Off cannot be reached from the tab (the helper refuses both for a lane's trader anyway). It is read every 3 s while the
  tab is open and not at all while it is shut.
- Armed is unchanged: it changes the traders' modes on ChartBridge; it does not start or stop a program.

## chart 1.48.0 (2026-11-12): Legion Setup, assembled from the page's own panels (page only, no F5)

In plain words: the Legion tab gets two pages, Setup and Live, and Setup is laid out as the approved picture, built from what
the page already has. Kill all and Armed keep their place and their rules.

- **Setup and Live.** A two-way switch under the title (`.ws-seg`, the page's own). Kill all and Armed are in the same head
  on both pages. Live keeps the prop accounts table until Legion Live replaces it.
- **Market now** says it is not built yet: the zone comes from Bot-Lab's plain-code labeler once it exists.
- **Today: the two lanes.** Each lane holds the Multi-Account panel itself, mounted by the page on the lane's group (one
  fixed group, the narrow feed of 1.47.0, the lane's lock): its chips, its bench, a drag or a click in or out, and its join
  question. Nothing here is a copy. Beside it: the lane's trader, its mode, Ready or why not, the pick list, and the picked
  bot's card (its readable name, BOT or LINEUP, its risk a trade, what it is doing, today on the lane's accounts). One file
  a lane; a second bot on a lane comes as a lineup file.
- **The roster, one line a family.** A bot's family is its run's family; a lineup is a family of its own. Each setting is
  one row: its readable name (the whole file name, the family capitalised), its risk, ONE profit per $1 with its range and
  the file's word against no edge, its eval pass, its standing, in-sample and its try, and Details as before. Filters:
  "Good for evals" and "Good for funded" show what runs live and the file itself marks above no edge for that stage,
  sorted by eval pass or by dollars paid per funded account; no threshold is set on the page. "Fits now" waits for
  Market now and says so. All, and Find.
- **Other connections**, folded: the traders on no lane. A trader on a lane shows on its lane.
- **The look:** raised boxes on the two box tokens, titles in Cinzel and gold with a short gold rule, pills; eval steel blue,
  funded gold, BOT grey, AGENT cyan, the word always with the colour. The Setup and Live switch sits on its own row so the
  head row holds only the title and Kill all's buttons: Yes is never drawn where Kill all was, at any width.

Checked: `test/fleet.test.js` (31), `npm run smoke:fleet` (152), `npm run smoke:lanes` (25, with Legion's eval lane
holding the real Multi-Account panel in the page and a move from it sending `memberBench` only).
- **94's re-review in Legion Setup:** each lane's lock, and the other lane's, is "not known" until the traders have
  settled after sign-in, the same wait as Armed, so a second trader on a lane not heard yet never reads as a free lane.
- **Answers 25 for Legion Setup:** the lane locks wait for ChartBridge's end of the sign-in replay as Armed does, and
  are not known while signed out (S1). Another group's lock covers every trader heard on that group, not only one
  lane's own: a doubled lane's second group and a group of no Type are locked while a trader on them is not in Shadow
  or holds something (`FleetCore.groupLock`, S2).
- **Answers 26 for Legion Setup:** a group's lock also counts a trader seated directly on one of its accounts (its
  account, its group's seats or a seat left over, `FleetCore.traderAccounts`, which now counts all of them), and a group
  ChartBridge does not list with its members is "not known", locked (R3-4). Tests that the settle counts from the first
  trader and that the tab redraws by itself when it runs out (R3-1, R3-2).
- **Answers 28 for Legion Setup:** any heard trader whose accounts the page cannot read makes every group's lock "not
  known" (`FleetCore.accountsReadable`, R4-1); a trader seated on one of a group's accounts locks it in any mode,
  Shadow and flat included (R4-2); the narrow feed finds an account's group ignoring letter case, as ChartBridge does
  (R4-4).
- **Answers 33 for Legion Setup:** a heard trader the page cannot read makes the lane's own lock "not known" too, not only
  the other groups' (A28-1); when two groups list a name in different letter case, the account's group is not known and
  the move is refused (A28-2).

## chart 1.47.0 (2026-11-12): three shared panels made ready for Legion (page only, no F5)

In plain words: nothing on screen changes. Three panels the page already has learn to be shown a second time, so Legion
can be assembled from them instead of drawing its own copies (build answers 17 and 18; `docs/LEGION_reuse_map.md`).

- **The Multi-Account panel, more than once.** The page can mount it outside the grid (`mountLanePanel`), in the same
  redraw loop as the grid's panel. Proven in a browser: three mounts, two on one group and one on another, each keeps
  its own group, one move redraws both mounts of that group and leaves the other alone.
- **One fixed group, a narrow feed and a lock (rule 12).** Mounted with `group`, the panel shows that one group and
  nothing that changes a group: no group list, no Copier, no Group settings, no New group, the risk read only. It is
  handed `FleetCore.laneFeed` in place of the page's feed: it can send `memberBench` and `accountGroup` and nothing
  else, and every other send is refused by name. `FleetCore.laneLock` keeps every account where it is while the lane's
  trader is in Auto, is not in Shadow, holds a position or a working entry, or the lane has two traders; the feed
  checks it again at each send. ChartBridge itself does not refuse these moves by the trader's state today, so this is
  the page's rule until ChartBridge has it (a design note for its next change).
- **The Account page's rows, for a filter.** `AccountsPage.mount` takes `rows: { filter }`: the Accounts tab's own rows
  and sections for the accounts the filter passes, read only. One path still draws a row.
- **The League overlay, for any trader.** `LeagueOverlay.attach` also draws a list of entries, exits, stops and targets
  handed to it, each with a colour and a letter, checked before it is drawn. A league day is drawn exactly as before.
- **Two tokens** for the chosen look's raised box: `--ws-box-radius` (18px) and `--ws-box-shadow`.

Checked: `npm run smoke:lanes` (23 checks in a browser), `test/fleet.test.js` (30 tests; 9 breaks of the feed and the
lock, all caught), `npm run smoke:multi-account` (51), the accounts smoke (106) and the League smoke unchanged.

- **The review's fixes (rule 12):** not known is locked (`laneLock(lane, heard)`: before ChartBridge's groups and traders
  are heard on this connection every move is refused, "Not known yet"; a lock function that is missing, throws or answers
  anything but text refuses, on the feed and in the panel alike); the narrow feed is bound to its lane
  (`laneFeed(feed, locked, groupId, otherLocked)`: a join only into the lane's group, a removal or a bench move only for its
  member, and taking an account from another group asks that group's lock too); `workspace.lanePanel` mounts a panel only
  with a group and a lock (the whole-feed mount is the two-mounts proof's alone); the panel shows the feed it holds (a test
  checks it is the narrow one by identity); the rows-only mount gets a feed that reads and sends nothing; the ChartBridge gap
  is on the backlog beside N12.
- **Answers 25, N-b (K16):** a unit test holds that the Account page's rows-only feed passes only the reading functions
  F8 names and answers false for every other one without calling the page's feed (`test/readonly-feed.test.js`).

## chart 1.46.0 (2026-11-12): Legion: the two lanes, the pick and the one Armed switch (page only, no F5)

In plain words: the Legion tab can now choose which bot each lane runs and switch the lanes on and off. It needs
ChartBridge 0.6.21 for that and says so with an older one. Nothing changes on the chart or for hand trading. Build answers
7 part D2, the first half; moving an account between lanes by drag and drop is the second half and is not in this
release.

- **Lanes.** Two at most: the eval lane and the funded lane. A lane is a trader whose account is a group, and the
  group's Type (eval or funded) says which lane it is. Each lane shows its trader, its mode, the accounts in its group,
  the bot picked for it, what the trader is doing, and, when it cannot be armed, the one reason why (no bot picked,
  the kill switch, a stand-down, a picked file that is gone or does not run live, no account, Market entry off in its
  rules, an older ChartBridge). No trader on a group of that Type, or two of them: the lane says what to set up, once,
  on the Agent tab and in Settings.
- **The pick.** One list a lane: None and every roster file that runs live. A choice is sent to ChartBridge
  (`agentPick`), which keeps it; the list shows ChartBridge's pick, never the tab's own guess, so a refusal puts it
  back and is said. Locked while the lane is in Auto or the trader holds something.
- **One Armed switch for both lanes**, in the head that stays in sight, under Kill all. On: every lane that is ready
  goes to Auto. It asks first, in the page, saying what each lane will do; Yes takes a real click only, not in the
  first 600 ms and not after 8 seconds (Kill all's rules). Off: every lane's trader goes to Shadow at one click or
  key, with no question. Off closes no position: Kill all does.
- **ChartBridge is the truth.** The switch keeps no state. It reads each trader's mode from ChartBridge, so a mode
  changed on the Agent tab, by Kill all, or by the 17:00 New York reset shows on Legion at once. When the lanes
  differ it reads "Armed: PARTLY", says which lane is where, and a click switches everything off.
- **Three messages and no other.** The tab's connection passes `agentKillAllProp`, `agentPick` and `agentMode` (to
  Auto or to Shadow), each with exactly its keys (`FleetCore.maySend`, which `workspace.js` puts in front of the
  connection). No kill switch, no account or rules change, no order.
- From the review backlog: the lanes, the traders and the prop accounts are above the roster (PROP 4); before the
  first `accounts` message the tab says "not heard yet", and that alone never holds Kill all back (PROP 5); Escape
  cancels a question wherever the focus is while the tab is open.
- Not in this release, and said on the tab: drag and drop of an account into or out of a lane (today: the Accounts
  tab), starting the runner's program with Armed (the helper), each bot's own state from the runner. N12 (the day
  stop mark as ChartBridge works it out) needs ChartBridge to send it and stays in the backlog.

- **The review of 94.** Armed is offered only when Kill all is (one function decides both). Until the page has heard
  ChartBridge it reads "Armed: not known" and does nothing. A lane in Copilot, or a trader in Auto on a prop account outside
  the lanes, reads "Armed: PARTLY" with its name, and one click sends it to Shadow. An account on its group's bench is not a
  lane's account. A lane's trading accounts must each be prop or Sim (said as such), never one ChartBridge has not said.
  Auto is asked for as the Agent tab would (AgentCore's modeMsg, and modesAllowed with groupTradable), and names the pick
  and its file's sha256 (ChartBridge 0.6.21's rule). The 17:00 reset's daily None is said plainly. The day stop mark says it
  is the page's own working. The Armed row sits straight under the head row; each lane is drawn on its own; a pick is sent
  only from the list's own files; the gate is captured once from a frozen FleetCore.

Checked in `test/fleet.test.js` (28 tests) and `npm run smoke:fleet` (140 checks in a browser: a double click
anywhere on the switch arms nothing at four widths; a press, messages and a release still count on the switch and on
Yes; a key or a scripted click never arms). `docs/LEGION_and_the_old_tabs.md` lists every control and reading on the
Agent tab and the Bot tab and whether Legion carries it (for Anthony; nothing is removed).

- **The second round of the review's fixes (rule 12):** Armed sits at the top of its row, so it never moves when the
  words beside it grow (a smoke check at 320, 390, 700 and 1440 px); a lane with any trader not said to be in Shadow
  (a doubled lane in Copilot included) reads PARTLY, never "off"; every trader in Auto outside the lanes reads PARTLY,
  whatever its account but the personal one, named with what it is on and whether Kill all reaches it; "not known"
  lasts until the traders have settled after sign-in, not the first one; the bench is the Multi-Account panel's own
  rule when that file is loaded; a Sim-only lane says Kill all does not reach it and a mixed lane how many are Sim; the
  gate refuses a bare Auto (Legion arms only a lane with a pick); without the page's mode rules Armed says it cannot
  switch from here.
- **The review of 94's fixes (answers 25):** the traders count as heard only when ChartBridge's end of the sign-in
  replay (agentStandDowns, sent right after it) has come for the latest sign-in AND 1.5 s have passed since its first
  trader, so a trader replayed late never reads as no trader; a sign-in or sign-out (not ChartBridge's trading message
  sent again on a checkmark change) and a dropped connection start again, and nothing is heard while signed out (S1).
  Armed has one width in every state, so neither edge moves (N-c).

## ChartBridge 0.6.21 and chart 1.45.1 (2026-11-12): the pick, the day's profit side for the runner, the roster reader tightened

In plain words: nothing changes on the chart or for hand trading. On the wire one thing changes for every trader that runs
today: each `accountState` gains two keys, `profitToday` and `profitWhy` (a runner that checks the keys in order must know
them). ChartBridge learns three things the lanes on the Legion tab and the spec runner need. Build answers 7 part D2
(the ChartBridge half) and the review backlog of build answers 11.

- **The pick.** Each trader slot can hold the name of one roster file: the bot or the lineup its runner runs. It is set
  from the page (`agentPick`, a file name `GET /roster` serves, or `null` for none), saved in `agent-<id>-pick.txt`, and
  sent to the runner in `welcome` and to the pages in `agent`. It stays until it is changed (a restart and the 17:00
  reset keep it). It is **refused while the trader is in Auto, or holds a position, a working entry or a proposal**, so
  what a runner trades never changes under it. A trader can never send it itself. ChartBridge keeps the name and
  nothing else: it reads no rule from the file and decides nothing from it.
- **The day's profit side reaches the runner.** `accountState` gains `profitToday` and `profitWhy`: the day's number as
  the day's profit stop already reads it (after a late start, the LARGER realized figure; `pnlToday` keeps the smaller,
  right for a loss limit). The runner sizes a funded account from the day's start and stops an eval at its day mark
  from this side, so a ChartBridge started mid-session can no longer make it size too large (Bot-Lab's review of 144,
  S1; the same root as F6 here).
- **The roster reader, tightened** (the review of 91):
  - D1: a roster file is an object whose **top-level** `format` is one of the two. The words in a nested object, a
    list or a string no longer make one.
  - D3: `rosterFolder` is a full path on a drive letter and nothing else: `C:roster`, `\roster` and a network share
    are refused.
  - D4: one cap of 2 MB for a whole answer; a file that would pass it is listed with why, not served.
  - D2, said in PROTOCOL: a hard link in the folder is served and a parent folder that is a link is followed; each
    needs write access to the folder.
- **The review of 93:** a cleared pick (None) always removes its file, also one that could not be read, and a pick file
  that cannot be opened at a start is tried four times and then means no pick, said; Auto is bound to the pick it was armed
  with: `agentMode` auto names the pick and its roster file's sha256 (a trader with a pick), the saved Auto keeps both, and
  a restart restores Auto only for the same pick and the same file; the roster file is read outside the placement gate with
  a 2 s limit, so the kill switch and Kill all never wait on it; `GET /roster` gives each file's sha256.
- No order path file changes. `ChartBridgeGroups.cs` gains two lines, both in the `accountState` message.

Checked in `check/AgentHarness.cs` (`Pick`) and `check/BotHarness.cs` (`Http`). ChartBridge 0.6.21 is a recompile
(`-InstallChartBridge`, then F5 while flat). The page is unchanged.

## chart 1.45.0 (2026-11-11): the Legion tab: the roster, the traders, the prop accounts and Kill all (page only, no F5)

In plain words: a new Legion button in the top bar opens one screen for the Prop Business (the name is Anthony's,
2026-11-11). Nothing changes for hand trading, and the Agent, Bot and League tabs are all still there: this tab replaces
none of them. Build answers 7, part D1.

- **The roster.** Every bot and every lineup the Lab has built a roster file for, read from this PC by ChartBridge 0.6.20
  (`GET /roster`). **One line each** (Anthony 2026-11-11: the detail "should be there, but expandable when needed"): the
  name, whether the runner can run it live, **"In-sample, not confirmed"** with its try count, and its profit for eval
  and for funded, each named "per $1" and marked above or not above no edge. **Details** on a line opens the rest: why it does not run
  live, its file, the run its numbers come from, and for the eval stage and the funded stage: the
  playbook it sizes with (risk a trade, the day's loss stop and profit stop, trades a day, the payout mark), its profit
  per $1 with its range, and beside it what the same trades would show with no edge. A number is marked "Above no edge"
  only when the file says so. A lineup lists its bots in order with what each took and skipped. A file made with `--quick`
  is marked "Quick look: never traded" and never reads as running live. The run's own verdict is labelled as that, and no
  card can say "confirmed". Roster numbers are never green or red: they are not a P&L.
- **A file is shown whole or not at all.** Only `null` means "none": a value of the wrong kind (the text "800", a 0, a key
  left out, a share outside 0 to 1, a range upside down) sends the file to the "not shown" list with why, as do two files
  that name one bot and a bot twice in a lineup. With no roster folder set on the PC, an older ChartBridge, a page not
  opened as localhost, a folder that cannot be read, an answer that is not JSON or does not come in 10 seconds, the tab
  says which.
- **Kill all: flatten and stop.** One button for every trader on a prop account: its position there is closed whole (a
  contract added by hand on that account and contract included), its kill switch goes on and it drops to Shadow
  (ChartBridge does the work). Your personal account, a trader on Sim accounts only, the bot and the copier are never
  touched. It asks first, on the page:
  - **A double click sends nothing.** Cancel takes the button's own place and Yes sits to its left, where nothing was; no
    answer is taken for the first 600 ms. A click on Yes inside that moment leaves the question up and the tab says "Too
    soon". From 600 ms on a real click on Yes counts, so clicking Yes again and again does get through.
  - **The alert banner never covers it.** While the tab is open the page's red alert banner sits at the bottom of the
    window, not over the tab's head. Kill all, Yes and Cancel keep their place whatever arrives or however long the line
    under the title grows.
  - **Always in sight.** The head of the tab stays at the top however far the tab is scrolled.
  - **A click is never lost.** The head of the tab (Kill all, Yes, Cancel, the lines under them) is built once and kept;
    messages from ChartBridge change its words only. Each part under it is redrawn by itself, the roster only when the
    roster changes.
  - **Yes takes a real click only** (Anthony 2026-11-11): never Enter, Space or a click made by a key, by the same one
    rule as the group entry's Send (`OrderTicket.realClick`). Cancel works from the keyboard, and Escape cancels.
  - **Yes counts for 8 seconds by the clock,** and everything is checked again at that moment (signed in, a personal
    account picked, connected).
  - **ChartBridge's answer stays on the tab,** with its time in front, until the next one. It is marked, large, when it
    holds "NOT STOPPED", "FAILED" or "could NOT". A Kill all that was sent and not answered in 5 seconds, or cut off by a
    lost connection, is said the same way: "look in NinjaTrader now".
  - **The tab's connection can post this one message and nothing else** (`workspace.js` hands it `listen` and a `post`
    that passes only `agentKillAllProp`).
- **The line beside the title** names every trader in Auto on prop accounts, and separately a trader in Auto on a group
  with your personal account in it (Kill all will NOT stop that one) and one on an account NinjaTrader does not list now
  (Kill all does stop it). It never says nobody is trading while one of those is.
- **Traders.** Each trader slot: its mode, its account and what kind it is, its window and flat time, what it is doing now,
  and why it is stood down. And its two entry switches, **Market entry** and **No target**, on or off. They are shown here
  and changed only on the Agent tab, by you.
- **Prop accounts.** Each account that is not your personal one: Eval or Funded (its group's Type), progress to the target,
  the cushion to the floor, today, and the day stop: how much of it is used, the mark, and whether it comes from the trader's
  plan or from the consistency rule. An account in no group, or in a group with no Type, says that the runner will size it 0.
- **Hotkeys while a tab covers the chart** (every tab: Legion, Agent, Bot, League; Anthony 2026-11-11). A hotkey that can
  open or add to a position does nothing and the top bar says so: Buy, Sell, and Buy or Sell with an entry-type modifier.
  **Close, Flatten all and Reject work as on the bare chart.** Accept works only on a tab that shows the proposal it
  answers, the Agent tab and the Bot tab, as before; it is off under Legion and League (Anthony 2026-11-12). B/E, Merge
  and a strategy's key are off under a tab until Anthony rules on them. With no tab open every hotkey is exactly as before.
- **Honest about what is missing.** Nothing on the tab is sample data. Not built yet, and said on the tab: the pick of which
  bots run today on the eval accounts and on the funded accounts, the one Armed slider, and each bot's own state from the
  runner. Until then nothing on this tab starts a bot, and the tab has no control but its four buttons.

The button shows with ChartBridge 0.6.17 or later; the roster needs 0.6.20. The tab sends one message, `agentKillAllProp`,
makes one request, `GET /roster` (when it opens, on a hello and on Read again: never on a timer), and builds no order.
New files `live/fleet.js` and `live/fleet.css` (the tab was drafted as "Fleet"; the file names keep the word);
`test/fleet.test.js`; `npm run smoke:fleet` (screenshots `test/out/fleet-*.png`) and `npm run smoke:tabkeys`. Review notes
that did not block are in `docs/BACKLOG_review.md`. The page starts as before when `accounts.js` is not served. ChartBridge stays 0.6.20; no recompile.

## ChartBridge 0.6.20 and chart 1.44.6 (2026-11-11): the roster, the Lab's files served read only

In plain words: nothing changes on the chart, for hand trading or for any trader. ChartBridge can now hand the chart page
the Lab's roster files (one small file of numbers for each bot and each lineup: the playbook it sizes with, its profit per
$1 and its no-edge range), so the Bots tab can show them. Build answers 7, part C2.

- **`rosterFolder`** in `config.txt` names the folder (Bot-Lab's `roster/` on this PC, filled by Bot-Lab's own install).
  None: nothing is served.
- **`GET /roster`**: every roster file in that folder, as it is, or why one is not served (not a plain name, a link, over
  256 KB, not valid JSON, not a roster file). Only by the localhost name; never a subfolder; at most 200 files; the
  folder's path is never sent or logged.
- ChartBridge decides nothing from the files. No order path file changes.

## ChartBridge 0.6.19 and chart 1.44.5 (2026-11-11): the day's profit stop, a dollar mark per account

**The fix round of the review of 90 and 88 (2026-11-11), in this release.** Each with a harness check that fails when the
fix is taken out.

- **S1:** an order resting by hand (or the bot's, or the copier's) on the account and contract no longer holds back the
  agent's own market close in a flatten that cancels only its own orders. Before, Kill all and the day's profit stop
  cancelled the agent's stop and target and never closed its position. The harness now counts the close from the calls
  made inside each part (the old check found an earlier part's close: a false pass), with two more cases: the hand order
  fills first (no close, never short), and it fills after the close (the hand's own position, nothing sent).
- **F3:** Kill all also stops an agent whose saved Auto waits with no seats (a restart while `groups.txt` cannot be read).
- **N1:** Kill all puts the kill switch and Shadow on first, then starts the flatten in its own try; a flatten that cannot
  be started is said loudly.
- **F4:** Auto keeps its trading day in memory and ends on every pass and every plan check once that day is over, so it
  never outlives 17:00 ET when the PC slept through the break and the reset never ran.
- **N4** (the coordinator's ruling): at 17:00 ET Auto ends for every agent on every kind of account (prop, personal, Sim,
  mixed group), flat or not.
- **F5:** once an account's day is seen at or over its mark (any pass, flat or not, or at a refusal) it is reached for the
  rest of the session, for every trader, saved in the day file (`#dayreached`); no later plan raises or clears it.
- **F6:** after a late start the profit stop counts the larger realized figure (the loss side keeps the smaller); a day's
  number not known is said once a session (N7). `ChartBridgeGroups.cs` gains only the two fields for this.
- **N6:** the stale words (the page's confirm row, the saved Auto file's header, comments, `orders.sh`, PROTOCOL).
- **F7, ruled by Anthony (2026-11-11):** "When the bot is trading the account, its the bots account for that day. I would
  never touch it." So Kill all and the day's profit stop close the trader's position on its account and contract whole, a
  contract added by hand included, and the status lines and PROTOCOL say so.

**The second round (the second look at 88, 2026-11-11).**

- **D1:** the reached latch survives a restart of ChartBridge (a new process): the day file's `#dayreached` lines fill the
  list every trader's plan check reads. The harness restart now starts that list empty, as a new process has it.
- **D2:** in the second after 18:00 ET, before the day start rolls, NinjaTrader's realized may still be yesterday's: the
  profit side is not known then and nothing is latched.
- **D3:** at the plan check the session's mark counts too (the smaller of it and the plan's own), so a plan naming a
  higher mark just before a pass is refused.
- **Kill all (the coordinator's ruling):** a group holding any prop account is stopped (a prop and a Sim account together
  was "Not touched"); only its prop accounts are flattened; the personal account is never touched.
- **The accepted race:** a hand order and the bot's close both fill: the status line says plainly the account is now
  short (or long) and why; nothing more is done (Anthony's ruling).
- **F6:** PROTOCOL says the larger figure can overstate the day after a late start that follows a loss. The groups files
  are pinned by their exact diff, not by stripping lines.
- Checks that fail for each break the review found passing: the latch never read back, not per session, kept by the
  roll; Auto ending at 17:59; Auto renewed by setting it again; the personal account not excepted; D2; D3; the words.

In plain words: nothing changes on the chart, and nothing changes for hand trading. A trader (a bot or an agent) now has a
hard stop on the day's profit on the account it trades, so one big day can never break a firm's consistency rule, and a
playbook's own day stop is kept by ChartBridge itself, not only by the runner (Anthony 2026-11-10, decision 8: "a hard daily
target stop at the consistency rule... we would never really want to go over that"; and 2026-11-11: nothing is typed by hand).

- **The mark** is in dollars, for one account, for ChartBridge's trading day (18:00 to 18:00 New York). It counts realized
  plus open profit, the account's own number on the Accounts tab.
- **Where it comes from.** The runner sends its playbook's day stop with each plan (`dayStopDollars`); the plan that is
  placed sets it for the session. On an account that is not funded, ChartBridge also knows the account's consistency percent
  of its profit target (50% of a 3,000 target is 1,500), from the account's rules or its group's. **The smaller of the two
  is the mark.** A funded account has the plan's value, or none.
- **When it is reached** while the trader holds a position or a working entry on that account: the trader's own flatten
  starts (as at its flat time: it cancels the trader's orders and closes only what the trader owns), and the trader takes
  no new entry until 18:00. The reason is on the Agent tab and in its log, with the mark and where it came from.
- **No new trade on an account that is already there.** A plan for an account whose day is at or over the mark is
  refused, with the reason. So when several bots share an account's day, one that was flat when the mark was reached
  opens nothing on it afterwards.
- **What it never does.** It never cancels your own orders, another trader's, the copier's or the bot's: an order you
  placed by hand on the same contract stays and can still fill. When the account's number is not known it does nothing,
  and the stop and the flat time still hold.
- **A trader that sends no day stop, on an account with no consistency rule,** is exactly as in 0.6.18.

Only `ChartBridgeAgents.cs` changed (and `ChartBridge.cs`, its version): every other add-on file is the 0.6.18 file byte
for byte, `ChartBridgeGroups.cs` and `ChartBridgeOrders.cs` included (`test/nt8-record.test.js`). The value is saved in the
trader's day file (`#daystop`, a comment to an older ChartBridge), kept through a restart and cleared at the 18:00 roll.

`nt8/PROTOCOL.md`, "The day's profit stop (0.6.19)". ChartBridge 0.6.19 is a recompile (`-InstallChartBridge`, then F5 while
flat).

## ChartBridge 0.6.18 and chart 1.44.4 (2026-11-11): entry rules per trader: a market entry, and an entry with no target, when you allow them

In plain words: nothing changes for hand trading, and nothing changes for any trader until you switch something on. More
bots are coming, most of them with a stop and a target, so nothing here is made for one bot (Anthony 2026-11-11). Each
trader's rules on the Agent tab gain two switches, both off:

- **Market entry.** Off: that trader's entries are limit and stop-limit only, as before. On: it may also enter at market.
  ChartBridge takes a market plan only while it has a fresh last trade of its own within 20 ticks of the price the trader
  saw, so a trader looking at old prices or another market is refused.
- **No target.** Off: every entry needs a stop and a target, as before. On: an entry may have a stop and no target.
- **A stop is always required.** No switch removes it. The trader's flat time, its window, its size caps, the kill switch and
  the firm's limits apply to these entries as to every other.
- **Set on the page, never in a file.** The rules form on the Agent tab has the two switches (shown with ChartBridge 0.6.18
  or later). A page that does not send them turns both off.
- **A trader with neither switch on** is exactly as in 0.6.17: the same refusals, the same rules file, the same messages.

What changed in the order path: two lines of `ChartBridgeOrders.cs`, the two that refused every agent market entry and every
agent entry with no target; they now ask that trader's rules. With those two lines left out the file is the 0.6.17 file, and
every other add-on file but `ChartBridge.cs` (its version) and `ChartBridgeAgents.cs` is the 0.6.17 file byte for byte
(`test/nt8-record.test.js`). The page's own orders, groups, the copier and the bot are untouched.

`nt8/PROTOCOL.md`, "Entry rules per trader (0.6.18)". ChartBridge 0.6.18 is a recompile (`-InstallChartBridge`, then F5 while
flat).

## ChartBridge 0.6.17 and chart 1.44.3 (2026-11-11): Kill all for the prop accounts

In plain words: nothing changes on the chart yet, and nothing changes for hand trading. ChartBridge learns one new command,
for the Fleet tab's Kill all button to come (Anthony 2026-11-11: Kill all acts on prop accounts only).

- **What it does.** For every agent trading prop accounts: it closes what that agent holds (the agent's own flatten, the one
  that runs at its flat time), turns its kill switch on (kept through a restart), and puts it in Shadow. Releasing the kill
  switch later leaves it in Shadow: Auto is your click again.
- **What it never touches.** An agent on the personal account or a Sim account; the bot; the copier; the order ticket; any
  manual order or any position an agent does not own, on any account. With no personal account picked no account is prop,
  and the command is refused.
- **Not changed.** The agent's own kill switch and the Board's KILL ALL AGENTS (every agent, no flatten) work as before.
  Every add-on file but `ChartBridge.cs` (its version) and `ChartBridgeAgents.cs` is the 0.6.16 file byte for byte.
- **Not there yet.** No button sends it: that comes with the Fleet tab.
- **After its review** (2026-11-11, before any PC had it; Anthony: "yes, okay"):
  - It cancels **only the trader's own orders**. An order you placed by hand on the same account and contract is not
    cancelled: it stays and can still fill, and the status line says so. (At its flat time a trader still cancels every
    order on a contract it holds, as before.)
  - A prop account that NinjaTrader does not list at that moment (it dropped off the list, or ChartBridge just restarted)
    **is still stopped**: the trader's kill switch goes on, it drops to Shadow and its saved Auto is removed, so it cannot
    trade when the account comes back.
  - A trader that trades your personal account and prop accounts together is left alone, as before, and is now named
    loudly as NOT STOPPED.
  - Kill all is never refused for sending too many actions in a second, and one trader that fails never stops the others
    from being stopped.

`nt8/PROTOCOL.md`, "Kill all for the prop accounts (0.6.17)". ChartBridge 0.6.17 is a recompile (`-InstallChartBridge`, then
F5 while flat).

## ChartBridge 0.6.16 and chart 1.44.2 (2026-11-11): prop accounts: pick your personal account on the page; an agent's Auto ends with the trading day and comes back once after a restart the same day

In plain words: nothing changes for hand trading. This is the first ChartBridge piece of the Prop Business (Anthony's build
plan of 2026-11-10, its addendum, and the build answers of 2026-11-11). Until you pick your personal account on a trading PC,
ChartBridge 0.6.16 behaves exactly as 0.6.15.

- **Pick your personal account once, on the page** (Anthony 2026-11-11: "make it a one-time pick on the chart page"; nothing is
  typed into a file by hand). On the Accounts tab, open an account's settings (the three dots) and press **This is my personal
  account**, then confirm. ChartBridge remembers it on that PC (`personal-account.txt`). From then on every other live account
  is a **prop** account: the tab marks your account "personal" and the others "prop". A Sim account can never be the pick. The
  pick cannot be changed while an agent is in Auto. Its name is never written to the Output window or a log.
- **Auto ends with the trading day** (your ruling of 2026-11-11, made after this was first built: "Arm should turn off
  when the trading day ends"). At the 17:00 ET reset an agent in Auto on prop accounts drops to Shadow, and the page says
  so. To have it trade the next session you set Auto again. Nothing is kept through the reset.
- **Auto after a restart, once, only when flat.** Every start is still Shadow. If the agent was in Auto on prop accounts when
  ChartBridge stopped, Auto comes back one time, and only if the account is the same, prop, known to NinjaTrader, flat with
  nothing working, and the kill switch is off. If any of that is not so (a position is open, for one), the agent stays in
  Shadow, the page says why, and Auto is one click as before. A position that closes later does not bring Auto back.
  It comes back only inside the trading day it was set in: a restart after 17:00 never brings yesterday's Auto back.
- **The kill switch wins.** Turning it on removes the saved Auto. A kill switch that was on stays on through a restart, and
  releasing it after that restart leaves Shadow.
- **Not changed, on any account:** the order ticket, hotkeys, groups and group entries, the copier, the bot, Order
  Strategies, Merge, and Flatten every account. Every add-on file but `ChartBridge.cs`, `ChartBridgeAccounts.cs` and
  `ChartBridgeAgents.cs` is the 0.6.15 file byte for byte (`test/nt8-record.test.js`), and the order, groups, copier, bot,
  strategies, merge and integration harnesses are unchanged files that pass as they were.
- **The personal account, a Sim account and a PC with no pick** get the 0.6.15 result in every case (the reset to None,
  Shadow at every start); the agent harness proves each (`check/AgentHarness.cs`, `PropAccounts`).
- **Shadow and Copilot on a prop account** are as before: None at 17:00, Shadow at a start.

The files are `personal-account.txt` and `agent-<id>-auto.txt` next to `config.txt` (written and removed by ChartBridge; do
not edit). `nt8/PROTOCOL.md`, "Prop accounts: Auto ends at the reset, and one restore after a restart (0.6.16)", has every rule. Going back
to 0.6.15 is safe: it ignores both files.

**To install:** ChartBridge 0.6.16 is a recompile (`-InstallChartBridge`, then F5 while flat); the page updates as usual.
Nothing happens until the personal account is picked on that PC. Still to come, each its own change: Kill all for the prop
accounts, the day profit stop, and a bot's market entry.

Risks: the restore arms a live prop account with nobody at the desk. The outside brake is the runner's on-duty claim on The
Desk (a runner without it sends no plan), which is not in this release. Until it is, keep an agent's kill switch on overnight,
or leave the pick for later.

## ChartBridge 0.6.15 and chart 1.44.1 (2026-11-08): the 1 second pull retired; the NQ tick file is the one source

In plain words: nothing changes on the chart. ChartBridge no longer runs its separate 1 second pull between 16:15 and 18:00 New
York (each session's 1 second bars for NQ and MNQ, asked of NinjaTrader and posted to The Desk). Ticks are the one source: The
Desk builds its 1 second bars from the master tick day (Anthony 2026-11-03: "I would prefer to just build everything from the
ticks ... Just capture all of the tick data with volume and delta, that way we can build any bars we want out of it for
backtests"; MNQ takes its bars from NQ's ticks, his decision of 2026-10-29). The NQ tick file itself is unchanged: the same
capture, chunks, final pull, check and sends. In the evening window the tick file's final pull now goes in the same pass as the
1-minute bars instead of waiting until the 1 second pull had nothing left to ask. The 1-minute bars are unchanged. The chart page
itself does not change (1.44.1 only follows the version).

Install: the PC updater installs the page from green main as usual. ChartBridge 0.6.15 is a recompile: run the updater with
`-InstallChartBridge`, then F5 in NinjaTrader while flat, on WORK and on HOME. No order is needed against The Desk: The Desk
keeps `POST /api/bars-1s` and its 1 second store for a PC still on 0.6.14 or older, so either PC may go first. The page works
with ChartBridge 0.6.2 or newer (`minChartBridge` stays 0.6.2).

**1. The 1 second pull is gone** (`nt8/ChartBridgeBars.cs`):

- Removed: the pass's 1 second step (`Plan1s`), its request and build (`Fetch1s`, `NarrowFrom1s`, `Cover1sMinutes`, `Wide1s`,
  `BuildSeconds`, `SecondsBuilder`, `SecondsBuild`, `SecondBar`), its messages (`Messages1s`, `Message1s`, `Rows1sPerPart`), its
  queue and its posts to The Desk's `POST /api/bars-1s` (`ChartBridgeBars1sQueue`, the `bars1s/` folder), its settings
  (`OneSecondOn`, `Roots1s`), its retry records (`Key1s`, `Later1s`, `Note1s`) and `/diag` `bars.oneSecond` (`Diag1sJson`,
  `Covered1s`, `Planned1s`).
- **Kept, unchanged, because the tick file's final pull shares them:** the evening window (`In1sStartWindow`, `In1sWindow`,
  `StartMargin1s`: a request starts 16:15 to 17:50 New York on weekdays, Saturday, and Sunday before 17:50; sends to 18:00), the
  time limit at the gate (`Request1sTimeoutMs`, 180 s) and the gate's tick request with a build (`BarsTicket.Built`, `BuildMs`,
  `GateBars` with `build`). Their names stay, so `nt8/ChartBridgeTicks.cs` needs no change: its code is the 0.6.14 code, only
  comments that spoke of the 1 second bars now say the evening window.
- **The pass** (`PlanOnce`): the 1-minute bars as before, then the tick file's final pull (`ChartBridgeTicks.PlanDay`), at most
  one request a pass as before. Until now it ran only in a pass where the 1 second pull asked nothing; with `bars1s = off` it
  already ran this way.
- **An old `config.txt` line** (`bars1s = on` or `off`, `bars1sRoots = ...`) is taken and does nothing: each load writes one
  line per such config line in the Output window, "config.txt: bars1s is retired (ChartBridge 0.6.15: the 1 second pull no longer runs; the NQ tick file is the
  one source and The Desk builds its 1 second bars from it); the line does nothing". Never an error, and never the "not a
  ChartBridge setting" line. Anthony may delete the line.
- **What the 1 second pull left on a PC** (`bars1s/` with any sets never sent, `sent_bars1s.txt`, `refused_bars1s.txt`,
  `rejected_bars1s.jsonl`) is never read, sent, changed or deleted. The bars worker names what is there in one Output line at its
  start ("... are no longer read or sent; ChartBridge leaves them as they are, and they may be deleted"). Deleting them is
  Anthony's call; nothing depends on them. Sets left in `bars1s/` (about 4 to 5 MB each) are no longer pruned after 10 days as
  before: they stay until Anthony deletes them.
- **No order path change:** `ChartBridge.cs` changes only its version and comments (the gate's code is the same), and every other
  add-on file, the whole order path among them, is the 0.6.14 file byte for byte (`test/nt8-record.test.js`).

**2. Docs:** `nt8/PROTOCOL.md`: the 1 second section is marked retired in 0.6.15 (what changes, what does not; its contract kept as
the record of what 0.6.14 and older send), the tick file sections say the evening window and no longer "only when the 1 second
bars asked nothing", and the tick file examples say 0.6.15.

**3. Tests:** `nt8/check/BarsHarness.cs` (`npm run check:orders`): the OneSecond cases are gone with the code; the new `Retired1s`
case: an old `bars1s` or `bars1sRoots` line is taken, said and changes nothing; the leftovers are named by the worker's start and
left byte for byte; one pass at Wednesday 16:20 asks the 1-minute bars and the tick day's final pull from the open to the close,
nothing else, and The Desk gets the minutes and the tick day and never a post to `/api/bars-1s`; `/diag` has no `oneSecond`. The new
`EveningWindow` case keeps the evening window's table (16:14 out, 16:15 and 17:59 in, 18:00 out, Friday 20:00 out, the weekend,
Sunday 18:00 out; a start by 17:49, none at 17:50, Saturday 23:59) since it still times the tick file's final pull, sends and
packed asks (review of #83). The tick day morning case asks the bars worker at 08:40 with an old `bars1s = on` line: no 1 second request, only the tick day's
pull. Every tick file case is unchanged and passes. `test/nt8-ticks.test.js`: the 1 second code is gone; the window, the time
limit and the gate's tick request exactly as 0.6.14; the old config line, the leftovers only looked at. `test/nt8-record.test.js`:
while ChartBridge is 0.6.15, every add-on file but `ChartBridgeBars.cs` is checked against 0.6.14: byte for byte, or for
`ChartBridge.cs` and `ChartBridgeTicks.cs` their code lines (comments and the version left out).

**4. The release:** `package.json`, the engine's header and `VERSION` 1.44.1; ChartBridge's `Version` 0.6.15 with its comment;
`live/COMPAT.json` page 1.44.1 and its history row (`minChartBridge` stays 0.6.2); `nt8/PROTOCOL.md`'s title list; the version
pins in the tests and `BarsHarness` take 0.6.15.

## chart 1.44.0 (2026-11-06): the brand: AUREUS, the chart page, in the IMPERIUM suite (page only, no F5)

In plain words: Anthony named the suite IMPERIUM and the chart page AUREUS (2026-11-06). Where the top bar said TRADING
SCREEN it now shows a small IMPERIUM above AUREUS, both in the wordmark's gold, in Cinzel, and the browser tab reads "Aureus ·
Imperium". Nothing else changes: the colors, the layout, the motion, the chart, every panel and its names, IBM Plex for all
other text and IBM Plex Mono for every price, time and live value. "LIVE · ChartBridge" stays (ChartBridge is not renamed).
Also: the Markup Studio and the demo page now take IBM Plex from this repo too, as the chart page does, never from Google.

Install: the PC updater installs the page from green main as usual; no F5 needed. Page only: ChartBridge and NinjaTrader code
do not change, nothing needs a recompile. ChartBridge stays 0.6.14; `minChartBridge` stays 0.6.2 (COMPAT.json follows the page
to 1.44.0).

**1. The wordmark** (CHART_STYLE.md "The brand: Imperium and Aureus"; `live/index.html`, `live/workspace.css`):

- `.ws-title.ws-mark` where `TRADING SCREEN` was: IMPERIUM in Cinzel 600 10px (letter spacing .32em) above AUREUS in Cinzel
  700 17px (letter spacing .12em), 2 px apart and centered on each other, in the V2 wordmark rule's gold text `#E2C687` with
  its glow (11.78:1 on the bar). Two lines fit: the wordmark is about 29 px tall in the 40 px bar (5 px to 34 px), which stays
  40 px, and 83 px wide (TRADING SCREEN was 102 px, so the bar has a little more room at narrow widths). Screen readers hear
  "Aureus, Imperium" (`role="img"`, `aria-label`).
- The legibility of the small line, checked in a page at 1x and 2x: its capitals are 8 px tall as drawn; readable at 1x,
  where Cinzel's fine serifs soften (`test/out/brand-wordmark-1x.png`).
- Only the chart page: the Agent and Bot pages keep their one-line Plex titles, and the engine draws no title.

**2. Cinzel, from this PC** (`live/fonts/cinzel.css`, `Cinzel-SemiBold.woff2`, `Cinzel-Bold.woff2`, `OFL-cinzel.txt`):

- Cinzel v26, the Latin subset of weights 600 and 700, exactly as Google Fonts serves them (the files the CSS of
  `fonts.googleapis.com/css2?family=Cinzel:wght@600` and `@700` lists on `fonts.gstatic.com`), renamed; nothing is loaded
  from the internet at run time. SIL Open Font License 1.1, the Cinzel project's own `OFL.txt`
  (`github.com/NDISCOVER/Cinzel/blob/master/OFL.txt`), unchanged: "Copyright 2020 The Cinzel Project Authors
  (https://github.com/NDISCOVER/Cinzel)" and "Copyright © 2012 Natanael Gama (www.ndiscovered.com), with Reserved Font
  Name "Cinzel Decorative"".
- The stack `"Cinzel", "Trajan Pro", Georgia, serif` (`--ws-title-font`), used only by the wordmark's three rules. Loaded by
  `live/index.html` after `plex.css` and `agent-fonts.css`; listed in `nt8/install-files.json`, so the installer and the
  updater copy it.
- The rule (CHART_STYLE.md): Cinzel for titles and headers only (the wordmark, page titles, major section headers), bold 600
  to 700, never below 14px except the small IMPERIUM line; a live value is never in Cinzel.

**3. The tab title:** "Aureus · Imperium" in the page's `<title>`, and `syncTitle` gives "Main · Aureus · Imperium" (the
layout's name, then the page and the suite; "ARMED · <root> · <account> · " in front while this window's ticket is Armed, as
before). It was "Main · Workspace".

**4. The kit and the docs say Aureus:** the kit gallery's surface switch (AUREUS), its trading surface's label and two
sentences (`live/kit.html`), the `.kit-trading` comment (`live/kit.css`) and `docs/KIT.md`. The kit's own look and fonts are
unchanged.

**5. IBM Plex bundled everywhere** (Anthony 2026-11-06: "bundle Plex too"): the chart page and the kit already took IBM
Plex from `live/fonts` (1.16.0); the Markup Studio (`live/markup.html`) and the engine's demo page (`index.html`) still
asked Google Fonts for it. Both now load `plex.css` from `live/fonts` instead, the exact families, weights and styles they
asked for (IBM Plex Mono 400 500 600, IBM Plex Sans 400 500 600, IBM Plex Sans Condensed 500 600 700, normal only), so the
family names and fallback stacks are unchanged and nothing looks different; the preconnects and the outside links are gone.
The Studio's server serves `.woff2` as `font/woff2` (`tools/markup_studio.py`). The files are IBM's own (npm
`@ibm/plex-mono` 2.5.0, `@ibm/plex-sans` 1.1.0, `@ibm/plex-sans-condensed` 2.0.0, `fonts/complete/woff2`, checked again
byte for byte on 2026-11-06), IBM's complete files rather than a Latin-only subset, as the chart page has used since 1.16.0;
the licence stays `OFL.txt` (the packages' own, "Copyright © 2017 IBM Corp. with Reserved Font Name "Plex""). New
`live/fonts/SOURCE.txt`: the source of every Plex and Cinzel file, the copyright lines and each file's SHA-256.

**6. Tests:** `test/brand.test.js` (new): the wordmark's markup and place, the tab title in the page and `syncTitle`, the two
faces and their files (woff2, installed, the licence with its copyright line and source), Cinzel named in no live stylesheet
but through `--ws-title-font` and that only in the wordmark's rules, the sizes and weights, the gold, the 40 px bar, the clock
and status line in Plex Mono, no Cinzel or title in the engine, no em or en dashes. `test/offline.test.js` skips every font's
licence text (`OFL*.txt`, kept as its project ships it, addresses included), as it skipped Plex's. `test/kit.test.js` and
`test/kit-smoke.mjs` name Aureus. `npm run smoke:brand` (`test/brand-smoke.mjs`, new) against the fake bridge at 1600 and
1000 px: the bar 40 px, two lines stacked and centered, inside the bar, no wider than the old title and clear of the
connection, Cinzel 600 and 700 loaded and nothing from the internet, IMPERIUM's capitals at least 6.5 px as drawn, at least
7:1, nothing but the wordmark in Cinzel and the live values in Plex Mono, the tab title; screenshots `brand-topbar-1600.png`,
`brand-topbar-1000.png`, `brand-page-1600.png`, `brand-page-1000.png`, `brand-wordmark-1x.png`. `test/font-hosts.test.js`
(new): every page and stylesheet in the repo (comments aside) names no font host (Google Fonts, Typekit, Bunny and others)
and has no link, preconnect, `@import` or `url()` to another host, every font face is a woff2 file in the repo, the Studio
and the demo page load `plex.css`, and SOURCE.txt holds each Plex and Cinzel file's SHA-256.

**7. The release:** `package.json`, the engine's header and `VERSION` 1.44.0 (the engine itself is unchanged);
`live/COMPAT.json` page 1.44.0 and its history row (`minChartBridge` stays 0.6.2); CHART_STYLE.md's brand section and top bar.

## chart 1.43.0 (2026-11-04): a group's stops and targets a tick or two apart draw as one line (page only, no F5)

In plain words: on a group ticket, a MARKET entry fills each account at its own price, and ChartBridge places each account's stop
and target from that account's own fill, so the chart showed two stop lines and two target lines a tick apart. Now a group's
stops, and separately its targets, that are within 2 ticks of each other draw as ONE line, at the price nearest the entry, with
the contracts added and each account's own price in the tooltip. Dragging it moves every account's order to the one price it is
dropped at, as before; its x cancels each. Lines further apart stay separate, and a single account's ticket is unchanged.

Install: the PC updater installs the page from green main as usual; no F5 needed. Page only: order placement and ChartBridge do
not change, nothing needs a recompile. ChartBridge stays 0.6.14; `minChartBridge` stays 0.6.2 (COMPAT.json follows the page to
1.43.0).

**1. Close stops and targets merge on a group's chart** (Anthony's decision of 2026-11-04, "merge on the chart"; CHART_STYLE.md
"A group's close stops and targets merge"):

The 1.33.0 rule (Anthony's answers of 2026-10-19) drew one line per level only for the members' orders of one role, side and kind
at one price. It now also takes the stops, and separately the targets, of one role, side and kind within `GROUP_MERGE_TICKS` (2)
of each other, and one entry line's planned stops (or planned targets). Entries still merge only at one price.

- **The clustering** (`live/order-ticket.js` `GROUP_MERGE_TICKS`, `mergeEnd`, `mergeLevels`): the prices sorted from the end
  nearest the entry outward; the first opens a cluster, each next one joins while it is at most 2 ticks from the cluster's FIRST
  price, else it opens the next. No line spans more than 2 ticks, so a chain of 1 tick gaps (ticks 0 to 4) gives two lines, not one
  5 tick line. Sides, roles and kinds never mix.
- **The line's price: the most protective**, the cluster's price nearest the entry (the first member order the market reaches), so
  the line never shows more room than the tightest account has; a quantity-weighted price would sit past the tightest stop.
- **The label** as today ("STP 9 · Lucid ×4"), the quantity the sum. **Its ticks and dollars** ("SL -80t -$120", "STP 9 -80t
  -$1,440") are the sum of each member's own risk: each member's order at its own price, from its own account's position average
  (a planned line: from its own entry), for its own contracts; the dollars that sum times the point value, the ticks that sum per
  contract (the weighted average of the members' own ticks, a half rounded away from zero). Before, a group line's figures came
  from the line's one price and the group's average, which understates the risk when the members' stops differ. While the line is
  dragged, or its moves wait for their answers, every member is at the line's price and the figures follow the drag. The engine
  takes each member's order as the line's new `parts` (`src/chart-engine.js` `partsRisk`, `setOrders`).
- **The tooltip**: when the prices differ it starts with the range and where the line is ("Group Lucid: SELL STP 25,406.50 to
  25,406.75, the line at 25,406.75 (the nearest the entry)"), then each account's order with its own price. At one price it is
  as before.
- **The actions**, through the existing per-member paths: the drag sends one `change` per member, every one to the price dropped
  at, with each member's result on the ticket ("Group stops to 25,413.50: SIM-A, SIM-B, SIM-C moved."); the x cancels each
  member's order; a planned line's drag and x send `plan` to each member's entry. A line's id keeps its form
  ("G~stop~sell~stop~<ticks>"), its price the line's.
- **Sticky line ids** (the review of 69eebe1, B1; `live/trade.js` `groupBuckets`): a merged line's id was its lead's price, so it
  changed when the lead's stop filled (it is nearest the entry, so it goes first), when a late bracket arrived nearer the entry,
  or in a cascade (sell stops at 4, 3, 2, 1 and 0 ticks give [4,3,2] and [1,0]; when 4 goes the walk gives [3,2,1] and [0]), and
  the engine dropped a drag in progress ("that group line is no longer there"). Now each member order remembers its last line's
  id; each new cluster takes its lead's last id when free, else the id most of its members had, else a new one (the price in
  ticks, with ".<n>" when that id was given out before on this account and instrument). Deterministic, no two lines share an id,
  and a line whose own members did not change keeps its id. A group move under way keeps the members still waiting in its line at
  the price asked for (no brief second line) until each is moved, refused (also one never sent because trading, the connection
  or Armed went off) or gone, or MOVE_WAIT (5 s) has passed.
- **A forwarded action acts on the members it names, never on an id** (the re-review of f2e06eb, F1): the ids are per window, so
  two windows can give the same id to different lines (a popout opened after a drag names the moved line afresh, and a new stop
  where the old line was then takes the plain id there but ".2" in the ticket's window). A drag, x or +SL / +TP forwarded to the
  ticket's window carries the member orders the other window drew on the line (`live/workspace.js` `withMembers`; an empty list
  when that window no longer has the line), and the ticket's window acts only on those still working orders of its group on that
  instrument, of the line's role, side and kind (or its planned stop or target) (`live/trade.js` `groupLine`); none left: nothing
  is sent and the ticket says why ("Not sent: none of the orders that line showed in the other window is still a working order
  of group Lucid on NQ."). An action in the ticket's own window goes by its id, and a single account's ticket ignores members.
- **Tests:** `test/group-merge.test.js` (the constant; 1 tick and 2 ticks apart one line, 3 ticks two; a chain of 1 tick gaps over
  4 ticks at least two lines, none over 2 ticks; the walk from the end nearest the entry; mixed sides, roles and kinds never merge;
  entries still at one price; the quantity sum, the label's group and the tooltip with the range and each account's own price; a
  drag of a merged line sends one change per member to the dropped price and says each result, the x cancels each; merged planned
  lines and their drag and x; a single account unchanged; `partsRisk`; the merged line's risk label at rest and live while
  dragged, a planned line's, and a single account's as before; B1, the chart wired to the ticket: a drag survives the lead's
  order going, a cascade from a neighbouring cluster and a late member nearer the entry, the ids stable across refreshes, no id
  shared or handed on, a group move's waiting members one line at the price asked for; F1: the two-window case, where the x and a
  drag from the popout act on SIM-C's stop only, members that left the line still acted on if they qualify, members of another
  account, group, instrument or kind dropped (none left: nothing sent, said), a single account ignoring members, and members never
  sent leaving the move's line at once). `npm run smoke:group-merge` (`test/group-merge-smoke.mjs`, new):
  a group MARKET entry against the fake bridge with a made-up slippage per account (its new `--market-slip`, test only) fills
  SIM-A, SIM-B, SIM-C and SIM-D 0, 1, 2 and 5 ticks apart; SIM-A to SIM-C's stops are one line at SIM-C's ("STP 27 -20t -$270"),
  SIM-D's its own, the targets the same; the drawn labels checked ("STP 27 -20t -$270", "TGT 27 +40t +$540", and after the drop
  the one line's own sum); the tooltip; a drag moves SIM-A to SIM-C to one price and leaves SIM-D's; screenshots
  `group-merge-lines-1366.png`, `group-merge-hover-1366.png`, `group-merge-moved-1366.png`.

**2. The release:** `package.json`, the engine's header and `VERSION` 1.43.0; `live/COMPAT.json` page 1.43.0 and its history row
(`minChartBridge` stays 0.6.2); CHART_STYLE.md's group line rule.

## ChartBridge 0.6.14 and chart 1.42.3 (2026-11-03): the NQ tick file's day check fails only a day unusable for backtests; holes listed, never failing

In plain words: a day's tick check no longer fails because NinjaTrader's history has a trade or two less than the live capture in
some seconds. It fails only when the history has no trades, or has under 90 percent of the live capture's trades. A hole is a
time of a minute or more between two history trades (or from the session's open, or to its close) in which the live capture
traded, or which the live capture could not see (an `inGap` hole, never at the close): the day still passes, and the hole is listed so the backtests skip that stretch. Monday 2026-11-02 on WORK, which failed under the old rule, is checked again once under the new one.
The chart page itself does not change (1.42.3 only follows the version).

Install, in this order: **first The Desk's update that accepts the status `short`, then the F5.** The Desk of today refuses a day
part whose `check.status` is not exact, filled or failed (400), and ChartBridge then sets that day aside (`.day.jsonl.refused`, raw
kept, not sent again by itself). Once The Desk takes `short`: the PC updater installs the page from green main as usual, and
ChartBridge 0.6.14 is a recompile: run the updater with `-InstallChartBridge`, then F5 in NinjaTrader while flat. The page works
with ChartBridge 0.6.2 or newer (`minChartBridge` stays 0.6.2).

**Recovery, for a PC that got 0.6.14 before The Desk accepted `short`:** each day The Desk refused is in the `ticks` folder as
`<session>_<contract>.day.jsonl.refused` (its raw kept). After The Desk is updated, rename that file back to
`<session>_<contract>.day.jsonl` (drop `.refused`); in the next send window ChartBridge sends it from part 1 (the set aside deleted
its progress file), and the usual stored, packed and raw deleted path follows. Nothing else is needed.

**Going back to 0.6.13** (only if ever needed): `tickdays.txt` lines now have a fifth field (the rule), and 0.6.13 skips such lines.
So 0.6.13 takes every day with its raw still there as not done, pulls it again under its old rule (a `short` day then fails),
sends it as a new set, so **The Desk's rows for those days are replaced**, and writes four field lines. Nothing is lost (the raw
files stay). Back on 0.6.14, the next start checks every such failed day again (it is rule 1 with its raw: every start lists those),
and The Desk's rows are replaced once more with the new rule's result.

**1. The day check's rule** (ChartBridge 0.6.14, `nt8/ChartBridgeTicks.cs`; Anthony's decision of 2026-11-03):

Until now a day failed if ANY second had more live trades or volume than NinjaTrader's history. On WORK, Monday 2026-11-02 failed
that way: WORK was off from the 18:00 open until the morning and closed shortly after 16:00 (as expected, history filled those
hours), and in the seconds the live capture covered history held about 1.6 percent fewer trades, one to five trades in a second.
Anthony: "the only failure should be very large gaps in the day, or days that are unusable for a backtesting purpose, small
inconsistency does not matter to me" and "even a 1 minute gap should not fail the whole day, that gap just should not be used for
testing". WORK's look at five of those seconds (times only): every live trade over history was stamped in the last tenth of its
second, history had no trade live lacked, and where trades match history's time runs 4 ms early to about 106 ms late. So those
"history short" seconds are NinjaTrader's history stamping a trade up to about 0.1 s later, into the next second; nothing is
missing. **Per second differences of this kind are expected and are not a failure**; `secondsHistShort` and `ticksHistShort` stay in
the summary as information only. NinjaTrader's history stays the day's record, as before.

- **The span the share is judged over.** Every second from the second of the session's first live trade to the second of its last
  live trade, both included, less the seconds strictly inside a live capture gap ChartBridge knows of. A known gap is a chunk that
  took drops (its `lost` or `gaps` above 0, its carried chunks too: a lost trade or a feed drop, which includes the first chunk after
  a restart mid-session): from the last live trade of the chunk before it to the first live trade of the chunk after it (an open
  end when there is none); drops that wait for a cut not made yet run from the last cut trade to the end. When what the gaps leave
  has **fewer than 600 seconds or fewer than 1,000 live trades** (`TickCheck.MinCoveredSeconds`, `MinCoveredLive`; the coordinator
  for Anthony after the PR #79 review: a short run, or most chunks flagged, would leave a sliver where the skew alone fails a good
  day), the whole first to last span counts instead (`spanWhole` true).
- **failed** only when history has no trades, or history is thin: in that span history's trades are under 90 percent of live's
  (`TickCheck.ThinSharePercent = 90`; 90.0 percent passes). The day is sent marked failed and its raw is kept until Anthony rules,
  as before.
- **A hole** is bounded by history trades (the coordinator for Anthony, the PR #79 third re-review: a gap in history is the time
  between two history trades; whether the market traded in it is shown by the live trades inside it). Take every time between
  two consecutive history trades, the time from the session's open (18:00 New York) to history's first trade, and the time from
  history's last trade to the session's close (17:00). It is a hole when it is **at least 60,000 ms** long (`TickCheck.HoleMinMs`;
  in ms, so where it falls in its seconds no longer matters) and either:
  - **a live trade lies inside it more than 1,000 ms from both ends** (`inGap` false; `TickCheck.HoleMarginMs`). History's time was
    measured 4 ms early to 106 ms late against the live feed (`SkewEarlyMs`, `SkewLateMs`, kept as the record of what was
    measured, from five seconds of one day), so a live trade close to a history trade that bounds the time can be that trade's
    twin. The margin is a second on purpose, far wider than the measured skew: a few stamps later than 106 ms would otherwise make
    false holes in a quiet market, and a second costs nothing at minute scale. A live trade further inside proves history lost
    trades there. Or:
  - **it overlaps a known capture gap** (`inGap` true; the coordinator's decision), even with no live trade in it: the live capture
    could not see that time and history has nothing, so nobody vouches for it. WORK starts after the open most days (an open start
    gap), so a history that starts late gives an `inGap` hole from the open. **Not at the close**: from history's last trade to the
    close only live evidence counts (the third re-review), so an early close (a holiday: neither feed trades after the halt, and
    ChartBridge's sessions have no early closes) or a capture that ends with an open end gap lists nothing there. This covers the
    60 s to 300 s end of a session the caretaker's early end test does not; longer ones the caretaker also skips by CME's calendar.

  A hole is listed `{"from": the history trade before it (or the open), "to": the history trade after it or the close (exclusive),
  "live": the live trades inside, "inGap"}`, in UTC ms and **not aligned to seconds**. What is missed: only a history silence of a
  minute or more with no live trade more than a second inside it and no known gap, which means the market itself was quiet (the
  live feed saw no trade either). The probes (made-up random trades, a fixed seed; the skew as measured with 1 percent of the
  stamps 107 to 300 ms late, worse than measured): 0 false holes in 600 captures of 10 minutes at 0.02, 0.05, 0.2, 1, 5 and 20
  trades a second (100 each; the measured 4 / 106 ms margin would give 4 at 0.02 and 1 at 0.05); a real 60.0 s history silence
  starting at a random millisecond is listed every time a live trade falls inside it beyond the margin: 200 of 200 at 0.2, 1, 2, 5
  and 20 trades a second, 192 of 200 at 0.05 and 128 of 200 at 0.02 (the rest had no live trade inside beyond the margin). Holes
  never fail the day. The Desk and the caretaker should skip every hole, either kind.
- **The statuses.** `exact` every second the same; `filled` history has more in some seconds, never less; **`short`** (new, passes)
  history has fewer trades or less volume in some seconds but is not thin. A day with a hole that has live trades inside is `short` in practice
  (the live trade that proves it sits in a whole second with no history trade; the one exception is a day that fails the 90
  percent test, which is `failed`);
  a day with only `inGap` holes can be `exact` or `filled`; `holes` is its own field, so every passed day can be read for it. `failed` as
  above. Every place that treats a day as passed now asks one helper, `TickCheck.IsPassed` (exact, filled, short): `Passed`, the raw
  deleted once stored and packed (`DayTaken`), the last part kept and asked again (`AskPacked`), the look at the folder that
  finishes a delete cut short (`ScanFolder`) and `/diag` `packWait`. A failed day is never asked and never deleted, as before.
- **The summary** (the check in every part of the day file) keeps every count it had and adds `rule` (2), `coveredSeconds`,
  `spanWhole`, `coveredLive` and `coveredHist` (the span's seconds and the trades of each in it), `historyShare` (`coveredHist` over
  `coveredLive`, rounded to 4 places, null when no live trade) and `holes`:
  `[{"from": UTC ms, "to": UTC ms (exclusive), "live": live trades in it, "inGap": true | false}]`, every hole, oldest first.
  `lastDay` in `/diag` and the Output window say the share and the number of holes.
- **`tickdays.txt`** has a fifth field, the rule a day's check was made under (2 from 0.6.14); a line of 0.6.13 or before has four
  fields and reads as rule 1. `/diag` `tickFile.days` shows `rule`.
- **A day set aside** (refused, or not stored 3 times): an older file under the `.refused` or `.unstored` name is deleted first;
  if the move still cannot be done, the day file stays, is not sent again while ChartBridge runs, and `lastError` and the Output
  window say so (never a resend every 10 seconds; the PR #79 review).

**2. A day failed under the old rule is checked again once.** Every start of 0.6.14 lists every day `tickdays.txt` notes failed under
rule 1 (a four field line) whose raw file is still there (Monday 2026-11-02 on WORK), and writes `ticks/tickrule.txt` (`rule 2`, then
`recheck <session contract>` per listed day) whenever that record differs. Such a day is no longer done: its final pull runs once more in the same windows as any
final pull (16:15 to 17:50 New York on weekdays, weekday mornings before 09:15, the weekend), one request at a time through the
gate, 15 minutes between tries and 3 tries, then not until the next start (every start lists it again while it qualifies).
NinjaTrader's answer is checked under the new rule and written as a new set; the day's earlier set aside files (`.day.jsonl.refused`,
`.day.jsonl.unstored`) and its progress go, and the set is sent to The Desk (The Desk stores it in place of the failed one: one row
per contract, session and PC). The new record (rule 2) replaces `failed` in `tickdays.txt` and the day leaves the list. A passed day
then follows the usual stored, packed and raw deleted path. A listed day whose raw is gone is dropped from the list (the file written
again); it cannot be checked again and stays failed. A day that fails under the new rule stays failed and is never checked again,
even if `tickrule.txt` goes missing (its rule 2 in `tickdays.txt`). A round trip to 0.6.13 and back is healed: 0.6.13 rewrites such
a day as a four field failed line, and the next start of 0.6.14 lists it again (the re-review, LOW B). Days already passed are not
touched. `/diag` `tickFile.recheck` lists the days waiting.

- **Tests:** `nt8/check/BarsHarness.cs` (`npm run check:orders`, made-up trades only): the constants; exact, filled and short pass;
  95 percent short with the per second counts kept; 90 percent passes and 89 fails; less volume in a second is short; history's
  4 ms early to 106 ms late stamps (and every trade 106 ms late) give per second differences, short, never a hole; an 81 second
  history silence with live trades passes and is listed from history trade to history trade with its live trades; a 60.0 s
  history silence is a hole and a 59.9 s one is not; one live trade 1,000 ms after the start of a 62 s silence or 1,000 ms before its
  end is no hole, 1,001 ms is; the random skew probes, 1 percent of stamps 107 to 300 ms late, give 0 false holes at 0.02 to 20
  trades a second (the measured 4 / 106 ms margin would give 5); a real 60.0 s history silence at a random millisecond is listed
  whenever a live trade is inside beyond the margin, at 0.02 to 20 trades a second; history ending 120 s or 240 s before live's last
  trade is a hole to the close, an early close with live stopping at the halt is none, an open end gap with no live trade is none,
  a live trade within the margin of history's last trade only is none; quiet seconds inside a silence count; a history trade between splits it; no trades in either for 200 s or 70 s is no
  hole, and the 70 s over a capture gap is an `inGap` hole; only the covered span counts; a known gap leaves the span (85 percent then fails), its edge
  seconds stay, open ends, gaps covering everything fall back to the whole span, a gap does not split a hole; a 6 minute skewed
  capture whose gaps leave 3 seconds, and one through `FinishDay` with every chunk flagged, are judged on the whole span and pass;
  700 seconds with fewer than 1,000 live trades uses the whole span; 2,000 covered seconds still uses the covered span; a history
  silence inside a capture gap is an `inGap` hole (live 0) on a filled day, the same silence with no gap is none, a silence reaching
  one second into a gap takes in its live run, a 60.0 s `inGap` silence is a hole and a 59.9 s one is not; history missing the
  first 300 s with an open start gap gives an `inGap` hole from the open (and through `FinishDay`, a capture started after the open
  gets one from 18:00 to history's first trade), both starting together with no gap gives none; through `FinishDay` the flagged
  chunk's seconds leave the span and the summary has `rule`, `coveredSeconds`, `spanWhole`, `coveredLive`, `coveredHist`,
  `historyShare` and `holes` with `inGap`; a short day is queued, kept, asked and its raw deleted once packed, and the look at the
  folder finishes its delete; a failed day of 0.6.13 with its raw is listed, never pulled in trading hours, tried 3 times, tried
  again after a restart, checked under the new rule once and no longer listed; one with no raw is not listed or is dropped from the
  list; the rule column is written and a 0.6.13 line reads as rule 1; one failed under the new rule is not checked again, even with
  `tickrule.txt` gone; a round trip to 0.6.13 (the day rewritten as a four field failed line) is listed again at the next start and
  healed; a day checked again after a refusal removes the old `.refused` and `.unstored`, refused again replaces the old
  `.refused` and is sent once, a set aside that cannot be done never loops; a `.refused` renamed back is sent from part 1. The
  existing tick cases now say short where they said failed for less volume. `test/nt8-ticks.test.js` checks the code.

**3. The release:** `package.json`, the engine's header and `VERSION` 1.42.3; ChartBridge's `Version` 0.6.14 with its comment;
`live/COMPAT.json` page 1.42.3 and its history row (`minChartBridge` stays 0.6.2); `nt8/PROTOCOL.md`'s title list, the tick file
examples and the check's section; the version pins in the tests and `BarsHarness` take 0.6.14; `test/nt8-record.test.js`: while
ChartBridge is 0.6.14, every add-on file but `ChartBridge.cs` and `ChartBridgeTicks.cs` is checked byte for byte against 0.6.13.

## ChartBridge 0.6.13 and chart 1.42.2 (2026-11-03): the NQ tick file's morning catch-up before 09:15; the raw file deleted once packed

In plain words: a missed day's tick check now also runs on weekday mornings before 09:15 New York, so closing NinjaTrader before
16:15 no longer leaves that day without its final pull. And WORK and HOME now delete their raw tick files once the server has
packed the day, instead of keeping them for good. The chart page itself does not change (1.42.2 only follows the version; one
comment's wording in `live/league.js` and the 1.42.1 notes were made clearer, from the PR #77 review).

Install: the PC updater installs the page from green main as usual. ChartBridge 0.6.13 is a recompile: run the updater with
`-InstallChartBridge`, then F5 in NinjaTrader while flat. The page works with ChartBridge 0.6.2 or newer (`minChartBridge` stays
0.6.2); only the tick file changes need 0.6.13.

**1. The NQ tick file: the morning catch-up and the raw deleted once packed** (ChartBridge 0.6.13):

When Anthony closes NinjaTrader before 16:15 (e.g. 16:05), that session's final tick pull never ran that day. Now
ChartBridge may also start that pull on a weekday morning, from its start until 09:15 New York, for a session that has closed and
is not done yet. It never pulls the session that is still open (in the morning, today's session that opened at 18:00 yesterday).
Only the tick file's final pull gets the morning: the 1 second bars keep their 16:15 to 17:50 window, and the day file is still
sent to The Desk from 16:15. And a day The Desk stored but has not packed yet is now asked about again once a day, so its raw
file is deleted once The Desk says it is packed. ChartBridge only (`nt8/ChartBridgeTicks.cs`, a small hook in `nt8/ChartBridge.cs` and
`nt8/ChartBridgeBars.cs`): a recompile in NinjaTrader.

- **The morning window** (`ChartBridgeTicks.InMorningWindow`, `InDayStartWindow`). Anthony 2026-11-03: "The morning catch-up
  before 09:15 is fine." Monday to Friday, a request must start before 09:15:00 New York. The weekend keeps its own rule (Saturday,
  and Sunday before 17:50). Everything else is as before: one request at a time through the gate, only when the 1 second bars
  asked nothing that pass, the same check, write, send and deletion rules, 15 minutes and 3 tries, done days never pulled again.
- **Nothing starts at 09:15, nothing is cut at 09:15.** The gate checks the window at the moment it would send the request
  (`BarsTicket.MayStart`). A pull that waited at the gate until 09:15 goes nowhere and is not counted as a try; it goes in the
  evening window. A pull already out at 09:15 finishes and its day is written whole and recorded.
- **An old day NinjaTrader no longer has whole.** Less history than the live capture: the check says failed, the day is sent
  marked failed and the raw file is kept until Anthony rules (as before). No trades at all: reported ("NinjaTrader has no trades
  for it"), tried again after 15 minutes, 3 times, never marked done; the raw file is kept. Nothing is guessed.
- **/diag** `tickFile.dayState` outside the windows now reads "waiting: the final pull goes 16:15 to 17:50 ET on weekdays, before
  09:15 ET on weekday mornings, and on the weekend"; a morning pull shows "(the morning catch-up)".
- **The raw file deleted once packed** (the coordinator for Anthony, 2026-11-03: close the tick data loop). Until now a day The
  Desk stored but had not packed yet kept its raw file for good, because ChartBridge never asked again. Now it keeps just that
  day's last part (`.day.last`, the very part it sent) and, at most once a New York day in the final pull's windows (16:15 to
  18:00 on weekdays, the weekend, and weekday mornings before 09:15), sends it to The Desk again. The Desk already has the day, so
  it only answers whether it is packed. Once the answer says stored and packed, ChartBridge deletes the raw file, its state and
  the kept part, notes the day packed in `tickdays.txt`, and `/diag` says so. Not packed yet, The Desk away (404) or not answering:
  everything is kept and asked again later. A failed day is never asked and keeps its raw until Anthony rules. A day stored before
  this change has no kept part, so it is not asked; its raw stays listed in `rawOld`. `/diag` `tickFile.packWait` lists the days
  waiting. A day HOME sent that The Desk flagged (WORK's day is the master) is deleted the same way: The Desk answers packed true,
  with `"packedVia":"master"`, once WORK's day is packed (TheDesk PR #65).
- **Review fixes before shipping** (the PR #78 review, all small): the delete now removes the files first (the raw first, the
  state last) and only then forgets the day, so the bars worker can never bring a deleted day back from a leftover state file;
  that look at the folder also skips a day already noted packed (and finishes a delete cut short, only for a passed day: a
  failed day noted packed keeps its raw; a delete that fails there is logged once) and a state file whose raw file is gone; a chunk whose raw file is gone is passed over and said once, so it never holds up the later sessions' chunks.
  The day last asked is kept in memory as well as in `.day.asked`, so a file that cannot be written never makes a send every
  loop. The morning window's start is now one named line, `MorningStart`, at 00:00 New York (unchanged); it can be set later
  (e.g. 06:00) once Anthony answers.
- **Tests:** `nt8/check/BarsHarness.cs` (`npm run check:orders`): the window table (08:40, 00:30, 09:14:59 yes; 09:15:00 no;
  the weekend as before; the 1 second bars not widened); a Wednesday 08:40 start pulls Tuesday's closed session and never the open
  one; 09:14:59 starts, 09:15:00 does not; a pull the gate reaches at 09:15 never goes out and is not a try; a pull out at 09:15
  finishes; Saturday 08:40 pulls, Sunday 17:55 does not; short history fails the check, no history is retried and reported; the
  bars worker at 08:40 asks no 1 second request. The raw deleted once packed: stored and not packed keeps the raw and only the
  last part, not asked again that day, asked the next window, at most once a day, never in trading hours; 404 and a time-out keep
  everything (no new ask for 15 minutes after a time-out); packed true deletes the raw, its state and the part and `tickdays.txt`
  and `/diag` say packed; a failed day is never asked or deleted and stays in `rawOld`. The review fixes: a look at the folder
  run between the delete's two steps brings no day back and fails nothing, and the later session's chunk still goes; a day noted
  packed with its files left is not brought back and its files are deleted; a state file with no raw is not brought back; a chunk
  whose raw file is gone never throws and is said once; the asked file cannot be written and the day is still asked at most once
  a day; a 400 or 422 is asked again the next day, not the same day; a 200 with no "packed" keeps everything; a flagged day
  answered packed via the master is deleted; the morning window opens at `MorningStart` (00:00). `test/nt8-ticks.test.js` checks
  the code and the `dayState` words.

**2. A wording fix from the PR #77 review** (no behaviour change): the 1.42.1 entry below, its `live/COMPAT.json` note and the
comment in `live/league.js` `cleanDay` read as if The Desk's `folder.problem` text showed only when `ok` is not true. They now say:
The Desk's own `folder.problem` text is always shown; with no text, `ok` true is never a problem whatever `set` says, and only an
older Desk (`set` false, no `ok`) gets the page's sentence. Also `nt8/PROTOCOL.md` loses a doubled line, and its new tick file
sections say 0.6.13.

**3. The release:** `package.json`, the engine's header and `VERSION` 1.42.2; ChartBridge's `Version` 0.6.13 with its comment;
`live/COMPAT.json` page 1.42.2 and its history row (`minChartBridge` stays 0.6.2: the page needs nothing new from ChartBridge);
`nt8/PROTOCOL.md`'s title list and the tick file examples say 0.6.13; the version pins in the tests and `BarsHarness` take 0.6.13;
`test/nt8-record.test.js`: while ChartBridge is 0.6.13, every add-on file but `ChartBridge.cs`, `ChartBridgeBars.cs` and
`ChartBridgeTicks.cs` is checked byte for byte against 0.6.12.

## chart 1.42.1 (2026-11-02): the bar trail lines on the ticket, short; no false "folder is not set" warning with the League Mirror (page only, no F5)

In plain words: two small fixes on the page. The order ticket's bar trail line now says just "Bar trail ended" or "Bar trail
waiting for bars", so it fits the narrowest ticket at 1366 x 768 instead of losing its third line; ChartBridge's full words are in
the line's tooltip. And the League view and the Drone sky no longer say "The league's folder is not set" while the league is
working: The Desk reads WORK's League Mirror copy and says all is well, and the page now believes it.

Install: the PC updater installs the page from green main as usual; no F5 needed. Page only: no ChartBridge file changes, so
nothing needs a recompile. ChartBridge stays 0.6.12; `minChartBridge` stays 0.6.2 (COMPAT.json follows the page to 1.42.1).

**1. The bar trail ended and waiting lines on the ticket, short:**

- **"Bar trail ended", the reason in the tooltip** (`live/order-strategies.js` `barTrailNote`). Anthony 2026-11-02: the ended
  state reads just "Bar trail ended" on the order ticket. 1.42.0 showed ChartBridge's words up to their first colon ("Bar trail
  ended at the session close"), which wrapped to 3 lines in the narrowest ticket (219 px at 1366 x 768) and the panel cut the
  third line off. ChartBridge's whole reason stays in the line's tooltip and the line stays in the warning colour. "Bar trail not
  proven yet" and "Bar trail not running" are unchanged.
- **"Bar trail waiting for bars", the rest in the tooltip** (same function). Anthony 2026-11-02: while the bar trail waits for
  its first whole bars, the ticket reads just "Bar trail waiting for bars". 1.42.0 showed ChartBridge's whole words ("Bar trail
  waiting for 3 whole 5 minute bars"), which also wrapped to 3 lines at 1366 and lost the third. ChartBridge's words stay in the
  line's tooltip and the line keeps its plain colour. If ChartBridge says something for this state that is not about waiting, the
  ticket shows it as before.
- **Tests:** `test/order-strategies.test.js` checks the short ended line (with ChartBridge's words, with words without a colon,
  and with none); `smoke:strategies` checks the ended line at 1366 is at most 2 lines and fully inside the ticket's panel (height
  and width), with the whole reason in its tooltip and the warning colour (`strategies-bar-trail-ended-1366.png`). The same
  checks for the waiting line: short, ChartBridge's words in the tooltip, the plain colour, and other words for that state as
  before (unit tests); at 1366 at most 2 lines, fully inside the panel, exact text and tooltip, the plain colour
  (`strategies-bar-trail-waiting-1366.png`).

**2. No false "folder is not set" warning when The Desk reads the League Mirror:**

In plain words: the League view and the Agents panel's Drone sky said "The league's folder is not set on The Desk (Lab, Shadow
league, on WORK)." while the league was working. Since The Desk moved to HOMESERVER (2026-10-27) it reads the league from the copy
WORK's League Mirror task posts, so it has no folder set and says so (`set` false) while also saying all is well (`ok` true,
`source` "mirror"). The page now trusts `ok`: no warning then. Page only, no F5.

- **The page** (`live/league.js`, `cleanDay`): The Desk's own `folder.problem` text is always shown (trimmed to 200 characters as
  before), e.g. "The league's folder is not set, and no league files have arrived from WORK yet."; with no text, `folder.ok` true
  is never a problem whatever `folder.set` says, and only an older Desk (`set` false, no `ok`) gets the page's sentence, now "No
  league files have reached The Desk yet." (it no longer tells Anthony to set a folder on WORK). The League
  view and the Drone sky's warning both read this one value, so both are fixed.
- Tests: `test/league.test.js` (the mirror answer gives no problem and its day as read; set false with ok false shows The Desk's
  text, trimmed; a set folder that cannot be found shows The Desk's text; an older Desk gets the new sentence),
  `test/league-smoke.mjs` (a mirror-shaped answer shows the day with no warning; nothing to read shows The Desk's words; an older
  Desk shows the new sentence; screenshot `league-mirror-1366.png`), `test/agents-strip-smoke.mjs` (a mirror-shaped answer keeps
  the seats in the Drone sky with no warning).

## ChartBridge 0.6.12 and chart 1.42.0 (2026-11-02): Fit stop and target, the bar trail follow-ups, the bar trail line on the ticket

In plain words: each chart now has a small toggle next to the price scale padlock. On (the default) the chart zooms out to keep
your stop and target in view, as it always has; off, the chart stays where you put it and a stop or target off screen shows as a
small marker at the top or bottom edge with its price. The bar trail also got its follow-ups: an entry filled in the first moments
of a new session no longer has its bar trail ended by mistake. If your PC clock runs behind the market data, a fill in the first
moments of a new session that ChartBridge cannot yet place in its session ends its bar trail at once (the safe side), so the stop
never moves in the wrong session. The ticket's bar
trail line now fits (the full reason is in its tooltip). Two test checks that failed now and then (check:orders' Gap fallback, smoke:workspace's feed delay split) were fixed in
the tests themselves; the page and ChartBridge were right.

Install: the PC updater installs the page from green main as usual. ChartBridge 0.6.12 is a recompile: run the updater with
`-InstallChartBridge`, then F5 in NinjaTrader. The page works with ChartBridge 0.6.2 or newer (`minChartBridge` stays 0.6.2); only
the session fix needs 0.6.12.

**1. Fit stop and target, a toggle beside the price scale lock** (page only):

Anthony 2026-11-02: "an option to have the chart zoom out to fit the stop and target like it is now, but an option to toggle
that off as well, maybe near the lock on the bottom right". His answers: per chart, remembered with its layout the way the lock is;
on by default (today's behavior); off, the scale is never changed for a stop or target and a line off screen shows as a small
marker at the top or bottom edge with its price; the toggle beside the lock, the lock's size, look, hover and tooltip pattern.

- **The engine** (`src/chart-engine.js`): the `fitOrders` option (1.14.0, the auto-fit takes in every working order, bracket leg
  and planned line) can now change while the chart runs: `setFitOrders(on)`, `fitOrders()`, and `on('fitOrders', fn)` after a
  click on the new toggle (option `fitButton`, by default as `lockButton`). Turning it on fits the scale again unless the lock is
  on. Off, the auto-fit is the candles' (and the bubbles') only, exactly as with no orders.
- **The toggle:** 24 x 20 px, left of the padlock, the two centred together in the corner under the price axis (the padlock alone
  stays where it was). On: a top and a bottom line with an arrow out to each, quiet grey; off: the arrows folded in, in the locked
  padlock's gold. Tooltip "Fit stop and target: on. ..." / "Fit stop and target: off. ...".
- **Edge markers** (fit off): an order line off the scale is a marker at the plot's top or bottom right edge, the VWAP marker's
  shape in the line's own color and its axis tag's border ("STP 20,084.00", "TGT 19,999.50"; dashed for a stop or planned
  line), stacked farthest outermost, clear of the VWAP's marker; the corner readout keeps clear of them. `orderEdges()` returns
  them as drawn. The view never moves for them; lines in view draw and drag as before.
- **The page** (`live/live.js`): saved per chart in `live-fit-orders-v1` (`{ <paneId>: false }`, only the charts switched off,
  as `live-scale-lock-v1` keeps the locked ones), read at start and on a change in another window. A layout saved before this
  has no key and fits as it always did.
- Docs: `CHART_STYLE.md` (the price scale, the edge markers, the toggle beside the padlock), `README.md` (options, API, smoke).
- Tests: `test/fit-orders.test.js` (new: on takes in the stop and target, off the candles' scale exactly with edge markers at the
  right edge with their prices, stacking under the VWAP marker, the toggle's place and states, saved per chart);
  `npm run smoke:fit` (new, screenshots `fit-on.png`, `fit-off.png`, `fit-corner-on.png`, `fit-corner-off.png`,
  `fit-off-markers-top.png`, `fit-off-markers-bottom.png`); `smoke:headroom` checks the toggle beside the lock, saved and
  read back after a reload.

**2. The 1.42 fixes** (ChartBridge 0.6.12 and the page):

- **The session of a fill from its own execution** (`nt8/ChartBridgeStrategies.cs` PlaceStrategyLegs, `FillSession`,
  `StrategyExecution`; `nt8/ChartBridge.cs` Deliver). The session an entry first filled in was the earlier of the PC clock's and
  the latest trade's seen on its root, so an entry filled at 18:00:00.2 whose execution came before the session's first trade got
  the session before, and its bar trail was ended at once. It is now the session of its first execution's own time
  (NinjaTrader's `Execution.Time`, through `ChartBridgeTime.ToUtc` / `EtSeconds` and `SessionDay`, as every trade). When
  NinjaTrader has not listed the execution yet as the fill is handled, the old rule stands and the execution, when ChartBridge
  receives it, corrects the session; never for a bar trail already ended (never started again) or a session saved before a
  restart. An execution of a session before a trade already seen on the root ends the bar trail at once (the fill was handled
  after the open, so the open's trade could not end it), also when it is the session that was guessed. An execution delivered
  while the fill was being handled (after it read the list, before it saved the session) is not lost: the fill reads the list
  again and takes it by the same rules (`ExecSessionLocked`, shared with `StrategyExecution`). An execution is matched to its
  entry by the entry's order and its account, never by the order id alone. A guessed session before the latest trade's (the PC
  clock behind the feed) ends the bar trail at the fill itself, saved as `barEnded`, so a stop never moves in the new session
  when its execution never comes (every fallback ends the trail sooner, never later; a guess equal to the latest trade's session
  trails on). The fill and `ExecSessionLocked` share one rule (`SessionPassedLocked`). The strategies harness checks each of these
  (SIM-W6 to SIM-W11).
- **`session:` only for a bar trail** (`SessionFields`). managed.txt writes `session:<day>` and `barEnded` only for an entry whose
  strategy has a bar trail, so a rollback to ChartBridge 0.6.10 (which skips a line with them as unreadable and recovers that
  entry as unmanaged) affects only bar trail entries; a line 0.6.11 wrote for any other entry loses them at the next write. A
  bar trail entry with fills and no saved session is still recovered with its bar trail ended. `nt8/PROTOCOL.md` says both.
- **The strategies harness puts NinjaTrader's time zone back as it found it** (`StrategiesHarness.Run`), not null.
- **check:orders, "fallback, the last trades miss NinjaTrader's last minute only"** failed about 2 to 3 runs in 12 under load,
  on main too. The race was in the harness (`nt8/check/GapHarness.cs` TailKeptAfter), not ChartBridge: it answered the last
  trades with trades to 11:08:05 and fed the trades from about 11:08:03 live only after that answer, racing the load's Finish (a
  thread pool continuation) that marks the page ready. When Finish won, those trades were no longer held: they went out live and
  were also in the rebuilt minutes (28429 of 28386, 15 trades twice). NinjaTrader sees a trade live before it is in an answer
  (FirstMinute's "0.3.3 order"), so every trade to 11:08:05 is now fed before the answer and only later ones after it (held or
  live, once either way), and the read waits on the page's Pending lock (MarkReady sends "ready", the released trades and the seam
  under it) instead of a 50 ms sleep. Under heavy load a second cause showed: the case's page, never drained since the first
  case, held data older than 5 s and ChartBridge closed it as not keeping up (by design), dropping the load's history; this
  case, Fallback, Race and Timeouts now start on a fresh page, as the later cases already did. The check itself is unchanged.
- **smoke:workspace, "the feed delay split"** (5 checks failed on main). The page is right: since Flatten every account took its
  room in the top bar (1.34.0), the split "N ms = clock +2310 ms, real M ms" needs about as much room at 1920 x 1080 as the bar
  has, and the line follows its 1.24.0 rule (the split only while the bar has room, else "M ms real" with the split in the
  tooltip), as at 1366. Whether it fits at 1920 turns on the live numbers of the moment (the local delay and its p95 among
  them), so the smoke takes either outcome there, each checked by that rule, and checks the split, its colours and the note's
  give-way at 2560 x 1440, where the bar always has room. No page change.
- **The bar trail line on the ticket fits** (`live/order-strategies.js` barTrailNote and managedLine, `live/workspace.js`
  setText). ChartBridge's whole reason ran to 8 lines in a ticket 2 cells wide at 1366 x 768 and the panel cut it off after
  "Bar trail not proven yet:". The ticket now says ChartBridge's words up to their first colon ("not proven yet", "ended at the
  session close", "not running"), the whole of them in the line's tooltip, as the ticket does with long text; in the warning
  colour as before. "Runner 3T managing: 3 pairs · Bar trail not proven yet" is two lines at the narrowest ticket (219 px).

## ChartBridge 0.6.11 and chart 1.41.0 (2026-11-01): the bar trail exit option, a past day in the League view, a narrower 1 second request, the updater's DST edge

Four items. The bar trail is Anthony's task "Strategy creator: bar trail option" and his decisions of 2026-11-01. It needs
ChartBridge 0.6.11 (an F5; an older one refuses `barTrail` as an unknown key, so nothing is sent with a strategy it cannot run) and
a Desk that takes the `barTrail` key in its strategies document (the Desk of the Sunday 11-01 release refuses it, and the
Strategies screen says so and keeps the edit). See `nt8/PROTOCOL.md`, "The bar trail". ChartBridge 0.6.11 is a recompile (F5);
the page works with ChartBridge 0.6.2 or newer (`minChartBridge` stays 0.6.2), only the bar trail needs 0.6.11.

**1. The bar trail exit option** (ChartBridge 0.6.11 and the page):

- **Bar trail in Settings > Order Strategies** (`live/workspace.js`, `live/order-strategies.js`): instead of Trailing (one trail per
  strategy), the stop behind the lowest low (a long) or highest high (a short) of the last 1 to 50 completed bars, an offset of 0
  to 100 ticks beyond, optionally only once the open profit reached 0 to 2000 ticks. Bars: Minute bars of any size that divides the
  hour (1, 2, 3, 4, 5, 6, 10, 12, 15, 20, 30, 60) or NinjaTrader's Range bars of 1 to 400 ticks. Tick and volume bars are not
  offered (Anthony: not now). The Desk's document gains `barTrail {bars, offsetTicks, type, size, startTicks}` (absent without one);
  ChartBridge gets `barTrail`, `barTrailOffset`, `barTrailType`, `barTrailSize`, `barTrailStart`.
- **ChartBridge builds the bars itself** from its live trades (New York wall time), moves the stop only at a bar close, never
  loosens it, never at or through the last trade, under every rule breakeven and trailing follow. Partial bars (after a start or a
  feed drop) are never used.
- **Phantom range bars are ignored** (Anthony: the stop is never moved to a price that never traded). The rule: a phantom bar is a
  range bar no trade was in; ChartBridge builds the bars trade by trade and knows this exactly (the bars one trade makes to fill a
  jump of more than one range, all but the one holding the trade). They are never counted among the last N bars, and every bar
  the trail uses counts by the highest and lowest prices that traded in it, not NinjaTrader's drawn edges at exactly the range.
- **Range bars from the session open, else "not proven yet"**: a range bar counts only once ChartBridge's build is proven
  NinjaTrader's own (from the session's first trade when ChartBridge saw the session open, or a swing of more than the range each
  way, the page's `RangeSync`). Until then the stop stays where it is and the ticket says "Bar trail not proven yet: ..." in the
  warning colour (`managed` gains `barTrail {state, text}`). A feed drop makes them unproven again.
- **The bar trail ends at the session close** (Anthony: all trades close by the end of the day): at the next session's first trade
  every bar kind starts over with nothing from the session before, and an entry still open then is no longer moved by the bar trail
  (the stop stays where it is; the ticket says "Bar trail ended at the session close"). ChartBridge does not flatten an Order
  Strategy position at the close, as before (its stop and target stay working).
- **Nothing unsupported fails silently** (the known issue "the 17th kind fails silently"): ChartBridge builds at most 16 bar kinds
  a market at once; a kind no live entry uses now gives its place, and an entry that would need a 17th kind in use at once is
  refused at placement with the reason (it used to be taken and never moved). The page never reads an unknown bar type as minute
  bars, names it in the refusal ("tick bars are not supported"), and the Strategies screen names any strategy in The Desk's
  document it cannot use, and why ("Not shown, this chart cannot use it: ...").
- Tests: `nt8/check/StrategiesHarness.cs` (minute and range bars, the phantom rule, a jump of several ranges, not proven yet, the
  session close, the 17th kind), `test/order-strategies.test.js`, `npm run smoke:strategies` (the ticket's bar trail line, screenshot
  `test/out/strategies-bar-trail-not-proven-1366.png`).
- **The review of PR #75** (the safe side: when ChartBridge cannot tell, the stop is not moved):
  - **A restart never lets an earlier session's trade keep its bar trail** (HIGH 1, `nt8/ChartBridgeStrategies.cs`). Before, the
    session close lived only in memory: an entry filled 10-29 with a bar trail, ChartBridge restarted, and the 10-30 session moved
    its stop. `managed.txt` now keeps, as optional fields after `merged`, the session the entry first filled in (`session:<day>`)
    and `barEnded` (written at once when it ends); a line without them reads as before. A recovered entry keeps its bar trail ended
    when it was saved ended, filled in an earlier session than now, or has fills and no saved session (an older line); its
    breakeven and tick trail resume as before. The first trade seen after a start also ends the bar trail of an entry filled in an
    earlier session (ChartBridge restarted before the close). A same-session restart still resumes the bar trail.
  - **A feed down across the 18:00 open never makes the first bar whole or range bars proven** (HIGH 2, `nt8/ChartBridge.cs`,
    `nt8/ChartBridgeStrategies.cs`). Every feed drop marks a gap on its root, now also one while the market is closed (it used to
    return before the bar trail heard of it); a trade of the same session more than 10 seconds later clears it. The next session's
    first trade with the gap still marked starts every bar kind over as after a drop (the first minute bar partial, range bars not
    proven) instead of as a session seen from its open. A ChartBridge started after 18:00 was already safe (its first trade is not
    taken as the open); a test now holds that.
  - **A bar kind made for a placement is held until the placement ends** (LOW 3): until its entry is registered, no other kind
    (a resumed entry's, made on a trade) can take its place; the hold ends with the placement, sent or refused.
  - **Never a stop move while the position is not open** (LOW 4, breakeven, the tick trail and the bar trail; a gap
    older than this build): a move is sent only while the account holds a position on the stop's side; flat, the other side or not
    readable, it is let go (one Output line per stop) and the stop stays where it is.
  - The reviewer's two repro cases (R1, R2) are in `nt8/check/StrategiesHarness.cs` ("review of PR #75"), with a same-session
    restart, a restart at 17:30 before the open, an old `managed.txt` line, a start after 18:00, a drop in the 17:00 to 18:00 break,
    the kind held, and a flat position for both trails. `nt8/PROTOCOL.md` documents the fields, the gap rule and the flat rule.

**2. The League view opens a given past day** (page only, Anthony's task "League view opens a given past day"):

- **`?tab=league&day=YYYY-MM-DD`** (`live/league.js`, `live/workspace.js`; the link The Desk's Agent Stats day rows give) opens the
  League view on that session date, read only, from The Desk's `GET /api/chart-league?date=YYYY-MM-DD`. A reload keeps the day;
  closing the tab drops it from the address, so the next open is the live day.
- **The day is checked first:** the form, a real calendar date, not after the league's current session date (New York, from 17:00
  the next date, a weekend rolls to Monday). A bad one is said plainly in the problem line and the live day shows, and The Desk is
  not asked for it. The current session's own date is the live view; after 17:00 the session that just closed opens as a past day.
  A Desk answer with no date is never shown as the past day.
- **Labelled and honest:** "Past day YYYY-MM-DD · read only" with **Back to today**; the live status (positions, flags, the spend)
  is today's and not shown for a past day ("Seat (as of now)"); a day with no paper trade and no decision says "No league record
  for YYYY-MM-DD ... Not enough data to show that day." The chart counts a session as in its history only when it holds a bar of
  it (18:00 New York of the day before to 17:00) and says when it holds none.
- **Never on the live charts:** a past day is never drawn as the faint league marks, nor read by the Agents strip.
- Tests: `test/league.test.js`, `npm run smoke:league`, the fake Desk takes `?date=` (`test/fake-desk.mjs`). README and
  `CHART_STYLE.md` document the link.

**3. ChartBridge 0.6.11 asks NinjaTrader for a narrower 1 second range** (`nt8/ChartBridgeBars.cs`):

- NinjaTrader turns a by-date request's from into 12:00 AM of its date and answers whole trading days, so 0.6.10's request from
  the 18:00 open still brought the whole session before. The tick request for the 1 second bars now starts at 12:00 AM of the
  session's own date in NinjaTrader's time (never before the open): the session alone.
- **It must still reach the open:** an answer whose first trade in the session is more than 10 minutes after the open
  (`Cover1sMinutes`), or that has none, is never sent; one Output line says so and the next pass asks that session from the open
  itself (0.6.10's request). A restart tries the narrow request first again.
- `/diag` `bars.oneSecond.lastBuild` says which was asked ("the session's own trading day" or "from the open: the narrow request
  did not reach it"); `lastSent` keeps listing MNQ with NQ ("none yet" until The Desk takes a set). The 1-minute bars are
  unchanged. Tests: `nt8/check/BarsHarness.cs` (a stand-in NinjaTrader that answers whole trading days, the fallback, MNQ in
  `lastSent`), `test/nt8-ticks.test.js`.

**4. The PC updater's DST edge** (task #72, `nt8/update-pc.ps1`):

- `ConvertFrom-NewYorkTime` took this PC's calendar date as New York's. On a PC whose clock is not New York time the two differ for
  a few hours around midnight, and across a DST change (2026-11-01 00:00 to 04:00 UTC: New York still on 10-31, daylight time)
  the daily checks and the status line were worked out with the other side's offset, an hour off. It now takes New York's own
  date at that moment (this PC's clock, or a UTC time), so the daily triggers, the automatic run's check of them and `status`
  agree on every clock. A PC on New York time was never affected.
- Tests: `test/pc-updater.tests.ps1` pins the DST end (2026-11-01) and DST start (2027-03-14) edges, each as a UTC moment and as
  the same moment on the PC's clock, and checks the status line and the triggers made for the same moment agree. The status
  test builds its stand-in triggers for the day it asks status about (made today they are an hour off 2026-10-23's on a clock
  that is not New York's once New York's DST has ended, and status then rightly says DRIFTED).

## ChartBridge 0.6.10 and chart 1.40.0 (2026-11-01): the account lifecycle (Blown and Promoted), ONH and ONL, the NQ tick file

Anthony's decisions of 2026-10-30 (D1 to D5, the contract shared with The Desk): a prop eval is marked **Blown** or **Promoted**
by hand, on The Desk's Prop card or in the account's drawer here; both take it out of its group and the copier and off the chart's
lists, and its history stays on The Desk. With it, the audit of the accounts NinjaTrader no longer lists (a blown eval the firm
takes away): ChartBridge accepts remove-only changes for them, never a join. ChartBridge 0.6.10 is a recompile (F5). The page works
with ChartBridge 0.6.2 or newer (`minChartBridge` stays 0.6.2): with an older one, what ChartBridge cannot do for an account it does
not list is refused and the page shows the refusal once. The release also brings the overnight high and low on the chart (ONH and
ONL), no false restart alarm on a new Order Strategy entry, and the NQ tick file to The Desk (a new add-on file,
`nt8/ChartBridgeTicks.cs`, listed in `nt8/install-files.json` with the other add-on files, so it goes in AddOns before the F5).

- **Blown and Promoted in the account's drawer** (`live/accounts.js`): shown only for an account The Desk has a prop account for.
  `/api/chart-accounts` does not say that outright, so the page reads it from the row: an `outcome` already set, an account type
  (The Desk gives every typed account its Prop card, D5), or a number taken from a linked prop account (`source` `prop`). A click
  asks first in the page, then sends `PUT /api/accounts/{account}/outcome` to The Desk (as the account type's PUT: `cors`, no
  credentials). Once marked, a BLOWN or PROMOTED pill; Undo is on The Desk's Prop screen.
- **ChartBridge brought into line** (the window's feed): for every `/api/chart-accounts` row with an `outcome`, one step at a time,
  each an existing message: out of its group, its copier follower off, then removed, then hidden. Out of its group waits, as Hide
  does, until an account NinjaTrader lists is flat with no working orders, so a Promoted eval still in a group trade stays in the
  group and a group Close or Flatten still covers it; the Accounts tab says "waits until <name> is flat with no working orders" and
  the step goes by itself once it is flat (an account NinjaTrader does not list leaves at once). Each step is asked once per
  outcome; a refusal is shown on the Accounts tab and in the Log and never sent again in a loop; a step ChartBridge would refuse
  anyway (Hide of an account in a trade, `accountChecks` off) is shown and not sent. Undo changes nothing on ChartBridge (D4: it does
  not rejoin its group).
- **Not in NinjaTrader now** (Accounts tab, audit 8): every group member or copier follower ChartBridge does not list, with Remove
  from group, Turn follower off or Remove follower, Blown and Promoted; and the accounts ChartBridge 0.6.10 keeps that NinjaTrader
  has not had connected this session (folded), with Hide.
- **Show says what it does** (audit 5): Show of an account NinjaTrader has not had connected this session no longer vanishes: the
  note and the tooltip say it is listed once NinjaTrader has it connected, and until then it is under Not in NinjaTrader now
  (ChartBridge 0.6.10's `notListed`, and a `status` line).
- **The Multi-Account panel** (audit 6): the chip of a member NinjaTrader does not list says "not in NinjaTrader now" (not "set its
  type on The Desk first"), is offered no bench move ChartBridge would refuse, and has Remove (out of the group, a second click
  sends it). It sits out every entry, so the trading lane's count and dollars at risk leave it out.
- **ChartBridge 0.6.10, remove-only for an account NinjaTrader no longer lists:** `accountGroup` with no group for a member that is
  not listed (audit 1; joining still needs it listed); `copierFollower` off for a follower that is not in NinjaTrader, then Remove as
  before (audit 2; a copier record of its own part on that account still holds it, until it is done or ChartBridge restarts), so
  Re-arm no longer counts a dead follower; Hide of an account NinjaTrader does not list is no longer held by what it was last seen
  with (it comes back by itself, unchecked, if NinjaTrader lists it holding anything); an agent's group with a member not in
  NinjaTrader is no longer refused (audit 3; the member sits out each trade, the claims by name still apply).
- **Hide takes a member out of its group** (ChartBridge 0.6.10, audit 4): in the same step, its bench place and its own rules with
  it, under the groups lock order (`ChangeGate`, `GroupEntryLock`, `PlaceLock`); a failed `groups.txt` write that is undone leaves it
  in its group and not hidden. One kept after a failed write (something traded on it during the write) is checked again: holding
  anything now, it stays out of its group (as kept) but is not hidden, and the reply says "left its group; not hidden: it is in a
  trade now; Hide it once flat"; the page asks Hide again by itself once the account is flat (at most 3 times an outcome). Harness
  cases for both, and for Hide of a member NinjaTrader does not list.
- **A group preview sizes as the entry places** (ChartBridge 0.6.10, audit 7): a member gate 2 refuses (hidden, not checked, Gone)
  sits out the preview with that reason.
- **Update floors from The Desk never lowers a floor on its own** (C-A, `live/accounts.js` `floorPlan`): each row shows ChartBridge's
  floor now beside The Desk's; a floor lower than ChartBridge's (or with ChartBridge's not known), or one The Desk does not mark as on
  net P&L (`/api/chart-floors` `basis` gross, or none), goes only when Anthony ticks it in the confirm. ChartBridge still refuses a
  minimum below the starting floor. `test/floors-safety.test.js`.
- **Nothing The Desk rejects inside a 200 answer is dropped unseen** (C-B, ChartBridge 0.6.10): each fill or order event in The
  Desk's `rejected` list is appended to `rejected_fills.jsonl` or `rejected_orders.jsonl` (next to `config.txt`) as it was sent, with
  The Desk's reason first (`desk_reason`), as a malformed one already was; `/diag` counts them and names the file, and the Account
  page reads `/diag` each minute and says how many and where. The keeping runs before the batch leaves the queue and never throws
  out of the send: a failure in it is logged and counted in `/diag` (`desk.keepRejectedFailed`, `orderRecord.keepRejectedFailed`),
  and the batch The Desk took is never sent again. A reason with an escape the keeping cannot undo is kept as The Desk sent it.
  `test/desk-send.test.js`, `nt8/check/RecordHarness.cs`.
- **A group's trade tags go only to the members that trade** (C-D, `live/workspace.js` `groupTagMembers`): never a benched member,
  never a copier follower (on or off). `test/group-tags.test.js`.
- **The Desk hears which accounts ChartBridge lists** (Sunday item A, `live/accounts.js` `listedPlan`): so a new account shows on The
  Desk's Prop > Accounts before its first fill, the page sends `PUT /api/chart-accounts/listed` with the names ChartBridge lists
  (Sim and Playback left out, at most 200, sorted): once a page load when ChartBridge's accounts arrive, and whenever the list changes
  (checked each minute with The Desk's rows). Never when the window does not read The Desk or the list is empty; a failure waits for
  the next minute, and a `404` (an older Desk) stops it for the page load. `test/listed-accounts.test.js`, `npm run smoke:accounts`.
- **The Account page says when this PC sends no fills to The Desk** (C-C): `postFills` is off by default in `config.txt` (the default
  stays); the page reads `/diag` `desk.postFills` and, when it is off, says above the rows "This PC does not send fills to The Desk:
  its trades are missing from The Desk's stats." `test/desk-send.test.js`.
- **A label never reads as another account** (C-E, the Accounts tab): a label equal (ignoring case) to another account's label or to
  another account's own name is refused with why, and a row with a label shows the account's own name beside it, not only on hover.
  `test/labels.test.js`.
- **The Room cell shows both limits on one line** (Anthony 2026-10-29, the Accounts tab): `DD $1,800 · D $647`, the drawdown room
  first, the tighter of the two in amber; one limit alone when only one exists (`DD $1,000`, `D $1,200`), `-` when none. The bar under it
  shows the drawdown room; the hover still names each figure's source. `test/room-cell.test.js`.
- **A group's chart shows its fills** (Anthony 2026-10-30, `live/live.js`, `live/order-ticket.js` `groupFillMarks`): with a group as
  the ticket's account, past entries and exits showed no marks (the chart matched fills to the group's name). Now one mark per group
  fill, drawn as a single account's (the same Fills switch and open-trade rule): at the members' average price, the contracts summed;
  its hover lists each account's own fill. The page's fill messages carry no decision id (ChartBridge 0.6.9 kept every page message
  as it was), so a group fill is the members' fills of one side within 2 s of its first. The group's current members count (benched
  ones too); an account that has left the group is no longer drawn on the group's chart (its fills stay on its own). A single
  account's chart is unchanged. `test/group-fill-marks.test.js`, `npm run smoke:group-ticket`.
- **ONH and ONL, live overnight and locked at 9:30** (chart 1.40.0, `src/chart-engine.js` `overnightRange` and `onLines`,
  `live/live.js`, the demo): the overnight high and low go live, then lock, the way the IB does. Drawn from the session's 18:00
  start, from the 1-minute bars on every view: long dashes (12/5) while forming, solid from 9:30:00. No line when the history does
  not reach back to 18:00, when ChartBridge reports a feed drop in the window, or with no Globex session; the status line says why.
  `CHART_STYLE.md`, `test/onh.test.js`, `npm run smoke:onh` (screenshots).
- **No false restart alarm on a new strategy entry** (ChartBridge 0.6.10, `nt8/ChartBridgeOrders.cs`): NinjaTrader reports a new
  order the moment it is made, before ChartBridge has registered it, so a new Order Strategy entry could raise "could not be resumed
  after the restart". ChartBridge now holds a Placing mark on the entry's tag from just before the order is made until it is sent or
  refused, and leaves an entry this run is still placing out of the restart recovery. A real restart still recovers and reports
  orphaned entries. Harness case `PlacingNotRestart` (`nt8/check/StrategiesHarness.cs`), a `PROTOCOL.md` note. No order is placed,
  changed or cancelled differently.
- **The NQ tick file to The Desk** (ChartBridge 0.6.10, new `nt8/ChartBridgeTicks.cs`; Anthony's decisions of 2026-10-29): on with
  `bars = on` (`tickFile = off` turns only it off, `tickFileMaxMB`, default 2048, bounds the `ticks/` folder). Every NQ trade
  ChartBridge receives goes on a bounded queue (a full queue drops and counts, never waits) and a thread of its own writes it to a raw
  file per session and contract; no request to NinjaTrader for this. Every 3 minutes the raw is cut into chunks (the same bytes when
  sent again) and posted to The Desk's `POST /api/ticks/chunk`. After the close, in the 1 second bars' window and through the gate,
  one tick request per captured session is checked second by second against the live capture and sent to `POST /api/ticks/day` in
  parts. The raw is deleted only when the check passed and The Desk says stored and packed; a day The Desk did not store is kept and
  sent again 15 minutes later, 3 times, then set aside (kept, `/diag` says so). Lost trades and feed drops are flagged on every chunk
  they touch, after a restart too; there is never more than one cutter or writer after a restart; the folder's size counts the day
  files waiting. `/diag` `tickFile`. Packing is the data caretaker's on HOMESERVER. `PROTOCOL.md` "The NQ tick file to The Desk",
  `nt8/check/BarsHarness.cs`, `test/nt8-ticks.test.js`.
- **The 1 second bars' request starts at the session's open** (ChartBridge 0.6.10, `nt8/ChartBridgeBars.cs`): in NinjaTrader's time,
  instead of 12:00 AM of the open's date, which NinjaTrader widened to the whole session before.
- **A tick chart that got no history at the open asks again once** (ChartBridge 0.6.10): a Range or seconds load that went live with
  no tick history because NinjaTrader had not answered yet is told once to load again (`historyLate`) when that late answer frees
  the gate. Never from 09:25 to 16:00 New York on a weekday (so a reload can never land just after the open), at most once a page and
  instrument in 5 minutes, and only for a load that is still the page's. Harness `GateLateAtOpen` (`nt8/check/WindowHarness.cs`).
- **`/diag` shows what the install jobs check** (ChartBridge 0.6.10): `bars.pc` and `bars.pcFrom`, the PC name every Desk message
  carries and where it came from (`config.txt` `pc` or the computer name); `bars.oneSecond.lastSent` lists every contract the 1
  second pull covers, MNQ as well as NQ, with the latest session taken or "none yet".
- Tests: `test/lifecycle.test.js` (the pure parts, the feed's steps against a fake ChartBridge, the PUT); harness cases in
  `nt8/check/GroupsHarness.cs`, `CopierHarness.cs`, `AccountsHarness.cs` and `AgentHarness.cs`. `nt8/PROTOCOL.md` "The account
  lifecycle (0.6.10)"; `CHART_STYLE.md` for the new controls.

## chart 1.39.2 (2026-10-27): a benched account sits out with no confirm; a chart's dragged room is its own (page only, no F5)

Page only, no F5: no ChartBridge file changes, so nothing needs a recompile. ChartBridge stays 0.6.9; `minChartBridge` stays
0.6.2 (COMPAT.json follows the page to 1.39.2).

- **A group entry with an account on the bench goes out at once** (`live/trade.js`; Anthony 2026-10-27: "I moved the account
  off the group when it hit its max loss ... that account is supposed to just sit out"). Since 1.34.0 the confirm opened
  whenever any member sat out, and a member Anthony put on the Bench in the Multi-Account panel sits out every entry by design,
  so every entry asked. Now a member out only because it is benched (ChartBridge's `benched: ...` reason) counts as no issue:
  when every other member takes the entry it is sent at once, as when all take it, and the note says who sat out ("On the
  bench, sat out: ..."). Any other reason to sit out (its room too small, not connected, a hedge refused) still opens the
  confirm, as before. ChartBridge still refuses the whole entry if a size changed since the preview.
- **Dragging the room right on one chart no longer moves the others** (`live/live.js`, `live/workspace.js`; Anthony
  2026-10-27: "when I click and drag my minute chart all the charts move together on the drag ... the others should stay
  fixed"). Since 1.37.0 a drag in the gap right of the last bar set Settings' room for every chart, so on release every chart
  following live jumped to it. On his NQ 1 day chart, narrower than the 1 minute chart's new room, every bar went off screen
  and the price scale stayed on a range around 0 with no candles (it fits only bars in view). Now the dragged room is that
  chart's own (saved per chart, `live-pane-room-v1`); the others and Settings keep theirs. A room picked in Settings, a preset
  or Custom, sets every chart to it again and drops the charts' own (Anthony's pick of the two ways).
- **The room drawn is never wider than 80% of the plot** (`src/chart-engine.js` `roomNow`): the last bar always stays on
  screen, whatever room is set. The room asked for is kept as set (Settings shows it); only how much of a narrow chart it
  takes is capped. The gap drag stops at that cap too (the review), so it never saves a width it cannot show and dragging
  back right moves it at once.

## chart 1.39.1 (2026-10-25): the agreed follow-ups (page only, no F5)

Page only, no F5: no ChartBridge file changes (`nt8/*.cs` are the 0.6.9 files, byte for byte), so nothing needs a recompile.
ChartBridge stays 0.6.9; `minChartBridge` stays 0.6.2 (COMPAT.json follows the page to 1.39.1). The PC updater
(`nt8/update-pc.ps1`, PowerShell only) changes too; a PC picks it up at its next `-InstallChartBridge` or `register`, as
always.

- **A tall Indicators menu stays below the top bar and scrolls inside itself** (`live/live.js`, `live/live.css`). The menu
  already stopped below the top bar when taller than the window; its gear card did not keep to the screen: at 400 px wide it
  sat off the left edge (x -299 to 1), a card taller than the room ran past the window's foot, and a window made smaller while
  the menu was open left both where they were. Now, in the workspace: the menu and the gear's card stay between the top bar
  and the window's foot, placed again when the window is resized; a card taller than that room scrolls inside itself; where
  the menu and the card do not fit side by side (400 px), the card sits in the menu's list under its row, as on a host's
  chart, scrolled into sight. Nothing changes at 1366 x 768 and up but the card's height cap. CHART_STYLE.md says so. On
  45a422a the menu itself never went under the top bar in this environment (1366 x 768, 1366 x 620, 400 x 768, each chart of
  the default layout, 9 indicators on, every gear open): the exact case reported was not reproduced; the new smoke checks it.
- **Order labels: the label under a still mouse keeps its row** (`src/chart-engine.js`; the reviewer's probe). A new order
  arriving at the same price, earlier in the order list, took the row at the line from the label the mouse rested on (the
  stack places the orders in their order), so the next press moved the new order. The label under the mouse (its body, its
  x, its add cells) is now placed first in the row it is drawn in, as a pressed one is, until the mouse moves off it or leaves
  the chart. A hover alone moves no label (it and the label kept after a drag, labelFirst, are both where the last frame drew
  them); after Escape or a press that moved nothing the label goes back to its row before the press. Only which label a hover
  or press finds changes: the events (orderMove, orderCancel, orderPlace, orderPlanAdd) and what the page sends for them are
  unchanged. `orderHandles()` gains `y` (each order's line, read only, for the smokes). CHART_STYLE.md says so.
  The review of #72 (HIGH): the kept row was measured against this frame's line, so when the price scale moved under a still
  mouse (auto-scale on a new high or low, a scroll back in time, a zoom) the label stayed at its old screen height and left its
  line (the reviewer's probe: the line 427 -> 274 px, the label stayed at 418), and a drag from it would have landed the stop
  far from where Anthony aimed. The row is now kept against last frame's own line, so the label follows its line; the probe
  gives the label at 265 on the line at 274. `smoke:be-labels` rests the mouse on a stop label and moves the scale with a wide
  bar and with ArrowLeft: the label stays on its line (4 checks fail on the engine before this fix), and a drag from it moves
  the stop by the mouse's distance.
- **The Drone sky's card closes when the mouse leaves** (`live/agents-sky.js`; the agents-strip flake "the card goes when the
  mouse leaves"). Root cause: the card's HTML is replaced while it is open (its live P&L; a click on a thought), and Chromium
  then sends no pointerleave to the card when the mouse leaves within about a frame of that replace (a probe: 0 leaves at 0 ms,
  1 at 20 ms), so the card stayed. A move of the mouse anywhere outside the card, the drones and the list now starts the same
  250 ms close. The smoke now holds the leave events back on purpose, so it fails every time without the fix and passes with
  it.
- **The five page smokes that failed on main** (found on 506dff1; run on 45a422a here):
  - `smoke:plan` (18 of 43): stale since 1.38.0's gutter stacking (2ccb2b1, CHANGELOG "Order labels at break-even"). Labels
    that would overlap stack 20 px apart off their lines, and a drag moves the order by the distance the mouse moves; the smoke
    grabbed the stacked stop label and moved the mouse to the new price's y, so the stop went 7 points the wrong way ("a stop
    goes on the loss side"). The drags now move from the label by the distance from its line to the price, and the "drawn at"
    checks read the line (`orderHandles().y`), not the label. 43 of 43.
  - `smoke:v038` (1): stale since 1.35.0 (159cca4, "The button shows once The Desk answers GET /api/chart-league"). The League
    tab's read-only probe of The Desk runs whatever the ChartBridge. The check now allows that one GET (and checks the League
    button stays hidden with no Desk); every other Desk or /bot-library request is still refused. 28 of 28.
  - `smoke:bot` (1, the pop-out window): stale since the fake bridge's seed loses EVAL-B's connection (PR #58). ChartBridge's
    alarm band then stays at the top until dismissed, over the Bot view's header and its Pop out button, so the click never
    landed (Playwright: "#wsAlertText ... intercepts pointer events"). The smoke dismisses it first, as Anthony would. 66 of 66.
    Not changed: whether the band should cover the Bot view's header (a look question for Anthony).
  - `smoke:kit` (2) and `smoke:screens` (1): both pass on 45a422a and on 506dff1 here (kit 8 runs, one with the CPU slowed 8 times; screens 5;
    also three at once). The kit's two checks most likely to fail on a busy machine were its light colour fades (a 1.6 s transition read after
    a fixed 1.8 s); they now wait for the colour, up to 6 s. The screens failure could not be reproduced and is not changed (its
    default port, 8797, is also member-rules', orders' and markup's, so two of them run at once collide).
  - The agents-strip flake: above.
- **PC updater** (`nt8/update-pc.ps1`, the hidden-register review; Windows PowerShell 5.1 as before):
  - **A task's command line is read as PowerShell binds it**: `-Name value`, `-Name:value` and `-Name: value`, any case, and the
    unambiguous start of a name (`-Rep`). An option given twice, a name that is no option of update-pc.ps1, or one that starts
    two (`-D`) is refused by name with the fix ("PowerShell refuses such a line before the script starts, so every run of the
    task fails ... update-pc.ps1 unregister, then register"): by register and the move to the hidden launcher, and by status
    ("TASK COMMAND REFUSED", a STOP). Before, a duplicate was read as its last value and `-Repo:x` was not read at all.
  - **status reads the task as Task Scheduler keeps it**: a Disabled task is a STOP; its last run with LastTaskResult in words
    (0 OK, 1 the updater's own STOP, running, not run yet, ended at the time limit); a result that means the run did not start
    or broke (a file not found, access denied, refused, any other code) is a STOP; and when the task's pinned copy sits in
    another state folder than this window's (another user's or another Documents folder), it says both folders and the task's
    own last run from its own state.json.
  - **pinned.json only after a successful register**: register now writes the launcher, registers the task, and only then
    pins the copy and writes pinned.json (with the daily times). A register that fails (Access is denied) leaves the pinned
    copy, pinned.json and the task as they were, and puts the launcher back byte for byte. The move to the hidden launcher
    already wrote pinned.json last.
  - **The `$hadLauncher` handling flagged in #66**: the launcher before a move was read as text and written back as ASCII, and
    a read that failed (a file another program holds) left `$hadLauncher` set with no text, so the put-back would have written
    an empty launcher over a good one. Now the old launcher is kept as bytes (`Save-LauncherBackup`), a read that fails stops
    the move before anything is written, and the put-back is byte for byte (`Restore-LauncherBackup`; register uses it too).
  - **8.3 short names** (CI of #72, windows-latest: the new 8.3 test failed): the own-run check said "the task does not run
    the pinned copy" for a task whose -File names it by its short name. Two causes in the code: the script's file name was
    matched as `update-pc.ps1` only (its short form `UPDATE~1.PS1` is not), and Test-SamePath relied on GetFullPath
    expanding short names, which .NET 4.6.2 and later do not. `Get-LongPath` now puts each short part (`RUNNER~1`,
    `UPDATE~1.PS1`) in its long form, part by part in its parent folder, on both sides of every comparison and for the file
    name; a path with no `~` (HOME's and WORK's) is returned exactly as given. The test built its path correctly.
  - The review of #72: a launcher whose read-back fails in register's first write is put back byte for byte, so "nothing
    changed" holds; the common parameters' short names (`-ea`, `-wa`, `-infa`, `-ev`, `-wv`, `-iv`, `-ov`, `-ob`, `-vb`, `-db`,
    `-pv`) are read as those parameters, never reported as unknown (and `-ea` with `-ErrorAction` is an option given twice).
  - **Tests** (`test/pc-updater.tests.ps1`): the options (both colon forms, case, a start of a name, twice, unknown,
    ambiguous; the list of names follows the param block); status's task state (Disabled, each result code, never run, another
    state folder); register stubbed: a failed register leaves pinned.json, the copy and the launcher byte for byte, and a good
    one registers the task while pinned.json is still the old one; a launcher held at the move is never written. On Windows
    only: **the 8.3 short-path test** (a folder, a file and a task whose -File names the pinned copy by its short name; a skip
    that says so where the volume makes no 8.3 names, instead of a pass on two equal strings) and **C4 of #68** (a throwaway task,
    S4U, re-registers itself through Register-HiddenTask from its own running instance: the run goes on to its end, the new
    definition is in place, its result is 0; a skip with Task Scheduler's own result where the runner does not start it). These
    two have not run yet: CI runs on a pull request or on main, and this branch has neither; on Linux they are skips.
- Tests: `npm test`: 930 pass, 0 fail (`pc-updater: 96 passed, 0 failed, 7 skipped` under pwsh: the 7 are Windows only). New
  smoke `npm run smoke:indmenu` (screenshots `indmenu-1366.png`, `indmenu-gear-1366.png`, `indmenu-short-1366.png`,
  `indmenu-400.png`, `indmenu-gear-400.png`); `smoke:be-labels` gains the probe and the scale moves (54 checks; the probe's 4 fail
  on the 1.39.0 engine, `BE_ENGINE`, and pass here). Every smoke in package.json (56 files) was run one at a time: 54 passed at once; `smoke:embed`
  failed one check (the menu's new resize listener was not removed by destroy(); fixed, 71 of 71) and `smoke:headroom` one check
  (the Jump to live icon after a scroll back, in a 330 s run); headroom passes again here, and on 45a422a, so it is counted as a
  flake of that run, not of this change.

## ChartBridge 0.6.9 (2026-10-24): the stats suite's Phase 2, recording only: 1 second bars, the order record, a decision id on group entries

Anthony approved Phase 2 of his personal stats suite on 2026-10-24 (SPEC_personal_stats.md: "ChartBridge sends NQ and MNQ 1 second
bars", "ChartBridge records every order", "Each fill of a group entry carries a decision id"). ChartBridge only: the page, the engine
and the chart version are unchanged (page 1.39.0, `minChartBridge` stays 0.6.2, COMPAT.json unchanged). **Needs a recompile (F5)** on
WORK and HOME: `update-pc.ps1 -InstallChartBridge` while flat (one new add-on file, `ChartBridgeOrderRecord.cs`, in
`install-files.json`). In Anthony's words for this release's spirit: "nothing else should change when it comes to functionality": it
only records more. No change to order placement, sizing, the copier, the agents, the bot, hotkeys or any order path
(`ChartBridgeOrders.cs`, `ChartBridgeStops.cs`, `ChartBridgeCopier.cs`, `ChartBridgeBot.cs`, `ChartBridgeAgents.cs`,
`ChartBridgeStrategies.cs` and `ChartBridgeMerge.cs` are the 0.6.8 files, byte for byte). The Desk's side is a separate job; until it
ships, The Desk answers 404 on the two new paths and ChartBridge keeps everything on disk and offers it again (nothing is lost).

- **1 second bars to The Desk** (`ChartBridgeBars.cs`, PROTOCOL "1 second bars to The Desk (0.6.9, contract v2)"): with `bars = on`,
  each full session's 1 second bars for NQ and MNQ (the 1-minute bars' front month plus contracts with fills, the same 17:05 New York
  run and the same start catch-up of the last 5 sessions), one row per second with trades: `[t, o, h, l, c, v, bv, sv]`, `t` the
  second's open in UTC ms. Built in one pass on NinjaTrader's thread from its 1 tick history (a bars job at the 0.3.5 gate, last of
  all, never beside a chart load; 180 s limit). The side of each trade by the live rule: the bid and ask NinjaTrader stored with the
  trade when usable, else the tick rule; the message says how (`sides.method`, `bidAsk`, `tickRule`, `mixed` or `none`, with counts).
  **Only from 16:15 to 18:00 New York on weekdays and on the weekend while the market is shut** (Saturday, Sunday before 18:00): never
  premarket, in regular hours or in the evening session; the start's catch-up and the sends wait for that window; one request a pass.
  Sent as parts of at most 1,500 rows (about 90 KB) to the new `POST /api/bars-1s` (v 2, tf `1s`), each part with the set id, its
  number, the count and the session's totals, so The Desk knows when a day is whole. Queued in `bars1s/` (written once; a `.sent`
  file notes each part taken), retried like the 1-minute bars, `sent_bars1s.txt`, `refused_bars1s.txt`, `rejected_bars1s.jsonl`.
  `bars1s = off` turns only them off; `bars1sRoots` names their roots. The 1-minute bars are unchanged, byte for byte.
- **The order record** (`ChartBridgeOrderRecord.cs`, PROTOCOL "The order record to The Desk (0.6.9)"): every order on every watched
  account, every type (market, limit, stop market, stop limit, MIT) and every change of its state, prices, quantity or fills, with
  its role, who placed it (`by`, as fills), account, instrument, side, qty, filled, limit and stop prices, the average fill price, and
  at submission and at each price change the bid, ask and last price ChartBridge knew then (each null with the reason when not
  known: another contract, none yet, stale past 60 s). To the new `POST /api/order-events` (v 1); `postOrders`, else it follows
  `postFills`. A `cb` id now has a per-start part (the stop record's known limit, fixed in the new record only). **The stop record
  (`POST /api/stop-events`) is unchanged** and runs beside it for The Desk already installed. The order event only adds a snapshot to
  a queue in memory (about 5 microseconds an event in the harness); the 10 s timer builds, saves and sends.
- **A decision id on group entries** (PROTOCOL "The decision id of a group entry (0.6.9)"): one id (`d` and 12 hex characters) per
  `groupOrder`, on every member's entry and its legs (they share the entry's tag), in the order record and as an optional
  `decision_id` on those fills to The Desk. Single-account entries have none (their fills byte for byte as before). Kept across a
  restart in `decisions.txt` (5 days). The only order-path code touched: around each member's existing `PlaceOrder` call (a thread-local
  set and cleared) and one line in `ChartBridgeGroups.NoteNewOrder`; the Output window's group entry line names the decision.
- `/diag`: `orderRecord` (with `observeMeanUs` and `decisions`), `bars.oneSecond` (its `lastBuild` with the trades outside the
  session left out and the request's from and to).
- **The independent review of #71** (no safety problem in the order path; byte-identity confirmed): the PC updater test's made-up
  versions are counted above the real ChartBridge; a new 1 second request starts only by 17:50 New York and the clock is read again
  after the pass's 1-minute requests and before each request; the order record's `nt_order_id` (NinjaTrader's id at each event, the
  one fills carry); `lastBuild` shows the trades outside the session and the request's span; `decisions.txt` saved by the account
  timer itself; the order record forgets ended orders one at a time and never-ended ones after 7 days, its event thread never moves the
  waiting lines, the file is appended to (written whole only after events left it), and a refused batch is halved and grows back;
  `check:orders` builds to a path of its own per run unless `CHARTBRIDGE_ORDERS_EXE` is set.
- **Rollout checklist (HOME first):** after `update-pc.ps1 -InstallChartBridge` and F5, (1) it compiles: NinjaTrader's
  `OrderEventArgs.Time` and `AverageFillPrice` and `Bars.GetBid`/`GetAsk` are used for the first time; (2) after 16:15 New York,
  `/diag` `bars.oneSecond.lastBuild`: the trades outside the session (NinjaTrader's answer may hold the day before too) and the sides'
  method (`bidAsk` means NinjaTrader keeps the quote with its historical trades); (3) `/diag` `orderRecord`: `deskHasNoOrderRecord`
  true until The Desk ships its side, `waiting` growing, nothing dropped; then WORK.
- Tests: `nt8/check/RecordHarness.cs` (every order type and change, the quotes at submission and when not known, the stop record's
  events identical to 0.6.6's, the queue, today's Desk's 404, a malformed event, 20,000 events' cost on the event thread);
  `GroupsHarness.cs` DecisionIds (a group entry to 3 made-up accounts: the orders sent and the page's messages byte for byte the same
  with the id off, 0.6.8's path, and on; one id on the 3 entries and a leg; the fills; a single entry has none; decisions.txt);
  `BarsHarness.cs` OneSecond cases (rows from made-up trades with the buy and sell split, gaps, the session's edges, NinjaTrader in four
  time zones, out of order trades; the parts; the request; the 1-minute message unchanged; regular trading hours; one a pass; a chart
  loading; today's Desk; a restart mid set; a refusal; 600,000 trades in one pass); `test/nt8-record.test.js`.

## chart 1.39.0 (2026-10-24): house style V2, black and gold, on the chart page and the Markup Studio

Anthony, 2026-10-24: "lets unify everything. I really liked the black gold look you showed and I think it should live
through our entire system." Candles: "my colors for candles change all the time, You can add a black and gold pre-set,
thats fine, but I change them - this is more of an overall theme change." Motion: "smooth everywhere where possible as far
as we can go." Page and engine 1.39.0; ChartBridge does not change (no F5): the page works with ChartBridge 0.6.2 and later
as 1.38.1 did (minChartBridge stays 0.6.2), so with 0.6.8.

- **The page chrome** (the workspace, its panels, menus, popovers, dialogs, the ticket, the Accounts and Multi-Account
  panels, the Agents panel's Drone sky, the League, Bot and Agent tabs' purple parts, the PIN pad, the Markup Studio, the demo
  page) takes The Desk's V2 tokens (TheDesk PR #48): the black ground with a faint gold glow, charcoal panels, warm greys,
  gold for the accent. Gold replaces the purple accent and the crimson everywhere: the logo (a black tile with a gold glyph
  and border glow), the wordmark, Armed (gold with dark ink), the armed chart ring, the LIVE account marks; the Account page's
  red room meter is the loss red. Green and red only for P&L and trade side. Pills for buttons and tabs, 14 px popovers and
  dialogs with a gold border, a gold hairline along the top of panels and cards and under the top bar.
- **The chart's own colors** in the default theme (ground `#050506`, regular-hours ground, grid, axes, crosshair, tags, the
  exit and live dots, Jump to live, the padlock, the delta divider, the Colors panel): V2, every floor and pair rule of
  CHART_STYLE.md kept (axis text 5.55:1, crosshair 3.57:1, divider 1.49:1, grid 1.14:1). The Background preset Dark is the V2
  black; a ground saved as the V1 default `#080B10` (a Reset or a pick of Dark before) is read as the default. Other grounds
  build their chrome from V2's surfaces and gold.
- **Candles unchanged**: the default candle colors and Anthony's saved colors are never touched. New candle preset **Black and
  gold** (`#D4B06A` / `#7A7468`; wicks and volume follow the candle colors; its bull is close to the value-area and PD POC level
  gold `#E0B45A`, which stay dashed lines with names and tags), passing every contrast rule on every ground; the
  three presets of before stay. Indicator colors unchanged (their defaults and swatches).
- **Motion (V2)**: one ease. Menus and popovers fade in, a dialog that asks nothing about orders fades in, the top bar's own
  buttons ease and lift, a tab bar's gold ink slides (`ChartMotion.syncInk`, the laptop layout tabs and the Studio's tabs), the
  PIN card fades in, the Studio's buttons and tabs ease. Never on a live value or an order control: the ticket, the order bar,
  Armed, Flatten, B/E, the order dialogs, the tape, the quote board, the account panels, positions, P&L and the chart stay
  still; every control takes its click on the first frame. Reduced motion (the system's, or the page's Less motion): none of it.
  The chart's own pan, zoom, scroll and Glide feel (the `motion` constants) is unchanged.
- **The V1 ground**: `#080B10` now reads as the V2 ground everywhere: the default theme, the Colors panel, and a chart preset
  saved before 1.39.0, which still shows as in use (`LivePrefs.presetSame`, through `ChartEngine.util.groundOf`).
- **Review of #70**: danger stays red (Flatten all, the NO STOP question's Send and Delete group never take the gold hover
  border; the Bot tab's switch to a LIVE account asks in the sell red, as the Agent tab's does); dialogs, the PIN card and
  the Studio's summary fade in without moving, so a button is never hit off its place; the Studio's Level marker in the level
  gold; the warnings' text its own amber `#FFE2B0`; the grid at 50% (1.14:1; at 45% it read 1.117:1, under the 1.12 floor);
  the stated figures corrected (Armed's ink on gold 8.19:1, the default bear 2.87:1 on the V2 ground); candles-same also on
  the default V2 ground.
- Tests: `test/v2-theme.test.js` (the preset's contrast on every ground, the default candles, no V1 purple or crimson in the
  chrome, the motion rules: off with reduced motion, never on a live part, no delay; the chart's motion constants; the ink);
  `npm run smoke:v2` (the same in a page, on the fake bridge: nothing moves on the live parts at rest, Armed or with a position,
  Buy MKT and Flatten all send within the click, a menu and a dialog take their click while animating, reduced motion and Less
  motion still); the theme, presets, kit and motion tests moved to the V2 values; `npm run smoke` shows the Black and gold
  preset (`test/out/desk-colors-blackgold.png`, `desk-blackgold.png`, sample data).

## Unreleased (2026-10-23): the PC updater reads HOME's hand-made launcher; logon type refused by name

`nt8/update-pc.ps1` only (no page or ChartBridge change, no version bump, as the other 2026-10-23 updater entries below).

- **HOME's launcher** (FROM_HOME_2026-10-22_hidden_tasks): `C:\SchwabDesk_bulk\hidden\ChartEngine_Updater.vbs` runs
  `cmd /c "cd /d "<updater\bin>" && "<powershell.exe>" ... -File "<pinned update-pc.ps1>" update -Repo <clone>"`, with
  `cmd /c` and no `/s`. The parser takes off the quotes around the whole after either `cmd /c` or `cmd /s /c` (WORK's),
  then the `cd /d ... &&`. Tested with HOME's exact line (the user's name left out): read, and moved by the task's own
  run to its own launcher with 09:00, 17:00 and sign-in, `-Repo` kept, the hand-made `.vbs` left on disk.
- **A task that does not run only while signed in is refused by name** (review C3 of #68, as Bot-Lab's
  Get-PrincipalProblem): the move to the hidden launcher (`-InstallChartBridge`, the task's own run) and every change of
  the daily triggers refuse a task whose logon type is not Interactive ("the task runs with logon type S4U, not
  Interactive (only while signed in)"), or cannot be read, and change nothing. `register` makes it Interactive.
- **Which run changes the triggers, said plainly** (review C1 of #68): a run of the clone's copy changes no trigger and
  says so; the pinned copy (`$u` in the README) run by hand counts as the task's own run when the window is not
  elevated and runs as the task's user. Docs only; the checks are those of #68.
- Tests: HOME's exact line read and moved; logon type S4U or unreadable refused, in the move and in a trigger change.

## Unreleased (2026-10-23): the PC updater checks twice a day, at 9:00 AM and 5:00 PM New York time

`nt8/update-pc.ps1` only (no page or ChartBridge change, no version bump, as the other 2026-10-23 updater entries below).

- **Two daily checks, and at sign-in** (Anthony 2026-10-23: every updater checks for updates twice a day, at 09:00 and
  17:00 New York time, and at sign-in). `-DailyAt` takes a list, `09:00,17:00` by default; one time given by hand
  (`-DailyAt 08:30`) is one daily check. `register` writes the sign-in trigger and one daily trigger per time, each as
  local wall-clock time with no UTC offset, as before.
- **pinned.json** carries `dailyTimes` (the list) and `dailyAt` (its first time, which a pinned copy older than this change
  reads alone). A pin written before this change (`dailyAt` only) reads 09:00 and 17:00 when it held an old default
  (09:00 or 17:05) or no time; another single time is kept. `-InstallChartBridge` re-pins with the times it reads.
- **The check of the daily times** (`Sync-DailyTrigger`, every update run) keeps every daily trigger on its New York time
  across DST and time zones, as it kept the one. Every change of the triggers, a move as well as an add, is made only in
  the task's own run (Anthony 2026-10-23, as Bot-Lab's updater): the task runs the pinned copy and this run is that copy,
  not elevated, as the task's user. A run of `update` by hand changes no trigger and says so in update.log and `status`.
  More daily triggers than times, or none, are left to `register` and said.
- **A PC registered before gets the 5:00 PM check by itself, after its next `-InstallChartBridge` or `register`.** The
  automatic path never changes the pinned copy the task runs, so the new code first runs on a PC once one of those pins
  it (`-InstallChartBridge` run from the old pinned copy pins the new one too). From then on, the task's next automatic
  check adds the missing 17:00 trigger to its own hidden task in place: a change of the schedule only (the action, the
  launcher and the pinned copy stay as they are), and only in the task's own run: the task starts through its own
  hidden launcher, which runs the pinned copy, and this run is that copy; the run is not elevated; the task runs as
  this user. Anything else is refused by name in update.log and `status`, and changes nothing. A task not yet on the
  hidden launcher still moves only at `-InstallChartBridge` or `register`, as before, and gets both daily checks then
  (its 17:05 or 09:00 becomes 09:00 and 17:00; another time is kept).
- **Hand-made launchers are read, and moved by the task's own run** (WORK's 0.6.8 install, 2026-10-23: the #66 move
  said "does not run update-pc.ps1" on WORK and HOME, whose tasks run `wscript.exe` on a hand-made
  `C:\SchwabDesk_bulk\hidden\ChartEngine_Updater.vbs` since 2026-10-22). A launcher's Run line of the form
  `cmd /s /c "cd /d "<folder>" && "<powershell.exe>" ... -File "<pinned update-pc.ps1>" update -Repo <clone>"` is now
  read (the outer quotes `/s` takes off, then the `cd /d ... &&`), so `register` and `-InstallChartBridge` keep its
  `-Repo` and move it. And the task's own automatic run moves a task behind a `.vbs` in `C:\SchwabDesk_bulk\hidden`
  (with or without `//B`) to its own launcher, with 09:00, 17:00 and sign-in, through the same move: `-Repo` kept, and
  refused by name (one WARN line, nothing changed) when the window is elevated, the task runs as another user, its
  script is not the pinned copy, or its command is anything but `update -Repo` (an option the launcher would drop). Only
  when this run is the pinned copy. The hand-made `.vbs` stays on disk. A plain `powershell.exe` task still moves only at
  `-InstallChartBridge` or `register`. Tested with WORK's exact `.vbs` line.
- **Never two updates at once.** Two daily triggers and the sign-in trigger start the same task: Task Scheduler never
  starts it twice at once (IgnoreNew), and every run takes `updater.lock` (held open, no sharing) before it does
  anything; a run that finds it held says busy and changes nothing.
- `status` prints one line per daily time: the New York time, its time on this PC's clock and its next run; a time with
  no trigger yet, a daily trigger that is none of them, and why the last run left the triggers alone.
- Tests: the stubbed add (the sign-in trigger kept, the action, launcher and pinned.json untouched), each refusal (not on
  its launcher, elevated, another user, not the pinned copy), both there, both drifted, too many or none, a time given by
  hand, a refused change; `-DailyAt` as a list and through `-File`; old pins of each kind; register with two times; the
  migration with two times; and, on Windows, a real throwaway task registered with both, moved back from a drift, and
  given its 17:00 trigger in place.

## ChartBridge 0.6.8 and chart 1.38.1 (2026-10-23): the history gap after a reload, the League chart and the Drone sky on NQ

Two live bugs on WORK (2026-10-23, page 1.38.0, ChartBridge 0.6.7), and Anthony's choice for the League chart. ChartBridge 0.6.8
is a recompile; the page works without it (`minChartBridge` stays 0.6.2). Only ChartBridge's market data and history path
changes: nothing on any order path (ChartBridgeOrders.cs and the other order files are untouched; `npm run check:orders` passes).

- **The gap after a reload** (an NQ 1 min chart with no bars from about 10:40 to the live bar at 11:08; a 5 min chart the
  same from about 10:25 to 11:05). Verified in the Mono harness on the 0.6.7 code first (`nt8/check/GapHarness.cs`, the same
  case: NinjaTrader's minute answer ending 28 minutes before the clock, its 20,000 last trades starting after that, 28
  minutes of live trades seen before the subscribe): "gap REPRODUCED on today's code: minuteTailRebuilt 0 and no bar from
  10:40 to 11:08 ET". NinjaTrader's 1-minute answer ended early, the 20,000 trades could not rebuild its last bar, and the
  page fills nothing between the last history bar and the first live trade.
  - ChartBridge 0.6.8 keeps a **minute book** per instrument: 1-minute bars from every live trade it sees, stamped at the
    close as NinjaTrader's (a trade at hh:mm:00.000 in the bar that ends then), about two sessions (3,000 bars), from the
    first whole minute after it started listening or the feed came back, reset on a feed drop.
  - The seam: a subscribe takes the book's lock and then the page's Pending lock (OnMarketData's order) and copies the book
    in the same moment it clears the held trades, so no trade is in both and none in neither. NinjaTrader's bars are kept
    up to the first minute the book has whole, the book's bars follow, and the 20,000-trade request is not made. `ready`
    carries `filled` (the book's bars sent). When the book does not reach back to NinjaTrader's last bar (ChartBridge
    started later, a feed drop), 0.6.7's path runs.
  - A hole is recorded, never shown (Anthony 2026-10-23: "I dont need a notice"): "No bars from 10:41 to 11:08 ET:
    NinjaTrader's minute history ends at 10:40" (open market only: the 17:00 break and weekends are not a hole) goes to
    `/diag` (the seam's `hole`, `historyNotes`) and `history.log`; no status, and no notice on the page.
  - After the fix, the same harness case: continuous minutes from 09:30 to the ready minute, none twice, the volume of the
    bars and the trades after `ready` equal to every trade fed, each held trade sent once, `filled` 28; and with 18,022
    trades fed on another thread during the subscribe, every trade once.
- **The League chart on LOADING for 50 s and more**: a load's minute history and last-trades requests now wait at most 20 s;
  then the load goes ready with what ChartBridge has (its minute book, NinjaTrader's kept answers); a request given up and still
  unanswered is not asked again for that instrument (for up to 2 minutes, or until NinjaTrader answers), so reloads do not
  pile requests on a NinjaTrader that is not answering.
- **The reload of every window** (WORK 2026-10-23, 11:09: every load matched false with no tick backfill, 23 to 32 s, MNQ
  185 s): the book does not depend on the tick backfill or on how late or stale NinjaTrader's minute answer is (the copy is
  taken at the subscribe; every trade after it is held). A minute answer past its 20 s limit is no longer a loss of history:
  ChartBridge keeps NinjaTrader's minute answers per instrument in memory (late ones too) and a timed-out load starts from
  them joined to the book. And 0.6.7's own path: when the last trades miss NinjaTrader's last minute, the minutes they hold
  after it are now kept (0.6.7 threw them away with it). Harness: three instruments reloading at once, stale answers 28
  minutes old, no tick backfill, one answer after its limit, trades flowing on another thread: every chart continuous,
  every trade once.
- **Seconds and range charts the same** (Anthony 2026-10-23, this release): the book is copied for every load and joined to
  NinjaTrader's minute answer, the last minute rebuilt from the served window's trades as before; the minutes after a short
  last minute are kept on that path too; the minute history's 20 s limit and no re-ask apply, and a tick chart whose minute
  history does not come in time starts from the kept answers and the book (0.6.7 waited with no limit). Reproduced first on
  the 0.6.7 code (`nt8/check/WindowGapHarness.cs`, run alone by `check/WindowGapMain.cs`): W1 and W2 "no bars 10:40 to
  11:08", W3 "not ready after 3 s"; all three fixed on 0.6.8. The served window's own request keeps its 120 s limit.
- **History notes** (WORK's request): "Minute history failed", "last trades for the forming minute not loaded", "tick
  window failed", a request given up or answered late, and a history that ends early go to `/diag` (`historyNotes`, the last
  50) and `history.log` next to copier.log, with the time and the instrument.
- `/diag`: each seam adds the minute answer's last bar, the book's from, the bars it filled, the closed minutes NinjaTrader
  had more volume for, the time limits and the hole recorded; each book adds `minutes`.
- **The page** (no recompile part): a LOADING past 10 s says "Waiting for NinjaTrader's NQ history (N s)". No hole notice
  (Anthony: "I dont need a notice"). No bars are kept in sessionStorage.
- **The independent review of 0.6.8** (three MEDIUM, seven LOW), all fixed:
  - A load in the book's first minute (right after a start or a feed drop) could count a minute's volume twice: the book now
    stands in only with a bar after its `from`; else 0.6.7's path runs (harness: a load 8 s after a start, every trade once).
  - The minute history's time limit gives up only when history can stand in (kept answers, or the book with a bar); a cold
    start waits for NinjaTrader as in 0.6.7, the page saying it waits. A load that went ready on stand-in history is told
    once when NinjaTrader's answer comes (`historyLate`), and the page loads again by itself.
  - Agents (they place real orders) have no time limits and never get stand-in history; `ready` carries `minuteTimedOut`,
    `tailTimedOut` and `historyFrom` for a program to read.
  - No time-limit warning on screen either (a history note only; the "Waiting for NinjaTrader's ... history" line stays);
    a time-limit path that throws still ends in ready or the trades; kept answers are cut to the load's own days; the dead
    contract-change check is gone; after a stop, a time limit or a late answer does nothing; the four SeamHarness checks are
    back in their strict form; `nt8/check/GapMain.cs` runs the WORK case alone against the 0.6.7 sources: "WORK case
    REPRODUCED on 0.6.7: minuteTailRebuilt 0 and no bar from 10:40 to 11:08 ET", and on 0.6.8 "continuous minutes from 09:30
    to 11:07, every trade once (29225 of 29225)".
- **The re-review** (two MEDIUM, a LOW): after an error answer an agent gets exactly what 0.6.7 sent (no history bar) and
  `ready` says `minuteFailed` (and `standIn` for any load not on NinjaTrader's full answer); a fresh kept answer that reaches
  back to a load's start is that load's answer (NinjaTrader not asked), and `historyLate` goes at most once a page and
  instrument in 5 minutes, so a NinjaTrader just over the limit cannot reload the charts in a loop (harness: three loads, one
  historyLate, one request); a cold start marks the instrument overdue at the first limit and keeps looking every 3 s; kept
  bars served alone get their last minute from the last trades, as 0.6.7 does with an answer.
- **The third review** (a MEDIUM, two LOW): any minute answer, late or in time, clears the instrument's overdue mark, and the
  overdue skip applies only to loads whose days the kept answers cover (a 30-day 1 hour chart after a 5-day 1 min load asks
  NinjaTrader); a kept bar still forming when its answer came is never served as closed, in a load or inside a merge; the
  kept-bars-alone path falls back to ready if its last-trades request throws.
- **The League chart and the Agents panel's Drone sky on NQ 1 min.** Anthony, 2026-10-23: his only MNQ chart is a 40-range
  execution chart (it loads trades, not minute bars) and all his other charts, including a 1 min, are NQ; "the League tab's
  chart AND the Agents panel's Drone sky pillars switch from MNQ to NQ 1 min", keeping 5 days and no ticks for the League
  chart, "so they reuse his NQ 1 min line's data and open at once with no extra NinjaTrader request". The seats trade MNQ:
  their marks, entry and stop lines and tethers are drawn at their MNQ prices on the NQ candles (the same index, no
  conversion), the League chart's label says "NQ 1 min (league trades MNQ)", the sky's price label says NQ, and the seats'
  open P&L uses NQ's price with MNQ's point value. (The earlier idea of a 1-day MNQ League chart is dropped.)
- Tests: `nt8/check/GapHarness.cs` (the reproduction and the fix, the fallback and its record, the race, the storm, both time
  limits and their late answers, the book's own rules, the join, the resets); `nt8/check/WindowGapHarness.cs` (tick charts);
  `test/history-gap.test.js`; `test/fake-bridge.mjs --minute-lag-min=30`; `smoke:workspace` shows the LOADING wait on a 1 min
  chart and no hole notice at ready; `smoke:league` checks
  opening the League tab with an NQ 1 min chart open sends no new NQ subscribe and no MNQ minute subscribe, and the sky reads
  NQ bars from the NQ line already open.

## Unreleased (2026-10-23): -InstallChartBridge moves the PC updater's task to the hidden launcher

`nt8/update-pc.ps1` only (no page or ChartBridge change, no version bump, as the 2026-10-23 updater entry below).

- **No register job per PC** (Anthony 2026-10-23: "this prompt gets lost for the home PC"). The automatic path never
  changes the pinned copy the task runs, so the task can only move where a new updater first runs. `-InstallChartBridge`
  now, after re-pinning the task's copy, moves a task that is not started by its own launcher (plain `powershell.exe`,
  or a hand-made launcher in `C:\SchwabDesk_bulk\hidden`) to `wscript.exe //B` on `updater\bin\update-pc.hidden.vbs`,
  once, through register's own code: `-Repo` kept, pinned.json's dailyAt 17:05 moved to 09:00 (another time kept). It
  prints what it kept and the 09:00 note; the triggers, user and settings are register's own. Refused, and said: an
  elevated window, a task that runs as another user, a task on another clone or whose script is not the pinned copy, a
  command that cannot be read. A refused or failed move changes nothing (pinned.json is written only after the task;
  the launcher it wrote is taken away again) and never stops `-InstallChartBridge`. Task Scheduler applies a changed
  action from the task's next start.
- **Which run moves it.** The move needs a copy of the updater that has this change: `-InstallChartBridge` run from an
  up to date clone (`git pull --ff-only` first, as the ChartBridge 0.6.8 install job will do), or `register`. Run from
  a pinned copy older than this change, `-InstallChartBridge` only pins the new copy, and the move then happens at the
  next install.
- **The automatic run only warns:** while the task is not hidden, each `update` run logs one WARN line, "the task still
  starts without the hidden launcher: it is migrated at the next -InstallChartBridge (unless it is refused there; see
  its output) or update-pc.ps1 register", and changes nothing.
- Tests: stubbed migration (a running plain task, a hand-made launcher with another time, a task on another clone, an
  elevated window, another user, a script that is not the pinned copy, a failure that leaves pinned.json and the
  launcher as they were, the warning) and, on Windows, a real throwaway task migrated from its old action.

## Unreleased (2026-10-23): the PC updater's task starts hidden, and checks at 9:00 AM New York time

`nt8/update-pc.ps1` only: no page change, no ChartBridge change, no version bump here (the chart and ChartBridge versions
describe the page and the add-on; Anthony to say whether an updater-only change should carry one).

- **Hidden start** (Anthony, 2026-10-22: every scheduled program of ours runs hidden). `powershell.exe -WindowStyle Hidden`
  still flashed a console as PowerShell started. `register` now writes a one-line ASCII launcher,
  `updater\bin\update-pc.hidden.vbs`:
  `WScript.Quit CreateObject("WScript.Shell").Run("<the old command line, quotes doubled>", 0, True)`, and the task runs
  `wscript.exe //B "<launcher>"` (//B, batch mode: WScript never shows an error dialog). Window style 0 is hidden; True waits, so the exit code is the task's Last Result and Running
  stays true. The command line is exactly the old one (Windows PowerShell, -File on the pinned copy, update -Repo <clone>),
  so `-InstallChartBridge` updating the pinned copy keeps working. Same working folder, triggers, user (only while signed
  in, no password, not elevated), settings, 30 minute limit and description. A launcher that cannot be written (or a
  command line it cannot hold: a character outside ASCII, or a %) stops register and leaves the task as it was.
  `unregister` removes the launcher; `status` says whether the task starts hidden. The time limit with the launcher:
  Task Scheduler stops wscript.exe, and the PowerShell under it may go on; it still holds `updater.lock`, so later runs
  say busy and change nothing until it ends (git calls keep their own 3 minute limit).
- **register keeps what the task runs, and status checks the start** (the independent review, 2026-10-23). register
  reads the current task's `-Repo` from its own arguments or from the Run line of the launcher it starts (ours, or a
  hand-made one in `C:\SchwabDesk_bulk\hidden`, `cmd /c cd /d ... &&` form too); another clone is refused unless `-Repo`
  is given (`-Repo ''` cannot clear it), and so is a task whose command cannot be read. register writes and reads back
  the launcher before it pins or touches the task, so a failed write changes nothing. `status` prints the command the
  task runs, checks the launcher (missing, unreadable or not exactly the line register writes: STOP), and says when the
  last run was and how long ago.
- **The daily check moves to 09:00 New York time** (Anthony, 2026-10-23: "we push most updates overnight and I prefer them
  in the morning"). `-DailyAt` defaults to 09:00, and a pinned.json without a dailyAt reads 09:00. A check installs page
  files only (an open page keeps its code until reloaded when flat) and never ChartBridge. A PC registered before keeps
  its pinned 17:05 and its old powershell.exe action until `register` runs again from an up to date clone.
- Tests: the PowerShell tests stub the ScheduledTasks commands and check the launcher's exact line (paths with spaces,
  every argument, quotes doubled), its ASCII bytes, the wscript.exe //B action and that the rest of the task is unchanged; a
  launcher that cannot be written; unregister; the 09:00 default, an explicit -DailyAt and an old pin's time.

## chart 1.38.0 (2026-10-23): the Agents panel's Drone sky, order labels in the gutter at break-even, Multi-Account lane headers

Three items, **page only**: no ChartBridge change (it stays 0.6.7; `minChartBridge` stays 0.6.2), no Desk change, no Bot-Lab change.

- **The Agents panel becomes the Drone sky** (Anthony approved the concept 2026-10-23, mockup version 4, its "drones" style;
  `live/agents-sky.js`, new page file, installed; `live/agents-strip.js` keeps the data and the card). The same panel: "Agents" in
  + Add panel, one a layout, and a saved layout with the strip opens the sky. MNQ's minute bars stand as a skyline of light
  pillars, very faint slow code rain and dust behind them; one hexagon drone per agent active today in its colour (the League's H
  amber, S cyan, O violet; a live agent and the bot in the strip's own colour for them, `#9AA8B8`), a turning lens, a dashed ring
  for SHADOW and a solid one for LIVE, and its text block kept inside its own slot (fields cut or dropped, never over the next):
  name, its one-word state (look cap, API stopped, status late, killed, stood down...), mode; position, today's R, spend (the bot:
  its rails); looks left and the 30-tick look cap (a seat's). Under the canvas, the one-line feed with the decode effect and the
  "+N idle" chip (named on hover); a panel too narrow for every drone says "+N more", and a click on it lists them (each with its card
  on hover and its tab on a click). Below 200 px of height, the slim layout.
  - **Data**, only what the strip read: the league's seats from the page's one league read (The Desk), the live agents from the
    Agent tab's glance (one new read-only field, `sinceAt`, the time of the open trade's first fill, for the tether), the bot from
    the Bot desk's glance, MNQ's price and **its minute bars from the quote line the strip already watched** (its own history and
    trades, kept as the last 120 bars, a bar with a value missing or not a number left out; no new connection, nothing new asked), and **Anthony's own entries** from the order
    connection's fills on the ticket's account (a fill from flat or through flat; read only).
  - **Who flies:** a seat whose league day is today and that is active in status.json or holds a position or a resting order or
    decided or traded today; **seats fade after their session** (Anthony 2026-10-23): once the league's day is over as The Desk
    says it (its day closed, the strip's "day closed"; no clock time is worked out here), a seat holding nothing folds into "+N
    idle", and one still holding a position or a resting order stays until it is flat; a seat stopped in the session for a risk
    reason (its own "day stopped") stays a drone showing that word; a live agent that is connected, holds a position or has a working order; the bot when its channel is
    on and it is connected or holds a position. The rest fold into "+N idle".
  - **Events:** a new decision (a seat) or LOOK (a live agent) fires its look laser once, then a pass pulses and types its reason
    into the feed (an entry, a rest, a cancel, a refusal say theirs); an exit pulses; a trade draws the tether to its entry (green
    while its open R is up, red while down, a light packet running along it), its entry and stop dashed to now and its open R by
    the price; break-even and the trail move the stop line at once with a flash, and the feed says B/E or TRAIL; Anthony's new fill
    drops his white "A" beacon. **No replays:** acts from before the panel opened stand as they are; only the newest plays, once.
  - **Hover** a drone (or focus its button) for today's full card, the 1.36.0 strip card, with a thought's full reasoning under it;
    **click** opens the League tab, the Agent tab or the Bot view, as the strip's cards did. Nobody active: "No agents active
    today" over the faint moving background.
  - **Cheap:** one canvas on whole device pixels (the 1.37.0 snap), at most 30 frames a second, none while the panel is hidden
    (another view open, a panel maximized over it, scrolled away) or the window is in the background; reduced motion (Windows, or
    Less motion) is calm motion: 15 frames a second, slower, the feed text at once. docs/MOTION.md "Allowed motion: the Agents
    panel's Drone sky" (R3 holds: the figures are drawn as they are, never eased).
  - Not shown, no data on the page for it: a look cap and looks left for live agents and the bot (only the league has a cap); the
    bot's stop and its entry time (its message carries neither: its tether goes to its entry price at the newest bar); a live
    agent's "join with Anthony" (only the league marks it).
- **Order labels at break-even** (Anthony 2026-10-22 at WORK: "when I am dragging the stop over the entry, it kicks out over the
  active candles"). Until now a label that would overlap another stepped left past it, onto the newest candles. Now every order
  and position label stays right-aligned in the gutter beside the price axis; overlapping labels stack up and down there, 20 px
  at a time. The rule (two reviews): the label under a mouse that has not moved never changes owner. A pressed or dragged order's
  label is placed first, in the row it was drawn in at the press, and moves only with the drag (compact while dragged on a host's
  chart): a press moves nothing. After a drag that really moved the order, its label stays first in the row it was released in,
  until the next such drag, that order is gone or the mouse leaves the chart, so a second press there moves the same order. A
  click, a press that moves no tick, Escape, a drag cancelled or released off the chart leave the stack exactly as before. Each other
  one at its line when free, else the nearest free row; a label off its line gets a short leader to it. Each label's hit areas
  (body, x, add cells) are its own wherever it lands. The 1.37.0 see-through labels and light lines are unchanged.
- **Multi-Account lane headers** (WORK 2026-10-22): from about 610 to 760 px the trading lane's sum ran over the Bench's header. A
  lane's header now wraps inside its lane.
- Tests: `test/agents-strip.test.js` (who flies, a seat's trade and R, the acts, Anthony's entries, the text fit, the page);
  `npm run smoke:agents-strip` rewritten for the sky (55 checks: the drones and colours, no new connection, no replay, a look, a
  pass, a trail, Anthony's beacon, the hover card, the clicks, 30 frames a second and 15 calm, no frame while hidden, the frame
  time, slim, every text block inside its slot from 1,417 down to 380 px, +N more and its list, a seat stopped for a risk reason staying with its word, a flat seat folding into idle once the day closed while one still holding stays, +N idle, the empty state, nothing sent);
  `npm run smoke:be-labels` (new: the stop dragged onto the entry with a limit at the same price, compact and full labels: no
  label pixel left of the room-right gap, no overlap, each label's x and drag on its own order, and a second press right where a
  stop or a target was dropped moves that same order, and a click, a 2 px press, Escape and a release over the price axis on a
  label pushed a row down move nothing and leave the next press on the same order: 40 checks); `npm run smoke:league` reaches the Bot
  through the bot's drone; `npm run smoke:multi-account`
  measures both lane headers at 760 to 300 px. Version 1.38.0 (package.json, engine header and VERSION, COMPAT.json page).

## ChartBridge 0.6.7 and chart 1.37.0 (2026-10-22): the Multi-Account panel and the bench, more room right, lighter trade lines, sharp candles

Anthony's requests of 2026-10-22: "I would like to have the ability to quickly swap out accounts in and out of the group while flat
... a group panel, showing each account chip thats in the group and the ones on the side line, when I click and drag a chip into the
group, it trades with, when its on the bench, it sits out"; "I still find myself needing more room to the right ... our price /
trade lines can be a bit thinner ... I still find the chips and the lines obstructing price, especially when price is moving and im
trying to click and trail a stop"; and one grid panel's chart soft when zoomed out. **ChartBridge 0.6.7 is a recompile** (nt8/*.cs);
`minChartBridge` stays 0.6.2 (with 0.6.2 to 0.6.6 the panel shows the groups and the copier and says that moving a chip and New group
need 0.6.7).

- **The Multi-Account panel** (`live/multi-account.js`, `live/multi-account.css`, new page files): "Multi-Account" in + Add panel, one
  a layout, the approved mockup (version 2) built with the page's own tokens and classes. Two tabs:
  - **Groups:** the group dropdown (kept per panel in this browser), **Risk** in the bar (the group's percent of each account's own
    max loss; changed only while the group is flat, ChartBridge refuses it otherwise), "One direction, always (no hedging inside a
    group)", **Group settings** (the name, Type Evals or Funded, Delete group, asked twice and only while every account in it is
    flat) and **New group** (a name, a Type and the risk). Two lanes of chips: **Trades with the group** and **Bench** ("sits out new
    entries, keeps its rules"). A chip: the account and SIM or LIVE, its type on The Desk, ChartBridge's room to its floor and its
    own dollar risk at the group's percent (5% of a $4,500 max loss: $225); the trading lane sums them ("3 accounts · $375 at risk a
    trade"). A click or a drag moves a chip (`memberBench`); refused, with the reason on the chip, while the account holds a
    position or has a working order or has no type on The Desk. Only this firm's accounts show (the firm of the members' types on
    The Desk): the bench also lists the firm's accounts in no group, and a click or a drag of one into the group opens the join step
    on its chip (Anthony 2026-10-22, "Join flow on the chip"): the Accounts tab's own join, the same words, its rules from its type
    on The Desk, the highest close so far prefilled, then **Put in** sends the same `accountGroup` and it lands in the trading lane;
    **Cancel** (or Escape) leaves it on the bench. A highest close typed in one account's step never carries into another's (each
    starts from its own prefill). An account with no type on The Desk still cannot join and says so on its chip; one whose rules
    cannot be read from The Desk (The Desk not reached, or its type has no rules) is sent to the Accounts tab, where
    they can be typed. The Accounts tab's join works as before (the same code, now shared). With a ChartBridge older than 0.6.7 a
    join from the panel says it needs 0.6.7, as moving a chip does.
  - **Copier:** the copier exactly as it was, moved from the Account page (the Account page is mounted with only its Copier tab).
- **The Account page loses its Copier tab**, and **Settings loses Account groups** (its group dialog with the firm's rules, Hero on
  duty and the No hedging switch): groups are made and set on the panel. A saved layout and old settings load as before (a kept
  answer for the groups section is ignored). On the Accounts tab, with ChartBridge 0.6.7 and The Desk read, an account with no type
  on The Desk cannot join a group ("set its type there first"), and a group holds one firm's accounts.
- **ChartBridge 0.6.7, the bench** (nt8/PROTOCOL.md "The bench (0.6.7)"): a per-member `benched` flag in `groups.txt` (and the sealed
  `groups.txt.good`), written only for a benched member. A benched member stays a member (its rules, highs, floor and the group's
  one-direction check) and sits out every new group entry: the page's ticket and hotkeys (`groupPreview`/`groupOrder`: size 0,
  "benched: it sits out new entries (the Multi-Account panel)") and an agent's group plan (its seat stays in seat order; `welcome`
  names the benched seats; a change puts `seatsRev` up; a size sent for it places nothing, "benched"). Exits, stops, targets,
  changes, cancels and flattens are never blocked by it. `memberBench` is refused unless the account is flat by both readings on
  every instrument with no order that may still fill, with the reason. An older ChartBridge reading a file with the flag refuses
  it safely (its member line must have exactly 3 fields: the whole file unreadable; group entries refused, nothing rewritten, the
  machines wait; single-account orders and exits still go).
- **ChartBridge 0.6.7, groups:** no hedging is always on (`noHedge` false refused; a line saved off reads as on); a group's own rules
  are optional (a group made on the panel has none, its line `-` for drawdown, type and size) and never size a member: a member with
  no rules of its own sits out a group entry ("it has no account type: set its type on The Desk and apply it"); a group with no
  rules takes a joining account only with its own rules; the risk percent changes only while the group is flat.
- **ChartBridge 0.6.7, exits never wait on a groups.txt write** (reviews LOW 1, L1, L2, N1 to N3): every groups change runs one at a time
  behind a change gate taken before any other lock, so a second change waits there holding nothing an exit needs. A save with a risk
  percent, a bench move and `accountGroup` decide (the group or the account flat) and change memory under the group entry lock and
  the order lock, then let the order lock go and write `groups.txt` and its sealed copy with the group entry lock still held: a page
  market exit, a copier exit copy, an agent's close or stop and a flatten placed meanwhile never wait on the disk, and no page group
  entry is sized from a change not yet saved. A page stop or limit order placed on its own counts as an entry, so it can wait for a
  groups change in progress (normally milliseconds). A write that fails: when the account (or the group) is still flat with no working order, memory
  goes back to what the file holds ("groups.txt could not be saved (...); nothing was changed"); when something was placed on the change
  meanwhile (an agent's entry), the change stays, the alarm goes up and the answer says it will be saved with the next change; the
  pages show that answer as done with a warning, never as refused, and ChartBridge writes the kept change again every second (when no
  groups change is on) until it is in the file, then says so ("groups.txt saved"). Pages and agents are told either way. A save of a name, a Type or rules takes the save lock alone, as before 0.6.7.
- **Room right:** Custom beside 80, 120 and 160 px (any whole 40 to 600 px), and a drag in the gap between the last bar and the price
  axis on any chart sets it (live charts; the `col-resize` cursor there; never with Shift or Ctrl). Saved as the presets, for every
  chart; Jump to live and End keep it (engine: the `room` event, `util.ROOM_MIN`/`ROOM_MAX`).
- **Lighter trade lines:** order and position lines at 60% (orders were 90%), the position line 1 px (was 1.5), full strength (and
  1.5 px) while the mouse is on the line, its label or its tag, or it is dragged.
- **See-through labels:** an order's label (SL, TP, an entry, planned legs; compact or full) at 55% where a candle is behind it, full
  while the mouse is within 24 px or it is dragged. Hit areas, the drag and the clicks are unchanged.
- **Sharp candles:** the chart's canvas now covers whole device pixels (`resize()` and a twice-a-second check for a panel moved with
  no resize or a window taken to another screen). Before, a panel whose size was a fraction of a device pixel had a canvas the
  browser scaled by part of a pixel, so it resampled the whole chart; thin candles (zoomed out) went soft first.
  `npm run smoke:blur` (new): a chart at whole and fractional CSS positions and sizes, at 100%, 125%, 150% and 200% scaling (a real
  device scale factor), thin and wide candles: on 1.36.0, 7 of 32 placements are resampled (as low as 88% of pixels matching the
  canvas's own); on 1.37.0 all 32 match 100%.
  `npm run smoke:candles` (new, Anthony: "I want to MAKE sure"): the same sample chart drawn by 1.36.0 (kept unchanged as
  `test/fixtures/chart-engine-1.36.0.js`, the reference) and by 1.37.0, at 100%, 125%, 150% and 200% (real device scale factors),
  candle spacing 2.6, 6 and 14. At a whole-pixel box: 0 pixels differ in all 12 cases. At a fractional box, the reference placed at
  exactly the box 1.37.0's canvas landed on: the same canvas size in all 24 cases and 0 pixels different in 23; at 150%, spacing 2.6,
  the 12-column grid's third, 1,372 pixels differ: 13 candles (every tenth) sit one device pixel to the left, same color, width and
  height. Why: 1.36.0 lays its candles out from the box's width as the browser measures it (640.66669 css px, its 1/64 px layout
  units), 1.37.0 from its canvas's whole device pixels over the ratio (961 / 1.5 = 640.66667), and those candles' edges fall within
  that hair of a pixel's middle. Given exactly 1.37.0's width and height, 1.36.0 draws the same pixels in all 24 cases (0 different).
- Tests: `test/multi-account.test.js`; `npm run smoke:multi-account`, `smoke:blur`, `smoke:lines`, `smoke:candles` (new); the display smoke checks Custom
  and the gap drag; the accounts, settings and member-rules smokes follow the moves; `npm run check:orders` gains the bench, no
  hedging always on, a group with no rules and the risk while flat (GroupsHarness) and a benched agent seat (AgentHarness). Version
  1.37.0 (package.json, engine header and VERSION, COMPAT.json page), ChartBridge 0.6.7, CHART_STYLE and PROTOCOL entries.
- **A phone's Agent tab no longer jumps under the finger** (page only, `live/agent.css`): at 720 px and narrower, with the Agent
  tab open, the top bar wraps, and its status line ("feed 36 ms · local 13 ms (p95 297 ms) · 60 fps", rewritten every second)
  was sized by its text, so a p95 coming or going, or "60 fps" becoming "idle", moved it to a row of its own and back: the bar
  grew or shrank by 20 to 34 px and the whole tab under it moved, Accept and Reject with it. The status line now has a fixed
  width (330 px, its full text), so the bar's height never follows its text; at 390 px the bar looks as it did most of the time
  (the line on its own row). This was the agent-targets smoke's flaky "ChartBridge's error line moves no Accept" at 390 x 844
  (2 or 3 runs in 10): the line was never the cause. A new check sets each text the line takes and measures in one go: it
  fails on 1.36.0 at 390, 412 and 600 px and passes now.
- **ChartBridge's line no longer covers Kill all agents on the board** (page only, `live/agent.js`, `live/agent.css`; Anthony
  2026-10-22: "Band above the board"): with the Heroes on duty board open the line went back to the page's place, fixed under
  the top bar, and lay over the board's Desk and Kill all agents (a "no heartbeat" warning, just when Kill all is wanted; the
  agent-board smoke's Desk click timed out now and then). While the board is open the line and the notices now sit in the
  tray, the band of a fixed height above it (66 px, 96 on a phone, as narrower than 1100 px already), at every width: they
  cover nothing, and coming or going move nothing. The board starts 66 px lower at 1440 px. A new check fails on 1.36.0 at
  1440 (both buttons covered) and passes now.

## chart 1.36.0 (2026-10-22): the Agents strip, the Bot panel merged into it

Anthony's request of 2026-10-22 (WORK, "FROM_WORK_2026-10-22_REQUEST_agents_strip_panel.md"): "I want a panel made, that plays
horizontally, but just shows the current active shadow agents and eventually live agents status, so If I dont have their tab
pulled up I can still glance over and see their position, spent, stream of thoughts." **Page only: no ChartBridge change** (it
stays 0.6.6; `minChartBridge` stays 0.6.2), no Desk change of its own (it reads The Desk of chart 1.35.0; a seat's resting order
and a paper trade's risk come from The Desk's main, which passes `status.seats.<seat>.resting` and each trade's `risk_dollars`
and `stop_points`), no Bot-Lab change.

- **The Agents strip** (`live/agents-strip.js`, `live/agents-strip.css`, new page files): "Agents" in + Add panel, at most one a
  layout, made for the lower left of the Accounts layout on his third screen (about 1,430 by 450 px at 1906 x 1014). One card per
  agent, left to right: the league's seats H Haiku (amber), S Sonnet (cyan), O Opus (violet), as the League tab, then each live
  agent ChartBridge lists that is running, holds anything, or is killed or stood down (an off, empty slot is named in the strip's
  foot instead). Cards share the row at 240 to 360 px each; past that the row scrolls sideways inside the panel, never the page.
- **Each card:** the name and colour; the **mode big, SHADOW or LIVE only** (Anthony 2026-10-22: "theres really only 2 types right
  now, shadow or live. They are either shadow trading or get promoted and trade live with either sim or a cheap eval"): SHADOW in
  a dashed purple box (a seat, paper; a live agent or the bot in Shadow, or on no account, where nothing trades), LIVE filled with
  the accent for one trading an account of its own, the account kind under it in small text (sim, or "not Sim: eval or funded":
  the page cannot tell an eval from a funded account); the Copilot and Auto words are never shown, so a paper seat is never
  mistaken for a live one; its **one word** when it matters (look cap,
  API stopped, day stopped, day closed, feed down, status late, retired; killed, stood down, off, not connected); **now** (flat, or
  LONG or SHORT N since hh:mm, open P&L in dollars and R, the stop and target distance in points, a resting order); **today** (P&L
  and R, trades with wins and losses, the seat's virtual 50K Flex balance and room to the floor); **spend** (the seat's dollars
  against the seats' pool, the day against the day cap, calls today); the **stream of thoughts**, newest first (time, action,
  confidence, the first line of the reasoning; the lines that fit whole). A click on a thought opens its full reasoning in a box
  over the strip (Close or Escape); a click anywhere else on a card (or its › button) opens the League tab for a seat, the Agent
  tab on that agent for a live one.
- **Worked out on the page, and said so in its hover:** the **look cap** (the league logs it, but neither status.json nor The Desk
  passes it on): a seat's counted looks in the 60 minutes before now (every decision but a look at Anthony's new entry, which the
  league never counts: Amendment 7, read as runner.py `_look_kind` reads it, its `look_kind` or else a trigger starting "a new
  mentor entry"); 30 or more is the cap, and the next look is when the oldest of the last 30 counted ones is an hour old (the
  league's own rule, Bot-Lab league/runner.py `_cap_ok`: any 60 minutes, not the clock hour). Open P&L and R from the page's MNQ
  price (the Quote board's quote) against the paper fill. R is on the trade's ORIGINAL risk, never on the stop now (after
  break-even or the trail the stop is not the risk): a seat's open P&L dollars over the trade's `risk_dollars` (gross, before the
  round-turn fees; the hover says so, since the league's booked R is net of them), else its points over `stop_points`, the stop
  distance at the fill; a live agent's on its plan's risk; else "R not reported". The seats' pool: the day cap less the coach's
  reserve.
- **A seat's resting order:** read from status.json's `resting` as The Desk passes it on (`status.seats.<seat>.resting`): its
  side, type, price (or its reference), stop and target points, and "until hh:mm (N min left)"; null says nothing; with an older
  Desk that leaves the field out, "resting order: not reported".
- **The bot's card (the Bot panel merged into the strip,** Anthony 2026-10-22: "get rid of the bot panel and merge it into
  this"): after the live agents, whenever this ChartBridge offers the Bot (protocol v3), even with its channel off. Its name,
  SHADOW or LIVE with its account kind, its status words, its position (open P&L from the page's price; R, stop and target not
  reported), today's P&L, trades and losing trades, and its rails (trades n of max, losing n of max, amber and red as the Bot
  tab) in the spend row's place; its last signal. Its red alert by bot.js's own rule (one function, `alertNow`, read by the Bot
  button's bt-alert and the card: rails red, stand-down, killed, on but not connected) gives the card the Bot button's alert look
  and its one word. A click opens the Bot view, unchanged, where its enable, kill switch and rails are.
- **The Bot panel is gone:** "Bot" is no longer in + Add panel and `bot` is no longer a panel type (a saved layout that had one
  opens without it, no error). The Bot's button stays in the top bar where the Bot tab always was, on every layout (Anthony: "bot
  tab never left the top, that was the SS and its fine there"); the strip's bot card opens the same Bot view.
- **The League tab's decision log:** a "rest" answer is shown as a resting order ("rest short at IBL, stop 6 pt, target 15 pt,
  good until not reported": The Desk passes no good-until time with a decision), no longer as an entry; a "cancel" as the cancel
  of its resting order.
- **Not reported, never a guess:** a live agent's room,
  its calls, a resting order's time left, the PC helper's spend while the Agent tab has not read it.
- **One league read for the page:** the strip has no poller of its own. The workspace's league read (the faint marks' 30 s read)
  now runs while the faint marks or a strip are on the page, every 15 s with a strip, and reads nothing while the League view is
  open (that view reads every 15 s and its day is the one used). The live agents come from the Agent tab's state (`glance`, a new
  read only accessor in `live/agent.js`: his stream, his day's trades, his open position's first fill and risk, his working
  orders, the helper's spend as last read; `glances` gives every agent's from one read of the day's fills a second). The read
  gives up after 10 seconds, so a Desk that never answers cannot stop it.
- **Read only:** the strip sends nothing (no order, no agent or bot control message, no request of its own; the smoke checks it).
  **No motion** (docs/MOTION.md R3): a new thought is simply the first line the next time the card is drawn; nothing scrolls,
  slides or fades. A card is drawn again only when what it shows changed, and the stream's lines are measured again only then or
  when the panel's size changes.
- Tests: `test/agents-strip.test.js` (the derived look cap, the mode labels, not reported, the seats' and an agent's cards, the
  page) and `npm run smoke:agents-strip` (test/agents-strip-smoke.mjs: a SAMPLE league day, labelled as sample on every seat
  card, and the made-up Demo Agent in Shadow, in an Accounts-like layout at 1906 x 1014; screenshots
  `test/out/agents-strip-*.png`).

## chart 1.35.0 (2026-10-21): the League tab, the Bot as a panel, Update floors from The Desk, the trade note

Anthony's decisions of 2026-10-21. **Page only: no ChartBridge change** (it stays 0.6.6; `minChartBridge` stays 0.6.2). Needs The
Desk of this release (TheDesk branch `desk/release-1035`) for the league view, the floors and the note; with an older Desk each
says so (the league view and the floors: "The Desk has no ... yet"; a note record is refused by The Desk and the lost line says so).

- **The League tab** (`live/league.js`, `live/league.css`, new page files; Bot-Lab notes/DECISIONS_bot_division.md, "SHADOW
  LEAGUE: WHERE IT RUNS AND HOW IT SHOWS", and Anthony's ruling of the same day: keep the Agent tab exactly as it is, he pops in
  to check a running agent, and add the league as a second top-level tab): the top bar's **League** button, right after the Agent
  tab (`#wsLeagueTab`, `?tab=league`), opens it in place of the grid; the Agent tab, the League tab and the Bot view close each
  other, one at a time. The button shows once The Desk answers `GET /api/chart-league` (asked at the start and every 5 minutes):
  with an older Desk, or none reachable, the top bar keeps its room and the ⋯ switch below is not offered. One MNQ chart with each seat's paper trades as hollow marks
  carrying its letter in its color (H Haiku amber, S Sonnet cyan, O Opus violet): a circle at the fill, a diamond at the exit, a
  faint dashed stop and dotted target from the fill to the exit; "SHADOW: no orders"; the legend strip; each seat's day (its
  open paper trade, its virtual 50K Flex account, today's R, its looks, the league's flag for Anthony); the API spend against the
  caps; the week and month table with agreement and decision time ("not enough data yet" under the league's 20); the decision
  log. Read from The Desk's new `GET /api/chart-league` every 15 seconds while open (TheDesk docs/API.md "Shadow league"); after
  the 16:01 close it says "day closed, recording to 17:00". The marks are an overlay canvas drawn after each frame the chart
  draws (its `drawn` event): the chart's own canvas, look and motion are untouched. Nothing in it sends an order; the league is
  paper.
- **The league's trades on any chart:** each NQ or MNQ chart's ⋯ menu has "League trades (faint)", off by default, kept in this
  browser (`live-league-ghost-v1`); The Desk is read every 30 seconds while any is on.
- **The Bot tab as a panel** (Anthony: "the bot tab can also move to a panel"). + Add panel offers "Bot", at most one a layout.
  The panel holds the very button the top bar had (`#wsBotTab`, with its listeners and states) and opens the same Bot view; while
  any view is open (Bot, Agent, League) the button sits in the top bar where the Bot tab was, so one view can go to the other;
  closing the panel puts it back in a hidden hold (the Bot desk, its proposals, the copilot keys and the bot strip run as before).
  A layout with no room for the panel still reaches it: the menu item opens the Bot view itself and says so; with the panel placed
  already it opens the view. **The Agent tab is unchanged**, in the top bar where it was.
- **Update floors from The Desk** (Accounts tab, with ChartBridge 0.6.6): every prop account's floor as The Desk has it (its Prop
  seed from the firm dashboard plus the tracked fills; The Desk's new `GET /api/chart-floors`) beside ChartBridge's, and every one
  skipped with why (not listed by ChartBridge, no firm rules there, a static drawdown, The Desk's own reasons). Nothing goes until
  Send; then ChartBridge's existing `firmMinimum` for each (it checks each again), each row saying sent, set or refused.
  Repeatable.
- **No NinjaTrader floor flag once the firm minimum is set:** a firm minimum sent from this page and not refused within 3 seconds
  is kept in this browser (`live-firm-min-v1`); for such an account "NinjaTrader shows X to the floor, ChartBridge Y" (NinjaTrader's
  trailing figure never locks, so it always differs) is no longer a flag. NinjaTrader's figure is in the Room's hover for every
  account.
- **Trade tags: the note** (one line, at most 200 characters, under the chips): Enter or leaving the box after a change records it
  for the trade shown (`dim` `note`; every edit a new record, the newest is the note, an empty box clears it). Never a chip and
  never scored (The Desk keeps notes apart). Typing in it fires no hotkey: every hotkey handler of the page ignores keys while a box
  has the focus (the smoke checks KEYS OFF and that no order message goes).
- **Trade tags: the lost line** says when the losses happened and why (refused by The Desk, or unreadable in this browser) and goes
  with its Seen button. The bare count a 1.34.x browser kept (the "10" Anthony saw) becomes one loss with no time, said so.
- **Screens in Brave** ("Open my screens" put every window on the main monitor). Cause: Brave's Shields, with fingerprinting
  blocked, report `window.screenX`/`screenY` and `screen.availLeft`/`availTop` as a small random number, the screen as the size
  of the window and `screen.isExtended` false, and place a `window.open` child relative to those (brave-core pull 13737,
  kBraveBlockScreenFingerprinting). So every window was saved near 0, 0. The page cannot see through it: the Screens pop-up now says
  why and lists exactly what to allow (Shields down, or "Allow all fingerprinting", for this page; Window management: Allow;
  Pop-ups and redirects: Allow; reload and save again), and Save refuses the made-up places. It also says when Window management is
  blocked or not offered, or the pop-ups were blocked.

**The review of 159cca4, fixed** (the floors' Send waits on Anthony's ruling and is unchanged here).
- The Bot's red alert (rails red, stand-down, killed, on but not connected) is never hidden: while its button carries it, the
  button sits in the top bar where the Bot tab was, with or without a Bot panel, and goes back to its panel or the hold once it
  clears (the workspace follows the button's class as the Bot desk sets it).
- From the Agent or the League view, with or without a Bot panel, the Bot button is in the top bar: one click to the Bot.
- The "Layout" word gives way (`bt-has-tab`) only while the Bot button is really in the top bar (1.35.0 before this fix hid it for
  a Bot tab waiting in its panel or the hold).
- The league's faint marks draw the League view's day only while that view is open, else their own 30 second read, so they never
  freeze on what the view read last; closing the view hands its day over and reads at once. Only the latest read schedules the
  next, so a read still on its way when the view closes never starts a second 30 second poll.
- Screens: a real Brave window in F11 full screen at 0, 0 on the main monitor looked made up; when window management is granted
  and the browser lists more than one screen, the place is real.
- A `firmMinimum` refused after the 3 second wait is matched to its account: the remembered minimum is forgotten (the NinjaTrader
  flag can come back) and its row says refused. A remembered minimum also keeps the firm rules it was set under (size, drawdown
  and its type, lock) and is forgotten when they change (another type applied, a reset). A late refusal undoes only the
  minimum it was sent for, never a newer one sent since.
- The floors box: one row per account (two from The Desk for one account: the newer seed kept, the other listed with why), and each
  row shows this page's label for the account, then ChartBridge's name, then The Desk's prop name.

**Tests.** `npm test`: 883 pass, 0 fail (1 skipped: the PowerShell updater tests). New `test/league.test.js`; new tests in `test/trade-tags.test.js`,
`test/accounts-page.test.js`, `test/screens.test.js`. New smoke `npm run smoke:league` (screenshots `league-1366.png`,
`league-1600.png`, `league-1920.png`, `league-chart.png`, `league-faint-1366.png`, `league-agent-tab-1366.png`,
`league-panels-1366.png`, `league-nofolder-1366.png`); `smoke:trade-tags` (the note and the lost line: `trade-tags-note-1366.png`,
`trade-tags-lost-1366.png`), `smoke:accounts` (the floors and the flag: `accounts-12-floors-desk-1366.png`,
`accounts-13-floors-sent-1366.png`), `smoke:screens` (Brave: `screens-brave-1366.png`) extended; the bot smoke and agent-smoke open
the Bot view through `test/tab-buttons.mjs` (its panel, or + Add panel when there is no room); the agent smokes are unchanged but for
the Bot clicks and the top-bar order check in `agent-smoke.mjs`.
Every smoke in package.json and the new one were run (49 files): 47 pass. Two fail one check each, and fail the same check on main
(`bc9bc05`) in this environment, run here for the comparison: `smoke:bot` (waiting for the Library pop-up window) and
`agent-board-smoke.mjs` (the board's Desk button click), as the 1.34.0 entry says. No NT8 harness run: no ChartBridge change.

## chart 1.34.1 (2026-10-21): the Trade tags panel keeps clicks made during a trade and on Last trade; the ARMED chip

WORK's test card on 1.34.0 (FROM_WORK_2026-10-21_release.md, step 3.5): a chip clicked while a trade was open (OPEN) or
on Last trade (AFTER) showed for a moment and never reached The Desk; clicks made while flat (PRE) were saved. The cause:
ChartBridge sends a fill's `u` with three decimals (sub-millisecond), the panel named the trade by that time, and a
record's `trade_open_ms` must be whole milliseconds, so the record was dropped as invalid before it was queued. Now the
trade's open and close times are rounded to the millisecond (The Desk matches a trade within 2 seconds, so the match is
unchanged), and a click that cannot be made into a record says so on the panel instead of vanishing. Page only: no
ChartBridge change (it stays 0.6.6). A new test fails on 1.34.0 and passes on 1.34.1.

The ARMED badge in a chart's header (Anthony 2026-10-21: the armed tags were to be "significantly reduced in size, almost
to a chip size"): a small chip that says ARMED only, 8 px type; the account or the group it trades is in its tooltip,
never on the chart. 1.34.0 shortened it only when the header ran out of room and showed the whole account when it had
no label.

## ChartBridge 0.6.6 and chart 1.34.0 (2026-10-20): the work requests of 2026-10-20, and the firm's limits on entries

Everything on `desk/work-requests-1020` since 0.6.5 and 1.33.0. **ChartBridge 0.6.6 is a recompile** (outside market hours);
**the page works with ChartBridge 0.6.2** (`minChartBridge` stays 0.6.2): with 0.6.2 to 0.6.5 what needs 0.6.6 (the firm's
minimum, the firm's rules on an account in no group, Remove a follower row) is not offered and no `riskAlert` comes. nt8/PROTOCOL.md
"The firm's floor, Remove a follower and the firm's limits on entries (0.6.6)".

**Anthony's decisions of 2026-10-21, added to this release.**

- **Trade tags** (`live/trade-tags.js`, a new page file): its own placeable panel (+ Add panel, Trade tags), following the order
  ticket's account and instrument, so it can sit out of the way. One click per chip, four rows: Setup (Continuation, Breakout,
  Reversal, Sweep/retest, Other), Grade (A+, A, B), Context (With-trend, Counter-trend, No context), Trigger (Absorption, Delta
  flip/divergence, Level hold/reclaim, Other); one chip per row, a click on the set chip clears it. Clicks only: no hotkeys, and
  Enter or Space on a chip records nothing. Each click is one record with its phase worked out from ChartBridge's position and fills:
  `open` while the trade is open (with the trade's first fill), else `pre` for the next trade or `after` for the last one (the Next
  trade / Last trade switch while flat). Records are append-only (a change is a new record); the newest of each row is its chip,
  shown with the phase it was set in. Everything else (levels, delta, time, MFE, MAE, hold, exit, the stop) is measured from the trade
  on The Desk. Records go to The Desk's new `POST /api/trade-tags` (TheDesk branch `desk/trade-tags`); while The Desk is not reachable
  they wait in this browser and are sent again every 10 seconds. A ticket on a group records each click for every member.
- **The stop record** (`nt8/ChartBridgeStops.cs`, a new add-on file; nt8/PROTOCOL.md "The stop record to The Desk (0.6.6)"). What
  was there: ChartBridge saw every order update (with the stop price) but kept none of it; The Desk had the fills (fill and exit
  prices and times) and the Tradovate Orders import (each order's last state only). Added: for every stop order on a watched
  account, whoever placed it, one event per change of NinjaTrader's state, stop price, quantity or fills, with the time ChartBridge
  saw it, queued in `pending_stops.jsonl` and sent to The Desk's new `POST /api/stop-events` (the fills' queue rules). On with
  `postFills` (or `postStops = true|false`). The Desk's `GET /api/trade-record` gives each closed trade its stop at send (price,
  distance in points from the fill, contracts, time), every modify, his first stop move after the fill, the fill and the exit.
- **groups.txt that cannot be read no longer blocks the bot, the agents or the copier** (Anthony's ruling, replacing the 0.6.6
  review's "they stay refused" below): they run on "the last groups that read cleanly": `groups.txt.good`, which ChartBridge writes
  after every clean read and every save (never `groups.txt.bak`, the copy before the latest save, one change behind; never `.tmp`).
  A read blocked by a sharing lock is tried 5 times, 0.1 s apart. With no `groups.txt.good` they wait. His single-account orders
  always go; his group entries and every change stay refused and the file is never rewritten; the Q-EXIT cancel of an exit left
  behind stays off. The banner says the machines run on "the copy of <time ET>", and each account's floor and rooms worked out from
  it carry `fromCopy` (the Accounts tab's Room tooltip and the ticket's room line say so). The page plays the alert sound with the
  groups.txt banner, never a dialog.
- **The review of b4bc612, fixed.** The stop record never writes or sends on NinjaTrader's order event thread: the event only adds
  to the queue in memory, the 10 s timer saves and sends (and ChartBridge's stop saves); at most 20,000 events wait (the oldest
  dropped, counted in `/diag` `stops.dropped`, said once); a 404 from The Desk means it has no stop record: nothing more is queued
  until the next start (`stops.deskHasNoStopRecord`); the values are the event's own (`OrderEventArgs`), a repeated final event is
  dropped, and a stop with no master instrument is skipped with one line. The Trade tags panel never trims a record The Desk has not
  taken (every pending record kept, the newest 400 of the rest), and says on the panel when any record was ever lost.
- **The review of 4406fcb, followed up.** `pending_stops.jsonl` is written outside the queue's lock (the order event never waits on
  the file; a failed write is tried again); a sent batch is taken off the queue by who its events are, so events the cap moved to the
  front meanwhile are never lost; ChartBridge's stop saves after it stops watching the accounts (a hard crash or power cut can lose
  up to 10 s of stop events); `groups.txt.good` is written through to the disk like groups.txt and ends with `# end <lines>`, so a cut
  copy is no clean copy and the machines wait.

**Tests for the 2026-10-21 additions (after the reviews of b4bc612 and 4406fcb).** `npm test` 871 pass, 0 fail (1 skipped: the PowerShell
updater tests). The Mono harness (`npm run check:orders`): 3423 checks, 0 failed (new: `StopsHarness`, 31 checks through
ChartBridge's own order event: the stop at send, a drag, the end and its repeat, the event's own values, a stop with no master
instrument, memory only on the event thread, the file written outside the queue's lock, a sent batch taken off by who it is (never newer
events the cap moved to the front), the cap, the switch, The Desk down, up, refusing one event and answering 404;
`GroupsHarness.LastGoodCopy`: groups.txt.good written after a clean read and a save with its end line, a cut copy treated as none, a .bak alone never used, groups.txt unreadable
or missing with a good .good, the machines not blocked and held by the copy's one direction, `fromCopy` on the accounts message, his
group entry and every change still refused, the alarm with the copy's time at sign-in; `AgentHarness`'s unreadable cases remove the
.good as well, as they test no clean copy). `nt8/check/check.sh` compiles. New smoke `npm run smoke:trade-tags` (screenshots
`trade-tags-flat-1366.png`, `trade-tags-open-1366.png`, `trade-tags-last-1366.png`, `trade-tags-panel.png`), 3 runs of 3 (and again after the review's fixes). Every other smoke in package.json passes here except two, each failing one check, and each
fails the same check at 1ef3e3b, before this work, in the cloud environment too, so the release commit's "every smoke passes" was not
so there: `smoke:bot` (waiting for the Library pop-up window, 30 s) and `agent-board-smoke.mjs`, the last part of `smoke:agent` (the
board's Desk button click, 30 s). `smoke:agent`'s 390 px error-line check failed once in a full run and passed 2 of 2 on its own.
After the review's fixes `smoke`, `smoke:trade-tags`, `smoke:accounts`, `smoke:group-ticket`, `smoke:member-rules`,
`smoke:flatten-every` and `smoke:workspace` were run again and pass; after the follow-ups, `smoke` and `smoke:trade-tags` again.

**Anthony's decisions of 2026-10-20: "Only absolutely critical things should stop an account from trading."**

- **His own entries: one hard check.** An entry (an order that opens or adds; the part past flat of one that turns) that would take
  the account over the firm's max contracts, a fixed number typed in its rules, is refused by ChartBridge with a short why on the
  ticket's note ("over SIM-B's max of 4 minis: this entry of 5 NQ would take it to 5 minis ... Nothing was sent; 4 NQ at most"), and
  nothing is sent. No pop-up: lower the size and send again. No max typed: no check. Exits, closes, flattens and stop or target moves
  are never checked. No floor, daily room or no-stop check is added; the 1.13.0 first-order NO STOP question is unchanged.
- **The bot, the agents and the copier's followers** (no one at the keyboard) are held back only on a KNOWN breach, by one shared
  check in front of every entry they place (the order path for the bot and each agent seat, the copier's `Eligible` per follower):
  over the max contracts; this entry's stop risk plus the open stop risk past a known room to the floor or a known daily room (the
  group sizing's arithmetic); or the account's daily loss already reached that trading day. Not known (a room, a risk, a balance):
  the entry goes. A follower that would break a limit skips that one copy; the leader and the others trade as normal. Each hold
  sends one alert.
- **Alerts, never modal.** ChartBridge sends `riskAlert` once when an account's daily room reaches 0 or below (no new machine entry on
  it for the rest of that trading day) and for each held entry or skipped copy. The page shows it in its ChartBridge banner (red for
  the daily loss, amber for a hold) with a short sound, once per window; the Account page's log keeps it.
- **Nothing ever flattens an account on its own.** The firm does that at its daily loss limit.
- **Group auto-sizing never above the firm max.** Since 0.6.5 a member was capped by one max in mini equivalents, the smaller of
  `maxMinis` and `maxMicros / 10`. After the review (Anthony's ruling, "10 micros = 1 mini") one combined rule holds every entry,
  his own, a group member's and the machines', whatever its instrument: after the order the total in mini equivalents (minis +
  micros / 10, held and working, every instrument) is at most `maxMinis` and the total in micro equivalents at most `maxMicros`, each
  when set. So a 2 minis / 40 micros account holding 15 MNQ cannot buy 1 NQ, and holding 1 NQ can buy 10 MNQ, not 15: the same answer
  whichever came first. (An earlier commit of this release, ef98500, counted micros against `maxMicros` and minis against `maxMinis`
  separately; replaced.) A member capped to 0 sits out and says it is at its max size.
- **Flatten every account** (approved earlier today): its own button in the top bar beside Flatten all, with one confirm listing each
  account and what it holds. It flattens every account ChartBridge lists with a position or a working order, the copier's, the bot's
  and the agents' included, whatever the ticket shows, with Armed off, paced within ChartBridge's 10 order actions a second as Flatten
  all. Flatten all on None still sends nothing. Its button, like every order button, goes by a click only. Under 1440 wide it reads
  "Flatten every" (the whole name in its tooltip and for screen readers) and the top bar's items sit 10 px apart instead of 16, so
  every control keeps its full size at 1366.
- **The ticket shows the account's room** (it did not: only a chart's header said "Limit N%" from 70 percent used): one quiet line
  for a single account where ChartBridge's numbers give them, "Room $900.00 daily · $1,700.00 to floor · entry $40.00 at stop" (Qty x
  the bracket's or the Order Strategy's stop), display only.
- **Audit: a tall Indicators menu** (a group opened, on a chart low on the screen) slid under the workspace's top bar. It now stops
  just below it, its list scrolling inside when needed, and a gear's card never goes above the bar either.
- **Found and fixed on the way: groups.txt refused its own file.** 0a9f315 (below) writes the firm's rules of an account in no group
  as a `rules` line, but the loader still refused any rules line for an account in no group, so after the next start the whole file
  was unreadable and every new entry refused. The loader now reads them.
- The top bar's delay line gives way part by part (the frame rate, the p95, the local delay) whenever it is cut, as it did with the
  clock warning: at 1366 with the v3 tabs Flatten every account takes its room.

**The review of 1310f06 (Anthony's rulings of 2026-10-21), fixed.**

- **The max, one rule** (above).
- **An exit refused at the max while the two position readings disagree.** The position an order closes is now the larger of the
  two readings, so an order that reduces by either is never checked (listed long 4 NQ with a sell fill of 4 not in the list yet: a
  sell of 4 goes).
- **A machine's entry with the open stop risk not known** is still held when its own stop risk alone is past a known room to the
  floor or daily room. Unknown rooms still never hold anything.
- **A group member with its room or open stop risk not known: "size it anyway".** It is sized by its risk percent and its firm max
  (and `maxQty`), the unknown room's cap skipped; a known room still caps its own stop. The ticket's projection says so quietly
  ("SIM-B: room unknown: sized by risk only"), and no confirm opens for it. The confirm now opens only when a member sits out for a
  real reason: its risk below one contract's stop, at its firm max or the `maxQty` cap, a known room too small, the copier's, the
  bot's or an agent's account, not in NinjaTrader or not connected.
- **groups.txt that cannot be read: "My single orders go".** His single-account entries go; group entries are refused with a banner
  saying why; the bot's, the agents' and the copier's entries stay refused (they read the groups: an agent's seats, the one direction of a member's group).
- **Holdings ChartBridge does not serve** are named by Flatten every account and Flatten all, in the confirm and the note: "Not
  covered (not served by ChartBridge): FUNDED-C YM 12-26" (ChartBridge's accounts entries gain `unserved`). With no v3 connection the
  confirm says it covers the trade accounts only.
- **The ChartBridge banner no longer pushes the panels down.** It floats over the top of the grid under the top bar. In the
  group-ticket smoke the fake's EVAL-B went Gone about 10 s in; its banner opened between measuring the group stop line and dragging
  it, moved every chart 46 px down, and the drag missed (the smoke failed about one run in five). The smoke also measures the line
  and the position label again right before it drags and hovers.
- **Going back to 0.6.5 after 0.6.6** (nt8/PROTOCOL.md): 0.6.6 writes a `rules` line for an account in no group, which 0.6.5 reads
  as an unreadable file (every entry refused). Take those accounts' rules off before going back.

**The work requests of 2026-10-20 (WORK and Anthony), built earlier on this branch.**

- **The floor from the firm's rules** (Anthony: "the floor and thus the % used for certain accounts is still wrong ... so it stops
  being an issue?"). An account in no group takes its type's rules too (`memberRules` there), so its floor trails and locks as the
  firm's. The computed room is the room; NinjaTrader's broker figure (which never locks) only when nothing is computed, and always
  sent beside it as `roomFloorNt` (the page flags a difference). `firmMinimum {account, minBalance}`: the firm dashboard's minimum
  balance seeds both highs (minimum plus drawdown), so the floor equals the firm's from then on; refused below the starting floor,
  above the lock, on a static drawdown or with no rules.
- **Remove a follower row** (`copierFollowerRemove`): an off row left from the October copier tests kept its account out of every
  group entry. Refused while the follower is on or the copier still holds anything there; the copier state says `canRemove`, and the
  Copier tab marks every saved follower row.
- **The Accounts tab's clean layout:** rows grouped by group with Sim folded, the Room column showing the tightest limit, each
  account's settings in a drawer, columns dragged wider or narrower (a double-click gives the default back), the firm minimum box,
  and flags where NinjaTrader's figure differs.
- **A group entry goes at once when every account takes it** (Anthony: "this screen should not pop up each time ... only appear with
  an issue"): the confirm only when one sits out; while Armed on a group a quiet preview shows "Next entry: ... at risk" in the
  ticket's state row; the hotkeys work with a group.
- **Order labels:** short labels name no group (an entry its count, the group on hover); stop and target labels say their ticks and
  dollars ("SL -80t -$120"), live as dragged.
- **Group trading in other windows:** another window follows the ticket onto a group (its Flatten all and Close sent nothing
  there), and a group ticket's charts draw the members' positions as one line ("LONG 36 · Lucid ×4"), each account in its tooltip.
- **Screens:** Save these screens and Open my screens (each saved window on its screen, unlocked by the opening window's PIN with a
  one-time code); the Screens button beside the gear.
- **The ARMED badge** gives way before the instrument and says the account's label or the group's name.
- **Indicators:** EMA and SMA (up to three lines each), Bollinger Bands and Wilder's RSI in the lower pane, off by default.
- The new group dialog's risk box starts empty; the old Account panel is no longer offered in + Add panel.

**Tests.** `npm test` 860 pass, 0 fail (1 skipped: the PowerShell updater tests, no PowerShell here). The Mono harness (`npm run
check:orders`): 3370 checks, 0 failed (new: `GroupsHarness.FirmLimits` (the page's max, exits and flips, an exit by either reading,
the reviewer's 15 MNQ / 1 NQ case, the daily loss alert once, the machines' holds, the open risk known and not, the bot's order path),
the combined max cases in `GroupEntries`, sizing with a room not known, a no-group rules line read at the start, an unreadable file
with his single orders going, `CopierHarness.FirmLimitSkip`; the copier's start check fixed for `canRemove`). New smoke
`npm run smoke:flatten-every` (Flatten every account, what it cannot reach, and the alert's banner and sound; screenshots
`flatten-every-confirm-1366.png`, `flatten-every-done-1366.png`, `flatten-every-alert-1366.png`); `smoke:group-ticket` checks the
ticket's room line (`group-ticket-room-1366.png`) and re-measures the stop line right before each hover and drag (the floating banner fixed the panels moving; the line's label still moves a few pixels with the price axis), 10 runs of 10 after both fixes (before them, about one run in five failed:
the release commit 1310f06 said every smoke passed, which was not so for this one); `smoke:noscroll` opens every group of every
Indicators menu (`noscroll-indicators-tall-1366.png`); `smoke:studies` allows the menu's own list to scroll below the top bar. Every
smoke in package.json passes but `smoke:headroom`'s "scrolled back, the icon at the top of the price scale" (it fails the same way at
caafbd0, before this work).

## ChartBridge 0.6.5 and chart 1.33.0 (2026-10-19): one group of accounts of different types and sizes, each with its own rules, traded from the ticket

Anthony's PRIORITY ask (FROM_WORK_2026-10-19_PRIORITY_multi_account_groups, "build it into the current build"): his three Lucid
accounts in one group (a 150K Flex eval, a 50K Flex eval, a 25K Daily intraday eval; three 50K Flex evals join tomorrow). A group had
one rule set, so two of three floors had the wrong numbers. **ChartBridge 0.6.5 is a recompile** (outside market hours); **the page
works with ChartBridge 0.6.2** (`minChartBridge` stays 0.6.2: with 0.5.8 to 0.6.4 it joins exactly as 1.32.0). nt8/PROTOCOL.md "Each
member's own rules and the risk percent (0.6.5)".

- **Each member carries its own rules** (ChartBridgeGroups.cs): account size, daily loss, drawdown amount and type, floor stops at,
  target, consistency, max minis and micros, and The Desk's type id, in a `rules` line per member in `groups.txt`. The group keeps what
  is shared (name, Type, hero, No hedging, risk) and its own rules for a member with none of its own. Floor, room, daily room and target
  left per member: its floor trails from its own highest close (EOD) or highest balance (intraday) and stops at its own lock.
  `accountGroup` takes the rules with the join (all or none); `memberRules` (new) changes them later; leaving or a deleted group drops
  them. ChartBridge holds them all, so it works while The Desk is down.
- **Migration.** A member with no rules line inherits the group's rules: a 0.6.4 file loads, gives the same numbers and is written
  back line for line (risk off adds no field). A ChartBridge before 0.6.5 reads a rules line as a line it does not know: the whole
  file unreadable, every entry refused with its alarm, never rewritten (the 0.5.8 rule; never a floor from the wrong rules).
- **The join is automatic** (Anthony: "I shouldnt have to manually assign the account types ... so its all automatic"). Picking a
  group takes the account's rules from its type on The Desk, a number set on the account itself on The Desk winning, and shows one
  compact row: the rules taken, the risk dollars and the highest close question, prefilled from The Desk's seed floor plus the
  drawdown when The Desk sends `seed_floor` (desk/reorg-prop-roi; read if present, else asked as before). Only an account with no type
  on The Desk gets the full rules form; Edit rules opens it on any join; a member's Rules (its Limits cell) changes its rules later.
  The type picker is 1.32.0's (Firm > Plan > Size), not repeated.
- **Trade the group** (Anthony 2026-10-19: "Trade the group (new)"). The order ticket's picker lists each group after the accounts
  ("Group Lucid (4)"; the hotkeys follow the ticket). Buy, Sell and a chart click on a group send one entry with its bracket stop to
  every member, each sized by ChartBridge from the group's risk percent of its own max loss (its drawdown amount: 10% is $200 on a
  50K, $450 on a 150K): contracts = floor(dollar risk / (stop ticks x tick value)), in the entry's own instrument. Guards, in order: a
  member whose room to the floor (or, with a daily loss rule, daily room) is not known sits out; never above its max size (minis or
  micros, from its rules) nor ChartBridge's `maxQty` for the root, less what it holds and has working on that side (an add is sized
  the same way); the stop loss within its room to the floor and its daily room; a member at 0 sits out and says why. No stop: refused
  ("a group entry needs a stop"). The ticket first asks ChartBridge (`groupPreview`) and shows one confirm with each account's size,
  dollar risk and budget, or why it sits out; Send (a click only) sends `groupOrder` with those sizes, which ChartBridge works out
  again and refuses whole if any changed; each member's entry then goes through the order path (every gate, one direction per
  group, its own legs). Close, Flatten all, B/E (each member's own break-even) and Cancel all act on every member. A member that is
  the copier's leader or a follower, the bot's account or an agent's sits out (as a group trading seat). The group's risk off: a
  group entry is refused. The copier, the agents and single account tickets are unchanged. `accountState.rules` gains `maxMinis`
  and `maxMicros` (0 none).
- **Anthony's answers (2026-10-19), built.** (1) A group ticket's charts draw the group's order lines: one line per level (the
  members' orders of one role, side and kind at one price, and their planned lines), its quantity the sum, labelled with the group
  and how many accounts it covers ("STP 9 · Lucid ×4"; the engine's `group` field, CHART_STYLE.md), each account's order in its
  tooltip. Dragging a group stop or target moves EVERY member's order to the same price, the price dropped at: one `change` per
  member, each ChartBridge's single path (a stop already traded is refused for that member as on one account), and the ticket says
  each member's result ("Group stops to 25,406.75: SIM-A, SIM-B moved; SIM-C: refused (...)"); its x cancels each, a planned
  line's drag or +SL / +TP sends `plan` to each. (2) An Order Strategy may go with a group entry: its stop sizes each member (the
  same formula and guards) and its targets and stop management run on each member's own entry. (3) The copier, bot and agent sit
  outs stay. (4) The room cap counts ALL the member's open stop risk on that side: each position it holds there at its working
  stops, measured from the last price (a stop past the price in profit risks 0), comes off its room to the floor and its daily
  room before the new entry's stop; a position with no working stop for some of its contracts makes the risk not known, so it sits
  out and says why.
- **The review of d7c8e50, fixed.** The open stop risk counts every working entry at its own stop and every position on both
  sides (each contract month from its own price); one lock holds a group entry from its sizing to its last order, and page entries
  take it too, so two windows cannot both pass the room check; the confirmed sizes carry their accounts; the max size counts every
  instrument in mini equivalents (10 micros = 1 mini); a stop-limit strategy sizes from its stop plus its limit ticks; the preview
  applies the bracket cap; the group's Close, Flatten all, Cancel all, B/E and lines leave out the copier's, the bot's and an
  agent's accounts (`tradeOut`) and say so; one id per planned group level; the ticket shows the group's risk in place of QTY and
  each member's position; a member that leaves the group mid trade is named (its own stops stay); the join row shows the seed's
  date ("highest close from The Desk's seed of 2026-10-17").
- **The re-review of c360a20, fixed.** A closing side OCO set (an ATM's or a typed stop and target) is one exit up to the position;
  every OCO order on the adding side counts in the open stop risk and the max size. With both max limits set, the smaller (4 minis /
  20 micros is 2 mini equivalents). A page market exit never waits on the group entry lock (only entries take it), and a group
  entry's answer is sent after the lock is let go. The ticket redraws for the groups only when membership, tradeOut or a member's
  positions change.
- Tests: `test/member-rules.test.js` (The Desk's rules with an account's own numbers winning, the seed floor, the form's checks, the
  messages, the display and the risk dollars, the fake bridge's mirror of the harness, the old ChartBridge's key lists, the source);
  the Mono harness `GroupsHarness.MemberRules` (the migration of a 0.6.4 file, every refusal, three types in one group with each floor,
  daily room and target, EOD and intraday trailing to each lock, a restart, memberRules, leaving and joining again, the risk percent,
  unreadable rules lines); `npm run smoke:member-rules` at 1366 x 768 (screenshots `member-rules-join-auto-1366.png`,
  `member-rules-join-form-1366.png`, `member-rules-edit-1366.png`, `member-rules-accounts-1366.png`, `member-rules-dialog-1366.png`).
  `smoke:settings`: the join question for an account with no type is now the full form with the same question. The group ticket:
  `GroupsHarness.GroupEntries` (each guard with its words, rounds to 0, a room not known, adds, no stop, the sizes changed, risk off,
  the placing, one direction per member), the fake's `groupSize`, `groupPreview` and `groupOrder` with the same numbers, and
  `npm run smoke:group-ticket` (screenshots `group-ticket-confirm-1366.png`, `group-ticket-placed-1366.png`,
  `group-ticket-lines-1366.png`, `group-ticket-moved-1366.png`), `test/group-ticket.test.js` (the lines, the drag to one price with a
  member refused, a strategy in place of the bracket, B/E and Close per member) and harness cases for the strategy sizing, the
  open stop risk cap and the move with one member's stop already traded.

## chart 1.32.2 (2026-10-19): a trade's own result decides its colour

Page only; ChartBridge is unchanged. **A trade can carry `pts`**, its signed result in points: when it is a finite number it
decides the colour of the trade's dotted line and chip and the chip's default text, instead of (pOut - pIn) * dir. The Desk's
Review draws a trade with adds from its first entry fill to its last exit fill (so every mark sits on a bar), while its result is
the contract weighted average: long 1 at 100, add 2 at 110, out 3 at 105 is -1.67 pt and is now drawn in the loss colour, not the
profit colour first to last would give. A trade without `pts` draws exactly as before. Tests: test/trade-pts.test.js.

## ChartBridge 0.6.4 and chart 1.32.1 (2026-10-19): no false no-trade-record alarm, the copier's leader back to none, Merge on an off follower

Three bugs Anthony hit at WORK on 2026-10-19 (ChartBridge 0.6.3). **ChartBridge 0.6.4 is a recompile for its own fixes**
(Anthony does it on each PC outside market hours); **the page works with ChartBridge 0.6.2** (`minChartBridge` stays 0.6.2).
Nothing changes on the order path: exits, legs and flattens are as before.

- **No false "no trade record" alarm on a fresh fill** (FROM_WORK_2026-10-19_BUG_false_orphan_alarm). A 1-lot long that filled
  39 s after it was placed raised "agent manrae holds 0 on Sim101 MNQ with no trade record (ChartBridge restarted)" 26 ms
  before its trade record opened, then every minute while the trade was followed with its stop and target working; ChartBridge
  had not restarted. Four fixes in `Seat.WarnHeldByStopOnly` and `RepeatTradeLost`:
  - the race: NinjaTrader shows the entry filled, the position moved and its legs working before the execution event that
    opens the record comes through, so the error now needs that state on every pass for 5 s (`OrphanConfirmMs`) with no fill
    NinjaTrader shows ahead of its event; a record, a flat pair or anything else working starts it over;
  - it clears: once a trade record follows on that pair, or the pair is flat, the error stops and, if it was sent, the pages get
    one `info` line ("agent <id>: the no-trade-record error on <account> <root> is cleared: ChartBridge follows its trade <tag>
    there now", or "the pair is flat");
  - the quantity: what the account holds by the effective reading (it counts a fill not yet in NinjaTrader's position), the
    listed one when that is 0, never "holds 0" while the account holds 1;
  - the reason: "ChartBridge restarted" only for a position that was there when this run of ChartBridge began watching the
    account (and has not been flat since); otherwise "opened while ChartBridge was running".
  After a real restart the error now comes 5 s later than before (or, with the flatten job already running, after its 30 s hold).
- **The copier's leader goes back to none** (chart 1.32.1, page only). The Copier tab's Leader none sent nothing, so the picker
  snapped back to the saved leader; it now sends `copierSet` with `"leader": null`, which ChartBridge takes since 0.4.3 (no
  leader, stood down, saved in `copier.txt`, so none survives a restart). A saved leader still comes back at start stood down
  until Re-arm ("ChartBridge started: check the accounts and press Re-arm").
- **Merge on a copier follower that is off.** The page lists every account as a follower row, so with the copier on Merge was
  refused on every account ("is a copier follower: Merge is refused ..."). It is now refused only on a follower that is on, or
  on one that is off while the copier still has something of its own there (a copied position, a copier entry, stop or close
  that may fill, a reduce or a wait), with its own words; an off follower with nothing of the copier merges as any account.

## 1.32.0 (2026-10-19): the account type picker as Firm, Plan and Size

Page only, no recompile (ChartBridge 0.6.2 as for 1.31.0; `minChartBridge` stays 0.6.2). The Desk's list of account types now holds
about 208 types from 9 firms, and one flat dropdown of them was not usable (Anthony 2026-10-19: "far to many accounts for just a drop
down"). He chose Firm > Plan > Size, with "firms I actually trade first", and for the Accounts tab "Text + Change" (the three selects
side by side cut the labels to "Luci", "Topst", "Tradir" at 1366 x 768), then "Narrower Room" for the column's width and "not
known" while The Desk is not reachable.

- **The picker's pure parts (live/groups.js GroupsCore).** `typeParts` splits a type's name as The Desk writes it ("<Plan> <Size>K
  <rest>", e.g. "LucidFlex 50K Eval", "Trading Combine 50K", "Master 25K Option 2 EOD"): the plan is the text before the first
  "<number>K" token; a name with no size token (or nothing before it) is plan "Other" and shows its whole name. `typeTree` sorts:
  the firms in use first (from the GET /api/chart-accounts rows the page already reads: the firm of each account whose type is set,
  and the firm The Desk gives on a row, its `firm` field, type set or not), then the other firms A to Z (all A to Z while The Desk is
  not reachable); within a firm the plans A to Z; within a plan by the size number, then Eval,
  Challenge or Test before Funded, Qualified, Sim-Funded or Account (any other words between them), then the rest A to Z.
  `cascadeView` gives the three selects' options and `cascadePick` each choice and what it sends.
- **Accounts tab, Account type ("Text + Change").** The cell shows the account's type as plain text ("LucidFlex 50K Eval"), cut at
  the cell's end where it is long, with the firm and the whole label in its tooltip ("Lucid LucidFlex 50K Eval (not checked)"), and a
  small Change button; with no type, "Not set" and Set. A type no longer on The Desk's list shows as before, "(not on The Desk's list
  now)". Change (or Set) opens a row under that account, as Apply's question does: Firm, Plan and Size at full width with full labels
  (Size: "50K Eval", "(not checked)" until checked), then Save, "Not set" (only when a type is set) and Cancel. No select sends
  anything (in Chromium an arrow key on a closed select fires change, so a select that sent could save a wrong type by accident);
  a firm with one plan takes it at once, and going back to the account's own firm shows its own plan and type again. Firm and Plan
  keep the focus where it is, so the arrow keys move through the firms and plans. Save is enabled once a Size other than the
  account's own is chosen; Save (a click, or Enter on it: the one button on the Account page that works by keyboard) sends the PUT
  /api/accounts/{account}/account-type of 1.30.0 and closes the row; Not set sends null and closes it; Cancel closes it and sends
  nothing. After Save, Not set or Cancel the focus goes to that account's Change or Set button (after a save, once it is back). When
  the list is drawn again, the control with the focus keeps it. One row open at a time (Change on another account closes the first). Read only (no Change or Set, no row) while
  The Desk is not reachable, as before; Apply and its question row are unchanged. While no Desk rows have been read (The Desk not
  reachable since the page opened) each cell says "not known", not "Not set", with the tooltip "The Desk is not reachable, so the
  account's type cannot be read now"; when The Desk stops answering later, its last rows show as before.
- **Accounts tab, "Narrower Room".** At 128 px the column cut "LucidFlex 50K Eval" to "LucidFlex..." (and to "Luc..." beside Change
  and Apply). The column is now 244 px, so "LucidFlex 50K Eval", "LucidPro 150K Funded" and "Trading Combine 150K" show whole at
  1366 x 768 beside Change and also beside Change and Apply (about 220 px was the ask; at 220 px the three still cut beside Apply,
  which needs 241 px). The width comes from the Room only (2.4fr to 1.45fr: 295 px to 178 px at 1366); the other columns keep their
  widths. A long Room is cut at the cell's end, and its whole text is now the first line of its tooltip. Longer type names
  ("LucidDaily 150K Eval Intraday DLL Off") may still cut, whole in the tooltip.
- **Settings, the rules dialog.** The same three selects in the place of the one Account type select. Choosing the size fills every
  rule box and the Type as in 1.30.0; "Not set" clears the link; Firm and Plan alone fill nothing and keep the type chosen last for
  Save. Firm and Plan keep the focus where it is; after a Firm or Plan change with Size still blank, a line under the selects says
  "still: <the type chosen last>" (what Save keeps), gone once a Size is chosen. Update opens on the group's type.
- Tests: `test/account-types.test.js` (the split, the order with a row's firm counted, the send rules, the selects as data with a
  type gone, the wiring: no select sends or moves the focus, Save sends the Size chosen, Not set sends null, Cancel sends nothing, the focus back
  on Change or Set, one open row, the dialog's "still:" line);
  `test/fake-desk.mjs` gives `sampleFirmTypes()` (Topstep, Bulenox and FundedNext types, made-up values); `smoke:settings` runs the
  Accounts tab against the fake Desk at 1366 x 768 (text and Change or Set, the cell fits, the 244 px column, the three names whole
  beside Change and beside Change and Apply, the Room's text first in its tooltip, the row's order with a firm in use from a row's
  firm, ArrowDown on Firm keeps the focus there and sends nothing, ArrowDown on Size sends nothing and enables Save, nothing sent
  for Firm, Plan, Size or Cancel, one row at a time, one PUT on Save by Tab and Enter, null for Not set, the focus on Change or Set
  after Cancel, Save and Not set, "not known" and read only with The Desk down) and the dialog's fill and its "still:" line by
  ArrowDown on Firm; screenshots `settings-types-text-1366.png` (the text cells),
  `settings-types-change-row-1366.png` (one Change row open, Save enabled), `settings-group-type-still.png` (the dialog's "still:"
  line) and `settings-types-desk-down-1366.png` (The Desk not reachable),
  beside the 1.30.0 ones. The check that the Room is no narrower than without the column is gone (Anthony chose a narrower Room).

## ChartBridge 0.6.3 and chart 1.31.0 (2026-10-16): the audit fixes for ChartBridge and the chart page

Audit C (the live-only quirks of a laptop: off at the wrong hour, asleep, a power cut, flaky Wi-Fi), all ten findings, approved by
Anthony on 2026-10-16 with his decisions on C5, C7 and C9. **ChartBridge 0.6.3 is a recompile for its own fixes; the page works with
ChartBridge 0.6.2** (`minChartBridge` stays 0.6.2). Order path: exits always go; the only behaviour that changes on the order path is
what Anthony decided (the kill switch kept through a restart, the flat time closing with the data feed down, the copier's leader
re-arming by itself).

- **C1: a missed 17:00 ET reset is caught up.** At start and on every 2 s check, when `daily-reset.txt` names a day older than the
  latest 17:00 ET at or before now (the page's `resetDay` rule), the reset to None runs then, with the same Idle and skip rules and
  notes that say it was caught up. No file is not a missed break; a day ahead of now is not due.
- **C2: a close or a high ChartBridge did not see never overstates the room.** `account-marks.txt` keeps the last close seen, the last
  reading's balance and flat state, and any missed close or day (12 fields; a 0.6.2 file reads as before). After a gap (a restart, a PC
  asleep, an account not connected for 10 s): nothing traded means the missed close was that balance; otherwise the trailing `floor`
  and `roomFloor` are null with the reason (in `accounts` and `accountState`) until the account is put in its group again with the
  highest close. Going back to 0.6.2 makes it read the file as not understood: its trailing floors are null (never a guess).
- **C3: state files survive a power cut.** Every state file is written through a temp file opened write-through and flushed
  (`Flush(true)`) before the replace, which keeps the old copy as `.bak`; day-file appends are flushed too. A file that reads but is not
  understood falls back to its `.bak` with a note to the pages. A damaged agent day file keeps the trades, losses and plan ids that
  read (and its `.bak`), never resets them, stands the agent down for this run only and is written again at once; the alarm no longer
  says to delete it.
- **C4: a file held open at the start is read again** (agent rules, account, day, `agent-standdowns.txt`): no new entries meanwhile,
  read on every 500 ms check, the alarm only after a minute, and the stand-down gone by itself once it reads.
- **C5 (Anthony's decision): the kill switch survives a restart.** `agent-<id>-kill.txt` per agent and `bot-kill.txt`, written and
  removed only by the page's kill message. `welcome` carries `killed`; the page's `agent` rows and `bot` carry `killedAt`; the Board
  and the agent's desk say "kill switch on since <time>".
- **C6: the Accounts tab after ChartBridge drops** keeps the last rows dimmed and marked "as of hh:mm:ss ET (not connected)", Conn
  unknown, and the Accounts, Positions and Working orders footers say so. Group, Account type and Limits stay, "not known (not
  connected)".
- **C7 (Anthony's decision): the flat time with the data feed down.** No trade because NinjaTrader's data feed is down, with the
  account Connected and the market open by the calendar: the flatten goes anyway and the pages are told why. The feed up and no trade
  is a real halt, as before.
- **C8: nothing ends a trade while the account is not Connected** (the ghost-trade end, the drop against the other side, the owner
  lock's release); once Connected again it must stay so for 3 s before they look.
- **C9 (Anthony's decision): the copier's leader** counts as gone only after about 10 s not Connected, and stood down by that the
  copier re-arms by itself once the leader is back and every follower matches its position, with a status line each time.
- **C10: a late flatten names the real time** ("flattened at 16:40 by its rules (its 15:55 flat time passed while ChartBridge was not
  running or not watching)").
- An account on None is "account - (None)" in the Output window and the logs, never "(LIVE)".
- `nt8/update-pc.ps1` (the ops audit): a git that times out is ended with the programs it started (taskkill /T, as
  `botlab_update.ps1`), and a stale lock on `refs/remotes/origin/main` or `packed-refs` (older than 10 minutes) is removed before the
  fetch, so one ended fetch no longer means `fetch_failed` for good.
- **The independent review's fixes.** HIGH 1: a branch whose account is not known yet (not listed by NinjaTrader, not Connected,
  or Connected under 30 s) is never put on None by the daily reset, caught up or in the break; it keeps its account and stays
  pending in `daily-reset.txt` until it is known. MED 2: a day `.bak` of another session is never merged. MED 3: an agent's
  account and rules, `agent-standdowns.txt` and `groups.txt` never take their `.bak` on their own: they stand down as in 0.6.2
  and the alarm says what the copy holds and how to use it (`daily-reset.txt` and `account-marks.txt` still fall back on their
  own). MED 4: only the flat time's job closes with the data feed down. MED 5: a file missing after a cut-off replace with a
  `.bak` or `.tmp` beside it: the same rules. LOW 6: a day file read after a wait keeps what was booked meanwhile. LOW 7: a read
  after a wait never switches an account chosen on the page. LOW 8: NinjaTrader's own trailing room when a high may be missed,
  and the warnings by the group's drawdown type. LOW 9: no trade since the start counts as the feed down. LOW 11: a day file
  repair keeps the good `.bak`. A kill file held open at the start is read again, killed meanwhile.
- **The review's second round.** A page choice (an agent's account, group, league seat or None, the bot's account, the copier's
  leader) always wins over a pending reset; the reset's settle is `SteadyMs` (30 s), as the rest of ChartBridge; a branch whose
  reset is pending takes no new entries ("waiting for the daily reset"), exits, legs and flattens never affected; a retried
  catch-up after a restart still says caught up; the missing-file alarm names the exact files to delete.
- **Going back to ChartBridge 0.6.2** (review LOW 10): 0.6.2 reads the 12-field `account-marks.txt` as a file it does not
  understand and never rewrites it, so its trailing floors and its computed `realizedToday` and `pnlToday` are not given until
  that file is deleted. 0.6.2 ignores `agent-<id>-kill.txt` and `bot-kill.txt`: a kill switch on stays on in the file, so a kill
  released under 0.6.2 comes back on when 0.6.3 starts again (release it on the page then). 0.6.2 reads only the day line of
  `daily-reset.txt` (a pending branch is not tried again by it).
- Tests: harness cases for every finding (BotHarness, GroupsHarness, AgentHarness, CopierHarness), the PowerShell tests for the
  updater, and `smoke:accounts` drops the fake ChartBridge (accounts-9-dropped-1366.png). The harness runs the daily reset only when a
  case calls it (`ChartBridgeBranches.HarnessManual`), never on the test PC's own clock.

## 1.30.0 (2026-10-16): account types from The Desk's ledger, and the Settings cleanup

Page only, no recompile (ChartBridge 0.6.2 as for 1.29.0; `minChartBridge` stays 0.6.2). After 1.29.1. Wave 5 (Anthony 2026-10-16: "a
repository of all the different firms and account types ... when a new account was added, I could just select the account type from a
drop down"). The ledger lives on The Desk; the page reads it and copies a type's rules to ChartBridge only when Anthony applies them.

- **The Desk's list (live/accounts.js `readTypes`).** GET /api/account-types from The Desk's address (`deskBase()`, as the limits),
  with the limits now and every minute. The last good list is kept in this browser (`live-account-types-v1`, every read and write in
  try/catch; the page works without it) and used while The Desk is not reachable, with "the list as of <time> ET" on the Accounts tab
  and in the rules dialog. Money is read in dollars, as GET /api/chart-accounts and The Desk's prop tables. A type is "checked" only
  when The Desk says exactly that; every other type shows "(not checked)" after its name wherever it is offered.
- **Accounts tab: Account type.** A column between Group and Limits (once ChartBridge sends groups and the list is known): "Not set",
  then every type as "<firm> <name>". Choosing one sends PUT /api/accounts/{account}/account-type `{"account_type": id|null}` and shows
  what The Desk says after (a refusal goes to the window's note). Read only while The Desk is not reachable.
- **Apply its rules** (an account in no group with a type) asks first and only then sends the existing accountLimits; the question
  shows each number and how it was worked out. A static type: My floor is the account size less the drawdown. A trailing type (end
  of day or intraday) never sets My floor: ChartBridge does not trail My floor (an account in no group keeps its floor as typed), so
  any fixed floor would go stale after a new high and overstate the room. My floor is sent again exactly as it was, and the question
  says "A trailing floor is tracked only in a group: put this account in a group (a one-account group is fine) so ChartBridge trails
  it from its highest close." My daily: the type's daily loss limit; when the type has none and the account has its own, the question
  says "My daily none (it replaces your $X)".
- **The join question for an intraday group** asks "highest balance so far (intraday)" (end of day: "highest close so far", as
  before). The message is the same `highClose`, which ChartBridge 0.6.2 takes as the start of both its highs.
- A type's "floor stops at" is ignored at or below the starting floor (size less the drawdown) and on a static drawdown, also in this
  browser's copy of the list. Filling from a type with no Type (Evals or Funded) set keeps the group's own Type, and that is not a
  difference. The Account type column is narrow at 1366 x 768 (names cut, whole in the tooltip) so the Room keeps its width; a picked
  type stays shown until The Desk's rows are read again.
- **Settings, Account groups, the rules dialog.** An Account type select at the top fills every rule box (size, daily loss, drawdown
  and its type, floor stops at, target, consistency) and the group's Type (Evals, Funded, not set) from the type; the name is never
  touched (Anthony names his groups). Any box can still be changed; Save sends groupSave as before, so the rules are on the PC. A type
  missing a value a group needs says so.
- **The group's link to its type.** Kept in this browser (`live-group-types-v1`, keyed by group id: the type's id, its version and
  name). groups.txt cannot carry it without a ChartBridge change: ChartBridge 0.6.2's groupSave refuses any key it does not know. A new
  group's link is kept once ChartBridge answers with its id; a deleted group's link goes with it.
- **Warnings, never blocks.** A group whose rules differ from its type's current values (a new version on The Desk, or a box changed
  by hand) shows "rules differ from <type>: Update" in Settings; Update refills the dialog from the type and puts Save in focus. A member
  account whose own type is not the group's is named under the group in Settings, and on the Accounts tab with a warning row under
  it and its dropdown marked. Nothing is refused anywhere.
- Tests: `test/account-types.test.js` (the list read clean, "(not checked)", the fill, the differ check, Apply's numbers (a trailing
  type never sets My floor, static, what My floor and My daily replace, an account gone sends nothing), the copy and
  the links with storage blocked, the member warning, the chart-accounts rows, the wiring, and the fake Desk against the contract);
  `test/fake-desk.mjs` answers the spec's account-type routes; `smoke:settings` adds the whole flow at 1366 x 768 against the fake Desk
  (screenshots `settings-types-accounts-tab.png`, `settings-group-type-filled.png`, `settings-types-differ.png`).
- **The Settings cleanup.** Every section is collapsible from its header row (the heading as before, the whole row a button with a
  small caret; no motion: a section opens and closes at once): Charts, Hotkeys, Order Strategies, Entry types, Large prints, The
  Desk, ChartBridge PIN, Layout and Account groups. Open or closed is remembered per section in this browser
  (`live-settings-sections-v1`, try/catch; another window's change is followed), and Collapse all / Expand all sits in the first
  header row (Charts), with no row of its own. The order, most used first: the first column what is changed while trading (Charts,
  Hotkeys); the second Order Strategies and Entry types, then what is set once (Large prints, The Desk, the PIN, Layout); the Account
  groups keep their own column. Every section starts open, as before. Settings is placed again whenever a section opens or closes,
  another window changes them, or the groups column comes or goes, so in its fullest form (ChartBridge v3 with The Desk and the
  groups) it sits under the gear at 1366 x 768 and never covers the top bar (1.29 placed it before the groups column showed, over
  the top bar), with no scroll, open, partly closed or all closed. Nothing else changes in look.
- Tests: `test/workspace.test.js` (the kept state, junk and defaults, the label, the order and the wiring); `smoke:settings` adds the
  sections at 1366 x 768 (screenshots `settings-sections-open-default-1366.png`, `settings-sections-charts-closed-1366.png`,
  `settings-sections-closed-1366.png`, `settings-sections-open-1366.png`).

## 1.29.1 (2026-10-16): one missed PC helper poll no longer flips the Agent tab

Page only, no recompile (ChartBridge 0.6.2 as for 1.29.0; `minChartBridge` stays 0.6.2). After 1.29.0 (#51).

- **The missed-poll grace (live/agent-helper.js `pollStep`).** On the laptop install (page 1.29.0, ChartBridge 0.6.2, the Bot-Lab
  PC helper on 127.0.0.1:8767), about once a minute while an agent was On the Agent tab flipped for one poll to Build `-`, On and
  Off greyed, Session and Overall `-` and "The PC helper is not running on this PC", then came back on the next poll, while the
  helper stayed up and answered every /status. Any one failed GET /status (the 4 s timeout, a network error, or an HTTP status the
  client reads as down, a 500 too) set the reach to down. Now one miss right after a good answer keeps that answer (the build,
  On or Off, the spend, the line) for one poll, as long as that answer arrived at most 8 s before the miss; the second miss in a row is down and
  says "not running" as before. The 8 s covers the worst single miss (3 s poll plus the 4 s timeout after a good answer); a helper
  really gone (connection refused at once) says not running on the second poll, about 6 s after its last answer, and an answer
  that arrived more than 8 s before the miss (the tab was hidden, polls stopped) is never kept. 401 (the PIN), 403 (refused), 400 and 409 and every good
  answer are taken as they come, exactly as before, and end the grace.
- **Nothing starts on an old answer.** In the grace the Agent card's header label says "PC helper slow" (the existing label,
  short enough for its one line, no new colour) while the last answer stays on screen, On is held (greyed) and does nothing if pressed, the
  board's Start in Shadow is held, and Assign hero (and its Continue and pick) sends nothing and says the helper is slow. Off stays
  as the last good answer allows: it ends only the agent shown, his position comes from ChartBridge (not the helper), and the
  helper itself answers it (a failed Off says so, as before). The On/Off job flow (Shadow, Flatten, Off) is unchanged.
- Tests: `test/agent-helper.test.js` (one miss keeps the answer, a 500 and a 200 with no agents are misses, two in a row are down,
  an old answer is never kept, recovery, 401, 403, 400 and 409 unchanged, Assign refused while slow, the wiring);
  `smoke:onoff` adds one 500 (the tab holds at every 100 ms sample, the slow note shows, On is held) and two in a row (not
  running, then back), with the fake helper's new `setFail(n)`; screenshot `agent-onoff-slow.png`.

## ChartBridge 0.6.2 and chart 1.29.0 (2026-10-16): group stand-downs, Clear stand-down, and league seats

SPEC CE-2, Phase 4 pieces 5 and 4 (DECISIONS 2026-10-15i, 15j, 15k, 16m). **It needs the recompile: the page needs ChartBridge 0.6.2**
(`minChartBridge` raised to 0.6.2); a PC on an older ChartBridge keeps the page it has, and the PC updater waits. Order-path change
(Anthony approved order-path edits for Phase 4): new entries can now be refused by a stand-down and by a league seat's Sim check; nothing
else changes, and exits are never gated.

- **Group stand-downs (ChartBridge 0.6.2).** The runner sends `standDown {group, kind, why}` on the agent channel (raise only; the agent
  has no clear). ChartBridge keeps it in `agent-standdowns.txt` (written only by ChartBridge; survives restarts and the 18:00 roll; a
  deleted group's lines go with it) and refuses every new entry from that build on that group: the whole plan at check 2 for a group,
  the one seat for an account inside the group, and again per seat under `PlaceLock`. Raising it cancels that build's unfilled entries
  there and expires its open proposals; positions keep their stop and target; Flatten, the agent's flatten, protect, the legs, flatAt
  and the stop placed again always go. A file that cannot be read is never written over and (Anthony 2026-10-16) refuses agent entries only on accounts in a prop
  group: accounts in no group (a Sim league seat, a personal account) keep trading and exits always go; with `groups.txt` unreadable
  too, accounts that are not Sim are refused and Sim accounts allowed. The pages still get the reason and the alarm.
  `agentState.groupStandDown` to the runner; `agent.standDowns` and `agentStandDowns` (every stand-down, a hero not connected too) to
  the pages.
- Fix round 1: `agentHello` refuses a build with a space at either end (a build cut on the space before its stamp) and a
  second hello with another build on the same connection; a missing `groups.txt` keeps every stand-down (the file is not rewritten);
  at most 200 stand-downs for a group ChartBridge cannot find (groups.txt unreadable; a raise for a known group is always taken),
  refused, logged and alarmed once per build and group; a repeat raise logged once per build and group.
- **The group's Type for the runner.** The agent's `welcome.group` is `{id, name, accountType}` (`eval`, `funded`, or null) and
  `agentState` gains `groupType` (the same value), so a Type changed in Settings reaches the runner without a reconnect.
  `accountState` gains `accountType` (after `noHedge`; the account's group Type, null when not set or not prop), so a hero on one
  account inside a prop group knows it too.
- **Clear stand-down (chart 1.29.0).** The Board shows each stand-down as an amber row under its hero (the group, the kind and why,
  since when) with Clear stand-down: one click sends `agentStandDownClear {cid, build, group}` (signed-in v3 pages only, gate 7),
  which ChartBridge logs "cleared on the page".
- **League seats.** `agentAccount {account, league: true}` makes the agent a league seat on one Sim account (never a group, never None);
  ChartBridge reads Sim fresh at `agentAccount`, at plan check 2 and per placement under `PlaceLock` (an unknown provider is no Sim:
  "agent <id> is a league seat: Sim accounts only"). Saved as `league<TAB><account>` (a ChartBridge before 0.6.2 stands the agent down
  on it). `welcome` and `agent` carry `league`. It starts in Shadow and goes to None at the 17:00 reset like every agent. The Agent
  tab's picker lists a league seat on each account (a LIVE one with the reason, never offered); the Board shows PROVING n of 100 from
  the PC helper's `liveN`.
- PROTOCOL.md "Group stand-downs and league seats (0.6.2)". Tests: AgentHarness (raise and refuse, one account inside the group, other
  builds and accounts unaffected, exits, raise mid fan-out, proposals expired, restart, the roll, a deleted group, unreadable and
  unwritable files, the agent cannot clear, the page clear and gate 7, league at agentAccount, check 2 and placement, the old reader),
  GroupsHarness (the delete hook; page orders never gated), test/standdown.test.js, and the board smoke's league and stand-down rows.

## ChartBridge 0.6.1 and chart 1.28.0 (2026-10-16): a group's default hero, and the heroes-on-duty board

SPEC CE-1, Phase 4 pieces 3 and 2 (DECISION 2026-10-15k). **It needs the recompile: the page needs ChartBridge 0.6.1**
(`minChartBridge` raised to 0.6.1); a PC on an older ChartBridge keeps the page it has, and the PC updater waits. Nothing new in
the order path: no new trading restriction, and single-account and group trading work exactly as in 0.6.0.

- **A group's Type and default hero (ChartBridge 0.6.1).** `groups.txt` gains two fields after `consistency`: the Type (`eval`,
  `funded`, `-`) and the default hero (a build name, `-` for none); a 0.6.0 line reads as not set and none, and a 0.5.8 or 0.6.0
  ChartBridge keeps the two fields as read. `groupSave` takes them as `accountType` (the message's `type` is its kind) and `hero`,
  both optional (absent keeps them, `-` clears), shapes only; the `groups` message carries both. ChartBridge never knows heroes.
- **Settings, Account groups (chart 1.28.0).** The rules dialog has Type (Evals, Funded, Not set) and Hero on duty: None, then every
  hero the PC helper lists with its tier, and a warning beside it when its tier does not fit the Type (shown only; he can pick any).
  Each group's row says its Type and hero. The No hedging switch and Rename keep them.
- **The Agent tab's picker.** For an agent on a group, the build picker preselects the group's default hero (after a build he
  picked or the one he runs; the picker stays) and lists every hero with its fit warning for the group's Type. Tier fit: Not ready
  fits nothing; Acceptable fits Evals (guidance: at most 3 evals at once); Good, Great and Exceptional fit both; no tier says "tier
  unknown" with why (no rating on this PC yet, or the PC helper is not answering); no Type: no fit warning ("type not set").
- **The heroes-on-duty board.** The Agent tab's strip has Board (kept in this browser): one row per agent slot that is on or has an
  account or a group (hero name and build, tier chip, the group and the accounts it leads or the one account, mode, position,
  today's R, the room of the tightest seat from ChartBridge's own numbers, its own Kill and Open); KILL ALL AGENTS (the existing
  `agentKill` on to every agent, one click); a NO HERO row per group no agent trades with Assign hero: a free slot (an agent id on
  None and Off) gets the existing `agentAccount {group}` (a LIVE member asked once in the page), then the PC helper's existing
  `POST /on` with the group's default hero, in Shadow (no default hero the helper has: he picks one; no free slot: "add an agent id
  to config.txt", which ChartBridge never writes). The Tron kit's look; nothing on the board moves.
- Fix round 1: a slot seated on a group (or an account) but Off in the helper (it refused On, or the 10 s wait ran out) says
  "Off: not started (nothing trades)" on its row, with Start in Shadow (the helper's POST /on with his build, else the group's
  default hero) and the hint to set None on his desk to free the slot; its group shows No hero on duty meanwhile. Assign hero
  takes a slot whose kill switch is off first (a killed one only when no other is free, and the line says his kill switch is on;
  a Kill is never undone) and asks the free slot again at Continue (nothing is sent when it no longer holds). The room's why comes
  from the tightest seat. The new tests and seeds use made-up SIM-A to SIM-D and Group A, Group B (fake bridge `--board-groups`).
- Fix round 2: Start in Shadow really starts in Shadow. ChartBridge keeps an agent's mode across runner stops, so an agent left
  in Auto is first sent the existing `agentMode` shadow; the helper's `POST /on` goes only once his `agent` message shows Shadow
  (the desk's 10 s wait; not confirmed: nothing is started, with why), as the desk's own On (his mode and sim, so the helper's
  heroes-only check runs). On a group, Start uses the group's default hero when the helper offers it, else his last build.
- Tests: the Mono harness's Type and hero cases (round trip, absent keeps, `-` clears, every refused shape, a 0.6.0 line, fields
  after the hero kept, an unreadable type or hero); test/board.test.js (tier fit, the chips, preselect, the board's rows from fake
  agents and helper rows with and without tiers, Kill all, Assign hero with and without a free slot, groupSave's shapes);
  `npm run smoke:agent-board` (in smoke:agent) and the group editor in smoke:settings, with screenshots.

## ChartBridge 0.6.0 and chart 1.27.0 (2026-10-15): one hero trades a whole prop group from the Agent tab

Anthony's decisions of 2026-10-15 (Phase 4 piece 1, Q1 b, Q2 a, Q3 a). **It needs the recompile: the page needs ChartBridge
0.6.0** (`minChartBridge` raised to 0.6.0); a PC on an older ChartBridge keeps the page it has, and the PC updater waits. Separate
from the copier, which stays exactly as it is. The protocol is in PROTOCOL.md, "Group trading (0.6.0)", shared with Bot-Lab's runner.

- **Seats.** An agent trades one account (exactly as before) or a whole prop group: each member is a seat. ChartBridge keeps
  everything it followed for the one account per seat now: the open trade and its ledger, the roots it owns until flat, the
  flatten jobs, the lost-trade errors and their 0.5.7 hold. `agentAccount` may carry `group` (the group id) in place of
  `account`; `agent-<id>-account.txt` saves `group<TAB><id>` (an older ChartBridge stands the agent down on that line: safe).
  Choosing a group is refused while the agent is exposed, while a member or a seat holds anything on its roots, and when a member
  is the bot's, the copier's leader or a follower, another agent's, Backtest or Playback, or not in NinjaTrader. A member that is
  not tradable or connected now is taken: it sits out each trade until it is.
- **One plan, every seat.** `plan` adds `seatsRev` and `sizes` ("5,3,4" in seat order; 0: the runner found no room for 1
  contract). ChartBridge never resizes: each size is checked against the agent's caps and the hard ceiling, `riskDollars` is the
  sum over the sizes, `qty` the first size that is not 0. Every check runs again under the agent's gate at the moment of placing;
  then seat by seat through the page's own order path (`PlaceAgentEntry`, every v2 gate, the owner lock and the one-direction check
  under `PlaceLock` for each), each in its own try, all with the plan's id. A seat that cannot take it (its size 0, not tradable
  or not connected, a position or order that is not the agent's, the one-direction check) sits that trade out; the plan is
  refused only when no seat can take it. A plan sized for another `seatsRev` is refused whole ("the group changed; size again").
  One answer per seat (`answer.account`) and the plan's own; an entry NinjaTrader rejects is refused on that seat only.
- **The rest per seat.** One direction per group and exits never blocked, unchanged. Kill, heartbeat loss, leaving Auto, a
  withdraw and the expiry cancel unfilled entries on every seat; flatAt runs per (seat, root) with each seat's own close cap; the
  agent's `flatten` may name one seat (`account`), else every seat at once. maxTrades and maxLosses count one per plan: a loss when
  the group's net for that plan is below 0, once every seat closed. The 17:00 reset goes to None only when no seat is exposed and
  every member is idle; otherwise the note names the accounts holding something. A seat that leaves the group, or a deleted group
  (the agent goes to None), while it holds the agent's trade stays owned and protected until flat, and takes no new entry.
- **The clash rules count every seat**: the owner lock, the bot's account, the copier's leader and followers (and the copier's
  Eligible), other agents; an account cannot join a group an agent trades if it is the bot's, the copier's or another agent's.
- **Messages.** `welcome` adds `group`, `seats` and `seatsRev` (up on every membership change, with a fresh welcome and
  accountState); `agentState` adds `seats` for a group; one `accountState` per seat; the snapshot covers every seat. Day file:
  `#seat<TAB><tag><TAB><account>` (a comment to an older ChartBridge), so a restart brings back each seat's trade.
- **The page (1.27.0).** The Agent tab's picker is one list: None, then each group ("Group Lucid: SIM-A, SIM-B, SIM-C"), then
  single accounts; a group with a member that cannot be taken is shown with why, not offered. A group with a LIVE member asks once,
  naming them. His account card shows the seats table for a group (account, SIM or LIVE, position, the last plan's size, P&L, R
  from each seat's own risk, daily room, floor room, why it is not in the trade) and the group's total. The Accounts tab marks each
  seat with its hero's name; the copier's leader picker and follower rows show a seat with the reason. Off on a group in a trade
  works as for one account: Shadow first, then the page's Flatten on every seat holding his trade, then Off once every seat is flat.
- Review fixes: a seat that left the group while holding the trade keeps its accountState until flat; once the agent's socket
  drops, a fan-out places no further seat (checked per seat under `PlaceLock`); a join is checked again under the lock that saves
  the membership.
- Tests: the Mono harness's group cases (fan-out to 3 seats with different sizes; each kind of sit-out; a seat rejected by the
  broker; a partial fill; per-seat flatten; flatAt with the per-seat cap; Kill, heartbeat and leaving Auto; a stale seatsRev;
  join and leave while exposed; a group deleted while exposed; the 17:00 reset; the copier and the bot refusing a seat; restart
  recovery of the seat to tag mapping; maxTrades and maxLosses per plan; copilot and withdraw); every 0.5.8 check unchanged.

## ChartBridge 0.5.8 and chart 1.26.0 (2026-10-15): prop groups (one direction per group) and real account state

Anthony's decisions of 2026-10-14 (items 4 and 5, with G1, G2, G3 and F-ALL). **It needs the recompile: the page needs
ChartBridge 0.5.8** (`minChartBridge` raised to 0.5.8: groups and accountState); a PC on an older ChartBridge keeps the page it
has, and the PC updater waits until ChartBridge 0.5.8 is compiled there. New add-on file `nt8/ChartBridgeGroups.cs` (it never
places an order) and page file `live/groups.js`, both in `install-files.json`. After #47.

- **Groups, made on the page and saved by ChartBridge.** Settings has a third column, Account groups (shown once ChartBridge
  sends groups, so Settings still fits 1366x768 whole): each group as one row with its name, the firm's rules in a line, the No
  hedging switch, Edit, Rename and Delete (an in-page confirm), and New group. Edit and New open the rules dialog of Anthony's
  approved mockup, in the workspace's house style: group name, account size (G1), daily loss limit, drawdown size, drawdown
  type (trails end of day, trails intraday, static), floor stops at (G1, the Lucid-style lock), profit target, No hedging. The
  Accounts tab gets a Group dropdown (None and every group) and a Limits column: putting an account in a group asks once for its
  highest close so far, prefilled with the larger of the account size and its balance (G2 b); an account in no group (a
  personal account) has My floor and My daily. New accounts arrive in None. ChartBridge keeps it all in `groups.txt` (two `#`
  lines, then `group`, `member` and `personal` lines; ids `g1`, `g2`, so a rename never touches membership) and each account's
  highs and day start in `account-marks.txt`; nobody edits a file. No `groups.txt` (every PC today): no groups, exactly 0.5.7.
  A `groups.txt` that cannot be read is never rewritten that run and refuses every new entry, with an alarm, as `accounts.txt`.
  Messages: `groupSave`, `groupDelete`, `accountGroup` (with `highClose`), `accountLimits` from the page; `groups` (each with its
  side and holders) and new `accounts` fields (`group`, `myFloor`, `myDailyLoss`, `floor`, `roomFloor`, `roomDaily`,
  `targetLeft`, `src`, `why`) to it; every 0.5.7 field stays, `pnlToday` included, so a 1.25 page works.
- **One direction for the whole group, every market (G3 a).** While any member holds a long (a position by either reading, or
  a working buy entry, ChartBridge's own just sent included), no member may open a short in any market, and the other way round;
  a mixed group refuses new entries on both sides. Checked by ChartBridge under its order lock (`PlaceLock`) for every entry:
  the order ticket and chart clicks, the bot, every agent (and its plan check 10b), Order Strategies, and each copier follower
  (skipped as "group"). The refusal names the group and the holders as NinjaTrader names the accounts ("Group Lucid is long
  (... +2 MNQ; ... buy limit 1 NQ working): a sell on ... would hedge the group; prop firms ban hedged accounts. Exits and flattens
  still work."). Exits, flattens, stops and targets are never blocked: an account's own order on the other side of its position,
  with no stop, target or strategy, for no more than the position with its exits already working, is an exit. Legs, OCO parts,
  merged legs and an agent's flat and protect orders are no entries. Two entries on opposite sides at the same moment: one
  passes. A group made mixed by an order typed into NinjaTrader (which cannot be refused) raises one status error to the pages,
  and one note when it is one direction again. Per group, the No hedging switch (on by default) turns the check off.
- **Real account state (item 5).** With NinjaTrader's balance and P&L and the group's rules, ChartBridge works out each account's
  floor (end of day: the highest end-of-day equity, raised in the 17:00 to 18:00 ET break and by each session's first reading;
  intraday: the highest equity seen, every second; both stop at "floor stops at"; static: size less drawdown), the room to it
  (NinjaTrader's trailing drawdown when it reports one), the daily room (open P&L counted, from the session's day start) and the
  target left; for a personal account, from its own floor and daily limit. A number it cannot give is null with the reason,
  never estimated. The Accounts tab's room shows them first ("$900.00 daily · $1,700.00 to floor · $2,500.00 to target").
- **The agent's accountState** (for Bot-Lab, which builds its view from it and falls back to its model's numbers when anything
  is missing): `account`, `sim`, `kind` (prop, personal, none), `group`, `groupId`, `groupSide`, `noHedge`, `rules` (the group's,
  with `size` and `lockAt`, or the account's own; inside `rules` 0 says none, never null, the coordinator's note from the
  Bot-Lab side), the eight numbers with `src` and `why`, `session`, `at`. Sent right after the snapshot on every `agentHello`,
  then from the 1 s pass when anything but `at` changed, and at once on an account, group or rules change.
- **F-ALL (a)**: the ticket's Flatten all on None does nothing, as built in 0.5.7.
- **Review of #48 (fixed before merge):**
  - A page market exit skipped the group check (the agents' `pageReduces`), so a second Sell Mkt 2 on a long 2 while the first
    still worked could flip the account short beside a member's long. Every order now asks the check; its own exit rule passes
    a true exit and counts the exits already working; one too big is refused, saying to use Flatten or cancel the working exits.
  - An unreadable `groups.txt` refused exits too: the exit rule now comes first, and only entries are refused.
  - A ChartBridge started mid-session took its first reading as the day start, so earlier losses were missed: a day start read
    more than 2 minutes after 18:00 ET takes the smaller of it and NinjaTrader's realized P&L (null, with why, when NinjaTrader
    gives none), which can only understate the daily room. `account-marks.txt` keeps when the day start was read.
  - NinjaTrader's trailing drawdown overrode the computed room: with both, the smaller.
  - Orders on the other side of a position were each taken as an exit when no more than the position: they are summed now, and
    the part past the position counts as an entry.
  - A late first reading raised the end-of-day high to a midday balance: only a reading in the 17:00 to 18:05 ET window does.
  - PROTOCOL says plainly that an OCO pair of entries typed into NinjaTrader is not counted until one fills.
  - Re-review: the exits already working counted protective orders too, so with a lone ChartBridge stop (no target, no OCO id)
    or a stop typed into NinjaTrader on a long 2, Sell Mkt 1 and Sell Mkt 2 were refused. Only plain market or limit exit
    orders with no OCO id count now; stops, targets and ChartBridge's, the agent's and the copier's legs never do.
  - A personal account whose limits Anthony never set sends `accountState.rules` null (the agent keeps its model numbers);
    once My floor or My daily is saved, 0 included, `{floor, dailyLoss}`. The Accounts tab's boxes say "not set" until then.
- **Q-EXIT (b), Anthony 2026-10-15: exits left behind.** Resting exits are still always accepted; when an account in a group with
  No hedging on goes flat on an instrument, ChartBridge cancels the working orders there that were exits of the position just
  closed (the page's and ones typed into NinjaTrader; never its own legs or an ATM's), since they would now open the other side,
  and tells the pages ("SIM-A went flat on MNQ: cancelled the sell limit 2 left from the long, so it cannot open a short"). After a
  start, an order on a flat account against its group's side is cancelled once the same way.
  Re-review: a typed OCO pair left after flat counts (once per OCO id at its largest) and is cancelled; the pass runs at once on
  the position update to flat, not only every second; the after-start look is per account, once it is connected; the note names
  the position just closed and the side the order would open. Re-review 3: a resting reversal whose own fills took the position
  through flat keeps its rest unless the group's other members hold the other side (then it is cancelled with a note). A leftover
  with no fill of its own is cancelled at once; only a reversal's rest and the after-start look wait until flat for 150 ms.
- **CON (a), Anthony 2026-10-15: consistency percent.** Each group's rules get an optional consistency percent (no single day
  over that share of the profit): the rules dialog, `groupSave`, `groups.txt` (an 11th field; older lines read as none), the
  `groups` message and `accountState.rules.consistency` (0 none). Informational only: nothing is blocked or flattened by it.
- **Tests.** `check:orders`: GroupsHarness (the files, the migration, an unreadable file, every refusal, side counting with
  both readings and ChartBridge's just sent, legs and exits, the exit rule, mixed, No hedging off, two opposite entries at once,
  the numbers for end of day, intraday, static and personal, the highs and the day start across a restart), and a group check in
  OrdersHarness's ticket path, AccountsHarness (the new fields, `accountGroup` refused when it would mix), CopierHarness (a
  "group" skip), BotHarness (a bot entry refused), AgentHarness (accountState after the snapshot, on a change, None, plan check
  10b) and IntegrationHarness X14. Node: `groups.test.js`, `accounts-page.test.js`, `nt8-source.test.js` (ChartBridgeGroups.cs
  never places an order; every entry path asks it), `fake-agent` (`accountStateProblem`). `smoke:accounts` section 4 at
  1366x768 (the Group dropdowns, the highest close question, My floor, Settings' groups column, the rules dialog, Delete).
  The review's fixes each have a GroupsHarness check that fails on the code before them.

## ChartBridge 0.5.7 and chart 1.25.0 (2026-10-14): the plan id on agent orders, no TradeLost alarm during a flatten, None in every tab

DECISION 2026-10-14d (phase 2, the plan id) and 2026-10-14e (None in every tab, the daily reset), and the TradeLost hold.
**It needs the recompile: the page needs ChartBridge 0.5.7** (`minChartBridge` raised to 0.5.7: None and planId); a PC on an
older ChartBridge keeps the page it has, and the PC updater waits until ChartBridge 0.5.7 is compiled there. After #46.

- **The plan id on an agent's orders** (DECISION 2026-10-14d: "R per trade: matched from the fill to its plan ... Phase 2:
  ChartBridge sends the plan id with each agent order so R is exact"). ChartBridge notes each entry's plan id for its tag
  before the order exists, and a v3 page's `order` message for the agent's entry, its legs and its flat close carries
  `planId` (`ChartBridgeAccounts.ForPage`, next to `by`); the agent's own `order` is unchanged. The day file keeps it as
  `#tagplan<TAB><tag><TAB><id>` for today's trades, working entries and carried trades: it starts with `#` because a
  ChartBridge before 0.5.7 stands an agent down for any line it does not know and skips comments; a malformed one is skipped.
  The Agent tab takes the plan of that id (placed or proposed only: a refused plan may repeat an id) and falls back to the
  matching by root, side, kind, size, price and ticks; R still from the plan's own `riskDollars`. `smoke:agent-l5` adds a
  trade where a lookalike plan a cent off leaves the matching "not reported" and planId gives +2.00 R.
- **No TradeLost alarm while ChartBridge's own flatten runs on that root.** The lost-trade error ("its legs are gone") is
  held while any flatten job of that agent is on that root (its own cancels take the legs away): logged, not sent, not
  repeated, never dropped. Once no job runs there it is raised (then every 60 s, as before) if the pair is still not flat,
  and forgotten if it is. The bot has no such alarm or flatten job of its own (its flatten is NinjaTrader's, already kept
  apart from the missing-stop alarm).
- **None in every tab** (DECISION 2026-10-14e: every branch offers None, and None means nothing trades). The order ticket's
  picker offers None first and has no Sim101 fallback (`LivePrefs.orderAccount`): on None nothing is sent ("No account
  (None): nothing was sent. Pick an account to trade.") and Armed stays off. The Bot and Agent tabs' pickers offer None and
  show it; `botAccount` and `agentAccount` take `"account": null`, refused only while that branch has a position or a working
  entry. No `bot-account.txt` or `agent-<id>-account.txt` is None (until 0.5.6 Sim101; this PC's bot and agents with no
  account file start on None after the update); None is saved as `account<TAB>-`, which a ChartBridge before 0.5.7 reads as
  an account NinjaTrader does not have, so nothing breaks. On None every new entry is refused with a plain reason; exits,
  flattens and anything open are never blocked; None clashes with nobody. The copier's leader keeps its none; followers have
  none of their own.
- **The daily reset.** Once per day in the 17:00 to 18:00 ET break (New York time, daylight saving included), ChartBridge
  puts the bot, each agent and the copier's leader on None when their account is flat with no working order, the bot and the
  copier whether or not their switch is on (off: in their files), so no branch starts the day on yesterday's account. One
  with a position or a working order is skipped and the pages get a note naming it (also on sign-in in that break). The day
  it ran is kept in `daily-reset.txt`, so a restart in the break does not run it again. `ChartBridgeBranches.KeepThroughReset`
  is the one place an exception would go (a hero on Sim101, still to decide); for now there is none. The ticket's account is
  each page's own, so the workspace applies the same rule to it (`LivePrefs.ticketReset`, each pick stamped in
  `live-account-at-v1`; a page closed through the break does it at its next load).
- **Review of #47 (fixed before merge):**
  - The ticket's daily reset waited 3 s after trading came on, not for ChartBridge's snapshot: on a slow reconnect it could
    put the ticket on None while its account held a position. It now waits for the sign-in snapshot of orders and positions
    (ChartBridge 0.5.7's `orders` list says how many `position` messages follow it: `positions`), never a timer, and never
    resets while that account has a position or a working order. On None the ticket's Flatten all sends nothing and says to
    pick an account, as every ticket action (whether it should cover every trade account then is Anthony's to decide).
  - The bot's None from the page and its daily reset take the bot's PlaceGate (as the agent's do), in Place's lock order.
  - The lost-trade hold is only for a flatten job that owns the pair (one that does not never says NOT FLAT) and lasts 30 s
    at most; then the error is raised and repeats every 60 s as before.
  - An agent's None from the page is refused while its account holds any position or working order (a trade it lost
    included), the daily reset's own rule, so a lost-trade error can never repeat naming no account.
- **Tests.** `check:orders` (AgentHarness: planId on the page's orders and through a restart, the day file with and without
  `#tagplan`, the TradeLost hold ending flat and not flat, None for agents, the reset on and off; BotHarness: None, the file,
  the reset in EDT and EST, once per day, a restart in the break; CopierHarness: the leader's reset). Unit tests for the
  pickers, the ticket and `ticketReset`; the fake bridge follows (`--bot-account`, `--agent-accounts`); the smokes that trade
  from the ticket pick Sim101 first (`smoke-pin.mjs` `ticketOnSim101`), and `smoke:orders`, `smoke:bot`, `smoke:agent` and
  `smoke:agent-parity` check None. `test/agent-parity.json`: two of its test references renamed, its 128 items unchanged.

## ChartBridge 0.5.6 and chart 1.24.0 (2026-10-14): feed delay split, PC clock against real data delay

Build list #77, Anthony's spec: "1) ChartBridge checks this PC's clock against an internet time server every few minutes,
and the header splits the number: 'feed 2435 ms = clock +2310 ms, real 125 ms', plus a 'PC clock off by N s' warning. 2) The
amber or red warning only for a real data delay (for example ship Wi-Fi)." The feed delay is ChartBridge's receipt of a trade
(`rx`, this PC's clock) minus the exchange's time on it (`u`), so a PC clock that runs ahead read as late data (2026-10-12:
the laptop showed "feed 2435 ms", and 122 ms after a Windows time sync). **The split needs ChartBridge 0.5.6 (a recompile,
update-pc stages it); the page works with ChartBridge 0.5.2 to 0.5.5 exactly as before** (`minChartBridge` stays 0.5.2).

- **ChartBridge 0.5.6: the time check** (`ChartBridgeClock`, in `ChartBridge.cs`; no new file, no new dependency). Every 5
  minutes (the first 3 s after a start) one SNTP question (UDP port 123) to `config.txt`'s `timeServer`, default
  `time.windows.com` (the server Windows time sync uses; `timeServer = off` turns it off), on a background thread of its own,
  never NinjaTrader's or the thread pool's (the name lookup is synchronous on it); the answer gets 2 s, and a fault in a
  check is said in the Output window and never ends the thread. Offset = ((t1 - t0) + (t2 - t3)) / 2,
  the server's time minus this PC's, timed on the clock `rx` is stamped with; an answer that is not a server's, turns the
  question down, comes from a server whose own clock is not set, does not echo the question, or does not add up, is no answer.
  **It only measures: it never sets the clock and never changes a setting** (a test checks no add-on file can). No answer
  (offline, a firewall): the last answer is kept for 30 minutes, then the state is "not checked" with why; nothing else changes.
  When ChartBridge follows a step of the PC clock (a Windows time sync), the offset held moves with it at once and a step over
  250 ms is checked again at once, so the split never shows the old clock for 5 minutes.
- **What it tells:** `pcClock` in `hello` and the new `pcClock` message to every page (in the order lane; a page may get one before its hello, which then carries the state as it is):
  `{checked: true, offsetMs, rttMs, atUtcMs, server}` or `{checked: false, why, server}`; `/diag` `pcClock` adds the counters
  (`clockOffsetMs` stays what it was: ChartBridge's own clock against the PC's). The Output window says when the first check
  answers or not, when that changes, and when the clock goes 0.5 s off or back; never one line per check.
- **The workspace's top bar** (chart 1.24.0): with an answer, "feed 2435 ms = clock +2310 ms, real 125 ms" (the parts rounded
  first, so they add up; the PC ahead is +), and "PC clock off by 2.3 s" in amber, right after it, from 0.5 s off either way.
  The feed is **amber from 1 s and red from 3 s of real delay, never for the clock's part**, and only once the clock is checked
  (unchecked, a late number may be the clock's). Where the top bar has no room for the split beside everything else (1366 x
  768), the line says "125 ms real" and the tooltip has the split; while the warning shows and the line is still cut, the
  frame rate, then the local delay's p95, then the local delay give way, never the warning. Every control of the top bar
  (KEYS, Flatten all, Colors, Layout, + Add panel, the gear) now keeps its full size; only a note, the update notice and the
  status line give way, the line last, cut rather than push Flatten all out of the window (`smoke:workspace` checks the bar
  never overflows at 1366 x 768, 1600 x 900 and 1920 x 1080, with and without the warning and with a long note). The tooltip says what was checked, by which server,
  when, and the round trip, each instrument's split, and with the warning how Windows fixes it (Settings, Time and language,
  Date and time, Sync now). No answer: the feed as before ("(PC clock behind)" below 0 included) and the tooltip says "PC clock
  not checked: why". No `pcClock` (ChartBridge before 0.5.6): exactly as before. A mounted chart's own status line (not shown in the
  workspace) splits the feed and colours it the same way, with the clock in its tooltip; the warning is the top bar's
  (`LivePrefs.feedText`, `feedShort`, `feedLevel`, `clockWarn`, `clockNote`, new in `live/live.js`).
- Tests: `npm run check:orders` (ClockHarness, new: the NTP time stamps and the 2036 era, the formula and its sign, every
  answer that is none, a time server of its own on 127.0.0.1 that answers and one that never does, what the pages and the
  Output window are told, the answer held through failed checks, a PC clock step, `timeServer = off`; 45 checks),
  `test/nt8-source.test.js` (measures only, its own thread, the hooks), `test/feed-clock.test.js` (new: the split, the sign,
  the thresholds, no clock), `npm run smoke:workspace` (a fake ChartBridge 0.5.6 with its PC clock 2.31 s ahead: the split at
  1920 x 1080, "real" at 1366 x 768 with Flatten all in the window, amber and red by the real delay, no answer; the fake with
  no `pcClock` as before) and `npm run smoke:live` (the chart's own line). The fake bridge's `--pc-clock` and
  `/test/pc-clock`.

## 1.23.1 (2026-10-14): Layout 5 polish

Page only, no recompile (ChartBridge 0.5.2 as for 1.23.0). After 1.23.0 (#43).

- **Change the rules in the Rules card's header** (the review of #43, LOW): at 1366 x 768 the card's lines have about 69 px and
  "more below" covered the button, so it was reached only by scrolling inside the card. It now sits at the right of the card's
  header (the header stays 18 px, so the lines lose no room), in sight at every size. Its `data-parity` hook (LR02), its words
  ("Change the window" when only the window can change), its tooltip, its closed state and its focus rule are unchanged, and it
  still gives way to the form's own Set and Cancel. `smoke:agent-l5` now asks, at 1366 x 768, 1600 x 900 and 1920 x 1080, for
  a floor under the card's lines (66, 116 and 280 px; they are 69, 123 and 303) and for Change the rules in sight without
  scrolling, nothing over it. `smoke:agent-parity`: 128 of 128, `test/agent-parity.json` unchanged.
- **`smoke:workspace`, "no status line under the charts"** failed every day from about 10:40 to 11:30 ET, on every main since
  1.12.0 (6b47065, E2a: a compact chart's status line shows while it carries a note). The fake bridge's sample history is shifted
  to end at the current minute, so its hour of no trading (17:00 to 18:00) lands over the 18:00 session start in that window,
  and the default Range 40 chart rightly notes "Range bars start at 18:53 ET: NinjaTrader sent less tick history than asked".
  The page is right; the check now asks for what E2a meant: no feed, local or fps readout under any chart, and a line only with
  a note.

## 1.23.0 (2026-10-14): the Agent tab's Layout 5 (Tron)

Anthony's decision 2026-10-14a: the Agent tab takes "Layout 5 Tron" as in the approved preview, keeping every piece of
information and every control board F has. Page only, no recompile (ChartBridge 0.5.2 as for 1.21.0). After 1.22.0 (#41).

- **Before it (#42, merged): board F kept as a kit and the parity test.** `live/kits/agent-board-f/` saves board F (chart
  1.21.0, main a90c3c4) so it opens on its own against the fake bridge and can be put back (its README); never installed,
  never loaded by the page. `test/agent-parity.json` lists board F's 128 items (55 in the base state, 73 under a condition)
  and `npm run smoke:agent-parity` asserts each through a `data-parity` hook `live/agent.js` puts on its element (no style
  reads them), plus the rules across the tab (R3, motion, keys, focus, fixed heights, Accept and Reject never covered or
  moved, the messages, the stored choices). It is Layout 5's gate: **128 of 128 hold**, the list unchanged.
- **The look:** panels framed by a thin glowing line with cut corners (drawn behind each panel, so the light and the glow are
  never clipped), a solid near-black ground (the preview's glow and horizon grid behind the panels cost frames under the moving
  light in `perf:agent`, so the grid's canvas draws the horizon floor instead), cyan and white-hot, orange only for his action (his proposal
  waiting, the decision, the beam when a plan arrives). Headers in **Orbitron** (new: 500 and 700, the Latin subset of npm
  `@fontsource/orbitron` 5.2.8, SIL Open Font License in `live/fonts/OFL-orbitron.txt`, in `live/fonts/agent-fonts.css` and
  `nt8/install-files.json`; nothing from the internet), Chakra Petch for buttons, chips, tabs and small labels, IBM Plex Sans
  for body text, JetBrains Mono for numbers. Nothing rezzes in or flickers.
- **The layout** at 1366 x 768, 1600 x 900 and 1920 x 1080, one screen with no page scroll: the strip (his disc and name only,
  connected, mode, account, position, today, Session R, Motion, Pop out), a still line of each step's newest word, the controls
  as four cards on the left, the grid over his chart (about 40 % and 60 %) in the centre, the proposal's slot (its height
  unchanged) and his stream on the right, and the footer's cards (today, trades and losses, his session, his R curve, his
  heat). Narrower than 1100 px and on a phone, board F's stacking rules, kept.
- **The grid** (`live/agent-grid.js`, new, installed): his five steps with today's tracker words and how long ago
  (`AgentCore.stepLines`, `ageText`; a step with nothing yet says nothing; no scores), the decision (his newest plan), and one
  canvas behind them: the steps feed a point-cloud sphere inside identity-disc rings and its lines funnel into the decision;
  an orange beam only for 6 s after an `agentPlan` arrives. At most 30 frames a second and 1.5 device pixels; paused with
  Motion Off, reduced motion, a hidden window or the tab closed. The tab's one frame loop (the lead's ruling):
  `test/agent.test.js` allows `requestAnimationFrame` in that file alone, with the reason.
- **Maximize:** the chart takes the whole centre column by its button, a double click on its head bar (inside the chart a
  double click stays the chart's own) or restores with Escape from inside its panel (no page-wide key handler); a strip of
  Position, Entry, Stop, Target, Open R, Session, Heat and Room from real data, never animated. The controls and the proposal
  keep their places: the kill switch, the mode, Accept and Reject never move and are never covered.
- **His figures from real data only:** Session R, the R curve and open R from his own fills and each plan's own
  `riskDollars` (`AgentCore.entryRisk` finds the plan an entry came from by root, side, kind, size, price and stop and target
  ticks; `tradesR`); heat at his own working stop (`heatNow`); "if accepted" his open proposal's risk. Not known: "not
  reported". The entries' risks are kept for the day (`live-agent-risk-v1`) and each kept fill now carries its order id.
- **Review of 84893d0 (fixed):** ChartBridge's words above Accept and Reject wrapping to a second line ("Under 5 s left: too
  late to accept. Reject still goes.") moved them 8 to 12 px: the card now fills its slot with its foot at the bottom, so the
  words grow upward and Accept and Reject move 0 px (`smoke:agent-l5` checks the last 5 s, "Accept sent." and a long refusal at
  1366 x 768, 1600 x 900, 1920 x 1080 and in the pop-out). R never linked on a real ChartBridge: a fill's `order` is
  NinjaTrader's OrderId, so fills are now linked to his entry through the ledger (`BotCore.botFillLedger` `orderOf`, new) and
  the risks are kept under account, page id and first-seen time (never handed to a new order after NinjaTrader restarts); the
  fakes send a NinjaTrader-style `order` on every `exec` (`ntOrderId`), as ChartBridge does. `entryRisk` needs the entry's
  planned stop ticks (no lookalike). Step ages show nothing while he is not connected; the grid measures only when its canvas
  changes size. The controls column fits at 1366 x 768, 1600 x 900 and 1920 x 1080: the Rules card scrolls inside itself with
  "more below", status and last plan one line each, "Room left" in the account card's head, the now line not shown at 820 px
  high or less.
- **Fixed: on a phone the mode's words collapsed while hidden** (workspace.css's `[hidden] { display: none !important }` won
  over agent.css): they keep their two lines like the account's and the rules' (the parity test now asserts it).
- **Order path unchanged:** no message the page sends changed; Accept, Reject, the kill switch, the mode, the account, the
  rules, On/Off and Flatten-and-off behave and refuse as before, with the same focus and key rules. `live/agent.js` changed
  in its markup and drawing only; `live/agent-core.js` gained pure functions (and `lightState`'s events moved into
  `lightEvents`, unchanged).
- Tests: `npm run smoke:agent-l5` (new, run by `smoke:agent`) and its screenshots `test/out/agent-l5-*.png`; unit tests for the
  new functions, the grid canvas's pace and pauses (a fake clock), the fonts and the wiring; `test/kit.test.js` lists the
  Orbitron faces in `agent-fonts.css`. `docs/AGENT_TAB.md` and `docs/MOTION.md` describe the grid canvas as allowed motion.
## 1.22.0 (2026-10-10): the single chart page removed

Anthony's cut (2026-10-10): the workspace is ChartBridge's only page. **The workspace, and the workspace open in several
windows, work exactly as in 1.21.0**; its smokes run unchanged where they did not drive the single chart page. Page only,
no recompile; no change to ChartBridge or the engine's drawing. The page is kept on the branch
`archive/chart-single-page-2026-10-10` (main at 235a02b).

- **The single chart page is gone**, and with it everything only it used in `live/live.js`: the page boot
  (`data-mount="page"`), its order bar and order connection, its Settings and small menu, its legend and **Aa** toggle,
  the PIN boot, the tab's own account (`live-account-tab-v1`), the settlement readout, `window.liveChart` and
  `window.liveData`. Every chart is a mounted one (`ChartLive.mount`).
- **`live/single.html` is now a stub** that opens the workspace (`./`, a meta refresh and a link; no script). It stays in
  `nt8/install-files.json`, so `nt8/update-pc.ps1` and `nt8/install.ps1` write it over the old page: an old copy on a PC
  (install.ps1 never deletes a file) or a bookmark to `/single.html` opens the workspace instead of a blank page or a 404.
- **`ChartLive.mount`:** `wsUrl` is a string only (a function or a promise of one served The Desk's relay and its
  single-use tickets; the relay is being removed); anything else throws at mount, saying so. `legendToggle`, `legendShown()` and `setLegendShown()`, empty since
  1.16.0, are gone; `data()` gives the chart's data for tests and the console (the page's `window.liveData`).
  `LivePrefs` no longer has the legend key (`live-legend-v1`) or its methods. Markup Studio (`live/markup.js`), the one
  caller that passed a function, passes the same address as a string.
- **The update notice** (`live/update-notice.js`) has only the workspace's place for it (the page's footer spot is gone).
- **The workspace** no longer writes `live-desk-sync-v1` (it told the single chart page the hotkeys were shared); its
  Settings say the hotkeys are "kept in this browser" and no longer mention the page.
- **The workspace draws a moved order where it was dropped until ChartBridge answers** (order path, the F2 check again):
  its ticket redraws the charts after every action, which put a waiting move back at the old price, so a planned stop
  dragged then was measured from there. TradeCore keeps each sent move (until an order message at that price, the order
  finished, a reject with that change's `cid` (a `change` now carries one), or 5 s) and the charts draw it there
  (`movePending`, `setOrders` in the engine). A second workspace window that forwarded the drag keeps the same wait (its
  own order messages or the 5 s end it; a refusal comes back as the note the ticket's window sends). A move refused after
  a planned line was dragged during the wait adds one line saying where that line really is ("Order 123 stays at
  21000.00: its planned stop is 20 ticks from it, at 20995.00 (dropped at 20994.00).").
- **The Agent tab:** "No agents on this ChartBridge (0.5.2 or later)." for any ChartBridge before 0.5.2 (it said 0.5.0;
  0.5.0 and 0.5.1 refuse every account change, which carries `keepMode`), and again for a v3 ChartBridge 0.4.x (1.21.0 told
  it that none is named in config.txt). The tab reads the version for this text only.
- **Tests:** `test/chart-host.html` (one mounted chart with its own toolbar) takes the chart checks the page carried;
  `smoke:orders` drives the workspace's order ticket (the same TradeCore and controls); `smoke:live` runs on the current
  protocol (it ran on ChartBridge 0.2). The fake bridge's `--tickets` (the relay) is gone. Checks of the page's own parts
  went with it: its legend, footer, title wording, the tab's own account, its order bar on one line, its layout at 400 px
  and its Settings; a mounted chart's toolbar is checked at 1920x1080 and up (it wraps at 1366, as before).

## 1.21.0 (2026-10-10): the page needs ChartBridge 0.5.2; the fallbacks for older ones go

Anthony's approved cut C7 (2026-10-10), in one change with `live/COMPAT.json`'s `minChartBridge` raised from 0.3.2 to
**0.5.2**: the PC updater installs this page only on a PC whose compiled ChartBridge is 0.5.2 or newer, so a PC on an older
ChartBridge keeps the page it has instead of getting one it cannot talk to (every PC was sent 0.5.2 on 2026-10-09). Page
only, no recompile.

- **Orders (order path, independent review): no 200-tick bracket cap for a ChartBridge before 0.3.7.** The bracket boxes take
  what ChartBridge takes: no limit unless `config.txt` sets `maxBracketTicks` (as with 0.3.7 and newer since 1.13.0).
  `OrderTicket.bracketCap(maxBracketTicks)` no longer reads the version, and its version helpers (`versionOf`,
  `versionAtLeast`) are gone with it; TradeCore keeps no version.
- **The Agent tab:** `agentAccount` always carries `keepMode` and the LIVE question always names the mode the agent keeps
  (until 1.21.0 an older ChartBridge got no `keepMode` and the question said Shadow). The tab no longer reads ChartBridge's
  version: a v3 ChartBridge with no `agents` line says none is named there. `keepsMode` is gone from
  `live/agent-core.js` (its `parseVersion` and `atLeast` stay for checks above 0.5.2).
- **The delta pane:** every trade carries its side (ChartBridge 0.3.4 and newer), so the page no longer waits to learn whether
  sides come, and the "Delta needs ChartBridge 0.3.4 on this PC" note, its legend line and the Data Box's "This ChartBridge
  sends no trade sides" are gone. The engine's note stays (a host may still set one).
- **Protocol v1 (ChartBridge 0.2):** no read-only page for it any more; comments say so.
- **The fake bridge:** `--v1` (ChartBridge 0.2), `--no-sides` (0.3.3) and `--no-q` (0.3.7) are gone, with their tests and
  smoke sections (the 0.3.3 delta note, the 0.3.6 bracket cap, orders-smoke's v1 page). `npm run smoke:live` is rewritten on
  the current protocol (v2, trade sides, the PIN, trading off), not dropped: the order bar shows with trading off and its
  account picker switches the fills, and the delta pane counts. embed-smoke's string `wsUrl` check runs on the current
  protocol too.
- Still in the page, to go with a later change that moves the fake bridge's defaults to 0.5.2 (most smokes run the fake as
  0.3.4 today): the load without the served window (before 0.3.5), the "needs ChartBridge 0.3.7" notes for 4h, 1D and 1W, the
  0.3.4.1 quote window in the delta count, and the fake's `--pin-off` and `--quote-hours`.

## ChartBridge 0.5.5 (2026-10-10): the retired accounts line goes; one line for any unknown config.txt key

Anthony's approved cuts (2026-10-10, items C1 to C4 of the cut list). ChartBridge only: recompile once (update-pc stages
it); no page change, and every page keeps working with it.

- **The one-time conversion of the `accounts` line is gone** (0.5.1 read the line once, on each PC's first 0.5.1 start, to
  hide the connected accounts it did not name). All three PCs were sent 0.5.2 on 2026-10-09, and any 0.5.1 or later run writes
  `accounts-detail.txt`, after which the conversion never runs again. Accounts follow NinjaTrader as since 0.5.1: an account seen Connected is listed,
  unchecked when new. Nothing can trade that could not before: this code only ever hid accounts, never checked one.
  `accounts-detail.txt` now holds the connected times only (its old `converted` line is skipped and dropped at the next
  save; going back to 0.5.2 finds the file there and converts nothing either).
- **Any config.txt key ChartBridge does not read is said once per load** in the Output window: "config.txt: `<key>` is not
  a ChartBridge setting; the line does nothing". The retired `accounts` and `quoteHours` lines get this line instead of
  their own special notes, and a mistyped key (`tradeAcounts`) is no longer silently ignored. A `maxQty.<ROOT>` value that is
  not a whole number says so (the cap stays the default 1, as before). Every key ChartBridge reads, the v3 off-lines
  included, is still read exactly as before, and `port`, `days`, `tickHours` and `rangeHours` with a value that is not a
  number are still ignored without that line.
- **`notConnectedYet` is gone from each account** in the `accounts` message (always false since 0.5.1; no page ever read it).
- **Stale text fixed:** ChartBridge.cs's header names no version (the version is `ChartBridgeServer.Version`), the install
  notes point at `nt8/install-files.json` instead of naming 4 of the 12 files, and gate 2 is described as the Account page's
  checkmark (with `tradeAccounts` only for `accountChecks = off` and the first start's pre-check), in README and the headers.
- Tests: `npm run check:orders` (the accounts section: the generic line for accounts, quoteHours, a mistyped key and a bad
  maxQty value; no line for any key ChartBridge reads; no conversion on a run without `accounts-detail.txt`), and
  `test/nt8-source.test.js`.

## ChartBridge 0.5.4 and chart 1.20.1 (2026-10-10): the agent's window can change at any time

Anthony (2026-10-10, DECISION ag): "I don't want any restrictions. I will set the time and that's what the rule is ... I do
not want to be locked out of changing the time if I want to during live trading." The window stays inside ChartBridge's
full-session limit (in session order from 18:00, flat at 15:59 at the latest); nothing else narrows it.

- **ChartBridge 0.5.4:** while the agent has a position, a working entry or an open proposal, `agentRules` may change its
  window (`entryFrom`, `entryUntil`, `flatAt`); every other rule (roots, sizes, entry life, trades, losses) still waits until
  it is flat, and is refused with "only its window (entries from, until, flat at) can change now". The new window rules at
  once, as any window does: a flat time already passed, or a start after now, puts him in his flat hours and ChartBridge
  flattens his position by his rules. While his `agent-<id>-rules.txt` cannot be read (the rules in force are then
  placeholder defaults), nothing changes while he is exposed, not even the window; and then a pair he owns on any root
  an agent may trade (NQ, MNQ, ES, MES) counts as exposed, not only the placeholder roots. **Order path: F5 needed** (a
  ChartBridge recompile).
- **The Agent tab (chart 1.20.1, page only):** with ChartBridge 0.5.4 or later the rules button reads "Change the window"
  while he is in a trade or has an entry or a proposal open, and only the three times are open in the form. A window that
  would flatten him now asks first, in the page ("This window puts Demo in his flat hours now ...: ChartBridge flattens his
  position at once, by his rules. Set it?"); Cancel sends nothing. With an older ChartBridge the tab works as before.
- **Already so, unchanged:** a new agent starts on 09:45 to 15:00, flat 15:55 (no rules file), and ChartBridge keeps his
  last window in `agent-<id>-rules.txt`, so it never resets (over restarts and F5 too).
- Tests: the harness (`check:orders`, AgentHarness `WindowAnytime`), the fake (`test/fake-v3.mjs` follows, its hello says
  fake-0.5.4), `test/agent.test.js` and `npm run smoke:agent` (in a trade: Change the window, the question, Cancel, Set).
## 1.20.0 (2026-10-10): On/Off, the spend readout and the hero picker on the Agent tab

Anthony's request (NOTE_HOME_2026-10-08; DECISION 2026-10-09 v and w): an On/Off switch that ends the agent's program so
API spend is $0, the agent of his choice started from the app, the live agent's spend next to it, and heroes by name.
Page only, no recompile. Needs Bot-Lab's PC helper (`manrae/helper.py`, registered at sign-in by
`tools/manrae_helper.ps1`); without it the tab says so and offers no On, and everything else works as 1.19.0.

- **On/Off** (a new Agent section at the top of the left column): On asks the PC helper on `http://localhost:8767` to start
  the agent's runner with the build picked (no window, no agent session); Off asks it to end the runner. Kill and Shadow
  are unchanged: neither stops model calls, Off does.
- **Off in a trade** asks, in the page, for that agent only (showing another agent closes the question): "Flatten and turn
  him off?". Flatten and turn off first puts him in Shadow (ChartBridge then places nothing more for him and cancels his
  unfilled entries; 10 s at most), then sends the page's own Flatten for his account and root (`trade.js` `flattenAgent`,
  the chart's Flatten message; his position and account read again right before it goes; never a default account), then
  Off once ChartBridge says he is flat. Not in Shadow in 10 s, or not flat in 30 s: he stays on (in Shadow) and the line
  says so until the next On or Off. Keep him on sends nothing. The pop-out has no order connection: it says to flatten on
  the main page or in NinjaTrader first.
- **Spend:** this session's and the overall dollars of the live agent only (the runner's own journal of its calls; never
  training or exams), beside On/Off.
- **The picker** (DECISION w): in Copilot, in Auto and on a LIVE account, heroes only; in Shadow on a Sim account, heroes
  and the builds over the Shadow bar (until Anthony sets the bar, every build). While a build that is not a hero runs,
  Copilot, Auto and a LIVE account are closed and say why (the runner and the helper refuse them too). This fails closed:
  without the helper's word the page reads it from his hello (a build that is not a hero says its build id as its name).
  The picker is closed while he runs: Off first.
- **Names** (DECISION v): the header shows the agent's name as his hello says it (a hero's name, "Demo 2"; a build that is
  not a hero shows its build id); the build id and stamp moved from the header to a Build row under Status.
- **Auto-On and the daily cap** (folded under the section): an auto-On time (New York) and a dollar cap a session, kept by
  the helper; a new cap takes effect at his next start.
- Every call to the helper carries this page's PIN unlock; the helper checks it with ChartBridge's `GET /session`. A
  helper that refuses the page (403) says so, with its reason.
- Tests: `test/agent-helper.test.js` (in `npm test`) and `npm run smoke:onoff` against the fake bridge and a fake helper
  (`test/fake-helper.mjs`); `npm run smoke:agent` checks the build in the Build row.
## ChartBridge 0.5.3 (2026-10-10): the agents' MNQ cap of 20 ships with ChartBridge

Anthony's decision (2026-10-10): the agent's MNQ cap of 20 ships, so any PC can run the live agent at the full $270 and nothing is set by
hand. Nothing else in NinjaTrader changes. `nt8/PROTOCOL.md`, "Agent channel", has the rule. ChartBridge only: no page
change, no `config.txt` change; install it with `update-pc.ps1 -InstallChartBridge` and F5 while flat.

| MNQ cap | with no `maxQty.MNQ` line | with a `maxQty.MNQ = N` line |
|---|---|---|
| an agent's entry | **20** (was 1) | **20** (was N) |
| the page, the bot, the copier | 1, as before | N, as before |

An agent's MNQ entry is the smallest of its own rule (Agent tab, default 20), the hard ceiling (20) and this 20.

- **Agents never read `maxQty.MNQ`** (Anthony, 2026-10-10). The line caps the page, the bot and the copier only.
  `ChartBridgeAgents.ShippedConfigCap` (MNQ 20) is used through `ChartBridgeOrders.AgentCap` for agent entries only: gate
  3, plan check 4 and `welcome.rules`. Every other root for agents is as before (`config.txt`'s cap, 1 with no line).
- **Nothing writes `config.txt`.** ChartBridge, the installer and the updater leave it alone. With agents on and a
  `maxQty.MNQ` line, ChartBridge says once at start in the Output window: "config.txt: maxQty.MNQ = 2 caps the page's, the
  bot's and the copier's MNQ orders only; agents use their own MNQ cap of 20 (with the agent's rule and the hard ceiling)".
- **A page exit from an agent's position** (review). Anthony can cut an agent's MNQ from the page with no `maxQty.MNQ`
  line: a market order that only reduces it (no bracket, at most the position) skips gate 3's per-order qty check, and
  gate 3's position count (position plus working orders on that side plus this order) is held to the agent's cap (20),
  not the page's 1. Every other gate stays. Re-review: the exit plus the page's exits still working on that side (orders
  that are no stop or target) may close at most the position, read again at gate 3, so two quick exits never flip it.

  | agent long 20 MNQ, page cap 1 | result | why |
  |---|---|---|
  | page market sell 5 | placed | an exit: no per-order qty check; count 5 of 20 |
  | a second sell of 16 while the 5 still works | refused | 5 working plus 16 would close 21 of 20 |
  | agent long 5: sell 5, then 5 again before the first fills | second refused | 10 of 5 would flip it |
  | agent long 5: sell 3, then 2 | both placed | 5 of 5 |
  | agent long 5: sell 3, then 3 | second refused | 6 of 5 |
  | page market sell 25 | refused, never trimmed | more than the position is no exit: the owner lock ("use Flatten, or move its stop or target") |
  | page buy 1 | refused | an add is never an exit: the owner lock, before gate 3 |

- **Refusals name the cap that applied** (review). Gate 3 and plan check 4 never say `maxQty.MNQ in config.txt` for an
  agent: they say "agent manrae's maxQty for MNQ" when its Agent tab rule is below the hard ceiling, else "the hard ceiling
  of 20 for MNQ" (`ChartBridgeAgents.CapWords`). `maxQty.<ROOT> in config.txt` stays for a root with no shipped cap whose
  line is lower, and for the page.
- Tests: `nt8/check/AgentHarness.cs` (a 20 MNQ agent entry with no line; the page sells 5 of it, a second exit past the
  position, 25 and a buy refused; on a long 5: 5 and 5, 3 and 2, 3 and 3; gate 3's and check 4's words; with a line of 5 the agent placed at 6 and refused
  only above 20 or its own rule, the page refused above 5; the note), `test/nt8-agents.test.js` (the source guards), and
  the fake follows (`test/fake-v3.mjs`, `test/fake-v3.test.js`).

## 1.19.1 (2026-10-10): quality round 1

A small fix found by clicking every control of the workspace against the fake bridge (Anthony 2026-10-09: "Make sure every
button works"). Page only, no recompile. Nothing that decides, sizes, sends, changes or cancels an order changes: the fix is
in how Settings saves The Desk's hotkeys document.

- **Two changes to The Desk's hotkeys in a row are both saved.** The hotkeys document is saved whole with the rev last
  read, so a second change made before the first was saved (Limit then Stop in Entry types, or two keys set quickly) went
  with the old rev; The Desk refused it as if another PC had saved first ("Not saved: another PC saved the hotkeys first"),
  and that change was lost. The saves now go one at a time, each built from the document the save before it left, and each
  is checked again then.
- Tests: `npm run smoke:quality` (`test/quality-smoke.mjs`: Limit then Stop, and Buy MKT's key then Sell MKT's key, each
  twice, with The Desk's saves slowed to 400 ms as from another PC; it fails on 1.19.0 and passes here).

## 1.19.0 (2026-10-08): Kit version 1

A shared look for Anthony's trading apps, as Anthony approved it on 2026-10-08 (`docs/KIT.md`). It is added alongside the
pages: **no existing page uses it yet, so no page changes behaviour.** Each screen moves onto the kit in its own release.
Page only, no recompile; no change to the engine's drawing or to ChartBridge.

- **The look and the tokens** (`live/kit.css`, `live/kit.js`, which sets `window.ChartKit`): every colour as a CSS custom
  property and in `ChartKit.TOKENS`, the chart's locked money, candle and purple colours included; three surfaces
  (`.kit-trading`, dim grey-blue so the candles stay brightest; `.kit-desk`, cyan; `.kit-agent`, the fuller glow); panels,
  cards, buttons, chips, tags, pills, tabs, the segmented switch, the side rail, meters, fields, the step tracker, stream
  rows and the decision drawer; the soft, faded purple armed outline. Every text colour is 4.5:1 or better on every
  surface. Nothing that shows a number, a price, P&L or a button moves, and nor does anything holding one (R3): the
  decision drawer appears at once. No explanatory labelling on a product screen.
- **The fonts** (Anthony's hybrid): Chakra Petch for titles, labels, chips, tags, tabs and buttons; IBM Plex Sans for body
  text, text fields and selects; JetBrains Mono for every number and numeric field. All from `live/fonts`, the same files
  as the Agent tab (`agent-fonts.css` and `plex.css`); nothing from the internet. Only the header comment of
  `agent-fonts.css` changes, to name the pages that load it; the font files are unchanged.
- **The light rules** (`ChartKit.light`): a slow comet around a panel's border with a soft glow, pure CSS. Outside the
  Agent tab it runs only while in a trade (the page says so) and only around the panel showing that trade: lighting one
  trade panel turns off any other. Never on the order ticket, order lines, Flatten, the copier, or anything marked
  `data-no-light` or `data-no-motion`. Only the light's colour and glow fade. `ChartKit.setMotion` follows Settings' Less
  motion (it sets `ChartMotion.setReducedMotion` when the motion kit is loaded) and the system's reduced motion.
- **The gallery** (`live/kit.html`): every token with its contrast, the fonts, every component in every state, the three
  surfaces side by side, the armed outline, the light in each colour (one trade panel lit at a time) and its refusal on a
  mock ticket. Sample data only: Sim101 and made-up names.
- The kit files and fonts are in `nt8/install-files.json`, so the PC updater ships them. Tests: `test/kit.test.js` (in
  `npm test`) and `npm run smoke:kit`.

## ChartBridge 0.5.2 and chart 1.18.1 (2026-10-08): a full-session agent window; an account change keeps the mode

Anthony's rulings (2026-10-08): Manrae may trade any time after the 18:00 New York reopen, until his last entry at 15:25, and
ChartBridge flattens him at 15:55. No locks by account, account type or account name: the window and the mode are Anthony's
settings, on the Agent tab. `nt8/PROTOCOL.md`, "Agent channel", has the rules.

- **The window in session time.** The agent's `entryFrom`, `entryUntil` and `flatAt` are read in session order, minutes since
  the 18:00 open (18:00 is 0, midnight 360, 17:00 1380). 18:00 to 15:25, flat 15:55 is allowed, and so is the old 09:45 to
  15:00, flat 15:55 (still the default with no rules file). A window the wrong way round (15:30 to 09:00) is refused, saying
  so; `flatAt` stays at 15:59 at the latest. The 09:30 floor is gone.
- **Across midnight.** Entries, the proposals' lives, the timers that cancel unfilled entries at `entryUntil`, the flat hours
  and the flatten's words all use session time: a position held from 22:00 past midnight stays, and is flattened at 15:55.
  The day's counters, stand-down and plan ids still start over at 18:00.
- **Never into a closed market.** No agent entry while the market is closed: the 17:00 to 18:00 break, Friday 17:00 to Sunday
  18:00, a CME holiday, and after the 13:00 halt on an NYSE holiday or the 13:15 halt on an early close (ChartBridge's own
  CME calendar). A position still held then is flattened at the next open: the flatten sends nothing at all while the
  market is closed, the calendar's holidays and halts included (no cancel, no market close into a halted market, even with
  trades still printing; its stop and target stay), and goes on at the open.
- **A position from an earlier session.** After a restart past 18:00, an agent position whose trade began in the session
  before (its 15:55 flatten did not finish) is flattened at once by its rules, even inside an 18:00 window; never into a
  closed market. The day file keeps such a trade as a `carried` line until the agent is flat, so a roll at 18:00 while
  ChartBridge runs, then a restart, still flattens it. Only that trade's position is flattened: a fresh trade of the new
  session never is, even before the line is cleared (it clears when a plan finds the agent flat, or on the next pass). Going back to 0.5.1 with that line in the file: 0.5.1 cannot read
  the file and never rewrites it, so it takes no entries for that agent on every run until the file is deleted or 0.5.2 is
  back.
- **An account change keeps the mode** (until 0.5.1 the agent went to Shadow). The page asks once before a LIVE account,
  naming the mode: "Agent manrae will trade LIVE account EVAL-A in Auto. Continue?"; the Bot tab's question names the bot's
  mode the same way. Not confirmed, nothing changes. ChartBridge keeps the mode only when `agentAccount` carries `keepMode`,
  the mode the page's question named, and the agent is still in it; a page without `keepMode` (1.18.0 and older, whose
  question says Shadow) or a mode changed meanwhile by another page puts the agent in Shadow, as before. The rest is as it was: never the bot's, the copier's or another agent's
  account, the owner lock, and no change while the agent has a position, a working entry or a proposal.
- **The page (chart 1.18.1).** The Agent tab checks the rules the same way before sending, its session trail runs across
  midnight (an hour mark every 3 hours on a long session), and it sends `keepMode` only to ChartBridge 0.5.2 or later (0.5.1
  refuses a key it does not know); to an older ChartBridge its LIVE question says the agent goes to Shadow, and after
  sending it says which. The LIVE question keeps the mode it named when it opened; if another page changes the agent's
  mode while it is open, it closes with a note, nothing is sent, and Set asks again. A rules file
  with an 18:00 window is refused by ChartBridge 0.5.1 and older (no entries for that agent until its rules are set again):
  update ChartBridge before setting one.

## 1.18.0 (2026-10-08): the Account tab's Hide and Show; the ticket and ChartBridge 0.5.1's re-sent orders

The page side of ChartBridge 0.5.1 (below). Page only, no recompile; with an older ChartBridge everything works as 1.17.0.

- **Hide and Show on the Account tab.** Each account ChartBridge says may be hidden (flat, no working orders, not the bot's,
  the copier's or an agent's) has a Hide button, Gone or not; it asks on the page first ("Hide EVAL-B? It leaves every list
  until you Show it; its history stays."). Hidden accounts are listed under Hidden, each with a Show button that brings it
  back unchecked. Show appears only with a ChartBridge that has it (0.5.1); with 0.5.0 a Gone account keeps its Archive as
  before.
- **The order ticket and re-sent orders.** ChartBridge 0.5.1 sends an order again, marked `again`, right after a snapshot
  so the page always ends with the latest state. The ticket never shows a note for such a message (one "Filled", one
  "Rejected"), and its notes compare each update with what the order last said in a message of its own, so a re-send that
  arrives first never hides the note for NinjaTrader's own part fill or move.

## ChartBridge 0.5.1 (2026-10-08): the Account tab follows NinjaTrader's connected accounts; Hide and Show

A new evaluation account no longer needs a `config.txt` edit and F5, and dead accounts are one click to remove.
`nt8/PROTOCOL.md`, "Accounts" and "Accounts as built", has the rules. Built on 0.5.0 (the agent channel).

- **Connected accounts only.** An account is watched (its fills go to The Desk) and listed on the Account tab once NinjaTrader
  has shown it Connected in this NinjaTrader session; a new one appears by itself within seconds, its checkmark off. Accounts
  NinjaTrader only remembers (no connection, or not connected this session) are never watched, listed or written to
  `accounts.txt`. One seen connected that then drops stays listed Gone as before (its checkmark kept, exits work); after a
  restart of NinjaTrader it is listed again when it connects. Never Backtest or Playback.
- **Hide and Show.** `accountArchive` (with the page's confirm) is accepted for any account that is flat with no working orders
  and is not the bot's, a copier leader or follower, or an agent's; otherwise it is refused with the reason. A hidden account
  stays hidden until Show (`accountUnarchive`, new), which brings it back unchecked. An archived account NinjaTrader shows
  with a position or working orders is listed again at once, unchecked, so hiding never strands an exit. The page has a Hide
  button on each account that may be hidden and a Show button in the Hidden list; each account in `accounts` carries
  `canHide` and `hideWhy`.
- **The `accounts =` line is retired.** On the first 0.5.1 run with the line, every account seen connected in the first 5
  minutes that the line does not name and that is not checked is hidden once ("hidden: not on the old accounts list", and an
  info line on the page); the accounts it names keep their checkmarks exactly. Afterwards the line is ignored (one Output
  line says so) and can go. If ChartBridge cannot tell whether it converted before, it does not convert.
- **Newly listed accounts reach the page.** When an account is listed (it connects, Show, or it comes back from Hidden with a
  position or orders) a signed-in page gets its working orders and positions at once. ChartBridge watches an account from
  the first second it sees it connected.
- **No ghost or missing orders after sign-in.** An order or position change NinjaTrader reports while the page's order list
  is being built is sent again right after the list, so the page always ends with the latest state (before, a stop
  cancelled at that moment could reappear on the page, or a new one be missing). Those messages are marked `again`, and the page never shows them a
  second time (one fill note, one rejection note); its notes compare each update with what the order last said in a message
  of its own, so a re-send that arrives first never hides the note for NinjaTrader's own part fill or move.
- **Tidy files.** Plain `off` records not seen connected for 30 days leave `accounts.txt` (logged); checked and archived ones
  never do. The last time each account was seen connected and the conversion marker are in a new `accounts-detail.txt`:
  `accounts.txt` keeps 0.5.0's exact format, because 0.5.0's reader refuses the whole file for a line with a 4th field.

## 1.17.0 (2026-10-08): the Agent tab

Anthony's AI trading agents get their own tab next to the Bot tab (Manrae is the first; the tab serves any number). It is
the page's side of ChartBridge 0.5.0's agent channel (contract AGENT_CHANNEL v1). Its look is board F of Anthony's
mockups ("love it, lets build F into the real agent tab", 2026-10-08). Everything is in `docs/AGENT_TAB.md`, with every
lead's default.

- **The look (board F), scoped to the tab:** a blue-black ground with faint glows, cyan panels, purple and red only on a
  few buttons, chips and words (the kill switch, Reject, a LIVE account, the agent's name). Fonts, Anthony's hybrid:
  Chakra Petch for titles, labels, tabs and buttons, IBM Plex Sans for body text, JetBrains Mono for every number, all
  from this PC (Chakra Petch and JetBrains Mono added to `live/fonts`, Latin subset, SIL Open Font License; listed in
  `nt8/install-files.json`); offline each falls back to the system's own. The rest of the page is unchanged.
- **The layout:** left, the mode, the kill switch, status, his account with the room left (the Account page's figures:
  ChartBridge's, else The Desk's limits) and his rules; centre, "What he is doing now" (Screen, Eyes, Judgment, Checks,
  ChartBridge) above the chart; right, the proposal and his stream; bottom, today's dollars, trades and losses (of the
  limit), and his session as a trail from his rules' entryFrom to flatAt with his fills and exits. Only what is needed to
  understand and use the page (Anthony): no legend of the light, no step captions, no sentences explaining the page; a
  figure not reported says "not reported".
- **The flowing light:** one slow comet circles the borders of the panels where his attention is (13 s a lap while he
  decides, 9 s in a trade), with a soft halo, and those panels glow. Its place and colour come from his real state
  (`AgentCore.lightState`, from the messages the page already gets): watching cyan, a look violet, a plan or his thinking
  magenta (#c81fe0), his rules being checked gold, placed, filled or a go green; passed or a plan that ended unaccepted
  orange; refused red. In a trade it moves to the chart and the P&L, green at or above zero and red below, and back to the
  tracker after a flat exit. Pure CSS, turned on the compositor (below), worked out again only when a message arrives.
- **Motion:** only the light and the glow move or fade; the figures, the price, the position, Accept and Reject change at
  once (`docs/MOTION.md` R3). A Motion switch (Full, Off; kept in this browser) and the system's reduced motion stop the
  light and keep the glow, still. The ChartMotion kit is not used on the tab.
- **His stream's drawer:** every row (a note, a plan, a fill, an exit) is a button; it opens his record of that decision in
  a drawer over the right column, outlined in its colour: his words, the plan's numbers, ChartBridge's verdict on his
  rules, the proposal and when you saw and answered it, fill and exit details. Only what the channel carries. The same row
  again, Close, or Escape from inside it closes it; no key handler on the page, so the order hotkeys are untouched. It
  never covers an open proposal, keeps its row in sight below it, and a long record scrolls inside it ("more below").
- **The corner notices** cover nothing of the tab while it is shown: they stack over the chart's lower left, above its
  time axis, at every width; the workspace's ChartBridge line lies across the chart's top while the tab is shown.

- **The strip:** name, build, connected and the heartbeat's age, mode, the account with its SIM or LIVE mark, position,
  KILLED or STOOD DOWN with why, and "OWNS <account> <root>" while the agent holds the owner lock; the Motion switch and Pop
  out. A picker when there is more than one agent. P&L today, trades and losing trades are in the footer.
- **Control:** Shadow, Copilot, Auto (Auto asks a second click within 4 s) and the kill switch (on in one click, release
  in two), as the Bot tab. Change account lists the tradable accounts, never the bot's, the copier's or another agent's, and
  asks once in the page for a LIVE one, naming the mode; the agent goes to Shadow when its account changes. The rules in force, and Change the rules (only while the agent is flat with nothing
  working or proposed), checked against the contract's allowed values before `agentRules` goes out with flat keys;
  ChartBridge's refusal shows under the button.
- **Proposals:** side, quantity, root, kind and price, stop and target, risk, setup, confidence, reason, the account, and a
  live countdown to the plan's own expiry; Accept and Reject send `agentAnswer` (`agentSeen` the moment it shows). Accept
  closes in the last 5 s, when ChartBridge would refuse it. A card only in the tab, for the agent shown (the bot's and the
  other agents' counted in one line under it); off the tab, counted in one line in the corner that opens the tab on them.
- **One copilot key for the bot and every agent** (`AgentCore.copilotRouter`; `live/bot.js` hands it its proposals): with
  the Agent tab open a key answers the shown agent's proposals only; elsewhere it answers the bot's alone, never an
  agent's (the Agent tab hands the router its proposals only while it is shown). After an answer the keys rest 1 s, a proposal must have been on screen 1 s, and none in its last 5 s is answered
  by a key, so a double press never answers a second proposal. Off the Agent tab the bot's answer is exactly as in 1.16.0.
- **A double-click never confirms** Auto or a kill switch's release, on the Agent tab and the Bot tab (a second click under
  400 ms after the first is ignored).
- **His stream:** the agent's looks, thinking, lessons, notebook and status, its plans with their results, and its fills
  and exits today, newest first, with filters (All, Plans, Notes, Thinking, Lessons).
- **The chart:** the agent's root with its own orders and legs (`by: "agent:<id>"`) as lines and its trades as marks, its
  position and open P&L in the chart's header; the chart itself is the page's, never restyled or animated. The Account
  page names such an order "agent <id>".
- **Pop out:** `agent.html`, the tab in its own window.
- **An older ChartBridge:** the tab says "No agents on this ChartBridge (0.5.0 or later)." and nothing else changes.
- **On a pair an agent owns** (ChartBridge 0.5.0's owner lock), the order ticket sends only a market exit that reduces; a
  resting order there is refused before it is sent, in ChartBridge's words ("... belongs to agent demo: use Flatten, or
  move its stop or target"). Flatten and moving its stop or target work as always.
- ChartBridge's own lines are shown as they come: a refused plan with its held count, the warning when a cancel is not
  confirmed and the NOT FLAT errors (an account NinjaTrader no longer lists included) on the workspace's ChartBridge line.
- The fake ChartBridge speaks the agent channel as ChartBridge 0.5.0 built it (`--agents=demo`, the made-up Demo Agent and
  Sim accounts SIM-AG1 and SIM-AG2): the snapshot after hello, the owner lock, the refused plans' pace, cancels sent again,
  the backstop, the flat hours and the NOT FLAT errors; what it does not model is listed in `docs/AGENT_TAB.md`.
- **After the independent review of fc3101a** (the Agent tab is on the order path: Anthony accepts or rejects there):
  - Nothing covers the tab's Accept and Reject. Another agent's proposal and the bot's sat in the fixed corner over them
    (at 1366 x 768, 1600 x 900 and on a phone, and in the pop-out); while the tab is shown the corner is now hidden (see
    "Only the shown agent's proposal on the tab" below). The drawer keeps clear of the proposal.
  - Clicks and the focus are no longer lost: the proposal list was written again on every render (once a second per agent),
    which took the buttons out of the page (the focus fell to the page, about 3 clicks in 40 were lost, a held press sent
    nothing); now it is written only when its cards changed.
  - ChartBridge's words under a proposal ("Refused by ChartBridge: ...", "Under 5 s left", "Accept sent. Waiting for
    ChartBridge.") sit in the sticky foot right above Accept and Reject, in sight at 1366 x 768.
  - The light is cheap: thin strips along the border each turn a small conic gradient by a transform on the compositor,
    the halo softened by a mask instead of a 7 px blur, and a colour change crossfades two copies (the glow's colour is a
    registered property that is not inherited), so nothing is painted again per frame and no colour fade restyles the tab.
    The same look (look F, 13 s and 9 s laps). The reviewer's measure at 1920 x 1080 in a trade (headless, software
    rendering): Motion Full frame p95 50 ms before (66.7 ms in the review), 16.8 ms after, the same as Motion Off. A new gate,
    `npm run perf:agent`.
  - The decision drawer appears at once (it slid in over prices, risk dollars, P&L and its Close button: R3), and the R3
    smoke now catches motion inherited from an animated or transitioned ancestor, as on kit-v1.
  - A double click on the kill switch sends `agentKill` once (a click within 1 s of a kill-on is the same press).
  - The workspace's ChartBridge line no longer pushes the tab down 46 px (it lies over the chart's top), and a new proposal
    right after an ended one takes the top at once instead of jumping up 153 px when the ended one goes.
  - Narrower than 1100 px the notices sat fixed at the bottom left over in-flow buttons; they are in the tab now (below).
  - The pop-out names an agent in every ChartBridge status line that says "agent <id>" anywhere, in any case ("... is no
    longer agent demo's", "agent demo had an open trade ...", "agent demo holds 1 ... with no trade record", "...: agent
    demo's 1 closed; the rest ...": `AgentCore.statusAgent`). The order ticket uses `AgentCore.pageExitPasses`.
  - The fake ChartBridge follows ChartBridge 0.5.0 as built at agent-channel 4d4a81f (was fb15822): a cancel not confirmed
    is an error after 10 tries, then tried every 30 s, never while disconnected, and given up after 30 minutes; the market
    shut hours (nothing sent, NOT FLAT every 60 s); the market trading in fact before legs are cancelled; the stop placed
    again; the flatten asking again and its close cap; the lost-trade error; the held refused plan shown within about a
    second; and the agent's side of contract section 10 (welcome's caps, agentState's session, the snapshot's end,
    orderName, cbId and role, others' fills on its pair). What it still does not model is listed in `docs/AGENT_TAB.md`.
  - `npm run smoke:agent` runs at 11:00 New York whatever the time of day (the trail check failed after 15:55 New York),
    and `npm run smoke:agent-targets` holds the tab's Accept and Reject: never covered, never dropped, never moving.
- **After the re-reviews of a4fa9d9, 60e9ddd and 7bca487:**
  - The shown agent's proposal stays first and in sight (look F: Accept and Reject always in sight): it has a slot of a
    fixed height at the top of the panel (30vh, at least 190 px and at most 380 px: 230 px at 1366 x 768), reserved
    whenever the tab is shown ("None open" at the same height when empty), its words scrolling inside it with Accept and
    Reject at its foot; a card keeps a line for ChartBridge's words even while it has none; the browser's scroll anchoring
    is off in the tab. Narrower than 1100 px the controls and the proposal sit side by side at the top, with the chart
    under them.
  - At 1100 px and narrower ChartBridge's error line and the notices are pinned at the top of the tab in a band of a fixed
    height (it lay on the chart, far down: at 989 px at 1000 x 800, 1299 px on a phone). On a phone the proposal comes
    before the chart, and the words under the mode, the account and the rules keep their lines while empty.
  - The fake ChartBridge's texts as on main: the last NOT FLAT names the second position reading ("(or N with fills not yet
    in the position)") and why the account takes no exit ("; the account is not connected (...)"); the warning at a cancel's
    second try goes to every trader page.
- **Only the shown agent's proposal on the tab** (Anthony, 2026-10-08; it replaces the list of other proposals that the
  re-reviews of a4fa9d9, 60e9ddd, 7bca487 and 3d28bb0 kept fixing: its placeholders, its pointer-away timer, the watch on
  the bot's cards, its pinned head and the "whose" line are gone):
  - While the Agent tab is shown, the bot's and the other agents' proposals are not cards anywhere on it: the corner (the
    Bot tab's, or the window's own) is hidden, and always in the pop-out. Under the shown agent's slot, one line of a fixed
    height (30 px) counts them, "Bot: 1 proposal · Second Demo Agent: 1" (display names, open proposals); each name is a
    link, the bot's to the Bot tab and an agent's to that agent in the tab (as the picker); with none it keeps its height
    and says "No other proposals". It has no Accept or Reject, never changes height, and a count that rises is marked at
    once and stays still for 8 s (R3). So nothing on the tab moves when other proposals arrive or leave.
  - On the Bot tab the bot's proposals show with Accept and Reject as before (off the Agent tab, see the re-review of
    c47a8a1 below).
  - The copilot keys on the Agent tab answer the shown agent only, never a hidden proposal: with none of its own open, or
    the tab on its "no agents" card (`AgentCore.copilotRouter`: the tab's focus may be `true`, holding every key), they
    answer nothing and say so. The Bot tab's keys are the same keys through the same router, so they answer no hidden bot
    card either.
  - `npm run smoke:agent-targets` is rewritten for it: with the bot and the second agent proposing, no other Accept or
    Reject on the page; the line's counts at 30 px; its links (the second agent shown, back, the Bot tab with the bot's card
    and its buttons); the shown agent's Accept and Reject in the window and hit-testing to themselves at 1000 x 800,
    1366 x 768, 1600 x 900, 1440 x 1000, 1920 x 1080 and 390 x 844; nothing moving while the others arrive and leave at
    1000 x 800, 1366 x 768, 1920 x 1080 and 390 x 844; the keys; the pop-out's slot and line; and, as before, the error
    band, the notices, the focus and clicks, ChartBridge's words in the foot and the kill switch.
- **After the re-review of c47a8a1** (off the Agent tab, every agent's proposal and the bot's shared the corner, with no
  height limit: at 1366 x 768 with the bot and two agents proposing its top was at -207 px, the top card's name off screen
  with its Accept in sight, the top bar's Bot, settings and Agent buttons under it):
  - An agent's proposal is answered only in the Agent tab: off it no agent's proposal is a card anywhere. One line of a
    fixed height in the corner counts them, "Demo Agent: 1 proposal · Second Demo Agent: 1", each name opening the Agent
    tab on that agent (a risen count marked, still); its room is kept while agents are known, so it moves no bot card.
  - The copilot keys answer an agent's proposal only while the Agent tab is shown (they were global: off the tab a key
    answered an agent's proposal when it was the only one open). Off the tab they answer the bot's, as 1.16.0. `agentSeen`
    goes when the proposal shows in the tab's slot.
  - `npm run smoke:agent-targets` checks it at 1366 x 768 and 1920 x 1080 with two agents and the bot proposing: no agent
    Accept or Reject anywhere, the line's counts and links, and the keys (it fails on c47a8a1). `npm run smoke:agent`
    checks the corner's line and the keys off the tab.
- **After the re-check of e87ba23** (the bot's corner: B1, a corner that scrolled let Alt+Y accept the oldest bot proposal
  scrolled out of sight; B2, as on main, a bot card leaving slid the cards above down, the next card's Accept landing
  where the last one's was, enabled):
  - The bot's corner shows ONE card at a time, the oldest open proposal (the one the keys answer), and under it one line
    of a fixed height, "+N more bot proposals"; no stack and no scrolling, so nothing moves when a proposal arrives or
    leaves, and the corner never reaches the top bar (the card's reason gives way in a short window).
  - When the card shown changes, its Accept and Reject and the keys are off for 1 s (disabled at once, R3): a press or a
    click then does nothing and is not kept. The keys answer only the card shown, once armed and whole in the window
    (`AgentCore.copilotRouter`: the bot's entry is `ready` then). `botSeen` goes when a card shows.
  - `npm run smoke:agent-targets` checks it with seven bot proposals at 1366 x 768 and 1920 x 1080 (one card and "+6
    more", nothing over the top bar, Alt+Y on the card shown only, the next card disarmed for 1 s, a press and a click in
    that second answering nothing, one after it answering once), and its notices check at 1100 px and narrower now checks
    the band at the top of the tab, as designed. `npm run smoke:bot` waits out a card's first second before its key.
- Tests: `test/agent.test.js`, the agent part of `test/fake-v3.test.js`, `npm run smoke:agent` and `smoke:agent-targets`
  (screenshots `test/out/agent-*.png`), `npm run perf:agent`. The chart draws exactly as in 1.16.0. Page only, no
  recompile; COMPAT stays at ChartBridge 0.3.2.

## ChartBridge 0.5.0 (2026-10-08): the agent channel

AI trading agents (the first is Manrae; any number may follow) trade through ChartBridge, inside per-agent rules ChartBridge
enforces. AI is never in the order path: an agent sends plans, and ChartBridge places every order itself, from the plan's
parameters. Contract v1 of 2026-10-08 and Anthony's rulings are in `nt8/PROTOCOL.md`, "Agent channel (`agents`, 0.5.0)", with
every lead's default in its "as built" list. The chart's own version is unchanged (the Agent tab ships with the page).

- **Off until named.** `agents = manrae` in `config.txt` (a comma list) turns the channel on for those ids; with no line,
  `/agent/...` answers 404 and nothing changes. Each agent has its own secret, account, rules, day file and log next to
  `config.txt`, its own mode (every start in shadow), heartbeat and kill switch: `nt8/ChartBridgeAgents.cs`, one object per id.
- **Plans, checked in order.** A plan is refused at the first of twelve checks that fails (strict message, the account and the
  files, the root and kind, the size, the risk in dollars, the expiry, the entry window, one at a time, the day's limits, the
  owner lock, the price). Shadow shows it; copilot proposes it until the plan's own expiry; auto places it. Entries are limit
  or stop-limit only, always with a stop and a target, never above the hard ceiling (minis 2, micros 20, a code constant).
- **ChartBridge's own timers.** An unfilled entry is cancelled at its expiry and at the end of the entry window; at the flat
  time ChartBridge cancels the agent's orders and closes its position at market, with the agent gone too, and says so loudly
  until it is flat.
- **The owner lock.** While an agent holds a position or a working entry on its account and root, entries from the page, the
  bot, the copier and other agents are refused there; exits always pass (Flatten, cancels, moving a stop or target, an order
  that only reduces). An agent never enters where anything else is held or working. One check, where every entry passes.
- **Accounts never shared.** An agent never trades the bot's account, the copier's leader or a follower, or another agent's;
  the bot and the copier refuse an agent's account once it is chosen on the page. An agent still on its unchosen default
  (Sim101) claims nothing: if the bot or the copier takes that account, the agent stands down in plain words (its unfilled
  entries cancelled) and the bot and the copier are left as they were.
- **Fills to The Desk** carry `by` (`agent:<id>`, `bot` or `copier`) when ChartBridge knows who placed the order; nothing else
  in the fill changes. v3 pages see `by: "agent:<id>"` on an agent's orders and legs.
- **After two order-path reviews.** A cancel NinjaTrader does not confirm is sent again every 3 s, with a warning from the
  second try. A backstop cancels any agent entry still working while the agent is killed, in shadow, stood down or outside its
  window (every start is shadow, so an entry from before a restart goes at once), and the page's kill, mode, account and rules
  wait for the agent's placing gate. A trade record left open never makes the agent own a position it did not place (current
  session only, and only while its orders are listed or its executions followed). Only a page MARKET order may reduce an
  agent's position; resting page orders on its pair are refused ("use Flatten, or move its stop or target"). A flatten whose
  account leaves NinjaTrader's list keeps saying NOT FLAT and goes on when the account is back. The rest of a part-filled entry
  that fills after the first part closed is its own trade. The rate is counted before anything else; refused plans reach the
  pages at most once a second. After every `agentHello` the agent gets its positions and working orders.
- **The agent socket's additions (contract section 10).** `agentState` carries its session and is sent again whenever a field
  changes, `owns` included, at the next order or position event. `exec` carries ChartBridge's order id (`cbId`) and the order's
  role; its `order` messages carry `orderName`, NinjaTrader's own name of the order. The flat-time close and the protective
  exit are named with `ag:<id>` and carry the roles `flat` and `protect`. The
  snapshot after hello covers exactly the served roots of `welcome` and ends with a `snapshot` message. Pages are unchanged.
- **After the second reviews.** A flatten asks again whether the pair is still the agent's before it closes anything, and
  never closes more than the agent's own trade holds. Nothing is sent while the market is shut (fixed hours: 17:00 to 18:00 on
  weekdays, Friday 17:00 to Sunday 18:00). An agent trade that ended where ChartBridge could not see it raises an error every
  minute while the account holds a position there. Unconfirmed cancels slow to every 30 s after 10 tries, with an error, and
  wait while the account is disconnected. The flatten follows the agent's trade into another contract month. A first failed
  read of `bot-account.txt` or `copier.txt` stands the agent down at once; held-back refused plans are shown within a second;
  the day file never loses a plan id; old trade records wait for NinjaTrader's execution replay.
- **Round 4.** While the agent owns a pair it hears of every fill there, its own or not, so a close made by hand is booked as
  a manual exit. `welcome.rules` shows the caps ChartBridge really enforces, with `config.txt`'s bracket and distance limits,
  and goes again when they change. The flatten cancels no leg unless the market is trading in fact; over a shut market a
  position whose legs were already cancelled gets its stop back at the agent's own price (unless that price is through the
  market), and the error says which. The close cap counts each close; a trade the account holds the other way is ended after
  3 s with its realized part booked; unconfirmed cancels stop after 30 minutes with a final error; the protective exit's name
  is at most 43 characters; a failed execution read is not taken as the replay.
- **Round 5.** The stop ChartBridge places again over a shut market is the agent's protective leg: after a restart the pair
  stays the agent's, the stop stays, Anthony gets an error every minute, and at the open the flatten closes it. That stop is
  never placed beside a market close that still works, and a pair the agent does not own never loses it while it holds a
  position. Only the cancel step waits for a trading market; a close that cannot go puts the stop back at once. The agent
  never gets agentState before its welcome; a trade never crosses zero, so its booked result is always from real fills. A
  fill of an order that is not the agent's reaches it as role `other` (a page order too), with the page's id.
- **Round 6.** A late fill of an agent's entry nets against the close that ended its trade, so no ghost trade is left open;
  an open trade on a pair flat by both readings for 5 s is ended from its own fills, with a warning when they do not add up.
  A stop placed again after a rejected close waits for a trading market before it is cancelled. A second hello keeps the
  agent connected and its ticks flowing, and agentState still follows the welcome.
- **Tests.** `nt8/check/AgentHarness.cs` (inside `npm run check:orders`) runs every refusal and every timer; IntegrationHarness
  X13 where the lanes meet; `test/fake-agent.mjs` is a made-up agent client with its test; `test/nt8-agents.test.js` guards the
  source. The bot channel, the copier and every other lane behave as in 0.4.3 except where the contract requires (refusing an
  agent's account, the owner lock, `by` on fills).

## ChartBridge 0.4.3 (2026-10-07): the copier never crosses zero, copies a fixed quantity, and can have no leader

Found on WORK on Sim, test card section 5 (the copier), Anthony's copier test of 2026-10-07 15:01 ET:

- **The copier closed a follower into the other side (short 1).** Sim101 (leader) and Sim102 (follower) each held 5 with
  stops at the same price. The market hit both: Sim102's own stop sold 1, and in the same instant the copier called
  NinjaTrader's Flatten, which closed the 5 Sim102 still showed. The copier now **never uses NinjaTrader's Flatten** on a
  follower. It cancels every order there that may still fill, waits until NinjaTrader confirms each one cancelled or filled,
  until every fill there has come through ChartBridge's order events, and until both position readings agree, then closes
  only what the follower still holds, at market. Not confirmed in 3 s: nothing is sent, an alarm, and the missed-exit check
  tries again. A scale-out's reduce waits for the same fills. ChartBridge keeps each order's last filled count from its order
  events (seeded when an account is first watched) to know when a fill has come through.
- **A fixed quantity per follower** (Anthony: "I thought we were going with an absolute number"; the old copier moved from a
  multiplier to a fixed quantity in August). A follower's Qty is what it trades for each leader entry, whatever the leader's
  size; a leader add copies it again; a scale-out leaves it the same share, rounded to the nearest contract with no
  minimum cut (Anthony 2026-10-07: under a leader of 5 scaling out one at a time, Qty 3 holds 3, 2, 2, 1, 1 and Qty 1 keeps
  its 1 until the leader is flat; "at least 1" had taken a small follower out early). 0.4.0 to 0.4.2 multiplied it by the leader's
  contracts (Sim102 at Qty 1 took 5).
- **No leader.** `copierSet` with `"leader": null` clears the leader and stands the copier down. 0.4.2 had no way to clear
  it, so the page's "none" did nothing and the bot could not trade the old leader's account. The page's Leader dropdown
  sends it with the single Account page release; until then pick another account for the bot.
- **From the independent review** (no blocker; the race is closed and its test guards it): when a close does not go out
  (NinjaTrader slow to confirm, a disconnect, readings on opposite sides), the follower's stops are already cancelled, so
  the close is now **owed** and tried again every 4 s whatever the leader does, until it goes out or the follower is flat;
  a leader entry meanwhile skips that follower ("closing"); a scale-out reduce never replaces a close; the leader cannot be
  cleared while a close is owed. A fill NinjaTrader shows whose order event never comes stops blocking closes after 10 s
  (a warning); one that lands in the moment between the last check and the close also stops it (the close waits, or stays
  owed). A copier order whose Submit throws leaves the just-sent list. After a restart, a follower holding a copied
  position with no working stop and no record raises one alarm. The account seeding runs outside the watch lock.
- **From the second independent review** (no blocker; four should-fix, all fixed): a close stays owed until the follower is
  flat by both readings with every fill through, not just until it is sent, so a close that is rejected, cancelled or part
  filled is tried again; while a close may still fill, no second one starts. The close reads what may still fill and the
  fills not yet through both before and after it reads the position, and sends nothing if anything changed. A fill whose
  order event never comes no longer counts as booked after 10 s: its contracts are taken off the close (and a reduce), so
  the copier can only close too little, never too much, and an alarm says so. A follower owed a close that now holds the
  other side is left to the user after 10 s (one alarm). Clearing or changing the leader is blocked only while a close is
  running (3 s at most). One refused order no longer stops the rest of that second's work. An owed copy record is never
  replaced.
- **From the third independent review** (no blocker; three should-fix, all fixed): a fill whose order event never comes is
  taken off a close only until NinjaTrader's position there updates after it (then it is booked), so it is never taken off a
  later trade's close; the copier looks at every follower's orders each second, so a lost event is known at once. A close
  that neither fills nor ends in 10 s raises one alarm, is cancelled, and the close goes again once NinjaTrader confirms;
  the owed close is never cleared beside a live close. Fourth review: a late fill is booked only once its executions add
  up to its filled count and a position update came after them (a position update alone is not enough); a stuck close's
  cancel is tried each second until it goes out, with one alarm per close. One refused order during a leader exit no longer stops the other
  followers' exits.
- ChartBridge only; the page is unchanged (each PC keeps its page rollback to 1.15.0). Page wording left for the Account
  page release: the Qty dropdown's hidden label and its error text still say "per leader contract".
- Tests: the copier harness reproduces WORK's short 1 first (it fails on 0.4.2: Flatten called; a Qty 3 follower adds 6),
  then checks the close waits for every confirmation, fill and position update, never sends more than either reading shows,
  a part-filled stop, a late copy fill during the close, and a fixed quantity over two fills and an add. Every older copier
  check is updated from "NinjaTrader's Flatten" to the close; the stand-in bridge copies a fixed quantity and takes a null
  leader.

## ChartBridge 0.4.2 (2026-10-07): ChartBridge never clears a checkmark

- Anthony, after seeing NinjaTrader's trailing drawdown drift on a prop account past its drawdown lock: "I will manage the
  checkmarks on accounts ... I know when they blow, or pass to funded." So ChartBridge no longer clears a checkmark by
  itself, for any reason:
  - **Gone keeps the checkmark.** An account that drops (after it was connected) or is disabled for 10 s is still listed
    Gone and its entries wait (it is not in the ticket's list while Gone); when it is back it trades again at once with
    its checkmark, and the pages get an info line saying so. An account Anthony unchecked stays unchecked. Archive is
    unchanged (only for a Gone account, after the page's confirm); an archived account that connects again still comes
    back unchecked, since Anthony archived it.
  - **NinjaTrader's trailing drawdown never makes an account Gone.** It is shown in the Room column and the amber and red
    warnings only. (0.4.1 made an account Gone, and cleared its checkmark, when that figure read 0 or below for 10 s.)
- ChartBridge only; the page is unchanged (no page install, so each PC keeps its page rollback to 1.15.0). Known wording
  left for the single Account page release after the Thursday and Friday tests: when an account comes back, the Account
  page's own Log line still says "the checkmark stays off"; ChartBridge's info line next to it gives the truth.
- Tests: the Mono accounts harness checks Gone keeping the checkmark in `accounts.txt`, an entry refused while Gone and
  taken at once when it is back (no tick), an unchecked account staying unchecked through Gone, disabled and enabled
  again, and a trailing drawdown at 0 and below 0 for a minute leaving the account active and checked.

## ChartBridge 0.4.1 (2026-10-07): compiles on NinjaTrader 8.1

- ChartBridge 0.4.0 did not compile on WORK's NinjaTrader 8.1.6.3 (CS1503 at ChartBridge.cs line 2266): it passed
  `Instrument.GetInstrument` as a method group, and NinjaTrader's GetInstrument has an optional second parameter, so it
  does not convert to `Func<string, Instrument>`. It is a lambda now, as ChartBridgeBars.cs already does. The Mono
  stand-in for GetInstrument now has the same optional parameter, so `check:nt8` catches this kind of error. No other
  change; the page is unchanged (no page install).

## 1.16.0 (2026-10-07): the pre-cruise release with ChartBridge 0.4.0 (every new feature on, no Sim locks)

- **No switches, no Sim locks** (Anthony 2026-10-07: "I do not want another arbitrary block ... I am capable of only
  testing on sim until we clear our tests"). ChartBridge 0.4.0's new features are on as soon as it is installed:
  `accountChecks`, `orderTypes`, `strategies`, `merge`, `cancelFromList`, `copier` and `bot`. Each `config.txt` key stays
  only as an optional off line (`merge = off`); `trading.switches` reports the real values; `trading = true` is unchanged
  (off unless `config.txt` says so). The default is set in one place (`ChartBridgeSwitches.Reset`).
- **The copier takes real followers** through every account gate (trading on, its checkmark, Connected, not Gone, the caps);
  every other copier rule stays (never cross zero, the follower's stop at the leader's price, the mass disconnect and
  Re-arm). `copier.simOnly` is `false`. The Copier tab offers every account but the leader, each marked **SIM** or **LIVE**.
- **The bot trades the account Anthony chooses** (`botAccount`, kept by ChartBridge in `bot-account.txt`, Sim101 by
  default), Sim or LIVE, through every gate; refused while the bot has a position or a working entry, when the account is
  not tradable, and when it is a copier follower or the leader. `bot`, `welcome` and `botProposal` carry `account` and
  `sim`. The rails are unchanged. The Bot tab shows the account with a SIM or LIVE mark (LIVE in the Armed red, never
  animated) next to the mode, in the strip, the pop-out and on every proposal; **Change account** lists the tradable
  accounts, each marked, and asks once in the page before a LIVE one. The mode reads **Auto** (not "Sim auto").
- Tests: the Mono harness checks "on by default; the off line turns it off" for every switch (its 0.3.8 base runs with every
  off line written), a real follower copied with every gate, the bot on a chosen LIVE account (auto, proposals, refusals,
  `bot-account.txt` and a restart), the bot's account never a follower or the leader; the fake bridge defaults to every
  switch on and models `botAccount`; `smoke:bot` and `smoke:accounts` check the marks, the picker and the in-page question.

- **No text inside a chart** (Anthony 2026-10-07): a mounted chart (every workspace chart, a host's) has no legend and no
  **Aa** toggle any more (`live-legend-v1` is read by the single chart page only; `legendToggle` is an empty hidden element
  for hosts that place it). Its badge (`badge`, placed in the workspace's panel header) shows **ARMED · account** while the
  chart takes orders and the connection when it is not LIVE. The single chart page keeps its 1.14.0 legend.
- **Stale feed**: no trade for 10 s in RTH (09:30 to 16:00 ET) or 60 s outside it, while the line is live and CME Globex
  open (not in the 17:00 to 18:00 ET break or the weekend; holidays are not known): a thin amber edge on the chart and
  "Feed stale 12 s" in its badge (the LIVE pill on the single chart page: "STALE 12 s"); it clears with the next trade.
  `LivePrefs.staleSeconds`.
- **The bubble under the mouse** in the corner readout: "Buy 142 · Bar 0:54 · ATR(14) 5.58", set on the bubble event.
- **Auto-fit and bubbles**: the price scale counts the bubbles in view (only those, their drawn radius, up to 27 px at the
  default zoom) so none crosses the top of the plot (`util.fitRange`'s `bub`).
- **Data Box** panel (Add panel > Data Box): the bar under the cursor on any chart, else the newest bar of the last chart
  hovered: open time, how long it lasted, open, high, low, close, range (points and ticks), volume, buy and sell volume and
  delta (from the chart's Cumulative delta; says so when it is off), the largest print (the delta core's new `big`), the
  bubbles on the bar and the one under the mouse, and the tape timing (ChartBridge's receipt of a trade to the frame that
  drew it, one stamp per frame; the top bar's tooltip has the worst chart's). Cells are written only when they change; the
  charts tell it only while one is open (`ChartLive.mount`'s `barInfo()`, `onBar(fn)`, `timing()`).
- **Maximize and restore** a panel: the square beside its x, or the **Maximize panel** hotkey (Settings > Hotkeys, none by
  default, `live-ws-keys-v1`): never a trading key (both ways refused), never while a box has the focus. Not saved.
- **Laptop preset** (Settings > Layout): two blank layout tabs, Main and Second, in the top bar, with 2 px margins
  (`live-ws-laptop-v1`, this browser).
- **New layout...** starts with no panels (Reset still gives the default layout).
- **Fonts from the PC**: IBM Plex Mono, Sans and Sans Condensed (the weights in use) in `live/fonts` with `plex.css` and the
  SIL OFL licence; no Google Fonts link in `index.html` or `single.html`; in the install list; `*.woff2 binary`. A unit
  test checks that no installed file refers to an http(s) address other than this PC. A narrow Quote board keeps 10 px
  figures (a 9-figure price was cut at 10.5 px with the real font).
- **Shared feed**: the live record keeps a rolling window (`LIVE_MAX`, the oldest tenth goes) instead of dropping itself; a
  panel joining after it rolled gets a load of its own on a new socket and the panels already on the line never reload.
- Engine: `on('drawn')`, `vwapAt(i)`. Tests: `test/display116.test.js`, `test/offline.test.js`, `test/feed.test.js`,
  `smoke:display116`; the smokes that read a mounted chart's legend or LIVE pill read its badge (`data-conn`).

- **Quote board: NQ and ES only** (Anthony 2026-10-05): the MNQ and MES rows are gone (`QUOTE_ROOTS` in
  `live/workspace.js`). Display only: the charts and the order ticket still trade every configured root.
- **The F5 note clears itself**: "ChartBridge x copied: press F5 when flat" (`live/update-notice.js`) goes as soon as the
  ChartBridge the page is connected to (its hello version) is x or newer, not at the updater's next run, and comes back if a
  later hello is older. The page's connections tell the notice their hello version (`ChartUpdateNotice.bridge`, after
  everything else in `live/live.js`'s hello; the workspace's connection badge); nothing is fetched or sent for it. Display
  only: the order path is not touched. Tests: `test/update-notice.test.js`, `smoke:update`.

- **Bot tab** (Anthony's addenda 2 to 4; ChartBridge 0.4.0's bot channel, shown only when its `bot` switch is on; with it
  off the tab says so and offers nothing): its own layout tab with the bot's chart, the Library (one slot; Ready L1 or higher
  and Research shelves; full screen with the large equity curve, rule card, settings, live record and "Conditions it works
  best in"; read from `GET /bot-library`, the file's shape in `docs/BOT_LIBRARY.md`), the bot panel (mode, rails with how
  close to each and their change as ChartBridge built it, kill switch, day type log, today's signals and trades, Log,
  Options) and **Pop out**
  (`bot.html`, its own window). The **bot strip** across the top of the Main tab; **copilot proposals** on any tab with
  `botSeen` and `botAnswer` (The Desk's `accept` and `reject` keys or the buttons; an expired one says "not answered");
  corner notices (sound off by default); per-chart **ghost marks** of the bot's trades (off by default; the engine's
  `setTrades` draws `ghost` trades faint and an open trade's entry only). Motion (`live/motion.js`) on the Bot tab and
  the Library only; Settings > Motion: Less. Files `live/bot-core.js`, `live/bot.js`, `live/bot.css`, `live/bot.html`;
  tests `test/bot.test.js`, `smoke:bot`, `perf:bot`; the fake bridge gains `botRails` and `/bot-library`. Made-up bots only.
- **Quote board markets** (Anthony 2026-10-07): each Quote board's header has a ⋯ menu listing every row it can show (NQ,
  ES and the quote-only markets hello lists), each with a checkbox; an unchecked row is hidden on that board only, saved
  with the layout (`panel.hide`, kept and cleaned by `cleanPanel`; a root hello no longer lists is ignored); all shown by
  default; with none shown the board says "No markets shown: pick some in the menu". Display only. `smoke:quoterows`.
- **One v3 connection per window** (the page integration of the Account page, the ticket's 0.4.0 parts and the Bot tab):
  `live/accounts.js` `createFeed` is the window's only v3 connection (`client` v3, signed in), shared through `listen` and
  `post`; the Bot tab opens none of its own (`bot.html` makes its one). The order ticket's connection stays a v2 page
  exactly as in 0.3.8 and carries every order action (`order` with a strategy or a new kind, `merge`, the Account page's
  cancel from the list); the ticket's switches, `managed` and the Merge result come from the v3 connection. As ChartBridge
  0.4.0 built it: `botRails` takes the root and 1 to 5 trades and 1 to 3 losses (kept in `bot-rails.txt`, no 18:00 reset);
  the bot's orders carry no mark (Sim101 on the bot's root are the bot's); the copilot keys reach the Bot tab only through
  the `chart-copilot-key` event; The Desk's address is ChartBridge's `deskUrl` (from `/diag`), nothing per browser. The
  fake bridge sends what the C# sends (`by` only for a strategy, `tradable` to a v3 page only, the bot's `welcome`).
  `smoke:v038`: with a ChartBridge without v3 no new control and no v3 message, and the ticket's messages equal 1.15.0's.

## Unreleased: Markup Studio (a tool; the chart stays 1.15.0)

- **Markup Studio** (`tools/markup_studio.py`, `live/markup.html`): grade NQ liquidity sweeps blind on the chart's own Range 40
  and 1 minute charts on a replay clock, with reason chips, role marks and spans, a machine read hidden until the grade is
  saved, rule draft v0 with a running agreement score, and a CSV export. Read only, port 8790, the holdout (2026-04-01 on)
  refused everywhere. No change to the live pages, the engine or `nt8/`. See docs/MARKUP_STUDIO.md.
- Markup Studio: the history starts with the prior kept day's minutes, so the charts draw PDH, PDL, the prior close and the
  prior day's value area (Anthony 2026-10-03); chip "stop limit on failed candle break".
- Markup Studio: a **Bot tab** (`--bot=PATH`, a module speaking BOT_API 1) to watch a bot trade a bot day on the replay
  clock and run it over every bot day with a summary and CSV/JSON files; days split once into bot and grading days
  (`bot_split_v1.json`, seed 7), the blind queue on grading days only. The Studio holds no trading rule.
- Markup Studio: **ES** (`--symbol=ES` with its own `--marks` folder). One instrument table (`INSTRUMENTS` in
  `tools/markup_core.py`: tick, $ per point, round trip; ES and MES cost the same as NQ and MNQ); the header, the charts' root
  and tick come from the server's hello; the Bot tab and Run all files give dollars as `usd` (1 contract of the symbol) and
  `usd_micro` (its micro) and name both; new day splits record their symbol and a split of another symbol is refused. NQ
  dollars unchanged; an unknown symbol stops the Studio at startup.
- Markup Studio: a **Trades tab** (`--bot` with `--trade-queue=PATH`, a Run all `trades.csv`) to grade the bot's own trades
  blind, keyboard first: each opens frozen when the bot placed its entry order (ticks before it, the bot's view at it, no
  fill, outcome or date), `T`/`A`/`P` save TAKE, ADJUST or PASS at once, ADJUST then marks your entry, stop and target, and
  the reveal shows the date and the bot's result per exit. The queue (`trade_queue_v1.json`, seed 11) and each grade file are
  written once; flags that disagree with the queue are refused; a bot that does not match the queue's rows is refused;
  "seen this day" skips a day (`trade_skip_days.json`); the next trade is prefetched; optional reveal-only notes
  (`--trade-notes`); counts only, never outcomes by label; `trade_grades.csv` export. The test bot gains a variant TM (three
  trades) and the Bot tab's Run all tests count it.
- Markup Studio Trades tab: **your trade** after the grade. A bot may offer `simulate(day, prior, spec)` (optional in BOT_API
  1): once an ADJUST is complete (or a PASS with his trade instead) the reveal shows his own trade's result by the bot's own
  fill law, a "Your trade" row and line, and the charts draw it labelled YOU, all in one accent (`--ms-yours`, #FF9500);
  his Entry, Stop and Target marks take the accent once saved. `/api/trades/result` gains `yours`, `/api/trades/view`
  `yours_orders` and `yours_trade` (cut at the clock like the bot's), only after the grade is complete. **My trade
  instead**: after P, `M` marks his own trade before any outcome shows (`<qid>.mine.json`, kind `instead`), `N`/`Enter`/`Esc`
  goes on without one (kind `none`); the reveal waits for that choice. An ADJUST on the other side of the bot's trade is
  saved with `opposite_side` and a note first. The Trades tab draws **only the trade being graded** (its entry order, legs,
  fill and exits; no other trade's orders, no events). With `--trade-exits`, the listed exits' own legs from the optional
  result key `exit_orders`, named ("t5 target"), else the primary target named "bot primary target". The Bot tab is
  unchanged.
- Markup Studio Trades tab: **label sets** (`--trade-labels-only`). The grade saves as usual, but no result, date or trade
  of his is shown, and the clock stays at the cut while a trade is open; the queue records `labels_only` and a start with
  the other setting is refused.
- Markup Studio: the **Work list** (`--work=DIR`). Staged work items (`tools/markup_work.py add`, one JSON each with the same
  settings as the flags, written once; `status` finishes one) are offered in the header's Work list with their counts only;
  picking one, or a link `live/markup.html#work=<id>`, opens it (refused while a grade is open in the current item or Run all
  runs; a failed open changes nothing), and the last one opens again at start. `GET /api/work` (no paths) may be read by the
  origins given with `--allow-origin` (The Desk); nothing else is shared. `--log=FILE` and
  `tools/studio-service/install-studio-task.ps1` start it at logon with no window and no desktop icon.

## 1.15.0 (2026-10-02): higher timeframes, deeper hour charts, the drawing ring, compact labels, the Account panel and the Quote board

Page and engine only; works with ChartBridge 0.3.2 and newer, no recompile (`minChartBridge` stays 0.3.2). The 4h, 1D and
1W charts and the Quote board's change from the settlement need ChartBridge 0.3.7; with an older one the chart says so and
the change stays blank. Nothing under `nt8/` changes, nor the order code (`live/trade.js`, `live/order-ticket.js`) or the
motion (the time constants, the live tick path, `live/bar-builder.js`). **`/single.html` is frozen** (Anthony 2026-10-02):
it loads, trades and flattens exactly as 1.14.0, with none of the items below (the engine's new behaviour is behind options
only a host's chart turns on). Every item is the workspace's.

### Anthony's rulings (2026-10-02)
1. **Deeper history**: a 1 hour chart loads 30 days of 1-minute history (`subscribe` `days: 30`), a 15 minute chart 10, the
   rest 5 (`LivePrefs.daysFor`). One feed serves every panel of an instrument: its subscribe asks the most any panel needs,
   and a panel switched to 1 hour later loads the deeper history the way a switch to a tick view always has (the line's
   one new load; the other panels of that instrument start again from it). Measured with the fake bridge (sample data,
   reload to live): 5 minute chart, 5 days, 140 to 250 ms; 1 hour chart, 30 days, 210 to 340 ms.
2. **4h, 1D and 1W**, NinjaTrader's own bars from ChartBridge 0.3.7's `htf` (about 300), on their own row of a chart's bars
   picker. The forming bar follows `htfBar`, and between those each live trade inside it moves its close, high and low (exact,
   one compare per trade; the volume waits for `htfBar`). Times as PROTOCOL says (4h from 18:00 ET in 4 hours, the last to
   the 17:00 close; 1D the trading day; 1W its Monday; `util.htfStart`, `util.htfEnd`), the countdown to the bar's real close.
   A refused or timed-out request shows ChartBridge's reason on the chart's note line and is asked again 60 s later; the
   page stops waiting after 130 s (ChartBridge takes a queued request back after 120 s). With ChartBridge older than 0.3.7
   the choices show, dashed, with "Needs ChartBridge 0.3.7 or newer", and a chart on one says "4h bars need ChartBridge 0.3.7
   or newer" (nothing is asked). The feed passes `htf` on the instrument's line (still read only: no order message ever
   leaves a chart).
3. **Indicators on them**: no delta pane, bubbles or absorption bars (they work on the page's own intraday bars); on 4h the
   VWAP (the session's, from the 1-minute bars, as of each bar's end) and the levels; on 1D and 1W no VWAP, levels or volume
   profile, and the note line says "VWAP and levels are intraday: not drawn on 1D bars." The indicators stay on the chart, so
   going back to 5 minute shows them.

### Drawing tools (Anthony)
4. **The middle-click ring** on any chart's plot: Trend line (top), Price line (right), Clear this chart (bottom), Zone
   (left), centred on the pointer, moved in to stay inside the plot, fixed and never scrolling. A tool arms on THAT chart (one
   armed tool at a time), draws one drawing and goes off; Escape takes back the ring, an armed tool or a drawing half made; a
   click outside closes it; the focus goes back to the page, so KEYS is ON at once. The middle press over a chart is kept
   from the browser (no Windows auto-scroll).
5. **Orders untouched**: the middle button never places, moves or cancels an order. While a tool is armed a Shift or Ctrl
   click is an order click exactly as with none (engine option `toolOrders`, a host's charts only; the page's Ctrl+click
   and Shift+right click no longer wait for the tool to go there); only a plain click or drag draws.
6. **Zone**: two corners (click-click or drag), prices on the tick; the drawing color at 10% with a crisp edge, above the
   grid and behind the candles; dragged by an edge, a corner resized, selected and deleted like the other drawings, saved
   with them.
7. The ring replaces Trend line, Price line and Clear drawings in a chart's small menu, which keeps Reset view and says
   "Drawing tools: middle-click the chart."

### Anthony's review of 1.14.0
8. **Room right**: 80, 120 or 160 px in Settings, 120 until one is picked; a value saved before (Anthony's 160) is kept
   (`LivePrefs.ROOMS_WS`, `roomSaved()`).
9. **Corner readout** on every chart: the bar countdown (Range: ticks left) and the ATR in one quiet readout at the plot's
   bottom right, moved up past the order labels and the VWAP's marker, a short form on a narrow plot; shown on small panels
   and with the header text off; gone from the header text. Engine: `setCorner(text, short)`, `corner()`, `util.cornerPlace`.
10. The change from the settlement left the chart headers (the Quote board has it).
12. **Say why a press does nothing**: with the chart not live for orders, a press on a working order, a leg or a planned
    line says so on the chart's note line, once per press: "Armed is off: arm to move or cancel orders.", after a dropped
    connection "Armed went off: ChartBridge reconnected. Arm to move or cancel orders.", on another instrument than the
    ticket's "The order ticket is on MNQ: switch it to NQ to move or cancel these orders." The ticket's window tells the
    others why Armed went off (its published state's `offWhy`). Notes only: nothing is sent, Flatten unaffected. Engine:
    `on('orderPressOff', { id })`; `ChartLive.mount`'s `trade` takes an optional `pressOff(root)`.

### Two-monitor setup (Anthony, images/67.webp)
13. **Compact order labels** (engine option `compactLabels`, a host's charts): "TGT 1", "STP 1", "BUY LMT 1", planned "SL -12t" /
    "TP +24t", the position "L1 +4.50 +$90", in 10px text in a 14 px box where the full label would end; the full label while
    the mouse is over it. The hit areas, the stacking and the x are the full label's (`orderHandles()` unchanged); the same
    colors. `util.orderLabelShort`, `util.positionShort`, `labelHover()`.
14. **New panels** (Add panel):
    - **Account**: a summary strip for the ticket's account (open P&L, today's realized from the fills, the day, trades
      today), then **Positions** (every instrument: qty, average, open P&L in points and dollars, and a Close that is the
      ticket's "Also open" Close, TradeCore `flattenHere(root)`, Armed or not, from the window it is clicked in),
      **Orders** (entries, legs, planned lines: instrument, side and type, qty, price, and an x that cancels an order of ANY
      instrument (Anthony): TradeCore's own cancel with its checks (Armed, the ticket's account, a working order) in the
      ticket's window, forwarded there from any other as the chart's x is; charts keep the ticket-instrument rule), **Fills** (today's, newest
      first, each flat-to-flat trade's P&L on the fill that went flat, "open" for one still open, "n/a" for one begun before
      today, never guessed; `WorkspaceCore.roundTrips`). The seam for an "Accounts" tab (the copier, after the cruise) is in
      the code only (Anthony: hidden until the copier exists). Nothing new is asked of ChartBridge.
    - **Quote board**: NQ, MNQ, ES, MES: last, change and % from the prior settlement (0.3.7; blank without), the session's
      high and low; read only, on the window's one feed per instrument.
    Both fit under the ticket at 1366, 1920 and 2560 px with nothing cut: narrow panels stack pairs of columns, a 2 x 1
    board shows the last, change and % (the rest in the row's tooltip); only the Account panel's rows scroll.
    **Anthony's ruling for 1.15.0** (charts and orders first): a trade only notes a price; the figures are written at most 4
    times a second, in one animation frame, only the cells that changed. The rows are built only when their set changes (an
    instrument, an order, a fill): a price never replaces a button (the orders review: a Close replaced between press and
    release lost 27 of 60 clicks).

### The 1.15.0 reviews
- **A moved press is never an order click**: after a drawing tool's first click, a Shift drag pans and sends nothing (it
  placed an order at the release point).
- **No blank on a reload of the line**: a panel switched to 1 hour or 15 minutes loads the instrument's deeper history; the
  other charts of it keep their bars, levels, profile, delta and order lines until the new history is in, then swap in one
  frame; a 4h, 1D or 1W chart keeps its bars while it asks `htf` again (a refusal then keeps them, "as last loaded").
- The feed sends `htf` as exactly `{ type, root, tf, id }` (`ChartFeed.htfOf`).
- A compact label that slides under a still mouse shows in full on the next frame.
- The disarmed note in a window without the ticket gives the ticket window's reason ("reconnected" or "dropped").
- A late `htfBar` with a closed bar's final values updates that bar.
- Anthony: no percent beside the bar's change in the workspace's headers (the single chart page as 1.14.0); "Realized" reads
  "Real." on a narrow Account panel.
- Text written only when it changes: the legend's fields (each, not every frame) and the tape's cells.
- The top bar's local delay shows its p95 beside the median; a host's chart (and the workspace's order connection, tapes and
  quotes) tries again at once after a drop, then backs off as before (the single chart page as 1.14.0).

### Also
- Day labels on a host's 4h and 1h charts no longer print over each other (engine option `spacedDays`: a label closer than
  70 px to the last one drawn keeps its divider, not its text; the 1.14.0 review's 1 hour overlap).
- `test/fake-bridge.mjs`: `--deep-history` (62 days of sample minutes, a subscribe's `days` honoured), `POST /test/htf?fail=`
  (htf refused with that reason), `/test/received` lists subscribes with their days and the flattens and cancels.
- `npm run perf:workspace -- --variant=panels`: the default layout with the Account panel and the Quote board.

### Tests
- `test/h1.test.js` (new): room presets, days per timeframe, the 4h, 1D and 1W times (against the fake's own formula
  over two months), `cornerPlace`, short labels, round trips (reversals, scaling, a part closed, a trade from before today),
  fills of the trading day, the quote math, the panels in a layout, the feed passing `htf`; the engine on a stand-in canvas:
  the Zone (click-click, drag, Escape, edges and corners, saved), a Shift click with each tool armed placing the order on a
  host's chart and drawing on the page (frozen), the press while editing is off told once per press, compact labels (the
  same hit areas, the full one on hover), the corner readout clear of a label and its short form.
- `npm run smoke:h1orders` (new, 13 checks, the orders review's probes): 60 of 60 human-speed presses on the Account panel's
  Close and on an x while prices move; a Shift drag after a Trend line's or Zone's first click sends and draws nothing; the x
  on an NQ order with the ticket on MNQ (disarmed: nothing; Armed: cancelled; from a window without the ticket: forwarded
  and cancelled); a panel switched to 1 hour leaves the armed 5 min chart's bars and order lines and the 4 hour chart's bars
  on screen in every frame; no percent in the headers; the reconnect reason in a window without the ticket.
- `test/h1.test.js` adds the review's three (24 in all): the Shift drag after a first click, a label sliding under a still
  mouse, `htfOf`; the first two fail on 98343d5.
- `npm run smoke:h1` (new, 65 checks): 4h, 1D and 1W against the fake (times, live, the 1D note, 4h VWAP from the minutes, a
  refusal and the ask 60 s later), ChartBridge 0.3.6 (the choices and the chart say so, nothing asked, no settlement), the
  30 day hour load and its time, the ring (centred, the browser's middle default prevented, one chart, the focus back, KEYS
  ON, a Shift+click with a tool armed sending the order and drawing nothing, a Zone, Escape, a click outside, an edge),
  the corner on every chart, a small one and with the header off, compact labels and hover, the Account panel (x disarmed:
  nothing sent and why; x armed: cancelled; Close disarmed from a window without the ticket; Fills' P&L), the Quote board
  against the fake's settlement, the disarmed note and the reconnect note; screenshots of two-monitor layouts at 1366x768,
  1920x1080 and 2560x1440 and crops of the labels, the Account panel, the Quote board, the corner and the ring.
- `smoke:noscroll`: Anthony's Main layout with the Account panel (each tab) and two Quote boards at three sizes, no figure
  cut, the ring at the middle and both corners of a chart, the bars picker with 4h, 1D and 1W.
- Expectations changed: `test/display.test.js` (120 px is a kept room value), `smoke:display` (the workspace's ATR read from the corner readout), `smoke:workspace` (the small menu is Reset view; the 1 hour title; an ES chart switched to 15 min makes one more subscribe for its 10 days), `test/workspace.test.js` (`d1` is a chart's
  bars now).

## 1.14.0 (2026-10-02): the display round

Page and engine only; works with ChartBridge 0.3.2 and newer, no recompile (`minChartBridge` stays 0.3.2). The Time and
Sales categories need ChartBridge 0.3.8 (`q`) and the change from the prior settlement 0.3.7 (`settlement`); with an
older one the tape colors by side and that readout stays blank. Nothing under `nt8/` changes, nor the order code
(`live/trade.js`, `live/order-ticket.js`, order drawing), the motion (the time constants, the live tick path,
`live/bar-builder.js`) or the signals' drawing. `ChartLive.mount` takes no new options. Anthony's list of 2026-10-01,
from using 1.12.0 live on HOME:

### 1. No scrolling, ever
- **Colors** in two columns (the colors on the left, the preset groups on the right, 560 px): it fits a 1366x768 screen
  whole. In the workspace's top bar it no longer scrolls sideways or cuts the Black swatch and the hex boxes (the top
  bar's `nowrap` reached into it; its popovers wrap their text now).
- **Settings** in the workspace in two columns (the charts and hotkeys; large prints, the PIN, the layout and the
  versions), 800 px; it fits at 1366x768.
- **The Indicators menu**: an open gear's settings sit in a column beside the list (the menu grows sideways, not down),
  and the menu is placed where it fits whole: below the order bar when it fits there (the Armed switch, the account
  and the position stay in view, as before), else below its button, else as high as it must. Only a menu taller than
  the window scrolls its list (none at 1366x768 with the defaults).
- **The workspace's popovers** (a chart's instrument and bars and its small menu, Add panel, the Time and Sales gear,
  Settings) open under their button when they fit, else moved up until they do, never with a scrollbar.
- `npm run smoke:noscroll` (new) opens every panel, menu, popover and dialog at 1366x768, 1920x1080 and 2560x1440, in the
  workspace and on `/single.html`, and fails on anything that would scroll or is cut (Time and Sales rows are the only
  intended scroll; text cut on purpose with an ellipsis and its tooltip is not counted), or off the screen.

### 2. Panels resize from any edge or corner
- A handle on every edge (7 px, 3 px of it in the gap between panels) and corner (14 px), snapped to whole cells as
  before; overlap still refused ("That place overlaps another panel: put back"). Quiet: nothing shows until the pointer
  is on one, then a 2 px accent line on that edge (an L at a corner), and its resize cursor stays while dragging; the
  bottom right corner keeps its grip lines. Moving stays on the header. `WorkspaceCore.snapResizeEdge`.

### 3. Time and Sales, NinjaTrader style (ChartBridge 0.3.8)
- Each trade's category from `q`: above the ask, at the ask, between, at the bid, below the bid, each with its own color
  (tokens `--tape-above` `#9CF5CB`, `--tape-ask` `#3DDC97`, `--tape-mid` `#9AA8B8`, `--tape-bid` `#FF5C7A`,
  `--tape-below` `#FFA3B4`: the house buy green and the tape's sell red at the quote, the brighter pair outside it, the
  quiet grey between). Editable in the tape's gear (a picker and a hex box each, Default colors), saved in this browser
  (`live-tape-colors-v1`) for every tape. A trade with no `q` (ChartBridge before 0.3.8, or no usable quote) colors by
  its side as before.
- **Big trades** (the large-print floor: NQ 50 / 25, ES 100 / 50, MNQ 100 / 50, MES 100 / 50, RTH / overnight): bold, the
  price and size brighter, on a tint of their color with a bar at the left edge. The floors are the bubbles' one
  setting (`live-tape-floors-v1`, read through `LivePrefs.largeFloors` and looked up by `ChartEngine.largeFloorAt`, the
  signals' own rule); the bubbles' Auto applies to the bubbles only (Anthony).
- `live/feed.js` keeps each trade's `q` with it (LiveLog), so a tape that joins later, or a replay, colors the trades it
  starts with the same; a backfill row keeps it in the 6th place as ChartBridge sends it.

### 4. Grid lines
- An option in Settings (Grid lines Off / On), **off by default**, for every chart and the single chart page
  (`live-settings-v2` `grid`). Off leaves the session dividers, the RTH shading and the delta pane's zero line.
  Engine: option `grid` (default on), `setGrid(on)`, `getGrid()`.

### 5. Chart display
- **Room right of price**: 80 px of empty space right of the last bar by default, the same on screen at every zoom (it
  was 8 bars, a few px zoomed out); None, 40, 80 or 160 px in Settings (`room`). Jump to live and End keep it; zooming
  while following keeps the live edge in place. Engine: option `room` (CSS px; none keeps `rightOffset` bars),
  `setRoom(px)`, `room()`.
- **Zoom to brackets**: the auto-fit price scale takes in every working order, the position's stop and target legs and
  the planned stop and target lines (1.13.0), so they are always on screen. It eases in with the existing 120 ms axis
  re-fit, never a snap; an order being dragged keeps the scale still under the pointer (it counts at its confirmed or
  asked price). Engine: option `fitOrders` (default on), `priceScale()`.
- **The VWAP no longer sizes the chart**: a VWAP far from price draws off the scale, and a marker at the plot's top or
  bottom right edge says where it is (a small triangle and "VWAP 25,512.25" in its color on the legend ground).
  Engine: `vwapMarker()`.
- **Readouts** in the legend (once a second, on the second; never on the tick path): **Bar 0:23**, the time left in the
  bar (Range bars: **Bar ▲3 ▼5t**, the ticks left up and down), and **ATR(14) 12.50**, NinjaTrader's ATR (period 14, the
  first 14 true ranges averaged then Wilder's smoothing) of the chart's own closed bars, on the legend's first line;
  **+0.42% vs settle**, the last price's change from the prior settlement (ChartBridge 0.3.7: hello's `settlement`
  and the `settlement` message; blank, never estimated, when there is none), beside the bar's change. In the
  workspace's compact legend the change from the settlement follows the bar's change, the bar time and ATR come last
  (shown when the panel has room). Engine: `lastBar()`, `atr(period)`; `util.fmtRemain`, `barRemain`, `atr`, `pctFrom`,
  `roomBars`, `fitRange`.

### 6. `/single.html` gets the workspace's cleanup
- One toolbar line (at 1366, 1920 and 2560 px): the instruments, Bars and the range size, Indicators and its chips (the
  workspace's 2-letter chips: VO VW LV FL; those that do not fit go behind a **+N** chip), a small **⋯** menu (Trend line, Price line, Clear
  drawings, Reset view), Colors, Settings.
- **Settings** hold the general controls: Glide, Range style, Grid lines, Room right, then the hotkeys, Change PIN and
  the versions.
- While Armed the chart is outlined in the workspace accent purple with the soft glow; the order bar stays deep red.
- The order bar, hotkeys and order behaviour are exactly 1.13.0's. A host's chart with its own toolbar (`ChartLive.mount`,
  The Desk) keeps its toolbar as it was.

### From Anthony at WORK (on 1.12.1)
- **Bubble size shows the order size.** The area follows the size against the floor: radius = 4.8 px x sqrt(size /
  floor), 4.8 px at the floor, 6.8 px at twice it, 9.6 at four times, 15.2 at ten times, 27 px at most (about 32 times).
  Before, the radius grew with the fourth root, so prints near the floor all looked the same small size. Fill, ring and
  alpha unchanged. `util.bubbleRadius`.
- **No numbers on the chart; the size on hover.** The size beside the larger bubbles is gone. With the mouse over a
  bubble (the topmost under the pointer, 3 px of slop) the chart's top legend line says "Bubble Buy 142 @ 31,120.25
  08:44:05.3", in the workspace's panels and on `/single.html`. The hit test runs on mouse moves only, on the bubbles as
  last drawn; the per-frame cost is unchanged. Engine: `on('bubble', { t, p, v, side, floor } | null)`, `bubbleHover()`,
  `bubbles()` (each bubble as last drawn, its size as drawn).
- **The high no longer runs into the legend** (the 5 min and 1 hour panels): the price scale keeps the legend's height
  and 8 px free at its top (8% when that is more; at most 45% of the plot), told again whenever the legend's height
  changes and eased with the 120 ms re-fit, never a snap; with zoom to brackets and the VWAP rule as above. The time axis
  is below the plot, so nothing changes at the bottom. Engine: option `fitTop`, `setFitTop(px)`; `util.fitRange` takes it.

### From Anthony live on 1.13.0: the header room, by itself, and Jump to live
- **Price never runs into the header** as it trends, without resizing or squashing by hand: the auto-fit counts the
  forming bar's real high and low (not only its eased candle), so the scale makes room before the candle gets there, and
  the room under the header is 8 px. A price scale zoomed or moved by hand stays as set while the price is inside it;
  once a new trade takes the forming bar within 12 px of the header (or the bottom) while following live, the auto-fit
  takes over again, eased with the same 120 ms re-fit. Going back to live (End, the icon, or scrolling back to the live
  edge) brings the auto-fit back too. The fit is the bars in view (and orders), so the candles are never squashed more
  than the move needs. The time constants are unchanged.
- **Jump to live is a small icon** (24 x 22 px, the same purple, a play-to-end glyph, tooltip "Jump to live (End)") at
  the top of the price scale instead of the pill over the plot, on both pages and in every panel. It shows only while
  not following live, sits clear of every tag in that column (the last price with its countdown, orders, the position,
  levels: it moves down below them when they are at the top, and the axis prices under it are not drawn), never over the
  plot, and takes no layout room. End still works.

### The NO STOP question's place (the coordinator, layout only)
- On `/single.html` it opens just under the legend, so the LIVE and ARMED pills stay in view; in the workspace it starts
  after the connection status (which stays in view) and ends before KEYS. Its rules are 1.13.0's: it takes no layout
  room, nothing resizes or scrolls, and Close, Flatten, Flatten all, KEYS, Cancel and Send stay uncovered
  (`smoke:noscroll` checks it at the three sizes, with screenshots). Its logic is unchanged.

### 7. Versions
- "chart 1.14.0 · ChartBridge 0.3.8" in the LIVE badge's tooltip (the workspace's top bar, the single chart page's LIVE
  pill) and in Settings (both pages).

### 8. The `smoke:orders` flake
- "a drag on order NT208 while it waits in a Cancel all" failed now and then. Root cause: the probe took the first order
  still queued, whose cancel goes out at the very next slot of the pace (1.1 s after the click), while the wait for the
  chart to settle takes 0.5 to over 1 s; when the cancel went first, ChartBridge removed the order before the drag,
  which then pressed on an empty chart (no note, the check failed). The probe now drags the order cancelled last (3.3 s
  after the click) and checks it is still queued right before the press. Nothing skipped; the page is unchanged.

### 9. The page's clock follows Windows clock fixes
- `nowMs` was `performance.timeOrigin + performance.now()`, fixed at page load, while ChartBridge re-anchors to the PC
  clock every 5 s: after Windows time sync stepped the clock the page showed a false "local -99 ms (PC clock behind)"
  until it reloaded (HOME). The page's clock (`LivePrefs.pageClock`, one per page) now compares itself with
  `Date.now()` every 5 s and re-anchors when off by more than 50 ms, as ChartBridge does. `now()` is still one addition
  (the tick path's cost is unchanged), and every user reads it: the local delay and the order ticket link's stamps
  (`TicketLink.browserNow`).

### From Anthony at WORK: bubble placement (59.png, 60.png)
- A bubble sat over a bar whose range did not hold its price, or one bar early. Cause: same-side prints at one price
  within the aggregation window were grouped across a bar change, and the group was placed by its first print's time
  while its price was the group's VWAP. Now a bar change closes the group (`LargePrints.add(t, p, v, side, barT)`), each
  group keeps its bar's start, and the chart places it by that bar. Range bar and minute boundaries and the "one bar
  early" case are in the test, which failed before the fix. Absorption and divergence unchanged.

### Batch 2 (Anthony, 2026-10-02)
- **A. Volume profile colors**: rows, value area rows and POC each a picker and hex box in the profile's gear (indicator
  colors `vpRow`, `vpValue`, `vpPoc`; an indicator preset saved before takes the defaults for the new two). Brighter
  rows outside the value area by default: `#19212C` (was `#141C26`), 7.5% toward the text color on other grounds (was
  7%). The value area is capped at 1.13.0's `#212C3B` (14%), so a bear candle over it keeps 1.99:1 on the default ground
  (Anthony's answer to the review); POC gold unchanged; he can still raise them in the gear. Measured on the default
  ground: bear 1.99:1 over the value area, 2.28:1 over the other rows; bull 4.70:1.
- **B. Levels**: the Initial Balance is part of Levels (its own indicator and IB chip retired; search "ib" finds Levels).
  Every line its own toggle in the Levels gear: PDH, PDL, Prior close, ONH, ONL, PD VAH, PD VAL, PD POC, IBH, IBL. The
  prior day's value area is named **PD VAH** / **PD VAL**, and its point of control **PD POC** is drawn (the value-area
  gold, a dash-dot 8/3/2/3 no other level uses). The IB's colors moved into the Levels gear. Saved choices carried over
  once per chart (`LivePrefs.migrateIb`): an IB shown means its two lines on in Levels (Levels off before: on now with
  only the IB lines, pinned if either was), an IB off or hidden its lines off; Recent and Restore name Levels.
- **C. Developing POC, VAH and VAL** of the profile on the chart, each a toggle in the profile's gear (dPOC, dVAH, dVAL,
  on by default with the profile): solid lines across the plot (the prior day's are dashed), the POC 1.5 px in its gold,
  the value area's edges 1 px in the secondary text color, named at the profile's left edge. From the profile's columns,
  which it keeps per version: nothing is walked per frame or per tick. Engine: `setProfileLines({ poc, vah, val })`,
  `getProfileLines()`.
- **D. Chips**: up to 10 pinned (was 6); a strip that does not fit puts the rest behind **+N**, which opens a small list
  of them, on both pages at 1366, 1920 and 2560 px; a host's own toolbar (`ChartLive.mount`) does the same once its
  one-letter chips do not fit either, and keeps room for every chip there can be (7 today). The +N button is not an
  `.ind-chip`.
- **E. VWAP hours** in the VWAP gear, per chart: **Full session (from 18:00 ET)**, the default and as before, or **RTH
  only (from 09:30 ET)**, from the 1-minute bars' typical prices, none outside 09:30 to 16:00 ET. Engine:
  `setVwapSource(fn)`, `util.rthVwap`, `util.vwapAt`.
- **F. Short header on small panels**: a workspace chart under 700 px wide or 400 px tall shows one quiet line (the name,
  bars, last price and change, the indicators' values); the bar's open, high, low and volume and a hovered bubble come on
  a second line only while the crosshair is over the chart (the scale does not move for it). Bigger panels keep the full
  header; `/single.html` always does. The room kept at the top follows the header's real height.
- **G. No numbers on the bubbles** anywhere (the size is on hover, above).
- **Header text toggle** (**Aa**, next to Indicators in each panel header and on `/single.html`): off hides the header
  text, even on hover, and the hovered bubble's text; the price scale takes the room back, eased with the 120 ms re-fit.
  On by default, saved per chart (`live-legend-v1`). `ChartLive.mount` returns `legendToggle`, `legendShown()` and
  `setLegendShown(on)`; the engine `getFitTop()`.

### From Anthony: a chip opens its settings
- **A chip click opens that indicator's settings** in a popover dropped from the chip, instead of switching it off: the
  gear's own card (Hours, toggles, numbers, colors and Default colors, exactly as in the menu), with an **on/off switch**
  at the top. Off hides the indicator and keeps the chip, so the same popover turns it back on; unpinning stays in the
  menu. A click outside, Escape or the chip again closes it, and the focus leaves it (as the order bar's `handBack`), so
  the hotkeys work at once; the workspace's KEYS reads OFF while it is open (the single chart page's hotkeys wait too).
  It never scrolls: fixed under the chip, flipped up or left near an edge, whole at 1366, 1920 and 2560 px. Both pages,
  the 2-letter chips, a host's own toolbar, and the chips behind "+N" (dropped from "+N").

### Review D2 fixes and Anthony's answers
- **Chip popovers never block the order bar or the ticket**: on `/single.html` the popover opens below the order bar
  (as the Indicators menu), in the workspace never over the ticket's panel. **Close and Flatten all always act** while any
  menu, popover or panel is open (their keys and buttons), also from a popover's box when the combo types nothing there
  (Ctrl, Alt or an F-key); Buy, Sell and B/E keys stay blocked there with the note, as before.
- **An order drag holds the price scale still**: no take-over, no auto-fit easing, no zoom-to-brackets re-fit while an
  order's line is dragged; the line stays under the pointer and the price sent is the price drawn; it eases on after the
  drop.
- **Ticket link**: every cross-window stamp and age check on `Date.now()` (the same in every window, also after a clock
  fix); `move()` counts its own waits for its 1.5 s deadline. `/single.html`'s last-seen price guard on
  `performance.now()`, as the workspace's.
- **The workspace's NO STOP strip** is one line at every width: the text shortens ("The MNQ order has no stop.", "MNQ:
  no stop.") before it would be cut; the whole text is in its tooltip; Cancel and Send always in view.
- **RTH-only VWAP** kept up to date bar by bar (`util.rthVwapUpdate`: the closed bars once, the forming bar again), not
  recomputed over every 1-minute bar each second.
- `--tape-big-lift` token for a big trade's lift (was a literal white).
- The 1h panel's overlapping day labels ("Tue 29", "Thu 1") come from code unchanged since main (the session-start labels
  are not spaced); not this branch's, left as is.
- The fake bridge's `weekProfile` serves a fixed set (the 5 weekday sessions before today), so its test passes at any
  hour (it failed 14:15Z to 15:45Z on every branch).
- **Profile contrast (Anthony)**: the value area capped at 1.13.0's (see A); rows outside it stay brighter.
- **Price scale lock (Anthony)**: a small padlock in the corner under the price axis (no layout room, no tag ever goes
  there), on both pages and every panel, saved per chart (`live-scale-lock-v1`), unlocked by default. Locked, a price zoom
  set by hand is kept as price moves (no take-over near the edge, none on scrolling back to the live edge; price may
  leave the view) until it is unlocked, End or Jump to live. Engine: option `lockButton`, `setScaleLock(on)`,
  `scaleLock()`, `on('scaleLock')`.
- **ATR period (Anthony)**: editable in Settings on both pages (a whole number 2 to 100, 14 by default), saved with the
  settings (`live-settings-v2` `atr`), every chart's readout follows.
- Tests: `smoke:dragfreeze` (new, the reviewer's probe: four events during a drag), `smoke:chippop` (every chip's popover
  at three sizes: Flatten, B/E, Cancel all, Buy, Sell, Armed and the ticket's buttons reachable; the Close and Flatten
  all keys act, also from a popover's box), `smoke:hotkeys` (Flatten all acts while Settings is open, Buy does not),
  `smoke:noscroll` (the NO STOP text not cut), `smoke:headroom` (the lock), `smoke:display` (the ATR period); unit tests
  for the ticket link's clock and deadline, the incremental VWAP, the lock, the ATR setting.

### Tests
- `test/display.test.js` (new): the room, the scale with orders and planned lines, the countdown, the ATR, the change
  from the settlement, the settings, the tape categories and colors, the floors, the feed carrying `q` and the
  settlement, the page clock, the edge resize, the bubble radius (1x, 2x, 4x, 10x, over the cap), the legend's
  room at the top, the bubble placement repro (range bar and minute boundaries, one bar early), the VWAP anchors (full
  session from 18:00 and RTH from 09:30, each resetting), the level toggles and `migrateIb` (through the store too) with
  an old indicator preset, the chip cap and the header toggle. `test/vp-draw.test.js`: the developing lines, each its own
  toggle, per profile version; the profile contrast guards moved to the brighter rows' measured values.
- `npm run smoke:display` (new): grid off by default and on from Settings, the room at any zoom and after End, zoom to
  brackets eased, planned lines and the VWAP in the engine, the readouts (Range too; a new and a missing settlement),
  the versions, the single chart page's layout and Armed outline, the tape by category (gear, Default colors, big
  trades, a tape that joins later) and by side with an older ChartBridge, edge and corner resize with an overlap refused,
  bubbles sized by the order and told in the legend on hover, the high below the legend on every chart,
  screenshots of both pages at 1366x768, 1920x1080 and 2560x1440 and close crops of the tape and the Colors panel.
  Batch 2: the Levels gear's ten toggles and PD POC, the developing lines and profile colors, VWAP RTH against its own
  computation, every chip pinned at three sizes on both pages, the short header and its hover line, no numbers drawn on a
  bubble, the header toggle on both pages (none on hover, the room back eased, saved per panel across a reload).
- `npm run smoke:noscroll` (new), above.
- `npm run smoke:headroom` (new): a fake-bridge trend of +60 points in 2 minutes on MNQ, watched on a big workspace
  panel (full header, its price scale squashed by hand after a first leg up) and a small one (the short header), then
  on `/single.html`: the last price, the forming high and every high in view stay at least 4 px below the header at
  every sample, the scale is never more than 1.1 times the fit of the bars in view, the auto-fit takes over by itself
  near the header; Jump to live as an icon at the top of the price scale, clear of the last price tag, no layout room,
  a click and End. `test/vp-draw.test.js`: the takeover (kept while the price is inside, on a trade near the header, on
  going back to live) and the icon (hidden while following, at the top of the price scale, below two order tags priced
  at the top).
- Selectors that follow the new layout: `smoke:live` (Range style and Glide in Settings, the drawing tools in the small
  menu, 2-letter chips on a phone), `smoke:pin` (Change PIN in Settings), `smoke:workspace` (the single chart page's
  Glide in Settings; the tape's colors by category or side), `smoke:ib` (the light toolbar read on Settings, the toolbar's
  `.btn`, since Reset view moved into the menu), `smoke:delta` (Home and End on the pane's divider: the ratio within
  0.001 of the limit, as the pane's whole pixels give it at the taller chart). `smoke:orders`: the drag probe above.
  `smoke:hotkeys` unchanged (Settings and the small menu stay on screen when the window is resized while open).
- Batch 2 in the older smokes: `smoke:live` (5 indicators on at first run, the IB in the Levels gear, the cap rule at 3),
  `smoke:ib` (IBH and IBL toggles in the Levels gear), `smoke:presets` (the IB colors in the Levels gear, the profile's
  row colors), `smoke:settings` (a 1.3 save: Levels on with only the IB lines), `smoke:delta` (the counts without the IB),
  `smoke:vp` (the hours switch read apart from the new toggles; the developing POC off while the POC bar's own pixels are
  measured, since its line runs through the bar), `smoke:workspace` (no IB chip; a small panel's legend is the short
  header) and `smoke:embed` (no IB chip; seven chips, the narrow pane's rest behind +N).
- `npm run smoke:chippop` (new): on both pages at 1366x768, 1920x1080 and 2560x1440 (and a 1000 px window for the flip): a
  chip opens its settings under it, whole on screen and not scrolling; an edit applies and is saved; the switch hides the
  indicator and keeps the chip, and shows it again; Escape, the chip again and a click outside close it with the focus
  back on the page; KEYS OFF while open and ON after; a chip behind "+N". The smokes that clicked a chip to hide or show
  now use its popover's switch: `smoke:live`, `smoke:orders`, `smoke:delta`, `smoke:embed`, `smoke:workspace`.
- `test/trade-sides.test.js` (ChartBridge 0.3.8's): the hub now keeps a trade's `q` (it said chart 1.12.0 read none);
  the chart, the bar builder and the order code still read no `q`.

## 1.13.0 (2026-10-02): planned stop and target lines, NO STOP, Armed in deep red

Page only; works with ChartBridge 0.3.2 and newer, no recompile (`minChartBridge` stays 0.3.2). The planned lines need
ChartBridge 0.3.8; with an older one there are none and the page works as 1.12.0 did. Nothing under `nt8/` changes,
nor `test/fake-orders.mjs` or `test/fake-bridge.mjs`. The engine gets planned lines and "+SL" / "+TP" cells.

### Planned stop and target on a resting entry (ChartBridge 0.3.8, Anthony's ATM rule)
- **Planned lines.** A working limit or stop entry whose `order` message carries `planned` shows its stop and target on
  every chart of its instrument (the workspace, every window, and `/single.html`), Armed or not: drawn like its legs
  but clearly planned (lighter, finely dashed), labelled "SL plan -12t" / "TP plan +24t", ticks from the fill. While
  the entry is dragged they move with it; after the drop they redraw from the price ChartBridge confirms.
- **Dragging a planned line** (Armed, with the leg drag's gates: connected, the account shown, not in a Cancel all)
  sends `plan` with the new distance, snapped to whole ticks, at least 1. The distance is the one the chart showed:
  measured from the entry price the chart draws, which is the moved price while a drag of the entry still waits for
  ChartBridge's answer (the engine's `orderMove` for a planned line carries it as `from`). A stop dragged to or past
  the entry (or a target) is refused on the page with a note, nothing sent, and the line goes back. Its x sends `null`
  (removed).
- **"+SL" / "+TP"** on the entry's label (while Armed, only for one that is missing) adds it at the bracket boxes'
  distance; with that box at 0 a note says to set it. No context menu.
- In the workspace a drag, x or "+SL" / "+TP" in a window without the ticket goes to the ticket's window, as other
  chart actions do (1.12.0), and is checked and sent there.
- `plan` counts as an order action (ChartBridge's 10 a second).

### Bracket limits (ChartBridge 0.3.7)
- **No 200-tick cap** on the bracket boxes and presets with ChartBridge 0.3.7 or newer: they take what ChartBridge
  takes (`maxBracketTicks`, no limit when `config.txt` does not set one). An older ChartBridge keeps the 200 cap.
- **A mistyped `maxTicksAway` or `maxBracketTicks`** (which ChartBridge reads as NO limit) is shown on `/single.html` as
  a warning that stays until dismissed, as the workspace already did. Any other ChartBridge `warn` shows there too.

### NO STOP (Anthony)
- A red **NO STOP** tag beside the bracket boxes while the stop is 0, on the ticket and `/single.html`.
- **The first order with no stop after each page load asks** "No stop: send anyway?" in the page (not the browser's
  dialog), with Send and Cancel; Cancel has the focus everywhere, so Enter never sends it (Escape is Cancel). It covers
  Buy MKT, Sell MKT, their hotkeys and chart clicks. After Send nothing asks again until the page is loaded again. An
  order that reduces the position never asks (it takes no bracket); Close, Flatten, Flatten all, B/E and cancels are
  never asked.
- **The question never blocks Close or Flatten.** It is a strip that takes no room and is never modal: over the top
  of the chart on `/single.html`, over the left part of the top bar (up to KEYS) in the workspace. Nothing resizes or
  scrolls when it shows, and it covers no order control. The Flatten button, the ticket's Close, the top bar's Flatten
  all and the Close and Flatten all keys work while it is open: they act at once and close it, its order not sent. A
  Close, Flatten or Flatten all in any window closes the question in every window for that instrument (every
  instrument for Flatten all).
- **An answer is for what was asked.** Armed going off, another instrument or account, or the ticket moving or being
  released closes the question; a Send is checked against the instrument, the account and the arming it was asked in
  and otherwise sends nothing, with a note. The ticket's window refuses an answer from another window given before
  its last Close or Flatten of that instrument (a late message), and is not told "Send" by it.
- **A reversal is asked as an entry** (long 1, Sell 3 opens short 2): with the stop at 0 it asks. The bracket rule is
  as in 1.12.0: an order that reduces or reverses the position goes with no bracket, so the opening part of a reversal
  has no stop whatever the bracket boxes say.
- **In the workspace the question shows in the window Anthony clicked or pressed the key in.** The ticket's window
  tells the others its stop and whether it was answered; a window forwarding an order with no stop asks first and
  forwards it with the answer and the instrument it asked about; the ticket's window refuses it ("Not sent: the order
  ticket is on NQ now, not MNQ.") if the ticket moved on meanwhile, and is not told "Send" by it. A Buy or Sell key
  forwarded names its instrument the same way. The ticket's window never asks for another window. One Send in any window counts for
  the ticket's window until it is loaded again (a ticket moved to a window not yet asked asks there once more).

### Armed in deep red (Anthony: "we need more of that in the layout")
- The Armed switch, the ticket's outline while Armed, `/single.html`'s order bar outline and the ARMED badge use the
  house crimson (`--crimson` `#9F1239` with the logo's light ink, the outline `--crimson-word`). No new colors. The
  charts stay purple with the soft glow while Armed, in the workspace and now on `/single.html` too (Anthony: only the
  order bar is deep red; the workspace accent `#7B5CFF`). Contrast: the ink on crimson 6.7:1, the
  outline 4.5:1 on the bar (3:1 needed).

### The position readout (Anthony), on the ticket and `/single.html` (shared code)
- One line: a small **LONG 4** / **SHORT 2** tag in the side's color, the average price, and the open P&L, dollars
  first and largest, then points. Flat: just "Flat".
- One quiet protection line, "Stop 4/4 · Target 4/4"; a gap in plain words, "NO STOP on 1", in the loss red of the
  NO STOP tag (more than the position stays in the warning color).
- The last fill in the dim text color, one line. The ticket's notes keep their own one-line slot and fade; a "Filled"
  note no longer repeats the last fill. Labels in the sans face, prices in tabular figures; nothing changes width as
  the numbers move.

### Tests
- `npm run smoke:plan` (new): the planned lines, an entry drag carrying them, a planned-line drag (`plan` with the
  ticks), x and "+TP", a wrong-side drag refused, a disarmed drag sending nothing, an older ChartBridge (the page
  strips `planned` from its messages: the fake always sends it), the 200 cap kept for 0.3.6 and lifted for 0.3.8, the
  config warning staying, NO STOP and its one question on both pages (Flatten and Close never asked, the question in
  the clicking window), deep red Armed, purple workspace borders, and screenshots at 1920x1080.
- `npm run smoke:nostop` (new, the F2 review's probes): with the question open, the Close and Flatten all keys, the
  Flatten button, the ticket's Close and the top bar's Flatten all send at once on both pages and in a forwarding
  window; the question covers no control and nothing resizes or scrolls (the ticket at 1366x768, 1920x1080 and
  2560x1440); Cancel has the focus (Enter sends nothing); a reversal is asked; Armed off, another instrument and Armed
  again, or a Close in the other window drops the question; an answer that reaches the ticket's window after a Close
  (the drop missed) is refused.
- `smoke:plan` also drags a planned stop while the entry's move waits for its answer (the change held back in the
  page) and checks the ticks sent are the chart's.
- `test/plan.test.js` (new): the tick math and the drag rules (with `from`), the 200 cap by version, the protection
  line, reversals.
- Expectations changed: `smoke:orders`, `smoke:hotkeys`, `smoke:workspace`, `smoke:pin`, `smoke:live-first` and
  `smoke:presets` answer Send to the one NO STOP question (they place orders with no stop); `smoke:orders` reads the
  new protection line ("NO STOP on 1" in the loss red); `smoke:plan` no longer expects a key to do nothing while the
  question is open.

## 1.12.1 (2026-10-02): Signals: absorption bars, divergence arrows, large-order bubbles

Page and engine only (the engine, `live/live.js`, `live/live.css`, `live/workspace.js`); works with ChartBridge 0.3.2 and
newer, no recompile (the signals need the trade sides of 0.3.4 and newer), no new page file. Run `nt8\install.ps1` again
after pulling (the PC updater installs it by itself; the open pages say "Update ready: reload when flat").
Anthony's two NinjaScript indicators ported from the files he sent (`FROM_WORK_2026-10-01_LargeAbsorber.cs`, class
AbsorptionTradeCombo, and `FROM_WORK_2026-10-01_DeltaD.cs`, class DeltaDivergenceSignal v1.0), with his rulings of
2026-10-01. Every signal counts from the page's opening only, from the
trades ChartBridge sides (an unknown side is left out). The motion, the live tick path, the bar builder, the candle and
volume drawing order and the order code are unchanged; a trade costs O(1) more and a bar close one short step.

- **Absorption bars** (Indicators, new "Signals" group; no chip, never counted toward the strip): a large trade, a volume
  spike and a rejection close on one bar, the large trade's side matching. Painted at the close only, the whole candle in
  a toned cyan (bullish) or warm yellow (bearish) with a crisp 1 px outline in a brighter shade; an outline only while the
  bar forms with the three holding (it goes when they stop; NinjaTrader paints mid-bar and never un-paints). No line, no
  label. **A deliberate difference from Anthony's NinjaTrader script** (his ruling 2026-10-02): a large print on a bar's
  first tick counts for that bar. In the script OnBarUpdate resets the bar's tracking on its first tick, which can drop a
  large print that came on that very tick; here the bar's tracking is reset first and then the print is taken. LookbackPeriod 20, VolumeMultiplier 1.8, RejectionZone 0.35 and AggregationWindowMs 500 per instrument and
  chart type, in its gear (`live-signals-v1`); TickTolerance 0 as the file. The large trade's floor is the large-print
  floor.
- **Divergence arrows** in the delta pane only (its gear: Show divergences, off by default, per pane; SwingLookback 5,
  MinBarsBetweenSwings 3, MinDivergencePct 0.10): on the pane's own cumulative delta, at bar close. A hollow arrow from the
  close of the bar that beats the previous swing while the delta does not; solid when that bar is confirmed as the swing;
  gone when a later bar takes its high (low) first. Cyan below a bullish swing, yellow above a bearish one.
- **Large-order bubbles** (Volume group, chip BB / B): same side prints within 100 ms added up, from the floor; circles at
  the trade price on its bar, the area growing with the square root of the size (6 px radius at the floor, 24 px at
  most), in the bull and bear colors as they read on the ground, see-through over the candles with a crisp ring; the
  size beside the larger ones. Floors RTH 09:30 to 16:15 ET / overnight: NQ 50 / 25, ES 100 / 50, MNQ 100 / 50, MES 100
  / 50, the same key as the workspace's Time and Sales floors (`live-tape-floors-v1`), editable in the gear and in the
  workspace's Settings; Auto per instrument: the session's top 1% of group sizes.
- **Colors** (CHART_STYLE): `--sig-bull` `#38DCE8`, `--sig-bull-line` `#9CF1F7`, `--sig-bear` `#F3D84A`,
  `--sig-bear-line` `#FFEC8F`, set in the Absorption bars gear and kept by indicator presets (a preset saved before takes
  the defaults, so none is lost). On other grounds they move as candle bodies and lines do.
- Engine: `ChartEngine.Absorption`, `LargePrints`, `DeltaDivergence`, `absorptionAt`, `largeFloorAt`, the layers
  `absorption`, `bubbles`, `divergence`, `chart.setSignals()` and `chart.barToX(i)`. `ChartLive.mount`'s
  `setIndicatorOption('delta', 'div', 'on')` (live/EMBED.md).
- Tests: `test/signals.test.js` (the rules on hand-built bars and trades); `npm run smoke:signals` replays a scripted tape
  (`test/signals-scene.mjs`, the fake bridge's `--scene=signals`, sample data) on MNQ Range 40 in regular hours on the
  single chart page and in the workspace, with pixel checks of the toned colors and screenshots.
- A rebuild (another bar type or size, a setting changed, a reconnect) replays the page's own live trades in slices; on
  range bars each trade goes to the bar it made by its order in the store (as the delta pane, `RangeReplay`), so the
  rebuilt chart paints exactly the bars live trading painted. The chart's frame allocates nothing for the signals.
- `live/COMPAT.json`: page 1.12.1, minChartBridge 0.3.2 (unchanged).

## ChartBridge 0.3.8 (2026-10-02): stop and target in ticks from the fill (the ATM rule), Time and Sales category

ChartBridge (nt8/) and the PC updater only; the page and the engine are unchanged (chart 1.12.0 works against it as it
is: it already sends `bracket` in ticks and ignores the new keys). **Needs a recompile:** while flat and with no resting
orders if you can, run `update-pc.ps1 -InstallChartBridge` (README: Keep this PC up to date) or `nt8\install.ps1`, then
compile in NinjaTrader (F5). Entries still resting at the recompile are handled as below.

### The rule change (Anthony): a resting entry's stop and target are ticks from the fill again
- **0.3.7's planned PRICES are gone.** A limit or stop entry's stop and target are distances in ticks from its
  ACTUAL fill, like a NinjaTrader ATM: every fill increment gets its legs at the fill price plus or minus those ticks
  (better fill, better legs; slippage moves them with it). They travel with the entry when it is dragged, and moving
  the entry onto or past where its stop or target would be is never refused. Market entries are unchanged.
- **The market exit** at a fill now happens only when a trade in the last 2 seconds went through the stop level
  (a fresh trade, never an estimate); otherwise the stop goes in as usual.
- **Protocol** (`nt8/PROTOCOL.md`, "Planned stop and target on a resting entry (0.3.8)"): `order` keeps `bracket` in
  ticks; `stopPrice` and `targetPrice` are no longer accepted, and the price checks went with them. `plan` is
  `{type, cid?, id, stopTicks?, targetTicks?}`: a whole number of 1 or more sets a distance, `null` removes it, a key
  left out is unchanged, at least one is needed; strict, rate-limited, the same gates as `change` (and
  `maxBracketTicks` when set). A bracket on a reducing order is still refused. `order` messages for a working resting
  entry carry `"planned": {"stopTicks", "targetTicks"}` (null for none).
- **Kept from 0.3.7, now in ticks:** the plan-versus-fill race check under the fill path's lock; the ticks in the
  order name (`CB#1a2b3c4d atm s8 t16`) and `planned_brackets.txt` (`<tag> ticks <stop> <target> <saved>`); file I/O
  off NinjaTrader's thread and outside every lock; fills found by the 2 second check left to that path; recovery that
  never guesses (a missing record uses the name's ticks, with an alarm). The remembered sent price of a move (0.3.7,
  P9) is removed: plans no longer depend on the entry's price.
- **No legs from an estimated price (review P3, P13).** After a recompile, an increment that follows contracts handled
  with no legs is priced from NinjaTrader's executions of the entry; when they cannot give the price, no legs are
  placed and an error alarm says NO STOP and to set it in NinjaTrader (0.3.7 placed legs from an estimate, and could
  put a stop above the market and exit at market by mistake).
- **Entries placed before 0.3.8 and still resting:** a 0.3.6 entry (`s8 t16`, already ticks) is recovered as it is,
  and `plan` now accepts it. A 0.3.7 entry (`plan s<price> t<price>`) is converted once, at recovery, to the ticks it
  shows now from the entry's current price (a price on the wrong side is no stop or no target), written to the file,
  with a `status` `warn` to the pages naming them; when its stop was on the wrong side, an error alarm that it has NO
  STOP, at the conversion and again at its fill (review P10).
- **The empty `planned_brackets.txt` seen on HOME.** In 0.3.7 a failed write (an antivirus such as Norton holding the
  file just written) was only logged, so an earlier empty write could stay as the file, and a failed read at start
  was followed by rewrites from memory that dropped the lines not read. Now: writes are tried again a few times,
  raise an alarm when they still fail and are retried every 2 seconds until they succeed ("saved again"); a read is
  tried again for a few seconds and, if it still fails, the file is never rewritten that run (with an alarm); and
  every 2 seconds each working resting entry with a bracket is checked to have its line.

### Settlement dating (Anthony)
- A value stamped from a session's close (17:00 ET) until the next session's settlement time is that session's. The
  snapshot NinjaTrader gives at a first start in the evening (HOME, 20:43 ET on 2026-10-01) is now that day's
  settlement; a morning start dates it the day before, a weekend one Friday.
- A value equal to the stored value of the day before is never used, whatever its stamp (NinjaTrader can still hold
  the day before's value; a blank is safer than a wrong change). With nothing stored for the day before, a value
  stamped from the close on is the day's, and one stamped between 16:00 and the 17:00 close waits. Settlement updates
  are handled one at a time in arrival order (one task each could take them out of order).

### Time and Sales category (`q`)
- Every live `tick` carries `q`: 2 above the ask, 1 at the ask, 0 between, -1 at the bid, -2 below the bid, from the
  same quote the side tagger uses (no request added, no string made per trade); no field when unknown. A served-window
  trade ChartBridge saw live with a quote is `[t, p, v, null, null, q]`; trades from NinjaTrader's answer, tables and
  files stay `[t, p, v]` (unknown, never guessed). Chart 1.12.0 ignores both. `/diag` counts trades by category.

### PC updater (`nt8/update-pc.ps1`)
- The delete of `staged.tmp\files.zip` is tried again for about 5 seconds (Norton held it: "Access to the path is
  denied").
- A fetch that fails because the network is not up yet (the run at sign-in) is tried again every 10 seconds for up
  to 2 minutes; then the run ends quietly (`offline`, logged as INFO, not a STOP) and the next run tries again.
  Other fetch failures stop as before. A command refused meanwhile (`-InstallChartBridge`, say) says the other run is
  waiting for the network and to try again in about 2 minutes. The scheduled task runs the pinned copy: this applies
  after `update-pc.ps1 register` or `-InstallChartBridge`.

### Checks
- `npm run check:orders`: OrdersHarness (the 0.3.8 ATM checks and the planned_brackets.txt faults), DataHarness
  (settlement dating: evening, morning, Saturday and Sunday first starts), SidesHarness (`q`, and a flood probe:
  OnMarketData cost unchanged within noise). `test/pc-updater.tests.ps1` (the fetch wait, the held zip),
  `test/trade-sides.test.js` (1.12.0 ignores `q`), the fakes (`test/fake-orders.mjs`, `test/fake-bridge.mjs`
  with `--no-q`) and the source guards.

## 1.12.0 (2026-10-01): the workspace and its order ticket

Page only; works with ChartBridge 0.3.2 and newer, no recompile. Run `nt8\install.ps1` again after pulling (the PC
updater installs it by itself at sign-in and at 17:05 ET, and the open pages say "Update ready: reload when flat").
Under `nt8/` only the page install changes, no C#: `nt8/install-files.json` gets six new `www` entries
(`single.html`, `feed.js`, `workspace.js`, `workspace.css`, `trade.js`, `ticket-link.js`), and `nt8/update-pc.ps1`
writes them in a new order (the engine, the libraries and `trade.js`, `live.js`, then `workspace.js`, the pages, and
`index.html` last). The scheduled task runs a pinned copy of the updater: the new order applies after Anthony runs
`update-pc.ps1 register` again from the clone; until then a page loaded during an install fetches `trade.js` and
`ticket-link.js` itself if the older page did not load them, or says to reload. The engine only gets its version number. The single chart page (`/single.html`) keeps its order bar and hotkeys
exactly as in 1.11.0 (the same functions now live in `live/trade.js`; `smoke:orders` and `smoke:hotkeys` unchanged
and green), with the hotkey changes listed last.

### The order ticket (E2b)
- **The order ticket panel** (Anthony 2026-10-01) replaces the placeholder: instrument (the roots ChartBridge serves),
  account, Armed, Qty (1 to 9, the cap beside it), the bracket presets (the same list as the single chart page) with
  the stop and target in ticks or points, Buy MKT, Sell MKT, B/E, **Close** (this instrument: the single chart page's
  Flatten), Cancel all, and the position, its P&L, the stop and target cover and the last fill of its instrument, as
  the order bar shows them. It is not tied to a chart. A notes line under it says what was sent or why not.
- **One order path.** The order bar's logic moved out of `live.js` into `live/trade.js` (TradeCore) unchanged; the
  ticket and the single chart page call the very same functions with the same checks, repeat guard and pacing.
  `smoke:workspace` runs one sequence on `/single.html` and on the ticket and compares the messages sent.
- **Every chart on the ticket's instrument takes orders while Armed**, in any window: the 1.10.0 mouse rules (Shift +
  left click buys, Shift + right click and Ctrl + left click sell, Ctrl and Shift together send nothing), dragging a
  working order or a bracket leg, the x to cancel. Charts on other instruments are display only for orders. Every
  chart shows the working orders, position and fills of its own instrument on the ticket's account, Armed or not.
- **The Armed border** on each chart that is live for orders (Anthony): the accent purple with a soft, static glow.
- **Switching the ticket's instrument** with a position or orders still open on the old one is allowed: Armed goes
  off, and the ticket shows "Also open: MNQ +2" (or "MNQ 1 order") with its own Close. The old instrument's charts keep
  showing the position and orders and stop taking order clicks.
- **One ticket across windows** (same PC, same browser; `live/ticket-link.js`). The window holding the browser's lock
  for the ticket (Web Locks) has it; the others show "Ticket is in the other window" with Move the ticket here. Adding
  a ticket while another window has it asks "Move the ticket here?"; on yes the other window's ticket becomes the
  placeholder, and Armed is off after every move. A window that opens or reloads with the ticket in its layout takes
  it by itself when no other window has it (Anthony), Armed off; a window that finds another holding it never asks.
  When the ticket's window closes, no other window takes it ("Use the ticket here" there). Two windows opening, or
  adding it, at the same moment: the browser gives the lock to exactly one. Only the ticket's window arms and sends Buy, Sell, B/E,
  chart clicks, drags and cancels; another window's chart click or drag on the ticket's instrument is passed to it
  (BroadcastChannel) and acted on there with the same checks. A click goes as the limit or stop its own chart saw;
  the ticket's window sends it only when its own recent price (10 s, as the single chart page) says the same, else
  nothing is sent and the note says why. ChartBridge's refusal of an order sent for another window's click shows in
  that window too. If the ticket's window does not answer within 300 ms the clicking window says "The order ticket's
  window did not answer: nothing was sent." (and the ticket's window never acts on it later).
  A browser without Web Locks gets no ticket rather than one that could be in two windows.
- **Hotkeys work in every window.** Buy MKT, Sell MKT and B/E go to the ticket's window (the same note if it does not
  answer); **Close and Flatten all are sent from the window they are pressed in**, on its own ChartBridge connection,
  on the ticket's account and instrument. Every window keeps the ticket's instrument and account as the ticket's window
  says them; with no ticket anywhere, Close is for the last ticket's instrument on the default account (the last one
  picked on this PC). KEYS's tooltip names what Close and Flatten all would act on.
- **Flatten all in each window's top bar** (Anthony 2026-10-01): every instrument with a position or a working order
  on the ticket's account, from that window, Armed or not (connected and signed in), paced as the Flatten all hotkey.
- **KEYS ON / KEYS OFF** in each window's top bar: ON when a key pressed now would fire a hotkey there (the window has
  the focus, no box, select, menu or dialog has it). The focus comes back to the page after every pick in the ticket
  (its selects, a step of the stop or target spinner, its buttons), so KEYS is ON again at once.
- **Each window has its own order connection** (signed in with the PIN like the single chart page; it subscribes to
  nothing). ChartBridge's order errors ("the position may have NO STOP") show under the top bar until dismissed, as do
  cancels and Flattens that were not sent. The title starts with ARMED in the ticket's window while it is Armed.
- **Default layout**: the ticket takes rows 1 to 3 and Time and Sales rows 4 to 6, so the whole ticket shows at
  1366x768 (Time and Sales gives up a row). Layouts saved before keep their sizes; Settings, Reset gets the new one.
- `ChartLive.mount` option `trade` (live/EMBED.md): a host's chart hands its order clicks, drags and x to the host and
  shows what `setTrade` gives it; the chart itself still sends only subscribe and ping. `ChartLive.hotkeyHandler`.

### Hotkeys (the 1.11.0 review), on both pages
- **More refused as keys**: Ctrl+Shift+C, Ctrl+O, Ctrl+U, Ctrl+G, Ctrl+K, Ctrl+E, Ctrl+Shift+B, Ctrl+Shift+O,
  Alt+Shift+I and F4 (with any modifiers). One saved before is cleaned away on the next load.
- **Flatten all keeps every instrument it sent**: refusals for the rate (more than 10 order actions a second) are
  matched to the newest Flattens and each refused one is sent again 1.1 s later, the note naming them all (1.11.0 kept
  only the last). The Flatten button and Close keep the 1.11.0 rule and notes.
- **A Close or Flatten all key pressed while a box has the focus** says "Hotkey ignored: a box has the focus." instead
  of nothing (nothing is sent; the box keeps the key).

### The workspace (E2a)
- **The workspace is ChartBridge's main page**: `http://localhost:8765/` (`live/index.html`) opens it (the default
  layout, `?layout=` as before). The single chart page moved unchanged to `/single.html` (`live/single.html`): its order
  bar, hotkeys and everything else as in 1.11.0. The "Update ready: reload when flat" notice shows in the workspace's top
  bar too.
- **One connection per instrument per window** (`live/feed.js`, ChartFeed): every chart and tape showing an instrument
  takes its trades from one WebSocket and one subscribe, parsed once (E1 opened a socket per panel). A panel added later
  joins the instrument's load and gets the trades since from the window's own record (no new subscribe, nothing else
  reloads); a panel that needs more (Range bars on an instrument loaded for minutes) makes one new subscribe for what
  every panel there needs. A connection with no panel left closes.
- **Slim chart headers** (Anthony): handle, instrument and bars (a click opens a small picker: instruments, bars, the
  range size), the chart's Indicators button, a small menu (Trend line, Price line, Clear drawings, Reset view) and the
  x. The chart's pinned indicators show next to Indicators as 2-letter chips (VO Volume bars, VW VWAP, LV Levels, IB
  Initial balance, VP Volume profile, CD Cumulative delta, FL Fills; one click shows or hides, as the toolbar's chips);
  those that do not fit go behind a "+N" chip that opens a small list. The header never wraps or scrolls. The charts' own
  toolbars and status lines are not shown: one status line for the window sits in the top bar (the worst feed and local
  delay over the instruments, each one's in its tooltip, and the frame rate). A chart's own notes (loading, the Range
  bars start, the IB and profile notes, ChartBridge's messages; warnings in their colour) show in one faint line at the
  bottom of that chart, only while there is one. The panel legends are at most 2 lines: no source and version line, no
  LIVE pill (the top bar has it), no bar time; the close and change first (`compact: true`). The single chart page
  keeps its full legend and status line.
- **Settings holds everything general**: Glide and Range style (every chart, and the single chart page), the trading
  hotkeys (the 1.11.0 Settings, acting on the order ticket), the large-print floors, Change PIN, the
  layout reset. **Colors** sit in the top bar and color every chart at once.
- **Settings shared with the single chart page**: the workspace keeps everything under the same keys (no prefix), so
  colors, color presets, indicator colors, Glide, Range style, bracket presets, Qty and hotkeys are the same on both
  pages. Each chart keeps its own instrument, bars and range size in the layout (never in the single chart page's
  settings) and its own indicators and drawings under its panel id.
- **Default layout** (12 x 6): MNQ Range 40 (cols 1 to 7, rows 1 to 4), MNQ 1 hour under it (rows 5 to 6; daily bars
  come with ChartBridge 0.3.7), NQ 5 min and ES 1 min (cols 8 to 10), the order ticket (cols 11 to 12, rows 1 to 3)
  and Time and Sales (rows 4 to 6). No execution chart (Anthony's redesign: the order ticket replaces it).
- `ChartLive.mount` options for a host (live/EMBED.md): `feed`, `view`, `onView`, `toolbar: false`, `compact`, `onColors`, and
  `setView`, `refreshSettings`, `refreshColors`, `stats`, `indicators`, `chips`, `colors` on the returned object. Without them a mounted
  chart and the single chart page behave exactly as before.
- The updater writes the workspace's script after `live.js` and the pages last (`index.html` very last).

## ChartBridge 0.3.7 (2026-10-01): planned stop and target prices, settlement, 4h, 1D and 1W bars, the weekly profile

ChartBridge (nt8/) only; the page and the engine are unchanged (chart 1.11.0 works against it as it is: it ignores the
new keys and messages; the page side of `plan`, settlement, the higher timeframes and the weekly profile comes later).
**Needs a recompile:** while flat and with no resting orders, run `update-pc.ps1 -InstallChartBridge` (README: Keep this
PC up to date) or `nt8\install.ps1`, then compile in NinjaTrader (F5). An entry placed by 0.3.6 and still resting at the
recompile keeps its tick bracket (below).

### Order side (Anthony's rulings of 2026-10-01)
- **No 200-tick limits.** A limit or stop price may be any distance from the last price, and bracket ticks any whole
  number of 0 or more. Every other gate stays (tick grid, last price under 300 seconds old, stops and limits on the
  right side of the market, the cap, the rate, strict messages, accounts, the token). Optional limits in `config.txt`:
  `maxTicksAway = 400` and `maxBracketTicks = 300` (absent means no limit; a value that is not a whole number of 1 or
  more is ignored with a line in the Output window); when set, the `trading` message names them. Order names take any
  number of digits (`CB#1a2b3c4d s1200 t2400` recovers after a recompile). A bracket that would put a leg at or below
  zero is refused.
- **A resting entry's stop and target are prices.** A limit or stop entry's planned stop and target are prices, where
  Anthony sees them: every fill increment's legs go there at any fill price (better on a gap, worse on slippage), not
  at a tick distance from the fill. Today's page still sends `bracket` in ticks: for a limit or stop entry ChartBridge
  turns it into prices once, at placement, from the entry's own price. A market entry keeps ticks from its fill. A
  planned stop that has already traded at the fill (a fresh trade, or the fill itself, at or through it) takes the
  market exit path with its alarm; a planned target already reached goes in as a limit through the market (it fills
  at once at the target or better) with a `status` `warn`.
- **Moving a resting entry leaves its planned stop and target where they are**; a move to or past its own planned
  stop or target is refused with a plain reason.
- **New `plan` message**: add, move or remove a resting entry's planned stop and target before the fill
  (`{"type":"plan","id":"o5","stopPrice":24975.5}`, `"targetPrice":null` removes). Checked against the entry's price
  (wrong side and off-grid refused), counted in the 10 actions a second, the same gates as `change`. After a part
  fill it applies to the contracts still to fill; legs already working move with `change`, as B/E does. `order`
  also takes `stopPrice` and `targetPrice` (prices) instead of `bracket` on a limit or stop entry. Every `order`
  message for such an entry carries `"planned": {"stop": ..., "target": ...}` (pages before 0.3.7 ignore it).
- **Survives a recompile or a restart**: the planned prices are in the entry's name at placement and in
  `planned_brackets.txt` in ChartBridge's folder (every change; removed when the entry is done). A recovered entry
  whose record is missing uses the prices in its name (as placed), never a guess, with an alarm at recovery and at
  the fill.
- **Review fixes (same draft).** A `plan` is set in memory with the check that no reported fill waits, before
  the file is written; a plan racing a fill NinjaTrader has reported is refused, saying how many contracts get the
  old prices (and NO STOP alarmed when there was none); a failed save keeps the plan, with an alarm. A plan is
  checked against a move still waiting for NinjaTrader too. After a recompile an estimated increment price never
  triggers the market exit (only a fresh trade does). planned_brackets.txt is read on a pool thread before the
  accounts are watched and written outside every lock; NinjaTrader's thread only reads memory, and legs wait
  (never guessed) until the file has been read. A `bracket` object on `plan`, `change` or `cancel` is refused
  (still ignored on `flatten`). A mistyped `maxTicksAway`/`maxBracketTicks` is also told to the pages. The check
  harness reads the Output window under its lock (SidesHarness flake).
- **Entries placed by 0.3.6 and still resting at the recompile** keep their tick bracket (ticks from each fill, as
  they were placed); `plan` refuses them (cancel and place again to get prices).
- Checks: `npm run check:orders` (OrdersHarness, the 0.3.7 section), `test/fake-orders.mjs` and `test/fake-bridge.mjs`
  speak the new keys (`--max-ticks-away`, `--max-bracket-ticks`), `test/fake-bridge.test.js`, the source guards in
  `test/nt8-source.test.js`. `test/orders-smoke.mjs` starts the fake bridge with `--max-ticks-away=200` for its
  refusal check.

- **Release fixes (re-review and final review).** A fill an order event reported on a resting entry before
  `planned_brackets.txt` was read gets its legs the moment the file has been read (the full increment, as its event
  would have). One the 2 second check found first (it filled while ChartBridge was stopped) is left to that check,
  which legs only what the listed position still holds, so never a flat account (final review P8). If the file is
  still not read about 3 s after the 2 second check first sees such a fill, the pages get an alarm naming the entry
  with no legs. The price a move sent is forgotten on any change error or refusal, on an update at that price, when
  the entry is done, and when a pending change state was seen and then left; an older update outside a pending state
  does not drop it (final review P9). A `plan` sent before the file is read is not called "could not be saved": the
  write waits for the read. The `maxTicksAway`/`maxBracketTicks` warning goes only to a page that signed in.

### Data side
- **Prior settlement.** The settlement of the session before the current one (sessions 18:00 to 17:00 ET), from
  NinjaTrader's own settlement for each served contract (`MarketData.Settlement` at subscription, and every Settlement
  update). Each value is dated with the session it settles from NinjaTrader's stamp; one stamped inside a later session is
  not used (null, never a guess). Today's settlement, in after the close, becomes the prior at 18:00 (over a weekend,
  Friday's from Sunday 18:00; across a CME holiday, the last session's). In `hello` per instrument (`settlement`,
  `settlementDate`), and `{"type":"settlement","root","p","date"}` to every page when the prior changes. The last two dated
  values per root are kept in `settlements.txt` with their contract (a line for another contract, as after a roll, is
  ignored), read and written off NinjaTrader's thread, so a restart in the evening still knows the prior. `/diag` `settlements`.
- **4h, 1D and 1W bars on request.** `{"type":"htf","root","tf","id"}` (strict). NinjaTrader's own 240-minute, day and week
  bars, 300 by count, through the gate last (only with no chart loading, no window or backfill out or queued, no minute
  chart's last trades out); not answered in 15 s (Anthony), it is given up with the reason, frees the gate, and is asked
  again no sooner than 60 s later. A page waits on a request once, answers are formatted once and outside the locks the
  live trades take, and `htfBar` goes only to pages that have the bars. Kept per root and timeframe: a second
  page or a reload is served from memory; asked again on a later trading day or after a feed drop. The forming bar follows
  the live trades ChartBridge already has (no request per trade); a page that asked gets `htfBar` at most once a second
  while it changes. Bars are start-stamped (4h from the 18:00 ET open; 1D on the trading day; 1W on its Monday).
- **Weekly volume profile on request.** `{"type":"weekProfile","root","id"}` (strict): the last 5 finished sessions' volume
  at price from the session tables, never a NinjaTrader request. Each finished table is now also kept as
  `profile-<ROOT>-<date>.txt` (14 days) so a restart still has the week; a session with no table is listed as missing, a
  table that is not whole says so. One answer per page at a time, cached per root while the tables are the same.
- **The old by-date tick load is removed** (replaced by the served window in 0.3.5): its request, the Bid and Ask history
  (`quoteHours`), the quote wait and their `/diag` fields (`sides.lastLoad`, `quotesOutstanding`, `seams.tickToAheadMin`,
  `tickRetriedEndingNow`), and the backfill's side join that only it used (`ClassifyBackfill`, `QuoteSeries`,
  `ContinueTickRule`, `BackfillSides`). A `quoteHours` line in `config.txt` is now noted once and does nothing. Live
  trades keep their sides as before.
- **Review follow-ups.** The gate's stop edges (lf7 N1 to N3): a request dropped at a stop answers its waiting pages and a
  start clears what it left, a timeout after the stop never marks the gate stuck again, and a stop is checked right before
  a taken request is sent (a request that still slips out in the last instructions has its answer dropped uncopied). `MarketClosedNow` knows the CME holidays by the page's own rules
  (lf7 N4: no session on New Year's Day, Good Friday and Christmas; the 13:00 halt on other NYSE holidays and 13:15 on
  early closes). Daily bars (bars1): a queued message older than 40 days is dropped, a session The Desk refused is not
  asked again after a restart either (`refused_bars.txt`, N1), and the queue files are read on the bars thread, not
  NinjaTrader's (N7). The updater (`update-pc.ps1 -InstallChartBridge`, N2) takes out an add-on file the previous install
  had and the new commit no longer lists (a revert of daily bars, say), inside the same all-or-nothing copy, and records
  each install's file list.
- **Release fixes (data review nits).** weekProfile requests that come while one is answered are folded per root (a
  request for another root is never lost; the latest id of each). A page ends with the right prior settlement: after
  its `hello`, a root whose prior changed while the hello was built (settlements.txt read just after a start, or a new
  value) gets `settlement` to that page. `settlements.txt` that cannot be read is not rewritten from memory that run,
  and lines for roots not configured now are kept. A failed higher-timeframe request says when it can be asked again
  ("it can be asked again in 60 s (from ... ET)"), and a date-only settlement stamp seen before that day's settlement
  time says so, not "inside a later session".
- Unchanged from the reviews, still open: bars1 N3 (`contract.<ROOT>` applies to every catch-up session), N4 (two README
  wording points), N5 (Stop can block up to 500 ms in the worst case), N6 (a minute chart's last trades can go beside a bars
  request); lf7 N4's other points (the "failed once" text after an unstuck, `feedDown` set by any connection, tails not
  gated: Anthony's call).

## 1.11.0 (2026-10-01): trading hotkeys

Page only; works with ChartBridge 0.3.2 and newer, no recompile. Run `nt8\install.ps1` again after pulling. Nothing
under `nt8/` changes, and the engine only gets its version number. What Buy MKT, Sell MKT, B/E and Cancel all do when
clicked is unchanged; Flatten now works while disarmed (below).
- **Flatten works while not Armed** (Anthony 2026-10-01: Flatten is never blocked): the Flatten button, the Close
  hotkey and Flatten all. The Flatten button no longer dims while disarmed. Only the Armed check is dropped for them: trading on, connected, signed in, an order account
  and the picker showing it are still checked, with the repeat guard and the pacing. Buy, Sell, B/E, Shift+click,
  Ctrl+click and Cancel all still need Armed (buttons, clicks and hotkeys).
- **Settings, with a Hotkeys section** (Anthony 2026-10-01). A Settings button in the toolbar (the trading page only)
  opens a panel with one row per action: **Buy MKT**, **Sell MKT**, **B/E**, **Close** and **Flatten all**. No action
  has a key until Anthony gives it one: click the box, press the keys (it shows them, like `Alt+B`), or Clear. Saved
  in this browser (`live-hotkeys-v1`, under the page's storage prefix), cleaned on read, kept on reload.
- **Each hotkey calls what its button calls**, with the same checks, repeat guard and notes: Buy MKT and Sell MKT
  (the account, Qty and bracket shown), B/E (paced, all its checks), and Close is the Flatten button (this account and
  instrument). **Flatten all** sends one Flatten (the same send as the button's) for every instrument with a position
  or a working order on the order account, whatever instrument is shown; within ChartBridge's 10 order actions a
  second, the rest paced as B/E is. Buy MKT, Sell MKT and B/E need Armed, as their buttons do; Close and
  Flatten all work while disarmed, as the Flatten button now does. A refused press says why ("Armed is off: nothing
  was sent.", "B/E: no open position ...").
- **The focus comes back** after a pick in an order bar select (account, Qty, bracket preset) or the t / pt toggle,
  and Enter in a bracket box commits it and leaves the box, so a hotkey works at once.
- **Refused as keys**, with the reason shown and nothing saved: what the browser or Windows keeps for itself (Ctrl+W,
  Ctrl+T, Ctrl+N, Ctrl+Shift+T, Ctrl+Tab, Ctrl+R, F5, Ctrl+L, Ctrl+P, Ctrl+S, Ctrl+F, Ctrl+H, Ctrl+J, Ctrl+D, Ctrl+Q,
  Ctrl+Shift+N, Ctrl+Shift+I, Ctrl+Shift+J, Ctrl+Shift+Delete, F1, F3, F6, F7, F11, F12, Alt+F4, Alt+Tab, Alt+Left,
  Alt+Right, Alt+Home, Alt+D, Alt+E, Alt+F, Escape, Tab, any Windows key combo; also Ctrl+Shift+W, Ctrl+Shift+R,
  Ctrl+Shift+Q, Ctrl+F4, Ctrl+0 to Ctrl+9 and F10), the chart's own keys with any modifiers (A, + and =, -, End, the
  arrows, Delete, Backspace; / without Ctrl or Alt), a modifier alone, keys that are not a letter, digit, F-key, numpad
  or punctuation key (Space, Enter, Page Up and the like), and a combo another action has.
- **Never by accident**: no hotkey fires while the focus is in a box, a select or an editable element, while a menu
  or Settings is open, or on a held key's repeats; one that fires calls preventDefault so the browser does not act on
  it too. A mounted read-only chart has no Settings and ignores the keys entirely. The handler is one function
  (`hotkeyHandler`) so a page with several charts can give it to its execution chart.

## 1.10.0 (2026-10-01): order bar essentials

Page only; works with ChartBridge 0.3.2 and newer, no recompile. Run `nt8\install.ps1` again after pulling. Nothing
under `nt8/` changes, and the engine only gets its version number. Flatten, Cancel all, Armed, dragging orders and the
order checks work as before.
- **Bracket presets.** A select before the stop and target boxes: Custom, 1:1, 1:1.5, 1:2, your saved presets, Save
  current... and Delete. A ratio sets the target to round(stop x ratio) and keeps it linked: change the stop and the
  target follows. Typing the target (or changing a saved preset's numbers) makes it Custom. Save current... asks for
  a short name (1 to 24 characters, "12/24t" by default); up to 12 presets, saved in ticks in this browser
  (`live-bracket-presets-v1`), cleaned on read. The pick is remembered per instrument and survives a reload. A ratio
  above the 200-tick cap is capped there, with a note (ChartBridge 0.3.6 still takes at most 200).
- **Ticks or points.** A small t / pt toggle shows and types the stop and target in ticks or points (points are ticks
  x 0.25 on NQ, MNQ, ES and MES). Points round to the nearest tick when you press Enter or leave the box. Stored in
  ticks always.
- **Qty is a select, 1 to 9.** The choices over the instrument's cap are off, never hidden, and the cap shows beside
  it ("max 5"). The last qty is remembered per instrument. The page's own qty check and ChartBridge's gates are
  unchanged: a remembered qty over a lower cap stays picked and is refused with the reason.
- **B/E**, next to Flatten (needs Armed). On only with a position on this account and instrument and a ChartBridge
  stop working on it. One click moves each ChartBridge stop leg to break-even: the average price on the tick grid,
  rounded toward safety (long up to the next tick, short down). Only when the last price is past that price on the
  profitable side; otherwise nothing is sent and the note says "Price is not past break-even yet; the stop stays."
  Stops placed in NinjaTrader are never touched, and the note says so. A stop already at break-even or past it is
  left as it is.
- **Shift+click by mouse button.** Shift + left click buys at the price, Shift + right click sells, and Ctrl + left
  click sells too. Limit or stop by the last price, as before. Ctrl and Shift together send nothing. The Buy / Sell
  toggle is gone from the order bar. Hold Shift to see the buy, with what a right click would sell.
- The order bar stays on one line at 1440 and 1920 px. On a phone the Armed switch keeps its armed width, so arming
  never rewraps the bar.
- **B/E in paced chunks** (Anthony 2026-10-01: "send in paced chunks"). One click always finishes: as many changes go
  at once as ChartBridge's 10 a second allows, the rest as soon as it allows. Before each later chunk the page must
  still be Armed, connected and signed in, with the last price still past break-even; a leg no longer a working
  ChartBridge stop behind break-even is skipped. A note says what was sent and what was not. A click while a run is
  under way sends nothing.
- **No browser menu anywhere on the chart** on the trading page (Anthony 2026-10-01): the plot, the price and time
  axes and the delta pane. The toolbar, the order bar and the menus keep it. What every click does is unchanged.

## 1.9.0 (2026-09-30): color presets, indicator colors in their gears, the top bar matches every ground

Page and engine only; works with ChartBridge 0.3.2 and newer, no recompile. Run `nt8\install.ps1` again after pulling.
The Desk gets it with the new `live/live.js`, `live/live.css` and `src/chart-engine.js`. With the default colors the
chart and the page draw exactly as 1.7.0 (every element's computed style outside the Colors panel is the same, off and
Armed); the order bar's controls, places and actions are unchanged (only its colors on a ground other than the
default). No file under `nt8/`, `live/order-ticket.js`, `live/pin.js` or the order tests changes.
- **Named presets, two groups** (Anthony: "Bar colors and chart color should be a preset. Indicator colors should have
  their own preset group"). The Colors panel gets **Chart presets** (bull, bear and the background) and **Indicator
  presets** (every indicator color). Save the colors in use under a name (Enter or Save; a name already used, in any
  case, is replaced and the button says Replace), pick one to apply it, rename it (the pencil; Enter keeps, Escape
  cancels) and delete it (the x, a second click confirms). The one matching the colors in use shows as pressed. Up to 24
  per group, names up to 40 characters. The built-in presets (Carolina, Mint, House, the four grounds) stay as they were.
- **A chart preset can remember one indicator preset** (Anthony: link the groups). The chart group's save row has
  **Indicator colors: None / <each indicator preset>**, set at first to the indicator preset holding the colors in use,
  else None. The chart preset keeps that preset's id, and picking it applies both. A save never makes or changes an
  indicator preset; a re-save sets the link only as the select says; a full group refuses only its own save, and a
  refused save writes nothing (the panel lists the store again). An indicator preset deleted since is ignored: the
  chart preset still works, no message. A link to one deleted while the panel was open refuses the save with a message.
- **One small store for the presets:** `LivePrefs.localPresetStore(storage)` (`list`, `save`, `rename`, `remove`, each
  returning a promise, and `shared`), in this browser today (`live-color-presets-v1`, per storage prefix, read fresh on
  every call so two windows do not undo each other). A store shared by every PC plugs in as `ChartLive.mount`'s
  `presetStore` option once Anthony chooses one (live/EMBED.md); the panel's foot says where presets are kept.
  Damaged or blocked storage lists nothing and refuses to save with a plain message; nothing throws. The page cleans
  every list a store hands back (presets of a bad shape, a bad color or no name are left out), as a shared store will
  hand over what another PC wrote.
- **Indicator colors in each indicator's gear** (the brief: editable in that indicator's own settings): a
  picker and a hex box per color, and Default colors. VWAP (line), Levels (prior day high and low, overnight, value area,
  prior close), Initial balance (high, low), Volume profile (point of control). Applied at once to the chart, without
  rebuilding anything from the bars; shared by the charts of one storage prefix (`live-indicator-colors-v1`). The VWAP
  picker moves out of the Colors panel into the VWAP gear; a VWAP color saved before 1.9.0 is copied into the
  indicator colors once, on page start, so a ground changed first no longer loses it (review R1). On a ground other
  than the default the chosen colors move to read as the house ones do. The IB high stays the brighter with any
  colors (Anthony), on the default ground too: a high picked darker than its low is drawn the brighter
  (`ibPair`). The volume bars, the delta pane and the fills get no colors of their own (Anthony).
- **Reset to default in the Colors panel no longer resets the VWAP color:** the VWAP is in its gear now, whose own
  Default colors resets it.
- **The top bar matches every ground** (Anthony: "white chart, white top bar", then "the top bar matches every
  ground"). The toolbar, menus, status line and now the order bar take their colors from `chromeColors` on every
  ground but the default: Black gives a black top bar, Blue-grey a blue-grey one (the house dark chrome lifted by the
  same steps over the ground), a light ground the 1.5.3 light chrome (unchanged there). On a mid ground, where black
  or white text reads under 9:1, the chrome's ground is the chart's lightened or darkened just enough for 9:1
  (`#808080` gives `#AAAAAA`). Buy and Sell keep a tint of the house green and red with their text in the same hue at
  4.5:1 (over the bar and over the Armed bar), Armed the chrome's amber at 4.5:1. On the default ground it is exactly
  the 1.5.2 bar. This reverses the 1.5.3 rule "the order bar never changes with the ground" (review 2, B1), at
  Anthony's request.
- **Dimmed controls as strong as on the house bar on every ground** (review R2). Disarmed (Buy, Sell, Flatten, Cancel
  all at 0.45) and trading off (every control at 0.4) faded further on a light bar (disarmed Buy 1.93:1 on white
  against 2.85:1 on the house bar). `chromeColors` now raises the two opacities (`--obar-off`, `--obar-disabled`) in
  0.05 steps until every dimmed control reads at least as on the house bar: 0.75 and 0.65 on Light, 0.5 and 0.45 on
  Black. Worked out once per ground change.
- **Engine:** `levelLines(lv, colors)` and `ibLines(ib, colors)` take optional colors over `LEVEL_COLORS`
  (`levelColors`); `chromeColors` gives colors on every ground but the default and adds `--buy`, `--sell` (with
  `-edge`, `-tint`, `-hover`), `--warn-tint`, `--obar-off` and `--obar-disabled`; `util.CHROME_LIGHT` is gone (no
  longer a rule); `util.ibPair`, `util.obarDims`, `util.fadedContrast` and `util.OBAR_DIM` are new; `mountThemePanel`
  takes `vwap: false`, `note`, and returns `slot` and `isOpen()`. On the live page the Colors panel scrolls when taller
  than the window (live.css, so other hosts of the engine keep their panel as it was).
- **Tests:** `test/presets.test.js` (the store, its refusals, damaged storage, prefixes, indicator colors and their
  migration with a ground changed first, level and IB colors, linked presets and full groups (review 2 S1, S2), every text of the order bar at 4.5:1
  and every dimmed control at least as on the house bar across review 1's 21 grounds, the greys and 600 random
  grounds), `test/theme.test.js` (the chrome on every ground, the IB high the brighter with any colors) and
  `npm run smoke:presets` (the panel, every preset action, linked presets, a chart save making no indicator preset, a
  refused save writing nothing and a full indicator group keeping a link, a linked preset deleted, the old VWAP after a ground
  change and a reload, the top bar on the four grounds and custom ones, an in-page contrast sweep of the 21 grounds in
  four states, the light order bar and its Buy MKT and Flatten, the gears, a second window, a reload). `smoke:ib` now
  checks the bar is unchanged on the default ground and takes the chrome's ground on every other; `smoke:embed` sets
  pane B's VWAP in its gear.

## ChartBridge 0.3.6 (2026-10-01): daily 1-minute bars to The Desk

ChartBridge (nt8/) only, on top of 0.3.5: the page, the engine and the chart version (1.8.0) are unchanged. Ships with
0.3.5 as one install. **Needs a recompile:** while flat, run `update-pc.ps1 -InstallChartBridge` (README: Keep this PC
up to date) or `nt8\install.ps1`; both copy the new `ChartBridgeBars.cs` too (it is listed in `nt8/install-files.json`;
`install.ps1` itself is unchanged), then compile in NinjaTrader (F5). **Off** until `bars = on` is in `config.txt`.
- **What it sends** (contract v1, approved by Anthony 2026-09-30): after each session closes (17:00 New York time, plus
  5 minutes), if NinjaTrader's price feed is connected, every finished 1-minute bar of that session (18:00 the day before
  to 17:00; the Sunday evening counts as Monday) for NQ, MNQ, ES and MES, from NinjaTrader's own data, to The Desk's
  `POST /api/bars`. One message per contract per session: the front month the chart uses (or `contract.<ROOT>`), plus
  any other contract of that root with fills that session. Each bar is `[t, o, h, l, c, v]`, `t` its open in UTC
  milliseconds (NinjaTrader stamps a bar at its close; ChartBridge takes a minute off), sorted, one per minute,
  `complete: true`. Only market data and the PC name (`pc`, default the Windows computer name) leave the PC.
- **Catch-up:** at the start (2 minutes in, and only once the gate below is idle) any of the last 5 sessions The Desk
  has not taken yet is sent, so the first run also delivers the day before. Weekends and the template's full holidays
  are skipped. A session NinjaTrader has no bars for (or that fails) is asked 3 times, 15 minutes apart, then not
  until the next start: nothing is looped on.
- **Never beside the chart's data work:** each bars request goes to NinjaTrader through 0.3.5's gate, last of all. It
  is queued only when the gate is idle (not stopped or stuck, no Range window or session backfill out or queued, no
  backfill still to come or due again, no minute chart's last trades out, no page loading), so nothing piles up there;
  otherwise it waits and `/diag` says what for. A window or backfill asked while a bars request is out waits behind it,
  as behind any request (one contract's minutes, about a second). A bars request NinjaTrader does not answer in 60 s
  frees the gate (Anthony: the chart never waits on bars), unlike a window or a backfill, which keep 0.3.5's stuck
  rule; a window may then go while NinjaTrader still works on it (accepted), and its late answer is not used. In
  regular trading hours (09:30 to 16:15 ET) it asks for nothing, except the catch-up after a start. Nothing on the order
  lane; the order files are byte for byte those of main.
- **Stop** (F5, closing NinjaTrader): nothing more is asked of NinjaTrader or posted to The Desk. The worker leaves any
  wait at once, a post in flight is aborted (the message stays queued), an answer that comes later is not copied, and
  Stop waits 250 ms for the worker, as the gate's Stop does.
- **Like fills:** messages wait in `pending_bars.jsonl` until The Desk takes them (10 s per request, retried every 10 s);
  ones The Desk calls malformed (400, 422) are set aside in `rejected_bars.jsonl`; `sent_bars.txt` records what was
  taken. The Desk stores by (contract, minute), so a resend is harmless.
- **`/diag`:** a `bars` section (`enabled`, `state`, `waitingForGate`, `lastSent` per contract, `waiting`, `setAside`,
  `gaveUp`, `lastRequest`, `lastError`), and the gate shows `barsQueued`.
- **Settings:** `bars = on`, `barsRoots = NQ, MNQ, ES, MES`, `pc = HOME`.
- **Checks:** `nt8/check/BarsHarness.cs` runs inside `npm run check:orders` (Mono, 112 checks): the session rules, then
  the failure scenarios through the real gate with a stand-in Desk (S1 off by default, S2 one session including both
  daylight saving changes and a Sunday open, S3 The Desk unreachable, S4 catch-up, S5 never beside a window or backfill
  and a stuck gate, S6 a stop during a request and during a post, S7 contracts per root, S8 `/diag`, RTH). A real
  post to The Desk (its `POST /api/bars` from a local run) stored the rows, refused bad input with a 400 and refused
  the tunnel's headers with a 403. `test/nt8-bars.test.js` guards the source in CI.

## 1.8.0 and ChartBridge 0.3.5 (2026-09-30): a light Range chart, an exact volume profile

Page, bar builder, fake bridge and ChartBridge; the engine only changes its version. **Needs a recompile:** run
`nt8\install.ps1` again (it copies `ChartBridge.cs` and the page files), then compile in NinjaTrader (F5). Why: on WORK
(2026-09-30 RTH) each Range page load pulled 16 to 17 hours of MNQ trades (2.8 to 2.96 million, 33 to 72 s) plus 0.3.4's
quote history, NinjaTrader showed 8.5 to 10.9 s "high latency" stalls across all its windows while Anthony was in a trade,
and pages that reconnected ran the heavy load again. Anthony's rules: the Range chart only needs the last 2 hours at open
and its bars then stay all day; the volume profile must be exact from 18:00 ET; delta runs live from page open (its own
PR); nothing about trades or range bars kept past the session; don't over engineer. Chart 1.8.0 because the delta pane's
branch claims 1.7.0. The quote requests themselves go with ChartBridge 0.3.4.1 (`quoteHours`, branch hotfix-no-quotes),
merged in here from main (quoteHours exactly as 0.3.4.1 defines it: default 0; a served window and the session backfill
never ask for quotes).
- **The served window** (nt8/PROTOCOL.md, Served window and session table): ChartBridge's `hello` lists
  `features: ["liveFirst", "profile"]`; a Range or seconds chart then subscribes with `liveFirst` and gets the last
  `rangeHours` of trades (config.txt, default 2), asked of NinjaTrader **by count** (a request by date returns whole
  trading days), sized from the live trade rate and asked once more, larger (two asks at most), when the answer does not reach back
  far enough. ChartBridge keeps that window, extended by every live trade, in memory for the session: a reload, a second
  page or a view switch gets its trades from there, from the same first trade, and NinjaTrader is not asked again. Dropped
  at the next 18:00 ET session; never written to disk.
- **The served windows and the session backfills go to NinjaTrader one at a time** (review 2 B1, B2): windows first, a
  window's second ask ahead of any backfill (review 3 S-D); a session backfill only with nothing else out (no window, no
  other backfill, no minute chart's last-trades request). A minute chart's last-trades request (20,000 by count, made since
  0.3.3) is not queued behind them, as before: it can go beside a window or another minute chart's, and is skipped (the
  forming minute as NinjaTrader sent it) while a backfill is out (review 4 S3). A window request is shared by every load of
  that instrument that comes while it is out, kept whatever load is current, asked at most twice (the second time larger),
  and after a failure not asked again for 60 s. When over 500,000 live trades come while it is out, its loads go live at
  once with no trades and a note, nothing more is held for it, and the next load asks again (review 4 B2). Every tick
  subscribe gets the served window, with or without `liveFirst` (a 1.6.x page, The Desk's relay): 0.3.5 never runs 0.3.4's
  by-date tick load (review 2 S6).
- **One unanswered request** (review 3 X1, review 4 B1, S1, S2, S4): a window or a backfill NinjaTrader does not answer in
  time (120 s, 5 min) is given up for its pages but stays outstanding, so ChartBridge asks for no tick history (no window,
  no backfill, no minute chart's last trades) until NinjaTrader answers it (the late answer is dropped uncopied) or
  restarts. Nothing waits on it: a Range or seconds load, queued or new, gets the served window from memory when there is
  one (with its gap, if a feed drop left one; the gap is asked again only when the ask can go out), else goes live at once
  with no trades and says NinjaTrader has not answered an earlier request; its live trades are not held. Queued backfills
  say they wait (the profile and VWAP notes, `/diag` state "waiting: ..."), not "building", a queued retry too, and run as
  usual once it answers, a retry with its "failed once" state back (review 5 S1). An answer and the time limit are decided
  once (Interlocked), so an answer at the limit never leaves it stuck (a late answer that comes while the time limit is
  being acted on frees the gate once it is marked stuck, not before: review 5's race2 probe caught one run in 36 left
  stuck for good); an answer that claimed it at the limit has 30 s more
  to finish its copy, then it is treated as unanswered (one Output line, `gate.stuck` set) until the copy ends (review 5 N2).
  `/diag` `gate.stuck` and `stuckSinceUtcMs`; only the request that made it stuck frees it (review 6 N1). Stopping
  ChartBridge clears it and the instruments' tables and marks the gate stopped until the next start (review 6 S1): after
  it no tick request goes to NinjaTrader (nothing is queued, no worker starts, no minute chart's last trades are asked, a
  second ask is not made), an answer that comes later is dropped uncopied, and any backfill retry still to come is
  cancelled with its timer (a failure answered after the stop schedules none). So no timer of the gate outlives the stop.
  The gate's worker has its own thread (review 6 N2); its waits end at the stop, and Stop, on NinjaTrader's thread, waits
  for it at most 250 ms (review 6 S2). A worker still inside a NinjaTrader call by then ends when that call returns and
  sends nothing more (one Output line says so). Review 5 N6: one harness run in 12 exited with code 1 after ALL PASSED,
  when Mono's timer thread was aborted at exit; the harness now waits 5 s for the worker before it exits.
- **The session table:** per instrument, the session's volume at each price per half hour of New York time, fed by the live
  trades. Whole when ChartBridge and the feed were up before 18:00, however late the first trade (review 3 S-A). When
  ChartBridge starts after 18:00 (NinjaTrader started, or the add-on recompiled), and only then, ONE backfill of the session
  per instrument in `profileRoots` (config, default MNQ, NQ, ES, MES, in that order whatever order their first trades come
  in): once the feed has been up a minute and no page is loading (review 3 S-E), one at a time,
  once per session, never for a page load, never while the market is closed. It asks by date from 18:00; NinjaTrader's help
  says a by-date request covers whole days from midnight, so the answer also holds the previous day's hours before 18:00,
  which are copied and then left out. On NinjaTrader's callback thread only the copy (timed, `/diag` `callbackMs`); the rest
  on a worker, joined to the live trades by the 0.3.3 seam. On an error or an empty answer it is asked once more after 60 s,
  then given up with a note; at most 500,000 live trades are kept for it, none once it fails or times out (review 2 S1). At
  18:00 a new table starts; the finished one is kept (one small file per instrument, `profile-MNQ.txt`, not used when over 4
  days old) for the weekend's "last session" profile and a later weekly profile. A trade more than 2 minutes off the clock
  never opens a session (review 2 S7).
- **A feed drop** (review 2 S2): when a price feed goes from Connected to anything else, or a market data reset arrives, while
  the market is open, the table is not whole for the rest of the session ("Volume profile missing trades: the data
  connection was down at HH:MM ET"), the served window keeps the gap and is asked again at a load at most once in 10
  minutes (review 3 S-G), and live pages get the profile again. A drop while the market is closed marks nothing, and the page
  shows a drop only inside the trading its profile counts (review 3 S-B). Range and seconds views keep their VWAP (the
  table's sums plus the page's trades) and say what it misses; with no table from 18:00 they say why there is none (review
  3 S-C). A feed down across 18:00 with ChartBridge running: the table counts from the first trade and says so, no backfill.
- **No formatting under the market data lock** (review 2 S4): the `profile` message, the saved file and its read are made
  from copies with no lock held.
- **The `profile` message:** the table before `ready` (exactly up to the page's last trade), again when the backfill makes
  it whole. The page's volume profile is its rows plus every trade after them, on Range and minute views alike: equal to
  the profile of every trade of the session (Session and RTH). While the backfill is to come the profile says "Volume
  profile building, from HH:MM ET"; with none (not in `profileRoots`, or it failed) "Volume profile since HH:MM ET".
- **With 1.6.1's kept profile** (merged from main): the profile is built from ChartBridge's table when the page's own trades
  are not of a later session; an RTH profile with nothing of today's RTH yet is kept from the table's `last` (the finished
  session), so a minute view overnight or on a weekend shows the last session exactly with no tick history. 1.6.1's order
  account check is kept; 1.8.0 drops only its "Still loading" block (orders and Flatten work during any load).
- **With 1.7.0's delta pane** (merged from main): the served window's trades carry no side, so the pane counts live trades
  from the page's open, as it does with 0.3.4.1's default; a window with no sides does not read as an old ChartBridge (the
  first live trade says whether sides come). A reconnect or a view switch served from ChartBridge's memory is a later load
  of the same instrument: the pane's count and its "missed N s" carry on. Its range-bar replay starts where the window's
  range bars are built from (the window's first trade).
- **Range bars start where they match** (docs/RANGE_BARS.md, Served window): the page draws range bars only from the first
  bar proven to be NinjaTrader's own (`RangeSync`: a session start, or a swing of more than the range each way), never
  offset bars before it; a quiet window shows none, with a note, until one is proven. A window that starts with its
  session's first trade is proven from it (the table says no trade of the session came before). Once drawn, bars stay all
  day: over 2.5 million trades the page drops only earlier sessions' trades (`trimCount`). Seconds bars start at the first
  whole bar.
- **VWAP** of range and seconds bars starts from the table (its price times volume less the page's trades, in whole
  ticks): the VWAP of every trade from 18:00. None while the table builds.
- **HEAD requests** (WORK W17): `HEAD /` and a HEAD for any page file got a 500 and a "request failed" line in the Output
  window (ChartBridge wrote the body, which HttpListener refuses on a HEAD reply). Now the same status, Content-Type and
  Content-Length as GET, and no body.
- **Orders keep working during any load:** order actions no longer wait for a view's load; a price order (click to place)
  needs a known last price (the last seen for the instrument is kept across loads), market orders and Flatten never wait.
  The order path itself is unchanged (`ChartBridgeOrders.cs`, `ChartBridgePin.cs`, `live/order-ticket.js`, `live/pin.js`,
  `install.ps1`, the fake bridge's order handling).
- **Gone** from the live-first branch's first design: the older history pulled after `ready` (`more`, `olderTicks`,
  `recentTicks`, the fill join and its harness cases, the 1-minute stand-ins, the reload button, the 120 hour tick cap,
  `quotes: false`, the quote start of review 1).
- **Old bridges and relays:** ChartBridge 0.3.4 and older get the subscribe of 1.6.0 and its full load. A 1.6.x page and
  The Desk's relay (which passes no `features` and drops `profile`) get the served window from 0.3.5, with their own
  profile note; The Desk gets the exact profile once its relay passes both and it vendors chart 1.8.0.
- **`/diag`:** `books` (per instrument: the table, the last one, the backfill with its state, time from the ask, time on
  NinjaTrader's thread and trade count, the served window and its request, the live trade rate; then the gate,
  `profileRoots` and `backfillTotalMs`) and `windows` (the last 20 served-window loads).
- Tests: `nt8/check/WindowHarness.cs` (in `npm run check:orders`): the table exact per half hour and price, RTH edges,
  the profile message, the 18:00 rollover, the weekend, NinjaTrader in four time zones across the DST weeks, the whole
  rule (a minute), profileRoots, a stale last trade at start, the bounded live list, a mid-session start whose backfill
  joins the live trades exactly and is never asked again (with the time on the callback thread), the backfill waiting for a
  window request that is out, its one retry and its time limit, the served window by count with its second ask (never a
  third), a 1.6.x-style subscribe and a reload from memory with no request, two pages and a resubscribe sharing one request,
  no re-ask right after a failure, a feed drop, the text format; review 4's probes: a window queued behind a stuck request,
  later loads while stuck, a gapped window while stuck, backfills waiting then running, a minute page and its last trades
  beside a window, the 500,000 trade cap, an answer racing the time limit (1.5 million trades at 240 to 305 ms of a 300 ms
  limit), and the requests counted for a mid-session start with two Range pages and a reconnect storm; review 5's: a retry
  queued behind a stuck request, an answer whose copy never ends, an answer while the gate is being marked stuck, and a
  stop while a request is out and a retry is to come; review 6's: a window answered after the stop with a second ask
  due, a load whose minute history is answered after the stop, an old answer after a stop and a start, and a stop while
  the worker is inside a slow NinjaTrader call; all on a simulated
  clock (review 2 N7). `test/live-first.test.js`:
  `RangeSync` on 240 made-up histories, the VWAP seed, the trim, the profile from rows equal to the profile from every trade
  (Session and RTH, an early close, both DST changes), and the fake bridge's protocol against its tape.
  `npm run smoke:live-first`: NQ Range 40 in a busy market (trades, bars, VWAP and the profile equal to the tape's), a
  reload and a second page from memory with the same first bar, 15s, a 1m profile with no tick history, a building table
  then its push, an instrument not in profileRoots ("since"), a feed drop and a reload after it, a market order and Flatten
  during a Range load, a quiet market, the Sunday open, the 18:00 rollover, an old bridge.

## 1.7.0 (2026-09-30): the cumulative delta pane

Page and engine; works with ChartBridge 0.3.4 (trade sides) and draws nothing but a note with 0.3.3 and older, no
recompile for the page. The engine adds the delta pane and `ChartEngine.CumulativeDelta`; with the pane off it draws
exactly as 1.6.0 (the same canvas calls, below). Run `nt8\install.ps1` again after pulling. The Desk gets it with the
new `live/live.js`, `live/live.css`, `live/bar-builder.js` and `src/chart-engine.js`.
- **Delta, as Anthony ruled (2026-09-30):** market buys minus market sells, in contracts. The side of every trade comes
  from ChartBridge 0.3.4 (`s` on each live `tick`, `[t, p, v, s, sm]` in the backfill; nt8/PROTOCOL.md, Trade side: the
  prevailing bid or ask, then the tick rule between them). The page never works a side out. A trade with an unknown side
  (`s` 0) or none at all adds nothing and is counted.
- **Cumulative delta candles in a pane below the chart**, on the chart's own bars, for every bar type (15s, 30s, 1m, 5m,
  15m, 1h, Range in both styles): open is the cumulative value at the bar's start (the previous bar's close in the
  session, 0 at the session's start), high, low and close the extremes and the last value of the running cumulative in
  the bar. It starts again at 0 at 18:00 ET (`tradeDay`, the boundary of the range bars, VWAP and the volume profile;
  bar times are New York wall clock, so both DST changes, weekends and holidays follow the chart's rules). The pane
  shares the x axis, scrolling, zoom and the crosshair: the pointer over the pane picks the same bar as over the chart
  (its line through both, the time tag and the legend follow it), and a drag or the wheel in the pane pans and zooms the
  bars. Candle colors, a value grid and zero line, round values and the newest value in a tag on its axis, its own
  eased value scale, the RTH shading and session dividers as in the chart. CHART_STYLE.md has the look.
- **Show: Cumulative or Bar delta** (Anthony), the gear's option: Bar delta is each bar's own buys minus sells, as a bar
  from a zero line. Saved per pane like the volume profile's hours (`live-indicator-options-v1`, `delta.show`), on a
  fresh read, only that field written, always saved even when unchanged (1.6.0 review S2); `setIndicatorOption('delta',
  'show', 'bar')` on a mounted chart (live/EMBED.md). Switching redraws the same delta; nothing is rebuilt.
- **Height:** about 20% of the chart at first; the band between the chart and the pane is a divider: drag it, or Tab to
  it and use the arrow keys (2%), Page Up and Down (10%), Home and End (`role="separator"`, its value in `aria-valuenow`).
  Kept between 8% and 60% of the chart, and never under 48 px for the pane or 120 px for the price chart
  (`PANE_RATIO_MIN`, `PANE_RATIO_MAX`, `PANE_MIN`, `PRICE_MIN`; the page reads the three ratios from the engine, review
  N8). Saved per pane when a move ends (`live-pane-heights-v1`, `{ <paneId>: { delta } }`, per storage prefix), and
  only when the height changed: a key on a chart too small to move it saves nothing (review N7). The divider's band
  starts at the pane's top edge and stops at the price axis, so it covers neither the price plot nor its axis (review
  N2), and "Jump to live" sits above the pane, not over it (review N3).
- **A normal E2 indicator**, "Cumulative delta" (chip DELTA, letter D) in the Volume group; search finds it by delta,
  cd, cvd, cumulative, order flow and flow. Show and hide keep it and its settings, the x takes it off, Hide all and
  Restore, pin, the two-tab rule, like the others. "Coming" now reads "time and sales".
- **On by default on the main pane** (Anthony), shown, **without a chip** (review N5; `UNPINNED_BY_DEFAULT` in
  live/live.js): the strip keeps the five chips of 1.6.0 ("V W L I F"), so the volume profile added to the main pane
  still gets the sixth, and the delta pane is shown, hidden and taken off from the Indicators menu, or pinned there for
  a chip like any other. Other panes (grid panes, mounted panes) start without it and add it from the menu (a chip, as
  for any addition while the strip has room). A saved layout with no delta entry (every 1.6.0 save) gets it on for the
  main pane, shown, no chip; saved after Hide all (nothing shown, a Restore mix kept), it comes back as it was, the
  delta pane hidden with the rest and added to the Restore mix, so Restore brings back the old mix and the pane (review
  N6). An explicit entry (off, hidden, pinned) stays as it is. The carry-over from `live-indicators-v1` (1.5.3 and older)
  does the same: the main pane gets it on, shown, no chip. The toolbar and the order bar do not move:
  their geometry is that of 1.6.0 at 1920, 1680, 1440, 1280, 1024 and 400 px on 1m, 15s and Range (measured), and
  nothing is added to the status line, so the chart area keeps its height too.
- **ChartBridge 0.3.3 or older** (trades without `s`): the pane is there (the layout does not change) and draws nothing
  but "Delta needs ChartBridge 0.3.4 on this PC"; the legend says the same, with no number. Whether a load has sides is
  read from its first trade; before any trade (a 1m view on a weekend), from hello's version. Never estimated.
- **Delta while trading: only measured sides count** (Anthony, round 4: "Delta is a tool I use WHILE trading, not for
  historical look backs"). ChartBridge 0.3.4.1 asks NinjaTrader for historical quotes only for the backfill's last
  `quoteHours` (config.txt; 0 by default, because 0.3.4's quote requests over the whole tick window are the suspect in
  NinjaTrader freezing on WORK), and gives every trade before that a tick-rule side (`sm` 3). The pane counts only trades
  whose side was measured: every live trade, and the backfill from its first trade whose side came from the quote or
  the aggressor flag (`sm` 2 or 1, `TickStore.firstMeasured`) on. With quoteHours 0 that is the page's opening. The
  window (`deltaCoverage` in live/live.js), counted by the trades' places in the store, never by their times:
  - **the backfill's measured window:** from its first measured trade on (round 6: it counts); every trade after it is held (the
    backfill is one run up to ChartBridge's seam, then every live trade). Labelled "since HH:MM ET";
  - **none in the backfill:** from the first live trade on (round 6: it counts), or from the moment the page went live (this PC's
    clock at `ready`) when that is earlier, so a page open across 18:00 in the 17:00 to 18:00 break restarts the count
    at 18:00, whole. That moment counts 5 s later (`LIVE_MARGIN`), or this PC clock's lag plus 2 s (`CLOCK_SLACK`)
    when that is more (review 2 S1): every live tick carries the data's UTC time `u` and ChartBridge's receive time
    `rx`, and `u` minus this page's clock (or minus `rx`, whichever is more) is at most how far the data's clock is
    ahead of this PC's. A tick showing more lag than the delta was built with builds it again at once with the later
    start, the one on screen kept until then. Labelled "since HH:MM ET (page opened)". Review 2's scenario C (the clock
    10 s behind, a 1m view going live at 17:59:53 with nothing traded in the break) reads "Cumulative delta +N since
    18:01 ET (page opened)", never a count from 18:00;
  - after a trim, not before the store's first trade.

  The count starts again at 0 at 18:00 ET: a page open across 18:00 counts the new session whole. A bar that started
  before the window is left out whole (blank, never a part of a bar); a session that started before it counts from 0 on
  its first complete bar, and the pane's title says since when, with that bar's exact start (seconds and tenths when
  not on the minute, `util.fmtExact`, review N1): "Cumulative delta +1,234 since 10:04 ET (page opened)" or "since
  12:01:15 ET"; the legend "Delta since 10:04 +1,234", with a dashed line at that first bar. A session counted from
  18:00 has no label. Before the first complete bar, "starts with the next full bar". Bar delta counts each complete bar
  the same way. **On 5m, 15m and 1h** (round 5, review 4 S1) the bar holding the window's start is not left out: its
  trades count from that moment by their own time (`CumulativeDelta` option `byTime`), it opens at 0, and the label
  gives the exact moment ("since 13:00:00.3 ET (page opened)"), so a 1h view counts at once, not from the next hour.
  With no backfill trade measured, the first live trade after a build moves the start to it (every trade from it on
  is held, and it counts, round 6), a few seconds before the 5 s margin. The status line's feed delay (`rx - u`) said "(PC clock ahead)" when it was negative, which means the
  PC's clock is behind the data's; it now says "(PC clock behind)" (wrong since 1.1.0).
- **The count survives a reload of the same instrument** (round 5, review 4 B1; Anthony uses the delta while trading):
  the counted trades live outside the store every load replaces, per instrument (`K` in live/live.js). The count begins
  with the instrument's first `ready` (its window and the backfill's measured trades), then takes every live trade of
  it, also those arriving while a later load of it is on its way. A later load of the same instrument (a ChartBridge
  reconnect, or a view that needs more ticks, such as 1m to 15s) builds the delta from the count, so its start and
  "since ... (page opened)" stay as they were; its trades go on the new load's bars, on Range by their order in the new
  store (`BB.RangeReplay`, round 6, review 5 S1: the builder fed the store as the chart's bars were, each counted trade
  matched to its store trade), never by their time, so trades sharing a millisecond across a range-bar boundary stay in
  their bar and the candles do not move after a reload. The backfill's measured trades are not copied on the first load (the count points into the
  store; copying them doubled the heap in smoke:perf, 99 MB against its 80); only before a later load of the same
  instrument is this session's part of them copied. Its trades are dropped at each 18:00 ET (the count starts again at 0
  there) and the oldest 500,000 past 2.5 million, like the store: at most one session of one instrument. A switch of instrument starts a new
  count, labelled "since HH:MM ET" with no "(page opened)". Trades that arrive neither live nor with a measured side (while
  a reconnect is down, or held by ChartBridge during a reload and sent only in the new backfill, with tick-rule sides
  under quoteHours 0) are not in it, by the measured-sides rule, and the label says so (round 6, review 5 B1): the
  first trade of the later load measures the hole on the trades' own clock from the last one counted (it can be no
  longer; a quiet market can make it read longer than what was really missed), for this session only, and from 1 s the
  pane's title and the legend add the session's total: "Cumulative delta +123 since 13:00:15 ET (page opened), missed
  32 s", or "since 18:00 ET, missed 32 s" for a session held from its start. A browser reload (F5) or a second tab is a
  new page and starts a new count, "(page opened)".
- **Nothing extra is loaded for the delta** (round 4): every view asks for the ticks it asked for before 1.7.0 (none on
  1m, 5m, 15m and 1h; 8 hours on 15s and 30s; Range its sessions, 9 to 33 hours), and switching the pane on never
  reloads: it is built from the store, so orders are never refused for it. On a minute view with quoteHours 0 the store
  holds the live trades since the page opened, which is the delta's window anyway. Round 3's 2-hour tick load for
  minute views, Range's extra hour and the minute-history proof of an 18:00 open are gone with the need for them.
- **Unknown sides** (`s` 0, or none): the legend adds "· 37 unknown" (the session's unknown volume in contracts, dim)
  when there are any. The core also counts them in trades, those with no side at all, and the volume sided by the tick
  rule (`unknownTrades`, `missing`, `byRule`), for a later readout.
- **Data:** the page's TickStore keeps each trade's side and method in one byte beside its block
  (`TickStore.push(t, p, v, s, sm)`, `side(i)`, `method(i)`, `feedSides`; `at(i)` still `[t, p, v]`, `feed` unchanged).
  The delta is built from the store at `ready`, on a bar type, size or style change and when it comes onto the chart
  (time bars bucket themselves; on range bars it goes through a new builder fed the same trades from the same place,
  which makes the same bars as the chart's), in slices of at most 8 ms (`DELTA_SLICE_MS`, one task each, review S5),
  handed to the chart only when complete; then each live trade is added right after the bar builders with the start of
  the bar it made: one trade, one O(1) add, never a rebuild per trade or per frame. So it holds exactly the trades the
  store holds (ChartBridge 0.3.3's seam, not the page, keeps a trade from coming twice), and a new session at 18:00
  starts at 0 with its first trade. It is kept while the pane is on the chart, shown or hidden, so the chip shows it
  again at once (review S5); off the chart, there is no delta at all. The engine keeps the closed candles' paths and
  the closed bars' value range between frames and draws only the newest candle and the axis each frame (review N4);
  the plot's width is in the key, so a resize that leaves the bars in view as they were moves the candles too (review
  2 S3). A range build no longer scans the store for the session start on the main thread in one go: the chart's
  rebuild hands its start over, and after a trim the scan runs in the slices (review 2 N2). A build started in a hidden
  tab goes at Chrome's pace for hidden tabs (once a second, after 5 minutes once a minute) and finishes at once when the
  tab is shown; nothing shows meanwhile (review 2 N3, accepted).
- **Legend:** "Delta +12,345" (bull color above zero, bear below), "Bar delta +123", thousands separators.
- Engine API: `setDelta(delta | null)`, `getDelta()`, layer `delta` (default false), `setDeltaView({ mode, ratio, note,
  reason })`, `deltaPane()` (`{ on, top, height, ratio, mode, note, title, lo, hi, plotHeight }`), `deltaToY(v)`,
  event `paneResize` (`{ ratio, height, done }`), `PANE_RATIO`, `PANE_RATIO_MIN`, `PANE_RATIO_MAX`, `PANE_MIN`,
  `PRICE_MIN`, `PANE_GAP`, `util.fmtExact(t)`; `CumulativeDelta({ sessionStart, seconds, coveredFrom })` with `add(t, v, side, barT, sm)`,
  `addQuiet`, `bars`, `sessions` (`buy`, `sell`, `unknown`, `unknownTrades`, `missing`, `byRule`, `partial`, `from`),
  `at(t)`, `indexOf`, `lowerBound`, `sessionOf`, `startOf`, `version`, `uncovered`, `skipped`.
- **The fake bridge** (tests only) sends sides like ChartBridge 0.3.4 (the same change as branch `bridge-side`, 0.3.4)
  and `--no-sides` for 0.3.3; its hello says `fake-0.3.4` or `fake-0.3.3`. `--quote-hours=N` is ChartBridge 0.3.4.1's
  quoteHours (only the backfill's last N hours measured, `sm` 2; before them the tick rule, `sm` 3; without the flag all
  measured, as 0.3.4). Each live tick's `u` is on the exchange clock and `rx` on the PC's (`--pc-clock-offset`, default
  the exchange clock's), so a PC clock behind the exchange can be tested; `--cme-hours` keeps CME's hours (nothing from
  17:00 to 18:00 ET or over the weekend); `--load-delay-ms` sends a load's ticks and `ready` that much later with no
  live trade meanwhile, as ChartBridge holding them. Like ChartBridge, it now sends no tick backfill for `tickHours` 0 and no
  backfill trade stamped after now (it sent the forming minute's walk, to :59.9). Its order handling is unchanged.
- **Unchanged:** the order path (`live/order-ticket.js`, `live/pin.js`, `test/orders-smoke.mjs`,
  `test/order-ticket.test.js`, `test/fake-orders.mjs`, the fake bridge's order handling) and everything under `nt8/`,
  byte for byte. The pane covers nothing of the price chart: the position, working orders and stop and target lines stay
  in it as before, and a click or Shift+click in the pane never places anything.
- Tests: `test/delta.test.js` (the candles on 15 s bars by hand; range bars of both styles through the page's bar
  builder against a count by hand, phantom bars blank; 18:00 ET over a weekend and on both DST changes from real UTC
  times, and 17:59:59.999 against 18:00:00.000; unknown and missing sides; bar delta per bar and each session's last close
  against its sums; coverage: a later start, exactly at the start, `byTime` on 5m bars (round 5), `RangeReplay` against
  the store's own path with three trades a millisecond (round 6), a range bar that started
  before; the TickStore's sides across block boundaries after a trim; the page's path, backfill then live, against a
  rebuild from the store and the store's own sums, on range and 5m bars; on a stand-in canvas: the pane only with the
  layer, 20%, the candles inside it, off draws the same with or without a delta, bar mode from zero, the note draws
  nothing else, the divider's keys, drag and limits, one crosshair and a drag in the pane, frames that never touch the
  delta, the closed candles' paths kept between frames, the divider band clear of the plot and the axis and "Jump to
  live" above the pane, no save from a key that moves nothing, `fmtExact`); `test/prefs.test.js` (default on for the
  main pane with no chip, the profile then the sixth chip, off on a new pane, search, show and hide, pin by hand and
  remove; a 1.6.0 save without the key, with six chips already, saved after Hide all and its Restore, an explicit off,
  junk; the 1.5.3 and 1.3 carry-overs; the Show option and the height per pane, fresh reads, limits, junk,
  `__proto__`, per prefix); `test/bar-builder.test.js` (Range's hours as before 1.7.0). The 1.6.0 tests that count what is on the main pane count the delta pane too and still check what they
  checked; the chip strips are those of 1.6.0 again.
  `npm run smoke:delta` (NQ Range 40 on sample data at 13:00 ET: on by default under the chart at 20%, in the count,
  with no chip (pinned from the menu for the chip checks); candles in both colors in the pane; its totals per session
  equal every trade the page received, counted in the test, also after 3 s of live trades, with no new delta; the crosshair over the pane; Bar delta from the gear and
  back, both after a reload; the black ground; 5m and 15s rebuilt once; the divider dragged, keyed (ArrowDown, End,
  Home, within the limits) and kept after a reload; the divider band and "Jump to live"; the chip, which shows it
  again at once with the same delta (review S5), Hide all and Restore, search, the x and the +; ChartBridge 0.3.3: the
  pane empty, the note, no number; 15s with 2 hours of ticks labelled "since 11:00:15 ET"; the legend and title read in one
  task; mounted panes: pane-2 off, added from its menu, `setIndicatorOption('delta', 'show', 'bar')` and its
  height under `desk:`; review B1 at 02:05 ET on Range: The Desk's relay capping `tickHours` at 8 and NinjaTrader
  sending 8 of the 11 hours asked, each labelled partial from its exact start, never plain, and counting every trade
  from that start; review S1: 1m opened at 17:59:20 with nothing traded in the break counts the session whole from
  18:00, every trade received; the clock at 17:59:35: at 18:00 a new session from 0 with no rebuild, the title and the
  value read in one task after a drawn frame (review 2 N1); round 4: a 1m first load asks no ticks and counts from the
  page's opening; 15s with quoteHours 0 counts none of its 8 hours of backfill, only the live trades, "since 13:00:15 ET
  (page opened)", and with quoteHours 1 from the first 15 s bar after the backfill's first measured side, "since
  12:01:15 ET", each equal to every trade received from then; the pane switched on in a 1m view loaded without it: no
  new subscribe, never LOADING; scenario C (review 2 S1), the PC clock 10 s behind, a 1m view with no tick backfill live
  at about 17:59:53: "since 18:01 ET (page opened)", never a count from 18:00, every trade from 18:01; round 5: 1h with
  no backfill counts at once from the page's opening, every live trade; 5m then 15s (a reload for 8 hours) then a
  ChartBridge reconnect (`/test/drop`) keep one count with every live trade of all three loads, still "(page opened)";
  a count from quoteHours 1's window kept across a reconnect; another instrument starts a new count without it; round
  6: 5m to 15s with the fake holding the trades 3 s (`--load-delay-ms=3000`) reads "missed 3 s" in the title and the
  legend; the fake bridge killed for 8 s and started again on its port: the same count, every live trade before and
  after, "missed 11 s").
  `test/delta.test.js` adds `TickStore.firstMeasured` (a quote window after tick-rule trades, a tick-rule trade inside
  it, a trim, none, the aggressor flag), a prepend through `_addBlockFront` and `_put` after a trim and with new blocks
  (every side stays with its trade), and review 2's width cases (800 to 803 and 1000 px with every bar in view, 800 to
  803 with the view full: the pane as drawn equals the pane drawn from scratch). The live
  (ChartBridge 0.2:
  the note), embed, settings, IB and volume profile smokes count the delta pane and check what they checked before.
- **Performance** (`npm run smoke:perf`, NQ Range 40 at 01:30 ET, 1.82 million backfill trades, 150 trades a second
  with bursts of 450, three loads of 10 s, headless Chromium on the build box, a shared box; the smoke runs with the
  delta pane on, `PERF_SMOKE_DELTA=0` for off). After the review fixes, six runs alternating on and off, the box's load
  average (1 min) at each start 2.01, 2.15, 1.91, 1.57, 2.38, 2.97:
  - delta on (400 candles, about 1.78 million trades counted), 9 loads: frames over 50 ms 0 in every load, long tasks 0;
    chart frame 1.29 to 1.42 ms, tick handler 29 to 33 us.
  - delta off, 9 loads: frames over 50 ms 0, long tasks 0; chart frame 1.10 to 1.19 ms, tick handler 27 to 32 us.
  So the pane costs about 0.2 ms a chart frame (0.3 to 0.5 ms before review N4). Showing the pane (review S5, the same
  view, three times each): before, one long task of 132, 195 and 174 ms and frame gaps up to 183 ms; now none, the
  longest frame gap 17 ms, both from the chip (kept while hidden) and from the menu's switch (a new build in slices).
  In the first round, with the box at a load of 4 to 11, loads showed single frames over 50 ms for 1.6.0 too (traces
  showed the compositor's commit); worth a run on Anthony's PC.
- **Drawing with the pane off is unchanged:** the canvas calls of 1.6.0 and 1.7.0 with the delta layer off (with and
  without a delta handed to the chart) are identical in 78 of 78 frames recorded on a stand-in canvas (plot, levels, the
  profile, fills, orders and the position, drawings, the crosshair over the plot and both axes, a drag, the wheel, the
  black ground, a live update; 1078 by 626 at dpr 1, 1440 by 760 at dpr 2, 400 by 700 at dpr 3).
- **Open for Anthony:** (1) Settled (round 4): delta while trading, from measured sides only (above). (2) The candle colors: the pane uses the
  bull and bear candle colors, not the trade-side green and red (the house style keeps those for sides and P&L). (3) A
  range bar with no trade (a NinjaTrader-style phantom bar) has no delta candle; should it show a flat one at the
  running value? (4) Unknown sides count in the legend as contracts ("· 37 unknown"); trades or a share instead? (5)
  The delta pane has no chip by default (review N5); pin it from the menu for one, or say if it should have the sixth.
- **Merged with main** (ChartBridge 0.3.4, 7c28d55): `test/trade-sides.test.js` now checks that `pushAll` passes all
  five places of a backfill trade and that the store keeps the sides from both formats.
- **Merged with main again** (e6f035e: the per-PC updater and ChartBridge 0.3.4.1, config.txt `quoteHours`, default 0):
  `live/COMPAT.json` now says page 1.7.0, still working with ChartBridge 0.3.2 and later (the delta pane shows its note
  before 0.3.4; 0.3.4.1 recommended). The fake bridge keeps `--quote-hours` as the stand-in for 0.3.4.1 in the tests:
  main's fake bridge does not model it.
- **Merged with main a third time** (588766e: chart 1.6.1, the order account after a reload, Cancel all by id, the volume
  profile keeping the last session): 1.7.0 carries all of 1.6.1. Conflicts in the version lines (1.7.0 kept), the
  legend row (the profile's day and the delta both kept), the indicator exports, CHART_STYLE, EMBED, live.css, the IB
  smoke (main's wait for the repaint) and the fake bridge (main's `--market-hours`, `--tick-shift-ms`, `--version` and
  shared-out minute volumes kept beside this branch's `--quote-hours`, `--cme-hours`, clocks and no future trades; its
  hello says `fake-0.3.4` unless `--version` is given). `live/COMPAT.json`: page 1.7.0 above the 1.6.1 line.
- **For the live-first merge (PR #8, after this one; review 2's trial merge):** the TickStore's side bytes are added,
  dropped and written only through `_addBlock`, `_addBlockFront` and `_put`, so live-first's `prependAll` puts its front
  blocks in with `_addBlockFront` and writes each older trade with `_put` (its `[t, p, v, s, sm]`); keep this branch's
  five-place `pushAll` and drop the three-place one. When the last older chunk is in, add the older trades to
  `D.backfill` and call `deltaStart({ keep: true })` (with quoteHours 0 they change nothing; they matter only when
  quoteHours reaches past the recent window); after a reported `gapMs`, the window must not start before the first
  recent trade. Round 4's unused `deltaHistoryGrew` and `D.historyGapFrom` are removed (review 4 N2); the PR says what
  the merge adds.

## ChartBridge 0.3.4.1 (2026-09-30): no historical quote requests by default

ChartBridge (nt8/) only: the page, the engine and the chart version are unchanged. **Needs a recompile:** run
`nt8\install.ps1` again, then compile in NinjaTrader (F5).
- **Why:** on the trading PC NinjaTrader froze several times a minute with 0.3.4. Every tick chart load and every
  reload (including the page's reload after a 5 s lag reset) asked NinjaTrader for 8 hours (up to 24) of historical Bid
  and Ask ticks next to the trades. They did not answer within 2.5 s, so they most likely kept running inside
  NinjaTrader while the next reload asked again. Those quotes only label past trades as buys or sells for cumulative
  delta, which the chart does not show yet, and delta is a tool used while trading.
- **Now, by default, no Bid or Ask history is asked for at all.** The tick backfill goes out as soon as the trades are
  in (no 2.5 s quote wait). Past trades get their side by the tick rule, and say so (`sm` 3), so a page can tell them
  from measured sides. Live trades keep their side from the live bid and ask, as before (that costs nothing extra).
- **New setting `quoteHours`** in `config.txt`: `0` (default), `1` or `2`. With 1 or 2 a tick chart asks for only the
  last 1 or 2 hours of Bid and Ask (at most its tick window), for a measured test later. Anything else is 0, with a
  line in the Output window. NinjaTrader's help documents no way to cancel a request once asked, so a reload never asks
  again while an earlier Bid or Ask request for the same instrument is still unanswered (that load goes by the tick
  rule and `/diag` says why).
- **`/diag`:** `sides.<root>.lastLoad` has `quoteHours`, `quoteWindowHours` (hours asked, 0 when none) and, at 0, the
  note `quotes not requested (quoteHours 0)`; `sides.<root>.quotesOutstanding` counts unanswered Bid and Ask requests.
  The other counters are unchanged.
- The order code (`ChartBridgeOrders.cs`) and the PIN (`ChartBridgePin.cs`) are unchanged.

## Unreleased (2026-09-30): keep each trading PC up to date (`nt8/update-pc.ps1`)

Approved by Anthony on 2026-09-30. Page and tooling only; nt8/*.cs is unchanged (ChartBridge 0.3.4 as on main).
- **`nt8/update-pc.ps1`**, Windows PowerShell 5.1 and git, no admin: `status`, `check` (dry run), `update` (the
  automatic path), `-InstallChartBridge`, `rollback`, `pause`, `resume`, `register`, `unregister`. The scheduled task
  runs `update` for the signed-in user when Anthony signs in (after 2 minutes; an at-startup trigger would need admin)
  and once a day at 17:05 New York time (`-DailyAt`), converted to the PC's clock when registering: futures are closed
  from 17:00 to 18:00 ET, so no check lands while Anthony trades (Anthony's ruling). A missed daily run is not started
  later (no StartWhenAvailable: it could land in the trading day); the sign-in check covers a PC that was off. Never
  two runs at once, 30 minutes at most. The task runs its own copy, `updater\bin\update-pc.ps1`, which changes only
  when Anthony runs `register` or `-InstallChartBridge`; the automatic path never moves the clone (it fetches and
  stages from git objects), so a newer ChartBridge.cs never appears where `install.ps1` copies from. git never asks
  anything (no terminal, Credential Manager or askpass window; ssh in batch mode). README: "Keep this PC up to date".
- **The page updates by itself**, only from the newest commit on `main` whose CI is green on ubuntu-latest and
  windows-latest (read from GitHub without a token, as The Desk's updater does), and only when the ChartBridge compiled
  on the PC is at least the page's `minChartBridge` in **`live/COMPAT.json`** (new). The compiled version comes from
  `/diag` when ChartBridge runs (the newest observation, a downgrade too, with a warning in the log), otherwise from
  what the tool recorded and never above the Version in `AddOns\ChartBridge.cs`; unknown means no update, and the log
  says why. Files are staged, then written into `www` one by one through a temporary file and an atomic replace, the
  engine first and index.html last. A journal (`updater\swap.json`) is written first: a run cut off by a power loss
  or a closed lid is finished, or undone to the previous page, at the start of the next run, before pause and every
  other gate. The previous page, kept for `rollback`, is only ever copied from a `www` that is exactly the installed
  build, so it is never a mix.
- **ChartBridge never installs by itself**: a new one is staged under `updater\staged\`, announced (page, Windows
  notification, log, `status.json`), and copied into `bin\Custom\AddOns` only by `-InstallChartBridge`, which Anthony
  runs while flat, with the NinjaScript Editor closed, before pressing F5. It installs from `staged\` (the announced
  green commit), shows both versions before asking, writes all three files to temporary names and then replaces them
  back to back. A page that needs the new ChartBridge waits until `/diag` shows it (COMPAT decides).
- **"Update ready: reload when flat"** (`live/update-notice.js`, loaded by `live/index.html` only): the page reads
  `update.json` (written by the updater into `www`: versions and a build id only) about once a minute and says so on
  the status line; also "ChartBridge x.y.z ready to install (flat, then F5)". It never reloads, never covers the order
  bar or the chart, and never moves them: it takes no room of its own on the status line (checked from 700 to 1920
  px). A screen reader hears the whole text once; polling survives an error. "Page update cut off: run update-pc.ps1
  status" if an install could not repair itself.
- **`nt8/install-files.json`**: the one list of what is installed; `nt8/install.ps1` now reads it (same files as before,
  plus `update-notice.js`).
- **COMPAT.json in practice**: a release whose page needs a newer ChartBridge raises `minChartBridge` and adds a
  `history` line; `page` follows `package.json` (a test holds both, and that `minChartBridge` is never above the
  ChartBridge in the same commit).
- Tests: `test/pc-updater.tests.ps1` (run by `npm test` through `test/pc-updater.test.js` with Windows PowerShell 5.1 on
  Windows and pwsh elsewhere): the CI gate, the ChartBridge compatibility gate, unknown version, staging and the file
  swap, a power loss at every step of an install (the review's p1 case too), rollback, pause, the version rules (the
  review's p2 downgrade case), no .cs file ever written to AddOns by the automatic path, `-InstallChartBridge`, the
  clone never moved, the pinned copy, and the scheduled task registered for real on the Windows runner (both
  triggers and the daily time). `npm run smoke:update`: the notice with an open position and the width sweep.
- Second review round: a page that opens while files are written reads "Page files are being updated: do not reload
  yet" and never takes that build as its own ("installing" for over two minutes reads as cut off, never "reload");
  `-InstallChartBridge` records the copy at once, so a page that cannot be written then follows on the next update
  instead of a STOP; `update-pc.ps1 repair` rewrites page files only (no message points at `install.ps1`, which also
  copies .cs files); `register` pins the staged copy of the newest green main, or the running file only when it is a
  green commit's blob, and every run from the pinned copy checks its sha256; git runs through one allow-listed entry
  point with gc and maintenance off; the staged add-ons and updater are checked against the commit's blobs; the pinned
  copy never goes back to an older commit; README runs everyday commands with the pinned copy; each run moves the
  daily trigger back to 17:05 New York time if the PC's clock drifted; `status` keeps what /diag said; the finish
  after a cut-off drops files the new build no longer has.
- Review of the first version (independent): B1 (no journal, a mixed page kept as the rollback copy), B2 (the clone
  fast-forward), S1 to S7 and the cheap nits are fixed as above. Left as notes: N3 the 403/429 mapping is read, not
  tested (junk, empty and refused answers are tested); N11 with OneDrive Known Folder Move, `www` and `updater\` sync
  and OneDrive can hold a file longer than the 3 s retry (the install then fails and is undone, never mixed). N12 (a
  PC in another time zone drifting by the DST difference until `register` ran again) is fixed: every run moves the
  daily trigger back to 17:05 New York time (second round), and the trigger is kept on the PC's own clock (third
  round).
- Third review round:
  - `-InstallChartBridge` is all or nothing. If one add-on file is held past the retry (the NinjaScript Editor,
    antivirus, OneDrive), every file already replaced is put back from the backup and checked by hash, and it says
    nothing changed. If the put-back fails too, or a power loss cuts the copy (it is recorded in `state.json` before
    the first replace), it says "DO NOT press F5: ChartBridge files are mixed. Run update-pc.ps1 status and report"
    on the console, in `update.log`, in `status.json` and on the page, until AddOns holds one whole set again.
  - The daily trigger's StartBoundary is written as local wall-clock time with no UTC offset.
    New-ScheduledTaskTrigger wrote the offset of the day, which keeps a trigger on UTC: registered in summer, it
    would have run at 4:05 PM New York time all winter. The drift check reads the wall-clock time from the string and
    treats an offset as drift. A failed move is recorded and shown by `status`, and `register` warns when run from
    an elevated window. README: a one-line check of StartBoundary.
  - The pinned copy stops when its `pinned.json` is missing, and its STOP reaches `status.json` and the page
    ("Updater stopped").
  - `register`'s offline fallback never pins an older updater than the pinned one.
  - `repair` writes the clone's page only when its COMPAT allows the ChartBridge here, or says plainly it could not
    check, and names the clone's branch and commit.
  - git's `symbolic-ref`, `remote` and `hash-object` are allowed only in their reading forms.
  - `status` takes the lock before it reads `state.json`.
  - A run cut off right after saving `state.json` leaves the page reading "installed", never "cut off": the page is
    told first, after every file's hash is checked again.
  - The notice's commands name the task's copy (README: Keep this PC up to date).

## 1.6.1 (2026-09-30): the order account comes back after a reload or a reconnect, and the volume profile keeps the last session

Page and engine only; nt8/ is unchanged (review 2 S3). Run `nt8\install.ps1` again after pulling (it copies the page
and engine files); **no NinjaTrader recompile, no F5**. Works with ChartBridge 0.3.2 to 0.3.4.1 as they are.
**It loads no tick history beyond 1.6.0's** (Anthony, 2026-09-30, after ChartBridge's big loads froze NinjaTrader
during RTH: "smoothness and low low low latency"): the whole session on minute views and the last session's profile
after a weekend load come with chart 1.8.0's session volume-at-price table from ChartBridge 0.3.5. The Desk gets it
with the new `live/live.js`, `live/live.css` and `src/chart-engine.js` (`live/order-ticket.js` is byte-identical to
1.6.0). Two of Anthony's rulings of 2026-09-30 and his answers of the same day, then three reviews (fixes marked
"review", "review 2" and "review 3"). `live/COMPAT.json` (from main's updater):
page 1.6.1, `minChartBridge` 0.3.2 as before.

### The order account after a reload or a dropped connection (Anthony: "the account I was using", not Sim101)

- **Restored when allowed.** On the trading page, when trading comes on the order bar selects the account this tab
  is on, if ChartBridge's `tradeAccounts` has it now:
  - after a reconnect that keeps the page (including ChartBridge 0.3.4's lag reset) or a PIN entry on the kept page:
    the account it was on, so a reconnect never switches the account;
  - after a reload of the tab: the account that tab was on (sessionStorage `live-account-tab-v1` under the prefix,
    which survives a reload of the same tab; review S1);
  - in a new tab: the account last picked on this PC (`live-account-v1` under the prefix).
  Otherwise the bar is on Sim101 (or the first allowed account when Sim101 is not allowed, as before) with the note
  "Last account EVAL-1 not available, on Sim101." in the warning color; the stored picks are kept, so a later load
  tries them again. The rule is `LivePrefs.orderAccount(allowed, wanted)` in live.js. Both keys are written by a pick
  in the order bar, never by a fallback. This replaces 1.6.0's safety default ("the order account is never read from
  storage") and answers the 1.6.0 open question (review 2, S2).
- **Armed always starts off** after a load, a PIN entry and a reconnect. It is never saved or restored. It also
  turns off if ChartBridge's list changes while trading and the account in use is no longer on it.
- **Very visible.** Each time trading comes on, the Account picker gets a ring for about 3.6 s (purple, amber on the
  fallback; a still ring with reduced motion) and the order bar's state row says which account orders go to: "On
  EVAL-1, the account this tab was on. Armed is off." after a reload ("the account of the tab that opened this one" in
  a tab copied with window.open, "the account this tab's session was on" in a duplicated tab; review 2 N3; "the last
  account picked" in a new tab), "Still on EVAL-1.
  Armed is off." after a reconnect, "On EVAL-1 (picked while trading was off). Armed is off." when the picker was
  changed during a drop (review N3), or the fallback note. It goes after 8 s (the fallback's after 15 s), and at once
  on a pick, when Armed goes on, and when trading is lost (review S2). The note takes what is left of that row, never
  wraps and is cut short on a narrow screen; the ring is a shadow; neither moves the chart (1440 and 400 px).
- **The tab title and the ARMED pill name the account** (review S5), since two tabs on two accounts is now the
  design: "ARMED · MNQ · EVAL-1" while armed ("ARMED" stays first, so a narrow tab still shows it), "MNQ · EVAL-1 ·
  Live Chart" otherwise, and the pill "ARMED · EVAL-1". The order bar keeps its size.
- **Other accounts by name** (review S3): "Other accounts on MNQ: EVAL-1: LONG 1, 1 order · EVAL-2: 2 orders" in the
  order bar's state row, in the warning color while one of them has a position. It wraps on a narrow screen rather
  than being cut short, so a live trade on another account is never hidden (review 3 S2; the first cut kept it to one
  line and cut "LONG 1" off at 390 px). 1.6.0 showed only a dim count.
- **The account shown is the account used.** Every order path sends for `TR.account` and only after `ready()`, which
  now also refuses if the picker does not show `TR.account` ("Nothing was sent: the account shown was not the order
  account. The picker is back on EVAL-1; click again to act on EVAL-1."; review N2). Checked: order bar Buy and Sell,
  click-trade and Shift+click (`orderPlace`), Flatten, Cancel all, single cancel (the x) and modify (dragging a
  line). The x and the drag also refuse an order that is not on the account shown ("Not sent: that order is not on
  EVAL-1.") or no longer working ("Not sent: that order is no longer working."; review N4). While trading is off
  there is no order account at all. The fills follow the picker as in 1.6.0.
- **Cancel all, once clicked, finishes** (review N1, then review 2 S1, S2, N1, review 3 S1, S2, S4, N1). Its ids are
  the working orders of the account and instrument shown at the click, after `ready()`. They go out by order id,
  fewer than 6 order actions of any kind in any 1.1 s (ChartBridge refuses more than 10 a second; the other 4 are
  Anthony's, Flatten above all), and **the rest keep going out whatever Armed, the picker or the instrument show
  afterwards**: Anthony asked for those cancels, a cancel only takes an order away, and each goes to that order's own
  account. So "the account shown is the account used" holds for every order, change, Flatten and every Cancel all
  click; only the tail of a Cancel all Anthony already clicked can go out after a switch, and the state row says so
  while it does, "Cancelling on EVAL-1 MNQ: 12 left (6 a second).", whatever account or instrument is shown, in the
  warning color while that account or instrument is not the one shown, and wrapping on a narrow screen (review 3 S2).
  - **The newest click goes first** (review 3 S1): each Cancel all click is its own queue, so a Cancel all on the
    account shown goes out at the next slot of the pace, not behind an earlier one on another account (the first
    cut sent Sim101's 3 cancels 2.9 to 4.0 s after the click, behind 22 of DEMO-EVAL's).
  - **Nothing is locked** while it runs: Armed, the account picker, the instrument and Flatten all work. 1.6.1's first
    cut locked the picker and Armed until the last cancel, and an instrument switch then dropped the rest and kept
    Flatten out of reach for up to 2 s per 16 orders (review 2 S1). The picker lock is gone too: its only purpose was
    to stop a late cancel going out while another account is shown, which is now the rule, named on screen, and it
    would keep Anthony from flattening another account for those seconds.
  - Each send skips an order no longer working (filled, cancelled). **Flatten** during a batch takes the rest of that
    account and instrument off the batch (ChartBridge's Flatten cancels them), so no red "No working order" follows
    (review 2 S2); the x on one of them takes it off too.
  - **A second Cancel all** while one is under way adds only orders not already in it and not cancelled in the last
    5 s: a repeat click sends nothing ("Still cancelling on EVAL-1 MNQ: 12 left. Nothing new to send."; review 2 S2,
    where 1.6.0 and the first cut sent 32 cancels and ChartBridge refused 12, leaving 6 orders working). A cancel
    ChartBridge refused can go again at the next click (review 3 N1); one refused for the rate (a busy PC can deliver
    two of the page's seconds close together) is sent again once by itself, first in line, at the pace.
  - **Flatten is never blocked** (review 3 S4): it goes out at once, never behind the pace, and with 6 a second for a
    batch Anthony's Buy, Sell and Flatten fit within one second (at 8, ChartBridge refused a Flatten after two quick
    orders, as in 1.6.0). If ChartBridge still refuses a Flatten for the rate, the page sends it once more 1.1 s later
    while the same account and instrument are shown ("ChartBridge refused Flatten for EVAL-1 MNQ (more than 10 order
    actions a second): sending it again in 1 s."); otherwise the note above the chart says it was not sent. A second
    Flatten finds the account flat.
  - It stops only for what ChartBridge would refuse: **the connection drops**, trading goes off, or the account leaves
    ChartBridge's list. Then a note that stays until Anthony dismisses it, or until those orders are no longer working,
    says so in the warning color above the chart: "14 cancels on EVAL-1 MNQ were not sent: the connection to
    ChartBridge dropped. Those orders may still be working. Check them, then Cancel all again on that account and
    instrument (or in NinjaTrader)." (review 2 S1; a 6 s status line before.)
  - 6 orders or fewer all go out at the click, so Armed going off right after drops none (review 2 N1). The account
    note keeps its full 8 s or 15 s whatever a batch does (review 2 N2).
  - **A drag on an order in a Cancel all under way** (queued, or its cancel just sent) sends no change: Cancel all
    wins and still cancels it (Anthony, 2026-09-30), so no change can cross its cancel. The line goes back and the
    status line says "Not moved: order NT12 is in the Cancel all under way, which cancels it."; the cancel's own
    "Cancelled ..." line follows.
- **A pick while trading is off counts.** During a drop or the sign-in window the picker still switches the fills,
  and that account is also the one orders go to when trading comes back (if allowed), so the picker never jumps. Its
  tooltip says so.
- **Two tabs.** Tab A on EVAL-1 and tab B on EVAL-2 each stay on their own account through picks in the other tab,
  reconnects and a reload of that tab. The last pick in any tab is what a new tab starts on. The trading page no
  longer follows another tab's pick through the storage event (1.6.0 did while trading was off).
- **The standalone page with ChartBridge 0.2 changed too** (review N7): it is the trading page (read only there), so
  it no longer follows another tab's pick either, and the 1.5 fills choice (`live-fill-account-v1`) is no longer
  carried over on the standalone page: the 1.5 fills choice is never an order account. Harmless: the picker still
  works and is remembered.
- **The Desk's embed (`ChartLive.mount`) is unchanged:** it has no order account, its picker only picks fills, and
  it still follows picks from other charts and tabs with its prefix.

### The volume profile keeps the last session (Anthony: keep it until the next session's first trade)

- **The full session** keeps the last session it counted until the next session's first trade over weekends and NYSE
  holidays, so a Friday can be reviewed over the weekend: Friday's session stays from Friday 17:00 through 18:00 and
  the weekend, until Sunday 18:00's first trade. On a holiday with Globex trading (Labor Day, Thanksgiving) Session
  shows the holiday's own Globex session. On weekday evenings it moves to the new session at 18:00 as in 1.6.0.
- **RTH keeps today's RTH through the weekday night** until the next 9:30 open (Anthony's answer, 2026-09-30), and
  over weekends and holidays until the next day with a stock market session: Globex trades and the clock never move
  it; the next RTH trade does. 1.6.0 emptied it at 18:00.
- **This holds for the ticks the page has.** 1.6.1 asks ChartBridge for exactly 1.6.0's tick history (`ticksWanted`
  and `ticksMissing` as in 1.6.0; review B1's weekend window and review 2's version-based 120 hour cap are gone). So
  the profile is kept on a page left open, and after a load, a reload or a reconnect it holds what the view's ticks
  hold: on a Saturday a Range view shows "(Fri from 16:00)", and the note says where its ticks start; on a weekend,
  a weekday morning or a holiday RTH says "Volume profile (RTH): the last RTH session is not in the tick history
  this view loaded." (with "The next starts at 9:30 ET." before an open); a view with no tick history says it counts
  the live trades (for RTH, "the RTH trades from now on" or "from the next 9:30 ET on"). Never advice to reload or
  install: a reload would load the same. 1.8.0's session table fills these in.
- **A session's first trade a few ms after 18:00:00.000** (or 9:30), with nothing traded before it (after a holiday
  halt or the break), no longer makes the profile "partial" (review 2 S4). The session counts as whole only when the
  ticks were asked from before its start and the 1-minute bars the page loaded agree (review 3 S3): no bar with
  volume between the start and the first tick's minute, and that minute's ticks hold its bar's volume (2% for
  rounding); with no bar to check against, only within 5 s of the start. Otherwise the legend and the note say where
  the ticks start, to the second in the session's first minute ("(Mon from 18:00:46)").
- **Legend:** the session's day at the end, "POC 26,150.50 · VA 26,101.50 to 26,289.50 (Fri)", in the quiet grey,
  and "(Fri from 16:00)" when its ticks start after the session did; the tooltip names the date.
- **The IB is unchanged** (none on weekends and NYSE holidays): it shares no code with the profile.
- Engine: `VolumeProfile` option `keep` (the full session: over a trading day with no stock market session
  `advance()` does nothing; RTH: never moved by the clock or by trades outside RTH; the next session's first trade,
  or the next RTH trade, moves it), `startOfDay(d)`, `VolumeProfile.fromStore(store, opts)` (the last session with
  trades in the store; RTH looks back to the last RTH in it), `util.closedDay(d)`, and the CME calendar
  `util.cmeClosed(t)`, `util.cmeSessionDay(d)`, `util.cmeClosures(year)` (review 2 S5; the fake bridge's market
  hours use it). Without `keep` the engine counts as in 1.6.0.

### Tests

- New `test/order-account.test.js` (`orderAccount`: restored when allowed, Sim101 or the first allowed with the
  missed account named, nothing picked, junk, always an allowed account; live.js: every order path through `ready()`
  with the shown-account check, `TR.account` set only from `orderAccount`, the picker or cleared, Armed never from
  storage, the tab's account in sessionStorage first, the trading page not following other tabs, no 1.5 key; review 2:
  live.js's Cancel all code run on its own with the page stubbed, 20 orders sent by id through an Armed off, an
  account and an instrument switch, a second click, orders gone meanwhile, a Flatten, a drop, the account leaving
  the list, 3 orders with Armed off at once, the pace with other orders just sent, never over 8 in 1.1 s, nothing
  locked) and `test/vp-keep.test.js` (a Friday kept over the weekend, the switch at Sunday 18:00's first trade, RTH
  over a weekend, the full session on weekday evenings as 1.6.0, RTH through the weekday night, Thanksgiving,
  Christmas, `keep` off unchanged, `fromStore` over a weekend, Labor Day, Thanksgiving and a weekday night, the CME
  calendar; `ticksWanted` and `ticksMissing` as 1.6.0's, nt8/ as on main, no install advice). Review 3: the newest
  click first, the batch line's warning color, 6 a second, a refused cancel sent again, Flatten sent again once
  after a rate refusal (and not after a switch: the note says so)); a drag on an order in a Cancel all sends nothing.
- `test/fake-bridge.mjs --market-hours`: the sample on the real calendar (moved by whole weeks), no trades while CME is
  closed (`util.cmeClosed`), tick history counted back from the clock, as ChartBridge does. `--tick-shift-ms=137`
  stamps every trade that much later (a session's first trade at 18:00:00.137); `--version` sets hello's version. A
  minute's trades now add up to its bar's volume, as NinjaTrader's do (review 3 S3 checks the ticks against the bars).
- `npm run smoke:orders`, a 1.6.1 section: first visit on Sim101 with the ring and the note; pick, arm, reload with the
  PIN: back on the tab's account, Armed off; every order path on the restored account, with every message the page
  sent for that account; a stored account that is not a trade account (the fallback); two tabs, including the
  review's case (tab A with a DEMO-EVAL long and stop reloads after tab B picked Sim101 and comes back on DEMO-EVAL);
  the named other account; a dropped connection; the note cleared on Armed on and on trading lost; a pick while
  trading is off ("picked while trading was off"); the title and the pill at 1440 and 400 px. Review 2: a Cancel
  all of 10 (nothing locked, the state row counting down, every cancel for DEMO-EVAL); R15 an instrument switch
  300 ms into 30 (Armed off but usable, arm and Flatten on NQ at once, all 30 cancelled); R16 a drop 300 ms in (6
  sent, the note naming DEMO-EVAL MNQ and 14 still up after the reconnect and 7 s, gone once they are cancelled);
  R17 DEMO-EVAL leaving the list (the note says why, the fallback note keeps its 15 s, Dismiss); R18 Flatten 300 ms
  in (flat, nothing working, no cancel after it, no reject); R19 a second Cancel all (20 cancels in all, at most 6 in
  any second, no reject); 3 orders with Armed off in the same task (all 3 sent). Review 3: R26 (DEMO-EVAL long with
  30 orders, Cancel all, then Sim101 picked and its own Cancel all: Sim101's 3 are the first sent after its click;
  at 390 px the batch line, in the warning color, and "Other accounts ... DEMO-EVAL: LONG 1" both whole); R23 (Cancel
  all, Buy, Sell and Flatten within 300 ms: none refused, flat; a made-up rate refusal of Flatten: sent once more).
- `npm run smoke:vp`, new: Saturday and Sunday 12:00 on Range, 15s, 1m and 15m, Session and RTH (each asks 1.6.0's
  hours, and the profile is none or the part the ticks hold, said plainly), and a reconnect; a page with Friday's ticks
  (a test hook asks 72 hours, as a page left open since Friday) at Sunday 17:59:45: Friday kept over 18:00 on the
  clock, then Session on Monday's from the first trade while RTH keeps Friday's; Tuesday 17:59:45, RTH: Tuesday's
  RTH kept after Wednesday's first Globex trades; Monday and Tuesday 08:00 (1.6.0's hours, RTH's note); the most
  recent NYSE holiday with Globex trading at 12:00 and 14:00 (1.6.0's hours, Session the holiday's own session, RTH's
  note with no reload advice); the +137 ms first trade after a Monday holiday on Range (whole); Monday 17:30 on Range
  with the session's first 0, 1, 45 and 150 s missing (whole with none missing, else "(Mon from 18:00:03)" and so
  on, with the note); The Desk's embed through a relay serving 8 hours (a neutral note). `npm run smoke:embed`: a pick saved by another tab still followed by both
  mounted panes, and no account note or ring in the embed.
- **Changed because the old behaviour changed:** `smoke:vp`'s two legend checks now expect the day, " (Tue)";
  `smoke:orders`' trading-off tooltip check now expects the new tooltip text; review 2 replaced the first cut's lock
  checks (unit and smoke:orders) and its holiday and older-ChartBridge checks in smoke:vp, and 1.6.1's own weekend
  loads went again with Anthony's answers of 2026-09-30; review 3 made smoke:ib's
  "Reset to default" check wait for the repaint with its tab in front (it failed now and then, on main too). No other
  existing check changed;
  `test/order-ticket.test.js` and `live/order-ticket.js` are untouched.
- Order-path files changed: `live/live.js` (account handling, `ready()`, Cancel all, the chart's move and cancel
  handlers, Flatten taking its orders off a Cancel all, the order-action count in `send`, the title and pill) and
  `test/orders-smoke.mjs`. Unchanged: `live/order-ticket.js`, `live/pin.js`,
  `test/order-ticket.test.js`, `test/fake-orders.mjs`, `nt8/ChartBridgeOrders.cs`.

## ChartBridge 0.3.4 (2026-09-30): every trade carries its side

ChartBridge (nt8/) only: the page, the engine and the chart version are unchanged, and the page needs no change to
work with it. **Needs a recompile:** while flat, run `update-pc.ps1 -InstallChartBridge` (README: Keep this PC up to
date; it copies the files of the green commit on main, and only `ChartBridge.cs` changed), then compile in NinjaTrader
(F5). The first step toward cumulative delta (buy volume minus sell volume); the delta pane comes later.
Reviewed twice; the fixes from the reviews are marked "review" and "review 2".
- **The side of every trade, live and in the backfill** (`ChartBridgeSides`), by the rule Anthony approved: the
  exchange's aggressor flag if there were one (NinjaTrader 8 gives an add-on none, so that code is reserved); else the
  prevailing quote, at or above the ask a buy, at or below the bid a sell; else (between bid and ask, or no usable
  quote) the tick rule: up a buy, down a sell, unchanged the previous trade's side (Lee-Ready, kept over NinjaTrader's
  rule by Anthony on 2026-09-30). Each trade also says which method found its side, so the chart can show how much was
  inferred.
- **Wire format, additive:** a live `tick` gains `s` (1 buy, -1 sell, 0 unknown) and `sm` (0 none, 1 aggressor flag,
  2 bid/ask, 3 tick rule); each backfill trade becomes `[t, p, v, s, sm]`, the first three in their places. The live
  page reads `t, p, v` by name and by position, so it takes both unchanged (a node test feeds the new messages to its
  bar builder). The Desk's relay passes both through unchanged (the review checked it).
- **One tie rule, live and in the backfill** (review): the prevailing quote is the last bid and ask stamped strictly
  before the trade, on NinjaTrader's times. A quote at the trade's own time is not used (the quote change a trade causes
  shares its timestamp), a quote stamped after it never, and a quote over 60 s old is stale (tick rule, counted). Live
  used to take the quote in arrival order, so a trade whose own quote update arrived first could be called a sell by
  the quote; now a reload gives the same sides as the live chart, when NinjaTrader's live and historical times have the
  same resolution (with coarser history, a quote and a trade inside one step can differ).
- **The session** (Anthony, 2026-09-30; review 2): the tick rule starts over at 18:00 New York time (daylight saving
  included), live, in the backfill and after the seam: the first trade of a session between the quotes, or with no
  usable quote, is side 0.
- **Resets and bad prices** (review 2): a market data event with `IsReset` (NinjaTrader: after a manual disconnect, for
  its columns) is never a trade: the live quote is forgotten, nothing is sent, the first one is logged. A Last event at
  price 0 or below is ignored. Neither reaches the order code's last price any more (a reset of type Last at price 0
  could, making a long bracket's stop look passed for 2 s); the order code itself is unchanged.
- **Backfill:** tick charts ask for NinjaTrader's historical Bid and Ask ticks with the trades (at the same time).
  Review: only time and price are kept, size-only rows are dropped (the first row of each price and one every 5 s,
  each with the time of the last row it stands for, so a quote's age is exact), nothing is copied for a load that
  already went out, and the quote window is at most 24 hours (older trades: tick rule). Trades the quote history does
  not cover (before it, over 5 s past its end, or a quote over 60 s old) go by the tick rule; with no bid/ask history
  every trade does, and `/diag` and the Output window say so.
- **The quotes do not hold the chart up** (review): they get at most 2.5 s after the trades are in (was 15 s), and no
  wait at all when the trade request failed.
- **Order traffic first** (reviews 1 and 2): `ready` and the held live trades released after it go into the page's
  outbox as one entry, and order traffic (`order`, `orders`, `position`, `reject`, `trading`, fills, `status`, `pong`,
  `hello`) has its own lane, sent at the next message boundary ahead of queued market data, each lane in order. An order
  reply sent during a 20,000-trade release now arrives in under 1 ms (was up to 4 s).
- **A page more than 5 s behind is reconnected** (review 3; Anthony: "just a reset"): when the oldest market data waiting
  for a page has waited over 5 s, ChartBridge closes that page, which reconnects on its own without the PIN and reloads
  (Armed off). One Output line gives the lag. A load's history and ticks chunks do not count as lag while they go out.
  This replaces a limit of 5,000 waiting messages (0.3.3; it closed a page after a long release in a busy market) and
  of 50,000 (the second 0.3.4 round; it let a slow page fall about 17 s behind). A page that stopped reading is still
  closed after a 2 s stuck send with 5,000 waiting. `/diag` `pages` shows each page's queue and lag. Review 4: the time
  spent sending the page's own bulk data (a load's chunks and the held trades released after `ready`) is not counted
  as lag, so the reload after a close at 3,000 trades a second (about 90,000 held trades) does not close itself again;
  a close always aborts the connection, so the page sees it and reconnects (a close between two sends used to leave it
  connected, silent and Armed); and a load queues its chunks at most three ahead of the page, so a loading page holds
  about 4 MB of them, not the whole load (Range 40 over 28 hours was about 295 MB).
  The price of not counting the release (review 5): right after a load the chart can run behind by up to the release's
  length plus 5 s before the rule acts (review 5 measured 4.4 to 14.3 s on healthy pages at 3,000 trades a second),
  while trading stays enabled. Sending recent ticks first (the next step, branch live-first) is what shrinks the release.
- **Sends never throw** (review 3): a message racing a page's Close is dropped quietly (it used to throw out of the loop
  sending an order, position or fill update to every page, so the pages after it missed it); a failed send closes the
  page so it reconnects.
- **The seam (0.3.3) is unchanged:** the side takes no part in matching held live trades against the backfill, so a
  trade the live and the history quote call differently is still sent once (with the backfill's side). Review: the
  released trades' tick rule continues from that backfill copy, not from the dropped live twin.
- **`/diag` `sides`:** per instrument, live counts by method, `liveTieChanged`, `quoteAfterTrade`, stale quotes, the
  latest quote and whether NinjaTrader's own e.Bid/e.Ask on each trade match it; for the last load, counts by method,
  the Bid and Ask history (rows sent and kept, window, copy time, first and last times, request result), trades before,
  after, between the quotes and with a stale quote, `tieChanged`, the time resolutions, and NinjaTrader's own bid/ask
  stamps on the last 2,000 trades (usable, like its fill-in, agreeing with ChartBridge's side).
- **Unchanged:** orders, the PIN, network rules and fills (`ChartBridgeOrders.cs` and `ChartBridgePin.cs` untouched).
- Research with sources: `nt8/PROTOCOL.md`, Trade side (NinjaTrader's help for MarketDataEventArgs, Order Flow
  Cumulative Delta, historical Bid/Ask series and Tick Replay).
- Tests: the Mono harness (`check/SidesHarness.cs`, run by `npm run check:orders`) checks the rules (at, above, at and
  below the bid, between, no quote, one side, crossed, float noise, tick rule sequences with unchanged prices), the
  live tagger (the trade's own update first, an update stamped after the trade, stale, reset, a burst of 800 updates at
  one time), live and backfill giving the same sides on the same trades, the 18:00 ET session (the reopening print,
  live, backfill and after the seam; the DST days), the as-of join (ties, no look-ahead, missing history, shorter
  history at either end, a hole in the middle, whole-second quotes, NinjaTrader's stamps), the thinned quote series
  (same sides as every row, also at the 60 s edge over 200 made-up histories; 1,000,000 rows copied in about 25 ms),
  the two send lanes (an order reply during a 20,000-trade release at 20 and 200 us a message in under 1 ms; 1,500 and
  3,000 live trades a second after `ready` without a close; lane order; a stuck page and a page 50,000 behind still
  closed; Send after Close), resets and prices of 0 never reaching the order code, and whole loads through Subscribe
  and the live handler (the quote requests, the answers in any order, refused, empty, shorter, never coming, a failed
  trade request, the 24-hour window, a resubscribe during the quote wait, minute charts, the seam with sides that
  disagree, 6,000 and 20,000 held trades released to a page draining at a socket's pace, `/diag`). The 0.3.3 seam
  cases run unchanged. `test/trade-sides.test.js` checks the page's parsing and bar building with the new messages,
  and the fake bridge, which now sends sides (`--no-sides` for the old format).

## 1.6.0 (2026-09-29): the Indicators menu "E2", a chip strip per pane, one account picker, and the volume profile

Page and engine; works with ChartBridge 0.3.2 and 0.3.3, no recompile. The engine adds the volume profile (below) and
`getMarkers()`; with the profile off it draws exactly as 1.5.3. Run `nt8\install.ps1` again after pulling. The Desk gets it with the new `live/live.js`, `live/live.css`,
`live/order-ticket.js` and `src/chart-engine.js`.
- **The menu Anthony approved in the design canvas (E2)**, one per chart pane, from the same Indicators button (its
  count now reads shown/on this chart, "4/5"): a search box, focused on open, that matches names and short names
  (vwap; ib, ibh, ibl; pdh, pdl, onh, onl, levels; vol, volume; fills); Enter adds or shows the first match and never
  hides it (review); a Recent line with the last 5 used; "On this chart" with every indicator on the pane, each with
  a show or hide switch (hiding keeps it and its settings), its swatch, a pin for the chip strip, a gear for what it
  does (one panel open at a time) and an x that takes it off the chart; then the groups, folded on every open, one open
  at a time: Price (VWAP, Levels, Initial balance), Volume (Volume bars, Volume profile) and Trades (Fills), each with a + and the gear (no pin: pins are only on
  rows on the chart, Anthony); "Coming: cumulative delta, time and sales"; and "Hide all (n)", which becomes "Restore"
  and brings back the same mix, not everything. Saved sets are not in this build. The search is cleared when the menu
  closes (review).
- **Names** (Anthony): "Initial balance" (chip IB; "IB 1h" before) and "Volume bars" (chip VOL) in the menu, chips,
  status line ("Initial balance not shown: ...") and docs. The legend's "Vol" is the bar's volume and stays.
- **Chip strip** beside the button: pinned indicators only, **at most 6** (Anthony). An indicator added gets a chip
  while there is room; added to a full strip it gets none, and pinning onto a full strip is refused, each with a short
  note in the menu ("The chip strip holds 6: unpin one to pin another."). One click shows or hides. Shown: filled,
  solid border, its color line; hidden: no fill, dashed border, grey text and line (not only a color change). The
  strip always keeps room for six one-letter chips and shows the names only when that adds no toolbar line, so it
  never wraps and pinning or unpinning never moves the order bar or the chart (review N4; toolbar heights at 1920,
  1680, 1440, 1280 and 1024 px are those of 1.5.3).
- **One account picker** (Anthony). The order bar's Account picker is now the one account control, larger (600 13px
  mono, 34 px): orders go to it, and the chart marks **its fills only**. There is no "All accounts" any more and no
  fills filter anywhere else (the 1.6.0 draft had one in the Fills gear, hidden: review B1). With trading off the
  picker still works: it lists every account ChartBridge knows and switches the fills (the other order controls stay
  off, and nothing can be sent). With no order bar (a mounted chart such as The Desk's, or ChartBridge 0.2) a compact
  Account picker sits in the toolbar. Saved in `live-account-v1`, per prefix; a 1.5 `live-fill-account-v1` choice is
  read once when there is none ("All accounts" means none picked). Charts with one prefix follow each other's pick
  (the Desk's panes at once, other tabs through the storage event); a saved account ChartBridge no longer lists reads
  "(no longer listed)". The trading page shows no toolbar picker while connecting, so the toolbar does not jump. The
  picker's tooltip says what it does now: with trading off, "this only picks whose fills the chart marks". After an
  empty `hello` (no connected account yet) the picker is enabled again when the sign-in turns trading on (review 2,
  S1). The order path is unchanged: while trading, the
  order account is chosen exactly as before (Sim101 first, never from storage), the Armed switch still turns off when
  it changes, and nothing new is sent to ChartBridge.
- **The live trade always stays visible** (Anthony). Hide all includes Fills, and hiding Fills hides past fills and
  trade marks, but never the open trade: its entry fills stay marked (`OrderTicket.openEntryFills`, checked against
  the position ChartBridge reports while trading), and the position line and label, working orders and stop and
  target lines were never indicators. The Fills gear says so.
- **"/"** opens this chart's menu, with the focus in its search box, when the focus is inside the chart, or with
  nothing focused, the chart under the mouse (review N6: never while a host dialog or anything outside the chart has
  the focus). Never while a box has the focus (order quantity, bracket ticks, range size, a host's fields) or with
  Ctrl, Alt or Cmd; no chart or order-bar key used "/", and the PIN pad still takes every key first. Arrows move
  through the menu; Escape closes it and puts the focus back where it was.
- **The panel opens below the order bar** (review N5), so the Armed switch, the account and the position readout stay
  in view at every width; its list scrolls inside when the space is short, and it never gets wider than its pane.
- Accessibility: real buttons, `aria-pressed` and `aria-expanded`; switch and pin labels say what a press does
  ("Hide VWAP", "Unpin VWAP from the chip strip"); `aria-controls` only while its panel exists; one live region for
  the result count and notes, changed only when its text changes (review N8).
- **Saved per pane** in `live-indicators-v2` (`{ <paneId>: { ind: { <id>: { on, shown, pin } }, recent, restore }
  }`), per storage prefix (The Desk's `desk:` keys stay its own). What a click means is worked out from what the tab
  shows and saved as that fixed result on a fresh read, so two tabs never undo each other and a tab never saves the
  opposite of what it shows (review S1: the switch, +, Recent, Enter and Hide all were saved as relative toggles).
  Showing (the switch, a chip, Enter, Restore) writes "on the chart and shown", so even one another tab took off is
  drawn after a reload as it is now (review 2, N7).
  **Carried over once** from `live-indicators-v1` (left in place): every indicator draws exactly as before and an
  explicit off stays off. On the main pane all five stay on its chart, pinned, the ones that were off hidden; on any
  other pane only the ones that were on are on its chart. A damaged `live-indicators-v2` is carried over from v1 again
  (review N3). New panes start with nothing on (Anthony's rule); the main pane with the five on.
- **Open for Anthony** (review 2, S2, unchanged from 1.5.x): after a reconnect, or when trading comes on after the
  sign-in, the order account goes back to Sim101 (or the first allowed account), not the one in use; Armed is off after
  it and the picker shows the real order account. Which account should a load or a reconnect start on?
- **Going back to 1.5.x** (review N2): 1.6.0 never writes `live-indicators-v1`, so a 1.5.x page opened afterwards (or a
  1.5.3 tab left open) shows the set from before the upgrade, and what it saves is not read by 1.6.0 again. Nothing is
  lost; each version keeps its own key.
- Works the same in `ChartLive.mount`, read only included (nothing is sent to ChartBridge for indicators or the
  account).
- Tests: `test/prefs.test.js` (add, show, hide, remove, pin, the 6-chip cap with the auto-pin and the refusal, Recent,
  Hide all and Restore, counts, two tabs on different and on the same indicator and both pressing Hide all, junk in
  storage, search; the migration: explicit offs, a main pane saved before 1.5.3, other panes, junk, a damaged v2,
  read once, per prefix); `test/order-ticket.test.js` (`openEntryFills`: flat, scaled out, turned over, the reported
  position). `npm run smoke:live` (search and Enter that never hides, the switch by Space with its label, one settings
  panel, chips, Hide all and Restore, pin, x and +, the cap note, "/" and a clean reopen, "/" ignored in a box, reload,
  the toolbar account picker with the fills always its account's, one-letter chips at 400 px), `npm run smoke:orders`
  (the order bar's picker switching the fills; Hide all and hidden Fills with an open position and its stop and
  target: the position, both legs and the entry fill stay; trading off: only the picker works and the fills follow it,
  remembered; ChartBridge 0.2: the toolbar picker), `npm run smoke:embed` (the embed's toolbar picker and its fills,
  saved under the prefix; "/" by focus, by hover with nothing focused, and not with a host control focused; a 351 px
  pane with one-letter chips on one line and the menu inside it; a 1.5.3 embed's indicators carried over under its
  prefix), `smoke:settings` and `smoke:ib` updated.

### The volume profile (1.6.0)

- **The volume profile, drawn** (Anthony's ruling 2026-09-29): the session's volume per price on the right edge of
  the plot, behind the candles (in front of the grid, behind volume, levels, VWAP and candles), 1-tick rows, the POC
  and the 70% value area highlighted. The POC row is 25% of the plot width (`VP_WIDTH`), every other row in
  proportion. Colors are theme values (`vpRow` `#141C26`, `vpValue` `#212C3B`, `vpPoc` the value-level gold
  `#E0B45A`); on another ground the rows are mixed from the ground (7% and 14% toward the ink) and the POC moves
  until it reads at 3:1 on the value-area rows, built once per theme change like the rest. Candles over the rows read
  lower than on the bare ground: on the default ground bear 1.99:1 over the value-area rows and 2.42:1 over the
  others (2.77:1 on the bare ground), bull 4.70:1; the lowest over the presets and odd grounds tested is 1.76:1 (bear
  on Blue-grey); what floor they should keep is open for Anthony. Rows thinner than a device pixel share it (the
  longest bar there, the POC always shown), and the POC bar is at least 2 CSS px tall (`VP_POC_MIN`), centred on its
  row (review; it was a 1 device px hairline at 1-tick rows). The bars are laid out by `util.profileRects` once per
  change of the profile, the view or the size, kept as rectangle lists and filled with `fillRect`; the profile's rows
  are read once per version (`VolumeProfile.columns()`, cached). While trades flow the profile changes with nearly
  every frame, so in practice that is a rebuild per frame (about 700 in a 10 s busy window), costing well under a
  millisecond; with no trade and no view change nothing is rebuilt.
- **Off by default on every pane, added from the Indicators menu** (Volume group, with a +) as the indicator `vp`
  ("Volume profile", chip PROFILE, letter P), registered like the others: search finds it by vp, profile, poc, vah,
  val and value area; it gets a chip while the strip has room (with the main pane's five that makes six, a full
  strip); Hide all, Restore and the two-tab rule cover it like the others. The carry-over from `live-indicators-v1`
  reads it like the others: a 1.5.3 save never has a `vp` key, so the profile starts off after upgrading from 1.5.3;
  a save from the unreleased profile test build that had it on keeps it on (shown and pinned, the main pane's sixth
  chip).
- **Session or RTH** (Anthony): the full session from 18:00 ET, or RTH, 9:30:00.000 up to (not including)
  16:00:00.000 ET of the trading day (`VolumeProfile` option `rth`; the same window as the chart's RTH shading and
  sessionLevels; none on weekends and NYSE holidays, the IB's rule; the RTH profile empties at 18:00 and stays empty
  until 9:30). On NYSE early-close days (the day after Thanksgiving, Christmas Eve and July 3 when they fall Monday to
  Thursday; `util.nyseEarlyCloses`, `util.rthClose`) RTH ends at the 13:00 close, not 16:00 (review); the chart's RTH
  shading still runs to 16:00 on those days. There was no option mechanism for indicators, so there is one now: `LivePrefs.INDICATOR_OPTIONS`
  (`{ vp: { session: ['full', 'rth'] } }`), saved per pane in `live-indicator-options-v1`, set with
  `setIndicatorOption('vp', 'session', 'rth')` on the handle `ChartLive.mount` returns (and read with
  `indicatorOptions('vp')`; live/EMBED.md; it returns false, never throws, for any name that is not an option,
  including inherited ones such as `toString`, and a pane id such as `__proto__` is stored as a plain key), and in the menu the Volume profile's gear panel: "Hours", Session or RTH (the
  toolbar's segmented style at 11 px), with a line saying what the choice counts. A pick is always saved as what the
  tab shows, on a fresh read of that pane's field, also when the tab already shows it: a second tab still showing RTH
  after another tab saved Session saves RTH again, so the next load draws what it showed (review S2).
- **Legend:** "POC 26,150.50 · VA 26,101.50 to 26,289.50" (the POC price in the gold) while the profile is on and has
  trades.
- **Data:** built from the page's TickStore at `ready` (when on), when switched on and when Session / RTH changes,
  then each live tick is added right after the store's push, so it holds what the store holds; it moves to the new
  session at 18:00 ET on the clock (before the first trade). It does not depend on the bars, so changing the view
  keeps it. 1m and longer views that loaded no tick history (the page subscribed on one: tickHours 0) have only the
  live trades: the profile starts at the first live trade after the page went live, and the status line says so in
  its quiet grey ("Volume profile from 13:00 ET: this view loads no tick history, ..."). It also says when the tick
  history does not reach back to 18:00 (9:30 for RTH), for example the 8 hours of the 15s and 30s views late in the
  day, and "Volume profile (RTH) starts at 9:30 ET." before the open. ChartBridge is unchanged.
- Engine API: `setProfile(profile | null)`, `getProfile()`, layer `vp` (default false), `stats().profileBuilds`,
  `VP_WIDTH`, `VP_POC_MIN`, `util.profileRects`, `util.nyseEarlyCloses`, `util.rthClose`; `VolumeProfile`: option `rth` (with `rthStart`, `rthEnd`), `inRth(t)`,
  `startOf(t)`, `outside` (trades outside the RTH window, not counted in `skipped`), `columns()`; theme keys `vpRow`,
  `vpValue`, `vpPoc` and the derived `vpPocText`.
- Tests: `test/vp-draw.test.js` (RTH edges at 9:30:00.000 and 16:00:00.000, the overnight, four DST dates through
  `zoneSeconds`, a weekend, Labor Day, seven early-close days (12:59:59.999 in, 13:00:00.000 out) and the days next
  to them, the early-close calendar 2019 to 2026, RTH from the TickStore against a hand filter; `columns()` and its
  cache; the geometry: right edge, POC width, the POC's 2 CSS px at dpr 1, 2 and 3, row heights and gaps, sub-pixel
  rows, rows in view only, volume 0; the colors on the presets and odd grounds; candle and VWAP contrast over the
  rows on every ground and preset, measured and reported (`--test-reporter=tap` shows the table), held only to the
  current values, not to a floor; on a stand-in canvas: only with the layer, drawn after the grid and
  before the volume bars and candles, rebuilt once per change and not per frame); `test/prefs.test.js` (the `vp`
  indicator and its option, per pane, refused values; inherited names and `__proto__`, `constructor` and `toString`
  as pane ids, with Object.prototype untouched; the carry-over of a v1 save without a `vp` key and with `vp` on,
  under the 6-chip cap); `npm run smoke:vp` (NQ Range 40 on sample data at 13:00 ET:
  off by default, on from the menu, the POC row's pixels from the right edge at about 25% width, value-area and
  other rows at the edge, nothing in the left half; the profile equal to every trade the page received, for the
  session and for RTH, also after 2.5 s of live trades; Session and RTH differ in totals, legend and pixels; both
  choices after a reload; 5m keeps it; the POC bar at least 2 CSS px; a mounted pane's `setIndicatorOption` under
  `desk:`, and false with no throw for inherited names; two tabs: a stale tab's RTH saved again after another tab's
  Session, the other keys kept, and a new load drawing RTH; a 1m first load with its note). The live, embed, settings
  and IB smokes count what is on the chart (the profile off).
- **Performance** (`npm run smoke:perf`, NQ Range 40, 150 trades a second with bursts of 450, three loads of 10 s
  each, headless Chromium on the build box; the smoke now runs with the profile on, `PERF_SMOKE_VP=0` for off,
  `=rth` for RTH at 13:30 ET). Frames over 50 ms per load, and the chart's own frame time:
  - 01:30 ET (1.81 million backfill trades), profile off: 0, 0, 0; 0.91 to 1.05 ms.
  - 01:30 ET, profile on (Session, 476,800 contracts): 0, 0, 0; 0.95 to 1.06 ms.
  - 13:30 ET (1.11 million trades at 17 a second), profile off: 0, 0, 0; 0.93 to 0.95 ms.
  - 13:30 ET, profile on (RTH, 410,500 contracts): 0, 0, 0; 0.98 to 1.12 ms.
  The difference is within this box's run-to-run noise: the review's own profile-off run had 3 frames over 50 ms in
  one load and a slower frame than its profile-on run. A first cut that drew the bars as Path2D paths had 1 frame
  over 50 ms in two of three loads; filling rectangles removed that. Not measured in the smoke: building the profile
  from the store when it is switched on or Session / RTH changes is one task of about 40 to 70 ms for 1.8 million
  trades on this box (the review's figure), longer on a slower PC.
- **Open for Anthony:** (1) the profile holds the trading day of the clock, so over a weekend and in RTH mode from
  18:00 to the next 9:30 it is empty (like the IB): should it keep the last session (or the day's RTH) up instead?
  (2) RTH counts nothing on NYSE holidays (Globex trades to an early halt); right? (3) Minute views loaded without tick history start the profile at the first live trade: should the page ask
  ChartBridge for ticks back to 18:00 whenever the profile is on (a slower load), or keep the note? The 15s and 30s
  views ask for 8 hours, so late in the day they start partway too. (4) The 25% width and the colors are my picks.
  (5) The legend line does not say Session or RTH (its tooltip does): add a tag? (6) The POC shares the gold of the
  prior day's VAH and VAL lines: keep it, or a different gold? (7) The candle floor over the profile rows (above).
- **Volume profile, the compute core** (`ChartEngine.VolumeProfile` in `src/chart-engine.js`). A session volume profile from trades (t, price, size): rows at the tick (NQ 0.25) with optional grouping of N ticks
  per row, all in whole ticks; total volume; POC (ties go to the row closest to the middle of the profile, then the
  lower); value area high and low for a set share (default 70%) by the CBOT method (from the POC, add the larger of
  the next two rows above or the next two below, both when equal). One profile per trading session, emptied at the
  same 18:00 ET boundary as the range bars and VWAP (the engine's `tradeDay`). `add` is amortised O(1); POC and value
  area are cached until the profile changes. Only finite numbers are taken (null, strings and booleans are left out
  and counted). Measured with Node 22 on 500,000 trades: 7 to 70 ms to build (the first build in a process is the
  slowest), 0.02 to 1.1 ms for the first POC and value area after it (about 7 ms on one cold run elsewhere), and
  about 10 nanoseconds once cached.
- Built from the page's TickStore at `ready` and then from each live tick, so it holds exactly what the store holds.
  A trade at the moment ChartBridge started the tick backfill could come both in the backfill and as a held
  live tick and be counted twice (in the range bars too); ChartBridge 0.3.3 settles that seam (below), with the page
  unchanged.
- No buy/sell split: ChartBridge's ticks carry no aggressor side. Open questions for Anthony are listed in the code
  comment. Tests in `test/volume-profile.test.js`.

## ChartBridge 0.3.3 (2026-09-29): the backfill and live trades meet at one seam

ChartBridge (nt8/) only: the page, the engine and the chart version are unchanged, and the page needs no change to
work with it. **Needs a recompile:** run `nt8\install.ps1` again (only `ChartBridge.cs` changed), then compile in
NinjaTrader (F5). From the review of the volume profile core (S1, the seam), which proved the double count on the
page side; then reviewed on its own (four fixes below, marked "review").
- **The seam, one rule** (`ChartBridgeSeam.Dedupe`). Live trades are held from the subscribe until the backfill
  is sent; the backfill is what NinjaTrader has when it answers, so the two overlapped and a trade in the
  overlap reached the page twice (range bars, the forming minute, VWAP and volume; trades have no id, so the page
  cannot tell). Now, before `ready`, ChartBridge drops every held trade earlier than the last backfill trade (T).
  At exactly T it drops as many as the backfill has there with the same price and volume. Both sides are compared
  on NinjaTrader's own trade times, never the PC clock, at the coarser resolution of the two (millisecond, or whole
  seconds when at least 20 trades near the seam are all on whole seconds, or a shorter backfill has every trade on
  a whole second).
- **Review: at whole seconds, trades held after the answer are never matched at T.** At whole-second
  resolution, a load that finished inside the backfill's last second dropped a real trade in about one busy
  load in five (the review's simulation, rerun with a sound random generator). ChartBridge now counts the trades
  held when NinjaTrader answered (`heldAtAnswer`, right after copying the answer) and at whole seconds only those
  can match. Keeping every held trade at T instead would double count 20 to 80 trades a busy load, so that was
  not done. At millisecond resolution every held trade may still match (re-review: exact whatever order
  NinjaTrader delivers in). One held trade on a whole second no longer makes the comparison whole-second.
- **No gap from the PC clock.** The tick request ends 60 minutes past now. NinjaTrader's help says BarsRequest
  dates are turned into whole trading days, so the time should not cut the backfill anyway; the margin covers a
  connection that does, even with the PC clock behind the data. A request ending in the future that is refused,
  or (review) answered with no trades at all, is asked once more ending now (as 0.3.2).
- **The forming minute meets at the same seam.** The history is now split: the minute history's last bar is sent
  last, in its own `history` message, rebuilt from the same trades the held ones are matched against. Review: a
  trade at exactly hh:mm:00.000 stays in the bar that ends then (time bars are stamped at their close; believed
  to be NinjaTrader's rule, a live check), and when the rebuilt minute has less volume than NinjaTrader's (the
  trades lag), NinjaTrader's bar is kept. Minute and hour charts (no tick backfill) ask for the last 20,000
  trades for this only; they are not sent to the page. `ready` waits for that answer: ChartBridge's own work on it
  is about 1 ms; NinjaTrader's time to answer shows in `/diag` `loadMs`. When those trades do not cover the
  minute, NinjaTrader's bar is kept and every held trade is released, as before.
- **A newer subscribe wins** (review: checked before every chunk). Once the page subscribes again (say, for more
  tick hours), no further `history` or `ticks` chunk or `ready` of the older load is sent. Chunks already queued
  can still arrive, so `history`, `ticks` and `ready` now carry `sub` (the page's subscribe id if it sends one,
  else ChartBridge's count, as plain digits: `007` comes back as `7`); the live page does not use it yet
  (follow-up).
- **`/diag` `seams`:** the last 20 subscribes with the last backfill trade time, the first held and first
  released trade times, `overlapMs`, held, held at the answer, dropped as duplicate (older, same time),
  `droppedAfterAnswer`, `olderAfterAnswer` (a late delivery by NinjaTrader), released, the resolution, load time, NinjaTrader's and the rebuilt volume of the forming
  minute and whether it was rebuilt, so a live PC can confirm the seam.
- **Still open** (in `nt8/PROTOCOL.md`, Backfill and live): a gap if NinjaTrader's history lags its live data;
  the whole-second case where the callback lags NinjaTrader's snapshot inside the trade's second; the minute
  boundary rule (a recipe in PROTOCOL.md) and the order of NinjaTrader's answer against its live events
  (`olderAfterAnswer`), both to check on a live PC; stale chunks until the page uses `sub`; the page's own
  start-inclusive minute bars (page side, since 0.3.2); the pre-existing 5,000-message outbox per page.
- **Unchanged:** orders, the PIN, network rules and fills.
- Tests: the Mono harness (`check/SeamHarness.cs`, run by `npm run check:orders`) checks the rule as a pure
  function (overlap, no overlap, a multiset at the last time, all held older, none older, empty backfill, empty
  hold, whole-second against millisecond times, float noise in prices, trades held after the answer) and the whole
  load through ChartBridge's own Subscribe and live-trade handler with the stand-in BarsRequest answered by hand:
  the review's example now adds up to the true volume 10, the order on the wire, the tick request past now and the
  retry (refused or empty), minute charts, the minute boundary and a lagging rebuild, a stale load and a
  resubscribe mid-send, `sub` (and leading zeros), a short whole-second backfill, trades held after the answer
  at both resolutions, empty answers and `/diag`. Each review's new cases failed on the commit before its fix.

## 1.5.3 (2026-09-29): the 1-hour Initial Balance, and a chart background of any color

Page and engine only; nt8/ is unchanged and ChartBridge stays 0.3.2. Run `nt8\install.ps1` again after pulling (it
copies the page and engine files); no NinjaTrader recompile. The Desk's embedded chart gets both with the new
`src/chart-engine.js`, `live/live.js` and `live/live.css`.
- **IB 1h** (Anthony): today's high and low from 9:30:00 up to 10:30:00 New York time (DST-aware, like the rest of
  the chart), named "IBH" and "IBL", drawn from the 9:30 bar to the right edge (Anthony), in long dashes (12/5, a
  pattern no other level uses) while forming, moving with each new high or low; solid from 10:30:00 for the rest of
  the trading day (until 18:00). Before 9:30 nothing is drawn for today, and only today's IB is ever drawn. The
  high is the brighter orchid `#F7C6EC`, the low the orchid base `#E58BD2` (Anthony), 1.59:1 apart, in the level
  style (name at the right edge, outlined tag on the price axis; merged names as in 1.5.2, one string in the first
  level's color).
- **The data rule:** the IB is always computed from the 1-minute bars the page holds in every view (NinjaTrader's
  1-minute history, then bars built from the live trades), never from the bars on screen. Both edges are whole
  minutes, so no 1-minute bar straddles 9:30 or 10:30, and each 1-minute bar's high and low are exactly those of
  its trades: a trade at 10:29:59.999 counts, one at 10:30:00.000 does not, and the IB is the same on 1m, 15s,
  30s, 5m, 15m, 1h and Range bars, from the backfill or live, after a reload, and in `ChartLive.mount`. A 15-minute,
  1-hour or Range bar can run past 10:30, so bars as drawn would leak later prices; the engine's `initialBalance`
  refuses bars that straddle an edge. Ticks are not used even when a view has them loaded: they give the same
  numbers at whole-minute edges when NinjaTrader's minute and tick histories agree, and using them only in the tick
  views would let the IB differ by a tick between Range and 1m when they do not.
- **Shown only when it can be exact** (review S2): the 1-minute history must hold a bar from today's session (from
  the 18:00 start) ending at or before 9:30, and every minute from 9:30 up to the one in progress (to 10:29 once
  locked). History that starts after 9:30, yesterday's bars followed by today's from 9:45, a missing minute inside
  the hour, or data that stopped (a connection lost, also before 9:30; the check also runs while offline), all draw
  nothing, and the status line says why in its quiet grey (for missing minutes, that a reload fetches the history
  again). Weekends and NYSE full-day holidays (the NYSE's rules, including observed
  days; Globex trades on most of them, but there is no 9:30 open) draw nothing; a holiday gets a note naming the
  day, a weekend none. What cannot be seen from bars: a minute that has a bar but lost some of its trades.
- **Its own Indicators entry, IB 1h**, per pane, independent of Levels: on for the main pane (also a main pane saved
  by an earlier version), off for a new pane (Anthony's rule). The count now reads out of 5.
- **Background** in the Colors panel: presets Dark (the current `#080B10`, still the default), Black, Blue-grey
  `#1B2433` and Light `#F5F7FA`, and a picker and hex box for any color (`#RGB` shorthand accepted; anything else is
  marked invalid and not applied). On the default ground every color is the locked palette, key for key. On any
  other ground the engine builds the theme once per change (never per frame): grid, axes, text and tags are mixed
  from the ground toward a light or dark ink, and every colored mark (candles, VWAP, levels and their names, trade
  sides and results, drawings) keeps its hue where it can and moves just enough to read (text 4.5:1, strong text
  7:1, lines 3:1, candle bodies 2.5:1). Saved with the other colors (`live-colors-v1`), one field at a time, per
  storage prefix, so The Desk keeps its own and a second tab never undoes it.
- **Buy and sell keep their green and red on every ground** (review 2, S1): fill markers, trade entries, order lines
  and labels, the position's side word and the legend's last fill are always drawn in the chosen colors (`#3DDC97`,
  `#FF7A7A`). Where one does not read on the ground, marks and lines get an outline (3:1) and text a halo (4.5:1) in
  the house near-black or near-white, whichever stands out more from the ground. On the default ground nothing
  changes.
- **Other pairs stay apart on every ground** (review S1): bull and bear, profit and loss, and the IB high and low.
  On a ground near mid-grey (about `#6A6A6A` to `#8A8A8A`, and mid-luminance colors) nothing keeps its hue at 4.5:1.
  A pair that would merge is first parted by pushing the one farther from the ground further; if that cannot part
  it, the lighter goes toward white and the darker toward black. Each then reads at least 3.5:1 (the floor itself
  where the ground allows). The IB high stays the lighter, at least 1.5:1 apart on every preset (1.55:1 on Light)
  and 1.25:1 anywhere. Checked over all 256 greys and 20,000 random grounds. The other levels can still come out the
  same color on such a ground; their dash patterns and names tell them apart.
- **A clearly light ground takes the page light** (Anthony): the toolbar, menus, Colors panel and status line follow
  the ground, with the same floors (text 7:1, secondary text and accents 4.5:1 on the darkest surface they sit on;
  `ChartEngine.util.chromeColors`). Clearly light means 9:1 or more against the house near-black `#080B10` (greys
  from `#B0B0B0` up, the Light preset); mid and dark grounds keep the dark house chrome.
- **The order bar never changes** (review 2, B1): on every ground, light chrome or not, it looks exactly as in 1.5.2
  (dark bar, green Buy, red Sell, the amber Armed switch and tint). It keeps the house colors and sits on the house
  ground. Checked by computed style on the presets and all 256 greys, off and Armed.
- `legible` (1.5.3): it now moves toward black on a light ground (before it always lightened, which on a light
  ground made text worse), and it checks each step as drawn, in whole RGB steps. On dark grounds the stepping is the
  same as before, but because the rounded color is now what is checked, a few custom colors come out one 5% step
  different: one step further where the old rounding landed just under 4.5:1 (old `#AB3EB1` gave 4.499:1), and in
  some cases one step earlier (old `#6F4041` gave `#9A797A` at 5.06:1, now `#937071` at 4.50:1). The defaults and the
  three presets are unchanged.
- The Colors panel opens left-aligned when right-aligned would run off the page (the Colors button wraps to the
  start of the toolbar's second row at 1440 px wide).
- Engine API: `initialBalance`, `ibLines`, `rthDay`, `nyseHolidays`, `onGround`, `markOnGround`, `pairOnGround`,
  `distinct`, `mix`, `chromeColors`, `CHROME_VARS` in `util`; `BACKGROUNDS`, `FLOOR`, `PAIR`, `IB_FORMING_DASH`;
  `getLevels()`; a level may carry `layer` ('ib'), `from` (drawn from that time) and `tone`; `colors()` adds
  `text2`, `legendBg` and `ground`; `getTheme()` returns the colors as chosen; `stats().themeBuilds`.
- The IB high was `#F5BDE8` in the first cut (1.49:1 from the low); it is `#F7C6EC` now.
- CI runs `npm test` on Linux and Windows (`windows-latest`); the repo keeps no lock file, so it installs with
  `npm install --no-package-lock`.
- Tests: `test/ib.test.js` (forming, the lock at exactly 10:30:00 with trades at 10:29:59.999 and 10:30:00.000, four
  DST dates, straddling 1-hour, 40-minute and Range bars, backfill against live at every load minute, coverage:
  history from 9:45, yesterday plus 9:45, a 9:40 to 10:10 hole, a missing 9:30, data that stopped; weekends, the 2026
  NYSE holidays and early closes, the 2022, 2026 and 2027 calendars); `test/theme.test.js` (the default is the 1.5.2
  palette key for key; every role and every pair apart on the presets, all 256 greys, the extremes and 2,000 random
  grounds; the IB layer, colors and 9:30 start on the canvas; the light page chrome at its floors on 300 light
  grounds; the theme built once per change); `npm run smoke:ib` (the page and a mounted chart on a chosen New York
  time: forming at 10:00 on every view and after a reload, drawn from 9:30 by pixel, locked at 11:15, nothing at
  9:00, on a Saturday, on Labor Day or with history from 9:45; the four presets and picked colors, `#abc` and an
  invalid entry, buy and sell apart on `#767676`, the light toolbar at its floors, a reload, a second tab, the
  embedded chart's own key, Reset). The live, embed and settings smokes count five indicators.
- **Open for Anthony:** after 18:00 the day's IB is no longer drawn (the Globex evening belongs to the next trading
  day); say if it should stay up until the next 9:30. If ChartBridge is unreachable across 10:30 the IB disappears
  (minutes missing) and comes back with the reconnect's history.

## 1.5.2 (2026-09-29): ChartBridge 0.3.2, a PIN on ChartBridge's own page

ChartBridge (nt8/), the standalone page and the engine file (`src/chart-engine.js`, its version, shown in the
legend). **This release needs a recompile:** run `nt8\install.ps1` again (it now also copies `ChartBridgePin.cs`,
`live/pin.js` and `live/pin.css`, and the page and engine files), then compile in NinjaTrader (F5). A chart mounted
with `ChartLive.mount` (The Desk) behaves as in 1.5.1. The first time the page opens
on each PC, it asks for a PIN to be set; nothing streams to it until then.
- **A 4-digit PIN on `http://localhost:8765/`** (Anthony's design, a kid lock): "Set a PIN" once per PC, then the
  pad each time the page opens or reloads (mouse, touch or keyboard; the chart's look). Nothing streams and no
  order bar shows until it is unlocked: ChartBridge refuses the page's WebSocket (403, before the upgrade) and
  `GET /session` without the unlock token. The **PIN** button in the toolbar changes it (current PIN first).
- **No lockout, ever.** A wrong PIN is refused and that is all: nothing is counted, delayed or blocked, so the
  right PIN always works at once.
- **Never thrown back to the PIN mid-trade.** Once unlocked, a page stays unlocked while open, also across a
  ChartBridge restart (F5): the page holds an unlock token in memory (never in storage), an HMAC-SHA256 keyed
  by a random secret in `pin.txt`, which a restarted ChartBridge checks from the file. The page asks for the
  PIN again only when ChartBridge answers that the token no longer holds, never because ChartBridge is down.
  Changing the PIN keeps open pages unlocked. Armed is still off after a reload or a drop.
- **Stored:** only a salted PBKDF2-SHA256 hash (50,000 iterations, `Rfc2898DeriveBytes`; about 0.2 s per unlock
  on Mono) and the secret, in `Documents\NinjaTrader 8\ChartBridge\pin.txt`, flushed to disk before it is
  swapped in. **Forgotten PIN:** delete that file (NinjaTrader may stay open); the page asks for a new PIN on its
  next open or reconnect, and old tokens stop working (this also revokes every open page). On a fresh PC,
  whoever opens the page first sets the PIN.
- **A damaged or locked pin.txt is never "no PIN"** (review B1): three states (missing, ok, broken). While it
  cannot be read, open pages keep working from the last good copy, "Set a PIN" is never offered and the file is
  never written over; with no good copy the PIN answers 503 and the page keeps its unlock and recovers by itself.
  A page shown the pad again keeps its token and closes the pad by itself if the unlock holds again. A refused
  `GET /session` is retried after a status check. A page that first met an older ChartBridge checks again on
  every reconnect.
- **Unchanged:** The Desk's Live tab (`allowOrigins`) and local programs with no Origin (The Desk's relay)
  need no ChartBridge PIN; every order gate is as before. PIN endpoints (`POST /pin/status`, `set`, `unlock`,
  `change`) take the own page only (the exact Origin check orders use), `Host` localhost, JSON of at most 256
  bytes with only the named keys. The PIN and tokens are never logged; `/diag` shows only `pin.set`.
- **/diag after a Desk outage** (from the trading PC's fill-queue test): `desk.lastError` is cleared once a
  send to The Desk goes through, instead of showing the old error next to `lastSendFailed: false`.
- Tests: the Mono harness runs ChartBridge's real server for the PIN (hashing checked against PBKDF2 directly,
  set, change, 200 wrong PINs then the right one within a time bound, torn, empty and share-locked pin files, a stop and start keeping the page's token, the strict
  endpoints, `/session` and the WebSocket gate, the forgotten-PIN recovery, nothing in the Output window), and
  The Desk queue down and back up; source guards pin the PIN check before the upgrade and before `/session`,
  no counters or delays, and no PIN or token in any log call. The fake bridge has the same PIN
  (`test/fake-pin.mjs`; `--test-pin`, `--pin-file`), every smoke goes through it, and `npm run smoke:pin`
  covers set, unlock, reload, a restart mid-session with a position open, change, a phone with touch, a 500 from
  `/pin/status`, a refused `/session`, a torn pin file (also at a restart) and the forgotten PIN. `smoke:embed` checks the mounted chart shows no pad and asks nothing of `/pin/` with a PIN set.
## 1.5.1 (2026-09-29): Range bars smooth again

Page and engine only; nt8/ is unchanged. Run `nt8\install.ps1` again after pulling (no NinjaTrader recompile).
Anthony found the live NQ Range 40 chart choppier on 1.4.1 than before. Measured with the new `test/perf-live.mjs`
(sample NQ trades from the fake bridge, 150 a second with bursts of 450, headless Chromium): the cost of each
tick and each frame had not changed, but three things had.
- **The chart could stop drawing for good** (engine, since 1.0; exposed by 1.4.0). A tick handled after a frame
  began, when that frame's time stamp was more than 166 ms old, gave the live price ring a negative radius; the
  canvas threw and the frame loop never asked for another frame. 1.4.0 made Range load up to 33 hours of ticks,
  and building them is a long task that leaves such a stale frame behind: at 01:30 ET the loop stopped after
  8 of 10 loads in the benchmark (0 of 10 with 1.3.1 and 1.2.1, which load 8 hours; 0 of 10 now). The ring and
  the price tag flash now treat such a tick as brand new (no visible change), and the next frame is asked for
  before drawing, so an error while drawing no longer stops the chart. What was drawn stays on screen (never a
  black canvas), the error is reported at most once per 5 s per message (again after a clean frame), and a new
  engine event `on('error')` puts it on the live page's status line until the next clean frame. The embedded chart
  (ChartLive.mount) runs the same code and was measured the same way.
- **Ticks off the JavaScript heap** (`TickStore` in `live/bar-builder.js`). The page kept every trade of the
  backfill as its own small array: 33 hours of NQ is about 1.8 million objects, some 100 to 150 MB of heap for
  the garbage collector to walk and move (in 60 s windows after a load, single pauses of 34 to 78 ms seen on
  1.5.0 and at most 12 ms now; shorter windows often show neither). They are now
  columns of numbers in 65,536-trade blocks (never copied as they grow, dropped whole when the page trims):
  heap about 52 MB instead of 96 to 150 MB, and the bars are built exactly as before.
- **Faster range builds** (`live/bar-builder.js`, NinjaTrader style; Traded prices only is a little faster from
  the tick store alone): a trade that stays inside the forming NinjaTrader-style bar
  takes a short path (same arithmetic, checked against the full path on millions of trades), and building from
  the tick store allocates nothing per trade. Changing the range size or style on 33 hours of ticks now blocks
  the page for about 50 ms instead of about 150 ms (1.3.1 took about 18 ms on its 8 hours); the load's last step
  shrinks the same way.
- **Legend**: the source line names both versions, "NinjaTrader via ChartBridge 0.3.1 · chart 1.5.1".
- **Range style**: the NinjaTrader / Traded prices only select has a visible "Range style" label.
- Tests: `test/perf.test.js` in `npm test` (a stale frame time stamp never stops the frame loop, a drawing error
  never blanks the canvas and is reported at most once per 5 s per message, per-frame cost does not grow with bars held, 2 million ticks add
  under 16 MB of heap and a live tick costs the same as with none, TickStore); `npm run smoke:perf` (Range 40
  with 33 hours of sample ticks, three loads: fails on a page error, a stopped chart, frames over 50 ms or ticks
  back on the heap; it fails on 1.5.0). The fake bridge gets `--tick-rate`, `--live-rate`, `--serve-root` and
  `--clock-offset` for load tests.

## 1.5.0 (2026-09-29): the live chart as a mountable piece (ChartLive.mount), for The Desk

Page and engine only; nt8/ is unchanged except that `nt8\install.ps1` now also copies `live/live.css`. Run
`nt8\install.ps1` again after pulling (no NinjaTrader recompile).
- **ChartLive.mount(container, options)**: the same live chart code runs in a host page such as The Desk's
  Live trading section, returning `{ destroy(), chart, element, paneId }`. Options: `wsUrl` (a string, or a
  function asked again for every connect and reconnect, so a relay can hand out a fresh single-use ticket),
  `paneId`, `storagePrefix`, `onStatus`, `brand`. See `live/EMBED.md` for the files to vendor, in load order.
- **Always read only when mounted** (review N1: a `trading` option is ignored; only the standalone page, booted
  with `data-mount="page"`, can trade): no `GET /session`, no `auth`, only `subscribe` and `ping` ever sent (anything
  else is dropped), no order bar, Armed switch, Shift+click orders or draggable order lines.
- **Nothing global**: each chart keeps to its own element (class `chart-live`, element ids prefixed per mount);
  its listeners on document and window, timers and WebSocket go with `destroy()`. Mount, destroy and mount
  again all work, and several charts can run in one page with their own indicators (`paneId`).
- **Settings apart**: every storage key gets the `storagePrefix` in front (default `embed:`), so an embedded
  chart and the standalone page on one origin never share settings.
- **The standalone page is unchanged**: it now builds itself with the same code (`<script src="live.js"
  data-mount="page">`), with the ids it always had. Its styles moved to `live/live.css`, scoped under
  `.chart-live`; computed styles and layout of every page element match 1.4.1 at 1440, 900 and 400 px, with
  trading on and off. The Armed border sits on the chart root instead of `body`.
- `live/EMBED.md`: a host connecting straight to `ws://localhost:8765` needs its origin in ChartBridge's
  `allowOrigins`; smoke:embed runs the host on its own origin, refused when not listed, live when listed (S3).
- `live/EMBED.md` lists what the chart sends for a relay: `subscribe` with `days` 5 and `tickHours` 0, 8 or, for
  Range bars, 9 to 33 (never over 48); a relay that clamps `tickHours` gets the partial-session note (review S2).
- **Drawings per pane** (review S1): a pane other than `main` keeps its lines under
  `live-drawings-v1-<paneId>-<ROOT>`, so two panes on one instrument no longer overwrite each other; the main
  pane (and the standalone page) keeps `live-drawings-v1-<ROOT>`.
- **Order drag safety** (review N4, also on 1.4.2): an order drag let go outside the plot (over the toolbar, an
  axis, off the chart) or at a price not on screen is cancelled; the line goes back and nothing is sent. Before,
  it sent a move to an extrapolated price Anthony never saw. Engine unit test and an orders smoke case.
- Engine: `mountThemePanel` returns `destroy()` (removes the Colors panel and its document listener), and saves
  only the colors a change sets, on a fresh read, so two charts sharing the key no longer undo each other.
- Tests: `npm run smoke:embed` (a plain host page with one and two panes against the fake bridge); the fake
  bridge gets `--tickets` (single-use WebSocket tickets, like The Desk's relay) and, with `--test-controls`,
  `/test/drop` and `/test/received` (its `ticketsRefused` is apart from the network `refused` counters); a unit
  test checks `install.ps1` copies every local stylesheet.

## 1.4.2 (2026-09-29): ChartBridge 0.3.1, network hardening

ChartBridge (nt8/) only; the page and the engine are unchanged apart from the version. Run `nt8\install.ps1`
and recompile in NinjaTrader.
- **This PC only.** A read-only check on the trading PC found that HTTP.sys listens on every interface and
  matches only the `Host` header: a request to the Wi-Fi or Tailscale address with a forged `Host: localhost`
  was answered. Every request, on every path (page files, `/diag`, `/session`, `/ws`), is now checked first,
  before any routing: it must come from a loopback address (`127.x`, `::1`, `::ffff:127.x`), or it gets 403.
  Refusals are logged once an hour per address. A firewall rule blocking inbound 8765 is still recommended as
  a second layer (README, PROTOCOL.md "Network access").
- **WebSocket origin allow-list.** A browser may open the read-only WebSocket only from ChartBridge's own page
  or an origin in the new `config.txt` line `allowOrigins` (exact `scheme://host[:port]`, lower-cased, no
  wildcard; The Desk's Live trading page goes there). No `Origin` header (a local program) is allowed;
  `null` is refused. Trading still needs ChartBridge's own page. `/diag` shows the rules under `network`.
- **Missing-stop alarm** (from the Sim101 test): when the stop's OCO target was cancelled too, the alarm says
  "... the target was cancelled too (OCO), so the position has no stop and no target" (or, when the target went
  first, "the target was rejected and the stop was cancelled with it (OCO)"). The start of the text is unchanged.
- Tests: the Mono harness unit-tests the address check (IPv4, IPv6, mapped IPv4, LAN, Tailscale, none) and
  the origin check (own page, listed, unlisted, null, missing), runs the real request handler behind a
  listener on every interface with plain GETs (a forged `Host: localhost` from another address is 403 on every
  path), and covers the OCO alarm. Mono's HttpListener has no server WebSocket, so the upgrade itself is not run
  there: a source guard pins the address check (and the Origin check) before the upgrade, and a one-time curl on
  the trading PC checks it for real (PROTOCOL.md, Network access). The fake bridge follows the same origin rule
  (`--allow-origins`).

## 1.4.1 (2026-09-29): fixes from the review of 1.4.0

Page only again; nt8/ unchanged. Run `nt8\install.ps1` to copy the page files.
- **Range box** (S1): the chart rebuilds only when the size is committed (Enter, the arrows, leaving the box),
  never on a half-typed number, so a slow "1" on the way to "12" no longer rebuilds at 1 tick (1.3 s on a 2M tick
  backfill). A whole number typed is still saved for a reload; an invalid one ("450") drops that and keeps the
  committed size; a reload mid-typing saves the box with the same clamp as Enter (450 becomes 400).
- **Two tabs** (S2): indicators are saved one indicator per pane, and brackets one stop or target per root, at a
  time, so a tab loaded earlier no longer undoes another tab's change.
- **New panes start with no indicators on** (Anthony's decision). The main pane keeps today's set.
- **Range bar times** (N1): the trade's own bar keeps the trade's time and phantom bars sit in the gap since the
  previous trade, so a fill on a jump trade lands on the bar holding its price, and bar times no longer run ahead
  of the trades (only same-instant trades step on, by 10 microseconds a bar).
- **Leg summary** (N3): stops or targets over the position show in the warning color with the reason (a fill would
  reverse it); orders ChartBridge reports as kind "other" (MIT, LIT) are not counted and the summary says how many.
- **Range backfill** (N4, N5): after the tick cap trims, switching to Range reloads only if this session's start is
  no longer covered; when NinjaTrader sends less tick history than asked, the status line says the first session
  is partial.
- `docs/RANGE_BARS.md`: Break at EOD is on in Anthony's charts (confirmed by Anthony); NinjaTrader stamps a bar
  with its close time, the page with its open time (N2).
- Tests: the settings smoke covers "450", a slow "12" and a reload mid-typing; two-tab indicator and bracket
  tests; a fill on a jump trade; bar time bounds; over-coverage and not-counted orders (unit and orders smoke);
  the tick trim and partial history helpers; the live smoke checks the partial note with 2 hours of history
  (fake bridge `--tick-hours-max`).

## 1.4.0 (2026-09-29): quick wins on the live page (Phase A: B1, B2, indicator menu, leg summary)

Page and engine only; ChartBridge (nt8/) is unchanged, so no NinjaTrader recompile. After pulling, run
`nt8\install.ps1` again to copy the page files.
- **B1, the range size did not stick** (NQ set to 40 ticks, back to 20 after a reload). Two causes, both
  reproduced by the new `npm run smoke:settings` on 1.3.1: a size typed and not committed (no Enter, no click
  elsewhere) was never saved, since the page saved only on the input's change event; and every save wrote the
  tab's whole copy of the sizes back, so a second chart tab saving its own size put NQ back to 20. Now each
  choice is saved one field at a time (read fresh, change one field, write), as it is typed (whole numbers only,
  350 ms after the last key) and at once on Enter or leaving the box, and anything still waiting is saved when
  the page is hidden or closed. This covers the instrument, bars, range size (per instrument), range mode, glide,
  indicators (per pane) and bracket ticks (per instrument). New keys `live-settings-v2`, `live-range-v2`,
  `live-indicators-v1`; the 1.3 keys are read once, so earlier choices carry over. All storage access is in
  try/catch.
- **B2, range bars like NinjaTrader's.** From NinjaTrader's own `@RangeBarsType.cs`: a finished bar is exactly
  the range and closes on its high or low (even a price that did not trade), the next bar opens one tick
  further on, a jump of more than one range is filled with phantom bars (exactly the range, no volume), and a
  new session starts a new bar at its first trade. This is the default; the 1.3 behaviour stays as **Traded
  prices only** in a select next to the range size. Range bars now start from a session's first trade (the tick
  backfill reaches back to this session's start, or also the previous one while this one is under 8 hours old,
  at most 33 hours), so a reload gives the same bars; backfill and live use the same code. Sources, dates and
  open points: `docs/RANGE_BARS.md`.
- **Indicator menu.** The row of indicator chips is now one **Indicators** menu with checkboxes, per chart pane
  (state keyed by pane id, `main` today). The first run shows the same indicators as before. Keyboard: Enter
  opens it with focus on the first box, Space toggles, Escape or a click outside closes it. Fits at 400 px.
- **Leg summary** (trading on only): next to the position, "stops cover 2 of 2, targets cover 2 of 2", from the
  working orders the page already has, in the error color when stops cover less than the position. Orders sent
  are unchanged.
- Engine: version 1.4.0; no drawing or motion change. Nothing added per frame.
- Tests: `test/prefs.test.js` (storage, carry-over, a throwing storage, every page script is on the
  `install.ps1` list), range bar known answers for both modes (multi-range jumps, a session boundary, live
  equals a rebuild, the same bars from two backfill windows), `legSummary`; the live smoke drives the menu and
  checks every finished NinjaTrader range bar on the page is exactly the range; the orders smoke fills a 2-lot
  in two pieces. Fake bridge: `--tick-gaps` for tick history with price jumps.

## 1.3.1 (2026-09-29): fill marks that add up

From a report on the trading PC: a 3-lot trade whose target filled as three 1-lot executions drew as
"▲3" and one "▼1", because the three sell marks sat on top of each other.
- Engine 1.3.1: fills on the same bar, side and price (to the tick) draw as one mark with the summed
  quantity, so that trade reads ▲3 and ▼3. Fills on one bar at different prices keep their own marks, and
  their labels stack apart (sells up from the price, buys down) so each quantity reads. Triangle tips stay
  at the fill prices. Merging is for drawing only; `setMarkers` keeps every execution. The merged marks
  are rebuilt only when the fills, the bars or the tick change. Helpers `groupFills` and `stackFillLabels`.
  Nothing else in the look or the motion changed.
- Tests: `test/fill-marks.test.js`.

## 1.3.0 (2026-09-29): trading from the chart, the chart side (Step 2)

Order entry on the live page through ChartBridge protocol v2 (`nt8/PROTOCOL.md`, "Orders"). Everything is
checked by ChartBridge; the page adds its own checks on top. With ChartBridge 0.2 the page is read only,
exactly as before.
- Engine 1.3.0: `setOrders` (order lines with a label, a close x and a price-axis tag; green buy, red sell,
  stops dashed), `setPosition` (average price line with open P&L in points and dollars, `pointValue`),
  `setOrderEditing`, `setOrderPreview`, events `orderMove` (drag a label or tag, tick-snapped, Escape
  reverts), `orderCancel` (the x) and `orderPlace` (Shift+click without moving), plus `orderHandles`,
  `priceToY`, `yToPrice` and the helpers `orderLabel`, `openPnl`, `fmtMoney`, `fmtSigned`. Nothing else in
  the look or the motion changed.
- Live page: signs in with the token from `GET /session`; an order bar with the **Armed** switch (off after
  every load; off again when the account or instrument changes or the connection or trading is lost),
  account (only `trading.accounts`), qty (1 to the root's `maxQty`), Buy / Sell MKT, Shift+click side,
  bracket stop / target ticks per root (remembered in this browser), Flatten and Cancel all; working orders,
  the position and fills on the chart; order messages and refusals in the status line; ChartBridge errors
  stay on screen. No bracket on an order that reduces the position. No trading inside a frame. A repeat
  click on the same action within 0.4 s is ignored. No order hotkeys.
- Fake bridge: protocol v2 with the same gates as ChartBridge and a small matching engine
  (`test/fake-orders.mjs`, the reference behaviour), `--trading`, `--trade-accounts`, `--max-qty`, `--v1`,
  `--test-controls`, `--allow-frames`.
- Tests: gates, matching, brackets, flatten, Origin and token (`test/fake-bridge.test.js`), the page helpers
  (`test/order-ticket.test.js`), and `npm run smoke:orders` in Chromium at 1440 and 400 px.
  `npm run smoke:live` now runs against the fake as ChartBridge 0.2.

## 1.2.2 (2026-09-29): ChartBridge 0.2.1

From an overnight code review of 0.2.0. Checked by running the real queue code under Mono against a
running The Desk, a malformed fill, a server that never answers, and a closed port.
- Sending fills to The Desk: a request now gives up after 10 seconds (before, one hung request stopped
  all posting with no error). A batch The Desk calls malformed is retried one fill at a time and the
  bad fill is set aside in `rejected_fills.jsonl`, so nothing blocks the queue. Fills The Desk could not
  store are logged. The queue file is replaced atomically, reloads cleanly (no duplicates, skips a line
  cut short by a crash), and never holds the same fill twice.
- A failed start disposes its timers and account subscriptions.
- Clock: logging happens outside the clock lock, and only for steps over 250 ms.
- `/diag` desk block adds `setAside` and `rejectedByDesk`.

## 1.2.1 (2026-09-29)

- Level tags on the price axis no longer hide under the last-price tag: levels at or above the last
  price stack upward from it, the rest stack downward. Seen on The Desk's Today chart, where the VAH
  tag sat under the live price. Engine version is now 1.2.1 (it had stayed at 1.1.0 through 1.2.0).

## 1.2.0 (2026-09-29): ChartBridge 0.2.0

From the second HOME run (H2b), where the chart ran LIVE but no fill reached ChartBridge.
- Fills now arrive two ways: the account's fill event, and a poll of every watched account every
  2 seconds. Each fill is delivered once. `GET /diag` shows the counts per account and which way fills
  came in, so the next test says exactly where fills stop if they still do.
- Fills to The Desk (`postFills = true`, off by default): every fill is sent to The Desk's
  `POST /api/fills`, queued on disk until The Desk accepts it. The Desk's Accounts menu decides which
  accounts count.
- The clock follows the PC clock: it is rechecked every 5 seconds and re-anchored when off by more than
  50 ms. (H2b: the PC was 0.57 s off; after Windows time sync the bridge kept the old offset until a
  restart.)
- Live page: an account dropdown next to Fills picks whose fills are marked (remembered per browser).
- New source guards for all of the above. The chart engine itself is unchanged (still 1.1.0 inside).

## 1.1.1 (2026-09-29): ChartBridge 0.1.1

First real run on the HOME PC (NinjaTrader 8, Tradovate): LIVE on MNQ, NQ, MES and ES, 1 ms local delay.
Fixes from that run:
- ChartBridge did not compile: fill events read the instrument from `e.Execution.Instrument`
  (`ExecutionEventArgs` has no `Instrument`). The compile-check stand-ins now match the real API.
- ChartBridge deadlocked each connection: the send loop ran inline and blocked on its empty queue before
  the first message. It now runs on its own task.
- `accounts =` allow-list in `config.txt`; Backtest and Playback accounts are always skipped.
- The live page fetches ticks only for 15s, 30s and range bars, so minute and hour charts load from the
  1-minute history alone (the first run pulled about 1.7 million ticks and took 19.5 s).
- New source guards (`test/nt8-source.test.js`): read only (no order calls), no inline send loop,
  localhost-only server, C# 5 syntax.

## 1.1.0 (2026-09-29)

Live trading chart, step 1 (watch only), fed by NinjaTrader 8.

- **ChartBridge** (`nt8/ChartBridge.cs`): a NinjaTrader 8 add-on that serves the live page at
  `http://localhost:8765/` and streams, over one local WebSocket, 1-minute history, the session's
  ticks, live trades with exchange timestamps, and your fills (read only). Front month for MNQ, NQ,
  MES and ES is computed from the CME roll rule, with overrides in `config.txt`. Written in C# 5 syntax
  and compile-checked against stand-in types (`npm run check:nt8`). Protocol: `nt8/PROTOCOL.md`.
- **Live page** (`live/`): instrument switcher; 15s, 30s, 1m, 5m, 15m, 1h and range bars with a size
  per instrument; prior-day, overnight and value-area levels; session VWAP; your fills on the chart;
  a delay readout (exchange to NinjaTrader, and NinjaTrader to the chart); glide Smooth / Fast / Off;
  trend lines and price lines saved per instrument; reconnects on its own.
- Engine: `setMotion`, `setPriceFormat`, `setCountdown`, `setMarkers`, drawing tools
  (`setTool('trend' | 'hline')`, `setDrawings`, `getDrawings`, `on('drawings')`, Delete and Escape keys),
  and time labels that work for irregular bars such as range bars.
- `test/fake-bridge.mjs` speaks the same protocol with sample data, so the page is testable without
  NinjaTrader; `npm run smoke:live` drives it in Chromium.

## 1.0.0 (2026-09-29)

First release, extracted from the Chart lab prototype (v0) that Anthony approved on 2026-09-29
("that is such a fantastic chart. Thats what I want to actually trade on").

- The Custom engine from Chart lab, now a reusable module with a public API (`create`, `setBars`,
  `update`, `setLevels`, `setTrades`, `setLayers`, `setTheme`, events). Motion, layout and drawing
  are unchanged from the approved lab.
- Candles default to Carolina blue (bull) and deep purple (bear), per Anthony.
- New Colors panel (`mountThemePanel`): presets, bull / bear / VWAP pickers, saved per browser.
- Trade marks now use the house trade colors: entry by side (green long, red short), connector and
  chip by result (green profit, red loss), so they never depend on the candle colors.
- Text in candle colors (legend change, tags) is lightened or flipped automatically to stay readable.
- Sessions and regular hours are configurable, including 24/7 markets; daily bars get month and date
  labels, for the crypto mid-term charts.
- Lightweight Charts and the engine switch are gone; the lab comparison is decided.
- Unit tests (Node) and a Chromium smoke test.
