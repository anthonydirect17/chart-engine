# The lane contract (`lane/1`)

Between Bot-Lab's pyramid runtime (the runner), Legion (Bot-Lab's command page on the server) and ChartBridge's bot
module. Written 2026-12-16 for the rebuild (plan of 2026-12-14, section 6, section 11 item 6, section 13 "ChartBridge
(chart-engine): the bot module, no shared file touched", section 20). Approved by Anthony with the whole build.

**Status: frozen as written; built in ChartBridge 0.9.0, not installed.** The bot module is `nt8/ChartBridgeLanes.cs`
(harness `nt8/check/LaneHarness.cs`). Until it is installed (its own independent review, its own install card), every PC runs
0.8.3 and every behaviour in `PROTOCOL.md` holds as it is there. This file and `PROTOCOL.md` "The lane contract (lane/1)" are
its spec; section 15 records what the build defined where this text left a shape open, and what it did not build. A change to anything below is
`lane/2`, never an edit of `lane/1` (the handshake, section 7, tells the two apart).

Anthony's rule over all of it: nothing changes for the discretionary side. The module is the bot side only (today
`ChartBridgeAgents.cs`, `ChartBridgeBot.cs` and `ChartBridgeLegion.cs`), behind the interface the shared files already
call. No shared file changes for it (Anthony 2026-12-15: "dont touch them, dont touch anything that could mess up my
discretionary"): the order path and its gates, accounts, groups, the copier, Merge, the PIN, Cut half, the data side,
the roll.

## 1. Kept exactly

These are not part of the contract because they do not move:

- The order gates (v2 gates 1 to 8, the owner lock, one direction per firm, one PC per firm, the one order lock), a
  bracket on every fill, never crossing zero on an exit, fail closed.
- Plan checks 1 to 12 ("Agent channel", `PROTOCOL.md`), at planning and again at placing.
- ChartBridge's own timers: flat at `flatAt` and at 16:00 New York at the latest, the early close flat, the heartbeat
  (5 s of silence cancels the trader's unfilled entries and keeps its position's stop and target).
- Auto bound to the pick's sha256 (0.6.21).
- The kill switch survives a restart (0.6.3).
- The firm guard and the lane rule read The Desk as today (`/api/lane-accounts`, once a minute) until the later patch.
- The shared size gates (`config.txt` gate 3, the hard ceiling); the lane's size function sits inside them (section 8).
- The calendar roll of 0.8.3 (`ChartBridgeRoll.cs`): its date, its holds and its rule that it never cancels, closes or
  disarms anything. The module acts on the roll's decision (section 9); the roll does not act on the module.

## 2. The lane

A lane is one object: one bot trading one eval, one group of evals, one funded account or (later) one live account, on
one PC.

| field | meaning |
|---|---|
| `id` | the lane's id: 1 to 12 characters, `a-z` and `0-9`, starting with a letter (an agent id's rule) |
| `pc` | the PC it runs on (`config.txt` `pc`, else the computer name); a lane is never on two PCs |
| `stage` | `eval`, `funded` or `live`, stored once, here and nowhere else |
| `seats` | the accounts it trades: one account, or every member of one group whose Type is the stage |
| `pick` | the roster file it trades (its name) and `pickSha`, that file's sha256 |
| `rules` | always the pick's own rules (roots, window, flat time, limits), never typed beside them |
| `mode` | `off`, `shadow` or `auto` (copilot is not a lane mode: copilot for lanes is cut) |
| `arm` | the Arm record (section 4), or null when disarmed |
| `day` | the session date and the day's counters (trades, losses, P&L, the day stops), as the agent day file today |

One file a lane, next to `config.txt`: `lane-<id>.txt`, written whole through a temp file with a last good copy (the
0.6.3 file rule). A lane file that cannot be read stands the lane down (state `held`, code `LANE_FILE`), never takes
its `.bak` on its own, and its exits always work.

There is one lane of each stage today (Anthony 2026-12-16: "we only need one of each lane right now"); the contract
allows more, and Legion adds one with `laneSave` (section 6).

