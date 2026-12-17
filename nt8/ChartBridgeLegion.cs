// ChartBridge to Legion (ChartBridge 0.8.0, the reset build). Part of the ChartBridge add-on; install it with the other files.
// See nt8/PROTOCOL.md, "Legion feed (0.8.0)".
//
// This file never places, changes or cancels an order (no Submit, Change, Cancel or Flatten here). It tells Legion, Bot-Lab's command
// page on the server, what this PC's own pages already see, so Anthony can watch every trading PC from one page:
//   - the accounts message (every watched account: connection, checkmark, money, positions, room), the groups message (the lanes and
//     their members), every agent's strip and the bot's strip, exactly as the pages get them;
//   - the fills of the last 24 hours as the pages got them (the exec message, at most MaxFills, newest kept) and the last NQ and MNQ
//     prices (null when none is under a minute old), for Legion's day chart and its top band;
//   - one POST to <legion>/api/pc/feed, from the account timer (once a second, never NinjaTrader's event thread), only when something
//     changed or 1 s passed since the last one (the heartbeat: Legion tells a quiet PC from a dead one, and a press on Legion reaches
//     this PC within about a second, in the heartbeat's answer);
//   - the PC's name is the one every Desk message carries (config.txt's pc, else the computer name);
//   - off unless config.txt names legion (http://<server>:8861). The token is the one line of the file legionTokenFile names; it goes
//     only in the X-Legion-Token header and is never logged, shown on /diag or put in a message. A refused token is asked again only
//     after 30 s, with the file read again (so a fixed file needs no restart); 0.8.1: a missing or empty file is read again at every
//     try, so a token file put in place after the start works with no F5.
// Legion's commands (the controls on its pages): Legion's answer to a feed may carry them, one a line after "legion.commands/1",
// "<id>\t<message>", each message one a signed-in v3 page may send, from a fixed list (Commands): a bot's mode (Stop new trades is
// Shadow, Resume and Arm are Auto naming the pick and its sha256), its pick, its lane (agentAccount), Stop all automation (Hold:
// flatten and stop), Flatten and turn off, a member's lane or bench, a bot's rules (agentRules: the build's own, Arm), a new lane (groupSave). Each runs through the page's own handler and every one of its
// checks, as a page of its own that lives for that one command; ChartBridge's own rules decide, never Legion. A command id is run
// once (the last 500 kept). Its outcome (refused with why, or done with the status line it gave) goes back in the next feeds as
// "acks" until a feed carrying it was taken.
// botsOnly (config.txt, off by default; on for the server, Anthony 2026-12-05: "ship the normal version with the bots only
// switch"): no person trades from this PC: a page's new entry (order, plan, groupOrder) is refused, the copier and the personal bot
// channel are off; every exit (flatten, cancel, cut half, a stop or target moved) and Legion's commands still go.
// Written in C# 5 syntax (NinjaTrader 8 compiles NinjaScript as C# 5).
#region Using declarations
using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Net;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using NinjaTrader.Cbi;
#endregion

namespace NinjaTrader.NinjaScript.AddOns
{
    public static class ChartBridgeLegion
    {
        public const int HeartbeatMs = 1000, RefusedWaitMs = 30000, MaxBody = 4 * 1024 * 1024, MaxFills = 1000;
        public const double FillsKeepMs = 24 * 3600 * 1000.0, QuoteAgeMs = 60000;
        public static readonly string[] QuoteRoots = { "NQ", "MNQ" };
        public static int TimeoutMs = 3000;
        public static Func<double> NowMs = ChartBridgeTime.NowUtcMs;

        // ---------------------------------------------------------- config.txt: legion, legionTokenFile
        public static string Url = "", TokenFile = "";
        public static bool BotsOnly;
        public static void ResetConfig() { Url = ""; TokenFile = ""; BotsOnly = false; }
        public static bool ReadConfig(string key, string val)
        {
            if (key == "legion")
            {
                string v = val.Trim().TrimEnd('/');
                if (v.Length == 0 || v.Equals("off", StringComparison.OrdinalIgnoreCase)) Url = "";
                else if (v.StartsWith("http://", StringComparison.OrdinalIgnoreCase) || v.StartsWith("https://", StringComparison.OrdinalIgnoreCase)) Url = v;
                else { Url = ""; ChartBridgeServer.Log("config.txt: legion must start with http:// or https://; the feed to Legion is off"); }
                return true;
            }
            if (key == "legionTokenFile") { TokenFile = val.Trim(); return true; }
            if (key == "botsOnly") { BotsOnly = val.Equals("true", StringComparison.OrdinalIgnoreCase) || val == "1"; return true; }
            return false;
        }

