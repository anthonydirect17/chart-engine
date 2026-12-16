// ChartBridge's bot module: the lanes (ChartBridge 0.9.0, the lane contract lane/1). Part of the ChartBridge add-on; install it with
// the other files. The spec is nt8/LANE_CONTRACT.md (frozen as written) and nt8/PROTOCOL.md, "The lane contract (lane/1)".
//
// A lane is one bot trading one eval, one group of evals, one funded account or (later) one live account, on this PC. Here a lane is
// an agent of config.txt's agents line (its runner connects to /agent/<id> as today, one connection a lane) with a lane file,
// lane-<id>.txt next to config.txt: its stage, its seat (one account or group:<id>), its pick and the Arm record. The agent does the
// trading exactly as before: every plan goes through its plan checks 1 to 12, the owner lock, the shared gates and the order path,
// unchanged; this file only decides WHEN the lane may enter (armed, the before-session check passed, its runtime speaking lane/1) and
// adds one refusal to the agent's checks for a lane that may not. It never places an order of its own; a disarm cancels the lane's
// own unfilled entries through the agent's own cancel, and laneDisarm with flatten runs the agent's own flatten.
//
//   laneArm      one step, all or nothing: the 13 checks of LANE_CONTRACT.md section 4 in order (the first that fails refuses the
//                whole Arm with its code and nothing changes), then the pick and Auto under the agent's placement gate.
//   An Arm stands until stopped (no end at 17:00 ET for a lane); it is checked before each session (GO_PICK, GO_HOLD, GO_SEAT,
//   GO_RUNTIME, GO_SIZE): a failed check holds the lane for that session, the Arm stands.
//   Disarmed (stopped, mode shadow, unfilled entries cancelled, a position kept with its stop and target, the Arm record cleared from
//   the file, one line to Legion) by: laneDisarm and every Stop of Anthony's (STOP_ANTHONY), the kill switch (STOP_KILL), Legion's
//   Demote (STOP_FLAG), a restart (STOP_RESTART: every lane starts disarmed, no restore), the roll at rollAt (STOP_ROLL), a change of
//   its stage or seats (STOP_LANE_CHANGE), a changed pick file (STOP_PICK_CHANGED) and a changed runtime build (STOP_RUNTIME_CHANGED).
//   The roll itself is never changed: the module reads the roll's decision (ChartBridgeRoll, read only) and disarms its own lanes.
// 0.9.1 (Anthony's rules of 2026-12-16): no new entry on a short day (GO_SHORT_DAY, the before-session check; the order path refuses
// every automated entry that day too, ChartBridgeGroups.ShortDayWhy), and every code that refuses an Arm, holds a lane or disarms
// it comes with one plain sentence Anthony can read (no code names in it; the technical detail goes to the Output window).
// Written in C# 5 syntax (NinjaTrader 8 compiles NinjaScript as C# 5).
#region Using declarations
using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Security.Cryptography;
using System.Text;
using System.Text.RegularExpressions;
using NinjaTrader.Cbi;
#endregion

namespace NinjaTrader.NinjaScript.AddOns
{
    // The Arm record (LANE_CONTRACT.md section 4), kept in the lane file while armed.
    public sealed class ChartBridgeLaneArm
    {
        public double ArmedAt;
        public string ArmedBy, Pick, PickSha, RulesSha, Stage, ChartBridge, Contract, Runtime;
        public List<string> Seats = new List<string>();
        public List<string[]> Sizes = new List<string[]>();   // account, root, contracts (the size function's answer at the Arm)
        public ChartBridgeLaneArm Copy()
        {
            return new ChartBridgeLaneArm { ArmedAt = ArmedAt, ArmedBy = ArmedBy, Pick = Pick, PickSha = PickSha, RulesSha = RulesSha, Stage = Stage, ChartBridge = ChartBridge,
                                            Contract = Contract, Runtime = Runtime, Seats = Seats.ToList(), Sizes = Sizes.Select(x => (string[])x.Clone()).ToList() };
        }
        public string Json()
        {
            StringBuilder b = new StringBuilder("{");
            b.Append("\"armedAt\":").Append(ArmedAt.ToString("0", CultureInfo.InvariantCulture))
             .Append(",\"armedBy\":").Append(CbJson.Str(ArmedBy ?? "page"))
             .Append(",\"pick\":").Append(CbJson.Str(Pick ?? "")).Append(",\"pickSha\":").Append(CbJson.Str(PickSha ?? ""))
             .Append(",\"rulesSha\":").Append(CbJson.Str(RulesSha ?? ""))
             .Append(",\"seats\":[").Append(string.Join(",", Seats.Select(s => CbJson.Str(ChartBridgeLanes.SeatWords(s))))).Append(']')
             .Append(",\"sizes\":").Append(ChartBridgeLanes.SizesJson(Sizes))
             .Append(",\"stage\":").Append(CbJson.Str(Stage ?? "")).Append(",\"chartBridge\":").Append(CbJson.Str(ChartBridge ?? ""))
             .Append(",\"contract\":").Append(CbJson.Str(Contract ?? "")).Append(",\"runtime\":").Append(Runtime == null ? "null" : CbJson.Str(Runtime)).Append('}');
            return b.ToString();
        }
    }

    // One lane (LANE_CONTRACT.md section 2). Its fields change only under ChartBridgeLanes.Sync.
    public sealed class ChartBridgeLane
    {
        public string Id, Stage, Seat, Pick, PickSha;
        public ChartBridgeLaneArm Arm;
        public string StopCode, StopWhy;           // the last disarm (state stopped while not armed)
        public double StopSince;
        public string HeldCode, HeldWhy, HeldSession;   // the before-session check's failure, for that session only
        public string ReleasedWhy, ReleasedSession;     // 0.9.1 (23f): a GO_RUNTIME hold released by a late runner's hello, said for that session
        public double HeldSince;
        public string CheckedSession, ArmedFor;   // the session the before-session check ran for, and the one it passed for
        public string FileBroken;                 // LANE_FILE: lane-<id>.txt could not be read (never its .bak on its own)
        public string State = "empty", Code, Why;
        public double Since;
    }

    public static class ChartBridgeLanes
    {
        public const string Contract = "lane/1";
        public const int MaxAlerts = 50;
        public const double AlertKeepMs = 24 * 3600 * 1000.0;
        public static readonly string[] States = { "empty", "setting up", "armed waiting", "live", "holding", "flat time", "day stopped", "stood down", "killed", "held", "stopped" };
        public static readonly string[] ArmCodes = { "ARM_STRICT", "LANE_UNKNOWN", "CONTRACT", "ARM_KILLED", "ARM_EXPOSED", "ARM_STAGE", "ARM_SEAT", "ARM_PICK", "ARM_PICK_SHA", "ARM_RULES", "ARM_SIZE", "ARM_ROLL", "ARM_SAVE" };
        public static readonly string[] Stages = { "eval", "funded", "live" };
        public static readonly string[] MessageTypes = { "laneArm", "laneDisarm", "laneSave", "laneDelete", "laneDemote" };
        internal static readonly object Sync = new object();
        private static readonly Dictionary<string, ChartBridgeLane> Lanes = new Dictionary<string, ChartBridgeLane>(StringComparer.Ordinal);
        private static readonly List<string> Alerts = new List<string>();   // {"at","lane","code","why"} for Legion's alerts, newest last
        private static readonly List<double> AlertAt = new List<double>();
        public static Func<string> SaveFaultForCheck;   // the harness: a non-null answer fails a lane file write (unused in NinjaTrader)

        public static string FileName(string id) { return "lane-" + id + ".txt"; }
        public static string PathOf(string id) { return Path.Combine(ChartBridgeConfig.Folder, FileName(id)); }
        public static bool IsLane(string id) { if (id == null) return false; lock (Sync) return Lanes.ContainsKey(id); }
        public static ChartBridgeLane Get(string id) { ChartBridgeLane l; if (id == null) return null; lock (Sync) return Lanes.TryGetValue(id, out l) ? l : null; }
        public static List<ChartBridgeLane> All() { lock (Sync) return Lanes.Values.OrderBy(x => x.Id, StringComparer.Ordinal).ToList(); }
        public static bool Armed(string id) { ChartBridgeLane l = Get(id); lock (Sync) return l != null && l.Arm != null; }
        public static string SeatWords(string seat) { return seat != null && seat.StartsWith("group:", StringComparison.Ordinal) ? seat : "account"; }   // never an account's name to Legion
        public static void Clear() { lock (Sync) { Lanes.Clear(); Alerts.Clear(); AlertAt.Clear(); } }
        internal static void Add(ChartBridgeLane l) { lock (Sync) Lanes[l.Id] = l; }      // laneSave, a new lane
        internal static void Remove(string id) { lock (Sync) Lanes.Remove(id); }        // laneDelete