## 3. The lane's state: reported, never guessed

Each lane carries exactly one state from this fixed list, with `since` (UTC ms), `code` and `why` (plain words):

| state | means |
|---|---|
| `empty` | no seat, or no pick |
| `setting up` | seats and pick present, not armed, or armed with the runtime not yet connected and ready |
| `armed waiting` | armed and ready, outside its entry window or before the session opens |
| `live` | armed, inside its window, may enter |
| `holding` | armed, a position or a working entry is open |
| `flat time` | its flat time (or 16:00, or the early close) has passed this session; flat or being flattened |
| `day stopped` | the day's profit stop or loss stop has been reached this session |
| `stood down` | a stand-down (its build on its group, a loss stand-down, a file not read yet) holds new entries |
| `killed` | its kill switch is on |
| `held` | armed, but a pre-session check failed (section 5): no entry this session, the Arm stands |
| `stopped` | disarmed by a restart, the roll, a flag or Anthony; `code` says which |

The first state that applies, in the order `killed`, `stopped`, `held`, `stood down`, `day stopped`, `flat time`,
`holding`, `live`, `armed waiting`, `setting up`, `empty`, is the one reported. Legion shows it; it never works a state
out for itself.

## 4. The Arm: one step, all or nothing

One message arms a lane: the pick's rules, the pick and Auto applied as one step, or refused whole with a code. Nothing
is half armed: on a refusal the lane is exactly as it was.

```json
{"type": "laneArm", "cid": "a1", "lane": "evals1", "pick": "pyr-eval-v1.json", "pickSha": "<64 hex>",
 "seats": ["<account or group:id>"], "stage": "eval", "contract": "lane/1"}
```

Checked in this order; the first that fails refuses the whole Arm with its code:

1. `ARM_STRICT`: the message is one flat object of these keys (`seats` the one list allowed), plain strings.
2. `LANE_UNKNOWN`: the lane exists on this PC.
3. `CONTRACT`: `contract` is `lane/1`.
4. `ARM_KILLED`: the lane's kill switch is off.
5. `ARM_EXPOSED`: no position, working order or open proposal of the lane on any seat (an Arm never takes over a
   position it did not open).
6. `ARM_STAGE`: `stage` is the lane's stored stage, and every seat's group Type is that stage.
7. `ARM_SEAT`: every seat is prop by ChartBridge's own rule (or the ledger's on a bots-only PC), listed, connected and
   not the personal account.
8. `ARM_PICK`: the pick is a file `GET /roster` serves now, read inside 2 s.
9. `ARM_PICK_SHA`: the file's sha256 now is `pickSha`.
10. `ARM_RULES`: the pick's rules pass every rule check (`agentRules`' own checks).
11. `ARM_SIZE`: the size function (section 8) gives every seat at least 1 contract, and the shared gates would not cut
    the size it gives (a cut is a refusal, never a silent cap).
12. `ARM_ROLL`: no roll is due and unmade for a root of the pick (section 9).
13. `ARM_SAVE`: the lane file with the Arm record is written.

Then, as one step under the lane's placement gate: rules set, pick set, mode `auto`. The answer is
`{"type":"laneArmed","cid","lane","arm":<the record>}` or `{"type":"reject","cid","code","reason"}`.

**The Arm record**, kept in the lane file:

| field | meaning |
|---|---|
| `armedAt` | UTC ms |
| `armedBy` | the Legion command id, or `page` |
| `pick`, `pickSha` | as checked at step 9 |
| `rulesSha` | sha256 of the rules as applied (the pick's own) |
| `seats`, `sizes` | the seats and the size each got from section 8 |
| `stage` | the lane's stage at the Arm |
| `chartBridge` | ChartBridge's version at the Arm |
| `contract` | `lane/1` |
| `runtime` | the runtime's `build` from its `agentHello` at the Arm, or null when not connected then |

## 5. An Arm stands until stopped

Anthony 2026-12-14 (open items 9 to 14, "all as recommended"): an Arm stands until he stops it or a flag fires. This
replaces "Auto ends at 17:00 ET every day" (0.6.18). ChartBridge's timers are unchanged: the lane is flat by its flat
time (16:00 at the latest) every session whatever the Arm says.

**Before each session** (in the 17:00 to 18:00 break, and at the first look after a late start) ChartBridge checks each
armed lane by itself. A failed check puts the lane in `held` with its code for that session; the Arm stands, and the
check runs again before the next session:

- `GO_PICK`: the pick file is served and can be read (a file that is not served or not read in 2 s holds; a file whose
  sha256 is not the Arm's `pickSha` disarms, `STOP_PICK_CHANGED`, below).
- `GO_HOLD`: no stand-down of its build on its group, no kill, the lane file readable.
- `GO_SEAT`: every seat still prop, listed, connected, in the lane's group, not benched.
- `GO_RUNTIME`: the runtime connected and ready by the open, its `contract` `lane/1` (a runtime whose `build` is not
  the Arm's `runtime` disarms, `STOP_RUNTIME_CHANGED`, below).
- `GO_SIZE`: section 8 still gives every seat at least 1 with no cut.

Legion shows "armed for today's session" or the code and words of why not.

**A changed pick or a changed runtime disarms** (Anthony 2026-12-16: "Disarm, you re-arm"). If the pick file's sha256
is not the Arm's `pickSha`, or the runtime's `build` is not the Arm's `runtime` (when the Arm recorded one; else the
first build that connects after the Arm is recorded), the lane is disarmed (`STOP_PICK_CHANGED`,
`STOP_RUNTIME_CHANGED`), never held, and Legion alerts. It trades again only after Anthony checks and presses Arm. Both
are checked before each session and at every `agentHello` of the lane's runtime; the pick also whenever ChartBridge
reads the roster for the lane.

**What disarms** (the lane goes to `stopped`, mode `shadow`, unfilled entries cancelled, its position kept with its
stop and target, the Arm record cleared from the lane file, one line to Legion):

| code | cause |
|---|---|
| `STOP_ANTHONY` | `laneDisarm`, Stop new trades, Stop all automation, Flatten and turn off (Legion or a page) |
| `STOP_KILL` | the kill switch (it also shows `killed`) |
| `STOP_FLAG` | a flag fired: Legion's Demote (shadow only) |
| `STOP_RESTART` | ChartBridge or the PC started again (below) |
| `STOP_ROLL` | the roll is due for a root of the pick (section 9) |
| `STOP_LANE_CHANGE` | the lane's stage or seats changed (a member left on the lane rule; `laneSave`) |
| `STOP_PICK_CHANGED` | the pick file's sha256 is not the Arm's `pickSha` (above) |
| `STOP_RUNTIME_CHANGED` | the runtime's `build` is not the Arm's `runtime` (above) |

**Every bot comes back disarmed after a restart** (Anthony: "yes, I agree"). At each start every lane is `stopped`
with `STOP_RESTART`, whatever its file says, and Legion is told which lanes were armed before. There is no restore: the
0.6.16 saved Auto (`agent-<id>-auto.txt`) is not read for a lane and not written for one. Anthony re-arms in Legion.

## 6. Messages

All page messages are guarded as every agent page message (a signed-in v3 page of ChartBridge's own; Legion's commands
run as such a page). New types replace the multi-step sequences Legion sends today (`agentRules` then `agentPick` then
`agentMode`):

| page or Legion to ChartBridge | fields | does |
|---|---|---|
| `laneArm` | section 4 | arms, all or nothing |
| `laneDisarm` | `cid`, `lane`, `flatten` (bool) | `stopped` `STOP_ANTHONY`; with `flatten` the lane's own flatten on its seats |
| `laneSave` | `cid`, `lane` (absent: new), `stage`, `seats` | creates or changes a lane; refused while armed (`LANE_ARMED`) or exposed (`ARM_EXPOSED`) |
| `laneDelete` | `cid`, `lane` | refused unless `empty` or `stopped` and flat |
| `laneDemote` | `cid`, `lane` | `STOP_FLAG`; the lane stays in Shadow until Promote |

`agentStopAll`, `agentFlattenOff` and `agentKill` keep their meaning and disarm lanes as above. Legion's command list
(`ChartBridgeLegion.Commands`) gains the five `lane*` types and, once every PC runs the module, loses `agentRules`,
`agentPick` and `agentMode` for lanes.

**The runner** connects as today (`ws://localhost:<port>/agent/<id>`, its secret header, `agentHello` first), one
connection a lane. It never arms, disarms or picks; it sends plans, skips, withdraws, notes and `expected`, as today.

**Legion's feed** gains, beside `agents`, a `lanes` list: per lane `id`, `stage`, `state`, `since`, `code`, `why`,
`seats` (counts and group ids only, never an account's name), `pick`, `pickSha`, `armedAt`, `armedFor` (the session
date the pre-session check passed for, or null), and `contract`. Fills go **by change**: the feed carries the fills
after Legion's acknowledged cursor (`fillsFrom`, the last fill id Legion took, sent in its answer), at most 1000, instead
of the last 24 hours every time.

## 7. The version handshake

- `agentHello` gains `contract` (`lane/1`). The runner sends the contracts it speaks, newest first, as a comma list
  (`lane/1`).
- `welcome` gains `contract` (the one ChartBridge chose) and `lane` (the lane id, its stage and its state).
- No common contract: `reject` with `code` `CONTRACT` and the connection closes; the lane goes `held` with `GO_RUNTIME`.
  A runner with no `contract` key is a runner before `lane/1`: it is served exactly as today and can never trade a lane.
- Legion's feed carries `"contract": "lane/1"` beside `format` (`legion.pc/1`); a Legion that does not know it sends no
  `lane*` command.
- ChartBridge's `version` stays in `welcome` and the feed. The runner stops gating features by version number for the
  lane: the contract says what is there.

## 8. One size function

For each seat, in this order, the smallest wins:

1. the hard ceiling (`ChartBridgeAgents.HardCeiling`: minis 2, micros 20);
2. the firm's maximum for the account (The Desk's `maxMinis` and `maxMicros`, the firm guard's source as today);
3. the lane's rule (the pick's own size, or its risk percent of the seat's max loss).

The answer is what the lane sends. The shared gates stay as they are around it: if `config.txt`'s gate 3 cap (or any
shared gate) would cut it, the Arm is refused with `ARM_SIZE` and the pre-session check holds with `GO_SIZE`; the bot
is never capped silently.

## 9. The roll and the lanes

Anthony 2026-12-15 (section 11 item 6): "when charbridge decides it is time to roll, charbridge can deactivate that bot,
during the maintenance period for the roll. Then just provide an alert and I will re-arm it the next day, nothing is
missed as the bots cant trade the day after rollover anyway."

- The decision is the calendar roll's (`ChartBridgeRoll.cs`, 0.8.3): a pair (NQ with MNQ, ES with MES) is due from
  17:00 New York on the Friday a week before expiry, so the Sunday 18:00 open of expiry week trades the new contract.
  For 03-27 (expiry 2027-03-19): due from 2027-03-12 17:00; the session of 2027-03-15, opening Sunday 2027-03-14 18:00,
  is on 06-27.
- At `rollAt` (the lanes are flat by then: their flat time is 16:00 at the latest) the module disarms every armed lane
  whose pick trades a root of that pair: `stopped`, `STOP_ROLL`, words "the <pair> roll to <new> is due: re-arm after
  the roll". Legion raises an alert from it.
- The roll then finds no trader of that lane in Auto. The roll's own rules are unchanged: a position, a working order or
  another trader in Auto still holds it, loudly, and the roll never disarms anyone itself.
- `laneArm` is refused with `ARM_ROLL` while the pair's roll is due and not yet made on this PC. Once made, Anthony
  re-arms (the next day by his words; any time after the roll by the code).
- Backtests keep the fixed roll table; only live lanes follow ChartBridge's roll.

## 10. Coded errors

Every refusal and every held or stopped state has a code (upper case letters and `_`) and words beside it. Legion,
the runner and tests read the code; the words are for Anthony. Nothing matches English text again. `reject` gains
`code` before `reason`. A refusal from a shared gate (the order path, unchanged) is `GATE` with that gate's own words.
Plan refusals keep their words and gain `PLAN_1` to `PLAN_12` by the check that refused (`PLAN_12` only for a mode
refusal).

| code | where |
|---|---|
| `ARM_STRICT`, `LANE_UNKNOWN`, `CONTRACT`, `ARM_KILLED`, `ARM_EXPOSED`, `ARM_STAGE`, `ARM_SEAT`, `ARM_PICK`, `ARM_PICK_SHA`, `ARM_RULES`, `ARM_SIZE`, `ARM_ROLL`, `ARM_SAVE` | `laneArm` refused (section 4) |
| `GO_PICK`, `GO_HOLD`, `GO_SEAT`, `GO_RUNTIME`, `GO_SIZE` | `held` (section 5) |
| `STOP_ANTHONY`, `STOP_KILL`, `STOP_FLAG`, `STOP_RESTART`, `STOP_ROLL`, `STOP_LANE_CHANGE`, `STOP_PICK_CHANGED`, `STOP_RUNTIME_CHANGED` | `stopped` (section 5) |
| `LANE_FILE`, `LANE_ARMED` | a lane file not read; a change refused while armed |
| `GATE`, `PLAN_1` to `PLAN_12` | the order path and the plan checks |

## 11. What changes from 0.8.3

1. **The lane is one object with one file** (`lane-<id>.txt`). Today a lane is a group whose Type is `eval` or `funded`
   (0.6.1) plus an agent whose account is that group, its rules, pick, saved Auto and day in five agent files.
2. **One Arm, all or nothing** (`laneArm`). Today Legion's Arm is three commands run in order (`agentRules`,
   `agentPick`, `agentMode` with `pick` and `pickSha`), each able to fail after the one before took effect.