        // botsOnly: the page messages that start a person's new trade, refused (null: it may go). Exits are never refused.
        public static readonly string[] EntryTypes = { "order", "plan", "groupOrder" };
        public static string PageRefusal(string type)
        {
            if (!BotsOnly || Array.IndexOf(EntryTypes, type) < 0) return null;
            return "this PC trades bots only (botsOnly = true in config.txt): no new trade from a page here; exits still go";
        }

        // ---------------------------------------------------------- Legion's commands (the controls)
        public static readonly string[] Commands = { "agentMode", "agentPick", "agentAccount", "agentStopAll", "agentFlattenOff", "accountGroup", "memberBench", "agentRules", "groupSave", "laneArm", "laneDisarm", "laneSave", "laneDelete", "laneDemote" };   // 0.9.0: the five lane commands of lane/1 (LANE_CONTRACT.md section 6)   // Anthony 2026-12-05: agentRules, the build's own rules sent by Legion's Arm from its roster file; groupSave, a new lane (Legion sends a new group only)
        public const string CommandsHead = "legion.commands/1";
        public const int MaxCommands = 50, KeepIds = 500, MaxAcks = 100;
        private static readonly System.Text.RegularExpressions.Regex IdRx = new System.Text.RegularExpressions.Regex("^[A-Za-z0-9_-]{1,40}$");
        private static readonly Queue<string> RunIds = new Queue<string>();
        private static readonly HashSet<string> RunSet = new HashSet<string>(StringComparer.Ordinal);
        private static readonly List<string> Acks = new List<string>();   // each {"id","ok","text"}, until a feed carrying it was taken
        private static int commandSeq;
        public static Action<string, string> RunHook;   // the harness only: sees (type, message) instead of the handlers

        // Legion's answer: the commands in it, each run once, in order, off the sender's thread. Returns how many were taken.
        public static int TakeAnswer(string answer)
        {
            if (string.IsNullOrEmpty(answer)) return 0;
            string[] lines = answer.Replace("\r", "").Split('\n');
            if (lines.Length == 0 || lines[0].Trim() != CommandsHead) return 0;
            List<string[]> todo = new List<string[]>();
            for (int i = 1; i < lines.Length && todo.Count < MaxCommands; i++)
            {
                string line = lines[i];
                if (line.Trim().Length == 0) continue;
                int tab = line.IndexOf('\t');
                string id = tab > 0 ? line.Substring(0, tab) : "", msg = tab > 0 ? line.Substring(tab + 1) : "";
                if (!IdRx.IsMatch(id)) continue;
                lock (RunSet)
                {
                    if (RunSet.Contains(id)) continue;
                    RunSet.Add(id); RunIds.Enqueue(id);
                    while (RunIds.Count > KeepIds) RunSet.Remove(RunIds.Dequeue());
                }
                todo.Add(new[] { id, msg });
            }
            if (todo.Count == 0) return 0;
            bool start;
            lock (Pending) { foreach (string[] c in todo) Pending.Enqueue(c); start = !draining; draining = true; }
            if (start) Task.Run((Action)Drain);
            return todo.Count;
        }

        // ONE AT A TIME, IN ORDER (the review: a Stop must never race an Arm sent before it): every answer's commands go into one
        // queue, run by one worker until it is empty, so commands run in the order Legion sent them, across answers.
        private static readonly Queue<string[]> Pending = new Queue<string[]>();
        private static bool draining;
        private static void Drain()
        {
            while (true)
            {
                string[] c;
                lock (Pending)
                {
                    if (Pending.Count == 0) { draining = false; return; }
                    c = Pending.Dequeue();
                }
                try { Run(c[0], c[1]); } catch (Exception ex) { ChartBridgeServer.Log("Legion command " + c[0] + ": " + ex.Message); }
            }
        }

        // A press's own answer (Stop all, Kill all) goes to every trader page (ChartBridgeV3.SendToV3Traders over ChartBridgeServer.AllClients):
        // while a command runs, its own page is among them (RunningPage, the review), so Run reads that answer by its cid.
        public static volatile ChartBridgeClient RunningPage;

        // A command's outcome from its page's answers: refused by a reject, and not ok when the press's own answer names a failure (the review).
        public static bool AckOk(string reject, string status)
        {
            return reject == null && (status == null || status.IndexOf("FAILED", StringComparison.Ordinal) < 0);
        }