        // ---------------------------------------------------------- the lane file
        // lane-<id>.txt: "# ..." lines, then "key<TAB>value" lines: contract, stage, seat, pick, pickSha, and while armed the Arm record
        // (armedAt, armedBy, armPick, armPickSha, rulesSha, armSeat, size<TAB>account<TAB>root<TAB>n, armStage, chartBridge, armContract,
        // runtime). Written whole through a temp file with the last good copy kept as .bak (ChartBridgeFiles.WriteLines, the 0.6.3 rule).
        internal static List<string> FileLines(ChartBridgeLane l)
        {
            List<string> x = new List<string> { "# ChartBridge lane " + l.Id + " (lane/1): written by ChartBridge from Legion's lane commands; never edit it by hand", "contract\t" + Contract };
            x.Add("stage\t" + (l.Stage ?? "-"));
            x.Add("seat\t" + (l.Seat ?? "-"));
            x.Add("pick\t" + (l.Pick ?? "-"));
            x.Add("pickSha\t" + (l.PickSha ?? "-"));
            ChartBridgeLaneArm a = l.Arm;
            if (a != null)
            {
                x.Add("armedAt\t" + a.ArmedAt.ToString("0", CultureInfo.InvariantCulture));
                x.Add("armedBy\t" + (a.ArmedBy ?? "page"));
                x.Add("armPick\t" + a.Pick);
                x.Add("armPickSha\t" + a.PickSha);
                x.Add("rulesSha\t" + a.RulesSha);
                foreach (string s in a.Seats) x.Add("armSeat\t" + s);
                foreach (string[] z in a.Sizes) x.Add("size\t" + z[0] + "\t" + z[1] + "\t" + z[2]);
                x.Add("armStage\t" + a.Stage);
                x.Add("chartBridge\t" + a.ChartBridge);
                x.Add("armContract\t" + a.Contract);
                x.Add("runtime\t" + (a.Runtime ?? "-"));
            }
            return x;
        }
        private static readonly object SaveLock = new object();   // one lane file write at a time (the review of 8181a69)
        internal static string Save(ChartBridgeLane l)
        {
            Func<string> f = SaveFaultForCheck;
            string fault = f != null ? f() : null;
            if (fault != null) return fault;
            lock (SaveLock)
            {
                List<string> lines;
                lock (Sync) lines = FileLines(l);
                try { ChartBridgeAgent.WriteWhole(PathOf(l.Id), lines); return null; }
                catch (Exception ex) { return ex.GetType().Name + ": " + ex.Message; }
            }
        }
        private static readonly Regex SeatRx = new Regex("^(group:g[1-9][0-9]{0,8}|[A-Za-z0-9][A-Za-z0-9 ._@#-]{0,79})$");
        private static readonly Regex HexRx = new Regex("^[0-9a-f]{64}$");
        // Reads a lane file. Null when it reads, else why not (the lane then holds with LANE_FILE; its .bak is never taken by itself).
        internal static string Read(string id, ChartBridgeLane into)
        {
            string path = PathOf(id);
            string[] lines;
            try { lines = File.ReadAllLines(path); }
            catch (Exception ex) { return FileName(id) + " could not be read (" + ex.GetType().Name + ")"; }
            ChartBridgeLaneArm a = new ChartBridgeLaneArm();
            bool armed = false, contract = false;
            HashSet<string> seen = new HashSet<string>(StringComparer.Ordinal);
            foreach (string raw in lines)
            {
                string line = raw.TrimEnd('\r');
                if (line.Length == 0 || line.StartsWith("#", StringComparison.Ordinal)) continue;
                string[] p = line.Split('\t');
                string k = p[0], v = p.Length > 1 ? p[1] : null;
                if (k != "armSeat" && k != "size" && !seen.Add(k)) return FileName(id) + ": " + k + " is written twice";
                if (k == "size") { if (p.Length != 4) return FileName(id) + ": a size line is not size, account, root, contracts"; }
                else if (p.Length != 2) return FileName(id) + ": the line " + k + " is not key<TAB>value";
                switch (k)
                {
                    case "contract": if (v != Contract) return FileName(id) + ": its contract is " + v + ", not " + Contract; contract = true; break;
                    case "stage": if (v != "-" && Array.IndexOf(Stages, v) < 0) return FileName(id) + ": stage " + v + " is not eval, funded or live"; into.Stage = v == "-" ? null : v; break;
                    case "seat": if (v != "-" && !SeatRx.IsMatch(v)) return FileName(id) + ": the seat is not an account name or group:<id>"; into.Seat = v == "-" ? null : v; break;
                    case "pick": if (v != "-" && !ChartBridgeRoster.PlainName(v)) return FileName(id) + ": the pick is not a roster file's plain name"; into.Pick = v == "-" ? null : v; break;
                    case "pickSha": if (v != "-" && !HexRx.IsMatch(v)) return FileName(id) + ": pickSha is not a sha256"; into.PickSha = v == "-" ? null : v; break;
                    case "armedAt": { double t; if (!double.TryParse(v, NumberStyles.Float, CultureInfo.InvariantCulture, out t)) return FileName(id) + ": armedAt is not a time"; a.ArmedAt = t; armed = true; break; }
                    case "armedBy": a.ArmedBy = v; armed = true; break;
                    case "armPick": a.Pick = v; armed = true; break;
                    case "armPickSha": a.PickSha = v; armed = true; break;
                    case "rulesSha": a.RulesSha = v; armed = true; break;
                    case "armSeat": a.Seats.Add(v); armed = true; break;
                    case "size": a.Sizes.Add(new[] { p[1], p[2], p[3] }); armed = true; break;
                    case "armStage": a.Stage = v; armed = true; break;
                    case "chartBridge": a.ChartBridge = v; armed = true; break;
                    case "armContract": a.Contract = v; armed = true; break;
                    case "runtime": a.Runtime = v == "-" ? null : v; armed = true; break;
                    default: return FileName(id) + ": unknown key " + k;
                }
            }
            if (!contract) return FileName(id) + " names no contract (lane/1)";
            if (armed && (a.Pick == null || a.PickSha == null || a.Seats.Count == 0 || a.Stage == null)) return FileName(id) + ": its Arm record is cut short";
            into.Arm = armed ? a : null;
            return null;
        }

        // ---------------------------------------------------------- start: every lane comes back disarmed (STOP_RESTART), no restore
        public static void Load()
        {
            List<string> was = new List<string>();
            lock (Sync) { Lanes.Clear(); }
            foreach (string id in ChartBridgeAgents.Ids())
            {
                string path = PathOf(id);
                bool there, leftOver;
                try { there = File.Exists(path); leftOver = !there && (File.Exists(ChartBridgeFiles.BackupOf(path)) || File.Exists(path + ".tmp")); } catch (Exception) { there = false; leftOver = true; }
                if (!there && !leftOver) continue;
                ChartBridgeLane l = new ChartBridgeLane { Id = id };
                string bad = there ? Read(id, l) : FileName(id) + " is missing but its last good copy or a temp file is there: put the right one in place by hand (ChartBridge never takes it by itself)";
                double now = ChartBridgeAgents.Now();
                if (bad != null)
                {
                    l.FileBroken = bad; l.Arm = null;
                    ChartBridgeServer.Log("lane " + id + ": " + bad + ": the lane holds (LANE_FILE); its exits always work");
                    lock (Sync) Lanes[id] = l;
                    Alert(id, "LANE_FILE", "Lane " + id + "'s file cannot be read, so it takes no new entry until the file is put right by hand");
                    continue;
                }
                bool armed = l.Arm != null;
                l.Arm = null;
                l.StopCode = "STOP_RESTART"; l.StopSince = now;
                l.StopWhy = armed ? "ChartBridge or the PC started again, so every lane comes back disarmed; this one was armed before, so arm it again in Legion" : "ChartBridge or the PC started again, so every lane comes back disarmed";
                if (armed)
                {
                    was.Add(id);
                    string err = Save(l);   // the Arm record cleared from the file
                    if (err != null) ChartBridgeServer.Log("lane " + id + ": its Arm record could not be cleared from " + FileName(id) + " (" + err + "): it is disarmed all the same");
                }
                lock (Sync) Lanes[id] = l;
                if (armed) Alert(id, "STOP_RESTART", l.StopWhy);
            }
            if (was.Count > 0) ChartBridgeServer.Log("lanes armed before this start, now disarmed (STOP_RESTART): " + string.Join(", ", was) + "; re-arm each in Legion");
        }

        // One line to Legion (the feed's laneAlerts) and the Output window.
        internal static void Alert(string lane, string code, string why)
        {
            double now = ChartBridgeAgents.Now();
            lock (Sync)
            {
                Alerts.Add("{\"at\":" + now.ToString("0", CultureInfo.InvariantCulture) + ",\"lane\":" + CbJson.Str(lane) + ",\"code\":" + CbJson.Str(code) + ",\"why\":" + CbJson.Str(why ?? "") + "}");
                AlertAt.Add(now);
                while (Alerts.Count > MaxAlerts) { Alerts.RemoveAt(0); AlertAt.RemoveAt(0); }
            }
        }
        public static string AlertsJson(double now)
        {
            lock (Sync)
            {
                while (AlertAt.Count > 0 && now - AlertAt[0] > AlertKeepMs) { AlertAt.RemoveAt(0); Alerts.RemoveAt(0); }
                return "[" + string.Join(",", Alerts) + "]";
            }
        }

        // ---------------------------------------------------------- the seats and the size function (section 8)
        // A seat's accounts: one account, or every member of the group (benched members included: they are seats too).
        public static List<string> Members(string seat)
        {
            if (seat == null) return new List<string>();
            if (seat.StartsWith("group:", StringComparison.Ordinal)) return ChartBridgeGroups.MembersOf(seat.Substring(6)) ?? new List<string>();
            return new List<string> { seat };
        }
        // The stage a seat's accounts are typed: a group seat its group's Type; an account its group's Type (null: in no group).
        public static string StageOf(string seat, string account)
        {
            if (seat != null && seat.StartsWith("group:", StringComparison.Ordinal)) return ChartBridgeGroups.TypeOf(seat.Substring(6));
            string g = ChartBridgeGroups.GroupOf(account);
            return g == null ? null : ChartBridgeGroups.TypeOf(g);
        }
        // For each account and root: the smallest of the hard ceiling, the firm's maximum (The Desk's maxMinis and maxMicros, the firm
        // guard's source) and the lane's rule. cut: why the shared gates would cut it (config.txt gate 3, the agent's cap), else null.
        public static int SizeFor(string agent, string account, string root, int rule, out string cut)
        {
            cut = null;
            int size = Math.Min(ChartBridgeAgents.HardCeiling(root), rule);
            ChartBridgeOrders.FirmMax fm = ChartBridgeOrders.FirmMaxFor(ChartBridgeGroups.RulesOf(account), root, 0);
            if (fm != null) size = Math.Min(size, fm.Left);
            string capWhy;
            int cap = ChartBridgeOrders.AgentEntryCap(agent, root, out capWhy);
            if (size > cap) cut = "The bot would trade " + size + " " + root + " but a size limit on this PC (" + ((capWhy ?? "").StartsWith("maxQty.", StringComparison.Ordinal) ? "the " + root + " limit in config.txt" : "the bot's own maximum") + ") allows only " + cap + ", and a size is never cut silently";   // 0.9.1: one plain sentence
            return size;
        }
        // The feed's per-seat sizes (section 15): per root, each seat's size in the seat's order (one account: one; a group: its members
        // in the groups message's order, which Legion already has), never an account's name.
        public static string SeatSizesJson(string seat, List<string[]> sizes)
        {
            List<string> order = Members(seat);
            StringBuilder b = new StringBuilder("{");
            bool first = true;
            foreach (string root in sizes.Select(z => z[1]).Distinct().OrderBy(x => x, StringComparer.Ordinal))
            {
                List<string> vals = sizes.Where(z => z[1] == root).OrderBy(z => { int i = order.FindIndex(m => string.Equals(m, z[0], StringComparison.OrdinalIgnoreCase)); return i < 0 ? int.MaxValue : i; }).Select(z => z[2]).ToList();
                b.Append(first ? "" : ",").Append(CbJson.Str(root)).Append(":[").Append(string.Join(",", vals)).Append(']');
                first = false;
            }
            return b.Append('}').ToString();
        }
        public static string SizesJson(List<string[]> sizes)
        {
            // counts only to Legion: per root the smallest and largest size and how many seats, never an account's name
            StringBuilder b = new StringBuilder("{");
            bool first = true;
            foreach (IGrouping<string, string[]> g in sizes.GroupBy(z => z[1]).OrderBy(g => g.Key, StringComparer.Ordinal))
            {
                List<int> n = g.Select(z => { int v; return int.TryParse(z[2], NumberStyles.Integer, CultureInfo.InvariantCulture, out v) ? v : 0; }).ToList();
                b.Append(first ? "" : ",").Append(CbJson.Str(g.Key)).Append(":{\"seats\":").Append(n.Count.ToString(CultureInfo.InvariantCulture))
                 .Append(",\"min\":").Append(n.Min().ToString(CultureInfo.InvariantCulture)).Append(",\"max\":").Append(n.Max().ToString(CultureInfo.InvariantCulture)).Append('}');
                first = false;
            }
            return b.Append('}').ToString();
        }

        // ---------------------------------------------------------- the roll (section 9), read only
        // A pair's roll is due and not yet made on this PC: the contract in use is past its rollAt (17:00 New York on the Friday a week
        // before expiry). The decision's own record is read, never changed (Current is null only before the roll code first ran:
        // then the date rule's month, not stored).
        public static string RollDue(string root, DateTime et)
        {
            string lead = ChartBridgeRoll.LeadOf(root);
            if (lead == null) return null;
            ChartBridgeRollPair p = ChartBridgeRoll.PairOf(lead);
            if (p == null) return null;
            string cur = p.Current ?? ChartBridgeRollPair.DateMonth(ChartBridgeRollPair.LiveSession(et));
            if (cur == null || et < ChartBridgeRollPair.RollAt(cur)) return null;
            return "the " + lead + " and " + p.Micro + " roll to " + ChartBridgeRollPair.NextMonth(cur) + " is due";
        }