3. **An Arm stands until stopped**, checked before each session. Today Auto ends at the 17:00 ET reset every day
   (0.6.18, `EndAutoAtReset`, `EndAutoIfDayEnded`) and Anthony arms each day.
4. **No restore after a restart.** Today an agent on prop accounts with a saved Auto comes back in Auto once, inside
   the same trading day, flat and idle (0.6.16). Under `lane/1` every lane starts `stopped` with `STOP_RESTART`.
5. **The roll disarms the lanes it touches** (`STOP_ROLL`) and Legion alerts. Today a trader in Auto holds the roll.
6. **A changed pick or runtime build disarms** (`STOP_PICK_CHANGED`, `STOP_RUNTIME_CHANGED`) and Legion alerts. Today
   a pick file changed since the Arm only stops a restore of Auto after a restart (0.6.21), and the runtime's build is
   never compared.
7. **States from a fixed list with codes.** Today `agentState` has `mode`, `killed` and `standDown` (words) and Legion
   works the rest out.
8. **Coded errors.** Today `reject` carries `reason` words only.
9. **The handshake carries a contract.** Today the runner reads `welcome.version` and gates each feature on a number
   (`specrunner/link.py` in Bot-Lab).
10. **One size function, no silent cap.** Today `welcome.rules.maxQty` is the smallest of the rule, the hard ceiling and
   `config.txt`'s gate 3 cap, so a lower `maxQty` in `config.txt` cuts a bot's size without a word.