        // One command: its type from the fixed list, its cid the command's id (any cid it carries is refused), through the page's own handler.
        public static void Run(string id, string msg)
        {
            string type = ChartBridgeClient.TypeOf(msg), text = null, ackCode = null;
            bool ok = false;
            try
            {
                if (type == null || Array.IndexOf(Commands, type) < 0) text = "not a Legion command: " + (type ?? "(no type)");
                else if (msg.IndexOf("\"cid\"", StringComparison.Ordinal) >= 0) text = "a Legion command carries no cid of its own";
                else
                {
                    string m2 = msg.Trim();
                    string full = m2.EndsWith("}") ? m2.Substring(0, m2.Length - 1) + ",\"cid\":" + CbJson.Str(id) + "}" : null;
                    if (full == null) text = "not a JSON object";
                    else if (RunHook != null) { RunHook(type, full); ok = true; text = "taken"; }
                    else
                    {
                        List<string> got = new List<string>();
                        ChartBridgeClient page = new ChartBridgeClient(null, -1000000 - Interlocked.Increment(ref commandSeq));
                        page.Tap = j => { lock (got) got.Add(j); };
                        page.Origin = "http://localhost:" + ChartBridgeConfig.Port;
                        page.Trader = true;
                        try
                        {
                            RunningPage = page;   // one at a time (Drain), so one page at most
                            ChartBridgeV3.OnClient(page, "{\"type\":\"client\",\"v\":3}");
                            if (ChartBridgeGroups.Handles(type)) ChartBridgeGroups.OnMessage(page, type, full);
                            else ChartBridgeAgents.OnPageMessage(page, type, full);
                        }
                        finally { RunningPage = null; page.Close(); }
                        string reject = null, status = null, code = null;
                        lock (got)
                            foreach (string j in got)
                            {
                                string t = ChartBridgeClient.TypeOf(j);
                                if (t == "reject" && reject == null) { reject = Member(j, "reason") ?? "refused"; code = Member(j, "code"); }   // 0.9.0: its code too (lane/1 section 10)
                                else if (t == "status" && j.IndexOf(CbJson.Str(id), StringComparison.Ordinal) >= 0) status = Member(j, "text");
                            }
                        ok = AckOk(reject, status);
                        text = reject ?? status ?? "done";
                        ackCode = code;
                    }
                }
            }
            catch (Exception ex) { ok = false; text = "ChartBridge error: " + ex.Message; }
            ChartBridgeServer.Log("Legion command " + id + " (" + (type ?? "?") + "): " + (ok ? "done" : "refused") + ": " + text);
            lock (Acks)
            {
                Acks.Add("{\"id\":" + CbJson.Str(id) + ",\"type\":" + (type == null ? "null" : CbJson.Str(type)) + ",\"ok\":" + (ok ? "true" : "false") + (ackCode != null ? ",\"code\":" + CbJson.Str(ackCode) : "") + ",\"text\":" + CbJson.Str(text ?? "") + ",\"at\":" + NowMs().ToString("0", CultureInfo.InvariantCulture) + "}");
                if (Acks.Count > MaxAcks) Acks.RemoveRange(0, Acks.Count - MaxAcks);
            }
        }

        // A plain string member of a flat message, or null.
        private static string Member(string json, string key)
        {
            System.Text.RegularExpressions.Match m = System.Text.RegularExpressions.Regex.Match(json, "\"" + key + "\":(\"(?:[^\"\\\\]|\\\\.)*\")");
            if (!m.Success) return null;
            string raw = m.Groups[1].Value.Substring(1, m.Groups[1].Value.Length - 2);
            StringBuilder b = new StringBuilder();
            for (int i = 0; i < raw.Length; i++)
            {
                char c = raw[i];
                if (c != '\\' || i + 1 >= raw.Length) { b.Append(c); continue; }
                char e = raw[++i];
                int v;
                if (e == 'u' && i + 4 < raw.Length && int.TryParse(raw.Substring(i + 1, 4), NumberStyles.HexNumber, CultureInfo.InvariantCulture, out v)) { b.Append((char)v); i += 4; continue; }
                b.Append(e == 'n' ? '\n' : e == 't' ? '\t' : e == 'r' ? '\r' : e);
            }
            return b.ToString();
        }
        public static string AcksJson() { lock (Acks) return "[" + string.Join(",", Acks) + "]"; }
        private static void AcksTaken(string sentAcks)
        {
            lock (Acks) Acks.RemoveAll(a => sentAcks.IndexOf(a, StringComparison.Ordinal) >= 0);
        }
        public static bool On { get { return Url.Length > 0; } }