        // ---------------------------------------------------------- page and Legion messages
        private static readonly Dictionary<string, string[]> Keys = new Dictionary<string, string[]>
        {
            { "laneArm", new[] { "type", "cid", "lane", "pick", "pickSha", "seats", "stage", "contract" } },
            { "laneDisarm", new[] { "type", "cid", "lane", "flatten" } },
            { "laneSave", new[] { "type", "cid", "lane", "stage", "seats" } },
            { "laneDelete", new[] { "type", "cid", "lane" } },
            { "laneDemote", new[] { "type", "cid", "lane" } },
        };
        private static readonly Regex SeatsRx = new Regex("\"seats\"\\s*:\\s*\\[([^\\[\\]{}]*)\\]");
        private static readonly Regex SeatItemRx = new Regex("^\\s*\"([^\"\\\\]{1,86})\"\\s*$");
        private static readonly Regex CidRx = new Regex("\"cid\"\\s*:\\s*\"([A-Za-z0-9_.:-]{1,80})\"");

        // The flat message with its one list (seats) taken out. Null with why when it is not one flat object of the type's keys.
        internal static Dictionary<string, ChartBridgeAgent.Val> ParseStrict(string type, string text, out List<string> seats, out string why)
        {
            seats = null;
            why = null;
            string flat = text;
            MatchCollection ms = SeatsRx.Matches(text);
            if (ms.Count > 1) { why = "seats is written twice"; return null; }
            if (ms.Count == 1)
            {
                seats = new List<string>();
                string inner = ms[0].Groups[1].Value;
                if (inner.Trim().Length > 0)
                    foreach (string item in inner.Split(','))
                    {
                        Match m = SeatItemRx.Match(item);
                        if (!m.Success || !SeatRx.IsMatch(m.Groups[1].Value)) { why = "seats is a list of account names or group:<id>, plain strings"; return null; }
                        seats.Add(m.Groups[1].Value);
                    }
                flat = text.Substring(0, ms[0].Index) + "\"seats\":\"-\"" + text.Substring(ms[0].Index + ms[0].Length);
            }
            Dictionary<string, ChartBridgeAgent.Val> d = ChartBridgeAgent.Parse(flat, 200, out why);
            if (d == null) return null;
            string[] keys;
            if (!Keys.TryGetValue(type, out keys)) { why = "unknown message type " + type; return null; }
            string odd = ChartBridgeAgent.UnknownKey(d, keys);
            if (odd != null) { why = "unknown key \"" + odd + "\" in " + type; return null; }
            ChartBridgeAgent.Val sv;
            if (d.TryGetValue("seats", out sv) && seats == null) { why = "seats must be a list"; return null; }
            foreach (KeyValuePair<string, ChartBridgeAgent.Val> kv in d)
                if (kv.Key != "flatten" && kv.Key != "seats" && kv.Value.K != 's') { why = kv.Key + " must be a plain string"; return null; }
            return d;
        }

        public static void OnPageMessage(ChartBridgeClient client, string type, string text)
        {
            Match cm = CidRx.Match(text ?? "");
            string cid = cm.Success ? cm.Groups[1].Value : null;
            try
            {
                List<string> seats;
                string why;
                Dictionary<string, ChartBridgeAgent.Val> d = ParseStrict(type, text, out seats, out why);
                if (d == null) { ChartBridgeServer.Log("lane command refused (ARM_STRICT): " + type + ": " + why); Reject(client, cid, "ARM_STRICT", "The lane command was not in the form ChartBridge expects, so nothing changed"); return; }
                if (type != "laneDisarm" && type != "laneDemote" && !ChartBridgeAgents.RateOk(client.Actions)) { Reject(client, cid, "ARM_STRICT", "Too many commands came in within one second (more than " + ChartBridgeAgents.MaxActionsPerSecond + "), so this one was refused; send it again"); return; }
                string by = client.Id <= -1000000 ? (cid ?? "legion") : "page";   // a Legion command runs as a page of its own with a negative id
                if (type == "laneArm") { OnArm(client, cid, d, seats, by); return; }
                if (type == "laneSave") { OnSave(client, cid, d, seats); return; }
                string id = ChartBridgeAgent.S(d, "lane");
                ChartBridgeLane l = Get(id);
                ChartBridgeAgent a = ChartBridgeAgents.Get(id ?? "");
                if (l == null || a == null) { Reject(client, cid, "LANE_UNKNOWN", "There is no lane " + (id ?? "(none)") + " on this PC, so nothing changed"); return; }
                if (type == "laneDisarm")
                {
                    bool flatten = false;
                    ChartBridgeAgent.Val fv;
                    if (d.TryGetValue("flatten", out fv) && (fv.K != 'b' || !bool.TryParse(fv.T, out flatten))) { Reject(client, cid, "ARM_STRICT", "The disarm command's flatten choice was not yes or no, so nothing changed"); return; }
                    string said = a.LaneDisarm("STOP_ANTHONY", "Anthony disarmed the lane" + (flatten ? " and asked for its flatten" : ""), flatten);
                    client.Send(ChartBridgeAgents.PressStatus("Lane " + id + ": " + said, cid));
                    return;
                }
                if (type == "laneDemote")
                {
                    string said = a.LaneDisarm("STOP_FLAG", "Legion's Demote stopped the lane, and it stays in Shadow until it is armed again", false);
                    client.Send(ChartBridgeAgents.PressStatus("Lane " + id + ": " + said, cid));
                    return;
                }
                if (type == "laneDelete")
                {
                    string w = a.LaneDelete();
                    if (w != null) { Reject(client, cid, w.Substring(0, w.IndexOf(' ')), w.Substring(w.IndexOf(' ') + 1)); return; }
                    client.Send(ChartBridgeAgents.PressStatus("Lane " + id + " deleted (lane-" + id + ".txt removed); agent " + id + " stays in Shadow", cid));
                }
            }
            catch (Exception ex)
            {
                ChartBridgeServer.Log("lane message error: " + ex.Message);
                Reject(client, cid, "ARM_SAVE", "ChartBridge ran into an error, so nothing changed");
            }
        }

        internal static void Reject(ChartBridgeClient client, string cid, string code, string reason)
        {
            client.Send("{\"type\":\"reject\"" + (cid != null ? ",\"cid\":" + CbJson.Str(cid) : "") + ",\"code\":" + CbJson.Str(code) + ",\"reason\":" + CbJson.Str(reason) + "}");
        }

        private static void OnArm(ChartBridgeClient client, string cid, Dictionary<string, ChartBridgeAgent.Val> d, List<string> seats, string by)
        {
            // 1. ARM_STRICT: every key of laneArm there (cid may be left out), plain strings, seats the one list
            foreach (string k in new[] { "lane", "pick", "pickSha", "seats", "stage", "contract" })
                if (!d.ContainsKey(k)) { ChartBridgeServer.Log("lane command refused (ARM_STRICT): laneArm needs " + k); Reject(client, cid, "ARM_STRICT", "The Arm command is missing a part, so nothing was armed"); return; }
            if (seats == null || seats.Count == 0) { Reject(client, cid, "ARM_STRICT", "The Arm command names no account or group to trade, so nothing was armed"); return; }
            string id = ChartBridgeAgent.S(d, "lane"), pick = ChartBridgeAgent.S(d, "pick"), sha = ChartBridgeAgent.S(d, "pickSha"), stage = ChartBridgeAgent.S(d, "stage"), contract = ChartBridgeAgent.S(d, "contract");
            // 2. LANE_UNKNOWN
            ChartBridgeLane l = Get(id);
            ChartBridgeAgent a = ChartBridgeAgents.Get(id ?? "");
            if (l == null || a == null) { Reject(client, cid, "LANE_UNKNOWN", "There is no lane " + (id ?? "(none)") + " on this PC, so nothing changed"); return; }
            // 3. CONTRACT
            if (contract != Contract) { ChartBridgeServer.Log("lane command refused (CONTRACT): laneArm speaks " + (contract ?? "(none)") + "; this ChartBridge speaks " + Contract); Reject(client, cid, "CONTRACT", "The Arm came from a Legion that speaks another version of the lane rules than this ChartBridge, so nothing was armed"); return; }
            // the pick's file is read outside the placement gate, with its 2 s limit (as Auto's pick check, the review of 93 FIX 3)
            string fileSha = null, pickBad = ChartBridgeRoster.PlainName(pick) ? ChartBridgeRoster.PickCheckTimed(pick, out fileSha) : "not a roster file's plain name";
            string code, said;
            List<string> pyLanes = null;   // 0.9.1: a pyramid version file's lanes (null: not one)
            if (pickBad == null) { string pw; pyLanes = PyramidLanesOfPick(pick, fileSha, out pw); if (pw != null) pickBad = pw; }
            ChartBridgeLaneArm rec = a.LaneArm(l, pick, sha, seats, stage, by, pickBad, fileSha, pyLanes, out code, out said);
            if (rec == null) { Reject(client, cid, code, said); return; }
            client.Send("{\"type\":\"laneArmed\"" + (cid != null ? ",\"cid\":" + CbJson.Str(cid) : "") + ",\"lane\":" + CbJson.Str(id) + ",\"arm\":" + rec.Json() + "}");
            client.Send(ChartBridgeAgents.PressStatus("Lane " + id + " armed: " + said, cid));
        }

        private static readonly Regex AccountRx = new Regex("^[A-Za-z0-9][A-Za-z0-9 ._@#-]{0,79}$");
        private static void OnSave(ChartBridgeClient client, string cid, Dictionary<string, ChartBridgeAgent.Val> d, List<string> seats)
        {
            string id = ChartBridgeAgent.S(d, "lane"), stage = ChartBridgeAgent.S(d, "stage");
            if (stage == null || Array.IndexOf(Stages, stage) < 0) { Reject(client, cid, "ARM_STAGE", "A lane is saved as eval, funded or live, so nothing changed"); return; }
            if (seats == null || seats.Count != 1) { Reject(client, cid, "ARM_SEAT", "A lane trades one account or one group, so nothing changed"); return; }
            ChartBridgeAgent a;
            bool fresh = id == null;
            if (fresh)
            {
                // a new lane takes the first agent of config.txt's agents line that is no lane, in Shadow, killed or not, on None
                a = ChartBridgeAgents.All().FirstOrDefault(x => !IsLane(x.Id) && x.FreeForLane());
                if (a == null) { Reject(client, cid, "LANE_UNKNOWN", "No bot on this PC is free for a new lane, so nothing changed; add a bot to the agents line in config.txt and restart ChartBridge"); return; }
                id = a.Id;
            }
            else
            {
                a = ChartBridgeAgents.Get(id);
                if (a == null || !IsLane(id)) { Reject(client, cid, "LANE_UNKNOWN", "There is no lane " + id + " on this PC, so nothing changed"); return; }
            }
            string w = a.LaneSave(fresh, stage, seats[0]);
            if (w != null) { Reject(client, cid, w.Substring(0, w.IndexOf(' ')), w.Substring(w.IndexOf(' ') + 1)); return; }
            client.Send(ChartBridgeAgents.PressStatus("Lane " + id + " saved: " + stage + " on " + SeatWords(seats[0]) + (fresh ? " (a new lane, agent " + id + ")" : ""), cid));
        }