11. **The feed sends fills by change** from Legion's cursor. Today every feed carries the last 24 hours (at most 1000).
12. **Copilot is not a lane mode.** It stays for the agent channel as today until the later patch (shared-file rule).

Every other message, file and behaviour of the agent channel stays as `PROTOCOL.md` says, for any agent that is not a
lane.

## 12. Order paths the module will touch, and the guards on each

For the module's own review and install card. Each is today's path; the module calls it, it does not change it.

| path | guards that stay |
|---|---|
| a lane's entry (a `plan` in Auto) | plan checks 1 to 12 at planning and placing, the owner lock, one direction per firm, the GO size, gate 3, the one order lock, a bracket on every fill |
| a lane's own flatten (`laneDisarm` with `flatten`, Flatten and turn off, Stop all) | its own orders only, never crossing zero, under the placement gate |
| the flat time and early close flat | ChartBridge's timers, whatever the runner does |
| cancel of unfilled entries (disarm, heartbeat loss, expiry) | the trader's own entries only |

## 13. Answered

- **A changed pick file or runtime build** (Anthony 2026-12-16, "Disarm, you re-arm"): the lane is disarmed
  (`STOP_PICK_CHANGED`, `STOP_RUNTIME_CHANGED`), never held, and Legion alerts (section 5).