        // ---------------------------------------------------------- what was sent, and how it went
        private static readonly object Sync = new object();
        private static int sending;
        private static string lastCore, token;
        private static double lastSentMs = double.NegativeInfinity, lastOkMs = double.NaN, refusedAtMs = double.NegativeInfinity;
        private static string state = "off", why = "config.txt names no legion";
        private static long sent, failed;

        // ---------------------------------------------------------- the fills (ChartBridgeServer.Deliver, every execution once; listen only)
        private sealed class FillRow { public double U, Id; public string Json; }
        private static readonly List<FillRow> Fills = new List<FillRow>();   // its time (UTC ms), its fill id, the exec message
        // 0.9.0 (lane/1, fills by change; LANE_CONTRACT.md section 15): every fill gets an id, this run's base (its start, UTC ms x 1000)
        // plus one a fill, so a cursor from an earlier run is always below this run's base and reads as unknown (the full list).
        private static double fillBase = Math.Floor(ChartBridgeTime.NowUtcMs()) * 1000, fillSeq;
        private static double? fillsCursor;   // the last fill id Legion took (its answer's fillsFrom), or null: the full list as before
        public static double FillBase { get { lock (Fills) return fillBase; } }
        public static void OnExec(string execJson)
        {
            if (!On || string.IsNullOrEmpty(execJson)) return;
            double u = NowMs();
            System.Text.RegularExpressions.Match m = System.Text.RegularExpressions.Regex.Match(execJson, "\"u\":([0-9.]+)");
            if (m.Success) double.TryParse(m.Groups[1].Value, NumberStyles.Float, CultureInfo.InvariantCulture, out u);
            lock (Fills) { Fills.Add(new FillRow { U = u, Id = fillBase + (++fillSeq), Json = execJson }); if (Fills.Count > MaxFills) Fills.RemoveRange(0, Fills.Count - MaxFills); }
        }
        public static string FillsJson(double now) { string range; return FillsJson(now, out range); }
        private static string FillId(double id) { return ((long)id).ToString(CultureInfo.InvariantCulture); }   // whole digits (a double's "0" keeps only 15)
        // The fills for the feed: with no cursor (a Legion that sends none, or one from another run) the last 24 hours as before; with
        // Legion's cursor, only the fills after it, in the order they came. range: ,"fillsFrom":<cursor or null>,"fillsTo":<last id or null>.
        public static string FillsJson(double now, out string range)
        {
            lock (Fills)
            {
                Fills.RemoveAll(f => now - f.U > FillsKeepMs);
                double last = fillBase + fillSeq;
                double? cur = fillsCursor.HasValue && fillsCursor.Value >= fillBase && fillsCursor.Value <= last ? fillsCursor : null;
                List<FillRow> rows = cur.HasValue ? Fills.Where(f => f.Id > cur.Value).OrderBy(f => f.Id).ToList() : Fills.OrderBy(f => f.U).ToList();
                double? to = rows.Count > 0 ? rows.Max(f => f.Id) : cur;
                range = ",\"fillsFrom\":" + (cur.HasValue ? FillId(cur.Value) : "null") + ",\"fillsTo\":" + (to.HasValue ? FillId(to.Value) : (Fills.Count > 0 ? FillId(Fills.Max(f => f.Id)) : "null"));
                return "[" + string.Join(",", rows.Select(f => f.Json)) + "]";
            }
        }
        // Legion's cursor from its answer: a line "#fillsFrom<TAB><id>" in a commands answer (an older ChartBridge skips it: not a
        // command id), or a top-level "fillsFrom":<id> in a JSON answer. No cursor in an answer leaves the last one as it was.
        private static readonly System.Text.RegularExpressions.Regex CursorLineRx = new System.Text.RegularExpressions.Regex("^#fillsFrom\t([0-9]{1,16})$");
        public static void TakeCursor(string answer)
        {
            if (string.IsNullOrEmpty(answer)) return;
            double v;
            string got = null;
            string[] lines = answer.Replace("\r", "").Split('\n');
            if (lines[0].Trim() == CommandsHead) { foreach (string l in lines) { System.Text.RegularExpressions.Match lm = CursorLineRx.Match(l.Trim()); if (lm.Success) got = lm.Groups[1].Value; } }
            else { string raw = ChartBridgeRoster.JsonMember(answer, "fillsFrom"); if (raw != null && System.Text.RegularExpressions.Regex.IsMatch(raw, "^[0-9]{1,16}$")) got = raw; }   // a top-level key only
            if (got != null && double.TryParse(got, NumberStyles.Integer, CultureInfo.InvariantCulture, out v)) lock (Fills) fillsCursor = v;
        }
        public static string QuotesJson()
        {
            StringBuilder b = new StringBuilder("{");
            for (int i = 0; i < QuoteRoots.Length; i++)
            {
                double last;
                bool fresh = ChartBridgeOrders.AgentFreshLast(QuoteRoots[i], QuoteAgeMs, out last);
                b.Append(i > 0 ? "," : "").Append(CbJson.Str(QuoteRoots[i])).Append(':').Append(fresh && last > 0 ? CbJson.Num(last) : "null");
            }
            return b.Append('}').ToString();
        }

