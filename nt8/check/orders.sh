#!/bin/sh
# Build and run the order-gate harness (needs mono-mcs and mono). Every refused order must never reach
# the stand-in account; brackets must follow fills. Then the PIN on ChartBridge's own page (check/PinHarness.cs)
# the seam between backfill and live trades (check/SeamHarness.cs), the side of every trade (check/SidesHarness.cs),
# the session tables and the served window (check/WindowHarness.cs, 0.3.5), the daily bars (check/BarsHarness.cs, 0.3.6) and the
# 0.3.7 data side: settlement, higher-timeframe bars, the weekly profile, the gate's stop edges and CME holidays (check/DataHarness.cs).
# 0.6.25: the delta table: its seconds against every trade and side, the 18:00 reset, a late start, missed seconds, the message and its
# size, the seam with the held trades, the served window's sides, and the file saved, read back after a restart and joined (check/DeltaHarness.cs).
# 0.4.0: quote-only markets, their rolls and settlement times, the tape counters, error lines and /diag health (check/MarketsHarness.cs).
# 0.4.0: accounts, the per-account checkmark, Gone, Archive and cancel from the Working orders tab (check/AccountsHarness.cs).
# 0.4.0: Merge stops and targets, every refusal, the swap, the restore and the fallback (check/MergeHarness.cs).
# 0.4.0: the copier engine, Anthony's Sim test list (check/CopierHarness.cs).
# 0.4.0: the bot channel: Sim101 only, shadow, copilot and auto, the rails, the heartbeat, the secret and the off switch (check/BotHarness.cs).
# 0.4.0: stop-limit and MIT entries, Order Strategies, breakeven and trailing, managed.txt and the restart (check/StrategiesHarness.cs).
# 0.4.0: the cross-lane rules, every order lane together (check/IntegrationHarness.cs).
# 0.5.0: the agent channel: plans and their checks, modes, proposals, timers, the flat time, the owner lock, accounts (check/AgentHarness.cs).
# 0.5.8: prop groups: groups.txt and account-marks.txt, one direction per group (every source), the account numbers (check/GroupsHarness.cs).
# 0.6.6: the stop record to The Desk: every stop's price at send and each modify, the switch, the queue and the post (check/StopsHarness.cs).
# 0.6.9: the order record to The Desk: every order type and change, the quotes at submission, the queue and the post (check/RecordHarness.cs);
# the decision id of a group entry, the orders sent unchanged (check/GroupsHarness.cs). 0.6.15: the 1 second pull retired (check/BarsHarness.cs Retired1s).
# 0.6.16: prop accounts: one Auto restore after a restart, prop only, inside the same trading day; since 0.6.18 Auto ends at 17:00 ET for every agent, also when the reset did not run (check/AgentHarness.cs PropAccounts).
# 0.6.17: Kill all for the prop accounts: flatten, the kill switch, Shadow; agents not on prop accounts, the personal account and other accounts untouched (check/AgentHarness.cs PropAccounts, kill all).
# 0.6.19: the day's profit stop: a plan's dayStopDollars and the consistency mark on an account that is not funded; reached, the trader's own flatten and a stand-down until the roll; nothing while it holds nothing (check/AgentHarness.cs DayStop).
# 0.6.22: the lanes run themselves (check/AgentHarness.cs PropAccounts, the lane rule part; a lane trader kept through the reset), the day's loss stop
# (check/AgentHarness.cs DayLoss) and the voice calls, listen and play only (check/AgentHarness.cs Voice).
# 0.6.21: the pick (check/AgentHarness.cs Pick), accountState's profitToday, and the roster reader tightened (top-level format, drive-letter
# path, a 2 MB answer; check/BotHarness.cs Http).
# 0.6.20: the roster: GET /roster serves the Lab's roster files from rosterFolder, read only, each checked (check/BotHarness.cs Http).
# 0.6.18: entry rules per trader: a market entry and an entry with no target only when the trader's rules allow each; a stop always (check/AgentHarness.cs EntryRules).
# 0.5.6: the time check: SNTP time stamps and its formula, every answer that is none, a time server of its own on 127.0.0.1, what the pages and the Output window are told (check/ClockHarness.cs).
# 0.6.27: /diag copyGate, what the PC updater asks before it copies a new ChartBridge by itself: counts only, never a name, read only (check/CopyGateHarness.cs).
# 0.8.0: the heartbeat file a watcher on this PC reads: its shape, connection names only, the atomic replace, the off switch, a write error (check/HeartbeatHarness.cs).
# 0.8.0 (the reset build items 10 to 12): the early close flat, the runner's expected position, the held list (check/OrderPathHarness.cs, run inside AgentHarness).
# 0.8.3: the calendar roll of NQ with MNQ and ES with MES (0.8.1 rolled by liquidity): the December weekend, holds and the loud error, pins, a PC off through the roll, a 0.8.1 file, two PCs, per session, Legion's roll block (check/RollHarness.cs).
# 0.9.0: the bot module, the lane contract lane/1: the lane, laneArm's 13 checks, the disarms, the before-session check, the handshake, Legion's lanes and fills by change (check/LaneHarness.cs, run inside AgentHarness).
# 0.9.1 (Anthony's rulings of 2026-12-16): the firm reading fresh for 2 minutes (check/AgentHarness.cs), no automated entry on a short day (check/OrderPathHarness.cs), the lane held GO_SHORT_DAY, the pick on every pass, a lane flat between sessions and the copy gate, a late runner's release (check/LaneHarness.cs Lanes091).
# 0.9.2 (Anthony 2026-12-18, "Teach ChartBridge exits"): the whole target at the nearest level, the middle band target and the EMA trail, each against the engine's rules ported a second time, through the order path, every refusal, a feed drop and a restart (check/AgentHarness.cs PiecesFive).
# The build goes to $CHARTBRIDGE_ORDERS_EXE when set (kept); else to a path of its own for this run ($TMPDIR or /tmp, chartbridge-orders-<pid>.exe, deleted after), so parallel runs never share a build.
out="${CHARTBRIDGE_ORDERS_EXE:-${TMPDIR:-/tmp}/chartbridge-orders-$$.exe}"
cd "$(dirname "$0")/.." && mcs -langversion:5 -nowarn:67,169,219,414 -r:System.dll -r:System.Core.dll -out:"$out" \
  ChartBridge.cs ChartBridgeOrders.cs ChartBridgePin.cs ChartBridgeBars.cs ChartBridgeTape.cs ChartBridgeV3.cs ChartBridgeAccounts.cs ChartBridgeMerge.cs ChartBridgeTicks.cs ChartBridgeCopier.cs ChartBridgeBot.cs ChartBridgeAgents.cs ChartBridgeStrategies.cs ChartBridgeOrderRecord.cs ChartBridgeGroups.cs ChartBridgeStops.cs check/Nt8Stubs.cs ChartBridgeLegion.cs ChartBridgeRoll.cs ChartBridgeLanes.cs check/OrdersHarness.cs check/PinHarness.cs check/SeamHarness.cs check/SidesHarness.cs check/WindowHarness.cs check/DeltaHarness.cs check/BarsHarness.cs check/DataHarness.cs check/TicksHarness.cs check/MarketsHarness.cs check/AccountsHarness.cs check/MergeHarness.cs check/CopierHarness.cs check/BotHarness.cs check/StrategiesHarness.cs check/IntegrationHarness.cs check/AgentHarness.cs check/ClockHarness.cs check/GroupsHarness.cs check/StopsHarness.cs check/RecordHarness.cs check/GapHarness.cs check/GapReproHarness.cs check/WindowGapHarness.cs check/CopyGateHarness.cs check/LegionHarness.cs check/OrderPathHarness.cs check/HeartbeatHarness.cs check/RollHarness.cs check/LaneHarness.cs && mono "$out"
rc=$?
[ -n "$CHARTBRIDGE_ORDERS_EXE" ] || rm -f "$out" "${out%.exe}.pdb" "$out.mdb"
exit $rc