- **`config.txt` `maxQty` below the lane's size** (Anthony 2026-12-15, "Refuse the Arm"): the Arm is refused with `ARM_SIZE`
  and its reason, and the before-session check holds with `GO_SIZE`; never a silent cap (section 8).
- **The roll and "never disarms"** (the ruling given with the build, 2026-12-16): the roll code never disarms; the bot
  module disarms its own lanes at `rollAt` (`STOP_ROLL`, section 9).

## 14. Open questions for Anthony

1. **Where the Arm's rules come from.** `laneArm` carries no rules and a roster file holds none (Bot-Lab works them out from
   the spec files, `specrunner/cbrules.py`). The build takes the rules the lane holds when it is armed: the ones Legion's
   Arm sends first with `agentRules` from the pick (refused while armed), checked by every rule check, their sha256 kept
   as `rulesSha`; with no rules set the Arm is refused (`ARM_RULES`). Whether `lane/2` should tie the rules to the pick
   itself (a rules sha Legion works out and the Arm names) is open. This reading stands unless
   Anthony says otherwise.
2. **A benched seat.** `GO_SEAT` holds a lane whose seat is benched; the build also refuses the Arm (`ARM_SEAT`) while a seat
   is benched, so nothing is armed that the next check would hold. Is that the meaning?

## 15. Defined at the build (ChartBridge 0.9.0), and not built

Shapes this text left open, as the build defines them (Bot-Lab's Legion side of `lane/1` reads the same):

- **A lane is an agent of config.txt's `agents` line** with a lane file; the lane id is the agent id, so its runner connects
  to `/agent/<id>` as today. `laneSave` with no `lane` takes the first agent of that line that is no lane, in Shadow, on
  None and flat; with none free it is refused (`LANE_UNKNOWN`). `seats` holds one account or one `group:<id>`.
- **`laneArm` on an armed lane** is refused (`LANE_ARMED`) before check 4: disarm first, then arm.
- **Two refusals of the Arm beside the 13** (the review of 8181a69): `ARM_OFF` after check 4, while Flatten and turn off
  was asked and the lane's program has not ended (Auto would be refused); `ARM_APPLY` when the one step after `ARM_SAVE`
  (the pick, then Auto) fails: the pick, its file and the lane file are put back exactly as they were, nothing armed.
- **The page's own messages on a lane** are checked under the agent's placement gate: `agentMode` `auto` or `copilot`,
  `agentPick` and `agentAccount` are always refused for a lane, and `agentRules` while it is armed (`LANE_ARMED`).
- **The rules in force are the Arm's**: while armed, a plan is refused and the lane disarmed (`STOP_LANE_CHANGE`, "its
  rules changed") when the sha256 of the rules in force is not the Arm's `rulesSha`.
- **The before-session check runs twice a session**: at the first look (the close before it, Friday 17:00 for a Monday)
  and again from 30 minutes before its open. At that second check no runtime connected holds the lane (`GO_RUNTIME`); a
  `lane/1` hello before the open releases that hold. A runner whose hello names no common contract holds an armed lane
  `GO_RUNTIME` for the session.
- **Stop all automation** turns the kill switch on first (as 0.6.17), so a lane it stops reports `killed` and
  `STOP_KILL`, not `STOP_ANTHONY`; Flatten and turn off and Stop new trades report `STOP_ANTHONY`.
- **`ARM_EXPOSED` right after a cancel**: the owner lock of a cancelled entry clears at the agent's next pass (about 2 s,
  fail closed); Legion retries an Arm refused with `ARM_EXPOSED` once, after a pass.
