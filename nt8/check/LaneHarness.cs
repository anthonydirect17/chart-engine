// ChartBridge 0.9.0, the bot module (the lane contract lane/1, nt8/LANE_CONTRACT.md), run inside the agent harness (check/AgentHarness.cs,
// its accounts, its agent manrae and its clock). MADE-UP accounts, groups, roster files and builds only.
//   the lane and its file (laneSave, a free agent, laneDelete); laneArm's 13 checks in order, each refusing the whole Arm with its code
//   and nothing changed; the Arm record; the version handshake (agentHello's contract, welcome's contract and lane, CONTRACT); an Arm
//   that stands through the 17:00 reset and the next session; the before-session check (held with GO_SEAT); every disarm
//   (STOP_ANTHONY, STOP_KILL, STOP_FLAG, STOP_RESTART, STOP_ROLL, STOP_LANE_CHANGE, STOP_PICK_CHANGED, STOP_RUNTIME_CHANGED); LANE_FILE;
//   the lane guards on the agent's own messages; a lane's plan through the unchanged plan checks; Legion's feed (contract, lanes,
//   laneAlerts, the fills by change) and its lane commands.
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;
using NinjaTrader.Cbi;
using NinjaTrader.NinjaScript.AddOns;

public static partial class AgentHarness
{
    static string LaneFile { get { return Path.Combine(Dir, "lane-manrae.txt"); } }
    static string LaneJson() { return ChartBridgeLanes.FeedJson(); }
    static string LaneState() { Match m = Regex.Match(LaneJson(), "\"id\":\"manrae\",\"stage\":[^,]*,\"state\":\"([a-z ]+)\",\"since\":[0-9]+,\"code\":(null|\"([A-Z_0-9]+)\")"); return m.Success ? m.Groups[1].Value + (m.Groups[3].Success && m.Groups[3].Value.Length > 0 ? "/" + m.Groups[3].Value : "") : "?"; }
    static string LaneRules() { return "{\"type\":\"agentRules\",\"cid\":\"lr\",\"agent\":\"manrae\",\"roots\":\"NQ,MNQ\",\"maxQtyNQ\":2,\"maxQtyMNQ\":4,\"entryFrom\":\"09:45\",\"entryUntil\":\"15:00\",\"flatAt\":\"15:55\",\"maxExpireSec\":1800,\"maxTrades\":0,\"maxLosses\":0}"; }
    static string ArmMsg(string cid, string pick, string sha, string extra = null, string seats = "[\"PROP-1\"]", string stage = "eval", string contract = "lane/1")
    {
        return "{\"type\":\"laneArm\",\"cid\":\"" + cid + "\",\"lane\":\"manrae\",\"pick\":\"" + pick + "\",\"pickSha\":\"" + sha + "\",\"seats\":" + seats + ",\"stage\":\"" + stage + "\",\"contract\":\"" + contract + "\"" + (extra ?? "") + "}";
    }
    static string Coded(string cid) { string r = PageReject(); return r.Contains("\"cid\":\"" + cid + "\"") ? Regex.Match(r, "\"code\":\"([A-Z_0-9]+)\"").Groups[1].Value : ""; }
    static void LaneGroups(string type)
    {
        File.WriteAllText(Path.Combine(Dir, "groups.txt"), ChartBridgeGroups.Header + "\n#\ngroup\tg5\tLaneEval\ton\t1000\t2000\tintraday\t3000\t50000\t-\t-\t" + type + "\t-\t-\nmember\tPROP-1\tg5\ngroup\tg6\tOther\ton\t1000\t2000\tintraday\t3000\t50000\t-\t-\tfunded\t-\t-\nmember\tPROP-2\tg6\n");
        ChartBridgeGroups.StartNow();
    }
    // A runner that speaks lane/1 (or not), on a new connection.
    static void LaneRunner(string build, string contract)
    {
        if (ac != null && M.Busy()) Silent(6000);
        ac = new ChartBridgeClient(null, -100);
        ac.Tap = s => { lock (agentOut) agentOut.Add(s); };
        M.Attach(ac);
        A("{\"type\":\"agentHello\",\"name\":\"Manrae\",\"build\":\"" + build + "\"" + (contract == null ? "" : ",\"contract\":\"" + contract + "\"") + "}");
    }