        // ---------------------------------------------------------- 0.8.0 (Bot-Lab reset build item 12; Legion checklist 2.13): held entries
        // Every entry ChartBridge held back by a limit, for Legion's risk alerts: the firm's limits on the bot's, an agent's or the
        // copier's entry (ChartBridgeOrders.MachineHold: the firm's max contracts "max", the daily loss reached "dailyLoss", past the
        // room to the floor "floor" or the daily room "daily") and an agent's plan over its size ceiling or cap ("ceiling", "cap";
        // ChartBridgeAgent.Checks, check 4). Read only: noting one never changes what the order path decided. The same hold again (the
        // same who, account, root, size, limit and words) folds into its row: n counts it, last is its latest time, and it moves to
        // the newest place, so a runner asking again every second never floods the list.
        // Bounded: at most MaxHeld rows, the newest kept, each kept HeldKeepMs (24 hours, as the fills). Why 50: the feed goes out up
        // to once a second and each row carries its words (a few hundred bytes), so the list stays under about 25 KB; holds are rare
        // (the order path holds an entry only on a KNOWN breach) and a repeat folds into its row, so 50 distinct holds is far more
        // than a session of the PC's lanes makes; the Output window and the page's riskAlert keep every one in full.
        public const int MaxHeld = 50;
        public const double HeldKeepMs = 24 * 3600 * 1000.0;
        private sealed class HeldRow { public double First, Last; public int N, Qty; public string Who, Account, Root, Limit, Why; }
        private static readonly List<HeldRow> Held = new List<HeldRow>();
        public static void NoteHeld(string who, string account, string root, int qty, string limit, string why)
        {
            if (string.IsNullOrEmpty(why)) return;
            double now = NowMs();
            lock (Held)
            {
                HeldRow h = Held.FirstOrDefault(x => x.Who == who && x.Account == account && x.Root == root && x.Qty == qty && x.Limit == limit && x.Why == why);
                if (h != null) { Held.Remove(h); h.N++; h.Last = now; }
                else h = new HeldRow { First = now, Last = now, N = 1, Qty = qty, Who = who, Account = account, Root = root, Limit = limit, Why = why };
                Held.Add(h);
                if (Held.Count > MaxHeld) Held.RemoveRange(0, Held.Count - MaxHeld);
            }
        }
        // Oldest first (as the fills): {"at":first ms,"last":ms,"n":times,"who":...,"account":...,"root":...,"qty":...,"limit":...,"why":...}.
        public static string HeldJson(double now)
        {
            lock (Held)
            {
                Held.RemoveAll(h => now - h.Last > HeldKeepMs);
                return "[" + string.Join(",", Held.Select(h => "{\"at\":" + h.First.ToString("0", CultureInfo.InvariantCulture) + ",\"last\":" + h.Last.ToString("0", CultureInfo.InvariantCulture) +
                    ",\"n\":" + h.N.ToString(CultureInfo.InvariantCulture) + ",\"who\":" + CbJson.Str(h.Who ?? "") + ",\"account\":" + CbJson.Str(h.Account ?? "") +
                    ",\"root\":" + CbJson.Str(h.Root ?? "") + ",\"qty\":" + h.Qty.ToString(CultureInfo.InvariantCulture) + ",\"limit\":" + (h.Limit == null ? "null" : CbJson.Str(h.Limit)) +
                    ",\"why\":" + CbJson.Str(h.Why) + "}")) + "]";
            }
        }
        public static int HeldCount() { lock (Held) return Held.Count; }