- **Legion's acks** carry the reject's `code` beside `ok` and `text`.
- **The feed's lane row**: `seats` is `{"count": n, "groups": [group ids]}` (an account seat: `"groups": []`); the row also
  carries `rulesSha` and `sizes`, per root each seat's size in seat order (one account: one; a group: its members in the
  groups message's order), null while disarmed; never an account's name. The feed also carries `laneAlerts`: one
  `{at, lane, code, why}` per disarm or hold, the last 50 within 24 hours.
- **The fills by change.** Every fill gets an id: this run's base (its start, UTC ms times 1000) plus one a fill, so an id
  from an earlier run is always below this run's base. The feed carries `fillsFrom` (the cursor it used, or null) and
  `fillsTo` (the id of the last fill it carries, or the cursor). Legion acknowledges with its answer: in a commands answer
  (first line `legion.commands/1`, with or without commands) a line `#fillsFrom<TAB><id>`, which an older ChartBridge skips
  (it is no command id); in a JSON answer a top-level `"fillsFrom": <id>` (a key of a nested object is never read). With a cursor of this run the feed carries only
  the fills after it, in the order they came; with no cursor (a Legion that sends none) or one from another run, the last
  24 hours as before. An answer with no cursor leaves the last one in force.
- **Not built in 0.9.0:** the `GATE` and `PLAN_1` to `PLAN_12` codes on the agent channel's `reject` (plan refusals keep their
  words; the lane messages and `CONTRACT` carry codes); the lane's `pc`, `mode` `off` and `day` fields in the feed (the
  agent's strip carries its day); Legion dropping `agentRules`, `agentPick` and `agentMode` for lanes (a lane refuses
  `agentPick`, `agentAccount`, `agentMode` `auto` and `copilot` itself).

## 16. Added in ChartBridge 0.9.1 (Anthony's rulings of 2026-12-16; built, not installed)

Anthony's bot rules stay the rules: a bot trades only what was armed and stops and says so when the code or the pick changes;
it keeps the trading rules (flat by 15:55, never through 17:00 to 18:00, no short days); it never breaks the account's limits;
when in doubt it does not trade and says why in one plain sentence. 0.9.1 brings the module and the order path in line:

- **One PC per firm, the takeover gap** (rule 2): a trader's new entry on a prop account needs The Desk's account ledger read in
  the last 150 seconds (two missed reads of the once a minute poll, timed from its start; 10 minutes in 0.9.0). Exits always go;
  Anthony's own ticket uses the last reading whatever its age, as before.
- **No new entry on a short day** (rule 3): on a session the shared CME calendar closes early (an early close or a holiday
  halt), the order path refuses every new entry of the bot, an agent and a lane all session, in one sentence: "No new entry
  today: a short day (an early close or a holiday halt); exits, flattens and stops still work". A session date the shared
  calendar does not cover is never guessed a full one: no new entry there either. Anthony's own trading is never held by it: his
  ticket, his copier (Anthony at the review: "Copier keeps copying") and a Copilot proposal he accepts. Exits, flattens and stops
  always work; the early close flat stays as the backstop for a position carried in. The before-session check holds an armed
  lane for such a session with `GO_SHORT_DAY` (state `held`, the Arm stands; checked again before the next session), and so does
  an Arm made on such a session or near its open.
- **The pick before every entry and once a minute** (ruling 22d, as Anthony changed it at the review: "a check every half
  second is excessive"): the armed pick file is read right before every new entry of the lane (before the placement gate, the
  roster's 2 s limit; decided under it) and in the background once a minute a lane (one read at a time, never on the agents'
  pass, which never waits on it), besides before the session and at a hello. Other bytes than the Arm's `pickSha`, or the file
  gone from the roster folder, disarm (`STOP_PICK_CHANGED`) and refuse that entry; a file that cannot be read before an entry
  refuses that entry only. A file whose size and last write time are those of its last read that matched is not hashed again.
