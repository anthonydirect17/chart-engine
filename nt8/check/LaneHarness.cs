// ChartBridge 0.9.0, the bot module (the lane contract lane/1, nt8/LANE_CONTRACT.md), run inside the agent harness (check/AgentHarness.cs,
// its accounts, its agent manrae and its clock). MADE-UP accounts, groups, roster files and builds only.
//   the lane and its file (laneSave, a free agent, laneDelete); laneArm's 13 checks in order, each refusing the whole Arm with its code
//   and nothing changed; the Arm record; the version handshake (agentHello's contract, welcome's contract and lane, CONTRACT); an Arm
//   that stands through the 17:00 reset and the next session; the before-session check (held with GO_SEAT); every disarm
//   (STOP_ANTHONY, STOP_KILL, STOP_FLAG, STOP_RESTART, STOP_ROLL, STOP_LANE_CHANGE, STOP_PICK_CHANGED, STOP_RUNTIME_CHANGED); LANE_FILE;
//   the lane guards on the agent's own messages; a lane's plan through the unchanged plan checks; Legion's feed (contract, lanes,
//   laneAlerts, the fills by change) and its lane commands.
// 0.9.1 (Anthony's rulings of 2026-12-16): a short day holds the lane (GO_SHORT_DAY); the pick file checked on every pass (22d); an
//   armed lane flat between sessions does not hold an update (22b); a late runner releases a GO_RUNTIME hold by itself (23f); the
//   words of every code one plain sentence.
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Text.RegularExpressions;
using System.Threading;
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
                Check(Rejected("aa") && PageReject().Contains("accounts change only by saving the lane") && M.Account == "PROP-1", "a lane's account changes by laneSave only: " + PageReject());
                P("{\"type\":\"agentPick\",\"cid\":\"ap\",\"agent\":\"manrae\",\"file\":\"lanepick.json\"}");
                Check(Rejected("ap") && PageReject().Contains("set only by its Arm"), "a lane's pick is set by its Arm only: " + PageReject());
                ModeAuto("manrae", null, null);
                Check(PageReject().Contains("goes to Auto only by its Arm") && ModeNow() == "shadow", "a lane goes to Auto only by laneArm: " + PageReject());
                Mode("manrae", "copilot");
                Check(PageReject().Contains("cannot go to Copilot") && ModeNow() == "shadow", "copilot is not a lane mode: " + PageReject());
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
                Check(Coded("c11") == "ARM_SIZE" && PageReject().Contains("never cut silently") && untouched(), "11 ARM_SIZE: config.txt's gate 3 (maxQty.NQ 1) would cut the lane's 2: refused, never capped: " + PageReject());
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
                LaneRunner("sample-build-1", "lane/9");
                Check(AgentReject().Contains("\"code\":\"CONTRACT\"") && !M.Busy(), "agentHello with no common contract: CONTRACT and the connection closes: " + AgentReject());
                LaneRunner("sample-build-1", null);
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
                // the review of 8181a69 (should fix 5): no runtime connected by the check near the open holds GO_RUNTIME; a lane/1 hello
                // before the open releases it; a runner with no common contract holds GO_RUNTIME (section 7)
                Silent(6000);
                et = new DateTime(2026, 10, 14, 17, 30, 0);
                Silent(1000);
                Check(LaneState() == "held/GO_RUNTIME" && ModeNow() == "auto", "no runtime connected 30 minutes before the open: held GO_RUNTIME, the Arm stands: " + LaneState());
                LaneRunner("sample-build-1", "lane/9");
                Check(LaneState() == "held/GO_RUNTIME" && LaneJson().Contains("speaks a version of the lane rules this ChartBridge does not"), "a runner with no common contract: held GO_RUNTIME: " + LaneJson());
                LaneRunner("sample-build-1", "lane/1");
                Advance(1000);
                Check(LaneJson().Contains("\"armedFor\":\"2026-10-15\"") && LaneState() != "held/GO_RUNTIME", "a lane/1 runtime says hello before the open: the hold goes, checked again: " + LaneState());
                et = new DateTime(2026, 10, 15, 10, 0, 0);
                Advance(1000);
                Check(LaneState() == "live", "and it is live at the open: " + LaneState());
            });

            Part("lanes: the review of 8181a69: a refused Arm changes nothing; the guards under the placement gate; the rules in force", () =>
            {
                FieldInfo gateF = typeof(ChartBridgeAgent).GetField("PlaceGate", BindingFlags.NonPublic | BindingFlags.Instance);
                FieldInfo rulesF = typeof(ChartBridgeAgent).GetField("rules", BindingFlags.NonPublic | BindingFlags.Instance);
                File.WriteAllText(Path.Combine(rf, "otherpick.json"), "{\"format\":\"specrunner.roster/1\",\"bot\":\"other\"}");
                string otherSha = ShaOf(Path.Combine(rf, "otherpick.json"));
                // B1: Flatten and turn off asked (its program not ended): the Arm is refused with its own code, the pick untouched
                P("{\"type\":\"agentFlattenOff\",\"cid\":\"fo\",\"agent\":\"manrae\"}");
                Tick();
                Check(LaneState() == "stopped/STOP_ANTHONY", "Flatten and turn off: disarmed: " + LaneState());
                string pickFile = FileText("agent-manrae-pick.txt"), laneFile = FileText("lane-manrae.txt");
                P(ArmMsg("b1", "otherpick.json", otherSha));
                Check(Coded("b1") == "ARM_OFF" && M.PickNow() == "lanepick.json" && FileText("agent-manrae-pick.txt") == pickFile && FileText("lane-manrae.txt") == laneFile && ModeNow() == "shadow",
                      "B1: Arm while Flatten and turn off waits: ARM_OFF, the pick, its file and the lane file as they were: " + PageReject());
                LaneRunner("sample-build-1", "lane/1");   // its program ended and started again
                // B1: an apply that fails after the pick was set: the pick, its file and the lane file exactly as before
                ChartBridgeAgent.ApplyFaultForCheck = "manrae";
                try { P(ArmMsg("b2", "otherpick.json", otherSha)); }
                finally { ChartBridgeAgent.ApplyFaultForCheck = null; }
                Check(Coded("b2") == "ARM_APPLY" && !PageReject().Contains("FAILED") && M.PickNow() == "lanepick.json" && FileText("agent-manrae-pick.txt") == pickFile && FileText("lane-manrae.txt") == laneFile && ModeNow() == "shadow",
                      "B1: a failed apply: ARM_APPLY, nothing armed, the pick, its file and the lane file exactly as before: " + PageReject());
                // B2 (a) and (b): a page's agentRules or agentPick that waits on the placement gate while the lane is armed is refused there
                object gate = gateF.GetValue(M);
                string shaNow = ShaOf(pickPath);
                List<string> got = new List<string>();
                Thread t;
                lock (gate)
                {
                    t = new Thread(() =>
                    {
                        ChartBridgeClient other = new ChartBridgeClient(null, 778) { Origin = "http://localhost:8765" };
                        other.Tap = x => { lock (got) got.Add(x); };
                        OnClient(other, "{\"type\":\"client\",\"v\":3}");
                        OnClient(other, "{\"type\":\"auth\",\"token\":\"" + token + "\"}");
                        OnClient(other, LaneRules().Replace("\"maxQtyMNQ\":4", "\"maxQtyMNQ\":3").Replace("\"cid\":\"lr\"", "\"cid\":\"w1\""));
                        OnClient(other, "{\"type\":\"agentPick\",\"cid\":\"w2\",\"agent\":\"manrae\",\"file\":\"otherpick.json\"}");
                    });
                    t.Start();
                    Thread.Sleep(300);   // it waits on the gate this thread holds
                    P(ArmMsg("b3", "lanepick.json", shaNow));
                }
                t.Join(10000);
                string armRules = Regex.Match(FileText("lane-manrae.txt"), "rulesSha\t([0-9a-f]{64})").Groups[1].Value;
                Check(Count(page, "laneArmed") > 0 && Last(page, "laneArmed").Contains("\"cid\":\"b3\"") && ModeNow() == "auto", "B2: armed while a page's messages waited: " + PageReject());
                lock (got) Check(got.Any(x => x.Contains("\"cid\":\"w1\"") && x.Contains("LANE_ARMED")) && got.Any(x => x.Contains("\"cid\":\"w2\"") && x.Contains("set only by its Arm")),
                                 "B2: the waiting agentRules and agentPick are refused under the gate once armed: " + string.Join(" | ", got.Where(x => x.Contains("reject"))));
                Check(M.PickNow() == "lanepick.json" && LaneJson().Contains("\"rulesSha\":\"" + armRules + "\"") && LaneState() == "live", "B2: the armed lane's rules and pick are the Arm's: " + LaneState());
                // B2: the rules in force no longer the Arm's (by a path no page has): every plan refused, then disarmed at the pass
                ChartBridgeAgent.Rules changed = (ChartBridgeAgent.Rules)typeof(ChartBridgeAgent).GetMethod("RulesNow", BindingFlags.NonPublic | BindingFlags.Instance).Invoke(M, null);
                changed.MaxQty["MNQ"] = 3;
                rulesF.SetValue(M, changed);
                A(Good(NewId()));
                Check(AgentReject().Contains("STOP_LANE_CHANGE") && AgentReject().Contains("rules changed"), "B2: rules not the Arm's: a plan refused: " + AgentReject());
                Tick();
                Check(LaneState() == "stopped/STOP_LANE_CHANGE" && LaneJson().Contains("trading rules changed since it was armed") && ModeNow() == "shadow", "B2: and disarmed (STOP_LANE_CHANGE), said to Legion: " + LaneState());
                P(LaneRules());
                Check(!Rejected("lr"), "the rules set again while disarmed: " + PageReject());
            });

            Part("lanes: a group seat (members, its Type, the bench, the sizes in seat order, a member leaving)", () =>
            {
                Action<string> groups7 = members => { File.WriteAllText(Path.Combine(Dir, "groups.txt"), ChartBridgeGroups.Header + "\n#\ngroup\tg7\tLaneFunded\ton\t1000\t2000\tintraday\t3000\t50000\t-\t-\tfunded\t-\t-\n" + members); ChartBridgeGroups.StartNow(); };
                groups7("member\tPROP-1\tg7\nmember\tPROP-2\tg7\n");
                P("{\"type\":\"laneSave\",\"cid\":\"g1\",\"lane\":\"manrae\",\"stage\":\"eval\",\"seats\":[\"group:g7\"]}");
                Check(Coded("g1") == "ARM_STAGE", "a group seat: StageOf reads the group's Type (funded, not eval): " + PageReject());
                P("{\"type\":\"laneSave\",\"cid\":\"g2\",\"lane\":\"manrae\",\"stage\":\"funded\",\"seats\":[\"group:g7\"]}");
                Check(!Rejected("g2") && M.GroupId == "g7" && LaneJson().Contains("\"seats\":{\"count\":2,\"groups\":[\"g7\"]}") && !LaneJson().Contains("PROP-"), "a group seat saved: its members counted, its group id only: " + LaneJson() + PageReject());
                groups7("member\tPROP-1\tg7\nmember\tPROP-2\tg7\tbenched\n");
                string g7 = "[\"group:g7\"]";
                P(ArmMsg("g3", "lanepick.json", ShaOf(pickPath), null, g7, "funded"));
                Check(Coded("g3") == "ARM_SEAT" && PageReject().Contains("benched"), "a benched member: ARM_SEAT: " + PageReject());
                groups7("member\tPROP-2\tg7\nmember\tPROP-1\tg7\n");
                P(ArmMsg("g4", "lanepick.json", ShaOf(pickPath), null, g7, "funded"));
                Check(Last(page, "laneArmed").Contains("\"cid\":\"g4\"") && Last(page, "laneArmed").Contains("\"NQ\":{\"seats\":2,\"min\":2,\"max\":2}"), "armed on the group: every member sized: " + PageReject() + Last(page, "laneArmed"));
                Check(FileText("lane-manrae.txt").Contains("size\tPROP-1\tNQ\t2") && FileText("lane-manrae.txt").Contains("size\tPROP-2\tNQ\t2") &&
                      LaneJson().Contains("\"sizes\":{\"MNQ\":[4,4],\"NQ\":[2,2]}"), "the sizes per seat in the group's order: " + LaneJson());
                groups7("member\tPROP-2\tg7\n");
                Advance(1000);
                Check(LaneState() == "stopped/STOP_LANE_CHANGE", "a member left the group: STOP_LANE_CHANGE: " + LaneState());
                groups7("member\tPROP-2\tg7\nmember\tPROP-1\tg7\n");
                P(ArmMsg("g5", "lanepick.json", ShaOf(pickPath), null, g7, "funded"));
                Check(Last(page, "laneArmed").Contains("\"cid\":\"g5\""), "armed again: " + PageReject());
                File.WriteAllText(Path.Combine(Dir, "groups.txt"), ChartBridgeGroups.Header + "\n#\ngroup\tg7\tLaneFunded\ton\t1000\t2000\tintraday\t3000\t50000\t-\t-\tfunded\t-\t-\nmember\tPROP-2\tg7\nmember\tPROP-1\tg7\nmember\tEVAL-A\tg7\n");
                ChartBridgeGroups.StartNow();
                Advance(1000);
                Check(LaneState() == "stopped/STOP_LANE_CHANGE", "a member joined the group: STOP_LANE_CHANGE: " + LaneState());
                LaneGroups("eval");
                Advance(1000);
                P("{\"type\":\"laneSave\",\"cid\":\"g6\",\"lane\":\"manrae\",\"stage\":\"eval\",\"seats\":[\"PROP-1\"]}");
                Check(!Rejected("g6") && M.Account == "PROP-1", "back on one account: " + PageReject());
            });

            Part("lanes: every disarm", () =>
            {
                Func<string, bool> disarmed = code => ModeNow() == "shadow" && LaneState() == "stopped/" + code && !FileText("lane-manrae.txt").Contains("armedAt") && ChartBridgeLanes.AlertsJson(clock).Contains("\"code\":\"" + code + "\"");
                Action arm = () => { int n = Count(page, "laneArmed"); P(ArmMsg("re", "lanepick.json", ShaOf(pickPath))); Check(Count(page, "laneArmed") == n + 1, "armed again: " + PageReject()); Tick(); };
                arm();
                Order o = PlacedOn(prop1, Good(NewId()));
                Mode("manrae", "shadow");
                Tick();
                Check(disarmed("STOP_ANTHONY") && o != null && o.OrderState == OrderState.Cancelled, "Shadow (Stop new trades): STOP_ANTHONY, its unfilled entry cancelled: " + LaneState());
                Settle(prop1); Advance(1000);   // one agent pass: the owner lock of the cancelled entry clears (fail closed); Legion retries ARM_EXPOSED once after a pass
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
                et = new DateTime(2026, 10, 15, 17, 30, 0);
                Advance(1000);
                Check(disarmed("STOP_PICK_CHANGED"), "a pick file changed since the Arm, read before the session: STOP_PICK_CHANGED: " + LaneState());
                et = new DateTime(2026, 10, 16, 10, 0, 0);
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
                et = new DateTime(2026, 10, 16, 10, 0, 0);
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

            Lanes091(rf, pickPath);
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

    // 0.9.1 (Anthony's rulings of 2026-12-16): each part fails on 0.9.0 and passes on 0.9.1. Runs after Lanes' own parts (the lane deleted,
    // et on Friday 2026-10-16 10:00), forward in time only.
    static void Lanes091(string rf, string pickPath)
    {
        Action<string> arm = cid => { int n = Count(page, "laneArmed"); P(ArmMsg(cid, "lanepick.json", ShaOf(pickPath))); Check(Count(page, "laneArmed") == n + 1, "0.9.1: armed (" + cid + "): " + PageReject()); Tick(); };
        Part("lanes 0.9.1: setup (a lane again, a lane/1 runtime)", () =>
        {
            P("{\"type\":\"agentAccount\",\"cid\":\"n0\",\"agent\":\"manrae\",\"account\":null}");
            P("{\"type\":\"laneSave\",\"cid\":\"n1\",\"stage\":\"eval\",\"seats\":[\"PROP-1\"]}");
            Check(!Rejected("n1") && ChartBridgeLanes.IsLane("manrae"), "0.9.1: the lane saved again: " + PageReject());
            LaneRunner("sample-build-1", "lane/1");
            arm("n2");
            Check(LaneState() == "live", "0.9.1: armed and live on Friday 2026-10-16 10:00: " + LaneState());
        });

        Part("lanes 0.9.1 (22d, as Anthony changed it at the review): the pick before every new entry, and once a minute in the background", () =>
        {
            Func<int> live = () => prop1.Orders.Count(x => ChartBridgeAgents.IsEntryName(x.Name) && IsLive(x));
            // (a) a changed file refuses the next entry at once and disarms
            File.WriteAllText(pickPath, "{\"format\":\"specrunner.roster/1\",\"bot\":\"sample\",\"note\":\"changed mid-session\"}");
            int n0 = live();
            A(Good(NewId()));
            Check(AgentReject().Contains("STOP_PICK_CHANGED") && live() == n0 && LaneState() == "stopped/STOP_PICK_CHANGED" && ModeNow() == "shadow" && LaneJson().Contains("changed since the lane was armed"),
                  "22d (a): the pick changed, then an entry: refused at once, nothing placed, disarmed in plain words: " + AgentReject() + " " + LaneState());
            arm("n3");
            string keep = File.ReadAllText(pickPath);
            File.Delete(pickPath);
            A(Good(NewId()));
            Check(AgentReject().Contains("STOP_PICK_CHANGED") && live() == n0 && LaneState() == "stopped/STOP_PICK_CHANGED" && LaneJson().Contains("is gone from the roster folder"), "22d (a): the pick gone, then an entry: refused, disarmed: " + LaneState());
            File.WriteAllText(pickPath, keep);
            arm("n4");
            System.Threading.Thread.Sleep(150); Tick();   // the background read the Arm's pass started has answered
            Order o = PlacedOn(prop1, Good(NewId()));
            Check(o != null, "22d (a): the same file: the entry goes: " + AgentReject());
            Settle(prop1); Advance(1000);
            int h = ChartBridgeLanes.PickHashesForCheck;
            o = PlacedOn(prop1, Good(NewId()));
            Check(o != null && ChartBridgeLanes.PickHashesForCheck == h, "22d (a): the next entry: a file of the same size and time as its last matching read is not hashed again: " + AgentReject());
            Settle(prop1); Advance(1000);
            // (b) with no entry, the background read finds it within the minute; no pass reads the file
            File.WriteAllText(pickPath, "{\"format\":\"specrunner.roster/1\",\"bot\":\"sample\",\"note\":\"changed again, no entry\"}");
            Advance(20000); System.Threading.Thread.Sleep(100); Tick();
            Check(LaneState() == "live" && ModeNow() == "auto", "22d (b): no pass reads the file (0.9.1 first build read it every half second): 20 s later, still live: " + LaneState());
            for (int i = 0; i < 6 && LaneState() != "stopped/STOP_PICK_CHANGED"; i++) { Advance(10000); System.Threading.Thread.Sleep(100); Tick(); }
            Check(LaneState() == "stopped/STOP_PICK_CHANGED" && ModeNow() == "shadow", "22d (b): with no entry, disarmed within the minute by the background read: " + LaneState());
            File.WriteAllText(pickPath, keep);
            arm("n4b");
            // a slow folder: the background read stays out, one at a time, and no pass waits on it (a FIFO blocks its reader until written)
            if (File.Exists("/usr/bin/mkfifo") && Environment.GetEnvironmentVariable("CB_HARNESS_NO_FIFO") == null)
            {
                File.Delete(pickPath);
                System.Diagnostics.Process.Start("/usr/bin/mkfifo", pickPath).WaitForExit();
                try
                {
                Advance(61000);
                System.Diagnostics.Stopwatch sw = System.Diagnostics.Stopwatch.StartNew();
                Advance(61000);
                sw.Stop();
                Check(M.PickReadInFlightForCheck() && sw.ElapsedMilliseconds < 3000, "22d (b): a read stuck on a slow folder: still out, one at a time, and 122 passes took " + sw.ElapsedMilliseconds + " ms (no pass waits on it)");
                // the stuck read ends: a writer opens the FIFO and closes it (the reader sees its end)
                System.Threading.Tasks.Task w = System.Threading.Tasks.Task.Run(() => { try { using (FileStream fs = new FileStream(pickPath, FileMode.Open, FileAccess.Write)) { } } catch (Exception) { } });
                try { w.Wait(3000); } catch (Exception) { }
                for (int i = 0; i < 30 && M.PickReadInFlightForCheck(); i++) System.Threading.Thread.Sleep(100);
                Check(!M.PickReadInFlightForCheck(), "22d (b): the stuck read ended once the folder answered");
                }
                finally { File.Delete(pickPath); File.WriteAllText(pickPath, keep); }   // never leave the FIFO: the roster's own reader has no time limit
                Tick();
                if (LaneState() != "live") arm("n4c");
            }
            Check(LaneState() == "live", "22d: armed and live on the bot file again: " + LaneState());
        });

        Part("lanes 0.9.1 (Anthony's ruling at the review): a lane that disarmed itself in a trade may still close it", () =>
        {
            Order e = PlacedOn(prop1, Good(NewId()));
            Check(e != null, "a lane's entry: " + AgentReject());
            if (e == null) return;
            Fill(e, 1, 24999);
            Advance(1000);
            File.WriteAllText(pickPath, "{\"format\":\"specrunner.roster/1\",\"bot\":\"sample\",\"note\":\"rewritten by an install\"}");
            for (int i = 0; i < 8 && LaneState() != "stopped/STOP_PICK_CHANGED"; i++) { Advance(10000); System.Threading.Thread.Sleep(100); Tick(); }
            Check(LaneState() == "stopped/STOP_PICK_CHANGED" && PosOf(prop1, mnq) == 1, "in a trade, the pick changed: disarmed, the position kept with its stop and target: " + LaneState());
            A(Good(NewId()));
            Check(AgentReject().Length > 0 && prop1.Orders.Count(x => ChartBridgeAgents.IsEntryName(x.Name) && IsLive(x)) == 0, "never a new entry once disarmed: " + AgentReject());
            int calls = prop1.Calls.Count, rj = Count(agentOut, "reject");
            A("{\"type\":\"flatten\"}");
            Advance(1000); Advance(1000);
            Check(Count(agentOut, "reject") == rj && prop1.Calls.Skip(calls).Any(c => c.Contains(" ag:manrae flat")), "the bot may still close it by its own exit logic: its flatten is taken (0.9.1 first build: flatten is for auto mode only): " + AgentReject() + " | " + string.Join(" | ", prop1.Calls.Skip(calls)));
            FillFlat(prop1, 1);
            A("{\"type\":\"flatten\"}");
            Check(AgentReject().Contains("flatten is for auto mode only"), "once flat, nothing more is taken: " + AgentReject());
            File.WriteAllText(pickPath, "{\"format\":\"specrunner.roster/1\",\"bot\":\"sample\"}");
            arm("n4d");
            Order e2 = PlacedOn(prop1, Good(NewId()));
            if (e2 != null) { Fill(e2, 1, 24999); Advance(1000); }
            P("{\"type\":\"laneDisarm\",\"cid\":\"n4e\",\"lane\":\"manrae\",\"flatten\":false}");
            A("{\"type\":\"flatten\"}");
            Check(e2 != null && AgentReject().Contains("flatten is for auto mode only") && PosOf(prop1, mnq) == 1, "not after Anthony's own Stop: the bot's flatten is refused there (his Flatten and turn off closes it): " + AgentReject());
            P("{\"type\":\"agentFlattenOff\",\"cid\":\"n4f\",\"agent\":\"manrae\"}");
            Advance(1000); Advance(1000);
            FillFlat(prop1, 1);
            Settle(prop1);
            LaneRunner("sample-build-1", "lane/1");
            arm("n4g");
            Check(LaneState() == "live", "armed again, flat: " + LaneState());
        });

        Part("lanes 0.9.1 (the live hookup): a pyramid version file as the pick (pyramid.version/1)", () =>
        {
            P("{\"type\":\"laneDisarm\",\"cid\":\"py0\",\"lane\":\"manrae\",\"flatten\":false}");
            string pv = Path.Combine(rf, "pyramid-7-3.json");
            File.WriteAllText(pv, "{\"format\": \"pyramid.version/1\", \"version\": \"7.3\", \"lanes\": [\"eval\", \"funded\"], \"rules\": \"ring-2026-12\"}");
            string why, list = ChartBridgeRoster.Read(out why);
            Check(ChartBridgeRoster.PickProblem("pyramid-7-3.json") == null && list.Contains("{\"name\":\"pyramid-7-3.json\",\"ok\":true"), "pyramid: GET /roster serves a pyramid version file: " + list);
            int n = Count(page, "laneArmed");
            P(ArmMsg("py1", "pyramid-7-3.json", ShaOf(pv)));
            Tick();
            Check(Count(page, "laneArmed") == n + 1 && FileText("lane-manrae.txt").Contains("armPick\tpyramid-7-3.json") && FileText("lane-manrae.txt").Contains("armPickSha\t" + ShaOf(pv)) && LaneState() == "live",
                  "pyramid: laneArm takes it as the pick, pinned by its sha256: " + PageReject() + " " + LaneState());
            Order o = PlacedOn(prop1, Good(NewId()));
            Check(o != null, "pyramid: the lane's entry goes (the pick read before it is the same file): " + AgentReject());
            Settle(prop1); Advance(1000);
            File.WriteAllText(pv, "{\"format\": \"pyramid.version/1\", \"version\": \"7.4\", \"lanes\": [\"eval\", \"funded\"], \"rules\": \"ring-2026-12\"}");
            A(Good(NewId()));
            Check(AgentReject().Contains("STOP_PICK_CHANGED") && LaneState() == "stopped/STOP_PICK_CHANGED", "pyramid: another version in the file: the next entry refused and the lane disarmed, as any pick: " + LaneState());
            foreach (string[] bad in new[] {
                new[] { "pyramid-bad1.json", "{\"format\":\"pyramid.version/1\",\"version\":\"7\",\"lanes\":[\"eval\"],\"rules\":\"r1\"}", "MAJOR.MINOR" },
                new[] { "pyramid-bad2.json", "{\"format\":\"pyramid.version/1\",\"version\":\"7.3\",\"lanes\":[\"eval\"],\"rules\":\"r1\",\"extra\":1}", "nothing else" },
                new[] { "pyramid-bad3.json", "{\"format\":\"pyramid.version/1\",\"version\":\"7.3\",\"lanes\":[\"eval\",\"eval\"],\"rules\":\"r1\"}", "each at most once" },
                new[] { "pyramid-bad4.json", "{\"format\":\"pyramid.version/1\",\"version\":\"7.3\",\"lanes\":[],\"rules\":\"r1\"}", "each at most once" },
                new[] { "pyramid-bad5.json", "{\"format\":\"pyramid.version/1\",\"version\":\"7.3\",\"lanes\":[\"eval\"],\"rules\":\"no spaces allowed\"}", "plain words" } })
            {
                string bp = Path.Combine(rf, bad[0]);
                File.WriteAllText(bp, bad[1]);
                string pp = ChartBridgeRoster.PickProblem(bad[0]) ?? "";
                P(ArmMsg("py-" + bad[0], bad[0], ShaOf(bp)));
                Check(pp.Contains(bad[2]) && Coded("py-" + bad[0]) == "ARM_PICK" && ModeNow() == "shadow", "pyramid: a malformed version file is not served and cannot be armed (" + bad[2] + "): " + pp + " " + PageReject());
                File.Delete(bp);
            }
            string pl = Path.Combine(rf, "pyramid-live.json");
            File.WriteAllText(pl, "{\"format\":\"pyramid.version/1\",\"version\":\"8.0\",\"lanes\":[\"live\"],\"rules\":\"r1\"}");
            P(ArmMsg("py3", "pyramid-live.json", ShaOf(pl)));
            Check(Coded("py3") == "ARM_PICK" && PageReject().Contains("is a pyramid version for live lanes, not for a eval lane"), "pyramid: a version made for other lanes cannot arm this one: " + PageReject());
            foreach (string f in new[] { pv, pl }) File.Delete(f);
            arm("py4");
            Check(LaneState() == "live", "back on the roster file: " + LaneState());
        });

        Part("lanes 0.9.1: a lane's plan may be a limit entry, a stop entry, or carry no fixed target (its stop, the flat time and its time stop close it)", () =>
        {
            P("{\"type\":\"laneDisarm\",\"cid\":\"pk0\",\"lane\":\"manrae\",\"flatten\":false}");
            P(LaneRules().Replace("}", ",\"stopEntry\":true,\"noTarget\":true}"));
            Check(!Rejected("lr"), "the lane's rules allow a stop entry and no target (set while disarmed): " + PageReject());
            arm("pk1");
            Last2();
            Order lim = PlacedOn(prop1, Good(NewId()));
            Check(lim != null && lim.OrderType == OrderType.Limit, "a lane's limit entry: " + AgentReject());
            Settle(prop1); Advance(1000);
            Order st = PlacedOn(prop1, Plan(NewId(), "MNQ", "buy", "stop", "25001", 1, 8, 16, 600));
            Check(st != null && st.OrderType == OrderType.StopMarket, "a lane's stop entry (its rules allow it): " + AgentReject());
            Settle(prop1); Advance(1000);
            Order nt = PlacedOn(prop1, Plan(NewId(), "MNQ", "buy", "limit", "24999", 1, 8, 0, 600, ",\"timeStopSec\":900"));
            Check(nt != null && Regex.IsMatch(nt.Name ?? "", " s8 t0$"), "a lane's entry with no fixed target: a stop always, the exit by its time stop and the flat time: " + AgentReject() + " " + (nt != null ? nt.Name : ""));
            Settle(prop1); Advance(1000);
            P("{\"type\":\"laneDisarm\",\"cid\":\"pk2\",\"lane\":\"manrae\",\"flatten\":false}");
            P(LaneRules());
            arm("pk3");
        });

        Part("lanes 0.9.1 (Bot-Lab rules 5a): a Live lane on our own account, sized like funded with no prop rule", () =>
        {
            FieldInfo frF = typeof(ChartBridgeGroups).GetField("firmReading", BindingFlags.NonPublic | BindingFlags.Static);
            FieldInfo lpF = typeof(ChartBridgeGroups).GetField("ledgerProp", BindingFlags.NonPublic | BindingFlags.Static);
            FieldInfo ltF = typeof(ChartBridgeGroups).GetField("laneTyped", BindingFlags.NonPublic | BindingFlags.Static);
            FieldInfo llF = typeof(ChartBridgeGroups).GetField("liveListed", BindingFlags.NonPublic | BindingFlags.Static);
            object firmsWas = frF.GetValue(null), ledgerWas = lpF.GetValue(null), typedWas = ltF.GetValue(null), listedWas = llF.GetValue(null);
            try
            {
                P("{\"type\":\"laneDisarm\",\"cid\":\"lv0\",\"lane\":\"manrae\",\"flatten\":false}");
                File.WriteAllText(Path.Combine(Dir, "groups.txt"), ChartBridgeGroups.Header + "\n#\ngroup\tg5\tLaneEval\ton\t1000\t2000\tintraday\t3000\t50000\t-\t-\teval\t-\t-\nmember\tPROP-1\tg5\ngroup\tg8\tOwnLive\ton\t1000\t2000\tintraday\t3000\t50000\t-\t-\tlive\t-\t-\nmember\tPROP-2\tg8\n");
                ChartBridgeGroups.StartNow();
                // a firm reading 20 minutes old that gives PROP-1 its firm and PROP-2 none (our own account)
                ChartBridgeGroups.FirmsForCheck(new Dictionary<string, string> { { "PROP-1", "Made-up Lucid" } }, new Dictionary<string, string> { { "Made-up Lucid", ChartBridgeGroups.FirmHere() } }, UtcMsNow() - 20 * 60000);
                // not listed by The Desk yet (or its list not read): when in doubt, no trade: no Arm, no new entry, in plain words
                P("{\"type\":\"laneSave\",\"cid\":\"lv1\",\"lane\":\"manrae\",\"stage\":\"live\",\"seats\":[\"PROP-2\"]}");
                Check(!Rejected("lv1"), "a Live lane saved on PROP-2: " + PageReject());
                P(LaneRules().Replace("\"maxQtyNQ\":2", "\"maxQtyNQ\":4").Replace("\"maxQtyMNQ\":4", "\"maxQtyMNQ\":40"));
                foreach (string[] listed in new[] { null, new[] { "PROP-1" } })
                {
                    ChartBridgeGroups.LiveListedForCheck(listed);
                    P(ArmMsg("lvh", "lanepick.json", ShaOf(pickPath), null, "[\"PROP-2\"]", "live"));
                    Check(Coded("lvh") == "ARM_SEAT" && PageReject().Contains("The Desk does not list it as one of our own live accounts yet") && ModeNow() == "shadow" &&
                          (Gate("agent:manrae", prop2, "MNQ", true) ?? "").Contains("so it takes no new entry") && (Gate("bot", prop2, "MNQ", true) ?? "").Contains("so it takes no new entry"),
                          "a live account The Desk " + (listed == null ? "list not read yet" : "has not listed") + ": the Arm and every new entry held, in plain words: " + PageReject());
                }
                // on a bots-only PC with no personal account, The Desk typing an account live makes it prop (the lane rule never moves it)
                string w;
                // a live row The Desk does not mark own (a firm's Live account the firm reading misses, or an older Desk): never ours, it holds
                List<ChartBridgeGroups.LaneRow> rows = ChartBridgeGroups.LaneRows("{\"v\":1,\"accounts\":[{\"account\":\"PROP-2\",\"kind\":\"live\"},{\"account\":\"PROP-1\",\"kind\":\"eval\"}]}", out w);
                typeof(ChartBridgeGroups).GetMethod("NoteTyped", BindingFlags.NonPublic | BindingFlags.Static).Invoke(null, new object[] { rows });
                Check(rows != null && rows[0].LiveTyped && !rows[0].Own && !ChartBridgeGroups.OwnLive("PROP-2") && (ChartBridgeGroups.LiveHoldWhy("PROP-2") ?? "").Contains("does not list it as one of our own"),
                      "a live account The Desk does not mark own is never ours: it holds (when in doubt, no trade)");
                rows = ChartBridgeGroups.LaneRows("{\"v\":1,\"accounts\":[{\"account\":\"PROP-2\",\"kind\":\"live\",\"own\":true},{\"account\":\"PROP-1\",\"kind\":\"eval\",\"own\":true}]}", out w);
                typeof(ChartBridgeGroups).GetMethod("NoteTyped", BindingFlags.NonPublic | BindingFlags.Static).Invoke(null, new object[] { rows });
                Check(rows != null && rows[0].Own && !rows[1].Own, "own is read on a live row only: " + w);
                Check(rows != null && rows[0].LiveTyped && rows[0].Kind == null && ChartBridgeGroups.InLedger("PROP-2") && ChartBridgeGroups.InLedger("PROP-1"), "The Desk's live type: in the ledger's prop accounts, never a lane rule kind: " + w);
                Check(ChartBridgeGroups.OwnLive("PROP-2") && !ChartBridgeGroups.OwnLive("PROP-1") && !ChartBridgeGroups.FirmScope("PROP-2") && ChartBridgeGroups.LiveHoldWhy("PROP-2") == null, "our own live account (typed live by hand, no firm in the ledger) is of no firm: no firm guard binds it");
                P(ArmMsg("lv2", "lanepick.json", ShaOf(pickPath), null, "[\"PROP-2\"]", "live"));
                Check(Last(page, "laneArmed").Contains("\"cid\":\"lv2\"") && Last(page, "laneArmed").Contains("\"stage\":\"live\"") && Last(page, "laneArmed").Contains("\"NQ\":{\"seats\":1,\"min\":4,\"max\":4}"),
                      "laneArm takes a Live lane on our own account, sized by the plan's rule up to the hard ceiling (4 minis), a stale firm reading no bar to it: " + PageReject() + Last(page, "laneArmed"));
                Tick();
                Order o = PlacedOn(prop2, Good(NewId()));
                Check(o != null, "its entry goes: no firm guard, no firm freshness: " + AgentReject());
                Settle(prop2); Advance(1000);
                Check(!ChartBridgeAgent.ConsistencyApplies("live") && !ChartBridgeAgent.ConsistencyApplies("funded") && ChartBridgeAgent.ConsistencyApplies("eval"), "no consistency rule on a Live account (nor funded); an eval keeps it");
                // a firm's Live account (its firm in the ledger) keeps its firm's rules, freshness included
                ChartBridgeGroups.FirmsForCheck(new Dictionary<string, string> { { "PROP-1", "Made-up Lucid" }, { "PROP-2", "Made-up Lucid" } }, new Dictionary<string, string> { { "Made-up Lucid", ChartBridgeGroups.FirmHere() } }, UtcMsNow() - 20 * 60000);
                A(Good(NewId()));
                Check(AgentReject().Contains("was last read 20 minutes ago") && !ChartBridgeGroups.OwnLive("PROP-2") && ChartBridgeGroups.LiveHoldWhy("PROP-2") == null, "a firm's Live account: its firm's rules still bind it (a stale reading holds a trader): " + AgentReject());
                P("{\"type\":\"laneDisarm\",\"cid\":\"lv3\",\"lane\":\"manrae\",\"flatten\":false}");
            }
            finally
            {
                frF.SetValue(null, firmsWas); lpF.SetValue(null, ledgerWas); ltF.SetValue(null, typedWas); llF.SetValue(null, listedWas);
                LaneGroups("eval");
                P("{\"type\":\"laneSave\",\"cid\":\"lv4\",\"lane\":\"manrae\",\"stage\":\"eval\",\"seats\":[\"PROP-1\"]}");
                P(LaneRules());
                arm("lv5");
            }
        });

        Part("lanes 0.9.1 (22b): an armed lane flat between sessions does not hold an update", () =>
        {
            int others = ChartBridgeAgents.ArmedCount() - (M.ArmedForCopy() ? 1 : 0);
            Check(M.ArmedForCopy(), "22b: armed in the session: it holds an update");
            et = new DateTime(2026, 10, 16, 17, 30, 0);   // Friday after the close: the weekend
            Advance(1000);
            Check(ModeNow() == "auto" && !M.ArmedForCopy() && ChartBridgeAgents.ArmedCount() == others && ChartBridgeServer.CopyGateJson(false).Contains("\"agentsArmed\":" + others),
                  "22b: armed, flat, the market closed: it does not hold an update (0.9.0 counted it): " + ChartBridgeServer.CopyGateJson(false));
            SetPos(prop1, mnq, 1);
            Check(M.ArmedForCopy(), "22b: a position on its seat between sessions: it holds the update");
            Settle(prop1);
            Check(!M.ArmedForCopy(), "22b: flat again: it does not");
            Restart();
            Check(LaneState() == "stopped/STOP_RESTART" && ModeNow() == "shadow", "22b: after the update (a restart) the lane comes back disarmed: re-armed by hand: " + LaneState());
        });

        Part("lanes 0.9.1 (23f): a late runner releases a hold for no runtime by itself", () =>
        {
            LaneRunner("sample-build-1", "lane/1");
            arm("n5");
            Silent(6000);   // the runtime goes away
            et = new DateTime(2026, 10, 18, 17, 30, 0);   // Sunday, 30 minutes before the open of the session of 2026-10-19
            Silent(1000);
            Check(LaneState() == "held/GO_RUNTIME" && LaneJson().Contains("not running and ready 30 minutes before the open"), "23f: no runtime near the open: held GO_RUNTIME: " + LaneState());
            et = new DateTime(2026, 10, 19, 10, 0, 0);   // after the open, still no runtime
            Silent(1000);
            Check(LaneState() == "held/GO_RUNTIME", "23f: still held after the open: " + LaneState());
            LaneRunner("sample-build-1", "lane/1");
            Advance(1000);
            Check(LaneState() == "live" && LaneJson().Contains("after the open, so the hold for a missing bot program was released by itself") && LaneJson().Contains("\"armedFor\":\"2026-10-19\""),
                  "23f: a lane/1 runtime says hello after the open: the hold is released by itself and the feed says so (0.9.0 held it all session): " + LaneJson());
            Order o = PlacedOn(prop1, Good(NewId()));
            Check(o != null, "23f: and it trades: " + AgentReject());
            Settle(prop1); Tick();
        });

        Part("lanes 0.9.1 (rule 3): a short day holds the lane (GO_SHORT_DAY), the Arm stands", () =>
        {
            et = new DateTime(2026, 11, 25, 17, 30, 0);   // the break before the session of 2026-11-26 (Thanksgiving, a holiday halt)
            Advance(1000);
            Check(LaneState() == "held/GO_SHORT_DAY" && ModeNow() == "auto" && FileText("lane-manrae.txt").Contains("armedAt") && LaneJson().Contains(ChartBridgeGroups.ShortDayWords),
                  "rule 3: a short day: held GO_SHORT_DAY with its one sentence, the Arm stands: " + LaneJson());
            Check(ChartBridgeLanes.AlertsJson(clock).Contains("\"code\":\"GO_SHORT_DAY\""), "rule 3: said to Legion (laneAlerts)");
            et = new DateTime(2026, 11, 26, 10, 0, 0);
            Advance(1000);
            A(Good(NewId()));
            Check(AgentReject().Contains("GO_SHORT_DAY") && prop1.Orders.Count(x => ChartBridgeAgents.IsEntryName(x.Name) && IsLive(x)) == 0, "rule 3: a plan on the short day: refused with the code, nothing placed: " + AgentReject());
            et = new DateTime(2026, 11, 29, 17, 30, 0);   // Sunday before the open of 2026-11-30, a full session
            Advance(1000);
            Check(!M.ArmedForCopy(), "22b: armed, flat, 30 minutes before the open: it does not hold an update: " + LaneState());
            et = new DateTime(2026, 11, 29, 17, 56, 0);
            Advance(1000);
            Check(M.ArmedForCopy(), "the review of c5068d7: within 5 minutes of the open it holds the update again (the copy gate decides when read, not when it lands)");
            et = new DateTime(2026, 11, 30, 10, 0, 0);
            Advance(1000);
            Check(LaneState() == "live" && LaneJson().Contains("\"armedFor\":\"2026-11-30\""), "rule 3: the next full session: live again with no new Arm: " + LaneState());
            P("{\"type\":\"laneDisarm\",\"cid\":\"n9\",\"lane\":\"manrae\",\"flatten\":false}");
            Check(LaneState() == "stopped/STOP_ANTHONY" && LaneJson().Contains("Anthony disarmed the lane") && Last(page, "status").Contains("disarmed: Anthony disarmed the lane") && !Last(page, "status").Contains("STOP_ANTHONY"),
                  "the end: disarmed, said in one plain sentence, the code only in the Output window: " + LaneState() + " " + Last(page, "status"));
            // the review of c5068d7: an Arm made on a short day is held GO_SHORT_DAY at once, as the before-session check holds it
            et = new DateTime(2026, 12, 24, 10, 0, 0);
            Advance(1000);
            arm("n10");
            Check(LaneState() == "held/GO_SHORT_DAY" && LaneJson().Contains("\"armedFor\":null") && Last(page, "status").Contains("sits this session out"), "an Arm on a short day: held GO_SHORT_DAY at once, never live: " + LaneJson());
            A(Good(NewId()));
            Check(AgentReject().Contains("GO_SHORT_DAY"), "and its plan is refused with the code: " + AgentReject());
            P("{\"type\":\"laneDisarm\",\"cid\":\"n11\",\"lane\":\"manrae\",\"flatten\":false}");
            // the review of c5068d7: the shared calendar's end said 30 days before it, in Legion's feed and /diag; never a block before it
            et = new DateTime(2027, 11, 30, 10, 0, 0);
            Check(ChartBridgeLegion.Core("null", "null", new string[0], null).Contains("\"calendarWarning\":null"), "the calendar's end: nothing said 31 days before it");
            et = new DateTime(2027, 12, 6, 10, 0, 0);
            string core = ChartBridgeLegion.Core("null", "null", new string[0], null);
            Check(core.Contains("\"calendarWarning\":\"ChartBridge's CME holiday calendar ends on 2027-12-31 (25 days left): copy in the new shared calendar before then") && ChartBridgeGroups.ShortDayWhy(new DateTime(2027, 12, 6)) == null,
                  "the calendar's end: one plain line in Legion's feed within 30 days, and no block before the end: " + core.Substring(core.IndexOf("calendarWarning")));
            et = new DateTime(2028, 1, 4, 10, 0, 0);
            Check(ChartBridgeLanes.CalendarWarning(et).Contains("ended on 2027-12-31"), "the calendar's end: after it, said as ended");
        });
    }
}