        public static void Clear()
        {
            lock (Held) Held.Clear();
            lock (Fills) { Fills.Clear(); fillsCursor = null; }
            lock (Acks) Acks.Clear();
            lock (RunSet) { RunSet.Clear(); RunIds.Clear(); }
            lock (Pending) Pending.Clear();
            lock (Sync) { lastCore = null; token = null; lastSentMs = double.NegativeInfinity; lastOkMs = double.NaN; refusedAtMs = double.NegativeInfinity; state = "off"; why = "config.txt names no legion"; sent = 0; failed = 0; }
        }

        // 0.8.0 (Legion's account block, its stop-to-target bar): while the account holds one position on a served root, the
        // working orders that protect it on that root: "bracket":{"stop":the nearest working stop (StopMarket or StopLimit, the
        // side that closes it) or null,"target":the nearest working limit on that side beyond the average price, or null}.
        // Left out when flat, when it holds more than one served position, or when its orders cannot be read. Reads only.
        internal static string BracketField(Account a)
        {
            try
            {
                List<Position> ps;
                lock (a.Positions) ps = a.Positions.ToList();
                List<Position> held = ps.Where(p => p != null && p.Instrument != null && p.Quantity != 0 && p.MarketPosition != MarketPosition.Flat
                                                    && ChartBridgeServer.RootFor(p.Instrument) != null).ToList();
                if (held.Count != 1) return "";
                Position pos = held[0];
                string root = ChartBridgeServer.RootFor(pos.Instrument);
                bool longPos = pos.MarketPosition == MarketPosition.Long;
                List<Order> os;
                lock (a.Orders) os = a.Orders.ToList();
                List<Order> closing = os.Where(o => o != null && o.Instrument != null && ChartBridgeOrders.IsWorking(o.OrderState)
                                                    && ChartBridgeServer.RootFor(o.Instrument) == root
                                                    && ((o.OrderAction == OrderAction.Sell || o.OrderAction == OrderAction.SellShort) == longPos)).ToList();
                List<Order> stops = closing.Where(o => (o.OrderType == OrderType.StopMarket || o.OrderType == OrderType.StopLimit) && o.StopPrice > 0).ToList();
                List<Order> limits = closing.Where(o => o.OrderType == OrderType.Limit && o.LimitPrice > 0
                                                        && (longPos ? o.LimitPrice > pos.AveragePrice : o.LimitPrice < pos.AveragePrice)).ToList();
                string stop = stops.Count == 0 ? "null" : CbJson.Num(longPos ? stops.Max(o => o.StopPrice) : stops.Min(o => o.StopPrice));
                string target = limits.Count == 0 ? "null" : CbJson.Num(longPos ? limits.Min(o => o.LimitPrice) : limits.Max(o => o.LimitPrice));
                return ",\"bracket\":{\"stop\":" + stop + ",\"target\":" + target + "}";
            }
            catch (Exception) { return ""; }
        }

        // The body Legion reads: format legion.pc/1. "at" is left out of the change check, so a quiet PC sends only its heartbeat.
        public static string Core(string accounts, string groups, IEnumerable<string> agents, string bot) { return Core(accounts, groups, agents, bot, "[]", "{}"); }
        public static string Core(string accounts, string groups, IEnumerable<string> agents, string bot, string fills, string quotes) { return Core(accounts, groups, agents, bot, fills, quotes, ",\"fillsFrom\":null,\"fillsTo\":null"); }
        public static string Core(string accounts, string groups, IEnumerable<string> agents, string bot, string fills, string quotes, string fillsRange)
        {
            StringBuilder b = new StringBuilder("\"format\":\"legion.pc/1\",\"contract\":\"lane/1\"");   // 0.9.0: the lane contract beside the format (lane/1 section 7)
            b.Append(",\"pc\":").Append(CbJson.Str(ChartBridgeBars.PcName()))
             .Append(",\"version\":").Append(CbJson.Str(ChartBridgeServer.Version))
             .Append(",\"accounts\":").Append(string.IsNullOrEmpty(accounts) ? "null" : accounts)
             .Append(",\"groups\":").Append(string.IsNullOrEmpty(groups) ? "null" : groups)
             .Append(",\"agents\":[").Append(string.Join(",", agents.Where(a => !string.IsNullOrEmpty(a)))).Append(']')
             .Append(",\"bot\":").Append(string.IsNullOrEmpty(bot) ? "null" : bot)
             .Append(",\"fills\":").Append(string.IsNullOrEmpty(fills) ? "[]" : fills).Append(fillsRange ?? "")   // 0.9.0: fillsFrom and fillsTo, the fills by change
             .Append(",\"quotes\":").Append(string.IsNullOrEmpty(quotes) ? "{}" : quotes)
             .Append(",\"acks\":").Append(AcksJson())
             .Append(",\"held\":").Append(HeldJson(NowMs()))   // 0.8.0 (item 12): entries held back by a limit
             .Append(",\"botsOnly\":").Append(BotsOnly ? "true" : "false")
             .Append(",\"roll\":").Append(ChartBridgeRoll.LegionJson())   // 0.8.3: the calendar roll per pair (held, loud, a stale pin, a leftover)
             .Append(",\"lanes\":").Append(LanesJson())   // 0.9.0: each lane's state, code and words (lane/1 section 6), counts and group ids only
             .Append(",\"laneAlerts\":").Append(LaneAlertsJson())   // 0.9.0: one line per disarm or hold, for Legion's alerts
             .Append(",\"calendarWarning\":").Append(ChartBridgeLanes.CalendarWarningJson());   // 0.9.1: one plain line from 30 days before the shared CME calendar ends (null before), for Legion to show
            return b.ToString();
        }