        // ---------------------------------------------------------- Legion's feed: the lanes, counts and group ids only
        public static string FeedJson()
        {
            StringBuilder b = new StringBuilder("[");
            bool first = true;
            foreach (ChartBridgeLane l in All())
            {
                ChartBridgeAgent a = ChartBridgeAgents.Get(l.Id);
                if (a != null) a.LaneState();
                string st, code, why, seat, pick, pickSha, armedFor, rulesSha = null, sizes = "null";
                double since, armedAt;
                int seats;
                lock (Sync)
                {
                    st = l.State; code = l.Code; why = l.Why; since = l.Since; seat = l.Seat; pick = l.Pick; pickSha = l.PickSha; armedFor = l.Arm != null ? l.ArmedFor : null;
                    armedAt = l.Arm != null ? l.Arm.ArmedAt : -1;
                    if (l.Arm != null) { rulesSha = l.Arm.RulesSha; sizes = SeatSizesJson(l.Seat, l.Arm.Sizes); }
                }
                seats = Members(seat).Count;
                b.Append(first ? "" : ",").Append("{\"id\":").Append(CbJson.Str(l.Id)).Append(",\"stage\":").Append(l.Stage == null ? "null" : CbJson.Str(l.Stage))
                 .Append(",\"state\":").Append(CbJson.Str(st)).Append(",\"since\":").Append(since.ToString("0", CultureInfo.InvariantCulture))
                 .Append(",\"code\":").Append(code == null ? "null" : CbJson.Str(code)).Append(",\"why\":").Append(why == null ? "null" : CbJson.Str(why))
                 .Append(",\"seats\":{\"count\":").Append(seats.ToString(CultureInfo.InvariantCulture)).Append(",\"groups\":[")
                 .Append(seat != null && seat.StartsWith("group:", StringComparison.Ordinal) ? CbJson.Str(seat.Substring(6)) : "").Append("]}")
                 .Append(",\"rulesSha\":").Append(rulesSha == null ? "null" : CbJson.Str(rulesSha)).Append(",\"sizes\":").Append(sizes)
                 .Append(",\"pick\":").Append(pick == null ? "null" : CbJson.Str(pick)).Append(",\"pickSha\":").Append(pickSha == null ? "null" : CbJson.Str(pickSha))
                 .Append(",\"armedAt\":").Append(armedAt >= 0 ? armedAt.ToString("0", CultureInfo.InvariantCulture) : "null")
                 .Append(",\"armedFor\":").Append(armedFor == null ? "null" : CbJson.Str(armedFor)).Append(",\"contract\":").Append(CbJson.Str(Contract)).Append('}');
                first = false;
            }
            return b.Append(']').ToString();
        }

        // 0.9.1 (Anthony's ruling 22d, and his answer at the review of c5068d7, "a check every half second is excessive"): the armed pick
        // file now against the Arm's sha256: "same", "changed" (other bytes), "missing" (the roster folder reads and the file is not in
        // it), or null when it cannot be told (no folder set, the folder not there, a read error). Read right before every new entry of
        // the lane (LanePickRead, before the placement gate, with the roster's 2 s limit) and in the background once a minute
        // (PickReadTake: one read in flight a lane, never on the agents' pass, which never waits on it). A file whose size and last
        // write time are those of its last read that matched is not hashed again.
        private static readonly Dictionary<string, long[]> PickSeen = new Dictionary<string, long[]>(StringComparer.Ordinal);   // path|sha -> {length, last write ticks}
        internal static int PickHashesForCheck;   // the harness: how many times a pick file was hashed
        internal static string PickVersusArm(string pick, string armSha)
        {
            string folder = ChartBridgeRoster.FolderSetting ?? "";
            if (folder.Length == 0 || !ChartBridgeRoster.PlainName(pick)) return null;
            try
            {
                if (!Directory.Exists(folder)) return null;
                string path = Path.Combine(folder, pick);
                FileInfo fi = new FileInfo(path);
                if (!fi.Exists) return "missing";
                string key = path + "|" + armSha;
                long len = fi.Length, ticks = fi.LastWriteTimeUtc.Ticks;
                long[] seen;
                lock (PickSeen) if (PickSeen.TryGetValue(key, out seen) && seen[0] == len && seen[1] == ticks) return "same";
                byte[] bytes;
                using (FileStream fs = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete))
                {
                    if (fs.Length > 4 * 1024 * 1024) return "changed";   // far over a roster file's 256 KB: not the file armed
                    bytes = new byte[(int)fs.Length];
                    int at = 0, got;
                    while (at < bytes.Length && (got = fs.Read(bytes, at, bytes.Length - at)) > 0) at += got;
                }
                System.Threading.Interlocked.Increment(ref PickHashesForCheck);
                string sha;
                using (SHA256 h = SHA256.Create()) sha = string.Concat(h.ComputeHash(bytes).Select(x => x.ToString("x2")));
                bool same = sha == armSha && bytes.Length == len;
                lock (PickSeen) { if (same) PickSeen[key] = new[] { len, ticks }; else PickSeen.Remove(key); }
                return same ? "same" : "changed";
            }
            catch (Exception) { return null; }
        }
        public static double PickReadEveryMs = 60000;   // the background read: once a minute a lane