- **Closing after a self disarm** (Anthony at the review): a lane that disarmed itself while in a trade (its pick or runtime
  build changed, its accounts changed, the roll) may still close that position by its own exit logic: its runner's `flatten` is
  taken while it holds something of its own. Never a new entry; its stop and target stay; once flat, nothing more. Not after
  Anthony's Stop, the kill switch, Legion's Demote or a restart.
- **An update between sessions** (ruling 22b, "after an update ALWAYS re-arm by hand"): an armed lane does not hold a ChartBridge
  update (the PC updater's copy gate, `/diag` `copyGate` `agentsArmed`) while it is flat between sessions: the market closed (the
  17:00 to 18:00 break, the weekend, a holiday or a halt, and never within 5 minutes of the 18:00 open, as the gate is read
  before the update lands), no position, working entry or proposal of its own and every seat idle. The update restarts
  ChartBridge and every lane comes back disarmed (`STOP_RESTART`); Anthony re-arms by hand.
- **A late runner** (ruling 23f): a lane held `GO_RUNTIME` because no runtime said hello by the check near the open is released
  by itself when a `lane/1` runtime says hello later in that session; the check before the session runs again, and the lane's
  `why` in the feed says the hold was released and when. A runner with no common contract still holds the lane for the session.
- **A pyramid version as the pick** (the live hookup, Bot-Lab `runner/pyramidpick.py`): `GET /roster` also serves a file of format
  `pyramid.version/1` (one object of exactly `format`, `version` MAJOR.MINOR, `lanes`, a list of `eval`, `funded` and `live`,
  each once, at least one, and `rules`, 1 to 80 letters, digits and `-_.:`, at most 4096 bytes; anything else is listed with why
  and cannot be picked). `laneArm` takes it as the pick exactly as a roster file: pinned by its sha256 (`pickSha`), read before
  every entry and once a minute, a change disarms (`STOP_PICK_CHANGED`). A version whose `lanes` do not name the lane's stage
  is refused (`ARM_PICK`).
- **The plan kinds a lane may send** are the agent channel's, under the lane's own rules (held by the Arm's `rulesSha`): a
  limit entry always, a market entry with `marketEntry`, a stop entry with `stopEntry`, and with `noTarget` an entry with a stop
  and no fixed target (`targetTicks` 0), closed by its stop, its time stop (`timeStopSec`), its managed exits or the flat time.
- **The Live lane** (Bot-Lab `notes/RULES.md` section 5a): a lane of stage `live` holds a firm's Live account or one of
  Anthony's own small live accounts (a group whose Type he sets to `live` by hand), never the personal account (ChartBridge's
  prop rule leaves it out). It is armed and sized as any lane: the plan's own size, at most the hard ceiling (4 minis or 40
  micros) and the account's own limits, and a cut is a refusal (`ARM_SIZE`). No prop rule binds it: the consistency rule never
  applies to a Live (or funded) account; a daily loss limit applies only when one is set on the account's group (leave it
  empty for our own accounts); our own account's floor is its group's fixed drawdown (the seed). Our own account is of no
  firm: when its group is typed `live`, The Desk lists it as live, and The Desk's firm reading (read at least once) gives it no
  firm, neither one PC per firm nor one direction per firm binds it, and a stale ledger cannot hold it. A firm's Live account
  has its firm in the ledger and keeps its firm's rules, freshness included. An account typed `live` that The Desk has not
  listed yet, or whose listing could not be read, holds (when in doubt, no trade): its Arm is refused (`ARM_SEAT`) and every
  new entry of the bot, an agent or a lane is refused, in one plain sentence. On a bots-only PC with no personal account, an account The Desk types `live`
  is prop (the lane rule never moves it).
- **The calendar's end** (the review): from 30 days before the shared CME calendar ends (2027-12-31), `/diag` and Legion's feed
  carry `calendarWarning`, one plain line (null before); after the end it says the calendar ended. Never a block before the end.
- **Plain words**: every code that refuses an Arm, holds a lane or disarms it carries one plain sentence (no code names in it) in
  `reason` or `why`, the disarm's status line too; the code and the technical detail go to the Output window. The codes are
  unchanged; no check was removed.