    static void Lanes()
    {
        string rf = Path.Combine(home, "made-up-lane-roster");
        string pickPath = Path.Combine(rf, "lanepick.json");
        string sha = null;
        try
        {
            Part("lanes: setup", () =>
            {
                PropStart("PROP-1", true);
                LaneGroups("eval");
                Directory.CreateDirectory(rf);
                ChartBridgeRoster.FolderSetting = rf;
                File.WriteAllText(pickPath, "{\"format\":\"specrunner.roster/1\",\"bot\":\"sample\"}");
                sha = ShaOf(pickPath);
                ChartBridgeRoll.Reset();
                Check(!ChartBridgeLanes.IsLane("manrae") && !File.Exists(LaneFile) && ChartBridgeLanes.FeedJson() == "[]", "lanes: none to begin with (no lane file)");
            });

            Part("lanes: laneSave takes a free agent; the lane guards", () =>
            {
                P(ArmMsg("a0", "lanepick.json", sha));
                Check(Coded("a0") == "LANE_UNKNOWN", "laneArm on no lane: LANE_UNKNOWN: " + PageReject());
                P("{\"type\":\"laneSave\",\"cid\":\"s0\",\"stage\":\"eval\",\"seats\":[\"PROP-1\"]}");
                Check(Coded("s0") == "LANE_UNKNOWN" && !File.Exists(LaneFile), "laneSave: no agent is free (each on an account): LANE_UNKNOWN, nothing written: " + PageReject());
                P("{\"type\":\"agentAccount\",\"cid\":\"an\",\"agent\":\"manrae\",\"account\":null}");
                P("{\"type\":\"laneSave\",\"cid\":\"s1\",\"stage\":\"funded\",\"seats\":[\"PROP-1\"]}");
                Check(Coded("s1") == "ARM_STAGE" && !File.Exists(LaneFile), "laneSave: an account whose group is eval saved as funded: ARM_STAGE: " + PageReject());
                P("{\"type\":\"laneSave\",\"cid\":\"s2\",\"stage\":\"eval\",\"seats\":[\"PROP-1\",\"PROP-2\"]}");
                Check(Coded("s2") == "ARM_SEAT", "laneSave: two seats: one account or one group only: " + PageReject());
                int rj = Count(page, "reject");
                P("{\"type\":\"laneSave\",\"cid\":\"s3\",\"stage\":\"eval\",\"seats\":[\"PROP-1\"]}");
                Check(Count(page, "reject") == rj && ChartBridgeLanes.IsLane("manrae") && FileText("lane-manrae.txt").Contains("stage\teval") && FileText("lane-manrae.txt").Contains("seat\tPROP-1") &&
                      FileText("lane-manrae.txt").Contains("contract\tlane/1") && M.Account == "PROP-1" && Any(page, 0, "Lane manrae saved"), "laneSave: a new lane on the first free agent (manrae), its file written, the agent on its seat: " + PageReject());
                Check(LaneState() == "empty", "laneSave: a new lane is empty (no pick): " + LaneState());
                Check(!LaneJson().Contains("PROP-1") && LaneJson().Contains("\"seats\":{\"count\":1,\"groups\":[]}") && LaneJson().Contains("\"contract\":\"lane/1\""), "the feed's lane: counts and group ids only, never an account's name: " + LaneJson());
                P("{\"type\":\"agentAccount\",\"cid\":\"aa\",\"agent\":\"manrae\",\"account\":\"PROP-2\"}");
                Check(Rejected("aa") && PageReject().Contains("seats change by laneSave") && M.Account == "PROP-1", "a lane's account changes by laneSave only: " + PageReject());
                P("{\"type\":\"agentPick\",\"cid\":\"ap\",\"agent\":\"manrae\",\"file\":\"lanepick.json\"}");
                Check(Rejected("ap") && PageReject().Contains("set by its Arm"), "a lane's pick is set by its Arm only: " + PageReject());
                ModeAuto("manrae", null, null);
                Check(PageReject().Contains("goes to Auto only by its Arm") && ModeNow() == "shadow", "a lane goes to Auto only by laneArm: " + PageReject());
                Mode("manrae", "copilot");
                Check(PageReject().Contains("copilot is not a lane mode") && ModeNow() == "shadow", "copilot is not a lane mode: " + PageReject());
            });

            Part("lanes: laneArm's 13 checks in order, each refusing the whole Arm", () =>
            {
                Func<bool> untouched = () => ModeNow() == "shadow" && !FileText("lane-manrae.txt").Contains("armedAt") && M.PickNow() == null;
                P(ArmMsg("c1", "lanepick.json", sha, ",\"extra\":\"x\""));
                Check(Coded("c1") == "ARM_STRICT" && untouched(), "1 ARM_STRICT: an unknown key: " + PageReject());
                P("{\"type\":\"laneArm\",\"cid\":\"c1b\",\"lane\":\"manrae\",\"pick\":\"lanepick.json\",\"pickSha\":\"" + sha + "\",\"seats\":\"PROP-1\",\"stage\":\"eval\",\"contract\":\"lane/1\"}");
                Check(Coded("c1b") == "ARM_STRICT" && untouched(), "1 ARM_STRICT: seats not a list: " + PageReject());
                P("{\"type\":\"laneArm\",\"cid\":\"c1c\",\"lane\":\"manrae\",\"pick\":\"lanepick.json\",\"seats\":[\"PROP-1\"],\"stage\":\"eval\",\"contract\":\"lane/1\"}");
                Check(Coded("c1c") == "ARM_STRICT" && untouched(), "1 ARM_STRICT: a key left out (pickSha): " + PageReject());
                P(ArmMsg("c2", "lanepick.json", sha).Replace("\"lane\":\"manrae\"", "\"lane\":\"nobody\""));
                Check(Coded("c2") == "LANE_UNKNOWN" && untouched(), "2 LANE_UNKNOWN: " + PageReject());
                P(ArmMsg("c3", "lanepick.json", sha, null, "[\"PROP-1\"]", "eval", "lane/2"));
                Check(Coded("c3") == "CONTRACT" && untouched(), "3 CONTRACT: lane/2: " + PageReject());
                P("{\"type\":\"agentKill\",\"cid\":\"k1\",\"agent\":\"manrae\",\"on\":true}");
                P(ArmMsg("c4", "lanepick.json", sha));
                Check(Coded("c4") == "ARM_KILLED" && untouched(), "4 ARM_KILLED: " + PageReject());
                P("{\"type\":\"agentKill\",\"cid\":\"k2\",\"agent\":\"manrae\",\"on\":false}");
                SetPos(prop1, mnq, 1);
                P(ArmMsg("c5", "lanepick.json", sha));
                Check(Coded("c5") == "ARM_EXPOSED" && untouched(), "5 ARM_EXPOSED: a position on the seat it did not open: " + PageReject());
                Settle(prop1);
                P(ArmMsg("c6", "lanepick.json", sha, null, "[\"PROP-1\"]", "funded"));
                Check(Coded("c6") == "ARM_STAGE" && untouched(), "6 ARM_STAGE: not the lane's stage: " + PageReject());
                P(ArmMsg("c7", "lanepick.json", sha, null, "[\"PROP-2\"]"));
                Check(Coded("c7") == "ARM_SEAT" && untouched(), "7 ARM_SEAT: not the lane's seat: " + PageReject());
                prop1.Connection.Status = ConnectionStatus.Disconnected;
                P(ArmMsg("c7b", "lanepick.json", sha));
                Check(Coded("c7b") == "ARM_SEAT" && PageReject().Contains("not connected") && untouched(), "7 ARM_SEAT: a seat not connected: " + PageReject());
                prop1.Connection.Status = ConnectionStatus.Connected; SteadyAll();
                P(ArmMsg("c8", "missing.json", sha));
                Check(Coded("c8") == "ARM_PICK" && untouched(), "8 ARM_PICK: a file the roster does not serve: " + PageReject());
                P(ArmMsg("c9", "lanepick.json", new string('0', 64)));
                Check(Coded("c9") == "ARM_PICK_SHA" && untouched(), "9 ARM_PICK_SHA: another sha256: " + PageReject());
                try { Gone(Path.Combine(Dir, "agent-manrae-rules.txt")); } catch (Exception) { }
                Restart();
                P(ArmMsg("c10", "lanepick.json", sha));
                Check(Coded("c10") == "ARM_RULES" && untouched(), "10 ARM_RULES: no rules set for the lane (Legion's Arm sends the pick's own first): " + PageReject());
                P(LaneRules());
                Check(!Rejected("lr"), "the lane's rules set while disarmed: " + PageReject());
                ChartBridgeOrders.ReadConfig("maxQty.NQ", "1");
                P(ArmMsg("c11", "lanepick.json", sha));
                Check(Coded("c11") == "ARM_SIZE" && PageReject().Contains("never a silent cap") && untouched(), "11 ARM_SIZE: config.txt's gate 3 (maxQty.NQ 1) would cut the lane's 2: refused, never capped: " + PageReject());
                ChartBridgeOrders.ReadConfig("maxQty.NQ", "5");
                DateTime etWas = et;
                ChartBridgeRoll.PairOf("NQ").LiveMonth(new DateTime(2026, 12, 9, 10, 0, 0));   // the record: 12-26 in use
                et = new DateTime(2026, 12, 11, 17, 30, 0);   // past rollAt (17:00 the Friday a week before expiry), the roll not made
                P(ArmMsg("c12", "lanepick.json", sha));
                Check(Coded("c12") == "ARM_ROLL" && PageReject().Contains("roll to 03-27 is due") && untouched(), "12 ARM_ROLL: the roll due and not made on this PC: " + PageReject());
                et = etWas;
                ChartBridgeRoll.Reset();
                ChartBridgeLanes.SaveFaultForCheck = () => "a fault made by the harness";
                P(ArmMsg("c13", "lanepick.json", sha));
                ChartBridgeLanes.SaveFaultForCheck = null;
                Check(Coded("c13") == "ARM_SAVE" && untouched(), "13 ARM_SAVE: the lane file not written: nothing armed, the lane exactly as it was: " + PageReject());
            });

            Part("lanes: the Arm, the handshake and a lane's plan", () =>
            {
                int rj = Count(page, "reject");
                P(ArmMsg("ok1", "lanepick.json", sha));
                string armed = Last(page, "laneArmed");
                Check(Count(page, "reject") == rj && armed.Contains("\"cid\":\"ok1\"") && armed.Contains("\"pickSha\":\"" + sha + "\"") && armed.Contains("\"contract\":\"lane/1\"") && armed.Contains("\"stage\":\"eval\"") &&
                      armed.Contains("\"chartBridge\":\"" + ChartBridgeServer.Version + "\"") && armed.Contains("\"runtime\":null") && Regex.IsMatch(armed, "\"rulesSha\":\"[0-9a-f]{64}\"") && !armed.Contains("PROP-1") &&
                      armed.Contains("\"NQ\":{\"seats\":1,\"min\":2,\"max\":2}") && armed.Contains("\"MNQ\":{\"seats\":1,\"min\":4,\"max\":4}"),
                      "laneArmed: the Arm record (sizes per root from the size function, no runtime yet, counts only): " + armed + " " + PageReject());
                string lf = FileText("lane-manrae.txt");
                Check(ModeNow() == "auto" && M.PickNow() == "lanepick.json" && lf.Contains("armedAt\t") && lf.Contains("armPickSha\t" + sha) && lf.Contains("size\tPROP-1\tNQ\t2") && lf.Contains("runtime\t-") && !AutoFileThere,
                      "the Arm in one step: pick and Auto, the Arm record in the lane file, no saved Auto (never restored): " + lf.Replace("\n", " | "));
                Check(Regex.IsMatch(LaneJson(), "\"rulesSha\":\"[0-9a-f]{64}\",\"sizes\":\\{\"MNQ\":\\[4\\],\"NQ\":\\[2\\]\\}"), "the feed's lane row: rulesSha and each seat's size per root: " + LaneJson());
                Check(LaneState() == "setting up", "armed with a runner before lane/1: setting up: " + LaneState());
                A(Good(NewId()));
                Check(AgentReject().Contains("GO_RUNTIME") && prop1.Orders.Count(x => ChartBridgeAgents.IsEntryName(x.Name) && IsLive(x)) == 0, "a runner with no contract never trades a lane: refused in check 2: " + AgentReject());
                LaneRunner("sample-build-1", "lane/9");
                Check(AgentReject().Contains("\"code\":\"CONTRACT\"") && !M.Busy(), "agentHello with no common contract: CONTRACT and the connection closes: " + AgentReject());
                LaneRunner("sample-build-1", "lane/1");
                string w = Last(agentOut, "welcome");
                Check(w.Contains("\"contract\":\"lane/1\"") && w.Contains("\"lane\":{\"id\":\"manrae\",\"stage\":\"eval\",\"state\":") && FileText("lane-manrae.txt").Contains("runtime\tsample-build-1"),
                      "agentHello with contract lane/1: welcome carries contract and lane; the first build after the Arm is recorded: " + w);
                Tick();
                Check(LaneState() == "live", "armed, checked for the session, inside its window, a lane/1 runtime: live: " + LaneState());
                Order o = PlacedOn(prop1, Good(NewId()));
                Check(o != null && o.Quantity == 1, "a lane's plan goes through the plan checks and the order path unchanged: placed on its seat: " + AgentReject());
                Tick();
                Check(LaneState() == "holding", "a working entry: holding: " + LaneState());
                Settle(prop1); Tick();
                A(Plan(NewId(), "NQ", "buy", "limit", "24999", 3, 8, 16, 600));
                Check(AgentReject().Contains("qty must be a whole number from 1 to 2"), "the lane's plan over its rule: refused by plan check 4 as before: " + AgentReject());
                P(LaneRules().Replace("\"maxQtyMNQ\":4", "\"maxQtyMNQ\":3"));
                Check(Rejected("lr") && PageReject().Contains("LANE_ARMED"), "agentRules refused while armed: " + PageReject());
            });

            Part("lanes: an Arm stands through the 17:00 reset and into the next session", () =>
            {
                ResetOnce(() => Check(ModeNow() == "auto" && M.Account == "PROP-1", "the 17:00 reset: a lane keeps its seat and its Arm"));
                et = new DateTime(2026, 10, 12, 10, 0, 0);   // the next session (Monday)
                Advance(1000);
                Check(ModeNow() == "auto" && LaneState() == "live" && LaneJson().Contains("\"armedFor\":\"2026-10-12\""), "the next session: still armed, the before-session check passed for it: " + LaneJson());
                Order o = PlacedOn(prop1, Good(NewId()));
                Check(o != null, "and it trades the next session with no new Arm: " + AgentReject());
                Settle(prop1); Tick();
            });

            Part("lanes: the before-session check holds for a session; the Arm stands", () =>
            {
                prop1.Connection.Status = ConnectionStatus.Disconnected;
                et = new DateTime(2026, 10, 12, 17, 30, 0);   // the break: the check for 2026-10-13
                Advance(1000);
                Check(LaneState() == "held/GO_SEAT" && ModeNow() == "auto" && FileText("lane-manrae.txt").Contains("armedAt"), "a seat not connected before the session: held GO_SEAT, the Arm stands: " + LaneState());
                Check(ChartBridgeLanes.AlertsJson(clock).Contains("\"code\":\"GO_SEAT\""), "said to Legion (laneAlerts)");
                prop1.Connection.Status = ConnectionStatus.Connected; SteadyAll();
                et = new DateTime(2026, 10, 13, 10, 0, 0);
                Advance(1000);
                Check(LaneState() == "held/GO_SEAT", "held for that whole session, even once the seat is back: " + LaneState());
                A(Good(NewId()));
                Check(AgentReject().Contains("GO_SEAT"), "a plan while held: refused with the code: " + AgentReject());
                et = new DateTime(2026, 10, 13, 17, 30, 0);
                Advance(1000);
                et = new DateTime(2026, 10, 14, 10, 0, 0);
                Advance(1000);
                Check(LaneState() == "live" && LaneJson().Contains("\"armedFor\":\"2026-10-14\""), "checked again before the next session: armed for it: " + LaneState());
            });

            Part("lanes: every disarm", () =>
            {
                Func<string, bool> disarmed = code => ModeNow() == "shadow" && LaneState() == "stopped/" + code && !FileText("lane-manrae.txt").Contains("armedAt") && ChartBridgeLanes.AlertsJson(clock).Contains("\"code\":\"" + code + "\"");
                Action arm = () => { int n = Count(page, "laneArmed"); P(ArmMsg("re", "lanepick.json", ShaOf(pickPath))); Check(Count(page, "laneArmed") == n + 1, "armed again: " + PageReject()); Tick(); };
                Order o = PlacedOn(prop1, Good(NewId()));
                Mode("manrae", "shadow");
                Tick();
                Check(disarmed("STOP_ANTHONY") && o != null && o.OrderState == OrderState.Cancelled, "Shadow (Stop new trades): STOP_ANTHONY, its unfilled entry cancelled: " + LaneState());
                Settle(prop1); Advance(3000);   // the cancelled entry's seat record clears on the passes after its cancel
                arm();
                P("{\"type\":\"laneDisarm\",\"cid\":\"d1\",\"lane\":\"manrae\",\"flatten\":false}");
                Check(disarmed("STOP_ANTHONY") && Last(page, "status").Contains("\"cid\":\"d1\""), "laneDisarm: STOP_ANTHONY, answered with its cid");
                arm();
                P("{\"type\":\"laneDemote\",\"cid\":\"d2\",\"lane\":\"manrae\"}");
                Check(disarmed("STOP_FLAG"), "laneDemote: STOP_FLAG");
                arm();
                P("{\"type\":\"agentKill\",\"cid\":\"k3\",\"agent\":\"manrae\",\"on\":true}");
                Tick();
                Check(LaneState() == "killed/STOP_KILL" && ModeNow() == "shadow" && !FileText("lane-manrae.txt").Contains("armedAt"), "the kill switch: disarmed, state killed: " + LaneState());
                P("{\"type\":\"agentKill\",\"cid\":\"k4\",\"agent\":\"manrae\",\"on\":false}");
                Tick();
                Check(LaneState() == "stopped/STOP_KILL", "released: stopped STOP_KILL until armed again: " + LaneState());
                arm();
                File.WriteAllText(pickPath, "{\"format\":\"specrunner.roster/1\",\"bot\":\"sample\",\"note\":\"changed\"}");
                et = new DateTime(2026, 10, 14, 17, 30, 0);
                Advance(1000);
                Check(disarmed("STOP_PICK_CHANGED"), "a pick file changed since the Arm, read before the session: STOP_PICK_CHANGED: " + LaneState());
                et = new DateTime(2026, 10, 15, 10, 0, 0);
                arm();
                LaneRunner("sample-build-2", "lane/1");
                Check(disarmed("STOP_RUNTIME_CHANGED"), "a runtime whose build is not the Arm's: STOP_RUNTIME_CHANGED: " + LaneState());
                LaneRunner("sample-build-1", "lane/1");
                arm();
                LaneGroups("funded");
                Advance(1000);
                Check(disarmed("STOP_LANE_CHANGE"), "the seat's group turned funded: STOP_LANE_CHANGE: " + LaneState());
                LaneGroups("eval");
                arm();
                ChartBridgeRoll.PairOf("NQ").LiveMonth(new DateTime(2026, 12, 9, 10, 0, 0));
                et = new DateTime(2026, 12, 11, 17, 0, 0);
                Advance(1000);
                Check(disarmed("STOP_ROLL") && LaneJson().Contains("re-arm after the roll"), "rollAt: the module disarms its lane, STOP_ROLL: " + LaneJson());
                ChartBridgeRoll.Reset();
                et = new DateTime(2026, 10, 15, 10, 0, 0);
                arm();
                Restart();
                Check(disarmed("STOP_RESTART") && Logged("now disarmed (STOP_RESTART): manrae") && !AutoFileThere, "a restart: STOP_RESTART, no restore, said: " + LaneState());
                string core = ChartBridgeLegion.Core("null", "null", new string[0], null);
                Check(core.Contains("\"lanes\":[{\"id\":\"manrae\"") && core.Contains("\"format\":\"legion.pc/1\",\"contract\":\"lane/1\"") && core.Contains("\"laneAlerts\":["), "Legion's feed: contract beside format, lanes and laneAlerts");
            });

            Part("lanes: Legion's lane commands, laneDelete, LANE_FILE", () =>
            {
                Check(new[] { "laneArm", "laneDisarm", "laneSave", "laneDelete", "laneDemote" }.All(t => ChartBridgeLegion.Commands.Contains(t)), "Legion's command list gains the five lane types");
                ChartBridgeLegion.Clear();
                ChartBridgeLegion.Run("lg1", ArmMsg("x", "lanepick.json", ShaOf(pickPath)).Replace("\"cid\":\"x\",", ""));
                Check(ChartBridgeLegion.AcksJson().Contains("\"id\":\"lg1\",\"type\":\"laneArm\",\"ok\":true") && ModeNow() == "auto", "Legion's laneArm runs through the page's own handler: armed: " + ChartBridgeLegion.AcksJson());
                Check(FileText("lane-manrae.txt").Contains("armedBy\tlg1"), "armedBy: the Legion command's id");
                P("{\"type\":\"laneDelete\",\"cid\":\"x1\",\"lane\":\"manrae\"}");
                Check(Coded("x1") == "LANE_ARMED" && File.Exists(LaneFile), "laneDelete refused while armed: " + PageReject());
                ChartBridgeLegion.Run("lg2", "{\"type\":\"laneDisarm\",\"lane\":\"manrae\",\"flatten\":true}");
                Check(ChartBridgeLegion.AcksJson().Contains("\"id\":\"lg2\",\"type\":\"laneDisarm\",\"ok\":true") && LaneState() == "stopped/STOP_ANTHONY", "Legion's laneDisarm with its flatten: " + ChartBridgeLegion.AcksJson());
                Corrupt(LaneFile, "# made-up\ncontract\tlane/1\nstage\tnot-a-stage\n");
                Restart();
                Check(LaneState() == "held/LANE_FILE", "a lane file that cannot be read: held LANE_FILE, its .bak never taken: " + LaneState());
                P(ArmMsg("x2", "lanepick.json", ShaOf(pickPath)));
                Check(Coded("x2") != "" && ModeNow() == "shadow", "no Arm on an unreadable lane file: " + PageReject());
                File.WriteAllLines(LaneFile, new[] { "# made-up", "contract\tlane/1", "stage\teval", "seat\tPROP-1", "pick\t-", "pickSha\t-" });
                Restart();
                P("{\"type\":\"laneDelete\",\"cid\":\"x3\",\"lane\":\"manrae\"}");
                Check(!Rejected("x3") && !File.Exists(LaneFile) && !ChartBridgeLanes.IsLane("manrae"), "laneDelete on a stopped, flat lane: the file gone: " + PageReject());
            });

            Part("lanes: Legion's fills by change", () =>
            {
                ChartBridgeLegion.Clear();
                ChartBridgeLegion.ReadConfig("legion", "http://127.0.0.1:1");
                try
                {
                    for (int i = 0; i < 3; i++) ChartBridgeLegion.OnExec("{\"type\":\"exec\",\"u\":" + clock.ToString("0") + ",\"n\":" + i + "}");
                    string range, fl = ChartBridgeLegion.FillsJson(clock, out range);
                    double b = ChartBridgeLegion.FillBase;
                    Check(fl.Contains("\"n\":0") && fl.Contains("\"n\":2") && range == ",\"fillsFrom\":null,\"fillsTo\":" + ((long)(b + 3)).ToString(), "fills: no cursor from Legion: the full list as before, fillsTo the last fill's id: " + range);
                    ChartBridgeLegion.TakeCursor("legion.commands/1\n#fillsFrom\t" + ((long)(b + 2)).ToString() + "\n");
                    fl = ChartBridgeLegion.FillsJson(clock, out range);
                    Check(!fl.Contains("\"n\":1") && fl.Contains("\"n\":2") && range == ",\"fillsFrom\":" + ((long)(b + 2)).ToString() + ",\"fillsTo\":" + ((long)(b + 3)).ToString(), "fills: the cursor in a commands answer: only the fills after it: " + fl + range);
                    ChartBridgeLegion.TakeCursor("{\"ok\":true,\"fillsFrom\":" + ((long)(b + 3)).ToString() + "}");
                    fl = ChartBridgeLegion.FillsJson(clock, out range);
                    Check(fl == "[]" && range == ",\"fillsFrom\":" + ((long)(b + 3)).ToString() + ",\"fillsTo\":" + ((long)(b + 3)).ToString(), "fills: the cursor in a JSON answer: nothing new, nothing sent again: " + range);
                    Check(ChartBridgeLegion.TakeAnswer("legion.commands/1\n#fillsFrom\t1\n") == 0, "fills: the cursor line is never read as a command");
                    ChartBridgeLegion.TakeCursor("{\"ok\":true,\"fillsFrom\":5}");
                    fl = ChartBridgeLegion.FillsJson(clock, out range);
                    Check(fl.Contains("\"n\":0") && range.StartsWith(",\"fillsFrom\":null"), "fills: a cursor from another run (below this run's base): the full list: " + range);
                }
                finally { ChartBridgeLegion.ResetConfig(); ChartBridgeLegion.Clear(); }
            });
        }
        finally
        {
            ChartBridgeLanes.SaveFaultForCheck = null;
            ChartBridgeOrders.ReadConfig("maxQty.NQ", "5");
            ChartBridgeRoll.Reset();
            foreach (string f in new[] { LaneFile, Path.Combine(Dir, "groups.txt") }) { try { Gone(f); } catch (Exception) { } }
            ChartBridgeGroups.StartNow();
            ChartBridgeLanes.Clear();
            ChartBridgeRoster.FolderSetting = "";
            et = new DateTime(2026, 10, 9, 10, 0, 0);
        }
    }
}