        // 0.9.1 (the review of c5068d7): the shared CME calendar's end said 30 days before it (one plain line in /diag and Legion's feed,
        // calendarWarning), and after it; never a block before the end (after it, rule 3 holds every automated entry: a date not
        // covered is never guessed a full session). Null while more than 30 days are left.
        public const int CalendarWarnDays = 30;
        public static string CalendarWarning(DateTime et)
        {
            DateTime day = ChartBridgeCme.TradingDay(et), end = ChartBridgeCme.CalendarTo;
            string to = end.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);
            int left = (int)(end.Date - day.Date).TotalDays;
            if (left < 0) return "ChartBridge's CME holiday calendar ended on " + to + ", so no bot, agent or lane takes a new entry until the new shared calendar is copied in";
            if (left > CalendarWarnDays) return null;
            return "ChartBridge's CME holiday calendar ends on " + to + " (" + left + " day" + (left == 1 ? "" : "s") + " left): copy in the new shared calendar before then, or no bot, agent or lane takes a new entry after it";
        }
        public static string CalendarWarningJson()
        {
            try { string w = CalendarWarning(ChartBridgeAgents.NowEt()); return w == null ? "null" : CbJson.Str(w); }
            catch (Exception) { return "null"; }   // the clock not readable: nothing said (it is a warning, never a block)
        }

        // 0.9.1 (the live hookup): the lanes a pick names when it is a pyramid version file (pyramid.version/1), read again with the
        // roster's 2 s limit and held to the sha256 just checked; null when it is a roster file, or with why when it cannot be told.
        internal static List<string> PyramidLanesOfPick(string pick, string sha, out string why)
        {
            why = null;
            string folder = ChartBridgeRoster.FolderSetting ?? "";
            string[] box = new string[2];
            System.Threading.Tasks.Task t = System.Threading.Tasks.Task.Run(() =>
            {
                try
                {
                    byte[] b = File.ReadAllBytes(Path.Combine(folder, pick));
                    string s;
                    using (SHA256 h = SHA256.Create()) s = string.Concat(h.ComputeHash(b).Select(x => x.ToString("x2")));
                    if (s != sha) { box[1] = "it changed while it was read"; return; }
                    string text = new UTF8Encoding(false, true).GetString(b);
                    if (text.Length > 0 && text[0] == '\ufeff') text = text.Substring(1);
                    if (ChartBridgeRoster.TopLevelFormat(text) != ChartBridgeRoster.FormatPyramid) return;
                    string w;
                    List<string> lanes = ChartBridgeRoster.PyramidLanes(text.Trim(), out w);
                    if (lanes == null) box[1] = w; else box[0] = string.Join(",", lanes);
                }
                catch (Exception ex) { box[1] = "it could not be read (" + ex.GetType().Name + ")"; }
            });
            bool done;
            try { done = t.Wait(ChartBridgeRoster.PickWaitMs); } catch (AggregateException) { done = false; }
            if (!done) { why = "the roster folder did not answer in " + (ChartBridgeRoster.PickWaitMs / 1000) + " s"; return null; }
            if (box[1] != null) { why = box[1]; return null; }
            return box[0] == null ? null : box[0].Split(',').ToList();
        }

        internal static string Sha256(string text)
        {
            using (SHA256 h = SHA256.Create()) return string.Concat(h.ComputeHash(Encoding.UTF8.GetBytes(text ?? "")).Select(x => x.ToString("x2")));
        }
    }

    // ---------------------------------------------------------------- the agent side of a lane (its private state, under its gates)
    public sealed partial class ChartBridgeAgent
    {
        private string helloContract;   // the contract this connection's agentHello chose (lane/1), or null: a runner before lane/1
        internal static string ApplyFaultForCheck;   // the harness: a lane id whose Arm fails after its pick is set (unused in NinjaTrader)

        internal ChartBridgeLane LaneNow() { return ChartBridgeLanes.Get(Id); }
        internal bool IsLaneAgent() { return ChartBridgeLanes.IsLane(Id); }
        internal string HelloContract() { lock (Sync) return client != null && helloed ? helloContract : null; }
        // 0.9.1 (Anthony's ruling 22b, 2026-12-16: "after an update ALWAYS re-arm by hand"): an armed lane does not hold a ChartBridge
        // update (the PC updater's copy gate, /diag copyGate agentsArmed) while it is flat between sessions: the market closed (the 17:00
        // to 18:00 break, the weekend, a holiday or a halt), no position, working entry or proposal of its own, every seat idle. The
        // update then restarts ChartBridge and every lane comes back disarmed (STOP_RESTART); Anthony re-arms by hand.
        public const int FlatBeforeOpenMin = 5;
        internal bool LaneFlatBetweenSessions()
        {
            ChartBridgeLane l = LaneNow();
            if (l == null) return false;
            bool armed;
            lock (ChartBridgeLanes.Sync) armed = l.Arm != null;
            DateTime et = NowEt();
            if (!armed || !ChartBridgeCme.Closed(et) || Exposed()) return false;
            // the review of c5068d7: the copy gate decides when it is read, not when the update lands: never within 5 minutes of the open
            if (et >= ChartBridgeRollPair.OpenOf(ChartBridgeRollPair.LiveSession(et)).AddMinutes(-FlatBeforeOpenMin)) return false;
            foreach (string m in ChartBridgeLanes.Members(l.Seat)) { Account acct = FindAccount(m); if (acct == null || !ChartBridgeBranches.Idle(acct)) return false; }
            return true;
        }
        // 0.9.1 (22d): the background pick read. One read a lane at a time, started at most every PickReadEveryMs on the thread pool; a
        // pass only starts it or takes the answer of one that has ended (for the Arm it was started for), and never waits on it.
        private readonly object pickReadLock = new object();
        private System.Threading.Tasks.Task<string> pickRead;
        private ChartBridgeLaneArm pickReadArm;
        private double pickReadNext = double.MinValue;
        private string PickReadTake(ChartBridgeLaneArm a, double now)
        {
            string got = null;
            lock (pickReadLock)
            {
                if (pickRead != null && pickRead.IsCompleted)
                {
                    if (object.ReferenceEquals(pickReadArm, a) && pickRead.Status == System.Threading.Tasks.TaskStatus.RanToCompletion) got = pickRead.Result;
                    pickRead = null; pickReadArm = null;
                }
                if (pickRead == null && now >= pickReadNext)
                {
                    pickReadNext = now + ChartBridgeLanes.PickReadEveryMs;
                    pickReadArm = a;
                    string pick = a.Pick, sha = a.PickSha;
                    pickRead = System.Threading.Tasks.Task.Run(() => ChartBridgeLanes.PickVersusArm(pick, sha));
                }
            }
            return got;
        }
        internal bool PickReadInFlightForCheck() { lock (pickReadLock) return pickRead != null && !pickRead.IsCompleted; }

        // 0.9.1 (22d): the pick right before every new entry of an armed lane. Read before the placement gate (the roster's 2 s limit);
        // LanePickRefusal decides under it, only for the Arm it was read for.
        internal sealed class PickAtEntry { public ChartBridgeLaneArm Arm; public string Result; }
        internal PickAtEntry LanePickRead()
        {
            ChartBridgeLane l = LaneNow();
            if (l == null) return null;
            ChartBridgeLaneArm a;
            lock (ChartBridgeLanes.Sync) a = l.Arm;
            if (a == null) return null;
            string[] box = new string[1];
            string pick = a.Pick, sha = a.PickSha;
            System.Threading.Tasks.Task t = System.Threading.Tasks.Task.Run(() => { box[0] = ChartBridgeLanes.PickVersusArm(pick, sha); });
            bool done;
            try { done = t.Wait(ChartBridgeRoster.PickWaitMs); } catch (AggregateException) { done = false; }
            return new PickAtEntry { Arm = a, Result = done ? box[0] : null };
        }
        // Under the placement gate: null when the entry may go on; a changed or missing pick disarms the lane at once (STOP_PICK_CHANGED);
        // a pick that could not be read refuses this entry only (when in doubt, no trade).
        internal string LanePickRefusal(PickAtEntry x)
        {
            if (x == null) return null;
            ChartBridgeLane l = LaneNow();
            if (l == null) return null;
            lock (ChartBridgeLanes.Sync) if (!object.ReferenceEquals(l.Arm, x.Arm)) return null;   // another Arm or none: the lane's own checks answer
            if (x.Result == "changed" || x.Result == "missing")
            {
                string why = x.Result == "changed" ? PickChangedWords(x.Arm.Pick) : PickGoneWords(x.Arm.Pick);
                LaneDisarm("STOP_PICK_CHANGED", why, false);
                return "STOP_PICK_CHANGED: " + why;
            }
            if (x.Result == null) return "GO_PICK: lane " + Id + "'s bot file " + x.Arm.Pick + " could not be read just now, so this entry was refused";
            return null;
        }

        // 0.9.1 (Anthony's ruling at the review of c5068d7): a lane that disarmed itself while in a trade (its pick or runtime build
        // changed, its accounts changed, the roll) may still CLOSE that position by its own exit logic: its runner's flatten is taken
        // while it holds something of its own, though it is no longer in Auto. Never a new entry; its stop and target stay; once flat,
        // nothing more. Not after Anthony's Stop, the kill switch, Legion's Demote or a restart.
        private static readonly string[] SelfDisarms = { "STOP_PICK_CHANGED", "STOP_RUNTIME_CHANGED", "STOP_LANE_CHANGE", "STOP_ROLL" };
        internal bool LaneMayClose()
        {
            ChartBridgeLane l = LaneNow();
            if (l == null) return false;
            bool armed; string stop;
            lock (ChartBridgeLanes.Sync) { armed = l.Arm != null; stop = l.StopCode; }
            return !armed && stop != null && Array.IndexOf(SelfDisarms, stop) >= 0 && Exposed();
        }
        internal bool FreeForLane() { string m; lock (Sync) m = mode; return m == "shadow" && NoneNow() && !Exposed(); }

        // A refusal for the agent's own page messages on a lane (null: it may go): Auto and Copilot only by laneArm, the pick only by the
        // Arm, the account only by laneSave, the rules not while armed. Called by the page setters UNDER the placement gate (the review
        // of 8181a69, B2): the lane's own steps call the Locked setters directly and never pass here.
        internal string LaneGuard(string type, Dictionary<string, Val> d)
        {
            ChartBridgeLane l = LaneNow();
            if (l == null) return null;
            bool armed;
            lock (ChartBridgeLanes.Sync) armed = l.Arm != null;
            if (type == "agentMode")
            {
                string m = S(d, "mode");
                if (m == "copilot") return "Lane " + Id + " cannot go to Copilot: a lane trades only by its Arm";
                if (m == "auto") return "Lane " + Id + " goes to Auto only by its Arm, which applies everything or nothing";
                return null;
            }
            if (type == "agentPick") return "Lane " + Id + "'s bot file is set only by its Arm";
            if (type == "agentAccount") return "Lane " + Id + "'s accounts change only by saving the lane";
            if (type == "agentRules" && armed) return "LANE_ARMED: lane " + Id + " is armed, so its trading rules change only after it is disarmed";
            return null;
        }

        // ---------------------------------------------------------- laneSave and laneDelete (codes first: "CODE words")
        internal string LaneSave(bool fresh, string stage, string seat)
        {
            lock (PlaceGate)
            {
                if (fresh && (IsLaneAgent() || !FreeForLane())) return "LANE_UNKNOWN Bot " + Id + " is no longer free for a new lane, so nothing changed; save the lane again";   // re-checked under the gate
                ChartBridgeLane l = fresh ? new ChartBridgeLane { Id = Id } : LaneNow();
                if (l == null) return "LANE_UNKNOWN There is no lane " + Id + " on this PC, so nothing changed";
                bool armed;
                lock (ChartBridgeLanes.Sync) armed = l.Arm != null;
                if (armed) return "LANE_ARMED Lane " + Id + " is armed, so its stage and accounts change only after it is disarmed";
                if (Exposed()) return "ARM_EXPOSED Lane " + Id + " has a position, a working order or a proposal, so its accounts change only once it is flat";
                List<string> members = ChartBridgeLanes.Members(seat);
                if (seat.StartsWith("group:", StringComparison.Ordinal) && ChartBridgeGroups.NameOf(seat.Substring(6)) == null) return "ARM_SEAT There is no group " + seat.Substring(6) + " on this PC, so nothing changed";
                if (members.Count == 0) return "ARM_SEAT The account or group chosen has no accounts, so nothing changed";
                foreach (string m in members) if (ChartBridgeLanes.StageOf(seat, m) != stage) return "ARM_STAGE An account chosen is not in a group whose Type is " + stage + ", so nothing changed";
                foreach (ChartBridgeLane o in ChartBridgeLanes.All())
                    if (o.Id != Id && o.Seat != null && ChartBridgeLanes.Members(o.Seat).Intersect(members, StringComparer.OrdinalIgnoreCase).Any()) return "ARM_SEAT An account chosen already belongs to lane " + o.Id + ", so nothing changed";
                string oldSeat = l.Seat, oldStage = l.Stage;
                string key = KeyNow();
                bool same = key == seat;
                if (!same)
                {
                    Dictionary<string, Val> ad = new Dictionary<string, Val>();
                    if (seat.StartsWith("group:", StringComparison.Ordinal)) ad["group"] = new Val { K = 's', T = seat.Substring(6) }; else ad["account"] = new Val { K = 's', T = seat };
                    string w = SetAccountLocked(ad);
                    if (w != null) return "ARM_SEAT The lane's bot could not be put on that account, so nothing changed: " + w;
                }
                lock (ChartBridgeLanes.Sync) { l.Stage = stage; l.Seat = seat; }
                string err = ChartBridgeLanes.Save(l);
                if (err != null)
                {
                    lock (ChartBridgeLanes.Sync) { l.Stage = oldStage; l.Seat = oldSeat; }
                    if (!same && key != null)
                    {
                        Dictionary<string, Val> back = new Dictionary<string, Val>();
                        if (key.StartsWith("group:", StringComparison.Ordinal)) back["group"] = new Val { K = 's', T = key.Substring(6) }; else back["account"] = ChartBridgeBranches.IsNone(key) ? new Val { K = 'z' } : new Val { K = 's', T = key };
                        SetAccountLocked(back);
                    }
                    Log("lane " + Id + ": " + ChartBridgeLanes.FileName(Id) + " could not be written (" + err + ")");
                    return "ARM_SAVE ChartBridge could not save lane " + Id + "'s file, so nothing changed";
                }
                if (fresh) ChartBridgeLanes.Add(l);
                lock (ChartBridgeLanes.Sync) l.FileBroken = null;
                string t = "lane " + Id + " saved: " + stage + " on " + ChartBridgeLanes.SeatWords(seat) + (fresh ? " (new)" : "");
                Log(t); AgentLog(t);
                Notify();
                return null;
            }
        }

        internal string LaneDelete()
        {
            lock (PlaceGate)
            {
                ChartBridgeLane l = LaneNow();
                if (l == null) return "LANE_UNKNOWN There is no lane " + Id + " on this PC, so nothing changed";
                LaneState();
                string st;
                lock (ChartBridgeLanes.Sync) st = l.State;
                if (st != "empty" && st != "stopped") return "LANE_ARMED Lane " + Id + " is " + st + ", so it can be deleted only when it is empty, or stopped and flat";
                if (Exposed()) return "ARM_EXPOSED Lane " + Id + " has a position, a working order or a proposal, so it can be deleted only once it is flat";
                try { string p = ChartBridgeLanes.PathOf(Id); if (File.Exists(p)) File.Delete(p); if (File.Exists(ChartBridgeFiles.BackupOf(p))) File.Delete(ChartBridgeFiles.BackupOf(p)); }
                catch (Exception ex) { Log("lane " + Id + ": " + ChartBridgeLanes.FileName(Id) + " could not be removed (" + ex.GetType().Name + ")"); return "ARM_SAVE ChartBridge could not remove lane " + Id + "'s file, so the lane stays"; }
                ChartBridgeLanes.Remove(Id);
                Log("lane " + Id + " deleted"); AgentLog("lane deleted");
                Notify();
                return null;
            }
        }

        // ---------------------------------------------------------- laneArm: the 13 checks in order, then one step (section 4)
        internal ChartBridgeLaneArm LaneArm(ChartBridgeLane l, string pick, string pickSha, List<string> seats, string stage, string by, string pickBad, string fileSha, List<string> pyLanes, out string code, out string said)
        {
            code = null; said = null;
            lock (PlaceGate)
            {
                bool armedNow;
                lock (ChartBridgeLanes.Sync) armedNow = l.Arm != null;
                if (armedNow) { code = "LANE_ARMED"; said = "lane " + Id + " is armed already: disarm it first (Stop), then arm"; return null; }
                // 4. ARM_KILLED
                if (Killed) { code = "ARM_KILLED"; said = "lane " + Id + "'s kill switch is on: release it first"; return null; }
                // after 4 (the review of 8181a69, B1): Flatten and turn off was asked and its program has not ended (Auto would be refused)
                bool off;
                lock (Sync) off = offAsked;
                if (off) { code = "ARM_OFF"; said = "Flatten and turn off was asked for lane " + Id + " and its program has not ended: press Off, then On, then arm"; return null; }
                // 5. ARM_EXPOSED: no position, working order or open proposal of the lane on any seat
                bool seatBusy = false;
                foreach (string m in seats.SelectMany(ChartBridgeLanes.Members)) { Account acct = FindAccount(m); if (acct != null && !ChartBridgeBranches.Idle(acct)) seatBusy = true; }
                if (Exposed() || seatBusy) { code = "ARM_EXPOSED"; said = "Lane " + Id + " or one of its accounts has a position, a working order or an open proposal, so nothing was armed: an Arm never takes over a position it did not open"; return null; }
                // 6. ARM_STAGE
                string fileBroken;
                lock (ChartBridgeLanes.Sync) fileBroken = l.FileBroken;
                if (stage != l.Stage) { code = "ARM_STAGE"; said = l.Stage == null ? "Lane " + Id + " has no stage yet (save the lane first), so nothing was armed" : "The Arm is for a " + (stage ?? "(none)") + " lane but lane " + Id + " is " + l.Stage + ", so nothing was armed"; return null; }
                if (seats.Count != 1 || seats[0] != l.Seat) { code = "ARM_SEAT"; said = l.Seat == null ? "Lane " + Id + " has no account yet (save the lane first), so nothing was armed" : "The Arm names accounts that are not lane " + Id + "'s, so nothing was armed"; return null; }
                List<string> members = ChartBridgeLanes.Members(l.Seat);
                foreach (string m in members) if (ChartBridgeLanes.StageOf(l.Seat, m) != stage) { code = "ARM_STAGE"; said = "An account of lane " + Id + " is not in a group whose Type is " + stage + ", so nothing was armed"; return null; }
                // 7. ARM_SEAT: prop by ChartBridge's own rule (or the ledger's on a bots-only PC), listed, connected, not the personal
                // account, not benched; the agent on these very seats; the account's own tradable checks and one PC per firm
                string sw = SeatsProblem(l.Seat, members);
                if (sw == null && KeyNow() != l.Seat) sw = "its bot is on " + KeyWords(KeyNow()) + ", not on the lane's account (save the lane again)";
                if (sw == null) sw = AutoProblem() ?? ChartBridgeGroups.SeatsFirmWhy(SeatNames());
                if (sw != null) { code = "ARM_SEAT"; said = "Lane " + Id + " cannot be armed: " + sw; return null; }
                // 8. ARM_PICK, 9. ARM_PICK_SHA
                if (pickBad != null) { Log("lane " + Id + ": the Arm refused (ARM_PICK): " + (pick ?? "(none)") + ": " + pickBad); code = "ARM_PICK"; said = "The bot file " + (pick ?? "(none)") + " cannot be read from the roster folder now, so nothing was armed"; return null; }
                // 0.9.1 (the live hookup): a pyramid version file names the lanes it may trade; another lane's Arm is refused
                if (pyLanes != null && !pyLanes.Contains(stage)) { code = "ARM_PICK"; said = "The bot file " + pick + " is a pyramid version for " + string.Join(", ", pyLanes) + " lanes, not for a " + stage + " lane, so nothing was armed"; return null; }
                if (!Sha256Text(pickSha) || fileSha != pickSha) { code = "ARM_PICK_SHA"; said = "The bot file " + pick + " is not the one Legion read (it changed since), so nothing was armed; read the roster again and arm"; return null; }
                // 10. ARM_RULES: the rules as applied (agentRules from the pick, by Legion's Arm) pass every rule check
                Rules r = RulesNow();
                string rb;
                bool rulesThere;
                lock (Sync) rb = rulesBroken;
                try { rulesThere = File.Exists(RulesFile); } catch (Exception) { rulesThere = false; }
                string rp = rb ?? (!rulesThere ? "no rules were set for lane " + Id + " (Legion's Arm sends the pick's own rules, agentRules, first)" : RulesProblem(r));
                if (rp != null)
                {
                    Log("lane " + Id + ": the Arm refused (ARM_RULES): " + rp);
                    code = "ARM_RULES";
                    said = rb != null ? "Lane " + Id + "'s rules file cannot be read, so nothing was armed" : !rulesThere ? "Lane " + Id + " has no trading rules set (Legion sends the bot's own rules before the Arm), so nothing was armed"
                                                                       : "Lane " + Id + "'s trading rules fail one of ChartBridge's rule checks, so nothing was armed";
                    return null;
                }
                // 11. ARM_SIZE: the size function gives every seat at least 1 and the shared gates would not cut it
                List<string[]> sizes = new List<string[]>();
                foreach (string m in members)
                    foreach (string root in r.Roots)
                    {
                        string cut;
                        int n = ChartBridgeLanes.SizeFor(Id, m, root, r.QtyFor(root), out cut);
                        if (n < 1) { code = "ARM_SIZE"; said = "An account of lane " + Id + " would get 0 " + root + " contracts (its firm's limit, the hard ceiling or the bot's own size allow none), so nothing was armed"; return null; }
                        if (cut != null) { code = "ARM_SIZE"; said = cut + ", so nothing was armed"; return null; }
                        sizes.Add(new[] { m, root, n.ToString(CultureInfo.InvariantCulture) });
                    }
                // 12. ARM_ROLL
                DateTime et = NowEt();
                foreach (string root in r.Roots) { string due = ChartBridgeLanes.RollDue(root, et); if (due != null) { code = "ARM_ROLL"; said = Upper1(due) + " and not yet made on this PC, so arm the lane after the roll"; return null; } }
                // 13. ARM_SAVE: the lane file with the Arm record
                string run;
                lock (Sync) run = client != null && helloed && helloContract == ChartBridgeLanes.Contract ? build : null;
                ChartBridgeLaneArm rec = new ChartBridgeLaneArm { ArmedAt = Now(), ArmedBy = by, Pick = pick, PickSha = pickSha, RulesSha = ChartBridgeLanes.Sha256(RulesText(r)), Seats = seats.ToList(), Sizes = sizes,
                                                                  Stage = stage, ChartBridge = ChartBridgeServer.Version, Contract = ChartBridgeLanes.Contract, Runtime = run };
                string oldPick, oldSha, oldStop, oldStopWhy;
                lock (ChartBridgeLanes.Sync) { oldPick = l.Pick; oldSha = l.PickSha; oldStop = l.StopCode; oldStopWhy = l.StopWhy; l.Arm = rec; l.Pick = pick; l.PickSha = pickSha; }
                string err = fileBroken != null ? "the lane file could not be read (" + fileBroken + ")" : ChartBridgeLanes.Save(l);
                if (err != null)
                {
                    lock (ChartBridgeLanes.Sync) { l.Arm = null; l.Pick = oldPick; l.PickSha = oldSha; }
                    Log("lane " + Id + ": " + ChartBridgeLanes.FileName(Id) + " could not be written with the Arm record (" + err + ")");
                    code = "ARM_SAVE"; said = "ChartBridge could not save lane " + Id + "'s file, so nothing was armed";
                    return null;
                }
                // then, as one step under the placement gate: rules set (they are), pick set, mode auto
                // the review of 8181a69, B1: the agent's pick as it is now (never the Arm's), its file's lines, for an all or nothing rollback
                string was = PickNow();
                string[] pickFileWas = null;
                bool pickFileThere;
                try { pickFileThere = File.Exists(PickFile); if (pickFileThere) pickFileWas = File.ReadAllLines(PickFile); } catch (Exception) { pickFileThere = true; }
                string pw = SetPickLocked(pick, null), mw = null;
                if (pw == null)
                {
                    if (ApplyFaultForCheck == Id) mw = "a fault made by the harness";
                    else
                    {
                        Dictionary<string, Val> md = new Dictionary<string, Val> { { "mode", new Val { K = 's', T = "auto" } }, { "pick", new Val { K = 's', T = pick } }, { "pickSha", new Val { K = 's', T = pickSha } } };
                        mw = SetModeLocked(md, pick, fileSha, null);
                    }
                }
                if (pw != null || mw != null)
                {
                    // all or nothing: the pick and its file as they were, the lane file as it was, nothing armed
                    string back = null;
                    if (PickNow() != was)
                    {
                        back = SetPickLocked(was, null);
                        try
                        {
                            if (pickFileWas != null) { File.WriteAllLines(PickFile, pickFileWas); if (File.Exists(ChartBridgeFiles.BackupOf(PickFile))) File.Delete(ChartBridgeFiles.BackupOf(PickFile)); }
                            else if (!pickFileThere) { if (File.Exists(PickFile)) File.Delete(PickFile); if (File.Exists(ChartBridgeFiles.BackupOf(PickFile))) File.Delete(ChartBridgeFiles.BackupOf(PickFile)); }
                        }
                        catch (Exception ex) { back = back ?? ex.Message; }
                    }
                    lock (ChartBridgeLanes.Sync) { l.Arm = null; l.Pick = oldPick; l.PickSha = oldSha; l.StopCode = oldStop; l.StopWhy = oldStopWhy; }
                    string se = ChartBridgeLanes.Save(l);
                    Log("lane " + Id + ": the Arm could not be applied (ARM_APPLY): " + (pw ?? mw) + (back != null || se != null ? "; the rollback failed: " + (back ?? se) : ""));
                    code = "ARM_APPLY"; said = "The Arm could not be completed, so nothing was armed" +
                                               (back != null || se != null ? ", BUT putting the lane back as it was FAILED: check agent-" + Id + "-pick.txt and " + ChartBridgeLanes.FileName(Id) + " now" : "");
                    if (back != null || se != null) ChartBridgeOrders.AgentAlarm("lane " + Id + ": " + said);
                    return null;
                }
                string session = ChartBridgeBranches.DueDay(et);
                // the review of c5068d7: an Arm on a short day (or near a short session's open, or on a date the calendar does not cover)
                // is held GO_SHORT_DAY for that session, as the before-session check holds it; the Arm stands
                string shortDay = ChartBridgeGroups.ShortDayWhy(ChartBridgeRollPair.LiveSession(et));
                lock (ChartBridgeLanes.Sync)
                {
                    l.StopCode = null; l.StopWhy = null; l.HeldCode = null; l.HeldWhy = null; l.HeldSession = null; l.ReleasedWhy = null; l.ReleasedSession = null; l.CheckedSession = LaneCheckKey(et); l.ArmedFor = LaneSession(et);
                    if (shortDay != null) { l.ArmedFor = null; l.HeldCode = "GO_SHORT_DAY"; l.HeldWhy = shortDay; l.HeldSession = LaneSession(et); l.HeldSince = Now(); }
                }
                if (shortDay != null) ChartBridgeLanes.Alert(Id, "GO_SHORT_DAY", shortDay);
                said = pick + " on " + ChartBridgeLanes.SeatWords(l.Seat) + " (" + stage + "), " + members.Count + " account" + (members.Count == 1 ? "" : "s") + "; it stands until stopped (session " + session + ")" +
                       (shortDay != null ? "; it sits this session out: " + Lower1(shortDay) : "");
                Log("lane " + Id + " armed: " + said); AgentLog("armed: " + said);
                LaneState();
                Notify();
                return rec.Copy();
            }
        }

        // A seat's problem for the Arm (ARM_SEAT) and the before-session check (GO_SEAT), or null.
        private string SeatsProblem(string seat, List<string> members)
        {
            if (members.Count == 0) return "the lane has no account";
            HashSet<string> bench = seat.StartsWith("group:", StringComparison.Ordinal) ? ChartBridgeGroups.BenchedOf(seat.Substring(6)) : new HashSet<string>();
            foreach (string m in members)
            {
                if (ChartBridgeBranches.PersonalNamed && ChartBridgeBranches.IsPersonal(m)) return "an account of the lane is the personal account";
                if (!ChartBridgeBranches.IsProp(m)) return "an account of the lane is not a prop account";
                Account acct = FindAccount(m);
                if (acct == null) return "an account of the lane is not in NinjaTrader";
                if (acct.Connection == null || acct.Connection.Status != ConnectionStatus.Connected) return "an account of the lane is not connected";
                if (bench != null && bench.Contains(m)) return "an account of the lane is benched";
                if (seat.StartsWith("group:", StringComparison.Ordinal) && ChartBridgeGroups.GroupOf(m) != seat.Substring(6)) return "an account of the lane is no longer in the lane's group";
            }
            return null;
        }

        // The session a lane's before-session check is for: the session that runs now, or the next one in a break.
        internal static string LaneSession(DateTime et) { return ChartBridgeRollPair.Day(ChartBridgeRollPair.LiveSession(et)); }
        // The review of 8181a69 (should fix 4): the check runs twice a session, at the first look (the close before it, Friday 17:00 for
        // Monday) and again from 30 minutes before its open, so a pick or a seat that changed over a weekend is caught by the open.
        internal static bool NearOpen(DateTime et) { DateTime s = ChartBridgeRollPair.LiveSession(et); return et >= ChartBridgeRollPair.OpenOf(s).AddMinutes(-30); }
        internal static string LaneCheckKey(DateTime et) { return LaneSession(et) + (NearOpen(et) ? "|open" : "|early"); }
        // The sha256 of the rules in force (the Arm's rulesSha is of the same text).
        private string RulesShaNow() { return ChartBridgeLanes.Sha256(RulesText(RulesNow())); }

        // ---------------------------------------------------------- disarm (section 5): stopped, Shadow, unfilled entries cancelled
        internal string LaneDisarm(string code, string why, bool flatten)
        {
            ChartBridgeLane l = LaneNow();
            if (l == null) return "there is no lane " + Id;
            int cancelled = 0, roots = 0;
            bool wasArmed;
            string flatErr = null;
            lock (PlaceGate)
            {
                string old;
                lock (ChartBridgeLanes.Sync) wasArmed = l.Arm != null;
                lock (Sync)
                {
                    old = mode;
                    if (mode == "auto") { mode = "shadow"; autoDay = null; autoPick = null; autoPickSha = null; }
                }
                if (old == "auto") cancelled = CancelUnfilled("lane " + Id + " disarmed (" + code + ")");
                lock (ChartBridgeLanes.Sync) { l.Arm = null; l.StopCode = code; l.StopWhy = why; l.StopSince = Now(); l.HeldCode = null; l.HeldWhy = null; l.ArmedFor = null; l.ReleasedWhy = null; l.ReleasedSession = null; }
                string err = ChartBridgeLanes.Save(l);
                if (err != null) Log("lane " + Id + ": its Arm record could not be cleared from " + ChartBridgeLanes.FileName(Id) + " (" + err + "): it is disarmed all the same, and comes back disarmed after a restart");
                if (flatten) { try { roots = StartFlatten("lane " + Id + " disarmed with its flatten", false, null, false, true); } catch (Exception ex) { flatErr = ex.Message; } }
                if (old == "auto") { ToAgent(WelcomeJson()); }
            }
            // the review of 8181a69 (should fix 2): a flatten that could not start is FAILED and an alarm, as Flatten and turn off says it
            string said = (wasArmed ? "disarmed: " : "not armed, stopped: ") + Lower1(why) + "; " + cancelled + " unfilled entr" + (cancelled == 1 ? "y" : "ies") + " cancelled" +
                          (!flatten ? "; a position keeps its stop and target" : flatErr != null ? "; its flatten FAILED to start (" + flatErr + "): act in NinjaTrader now" : roots > 0 ? "; flattening what it owns" : "; nothing of its own to flatten");
            Log("lane " + Id + " (" + code + "): " + said); AgentLog(said + " (" + code + ")");   // the code in the Output window and the agent log; the pages get the sentence
            ToPages(StatusJson(flatErr != null ? "error" : "warn", "Lane " + Id + ": " + said));
            if (flatErr != null) ChartBridgeOrders.AgentAlarm("Lane " + Id + ": " + said);
            ChartBridgeLanes.Alert(Id, code, why);
            LaneState();
            Notify();
            return said;
        }

        // ---------------------------------------------------------- every pass (the agent's Check): the watcher
        // The review of 8181a69 (should fix 1): decided under the placement gate (an Arm holds it from its first check to Auto), and only
        // for the Arm record read before it, so a pass never disarms an Arm half made.
        internal void LaneCheck(double now)
        {
            ChartBridgeLane l = LaneNow();
            if (l == null) return;
            ChartBridgeLaneArm a;
            lock (ChartBridgeLanes.Sync) a = l.Arm;
            if (a != null)
            {
                DateTime et = NowEt();
                string pickNow = PickReadTake(a, now);   // 0.9.1 (22d): the background read's answer (read off this thread once a minute), applied under the gate
                lock (PlaceGate)
                {
                    lock (ChartBridgeLanes.Sync) if (!object.ReferenceEquals(l.Arm, a)) { a = null; }
                    if (a != null)
                    {
                        string code = null, why = null;
                        string m; bool k;
                        lock (Sync) { m = mode; k = killed; }
                        if (k) { code = "STOP_KILL"; why = "The lane's kill switch went on, so it is disarmed"; }
                        else if (m != "auto") { code = "STOP_ANTHONY"; why = "The lane was taken out of Auto (Stop new trades, Flatten and turn off, or the chart page), so it is disarmed"; }
                        if (code == null)
                            foreach (string root in RulesNow().Roots)
                            {
                                string due = ChartBridgeLanes.RollDue(root, et);   // the roll at rollAt: every armed lane whose pick trades a root of the pair
                                if (due != null) { code = "STOP_ROLL"; why = Upper1(due) + ", so the lane is disarmed: re-arm after the roll"; break; }
                            }
                        if (code == null)
                        {
                            // its stage or seats changed (a member left or joined on the lane rule, a group's Type changed)
                            List<string> now2 = ChartBridgeLanes.Members(l.Seat);
                            HashSet<string> had = new HashSet<string>(a.Sizes.Select(z => z[0]), StringComparer.OrdinalIgnoreCase);
                            if (KeyNow() != l.Seat || !had.SetEquals(now2) || now2.Any(x => ChartBridgeLanes.StageOf(l.Seat, x) != a.Stage)) { code = "STOP_LANE_CHANGE"; why = "The lane's accounts or their group's Type changed since it was armed, so it is disarmed"; }
                            else if (RulesShaNow() != a.RulesSha) { code = "STOP_LANE_CHANGE"; why = "The lane's trading rules changed since it was armed, so it is disarmed"; }   // the review of 8181a69, B2
                        }
                        // 0.9.1 (Anthony's ruling 22d, 2026-12-16): the armed pick file read in the background once a minute (and before
                        // every new entry, LanePickRefusal), not only before the session: another sha256 than the Arm's, or the file gone
                        // from the roster folder, disarms (a folder that cannot be read decides nothing here; the before-session check holds
                        // GO_PICK for it).
                        if (code == null && pickNow == "changed") { code = "STOP_PICK_CHANGED"; why = PickChangedWords(a.Pick); }
                        else if (code == null && pickNow == "missing") { code = "STOP_PICK_CHANGED"; why = PickGoneWords(a.Pick); }
                        if (code != null) { LaneDisarm(code, why, false); return; }
                    }
                }
                if (a != null) LaneSessionCheck(l, a, et);
            }
            LaneState();
        }

        // The before-session check: in the break at the first look (or after a late start), and again from 30 minutes before the open.
        // A failed check holds the lane for that session (the Arm stands); a changed pick or runtime build disarms. The pick file is read
        // outside the placement gate (its 2 s limit); the result is applied under it, and only to the Arm it was read for.
        private void LaneSessionCheck(ChartBridgeLane l, ChartBridgeLaneArm a, DateTime et)
        {
            string key = LaneCheckKey(et), session = LaneSession(et);
            bool atOpen = NearOpen(et);
            lock (ChartBridgeLanes.Sync) if (l.CheckedSession == key) return;
            string sha, bad = ChartBridgeRoster.PickCheckTimed(a.Pick, out sha);
            string code = null, why = null;
            lock (PlaceGate)
            {
                lock (ChartBridgeLanes.Sync) if (!object.ReferenceEquals(l.Arm, a)) return;
                if (bad == null && sha != a.PickSha) { LaneDisarm("STOP_PICK_CHANGED", PickChangedWords(a.Pick), false); return; }
                if (bad != null) { Log("lane " + Id + ": " + a.Pick + " cannot be read now (GO_PICK): " + bad); code = "GO_PICK"; why = "The bot file " + a.Pick + " cannot be read from the roster folder now, so the lane sits this session out"; }
                if (code == null)
                {
                    string fb;
                    lock (ChartBridgeLanes.Sync) fb = l.FileBroken;
                    string sd = fb ?? StandDown();
                    if (sd != null || Killed) { code = "GO_HOLD"; why = Killed ? "The lane's kill switch is on, so it sits this session out" : fb != null ? "Lane " + Id + "'s file cannot be read, so it sits this session out" : "The lane sits this session out: " + sd; }
                }
                if (code == null) { string sw = SeatsProblem(l.Seat, ChartBridgeLanes.Members(l.Seat)); if (sw != null) { code = "GO_SEAT"; why = "The lane sits this session out: " + sw; } }
                if (code == null)
                {
                    string hc, hb;
                    lock (Sync) { hc = client != null && helloed ? (helloContract ?? "") : null; hb = build; }
                    if (hc != null && hc != ChartBridgeLanes.Contract) { code = "GO_RUNTIME"; why = "The lane's bot program is an older version that cannot trade a lane, so the lane sits this session out"; }
                    else if (hc != null && a.Runtime != null && hb != a.Runtime) { LaneDisarm("STOP_RUNTIME_CHANGED", RuntimeChangedWords(hb, a.Runtime), false); return; }
                    // the review of 8181a69 (should fix 5): "connected and ready by the open": none connected at the check near the open holds;
                    // a lane/1 runtime that says hello before the open releases that hold (LaneHello)
                    else if (hc == null && atOpen) { code = "GO_RUNTIME"; why = NoRuntimeWords; }
                }
                if (code == null)
                {
                    Rules r = RulesNow();
                    foreach (string[] z in a.Sizes)
                    {
                        string cut;
                        int n = ChartBridgeLanes.SizeFor(Id, z[0], z[1], r.QtyFor(z[1]), out cut);
                        if (n < 1 || cut != null) { code = "GO_SIZE"; why = (cut ?? "An account of the lane would get 0 " + z[1] + " contracts (its firm's limit, the hard ceiling or the bot's own size allow none)") + ", so the lane sits this session out"; break; }
                    }
                }
                // 0.9.1 (Anthony's rule 3, 2026-12-16: no trades on short days): a session the shared CME calendar closes early (an early close
                // or a holiday halt), or one it does not cover (never guessed), holds the lane for that session; the Arm stands. The order path
                // refuses the entry that day too (ChartBridgeGroups.ShortDayWhy); exits, flattens, stops and the early close flat always work.
                if (code == null) { string shortDay = ChartBridgeGroups.ShortDayWhy(ChartBridgeRollPair.LiveSession(et)); if (shortDay != null) { code = "GO_SHORT_DAY"; why = shortDay; } }
                lock (ChartBridgeLanes.Sync)
                {
                    l.CheckedSession = key;
                    if (code == null) { l.ArmedFor = session; l.HeldCode = null; l.HeldWhy = null; l.HeldSession = null; }
                    else { l.ArmedFor = null; l.HeldCode = code; l.HeldWhy = why; l.HeldSession = session; l.HeldSince = Now(); }
                }
                if (code != null) CancelUnfilled("lane " + Id + " held (" + code + ")");
            }
            if (code != null)
            {
                string t = "lane " + Id + " held for the session of " + session + " (" + code + "): " + why + "; the Arm stands and is checked again before the next session";
                Log(t); AgentLog(t); ChartBridgeLanes.Alert(Id, code, why);
            }
            else { string t = "lane " + Id + " armed for the session of " + session; Log(t); AgentLog(t); }
            Notify();
        }

        // 0.9.1: the plain sentences shared by more than one place (no code names in them).
        private string FileBrokenWords { get { return "Lane " + Id + "'s file cannot be read, so it takes no new entry until the file is put right by hand (the Output window says what is wrong)"; } }
        // A sentence carried on after a colon: its first word in lower case, unless it is a name (Anthony, Legion's, Lane x, ChartBridge's).
        private static string Lower1(string s)
        {
            if (string.IsNullOrEmpty(s)) return s;
            foreach (string w in new[] { "The ", "No ", "A ", "An ", "Its " }) if (s.StartsWith(w, StringComparison.Ordinal)) return char.ToLowerInvariant(s[0]) + s.Substring(1);
            return s;
        }
        private const string NoCommonContract = "The lane's bot program speaks a version of the lane rules this ChartBridge does not, so the lane sits this session out";
        private const string NoRuntimeWords = "The lane's bot program is not running and ready 30 minutes before the open, so the lane sits this session out unless it starts before the open";
        private static string PickGoneWords(string pick) { return "The bot file " + pick + " is gone from the roster folder since the lane was armed, so it is disarmed; check it and arm again"; }
        private static string PickChangedWords(string pick) { return "The bot file " + pick + " changed since the lane was armed, so it is disarmed; check it and arm again"; }
        private static string RuntimeChangedWords(string now, string armed) { return "The lane's bot program is now build " + now + ", not build " + armed + " it was armed with, so it is disarmed; check it and arm again"; }
        // A sentence starts with a capital (the roll's words start lower case for the middle of a sentence).
        private static string Upper1(string s) { return string.IsNullOrEmpty(s) ? s : char.ToUpperInvariant(s[0]) + s.Substring(1); }

        // A runner whose agentHello names no common contract (section 7): an armed lane is held GO_RUNTIME for the session.
        internal void LaneContractRefused(string why)
        {
            ChartBridgeLane l = LaneNow();
            if (l == null) return;
            string session = LaneSession(NowEt());
            bool armed;
            lock (ChartBridgeLanes.Sync)
            {
                armed = l.Arm != null;
                if (armed) { l.ArmedFor = null; l.HeldCode = "GO_RUNTIME"; l.HeldWhy = NoCommonContract; l.HeldSession = session; l.HeldSince = Now(); }
            }
            if (armed) { Log("lane " + Id + " held (GO_RUNTIME): its runner's agentHello named no contract of this ChartBridge (" + why + ")"); ChartBridgeLanes.Alert(Id, "GO_RUNTIME", NoCommonContract); }
        }

        // At every agentHello of the lane's runtime: a changed runtime build or pick file disarms (section 5). A runtime of an Arm
        // made while none was connected is recorded at its first lane/1 hello. A lane/1 hello before the open releases a GO_RUNTIME hold.
        private void LaneHello(string bd)
        {
            ChartBridgeLane l = LaneNow();
            if (l == null) return;
            ChartBridgeLaneArm a;
            lock (ChartBridgeLanes.Sync) a = l.Arm;
            if (a == null) return;
            string sha, bad = ChartBridgeRoster.PickCheckTimed(a.Pick, out sha);
            lock (PlaceGate)
            {
                lock (ChartBridgeLanes.Sync) if (!object.ReferenceEquals(l.Arm, a)) return;
                if (bad == null && sha != a.PickSha) { LaneDisarm("STOP_PICK_CHANGED", PickChangedWords(a.Pick), false); return; }
                if (HelloContract() != ChartBridgeLanes.Contract) return;   // a runner before lane/1: held (GO_RUNTIME), never trading the lane
                if (a.Runtime != null && bd != a.Runtime) { LaneDisarm("STOP_RUNTIME_CHANGED", RuntimeChangedWords(bd, a.Runtime), false); return; }
                DateTime et = NowEt();
                string late = null;
                lock (ChartBridgeLanes.Sync)
                {
                    if (a.Runtime == null) a.Runtime = bd;
                    // 0.9.1 (Anthony's ruling 23f, 2026-12-16): a hold for no runtime at the open (NoRuntimeWords) is released by a lane/1 hello
                    // later in the same session too, by itself; the hold of a runner with no common contract is not (before the open, as 0.9.0)
                    bool beforeOpen = et < ChartBridgeRollPair.OpenOf(ChartBridgeRollPair.LiveSession(et));
                    if (l.HeldCode == "GO_RUNTIME" && l.HeldSession == LaneSession(et) && (beforeOpen || l.HeldWhy == NoRuntimeWords))
                    {
                        if (!beforeOpen) { late = "its bot program started at " + et.ToString("HH:mm", CultureInfo.InvariantCulture) + ", after the open, so the hold for a missing bot program was released by itself"; l.ReleasedWhy = late; l.ReleasedSession = l.HeldSession; }
                        l.HeldCode = null; l.HeldWhy = null; l.HeldSession = null; l.CheckedSession = null;   // checked again at the next pass
                    }
                }
                if (late != null) { string t = "lane " + Id + ": " + late + " (GO_RUNTIME released; the check before the session runs again)"; Log(t); AgentLog(t); }
                string err = ChartBridgeLanes.Save(l);
                if (err != null) Log("lane " + Id + ": its runtime's build could not be written to " + ChartBridgeLanes.FileName(Id) + " (" + err + ")");
            }
        }

        // The refusal a lane's plan meets in plan check 2 (null: it may enter): an armed lane enters only once the before-session check
        // has passed for this session, never while held, and only from a runtime that speaks lane/1. Adds to the checks; removes none.
        internal string LaneEntryProblem()
        {
            ChartBridgeLane l = LaneNow();
            if (l == null) return null;
            string fb, hc, hw, armedFor, hs;
            bool armed;
            lock (ChartBridgeLanes.Sync) { fb = l.FileBroken; armed = l.Arm != null; hc = l.HeldCode; hw = l.HeldWhy; hs = l.HeldSession; armedFor = l.ArmedFor; }
            if (fb != null) return "LANE_FILE: lane " + Id + "'s file cannot be read, so it takes no new entry; exits always work";
            if (!armed) return "lane " + Id + " is not armed: no new entries (Arm it in Legion)";
            string session = LaneSession(NowEt());
            if (hc != null && hs == session) return hc + ": lane " + Id + " is held for this session: " + hw;
            if (HelloContract() != ChartBridgeLanes.Contract) return "GO_RUNTIME: lane " + Id + "'s bot program is an older version that cannot trade a lane, so it takes no new entry";
            ChartBridgeLaneArm arm;
            lock (ChartBridgeLanes.Sync) arm = l.Arm;
            if (arm != null && RulesShaNow() != arm.RulesSha) return "STOP_LANE_CHANGE: lane " + Id + "'s trading rules changed since it was armed, so it takes no new entry and is disarmed at the next check";   // the review of 8181a69, B2
            if (armedFor != session) return "GO_HOLD: lane " + Id + "'s check before the session of " + session + " has not passed yet, so it takes no new entry";
            return null;
        }

        // The lane's one state from the fixed list, in the contract's order (section 3); its code and words beside it.
        internal void LaneState()
        {
            ChartBridgeLane l = LaneNow();
            if (l == null) return;
            string st, code = null, why = null;
            bool armed, k;
            string fb, stopCode, stopWhy, hc, hw, hs, seat, pick, armedFor;
            string rw, rs;
            lock (ChartBridgeLanes.Sync) { armed = l.Arm != null; fb = l.FileBroken; stopCode = l.StopCode; stopWhy = l.StopWhy; hc = l.HeldCode; hw = l.HeldWhy; hs = l.HeldSession; seat = l.Seat; pick = l.Pick; armedFor = l.ArmedFor; rw = l.ReleasedWhy; rs = l.ReleasedSession; }
            lock (Sync) k = killed;
            DateTime et = NowEt();
            string session = LaneSession(et);
            Rules r = ForSession(RulesNow(), et);
            string sd = armed ? StandDown() : null, dayStop = armed ? LaneDayStopped(session) : null;
            if (k) { st = "killed"; code = "STOP_KILL"; why = "The lane's kill switch is on"; }
            else if (!armed && fb == null && stopCode != null) { st = "stopped"; code = stopCode; why = stopWhy; }
            else if (fb != null) { st = "held"; code = "LANE_FILE"; why = FileBrokenWords; }
            else if (armed && hc != null && hs == session) { st = "held"; code = hc; why = hw; }
            else if (armed && HelloContract() != null && HelloContract() != ChartBridgeLanes.Contract) { st = "held"; code = "GO_RUNTIME"; why = "The lane's bot program is an older version that cannot trade a lane"; }
            else if (sd != null) { st = "stood down"; why = sd; }
            else if (dayStop != null) { st = "day stopped"; why = dayStop; }
            else if (armed && !ChartBridgeCme.Closed(et) && AtFlatTime(r, et)) { st = "flat time"; why = "its flat time " + Hm(r.FlatAt) + " has passed this session"; }
            else if (armed && Exposed()) { st = "holding"; why = "a position or a working entry is open"; }
            else if (armed && HelloContract() == ChartBridgeLanes.Contract && armedFor == session && InWindow(r, et)) { st = "live"; why = "inside its window " + WindowText(r); }
            else if (armed && HelloContract() == ChartBridgeLanes.Contract) { st = "armed waiting"; why = armedFor != session ? "the check before the session of " + session + " has not run yet" : "outside its window " + WindowText(r) + " or before the session opens"; }
            else if (armed) { st = "setting up"; why = "armed; its bot program is not connected and ready yet"; }
            else if (seat != null && pick != null) { st = "setting up"; why = "it has its accounts and a bot file, and is not armed"; }
            else { st = "empty"; why = seat == null ? "it has no account yet (save the lane)" : "it has no bot file yet (arm it)"; }
            if (armed && rw != null && rs == session && (st == "live" || st == "armed waiting" || st == "holding")) why += "; " + rw;   // 0.9.1 (23f): Legion reads it from the feed
            lock (ChartBridgeLanes.Sync)
            {
                if (l.State != st || l.Code != code) l.Since = Now();
                l.State = st; l.Code = code; l.Why = why;
            }
        }
        private string LaneDayStopped(string session)
        {
            foreach (string m in SeatNames())
            {
                string w = ChartBridgeAgents.DayReachedWords(session, m) ?? ChartBridgeAgents.DayReachedWords(session, LossKey(m));
                if (w != null) return w;
            }
            return null;
        }
        internal string LaneWelcomeFields()
        {
            string c;
            lock (Sync) c = helloContract;
            if (c == null) return "";
            ChartBridgeLane l = LaneNow();
            if (l == null) return ",\"contract\":" + CbJson.Str(c) + ",\"lane\":null";
            LaneState();
            string st, stage;
            lock (ChartBridgeLanes.Sync) { st = l.State; stage = l.Stage; }
            return ",\"contract\":" + CbJson.Str(c) + ",\"lane\":{\"id\":" + CbJson.Str(Id) + ",\"stage\":" + (stage == null ? "null" : CbJson.Str(stage)) + ",\"state\":" + CbJson.Str(st) + "}";
        }
        // agentHello's contract: the runner's comma list, newest first. lane/1 chosen when it is there; else null with why.
        internal static string ChooseContract(string list, out string why)
        {
            why = null;
            List<string> items = (list ?? "").Split(',').Select(x => x.Trim()).Where(x => x.Length > 0).ToList();
            if (items.Count == 0 || items.Count > 10 || items.Any(x => !Regex.IsMatch(x, "^[a-z]{1,12}/[0-9]{1,4}$"))) { why = "contract must be a comma list of contracts like lane/1"; return null; }
            if (items.Contains(ChartBridgeLanes.Contract)) return ChartBridgeLanes.Contract;
            why = "no common contract: the runner speaks " + string.Join(", ", items) + " and this ChartBridge speaks " + ChartBridgeLanes.Contract;
            return null;
        }
    }
}