        // The account timer, once a second, after the groups check: builds the core from the pages' own messages and sends it when due.
        public static void Tick(List<Account> all, double now)
        {
            if (!On) { lock (Sync) { state = "off"; why = "config.txt names no legion"; } return; }
            string accounts = null, groups = null, bot = null;
            List<string> agents = new List<string>();
            try { accounts = ChartBridgeAccounts.AccountsJson(all, now); } catch (Exception ex) { accounts = null; Note("the accounts could not be read: " + ex.Message); }
            try { groups = ChartBridgeGroups.GroupsJson(); } catch (Exception) { groups = null; }
            try { foreach (ChartBridgeAgent ag in ChartBridgeAgents.All() ?? new ChartBridgeAgent[0]) agents.Add(ag.StripJson()); } catch (Exception) { }
            try { bot = ChartBridgeBot.StripJson(); } catch (Exception) { bot = null; }
            string fills = "[]", quotes = "{}", range = null;
            try { fills = FillsJson(NowMs(), out range); } catch (Exception) { fills = "[]"; range = null; }
            try { quotes = QuotesJson(); } catch (Exception) { quotes = "{}"; }
            MaybeSend(Core(accounts, groups, agents, bot, fills, quotes, range ?? ",\"fillsFrom\":null,\"fillsTo\":null"));
        }

        private static void Note(string text) { lock (Sync) why = text; }
        private static string LanesJson() { try { return ChartBridgeLanes.FeedJson(); } catch (Exception) { return "[]"; } }
        private static string LaneAlertsJson() { try { return ChartBridgeLanes.AlertsJson(NowMs()); } catch (Exception) { return "[]"; } }

        // Sends the core when it changed or the heartbeat is due, one send at a time (a slow Legion never stacks sends up).
        public static bool MaybeSend(string core)
        {
            double now = NowMs();
            // 0.8.2: a legion line with no legionTokenFile is the page's panel only (it reads Legion; this PC sends no feed): said as
            // "panel only" in /diag, never a failed send (HOME 2026-12-10 counted 116 "failed sends" that never left the PC).
            if (TokenFile.Length == 0)
            {
                bool first;
                lock (Sync) { first = state != "panel only"; state = "panel only"; why = "config.txt names legion but no legionTokenFile: the page's Legion panel only, this PC sends no feed"; lastCore = null; }
                if (first) ChartBridgeServer.Log("Legion: panel only (no legionTokenFile); this PC sends no feed.");
                return false;
            }
            lock (Sync)
            {
                if (now - refusedAtMs < RefusedWaitMs) return false;
                if (core == lastCore && now - lastSentMs < HeartbeatMs) return false;
            }
            if (Interlocked.CompareExchange(ref sending, 1, 0) != 0) return false;
            string body = "{" + core + ",\"at\":" + now.ToString("0", CultureInfo.InvariantCulture) + "}";
            if (body.Length > MaxBody) { Interlocked.Exchange(ref sending, 0); Fail("down", "the feed is over " + (MaxBody / 1024 / 1024) + " MB; not sent"); return false; }
            lock (Sync) { lastCore = core; lastSentMs = now; }
            Task.Run(async () =>
            {
                try { await Send(body); }
                catch (Exception ex) { Fail("down", "Legion did not take the feed: " + ex.Message); }
                finally { Interlocked.Exchange(ref sending, 0); }
            });
            return true;
        }

        // 0.8.1: only a token that reads is kept; a missing, empty or unreadable file is read again at every try (and a refused token
        // is forgotten, so the try after the 30 s wait reads the file again): a token file put in place after the start works with no F5.
        private static string Token()
        {
            lock (Sync) if (!string.IsNullOrEmpty(token)) return token;
            string t = "";
            try { if (TokenFile.Length > 0 && File.Exists(TokenFile)) t = (File.ReadAllLines(TokenFile).FirstOrDefault() ?? "").Trim(); } catch (Exception) { t = ""; }
            lock (Sync) token = t.Length > 0 ? t : null;
            return t;
        }

        private static async Task Send(string body)
        {
            string tok = Token();
            if (tok.Length == 0) { Fail("refused", TokenFile.Length == 0 ? "config.txt names no legionTokenFile" : "legionTokenFile is missing or empty"); return; }
            byte[] bytes = Encoding.UTF8.GetBytes(body);
            HttpWebRequest req = (HttpWebRequest)WebRequest.Create(Url + "/api/pc/feed");
            req.Method = "POST";
            req.ContentType = "application/json";
            req.Headers["X-Legion-Token"] = tok;
            Task<WebResponse> call = Post(req, bytes);
            Task first = await Task.WhenAny(call, Task.Delay(TimeoutMs));
            if (first != call)
            {
                try { req.Abort(); } catch (Exception) { }
                Task observed = call.ContinueWith(t => { Exception ignored = t.Exception; }, TaskContinuationOptions.OnlyOnFaulted);
                Fail("down", "Legion did not answer within " + (TimeoutMs / 1000) + " seconds");
                return;
            }
            try
            {
                string answer;
                using (HttpWebResponse res = (HttpWebResponse)await call)
                using (StreamReader r = new StreamReader(res.GetResponseStream(), Encoding.UTF8)) answer = r.ReadToEnd();
                bool back;
                lock (Sync) { back = state != "sent"; state = "sent"; why = null; lastOkMs = NowMs(); sent++; }
                if (back) ChartBridgeServer.Log("Legion is taking this PC's feed.");
                AcksTaken(body);   // the outcomes it carried reached Legion
                TakeCursor(answer);   // 0.9.0: the last fill Legion took (fills by change); none: as before
                TakeAnswer(answer);   // the controls pressed on Legion, each once
            }
            catch (WebException wex)
            {
                HttpWebResponse res = wex.Response as HttpWebResponse;
                int code = res != null ? (int)res.StatusCode : 0;
                if (code == 401 || code == 403)
                {
                    lock (Sync) { refusedAtMs = NowMs(); token = null; }
                    Fail("refused", "Legion refused this PC's token (" + code + "); asked again in 30 s with legionTokenFile read again");
                }
                else Fail("down", code > 0 ? "Legion answered " + code : "Legion did not take the feed: " + wex.Status);
            }
        }

        private static async Task<WebResponse> Post(HttpWebRequest req, byte[] bytes)
        {
            using (Stream s = await req.GetRequestStreamAsync()) await s.WriteAsync(bytes, 0, bytes.Length);
            return await req.GetResponseAsync();
        }

        // One Output line when the state changes, never one a second.
        private static void Fail(string to, string text)
        {
            bool changed;
            lock (Sync) { changed = state != to || why != text; state = to; why = text; failed++; lastCore = null; }
            if (changed) ChartBridgeServer.Log("Legion feed: " + text);
        }

        // /diag: the state only; never the token or its file's contents.
        public static string DiagJson()
        {
            lock (Sync)
                return "{\"on\":" + (On ? "true" : "false") + ",\"url\":" + CbJson.Str(Url) + ",\"state\":" + CbJson.Str(state) + ",\"why\":" + (why == null ? "null" : CbJson.Str(why)) +
                       ",\"lastOk\":" + (double.IsNaN(lastOkMs) ? "null" : lastOkMs.ToString("0", CultureInfo.InvariantCulture)) +
                       ",\"sent\":" + sent.ToString(CultureInfo.InvariantCulture) + ",\"failed\":" + failed.ToString(CultureInfo.InvariantCulture) + ",\"held\":" + HeldCount().ToString(CultureInfo.InvariantCulture) + "}";
        }
    }
}
