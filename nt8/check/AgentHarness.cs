// ChartBridge 0.5.0 on Mono (inside check:orders): the agent channel (nt8/ChartBridgeAgents.cs, PROTOCOL.md "Agent channel").
// MADE-UP agents only ("manrae" stands in for the first agent's id; "demob" is a second, made-up one): every plan here is written
// by hand, nothing is a real agent's rule, notebook or market data; prices are made up. Made-up accounts: Sim101 and SIM-B,
// SIM-C, SIM-D (NinjaTrader's simulator), EVAL-A (a made-up evaluation account, LIVE to NinjaTrader).
// Every refusal must never reach a stand-in account. Covered: the files and the secret, the upgrade's answers, hello, the strict
// parser, checks 1 to 12 of a plan in order, shadow, copilot and auto, proposals (accept, reject, withdraw, expiry, accept with
// under 5 s left), the expiry and window timers (part fill too), the heartbeat, the flat time with the agent gone, the rule set
// and the hard ceiling, files that cannot be read, account exclusivity both ways, the owner lock against the page, the bot, the
// copier and another agent, two agents at once, the day roll, recovery by name, fills to The Desk with "by", subscribe and
// ticks, and the page's sign-in replay.
using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Text.RegularExpressions;
using NinjaTrader.Cbi;
using NinjaTrader.NinjaScript.AddOns;

public static partial class AgentHarness
{
    static Action<bool, string> Check;
    // 0.6.3 (audit C3): a file broken on purpose, with no last good copy (.bak) to fall back to (the backup cases are their own)
    // 0.6.3 (review MED 5): a file gone means no copy beside it either (a .bak or .tmp left would be used, or stand the agent down)
    static void Gone(string path) { File.Delete(path); File.Delete(path + ".bak"); File.Delete(path + ".tmp"); }
    static void Corrupt(string path, string text) { try { Gone(path + ".bak"); File.Delete(path + ".good"); } catch (Exception) { } File.WriteAllText(path, text); }   // no clean copy left (2026-10-21: groups.txt.good)
    const BindingFlags PS = BindingFlags.NonPublic | BindingFlags.Static;
    static readonly List<string> page = new List<string>(), agentOut = new List<string>(), demobOut = new List<string>();
    static ChartBridgeClient pc, ac, dc;
    static Account sim, eval, simb, simc, simd;
    static Instrument mnq, nq;
    static double clock = 1791467200000;              // made-up UTC ms; the agent channel's clock (ChartBridgeAgents.ClockMs)
    static DateTime et = new DateTime(2026, 10, 8, 10, 0, 0);   // New York time for the agent channel (ChartBridgeAgents.ClockEt)
    static string home, token;
    static int idN;
    static string shadowId;   // a plan id used today (Shadow)

    static ChartBridgeAgent M { get { return ChartBridgeAgents.Get("manrae"); } }
    static ChartBridgeAgent D { get { return ChartBridgeAgents.Get("demob"); } }
    static ConcurrentDictionary<int, ChartBridgeClient> Clients() { return (ConcurrentDictionary<int, ChartBridgeClient>)typeof(ChartBridgeServer).GetField("Clients", PS).GetValue(null); }
    static Dictionary<string, Instrument> Named() { return (Dictionary<string, Instrument>)typeof(ChartBridgeServer).GetField("Instruments", PS).GetValue(null); }
    static string ManraeAgent() { lock (page) { for (int i = page.Count - 1; i >= 0; i--) if (page[i].StartsWith("{\"type\":\"agent\",\"agent\":\"manrae\"")) return page[i]; } return ""; }
    static string Last(List<string> l, string type) { lock (l) { for (int i = l.Count - 1; i >= 0; i--) if (l[i].StartsWith("{\"type\":\"" + type + "\"")) return l[i]; } return ""; }
    static int Count(List<string> l, string type) { lock (l) return l.Count(x => x.StartsWith("{\"type\":\"" + type + "\"")); }
    static bool Any(List<string> l, int from, string has) { lock (l) return l.Skip(from).Any(x => x.Contains(has)); }
    static int N(List<string> l) { lock (l) return l.Count; }
    static int LogCount() { lock (NinjaTrader.Code.Output.Lines) return NinjaTrader.Code.Output.Lines.Count; }
    static bool Logged(string has) { lock (NinjaTrader.Code.Output.Lines) return NinjaTrader.Code.Output.Lines.Any(x => x.Contains(has)); }
    static string Dir { get { return Path.Combine(home, "ChartBridge"); } }
    static string FileText(string name) { try { return File.ReadAllText(Path.Combine(Dir, name)); } catch (Exception) { return ""; } }

    static void OnClient(ChartBridgeClient c, string json) { typeof(ChartBridgeServer).GetMethod("OnClientMessage", PS).Invoke(null, new object[] { c, json }); }
    static void P(string json) { lock (pc.Actions) pc.Actions.Clear(); OnClient(pc, json); }
    static string PageReject() { return Last(page, "reject"); }
    static void A(string json) { clock += 150; M.OnMessage(ac, json); }       // the agent's own pace: well inside 10 a second
    static void B(string json) { clock += 150; D.OnMessage(dc, json); }
    static string AgentReject() { return Last(agentOut, "reject"); }
    static string Answer() { return Last(agentOut, "answer"); }
    static void Tick() { ChartBridgeAgents.Check(); }
    // Time passes with manrae beating (its heartbeat kept); Silent: nobody sends anything.
    static void Advance(double ms)
    {
        while (ms > 0) { double step = Math.Min(1000, ms); clock += step; ms -= step; if (ac != null) M.OnMessage(ac, "{\"type\":\"beat\"}"); Tick(); }
    }
    static void Silent(double ms) { clock += ms; Tick(); }
    static string NewId() { return "plan-" + (++idN); }

    // A made-up plan. risk null: the right riskDollars for the plan (stopTicks x tick x point value x qty).
    static string Plan(string id, string root, string side, string kind, string price, int qty, int stop, int target, int expire, string extra = null, string risk = null, string conf = "0.6")
    {
        double pv = root == "NQ" ? 20 : 2;
        string r = risk ?? (stop * 0.25 * pv * qty).ToString("0.##", CultureInfo.InvariantCulture);
        return "{\"type\":\"plan\",\"id\":\"" + id + "\",\"root\":\"" + root + "\",\"side\":\"" + side + "\",\"kind\":\"" + kind + "\",\"price\":" + price + (extra ?? "") +
               ",\"qty\":" + qty + ",\"stopTicks\":" + stop + ",\"targetTicks\":" + target + ",\"expireSec\":" + expire + ",\"riskDollars\":" + r +
               ",\"setup\":\"Sample fade\",\"reason\":\"Sample: price held the made-up level twice\",\"confidence\":" + conf + "}";
    }
    static string Good(string id) { return Plan(id, "MNQ", "buy", "limit", "24999", 1, 8, 16, 600); }

    static Order Entry(Account a) { lock (a.Orders) return a.Orders.LastOrDefault(o => ChartBridgeAgents.IsEntryName(o.Name)); }
    static bool IsLive(Order o) { return o.OrderState != OrderState.Filled && o.OrderState != OrderState.Cancelled && o.OrderState != OrderState.Rejected; }
    static List<Order> Live(Account a) { lock (a.Orders) return a.Orders.Where(IsLive).ToList(); }
    static string Tag(Order o) { return Regex.Match(o.Name ?? "", "^CB#([0-9a-f]{8}) ").Groups[1].Value; }
    static List<Order> Legs(Account a, Order entry) { string t = Tag(entry); lock (a.Orders) return a.Orders.Where(o => o != entry && Regex.IsMatch(o.Name ?? "", "^CB#" + t + " (stop|target) ")).ToList(); }
    static void Update(Order o) { ChartBridgeOrders.OnOrderUpdate(o.Account, new OrderEventArgs { Order = o }); }
    static void Deliver(string account, Instrument inst, MarketPosition side, int qty, double price, string orderId)
    {
        typeof(ChartBridgeServer).GetMethod("Deliver", PS).Invoke(null, new object[] { account, inst, side, qty, price, DateTime.Now, "x" + Guid.NewGuid().ToString("N"), orderId, null });
    }
    static int PosOf(Account a, Instrument i) { Position p = a.Positions.FirstOrDefault(x => x.Instrument == i); return p == null ? 0 : p.MarketPosition == MarketPosition.Long ? p.Quantity : -p.Quantity; }
    static void SetPos(Account a, Instrument i, int signed)
    {
        a.Positions.RemoveAll(p => p.Instrument == i);
        Position pos = new Position { Instrument = i, MarketPosition = signed > 0 ? MarketPosition.Long : signed < 0 ? MarketPosition.Short : MarketPosition.Flat, Quantity = Math.Abs(signed), AveragePrice = 25000 };
        if (signed != 0) a.Positions.Add(pos);
        ChartBridgeOrders.OnPositionUpdate(a, new PositionEventArgs { Position = pos, MarketPosition = pos.MarketPosition, Quantity = pos.Quantity, AveragePrice = 25000 });
    }
    // An entry fills (its order event: legs go on), then NinjaTrader's execution and the position.
    static void Fill(Order o, int filled, double price)
    {
        if (o.OrderId == null) o.OrderId = "NT" + Guid.NewGuid().ToString("N").Substring(0, 8);
        int inc = filled - o.Filled;
        o.Filled = filled; o.AverageFillPrice = price; o.OrderState = filled >= o.Quantity ? OrderState.Filled : OrderState.PartFilled;
        Update(o);
        bool buy = o.OrderAction == OrderAction.Buy;
        Deliver(o.Account.Name, o.Instrument, buy ? MarketPosition.Long : MarketPosition.Short, inc, price, o.OrderId);
        SetPos(o.Account, o.Instrument, PosOf(o.Account, o.Instrument) + (buy ? inc : -inc));
    }
    // The position closes at `price` (a leg, or anything): an execution the other way, then nothing left working.
    static void Close(Account a, Instrument i, double price)
    {
        int pos = PosOf(a, i);
        if (pos != 0) Deliver(a.Name, i, pos > 0 ? MarketPosition.Short : MarketPosition.Long, Math.Abs(pos), price, "EXIT" + Guid.NewGuid().ToString("N").Substring(0, 6));
        Settle(a);
    }
    static void Settle(Account a)
    {
        foreach (Order o in Live(a)) { o.OrderState = OrderState.Cancelled; Update(o); }
        foreach (Instrument i in new[] { mnq, nq }) if (PosOf(a, i) != 0) SetPos(a, i, 0);
        ((System.Collections.IDictionary)typeof(ChartBridgeOrders).GetField("Moves", PS).GetValue(null)).Clear();
        Tick();
    }
    static void SettleAll() { foreach (Account a in new[] { sim, eval, simb, simc, simd }) Settle(a); }

    // The stand-in broker: a cancel cancels (with its order event); everything else waits for the harness.
    static Func<string, Order, bool> Hold;
    static void Broker(string kind, Order o)
    {
        Func<string, Order, bool> h = Hold;
        if (h != null && h(kind, o)) return;
        if (kind == "cancel" && IsLive(o)) { o.OrderState = OrderState.Cancelled; Update(o); }
        else if (kind == "submit") Update(o);
    }

    // release 1 (1.6b): the bot trades only the personal account (never Sim): the bot's checks of an agent's account are tried with that
    // account made the personal pick (personal-account.txt, as the chart page saves it); null takes the pick away
    static void BotPersonal(string name)
    {
        string f = Path.Combine(Dir, "personal-account.txt");
        if (name == null) { File.Delete(f); File.Delete(f + ".bak"); } else File.WriteAllLines(f, new[] { "# made-up", "# test", "account\t" + name });
        ChartBridgeBranches.LoadPersonal();
    }

    static Account NewAccount(string name, Provider p)
    {
        Account a = new Account { Name = name, Provider = p, Connection = new Connection { Status = ConnectionStatus.Connected } };
        a.OnCall = Broker;
        Account.All.Add(a);
        ((Dictionary<Account, double>)typeof(ChartBridgeOrders).GetField("ConnectedSince", PS).GetValue(null))[a] = 0;   // steady since long ago
        return a;
    }

    // 0.6.21 (the review of 93, FIX 2): Auto that names the pick and its file's sha256, as Legion sends it
    static void ModeAuto(string agent, string pickName, string sha)
    {
        P("{\"type\":\"agentMode\",\"cid\":\"m\",\"agent\":\"" + agent + "\",\"mode\":\"auto\",\"pick\":" + (pickName == null ? "null" : "\"" + pickName + "\"") + (sha == null ? "" : ",\"pickSha\":\"" + sha + "\"") + "}");
    }
    static string ShaOf(string path) { using (System.Security.Cryptography.SHA256 h = System.Security.Cryptography.SHA256.Create()) return string.Concat(h.ComputeHash(File.ReadAllBytes(path)).Select(x => x.ToString("x2"))); }
    static void Mode(string agent, string mode)
    {
        P("{\"type\":\"agentMode\",\"cid\":\"m\",\"agent\":\"" + agent + "\",\"mode\":\"" + mode + "\"}");
    }

    public static void Run(Action<bool, string> check)
    {
        Check = check;
        List<Account> accountsWas = Account.All.ToList();
        Dictionary<string, Instrument> namedWas = new Dictionary<string, Instrument>(Named());
        Dictionary<int, ChartBridgeClient> clientsWas = Clients().ToDictionary(kv => kv.Key, kv => kv.Value);
        string dirWas = NinjaTrader.Core.Globals.UserDataDir;
        int portWas = ChartBridgeConfig.Port;
        try
        {
            Setup();
            Off();
            Files();
            Hello();
            Strict();
            Shadow();
            ChecksInOrder();
            Auto();
            Copilot();
            Expiry();
            Window();
            Heartbeat();
            FlatTime();
            RulesAndCeiling();
            FilesUnreadable();
            Exclusivity();
            OwnerLockBotAndAgent();
            TwoAgents();
            DayRoll();
            FillsBy();
            SubscribeAndTicks();
            Replay();
            Recovery();
            OwnerLockCopier();
            ChosenAccounts();
            ReviewFixes();   // the two order-path reviews of cf97657 (reviewer A's RA1 to RA8, reviewer B's flood and stale record)
            Round3();   // contract section 10, reviewer B's second nits, reviewer A's second round (A1 to A5)
            Round4();   // contract section 10 items 7 to 9, reviewer A's C1 to C5
            Round5();   // reviewer A's D1 to D5 (RS1, RS3)
            Round6();   // reviewer A's E1 to E3 (RX)
            FullSession();   // 0.5.2: the window in session time (Anthony's rulings 2026-10-08 p and q)
            Review052();     // 0.5.2 review: the calendar's halts in the flatten, keepMode, a position from an earlier session
            WindowAnytime(); // 0.5.4: the window may change while the agent holds a position (DECISION 2026-10-10 ag)
            PlanIdOnOrders();   // 0.5.7: planId on an agent's orders to the page, kept in the day file (DECISION 2026-10-14d phase 2)
            LostHeldInFlatten(); // 0.5.7: no lost-trade error while ChartBridge's own flatten runs on that root: held, then raised if not flat
            DailyReset();       // 0.5.7: the 17:00 ET reset to None for agents (DECISION 2026-10-14e)
            GroupsAndAccountState();   // 0.5.8: plan check 10b (one direction per group) and accountState
            GroupTrading();   // 0.6.0: one agent trades a whole prop group (seats)
            StandDownsAndLeague();   // 0.6.2 (SPEC CE-2): a hero stood down on a group (agent-standdowns.txt) and league seats (Sim only)
            EntryRules();     // 0.6.18: a trader's rules may allow a market entry and an entry with no target (both off by default)
            PlanFields028();  // 0.7.0: the spec runner's plan fields: a stop entry, managed exits, a time stop, each fill's plan id and commission
            PiecesFour();     // 0.7.0, the live pieces 4: the engine's own bars and levels, the Range and ATR trails, the first target at the nearest level
            if (piecesFourRestart != null)   // 0.7.0, the live pieces 4: a restart of the order code, every account's state seeded again after
            {
                ChartBridgeSwitches.Note("strategies", "on");
                Func<DateTime> cw = ChartBridgeServer.ClockForHarness; TimeZoneInfo zw = NinjaTrader.Core.GeneralOptionsClass.Zone;
                try { piecesFourRestart(); }
                finally
                {
                    ChartBridgeSwitches.Note("strategies", "off"); ChartBridgeOrders.StrategyClock = null; ChartBridgeOrders.StrategyInline = false; ChartBridgeOrders.RunStartEtForHarness = null; ChartBridgeServer.ClockForHarness = cw; NinjaTrader.Core.GeneralOptionsClass.Zone = zw;
                    foreach (Account x in Account.All) ChartBridgeOrders.SeedNoted(x);
                    Settle(sime);
                }
            }
            Pick();           // 0.6.21: the roster file a trader's runner runs, picked on the page; accountState's profit side
            DayStop();        // 0.6.19: the day's profit stop: the plan's dollar value, and the consistency mark on an account that is not funded
            DayLoss();        // 0.6.22: the day's loss stop: the plan's dollar value only (answers 31)
            Voice();          // 0.6.22: ChartBridge's own voice calls (answers 30): listen and play only
            PropAccounts();   // prop accounts: Auto through the 17:00 reset and one restore after a restart; the personal account, Sim and a no-setting install as before
            GoLive35();       // plan step 3.5 (0.6.25): one direction per firm, one PC per firm, the GO size is the file's
            OrderPath080();   // 0.8.0, the reset build items 10 to 12: the early close flat, the runner's expected position, the held list (check/OrderPathHarness.cs)
            Lanes();          // 0.9.0: the bot module, the lane contract lane/1 (check/LaneHarness.cs)
        }
        catch (Exception ex) { Check(false, "agent harness threw: " + ex); }
        finally
        {
            Hold = null;
            ChartBridgeAgents.CopierReadFault = null;
            ChartBridgeAgents.StandDownWriteFault = null;
            ChartBridgeAgents.Stop();
            ChartBridgeAgents.ResetConfig();
            ChartBridgeAgents.ClockMs = null; ChartBridgeAgents.ClockEt = null;
            ChartBridgeCopier.Stop(); ChartBridgeCopier.HarnessManual = false;
            ChartBridgeBot.Stop(); ChartBridgeBot.ResetConfig();
            OrdersHarness.AllOffLines();
            ChartBridgeOrders.ResetConfig();
            ChartBridgeOrders.Clear();
            ChartBridgeGroups.FirmsForCheck(null, null, 0);   // plan step 3.5: no firm reading left for the next harness
            Account.All.Clear(); Account.All.AddRange(accountsWas);
            Named().Clear(); foreach (KeyValuePair<string, Instrument> kv in namedWas) Named()[kv.Key] = kv.Value;
            Clients().Clear(); foreach (KeyValuePair<int, ChartBridgeClient> kv in clientsWas) Clients()[kv.Key] = kv.Value;
            NinjaTrader.Core.Globals.UserDataDir = dirWas;
            ChartBridgeConfig.Port = portWas;
        }
    }

    // Plan step 3.5 (0.6.25): the firm guards need The Desk's firms. Every part before GoLive35 runs as if each made-up live
    // account were its own firm and every firm ran on this PC (read now, never stale), so what they test is as before.
    static void DefaultFirms()
    {
        Dictionary<string, string> firms = new Dictionary<string, string>(), pcs = new Dictionary<string, string>();
        foreach (string a in new[] { "EVAL-A", "MINE-1", "PROP-1" }) { firms[a] = "Made-up firm " + a; pcs["Made-up firm " + a] = ChartBridgeGroups.FirmHere(); }
        firms["PROP-2"] = "Made-up firm PROP-1";   // PROP-1 and PROP-2 one firm: the older parts put them in one group
        ChartBridgeGroups.FirmsForCheck(firms, pcs, double.MaxValue);
    }

    static void Config(params string[] extra)
    {
        List<string> lines = new List<string> { "trading = true" };
        lines.AddRange(extra);
        File.WriteAllLines(Path.Combine(Dir, "config.txt"), lines.ToArray());
        ChartBridgeConfig.Load();
        OrdersHarness.AllOffLines();
        ChartBridgeSwitches.Note("orderTypes", "on");   // stop-limit entries
        ChartBridgeOrders.ReadConfig("trading", "true");
        ChartBridgeOrders.ReadConfig("tradeAccounts", "Sim101, EVAL-A, SIM-B, SIM-C, SIM-D");
        ChartBridgeOrders.ReadConfig("maxQty.MNQ", "30");   // above the hard ceiling, so the agent's own limits are what refuse
        ChartBridgeOrders.ReadConfig("maxQty.NQ", "5");
    }

    static void Last2() { ChartBridgeOrders.NoteLast("MNQ", 25000); ChartBridgeOrders.NoteLast("NQ", 25000); }

    static void Setup()
    {
        home = Path.Combine(Path.GetTempPath(), "cb-agents-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(Dir);
        NinjaTrader.Core.Globals.UserDataDir = home;
        ChartBridgeConfig.Port = 8765;
        FieldInfo etf = typeof(ChartBridgeTime).GetField("et", PS);   // Linux names New York's zone differently from Windows (as PinHarness)
        if (etf.GetValue(null) == null) etf.SetValue(null, TimeZoneInfo.FindSystemTimeZoneById("America/New_York"));
        ChartBridgeAgents.ClockMs = () => clock;
        ChartBridgeAgents.ClockEt = () => et;
        Account.All.Clear();
        ChartBridgeOrders.Clear();
        ChartBridgeOrders.LoadPlansNow();
        mnq = new Instrument { FullName = "MNQ 12-26", MasterInstrument = new MasterInstrument { Name = "MNQ", TickSize = 0.25, PointValue = 2 } };
        nq = new Instrument { FullName = "NQ 12-26", MasterInstrument = new MasterInstrument { Name = "NQ", TickSize = 0.25, PointValue = 20 } };
        Named().Clear(); Named()["MNQ"] = mnq; Named()["NQ"] = nq;
        sim = NewAccount("Sim101", Provider.Simulator);
        eval = NewAccount("EVAL-A", Provider.Rithmic);   // made up: a LIVE account to NinjaTrader
        simb = NewAccount("SIM-B", Provider.Simulator);
        simc = NewAccount("SIM-C", Provider.Simulator);
        simd = NewAccount("SIM-D", Provider.Simulator);
        File.WriteAllLines(Path.Combine(Dir, "bot-account.txt"), new[] { "# made-up", "# test", "account\tSIM-Z" });   // the bot's account counts for agents even with the bot off
        Config();
        Last2();
        DefaultFirms();   // plan step 3.5 (0.6.25): each made-up live account its own firm, every firm on this PC, never stale
        ChartBridgeOrders.NewToken();
        token = ChartBridgeOrders.SessionJson().Split('"')[3];
        Clients().Clear();
        pc = new ChartBridgeClient(null, 601) { Origin = "http://localhost:8765" };
        pc.Tap = s => { lock (page) page.Add(s); };
        Clients()[601] = pc;
        OnClient(pc, "{\"type\":\"client\",\"v\":3}");
        OnClient(pc, "{\"type\":\"auth\",\"token\":\"" + token + "\"}");
        Check(pc.Trader && ChartBridgeV3.IsV3(pc), "setup: a signed-in v3 page");
    }

    // ------------------------------------------------------------ off: no agents line: /agent is 404, every agent message refused
    static void Off()
    {
        ChartBridgeAgents.Start(false);
        Check(!ChartBridgeAgents.Enabled && ChartBridgeAgents.UpgradeCheck("manrae", null, "x", true) == 404, "off (no agents line): an upgrade to /agent/manrae answers 404");
        P("{\"type\":\"agentMode\",\"cid\":\"m1\",\"agent\":\"manrae\",\"mode\":\"auto\"}");
        Check(PageReject().Contains("The agent channel is off (no agents in config.txt)."), "off: agentMode refused: " + PageReject());
        Check(!File.Exists(Path.Combine(Dir, "agent-manrae-secret.txt")) && Count(page, "agent") == 0, "off: no secret file, no agent message to the page");
        Config("agents = Manrae, 9lives, abcdefghijklm, ok1, ok1");
        Check(string.Join(",", ChartBridgeAgents.Ids()) == "ok1", "config.txt: ids are a-z and 0-9, 1 to 12, starting with a letter; twice is once: " + string.Join(",", ChartBridgeAgents.Ids()));
        Check(Logged("config.txt: agents: \"Manrae\" is not an agent id"), "config.txt: a bad id is left out with an Output line");
        Config("agents =");
        Check(ChartBridgeAgents.Ids().Count == 0, "config.txt: agents = (empty): the channel is off");
    }

    // ------------------------------------------------------------ files, the secret and the upgrade's answers
    static void Files()
    {
        File.WriteAllLines(Path.Combine(Dir, "agent-demob-account.txt"), new[] { "# made-up", "# test", "account\tSIM-B" });
        Config("agents = manrae, demob");
        // 0.5.7 (DECISION 2026-10-14e): no account file is None (was Sim101); the rest of this harness has manrae on Sim101, chosen
        ChartBridgeAgents.Start(false);
        Check(M.Account == "-" && !M.Chosen && M.StripJson().Contains("\"account\":null"), "0.5.7: no agent-manrae-account.txt: None (account null to the pages), claiming nothing");
        ChartBridgeAgents.Stop();
        File.WriteAllLines(Path.Combine(Dir, "agent-manrae-account.txt"), new[] { "# made-up", "# test", "account\tSim101" });
        ChartBridgeAgents.Start(false);
        Check(ChartBridgeAgents.Enabled && ChartBridgeAgents.All().Length == 2 && M != null && D != null && M != D, "two agents, one object each");
        string[] lines = File.ReadAllLines(Path.Combine(Dir, "agent-manrae-secret.txt"));
        string secret = lines.Length == 3 ? lines[2] : "", secret2 = File.ReadAllLines(Path.Combine(Dir, "agent-demob-secret.txt"))[2];
        Check(lines.Length == 3 && lines[0].StartsWith("#") && lines[1].StartsWith("#") && Regex.IsMatch(secret, "^[0-9a-f]{64}$") && secret != secret2, "agent-<id>-secret.txt: two # lines then 64 hex characters, one per agent");
        bool printed;
        lock (NinjaTrader.Code.Output.Lines) printed = NinjaTrader.Code.Output.Lines.Any(x => x.Contains(secret) || x.Contains(secret2));
        Check(!printed && !ChartBridgeAgents.DiagJson().Contains(secret) && ChartBridgeAgents.DiagJson().Contains("\"secretFile\":\"ok\""), "the secret is never in the Output window or /diag");
        Check(ChartBridgeAgents.UpgradeCheck("nobody", null, secret, true) == 404, "an id not in agents: 404");
        Check(ChartBridgeAgents.UpgradeCheck("manrae", "http://localhost:8765", secret, true) == 403 && ChartBridgeAgents.UpgradeCheck("manrae", "", secret, true) == 403, "any Origin header: 403");
        Check(ChartBridgeAgents.UpgradeCheck("manrae", null, secret2, true) == 403 && ChartBridgeAgents.UpgradeCheck("manrae", null, null, true) == 403 && ChartBridgeAgents.UpgradeCheck("manrae", null, secret.ToUpperInvariant(), true) == 403,
              "a wrong secret (another agent's too) or none: 403");
        Check(ChartBridgeAgents.UpgradeCheck("manrae", null, secret, false) == 400, "the right secret on a request that is not an upgrade: 400");
        Check(ChartBridgeAgents.UpgradeCheck("manrae", null, secret, true) == 101, "no Origin and the right secret: the upgrade goes ahead");
        ChartBridgeAgents.Stop(); ChartBridgeAgents.Start(false);
        Check(File.ReadAllLines(Path.Combine(Dir, "agent-manrae-secret.txt"))[2] == secret, "a restart keeps the secret");
        File.WriteAllText(Path.Combine(Dir, "agent-manrae-secret.txt"), "# torn\nabc\n");
        ChartBridgeAgents.Stop(); ChartBridgeAgents.Start(false);
        Check(ChartBridgeAgents.UpgradeCheck("manrae", null, secret, true) == 403 && FileText("agent-manrae-secret.txt") == "# torn\nabc\n" && M.DiagJson().Contains("\"secretFile\":\"unreadable\"") &&
              ChartBridgeAgents.UpgradeCheck("demob", null, secret2, true) == 101, "a broken secret file: every connection for that id refused, the file left as it is; the other agent unaffected");
        Gone(Path.Combine(Dir, "agent-manrae-secret.txt"));
        ChartBridgeAgents.Stop(); ChartBridgeAgents.Start(false);
        string fresh = File.ReadAllLines(Path.Combine(Dir, "agent-manrae-secret.txt"))[2];
        Check(fresh != secret && ChartBridgeAgents.UpgradeCheck("manrae", null, secret, true) == 403 && ChartBridgeAgents.UpgradeCheck("manrae", null, fresh, true) == 101, "deleted: a new secret at the next start, the old one refused");
        Check(M.Account == "Sim101" && D.Account == "SIM-B", "manrae's file: Sim101; demob's file: SIM-B");
        Check(Logged("agent channel ON for manrae: it may connect at ws://localhost:8765/agent/manrae"), "the Output window says where each agent connects");

        ac = new ChartBridgeClient(null, -100);
        ac.Tap = s => { lock (agentOut) agentOut.Add(s); };
        Check(M.Attach(ac), "manrae attaches");
        Check(ChartBridgeAgents.UpgradeCheck("manrae", null, fresh, true) == 409 && !M.Attach(new ChartBridgeClient(null, -199)), "a second connection for manrae: 409");
        Check(ChartBridgeAgents.UpgradeCheck("demob", null, secret2, true) == 101, "ids are independent: demob may connect while manrae is");
    }

    // ------------------------------------------------------------ agentHello first; welcome, then agentState
    static void Hello()
    {
        int plansShown = Count(page, "agentPlan");
        string early = NewId();
        A(Good(early));
        Check(AgentReject() == "{\"type\":\"reject\",\"id\":null,\"reason\":\"send agentHello first\"}" && Count(page, "agentPlan") == plansShown && !FileText("agent-manrae.log").Contains(early),
              "a plan before agentHello: refused, never shown to the pages, never logged");
        A("{\"type\":\"plan\",\"oops\"}");
        Check(AgentReject().Contains("send agentHello first") && Count(page, "agentPlan") == plansShown, "even an unreadable plan before agentHello: only \"send agentHello first\"");
        A("{\"type\":\"beat\"}");
        Check(AgentReject().Contains("send agentHello first"), "a beat before agentHello: refused too (anything earlier)");
        A("{\"type\":\"agentHello\",\"name\":\"Manrae\"}");
        Check(AgentReject().Contains("build of 1 to 40"), "agentHello needs a build");
        int n = N(agentOut);
        A("{\"type\":\"agentHello\",\"name\":\"Manrae\",\"build\":\"sample-build-1\"}");
        List<string> got;
        lock (agentOut) got = agentOut.Skip(n).ToList();
        string w = got.Count > 0 ? got[0] : "";
        Check(w.StartsWith("{\"type\":\"welcome\"") && got.Count > 1 && got[1].StartsWith("{\"type\":\"agentState\""), "agentHello: welcome, then agentState");
        Check(w.Contains("\"version\":\"" + ChartBridgeServer.Version + "\"") && w.Contains("\"agent\":\"manrae\"") && w.Contains("\"mode\":\"shadow\"") && w.Contains("\"account\":\"Sim101\",\"sim\":true") &&
              w.Contains("\"rules\":{\"roots\":[\"NQ\",\"MNQ\"],\"maxQty\":{\"NQ\":2,\"MNQ\":20},\"entryFrom\":\"09:45\",\"entryUntil\":\"15:00\",\"flatAt\":\"15:55\",\"maxExpireSec\":1800,\"maxTrades\":null,\"maxLosses\":null,\"maxBracketTicks\":null,\"maxTicksAway\":null}") &&
              // 0.7.0, the live pieces 4: whether the engine's own bars are held (none seen yet: true only from 17:00 to 18:00, the clock's)
              Regex.IsMatch(w, "\\{\"root\":\"MNQ\",\"name\":\"MNQ 12-26\",\"tick\":0.25,\"pointValue\":2,\"rangeBars\":(true|false),\"sessionBars\":\\1\\}") &&
              Regex.IsMatch(w, "\\{\"root\":\"NQ\",\"name\":\"NQ 12-26\",\"tick\":0.25,\"pointValue\":20,\"rangeBars\":(true|false),\"sessionBars\":\\1\\}"),
              "welcome: version, agent, shadow, Sim101 (sim), the default rules, its roots' instruments: " + w);
        string st = Last(agentOut, "agentState");
        Check(Regex.IsMatch(st, "^\\{\"type\":\"agentState\",\"mode\":\"shadow\",\"killed\":false,\"standDown\":null,\"trades\":0,\"losses\":0,\"pnlToday\":0,\"owns\":false,\"session\":\"[0-9]{4}-[0-9]{2}-[0-9]{2}\",\"groupStandDown\":null,\"groupType\":null\\}$"), "agentState (with its session; 0.6.2: groupStandDown and groupType null): " + st);
        string strip = Last(page, "agent");
        Check(strip.Contains("\"agent\":\"manrae\",\"name\":\"Manrae\",\"build\":\"sample-build-1\",\"enabled\":true,\"connected\":true,\"mode\":\"shadow\"") && strip.Contains("\"lastPlan\":null"), "the page's strip: " + strip);
        ChartBridgeAgents.OnTick("MNQ", "{\"type\":\"tick\",\"root\":\"MNQ\",\"p\":25000.25,\"v\":1}");
        Check(Last(agentOut, "tick").Contains("25000.25"), "the agent reads every live trade");
        // demob connects and never says hello: closed after 5 s, its id freed
        ChartBridgeClient mute = new ChartBridgeClient(null, -150);
        Check(D.Attach(mute) && D.Busy(), "demob attaches");
        for (int i = 0; i < 6; i++) { clock += 1000; D.OnMessage(mute, "{\"type\":\"beat\"}"); M.OnMessage(ac, "{\"type\":\"beat\"}"); Tick(); }
        Check(!D.Busy() && D.DiagJson().Contains("\"connected\":false") && M.DiagJson().Contains("\"connected\":true"), "a socket that never says agentHello is closed after 5 s (beats do not count) and frees its id");
    }

    // ------------------------------------------------------------ the strict parser (gate 8) and note.text's 1,000
    static void Strict()
    {
        A("{\"type\":\"beat\",\"extra\":1}");
        Check(AgentReject().Contains("unknown key \\\"extra\\\" in beat"), "an unknown key is refused");
        A("{\"type\":\"beat\",\"type\":\"beat\"}");
        Check(AgentReject().Contains("key twice"), "a key twice is refused");
        A("{\"type\":\"note\",\"kind\":\"look\",\"text\":\"a\\u0041\"}");
        Check(AgentReject().Contains("escape"), "an escape is refused");
        A("{\"type\":\"note\",\"kind\":\"look\",\"text\":{\"a\":1}}");
        Check(AgentReject().Contains("nested"), "a nested object is refused");
        A("{\"type\":\"skip\",\"id\":\"s1\",\"reason\":\"" + new string('r', 201) + "\"}");
        Check(AgentReject().Contains("reason is longer than 200 characters"), "a string over 200 characters is refused");
        int n = Count(page, "agentNote");
        A("{\"type\":\"note\",\"kind\":\"thinking\",\"text\":\"" + new string('t', 1000) + "\"}");
        Check(Count(page, "agentNote") == n + 1 && Last(page, "agentNote").Contains("\"kind\":\"thinking\""), "note.text may be 1,000 characters (the one exception)");
        A("{\"type\":\"note\",\"kind\":\"thinking\",\"text\":\"" + new string('t', 1001) + "\"}");
        Check(AgentReject().Contains("plain string of at most 1000 characters") && Count(page, "agentNote") == n + 1, "note.text over 1,000 is refused");
        A("{\"type\":\"note\",\"kind\":\"gossip\",\"text\":\"x\"}");
        Check(AgentReject().Contains("note kind must be"), "a note's kind is one of five");
        A("{\"type\":\"plan\",\"id\":\"q1\",\"root\":\"MNQ\",\"price\":-1}");
        Check(AgentReject().Contains("not a plain value") && Last(page, "agentPlan").Contains("\"result\":\"refused: price is not a plain value"), "a plan that does not parse: reject, and the page sees it refused");
        // the rate: 10 a second, beats not counted
        int calls = sim.Calls.Count;
        for (int i = 0; i < 11; i++) M.OnMessage(ac, "{\"type\":\"note\",\"kind\":\"status\",\"text\":\"n" + i + "\"}");
        Check(AgentReject().Contains("too many agent messages"), "more than 10 messages a second: refused");
        for (int i = 0; i < 5; i++) M.OnMessage(ac, "{\"type\":\"beat\"}");
        clock += 1100;
        Check(sim.Calls.Count == calls, "nothing of it reached NinjaTrader");
    }

    // ------------------------------------------------------------ shadow: logged and shown, nothing placed, no answer
    static void Shadow()
    {
        int calls = sim.Calls.Count, answers = Count(agentOut, "answer");
        string id = NewId();
        shadowId = id;
        A(Good(id));
        string ap = Last(page, "agentPlan");
        Check(sim.Calls.Count == calls && Count(agentOut, "answer") == answers, "shadow: nothing placed, no answer to the agent");
        Check(ap.Contains("\"id\":\"" + id + "\"") && ap.Contains("\"action\":\"plan\"") && ap.Contains("\"result\":\"shadow\"") && ap.Contains("\"root\":\"MNQ\",\"side\":\"buy\",\"kind\":\"limit\",\"price\":24999,\"limitPrice\":null,\"qty\":1,\"stopTicks\":8,\"targetTicks\":16,\"expireSec\":600,\"riskDollars\":4,\"setup\":\"Sample fade\""),
              "shadow: agentPlan with every field and result shadow: " + ap);
        Check(FileText("agent-manrae.log").Contains("plan " + id + " buy 1 MNQ limit @ 24999") && FileText("agent-manrae.log").Contains(": shadow"), "shadow: one log line in agent-manrae.log");
        Check(Last(page, "agent").Contains("\"lastPlan\":{\"type\":\"agentPlan\""), "the strip carries the last plan");
        A("{\"type\":\"skip\",\"id\":\"sk1\",\"setup\":\"Sample fade\",\"reason\":\"spread too wide (made up)\"}");
        Check(Last(page, "agentPlan").Contains("\"action\":\"skip\"") && Last(page, "agentPlan").Contains("\"result\":\"skipped\""), "skip: logged and shown");
    }

    // ------------------------------------------------------------ checks 1 to 11, each refusal in order; nothing sent
    static void ChecksInOrder()
    {
        Mode("manrae", "auto");
        Check(M.DiagJson().Contains("\"mode\":\"auto\"") && Last(agentOut, "welcome").Contains("\"mode\":\"auto\""), "auto: set from the page; the agent gets welcome again");
        int calls = sim.Calls.Count;
        Action<string, string, string> refuse = (plan, has, label) =>
        {
            Last2();
            clock += 1000;   // refused plans reach the pages at most once a second (review B-S1)
            A(plan);
            string r = AgentReject(), ap = Last(page, "agentPlan");
            Check(r.Contains(has) && ap.Contains("\"result\":\"refused: ") && ap.Contains(has.Replace("\"", "\\\"")) && sim.Calls.Count == calls, label + ": " + r);
        };
        // 1. strict, id new today
        refuse(Good(NewId()).Replace(",\"confidence\":0.6", ""), "confidence must be a number from 0 to 1", "check 1: a missing field");
        refuse(Good(NewId()).Replace("\"confidence\":0.6", "\"confidence\":1.5"), "confidence must be a number from 0 to 1", "check 1: confidence above 1");
        refuse(Good(shadowId), "plan id " + shadowId + " was already used today", "check 1: an id used today (a shadow plan's)");
        refuse(Good("plan-4"), "plan id plan-4 was already used today", "check 1: an id a refused plan used is used too (lead's default)");
        string lastPlan = Last(page, "agent");
        Check(lastPlan.Contains("\"lastPlan\":{\"type\":\"agentPlan\",\"agent\":\"manrae\",\"id\":\"plan-4\"") && lastPlan.Contains("confidence must be"), "a refusal for an id already used is shown on its own; lastPlan stays the plan that id first named");
        // 2. killed, stood down, the account
        P("{\"type\":\"agentKill\",\"cid\":\"k\",\"agent\":\"manrae\",\"on\":true}");
        refuse(Plan(NewId(), "ES", "buy", "market", "24999", 0, 0, 0, 1), "the kill switch is on", "check 2 before 3 and 4: killed");
        // 0.6.3 (audit C5, Anthony's decision): saved per agent; a restart keeps it until the page releases it
        string kf = Path.Combine(Dir, "agent-manrae-kill.txt");
        Check(File.Exists(kf) && !File.Exists(Path.Combine(Dir, "agent-demob-kill.txt")), "0.6.3 C5: the kill switch is saved for that agent only (agent-manrae-kill.txt)");
        Restart();
        Check(Last(agentOut, "welcome").Contains("\"killed\":true") && Last(agentOut, "agentState").Contains("\"killed\":true") && Last(page, "agent").Contains("\"killed\":true,\"killedAt\":") &&
              Logged("agent manrae: its kill switch is still on (on since") && D != null && !D.Killed,
              "0.6.3 C5: after a restart manrae is still killed (welcome, agentState, the Board's agent row), demob is not: " + Last(agentOut, "welcome"));
        // review (C5): the kill file held open at the start: killed meanwhile, read again on the check
        ChartBridgeFiles.KillReadFault = n => n == "agent-manrae-kill.txt" ? "held" : null;
        try
        {
            Restart();
            Check(M.Killed && Logged("agent manrae: agent-manrae-kill.txt is there but could not be read yet (held open): the kill switch is on") && Last(page, "agent").Contains("\"killed\":true,\"killedAt\":null"),
                  "0.6.3 C5 review: the kill file held open at the start: killed meanwhile (time not known yet)");
            ChartBridgeFiles.KillReadFault = null;
            Advance(1000);
            Check(M.Killed && Logged("agent manrae: agent-manrae-kill.txt read now: the kill switch stays on (on since") && Regex.IsMatch(Last(page, "agent"), "\"killedAt\":[0-9]"),
                  "0.6.3 C5 review: read on the next check: still killed, with its time");
        }
        finally { ChartBridgeFiles.KillReadFault = null; }
        Mode("manrae", "auto");
        refuse(Good(NewId()), "the kill switch is on", "0.6.3 C5: still killed after the restart: a plan refused");
        P("{\"type\":\"agentKill\",\"cid\":\"k\",\"agent\":\"manrae\",\"on\":false}");
        Check(!File.Exists(kf), "0.6.3 C5: released on the page: the file is gone");
        Restart();
        Check(Last(agentOut, "welcome").Contains("\"killed\":false"), "0.6.3 C5: released, then a restart: not killed");
        Mode("manrae", "auto");   // as before the restarts
        ChartBridgeOrders.ReadConfig("tradeAccounts", "EVAL-A, SIM-B, SIM-C, SIM-D");
        refuse(Good(NewId()), "Sim101 may not trade from the chart (tradeAccounts in config.txt): the agent needs it tradable", "check 2: the account not tradable now");
        ChartBridgeOrders.ReadConfig("tradeAccounts", "Sim101, EVAL-A, SIM-B, SIM-C, SIM-D");
        sim.Connection.Status = ConnectionStatus.ConnectionLost;
        refuse(Good(NewId()), "Sim101 is not connected", "check 2: not Connected");
        sim.Connection.Status = ConnectionStatus.Connected;
        Account.All.Remove(sim);
        refuse(Good(NewId()), "Sim101 is not in NinjaTrader", "check 2: an account NinjaTrader no longer lists");
        P("{\"type\":\"agentMode\",\"cid\":\"m\",\"agent\":\"manrae\",\"mode\":\"auto\"}");
        Check(PageReject().Contains("auto refused: Sim101 is not in NinjaTrader"), "auto's check refuses it too");
        Account.All.Insert(0, sim);
        // 3. root and kind
        refuse(Plan(NewId(), "ES", "buy", "limit", "24999", 0, 0, 0, 1), "ES is not one of agent manrae's roots", "check 3 before 4: a root not in roots");
        refuse(Plan(NewId(), "MNQ", "buy", "market", "24999", 1, 8, 16, 600), "an agent's entry is a limit or a stop-limit (market refused)", "check 3: market");
        refuse(Plan(NewId(), "MNQ", "buy", "stop", "25001", 1, 8, 16, 600), "an agent's entry is a limit or a stop-limit (stop refused)", "check 3: stop");
        refuse(Plan(NewId(), "MNQ", "buy", "mit", "24999", 1, 8, 16, 600), "(mit refused)", "check 3: mit");
        refuse(Plan(NewId(), "MNQ", "buy", "stopLimit", "25001", 1, 8, 16, 600), "a stopLimit plan needs a limitPrice", "check 3: stopLimit without limitPrice");
        refuse(Plan(NewId(), "MNQ", "buy", "limit", "24999", 1, 8, 16, 600, ",\"limitPrice\":24999"), "limitPrice goes on a stopLimit plan only", "check 3: limitPrice on a limit");
        // 4. size, stop, target
        refuse(Plan(NewId(), "MNQ", "buy", "limit", "24999", 0, 0, 16, 1), "qty must be a whole number from 1 to 20", "check 4 before 5 and 6: qty 0");
        refuse(Plan(NewId(), "NQ", "buy", "limit", "24999", 3, 8, 16, 600), "qty must be a whole number from 1 to 2 (agent manrae's maxQty for NQ)", "check 4: NQ 3 (the default rule 2; 0.5.3 review: the words name the cap that applied; 0.8.0: the default rule, under the ceiling of 4)");
        refuse(Plan(NewId(), "MNQ", "buy", "limit", "24999", 21, 8, 16, 600), "qty must be a whole number from 1 to 20 (agent manrae's maxQty for MNQ)", "check 4: MNQ 21 (the default rule 20; 0.8.0: under the ceiling of 40)");
        ChartBridgeOrders.ReadConfig("maxQty.NQ", "1");   // 0.5.3: MNQ takes the agents' own cap (40 from 0.8.0, 20 before); config.txt's cap holds for NQ
        refuse(Plan(NewId(), "NQ", "buy", "limit", "24999", 2, 8, 16, 600), "qty 2 is over the NQ cap of 1 (maxQty.NQ in config.txt)", "check 4: config.txt's gate 3 cap still holds (NQ)");
        ChartBridgeOrders.ReadConfig("maxQty.NQ", "5");
        refuse(Plan(NewId(), "MNQ", "buy", "limit", "24999", 1, 0, 16, 600), "every agent entry needs a stop and a target", "check 4: no stop");
        refuse(Plan(NewId(), "MNQ", "buy", "limit", "24999", 1, 8, 0, 600), "every agent entry needs a stop and a target", "check 4: no target");
        // 5. risk
        refuse(Plan(NewId(), "MNQ", "buy", "limit", "24999", 2, 8, 16, 1, null, "4"), "riskDollars 4 is not stopTicks x tick x point value x qty (8.00)", "check 5 before 6: the risk does not add up");
        refuse(Plan(NewId(), "NQ", "buy", "limit", "24999", 1, 8, 16, 600, null, "40.02"), "riskDollars 40.02 is not", "check 5: off by more than a cent");
        // 6. expiry
        refuse(Plan(NewId(), "MNQ", "buy", "limit", "24999", 1, 8, 16, 59), "expireSec must be from 60 to 1800", "check 6: 59 s");
        refuse(Plan(NewId(), "MNQ", "buy", "limit", "24999", 1, 8, 16, 1801), "expireSec must be from 60 to 1800", "check 6: 1801 s");
        // 7. window
        et = new DateTime(2026, 10, 8, 9, 44, 59);
        refuse(Plan(NewId(), "MNQ", "buy", "limit", "24999.1", 1, 8, 16, 600), "outside agent manrae's entry window (09:45 to 15:00 New York time)", "check 7 before 11: 09:44:59");
        et = new DateTime(2026, 10, 8, 15, 0, 0);
        refuse(Good(NewId()), "outside agent manrae's entry window", "check 7: 15:00 is not included");
        et = new DateTime(2026, 10, 8, 10, 0, 0);
        // 8. one at a time: a working entry (placed below in Auto) and a proposal are covered there; here a position of its own
        // 10. the owner lock: anything else held or working on its account and root
        SetPos(sim, mnq, 1);
        refuse(Good(NewId()), "Sim101 MNQ has a position or a working order that is not agent manrae's", "check 10: a position placed by someone else");
        SetPos(sim, mnq, 0);
        ((System.Collections.IDictionary)typeof(ChartBridgeOrders).GetField("Moves", PS).GetValue(null)).Clear();
        Order other = sim.CreateOrder(nq, OrderAction.Buy, OrderType.Limit, OrderEntry.Manual, TimeInForce.Day, 1, 24000, 0, "", "", NinjaTrader.Core.Globals.MaxDate, null);
        other.OrderState = OrderState.Working; lock (sim.Orders) sim.Orders.Add(other);
        calls = sim.Calls.Count;
        refuse(Plan(NewId(), "NQ", "buy", "limit", "24999", 1, 8, 16, 600), "Sim101 NQ has a position or a working order that is not agent manrae's", "check 10: an order placed in NinjaTrader");
        other.OrderState = OrderState.Cancelled;
        // 11. price
        refuse(Plan(NewId(), "MNQ", "buy", "limit", "24999.1", 1, 8, 16, 600), "is not on the 0.25 tick grid", "check 11: off the grid");
        refuse(Plan(NewId(), "MNQ", "buy", "limit", "25000.25", 1, 8, 16, 600), "a buy limit above the last price 25000 would fill at once", "check 11: a buy limit above the last trade");
        refuse(Plan(NewId(), "MNQ", "sell", "limit", "24999.75", 1, 8, 16, 600), "a sell limit below the last price 25000", "check 11: a sell limit below the last trade");
        refuse(Plan(NewId(), "MNQ", "buy", "stopLimit", "24999", 1, 8, 16, 600, ",\"limitPrice\":25000"), "a buy stop must be above the last price 25000", "check 11: a buy stop-limit's price at or below the last trade");
        refuse(Plan(NewId(), "MNQ", "buy", "stopLimit", "25001", 1, 8, 16, 600, ",\"limitPrice\":25006.25"), "a buy stop-limit's limitPrice must be from its price up to 20 ticks above it", "check 11: limit 21 ticks above");
        refuse(Plan(NewId(), "MNQ", "buy", "stopLimit", "25001", 1, 8, 16, 600, ",\"limitPrice\":25000.75"), "from its price up to 20 ticks above it", "check 11: a buy's limit below its price");
        refuse(Plan(NewId(), "MNQ", "sell", "stopLimit", "24999", 1, 8, 16, 600, ",\"limitPrice\":24993.75"), "a sell stop-limit's limitPrice must be from its price down to 20 ticks below it", "check 11: a sell's limit 21 ticks below");
        ((Dictionary<string, double[]>)typeof(ChartBridgeOrders).GetField("Last", PS).GetValue(null))["NQ"] = new double[] { 25000, ChartBridgeTime.NowUtcMs() - 301000 };
        A(Plan(NewId(), "NQ", "buy", "limit", "24999", 1, 8, 16, 600));
        Check(AgentReject().Contains("the last NQ price is stale"), "check 11: a last trade over 300 s old: " + AgentReject());
        Last2();
        // the orderTypes off line refuses a stop-limit plainly at check 3
        ChartBridgeSwitches.Note("orderTypes", "off");
        refuse(Plan(NewId(), "MNQ", "buy", "stopLimit", "25001", 1, 8, 16, 600, ",\"limitPrice\":25001"), "stop-limit entries are off (orderTypes = off in config.txt)", "check 3: stop-limit with orderTypes off");
        ChartBridgeSwitches.Note("orderTypes", "on");
        Check(sim.Calls.Count == calls && simb.Calls.Count == 0 && eval.Calls.Count == 0, "no refused plan reached NinjaTrader, on any account");
        Check(M.DiagJson().Contains("\"refused\":") && FileText("agent-manrae.log").Contains("refused: check") == false && FileText("agent-manrae.log").Contains(": refused: "), "each refusal is one log line");
    }

    // ------------------------------------------------------------ auto: placed from the plan, named, Day, legs GTC, by agent
    static Order PlacedNow(string id, string plan)
    {
        Last2();
        int n;
        lock (sim.Orders) n = sim.Orders.Count;
        A(plan);
        Order o;
        lock (sim.Orders) o = sim.Orders.Skip(n).FirstOrDefault(x => ChartBridgeAgents.IsEntryName(x.Name));
        return o;
    }

    static void Auto()
    {
        string id = NewId();
        Order e = PlacedNow(id, Good(id));
        Check(e != null && Regex.IsMatch(e.Name, "^CB#[0-9a-f]{8} ag:manrae s8 t16$") && e.TimeInForce == TimeInForce.Day && e.OrderType == OrderType.Limit && e.LimitPrice == 24999 && e.Quantity == 1 && e.OrderAction == OrderAction.Buy,
              "auto: the entry is placed from the plan: a Day limit named CB#<tag> ag:manrae s8 t16: " + (e != null ? e.Name : "none"));
        if (e == null) return;
        Check(Answer().Contains("\"id\":\"" + id + "\",\"answer\":\"placed\"") && Last(page, "agentPlan").Contains("\"result\":\"placed\""), "auto: answer placed; agentPlan placed");
        Check(Last(page, "order").Contains("\"by\":\"agent:manrae\"") && Last(agentOut, "order").Contains("\"role\":\"entry\"") && !Last(agentOut, "order").Contains("\"by\""), "a v3 page sees by agent:manrae; the agent gets its own order message (as the page's)");
        string oid = (string)typeof(ChartBridgeOrders).GetMethod("IdFor", PS).Invoke(null, new object[] { e });
        Check(Answer().Contains("as order " + oid), "the placed answer names the order id the agent's order messages carry: " + Answer());
        Check(Last(agentOut, "agentState").Contains("\"owns\":true") && Last(page, "agent").Contains("\"owns\":true"), "a working entry: the agent owns Sim101 MNQ (agentState and the strip)");
        // 8. one at a time: a working entry
        A(Plan(NewId(), "NQ", "buy", "limit", "24999", 1, 8, 16, 600));
        Check(AgentReject().Contains("one at a time: agent manrae already has a working entry"), "check 8: a working entry refuses the next plan");
        // the owner lock against the page: an entry on Sim101 MNQ is refused; exits always pass
        int calls = sim.Calls.Count;
        P("{\"type\":\"order\",\"cid\":\"p1\",\"account\":\"Sim101\",\"root\":\"MNQ\",\"side\":\"buy\",\"kind\":\"market\",\"qty\":1,\"bracket\":{\"stop\":8,\"target\":16}}");
        Check(PageReject().Contains("Sim101 MNQ belongs to agent manrae: use Flatten, or move its stop or target") && sim.Calls.Count == calls, "owner lock: the page's entry on the agent's account and root is refused: " + PageReject());
        P("{\"type\":\"order\",\"cid\":\"p2\",\"account\":\"Sim101\",\"root\":\"NQ\",\"side\":\"buy\",\"kind\":\"limit\",\"qty\":1,\"price\":24990,\"bracket\":{\"stop\":8,\"target\":16}}");
        Order pageNq;
        lock (sim.Orders) pageNq = sim.Orders.LastOrDefault(o => o.Instrument == nq && IsLive(o));
        Check(pageNq != null && !Last(page, "reject").Contains("p2"), "owner lock: per (account, root): the page may still enter NQ on Sim101");
        if (pageNq != null) { pageNq.OrderState = OrderState.Cancelled; Update(pageNq); }
        string entryId = (string)typeof(ChartBridgeOrders).GetMethod("IdFor", PS).Invoke(null, new object[] { e });
        P("{\"type\":\"plan\",\"cid\":\"pl\",\"id\":\"" + entryId + "\",\"stopTicks\":null}");
        Check(PageReject().Contains("an agent's entry always has a stop and a target"), "a page plan never removes a working agent entry's stop (lead's default): " + PageReject());
        P("{\"type\":\"plan\",\"cid\":\"pl0\",\"id\":\"" + entryId + "\",\"targetTicks\":0}");
        Check(PageReject().Contains("\"cid\":\"pl0\"") && PageReject().Contains("an agent's entry always has a stop and a target"), "nor its target (0)");
        P("{\"type\":\"plan\",\"cid\":\"pl1\",\"id\":\"" + entryId + "\",\"stopTicks\":10,\"targetTicks\":20}");
        Check(!PageReject().Contains("\"cid\":\"pl1\"") && Last(page, "order").Contains("\"planned\":{\"stopTicks\":10,\"targetTicks\":20}"), "new distances of 1 or more are allowed");
        P("{\"type\":\"plan\",\"cid\":\"pl2\",\"id\":\"" + entryId + "\",\"stopTicks\":8,\"targetTicks\":16}");
        // the fill: legs at the fill price, OCO, GTC; a trade; the position in the strip
        Fill(e, 1, 24999);
        List<Order> legs = Legs(sim, e);
        Order stop = legs.FirstOrDefault(o => o.OrderType == OrderType.StopMarket), target = legs.FirstOrDefault(o => o.OrderType == OrderType.Limit);
        Check(stop != null && target != null && stop.StopPrice == 24997 && target.LimitPrice == 25003 && stop.TimeInForce == TimeInForce.Gtc && target.TimeInForce == TimeInForce.Gtc && stop.Oco == target.Oco && !string.IsNullOrEmpty(stop.Oco),
              "the fill: a stop 8 and a target 16 ticks from it, OCO, GTC (v2's bracket)");
        Check(Last(agentOut, "exec") != "" && Last(page, "agent").Contains("\"position\":{\"root\":\"MNQ\",\"qty\":1,\"avgPrice\":24999}") && Last(page, "agent").Contains("\"trades\":1"),
              "the agent gets its exec; the strip: its position and one trade: " + Last(page, "agent"));
        P("{\"type\":\"order\",\"cid\":\"p3\",\"account\":\"Sim101\",\"root\":\"MNQ\",\"side\":\"buy\",\"kind\":\"market\",\"qty\":1}");
        Check(PageReject().Contains("\"cid\":\"p3\"") && PageReject().Contains("belongs to agent manrae: use Flatten"), "owner lock: while it holds a position, an add is refused");
        P("{\"type\":\"order\",\"cid\":\"p5\",\"account\":\"Sim101\",\"root\":\"MNQ\",\"side\":\"sell\",\"kind\":\"market\",\"qty\":2}");
        Check(PageReject().Contains("\"cid\":\"p5\"") && PageReject().Contains("belongs to agent manrae"), "owner lock: a sell of 2 against a long 1 would cross zero: not an exit, refused");
        P("{\"type\":\"order\",\"cid\":\"p6\",\"account\":\"Sim101\",\"root\":\"MNQ\",\"side\":\"sell\",\"kind\":\"limit\",\"qty\":1,\"price\":25002,\"bracket\":{\"stop\":8,\"target\":16}}");
        Check(PageReject().Contains("\"cid\":\"p6\"") && PageReject().Contains("belongs to agent manrae"), "owner lock: a reducing order with a bracket is not an exit: refused");
        int before = sim.Calls.Count;
        P("{\"type\":\"order\",\"cid\":\"p7\",\"account\":\"Sim101\",\"root\":\"MNQ\",\"side\":\"sell\",\"kind\":\"limit\",\"qty\":1,\"price\":25002}");
        Check(PageReject().Contains("\"cid\":\"p7\"") && PageReject().Contains("Sim101 MNQ belongs to agent manrae: use Flatten, or move its stop or target") && sim.Calls.Count == before,
              "owner lock: a resting page order that would only reduce is refused (it could outlive the position; review A-S5)");
        Hold = (kind, o) => kind == "submit";   // the market reduce is sent, not filled here
        P("{\"type\":\"order\",\"cid\":\"p8\",\"account\":\"Sim101\",\"root\":\"MNQ\",\"side\":\"sell\",\"kind\":\"market\",\"qty\":1}");
        Hold = null;
        Order reduce;
        lock (sim.Orders) reduce = sim.Orders.LastOrDefault(o => o.Instrument == mnq && IsLive(o) && o.OrderType == OrderType.Market && o.OrderAction == OrderAction.Sell && o.Name != null && Regex.IsMatch(o.Name, "^CB#[0-9a-f]{8} s0 t0$"));
        Check(sim.Calls.Count == before + 1 && reduce != null, "owner lock: a page MARKET order that only reduces the agent's position passes as an exit");
        if (reduce != null) { reduce.OrderState = OrderState.Cancelled; Update(reduce); }
        A(Good(NewId()));
        Check(AgentReject().Contains("one at a time: agent manrae already has a position"), "check 8: its own position refuses the next plan");
        string stopId = (string)typeof(ChartBridgeOrders).GetMethod("IdFor", PS).Invoke(null, new object[] { stop });
        calls = sim.Calls.Count;
        P("{\"type\":\"change\",\"cid\":\"c1\",\"id\":\"" + stopId + "\",\"price\":24998}");
        Check(sim.Calls.Count == calls + 1 && sim.Calls.Last().StartsWith("change CB#") && !Last(page, "reject").Contains("c1"), "exits pass: Anthony moves the agent's stop");
        P("{\"type\":\"flatten\",\"cid\":\"f1\",\"account\":\"Sim101\",\"root\":\"MNQ\"}");
        Check(sim.Calls.Last() == "flatten MNQ 12-26", "exits pass: Anthony's Flatten on the agent's account and root");
        // the trade closes at the target: realized dollars, the lock clears once flat by both readings
        Close(sim, mnq, 25003);
        string strip = Last(page, "agent");
        Check(strip.Contains("\"position\":null") && strip.Contains("\"pnlToday\":8") && strip.Contains("\"losses\":0") && strip.Contains("\"owns\":false"), "closed: 8 dollars, flat, the lock cleared: " + strip);
        Check(FileText("agent-manrae-day.txt").Contains("trade\t" + Tag(e) + "\t8"), "agent-manrae-day.txt keeps the trade");
        P("{\"type\":\"order\",\"cid\":\"p4\",\"account\":\"Sim101\",\"root\":\"MNQ\",\"side\":\"buy\",\"kind\":\"limit\",\"qty\":1,\"price\":24990,\"bracket\":{\"stop\":8,\"target\":16}}");
        Order pageMnq;
        lock (sim.Orders) pageMnq = sim.Orders.LastOrDefault(o => o.Instrument == mnq && IsLive(o) && !ChartBridgeAgents.IsEntryName(o.Name));
        Check(pageMnq != null, "flat again: the page may enter Sim101 MNQ");
        A(Good(NewId()));
        Check(AgentReject().Contains("Sim101 MNQ has a position or a working order that is not agent manrae's"), "owner lock: the page's working entry refuses the agent (owned by anyone else)");
        Settle(sim);
        // a stop-limit entry: its limit, the name without a kind suffix
        id = NewId();
        e = PlacedNow(id, Plan(id, "MNQ", "sell", "stopLimit", "24999", 2, 10, 20, 300, ",\"limitPrice\":24998"));
        Check(e != null && e.OrderType == OrderType.StopLimit && e.StopPrice == 24999 && e.LimitPrice == 24998 && e.Quantity == 2 && Regex.IsMatch(e.Name, "^CB#[0-9a-f]{8} ag:manrae s10 t20$"),
              "a sell stop-limit, its limit 4 ticks below, qty 2: " + (e != null ? e.Name : AgentReject()));
        A("{\"type\":\"withdraw\",\"id\":\"" + id + "\",\"reason\":\"the setup broke (made up)\"}");
        Check(e != null && e.OrderState == OrderState.Cancelled && Answer().Contains("\"answer\":\"withdrawn\""), "withdraw: its unfilled entry cancelled, answer withdrawn");
        A("{\"type\":\"withdraw\",\"id\":\"" + id + "\",\"reason\":\"again\"}");
        Check(AgentReject().Contains("nothing to withdraw"), "withdraw twice: nothing to withdraw");
        Settle(sim);
    }

    // ------------------------------------------------------------ copilot: proposals open until the plan's own expiry
    static string Proposal() { return Last(page, "agentProposal"); }

    static void Copilot()
    {
        Mode("manrae", "copilot");
        int calls = sim.Calls.Count;
        string id = NewId();
        Last2();
        double at = clock + 150;
        A(Good(id));
        string pr = Proposal();
        Check(sim.Calls.Count == calls && Answer().Contains("\"answer\":\"proposed\"") && pr.Contains("\"state\":\"open\"") && pr.Contains("\"account\":\"Sim101\",\"sim\":true") &&
              pr.Contains("\"expiresAt\":" + (at + 600000).ToString("0", CultureInfo.InvariantCulture)) && Last(page, "agentPlan").Contains("\"result\":\"proposed\""),
              "copilot: a proposal (answer proposed), open until the plan's expiry, nothing placed: " + pr);
        A(Plan(NewId(), "NQ", "buy", "limit", "24999", 1, 8, 16, 600));
        Check(AgentReject().Contains("one at a time: agent manrae already has an open proposal"), "check 8: an open proposal refuses the next plan");
        P("{\"type\":\"agentSeen\",\"agent\":\"manrae\",\"id\":\"" + id + "\",\"at\":1791467200123}");
        Check(Proposal().Contains("\"seenAt\":1791467200123"), "agentSeen: recorded");
        P("{\"type\":\"agentAnswer\",\"cid\":\"a1\",\"agent\":\"manrae\",\"id\":\"" + id + "\",\"answer\":\"reject\",\"at\":1791467200200}");
        Check(Proposal().Contains("\"state\":\"rejected\"") && Answer().Contains("\"answer\":\"rejected\"") && sim.Calls.Count == calls, "reject: nothing placed, answer rejected");
        P("{\"type\":\"agentAnswer\",\"cid\":\"a2\",\"agent\":\"manrae\",\"id\":\"" + id + "\",\"answer\":\"accept\",\"at\":1791467200300}");
        Check(PageReject().Contains("is rejected; it can no longer be answered"), "an answered proposal cannot be answered again");
        // accept: placed from the proposal's own parameters, the time left
        id = NewId();
        Last2();
        A(Good(id));
        P("{\"type\":\"agentAnswer\",\"cid\":\"a3\",\"agent\":\"manrae\",\"id\":\"" + id + "\",\"answer\":\"accept\",\"at\":1791467200400,\"price\":1}");
        Check(PageReject().Contains("unknown key \\\"price\\\" in agentAnswer"), "agentAnswer takes no order field");
        P("{\"type\":\"agentAnswer\",\"cid\":\"a3\",\"agent\":\"manrae\",\"id\":\"" + id + "\",\"answer\":\"accept\",\"at\":1791467200400}");
        Order e = Entry(sim);
        Check(e != null && IsLive(e) && e.LimitPrice == 24999 && Proposal().Contains("\"state\":\"accepted\"") && Any(agentOut, 0, "\"id\":\"" + id + "\",\"answer\":\"accepted\"") && Answer().Contains("\"answer\":\"placed\""),
              "accept: placed from the proposal's parameters; answers accepted, then placed");
        A("{\"type\":\"withdraw\",\"id\":\"" + id + "\",\"reason\":\"changed its mind (made up)\"}");
        Check(e != null && e.OrderState == OrderState.Cancelled && Proposal().Contains("\"state\":\"withdrawn\"") && Answer().Contains("\"answer\":\"withdrawn\""), "withdraw after accept: the unfilled entry cancelled, state withdrawn");
        Settle(sim);
        // withdraw an open proposal
        id = NewId();
        A(Good(id));
        A("{\"type\":\"withdraw\",\"id\":\"" + id + "\",\"reason\":\"no longer valid (made up)\"}");
        Check(Proposal().Contains("\"state\":\"withdrawn\"") && Answer().Contains("\"answer\":\"withdrawn\""), "withdraw an open proposal: withdrawn");
        // expiry: an unanswered proposal ends at its plan's expiry, never placed
        id = NewId();
        calls = sim.Calls.Count;
        A(Plan(id, "MNQ", "buy", "limit", "24999", 1, 8, 16, 60));
        Advance(59000);
        Check(Proposal().Contains("\"state\":\"open\""), "still open before its expiry");
        A("{\"type\":\"beat\"}");
        Advance(1200);
        Check(Proposal().Contains("\"state\":\"expired\"") && Answer().Contains("\"answer\":\"expired\"") && sim.Calls.Count == calls, "at its expiry: expired, never placed");
        // accept with under 5 s left: refused as expired
        id = NewId();
        A(Plan(id, "MNQ", "buy", "limit", "24999", 1, 8, 16, 60));
        clock += 56000;
        A("{\"type\":\"beat\"}");
        P("{\"type\":\"agentAnswer\",\"cid\":\"a4\",\"agent\":\"manrae\",\"id\":\"" + id + "\",\"answer\":\"accept\",\"at\":1791467200500}");
        Check(PageReject().Contains("expired (under 5 s left): nothing placed") && Proposal().Contains("\"state\":\"expired\"") && Answer().Contains("\"answer\":\"expired\"") && sim.Calls.Count == calls,
              "accept with under 5 s left: refused as expired, nothing placed");
        // an accept that a check refuses at that moment: rejected, answer refused
        id = NewId();
        Last2();
        A(Good(id));
        SetPos(sim, mnq, -1);
        P("{\"type\":\"agentAnswer\",\"cid\":\"a5\",\"agent\":\"manrae\",\"id\":\"" + id + "\",\"answer\":\"accept\",\"at\":1791467200600}");
        Check(PageReject().Contains("accepted, but refused: Sim101 MNQ has a position") && Proposal().Contains("\"state\":\"rejected\"") && Answer().Contains("\"answer\":\"refused\"") && sim.Calls.Count == calls,
              "every check runs again at the accept: a position placed meanwhile refuses it");
        Settle(sim);
        // leaving copilot: open proposals not answered
        id = NewId();
        A(Good(id));
        Mode("manrae", "shadow");
        Check(Proposal().Contains("\"state\":\"not answered\"") && Answer().Contains("\"answer\":\"not answered\""), "leaving copilot: the open proposal is not answered");
        Mode("manrae", "auto");
    }

    // ------------------------------------------------------------ the expiry timer: ChartBridge's own clock, part fill too
    static void Expiry()
    {
        string id = NewId();
        Order e = PlacedNow(id, Plan(id, "MNQ", "buy", "limit", "24999", 2, 8, 16, 120));
        Check(e != null && FileText("agent-manrae-day.txt").Contains("entry\t" + Tag(e) + "\t"), "the entry's expiry is in agent-manrae-day.txt (a restart keeps the timer)");
        if (e == null) return;
        Fill(e, 1, 24999);
        Advance(119000);
        Check(IsLive(e), "part filled, before its expiry: still working");
        Advance(1500);
        Check(e.OrderState == OrderState.Cancelled && Legs(sim, e).Count(IsLive) == 2 && Answer().Contains("\"answer\":\"expired\"") && Answer().Contains("the 1 filled keep their stop and target"),
              "at its expiry the rest is cancelled; the filled one keeps its stop and target: " + Answer());
        Close(sim, mnq, 24997);
        Check(Last(page, "agent").Contains("\"losses\":1"), "closed at the stop: a losing trade");
    }

    // ------------------------------------------------------------ the window: entries and proposals end at entryUntil
    static void Window()
    {
        string id = NewId();
        Order e = PlacedNow(id, Plan(id, "MNQ", "buy", "limit", "24999", 1, 8, 16, 1800));
        Mode("manrae", "shadow"); Mode("manrae", "auto");   // leaving auto cancels it (lead's default): placed again below
        Check(e != null && e.OrderState == OrderState.Cancelled && Answer().Contains("the mode changed to shadow"), "leaving auto cancels the unfilled entry");
        et = new DateTime(2026, 10, 8, 14, 59, 0);
        id = NewId();
        e = PlacedNow(id, Plan(id, "MNQ", "buy", "limit", "24999", 1, 8, 16, 1800));
        Check(e != null && IsLive(e), "placed at 14:59 for 30 minutes");
        et = new DateTime(2026, 10, 8, 15, 0, 0);
        Advance(500);
        Check(e != null && e.OrderState == OrderState.Cancelled && Answer().Contains("outside the entry window (09:45 to 15:00)"), "at entryUntil ChartBridge cancels it, whatever its expiry: " + Answer());
        Mode("manrae", "copilot");
        et = new DateTime(2026, 10, 8, 14, 59, 0);
        id = NewId();
        A(Good(id));
        et = new DateTime(2026, 10, 8, 15, 0, 0);
        Advance(500);
        Check(Proposal().Contains("\"state\":\"expired\"") && Answer().Contains("the entry window closed at 15:00"), "at entryUntil an open proposal expires");
        Mode("manrae", "auto");
        et = new DateTime(2026, 10, 8, 10, 0, 0);
        Settle(sim);
    }

    // ------------------------------------------------------------ the heartbeat: 5 s of silence, a disconnect, no agent after a start
    static void Heartbeat()
    {
        string id = NewId();
        Order e = PlacedNow(id, Good(id));
        Fill(e, 1, 24999);
        string id2 = NewId();
        // a second entry is refused (one at a time); use a fresh trade instead: close and place again
        Close(sim, mnq, 24999);
        e = PlacedNow(id2, Good(id2));
        Check(e != null && IsLive(e), "a working entry before the silence");
        Silent(4000);
        Check(IsLive(e) && M.DiagJson().Contains("\"connected\":true"), "4 s of silence: nothing yet");
        Silent(1500);
        Check(e.OrderState == OrderState.Cancelled && M.DiagJson().Contains("\"connected\":false") && M.DiagJson().Contains("\"heartbeatLost\":1") &&
              Last(page, "status").Contains("Agent manrae: no message from agent manrae for 5 s (heartbeat lost): 1 unfilled entry cancelled"),
              "5 s of silence: the socket closed, the unfilled entry cancelled, the pages warned: " + Last(page, "status"));
        // reconnect; a position's stop and target are kept when it goes again
        ac = new ChartBridgeClient(null, -100);
        ac.Tap = s => { lock (agentOut) agentOut.Add(s); };
        Check(M.Attach(ac), "it reconnects");
        A("{\"type\":\"agentHello\",\"name\":\"Manrae\",\"build\":\"sample-build-1\"}");
        Check(Last(agentOut, "welcome").Contains("\"mode\":\"auto\""), "the mode is kept across a heartbeat loss (only a ChartBridge start puts it in shadow)");
        id = NewId();
        e = PlacedNow(id, Good(id));
        Fill(e, 1, 24999);
        Silent(5600);
        Check(Legs(sim, e).Count(IsLive) == 2 && PosOf(sim, mnq) == 1 && !sim.Calls.Any(c => c.Contains(" flat ")), "heartbeat lost with a position: its stop and target stay, nothing closed");
        Check(Last(page, "agent").Contains("\"owns\":true"), "and it still owns Sim101 MNQ");
    }

    // ------------------------------------------------------------ the flat time: ChartBridge flattens, the agent gone
    static void FlatTime()
    {
        // manrae is gone (Heartbeat), long 1 MNQ with its stop and target working
        Order e = Entry(sim);
        int calls = sim.Calls.Count, statuses = Count(page, "status");
        et = new DateTime(2026, 10, 8, 15, 54, 59);
        Advance(500);
        Check(sim.Calls.Count == calls, "15:54:59: nothing yet");
        et = new DateTime(2026, 10, 8, 15, 55, 0);
        Hold = (kind, o) => kind == "cancel";   // NinjaTrader has not confirmed the cancels yet
        Advance(500);
        List<string> sent = sim.Calls.Skip(calls).ToList();
        Check(sent.Count(c => c.StartsWith("cancel CB#")) == 2 && !sent.Any(c => c.StartsWith("submit")) && Any(page, statuses, "manrae flattened at 15:55 by its rules"),
              "15:55: every working order of the agent cancelled first, nothing else sent; status info to the pages: " + string.Join(" | ", sent));
        Advance(500);
        Check(!sim.Calls.Skip(calls).Any(c => c.StartsWith("submit")), "the close waits until NinjaTrader confirms the cancels");
        Hold = null;
        foreach (Order o in Legs(sim, e)) if (IsLive(o)) { o.OrderState = OrderState.Cancelled; Update(o); }
        Advance(500);
        Order close;
        lock (sim.Orders) close = sim.Orders.LastOrDefault(o => Regex.IsMatch(o.Name ?? "", "^CB#[0-9a-f]{8} ag:manrae flat$"));
        Check(close != null && close.OrderType == OrderType.Market && close.OrderAction == OrderAction.Sell && close.Quantity == 1, "then the position is closed at market, its size, named ag:manrae flat");
        if (close == null) return;
        Check(ChartBridgeV3.OrderBy(close) == ",\"by\":\"agent:manrae\"" && Last(page, "order").Contains("ag:manrae") == false && page.Any(x => x.StartsWith("{\"type\":\"order\"") && x.Contains("\"kind\":\"market\"") && x.Contains("\"by\":\"agent:manrae\"")),
              "the close says by agent:manrae on a v3 page");
        Advance(500);
        Check(sim.Calls.Count(c => c.Contains(" ag:manrae flat ")) == 1, "one close only while it works");
        Advance(10000);
        Check(Any(page, statuses, "Agent manrae: NOT FLAT") && Last(page, "status").Contains("\"level\":\"error\""), "not flat 10 s later: a status error to the pages");
        int errs = page.Count(x => x.Contains("NOT FLAT"));
        Advance(5000);
        Check(page.Count(x => x.Contains("NOT FLAT")) == errs, "not again within 10 s");
        Advance(5500);
        Check(page.Count(x => x.Contains("NOT FLAT")) == errs + 1, "again every 10 s until flat");
        close.OrderId = "NTF" + Guid.NewGuid().ToString("N").Substring(0, 6);
        close.Filled = 1; close.AverageFillPrice = 25001; close.OrderState = OrderState.Filled;
        Update(close);
        Deliver("Sim101", mnq, MarketPosition.Short, 1, 25001, close.OrderId);
        SetPos(sim, mnq, 0);
        ((System.Collections.IDictionary)typeof(ChartBridgeOrders).GetField("Moves", PS).GetValue(null)).Clear();
        Advance(500);
        errs = page.Count(x => x.Contains("NOT FLAT"));
        Advance(11000);
        Check(page.Count(x => x.Contains("NOT FLAT")) == errs && M.DiagJson().Contains("\"flattenedAt\":\"20") && Last(page, "agent").Contains("\"position\":null") && Last(page, "agent").Contains("\"owns\":false"),
              "flat: the errors stop; /diag flattenedAt; the strip flat");
        Check(FileText("agent-manrae.log").Contains("agent manrae flatten: sell 1 MNQ at market on Sim101"), "agent-manrae.log has the flatten");
        // a flat time when the agent does not own the pair (Anthony's own position there): only the agent's stray orders go
        Settle(sim);
        Advance(500);
        SetPos(sim, mnq, 1);
        Order his = sim.CreateOrder(mnq, OrderAction.Sell, OrderType.StopMarket, OrderEntry.Manual, TimeInForce.Gtc, 1, 0, 24900, "", "", NinjaTrader.Core.Globals.MaxDate, null);
        Order stray = sim.CreateOrder(mnq, OrderAction.Sell, OrderType.Limit, OrderEntry.Manual, TimeInForce.Day, 1, 25100, 0, "", "CB#deadbeef ag:manrae flat", NinjaTrader.Core.Globals.MaxDate, null);
        his.OrderState = OrderState.Working; stray.OrderState = OrderState.Working;
        lock (sim.Orders) { sim.Orders.Add(his); sim.Orders.Add(stray); }
        calls = sim.Calls.Count;
        Advance(1500);
        List<string> c2 = sim.Calls.Skip(calls).ToList();
        Check(stray.OrderState == OrderState.Cancelled && IsLive(his) && PosOf(sim, mnq) == 1 && !c2.Any(c => c.StartsWith("submit")) && c2.Count == 1,
              "flat time on a pair the agent does not own: only its own stray order is cancelled; Anthony's position and stop are never touched: " + string.Join(" | ", c2));
        his.OrderState = OrderState.Cancelled;
        Settle(sim);
        // the agent's own flatten: auto only, not killed
        et = new DateTime(2026, 10, 8, 10, 0, 0);
        ac = new ChartBridgeClient(null, -100);
        ac.Tap = s => { lock (agentOut) agentOut.Add(s); };
        M.Attach(ac);
        A("{\"type\":\"agentHello\",\"name\":\"Manrae\",\"build\":\"sample-build-1\"}");
        A("{\"type\":\"flatten\"}");
        Check(AgentReject().Contains("agent manrae has nothing to flatten"), "flatten with nothing held: refused");
        Mode("manrae", "copilot");
        A("{\"type\":\"flatten\"}");
        Check(AgentReject().Contains("flatten is for auto mode only"), "flatten in copilot: refused");
        Mode("manrae", "auto");
        Settle(sim);
    }

    // ------------------------------------------------------------ the rule set from the page; the hard ceiling
    static string Rules(string roots, string qty, string from, string until, string flat, int exp, int trades, int losses)
    {
        return "{\"type\":\"agentRules\",\"cid\":\"r\",\"agent\":\"manrae\",\"roots\":\"" + roots + "\"" + qty + ",\"entryFrom\":\"" + from + "\",\"entryUntil\":\"" + until + "\",\"flatAt\":\"" + flat +
               "\",\"maxExpireSec\":" + exp + ",\"maxTrades\":" + trades + ",\"maxLosses\":" + losses + "}";
    }

    static void RulesAndCeiling()
    {
        string file = Path.Combine(Dir, "agent-manrae-rules.txt");
        P(Rules("NQ,MNQ", ",\"maxQtyNQ\":5,\"maxQtyMNQ\":20", "09:45", "15:00", "15:55", 1800, 0, 0));
        Check(PageReject().Contains("maxQty for NQ must be from 1 to 4 (the hard ceiling)") && !File.Exists(file), "agentRules: maxQtyNQ 5 is over the hard ceiling (4 from 0.8.0, 2 before): refused");
        P(Rules("NQ,MNQ", ",\"maxQtyNQ\":2,\"maxQtyMNQ\":41", "09:45", "15:00", "15:55", 1800, 0, 0));
        Check(PageReject().Contains("maxQty for MNQ must be from 1 to 40 (the hard ceiling)") && !File.Exists(file), "agentRules: maxQtyMNQ 41 (over the ceiling of 40 from 0.8.0, 20 before): refused");
        P(Rules("MNQ", ",\"maxQtyMNQ\":5,\"maxQtyNQ\":2", "09:45", "15:00", "15:55", 1800, 0, 0));
        Check(PageReject().Contains("maxQtyNQ is for a root not in roots: send 0 or leave it out"), "agentRules: a size for a root not chosen is refused");
        P(Rules("MNQ", ",\"maxQtyMNQ\":0", "09:45", "15:00", "15:55", 1800, 0, 0));
        Check(PageReject().Contains("maxQty for MNQ must be from 1 to 40"), "agentRules: 0 for a chosen root is refused");
        P(Rules("YM", ",\"maxQtyNQ\":2", "09:45", "15:00", "15:55", 1800, 0, 0));
        Check(PageReject().Contains("YM is not a root an agent may trade"), "agentRules: a root with no ceiling: refused");
        foreach (string[] bad in new[] { new[] { "15:00", "10:00", "15:55", "entryFrom must be before entryUntil in the session" }, new[] { "15:00", "15:00", "15:55", "entryFrom must be before entryUntil" },
                                         new[] { "09:45", "15:00", "15:00", "flatAt must be after entryUntil" }, new[] { "09:45", "15:00", "16:01", "flatAt must be 16:00 at the latest" },
                                         new[] { "09:45", "15:00", "9:55", "HH:MM" } })
        {
            P(Rules("MNQ", ",\"maxQtyMNQ\":5", bad[0], bad[1], bad[2], 1800, 0, 0));
            Check(PageReject().Contains(bad[3]), "agentRules: " + bad[3]);
        }
        P(Rules("MNQ", ",\"maxQtyMNQ\":5", "09:45", "15:00", "15:55", 59, 0, 0));
        Check(PageReject().Contains("maxExpireSec must be from 60 to 1800"), "agentRules: maxExpireSec 59");
        P(Rules("MNQ", ",\"maxQtyMNQ\":5", "09:45", "15:00", "15:55", 1800, 51, 0));
        Check(PageReject().Contains("maxTrades must be none or 1 to 50"), "agentRules: maxTrades 51");
        P(Rules("MNQ", ",\"maxQtyMNQ\":5", "09:45", "15:00", "15:55", 1800, 0, 21));
        Check(PageReject().Contains("maxLosses must be none or 1 to 20"), "agentRules: maxLosses 21");
        int welcomes = Count(agentOut, "welcome");
        P(Rules("MNQ", ",\"maxQtyMNQ\":5", "10:00", "14:00", "15:30", 900, 3, 2));
        Check(Count(agentOut, "welcome") == welcomes + 1 && Last(agentOut, "welcome").Contains("\"rules\":{\"roots\":[\"MNQ\"],\"maxQty\":{\"MNQ\":5},\"entryFrom\":\"10:00\",\"entryUntil\":\"14:00\",\"flatAt\":\"15:30\",\"maxExpireSec\":900,\"maxTrades\":3,\"maxLosses\":2,\"maxBracketTicks\":null,\"maxTicksAway\":null}"),
              "saved: the agent gets welcome again with the new rules: " + Last(agentOut, "welcome"));
        string text = FileText("agent-manrae-rules.txt");
        Check(text.StartsWith("#") && text.Contains("roots\tMNQ") && text.Contains("maxQty.MNQ\t5") && text.Contains("entryFrom\t10:00") && text.Contains("maxTrades\t3") && text.Contains("maxLosses\t2"), "agent-manrae-rules.txt written: " + text);
        Last2();
        A(Plan(NewId(), "MNQ", "buy", "limit", "24999", 6, 8, 16, 600));
        Check(AgentReject().Contains("qty must be a whole number from 1 to 5"), "the new maxQty holds");
        A(Plan(NewId(), "NQ", "buy", "limit", "24999", 1, 8, 16, 600));
        Check(AgentReject().Contains("NQ is not one of agent manrae's roots (MNQ)"), "the new roots hold");
        A(Plan(NewId(), "MNQ", "buy", "limit", "24999", 1, 8, 16, 901));
        Check(AgentReject().Contains("expireSec must be from 60 to 900"), "the new maxExpireSec holds");
        // maxTrades and maxLosses (check 9): manrae has 3 trades and 1 loss today already
        A(Good(NewId()));
        Check(Regex.IsMatch(AgentReject(), "agent manrae has made [3-9] trades today \\(maxTrades 3\\)"), "check 9: maxTrades reached: " + AgentReject());
        P(Rules("MNQ", ",\"maxQtyMNQ\":5,\"maxQtyNQ\":0", "09:45", "15:00", "15:55", 1800, 0, 1));
        A(Good(NewId()));
        Check(AgentReject().Contains("losing trades today (maxLosses 1)") && Last(page, "agent").Contains("\"standDown\":\"1 losing trades today (maxLosses 1)"), "check 9: maxLosses reached: stands down: " + AgentReject());
        P(Rules("MNQ", ",\"maxQtyMNQ\":5", "09:45", "15:00", "15:55", 1800, 0, 0));
        A(Good(NewId()));
        Check(AgentReject().Contains("losing trades today (maxLosses 1)") && FileText("agent-manrae-day.txt").Contains("standDown\t1 losing trades today"), "a rules change never lifts a loss stand-down for the day (lead's default); the day file keeps it");
        Restart();
        Mode("manrae", "auto");
        A(Good(NewId()));
        Check(AgentReject().Contains("losing trades today (maxLosses 1)"), "and a restart keeps it");
        string dayFile = Path.Combine(Dir, "agent-manrae-day.txt");
        File.WriteAllLines(dayFile, File.ReadAllLines(dayFile).Where(l => !l.StartsWith("standDown\t")).ToArray());   // the harness starts the day over (18:00 does it for real, below)
        Restart();
        Mode("manrae", "auto");
        // the hard ceiling is in the order path too: PlaceAgentEntry never sends more than the ceiling, whatever comes in
        P(Rules("NQ,MNQ", "", "09:45", "15:00", "15:55", 1800, 0, 0));
        Check(Last(agentOut, "welcome").Contains("\"maxQty\":{\"NQ\":4,\"MNQ\":40}"), "agentRules: a size left out for a chosen root is its hard ceiling (0.8.0: 4 and 40)");
        Order placed;
        int calls = sim.Calls.Count;
        string why = ChartBridgeOrders.PlaceAgentEntry("manrae", "{\"type\":\"order\",\"account\":\"Sim101\",\"root\":\"MNQ\",\"side\":\"buy\",\"kind\":\"limit\",\"qty\":41,\"price\":24999,\"bracket\":{\"stop\":8,\"target\":16}}", out placed);
        Check(why == "qty 41 is over the MNQ cap of 40 (the hard ceiling of 40 for MNQ)" && placed == null && sim.Calls.Count == calls, "the order path's own cap for an agent: the hard ceiling (40 MNQ from 0.8.0; 20 before), its words name the ceiling: " + why);
        A(Plan(NewId(), "MNQ", "buy", "limit", "24999", 41, 8, 16, 600));
        Check(AgentReject().Contains("qty must be a whole number from 1 to 40 (the hard ceiling of 40 for MNQ)") && sim.Calls.Count == calls, "check 4 at the ceiling (0.5.3 review: the words name the ceiling; 0.8.0: 40): " + AgentReject());
        why = ChartBridgeOrders.PlaceAgentEntry("manrae", "{\"type\":\"order\",\"account\":\"Sim101\",\"root\":\"MNQ\",\"side\":\"buy\",\"kind\":\"market\",\"qty\":1,\"bracket\":{\"stop\":8,\"target\":16}}", out placed);
        Check(why != null && why.Contains("an agent's entry is a limit or a stop-limit with a stop and a target") && sim.Calls.Count == calls, "the order path refuses an agent market entry by itself");
        why = ChartBridgeOrders.PlaceAgentEntry("manrae", "{\"type\":\"order\",\"account\":\"Sim101\",\"root\":\"MNQ\",\"side\":\"buy\",\"kind\":\"limit\",\"qty\":1,\"price\":24999,\"bracket\":{\"stop\":0,\"target\":16}}", out placed);
        Check(why != null && why.Contains("every agent entry needs a stop and a target") && sim.Calls.Count == calls, "the order path refuses an agent entry with no stop by itself");
        why = ChartBridgeOrders.PlaceAgentEntry("manrae", "{\"type\":\"order\",\"account\":\"EVAL-A\",\"root\":\"MNQ\",\"side\":\"buy\",\"kind\":\"limit\",\"qty\":1,\"price\":24999,\"bracket\":{\"stop\":8,\"target\":16}}", out placed);
        Check(why != null && why.Contains("agent manrae trades its own account Sim101 only") && eval.Calls.Count == 0, "the order path refuses an agent entry on another account by itself");
        Check(ChartBridgeAgents.HardCeiling("NQ") == 4 && ChartBridgeAgents.HardCeiling("ES") == 4 && ChartBridgeAgents.HardCeiling("MNQ") == 40 && ChartBridgeAgents.HardCeiling("MES") == 40 && ChartBridgeAgents.HardCeiling("YM") == 0,
              "the hard ceiling (0.8.0, Anthony 2026-12-05 \"A\"): minis 4, micros 40, nothing else");
        Check(ChartBridgeAgents.BotCeiling("NQ") == 2 && ChartBridgeAgents.BotCeiling("ES") == 2 && ChartBridgeAgents.BotCeiling("MNQ") == 20 && ChartBridgeAgents.BotCeiling("MES") == 20 && ChartBridgeAgents.BotCeiling("YM") == 0
              && ChartBridgeAgent.DefaultQty("NQ") == 2 && ChartBridgeAgent.DefaultQty("MNQ") == 20,
              "the personal bot's ceiling and an agent's default size stay minis 2, micros 20");
        { ChartBridgeAgent.Rules r16 = new ChartBridgeAgent.Rules(); r16.FlatAt = 16 * 60; r16.EntryUntil = 15 * 60 + 50; Check(ChartBridgeAgent.RulesProblem(r16) == null, "flatAt 16:00 is allowed (0.8.0, the builds' cutoff)"); }
        // a rules file over the ceiling cannot be understood: stands down, never written over
        Corrupt(file, "# made-up\n# test\nroots\tMNQ\nmaxQty.MNQ\t41\n");   // 0.8.0: 41, over the ceiling of 40 (25 before)
    }

    // ------------------------------------------------------------ files that cannot be read: stand down, never written over
    // A restart of ChartBridge is a new process: what the agents keep in memory alone is gone (the review of 88's second look,
    // D1: the shared latch of the day's profit stop was kept by the old harness restart and so passed falsely)
    static void Restart()
    {
        ChartBridgeAgents.ForgetDayReachedForCheck();
        ChartBridgeAgents.Stop();
        ChartBridgeAgents.Start(false);
        ac = new ChartBridgeClient(null, -100);
        ac.Tap = s => { lock (agentOut) agentOut.Add(s); };
        M.Attach(ac);
        A("{\"type\":\"agentHello\",\"name\":\"Manrae\",\"build\":\"sample-build-1\"}");
    }

    static void FilesUnreadable()
    {
        string rules = Path.Combine(Dir, "agent-manrae-rules.txt");
        string before = FileText("agent-manrae-rules.txt");
        Restart();
        Check(Last(agentOut, "welcome").Contains("\"mode\":\"shadow\""), "every start puts the agent in shadow (auto never survives a restart)");
        Check(Last(agentOut, "agentState").Contains("\"standDown\":\"agent-manrae-rules.txt: maxQty for MNQ must be from 1 to 40 (the hard ceiling): no new entries"), "a rules file over the ceiling (0.8.0: 40): stands down: " + Last(agentOut, "agentState"));
        Mode("manrae", "auto");
        Last2();
        A(Good(NewId()));
        Check(AgentReject().Contains("agent-manrae-rules.txt") && FileText("agent-manrae-rules.txt") == before, "check 2: a plan refused; the file is never written over");
        Corrupt(rules, "# made-up\n# test\nroots\tMNQ\nwhatever\tthing\n");
        Restart();
        Check(Last(agentOut, "agentState").Contains("agent-manrae-rules.txt has a line ChartBridge does not understand"), "a line it does not know: stands down");
        P(Rules("NQ,MNQ", ",\"maxQtyNQ\":2,\"maxQtyMNQ\":20", "09:45", "15:00", "15:55", 1800, 0, 0));
        Check(Last(agentOut, "agentState").Contains("\"standDown\":null") && FileText("agent-manrae-rules.txt").Contains("maxQty.NQ\t2"), "the page sets the rules: written, the agent stands up");
        Gone(rules);
        // the account file
        string acct = Path.Combine(Dir, "agent-manrae-account.txt");
        Corrupt(acct, "# made-up\n# test\naccount\tSim101\naccount\tSIM-D\n");
        Restart();
        Check(Last(agentOut, "agentState").Contains("agent-manrae-account.txt has a line ChartBridge does not understand"), "an account file it cannot understand: stands down");
        Mode("manrae", "auto");
        A(Good(NewId()));
        Check(AgentReject().Contains("agent-manrae-account.txt") && FileText("agent-manrae-account.txt") == "# made-up\n# test\naccount\tSim101\naccount\tSIM-D\n", "a plan refused; the account file never written over");
        File.WriteAllLines(acct, new[] { "# made-up", "# test", "account\tSim101" });   // 0.5.7: back on Sim101 (no file would be None)
        // the day file
        string day = Path.Combine(Dir, "agent-manrae-day.txt");
        string dayWas = FileText("agent-manrae-day.txt");
        Corrupt(day, "# torn\nnonsense\n");
        Restart();
        Mode("manrae", "auto");
        A(Good(NewId()));
        Check(AgentReject().Contains("agent-manrae-day.txt has 1 line ChartBridge could not read (a power cut?): the trades, losses and plan ids from the lines that read are kept") &&
              AgentReject().Contains("no new entries for agent manrae this run: check today's trades in NinjaTrader") && !AgentReject().Contains("delete it"),
              "0.6.3 C3: a day file with a line it cannot read: stands down this run, the alarm no longer says delete it: " + AgentReject());
        Check(FileText("agent-manrae-day.txt.unreadable") == "# torn\nnonsense\n" && FileText("agent-manrae-day.txt").Contains("session\t") && !FileText("agent-manrae-day.txt").Contains("nonsense"),
              "0.6.3 C3: the file as it was is kept (.unreadable), and it is written again from what read");
        File.WriteAllText(day, dayWas);
        Restart();
        Mode("manrae", "auto");
        string st0 = Last(agentOut, "agentState");
        Check(st0.Contains("\"trades\":") && !st0.Contains("\"trades\":0"), "a restart remembers today's trades (agent-manrae-day.txt)");
        A(Good("plan-2"));
        Check(AgentReject().Contains("plan id plan-2 was already used today"), "a restart remembers today's plan ids");
        // 0.6.3 (audit C3): a power cut a moment after an append: a half line and NULs at the end; every line before it is kept
        string tradesNow = Regex.Match(st0, "\"trades\":[0-9]+,\"losses\":[0-9]+").Value;
        File.WriteAllText(day + ".bak", FileText("agent-manrae-day.txt"));   // the last good copy, as the last whole write left it
        string goodBak = FileText("agent-manrae-day.txt.bak");
        File.AppendAllText(day, "plan\tplan-hal\0\0\0\0\0\0\n\0\0\0\0");
        Restart();
        string st1 = Last(agentOut, "agentState");
        Check(tradesNow.Length > 0 && st1.Contains(tradesNow) && st1.Contains("agent-manrae-day.txt has 2 lines ChartBridge could not read") && Logged("agent-manrae-day.txt has 2 lines ChartBridge could not read"),
              "0.6.3 C3: a torn append: today's trades and losses are kept (" + tradesNow + "), never reset; the agent stands down this run, the pages told: " + st1);
        Check(FileText("agent-manrae-day.txt").Contains("plan\tplan-2\n") || FileText("agent-manrae-day.txt").Contains("plan\tplan-2\r\n"), "0.6.3 C3: the plan ids that read are kept (plan-2)");
        Check(FileText("agent-manrae-day.txt").IndexOf('\0') < 0 && !FileText("agent-manrae-day.txt").Contains("plan-hal"), "0.6.3 C3: written again without the torn line");
        Check(FileText("agent-manrae-day.txt.bak") == goodBak,
              "0.6.3 LOW 11: the repair keeps the good .bak (the damaged file never becomes the new .bak)");
        Restart();
        Check(Last(agentOut, "agentState").Contains("\"standDown\":null") && Last(agentOut, "agentState").Contains(tradesNow), "0.6.3 C3: the next start reads it whole and goes on with these counts");
        // a file of zeros (the rename kept, the data lost): its last good copy (.bak) gives the day, said so
        Check(File.Exists(day + ".bak"), "0.6.3 C3: every whole write keeps the copy it replaces (agent-manrae-day.txt.bak)");
        File.WriteAllText(day, new string('\0', 64));
        Restart();
        string st2 = Last(agentOut, "agentState");
        Check(st2.Contains(tradesNow) && st2.Contains("and from its last good copy (agent-manrae-day.txt.bak) are kept"), "0.6.3 C3: a day file of zeros: the counts come from its last good copy: " + st2);
        Restart();
        Check(Last(agentOut, "agentState").Contains("\"standDown\":null"), "0.6.3 C3: and the start after that is clean");
        // 0.6.3 (review MED 2, the review's probe 1): a .bak of another session is never merged into today's day file
        {
            string cur = File.ReadAllText(day);
            string want = Regex.Match(Last(agentOut, "agentState"), "\"trades\":[0-9]+,\"losses\":[0-9]+").Value;
            File.WriteAllText(day + ".bak", "# old\n# old\nsession\t2026-10-07\ntrade\tab000001\t-50\ntrade\tab000002\t-50\ntrade\tab000003\t-50\nstandDown\tmaxLosses 3 reached yesterday\n");
            File.WriteAllText(day, cur + "plan\tplan-x\0\0\0\n");
            Restart();
            string st = Last(agentOut, "agentState");
            Check(st.Contains(want) && !st.Contains("maxLosses 3 reached yesterday") && !FileText("agent-manrae-day.txt").Contains("ab000001"),
                  "0.6.3 MED 2: a torn day file with yesterday's .bak: today's counts only (" + want + "), yesterday's trades and stand-down not merged: " + st);
            // the session line itself is the damaged one: a .bak of today is used, one of another day is not
            string noSession = string.Join("\n", cur.Split('\n').Where(x => !x.StartsWith("session\t"))) + "\n\0\0\0\n";
            File.WriteAllText(day + ".bak", "# old\n# old\nsession\t2026-10-07\ntrade\tab000009\t-50\n");
            File.WriteAllText(day, noSession);
            Restart();
            Check(Last(agentOut, "agentState").Contains(want) && !FileText("agent-manrae-day.txt").Contains("ab000009"), "0.6.3 MED 2: no session line and another day's .bak: today's lines only");
            File.WriteAllText(day + ".bak", "# old\n# old\nsession\t2026-10-08\ntrade\tab00000a\t-50\n");
            File.WriteAllText(day, noSession);
            Restart();
            Check(FileText("agent-manrae-day.txt").Contains("ab00000a") && FileText("agent-manrae-day.txt").Contains("session\t2026-10-08"), "0.6.3 MED 2: no session line and today's .bak: its lines fill in");
            File.WriteAllText(day, cur); try { Gone(day + ".bak"); } catch (Exception) { }
            Restart();
        }
        // 0.6.3 (review MED 5): a replace cut off: the day file missing with a copy beside it
        {
            string cur = File.ReadAllText(day);
            string want = Regex.Match(Last(agentOut, "agentState"), "\"trades\":[0-9]+,\"losses\":[0-9]+").Value;
            File.WriteAllText(day + ".bak", cur); File.Delete(day);
            Restart();
            Check(Last(agentOut, "agentState").Contains(want) && Last(agentOut, "agentState").Contains("\"standDown\":null") && File.Exists(day) &&
                  Logged("agent-manrae-day.txt is missing (a save cut off?): ChartBridge uses agent-manrae-day.txt.bak (today's session"),
                  "0.6.3 MED 5: the day file missing, today's .bak beside it: its counts used (" + want + "), said, and the file written again");
            File.WriteAllText(day + ".tmp", "# old\n# old\nsession\t2026-10-07\ntrade\tab00000b\t-50\n"); Gone(day + ".bak"); File.Delete(day);
            Restart();
            Check(!FileText("agent-manrae-day.txt").Contains("ab00000b") && !Last(agentOut, "agentState").Contains(want), "0.6.3 MED 5: a leftover .tmp of another session is ignored (a new day)");
            File.WriteAllText(day, cur); Gone(day + ".tmp"); Gone(day + ".bak");
            Restart();
            // the account file missing with a .bak: stood down with the alarm (MED 3), not "no file is None" on its own
            string af = Path.Combine(Dir, "agent-manrae-account.txt");
            string was = File.ReadAllText(af);
            File.WriteAllText(af + ".bak", was); File.Delete(af);
            Restart();
            Check(Last(agentOut, "agentState").Contains("agent-manrae-account.txt is missing (a save cut off?) but agent-manrae-account.txt.bak is there and names account ") &&
                  Logged("ALERT: agent-manrae-account.txt is missing (a save cut off?)"), "0.6.3 MED 5: the account file missing with its .bak: stood down with the alarm, never None or the copy on its own");
            Check(Logged("to start with no file, delete agent-manrae-account.txt.bak (and agent-manrae-account.txt.tmp) and restart ChartBridge; choosing on the Agent tab clears this too (it writes agent-manrae-account.txt again)"),
                  "0.6.3 LOW E: the alarm names the exact files to delete, and that choosing on the Agent tab clears it");
            P(AccountMsg("manrae", "Sim101"));
            Check(Last(agentOut, "agentState").Contains("\"standDown\":null") && File.Exists(af), "0.6.3 LOW E: choosing on the Agent tab clears it: " + PageReject());
            File.WriteAllText(af, was); Gone(af + ".bak");
            Restart();
        }
        // 0.6.3 (review MED 3): a rules file read but not understood, with a good copy: never used on its own; the agent stands down
        // as in 0.6.2 and the alarm says what the copy holds and how to use it
        P(Rules("NQ,MNQ", ",\"maxQtyNQ\":2,\"maxQtyMNQ\":20", "09:45", "15:00", "15:55", 1800, 0, 0));
        P(Rules("NQ,MNQ", ",\"maxQtyNQ\":1,\"maxQtyMNQ\":20", "09:45", "15:00", "15:55", 1800, 0, 0));
        File.WriteAllText(rules, new string('\0', 40));
        Restart();
        Check(Last(agentOut, "agentState").Contains("\"standDown\":\"agent-manrae-rules.txt has a line ChartBridge does not understand") &&
              Logged("ALERT: agent-manrae-rules.txt has a line ChartBridge does not understand (its last good copy, agent-manrae-rules.txt.bak, has roots NQ, MNQ, entries 09:45 to 15:00, flat at 15:55, maxTrades none, maxLosses none: set those rules again on the Agent tab, or copy agent-manrae-rules.txt.bak over agent-manrae-rules.txt and restart ChartBridge)"),
              "0.6.3 MED 3: a rules file of zeros: stands down (as 0.6.2), the .bak is not applied; the alarm says what it holds and how to use it");
        P(Rules("NQ,MNQ", ",\"maxQtyNQ\":2,\"maxQtyMNQ\":20", "09:45", "15:00", "15:55", 1800, 0, 0));
        Check(Last(agentOut, "agentState").Contains("\"standDown\":null"), "0.6.3 MED 3: set again on the Agent tab: it stands up");
        // the review's probe 2: a damaged account file with an older account in its .bak
        {
            string af = Path.Combine(Dir, "agent-manrae-account.txt");
            string was = File.ReadAllText(af);
            File.WriteAllText(af + ".bak", "# old\n# old\naccount\tSIM-D\n");
            File.WriteAllText(af, "# made-up\n# test\naccount\tSim101\nbroken line\n");
            Restart();
            Check(M.Account == "-" && Last(agentOut, "agentState").Contains("agent-manrae-account.txt has a line ChartBridge does not understand (its last good copy, agent-manrae-account.txt.bak, names account SIM-D: choose it again on the Agent tab") &&
                  Logged("ALERT: agent-manrae-account.txt has a line ChartBridge does not understand (its last good copy"),
                  "0.6.3 MED 3: a damaged account file: no account and stood down (as 0.6.2), never the older SIM-D on its own; the alarm names it");
            File.WriteAllText(af, was); try { Gone(af + ".bak"); } catch (Exception) { }
            Restart();
        }
        Gone(rules); Gone(rules + ".bak");
        // 0.6.3 (audit C4): a file held open at NinjaTrader's start (an IOException) is read again, the alarm only after a minute
        Func<string, string> faultWas = ChartBridgeAccounts.ReadFault;
        try
        {
            string held = "agent-manrae-day.txt";
            ChartBridgeAccounts.ReadFault = n => n == held || n == "agent-manrae-account.txt" ? "The process cannot access the file because it is being used by another process" : null;
            int l0 = LogCount();
            Restart();
            Mode("manrae", "auto");
            A(Good(NewId()));
            Check(AgentReject().Contains("could not be read yet (The process cannot access the file") && AgentReject().Contains("until it is read (ChartBridge tries again; exits always work)") &&
                  !Logged("ALERT: agent-manrae-day.txt could not be read"), "0.6.3 C4: a day and account file held open at the start: not read yet, no entries meanwhile, no alarm yet: " + AgentReject());
            Check(Logged("agent channel ON for manrae: it may connect at ws://localhost:8765/agent/manrae (account - (None), starting in shadow)") && !Logged("(account - (LIVE)"),
                  "0.6.3: an agent on None (its account file not read yet) starts as \"account - (None)\", never LIVE");
            Advance(30000);
            Check(Last(agentOut, "agentState").Contains("could not be read yet") && !Logged("could not be read for a minute"), "0.6.3 C4: still held after 30 s: tried again, no alarm yet");
            Advance(31000);
            Check(Logged("ALERT: agent-manrae-day.txt could not be read for a minute (The process cannot access") && Logged("ChartBridge keeps trying; exits always work"), "0.6.3 C4: held for a minute: now the alarm, and ChartBridge keeps trying");
            // 0.6.3 (review LOW 6): a trade booked in memory while the day file is held is merged into the read that follows
            Dictionary<string, double> tr = (Dictionary<string, double>)typeof(ChartBridgeAgent).GetField("Trades", BindingFlags.NonPublic | BindingFlags.Instance).GetValue(M);
            string tag = "feed1234";
            lock (tr) tr[tag] = -12;   // a carried trade that ended while the file was held
            held = null;   // the day file freed; the account file still held
            Advance(6000);
            string st = Last(agentOut, "agentState");
            Check(st.Contains("agent-manrae-account.txt could not be read yet") && Logged("agent-manrae-day.txt could be read now"), "0.6.3 C4: the day file freed: read, the account file is still waited for: " + st);
            Check(FileText("agent-manrae-day.txt").Contains("trade\t" + tag + "\t-12") && Logged("agent-manrae-day.txt read after a wait: 1 record(s) made meanwhile kept and saved"),
                  "0.6.3 LOW 6: a trade booked while the day file was held is kept when it is read, and saved");
            lock (tr) tr.Remove(tag);
            File.WriteAllText(Path.Combine(Dir, "agent-manrae-day.txt"), FileText("agent-manrae-day.txt").Replace("trade\t" + tag + "\t-12\n", "").Replace("trade\t" + tag + "\t-12\r\n", ""));
            ChartBridgeAccounts.ReadFault = null;
            Advance(6000);
            st = Last(agentOut, "agentState");
            Check(st.Contains("\"standDown\":null") && st.Contains(tradesNow), "0.6.3 C4: both read: the stand-down is gone by itself, today's counts as before: " + st);
            Mode("manrae", "auto");
            int r0 = N(agentOut);
            A(Good(NewId()));
            Check(!Any(agentOut, r0, "could not be read"), "0.6.3 C4: entries go on once read");
            // 0.6.3 (review LOW 7): the account chosen on the page while its file is held is never switched by the read that follows
            {
                string af = Path.Combine(Dir, "agent-manrae-account.txt");
                string was = File.ReadAllText(af);
                ChartBridgeAccounts.ReadFault = n => n == "agent-manrae-account.txt" ? "held" : null;
                Restart();
                Check(M.Account == "-" && Last(agentOut, "agentState").Contains("agent-manrae-account.txt could not be read yet (held)"), "0.6.3 LOW 7: the account file held at the start: None and stood down meanwhile");
                P(AccountMsg("manrae", "SIM-C"));
                Check(M.Account == "SIM-C", "0.6.3 LOW 7: Anthony chooses SIM-C on the page meanwhile: " + PageReject());
                File.WriteAllText(af, "# made-up\n# test\naccount\tSIM-D\n");   // what the held read would now find (another account)
                ChartBridgeAccounts.ReadFault = null;
                Advance(6000);
                Check(M.Account == "SIM-C" && Logged("agent-manrae-account.txt: the account chosen on the page meanwhile (SIM-C) stands; the file is not read again") &&
                      Logged("ALERT: agent manrae: agent-manrae-account.txt could be read now and does not name SIM-C, which was chosen on the page while it was held: SIM-C stands"),
                      "0.6.3 LOW 7: the read after it never switches the account chosen on the page (still SIM-C, said)");
                File.WriteAllText(af, was);
                Restart();
            }
            // agent-standdowns.txt held at the start: prop entries refused meanwhile, read again on the check
            string sdf = Path.Combine(Dir, "agent-standdowns.txt");
            bool hadSd = File.Exists(sdf);
            if (!hadSd) File.WriteAllText(sdf, "# made-up\n# test\n");
            ChartBridgeAccounts.ReadFault = n => n == "agent-standdowns.txt" ? "locked" : null;
            Restart();
            Check(ChartBridgeAgents.StandDownsBroken() != null && ChartBridgeAgents.StandDownsBroken().Contains("agent-standdowns.txt could not be read yet (locked)") && !Logged("ALERT: agent-standdowns.txt could not be read yet"),
                  "0.6.3 C4: agent-standdowns.txt held at the start: not read yet (prop entries refused meanwhile), no alarm yet");
            ChartBridgeAccounts.ReadFault = null;
            Advance(1000);
            Check(ChartBridgeAgents.StandDownsBroken() == null && Logged("agent-standdowns.txt could be read now"), "0.6.3 C4: agent-standdowns.txt freed: read on the next check");
            if (!hadSd) Gone(sdf);
        }
        finally { ChartBridgeAccounts.ReadFault = faultWas; }
        Restart();
    }

    // ------------------------------------------------------------ account exclusivity, every direction
    static string AccountMsg(string agent, string account) { return "{\"type\":\"agentAccount\",\"cid\":\"ac\",\"agent\":\"" + agent + "\",\"account\":\"" + account + "\"}"; }

    static void Exclusivity()
    {
        // another agent's account
        P(AccountMsg("manrae", "SIM-B"));
        Check(PageReject().Contains("SIM-B is agent demob's account: each agent has its own"), "agentAccount: another agent's account refused");
        // not tradable now
        P(AccountMsg("manrae", "SIM-X"));
        Check(PageReject().Contains("SIM-X is not in NinjaTrader"), "agentAccount: an account NinjaTrader does not have");
        ChartBridgeOrders.ReadConfig("tradeAccounts", "Sim101, SIM-B, SIM-C, SIM-D");
        P(AccountMsg("manrae", "EVAL-A"));
        Check(PageReject().Contains("EVAL-A may not trade from the chart"), "agentAccount: an account not tradable now: " + PageReject());
        ChartBridgeOrders.ReadConfig("tradeAccounts", "Sim101, EVAL-A, SIM-B, SIM-C, SIM-D");
        // the new account holds something on its roots
        SetPos(simd, mnq, 1);
        P(AccountMsg("manrae", "SIM-D"));
        Check(PageReject().Contains("SIM-D holds a position or a working order on MNQ"), "agentAccount: the new account holds a position on its roots");
        Settle(simd);
        // the old account holds something
        SetPos(sim, nq, 1);
        P(AccountMsg("manrae", "SIM-D"));
        Check(PageReject().Contains("agent manrae's account Sim101 holds a position or a working order on NQ"), "agentAccount: the old account holds a position on its roots");
        Settle(sim);
        // while it has a proposal
        Mode("manrae", "copilot");
        Last2();
        string id = NewId();
        A(Good(id));
        P(AccountMsg("manrae", "SIM-D"));
        Check(PageReject().Contains("agent manrae has a position, a working entry or a proposal: choose its account when it is flat"), "agentAccount: refused while a proposal is open");
        A("{\"type\":\"withdraw\",\"id\":\"" + id + "\",\"reason\":\"made up\"}");
        Mode("manrae", "auto");
        // EVAL-A, a LIVE account: accepted; welcome says so
        P(AccountKeep("EVAL-A", "auto"));   // a 1.18.1 page names the mode its question showed
        Check(M.Account == "EVAL-A" && Last(agentOut, "welcome").Contains("\"mode\":\"auto\",\"account\":\"EVAL-A\",\"sim\":false") && FileText("agent-manrae-account.txt").Contains("account\tEVAL-A"),
              "agentAccount EVAL-A (LIVE) with keepMode auto: saved in agent-manrae-account.txt, welcome again with sim false; 0.5.2: the agent keeps its mode (auto)");
        Check(FileText("agent-manrae.log").Contains("account EVAL-A (LIVE), was Sim101, set by the page; mode auto kept"), "logged with LIVE and the mode kept");
        Mode("manrae", "shadow");   // as before this change, for the checks that follow
        // the bot: refuses an agent's account; an agent refuses the bot's
        ChartBridgeSwitches.Note("bot", "on");
        ChartBridgeBot.Start(false);
        BotPersonal("EVAL-A");   // release 1 (1.6b): the agent's account made the personal pick, so the agent's rule is the one tried
        P("{\"type\":\"botAccount\",\"cid\":\"b1\",\"account\":\"EVAL-A\"}");
        Check(PageReject().Contains("EVAL-A is agent manrae's account: the bot does not trade it"), "botAccount: an agent's account is refused: " + PageReject());
        BotPersonal(null);
        P(AccountMsg("manrae", "SIM-Z"));
        Check(PageReject().Contains("SIM-Z is the bot's account: an agent never trades it"), "agentAccount: the bot's account is refused");
        ChartBridgeBot.Stop(); ChartBridgeSwitches.Note("bot", "off");
        P(AccountMsg("manrae", "SIM-Z"));
        Check(PageReject().Contains("SIM-Z is the bot's account: an agent never trades it"), "agentAccount: the bot's account is refused with the bot off too (lead's default)");
        ChartBridgeSwitches.Note("bot", "on");
        File.WriteAllLines(Path.Combine(Dir, "bot-account.txt"), new[] { "# made-up", "# test", "account\tSim101" });
        ChartBridgeBot.Start(false);
        // a clash from files (both on Sim101 by default): the agent stands down, the bot is left as it was
        File.WriteAllLines(Path.Combine(Dir, "agent-manrae-account.txt"), new[] { "# made-up", "# test", "account\tSim101" });
        Restart();
        Check(Last(agentOut, "agentState").Contains("\"standDown\":\"Sim101 is also the bot's account: choose an account for agent manrae on the Agent tab"), "an agent on the bot's account (both Sim101 by default) stands down, in plain words: " + Last(agentOut, "agentState"));
        Mode("manrae", "auto");
        Check(PageReject().Contains("auto refused: Sim101 is also the bot's account"), "auto refused while it clashes");
        ChartBridgeBot.Stop(); ChartBridgeSwitches.Note("bot", "off");
        Check(D.AccountConflict() == null, "demob (SIM-B) is not touched by the bot's file");
        File.WriteAllLines(Path.Combine(Dir, "bot-account.txt"), new[] { "# made-up", "# test", "account\tSIM-Z" });
        // the copier: refuses an agent's account as leader or follower (turning one off is allowed); an agent refuses its accounts
        ChartBridgeSwitches.Note("copier", "on");
        ChartBridgeCopier.HarnessManual = true;
        ChartBridgeCopier.Start();
        P("{\"type\":\"copierSet\",\"cid\":\"c1\",\"leader\":\"Sim101\",\"mode\":\"executions\"}");
        Check(PageReject().Contains("Sim101 is agent manrae's account: the copier does not trade it"), "copierSet: an agent's account as the leader is refused: " + PageReject());
        P("{\"type\":\"copierFollower\",\"cid\":\"c2\",\"account\":\"SIM-B\",\"on\":true,\"qty\":1,\"size\":\"micro\",\"lossLimit\":null}");
        Check(PageReject().Contains("SIM-B is agent demob's account: the copier does not trade it"), "copierFollower on: an agent's account is refused");
        P("{\"type\":\"copierFollower\",\"cid\":\"c3\",\"account\":\"SIM-B\",\"on\":false,\"qty\":1,\"size\":\"micro\",\"lossLimit\":null}");
        Check(PageReject().Contains("SIM-B is agent demob's account: the copier does not trade it") && D.AccountConflict() == null, "copierFollower off for an agent's account not listed: refused too (it would list it)");
        P("{\"type\":\"copierSet\",\"cid\":\"c4\",\"leader\":\"EVAL-A\",\"mode\":\"executions\"}");
        P("{\"type\":\"copierFollower\",\"cid\":\"c5\",\"account\":\"SIM-C\",\"on\":true,\"qty\":1,\"size\":\"micro\",\"lossLimit\":null}");
        P("{\"type\":\"copierFollower\",\"cid\":\"c6\",\"account\":\"SIM-D\",\"on\":false,\"qty\":1,\"size\":\"micro\",\"lossLimit\":null}");
        P(AccountMsg("manrae", "EVAL-A"));
        Check(PageReject().Contains("EVAL-A is the copier's leader: an agent never trades it"), "agentAccount: the copier's leader is refused");
        P(AccountMsg("manrae", "SIM-C"));
        Check(PageReject().Contains("SIM-C is a copier follower: an agent never trades it"), "agentAccount: a follower that is on is refused");
        P(AccountMsg("manrae", "SIM-D"));
        Check(PageReject().Contains("SIM-D is a copier follower: an agent never trades it"), "agentAccount: a follower that is off is refused too");
        P(AccountMsg("manrae", "SIM-B"));
        Check(PageReject().Contains("SIM-B is agent demob's account"), "agentAccount: demob's account refused");
        ChartBridgeCopier.Stop(); ChartBridgeSwitches.Note("copier", "off");
        P(AccountMsg("manrae", "SIM-C"));
        Check(PageReject().Contains("SIM-C is a copier follower: an agent never trades it"), "agentAccount: a follower is refused with the copier off too (copier.txt; lead's default)");
        ChartBridgeSwitches.Note("copier", "on");
        ChartBridgeCopier.Start();
        // demob takes a free account; manrae moves to SIM-B? no: back to Sim101 (the bot is off now)
        P(AccountMsg("manrae", "Sim101"));
        Mode("manrae", "auto");
        Check(M.Account == "Sim101" && Last(agentOut, "agentState").Contains("\"standDown\":null") && Last(agentOut, "agentState").Contains("\"mode\":\"auto\""), "with the bot off, Sim101 is manrae's: it stands up");
    }

    // ------------------------------------------------------------ the owner lock against the bot and another agent (one choke point)
    static void OwnerLockBotAndAgent()
    {
        Mode("manrae", "auto");
        string id = NewId();
        Order e = PlacedNow(id, Good(id));
        Fill(e, 1, 24999);
        Check(ChartBridgeAgents.OwnerAgent("Sim101", "MNQ") == "manrae", "manrae owns Sim101 MNQ");
        // release 1 (1.6c, the R12 review F6): Cut half on an agent's pair is refused, nothing sent (its stop and target are the agent's)
        int cutCalls = sim.Calls.Count;
        P("{\"type\":\"cutHalf\",\"cid\":\"ch-ag\",\"account\":\"Sim101\",\"root\":\"MNQ\",\"position\":1}");
        Check(Rejected("ch-ag") && PageReject().Contains("belongs to agent manrae (its stop and target are the agent's)") && sim.Calls.Count == cutCalls,
              "Cut half on the agent's pair: refused, nothing sent: " + PageReject());
        // the bot on Sim101 (a clash from files): its entry there is refused at PlaceOrderLocked
        ChartBridgeSwitches.Note("bot", "on");
        ChartBridgeBot.Start(false);
        Order placed;
        int calls = sim.Calls.Count;
        string why = ChartBridgeOrders.PlaceBotEntry("{\"type\":\"order\",\"account\":\"Sim101\",\"root\":\"MNQ\",\"side\":\"buy\",\"kind\":\"market\",\"qty\":1,\"bracket\":{\"stop\":8,\"target\":16}}", out placed);
        Check(why != null && why.Contains("Sim101 MNQ belongs to agent manrae until it is flat") && placed == null && sim.Calls.Count == calls, "owner lock: a bot entry on the agent's pair is refused: " + why);
        ChartBridgeBot.Stop(); ChartBridgeSwitches.Note("bot", "off");
        // another agent: demob is refused on manrae's pair (its own account only, and the lock)
        why = ChartBridgeAgents.EntryCheck("agent:demob", sim, "MNQ");
        Check(why != null && why.Contains("agent demob trades its own account SIM-B only"), "another agent never enters on manrae's account: " + why);
        why = ChartBridgeOrders.PlaceAgentEntry("demob", "{\"type\":\"order\",\"account\":\"Sim101\",\"root\":\"MNQ\",\"side\":\"buy\",\"kind\":\"limit\",\"qty\":1,\"price\":24999,\"bracket\":{\"stop\":8,\"target\":16}}", out placed);
        Check(why != null && placed == null && sim.Calls.Count == calls, "and its order path refuses it: " + why);
        why = ChartBridgeAgents.EntryCheck("page", sim, "MNQ");
        Check(why != null && why.Contains("belongs to agent manrae"), "EntryCheck for the page: refused");
        Check(ChartBridgeAgents.EntryCheck("page", sim, "NQ") == null && ChartBridgeAgents.EntryCheck("bot", simb, "MNQ") == null, "other roots and accounts are free");
        Close(sim, mnq, 24999);
        Check(ChartBridgeAgents.OwnerAgent("Sim101", "MNQ") == null, "flat by both readings, no entry: no owner");
    }

    // ------------------------------------------------------------ two agents at once, separate state
    static void TwoAgents()
    {
        dc = new ChartBridgeClient(null, -101);
        dc.Tap = s => { lock (demobOut) demobOut.Add(s); };
        Check(D.Attach(dc), "demob attaches while manrae is connected");
        B("{\"type\":\"agentHello\",\"name\":\"Demo B\",\"build\":\"sample-b\"}");
        Check(Last(demobOut, "welcome").Contains("\"agent\":\"demob\"") && Last(demobOut, "welcome").Contains("\"account\":\"SIM-B\""), "demob's welcome: its id, its account");
        P("{\"type\":\"agentMode\",\"cid\":\"d\",\"agent\":\"demob\",\"mode\":\"auto\"}");
        Check(D.DiagJson().Contains("\"mode\":\"auto\"") && M.DiagJson().Contains("\"mode\":\"auto\""), "modes are per agent");
        Mode("manrae", "shadow");
        Check(D.DiagJson().Contains("\"mode\":\"auto\"") && M.DiagJson().Contains("\"mode\":\"shadow\""), "changing manrae's mode leaves demob's");
        Last2();
        int calls = simb.Calls.Count, mcalls = sim.Calls.Count;
        B(Good("plan-1"));
        Order e = Entry(simb);
        Check(e != null && Regex.IsMatch(e.Name, "^CB#[0-9a-f]{8} ag:demob s8 t16$") && simb.Calls.Count == calls + 1 && sim.Calls.Count == mcalls, "demob places on its own account SIM-B (a plan id manrae used is new for demob)");
        A(Good(NewId()));
        Check(sim.Calls.Count == mcalls && Last(page, "agentPlan").Contains("\"agent\":\"manrae\"") && Last(page, "agentPlan").Contains("\"result\":\"shadow\""), "manrae in shadow places nothing at the same moment");
        Check(ChartBridgeAgents.OwnerAgent("SIM-B", "MNQ") == "demob" && ChartBridgeAgents.OwnerAgent("Sim101", "MNQ") == null, "each owns only its own pair");
        Check(Last(demobOut, "agentState").Contains("\"owns\":true") && !Any(agentOut, N(agentOut) - 3, "ag:demob"), "demob's orders go to demob only");
        // demob goes silent; manrae keeps beating
        for (int i = 0; i < 4; i++) { clock += 1500; M.OnMessage(ac, "{\"type\":\"beat\"}"); Tick(); }
        Check(D.DiagJson().Contains("\"connected\":false") && M.DiagJson().Contains("\"connected\":true") && e.OrderState == OrderState.Cancelled, "demob's heartbeat is its own: it is lost (entry cancelled), manrae is not");
        int pl = Count(page, "agentNote");
        A("{\"type\":\"note\",\"kind\":\"lesson\",\"text\":\"Sample lesson (made up)\"}");
        Check(Last(page, "agentNote").Contains("\"agent\":\"manrae\"") && Count(page, "agentNote") == pl + 1, "notes carry their agent");
        Check(ChartBridgeAgents.DiagJson().StartsWith("{\"manrae\":{\"connected\":true") && ChartBridgeAgents.DiagJson().Contains("\"demob\":{\"connected\":false"), "/diag agents: per id: " + ChartBridgeAgents.DiagJson());
        Mode("manrae", "auto");
        Settle(simb);
    }

    // ------------------------------------------------------------ the day: 18:00 ET
    static void DayRoll()
    {
        string s = Last(page, "agent");
        Check(!s.Contains("\"trades\":0"), "trades today before 18:00");
        Check(ModeNow() == "auto", "F4 setup: manrae in Auto, set this trading day");
        et = new DateTime(2026, 10, 8, 17, 59, 59);
        Advance(500);
        Check(!ManraeAgent().Contains("\"trades\":0,"), "17:59:59: still today");
        // the review of 90 (F4): the clock passed 17:00 ET with no reset run (a PC asleep through the break): Auto ends anyway
        Check(ModeNow() == "shadow" && Any(page, 0, "Agent manrae: the trading day ended (17:00 ET): Auto is off"), "F4: past 17:00 ET with no reset run, the Auto of the earlier trading day is off: " + ModeNow());
        et = new DateTime(2026, 10, 8, 18, 0, 0);
        Advance(500);
        Check(ManraeAgent().Contains("\"trades\":0,\"losses\":0") && ManraeAgent().Contains("\"pnlToday\":0"), "18:00 ET: trades, losses and P&L start over");
        Check(FileText("agent-manrae-day.txt").Contains("session\t2026-10-09"), "the day file says the new session");
        et = new DateTime(2026, 10, 9, 10, 0, 0);
        Mode("manrae", "auto");   // Anthony sets Auto again for the new trading day
        Last2();
        A(Good("plan-2"));
        Check(Answer().Contains("\"id\":\"plan-2\",\"answer\":\"placed\"") && Entry(sim) != null && IsLive(Entry(sim)), "a plan id from yesterday is new today");
        Settle(sim);
    }

    // ------------------------------------------------------------ fills to The Desk carry "by" when ChartBridge knows the source
    static string DeskFill(string account, Instrument inst, string orderId)
    {
        MethodInfo m = typeof(ChartBridgeServer).GetMethods(PS).First(x => x.Name == "DeskFillJson" && x.GetParameters().Length == 8);
        return (string)m.Invoke(null, new object[] { account, inst, MarketPosition.Long, 1, 25000.0, DateTime.Now, "E1", orderId });
    }

    static void FillsBy()
    {
        Last2();
        string id = NewId();
        Order e = PlacedNow(id, Good(id));
        Fill(e, 1, 24999);
        Order stop = Legs(sim, e).First(o => o.OrderType == OrderType.StopMarket);
        stop.OrderId = "NTS" + Guid.NewGuid().ToString("N").Substring(0, 6);
        string d1 = DeskFill("Sim101", mnq, e.OrderId), d2 = DeskFill("Sim101", mnq, stop.OrderId);
        Check(d1.EndsWith(",\"order_id\":\"" + e.OrderId + "\",\"by\":\"agent:manrae\"}") && d2.EndsWith(",\"by\":\"agent:manrae\"}"), "a fill of an agent's entry and of its stop: by agent:manrae: " + d1);
        Order pageOrder = sim.CreateOrder(nq, OrderAction.Buy, OrderType.Market, OrderEntry.Manual, TimeInForce.Day, 1, 0, 0, "", "CB#12345678 s8 t16", NinjaTrader.Core.Globals.MaxDate, null);
        pageOrder.OrderId = "NTP1"; lock (sim.Orders) sim.Orders.Add(pageOrder);
        Order botOrder = sim.CreateOrder(nq, OrderAction.Buy, OrderType.Market, OrderEntry.Manual, TimeInForce.Day, 1, 0, 0, "", "CB#22345678 bot s8 t16", NinjaTrader.Core.Globals.MaxDate, null);
        botOrder.OrderId = "NTB1"; lock (sim.Orders) sim.Orders.Add(botOrder);
        Order copyOrder = simc.CreateOrder(mnq, OrderAction.Buy, OrderType.Market, OrderEntry.Manual, TimeInForce.Day, 1, 0, 0, "", "CB#32345678 copy 12345678", NinjaTrader.Core.Globals.MaxDate, null);
        copyOrder.OrderId = "NTC1"; lock (simc.Orders) simc.Orders.Add(copyOrder);
        string dp = DeskFill("Sim101", nq, "NTP1"), dn = DeskFill("Sim101", nq, "NOPE");
        Check(dp == "{\"source\":\"nt8\",\"account\":\"Sim101\",\"instrument\":\"NQ 12-26\",\"root\":\"NQ\",\"side\":\"buy\",\"qty\":1,\"price\":25000,\"time_utc_ms\":" + dp.Split(new[] { "\"time_utc_ms\":" }, StringSplitOptions.None)[1].Split(',')[0] + ",\"exec_id\":\"E1\",\"order_id\":\"NTP1\",\"by\":\"page\"}" && !dn.Contains("\"by\""),
              "the page's fill: by page (0.7.2, Anthony 2026-12-04); an unknown order: no by; the rest exactly as before: " + dp);
        Check(DeskFill("Sim101", nq, "NTB1").EndsWith(",\"by\":\"bot\"}") && DeskFill("SIM-C", mnq, "NTC1").EndsWith(",\"by\":\"copier\"}"), "a bot fill: by bot; a copier fill: by copier");
        Check(!Last(page, "exec").Contains("\"by\""), "the page's exec message is unchanged (no by)");
        pageOrder.OrderState = OrderState.Cancelled; botOrder.OrderState = OrderState.Cancelled; copyOrder.OrderState = OrderState.Cancelled;
        Close(sim, mnq, 24999);
    }

    // ------------------------------------------------------------ subscribe: answered as a page's; ticks
    static void SubscribeAndTicks()
    {
        int made;
        lock (NinjaTrader.Data.BarsRequest.Made) made = NinjaTrader.Data.BarsRequest.Made.Count;
        A("{\"type\":\"subscribe\",\"root\":\"MNQ\",\"days\":1,\"tickHours\":0}");
        int now;
        lock (NinjaTrader.Data.BarsRequest.Made) now = NinjaTrader.Data.BarsRequest.Made.Count;
        Check(now > made && ac.Root == "MNQ" && !ac.Ready && ChartBridgeAgents.Subscribed().Contains(ac), "subscribe: a page's load starts for the agent (history, ticks, ready)");
        int ticks = Count(agentOut, "tick");
        ChartBridgeAgents.OnTick("MNQ", "{\"type\":\"tick\",\"root\":\"MNQ\",\"p\":25001,\"v\":1}");
        ChartBridgeAgents.OnTick("NQ", "{\"type\":\"tick\",\"root\":\"NQ\",\"p\":25001,\"v\":1}");
        Check(Count(agentOut, "tick") == ticks + 1 && Last(agentOut, "tick").Contains("\"root\":\"NQ\""), "its subscribed root's trades come through the seam (as a page's); every other root's straight");
        A("{\"type\":\"subscribe\",\"root\":\"ZZ\"}");
        Check(AgentReject().Contains("ZZ is not served by ChartBridge"), "subscribe to a root not served: refused");
        A("{\"type\":\"subscribe\",\"root\":\"MNQ\",\"days\":\"5\"}");
        Check(AgentReject().Contains("whole numbers"), "subscribe: strict values");
        ac.Root = null;
    }

    // ------------------------------------------------------------ a page that signs in later: strips, open proposals, notes, plans
    static void Replay()
    {
        for (int i = 0; i < 205; i++) A("{\"type\":\"note\",\"kind\":\"look\",\"text\":\"look " + i + "\"}");
        for (int i = 0; i < 55; i++) A("{\"type\":\"skip\",\"id\":\"k" + i + "\",\"reason\":\"made up\"}");
        clock += 1100;
        Mode("manrae", "copilot");
        string id = NewId();
        Last2();
        A(Good(id));
        List<string> got = new List<string>();
        ChartBridgeClient late = new ChartBridgeClient(null, 602) { Origin = "http://localhost:8765" };
        late.Tap = s => { lock (got) got.Add(s); };
        Clients()[602] = late;
        OnClient(late, "{\"type\":\"auth\",\"token\":\"" + token + "\"}");
        Check(!got.Any(x => x.StartsWith("{\"type\":\"agent")), "a v2 page (no client message) gets no agent message");
        OnClient(late, "{\"type\":\"client\",\"v\":3}");
        int notes = got.Count(x => x.StartsWith("{\"type\":\"agentNote\"")), plans = got.Count(x => x.StartsWith("{\"type\":\"agentPlan\""));
        Check(got.Any(x => x.StartsWith("{\"type\":\"agent\",\"agent\":\"manrae\"")) && got.Any(x => x.StartsWith("{\"type\":\"agent\",\"agent\":\"demob\"")), "sign-in: every agent's strip");
        Check(got.Any(x => x.StartsWith("{\"type\":\"agentProposal\"") && x.Contains("\"id\":\"" + id + "\"") && x.Contains("\"state\":\"open\"")), "sign-in: the open proposals");
        Check(notes >= 200 && got.Count(x => x.StartsWith("{\"type\":\"agentNote\"") && x.Contains("\"agent\":\"manrae\"")) == 200 && got.Any(x => x.Contains("\"look 204\"")) && !got.Any(x => x.Contains("\"look 4\"")),
              "sign-in: the last 200 notes of each agent (" + notes + ")");
        Check(got.Count(x => x.StartsWith("{\"type\":\"agentPlan\"") && x.Contains("\"agent\":\"manrae\"")) == 50, "sign-in: the last 50 plans of each agent (" + plans + ")");
        ChartBridgeClient gone;
        Clients().TryRemove(602, out gone);
        // the page's gates for agent messages
        ChartBridgeClient v2 = new ChartBridgeClient(null, 603) { Origin = "http://localhost:8765" };
        List<string> v2got = new List<string>();
        v2.Tap = s => { lock (v2got) v2got.Add(s); };
        OnClient(v2, "{\"type\":\"agentKill\",\"cid\":\"x\",\"agent\":\"manrae\",\"on\":true}");
        Check(Last(v2got, "reject").Contains("this connection may not trade"), "agent page messages need the signed-in own page");
        OnClient(v2, "{\"type\":\"auth\",\"token\":\"" + token + "\"}");
        OnClient(v2, "{\"type\":\"agentKill\",\"cid\":\"x\",\"agent\":\"manrae\",\"on\":true}");
        Check(Last(v2got, "reject").Contains("agent messages are protocol v3"), "and a v3 page");
        P("{\"type\":\"agentKill\",\"cid\":\"x\",\"agent\":\"nobody\",\"on\":true}");
        Check(PageReject().Contains("there is no agent nobody"), "an unknown agent: refused");
        P("{\"type\":\"agentNope\",\"cid\":\"x\",\"agent\":\"manrae\"}");
        Check(PageReject().Contains("unknown message type agentNope"), "an unknown agent message: refused");
        P("{\"type\":\"agentKill\",\"cid\":\"x\",\"agent\":\"manrae\",\"on\":true,\"extra\":1}");
        Check(PageReject().Contains("unknown key \\\"extra\\\" in agentKill"), "strict keys from the page");
        for (int i = 0; i < 11; i++) OnClient(pc, "{\"type\":\"agentMode\",\"cid\":\"r" + i + "\",\"agent\":\"manrae\",\"mode\":\"copilot\"}");
        Check(PageReject().Contains("too many order actions"), "gate 7: 10 a second from the page");
        lock (pc.Actions) pc.Actions.Clear();
        A("{\"type\":\"withdraw\",\"id\":\"" + id + "\",\"reason\":\"made up\"}");
        Mode("manrae", "auto");
    }

    // ------------------------------------------------------------ recovery by name after a restart; the expiry survives
    static void Recovery()
    {
        Last2();
        string id = NewId();
        Order e = PlacedNow(id, Plan(id, "MNQ", "buy", "limit", "24999", 1, 8, 16, 600));
        if (e == null) { Check(false, "recovery: an entry was placed: " + AgentReject()); return; }
        // ChartBridge restarts (a recompile): every memory goes; the names and the files stay
        ChartBridgeOrders.Clear();
        ChartBridgeOrders.LoadPlansNow();
        foreach (Account x in Account.All) ChartBridgeOrders.SeedNoted(x);   // as WatchAccounts does at a real start
        Restart();
        Check(ChartBridgeAgents.AgentOf(e) == "manrae", "after a restart the entry is known as manrae's by its name");
        Fill(e, 1, 24999);   // it fills before the first pass after the restart
        List<Order> legs = Legs(sim, e);
        Check(legs.Count == 2 && legs.Any(o => o.StopPrice == 24997) && legs.Any(o => o.LimitPrice == 25003) && ChartBridgeV3.OrderBy(legs[0]).Contains("agent:manrae"),
              "a fill after the restart: its legs from the name's ticks (a v2 entry), by agent:manrae");
        Check(Last(page, "agent").Contains("\"owns\":true") && Last(page, "agent").Contains("\"position\":{\"root\":\"MNQ\""), "the trade is followed after the restart");
        Close(sim, mnq, 25003);
        // a restart puts the agent in shadow, so an entry placed before it is cancelled at the first pass (review A-S7)
        Mode("manrae", "auto");
        id = NewId();
        e = PlacedNow(id, Good(id));
        Restart();
        Advance(500);
        Check(e != null && e.OrderState == OrderState.Cancelled && Logged("agent manrae is in shadow"), "after a restart (shadow) an entry placed before it is cancelled at the first pass: " + (e == null ? AgentReject() : e.OrderState.ToString()));
        // an entry whose expiry is not known after a restart is cancelled at once (auto set again before the first pass)
        Mode("manrae", "auto");
        id = NewId();
        e = PlacedNow(id, Good(id));
        string day = Path.Combine(Dir, "agent-manrae-day.txt");
        File.WriteAllLines(day, File.ReadAllLines(day).Where(l => !l.StartsWith("entry\t")).ToArray());
        Restart();
        Mode("manrae", "auto");
        Advance(500);
        Check(e != null && e.OrderState == OrderState.Cancelled && Logged("its expiry is not known (ChartBridge restarted)"), "an entry with no expiry record after a restart: cancelled at once");
        // no agent connected for 5 s after a start: its unfilled entries are cancelled
        Mode("manrae", "auto");
        id = NewId();
        e = PlacedNow(id, Good(id));
        ChartBridgeAgents.Stop(); ChartBridgeAgents.Start(false);
        Mode("manrae", "auto");   // auto from the page before the first pass, the agent not connected
        Advance(4000);
        Check(e != null && IsLive(e), "4 s after a start with no agent: still working");
        Advance(1500);
        Check(e != null && e.OrderState == OrderState.Cancelled, "5 s after a start with no agent connected: its unfilled entry is cancelled");
        // a resting agent entry recovered by its name alone (planned_brackets.txt gone)
        Restart();
        Mode("manrae", "auto");
        id = NewId();
        e = PlacedNow(id, Plan(id, "MNQ", "buy", "limit", "24999", 1, 6, 12, 600));
        ChartBridgeOrders.Clear();
        Gone(Path.Combine(Dir, "planned_brackets.txt"));
        ChartBridgeOrders.LoadPlansNow();
        Fill(e, 1, 24999);
        legs = Legs(sim, e);
        Check(legs.Count == 2 && legs.Any(o => o.StopPrice == 24997.5) && legs.Any(o => o.LimitPrice == 25002), "no planned_brackets.txt line: the name's ticks (s6 t12), never a guess");
        Close(sim, mnq, 25002);
    }

    // ------------------------------------------------------------ the owner lock against the copier (its Eligible asks the same)
    static void OwnerLockCopier()
    {
        // the copier on (Exclusivity): leader EVAL-A, SIM-C a follower that is on; SIM-D a follower turned on as a control
        P("{\"type\":\"copierFollower\",\"cid\":\"c7\",\"account\":\"SIM-D\",\"on\":true,\"qty\":1,\"size\":\"micro\",\"lossLimit\":null}");
        P("{\"type\":\"copierRearm\",\"cid\":\"c8\"}");
        // demob is made to name SIM-C (a file edit; the page would refuse it): it clashes and stands down, yet it holds a position
        // there from before (its day file's open trade and SIM-C's position): it owns SIM-C MNQ
        File.WriteAllLines(Path.Combine(Dir, "agent-demob-account.txt"), new[] { "# made-up", "# test", "account\tSIM-C" });
        File.WriteAllLines(Path.Combine(Dir, "agent-demob-day.txt"), new[] { "# made-up", "# test", "session\t2026-10-09", "trade\tabcdef12\topen" });
        SetPos(simc, mnq, 1);
        // what is left of demob's trade there: its filled entry and its working stop (by name), as after a restart
        Order de = simc.CreateOrder(mnq, OrderAction.Buy, OrderType.Limit, OrderEntry.Manual, TimeInForce.Day, 1, 24999, 0, "", "CB#abcdef12 ag:demob s8 t16", NinjaTrader.Core.Globals.MaxDate, null);
        de.OrderState = OrderState.Filled; de.Filled = 1; de.AverageFillPrice = 24999;
        Order ds = simc.CreateOrder(mnq, OrderAction.Sell, OrderType.StopMarket, OrderEntry.Manual, TimeInForce.Gtc, 1, 0, 24997, "", "CB#abcdef12 stop f1 q1 p24999", NinjaTrader.Core.Globals.MaxDate, null);
        ds.OrderState = OrderState.Working;
        lock (simc.Orders) { simc.Orders.Add(de); simc.Orders.Add(ds); }
        Restart();
        Check(ChartBridgeAgents.OwnerAgent("SIM-C", "MNQ") == "demob" && D.AccountConflict() != null, "demob owns SIM-C MNQ (its stop protects a position there) and stands down (SIM-C is a follower)");
        int cCalls = simc.Calls.Count, dCalls = simd.Calls.Count;
        Last2();
        P("{\"type\":\"order\",\"cid\":\"L1\",\"account\":\"EVAL-A\",\"root\":\"MNQ\",\"side\":\"buy\",\"kind\":\"market\",\"qty\":1,\"bracket\":{\"stop\":8,\"target\":16}}");
        Order lead;
        lock (eval.Orders) lead = eval.Orders.LastOrDefault(o => IsLive(o) && Regex.IsMatch(o.Name ?? "", "^CB#[0-9a-f]{8} s8 t16$"));
        Check(lead != null, "the leader's entry from the page: " + PageReject());
        if (lead == null) return;
        lead.OrderId = "NTL1"; lead.Filled = 1; lead.AverageFillPrice = 25000; lead.OrderState = OrderState.Filled;
        Update(lead);
        SetPos(eval, mnq, 1);
        Check(simc.Calls.Count == cCalls && !simc.Calls.Any(c => c.Contains(" copy ")), "owner lock: the copier sends nothing to SIM-C, which agent demob owns");
        Check(simd.Calls.Skip(dCalls).Any(c => c.Contains(" copy ")), "the control follower SIM-D got its copy (the copier ran)");
        Check(Logged("belongs to agent demob until it is flat"), "the copier's skip says why");
        Check(ChartBridgeAgents.EntryCheck("copier", simc, "MNQ").Contains("belongs to agent demob"), "EntryCheck for the copier: refused");
        Settle(eval); Settle(simc); Settle(simd);
    }

    // ------------------------------------------------------------ only a CHOSEN account is the agent's (lead's default)
    // An agent on its unchosen default (Sim101, no agent-<id>-account.txt) claims nothing against the bot, the copier or other
    // agents; it trades Sim101 while nothing else uses it, and stands down (its unfilled entry cancelled) the moment something does.
    static void ChosenAccounts()
    {
        // the bot on, on a made-up SIM-Z; manrae with no account file: None (0.5.7, DECISION 2026-10-14e; until 0.5.6 its
        // unchosen default Sim101)
        File.WriteAllLines(Path.Combine(Dir, "bot-account.txt"), new[] { "# made-up", "# test", "account\tSIM-Z" });
        ChartBridgeSwitches.Note("bot", "on");
        ChartBridgeBot.Start(false);
        Gone(Path.Combine(Dir, "agent-manrae-account.txt"));
        Restart();
        SettleAll();
        Check(M.Account == "-" && !M.Chosen && M.AccountConflict() == null && ChartBridgeAgents.AgentOfAccount("Sim101") == null && ChartBridgeAgents.AgentOfAccount("-") == null,
              "0.5.7: manrae with no account file is on None: it claims no account against anyone");
        Check(M.StripJson().Contains("\"account\":null") && M.StripJson().Contains("\"standDown\":\"agent manrae's account is None: no new entries until an account is chosen on the Agent tab\"") &&
              Last(agentOut, "welcome").Contains("\"account\":null"), "0.5.7: None: the page and the agent see account null, and why nothing trades");
        // release 1 (1.6b): the bot trades only the personal account, never Sim: OWN-A, a made-up live account, is that pick here
        NewAccount("OWN-A", Provider.Rithmic);
        ChartBridgeOrders.ReadConfig("tradeAccounts", "Sim101, EVAL-A, SIM-B, SIM-C, SIM-D, OWN-A");
        BotPersonal("OWN-A");
        P("{\"type\":\"botAccount\",\"cid\":\"b2\",\"account\":\"OWN-A\"}");
        Check(!PageReject().Contains("\"cid\":\"b2\"") && ChartBridgeBot.BotAccount == "OWN-A" && M.AccountConflict() == null, "0.5.7: the bot may take OWN-A while the agent is on None: " + PageReject());
        Mode("manrae", "auto");
        int calls = sim.Calls.Count;
        Last2();
        M.OnMessage(ac, Good(NewId()));
        Check(AgentReject().Contains("agent manrae's account is None: no new entries until an account is chosen on the Agent tab") && sim.Calls.Count == calls, "0.5.7: None: check 2 refuses its plans with that reason: " + AgentReject());
        // the bot moves away (to None); the agent CHOOSES OWN-A; then the bot may not have it
        NewAccount("SIM-E", Provider.Simulator);
        ChartBridgeOrders.ReadConfig("tradeAccounts", "Sim101, EVAL-A, SIM-B, SIM-C, SIM-D, SIM-E, OWN-A");
        P("{\"type\":\"botAccount\",\"cid\":\"b3\",\"account\":null}");
        Check(!PageReject().Contains("\"cid\":\"b3\"") && ChartBridgeBot.BotAccount == "-", "the bot moves to None: " + PageReject());
        P(AccountMsg("manrae", "OWN-A"));
        Check(M.Chosen && M.Account == "OWN-A" && FileText("agent-manrae-account.txt").Contains("account\tOWN-A"), "manrae chooses OWN-A on the page: it is its own now");
        P("{\"type\":\"botAccount\",\"cid\":\"b4\",\"account\":\"OWN-A\"}");
        Check(PageReject().Contains("OWN-A is agent manrae's account: the bot does not trade it") && ChartBridgeBot.BotAccount == "-", "then botAccount OWN-A is refused (the agent's, though it is the personal account)");
        BotPersonal(null);
        P(AccountMsg("manrae", "Sim101"));
        Check(M.Chosen && M.Account == "Sim101", "manrae on Sim101 again, for the checks that follow");
        P("{\"type\":\"copierFollower\",\"cid\":\"c9\",\"account\":\"Sim101\",\"on\":true,\"qty\":1,\"size\":\"micro\",\"lossLimit\":null}");
        Check(PageReject().Contains("Sim101 is agent manrae's account: the copier does not trade it"), "and the copier may not take it either");
        // None from the page: account null; saved as account<TAB>-, which a ChartBridge before 0.5.7 reads as an account NinjaTrader
        // does not have (no break: nothing trades there either)
        P("{\"type\":\"agentAccount\",\"cid\":\"an\",\"agent\":\"manrae\",\"account\":null}");
        Check(M.Account == "-" && !M.Chosen && FileText("agent-manrae-account.txt").Contains("account\t-") && Last(agentOut, "welcome").Contains("\"account\":null") && ChartBridgeAgents.AgentOfAccount("Sim101") == null,
              "0.5.7: agentAccount null: None, saved as account<TAB>-, the agent told, Sim101 free again: " + PageReject());
        Restart();
        Check(M.Account == "-" && !M.Chosen && Last(agentOut, "agentState").Contains("\"standDown\":\"agent manrae's account is None"), "0.5.7: a restart keeps None");
        P("{\"type\":\"agentAccount\",\"cid\":\"an\",\"agent\":\"manrae\",\"account\":\"-\"}");
        Check(PageReject().Contains("account must be an account name, or null for None"), "0.5.7: \"-\" is never an account name from the page");
        ChartBridgeBot.Stop(); ChartBridgeSwitches.Note("bot", "off");
        File.WriteAllLines(Path.Combine(Dir, "bot-account.txt"), new[] { "# made-up", "# test", "account\tSIM-Z" });
        // two agents on None clash with nobody; a chosen account is never blocked by an agent on None
        Gone(Path.Combine(Dir, "agent-demob-account.txt"));
        Gone(Path.Combine(Dir, "agent-manrae-account.txt"));
        Restart();
        Check(M.AccountConflict() == null && D.AccountConflict() == null && M.Account == "-" && D.Account == "-", "0.5.7: both on None: no clash (None is nobody's account)");
        File.WriteAllLines(Path.Combine(Dir, "agent-demob-account.txt"), new[] { "# made-up", "# test", "account\tSim101" });
        Restart();
        Check(D.Chosen && !M.Chosen && D.AccountConflict() == null && M.AccountConflict() == null, "0.5.7: demob chose Sim101, manrae on None: neither clashes");
        P("{\"type\":\"copierFollower\",\"cid\":\"c10\",\"account\":\"SIM-D\",\"on\":true,\"qty\":1,\"size\":\"micro\",\"lossLimit\":null}");
        Check(!PageReject().Contains("\"cid\":\"c10\"") && M.AccountConflict() == null, "0.5.7: the copier takes an account while an agent is on None: no clash");
        P("{\"type\":\"copierFollower\",\"cid\":\"c11\",\"account\":\"SIM-D\",\"on\":false,\"qty\":1,\"size\":\"micro\",\"lossLimit\":null}");
        File.WriteAllLines(Path.Combine(Dir, "agent-demob-account.txt"), new[] { "# made-up", "# test", "account\tSIM-B" });
        File.WriteAllLines(Path.Combine(Dir, "agent-manrae-account.txt"), new[] { "# made-up", "# test", "account\tSim101" });
        Restart();
        Settle(sim);
    }

    // ------------------------------------------------------------ the order-path reviews (each check failed on cf97657)
    static Account sime;

    // A clean start for one check: every account flat, manrae's day and rules files gone, manrae on SIM-E (chosen), auto, 10:00.
    static void Fresh()
    {
        Hold = null;
        ChartBridgeAgents.ForgetDayReachedForCheck();
        foreach (Account a in Account.All.ToList()) Settle(a);
        foreach (string f in new[] { "agent-manrae-day.txt", "agent-manrae-rules.txt" }) { try { Gone(Path.Combine(Dir, f)); } catch (Exception) { } }
        File.WriteAllLines(Path.Combine(Dir, "agent-manrae-account.txt"), new[] { "# made-up", "# test", "account\tSIM-E" });
        et = new DateTime(2026, 10, 9, 10, 0, 0);
        Restart();
        Mode("manrae", "auto");
        Last2();
    }

    static Order PlacedOn(Account a, string plan)
    {
        Last2();
        int n;
        lock (a.Orders) n = a.Orders.Count;
        A(plan);
        lock (a.Orders) return a.Orders.Skip(n).FirstOrDefault(x => ChartBridgeAgents.IsEntryName(x.Name));
    }

    // A leg (or any order) fills in full: its partner cancelled, the execution delivered, the position moved, the fills booked.
    static void LegFill(Account a, Order filled, Order other, double price, string oid)
    {
        filled.OrderId = oid; filled.Filled = filled.Quantity; filled.AverageFillPrice = price; filled.OrderState = OrderState.Filled; Update(filled);
        if (other != null && IsLive(other)) { other.OrderState = OrderState.Cancelled; Update(other); }
        int pos = PosOf(a, mnq);
        Deliver(a.Name, mnq, filled.OrderAction == OrderAction.Buy ? MarketPosition.Long : MarketPosition.Short, filled.Quantity, price, oid);
        SetPos(a, mnq, pos + (filled.OrderAction == OrderAction.Buy ? filled.Quantity : -filled.Quantity));
        ((System.Collections.IDictionary)typeof(ChartBridgeOrders).GetField("Moves", PS).GetValue(null)).Clear();
    }

    static void ReviewFixes()
    {
        sime = Account.All.First(x => x.Name == "SIM-E");
        ChartBridgeOrders.ReadConfig("tradeAccounts", "Sim101, EVAL-A, SIM-B, SIM-C, SIM-D, SIM-E");

        // RA1 (A-S1): a cancel the broker does not act on is sent again every 3 s, with a warning; the entry never outlives its window
        Fresh();
        Check(M.Account == "SIM-E" && M.AccountConflict() == null, "review setup: manrae on SIM-E (chosen), auto: " + M.AccountConflict());
        et = new DateTime(2026, 10, 9, 14, 58, 0);
        Order e = PlacedOn(sime, Plan(NewId(), "MNQ", "buy", "limit", "24999", 1, 8, 16, 60));
        Check(e != null, "RA1: placed");
        if (e != null)
        {
            Hold = (kd, o) => kd == "cancel" && o == e;   // the cancel is lost (sent while disconnected, or refused by the broker)
            int warns = Count(page, "status");
            Advance(61000);
            int sent1 = sime.Calls.Count(c => c == "cancel " + e.Name);
            Advance(3500);
            int sent2 = sime.Calls.Count(c => c == "cancel " + e.Name);
            Check(sent1 == 1 && sent2 == 2 && page.Skip(warns).Any(x => x.Contains("was not confirmed in 3 s")), "RA1: a cancel not confirmed is sent again 3 s later, with a warning (" + sent1 + ", " + sent2 + ")");
            et = new DateTime(2026, 10, 9, 15, 30, 0);
            Advance(3500);
            Check(sime.Calls.Count(c => c == "cancel " + e.Name) >= 3, "RA1: and again every 3 s while it works");
            Hold = null;
            Advance(3500);
            Check(e.OrderState == OrderState.Cancelled, "RA1: once the broker acts on it, the entry is gone: nothing of the agent's works after its window");
        }

        // RA2 (A-S3): part filled, the first part closed at its target, then the rest fills and loses: its own trade, counted
        Fresh();
        P(Rules("NQ,MNQ", "", "09:45", "15:00", "15:55", 1800, 0, 1));
        e = PlacedOn(sime, Plan(NewId(), "MNQ", "buy", "limit", "24999", 2, 8, 16, 600));
        Check(e != null, "RA2: placed, qty 2, maxLosses 1");
        if (e != null)
        {
            Fill(e, 1, 24999);
            List<Order> l1 = Legs(sime, e).Where(IsLive).ToList();
            LegFill(sime, l1.First(o => o.OrderType == OrderType.Limit), l1.First(o => o.OrderType == OrderType.StopMarket), 25003, "T1");
            Tick();
            Fill(e, 2, 24999);
            List<Order> l2 = Legs(sime, e).Where(IsLive).ToList();
            if (l2.Count == 2) LegFill(sime, l2.First(o => o.OrderType == OrderType.StopMarket), l2.First(o => o.OrderType == OrderType.Limit), 24997, "S2");
            Advance(1000);
            string s2 = M.StripJson();
            Check(l2.Count == 2 && s2.Contains("\"trades\":2") && s2.Contains("\"losses\":1") && s2.Contains("\"pnlToday\":4") && s2.Contains("\"standDown\":\"1 losing trades today (maxLosses 1)"),
                  "RA2: the rest's fill after the first part closed is its own trade: losses 1, pnlToday 4, maxLosses stands it down: " + s2);
            Check(FileText("agent-manrae-day.txt").Contains("trade\t" + Tag(e) + "-2\t-4") && FileText("agent-manrae-day.txt").Contains("span\t" + Tag(e) + "-2\t1\t1"), "RA2: the day file keeps both trades and which contracts each covered");
            Order next = PlacedOn(sime, Good(NewId()));
            Check(next == null && AgentReject().Contains("losing trades today (maxLosses 1)"), "RA2: the next plan is refused");
            // a restart reads the executions again: nothing is counted twice
            ChartBridgeAgents.Stop(); ChartBridgeAgents.Start(false);
            foreach (string oid in new[] { e.OrderId, "T1", e.OrderId, "S2" }) { }
            Check(M.StripJson().Contains("\"trades\":2") && M.StripJson().Contains("\"losses\":1"), "RA2: after a restart the day file gives the same two trades");
        }

        // RA3 (A-S4, B-S2): a trade left open in the day file never makes the agent own a position it did not place
        Fresh();
        File.WriteAllLines(Path.Combine(Dir, "agent-manrae-day.txt"), new[] { "# made-up", "# test", "session\t2026-10-09", "trade\tabcdef12\topen" });
        Restart();
        Mode("manrae", "auto");
        int st = Count(page, "status");
        Advance(6000);
        Check(page.Skip(st).Any(x => x.Contains("the day file's open trade abcdef12 matches nothing ChartBridge sees") && x.Contains("dropped")), "RA3: a stale open record (nothing of it listed) is dropped with a warning");
        Last2();
        P("{\"type\":\"order\",\"cid\":\"h1\",\"account\":\"SIM-E\",\"root\":\"MNQ\",\"side\":\"buy\",\"kind\":\"market\",\"qty\":1,\"bracket\":{\"stop\":8,\"target\":16}}");
        Order his;
        lock (sime.Orders) his = sime.Orders.LastOrDefault(o => IsLive(o) && Regex.IsMatch(o.Name ?? "", "^CB#[0-9a-f]{8} s8 t16$"));
        Check(his != null, "RA3: Anthony's page entry on the agent's account is accepted: " + PageReject());
        if (his != null)
        {
            his.OrderId = "H1"; his.Filled = 1; his.AverageFillPrice = 25000; his.OrderState = OrderState.Filled; Update(his);
            Deliver("SIM-E", mnq, MarketPosition.Long, 1, 25000, "H1");
            SetPos(sime, mnq, 1);
            Check(ChartBridgeAgents.OwnerAgent("SIM-E", "MNQ") == null, "RA3: his position is never the agent's");
            int c0 = sime.Calls.Count;
            et = new DateTime(2026, 10, 9, 15, 55, 0);
            Advance(3000);
            Check(!sime.Calls.Skip(c0).Any(), "RA3: at 15:55 nothing of his is cancelled or closed: " + string.Join(" | ", sime.Calls.Skip(c0)));
        }
        // the reviewer B form: an open record from an EARLIER session is dropped at the start
        Fresh();
        File.WriteAllLines(Path.Combine(Dir, "agent-manrae-day.txt"), new[] { "# made-up", "# test", "session\t2026-10-08", "trade\tabcdef12\topen" });
        Restart();
        SetPos(sime, mnq, 1);   // Anthony's own position (no agent order anywhere)
        Check(ChartBridgeAgents.OwnerAgent("SIM-E", "MNQ") == null && ChartBridgeAgents.EntryCheck("page", sime, "MNQ") == null && Logged("open trade(s) from the session of 2026-10-08 dropped"),
              "Stale (reviewer B): an earlier session's open record is dropped at the start: the page may trade, nothing is the agent's");

        // RA3b: the agent's trade closes while it is gone; Anthony then trades the account in NinjaTrader: never the agent's
        Fresh();
        e = PlacedOn(sime, Good(NewId()));
        if (e != null)
        {
            Fill(e, 1, 24999);
            Silent(5600);   // the agent is gone
            List<Order> lg = Legs(sime, e).Where(IsLive).ToList();
            LegFill(sime, lg.First(o => o.OrderType == OrderType.Limit), lg.First(o => o.OrderType == OrderType.StopMarket), 25003, "T3b");
            Silent(1000);
            Order nt = sime.CreateOrder(mnq, OrderAction.Buy, OrderType.Market, OrderEntry.Manual, TimeInForce.Day, 1, 0, 0, "", "", NinjaTrader.Core.Globals.MaxDate, null);
            Order ntStop = sime.CreateOrder(mnq, OrderAction.Sell, OrderType.StopMarket, OrderEntry.Manual, TimeInForce.Gtc, 1, 0, 24950, "", "", NinjaTrader.Core.Globals.MaxDate, null);
            nt.OrderState = OrderState.Filled; nt.Filled = 1; ntStop.OrderState = OrderState.Working;
            lock (sime.Orders) { sime.Orders.Add(nt); sime.Orders.Add(ntStop); }
            nt.OrderId = "NT3b"; Update(nt); Deliver("SIM-E", mnq, MarketPosition.Long, 1, 25000, "NT3b");
            SetPos(sime, mnq, 1);
            ((System.Collections.IDictionary)typeof(ChartBridgeOrders).GetField("Moves", PS).GetValue(null)).Clear();
            Silent(1000);
            Check(ChartBridgeAgents.OwnerAgent("SIM-E", "MNQ") == null, "RA3b: the lock cleared on its own pass while the agent was gone: his NinjaTrader position is not the agent's");
            int c1 = sime.Calls.Count;
            et = new DateTime(2026, 10, 9, 15, 55, 0);
            for (int q = 0; q < 12; q++) Silent(500);
            Check(IsLive(ntStop) && !sime.Calls.Skip(c1).Any(c => c.Contains(" ag:manrae flat ")), "RA3b: at 15:55 his stop stays and his position is never closed as the agent's");
            ntStop.OrderState = OrderState.Cancelled;
        }

        // RA4 (A-S5): resting page orders on an agent's pair are refused; a market reduce passes
        Fresh();
        e = PlacedOn(sime, Good(NewId()));
        if (e != null)
        {
            Fill(e, 1, 24999);
            int calls = sime.Calls.Count;
            P("{\"type\":\"order\",\"cid\":\"x1\",\"account\":\"SIM-E\",\"root\":\"MNQ\",\"side\":\"sell\",\"kind\":\"limit\",\"qty\":1,\"price\":25010}");
            string r1 = PageReject();
            P("{\"type\":\"order\",\"cid\":\"x2\",\"account\":\"SIM-E\",\"root\":\"MNQ\",\"side\":\"sell\",\"kind\":\"stop\",\"qty\":1,\"price\":24990}");
            string r2 = PageReject();
            Check(r1.Contains("\"cid\":\"x1\"") && r1.Contains("SIM-E MNQ belongs to agent manrae: use Flatten, or move its stop or target") && r2.Contains("\"cid\":\"x2\"") && sime.Calls.Count == calls,
                  "RA4: a resting page limit or stop on the agent's pair is refused (it could outlive the position and open one with no stop)");
        }

        // RA5 (A-S2): the kill switch, or leaving auto, lands while a plan is between its checks and its order: nothing is placed
        Fresh();
        bool armed = true;
        ChartBridgeAgents.ClockEt = () => { if (armed && new System.Diagnostics.StackTrace().ToString().Contains("ChartBridgeAgent.Place")) { armed = false; P("{\"type\":\"agentKill\",\"cid\":\"kk\",\"agent\":\"manrae\",\"on\":true}"); } return et; };
        e = PlacedOn(sime, Good(NewId()));
        ChartBridgeAgents.ClockEt = () => et;
        Check(e == null && M.DiagJson().Contains("\"killed\":true"), "RA5: a kill during the placing checks: nothing placed: " + AgentReject());
        P("{\"type\":\"agentKill\",\"cid\":\"kk\",\"agent\":\"manrae\",\"on\":false}");
        Fresh();
        armed = true;
        ChartBridgeAgents.ClockEt = () => { if (armed && new System.Diagnostics.StackTrace().ToString().Contains("ChartBridgeAgent.Place")) { armed = false; Mode("manrae", "shadow"); } return et; };
        e = PlacedOn(sime, Good(NewId()));
        ChartBridgeAgents.ClockEt = () => et;
        Advance(1000);
        Check(e == null || !IsLive(e), "RA5: leaving auto during the checks: nothing works in shadow");
        // the backstop: an agent entry still working while the agent is killed is cancelled on the next pass
        Fresh();
        e = PlacedOn(sime, Good(NewId()));
        if (e != null)
        {
            object sent = typeof(ChartBridgeAgent).GetField("CancelSent", BindingFlags.NonPublic | BindingFlags.Instance).GetValue(M);
            sent.GetType().GetMethod("Clear", Type.EmptyTypes).Invoke(sent, null);   // forget the cancels already sent: only the backstop may act
            typeof(ChartBridgeAgent).GetField("killed", BindingFlags.NonPublic | BindingFlags.Instance).SetValue(M, true);   // killed by any path at all
            Advance(500);
            Check(e.OrderState == OrderState.Cancelled, "RA5: the backstop cancels any working agent entry while the agent is killed");
            typeof(ChartBridgeAgent).GetField("killed", BindingFlags.NonPublic | BindingFlags.Instance).SetValue(M, false);
        }

        // RA6 (A-N1): the entry shows Filled before its order event and the position: the agent still owns the pair
        Fresh();
        e = PlacedOn(sime, Good(NewId()));
        if (e != null)
        {
            e.OrderId = "U1"; e.Filled = 1; e.AverageFillPrice = 24999; e.OrderState = OrderState.Filled;
            lock (sime.Executions) sime.Executions.Add(new Execution { Instrument = mnq, OrderId = "U1", Quantity = 1, Price = 24999, MarketPosition = MarketPosition.Long, ExecutionId = "XU1", Order = e });
            Check(ChartBridgeAgents.OwnerAgent("SIM-E", "MNQ") == "manrae", "RA6: a fill NinjaTrader shows before its event: the agent still owns the pair");
            P("{\"type\":\"order\",\"cid\":\"u2\",\"account\":\"SIM-E\",\"root\":\"MNQ\",\"side\":\"buy\",\"kind\":\"market\",\"qty\":1,\"bracket\":{\"stop\":8,\"target\":16}}");
            Check(PageReject().Contains("\"cid\":\"u2\""), "RA6: a page entry is refused in that instant");
            Update(e); Deliver("SIM-E", mnq, MarketPosition.Long, 1, 24999, "U1"); SetPos(sime, mnq, 1);
            lock (sime.Executions) sime.Executions.Clear();
        }

        // RA7 (A-S6): the flatten's account leaves NinjaTrader's list: the job stays, NOT FLAT every 10 s, resumed when it is back
        Fresh();
        e = PlacedOn(sime, Good(NewId()));
        if (e != null)
        {
            Fill(e, 1, 24999);
            int errs0 = page.Count(x => x.Contains("account not listed by NinjaTrader"));
            Hold = (kd, o) => kd == "cancel";
            et = new DateTime(2026, 10, 9, 15, 55, 0);
            Advance(1000);
            Account.All.Remove(sime);
            Advance(25000);
            int errs = page.Count(x => x.Contains("account not listed by NinjaTrader")) - errs0;
            Check(errs >= 2 && PosOf(sime, mnq) == 1, "RA7: its account gone from the list: NOT FLAT (account not listed by NinjaTrader) every 10 s (" + errs + ")");
            et = new DateTime(2026, 10, 9, 18, 5, 0);   // Friday after 18:00: the market is shut until Sunday 18:00 (review A2)
            Account.All.Add(sime);
            Hold = null;
            int cs = sime.Calls.Count, shutErr0 = page.Count(x => x.Contains("the market is shut"));
            Advance(4000);
            Check(!sime.Calls.Skip(cs).Any(), "A2: back in the list on Friday at 18:05 (the market shut): nothing is sent, its stop and target stay: " + string.Join(" | ", sime.Calls.Skip(cs)));
            Advance(120000);
            int shutErrs = page.Count(x => x.Contains("the market is shut")) - shutErr0;
            Check(shutErrs >= 2 && shutErrs <= 3 && !sime.Calls.Skip(cs).Any(), "A2: while shut, NOT FLAT every 60 s only (" + shutErrs + " in 124 s), still nothing sent");
            et = new DateTime(2026, 10, 11, 18, 5, 0);   // Sunday after 18:00: open
            foreach (Order o in Live(sime)) { o.OrderState = OrderState.Cancelled; Update(o); }
            Advance(4000);
            Check(sime.Calls.Any(c => c.Contains(" ag:manrae flat ")), "RA7: back in the list (after 18:00, the market open): the flatten goes on and closes it");
            et = new DateTime(2026, 10, 9, 10, 0, 0);
        }

        // RA8 (A-S7): a restart puts the agent in shadow: its pre-restart entry is cancelled at once
        Fresh();
        e = PlacedOn(sime, Plan(NewId(), "MNQ", "buy", "limit", "24999", 1, 8, 16, 1800));
        if (e != null)
        {
            Restart();
            Advance(500);
            Check(!IsLive(e) && M.DiagJson().Contains("\"mode\":\"shadow\""), "RA8: after a restart (shadow) its pre-restart entry is cancelled at once");
        }

        // A-N4: the order path checks the agent's own window, kill, shadow and stop-limit band (defense in depth)
        Fresh();
        Order placed;
        int c4 = sime.Calls.Count;
        string why = ChartBridgeOrders.PlaceAgentEntry("manrae", "{\"type\":\"order\",\"account\":\"SIM-E\",\"root\":\"MNQ\",\"side\":\"buy\",\"kind\":\"stopLimit\",\"qty\":1,\"price\":25001,\"limitPrice\":25006.25,\"bracket\":{\"stop\":8,\"target\":16}}", out placed);
        Check(why != null && why.Contains("within 20 ticks") && placed == null, "A-N4: the order path refuses a stop-limit limit 21 ticks away by itself: " + why);
        et = new DateTime(2026, 10, 9, 15, 1, 0);
        why = ChartBridgeOrders.PlaceAgentEntry("manrae", "{\"type\":\"order\",\"account\":\"SIM-E\",\"root\":\"MNQ\",\"side\":\"buy\",\"kind\":\"limit\",\"qty\":1,\"price\":24999,\"bracket\":{\"stop\":8,\"target\":16}}", out placed);
        Check(why != null && why.Contains("outside agent manrae's entry window") && sime.Calls.Count == c4, "A-N4: and an entry outside its window: " + why);
        et = new DateTime(2026, 10, 9, 10, 0, 0);
        Mode("manrae", "shadow");
        why = ChartBridgeOrders.PlaceAgentEntry("manrae", "{\"type\":\"order\",\"account\":\"SIM-E\",\"root\":\"MNQ\",\"side\":\"buy\",\"kind\":\"limit\",\"qty\":1,\"price\":24999,\"bracket\":{\"stop\":8,\"target\":16}}", out placed);
        Check(why != null && why.Contains("is in shadow") && sime.Calls.Count == c4, "A-N4: and an entry while in shadow: " + why);

        // A-N3: a day-file entry line whose order is gone is dropped at the start
        Fresh();
        File.WriteAllLines(Path.Combine(Dir, "agent-manrae-day.txt"), new[] { "# made-up", "# test", "session\t2026-10-09", "entry\t0badf00d\t1791500000000" });
        Restart();
        Mode("manrae", "auto");
        e = PlacedOn(sime, Good(NewId()));
        Check(e != null && !FileText("agent-manrae-day.txt").Contains("0badf00d"), "A-N3: an entry line whose order is not listed is dropped at the start");

        // A-N5: a position the agent holds at a start is told loudly; one held overnight is flattened by its rules
        Fresh();
        e = PlacedOn(sime, Good(NewId()));
        if (e != null)
        {
            Fill(e, 1, 24999);
            Restart();
            int s0 = Count(page, "status");
            Advance(6000);
            Check(page.Skip(s0).Any(x => x.Contains("\"level\":\"error\"") && x.Contains("Agent manrae holds a position or orders on MNQ on SIM-E since ChartBridge started")), "A-N5: a position held at a start: a status error");
            int c5 = sime.Calls.Count;
            et = new DateTime(2026, 10, 8, 20, 0, 0);   // Thursday 20:00 (the same session), after its flat time and 18:00, the market open
            Advance(1000);
            Check(sime.Calls.Skip(c5).Any(c => c.StartsWith("cancel CB#")) && page.Skip(s0).Any(x => x.Contains("held a position outside its trading hours")), "A-N5: held after 18:00: the flatten rules apply");
            et = new DateTime(2026, 10, 9, 10, 0, 0);
        }

        // B-S1: a flood of refused plans in one instant: counted first, one reject, nothing else done for the rest
        Fresh();
        int pagePlans = Count(page, "agentPlan"), rejects = Count(agentOut, "reject");
        string longReason = new string('x', 201);
        for (int i = 0; i < 300; i++)
            M.OnMessage(ac, "{\"type\":\"plan\",\"id\":\"flood-" + i + "\",\"root\":\"MNQ\",\"side\":\"buy\",\"kind\":\"limit\",\"price\":24990,\"qty\":1,\"stopTicks\":8,\"targetTicks\":16,\"expireSec\":600,\"riskDollars\":4,\"setup\":\"s\",\"reason\":\"" + longReason + "\",\"confidence\":0.5}");
        string day = FileText("agent-manrae-day.txt");
        Check(Count(agentOut, "reject") - rejects <= 11 && Count(page, "agentPlan") - pagePlans <= 1 && Regex.Matches(day, "plan\tflood-").Count <= 10,
              "B-S1: 300 refused plans in one instant: at most 10 handled, at most 11 rejects, at most 1 agentPlan to a page, at most 10 ids in the day file (" +
              (Count(agentOut, "reject") - rejects) + ", " + (Count(page, "agentPlan") - pagePlans) + ", " + Regex.Matches(day, "plan\tflood-").Count + ")");
        clock += 1100;
        A("{\"type\":\"skip\",\"id\":\"after-flood\",\"reason\":\"made up\"}");
        clock += 1100;
        A(Plan("flood-0", "MNQ", "buy", "limit", "24999", 1, 8, 16, 600));
        Check(Last(page, "agentPlan").Contains("plan id flood-0 was already used today"), "B-S1: a refused plan shown later says how many were held: " + Last(page, "agentPlan"));

        // the snapshot after hello (contract addition): one position per root, one order per working order of its own
        Fresh();
        e = PlacedOn(sime, Good(NewId()));
        if (e != null)
        {
            Fill(e, 1, 24999);
            ac = new ChartBridgeClient(null, -100);
            ac.Tap = x => { lock (agentOut) agentOut.Add(x); };
            Silent(5600);   // the old connection is lost
            Check(M.Attach(ac), "snapshot: the agent reconnects");
            int n0 = N(agentOut);
            A("{\"type\":\"agentHello\",\"name\":\"Manrae\",\"build\":\"sample-build-1\"}");
            List<string> got;
            lock (agentOut) got = agentOut.Skip(n0).ToList();
            int iw = got.FindIndex(x => x.StartsWith("{\"type\":\"agentState\""));
            List<string> after = iw >= 0 ? got.Skip(iw + 1).ToList() : new List<string>();
            Check(after.Count(x => x.StartsWith("{\"type\":\"position\"")) == 2 && after.Any(x => x.Contains("\"root\":\"MNQ\",\"qty\":1,\"avgPrice\":25000")) && after.Any(x => x.Contains("\"root\":\"NQ\",\"qty\":0,\"avgPrice\":null")) &&
                  after.Count(x => x.StartsWith("{\"type\":\"order\"") && x.Contains("\"state\":\"working\"")) == 2,
                  "snapshot after hello: one position per root (flat included) and one order per working order of its own (its stop and target): " + string.Join(" | ", after.Select(x => x.Length > 80 ? x.Substring(0, 80) : x)));
        }

        // B nit: a copier.txt that cannot be read for one pass keeps the last good copy; from the second pass it counts as a clash
        Fresh();
        ChartBridgeCopier.Stop(); ChartBridgeSwitches.Note("copier", "off");
        File.WriteAllLines(Path.Combine(Dir, "copier.txt"), new[] { "# made-up", "leader\tEVAL-A" });
        Advance(500);
        Check(M.AccountConflict() == null, "copier off, copier.txt read: SIM-E is not the copier's");
        ChartBridgeAgents.CopierReadFault = () => "made-up sharing violation";
        File.WriteAllLines(Path.Combine(Dir, "copier.txt"), new[] { "# made-up", "leader\tEVAL-A", "# touched" });
        Advance(500);
        Check(M.AccountConflict() == null, "one failed read: the last good copy holds (no stand-down)");
        Advance(500);
        Check(M.AccountConflict() != null && M.AccountConflict().Contains("copier.txt cannot be read"), "the second failed read: the agent stands down (ChartBridge cannot tell)");
        ChartBridgeAgents.CopierReadFault = null;
        Advance(500);
        Check(M.AccountConflict() == null, "read again: it stands up");
        foreach (Account x in Account.All.ToList()) Settle(x);
    }

    // ------------------------------------------------------------ contract section 10, reviewer B's second nits, reviewer A's second round
    // ------------------------------------------------------------ 0.5.8: accountState (after the snapshot, on a change, null with why, None) and check 10b
    static void GroupsAndAccountState()
    {
        string file = Path.Combine(Dir, "groups.txt");
        Part("0.5.8 groups", () =>
        {
            try
            {
                Fresh();
                Account sime = Account.All.First(x => x.Name == "SIM-E");
                string st = Last(agentOut, "accountState");
                Check(st.StartsWith("{\"type\":\"accountState\",\"account\":\"SIM-E\",\"sim\":true,\"kind\":\"personal\",\"group\":null,\"groupId\":null,\"groupSide\":null,\"noHedge\":null,\"accountType\":null,\"rules\":null,") &&
                      st.Contains("\"roomDaily\":\"no group and no daily limit of its own (the Accounts tab)\"") && st.Contains("\"session\":\""),
                      "0.5.8: accountState after the hello: personal, each null number with why: " + st);
                int n = Count(agentOut, "accountState");
                Tick();
                Check(Count(agentOut, "accountState") == n, "nothing changed: not sent again (at alone does not count)");
                File.WriteAllText(file, ChartBridgeGroups.Header + "\n#\ngroup\tg1\tLucid\ton\t1000\t2000\tintraday\t3000\t50000\t-\nmember\tSIM-E\tg1\nmember\tSIM-B\tg1\n");
                ChartBridgeGroups.StartNow();
                Tick();
                st = Last(agentOut, "accountState");
                Check(Count(agentOut, "accountState") == n + 1 && st.Contains("\"kind\":\"prop\",\"group\":\"Lucid\",\"groupId\":\"g1\",\"groupSide\":null,\"noHedge\":true,\"accountType\":null,\"rules\":{\"dailyLoss\":1000,\"drawdown\":2000,\"drawdownType\":\"intraday\",\"target\":3000,\"size\":50000,\"lockAt\":0,\"consistency\":0,\"maxMinis\":0,\"maxMicros\":0}") &&
                      st.Contains("\"floor\":\"no intraday high is known for this account: give the minimum balance from the firm's dashboard (the account's settings)\""), "0.5.8: in a group: sent again within the 1 s pass (prop, its rules; no high yet: floor null with why): " + st);
                SetPos(simb, nq, -1);
                Tick();
                Check(Last(agentOut, "accountState").Contains("\"groupSide\":\"short\""), "0.5.8: another member goes short: groupSide short, sent again");
                int o = sime.Orders.Count;
                A(Good(NewId()));
                Check(AgentReject().Contains("Group Lucid is short (SIM-B -1 NQ): a buy on SIM-E would hedge the group") && sime.Orders.Count == o, "0.5.8 check 10b: the agent's buy plan while its group is short: refused, nothing placed: " + AgentReject());
                Settle(simb);
                P("{\"type\":\"agentAccount\",\"cid\":\"gn\",\"agent\":\"manrae\",\"account\":null}");
                st = Last(agentOut, "accountState");
                Check(st.StartsWith("{\"type\":\"accountState\",\"account\":null,\"sim\":false,\"kind\":\"none\",") && st.Contains("\"why\":{\"balance\":\"the agent's account is None\""), "0.5.8: None: accountState at once, kind none, every number null with why: " + st);
            }
            finally
            {
                try { Gone(file); } catch (Exception) { }
                ChartBridgeGroups.StartNow();
            }
        });
    }

    // ------------------------------------------------------------ 0.6.0: group trading (made-up accounts SIM-A, SIM-B, SIM-C)
    // One agent trades a whole prop group: one plan, placed on every seat that can take it with the runner's size for it.
    static Account sima;
    static Instrument es;
    static string GroupsFile { get { return Path.Combine(Dir, "groups.txt"); } }
    static void WriteGroup(params string[] members)
    {
        string t = ChartBridgeGroups.Header + "\n#\ngroup\tg1\tLucid\ton\t1000\t2000\tintraday\t3000\t50000\t-\n";
        foreach (string m in members) t += "member\t" + m + "\tg1\n";
        File.WriteAllText(GroupsFile, t);
        ChartBridgeGroups.StartNow();
    }
    // manrae on group g1 (its account file), auto, 10:00 on a Friday, every account flat
    static void GroupFresh()
    {
        Hold = null;
        foreach (Account a in Account.All.ToList()) Settle(a);
        foreach (string f in new[] { "agent-manrae-day.txt", "agent-manrae-rules.txt" }) { try { Gone(Path.Combine(Dir, f)); } catch (Exception) { } }
        File.WriteAllLines(Path.Combine(Dir, "agent-manrae-account.txt"), new[] { "# made-up", "# test", "group\tg1" });
        et = new DateTime(2026, 10, 9, 10, 0, 0);
        Restart();
        Mode("manrae", "auto");
        Last2();
    }
    static long Rev() { Match m = Regex.Match(Last(agentOut, "welcome"), "\"seatsRev\":([0-9]+)"); return m.Success ? long.Parse(m.Groups[1].Value, CultureInfo.InvariantCulture) : -1; }
    // A made-up group plan: sizes in seat order, qty the first size that is not 0, riskDollars the sum over the sizes.
    static string GPlan(string id, string sizes, long rev, string side = "buy", string price = "24999", string riskText = null, int qty = 0)
    {
        int[] z = sizes.Split(',').Select(x => int.Parse(x, CultureInfo.InvariantCulture)).ToArray();
        int first = qty > 0 ? qty : Math.Max(1, z.FirstOrDefault(x => x > 0));
        string risk = riskText ?? (8 * 0.25 * 2 * z.Sum()).ToString("0.##", CultureInfo.InvariantCulture);
        string body = Plan(id, "MNQ", side, "limit", price, first, 8, 16, 600, null, risk);
        return body.Substring(0, body.Length - 1) + ",\"sizes\":\"" + sizes + "\",\"seatsRev\":" + rev.ToString(CultureInfo.InvariantCulture) + "}";
    }
    static int OrdersOn(Account a) { lock (a.Orders) return a.Orders.Count; }
    static Order EntryAfter(Account a, int n) { lock (a.Orders) return a.Orders.Skip(n).FirstOrDefault(x => ChartBridgeAgents.IsEntryName(x.Name)); }
    static List<string> AnswersFrom(int from) { lock (agentOut) return agentOut.Skip(from).Where(x => x.StartsWith("{\"type\":\"answer\"")).ToList(); }
    static Order FlatOn(Account a) { lock (a.Orders) return a.Orders.LastOrDefault(o => (o.Name ?? "").EndsWith(" ag:manrae flat") && IsLive(o)); }
    static Account[] Abc() { return new[] { sima, simb, simc }; }
    // Each seat's entry of one plan: placed on SIM-A, SIM-B, SIM-C (null where none was).
    static Order[] PlaceAll(string plan)
    {
        Last2();
        int na = OrdersOn(sima), nb = OrdersOn(simb), nc = OrdersOn(simc);
        A(plan);
        return new[] { EntryAfter(sima, na), EntryAfter(simb, nb), EntryAfter(simc, nc) };
    }
    static bool Flat(Account a) { return PosOf(a, mnq) == 0; }
    // The flatten's closes go out (cancels first, then the market close), and each fills at price.
    static void FlattenFills(double price)
    {
        for (int i = 0; i < 3; i++) { Last2(); Advance(1000); }
        foreach (Account a in Abc()) { Order fl = FlatOn(a); if (fl != null) Fills(fl, "F" + a.Name, price); }
        Last2(); Advance(1500);
    }

    static void GroupTrading()
    {
        Part("0.6.0 setup", () =>
        {
            sima = Account.All.FirstOrDefault(x => x.Name == "SIM-A") ?? NewAccount("SIM-A", Provider.Simulator);
            es = new Instrument { FullName = "ES 12-26", MasterInstrument = new MasterInstrument { Name = "ES", TickSize = 0.25, PointValue = 50 } };
            ChartBridgeOrders.ReadConfig("tradeAccounts", "Sim101, EVAL-A, SIM-A, SIM-B, SIM-C, SIM-D, SIM-E");
            try { Gone(Path.Combine(Dir, "agent-demob-account.txt")); } catch (Exception) { }
            WriteGroup("SIM-A", "SIM-B", "SIM-C");
            Check(string.Join(",", ChartBridgeGroups.MembersOf("g1")) == "SIM-A,SIM-B,SIM-C" && ChartBridgeGroups.NameOf("g1") == "Lucid", "0.6.0: group Lucid holds SIM-A, SIM-B, SIM-C (seat order: by name)");
        });

        Part("0.6.0 choose a group", () =>
        {
            Fresh();   // manrae on SIM-E (one account), auto
            Check(Last(agentOut, "welcome").Contains("\"group\":null,\"seats\":null,\"seatsRev\":") && !Last(agentOut, "agentState").Contains("seats") && !Last(page, "agent").Contains("\"seats\""),
                  "0.6.0: one account: welcome says group null and seats null (with its seatsRev); agentState and the strip are as before: " + Last(agentOut, "welcome"));
            long r1 = Rev();
            A(GPlan(NewId(), "1", r1));
            Check(AgentReject().Contains("sizes is for a group: agent manrae trades one account (SIM-E); send qty alone"), "0.6.0: one account: a plan with sizes is refused: " + AgentReject());
            P("{\"type\":\"agentAccount\",\"cid\":\"ga\",\"agent\":\"manrae\",\"account\":\"SIM-A\",\"group\":\"g1\"}");
            Check(PageReject().Contains("agentAccount takes account or group, not both"), "0.6.0: account and group together: refused");
            P("{\"type\":\"agentAccount\",\"cid\":\"gb\",\"agent\":\"manrae\",\"group\":\"g9\"}");
            Check(PageReject().Contains("there is no group g9"), "0.6.0: a group that is not there: refused: " + PageReject());
            // another agent's account in the group: it cannot be taken
            File.WriteAllLines(Path.Combine(Dir, "agent-demob-account.txt"), new[] { "# made-up", "# test", "account\tSIM-C" });
            Restart(); Mode("manrae", "auto");
            P("{\"type\":\"agentAccount\",\"cid\":\"gc\",\"agent\":\"manrae\",\"group\":\"g1\",\"keepMode\":\"auto\"}");
            Check(PageReject().Contains("group Lucid: SIM-C is agent demob's account: each agent has its own") && M.Account == "SIM-E", "0.6.0: a group with another agent's account: refused, nothing changed: " + PageReject());
            // 0.6.10 (audit 3): a member NinjaTrader does not list (SIM-0, first by name) no longer blocks the group; the claims by name still do
            WriteGroup("SIM-0", "SIM-A", "SIM-B", "SIM-C");
            P("{\"type\":\"agentAccount\",\"cid\":\"gc2\",\"agent\":\"manrae\",\"group\":\"g1\",\"keepMode\":\"auto\"}");
            Check(PageReject().Contains("group Lucid: SIM-C is agent demob's account") && !PageReject().Contains("SIM-0 is not in NinjaTrader") && M.Account == "SIM-E",
                  "0.6.10: a member not in NinjaTrader does not block; another agent's member still does: " + PageReject());
            WriteGroup("SIM-A", "SIM-B", "SIM-C");
            Gone(Path.Combine(Dir, "agent-demob-account.txt"));
            Restart(); Mode("manrae", "auto");
            int w0 = Count(agentOut, "welcome"), s0 = Count(agentOut, "accountState");
            P("{\"type\":\"agentAccount\",\"cid\":\"gd\",\"agent\":\"manrae\",\"group\":\"g1\",\"keepMode\":\"auto\"}");
            string w = Last(agentOut, "welcome");
            Check(!PageReject().Contains("\"cid\":\"gd\"") && M.GroupId == "g1" && FileText("agent-manrae-account.txt").Contains("group\tg1") && M.DiagJson().Contains("\"mode\":\"auto\""),
                  "0.6.0: the group chosen: saved as group<TAB>g1, its mode kept: " + PageReject());
            Check(Count(agentOut, "welcome") == w0 + 1 && w.Contains("\"account\":null") && w.Contains("\"group\":{\"id\":\"g1\",\"name\":\"Lucid\",\"accountType\":null},\"seats\":[\"SIM-A\",\"SIM-B\",\"SIM-C\"],\"seatsRev\":") && Rev() > r1,
                  "0.6.0: welcome: account null, group {id, name}, seats in order, seatsRev up: " + w);
            Check(ChartBridgeAgents.AgentOfAccount("SIM-B") == "manrae" && ChartBridgeAgents.AgentOfAccount("SIM-E") == null, "0.6.0: every seat is the agent's (the bot, the copier, other agents); its old account no longer");
            Restart();
            List<string> st;
            lock (agentOut) st = agentOut.Skip(agentOut.FindLastIndex(x => x.StartsWith("{\"type\":\"snapshot\""))).Where(x => x.StartsWith("{\"type\":\"accountState\"")).ToList();
            Check(st.Count == 3 && st[0].Contains("\"account\":\"SIM-A\"") && st[1].Contains("\"account\":\"SIM-B\"") && st[2].Contains("\"account\":\"SIM-C\"") && st.All(x => x.Contains("\"group\":\"Lucid\"")),
                  "0.6.0: after a restart and hello: one accountState per seat, in seat order, right after the snapshot");
            Check(M.GroupId == "g1" && Last(agentOut, "welcome").Contains("\"seats\":[\"SIM-A\",\"SIM-B\",\"SIM-C\"]") && Last(agentOut, "welcome").Contains("\"mode\":\"shadow\""), "0.6.0: the group survives a restart (in shadow, as every start)");
            string strip = Last(page, "agent");
            Check(strip.Contains("\"account\":null") && strip.Contains("\"group\":{\"id\":\"g1\",\"name\":\"Lucid\"}") && strip.Contains("\"seats\":[{\"account\":\"SIM-A\",\"owns\":false,\"position\":null,\"pnlToday\":0,\"trades\":0,\"out\":null,\"sim\":true"),
                  "0.6.0: the pages' strip carries the group and each seat: " + strip);
        });

        Part("0.6.0 fan-out", () =>
        {
            GroupFresh();
            long rev = Rev();
            int a0 = N(agentOut);
            string id = NewId();
            Order[] e = PlaceAll(GPlan(id, "5,3,4", rev));
            Check(e.All(x => x != null) && e[0].Quantity == 5 && e[1].Quantity == 3 && e[2].Quantity == 4 && e.All(x => x.LimitPrice == 24999 && x.TimeInForce == TimeInForce.Day) &&
                  e.Select(Tag).Distinct().Count() == 3 && e.All(x => Regex.IsMatch(x.Name, "^CB#[0-9a-f]{8} ag:manrae s8 t16$")), "0.6.0: one plan, three seats, each its own size and tag: " + AgentReject());
            if (e.Any(x => x == null)) return;
            List<string> ans = AnswersFrom(a0);
            Check(ans.Count == 4 && ans[0].Contains("\"answer\":\"placed\"") && ans[0].EndsWith(",\"account\":\"SIM-A\"}") && ans[1].EndsWith(",\"account\":\"SIM-B\"}") && ans[2].EndsWith(",\"account\":\"SIM-C\"}") &&
                  ans[2].Contains("(4)") && !ans[3].Contains("\"account\"") && ans[3].Contains("placed on SIM-A 5 (order "), "0.6.0: one placed answer per seat, then the plan's: " + string.Join(" | ", ans));
            string ap = Last(page, "agentPlan");
            Check(ap.Contains("\"sizes\":\"5,3,4\",\"seatsRev\":" + rev) && ap.Contains("\"seats\":[{\"account\":\"SIM-A\",\"size\":5,\"risk\":20,\"out\":null,\"placed\":true},{\"account\":\"SIM-B\",\"size\":3,\"risk\":12,"),
                  "0.6.0: the pages' agentPlan: sizes, seatsRev, each seat's size, its own risk and result: " + ap);
            string day = FileText("agent-manrae-day.txt");
            Check(day.Contains("#seat\t" + Tag(e[0]) + "\tSIM-A") && day.Contains("#seat\t" + Tag(e[1]) + "\tSIM-B") && day.Contains("#seat\t" + Tag(e[2]) + "\tSIM-C") && day.Contains("#tagplan\t" + Tag(e[1]) + "\t" + id),
                  "0.6.0: the day file: a #seat line per seat's tag (and its #tagplan): " + day.Replace("\n", " | "));
            Fill(e[0], 5, 24999); Fill(e[1], 3, 24999); Fill(e[2], 4, 24999);
            Check(Legs(sima, e[0]).Count == 2 && Legs(simb, e[1]).Count == 2 && Legs(simc, e[2]).Count == 2 && Legs(simb, e[1]).All(o => o.Quantity == 3),
                  "0.6.0: each seat's fill gets its own stop and target");
            Check(Abc().All(a => ChartBridgeAgents.OwnerAgent(a.Name, "MNQ") == "manrae"), "0.6.0: the owner lock on every seat");
            string st = Last(agentOut, "agentState");
            Check(st.Contains("\"trades\":1,") && st.Contains("\"owns\":true") && st.Contains("\"seats\":[{\"account\":\"SIM-A\",\"owns\":true,\"position\":{\"root\":\"MNQ\",\"qty\":5,\"avgPrice\":24999},\"pnlToday\":0,\"trades\":1,\"out\":null}") &&
                  st.Contains("{\"account\":\"SIM-C\",\"owns\":true,\"position\":{\"root\":\"MNQ\",\"qty\":4,"), "0.6.0: agentState: one trade (one plan), each seat's position: " + st);
            A(GPlan(NewId(), "1,1,1", rev));
            Check(AgentReject().Contains("one at a time: agent manrae already has a position"), "0.6.0: one at a time across the group: " + AgentReject());
            foreach (int i in new[] { 0, 1, 2 })
            {
                Account a = Abc()[i];
                List<Order> legs = Legs(a, e[i]);
                LegFill(a, legs.First(o => o.Name.Contains(" target ")), legs.First(o => o.Name.Contains(" stop ")), 25003, "T" + a.Name);
            }
            Tick();
            st = Last(agentOut, "agentState");
            Check(st.Contains("\"trades\":1,\"losses\":0,\"pnlToday\":96,") && st.Contains("{\"account\":\"SIM-B\",\"owns\":false,\"position\":null,\"pnlToday\":24,\"trades\":1,\"out\":null}"),
                  "0.6.0: all closed: one trade, its dollars per seat and in all: " + st);
            Check(Last(page, "agent").Contains("{\"account\":\"SIM-B\",\"owns\":false,\"position\":null,\"pnlToday\":24,\"trades\":1,\"out\":null,\"sim\":true,\"seat\":true,\"lastPlan\":\"" + id + "\",\"size\":3,\"risk\":12,\"lastPnl\":24}"),
                  "0.6.0: the strip: each seat's size, its own risk and its dollars for the page's R: " + Last(page, "agent"));
        });

        Part("0.6.0 plan refusals", () =>
        {
            GroupFresh();
            long rev = Rev();
            int calls = Abc().Sum(a => a.Calls.Count);
            Action<string, string, string> refuse = (plan, has, label) => { clock += 1000; A(plan); Check(AgentReject().Contains(has), "0.6.0 refused (" + label + "): " + AgentReject()); };
            refuse(GPlan(NewId(), "1,1,1", rev - 1), "the group changed; size again", "a stale seatsRev, refused whole");
            refuse(Good(NewId()), "a plan for a group needs sizes (one per seat, in welcome.seats order) and seatsRev", "no sizes");
            refuse(GPlan(NewId(), "1,1", rev), "sizes has 2 sizes for 3 seats (SIM-A, SIM-B, SIM-C)", "one size short");
            refuse(GPlan(NewId(), "0,0,0", rev), "every size is 0: no seat takes this plan", "every size 0");
            refuse(GPlan(NewId(), "2,1,1", rev, "buy", "24999", null, 1), "qty must be the first seat's size that is not 0 (2)", "qty not the first size");
            refuse(GPlan(NewId(), "1,21,1", rev), "sizes: SIM-B's 21 is over 20 (agent manrae's maxQty for MNQ)", "a seat over the agent's cap (its default rule 20; 0.8.0: under the ceiling of 40, so the words name the rule)");
            refuse(GPlan(NewId(), "1,1,1", rev, "buy", "24999", "4"), "riskDollars 4 is not stopTicks x tick x point value x the sum of sizes (12.00)", "riskDollars of one seat");
            string bad = GPlan(NewId(), "1,1,1", rev).Replace("\"sizes\":\"1,1,1\"", "\"sizes\":\"1,x\"");
            refuse(bad, "sizes must be whole numbers in seat order", "sizes not numbers");
            Check(Abc().Sum(a => a.Calls.Count) == calls, "0.6.0: nothing of a refused group plan reached NinjaTrader");
        });

        Part("0.6.0 a seat sits out", () =>
        {
            GroupFresh();
            long rev = Rev();
            simc.Connection.Status = ConnectionStatus.Disconnected;
            int a0 = N(agentOut);
            Order[] e = PlaceAll(GPlan(NewId(), "2,0,1", rev));
            simc.Connection.Status = ConnectionStatus.Connected;
            List<string> ans = AnswersFrom(a0);
            Check(e[0] != null && e[0].Quantity == 2 && e[1] == null && e[2] == null, "0.6.0 Q1 b: SIM-B sized 0 and SIM-C not connected sit it out; SIM-A takes it: " + AgentReject());
            Check(ans.Count == 4 && ans[1].Contains("\"answer\":\"refused\",\"text\":\"not in this trade: its size is 0 (no room for 1 contract)\",\"account\":\"SIM-B\"") &&
                  ans[2].Contains("\"text\":\"not in this trade: SIM-C is not connected\",\"account\":\"SIM-C\"") && ans[3].Contains("placed on SIM-A 2 (order ") && ans[3].Contains("SIM-C not in this trade: SIM-C is not connected"),
                  "0.6.0: a refused answer per seat sitting out, with why; the plan's answer names them: " + string.Join(" | ", ans));
            // 0.8.0 (item 12, widened): the seat sized 0 is on Legion's held list (size0); a seat out for another reason (not connected) is not
            string hs = ChartBridgeLegion.HeldJson(ChartBridgeLegion.NowMs());
            Check(hs.Contains("\"who\":\"agent manrae\",\"account\":\"SIM-B\",\"root\":\"MNQ\",\"qty\":0,\"limit\":\"size0\",\"why\":\"its size is 0 (no room for 1 contract)\"") && !hs.Contains("SIM-C is not connected"),
                  "0.8.0: the seat sized 0 on Legion's held list (size0), not the one not connected: " + hs);
            string st = Last(agentOut, "agentState");
            Check(st.Contains("{\"account\":\"SIM-B\",\"owns\":false,\"position\":null,\"pnlToday\":0,\"trades\":0,\"out\":\"its size is 0 (no room for 1 contract)\"}") && st.Contains("\"out\":\"SIM-C is not connected\"}"),
                  "0.6.0: agentState.seats: each seat's \"not in this trade\" reason: " + st);
            // a position that is not the agent's
            GroupFresh();
            SetPos(simb, mnq, 1); ClearMoves();
            a0 = N(agentOut);
            e = PlaceAll(GPlan(NewId(), "1,1,1", rev = Rev()));
            Check(e[0] != null && e[1] == null && e[2] != null && AnswersFrom(a0).Any(x => x.Contains("not in this trade: SIM-B MNQ has a position or a working order that is not agent manrae's") && x.Contains("\"account\":\"SIM-B\"")),
                  "0.6.0 Q1 b: SIM-B holds a position that is not the agent's: it sits out (the owner lock); the others take it");
            // the one-direction check: SIM-B holds a long in another market (ES): a sell would hedge the group on every seat
            GroupFresh();
            simb.Positions.Add(new Position { Instrument = es, MarketPosition = MarketPosition.Long, Quantity = 1, AveragePrice = 6000 });
            int calls = Abc().Sum(a => a.Calls.Count);
            clock += 1000;
            e = PlaceAll(GPlan(NewId(), "1,1,1", rev = Rev(), "sell", "25001"));
            Check(e.All(x => x == null) && Abc().Sum(a => a.Calls.Count) == calls && AgentReject().Contains("no seat of group Lucid can take this plan: SIM-A: Group Lucid is long (SIM-B +1 ES): a sell on SIM-A would hedge the group") &&
                  AgentReject().Contains("; SIM-C: Group Lucid is long (SIM-B +1 ES): a sell on SIM-C would hedge"), "0.6.0 Q1 b: the one-direction check sits each seat out; no seat left: the plan is refused, naming each: " + AgentReject());
            e = PlaceAll(GPlan(NewId(), "1,1,1", rev));
            Check(e.All(x => x != null), "0.6.0: a buy, the group's own side: every seat takes it: " + AgentReject());
            simb.Positions.RemoveAll(x => x.Instrument == es);
        });

        Part("0.6.0 broker reject", () =>
        {
            GroupFresh();
            long rev = Rev();
            Hold = (kind, o) => { if (kind == "submit" && o.Account == simb && ChartBridgeAgents.IsEntryName(o.Name)) { o.OrderState = OrderState.Rejected; Update(o); return true; } return false; };
            int a0 = N(agentOut);
            Order[] e = PlaceAll(GPlan(NewId(), "1,2,1", rev));
            Hold = null;
            List<string> ans = AnswersFrom(a0);
            Check(e[0] != null && e[2] != null && ans.Count == 4 && ans[1].Contains("\"text\":\"refused: NinjaTrader rejected its entry\",\"account\":\"SIM-B\"") && ans[3].Contains("SIM-B not in this trade: NinjaTrader rejected its entry"),
                  "0.6.0: NinjaTrader rejects SIM-B's entry at once: SIM-B refused, SIM-A and SIM-C placed: " + string.Join(" | ", ans));
            GroupFresh();
            e = PlaceAll(GPlan(NewId(), "1,2,1", rev = Rev()));
            Check(e.All(x => x != null), "0.6.0: placed on all three");
            if (e.Any(x => x == null)) return;
            e[1].OrderState = OrderState.Rejected; Update(e[1]);
            Check(Answer().Contains("\"answer\":\"refused\",\"text\":\"NinjaTrader rejected its entry\",\"account\":\"SIM-B\""), "0.6.0: a rejection that comes later: that seat's refused answer, with its account: " + Answer());
            Fill(e[0], 1, 24999); Fill(e[2], 1, 24999);
            string st = Last(agentOut, "agentState");
            Check(ChartBridgeAgents.OwnerAgent("SIM-A", "MNQ") == "manrae" && ChartBridgeAgents.OwnerAgent("SIM-C", "MNQ") == "manrae" && ChartBridgeAgents.OwnerAgent("SIM-B", "MNQ") == null &&
                  st.Contains("\"out\":\"refused: NinjaTrader rejected its entry\""), "0.6.0: the others fill and are the agent's; SIM-B is not: " + st);
        });

        Part("0.6.0 partial fill", () =>
        {
            GroupFresh();
            Order[] e = PlaceAll(GPlan(NewId(), "5,3,4", Rev()));
            if (e.Any(x => x == null)) { Check(false, "0.6.0 partial: placed: " + AgentReject()); return; }
            Fill(e[0], 2, 24999); Fill(e[1], 3, 24999); Fill(e[2], 4, 24999);
            string st = Last(agentOut, "agentState");
            Check(st.Contains("{\"account\":\"SIM-A\",\"owns\":true,\"position\":{\"root\":\"MNQ\",\"qty\":2,") && st.Contains("{\"account\":\"SIM-B\",\"owns\":true,\"position\":{\"root\":\"MNQ\",\"qty\":3,"), "0.6.0: SIM-A part filled (2 of 5): its ledger holds 2: " + st);
            int a0 = N(agentOut);
            Advance(601000);
            List<string> ans = AnswersFrom(a0);
            Check(sima.Calls.Any(c => c == "cancel " + e[0].Name) && ans.Count == 1 && ans[0].Contains("\"answer\":\"expired\"") && ans[0].Contains("the rest cancelled, the 2 filled keep their stop and target") && ans[0].EndsWith(",\"account\":\"SIM-A\"}"),
                  "0.6.0: at the plan's expiry the rest of SIM-A's entry is cancelled, with SIM-A's expired answer; the others were filled: " + string.Join(" | ", ans));
            Check(Legs(sima, e[0]).Where(IsLive).Count() == 2 && Legs(sima, e[0]).All(o => o.Quantity == 2), "0.6.0: SIM-A's 2 keep their stop and target");
        });

        Part("0.6.0 copilot and withdraw", () =>
        {
            GroupFresh();
            Mode("manrae", "copilot");
            string id = NewId();
            int na = OrdersOn(sima);
            A(GPlan(id, "2,1,1", Rev()));
            string pr = Last(page, "agentProposal");
            Check(OrdersOn(sima) == na && pr.Contains("\"account\":null,\"group\":{\"id\":\"g1\",\"name\":\"Lucid\"}") && pr.Contains("\"sizes\":\"2,1,1\"") && pr.Contains("\"state\":\"open\""),
                  "0.6.0 copilot: a group's proposal names the group (account null) and its sizes; nothing placed: " + pr);
            int a0 = N(agentOut), nb = OrdersOn(simb), nc = OrdersOn(simc);
            P("{\"type\":\"agentAnswer\",\"cid\":\"ac1\",\"agent\":\"manrae\",\"id\":\"" + id + "\",\"answer\":\"accept\",\"at\":" + ((long)clock).ToString(CultureInfo.InvariantCulture) + "}");
            List<string> ans = AnswersFrom(a0);
            Order[] e = { EntryAfter(sima, na), EntryAfter(simb, nb), EntryAfter(simc, nc) };
            Check(e.All(x => x != null) && e[0].Quantity == 2 && ans.Count == 5 && ans[0].Contains("\"answer\":\"accepted\"") && ans[1].EndsWith("\"account\":\"SIM-A\"}") && ans[4].Contains("placed on SIM-A 2 (order "),
                  "0.6.0 copilot: accepted: placed on every seat, an answer per seat, then the plan's: " + string.Join(" | ", ans) + " " + PageReject());
            Mode("manrae", "auto");
            A("{\"type\":\"withdraw\",\"id\":\"" + id + "\",\"reason\":\"made-up: the level broke\"}");
            Check(e.All(x => x != null && x.OrderState == OrderState.Cancelled), "0.6.0: withdraw cancels the plan's entry on every seat");
        });

        Part("fix 3: the socket drops during a fan-out", () =>
        {
            GroupFresh();
            long rev = Rev();
            ChartBridgeClient was = ac;
            // the agent's socket drops (Lose) right as SIM-A's entry is submitted: SIM-B and SIM-C are not placed, SIM-A's is cancelled
            Hold = (kind, o) =>
            {
                if (kind == "submit" && o.Account == sima && ChartBridgeAgents.IsEntryName(o.Name))
                    typeof(ChartBridgeAgent).GetMethod("Lose", BindingFlags.NonPublic | BindingFlags.Instance).Invoke(M, new object[] { was, "agent manrae disconnected", false });
                return false;
            };
            int na = OrdersOn(sima), nb = OrdersOn(simb), nc = OrdersOn(simc);
            Last2();
            M.OnMessage(was, GPlan(NewId(), "1,1,1", rev));
            Hold = null;
            Order ea = EntryAfter(sima, na);
            Check(ea != null && ea.OrderState == OrderState.Cancelled && EntryAfter(simb, nb) == null && EntryAfter(simc, nc) == null,
                  "fix 3: after the socket dropped at seat 1 of 3, seats 2 and 3 are not placed (\"is not connected\") and seat 1's entry is cancelled");
            Check(Logged("plan ") && Logged("SIM-B refused: agent manrae is not connected: nothing more is placed"), "fix 3: the refusal is said per seat");
        });

        Part("0.6.0 per-seat flatten", () =>
        {
            GroupFresh();
            Order[] e = PlaceAll(GPlan(NewId(), "2,3,4", Rev()));
            if (e.Any(x => x == null)) { Check(false, "0.6.0 flatten: placed: " + AgentReject()); return; }
            Fill(e[0], 2, 24999); Fill(e[1], 3, 24999); Fill(e[2], 4, 24999);
            A("{\"type\":\"flatten\",\"account\":\"SIM-X\"}");
            Check(AgentReject().Contains("account must be one of agent manrae's seats (SIM-A, SIM-B, SIM-C)"), "0.6.0: flatten of an account that is no seat: refused: " + AgentReject());
            int ca = sima.Calls.Count, cc = simc.Calls.Count;
            A("{\"type\":\"flatten\",\"account\":\"SIM-B\"}");
            for (int i = 0; i < 3; i++) { Last2(); Advance(1000); }
            Order fb = FlatOn(simb);
            Check(fb != null && fb.Quantity == 3 && fb.OrderAction == OrderAction.Sell && sima.Calls.Count == ca && simc.Calls.Count == cc, "0.6.0: flatten SIM-B: its legs cancelled and its 3 closed at market; SIM-A and SIM-C untouched");
            if (fb != null) Fills(fb, "FB", 25000);
            Last2(); Advance(1500);
            Check(Flat(simb) && ChartBridgeAgents.OwnerAgent("SIM-B", "MNQ") == null && !Flat(sima) && !Flat(simc), "0.6.0: SIM-B flat and no longer owned; the others hold");
            A("{\"type\":\"flatten\"}");
            FlattenFills(25000);
            Check(Abc().All(Flat) && Abc().All(a => ChartBridgeAgents.OwnerAgent(a.Name, "MNQ") == null), "0.6.0: flatten without account: every seat (one message for the whole group)");
        });

        Part("0.6.0 flatAt across seats", () =>
        {
            GroupFresh();
            Order[] e = PlaceAll(GPlan(NewId(), "2,3,4", Rev()));
            if (e.Any(x => x == null)) { Check(false, "0.6.0 flatAt: placed: " + AgentReject()); return; }
            Fill(e[0], 2, 24999); Fill(e[1], 3, 24999); Fill(e[2], 4, 24999);
            SetPos(simb, mnq, 4); ClearMoves();   // one more contract on SIM-B that is not the agent's (its trade holds 3)
            et = new DateTime(2026, 10, 9, 15, 55, 0);
            int s0 = N(page);
            for (int i = 0; i < 3; i++) { Last2(); Advance(1000); }
            Order fa = FlatOn(sima), fb = FlatOn(simb), fc = FlatOn(simc);
            Check(fa != null && fb != null && fc != null && fa.Quantity == 2 && fb.Quantity == 3 && fc.Quantity == 4, "0.6.0: at flatAt every seat is closed, each to its own trade (SIM-B: 3, never its 4): " +
                  (fa != null ? fa.Quantity : -1) + " " + (fb != null ? fb.Quantity : -1) + " " + (fc != null ? fc.Quantity : -1));
            Check(page.Skip(s0).Any(x => x.Contains("manrae flattened at 15:55 by its rules")), "0.6.0: the pages are told");
            foreach (Order f in new[] { fa, fb, fc }) if (f != null) Fills(f, "F" + f.Account.Name, 25000);
            for (int i = 0; i < 4; i++) { Last2(); Advance(1000); }   // the next close of a job waits 3 s
            Check(Flat(sima) && Flat(simc) && PosOf(simb, mnq) == 1 && Logged("SIM-B MNQ: agent manrae's 3 closed; the rest (1) is not agent manrae's: ChartBridge did not close it"),
                  "0.6.0: the per-seat close cap: SIM-B's other contract is left and said");
            et = new DateTime(2026, 10, 9, 10, 0, 0);
        });

        Part("0.6.0 kill and heartbeat", () =>
        {
            GroupFresh();
            Order[] e = PlaceAll(GPlan(NewId(), "1,1,1", Rev()));
            int a0 = N(agentOut);
            P("{\"type\":\"agentKill\",\"cid\":\"k1\",\"agent\":\"manrae\",\"on\":true}");
            List<string> ans = AnswersFrom(a0);
            Check(e.All(x => x != null && x.OrderState == OrderState.Cancelled) && ans.Count == 3 && ans.All(x => x.Contains("\"answer\":\"expired\"") && x.Contains("the kill switch is on")) &&
                  ans[0].EndsWith("\"account\":\"SIM-A\"}") && ans[2].EndsWith("\"account\":\"SIM-C\"}"), "0.6.0: Kill cancels the unfilled entry on every seat, an expired answer per seat: " + string.Join(" | ", ans));
            P("{\"type\":\"agentKill\",\"cid\":\"k2\",\"agent\":\"manrae\",\"on\":false}");
            GroupFresh();
            e = PlaceAll(GPlan(NewId(), "1,1,1", Rev()));
            Silent(6000);
            Check(e.All(x => x != null && x.OrderState == OrderState.Cancelled), "0.6.0: heartbeat lost: every seat's unfilled entry cancelled");
            GroupFresh();
            e = PlaceAll(GPlan(NewId(), "1,1,1", Rev()));
            Mode("manrae", "shadow");
            Check(e.All(x => x != null && x.OrderState == OrderState.Cancelled), "0.6.0: leaving Auto: every seat's unfilled entry cancelled");
        });

        Part("0.6.0 join and leave while exposed", () =>
        {
            GroupFresh();
            Order[] e = PlaceAll(GPlan(NewId(), "1,1,1", Rev()));
            if (e.Any(x => x == null)) { Check(false, "0.6.0 join: placed: " + AgentReject()); return; }
            foreach (Order x in e) Fill(x, 1, 24999);
            long r0 = Rev();
            int as0 = N(agentOut);
            P("{\"type\":\"accountGroup\",\"cid\":\"lv\",\"account\":\"SIM-C\",\"group\":null}");
            Check(Any(agentOut, as0, "{\"type\":\"accountState\",\"account\":\"SIM-C\",\"sim\":true,\"kind\":\"personal\""), "fix 1: a seat that left while holding his trade still gets its accountState (now personal)");
            Check(Rev() > r0 && Last(agentOut, "welcome").Contains("\"seats\":[\"SIM-A\",\"SIM-B\"]"), "0.6.0: SIM-C leaves the group: seatsRev up, a fresh welcome: " + Last(agentOut, "welcome"));
            Check(ChartBridgeAgents.OwnerAgent("SIM-C", "MNQ") == "manrae" && ChartBridgeAgents.AgentOfAccount("SIM-C") == "manrae" && !M.IsEntrySeat("SIM-C") && M.HasSeat("SIM-C"),
                  "0.6.0: holding the agent's trade, SIM-C stays its own and protected until flat");
            Last2();
            P("{\"type\":\"order\",\"cid\":\"pc1\",\"account\":\"SIM-C\",\"root\":\"MNQ\",\"side\":\"buy\",\"kind\":\"limit\",\"qty\":1,\"price\":24999}");
            Check(PageReject().Contains("SIM-C MNQ belongs to agent manrae"), "0.6.0: the page's entry there is refused (the owner lock): " + PageReject());
            Check((ChartBridgeAgents.EntryCheck("agent:manrae", simc, "NQ") ?? "").Contains("agent manrae trades its own account group Lucid (SIM-A, SIM-B) only"), "0.6.0: and no new entry of the agent's own there");
            P("{\"type\":\"accountGroup\",\"cid\":\"jn\",\"account\":\"SIM-D\",\"group\":\"g1\",\"highClose\":50000}");
            long r1 = Rev();
            Check(r1 > Rev() - 1 && r1 > r0 && Last(agentOut, "welcome").Contains("\"seats\":[\"SIM-A\",\"SIM-B\",\"SIM-D\"]") && Last(agentOut, "accountState").Contains("\"account\":\"SIM-D\""),
                  "0.6.0: SIM-D joins: a seat from the next plan (seatsRev up, a fresh welcome and its accountState): " + PageReject());
            A(GPlan(NewId(), "1,1,1", r0));
            Check(AgentReject().Contains("the group changed; size again"), "0.6.0: a plan sized before the change is refused whole");
            et = new DateTime(2026, 10, 9, 15, 55, 0);
            FlattenFills(25000);
            Check(Abc().All(Flat), "0.6.0: flatAt closes the seat that left too");
            Advance(1000);
            Check(!M.HasSeat("SIM-C") && ChartBridgeAgents.OwnerAgent("SIM-C", "MNQ") == null && ChartBridgeAgents.AgentOfAccount("SIM-C") == null, "0.6.0: flat, the seat that left is no longer the agent's");
            int as1 = N(agentOut);
            simc.Items[AccountItem.CashValue] = 49321; Tick(); Tick();
            Check(!Any(agentOut, as1, "{\"type\":\"accountState\",\"account\":\"SIM-C\""), "fix 1: once flat and dropped, it gets no accountState (its balance changed)");
            simc.Items.Remove(AccountItem.CashValue);
            et = new DateTime(2026, 10, 9, 10, 0, 0);
            P("{\"type\":\"accountGroup\",\"cid\":\"j2\",\"account\":\"SIM-D\",\"group\":null}");
            P("{\"type\":\"accountGroup\",\"cid\":\"j3\",\"account\":\"SIM-C\",\"group\":\"g1\"}");
            Check(string.Join(",", ChartBridgeGroups.MembersOf("g1")) == "SIM-A,SIM-B,SIM-C", "0.6.0: the group back to SIM-A, SIM-B, SIM-C: " + PageReject());
        });

        Part("0.6.0 group deleted while exposed", () =>
        {
            GroupFresh();
            Order[] e = PlaceAll(GPlan(NewId(), "1,1,1", Rev()));
            if (e.Any(x => x == null)) { Check(false, "0.6.0 delete: placed: " + AgentReject()); return; }
            foreach (Order x in e) Fill(x, 1, 24999);
            P("{\"type\":\"groupDelete\",\"cid\":\"gdel\",\"group\":\"g1\"}");
            Check(M.GroupId == null && FileText("agent-manrae-account.txt").Contains("account\t-") && Last(agentOut, "welcome").Contains("\"account\":null") && Last(agentOut, "welcome").Contains("\"group\":null,\"seats\":null"),
                  "0.6.0: its group deleted: the agent goes to None (saved, a fresh welcome): " + PageReject());
            Check(Abc().All(a => ChartBridgeAgents.OwnerAgent(a.Name, "MNQ") == "manrae") && Logged("SIM-A, SIM-B, SIM-C still hold its trade: owned and protected until flat, no new entry"),
                  "0.6.0: each seat holding its trade stays the agent's until flat");
            A(GPlan(NewId(), "1,1,1", Rev()));
            Check(AgentReject().Contains("account is None"), "0.6.0: no new entry on None: " + AgentReject());
            et = new DateTime(2026, 10, 9, 15, 55, 0);
            FlattenFills(25000);
            Advance(1000);
            Check(Abc().All(Flat) && Abc().All(a => ChartBridgeAgents.OwnerAgent(a.Name, "MNQ") == null && !M.HasSeat(a.Name)), "0.6.0: flattened at flatAt, then no longer the agent's");
            et = new DateTime(2026, 10, 9, 10, 0, 0);
            WriteGroup("SIM-A", "SIM-B", "SIM-C");
        });

        Part("0.6.0 the 17:00 reset", () =>
        {
            GroupFresh();
            Order[] e = PlaceAll(GPlan(NewId(), "1,1,1", Rev()));
            if (e[1] != null) Fill(e[1], 1, 24999);
            Hold = (kd, o) => kd == "cancel";   // N4: Auto ends at 17:00 here too; the entries' cancels are held, so they still work
            Func<DateTime> was = ChartBridgeBranches.ClockUtc;
            ChartBridgeBranches.Forget();
            try { Gone(Path.Combine(Dir, "daily-reset.txt")); } catch (Exception) { }
            ChartBridgeBranches.ClockUtc = () => new DateTime(2026, 10, 9, 21, 5, 0, DateTimeKind.Utc);   // 17:05 EDT
            try
            {
                int s0 = N(page);
                SteadyAll(); ChartBridgeBranches.Check();
                Check(M.GroupId == "g1" && Any(page, s0, "Daily reset (17:00 ET): agent manrae stays on group Lucid (SIM-A, SIM-B, SIM-C): SIM-A, SIM-B, SIM-C have a position or a working order"),
                      "0.6.0 reset: a seat exposed: the agent stays on its group, the note names the accounts holding something");
                Check(ModeNow() == "shadow", "N4: a group of Sim accounts: Auto is off at 17:00 too: " + ModeNow());
                Hold = null;
                foreach (Order o in e) if (o != null && o != e[1] && IsLive(o)) { o.OrderState = OrderState.Cancelled; Update(o); }
                Close(simb, mnq, 25000);   // its trade closes (an execution), then every seat is flat with nothing working
                SettleAll(); Settle(sima);
                ChartBridgeBranches.ClockUtc = () => new DateTime(2026, 10, 12, 21, 5, 0, DateTimeKind.Utc);   // a Monday, flat
                SteadyAll(); ChartBridgeBranches.Check();
                Check(M.GroupId == null && FileText("agent-manrae-account.txt").Contains("account\t-"), "0.6.0 reset: every seat flat and idle: None");
            }
            finally { ChartBridgeBranches.ClockUtc = was; ChartBridgeBranches.Forget(); }
        });

        Part("0.6.22 a lane keeps its trader through the 17:00 reset (A3)", () =>
        {
            foreach (string type in new[] { "eval", "funded" })
            {
                GroupFresh();
                // the same group, now with its Type (field 12): a lane of Legion
                File.WriteAllText(GroupsFile, ChartBridgeGroups.Header + "\n#\ngroup\tg1\tLucid\ton\t1000\t2000\tintraday\t3000\t50000\t-\t-\t" + type + "\n" +
                    string.Join("", new[] { "SIM-A", "SIM-B", "SIM-C" }.Select(m => "member\t" + m + "\tg1\n")));
                ChartBridgeGroups.StartNow();
                Check(ChartBridgeGroups.TypeOf("g1") == type && ModeNow() == "auto", "0.6.22 A3: the group's Type is " + type + " and the agent is in Auto before the break: " + ModeNow());
                Func<DateTime> was = ChartBridgeBranches.ClockUtc;
                ChartBridgeBranches.Forget();
                try { Gone(Path.Combine(Dir, "daily-reset.txt")); } catch (Exception) { }
                ChartBridgeBranches.ClockUtc = () => new DateTime(2026, 10, 12, 21, 5, 0, DateTimeKind.Utc);   // a Monday, 17:05 EDT, every seat flat and idle
                try
                {
                    SettleAll(); SteadyAll(); ChartBridgeBranches.Check();
                    Check(M.GroupId == "g1" && FileText("agent-manrae-account.txt").Contains("group\tg1"), "0.6.22 A3 (" + type + "): flat and idle, the lane trader stays on its lane group (never None)");
                    Check(ModeNow() == "shadow", "0.6.22 A3 (" + type + "): Auto still ends at 17:00, so the lane is disarmed: " + ModeNow());
                    Check(Logged("agent manrae stays on its lane, group Lucid (SIM-A, SIM-B, SIM-C) (a lane keeps its trader; Auto is off until you arm it)"), "0.6.22 A3 (" + type + "): said once, never silent");
                    Check(ChartBridgeBranches.LaneGroupKept("agent:manrae", "group:g1") && !ChartBridgeBranches.LaneGroupKept("bot", "group:g1") && !ChartBridgeBranches.LaneGroupKept("agent:manrae", "SIM-A"),
                          "0.6.22 A3: only an agent on a typed group is kept (never the bot, never an account)");
                }
                finally { ChartBridgeBranches.ClockUtc = was; ChartBridgeBranches.Forget(); }
            }
            WriteGroup("SIM-A", "SIM-B", "SIM-C");   // back to the group with no Type: the 0.6.0 reset part shows it goes to None
            Check(!ChartBridgeBranches.LaneGroupKept("agent:manrae", "group:g1"), "0.6.22 A3: a group with no Type is not a lane: reset to None as before");
        });

        Part("0.6.0 the copier and the bot", () =>
        {
            GroupFresh();
            ChartBridgeSwitches.Note("copier", "on");
            ChartBridgeCopier.HarnessManual = true;
            ChartBridgeCopier.Start();
            try
            {
                P("{\"type\":\"copierFollower\",\"cid\":\"cf1\",\"account\":\"SIM-A\",\"on\":true,\"qty\":1,\"size\":\"micro\",\"lossLimit\":null}");
                Check(PageReject().Contains("SIM-A is a seat of agent manrae (group Lucid): the copier does not trade it"), "0.6.0: a seat is never a copier follower: " + PageReject());
                P("{\"type\":\"copierSet\",\"cid\":\"cf2\",\"leader\":\"SIM-B\",\"mode\":\"executions\"}");
                Check(PageReject().Contains("SIM-B is a seat of agent manrae (group Lucid): the copier does not trade it"), "0.6.0: nor the copier's leader: " + PageReject());
                P("{\"type\":\"copierFollower\",\"cid\":\"cf3\",\"account\":\"SIM-D\",\"on\":true,\"qty\":1,\"size\":\"micro\",\"lossLimit\":null}");
                P("{\"type\":\"accountGroup\",\"cid\":\"cf4\",\"account\":\"SIM-D\",\"group\":\"g1\"}");
                Check(PageReject().Contains("SIM-D is a copier follower: it cannot join Lucid, which agent manrae trades") && ChartBridgeGroups.GroupOf("SIM-D") == null, "0.6.0: a copier follower cannot join a group an agent trades: " + PageReject());
            }
            finally
            {
                ChartBridgeCopier.Stop(); ChartBridgeCopier.HarnessManual = false; ChartBridgeSwitches.Note("copier", "off");
                File.WriteAllText(Path.Combine(Dir, "copier.txt"), "# made-up\n# touched\n");
            }
            ChartBridgeSwitches.Note("bot", "on");
            ChartBridgeBot.Start(false);
            try
            {
                // release 1 (1.6b): each made the live personal pick first, so the seat and group rules are the ones tried
                simb.Provider = Provider.Rithmic; BotPersonal("SIM-B");
                P("{\"type\":\"botAccount\",\"cid\":\"bt1\",\"account\":\"SIM-B\"}");
                Check(PageReject().Contains("SIM-B is a seat of agent manrae (group Lucid): the bot does not trade it"), "0.6.0: a seat is never the bot's: " + PageReject());
                simb.Provider = Provider.Simulator; simd.Provider = Provider.Rithmic; BotPersonal("SIM-D");
                P("{\"type\":\"botAccount\",\"cid\":\"bt2\",\"account\":\"SIM-D\"}");
                P("{\"type\":\"accountGroup\",\"cid\":\"bt3\",\"account\":\"SIM-D\",\"group\":\"g1\"}");
                Check(PageReject().Contains("SIM-D is the bot's account: it cannot join Lucid, which agent manrae trades") && ChartBridgeGroups.GroupOf("SIM-D") == null, "0.6.0: the bot's account cannot join it: " + PageReject());
                P("{\"type\":\"botAccount\",\"cid\":\"bt4\",\"account\":null}");
            }
            finally { simb.Provider = Provider.Simulator; simd.Provider = Provider.Simulator; BotPersonal(null); ChartBridgeBot.Stop(); ChartBridgeSwitches.Note("bot", "off"); }
        });

        Part("0.6.0 restart recovery", () =>
        {
            GroupFresh();
            Order[] e = PlaceAll(GPlan(NewId(), "1,2,1", Rev()));
            if (e.Any(x => x == null)) { Check(false, "0.6.0 restart: placed: " + AgentReject()); return; }
            Fill(e[0], 1, 24999); Fill(e[1], 2, 24999); Fill(e[2], 1, 24999);
            P("{\"type\":\"accountGroup\",\"cid\":\"rr1\",\"account\":\"SIM-C\",\"group\":null}");
            Restart();
            Check(M.HasSeat("SIM-C") && !M.IsEntrySeat("SIM-C") && Abc().All(a => ChartBridgeAgents.OwnerAgent(a.Name, "MNQ") == "manrae"),
                  "0.6.0: after a restart the day file's #seat lines bring back each seat's trade, the one that left the group too");
            Check(agentOut.Any(x => x.StartsWith("{\"type\":\"position\",\"account\":\"SIM-C\",\"root\":\"MNQ\",\"qty\":1")), "0.6.0: the snapshot covers every seat it follows");
            SettleAll(); Settle(sima);
            Advance(1000);
            Check(!M.HasSeat("SIM-C"), "0.6.0: flat: the seat that left is dropped");
            P("{\"type\":\"accountGroup\",\"cid\":\"rr2\",\"account\":\"SIM-C\",\"group\":\"g1\"}");
        });

        Part("0.6.0 maxTrades and maxLosses per plan", () =>
        {
            GroupFresh();
            P(Rules("NQ,MNQ", ",\"maxQtyNQ\":2,\"maxQtyMNQ\":20", "09:45", "15:00", "15:55", 1800, 2, 1));
            Check(FileText("agent-manrae-rules.txt").Contains("maxTrades\t2") && FileText("agent-manrae-rules.txt").Contains("maxLosses\t1"), "0.6.0: maxTrades 2, maxLosses 1: " + PageReject());
            Order[] e = PlaceAll(GPlan(NewId(), "1,1,1", Rev()));
            if (e.Any(x => x == null)) { Check(false, "0.6.0 counts: placed: " + AgentReject()); return; }
            foreach (Order x in e) Fill(x, 1, 24999);
            Close(sima, mnq, 24997); Close(simb, mnq, 25003); Close(simc, mnq, 25003);   // -4, +8, +8: one seat lost, the plan won
            string st = Last(agentOut, "agentState");
            Check(st.Contains("\"trades\":1,\"losses\":0,\"pnlToday\":12,"), "0.6.0 Q3 a: one plan is one trade; the group's net is above 0: no loss: " + st);
            e = PlaceAll(GPlan(NewId(), "1,1,1", Rev()));
            if (e.Any(x => x == null)) { Check(false, "0.6.0 counts: placed again: " + AgentReject()); return; }
            foreach (Order x in e) Fill(x, 1, 24999);
            int s0 = N(page);
            Close(sima, mnq, 24997); Close(simb, mnq, 24997);
            Check(Last(agentOut, "agentState").Contains("\"losses\":0,"), "0.6.0: a loss counts only once every seat of the plan has closed");
            Close(simc, mnq, 25000);   // -4, -4, +2: the group's net is -6
            st = Last(agentOut, "agentState");
            Check(st.Contains("\"trades\":2,\"losses\":1,\"pnlToday\":6,") && st.Contains("1 losing trades today (maxLosses 1)") && Any(page, s0, "Agent manrae stands down: 1 losing trades today"),
                  "0.6.0 Q3 a: the group's net below 0 is one loss; maxLosses stands it down, said when the last seat closed (itself a gain): " + st);
            A(GPlan(NewId(), "1,1,1", Rev()));
            Check(AgentReject().Contains("agent manrae has made 2 trades today (maxTrades 2)"), "0.6.0: maxTrades counts plans, not seats: " + AgentReject());
        });

        // 0.6.7 (Anthony 2026-10-22): a member on the group's bench stays a seat (seat order unchanged) and sits out every plan: welcome
        // says which (benched), a bench change puts seatsRev up, and a size sent for it anyway places nothing there
        Part("0.6.7 a benched seat", () =>
        {
            File.WriteAllText(GroupsFile, ChartBridgeGroups.Header + "\n#\ngroup\tg1\tLucid\ton\t1000\t2000\tintraday\t3000\t50000\t-\nmember\tSIM-A\tg1\nmember\tSIM-B\tg1\tbenched\nmember\tSIM-C\tg1\n");
            ChartBridgeGroups.StartNow();
            GroupFresh();
            long rev = Rev();
            string w = Last(agentOut, "welcome");
            Check(w.Contains("\"seats\":[\"SIM-A\",\"SIM-B\",\"SIM-C\"]") && w.Contains("\"benched\":[\"SIM-B\"]"), "0.6.7: welcome keeps every seat in order and names the benched one: " + w);
            int a0 = N(agentOut);
            Order[] e = PlaceAll(GPlan(NewId(), "2,3,1", rev));
            List<string> ans = AnswersFrom(a0);
            Check(e[0] != null && e[0].Quantity == 2 && e[1] == null && e[2] != null && e[2].Quantity == 1 && ans.Any(x => x.Contains("\"text\":\"not in this trade: benched\",\"account\":\"SIM-B\"")),
                  "0.6.7: a size sent for the benched seat places nothing there (\"benched\"); the others take the plan: " + string.Join(" | ", ans));
            Check(Last(agentOut, "agentState").Contains("{\"account\":\"SIM-B\",\"owns\":false,\"position\":null,\"pnlToday\":0,\"trades\":0,\"out\":\"benched\"}"), "0.6.7: agentState.seats: SIM-B out, benched");
            // back from the bench (flat, nothing working): seatsRev up, welcome with no benched
            foreach (Account x in Abc()) foreach (Order o in x.Orders.ToList()) if (IsLive(o)) o.OrderState = OrderState.Cancelled;
            File.WriteAllText(GroupsFile, ChartBridgeGroups.Header + "\n#\ngroup\tg1\tLucid\ton\t1000\t2000\tintraday\t3000\t50000\t-\nmember\tSIM-A\tg1\nmember\tSIM-B\tg1\nmember\tSIM-C\tg1\n");
            ChartBridgeGroups.StartNow();
            ChartBridgeAgents.AccountStatesChanged();
            Check(Rev() > rev && !Last(agentOut, "welcome").Contains("\"benched\""), "0.6.7: off the bench: seatsRev up (" + rev + " to " + Rev() + "), welcome with no benched");
            WriteGroup("SIM-A", "SIM-B", "SIM-C");
        });

        Part("0.6.0 clean up", () =>
        {
            try { Gone(GroupsFile); } catch (Exception) { }
            ChartBridgeGroups.StartNow();
            SettleAll(); Settle(sima);
        });
    }

    // 0.6.0: an agent's seat object (ChartBridgeAgent.Seat: its ledger, Sticky, Flats), for the checks that look inside.
    static object SeatObj(ChartBridgeAgent a, string account)
    {
        System.Collections.IDictionary seats = (System.Collections.IDictionary)typeof(ChartBridgeAgent).GetField("Seats", BindingFlags.NonPublic | BindingFlags.Instance).GetValue(a);
        return seats[account];
    }

    // 0.6.3 (review HIGH 1): the daily reset acts only on accounts Connected for a few seconds; the harness's are, unless a case says not
    static void SteadyAll() { Dictionary<Account, double> cs = (Dictionary<Account, double>)typeof(ChartBridgeOrders).GetField("ConnectedSince", BindingFlags.NonPublic | BindingFlags.Static).GetValue(null); lock (cs) foreach (Account a in Account.All) if (a.Connection != null && a.Connection.Status == ConnectionStatus.Connected) cs[a] = 0; }
    static void Part(string name, Action body) { try { body(); } catch (Exception ex) { Check(false, name + " threw: " + ex.GetType().Name + ": " + ex.Message); } }
    static void ClearMoves() { ((System.Collections.IDictionary)typeof(ChartBridgeOrders).GetField("Moves", PS).GetValue(null)).Clear(); }
    static HashSet<string> ReplayedSet() { return (HashSet<string>)typeof(ChartBridgeServer).GetField("Replayed", PS).GetValue(null); }
    static string HelloMsg() { return "{\"type\":\"agentHello\",\"name\":\"Manrae\",\"build\":\"sample-build-1\"}"; }
    static string OrderMsgWithId(List<string> l, string id) { lock (l) for (int i = l.Count - 1; i >= 0; i--) if (l[i].StartsWith("{\"type\":\"order\"") && l[i].Contains("\"id\":\"" + id + "\"")) return l[i]; return ""; }
    static void Fills(Order o, string oid, double price)
    {
        int pos = PosOf(o.Account, o.Instrument);
        o.OrderId = oid; o.Filled = o.Quantity; o.AverageFillPrice = price; o.OrderState = OrderState.Filled; Update(o);
        bool buy = o.OrderAction == OrderAction.Buy;
        Deliver(o.Account.Name, o.Instrument, buy ? MarketPosition.Long : MarketPosition.Short, o.Quantity, price, oid);
        SetPos(o.Account, o.Instrument, pos + (buy ? o.Quantity : -o.Quantity));
        ClearMoves();
    }

    static void Round3()
    {
        sime = Account.All.First(x => x.Name == "SIM-E");

        // 10.1: agentState carries its session and is sent again whenever a field changes, owns included, at once
        Part("10.1", () =>
        {
            Fresh();
            Order e = PlacedOn(sime, Good(NewId()));
            Fill(e, 1, 24999);
            List<Order> legs = Legs(sime, e);
            Check(legs.Count == 2 && legs.All(o => o.Name.StartsWith("CB#" + Tag(e) + " ")), "the legs of an agent entry carry the entry's tag (v2 naming): " + string.Join(" | ", legs.Select(o => o.Name)));
            Check(Last(agentOut, "agentState").Contains("\"owns\":true") && Regex.IsMatch(Last(agentOut, "agentState"), "\"session\":\"2026-10-09\",\"groupStandDown\":null,\"groupType\":null\\}$"), "10.1: agentState after the fill: owns true, session 2026-10-09: " + Last(agentOut, "agentState"));
            Order stop = legs.First(o => o.Name.Contains(" stop ")), target = legs.First(o => o.Name.Contains(" target "));
            target.OrderId = "T31"; target.Filled = 1; target.AverageFillPrice = 25003; target.OrderState = OrderState.Filled; Update(target);
            Deliver("SIM-E", mnq, MarketPosition.Short, 1, 25003, "T31");
            SetPos(sime, mnq, 0);
            ClearMoves();
            Check(Last(agentOut, "agentState").Contains("\"owns\":true"), "10.1: the trade closed, its stop still works: owns true");
            stop.OrderState = OrderState.Cancelled; Update(stop);   // no timer pass
            Check(Last(agentOut, "agentState").Contains("\"owns\":false") && Last(agentOut, "agentState").Contains("\"trades\":1"), "10.1: the stop cancelled after the close: agentState at once, owns false: " + Last(agentOut, "agentState"));
            int k = Count(agentOut, "agentState");
            Advance(2000);
            Check(Count(agentOut, "agentState") == k, "10.1: nothing changed for two timer passes: no agentState again");
            et = new DateTime(2026, 10, 9, 18, 1, 0);
            Advance(1000);
            Check(Last(agentOut, "agentState").Contains("\"session\":\"2026-10-10\"") && Last(agentOut, "agentState").Contains("\"trades\":0"), "10.1: at 18:00 the session rolls: agentState with the new session and its counters: " + Last(agentOut, "agentState"));
            et = new DateTime(2026, 10, 9, 10, 0, 0);
        });

        // 10.2 and 10.3: exec carries cbId and role; the flat close and the protective exit are named ag:<id> with their roles
        Part("10.2", () =>
        {
            Fresh();
            Order e = PlacedOn(sime, Good(NewId()));
            string eid = ChartBridgeOrders.AgentKnownId(e);
            Fill(e, 1, 24999);   // the order event first (ChartBridge forgets a done order's id), then the execution
            string ex = Last(agentOut, "exec");
            Check(eid != null && ex.Contains("\"cbId\":\"" + eid + "\"") && ex.Contains(",\"role\":\"entry\",\"planId\":") && OrderMsgWithId(agentOut, eid) != "", "10.2: the entry's exec carries its cbId (as its order messages) and role entry: " + ex);
            Order target = Legs(sime, e).First(o => o.Name.Contains(" target "));
            string tid = ChartBridgeOrders.AgentKnownId(target);
            // section 10 item 6: the agent's order messages carry orderName (NinjaTrader's name); name stays the instrument; pages as before
            Order stopLeg = Legs(sime, e).First(o => o.Name.Contains(" stop "));
            string sid = ChartBridgeOrders.AgentKnownId(stopLeg);
            string em = OrderMsgWithId(agentOut, eid), sm = OrderMsgWithId(agentOut, sid), tm = OrderMsgWithId(agentOut, tid);
            Check(em.Contains("\"name\":\"MNQ 12-26\"") && em.EndsWith(",\"orderName\":\"" + e.Name + "\"}") && Regex.IsMatch(e.Name, "^CB#[0-9a-f]{8} ag:manrae s8 t16$") &&
                  sm.EndsWith(",\"orderName\":\"CB#" + Tag(e) + " stop f1 q1 p24999\"}") && tm.EndsWith(",\"orderName\":\"CB#" + Tag(e) + " target f1 q1 p24999\"}"),
                  "10.6: orderName on the agent's order messages: the entry " + e.Name + ", its legs with the same tag: " + sm + " | " + tm);
            Check(OrderMsgWithId(page, eid) != "" && !OrderMsgWithId(page, eid).Contains("orderName") && !OrderMsgWithId(page, sid).Contains("orderName"), "10.6: the pages' order messages are unchanged (no orderName)");
            Fills(target, "T32", 25003);
            ex = Last(agentOut, "exec");
            Check(ex.Contains("\"cbId\":\"" + tid + "\"") && ex.Contains("\"role\":\"target\""), "10.2: a target's exec: its cbId, role target: " + ex);
            foreach (Order o in Live(sime)) { o.OrderState = OrderState.Cancelled; Update(o); }

            e = PlacedOn(sime, Good(NewId()));
            Fill(e, 1, 24999);
            et = new DateTime(2026, 10, 9, 15, 55, 0);
            Advance(5000);
            Order fl;
            lock (sime.Orders) fl = sime.Orders.LastOrDefault(o => (o.Name ?? "").EndsWith(" ag:manrae flat"));
            string fid = fl != null ? ChartBridgeOrders.AgentKnownId(fl) : null;
            Check(fl != null && OrderMsgWithId(agentOut, fid).Contains("\"role\":\"flat\"") && OrderMsgWithId(agentOut, fid).Contains("\"orderName\":\"" + fl.Name + "\""), "10.3: the flat close \"CB#<tag> ag:manrae flat\" has role flat in the agent's order message: " + (fl != null ? fl.Name + " " + OrderMsgWithId(agentOut, fid) : "none"));
            Check(fl != null && OrderMsgWithId(page, fid).Contains("\"role\":\"other\""), "10.3: the page's order message is as before (role other): " + OrderMsgWithId(page, fid ?? "-"));
            if (fl != null)
            {
                Fills(fl, "F32", 25000);
                ex = Last(agentOut, "exec");
                Check(ex.Contains("\"cbId\":\"" + fid + "\"") && ex.Contains("\"role\":\"flat\""), "10.2: the flat close's exec: role flat: " + ex);
            }
            et = new DateTime(2026, 10, 9, 10, 0, 0);
        });

        Part("10.3 protect", () =>
        {
            Fresh();
            Order e = PlacedOn(sime, Plan(NewId(), "MNQ", "buy", "limit", "24999", 2, 8, 16, 600));
            ChartBridgeOrders.NoteLast("MNQ", 24996);   // the stop level (24,997) already traded when the fill is handled
            Fill(e, 1, 24999);
            lock (sime.Executions) sime.Executions.Add(new Execution { Order = e, OrderId = e.OrderId, Instrument = mnq, MarketPosition = MarketPosition.Long, Quantity = 1, Price = 24999, Time = DateTime.Now, ExecutionId = "XP1" });   // NinjaTrader's list of it
            Order px;
            lock (sime.Orders) px = sime.Orders.LastOrDefault(o => (o.Name ?? "").Contains(" protect "));
            Check(px != null && px.Name == "CB#" + Tag(e) + " ag:manrae protect f1" && px.OrderType == OrderType.Market && ChartBridgeAgents.AgentOf(px) == "manrae",
                  "10.3: an agent entry's protective exit is named \"CB#<tag> ag:manrae protect f1\" (at most 43 characters): " + (px != null ? px.Name : "none"));
            string pid = px != null ? ChartBridgeOrders.AgentKnownId(px) : null;
            Check(px != null && OrderMsgWithId(agentOut, pid).Contains("\"role\":\"protect\"") && OrderMsgWithId(agentOut, pid).Contains("\"orderName\":\"" + px.Name + "\"") && OrderMsgWithId(page, pid).Contains("\"role\":\"other\""), "10.3: role protect (and its orderName) to the agent, other to the pages (unchanged)");
            if (px == null) return;
            Fills(px, "P33", 24996);
            Check(Last(agentOut, "exec").Contains("\"role\":\"protect\""), "10.2: the protective exit's exec: role protect");
            // a restart: the exit's name still counts the contract it covered, so the next fill gets legs for its own contract only
            ChartBridgeOrders.Clear();
            ChartBridgeOrders.LoadPlansNow();
            foreach (Account x in Account.All) ChartBridgeOrders.SeedNoted(x);
            Restart();
            Last2();
            Fill(e, 2, 24999);
            List<Order> legs = Legs(sime, e).Where(IsLive).ToList();
            Check(legs.Count == 2 && legs.All(o => o.Name.Contains(" f2 q1 ")), "10.3: after a restart the protective exit's contract stays covered: the second fill's legs are f2 q1: " + string.Join(" | ", legs.Select(o => o.Name)));
            // the exit alarm still knows it: a protect exit NinjaTrader rejects
            foreach (Order o in Live(sime)) { o.OrderState = OrderState.Cancelled; Update(o); }
            SetPos(sime, mnq, 0);
            Fresh();
            e = PlacedOn(sime, Good(NewId()));
            if (e == null) { Check(false, "10.3: an entry was placed: " + AgentReject()); return; }
            ChartBridgeOrders.NoteLast("MNQ", 24996);
            int s0 = N(page);
            Fill(e, 1, 24999);
            lock (sime.Orders) px = sime.Orders.LastOrDefault(o => (o.Name ?? "").Contains(" protect "));
            if (px != null) { px.OrderState = OrderState.Rejected; Update(px); }
            Check(px != null && Any(page, s0, "the market EXIT was REJECTED"), "10.3: a protective exit NinjaTrader rejects raises the exit alarm");
            Last2();
        });

        // 10.4: the snapshot after hello covers welcome's served roots exactly, then ends with "snapshot"
        Part("10.4", () =>
        {
            Fresh();
            Order e = PlacedOn(sime, Good(NewId()));
            Fill(e, 1, 24999);
            int n = N(agentOut);
            A(HelloMsg());
            List<string> got;
            lock (agentOut) got = agentOut.Skip(n).ToList();
            List<string> pos = got.Where(x => x.StartsWith("{\"type\":\"position\"")).ToList(), ord = got.Where(x => x.StartsWith("{\"type\":\"order\"")).ToList();
            Check(got.Count == 8 && got[0].StartsWith("{\"type\":\"welcome\"") && got[1].StartsWith("{\"type\":\"agentState\"") && pos.Count == 2 && pos.Any(x => x.Contains("\"root\":\"NQ\",\"qty\":0,")) &&
                  pos.Any(x => x.Contains("\"root\":\"MNQ\",\"qty\":1,")) && ord.Count == 2 && got[6] == "{\"type\":\"snapshot\",\"roots\":[\"NQ\",\"MNQ\"]}" &&
                  got[7].StartsWith("{\"type\":\"accountState\",\"account\":\"SIM-E\","),
                  "10.4: welcome, agentState, a position per root (flat included), its stop and target, then snapshot, then (0.5.8) accountState: " + string.Join(" | ", got.Select(x => x.Length > 60 ? x.Substring(0, 60) : x)));
            Instrument nqI = Named()["NQ"];
            Named().Remove("NQ");   // NQ not served (NinjaTrader has not found the contract)
            try
            {
                n = N(agentOut);
                A(HelloMsg());
                lock (agentOut) got = agentOut.Skip(n).ToList();
                Check(!got[0].Contains("\"root\":\"NQ\"") && got[0].Contains("\"root\":\"MNQ\"") && !got.Any(x => x.StartsWith("{\"type\":\"position\"") && x.Contains("\"NQ\"")) &&
                      got[got.Count - 2] == "{\"type\":\"snapshot\",\"roots\":[\"MNQ\"]}" && got.Last().StartsWith("{\"type\":\"accountState\""), "10.4: a root not served: welcome lists only MNQ, the snapshot covers only MNQ (then accountState): " + got[got.Count - 2]);
            }
            finally { Named()["NQ"] = nqI; }
        });

        // reviewer B, nit 1: a failed first read is a clash at once; the bot's copy never starts as Sim101
        Part("B nit 1", () =>
        {
            Fresh();
            string bf = Path.Combine(Dir, "bot-account.txt");
            File.WriteAllLines(bf, new[] { "# made-up", "# test", "a line ChartBridge does not understand" });
            Restart();
            Check(M.AccountConflict() != null && M.AccountConflict().Contains("bot-account.txt cannot be read or understood"), "B nit 1: bot-account.txt unreadable at the first read: a clash at once: " + M.AccountConflict());
            File.WriteAllLines(bf, new[] { "# made-up", "# test", "account\tSIM-Z" });
            File.SetLastWriteTimeUtc(bf, DateTime.UtcNow.AddSeconds(5));
            Advance(500);
            Check(M.AccountConflict() == null, "B nit 1: read again: no clash");
            ChartBridgeAgents.CopierReadFault = () => "made-up sharing violation";
            Restart();
            Check(M.AccountConflict() != null && M.AccountConflict().Contains("copier.txt cannot be read"), "B nit 1: copier.txt unreadable at the first read: a clash at once: " + M.AccountConflict());
            ChartBridgeAgents.CopierReadFault = null;
            Advance(500);
            Check(M.AccountConflict() == null, "B nit 1: copier.txt read again: no clash");
        });

        // reviewer B, nit 2: refused plans held back are told by the timer within about a second, with no plan after them
        Part("B nit 2", () =>
        {
            Fresh();
            int pp = Count(page, "agentPlan");
            for (int i = 0; i < 4; i++) M.OnMessage(ac, Plan(NewId(), "MNQ", "buy", "limit", "24999", 99, 8, 16, 600));
            Check(Count(page, "agentPlan") == pp + 1, "B nit 2: four refused plans in one instant: one shown");
            Advance(1500);
            Check(Count(page, "agentPlan") == pp + 2 && Last(page, "agentPlan").Contains("(and 2 more refused plans in the second before, not shown)"), "B nit 2: the timer shows the latest held one with the count of the rest: " + Last(page, "agentPlan"));
        });

        // reviewer B, nit 3: appending a plan id and writing the day file whole never lose an id; a sharing violation is tried again
        Part("B nit 3", () =>
        {
            Fresh();
            string day = Path.Combine(Dir, "agent-manrae-day.txt");
            MethodInfo save = typeof(ChartBridgeAgent).GetMethod("SaveDay", BindingFlags.NonPublic | BindingFlags.Instance);
            bool stop = false;
            System.Threading.Thread t = new System.Threading.Thread(() => { while (!stop) { try { save.Invoke(M, null); } catch (Exception) { } } });
            t.Start();
            List<string> ids = new List<string>();
            for (int i = 0; i < 120; i++) { string id = NewId(); ids.Add(id); A(Plan(id, "MNQ", "buy", "limit", "24999", 99, 8, 16, 600)); }
            stop = true; t.Join();
            string[] lines = File.ReadAllLines(day);
            int missing = ids.Count(x => !lines.Contains("plan\t" + x));
            Check(missing == 0, "B nit 3: 120 ids appended while the file is written whole again and again: none lost (" + missing + " missing)");
            string last = NewId();
            FileStream held = new FileStream(day, FileMode.Open, FileAccess.ReadWrite, FileShare.None);   // a virus scanner, for a moment
            System.Threading.Thread rel = new System.Threading.Thread(() => { System.Threading.Thread.Sleep(10); held.Dispose(); });
            rel.Start();
            A(Plan(last, "MNQ", "buy", "limit", "24999", 99, 8, 16, 600));
            rel.Join();
            Check(File.ReadAllLines(day).Contains("plan\t" + last), "B nit 3: a sharing violation is tried again briefly: the id is in the file");
        });

        // reviewer B, nit 5: a record is checked only once the session's executions were read again (WatchAccounts' CatchUp)
        // reviewer A, A3: a record dropped while the account holds a position there: an error every 60 s until that pair is flat
        Part("B nit 5 and A3", () =>
        {
            Fresh();
            File.WriteAllLines(Path.Combine(Dir, "agent-manrae-day.txt"), new[] { "# made-up", "# test", "session\t2026-10-09", "trade\tabcdef12\topen" });
            ReplayedSet().Remove("SIM-E");
            SetPos(sime, mnq, 1);   // a position there (not the agent's: no order of its listed)
            ClearMoves();
            Restart();
            int s0 = N(page);
            Advance(8000);
            Check(FileText("agent-manrae-day.txt").Contains("trade\tabcdef12\topen"), "B nit 5: before the replay is through the record is kept (no 5 s timer)");
            ReplayedSet().Add("SIM-E");
            Advance(1000);
            Check(!FileText("agent-manrae-day.txt").Contains("abcdef12"), "B nit 5: after the replay a record nothing matches is dropped");
            string lost = "agent manrae had an open trade on SIM-E MNQ and its legs are gone; ChartBridge no longer treats the position as the agent's: flatten or protect it by hand";
            int e1 = page.Skip(s0).Count(x => x.Contains("\"level\":\"error\"") && x.Contains(lost));
            Check(e1 == 1, "A3: dropped with a position there: a status error (" + e1 + ")");
            Advance(61000);
            int e2 = page.Skip(s0).Count(x => x.Contains(lost));
            Check(e2 == 2, "A3: repeated every 60 s (" + e2 + ")");
            Check(ChartBridgeAgents.EntryCheck("page", sime, "MNQ") == null, "A3: ownership is not restored: the page may trade the pair");
            SetPos(sime, mnq, 0);
            ClearMoves();
            Advance(61000);
            Check(page.Skip(s0).Count(x => x.Contains(lost)) == 2, "A3: once the pair is flat, no more");
        });

        // reviewer A, A4: after 10 tries an error, then every 30 s; never while the account is not Connected
        Part("A4", () =>
        {
            Fresh();
            et = new DateTime(2026, 10, 9, 14, 58, 0);
            Order e = PlacedOn(sime, Plan(NewId(), "MNQ", "buy", "limit", "24999", 1, 8, 16, 60));
            if (e == null) { Check(false, "A4: an entry was placed: " + AgentReject()); return; }
            Hold = (kd, o) => kd == "cancel";
            int c0 = sime.Calls.Count, s0 = N(page);
            et = new DateTime(2026, 10, 9, 15, 0, 0);
            Func<int> tries = () => sime.Calls.Skip(c0).Count(x => x == "cancel " + e.Name);
            Advance(30000);
            Check(tries() == 10 && Any(page, s0, "is still not confirmed after 10 tries"), "A4: 10 tries in about 30 s, then a status error (" + tries() + ")");
            Advance(27000);
            Check(tries() == 10, "A4: then not again for 30 s (" + tries() + ")");
            Advance(2000);
            Check(tries() == 11, "A4: the 11th try 30 s after the 10th (" + tries() + ")");
            sime.Connection.Status = ConnectionStatus.Disconnected;
            Advance(65000);
            Check(tries() == 11, "A4: never sent while the account is not Connected (" + tries() + ")");
            sime.Connection.Status = ConnectionStatus.Connected;
            Advance(1000);
            Check(tries() == 12, "A4: sent again once it is Connected (" + tries() + ")");
            Hold = null;
            foreach (Order o in Live(sime)) { o.OrderState = OrderState.Cancelled; Update(o); }
            et = new DateTime(2026, 10, 9, 10, 0, 0);
        });

        // reviewer A, A1 (RA9): the account leaves the list, the agent's position ends meanwhile and Anthony holds his own short 2
        Part("A1", () =>
        {
            Fresh();
            Order e = PlacedOn(sime, Good(NewId()));
            if (e == null) { Check(false, "A1: an entry was placed: " + AgentReject()); return; }
            Fill(e, 1, 24999);
            Hold = (kd, o) => kd == "cancel";
            et = new DateTime(2026, 10, 9, 15, 55, 0);
            Advance(1000);
            Account.All.Remove(sime);
            Advance(5000);
            Hold = null;
            foreach (Order o in Live(sime)) { o.OrderState = OrderState.Cancelled; Update(o); }
            SetPos(sime, mnq, -2);   // his own short 2, placed elsewhere while NinjaTrader did not list the account
            ClearMoves();
            et = new DateTime(2026, 10, 12, 19, 0, 0);   // Monday 19:00: the market open
            int c9 = sime.Calls.Count, s0 = N(page);
            Account.All.Add(sime);
            Advance(8000);   // 0.6.3 (audit C8): back in the list, it is looked at again only once settled (3 s), then the usual grace
            List<string> s9 = sime.Calls.Skip(c9).ToList();
            Check(!s9.Any(c => c.Contains(" ag:manrae flat ")) && Any(page, s0, "SIM-E MNQ is no longer agent manrae's: ChartBridge did not close it"),
                  "A1 (RA9): back in the list, his short 2 is not the agent's: the job ends with a warning, nothing closed: " + string.Join(" | ", s9));
            Check(Any(page, s0, "agent manrae had an open trade on SIM-E MNQ and its legs are gone"), "A1: the agent's open trade the account holds the other side of is dropped, with the error");
            SetPos(sime, mnq, 0); ClearMoves();
            Advance(1000);
            et = new DateTime(2026, 10, 9, 10, 0, 0);

            // the close never exceeds the agent's own trade, even when the account holds more
            Fresh();
            e = PlacedOn(sime, Good(NewId()));
            Fill(e, 1, 24999);
            SetPos(sime, mnq, 3);   // 2 more bought in NinjaTrader itself
            ClearMoves();
            int c1 = sime.Calls.Count;
            et = new DateTime(2026, 10, 9, 15, 55, 0);
            Advance(5000);
            List<string> s1 = sime.Calls.Skip(c1).Where(c => c.Contains(" ag:manrae flat ")).ToList();
            Check(s1.Count == 1 && s1[0].Contains(" ag:manrae flat Sell Market 1 "), "A1: the close is the agent's 1, not the account's 3: " + string.Join(" | ", s1));
            SetPos(sime, mnq, 0); ClearMoves();
            foreach (Order o in Live(sime)) { o.OrderState = OrderState.Cancelled; Update(o); }
            Advance(1000);
            et = new DateTime(2026, 10, 9, 10, 0, 0);
        });

        // reviewer A, A2: a weekday's shut hour (17:00 to 18:00): nothing sent; at the open the flatten goes on
        Part("A2", () =>
        {
            Fresh();
            Order e = PlacedOn(sime, Good(NewId()));
            if (e == null) { Check(false, "A2: an entry was placed: " + AgentReject()); return; }
            Fill(e, 1, 24999);
            et = new DateTime(2026, 10, 12, 17, 30, 0);   // Monday 17:30: the market shut
            int c0 = sime.Calls.Count;
            Advance(5000);
            Check(sime.Calls.Count == c0 && Legs(sime, e).Count(IsLive) == 2, "A2: Monday 17:30: nothing sent, its stop and target stay");
            et = new DateTime(2026, 10, 12, 18, 0, 30);
            Advance(5000);
            Check(sime.Calls.Skip(c0).Any(c => c.Contains(" ag:manrae flat Sell Market 1 ")), "A2: at 18:00 the market opens: the flatten cancels and closes");
            Check(!ChartBridgeAgents.MarketShut(new DateTime(2026, 10, 11, 18, 0, 0)) && ChartBridgeAgents.MarketShut(new DateTime(2026, 10, 11, 17, 59, 0)) && ChartBridgeAgents.MarketShut(new DateTime(2026, 10, 10, 12, 0, 0)) &&
                  ChartBridgeAgents.MarketShut(new DateTime(2026, 10, 9, 17, 0, 0)) && !ChartBridgeAgents.MarketShut(new DateTime(2026, 10, 9, 16, 59, 0)), "A2: the shut hours: Friday 17:00 to Sunday 18:00, weekdays 17:00 to 18:00");
            SetPos(sime, mnq, 0); ClearMoves();
            Advance(1000);
            et = new DateTime(2026, 10, 9, 10, 0, 0);
        });

        // reviewer A, A5: the served contract rolls; the agent's own trade is on the old month: the flatten closes it there
        Part("A5", () =>
        {
            Fresh();
            Order e = PlacedOn(sime, Good(NewId()));
            if (e == null) { Check(false, "A5: an entry was placed: " + AgentReject()); return; }
            Fill(e, 1, 24999);
            Instrument march = new Instrument { FullName = "MNQ 03-27", MasterInstrument = mnq.MasterInstrument };
            Named()["MNQ"] = march;   // ChartBridge now serves the next month
            try
            {
                int c0 = sime.Calls.Count;
                et = new DateTime(2026, 10, 9, 15, 55, 0);
                Advance(5000);
                Order fl;
                lock (sime.Orders) fl = sime.Orders.LastOrDefault(o => (o.Name ?? "").EndsWith(" ag:manrae flat"));
                Check(fl != null && fl.Instrument == mnq && fl.Quantity == 1 && fl.OrderAction == OrderAction.Sell && sime.Calls.Skip(c0).Any(c => c.StartsWith("cancel CB#" + Tag(e) + " stop")),
                      "A5: the old month (MNQ 12-26) the agent's trade holds: its legs cancelled and closed there: " + (fl != null ? fl.Instrument.FullName : "no close"));
            }
            finally { Named()["MNQ"] = mnq; }
            SetPos(sime, mnq, 0); ClearMoves();
            foreach (Order o in Live(sime)) { o.OrderState = OrderState.Cancelled; Update(o); }
            Advance(1000);
            et = new DateTime(2026, 10, 9, 10, 0, 0);
        });
        foreach (Account x in Account.All.ToList()) Settle(x);
    }

    // ------------------------------------------------------------ round 4: contract section 10 items 7 to 9, reviewer A's C1 to C5
    static void StaleLast(string root, double ageMs) { ((Dictionary<string, double[]>)typeof(ChartBridgeOrders).GetField("Last", PS).GetValue(null))[root] = new double[] { 25000, ChartBridgeTime.NowUtcMs() - ageMs }; }
    static Order NtOrder(Account a, OrderAction side, int qty, string name, string oid)
    {
        Order o = a.CreateOrder(mnq, side, OrderType.Market, OrderEntry.Manual, TimeInForce.Day, qty, 0, 0, "", name, NinjaTrader.Core.Globals.MaxDate, null);
        o.OrderId = oid;
        lock (a.Orders) a.Orders.Add(o);
        return o;
    }

    static void Round4()
    {
        sime = Account.All.First(x => x.Name == "SIM-E");

        // item 7: while it owns the pair, every fill there reaches the agent, its own or not
        Part("10.7", () =>
        {
            Fresh();
            Order e = PlacedOn(sime, Good(NewId()));
            if (e == null) { Check(false, "10.7: an entry was placed: " + AgentReject()); return; }
            Fill(e, 1, 24999);
            int n = N(agentOut);
            Order nt = NtOrder(sime, OrderAction.Sell, 1, "Close", "NTC71");   // Anthony closes it in NinjaTrader itself
            nt.Filled = 1; nt.AverageFillPrice = 25001; nt.OrderState = OrderState.Filled; Update(nt);
            Deliver("SIM-E", mnq, MarketPosition.Short, 1, 25001, "NTC71");
            SetPos(sime, mnq, 0); ClearMoves();
            string ex;
            lock (agentOut) ex = agentOut.Skip(n).LastOrDefault(x => x.StartsWith("{\"type\":\"exec\"")) ?? "";
            Check(ex.Contains("\"p\":25001") && ex.Contains(",\"cbId\":null,\"role\":\"other\",\"planId\":"), "10.7: a close made in NinjaTrader on its pair reaches the agent: role other, cbId null: " + ex);
            Check(Last(agentOut, "agentState").Contains("\"pnlToday\":4"), "10.7: and its trade is booked closed (4 dollars): " + Last(agentOut, "agentState"));
            foreach (Order o in Live(sime)) { o.OrderState = OrderState.Cancelled; Update(o); }
            Advance(1000);
            n = N(agentOut);
            Order nt2 = NtOrder(sime, OrderAction.Buy, 1, "Entry", "NTC72");   // the pair no longer the agent's: his own fill there
            nt2.Filled = 1; nt2.OrderState = OrderState.Filled; Update(nt2);
            Deliver("SIM-E", mnq, MarketPosition.Long, 1, 25000, "NTC72");
            Check(!Any(agentOut, n, "\"type\":\"exec\""), "10.7: a fill on a pair it does not own is not sent to it");
            SetPos(sime, mnq, 0); ClearMoves();
            // a page market order on its pair (named "CB#<tag> s0 t0", an entry name for the page) reaches it as role other
            Order e2 = PlacedOn(sime, Good(NewId()));
            if (e2 == null) { Check(false, "10.7: an entry was placed: " + AgentReject()); return; }
            Fill(e2, 1, 24999);
            Order pg = NtOrder(sime, OrderAction.Sell, 1, "CB#0a0b0c0d s0 t0", "PG71");
            string pid = ChartBridgeOrders.AgentIdFor(pg);
            n = N(agentOut);
            pg.Filled = 1; pg.AverageFillPrice = 25002; pg.OrderState = OrderState.Filled; Update(pg);
            Deliver("SIM-E", mnq, MarketPosition.Short, 1, 25002, "PG71");
            SetPos(sime, mnq, 0); ClearMoves();
            lock (agentOut) ex = agentOut.Skip(n).LastOrDefault(x => x.StartsWith("{\"type\":\"exec\"")) ?? "";
            Check(ex.Contains(",\"cbId\":\"" + pid + "\",\"role\":\"other\",\"planId\":"), "10.7: a page order's fill on its pair: role other (not entry), with the page's cbId: " + ex);
            foreach (Order o in Live(sime)) { o.OrderState = OrderState.Cancelled; Update(o); }
            Advance(1000);
            SetPos(sime, mnq, 0); ClearMoves();
        });

        // item 8: welcome.rules carries the caps really enforced, and goes again when one changes
        Part("10.8", () =>
        {
            Fresh();
            int capWas = ChartBridgeOrders.CapFor("NQ");
            try
            {
                int w0 = Count(agentOut, "welcome");
                ChartBridgeOrders.ReadConfig("maxQty.NQ", "1");   // 0.5.3: NQ, since an agent's MNQ cap is its own 20 whatever config.txt says
                ChartBridgeOrders.MaxBracketTicks = 40; ChartBridgeOrders.MaxTicksAway = 30;
                Advance(500);
                string w = Last(agentOut, "welcome");
                Check(Count(agentOut, "welcome") == w0 + 1 && w.Contains("\"maxQty\":{\"NQ\":1,\"MNQ\":20}") && w.Contains("\"maxBracketTicks\":40,\"maxTicksAway\":30}"),
                      "10.8: config.txt's NQ cap 1 and its bracket and distance limits: welcome again with the caps enforced: " + w);
                Advance(1000);
                Check(Count(agentOut, "welcome") == w0 + 1, "10.8: nothing changed: no welcome again");
                A(Plan(NewId(), "NQ", "buy", "limit", "24999", 2, 8, 16, 600));
                Check(AgentReject().Contains("qty"), "10.8: what is enforced is as before: 2 NQ refused at the cap of 1: " + AgentReject());
                Check(Last(page, "agent").Contains("\"maxQty\":{\"NQ\":2,\"MNQ\":20}"), "10.8: the pages' strip keeps the agent's own rules");
            }
            finally { ChartBridgeOrders.ReadConfig("maxQty.NQ", capWas.ToString(CultureInfo.InvariantCulture)); ChartBridgeOrders.MaxBracketTicks = 0; ChartBridgeOrders.MaxTicksAway = 0; }
            Advance(500);
        });

        // 0.5.3 (Anthony 2026-10-10): the agents' MNQ cap of 20 ships with ChartBridge, and an agent's MNQ entry never reads
        // config.txt's maxQty.MNQ: it is capped by its own rule and the hard ceiling only. The page keeps config.txt's cap (the
        // line, or 1 with no line). Other roots for agents as before. A maxQty.MNQ line, with agents on, is said once at start.
        Part("0.5.3 shipped cap", () =>
        {
            Fresh();
            int capWas = ChartBridgeOrders.CapFor("MNQ");
            int logWas;
            try
            {
                ChartBridgeOrders.MaxQty.Remove("MNQ");   // this PC's config.txt has no maxQty.MNQ line
                Check(ChartBridgeOrders.AgentCap("MNQ") == 40 && ChartBridgeOrders.CapFor("MNQ") == 1, "0.5.3: no maxQty.MNQ line: an agent's MNQ cap is 40 (0.8.0; 20 before), the page's stays 1");
                Check(ChartBridgeOrders.AgentCap("ES") == 1 && ChartBridgeOrders.AgentCap("NQ") == 5 && ChartBridgeOrders.CapFor("NQ") == 5, "0.5.3: only MNQ ships: ES with no line stays 1; NQ's line holds for both");
                Advance(500);
                Check(Last(agentOut, "welcome").Contains("\"maxQty\":{\"NQ\":2,\"MNQ\":20}"), "0.5.3: welcome.rules: MNQ 20 enforced: " + Last(agentOut, "welcome"));
                Order e = PlacedOn(sime, Plan(NewId(), "MNQ", "buy", "limit", "24999", 20, 27, 54, 600));
                Check(e != null && e.Quantity == 20 && e.OrderAction == OrderAction.Buy, "0.5.3: an agent's 20 MNQ entry risking $270 is placed: " + (e != null ? e.Quantity + " " + e.Name : AgentReject()));
                Settle(sime);
                Advance(1000);
                Order g3o;
                string g3 = ChartBridgeOrders.PlaceAgentEntry("manrae", "{\"type\":\"order\",\"account\":\"SIM-E\",\"root\":\"MNQ\",\"side\":\"buy\",\"kind\":\"limit\",\"qty\":21,\"price\":24999,\"bracket\":{\"stop\":8,\"target\":16}}", out g3o);
                Check(g3 == "qty 21 is over the MNQ cap of 20 (agent manrae's maxQty for MNQ)" && g3o == null, "0.5.3 review: gate 3's words for an agent's MNQ at its default rule name that rule (0.8.0: 20, under the ceiling of 40; the ceiling before), never maxQty.MNQ: " + g3);
                A(Plan(NewId(), "MNQ", "buy", "limit", "24999", 21, 8, 16, 600));
                Check(AgentReject().Contains("qty must be a whole number from 1 to 20 (agent manrae's maxQty for MNQ)"), "0.5.3: 21 MNQ is still over the agent's default rule of 20 (plan check 4 names it; 0.8.0: the rule, the ceiling is 40): " + AgentReject());
                int calls = sim.Calls.Count;
                P("{\"type\":\"order\",\"cid\":\"q53\",\"account\":\"Sim101\",\"root\":\"MNQ\",\"side\":\"buy\",\"kind\":\"market\",\"qty\":2,\"bracket\":{\"stop\":8,\"target\":16}}");
                Check(PageReject().Contains("qty 2 is over the MNQ cap of 1 (maxQty.MNQ in config.txt)") && sim.Calls.Count == calls, "0.5.3: the page's own MNQ order keeps the cap of 1: " + PageReject());
                logWas = LogCount();
                ChartBridgeAgents.NoteConfigCaps();
                Check(LogCount() == logWas, "0.5.3: no maxQty.MNQ line: nothing to say at start");
                // a maxQty.MNQ line on this PC: the page's cap only; the agent keeps its own 20
                ChartBridgeOrders.ReadConfig("maxQty.MNQ", "5");
                Check(ChartBridgeOrders.AgentCap("MNQ") == 40 && ChartBridgeOrders.CapFor("MNQ") == 5, "0.5.3: maxQty.MNQ = 5: the page's cap is 5, the agent's stays 40 (0.8.0; 20 before)");
                Advance(500);
                Check(Last(agentOut, "welcome").Contains("\"maxQty\":{\"NQ\":2,\"MNQ\":20}"), "0.5.3: welcome.rules: still MNQ 20 with the line: " + Last(agentOut, "welcome"));
                Order e6 = PlacedOn(sime, Plan(NewId(), "MNQ", "buy", "limit", "24999", 6, 8, 16, 600));
                Check(e6 != null && e6.Quantity == 6, "0.5.3: an agent's 6 MNQ entry is placed above the line's 5: " + (e6 != null ? e6.Quantity + " " + e6.Name : AgentReject()));
                Settle(sime);
                Advance(1000);
                A(Plan(NewId(), "MNQ", "buy", "limit", "24999", 21, 8, 16, 600));
                Check(AgentReject().Contains("qty must be a whole number from 1 to 20"), "0.5.3: with the line, refused only above 20: " + AgentReject());
                P("{\"type\":\"agentRules\",\"cid\":\"r53\",\"agent\":\"manrae\",\"roots\":\"NQ,MNQ\",\"maxQtyNQ\":2,\"maxQtyMNQ\":10,\"entryFrom\":\"09:45\",\"entryUntil\":\"15:00\",\"flatAt\":\"15:55\",\"maxExpireSec\":1800,\"maxTrades\":0,\"maxLosses\":0}");
                A(Plan(NewId(), "MNQ", "buy", "limit", "24999", 11, 8, 16, 600));
                Check(AgentReject().Contains("qty must be a whole number from 1 to 10 (agent manrae's maxQty for MNQ)"), "0.5.3: or above its own rule (10): " + AgentReject());
                g3 = ChartBridgeOrders.PlaceAgentEntry("manrae", "{\"type\":\"order\",\"account\":\"SIM-E\",\"root\":\"MNQ\",\"side\":\"buy\",\"kind\":\"limit\",\"qty\":11,\"price\":24999,\"bracket\":{\"stop\":8,\"target\":16}}", out g3o);
                Check(g3 == "qty 11 is over the MNQ cap of 10 (agent manrae's maxQty for MNQ)" && g3o == null, "0.5.3 review: gate 3's words name the agent's own rule (10) when that applied, with the line of 5: " + g3);
                calls = sim.Calls.Count;
                P("{\"type\":\"order\",\"cid\":\"q56\",\"account\":\"Sim101\",\"root\":\"MNQ\",\"side\":\"buy\",\"kind\":\"market\",\"qty\":6,\"bracket\":{\"stop\":8,\"target\":16}}");
                Check(PageReject().Contains("qty 6 is over the MNQ cap of 5 (maxQty.MNQ in config.txt)") && sim.Calls.Count == calls, "0.5.3: the page is still refused above the line's 5: " + PageReject());
                ChartBridgeAgents.NoteConfigCaps();
                Check(Logged("config.txt: maxQty.MNQ = 5 caps the page's and the copier's MNQ orders only (release 1: the bot uses its size from the Bot tab); agents use their own MNQ cap of 40 (with the agent's rule and the hard ceiling)"),   // 0.8.0: 40 (20 before)
                      "0.5.3: the line is said in the Output window: it caps the page only");
            }
            finally { ChartBridgeOrders.ReadConfig("maxQty.MNQ", capWas.ToString(CultureInfo.InvariantCulture)); Settle(sime); }
            Advance(500);
        });

        // 0.5.3 review: Anthony cuts an agent's 20 MNQ from the page while config.txt's cap for the page is 1 (no maxQty.MNQ line).
        // A page market order that only reduces it is an exit: it skips gate 3's per-order qty check, and gate 3's position count
        // is held to the agent's cap (20), not the page's 1. More than the position, or an add, is refused by the owner lock.
        Part("0.5.3 review: a page exit from an agent's position", () =>
        {
            Fresh();
            int capWas = ChartBridgeOrders.CapFor("MNQ");
            try
            {
                ChartBridgeOrders.MaxQty.Remove("MNQ");
                Check(ChartBridgeOrders.CapFor("MNQ") == 1, "0.5.3 review: no maxQty.MNQ line: the page's MNQ cap is 1");
                Advance(500);
                Order e = PlacedOn(sime, Plan(NewId(), "MNQ", "buy", "limit", "24999", 20, 27, 54, 600));
                Check(e != null && e.Quantity == 20, "0.5.3 review: the agent's 20 MNQ entry is placed: " + (e != null ? e.Quantity + " " + e.Name : AgentReject()));
                if (e == null) return;
                // 0.5.3 review: Anthony cuts the agent's 20 MNQ from the page while config.txt's cap for the page is 1
                Fill(e, 20, 24999);
                Check(PosOf(sime, mnq) == 20 && Legs(sime, e).Count == 2, "0.5.3 review: the agent is long 20 MNQ with its stop and target");
                int n0;
                lock (sime.Orders) n0 = sime.Orders.Count;
                P("{\"type\":\"order\",\"cid\":\"x5\",\"account\":\"SIM-E\",\"root\":\"MNQ\",\"side\":\"sell\",\"kind\":\"market\",\"qty\":5}");
                Order cut;
                lock (sime.Orders) cut = sime.Orders.Skip(n0).FirstOrDefault(o => o.OrderType == OrderType.Market && o.OrderAction == OrderAction.Sell);
                Check(cut != null && cut.Quantity == 5 && !PageReject().Contains("\"x5\""), "0.5.3 review: the page sells 5 of the agent's 20: placed (an exit skips the per-order qty check; the page's cap is 1): " + (cut != null ? "sell " + cut.Quantity : PageReject()));
                // still working: a second exit may not add up past the position (its stop and target 20, the first exit 5, this one 16)
                lock (sime.Orders) n0 = sime.Orders.Count;
                P("{\"type\":\"order\",\"cid\":\"x16\",\"account\":\"SIM-E\",\"root\":\"MNQ\",\"side\":\"sell\",\"kind\":\"market\",\"qty\":16}");
                Check(PageReject().Contains("\"x16\"") && PageReject().Contains("this exit would close 21 MNQ contracts (working exits 5, this order 16) of agent manrae's position of 20: an exit closes at most the position (use Flatten to close it all)") && sime.Orders.Count == n0,
                      "0.5.3 review: a second exit that would add up past the position: refused: " + PageReject());
                if (cut != null) { cut.OrderState = OrderState.Cancelled; Update(cut); }
                lock (sime.Orders) n0 = sime.Orders.Count;
                P("{\"type\":\"order\",\"cid\":\"x25\",\"account\":\"SIM-E\",\"root\":\"MNQ\",\"side\":\"sell\",\"kind\":\"market\",\"qty\":25}");
                Check(PageReject().Contains("\"x25\"") && PageReject().Contains("SIM-E MNQ belongs to agent manrae: use Flatten, or move its stop or target") && sime.Orders.Count == n0,
                      "0.5.3 review: the page sells 25 of a long 20: refused, not capped (more than the position is no exit; it would open a short on the agent's pair, the owner lock): " + PageReject());
                P("{\"type\":\"order\",\"cid\":\"xb\",\"account\":\"SIM-E\",\"root\":\"MNQ\",\"side\":\"buy\",\"kind\":\"market\",\"qty\":1}");
                Check(PageReject().Contains("\"xb\"") && PageReject().Contains("SIM-E MNQ belongs to agent manrae") && sime.Orders.Count == n0, "0.5.3 review: a page buy while the agent is long 20: refused (adds are never an exit): " + PageReject());
            }
            finally { ChartBridgeOrders.ReadConfig("maxQty.MNQ", capWas.ToString(CultureInfo.InvariantCulture)); Settle(sime); }
            Advance(500);
        });

        // 0.5.3 re-review (M1): an agent that holds less than its cap. Page exits still working count against the position, so two
        // quick exits can never flip it (long 5: sell 5 twice, the second refused; sell 3 then 2, both placed; 3 then 3, refused).
        Part("0.5.3 re-review: page exits on a position below the agent's cap", () =>
        {
            Fresh();
            int capWas = ChartBridgeOrders.CapFor("MNQ");
            try
            {
                ChartBridgeOrders.MaxQty.Remove("MNQ");
                Advance(500);
                Order e = PlacedOn(sime, Plan(NewId(), "MNQ", "buy", "limit", "24999", 5, 8, 16, 600));
                Check(e != null && e.Quantity == 5, "0.5.3 re-review: the agent's 5 MNQ entry is placed: " + (e != null ? e.Quantity + " " + e.Name : AgentReject()));
                if (e == null) return;
                Fill(e, 5, 24999);
                Check(PosOf(sime, mnq) == 5 && Legs(sime, e).Count == 2, "0.5.3 re-review: the agent is long 5 MNQ with its stop and target");
                int k = 0;
                Func<int, Order> sell = q =>
                {
                    int n;
                    lock (sime.Orders) n = sime.Orders.Count;
                    string cid = "h" + (++k);
                    P("{\"type\":\"order\",\"cid\":\"" + cid + "\",\"account\":\"SIM-E\",\"root\":\"MNQ\",\"side\":\"sell\",\"kind\":\"market\",\"qty\":" + q + "}");
                    lock (sime.Orders) return sime.Orders.Skip(n).FirstOrDefault(o => o.OrderType == OrderType.Market && o.OrderAction == OrderAction.Sell);
                };
                Action clear = () => { foreach (Order o in Live(sime).Where(o => o.OrderType == OrderType.Market).ToList()) { o.OrderState = OrderState.Cancelled; Update(o); } };
                Order a1 = sell(5), a2 = sell(5);
                Check(a1 != null && a1.Quantity == 5, "0.5.3 re-review: long 5: the page sells 5: placed: " + (a1 != null ? "sell " + a1.Quantity : PageReject()));
                Check(a2 == null && PageReject().Contains("this exit would close 10 MNQ contracts (working exits 5, this order 5) of agent manrae's position of 5: an exit closes at most the position"),
                      "0.5.3 re-review: long 5, the first sell of 5 still working: a second sell of 5 is refused (it would flip the position): " + PageReject());
                clear();
                Order b1 = sell(3), b2 = sell(2);
                Check(b1 != null && b1.Quantity == 3 && b2 != null && b2.Quantity == 2, "0.5.3 re-review: long 5: sell 3 then sell 2: both placed: " + (b2 != null ? "sell 3, sell 2" : PageReject()));
                clear();
                Order c1 = sell(3), c2 = sell(3);
                Check(c1 != null && c1.Quantity == 3 && c2 == null && PageReject().Contains("this exit would close 6 MNQ contracts (working exits 3, this order 3) of agent manrae's position of 5"),
                      "0.5.3 re-review: long 5: sell 3 then sell 3: the second is refused: " + PageReject());
                clear();
            }
            finally { ChartBridgeOrders.ReadConfig("maxQty.MNQ", capWas.ToString(CultureInfo.InvariantCulture)); Settle(sime); }
            Advance(500);
        });

        // C1: no leg is cancelled while the market is not trading in fact
        Part("C1 not trading", () =>
        {
            Fresh();
            Order e = PlacedOn(sime, Good(NewId()));
            if (e == null) { Check(false, "C1: an entry was placed: " + AgentReject()); return; }
            Fill(e, 1, 24999);
            StaleLast("MNQ", 60000);   // an early close: no trade for a minute
            et = new DateTime(2026, 10, 9, 15, 55, 0);
            int c0 = sime.Calls.Count, s0 = N(page);
            Advance(12000);
            Check(sime.Calls.Count == c0 && Legs(sime, e).Count(IsLive) == 2 && Any(page, s0, "market not trading: the stop and target stay"), "C1: market not trading: nothing cancelled, NOT FLAT says the stop and target stay");
            Last2();
            Advance(5000);
            Check(sime.Calls.Skip(c0).Any(c => c.Contains(" ag:manrae flat Sell Market 1 ")), "C1: trading again: the flatten cancels and closes");
            SetPos(sime, mnq, 0); ClearMoves();
            et = new DateTime(2026, 10, 9, 10, 0, 0);
        });

        // 0.6.3 (review HIGH 1): a caught-up reset at start never puts a branch on None while its account is not known yet
        Part("0.6.3 H1 not listed at start", () =>
        {
            Fresh();
            Order e = PlacedOn(sime, Good(NewId()));
            if (e == null) { Check(false, "H1: an entry was placed: " + AgentReject()); return; }
            Fill(e, 1, 24999);
            Func<DateTime> was = ChartBridgeBranches.ClockUtc;
            string rf = Path.Combine(Dir, "daily-reset.txt");
            File.WriteAllLines(rf, new[] { "# t", "# t", "day\t2026-10-08" });
            lock (Account.All) Account.All.Remove(sime);   // NinjaTrader just started: the broker connection is not up yet
            bool back = false;
            try
            {
                et = new DateTime(2026, 10, 12, 9, 0, 0);
                Restart();
                ChartBridgeBranches.Forget();
                ChartBridgeBranches.ClockUtc = () => new DateTime(2026, 10, 12, 13, 0, 0, DateTimeKind.Utc);   // Monday 09:00 EDT
                int s0 = N(page);
                SteadyAll(); ChartBridgeBranches.Check();
                Check(M.Account == "SIM-E" && Any(page, s0, "agent manrae stays on SIM-E for now: SIM-E is not in NinjaTrader yet, so its positions and orders are not known; its reset runs once they are") &&
                      File.ReadAllText(rf).Contains("day\t2026-10-11") && File.ReadAllText(rf).Contains("pending\tagent:manrae"),
                      "0.6.3 H1: SIM-E not listed at the caught-up reset: manrae keeps SIM-E, said, and kept pending (daily-reset.txt)");
                ChartBridgeBranches.Forget();   // a restart before it is listed: still pending (from the file)
                SteadyAll(); ChartBridgeBranches.Check();
                Check(M.Account == "SIM-E" && File.ReadAllText(rf).Contains("pending\tagent:manrae"), "0.6.3 H1: a restart keeps it pending");
                Check(File.ReadAllText(rf).Contains("missed\t2026-10-11"), "0.6.3 LOW D: the caught-up day is saved with the pending lines");
                lock (Account.All) Account.All.Add(sime); back = true;
                int s1 = N(page);
                SteadyAll(); ChartBridgeBranches.Check();
                Check(Any(page, s1, "Daily reset (17:00 ET, caught up now: ChartBridge was not running at 17:00 ET on 2026-10-11): agent manrae stays on SIM-E"), "0.6.3 LOW D: retried after a restart, it still says caught up");
                Check(M.Account == "SIM-E" && Any(page, s1, "agent manrae stays on SIM-E: it has a position or a working order there") && !File.ReadAllText(rf).Contains("pending\tagent:manrae"),
                      "0.6.3 H1: listed with its position: the reset runs now and keeps SIM-E (a position), nothing pending");
            }
            finally { if (!back) lock (Account.All) Account.All.Add(sime); ChartBridgeBranches.ClockUtc = was; ChartBridgeBranches.Forget(); }
            et = new DateTime(2026, 10, 12, 16, 0, 0);
            int c0 = sime.Calls.Count;
            Last2();
            Advance(12000);
            Check(sime.Calls.Skip(c0).Any(c => c.Contains(" ag:manrae flat Sell Market 1 ")), "0.6.3 H1: and its flat time still closes it: " + string.Join(" | ", sime.Calls.Skip(c0)));
            SetPos(sime, mnq, 0); ClearMoves(); Advance(6000);
            et = new DateTime(2026, 10, 9, 10, 0, 0);
        });

        // 0.6.3 (review HIGH 1): woken from sleep: the account listed but not Connected, then only just Connected: pending; settled and flat: None
        Part("0.6.3 H1 wake", () =>
        {
            Fresh();
            Func<DateTime> was = ChartBridgeBranches.ClockUtc;
            string rf = Path.Combine(Dir, "daily-reset.txt");
            File.WriteAllLines(rf, new[] { "# t", "# t", "day\t2026-10-11" });
            Dictionary<Account, double> cs = (Dictionary<Account, double>)typeof(ChartBridgeOrders).GetField("ConnectedSince", PS).GetValue(null);
            try
            {
                ChartBridgeBranches.Forget();
                ChartBridgeBranches.ClockUtc = () => new DateTime(2026, 10, 13, 12, 0, 0, DateTimeKind.Utc);   // Tuesday 08:00 EDT: the 12th's 17:00 was missed
                sime.Connection.Status = ConnectionStatus.ConnectionLost;
                int s0 = N(page);
                SteadyAll(); ChartBridgeBranches.Check();
                Check(M.Account == "SIM-E" && Any(page, s0, "agent manrae stays on SIM-E for now: SIM-E is not Connected"), "0.6.3 H1: woken, SIM-E not Connected yet: manrae keeps SIM-E, pending");
                sime.Connection.Status = ConnectionStatus.Connected;
                lock (cs) cs.Remove(sime);   // Connected this moment
                ChartBridgeBranches.Check();
                Check(M.Account == "SIM-E" && File.ReadAllText(rf).Contains("pending\tagent:manrae"), "0.6.3 H1: only just Connected: still pending (it settles first)");
                lock (cs) cs[sime] = ChartBridgeTime.NowUtcMs() - 10000;   // Connected 10 s ago: past the old 3 s, short of SteadyMs
                ChartBridgeBranches.Check();
                Check(M.Account == "SIM-E" && File.ReadAllText(rf).Contains("pending\tagent:manrae") && ChartBridgeBranches.SettleMs == ChartBridgeOrders.SteadyMs,
                      "0.6.3 MED B: Connected 10 s: still pending (the reset waits SteadyMs, 30 s, as the rest of ChartBridge: a position can arrive late)");
                Mode("manrae", "auto");
                A(Good(NewId()));
                Check(AgentReject().Contains("waiting for the daily reset: SIM-E was agent manrae's account before the 17:00 ET reset and is not known yet") &&
                      Last(agentOut, "agentState").Contains("\"standDown\":\"waiting for the daily reset: SIM-E"),
                      "0.6.3 LOW C: while its reset is pending a plan is refused, and the status says it waits for the daily reset: " + AgentReject());
                // 0.6.3 (review round 2, MED A, the review's probe 5): Anthony chooses on the page while manrae's reset is pending: his choice wins
                File.WriteAllLines(Path.Combine(Dir, "daily-reset.txt.keep"), File.ReadAllLines(rf));
                P(AccountMsg("manrae", "SIM-D"));
                Check(M.Account == "SIM-D" && !File.ReadAllText(rf).Contains("pending\tagent:manrae") && Logged("daily reset: agent:manrae's account was chosen on the page: its pending reset is dropped"),
                      "0.6.3 MED A: SIM-D chosen on the page while the reset is pending: the pending line goes: " + PageReject());
                lock (cs) cs[sime] = 0;
                ChartBridgeBranches.Check(); ChartBridgeBranches.Check();
                Check(M.Account == "SIM-D", "0.6.3 MED A: the next checks never undo his choice (still SIM-D)");
                P(AccountMsg("manrae", "SIM-E"));
                File.WriteAllLines(rf, File.ReadAllLines(Path.Combine(Dir, "daily-reset.txt.keep"))); Gone(Path.Combine(Dir, "daily-reset.txt.keep"));
                ChartBridgeBranches.Forget();
                lock (cs) cs.Remove(sime);
                ChartBridgeBranches.Check();   // pending again from the file (only just connected)
                lock (cs) cs[sime] = 0;   // Connected for a while now
                int s1 = N(page);
                ChartBridgeBranches.Check();
                Check(M.Account == "-" && Any(page, s1, "agent manrae is on None now") && !File.ReadAllText(rf).Contains("pending\tagent:manrae"), "0.6.3 H1: settled and flat: None now, the pending line gone");
            }
            finally { sime.Connection.Status = ConnectionStatus.Connected; lock (cs) cs[sime] = 0; ChartBridgeBranches.ClockUtc = was; ChartBridgeBranches.Forget(); }
            P(AccountMsg("manrae", "SIM-E")); P(AccountMsg("demob", "SIM-B"));   // the caught-up reset put both on None
            Check(M.Account == "SIM-E" && D.Account == "SIM-B", "0.6.3 H1: back on SIM-E and SIM-B for the cases after: " + PageReject());
            Mode("manrae", "auto");
        });

        // 0.6.3 (audit C10): the laptop wakes at 16:40 with a position: the flatten names the real time, not 15:55
        Part("0.6.3 C10 late", () =>
        {
            Fresh();
            Order e = PlacedOn(sime, Good(NewId()));
            if (e == null) { Check(false, "0.6.3 C10: an entry was placed: " + AgentReject()); return; }
            Fill(e, 1, 24999);
            Last2();
            et = new DateTime(2026, 10, 9, 15, 55, 30);   // within a minute of 15:55: as before
            int s0 = N(page);
            Advance(1000);
            Check(Any(page, s0, "manrae flattened at 15:55 by its rules") && !Any(page, s0, "flat time passed"), "0.6.3 C10: on time (within a minute): \"flattened at 15:55\" as before");
            SetPos(sime, mnq, 0); ClearMoves(); Advance(6000);
            et = new DateTime(2026, 10, 9, 10, 0, 0);
            Fresh();
            Order e2 = PlacedOn(sime, Good(NewId()));
            if (e2 == null) { Check(false, "0.6.3 C10: a second entry was placed: " + AgentReject()); return; }
            Fill(e2, 1, 24999);
            Last2();
            et = new DateTime(2026, 10, 9, 16, 40, 0);   // asleep from before 15:55 to 16:40
            int s1 = N(page);
            Advance(1000);
            Check(Any(page, s1, "manrae flattened at 16:40 by its rules (its 15:55 flat time passed while ChartBridge was not running or not watching)") && !Any(page, s1, "flattened at 15:55"),
                  "0.6.3 C10: woken at 16:40: the flatten names 16:40 and why");
            SetPos(sime, mnq, 0); ClearMoves(); Advance(6000);
            et = new DateTime(2026, 10, 9, 10, 0, 0);
        });

        // 0.6.3 (audit C7, Anthony's decision): at the flat time with the data feed down, the account Connected and the market open by
        // the calendar, the flatten goes anyway and says why; the account not Connected: nothing can go, the text names the feed
        Part("0.6.3 C7 feed down", () =>
        {
            FieldInfo fd = typeof(ChartBridgeServer).GetField("feedDown", PS);
            try
            {
                Fresh();
                Order e = PlacedOn(sime, Good(NewId()));
                if (e == null) { Check(false, "0.6.3 C7: an entry was placed: " + AgentReject()); return; }
                Fill(e, 1, 24999);
                StaleLast("MNQ", 60000);
                fd.SetValue(null, 1);   // NinjaTrader's data connection lost; the order connection still up
                sime.Connection.Status = ConnectionStatus.ConnectionLost;
                et = new DateTime(2026, 10, 9, 15, 55, 0);
                int c0 = sime.Calls.Count, s0 = N(page);
                Advance(12000);
                Check(sime.Calls.Count == c0 && Legs(sime, e).Count(IsLive) == 2 && Any(page, s0, "no trade seen for 5 s: NinjaTrader's data feed is down and SIM-E is not Connected, so ChartBridge cannot close it now; act in NinjaTrader now"),
                      "0.6.3 C7: feed down and the account not Connected: nothing sent, NOT FLAT names the feed loss (not a halt)");
                sime.Connection.Status = ConnectionStatus.Connected;
                int c1 = sime.Calls.Count, s1 = N(page);
                Advance(6000);
                Check(sime.Calls.Skip(c1).Any(c => c.Contains(" ag:manrae flat Sell Market 1 ")) && Any(page, s1, "with NinjaTrader's data feed down: no trade seen for 5 s because the data connection is lost, the account is Connected and the market is open by the calendar, so the close goes without a fresh price"),
                      "0.6.3 C7: feed down, the account Connected, the market open by the calendar: the flatten goes anyway and says why: " + string.Join(" | ", sime.Calls.Skip(c1)));
                Check(!Any(page, s1, "market not trading"), "0.6.3 C7: never called a halt while the feed is down");
                SetPos(sime, mnq, 0); ClearMoves();
                // 0.6.3 (review MED 4, the review's probe 3): the agent's own flatten mid-session with the feed down waits for a trade, as in 0.6.2
                Fresh();
                Order e3 = PlacedOn(sime, Good(NewId()));
                if (e3 == null) { Check(false, "0.6.3 MED 4: an entry was placed: " + AgentReject()); return; }
                Fill(e3, 1, 24999);
                StaleLast("MNQ", 60000);
                et = new DateTime(2026, 10, 9, 11, 0, 0);
                Mode("manrae", "auto");
                int c3 = sime.Calls.Count, s3 = N(page);
                A("{\"type\":\"flatten\"}");
                Advance(12000);
                Check(sime.Calls.Count == c3 && !Any(page, s3, "with NinjaTrader's data feed down: no trade seen") && Any(page, s3, "NinjaTrader's data feed is down (not the flat time, so it waits for a trade)"),
                      "0.6.3 MED 4: the agent's own flatten at 11:00 with the feed down: nothing sent (it waits for a trade), said: " + string.Join(" | ", sime.Calls.Skip(c3)));
                fd.SetValue(null, 0);
                Last2(); Advance(5000);
                Check(sime.Calls.Skip(c3).Any(c => c.Contains(" ag:manrae flat Sell Market 1 ")), "0.6.3 MED 4: trading again: it closes");
                SetPos(sime, mnq, 0); ClearMoves();
                fd.SetValue(null, 1);
                // the feed up and no trade: a real halt, as before
                fd.SetValue(null, 0);
                Fresh();
                Order e2 = PlacedOn(sime, Good(NewId()));
                if (e2 == null) { Check(false, "0.6.3 C7: a second entry was placed: " + AgentReject()); return; }
                Fill(e2, 1, 24999);
                StaleLast("MNQ", 60000);
                et = new DateTime(2026, 10, 9, 15, 55, 0);
                int c2 = sime.Calls.Count, s2 = N(page);
                Advance(12000);
                Check(sime.Calls.Count == c2 && Any(page, s2, "market not trading: the stop and target stay"), "0.6.3 C7: the feed up and no trade: a real halt, nothing cancelled (as before)");
                Last2(); Advance(5000);
                SetPos(sime, mnq, 0); ClearMoves();
                // 0.6.3 (review LOW 9): a start with no trade ever (feedDown never set): from the start time it counts as feed down
                FieldInfo ft = typeof(ChartBridgeServer).GetField("firstTradeUtcTicks", PS), fl = typeof(ChartBridgeServer).GetField("listeningSinceUtcTicks", PS);
                long ftWas = (long)ft.GetValue(null), flWas = (long)fl.GetValue(null);
                try
                {
                    DateTime nowNt = (DateTime)typeof(ChartBridgeServer).GetMethod("NowNt", PS).Invoke(null, null);
                    ft.SetValue(null, 0L); fl.SetValue(null, ChartBridgeTime.ToUtc(nowNt).Ticks - TimeSpan.TicksPerMinute);   // listening for a minute, no trade ever
                    Check(ChartBridgeServer.FeedDown, "0.6.3 LOW 9: no trade since the start a minute ago: the feed counts as down");
                    fl.SetValue(null, ChartBridgeTime.ToUtc(nowNt).Ticks - TimeSpan.TicksPerSecond);
                    Check(!ChartBridgeServer.FeedDown, "0.6.3 LOW 9: a second after the start: not yet");
                    fl.SetValue(null, ChartBridgeTime.ToUtc(nowNt).Ticks - TimeSpan.TicksPerMinute);
                    et = new DateTime(2026, 10, 9, 10, 0, 0);
                    Fresh();
                    Order e4 = PlacedOn(sime, Good(NewId()));
                    if (e4 == null) { Check(false, "0.6.3 LOW 9: an entry was placed: " + AgentReject()); return; }
                    Fill(e4, 1, 24999);
                    StaleLast("MNQ", 60000);
                    et = new DateTime(2026, 10, 9, 15, 55, 0);
                    int c4 = sime.Calls.Count, s4 = N(page);
                    Advance(6000);
                    Check(sime.Calls.Skip(c4).Any(c => c.Contains(" ag:manrae flat Sell Market 1 ")) && Any(page, s4, "with NinjaTrader's data feed down"),
                          "0.6.3 LOW 9: no data since the start, the flat time, the account Connected: the flatten goes and says the feed is down");
                    SetPos(sime, mnq, 0); ClearMoves();
                }
                finally { ft.SetValue(null, ftWas); fl.SetValue(null, flWas); }
            }
            finally { fd.SetValue(null, 0); sime.Connection.Status = ConnectionStatus.Connected; et = new DateTime(2026, 10, 9, 10, 0, 0); }
        });

        // C1: the shut hours arrive after its legs were cancelled: its stop goes back at the agent's stop price, said truthfully
        Part("C1 shut", () =>
        {
            Fresh();
            Order e = PlacedOn(sime, Good(NewId()));
            if (e == null) { Check(false, "C1: an entry was placed: " + AgentReject()); return; }
            Fill(e, 1, 24999);
            et = new DateTime(2026, 10, 12, 16, 59, 59);   // Monday, one second before the shut hour
            Hold = (kd, o) => kd == "submit" && (o.Name ?? "").EndsWith(" ag:manrae flat");   // the close does not reach the market in time
            Advance(1000);
            Hold = null;
            foreach (Order o in Live(sime).Where(x => (x.Name ?? "").EndsWith(" ag:manrae flat"))) { o.OrderState = OrderState.Rejected; Update(o); }   // rejected: the market shut
            Check(Legs(sime, e).Count(IsLive) == 0 && PosOf(sime, mnq) == 1, "C1 setup: its legs cancelled, the close rejected, still long 1");
            et = new DateTime(2026, 10, 12, 17, 0, 30);
            int s0 = N(page);
            Advance(11000);
            Order rs;
            lock (sime.Orders) rs = sime.Orders.LastOrDefault(o => IsLive(o) && (o.Name ?? "") == "CB#" + Tag(e) + " ag:manrae stop p24997");
            Check(rs != null && rs.OrderType == OrderType.StopMarket && rs.OrderAction == OrderAction.Sell && rs.Quantity == 1 && rs.StopPrice == 24997,
                  "C1: over the shut market its stop is placed again at 24997 (\"CB#<tag> ag:manrae stop p24997\")");
            Check(rs != null && OrderMsgWithId(agentOut, ChartBridgeOrders.AgentKnownId(rs)).Contains("\"role\":\"stop\""), "C1: role stop in the agent's order message");
            Check(Any(page, s0, "ChartBridge placed its stop again at 24997") && !Any(page, s0, "until it opens; its stop and target stay"), "C1: the NOT FLAT text says so truthfully");
            et = new DateTime(2026, 10, 12, 18, 0, 30);
            Last2();
            int c0 = sime.Calls.Count;
            Advance(5000);
            Check(rs != null && rs.OrderState == OrderState.Cancelled && sime.Calls.Skip(c0).Any(c => c.Contains(" ag:manrae flat Sell Market 1 ")), "C1: at the open the stop is cancelled and the position closed");
            SetPos(sime, mnq, 0); ClearMoves();

            // the stop price already through the last trade: not placed, said so
            Fresh();
            e = PlacedOn(sime, Good(NewId()));
            Fill(e, 1, 24999);
            et = new DateTime(2026, 10, 12, 16, 59, 59);
            Hold = (kd, o) => kd == "submit" && (o.Name ?? "").EndsWith(" ag:manrae flat");
            Advance(1000);
            Hold = null;
            foreach (Order o in Live(sime).Where(x => (x.Name ?? "").EndsWith(" ag:manrae flat"))) { o.OrderState = OrderState.Rejected; Update(o); }
            ChartBridgeOrders.NoteLast("MNQ", 24990);   // traded through 24997 before the shut
            et = new DateTime(2026, 10, 12, 17, 0, 30);
            s0 = N(page);
            c0 = sime.Calls.Count;
            Advance(11000);
            Check(!sime.Calls.Skip(c0).Any() && Any(page, s0, "its stop price 24997 is through the last trade 24990, so it was not placed again"), "C1: a stop price through the market: not placed, the error says so");
            SetPos(sime, mnq, 0); ClearMoves();
            Last2();
            et = new DateTime(2026, 10, 9, 10, 0, 0);
        });

        // C2 (RA10): after a restart with no trade followed, the cap of its legs counts each close's fill
        Part("C2", () =>
        {
            Fresh();
            Order e = PlacedOn(sime, Good(NewId()));
            if (e == null) { Check(false, "C2: an entry was placed: " + AgentReject()); return; }
            Fill(e, 1, 24999);
            ChartBridgeOrders.Clear(); ChartBridgeOrders.LoadPlansNow();
            foreach (Account x in Account.All) ChartBridgeOrders.SeedNoted(x);
            Restart();   // the harness replays no executions: no trade followed, its legs for 1
            Order other = NtOrder(sime, OrderAction.Buy, 1, "", "OTH10");
            other.Filled = 1; other.OrderState = OrderState.Filled; Update(other);
            Deliver("SIM-E", mnq, MarketPosition.Long, 1, 25000, "OTH10");
            SetPos(sime, mnq, 2); ClearMoves();
            Mode("manrae", "auto");
            et = new DateTime(2026, 10, 9, 15, 55, 0);
            int c0 = sime.Calls.Count, s0 = N(page);
            for (int round = 0; round < 3; round++)
            {
                Last2();
                Advance(4000);
                Order cl;
                lock (sime.Orders) cl = sime.Orders.LastOrDefault(o => IsLive(o) && Regex.IsMatch(o.Name ?? "", "^CB#[0-9a-f]{8} ag:manrae flat$"));
                if (cl != null) Fills(cl, "FL" + round, 25000);
            }
            List<string> closes = sime.Calls.Skip(c0).Where(c => c.Contains(" ag:manrae flat ")).ToList();
            Check(closes.Count == 1 && PosOf(sime, mnq) == 1 && Any(page, s0, "agent manrae's 1 closed; the rest (1) is not agent manrae's: ChartBridge did not close it"),
                  "C2 (RA10): one close of its 1, the other 1 left with a warning: " + string.Join(" | ", closes) + ", position " + PosOf(sime, mnq));
            SetPos(sime, mnq, 0); ClearMoves();
            et = new DateTime(2026, 10, 9, 10, 0, 0);
        });

        // C4: a trade the account holds the other way is ended only after 3 s, with its realized part booked
        Part("C4", () =>
        {
            Fresh();
            Order e = PlacedOn(sime, Plan(NewId(), "MNQ", "buy", "limit", "24999", 2, 8, 16, 600));
            if (e == null) { Check(false, "C4: an entry was placed: " + AgentReject()); return; }
            Fill(e, 1, 24999);
            Fill(e, 2, 24999);   // two fills: a pair for each
            Order target = Legs(sime, e).First(o => o.Name.Contains(" target "));
            Order stop = Legs(sime, e).First(o => o.Name.Contains(" stop "));
            Fills(target, "TC4", 25003);   // one closed at its target: 4 ticks, 8 dollars
            stop.OrderState = OrderState.Cancelled; Update(stop);
            SetPos(sime, mnq, -2); ClearMoves();   // then the account shows short 2 (its other contract gone where ChartBridge did not see)
            foreach (Order o in Live(sime)) { o.OrderState = OrderState.Cancelled; Update(o); }
            int s0 = N(page);
            Advance(2000);
            Check(!Any(page, s0, "had an open trade on SIM-E MNQ"), "C4: for 2 s nothing is ended (the 3 s grace)");
            Advance(2000);
            Check(Any(page, s0, "had an open trade on SIM-E MNQ") && Last(agentOut, "agentState").Contains("\"pnlToday\":8") && Last(agentOut, "agentState").Contains("\"trades\":1"),
                  "C4: after 3 s it is ended, its realized 8 dollars booked: " + Last(agentOut, "agentState"));
            SetPos(sime, mnq, 0); ClearMoves();
            Advance(1000);
        });

        // C5: cancels stop after 30 minutes with a final error; the protective exit's name fits 50 characters; a failed replay
        Part("C5", () =>
        {
            Fresh();
            et = new DateTime(2026, 10, 9, 14, 58, 0);
            Order e = PlacedOn(sime, Plan(NewId(), "MNQ", "buy", "limit", "24999", 1, 8, 16, 60));
            if (e == null) { Check(false, "C5: an entry was placed: " + AgentReject()); return; }
            Hold = (kd, o) => kd == "cancel";
            int c0 = sime.Calls.Count, s0 = N(page);
            et = new DateTime(2026, 10, 9, 15, 0, 0);
            Func<int> tries = () => sime.Calls.Skip(c0).Count(x => x == "cancel " + e.Name);
            Advance(30 * 60000 + 2000);
            int at30 = tries();
            Check(Any(page, s0, "was never confirmed in 30 minutes") && at30 >= 65 && at30 <= 70, "C5: after 30 minutes a final error (" + at30 + " tries)");
            Advance(120000);
            Check(tries() == at30, "C5: and no more tries (" + tries() + ")");
            Hold = null;
            e.OrderState = OrderState.Cancelled; Update(e);
            et = new DateTime(2026, 10, 9, 10, 0, 0);
            string worst = "CB#1a2b3c4d ag:" + new string('m', 12) + " protect f999999";
            Check(worst.Length <= 50 && worst.Length == 43, "C5: the protective exit's name is at most 43 characters (" + worst.Length + ")");
            MethodInfo catchUp = typeof(ChartBridgeServer).GetMethod("CatchUp", PS);
            ReplayedSet().Remove("SIM-E");
            List<Execution> keep = sime.Executions;
            sime.Executions = null;   // NinjaTrader's list cannot be read
            try { catchUp.Invoke(null, new object[] { sime }); } finally { sime.Executions = keep; }
            Check(!ChartBridgeServer.ExecutionsReplayed("SIM-E"), "C5: an execution read that fails does not mark the account as replayed");
            catchUp.Invoke(null, new object[] { sime });
            Check(ChartBridgeServer.ExecutionsReplayed("SIM-E"), "C5: the next read that goes through does");
        });
        foreach (Account x in Account.All.ToList()) Settle(x);
    }

    // ------------------------------------------------------------ round 5: reviewer A's D1 to D5 (RS1, RS3)
    static Order ReStopOf(Account a) { lock (a.Orders) return a.Orders.LastOrDefault(o => IsLive(o) && Regex.IsMatch(o.Name ?? "", "^CB#[0-9a-f]{8} ag:manrae stop p")); }
    static Order LiveClose(Account a) { lock (a.Orders) return a.Orders.LastOrDefault(o => IsLive(o) && Regex.IsMatch(o.Name ?? "", "^CB#[0-9a-f]{8} ag:manrae flat$")); }
    // Monday 16:59:59: the legs cancelled, the close rejected; 17:00:30 shut: its stop placed again
    static Order ShutWithReStop(Order e)
    {
        Fill(e, 1, 24999);
        et = new DateTime(2026, 10, 12, 16, 59, 59);
        Hold = (kd, o) => kd == "submit" && (o.Name ?? "").EndsWith(" ag:manrae flat");
        Last2();
        Advance(1000);
        Hold = null;
        Order cl = LiveClose(sime);
        et = new DateTime(2026, 10, 12, 17, 0, 30);   // shut before the rejection is handled: the shut branch places the stop again
        if (cl != null) { cl.OrderState = OrderState.Rejected; Update(cl); }
        Advance(2000);
        return ReStopOf(sime);
    }

    static void Round5()
    {
        sime = Account.All.First(x => x.Name == "SIM-E");

        // D2 (RS1): the close still works when the market shuts: the stop is not placed again beside it
        Part("D2", () =>
        {
            Fresh();
            Order e = PlacedOn(sime, Good(NewId()));
            if (e == null) { Check(false, "D2: an entry was placed: " + AgentReject()); return; }
            Fill(e, 1, 24999);
            Hold = (kd, o) => kd == "submit" && (o.Name ?? "").EndsWith(" ag:manrae flat");   // accepted, not filled
            et = new DateTime(2026, 10, 9, 16, 59, 50);
            for (int q = 0; q < 8; q++) { Last2(); Advance(1000); }
            Order cl = LiveClose(sime);
            et = new DateTime(2026, 10, 9, 17, 0, 5);
            int s0 = N(page);
            Advance(12000);
            Check(cl != null && IsLive(cl) && ReStopOf(sime) == null && Any(page, s0, "its market close still works (it may fill at the open), so its stop is not placed again beside it"),
                  "D2 (RS1): its market close still works at the shut: no stop placed beside it, and the error says so");
            Hold = null;
            if (cl != null) { cl.OrderState = OrderState.Cancelled; Update(cl); }
            SetPos(sime, mnq, 0); ClearMoves();
            et = new DateTime(2026, 10, 9, 10, 0, 0);
        });

        // D1 (RS3): a restart over the shut hours with its stop placed again: the pair stays the agent's, the stop stays, Anthony is
        // told every 60 s, and at the open the flatten closes it
        Part("D1", () =>
        {
            Fresh();
            Order e = PlacedOn(sime, Good(NewId()));
            if (e == null) { Check(false, "D1: an entry was placed: " + AgentReject()); return; }
            Order rs = ShutWithReStop(e);
            Check(rs != null && PosOf(sime, mnq) == 1, "D1 setup: shut, long 1, its stop placed again: " + (rs != null ? rs.Name : "none"));
            if (rs == null) return;
            ChartBridgeOrders.Clear(); ChartBridgeOrders.LoadPlansNow();
            foreach (Account x in Account.All) ChartBridgeOrders.SeedNoted(x);
            Restart();   // no trade followed after it
            int s0 = N(page), c0 = sime.Calls.Count;
            Advance(6000);
            string say = "agent manrae holds 1 on SIM-E MNQ with no trade record (ChartBridge restarted); only its own stop protects it";
            Check(IsLive(rs) && !sime.Calls.Skip(c0).Any() && ChartBridgeAgents.EntryCheck("page", sime, "MNQ") != null, "D1: after the restart its stop stays and the pair is still the agent's (the owner lock holds)");
            // 0.6.4: the error once the state has held 5 s on every pass; its flatten job (17:00, the market shut) already runs on MNQ,
            // so it is held (logged, not sent) as in 0.5.7; the position was there when this run began watching: "ChartBridge restarted"
            Check(!Any(page, s0, say) && Logged(say + ": ChartBridge keeps that stop and closes the position at its flat time; check NinjaTrader (held while ChartBridge's own flatten runs on MNQ)"),
                  "D1 (0.6.4): the lost-trade error after 5 s, held while its flatten job runs, and it says ChartBridge restarted");
            int s1 = N(page);
            Advance(61000);
            // 0.5.7: its flatten job waits for the open on MNQ: the lost-trade error is held (not repeated beside the job's own
            // NOT FLAT error every 60 s), never dropped
            Check(page.Skip(s0).Count(x => x.Contains("\"level\":\"error\"") && x.Contains(say)) == 1 && page.Skip(s1).Count(x => x.Contains("\"level\":\"error\"") && x.Contains("NOT FLAT") && x.Contains("MNQ on SIM-E still shows 1")) >= 1,
                  "D1 (0.5.7, review of #47): its flatten job waits on MNQ: the lost-trade error is held 30 s at most, then raised (every 60 s as before), beside the job's NOT FLAT error");
            et = new DateTime(2026, 10, 12, 18, 0, 30);
            for (int q = 0; q < 6; q++) { Last2(); Advance(1000); }
            Check(!IsLive(rs) && sime.Calls.Skip(c0).Any(c => c.Contains(" ag:manrae flat Sell Market 1 ")), "D1: at the open the flatten cancels that stop and closes the 1");
            SetPos(sime, mnq, 0); ClearMoves();
            foreach (Order o in Live(sime)) { o.OrderState = OrderState.Cancelled; Update(o); }
            Advance(1000);
            et = new DateTime(2026, 10, 9, 10, 0, 0);
        });

        // D1: a job that does not own the pair never cancels its stop placed again while the account holds a position there
        Part("D1 unowned", () =>
        {
            Fresh();
            Order e = PlacedOn(sime, Good(NewId()));
            if (e == null) { Check(false, "D1: an entry was placed: " + AgentReject()); return; }
            Order rs = ShutWithReStop(e);
            if (rs == null) { Check(false, "D1 unowned setup: no stop placed again"); return; }
            SetPos(sime, mnq, -2); ClearMoves();   // the account turns short 2 (not the agent's: its stop is a sell)
            Advance(5000);
            et = new DateTime(2026, 10, 12, 18, 0, 30);
            int c0 = sime.Calls.Count;
            for (int q = 0; q < 6; q++) { Last2(); Advance(1000); }
            Check(IsLive(rs) && !sime.Calls.Skip(c0).Any(c => c.Contains(" ag:manrae flat ") || c.Contains("cancel " + rs.Name)), "D1: the pair not the agent's: its stop placed again is not cancelled, nothing closed");
            SetPos(sime, mnq, 0); ClearMoves();
            for (int q = 0; q < 3; q++) { Last2(); Advance(1000); }
            Check(!IsLive(rs), "D1 (lead's default): flat, that stop could only open a position: it is cancelled");
            et = new DateTime(2026, 10, 9, 10, 0, 0);
        });

        // 0.6.4 (WORK 2026-10-19, the false alarm): the entry fills, NinjaTrader shows it filled with its legs working and the fill
        // ahead of the position, and a pass runs before the execution event that opens the trade record (26 ms later at WORK):
        // no lost-trade error, then or later
        Part("0.6.4 race", () =>
        {
            Fresh();
            Order e = PlacedOn(sime, Good(NewId()));
            if (e == null) { Check(false, "0.6.4 race: an entry was placed: " + AgentReject()); return; }
            Advance(3000);   // it works a while first (39 s at WORK)
            int s0 = N(page);
            e.OrderId = "NT" + Guid.NewGuid().ToString("N").Substring(0, 8);
            e.Filled = 1; e.AverageFillPrice = 24999; e.OrderState = OrderState.Filled; Update(e);   // the order event: its legs go on
            Tick();   // a pass in between: the entry gone, only its legs working, the account long 1 by the effective reading, no record
            clock += 26;
            Deliver(sime.Name, mnq, MarketPosition.Long, 1, 24999, e.OrderId);   // the execution: the trade record opens
            SetPos(sime, mnq, 1);
            Advance(6000);
            Check(Legs(sime, e).Count == 2 && Last(page, "agent").Contains("\"position\":{\"root\":\"MNQ\""), "0.6.4 race setup: its legs work and the trade is followed");
            Check(!Any(page, s0, "with no trade record"), "0.6.4 race: a pass between the fill and its trade record raises no lost-trade error");
            Advance(61000);
            Check(!Any(page, s0, "with no trade record") && !Any(page, s0, "no-trade-record"), "0.6.4 race: nor a minute later");
            Close(sime, mnq, 25003);
            Advance(1000);
        });

        // 0.6.4: the execution event is late for more than 5 s (the poll finds it later): the error goes, naming what the account
        // holds by the effective reading (the listed position still 0) and no restart (the position opened while ChartBridge ran);
        // once the trade record follows it ends, said once
        Part("0.6.4 clear", () =>
        {
            Fresh();
            Order e = PlacedOn(sime, Good(NewId()));
            if (e == null) { Check(false, "0.6.4 clear: an entry was placed: " + AgentReject()); return; }
            int s0 = N(page);
            e.OrderId = "NT" + Guid.NewGuid().ToString("N").Substring(0, 8);
            e.Filled = 1; e.AverageFillPrice = 24999; e.OrderState = OrderState.Filled; Update(e);
            Advance(3000);
            Check(!Any(page, s0, "with no trade record"), "0.6.4: 3 s with no trade record: no error yet");
            Advance(3000);
            string say = "agent manrae holds 1 on SIM-E MNQ with no trade record (opened while ChartBridge was running); only its own stop protects it";
            Check(PosOf(sime, mnq) == 0 && page.Skip(s0).Count(x => x.Contains("\"level\":\"error\"") && x.Contains(say)) == 1,
                  "0.6.4: after 5 s on every pass the error, holds 1 (the effective reading; NinjaTrader's listed position still 0) and no restart: " + Last(page, "status"));
            SetPos(sime, mnq, 1);
            int s1 = N(page);
            Deliver(sime.Name, mnq, MarketPosition.Long, 1, 24999, e.OrderId);   // the execution at last: the trade record opens
            Advance(1000);
            string cleared = "agent manrae: the no-trade-record error on SIM-E MNQ is cleared: ChartBridge follows its trade ";
            Check(page.Skip(s1).Count(x => x.Contains("\"level\":\"info\"") && x.Contains(cleared)) == 1, "0.6.4: the trade record follows: the error is cleared, said once as info");
            Advance(61000);
            Check(!Any(page, s1, "with no trade record") && page.Skip(s1).Count(x => x.Contains(cleared)) == 1, "0.6.4: no repeat a minute later, and the clear said only once");
            Close(sime, mnq, 25003);
            Advance(1000);

            // the same error, then the pair flat (no record ever): cleared, said once
            e = PlacedOn(sime, Good(NewId()));
            if (e == null) { Check(false, "0.6.4 clear flat: an entry was placed: " + AgentReject()); return; }
            e.OrderId = "NT" + Guid.NewGuid().ToString("N").Substring(0, 8);
            e.Filled = 1; e.AverageFillPrice = 24999; e.OrderState = OrderState.Filled; Update(e);
            SetPos(sime, mnq, 1);
            int s2 = N(page);
            Advance(6000);
            Check(page.Skip(s2).Count(x => x.Contains("\"level\":\"error\"") && x.Contains(say)) == 1, "0.6.4 clear flat: the error (no record)");
            Settle(sime);
            Advance(2000);
            Check(page.Skip(s2).Count(x => x.Contains("\"level\":\"info\"") && x.Contains("agent manrae: the no-trade-record error on SIM-E MNQ is cleared: the pair is flat")) == 1, "0.6.4: the pair flat: cleared, said once");
            Advance(61000);
            Check(page.Skip(s2).Count(x => x.Contains(say)) == 1, "0.6.4: flat: never repeated");
        });

        // D3: the trade check gates only the cancels; a close that cannot go in open hours puts the stop back at once
        Part("D3", () =>
        {
            Fresh();
            Order e = PlacedOn(sime, Good(NewId()));
            if (e == null) { Check(false, "D3: an entry was placed: " + AgentReject()); return; }
            Fill(e, 1, 24999);
            et = new DateTime(2026, 10, 9, 15, 55, 0);
            Hold = (kd, o) => kd == "submit" && (o.Name ?? "").EndsWith(" ag:manrae flat");
            Last2();
            Advance(1000);   // the cancels go (the market trading)
            StaleLast("MNQ", 60000);   // then no trade for a minute
            int c0 = sime.Calls.Count;
            Advance(4000);
            Order cl = LiveClose(sime);
            Check(cl != null, "D3: its legs' cancels sent: the close goes even with no fresh trade");
            Hold = null;
            int s0 = N(page);
            if (cl != null) { cl.OrderState = OrderState.Rejected; Update(cl); }
            Advance(1000);
            Order rs = ReStopOf(sime);
            Check(rs != null && rs.StopPrice == 24997 && Any(page, s0, "ended unfilled (Rejected); its stop and target had been cancelled: ChartBridge placed its stop again at 24997 for 1; ChartBridge tries again in 30 s"),
                  "D3: the close rejected in open hours: its stop back at once (24997), said so: " + (rs != null ? rs.Name : "none"));
            int c1 = sime.Calls.Count;
            Last2();
            Advance(20000);
            Check(rs != null && IsLive(rs) && !sime.Calls.Skip(c1).Any(), "D3: for 30 s the stop stays and nothing else is sent");
            for (int q = 0; q < 14; q++) { Last2(); Advance(1000); }
            Check(rs != null && !IsLive(rs) && sime.Calls.Skip(c1).Any(c => c.Contains(" ag:manrae flat Sell Market 1 ")), "D3: then the flatten tries again: the stop cancelled, the close sent");
            SetPos(sime, mnq, 0); ClearMoves();
            foreach (Order o in Live(sime)) { o.OrderState = OrderState.Cancelled; Update(o); }
            Advance(1000);
            et = new DateTime(2026, 10, 9, 10, 0, 0);
        });

        // D4: no agentState before the welcome, a second hello too
        Part("D4", () =>
        {
            Fresh();
            int n = N(agentOut);
            A(HelloMsg());
            List<string> got;
            lock (agentOut) got = agentOut.Skip(n).ToList();
            Check(got.Count > 1 && got[0].StartsWith("{\"type\":\"welcome\"") && got[1].StartsWith("{\"type\":\"agentState\""), "D4: a second hello: welcome first, then agentState");
        });

        // D5: a fill bigger than the trade on the other side closes the trade at that fill's own price; the rest is not the agent's
        Part("D5", () =>
        {
            Fresh();
            Order e = PlacedOn(sime, Good(NewId()));
            if (e == null) { Check(false, "D5: an entry was placed: " + AgentReject()); return; }
            Fill(e, 1, 24999);
            Order nt = NtOrder(sime, OrderAction.Sell, 2, "Sell2", "NTD5");
            nt.Filled = 2; nt.AverageFillPrice = 25003; nt.OrderState = OrderState.Filled; Update(nt);
            Deliver("SIM-E", mnq, MarketPosition.Short, 2, 25003, "NTD5");
            SetPos(sime, mnq, -1); ClearMoves();
            string st = Last(agentOut, "agentState");
            Check(st.Contains("\"trades\":1") && st.Contains("\"pnlToday\":8") && Last(page, "agent").Contains("\"position\":null"), "D5: the trade closed at 25003 by the actual fill (8 dollars), the extra 1 is not booked to it: " + st);
            foreach (Order o in Live(sime)) { o.OrderState = OrderState.Cancelled; Update(o); }
            SetPos(sime, mnq, 0); ClearMoves();
            Advance(1000);
        });
        foreach (Account x in Account.All.ToList()) Settle(x);
    }

    // ------------------------------------------------------------ round 6: reviewer A's E1 to E3
    static void Round6()
    {
        sime = Account.All.First(x => x.Name == "SIM-E");

        // E1 (RX): the entry for 2 fills at once; its first exec of 1, then a close of 2 (Anthony's Flatten), then its late exec of 1
        Part("E1 net", () =>
        {
            Fresh();
            Order x2 = PlacedOn(sime, Plan(NewId(), "MNQ", "buy", "limit", "24999", 2, 8, 16, 600));
            if (x2 == null) { Check(false, "E1: an entry was placed: " + AgentReject()); return; }
            x2.OrderId = "X2"; x2.Filled = 2; x2.AverageFillPrice = 24999; x2.OrderState = OrderState.Filled; Update(x2);
            Deliver("SIM-E", mnq, MarketPosition.Long, 1, 24999, "X2");
            SetPos(sime, mnq, 2);
            foreach (Order o in Live(sime)) { o.OrderState = OrderState.Cancelled; Update(o); }
            Deliver("SIM-E", mnq, MarketPosition.Short, 2, 25001, "FLAT2");
            SetPos(sime, mnq, 0);
            Deliver("SIM-E", mnq, MarketPosition.Long, 1, 24999, "X2");   // the late exec of the entry
            ClearMoves();
            int s0 = N(page);
            Advance(6000);
            string st = Last(agentOut, "agentState");
            Check(ChartBridgeAgents.OwnerAgent("SIM-E", "MNQ") == null && st.Contains("\"trades\":1") && st.Contains("\"pnlToday\":8") && st.Contains("\"owns\":false") && !Any(page, s0, "was ended"),
                  "E1 (RX): the late exec nets against the close: one trade of 2 contracts, 8 dollars, no ghost, flat and not the agent's: " + st);
        });

        // E1: an open trade whose pair is flat by both readings, nothing of it working, for 5 s: ended, with a warning
        Part("E1 ghost", () =>
        {
            Fresh();
            Order e = PlacedOn(sime, Good(NewId()));
            if (e == null) { Check(false, "E1: an entry was placed: " + AgentReject()); return; }
            Fill(e, 1, 24999);
            foreach (Order o in Live(sime)) { o.OrderState = OrderState.Cancelled; Update(o); }
            SetPos(sime, mnq, 0); ClearMoves();   // closed where ChartBridge saw no execution
            int s0 = N(page);
            Advance(3000);
            Check(ChartBridgeAgents.OwnerAgent("SIM-E", "MNQ") == "manrae", "E1: for under 5 s the trade stays open (a late execution may still come)");
            Advance(4000);
            Check(ChartBridgeAgents.OwnerAgent("SIM-E", "MNQ") == null && Last(agentOut, "agentState").Contains("\"trades\":1") &&
                  Any(page, s0, "its own executions leave 1 open: some were not seen; check NinjaTrader's fills"), "E1: after 5 s flat it is ended, booked from its executions, with a warning: " + Last(agentOut, "agentState"));
        });

        // 0.6.3 (audit C8): the account loses its connection and NinjaTrader empties its positions and orders meanwhile: nothing is
        // ended, dropped or released; back Connected with the position, the trade is the agent's again; flat after it, the 5 s grace
        // starts only a few seconds after it is Connected again
        Part("0.6.3 C8 reconnect", () =>
        {
            Fresh();
            Order e = PlacedOn(sime, Good(NewId()));
            if (e == null) { Check(false, "0.6.3 C8: an entry was placed: " + AgentReject()); return; }
            Fill(e, 1, 24999);
            string tradesBefore = Regex.Match(Last(agentOut, "agentState"), "\"trades\":[0-9]+,\"losses\":[0-9]+").Value;
            List<Order> legs = Live(sime).ToList();
            sime.Connection.Status = ConnectionStatus.ConnectionLost;
            sime.Orders.RemoveAll(o => legs.Contains(o));
            SetPos(sime, mnq, 0);   // a resync shows nothing while it is not Connected
            int s0 = N(page);
            Advance(20000);
            Check(ChartBridgeAgents.OwnerAgent("SIM-E", "MNQ") == "manrae" && Last(agentOut, "agentState").Contains(tradesBefore) && !Any(page, s0, "was ended"),
                  "0.6.3 C8: 20 s not Connected with the positions emptied: the trade is not ended, nothing counted (" + tradesBefore + ")");
            sime.Connection.Status = ConnectionStatus.Connected;
            sime.Orders.AddRange(legs);
            SetPos(sime, mnq, 1);
            Advance(8000);
            Check(ChartBridgeAgents.OwnerAgent("SIM-E", "MNQ") == "manrae" && Last(agentOut, "agentState").Contains(tradesBefore) && !Any(page, s0, "was ended"),
                  "0.6.3 C8: Connected again with its position and legs: still the agent's trade, nothing booked");
            // Connected again but flat (it ended at the broker meanwhile): ended only after the settle and the 5 s grace
            sime.Connection.Status = ConnectionStatus.ConnectionLost;
            Advance(2000);
            foreach (Order o in Live(sime)) { o.OrderState = OrderState.Cancelled; Update(o); }
            SetPos(sime, mnq, 0); ClearMoves();
            sime.Connection.Status = ConnectionStatus.Connected;
            int s1 = N(page);
            Advance(6000);
            Check(ChartBridgeAgents.OwnerAgent("SIM-E", "MNQ") == "manrae" && !Any(page, s1, "was ended"), "0.6.3 C8: 6 s after it is back flat, not ended yet (3 s to settle, then the 5 s grace)");
            Advance(4000);
            Check(ChartBridgeAgents.OwnerAgent("SIM-E", "MNQ") == null && Any(page, s1, "was ended: the pair is flat by both readings"), "0.6.3 C8: after the settle and the grace, flat: ended and booked");
        });

        // E2: the retry after a rejected close: the stop placed again is cancelled only once the market trades
        Part("E2", () =>
        {
            Fresh();
            Order e = PlacedOn(sime, Good(NewId()));
            if (e == null) { Check(false, "E2: an entry was placed: " + AgentReject()); return; }
            Fill(e, 1, 24999);
            et = new DateTime(2026, 10, 9, 15, 55, 0);
            Hold = (kd, o) => kd == "submit" && (o.Name ?? "").EndsWith(" ag:manrae flat");
            Last2();
            Advance(4000);
            Hold = null;
            Order cl = LiveClose(sime);
            if (cl != null) { cl.OrderState = OrderState.Rejected; Update(cl); }
            Advance(1000);
            Order rs = ReStopOf(sime);
            Check(rs != null, "E2 setup: the close rejected, its stop placed again");
            StaleLast("MNQ", 60000);
            int c0 = sime.Calls.Count, s0 = N(page);
            Advance(45000);
            Check(rs != null && IsLive(rs) && !sime.Calls.Skip(c0).Any() && Any(page, s0, "market not trading: its stop placed again at 24997 stays"), "E2: after the 30 s wait with no fresh trade: the stop stays, the error says so");
            for (int q = 0; q < 6; q++) { Last2(); Advance(1000); }
            Check(rs != null && !IsLive(rs) && sime.Calls.Skip(c0).Any(c => c.Contains(" ag:manrae flat Sell Market 1 ")), "E2: trading again: the stop cancelled, the close sent");
            SetPos(sime, mnq, 0); ClearMoves();
            foreach (Order o in Live(sime)) { o.OrderState = OrderState.Cancelled; Update(o); }
            Advance(1000);
            et = new DateTime(2026, 10, 9, 10, 0, 0);
        });

        // E3: a second hello keeps the agent connected and its ticks flowing; agentState still follows the welcome
        Part("E3", () =>
        {
            Fresh();
            int n = N(agentOut);
            A(HelloMsg());
            List<string> got;
            lock (agentOut) got = agentOut.Skip(n).ToList();
            Check(got.Count > 1 && got[0].StartsWith("{\"type\":\"welcome\"") && got[1].StartsWith("{\"type\":\"agentState\""), "E3: a second hello: welcome, then agentState");
            Advance(7000);
            ChartBridgeAgents.OnTick("MNQ", "{\"type\":\"tick\",\"root\":\"MNQ\",\"p\":25001.75,\"v\":1}");
            Check(M.DiagJson().Contains("\"connected\":true") && Last(agentOut, "tick").Contains("25001.75"), "E3: still connected after 7 s (never taken for a socket with no hello), ticks flow");
        });
        foreach (Account x in Account.All.ToList()) Settle(x);
    }

    // ------------------------------------------------------------ 0.5.2: the full-session window, 18:00 to 15:25, flat 15:55
    static void SessionRules(string from, string until, string flat) { P(Rules("NQ,MNQ", ",\"maxQtyNQ\":2,\"maxQtyMNQ\":20", from, until, flat, 1800, 0, 0)); }
    static void FullFresh(DateTime when)
    {
        Fresh();
        SessionRules("18:00", "15:25", "15:55");
        et = when;
        Advance(1000);
        if (ModeNow() != "auto") Mode("manrae", "auto");   // F4: the clock moved to another trading day, where Auto is set again
    }
    static bool PlacesAt(DateTime when) { FullFresh(when); Order e = PlacedOn(sime, Good(NewId())); bool ok = e != null; Settle(sime); return ok; }
    static string RefusedAt(DateTime when) { FullFresh(when); int n = Count(agentOut, "reject"); A(Good(NewId())); return Count(agentOut, "reject") > n ? AgentReject() : ""; }

    static void FullSession()
    {
        // the rules: in session order (18:00 is the start), both shapes; a window the wrong way round is refused, with why
        Fresh();
        int rj = Count(page, "reject");
        SessionRules("18:00", "15:25", "15:55");
        Check(Count(page, "reject") == rj && FileText("agent-manrae-rules.txt").Contains("entryFrom\t18:00") && FileText("agent-manrae-rules.txt").Contains("entryUntil\t15:25") && Last(page, "agent").Contains("\"entryFrom\":\"18:00\",\"entryUntil\":\"15:25\",\"flatAt\":\"15:55\""),
              "0.5.2: 18:00 to 15:25, flat 15:55: accepted, saved and shown");
        SessionRules("09:45", "15:00", "15:55");
        Check(Count(page, "reject") == rj && FileText("agent-manrae-rules.txt").Contains("entryFrom\t09:45"), "0.5.2: 09:45 to 15:00, flat 15:55: still accepted");
        SessionRules("09:29", "15:00", "15:55");
        Check(Count(page, "reject") == rj, "0.5.2: an entryFrom before 09:30 is no longer refused (any time from 18:00 in session order)");
        foreach (string[] bad in new[] { new[] { "15:30", "09:00", "15:55", "entryFrom must be before entryUntil in the session, which runs from 18:00 to 17:00 New York time (15:30 to 09:00 goes the wrong way round)" },
                                         new[] { "17:30", "15:25", "15:55", "entryFrom must be before entryUntil in the session" },
                                         new[] { "18:00", "15:25", "16:30", "flatAt must be 16:00 at the latest (the session runs from 18:00 to 17:00 New York time)" },
                                         new[] { "18:00", "15:25", "18:30", "flatAt must be after entryUntil in the session" },
                                         new[] { "18:00", "15:25", "15:20", "flatAt must be after entryUntil in the session" } })
        {
            SessionRules(bad[0], bad[1], bad[2]);
            Check(PageReject().Contains(bad[3]), "0.5.2: " + bad[0] + " to " + bad[1] + ", flat " + bad[2] + ": refused: " + PageReject());
        }
        Fresh();
        Check(FileText("agent-manrae-rules.txt") == "" && Last(page, "agent").Contains("\"entryFrom\":\"09:45\",\"entryUntil\":\"15:00\",\"flatAt\":\"15:55\""), "0.5.2: no rules file: the defaults stay 09:45 to 15:00, flat 15:55");

        // entries: inside from 18:00 to 15:25 across midnight; outside 15:25 to 18:00, the weekend and holidays
        foreach (DateTime t in new[] { new DateTime(2026, 10, 8, 18, 0, 0), new DateTime(2026, 10, 8, 23, 30, 0), new DateTime(2026, 10, 9, 2, 0, 0), new DateTime(2026, 10, 9, 9, 0, 0), new DateTime(2026, 10, 9, 15, 20, 0), new DateTime(2026, 10, 11, 18, 0, 0) })
            Check(PlacesAt(t), "0.5.2: " + t.ToString("ddd HH:mm", CultureInfo.InvariantCulture) + " is inside 18:00 to 15:25: the plan is placed");
        string why = RefusedAt(new DateTime(2026, 10, 9, 15, 25, 0));
        Check(why.Contains("outside agent manrae's entry window (18:00 to 15:25 New York time)"), "0.5.2: 15:25 is outside (entryUntil not included): " + why);
        why = RefusedAt(new DateTime(2026, 10, 8, 16, 30, 0));
        Check(why.Contains("outside agent manrae's entry window (18:00 to 15:25 New York time)"), "0.5.2: 16:30 is outside: " + why);
        why = RefusedAt(new DateTime(2026, 10, 8, 17, 30, 0));
        Check(why.Contains("the market is closed now"), "0.5.2: 17:30 (the break) is outside: the market is closed: " + why);
        why = RefusedAt(new DateTime(2026, 10, 10, 12, 0, 0));
        Check(why.Contains("the market is closed now"), "0.5.2: Saturday noon: the market is closed: " + why);
        why = RefusedAt(new DateTime(2026, 10, 11, 17, 59, 0));
        Check(why.Contains("the market is closed now"), "0.5.2: Sunday 17:59: the market is closed (it opens at 18:00): " + why);
        why = RefusedAt(new DateTime(2026, 10, 9, 18, 30, 0));
        Check(why.Contains("the market is closed now"), "0.5.2: Friday 18:30: the market is closed until Sunday 18:00: " + why);
        why = RefusedAt(new DateTime(2026, 12, 25, 10, 0, 0));
        Check(why.Contains("the market is closed now"), "0.5.2: Christmas Day (a CME holiday, no session): the market is closed: " + why);
        why = RefusedAt(new DateTime(2026, 12, 24, 12, 0, 0));
        Check(why.Contains(ChartBridgeGroups.ShortDayWords) && !why.Contains("the market is closed now"), "0.5.2, 0.9.1 (Anthony's rule 3): Christmas Eve (an early close) at 12:00: the market is open, but a short day: no new entry: " + why);
        why = RefusedAt(new DateTime(2026, 12, 24, 13, 20, 0));
        Check(why.Contains("the market is closed now"), "0.5.2: Christmas Eve after the 13:15 halt: the market is closed: " + why);
        why = RefusedAt(new DateTime(2026, 11, 26, 13, 5, 0));
        Check(why.Contains("the market is closed now"), "0.5.2: Thanksgiving after the 13:00 halt: the market is closed: " + why);
        why = RefusedAt(new DateTime(2026, 11, 26, 12, 0, 0));
        Check(why.Contains(ChartBridgeGroups.ShortDayWords) && !why.Contains("the market is closed now"), "0.5.2, 0.9.1 (Anthony's rule 3): Thanksgiving before the 13:00 halt: open, but a short day: no new entry: " + why);

        // a position held from 22:00 across midnight stays; the flatten comes at 15:55
        FullFresh(new DateTime(2026, 10, 8, 22, 0, 0));
        Order e = PlacedOn(sime, Good(NewId()));
        Check(e != null, "0.5.2: Thursday 22:00: placed");
        if (e != null)
        {
            Fill(e, 1, 24999);
            int calls = sime.Calls.Count, st = N(page);
            foreach (DateTime t in new[] { new DateTime(2026, 10, 8, 23, 59, 30), new DateTime(2026, 10, 9, 0, 0, 0), new DateTime(2026, 10, 9, 0, 30, 0), new DateTime(2026, 10, 9, 9, 0, 0), new DateTime(2026, 10, 9, 15, 54, 59) })
            {
                et = t;
                Advance(1000);
            }
            Check(!sime.Calls.Skip(calls).Any() && !Any(page, st, "by its rules") && PosOf(sime, mnq) == 1 && Legs(sime, e).All(IsLive),
                  "0.5.2: a position held from 22:00 across midnight to 15:54:59 is inside the session: not flattened, its stop and target stay: " + string.Join(" | ", sime.Calls.Skip(calls)));
            et = new DateTime(2026, 10, 9, 15, 55, 0);
            Advance(1000);
            Check(sime.Calls.Skip(calls).Count(c => c.StartsWith("cancel CB#")) == 2 && Any(page, st, "manrae flattened at 15:55 by its rules"), "0.5.2: 15:55: the flatten starts, its legs cancelled first: " + string.Join(" | ", sime.Calls.Skip(calls)));
        }
        // an unfilled entry is cancelled when the window closes at 15:25; one placed at 23:30 lives on past midnight
        FullFresh(new DateTime(2026, 10, 8, 23, 30, 0));
        e = PlacedOn(sime, Plan(NewId(), "MNQ", "buy", "limit", "24999", 1, 8, 16, 1800));
        if (e != null)
        {
            et = new DateTime(2026, 10, 9, 0, 5, 0);
            Advance(1000);
            Check(IsLive(e), "0.5.2: an unfilled entry placed at 23:30 is still working at 00:05 (inside the window)");
            Settle(sime);
        }
        FullFresh(new DateTime(2026, 10, 9, 15, 10, 0));
        e = PlacedOn(sime, Plan(NewId(), "MNQ", "buy", "limit", "24999", 1, 8, 16, 1800));
        if (e != null)
        {
            et = new DateTime(2026, 10, 9, 15, 25, 0);
            Advance(1000);
            Check(!IsLive(e), "0.5.2: an unfilled entry is cancelled at 15:25, when the window closes");
        }
        // a copilot proposal never lives outside the window
        FullFresh(new DateTime(2026, 10, 9, 15, 20, 0));
        Mode("manrae", "copilot");
        int props = Count(page, "agentProposal");
        A(Plan(NewId(), "MNQ", "buy", "limit", "24999", 1, 8, 16, 1800));
        Check(Count(page, "agentProposal") > props && Last(page, "agentProposal").Contains("\"state\":\"open\""), "0.5.2: copilot at 15:20: an open proposal");
        et = new DateTime(2026, 10, 9, 15, 25, 0);
        Advance(1000);
        Check(Last(page, "agentProposal").Contains("\"state\":\"expired\""), "0.5.2: at 15:25 the open proposal expires (never outside the window)");
        // the 18:00 reset stays at 18:00, the start of the session
        Check(ChartBridgeAgents.Get("manrae") != null, "manrae is there");
        Settle(sime);
        et = new DateTime(2026, 10, 9, 10, 0, 0);
    }

    // ------------------------------------------------------------ 0.5.2 review
    static string AccountKeep(string account, string keep) { return "{\"type\":\"agentAccount\",\"cid\":\"ak\",\"agent\":\"manrae\",\"account\":\"" + account + "\"" + (keep != null ? ",\"keepMode\":\"" + keep + "\"" : "") + "}"; }

    // A long filled before a halt; fresh trades at the halt itself: no order goes, its stop and target stay; at the open it closes.
    static void HaltFlatten(string label, DateTime fill, DateTime beforeHalt, DateTime halt, DateTime open)
    {
        Fresh();   // 09:45 to 15:00, flat 15:55 (the defaults)
        et = fill.AddMinutes(-10);
        Advance(1000);
        if (ModeNow() != "auto") Mode("manrae", "auto");   // F4: the clock moved to another trading day, where Auto is set again
        ChartBridgeGroups.ShortDayRuleOffForCheck = true;   // 0.9.1: a short day takes no new entry; this case is the halt's flatten of a position carried in
        Order e;
        try { e = PlacedOn(sime, Good(NewId())); }
        finally { ChartBridgeGroups.ShortDayRuleOffForCheck = false; }
        Check(e != null, label + ": placed before the halt");
        if (e == null) return;
        et = fill;
        Fill(e, 1, 24999);
        Advance(1000);
        int calls = sime.Calls.Count;
        et = beforeHalt; Last2(); Tick();
        et = halt; Last2(); Advance(1000);
        List<string> sent = sime.Calls.Skip(calls).ToList();
        Check(sent.Count == 0 && Legs(sime, e).All(IsLive) && PosOf(sime, mnq) == 1,
              "0.5.2 review: " + label + ": at the halt, with a trade under 5 s old, nothing is sent (no cancel, no market close into the halted market); its stop and target stay: " + string.Join(" | ", sent));
        Advance(30000);
        Check(sime.Calls.Count == calls, "0.5.2 review: " + label + ": still nothing while the calendar says closed");
        et = open; Last2(); Advance(4000);
        Check(sime.Calls.Skip(calls).Any(c => c.Contains(" ag:manrae flat ")), "0.5.2 review: " + label + ": at the open the flatten goes on and closes it: " + string.Join(" | ", sime.Calls.Skip(calls)));
        Settle(sime);
    }

    // 0.5.4 (Anthony 2026-10-10, DECISION ag): while the agent holds a position, a working entry or an open proposal, the page may
    // still change its window (entryFrom, entryUntil, flatAt); every other rule waits until it is flat. The new window rules at once.
    static void WindowAnytime()
    {
        Fresh();   // SIM-E, auto, 10:00 on a Friday
        SessionRules("09:45", "15:00", "15:55");
        Order e = PlacedOn(sime, Good(NewId()));
        Check(e != null, "0.5.4: placed at 10:00");
        if (e == null) return;
        // a working entry: the window may change, the rest may not
        int rj = Count(page, "reject");
        P(Rules("NQ,MNQ", ",\"maxQtyNQ\":2,\"maxQtyMNQ\":20", "09:45", "15:00", "15:55", 1800, 4, 0));
        Check(Count(page, "reject") == rj + 1 && PageReject().Contains("only its window (entries from, until, flat at) can change now; change its other rules when it is flat") && !FileText("agent-manrae-rules.txt").Contains("maxTrades\t4"),
              "0.5.4: a working entry: maxTrades cannot change now, and the page is told only the window can: " + PageReject());
        P(Rules("MNQ", ",\"maxQtyMNQ\":20", "09:45", "15:00", "15:55", 1800, 0, 0));
        Check(Count(page, "reject") == rj + 2 && PageReject().Contains("only its window"), "0.5.4: nor the roots");
        P(Rules("NQ,MNQ", ",\"maxQtyNQ\":2,\"maxQtyMNQ\":5", "09:45", "15:00", "15:55", 1800, 0, 0));
        Check(Count(page, "reject") == rj + 3 && PageReject().Contains("only its window"), "0.5.4: nor a size");
        // a position: a later entryUntil and flatAt are taken at once, saved, and the agent is told (welcome)
        Fill(e, 1, 24999);
        Advance(500);
        int welcomes = Count(agentOut, "welcome"), calls = sime.Calls.Count;
        SessionRules("09:45", "15:20", "15:58");
        Check(Count(page, "reject") == rj + 3 && FileText("agent-manrae-rules.txt").Contains("entryUntil\t15:20") && FileText("agent-manrae-rules.txt").Contains("flatAt\t15:58") &&
              Count(agentOut, "welcome") == welcomes + 1 && Last(agentOut, "welcome").Contains("\"entryUntil\":\"15:20\",\"flatAt\":\"15:58\"") && Last(page, "agent").Contains("\"flatAt\":\"15:58\""),
              "0.5.4: in a trade, a new window is accepted, saved, sent to the agent and shown: " + Last(agentOut, "welcome"));
        Advance(1500);
        Check(!sime.Calls.Skip(calls).Any(c => c.StartsWith("cancel") || c.StartsWith("submit")), "0.5.4: a window that still holds now touches nothing: its stop and target stay");
        // a window whose flat time has passed puts him in his flat hours at once: flattened by his rules
        int st = N(page);
        SessionRules("09:00", "09:30", "09:59");
        Check(Count(page, "reject") == rj + 3 && FileText("agent-manrae-rules.txt").Contains("flatAt\t09:59"), "0.5.4: a flat time already passed is his to set: accepted");
        Advance(1500);
        Check(sime.Calls.Skip(calls).Any(c => c.StartsWith("cancel CB#")) && Any(page, st, "manrae flattened at 09:59 by its rules"),
              "0.5.4: the new flat time has passed: his legs are cancelled and he is flattened by his rules, as at any flat time");
        Settle(sime);
        // a start after now puts him in his flat hours too: flattened by his rules, as a position held outside its hours
        Fresh();
        SessionRules("09:45", "15:00", "15:55");
        Order e2 = PlacedOn(sime, Good(NewId()));
        Check(e2 != null, "0.5.4: placed again at 10:00");
        if (e2 != null)
        {
            Fill(e2, 1, 24999);
            Advance(500);
            int c2 = sime.Calls.Count, st2 = N(page);
            SessionRules("10:30", "15:00", "15:55");
            Advance(1500);
            Check(Count(page, "reject") == rj + 3 && sime.Calls.Skip(c2).Any(c => c.StartsWith("cancel CB#")) && Any(page, st2, "held a position outside its trading hours (15:55 to 10:30)"),
                  "0.5.4: a start after now (10:30 at 10:00): accepted, and he is flattened by his rules as outside his hours");
            Settle(sime);
        }
        // the rules file cannot be read while he is exposed: no change at all, not even the window (the rules in force are then
        // placeholder defaults: a window measured against them would clear the broken file's stand-down)
        Fresh();
        Order e3 = PlacedOn(sime, Good(NewId()));
        Check(e3 != null, "0.5.4: a working entry");
        string rf = Path.Combine(Dir, "agent-manrae-rules.txt");
        Corrupt(rf, "# made-up\n# test\nroots\tMNQ\nwhatever\tthing\n");
        typeof(ChartBridgeAgent).GetMethod("LoadRules", BindingFlags.NonPublic | BindingFlags.Instance).Invoke(M, null);
        int rj3 = Count(page, "reject");
        SessionRules("09:45", "15:20", "15:58");
        Check(Count(page, "reject") == rj3 + 1 && PageReject().Contains("agent-manrae-rules.txt could not be read: agent manrae has a position, a working entry or an open proposal, so its rules cannot change until it is flat") &&
              FileText("agent-manrae-rules.txt").Contains("whatever\tthing"),
              "0.5.4: the rules file unreadable while exposed: even a window change is refused, the file is left alone: " + PageReject());
        Gone(rf);
        typeof(ChartBridgeAgent).GetMethod("LoadRules", BindingFlags.NonPublic | BindingFlags.Instance).Invoke(M, null);
        Settle(sime);
        // and the exposure looks at every root an agent may trade then: a pair it owns outside the placeholder roots (NQ, MNQ),
        // here ES, still counts
        Fresh();
        Corrupt(rf, "# made-up\n# test\nroots\tMNQ\nwhatever\tthing\n");
        typeof(ChartBridgeAgent).GetMethod("LoadRules", BindingFlags.NonPublic | BindingFlags.Instance).Invoke(M, null);
        HashSet<string> sticky = (HashSet<string>)SeatObj(M, "SIM-E").GetType().GetField("Sticky").GetValue(SeatObj(M, "SIM-E"));   // 0.6.0: the seat's own
        object sync = typeof(ChartBridgeAgent).GetField("Sync", BindingFlags.NonPublic | BindingFlags.Instance).GetValue(M);
        lock (sync) sticky.Add("ES");
        int rj4 = Count(page, "reject");
        SessionRules("09:45", "15:20", "15:58");
        Check(Count(page, "reject") == rj4 + 1 && PageReject().Contains("agent-manrae-rules.txt could not be read"),
              "0.5.4: the rules file unreadable: an ES pair it owns counts as exposed too (every root an agent may trade): " + PageReject());
        lock (sync) sticky.Clear();
        Gone(rf);
        typeof(ChartBridgeAgent).GetMethod("LoadRules", BindingFlags.NonPublic | BindingFlags.Instance).Invoke(M, null);
        // flat again: every rule may change, as before
        Fresh();
        int rjF = Count(page, "reject");
        P(Rules("MNQ", ",\"maxQtyMNQ\":5", "10:00", "14:00", "15:30", 900, 3, 2));
        Check(Count(page, "reject") == rjF && FileText("agent-manrae-rules.txt").Contains("maxTrades\t3"), "0.5.4: flat: every rule changes as before");
    }

    // ------------------------------------------------------------ 0.5.7: the plan id on an agent's orders
    static string OrderMsgOf(int from, Order o)
    {
        string id = ChartBridgeOrders.AgentIdFor(o);
        lock (page) return page.Skip(from).LastOrDefault(x => x.StartsWith("{\"type\":\"order\"") && x.Contains("\"id\":\"" + id + "\"")) ?? "";
    }
    static void ForgetPlanTags() { ((Dictionary<string, string>)typeof(ChartBridgeAgents).GetField("PlanTags", PS).GetValue(null)).Clear(); }

    static void PlanIdOnOrders()
    {
        Fresh();   // SIM-E, auto, 10:00
        string pid = NewId(), day = Path.Combine(Dir, "agent-manrae-day.txt");
        int s0 = N(page);
        Order e = PlacedOn(sime, Good(pid));
        Check(e != null, "0.5.7: an entry placed for " + pid + ": " + AgentReject());
        if (e == null) return;
        string tag = Tag(e), m = OrderMsgOf(s0, e), first;
        lock (page) first = page.Skip(s0).FirstOrDefault(x => x.StartsWith("{\"type\":\"order\"") && x.Contains("\"by\":\"agent:manrae\"")) ?? "";
        Check(m.Contains("\"by\":\"agent:manrae\",\"planId\":\"" + pid + "\",\"tradable\":") && first.Contains("\"planId\":\"" + pid + "\""),
              "0.5.7: the page's order message for its entry carries planId, from the first one: " + m);
        Check(!Last(agentOut, "order").Contains("planId"), "0.5.7: the agent's own order message is unchanged (no planId)");
        Check(File.ReadAllLines(day).Contains("#tagplan\t" + tag + "\t" + pid), "0.5.7: the day file keeps the entry's plan (#tagplan): " + FileText("agent-manrae-day.txt").Replace("\n", " | "));
        Check(File.ReadAllLines(day).Where(l => l.Trim().Length > 0 && !l.StartsWith("#")).All(l => Regex.IsMatch(l, "^(session|trade|plan|entry|span|standDown|carried)\t")),
              "0.5.7: every line a ChartBridge before 0.5.7 reads is one it knows (#tagplan is a comment to it)");
        Fill(e, 1, 24999);
        Advance(500);
        List<Order> legs = Legs(sime, e);
        Check(legs.Count == 2 && legs.All(l => OrderMsgOf(s0, l).Contains("\"planId\":\"" + pid + "\"")), "0.5.7: its stop and target carry the same planId: " + string.Join(" | ", legs.Select(l => OrderMsgOf(s0, l))));
        // a restart: the plan of each tag is read back from the day file (the memory is gone)
        ForgetPlanTags();
        Restart();
        Mode("manrae", "auto");
        Check(Last(agentOut, "agentState").Contains("\"standDown\":null"), "0.5.7: a day file with #tagplan lines loads (no stand-down)");
        int s1 = N(page);
        Order stop = legs.FirstOrDefault(l => l.Name.Contains(" stop "));
        if (stop != null) { stop.StopPrice = stop.StopPrice + 0.25; Update(stop); }
        Check(stop != null && OrderMsgOf(s1, stop).Contains("\"planId\":\"" + pid + "\""), "0.5.7: after a restart its stop's order message still carries planId (read back from #tagplan): " + (stop != null ? OrderMsgOf(s1, stop) : "no stop"));
        // a page order on another account: no planId
        Settle(sime);
        // older files: no #tagplan line loads as before (no planId known), and a malformed one is skipped, never fatal
        Fresh();
        ForgetPlanTags();
        File.WriteAllLines(day, new[] { "# made-up", "# test", "session\t2026-10-09", "plan\tplan-old", "#tagplan\tZZZZ\tbad", "#tagplan\tabcdef12" });
        Restart();
        Mode("manrae", "auto");
        Check(Last(agentOut, "agentState").Contains("\"standDown\":null"), "0.5.7: a day file without good #tagplan lines (older, or malformed) loads, no stand-down");
        A(Good("plan-old"));
        Check(AgentReject().Contains("plan id plan-old was already used today"), "0.5.7: and its other lines are read as before");
        int s2 = N(page);
        Order e2 = PlacedOn(sime, Good(NewId()));
        Check(e2 != null && !OrderMsgOf(s2, e2).Contains("\"planId\":\"bad\""), "0.5.7: a malformed #tagplan line gives no planId");
        // an entry placed without a plan id (the order path alone): no planId, never a wrong one
        Settle(sime);
        ForgetPlanTags();
        Fresh();
        Order direct;
        int s3 = N(page);
        string why = ChartBridgeOrders.PlaceAgentEntry("manrae", "{\"type\":\"order\",\"account\":\"SIM-E\",\"root\":\"MNQ\",\"side\":\"buy\",\"kind\":\"limit\",\"qty\":1,\"price\":24999,\"bracket\":{\"stop\":8,\"target\":16}}", out direct);
        Check(why == null && direct != null && OrderMsgOf(s3, direct).Contains("\"by\":\"agent:manrae\"") && !OrderMsgOf(s3, direct).Contains("planId"), "0.5.7: an agent order with no plan known carries no planId: " + (why ?? OrderMsgOf(s3, direct)));
        Settle(sime);
    }

    // ------------------------------------------------------------ 0.5.7: the lost-trade error held while its own flatten runs
    static void LostHeldInFlatten()
    {
        string lost = "agent manrae had an open trade on SIM-E MNQ and its legs are gone";
        foreach (string how in new[] { "ends not flat", "ends flat", "runs on" })
        {
            string tagName = "0.5.7 (" + how + ")";
            Fresh();
            ReplayedSet().Remove("SIM-E");   // the stale record below is looked at only once the executions were read again
            File.WriteAllLines(Path.Combine(Dir, "agent-manrae-day.txt"), new[] { "# made-up", "# test", "session\t2026-10-09", "trade\tabcdef12\topen" });
            Restart();
            Mode("manrae", "auto");
            Order e = PlacedOn(sime, Good(NewId()));
            if (e == null) { Check(false, tagName + ": an entry was placed: " + AgentReject()); ReplayedSet().Add("SIM-E"); return; }
            Fill(e, 1, 24999);
            Advance(500);
            Hold = (kd, o) => kd == "cancel";   // NinjaTrader does not confirm the flatten's cancels: the job keeps running
            et = new DateTime(2026, 10, 9, 15, 55, 0);
            Last2();
            Advance(1000);
            int s0 = N(page);
            ReplayedSet().Add("SIM-E");
            Advance(1500);
            Check(!FileText("agent-manrae-day.txt").Contains("abcdef12"), tagName + ": the stale record is dropped while its flatten job runs on MNQ");
            Check(!Any(page, s0, lost) && Logged(lost + "; ChartBridge no longer treats the position as the agent's: flatten or protect it by hand (held while ChartBridge's own flatten runs on MNQ)"),
                  tagName + ": the lost-trade error is held (logged, no alarm to the pages) while the job runs");
            Advance(20000);
            Check(!Any(page, s0, lost) && Any(page, s0, "NOT FLAT"), tagName + ": still held 21 s on (the job's own NOT FLAT error speaks meanwhile)");
            if (how == "runs on")
            {
                // review of #47: a hold never lasts over 30 s: raised then, the job still running, and every 60 s as before
                Advance(10000);
                int n1 = page.Skip(s0).Count(x => x.Contains("\"level\":\"error\"") && x.Contains(lost));
                Check(n1 == 1, tagName + ": 30 s on, the job still running, the held error is raised (" + n1 + ")");
                Advance(61000);
                Check(page.Skip(s0).Count(x => x.Contains(lost)) == 2, tagName + ": and every 60 s from then, the job still running");
                Hold = null;
                foreach (Order o in Live(sime)) { o.OrderState = OrderState.Cancelled; Update(o); }
                SetPos(sime, mnq, 0); ClearMoves();
                Advance(1000);
            }
            else
            {
                Hold = null;
                foreach (Order o in Live(sime)) { o.OrderState = OrderState.Cancelled; Update(o); }
                int s1 = N(page);
                if (how == "ends flat")
                {
                    SetPos(sime, mnq, 0); ClearMoves();
                    Advance(3000);
                    Check(!Any(page, s0, lost) && Logged("agent manrae: the lost-trade error held on SIM-E MNQ is not raised: the pair is flat"), tagName + ": the job ends flat: the held error is never raised");
                }
                else
                {
                    SetPos(sime, mnq, -2); ClearMoves();   // his own short 2 meanwhile: the job ends, the pair not flat
                    Advance(5000);
                    int n = page.Skip(s1).Count(x => x.Contains("\"level\":\"error\"") && x.Contains(lost));
                    Check(n >= 1, tagName + ": the job ends with the pair not flat: the held error is raised then (" + n + ")");
                    Advance(61000);
                    Check(page.Skip(s1).Count(x => x.Contains(lost)) > n, tagName + ": and every 60 s from then, as before");
                    SetPos(sime, mnq, 0); ClearMoves();
                    Advance(1000);
                }
            }
            Settle(sime);
            et = new DateTime(2026, 10, 9, 10, 0, 0);
        }

        // review of #47: a job that does not own the pair (it never says NOT FLAT) holds nothing: the error goes at once
        Fresh();
        SetPos(sime, mnq, 1);
        ClearMoves();
        Type jt = typeof(ChartBridgeAgent).GetNestedType("FlatJob", BindingFlags.NonPublic);
        object job = Activator.CreateInstance(jt, true);
        jt.GetField("Root").SetValue(job, "MNQ"); jt.GetField("Inst").SetValue(job, mnq); jt.GetField("Owned").SetValue(job, false); jt.GetField("StartMs").SetValue(job, clock);
        object seatE = SeatObj(M, "SIM-E");   // 0.6.0: the flatten jobs and TradeLost are the seat's own
        System.Collections.IDictionary flats = (System.Collections.IDictionary)seatE.GetType().GetField("Flats").GetValue(seatE);
        object sync = typeof(ChartBridgeAgent).GetField("Sync", BindingFlags.NonPublic | BindingFlags.Instance).GetValue(M);
        lock (sync) flats["MNQ 12-26"] = job;
        int u0 = N(page);
        seatE.GetType().GetMethod("TradeLost", BindingFlags.NonPublic | BindingFlags.Instance, null, new[] { typeof(string), typeof(string) }, null).Invoke(seatE, new object[] { "MNQ", null });
        Check(page.Skip(u0).Count(x => x.Contains("\"level\":\"error\"") && x.Contains(lost)) == 1, "0.5.7 (review of #47): a flatten job that does not own the pair holds nothing: the lost-trade error at once");
        lock (sync) flats.Remove("MNQ 12-26");
        Settle(sime);
        Advance(1000);

        // review of #47: None from the page while the agent's account still holds a position (a trade it lost: not Exposed)
        Fresh();
        SetPos(sime, mnq, 1);
        ClearMoves();
        Mode("manrae", "shadow");
        P("{\"type\":\"agentAccount\",\"cid\":\"an\",\"agent\":\"manrae\",\"account\":null}");
        Check(M.Account == "SIM-E" && PageReject().Contains("agent manrae's account SIM-E has a position or a working order: choose None when it is flat"),
              "0.5.7 (review of #47): None is refused while the agent's account holds a position, even one it no longer owns: " + PageReject());
        Settle(sime);
        Advance(1000);
        P("{\"type\":\"agentAccount\",\"cid\":\"an\",\"agent\":\"manrae\",\"account\":null}");
        Check(M.Account == "-", "0.5.7: flat: None accepted");
        File.WriteAllLines(Path.Combine(Dir, "agent-manrae-account.txt"), new[] { "# made-up", "# test", "account\tSIM-E" });
        Restart();
    }

    // ------------------------------------------------------------ 0.5.7: the daily reset to None, agents
    static void DailyReset()
    {
        Fresh();   // manrae on SIM-E (chosen), auto; demob on SIM-B
        Order e = PlacedOn(sime, Good(NewId()));
        Check(e != null, "0.5.7 reset: manrae has a working entry: " + AgentReject());
        Hold = (kd, o) => kd == "cancel";   // N4: Auto ends at 17:00 on a Sim account too and its entry's cancel is sent; held here, so it still works
        Func<DateTime> was = ChartBridgeBranches.ClockUtc;
        ChartBridgeBranches.Forget();
        try { Gone(Path.Combine(Dir, "daily-reset.txt")); } catch (Exception) { }
        ChartBridgeBranches.ClockUtc = () => new DateTime(2026, 10, 9, 21, 5, 0, DateTimeKind.Utc);   // 17:05 EDT
        try
        {
            int s0 = N(page);
            SteadyAll(); ChartBridgeBranches.Check();
            Check(M.Account == "SIM-E" && Any(page, s0, "Daily reset (17:00 ET): agent manrae stays on SIM-E: it has a position or a working order there"),
                  "0.5.7 reset: manrae with a working entry keeps SIM-E; the pages get a note naming it");
            Check(ModeNow() == "shadow" && sime.Calls.Any(c => c.StartsWith("cancel " + e.Name)) && Any(page, s0, "Agent manrae: the trading day ended (17:00 ET): Auto is off on SIM-E"),
                  "N4: on a Sim account too, Auto is off at 17:00 and its unfilled entry is sent a cancel; the account stays while it works: " + ModeNow());
            Hold = null;
            Check(D.Account == "-" && FileText("agent-demob-account.txt").Contains("account\t-") && page.Skip(s0).Any(x => x.Contains("Daily reset (17:00 ET): ") && x.Contains("agent demob") && x.Contains(" on None now")) && D.StripJson().Contains("\"account\":null"),
                  "0.5.7 reset: demob, flat with nothing working on SIM-B: None, saved, the pages told");
            Check(Logged("agent demob account None (nothing trades), was SIM-B, by the daily reset (17:00 ET)"), "0.5.7 reset: logged");
            Check(Any(page, s0, "Daily reset (17:00 ET): the bot (off) stays on SIM-Z for now: SIM-Z is not in NinjaTrader yet"),
                  "0.6.3 H1: in the 17:00 break too, a branch on an account NinjaTrader does not list is kept (was: counted as idle and put on None)");
        }
        finally { ChartBridgeBranches.ClockUtc = was; ChartBridgeBranches.Forget(); }
        Settle(sime);
        File.WriteAllLines(Path.Combine(Dir, "agent-demob-account.txt"), new[] { "# made-up", "# test", "account\tSIM-B" });
        Restart();

        // the bot and the copier OFF (the ruling of 2026-10-14: a branch that is off is reset too, from its file, so it never comes
        // back on with yesterday's account); a position or a working order on its account still skips it, with the note
        bool botWas = ChartBridgeBot.Enabled, copierWas = ChartBridgeCopier.Enabled;
        string botFile = Path.Combine(Dir, "bot-account.txt"), copFile = Path.Combine(Dir, "copier.txt");
        string botBefore = FileText("bot-account.txt"), copBefore = File.Exists(copFile) ? FileText("copier.txt") : null;
        ChartBridgeBot.Stop(); ChartBridgeSwitches.Note("bot", "off");
        ChartBridgeCopier.Stop(); ChartBridgeSwitches.Note("copier", "off");
        File.WriteAllLines(botFile, new[] { "# made-up", "# test", "account\tSIM-C" });
        File.WriteAllLines(copFile, new[] { "# made-up", "leader\tSIM-D", "mode\texecutions", "follower\tEVAL-A\toff\t1\tmicro\t0" });
        SetPos(simc, mnq, 1);
        ChartBridgeBranches.Forget();
        try { Gone(Path.Combine(Dir, "daily-reset.txt")); } catch (Exception) { }
        ChartBridgeBranches.ClockUtc = () => new DateTime(2026, 10, 12, 21, 5, 0, DateTimeKind.Utc);   // a Monday, 17:05 EDT
        try
        {
            Check(!ChartBridgeBot.Enabled && !ChartBridgeCopier.Enabled, "0.5.7 reset (off): the bot and the copier are off");
            int s0 = N(page);
            SteadyAll(); ChartBridgeBranches.Check();
            Check(FileText("bot-account.txt").Contains("account\tSIM-C") && Any(page, s0, "Daily reset (17:00 ET): the bot (off) stays on SIM-C: it has a position or a working order there"),
                  "0.5.7 reset (off): the bot off with a position on its account keeps it, with a note naming it");
            Check(!FileText("copier.txt").Contains("leader\t") && FileText("copier.txt").Contains("follower\tEVAL-A\toff") && FileText("copier.txt").Contains("mode\texecutions") &&
                  page.Skip(s0).Any(x => x.Contains("Daily reset (17:00 ET): ") && x.Contains(" and the copier's leader are on None now")),
                  "0.5.7 reset (off): the copier off, its leader flat: the leader line goes, every other line stays: " + FileText("copier.txt").Replace("\n", " | "));
            Settle(simc);
            ChartBridgeBranches.ClockUtc = () => new DateTime(2026, 10, 13, 21, 5, 0, DateTimeKind.Utc);   // the next day, flat
            SteadyAll(); ChartBridgeBranches.Check();
            Check(FileText("bot-account.txt").Contains("account\t-") && Logged("bot account None (nothing trades), was SIM-C, by the daily reset (17:00 ET; the bot channel is off)"),
                  "0.5.7 reset (off): the next day, flat: the bot off goes to None (bot-account.txt account<TAB>-)");
            ChartBridgeAgents.RefreshFiles();
            Check(ChartBridgeAgents.BotAccountForAgents() == "-", "0.5.7 reset (off): the agents read the bot's None (it clashes with nobody)");
        }
        finally
        {
            ChartBridgeBranches.ClockUtc = was; ChartBridgeBranches.Forget();
            Settle(simc);
            File.WriteAllText(botFile, botBefore);
            if (copBefore != null) File.WriteAllText(copFile, copBefore); else Gone(copFile);
            if (copierWas) { ChartBridgeSwitches.Note("copier", "on"); }
            if (botWas) { ChartBridgeSwitches.Note("bot", "on"); ChartBridgeBot.Start(false); }
            Restart();
        }
    }

    static void Review052()
    {
        // 1. a holiday halt (Thanksgiving, 13:00) and an early close (the day after Thanksgiving, 13:15). 0.8.0 (the reset build item 10):
        // on a session the shared CME calendar covers, an agent is flat 5 minutes before such a close (check/OrderPathHarness.cs), so a
        // position is held into the halt only when that flatten could not run; the halt's own guard is proved on 2028's sessions, past
        // the shared calendar (nothing is cut there), as it was on 2026's before 0.8.0.
        HaltFlatten("Thanksgiving 13:00", new DateTime(2028, 11, 23, 12, 50, 0), new DateTime(2028, 11, 23, 12, 59, 59), new DateTime(2028, 11, 23, 13, 0, 0), new DateTime(2028, 11, 23, 18, 5, 0));
        HaltFlatten("the day after Thanksgiving 13:15", new DateTime(2028, 11, 24, 13, 5, 0), new DateTime(2028, 11, 24, 13, 14, 59), new DateTime(2028, 11, 24, 13, 15, 0), new DateTime(2028, 11, 26, 18, 5, 0));

        // 2. keepMode: kept only when it names the agent's mode now; else shadow, as until 0.5.1
        Fresh();   // SIM-E, auto
        P(AccountKeep("SIM-D", "auto"));
        Check(M.Account == "SIM-D" && Last(page, "agent").Contains("\"mode\":\"auto\"") && FileText("agent-manrae.log").Contains("account SIM-D (Sim), was SIM-E, set by the page; mode auto kept"),
              "0.5.2 review: keepMode auto with the agent in auto: the mode is kept");
        P(AccountKeep("SIM-E", null));
        Check(M.Account == "SIM-E" && Last(page, "agent").Contains("\"mode\":\"shadow\"") && FileText("agent-manrae.log").Contains("mode shadow (was auto: the page did not say which mode it showed)"),
              "0.5.2 review: an older page (no keepMode; its question said the agent goes to Shadow): shadow, as until 0.5.1");
        Mode("manrae", "copilot");
        P(AccountKeep("SIM-D", "auto"));
        Check(M.Account == "SIM-D" && Last(page, "agent").Contains("\"mode\":\"shadow\"") && FileText("agent-manrae.log").Contains("mode shadow (was copilot: the page's question named auto)"),
              "0.5.2 review: keepMode auto but the agent is in copilot now (another page changed it): shadow");
        int rj = Count(page, "reject");
        P(AccountKeep("SIM-E", "fast"));
        Check(Count(page, "reject") > rj && PageReject().Contains("keepMode must be shadow, copilot or auto") && M.Account == "SIM-D", "0.5.2 review: keepMode must be a mode: refused, nothing changed");
        Mode("manrae", "copilot");
        P(AccountKeep("SIM-E", "copilot"));
        Check(M.Account == "SIM-E" && Last(page, "agent").Contains("\"mode\":\"copilot\""), "0.5.2 review: keepMode copilot with the agent in copilot: kept");

        // 3. a restart after 18:00 with a position from the session before (its 15:55 flatten lost): flattened, the market open
        Fresh();
        SessionRules("18:00", "15:25", "15:55");
        et = new DateTime(2026, 10, 8, 12, 0, 0);
        Advance(1000);
        if (ModeNow() != "auto") Mode("manrae", "auto");   // F4: the clock moved back a trading day, where Auto is set again
        Order e = PlacedOn(sime, Good(NewId()));
        Check(e != null, "a position from Thursday's session");
        if (e != null)
        {
            Fill(e, 1, 24999);
            Advance(1000);
            et = new DateTime(2026, 10, 8, 18, 30, 0);   // Friday's session (18:00 to 15:25: inside the window); its 15:55 flatten never ran
            Restart();
            Mode("manrae", "auto");
            int calls = sime.Calls.Count, from = N(page);
            Last2();
            Advance(2000);
            Check(sime.Calls.Skip(calls).Count(c => c.StartsWith("cancel CB#")) == 2 && Any(page, from, "held a position from an earlier session (its 15:55 flatten did not finish): flattened by its rules"),
                  "0.5.2 review: a restart after 18:00 with a position whose trade began in the session before: the flatten starts at once: " + string.Join(" | ", sime.Calls.Skip(calls)));
            Settle(sime);
            Advance(2000);
            int c2 = sime.Calls.Count;
            Order e2 = PlacedOn(sime, Good(NewId()));
            Check(e2 != null, "0.5.2 review: once flat, the new session trades as usual (18:30 is inside its window)");
            Settle(sime);
        }

        // 4. (re-review LOW B) the roll while running, then a restart: the 15:55 flatten cannot finish (its cancels are held), the
        // 18:00:30 roll carries the open trade into Friday's session, a restart at 18:30: still flattened at once (the day file's
        // carried line), not at Friday's 15:55
        Fresh();
        SessionRules("18:00", "15:25", "15:55");
        et = new DateTime(2026, 10, 8, 12, 0, 0);
        Advance(1000);
        if (ModeNow() != "auto") Mode("manrae", "auto");   // F4, as above
        e = PlacedOn(sime, Good(NewId()));
        Check(e != null, "re-review B: a position from Thursday's session");
        if (e != null)
        {
            Fill(e, 1, 24999);
            Advance(1000);
            Hold = (kind, o) => kind == "cancel";   // NinjaTrader never confirms the cancels: the flatten cannot finish
            et = new DateTime(2026, 10, 8, 15, 55, 0);
            Last2();
            Advance(1000);
            Check(sime.Calls.Any(c => c.StartsWith("cancel CB#")) && PosOf(sime, mnq) == 1 && Legs(sime, e).All(IsLive), "re-review B: 15:55: the flatten sends its cancels, none confirmed; still long 1");
            et = new DateTime(2026, 10, 8, 18, 0, 30);   // the roll, while running
            Advance(1000);
            Check(FileText("agent-manrae-day.txt").Contains("session\t2026-10-09") && System.Text.RegularExpressions.Regex.IsMatch(FileText("agent-manrae-day.txt"), "trade\t[0-9a-f]{8}\topen") &&
                  System.Text.RegularExpressions.Regex.IsMatch(FileText("agent-manrae-day.txt"), "carried\t[0-9a-f]{8}"),
                  "re-review B: the roll saves the open trade under Friday's session, with its carried line: " + FileText("agent-manrae-day.txt").Replace("\n", " | "));
            Hold = null;
            et = new DateTime(2026, 10, 8, 18, 30, 0);
            Restart();
            Mode("manrae", "auto");
            int calls = sime.Calls.Count, from = N(page);
            Last2();
            Advance(2000);
            Check(sime.Calls.Skip(calls).Count(c => c.StartsWith("cancel CB#")) == 2 && Any(page, from, "held a position from an earlier session (its 15:55 flatten did not finish): flattened by its rules"),
                  "re-review B: a roll while running, then a restart at 18:30: the position from Thursday is flattened at once, not at Friday's 15:55: " + string.Join(" | ", sime.Calls.Skip(calls)));
            Settle(sime);
            Advance(2000);
            Check(!FileText("agent-manrae-day.txt").Contains("carried\t"), "re-review B: flat: the carried line is gone from the day file");
            Restart();
            Mode("manrae", "auto");
            calls = sime.Calls.Count; from = N(page);
            Last2();
            Advance(2000);
            Check(!sime.Calls.Skip(calls).Any(c => c.StartsWith("cancel CB#")) && !Any(page, from, "earlier session"), "re-review B: a second restart, flat: nothing to flatten");
            Order e3 = PlacedOn(sime, Good(NewId()));
            Check(e3 != null, "re-review B: once flat, the new session trades as usual");
            Settle(sime);
        }
        Hold = null;

        // 5. (re-check) a carried line whose position is already flat, a restart, and a fresh Auto entry filled before any pass:
        // check 8 found the agent flat, so the carried line goes there and then, and the fresh trade is never flattened
        CarriedFresh(false);
        // 6. (re-check) the same with the carried tag put back after the fill (as if check 8 had not cleared it): still never
        // flattened, because the fresh trade's tag is not carried (Carried not empty is not enough)
        CarriedFresh(true);
        et = new DateTime(2026, 10, 9, 10, 0, 0);
    }

    static HashSet<string> CarriedOf(ChartBridgeAgent m) { return (HashSet<string>)typeof(ChartBridgeAgent).GetField("Carried", BindingFlags.NonPublic | BindingFlags.Instance).GetValue(m); }

    static void CarriedFresh(bool putBack)
    {
        string label = putBack ? "re-check (carried tag put back after the fill)" : "re-check";
        Fresh();
        SessionRules("18:00", "15:25", "15:55");
        et = new DateTime(2026, 10, 8, 18, 30, 0);   // Friday's session, inside the 18:00 window
        Advance(1000);
        Settle(sime);
        Advance(1000);
        ChartBridgeAgents.Stop();
        File.WriteAllText(Path.Combine(Dir, "agent-manrae-day.txt"), "session\t2026-10-09\ncarried\tdeadbeef\n");
        ChartBridgeAgents.Start(false);
        ac = new ChartBridgeClient(null, -100);
        ac.Tap = x => { lock (agentOut) agentOut.Add(x); };
        M.Attach(ac);
        A("{\"type\":\"agentHello\",\"name\":\"Manrae\",\"build\":\"sample-build-1\"}");
        Check(CarriedOf(M).Contains("deadbeef"), label + ": the restart reads the carried line");
        Mode("manrae", "auto");
        int calls = sime.Calls.Count, from = N(page);
        Order e = PlacedOn(sime, Good(NewId()));   // no pass since the start
        Check(e != null, label + ": a fresh Auto entry is placed before any pass");
        if (e == null) return;
        Check(putBack || (CarriedOf(M).Count == 0 && !FileText("agent-manrae-day.txt").Contains("carried\t")), label + ": check 8 found the agent flat: the carried line is gone at once (memory and day file)");
        Fill(e, 1, 24999);
        if (putBack) CarriedOf(M).Add("deadbeef");
        Last2();
        Advance(3000);
        Check(!sime.Calls.Skip(calls).Any(c => c.StartsWith("cancel CB#") || c.Contains(" ag:manrae flat ")) && !Any(page, from, "earlier session") && !Any(page, from, "by its rules") && PosOf(sime, mnq) == 1 && Legs(sime, e).All(IsLive),
              "0.5.2 " + label + ": a fresh trade of this session is never flattened as if it came from an earlier session: " + string.Join(" | ", sime.Calls.Skip(calls)));
        Settle(sime);
        Advance(2000);
        if (putBack) CarriedOf(M).Clear();   // the harness's Settle leaves the ledger's trade open, so that pass never finds it flat
        else Check(CarriedOf(M).Count == 0, label + ": flat: Carried is empty");
    }

    // ------------------------------------------------------------ 0.6.2 (SPEC CE-2): stand-downs on a group, and league seats
    // Made-up builds (sample-build-1 is manrae's hello), made-up kinds and whys; nothing here is a real rating.
    static string SdFile { get { return Path.Combine(Dir, "agent-standdowns.txt"); } }
    static string SD(string gid, string kind = "edge watch", string why = "made-up: live mean below the exam mean by more than 2 SE")
    {
        return "{\"type\":\"standDown\",\"group\":\"" + gid + "\",\"kind\":\"" + kind + "\",\"why\":\"" + why + "\"}";
    }
    static void NoStandDowns() { try { Gone(SdFile); } catch (Exception) { } }
    static string Clear(string build, string gid, string cid = "sc") { return "{\"type\":\"agentStandDownClear\",\"cid\":\"" + cid + "\",\"build\":\"" + build + "\",\"group\":\"" + gid + "\"}"; }
    static bool Rejected(string cid) { return PageReject().Contains("\"cid\":\"" + cid + "\""); }
    const string SdWords = "build sample-build-1 stands down on group Lucid (edge watch: made-up: live mean below the exam mean by more than 2 SE): no new entries from it on that group";
    // The 0.6.1 reader of agent-<id>-account.txt, line for line (ChartBridgeAgent.LoadAccount at a771b92): only account<TAB><name> and
    // group<TAB><id> are understood; any other line stands the agent down. An older ChartBridge reading league<TAB><account>.
    static string OldReader(string text)
    {
        string found = null, foundGroup = null;
        foreach (string raw in text.Split('\n'))
        {
            string line = raw.Trim();
            if (line.Length == 0 || line.StartsWith("#")) continue;
            string[] p = line.Split('\t');
            if (found == null && foundGroup == null && p.Length == 2 && p[0] == "account" && p[1].Length > 0) found = p[1];
            else if (found == null && foundGroup == null && p.Length == 2 && p[0] == "group" && Regex.IsMatch(p[1], "^g[1-9][0-9]{0,8}$")) foundGroup = p[1];
            else return "stands down";
        }
        return found == null && foundGroup == null ? "stands down" : "reads " + (found ?? foundGroup);
    }

    // A new connection whose hello names this build (fix round 1: one build per connection).
    static void RestartAs(string build)
    {
        ChartBridgeAgents.Stop();
        ChartBridgeAgents.Start(false);
        ac = new ChartBridgeClient(null, -100);
        ac.Tap = x => { lock (agentOut) agentOut.Add(x); };
        M.Attach(ac);
        A("{\"type\":\"agentHello\",\"name\":\"Manrae\",\"build\":\"" + build + "\"}");
    }
    static int Banners(string has) { lock (page) return page.Count(x => x.Contains("\"type\":\"status\"") && x.Contains(has)); }
    static int LogLines(string has) { lock (NinjaTrader.Code.Output.Lines) return NinjaTrader.Code.Output.Lines.Count(x => x.Contains(has)); }

    static void StandDownsAndLeague()
    {
        Part("0.6.2 setup", () =>
        {
            NoStandDowns();
            WriteGroup("SIM-A", "SIM-B", "SIM-C");
            ChartBridgeOrders.ReadConfig("tradeAccounts", "Sim101, EVAL-A, SIM-A, SIM-B, SIM-C, SIM-D, SIM-E, SIM-U");
            Check(ChartBridgeGroups.NameOf("g1") == "Lucid", "0.6.2: group Lucid (g1) holds SIM-A, SIM-B, SIM-C");
        });

        Part("0.6.2 raise, then a group pick is refused whole", () =>
        {
            GroupFresh();
            long rev = Rev();
            int s0 = N(page);
            A(SD("g1"));
            string file = FileText("agent-standdowns.txt");
            Check(Regex.IsMatch(file, "^#[^\n]*\n#[^\n]*\nstandDown\tsample-build-1\tg1\t[0-9]{13}\tedge watch\tmade-up: live mean below the exam mean by more than 2 SE\n$"),
                  "0.6.2: agent-standdowns.txt: two # lines, then standDown<TAB><build><TAB><group><TAB><UTC ms><TAB><kind><TAB><why>: " + file.Replace("\n", " | ").Replace("\t", " > "));
            string st = Last(agentOut, "agentState");
            Check(st.Contains("\"groupStandDown\":{\"group\":\"g1\",\"kind\":\"edge watch\",\"why\":\"made-up: live mean below the exam mean by more than 2 SE\",\"at\":") && st.Contains("\"standDown\":\"" + SdWords),
                  "0.6.2: agentState.groupStandDown to the runner, and standDown says why: " + st);
            M.OnMessage(ac, "{\"type\":\"beat\"}"); Tick(); clock += 1100; Tick();
            string strip = Last(page, "agent");
            Check(strip.Contains("\"standDowns\":[{\"group\":\"g1\",\"why\":\"made-up: live mean below the exam mean by more than 2 SE\",\"kind\":\"edge watch\",\"at\":") && strip.Contains("\"league\":false"),
                  "0.6.2: the pages' agent.standDowns [{group, why, kind, at}] (and league false): " + strip);
            string list = Last(page, "agentStandDowns");
            Check(list.StartsWith("{\"type\":\"agentStandDowns\",\"list\":[{\"build\":\"sample-build-1\",\"group\":\"g1\",\"name\":\"Lucid\",\"why\":") && list.EndsWith("],\"error\":null}") &&
                  Any(page, s0, "Agent manrae stood down build sample-build-1 on group Lucid (edge watch: "), "0.6.2: the pages' agentStandDowns list and a status warning: " + list);
            int calls = Abc().Sum(a => a.Calls.Count);
            clock += 1000;
            A(GPlan(NewId(), "1,1,1", rev));
            Check(AgentReject().Contains(SdWords) && Abc().Sum(a => a.Calls.Count) == calls, "0.6.2: a plan for the group is refused whole at check 2, nothing placed: " + AgentReject());
            A(SD("g1", "blow streak", "made-up: 3 eval blows in a row"));
            Check(Regex.Matches(FileText("agent-standdowns.txt"), "standDown\t").Count == 1 && FileText("agent-standdowns.txt").Contains("\tedge watch\t") && Logged("it stands down already (kept as first raised)"),
                  "0.6.2: raised again: one stand-down, kept as first raised");
            A(SD("g9"));
            Check(AgentReject().Contains("there is no group g9"), "0.6.2: a group that is not there: refused: " + AgentReject());
            A(SD("g1", "", "x"));
            Check(AgentReject().Contains("standDown needs a kind of 1 to 40 characters"), "0.6.2: a kind is needed: " + AgentReject());
        });

        Part("0.6.2 one account inside the group; outside it, and another build, unaffected", () =>
        {
            WriteGroup("SIM-A", "SIM-B", "SIM-C", "SIM-E");
            Fresh();   // manrae on SIM-E (one account, in Lucid now), auto
            Check(M.StripJson().Contains("\"standDowns\":[{\"group\":\"g1\""), "0.6.2: the stand-down survives the restart (Fresh restarts)");
            Order e = PlacedOn(sime, Good(NewId()));
            Check(e == null && AgentReject().Contains(SdWords), "0.6.2: one account inside the group: refused at check 2: " + AgentReject());
            P("{\"type\":\"agentAccount\",\"cid\":\"sd1\",\"agent\":\"manrae\",\"account\":\"SIM-D\",\"keepMode\":\"auto\"}");
            e = PlacedOn(simd, Good(NewId()));
            Check(e != null && !M.StripJson().Contains("\"standDown\":\"build"), "0.6.2: SIM-D is in no group: the same build places there: " + AgentReject());
            Settle(simd);
            P("{\"type\":\"agentAccount\",\"cid\":\"sd2\",\"agent\":\"manrae\",\"account\":\"SIM-E\",\"keepMode\":\"auto\"}");
            RestartAs("sample-build-2"); Mode("manrae", "auto"); Last2();   // fix round 1: a build changes only with a new connection
            e = PlacedOn(sime, Good(NewId()));
            Check(e != null, "0.6.2: another build on the same group places (a stand-down is the build's): " + AgentReject());
            Settle(sime);
            Restart(); Mode("manrae", "auto"); Last2();
            WriteGroup("SIM-A", "SIM-B", "SIM-C");   // SIM-E leaves Lucid
            e = PlacedOn(sime, Good(NewId()));
            Check(e != null, "0.6.2: SIM-E left the group: its entries go again (the group is read at each check): " + AgentReject());
            Settle(sime);
            // the gate under PlaceLock for this seat (PlacingProblem): SIM-E back in Lucid, asked directly
            WriteGroup("SIM-A", "SIM-B", "SIM-C", "SIM-E");
            Check((ChartBridgeAgents.PlacingProblem("manrae", "SIM-E", "limit", true, 24999, 0, 0.25) ?? "").Contains(SdWords) && ChartBridgeAgents.PlacingProblem("manrae", "SIM-D", "limit", true, 24999, 0, 0.25) == null,
                  "0.6.2: PlacingProblem per seat: SIM-E (in Lucid) refused, SIM-D (no group) passes");
            WriteGroup("SIM-A", "SIM-B", "SIM-C");
        });

        Part("0.6.2 exits pass: legs, the agent's flatten, flatAt", () =>
        {
            NoStandDowns();
            GroupFresh();
            Order[] e = PlaceAll(GPlan(NewId(), "2,3,4", Rev()));
            if (e.Any(x => x == null)) { Check(false, "0.6.2 exits: placed: " + AgentReject()); return; }
            Fill(e[0], 2, 24999); Fill(e[1], 3, 24999); Fill(e[2], 4, 24999);
            A(SD("g1"));
            Advance(2000);
            Check(Abc().All(a => Legs(a, e[Array.IndexOf(Abc(), a)]).Count(IsLive) == 2) && PosOf(simb, mnq) == 3, "0.6.2: stood down with a position: every seat keeps its stop and target");
            A("{\"type\":\"flatten\",\"account\":\"SIM-B\"}");
            for (int i = 0; i < 3; i++) { Last2(); Advance(1000); }
            Order fb = FlatOn(simb);
            Check(fb != null && fb.Quantity == 3, "0.6.2: the agent's own flatten goes while stood down");
            if (fb != null) Fills(fb, "SDB", 25000);
            et = new DateTime(2026, 10, 9, 15, 55, 0);
            FlattenFills(25000);
            Check(Abc().All(Flat), "0.6.2: flatAt closes every seat while stood down");
            et = new DateTime(2026, 10, 9, 10, 0, 0);
        });

        Part("0.6.2 exits pass: protect and the stop placed again", () =>
        {
            NoStandDowns();
            WriteGroup("SIM-A", "SIM-B", "SIM-C", "SIM-E");
            Fresh();   // manrae on SIM-E (in Lucid)
            Order e = PlacedOn(sime, Plan(NewId(), "MNQ", "buy", "limit", "24999", 2, 8, 16, 600));
            if (e == null) { Check(false, "0.6.2 protect: placed: " + AgentReject()); return; }
            Hold = (kind, o) => kind == "cancel" && o == e;   // the broker has not acted on the cancel when the fill comes
            A(SD("g1"));
            Check(sime.Calls.Any(c => c == "cancel " + e.Name), "0.6.2: raising it cancels the unfilled entry on the group");
            ChartBridgeOrders.NoteLast("MNQ", 24996);   // the stop level already traded when the late fill is handled
            Fill(e, 1, 24999);
            lock (sime.Executions) sime.Executions.Add(new Execution { Order = e, OrderId = e.OrderId, Instrument = mnq, MarketPosition = MarketPosition.Long, Quantity = 1, Price = 24999, Time = DateTime.Now, ExecutionId = "XSD1" });
            Hold = null;
            Order px;
            lock (sime.Orders) px = sime.Orders.LastOrDefault(o => (o.Name ?? "").Contains(" protect "));
            Check(px != null && px.OrderType == OrderType.Market, "0.6.2: the protective exit still goes while stood down: " + (px != null ? px.Name : "none"));
            if (px != null) Fills(px, "PSD1", 24996);
            e.OrderState = OrderState.Cancelled; Update(e);
            Settle(sime);
            // the stop placed again over the shut market (C1's case), stood down
            NoStandDowns();
            Restart(); Mode("manrae", "auto"); Last2();
            e = PlacedOn(sime, Good(NewId()));
            if (e == null) { Check(false, "0.6.2 restop: placed: " + AgentReject()); return; }
            Fill(e, 1, 24999);
            A(SD("g1"));
            et = new DateTime(2026, 10, 12, 16, 59, 59);
            Hold = (kd, o) => kd == "submit" && (o.Name ?? "").EndsWith(" ag:manrae flat");
            Advance(1000);
            Hold = null;
            foreach (Order o in Live(sime).Where(x => (x.Name ?? "").EndsWith(" ag:manrae flat"))) { o.OrderState = OrderState.Rejected; Update(o); }
            et = new DateTime(2026, 10, 12, 17, 0, 30);
            Advance(11000);
            Order rs;
            lock (sime.Orders) rs = sime.Orders.LastOrDefault(o => IsLive(o) && (o.Name ?? "") == "CB#" + Tag(e) + " ag:manrae stop p24997");
            Check(rs != null && rs.OrderType == OrderType.StopMarket, "0.6.2: over the shut market its stop is placed again while stood down");
            et = new DateTime(2026, 10, 12, 18, 0, 30);
            Last2();
            Advance(5000);
            Order fl = FlatOn(sime);
            if (fl != null) Fills(fl, "FSD2", 25000);
            Settle(sime);
            et = new DateTime(2026, 10, 9, 10, 0, 0);
            WriteGroup("SIM-A", "SIM-B", "SIM-C");
        });

        Part("0.6.2 raise mid fan-out", () =>
        {
            NoStandDowns();
            GroupFresh();
            long rev = Rev();
            ChartBridgeClient was = ac;
            Hold = (kind, o) => { if (kind == "submit" && o.Account == sima && ChartBridgeAgents.IsEntryName(o.Name)) M.OnMessage(was, SD("g1")); return false; };
            int na = OrdersOn(sima), nb = OrdersOn(simb), nc = OrdersOn(simc);
            Last2();
            M.OnMessage(was, GPlan(NewId(), "1,1,1", rev));
            Hold = null;
            Order ea = EntryAfter(sima, na);
            Check(ea != null && ea.OrderState == OrderState.Cancelled && EntryAfter(simb, nb) == null && EntryAfter(simc, nc) == null,
                  "0.6.2: raised at seat 1 of 3: seats 2 and 3 are not placed (PlacingProblem under PlaceLock) and seat 1's entry is cancelled");
            Check(Logged("SIM-B refused: " + SdWords), "0.6.2: the refusal is said per seat");
        });

        Part("0.6.2 open proposals expire", () =>
        {
            NoStandDowns();
            GroupFresh();
            Mode("manrae", "copilot");
            string id = NewId();
            A(GPlan(id, "1,1,1", Rev()));
            Check(Last(page, "agentProposal").Contains("\"state\":\"open\""), "0.6.2 copilot: a proposal open");
            int a0 = N(agentOut);
            A(SD("g1"));
            Check(Last(page, "agentProposal").Contains("\"id\":\"" + id + "\"") && Last(page, "agentProposal").Contains("\"state\":\"expired\"") &&
                  AnswersFrom(a0).Any(x => x.Contains("\"answer\":\"expired\"") && x.Contains("stands down: " + SdWords)), "0.6.2: raising it expires the open proposal: " + string.Join(" | ", AnswersFrom(a0)));
            Mode("manrae", "auto");
        });

        Part("0.6.2 a restart and the 18:00 roll keep it; a deleted group drops it", () =>
        {
            GroupFresh();   // a restart
            A(GPlan(NewId(), "1,1,1", Rev()));
            Check(AgentReject().Contains(SdWords), "0.6.2: after a restart the stand-down holds: " + AgentReject());
            et = new DateTime(2026, 10, 12, 10, 0, 0);   // Monday: the 18:00 roll has run
            Tick();
            Check(FileText("agent-manrae-day.txt").Contains("session\t2026-10-12"), "0.6.2: the day rolled");
            clock += 1000;
            A(GPlan(NewId(), "1,1,1", Rev()));
            Check(AgentReject().Contains(SdWords) && FileText("agent-standdowns.txt").Contains("standDown\tsample-build-1\tg1\t"), "0.6.2: after the 18:00 roll the stand-down holds: " + AgentReject());
            et = new DateTime(2026, 10, 9, 10, 0, 0);
            // a line for a group that is gone is dropped at the start
            File.AppendAllText(SdFile, "standDown\tsample-build-1\tg7\t1791467200000\tblow streak\tmade-up: a group since deleted\n");
            Restart();
            Check(!FileText("agent-standdowns.txt").Contains("\tg7\t") && FileText("agent-standdowns.txt").Contains("\tg1\t") && Logged("agent stand-down of build sample-build-1 on group g7 dropped: the group is gone"),
                  "0.6.2: at the start, a stand-down on a group that is not there is dropped");
            int s0 = N(page);
            OnClient(pc, "{\"type\":\"groupDelete\",\"cid\":\"gdel\",\"group\":\"g1\"}");
            Check(!Rejected("gdel") && !FileText("agent-standdowns.txt").Contains("standDown\t") && ChartBridgeAgents.StandDownsOf(null).Count == 0 &&
                  page.Skip(s0).Any(x => x.StartsWith("{\"type\":\"agentStandDowns\",\"list\":[],")), "0.6.2: Lucid deleted: its stand-down is dropped (memory, file, the pages): " + PageReject());
            Check(Logged("agent stand-down of build sample-build-1 on group g1 dropped: the group was deleted"), "0.6.2: logged");
            WriteGroup("SIM-A", "SIM-B", "SIM-C");
        });

        Part("0.6.2 the agent cannot clear; the page clears", () =>
        {
            NoStandDowns();
            GroupFresh();
            A(SD("g1"));
            A("{\"type\":\"agentStandDownClear\",\"build\":\"sample-build-1\",\"group\":\"g1\"}");
            Check(AgentReject().Contains("unknown agent message type agentStandDownClear"), "0.6.2: the agent has no clear message: " + AgentReject());
            A("{\"type\":\"standDown\",\"group\":\"g1\",\"kind\":\"edge watch\",\"why\":\"x\",\"clear\":true}");
            Check(AgentReject().Contains("unknown key \\\"clear\\\" in standDown") && FileText("agent-standdowns.txt").Contains("standDown\tsample-build-1\tg1\t"), "0.6.2: standDown takes no clear key; the stand-down stays: " + AgentReject());
            // signed-in v3 pages only
            List<string> other = new List<string>();
            ChartBridgeClient pv = new ChartBridgeClient(null, 602) { Origin = "http://localhost:8765" };
            pv.Tap = x => { lock (other) other.Add(x); };
            Clients()[602] = pv;
            OnClient(pv, Clear("sample-build-1", "g1", "nv"));
            Check(other.Any(x => x.Contains("\"cid\":\"nv\"") && x.Contains("this connection may not trade")) && FileText("agent-standdowns.txt").Contains("\tg1\t"), "0.6.2: a page not signed in cannot clear");
            ChartBridgeClient dummy; Clients().TryRemove(602, out dummy);
            P(Clear("sample-build-2", "g1", "c1"));
            Check(Rejected("c1") && PageReject().Contains("no stand-down of build sample-build-2 on group g1"), "0.6.2: a clear for another build: refused: " + PageReject());
            P(Clear("sample-build-1", "lucid", "c2"));
            Check(Rejected("c2") && PageReject().Contains("group must be a group id"), "0.6.2: a group that is no id: refused");
            P("{\"type\":\"agentStandDownClear\",\"cid\":\"c3\",\"agent\":\"manrae\",\"build\":\"sample-build-1\",\"group\":\"g1\"}");
            Check(Rejected("c3") && PageReject().Contains("unknown key \\\"agent\\\" in agentStandDownClear"), "0.6.2: strict keys");
            // gate 7: counted with every other order action
            lock (pc.Actions) pc.Actions.Clear();
            for (int i = 0; i < 10; i++) OnClient(pc, Clear("sample-build-9", "g1", "r" + i));
            OnClient(pc, Clear("sample-build-1", "g1", "r10"));
            Check(Rejected("r10") && PageReject().Contains("too many order actions") && FileText("agent-standdowns.txt").Contains("\tg1\t"), "0.6.2: gate 7 counts the clear");
            clock += 1500;
            int s0 = N(page);
            P(Clear("sample-build-1", "g1", "c4"));
            Check(!Rejected("c4") && !FileText("agent-standdowns.txt").Contains("standDown\t") && Logged("cleared on the page") && FileText("agent-manrae.log").Contains("cleared on the page") &&
                  Any(page, s0, "cleared on the page"), "0.6.2: the page's clear: gone from the file, logged \"cleared on the page\", the pages told: " + PageReject());
            Check(Last(agentOut, "agentState").Contains("\"groupStandDown\":null"), "0.6.2: the runner sees groupStandDown null");
            Order[] e = PlaceAll(GPlan(NewId(), "1,1,1", Rev()));
            Check(e.All(x => x != null), "0.6.2: after the clear the hero trades the group again: " + AgentReject());
            SettleAll();
        });

        Part("0.6.2 an unreadable file refuses entries on prop-group accounts, never exits", () =>
        {
            // Anthony 2026-10-16: an account in a prop group is refused; an account in no group keeps trading; exits always go; with
            // groups.txt unreadable too, a Sim account is allowed and any other refused
            NoStandDowns();
            WriteGroup("SIM-A", "SIM-B", "SIM-C", "SIM-E");
            Fresh();   // manrae on SIM-E (in Lucid)
            Order e = PlacedOn(sime, Good(NewId()));
            if (e == null) { Check(false, "0.6.2 unreadable: placed: " + AgentReject()); return; }
            Fill(e, 1, 24999);
            Corrupt(SdFile, "# made-up\n# test\nstandDown\tsample-build-1\n");
            Restart(); Mode("manrae", "auto"); Last2();
            string text = FileText("agent-standdowns.txt");
            Check(Logged("agent-standdowns.txt has a line ChartBridge does not understand: every new agent entry on an account in a prop group is refused until it can be read (accounts in no group keep trading; exits always work)") &&
                  Logged("ALERT: agent-standdowns.txt has a line"), "0.6.2: unreadable: said at the start, with the alarm");
            int c0 = sime.Calls.Count;
            Advance(1000);
            A(Good(NewId()));
            Check(AgentReject().Contains("agent-standdowns.txt has a line ChartBridge does not understand") && AgentReject().Contains("(SIM-E is in group Lucid)") && sime.Calls.Skip(c0).All(c => !c.StartsWith("submit")),
                  "0.6.2: unreadable: a seat in a prop group is refused: " + AgentReject());
            Check((ChartBridgeAgents.PlacingProblem("manrae", "SIM-E", "limit", true, 24999, 0, 0.25) ?? "").Contains("agent-standdowns.txt has a line"), "0.6.2: unreadable: refused per seat under PlaceLock too");
            Check(Legs(sime, e).Count(IsLive) == 2 && Last(page, "agentStandDowns").Contains("\"error\":\"agent-standdowns.txt has a line"), "0.6.2: unreadable: the legs stay; the pages are told why");
            A(SD("g1"));
            P(Clear("sample-build-1", "g1", "u1"));
            Check(FileText("agent-standdowns.txt") == text && Rejected("u1") && PageReject().Contains("nothing was cleared"), "0.6.2: unreadable: never written over; a raise holds in memory, a clear is refused");
            A("{\"type\":\"flatten\"}");
            for (int i = 0; i < 3; i++) { Last2(); Advance(1000); }
            Order fl = FlatOn(sime);
            Check(fl != null && fl.Quantity == 1, "0.6.2: unreadable: the agent's flatten still goes (exits pass)");
            if (fl != null) Fills(fl, "FU1", 25000);
            Settle(sime);
            // a Sim league seat in no group keeps trading
            P("{\"type\":\"agentAccount\",\"cid\":\"u2\",\"agent\":\"manrae\",\"account\":\"SIM-D\",\"league\":true,\"keepMode\":\"auto\"}");
            Order ld = PlacedOn(simd, Good(NewId()));
            Check(!Rejected("u2") && M.League && ld != null, "0.6.2: unreadable: a Sim league seat in no group keeps trading: " + AgentReject());
            Settle(simd);
            // a personal account in no group (EVAL-A, LIVE to NinjaTrader) keeps trading
            P("{\"type\":\"agentAccount\",\"cid\":\"u3\",\"agent\":\"manrae\",\"account\":\"EVAL-A\",\"keepMode\":\"auto\"}");
            Order pe = PlacedOn(eval, Good(NewId()));
            Check(!Rejected("u3") && pe != null, "0.6.2: unreadable: a personal account in no group keeps trading: " + AgentReject() + " " + PageReject());
            Settle(eval);
            // groups.txt unreadable too: membership unknown: not Sim refused, Sim allowed
            string groupsWas = File.ReadAllText(GroupsFile);
            try
            {
                Corrupt(GroupsFile, "no header\n");
                ChartBridgeGroups.StartNow();
                clock += 1000;
                A(Good(NewId()));
                Check(AgentReject().Contains("groups.txt cannot be read either, so EVAL-A (not Sim) is refused") && (ChartBridgeAgents.PlacingProblem("manrae", "EVAL-A", "limit", true, 24999, 0, 0.25) ?? "").Contains("(not Sim) is refused"),
                      "0.6.2: both unreadable: an account that is not Sim is refused (check 2 and per seat): " + AgentReject());
                Check(ChartBridgeAgents.BrokenRefusal("SIM-D") == null && ChartBridgeAgents.BrokenRefusal("EVAL-A") != null,
                      "0.6.2: both unreadable: a Sim account is allowed by the stand-down file's rule (groups.txt's own rule still refuses every entry while it cannot be read)");
            }
            finally { File.WriteAllText(GroupsFile, groupsWas); ChartBridgeGroups.StartNow(); }
            NoStandDowns();
            WriteGroup("SIM-A", "SIM-B", "SIM-C");
            File.WriteAllLines(Path.Combine(Dir, "agent-manrae-account.txt"), new[] { "# made-up", "# test", "account\tSIM-E" });
            Restart(); Mode("manrae", "auto");
        });

        Part("0.6.2 unreadable file: a group agent's plan refused whole", () =>
        {
            NoStandDowns();
            WriteGroup("SIM-A", "SIM-B", "SIM-C");
            GroupFresh();   // manrae on g1 (SIM-A, SIM-B, SIM-C)
            Corrupt(SdFile, "# made-up\n# test\nstandDown\tsample-build-1\n");
            Restart(); Mode("manrae", "auto"); Last2();
            int calls = Abc().Sum(a => a.Calls.Count(c => c.StartsWith("submit")));
            Order[] e = PlaceAll(GPlan(NewId(), "1,1,1", Rev()));
            Check(e.All(x => x == null) && Abc().Sum(a => a.Calls.Count(c => c.StartsWith("submit"))) == calls && AgentReject().Contains("agent-standdowns.txt has a line ChartBridge does not understand"),
                  "round 7: unreadable file: a group agent's plan is refused whole, nothing submitted on SIM-A to SIM-C: " + AgentReject());
            NoStandDowns(); Restart();
        });

        Part("0.6.2 unreadable file: the backstop cancels the in-group entry only", () =>
        {
            NoStandDowns();
            WriteGroup("SIM-A", "SIM-B", "SIM-C", "SIM-E");   // SIM-E in Lucid; SIM-D in no group
            File.WriteAllLines(Path.Combine(Dir, "agent-demob-account.txt"), new[] { "# made-up", "# test", "account\tSIM-D" });
            Fresh();   // manrae on SIM-E, auto
            Action demob = () =>
            {
                dc = new ChartBridgeClient(null, -101);
                dc.Tap = x => { lock (demobOut) demobOut.Add(x); };
                D.Attach(dc);
                B("{\"type\":\"agentHello\",\"name\":\"Demo B\",\"build\":\"sample-b\"}");
                Mode("demob", "auto");
            };
            demob();
            Order em = PlacedOn(sime, Good(NewId()));
            Last2();
            int nd; lock (simd.Orders) nd = simd.Orders.Count;
            B(Plan(NewId(), "MNQ", "buy", "limit", "24999", 1, 8, 16, 600));
            Order ed; lock (simd.Orders) ed = simd.Orders.Skip(nd).FirstOrDefault(x => ChartBridgeAgents.IsEntryName(x.Name));
            Check(em != null && ed != null, "round 7 setup: a resting entry on SIM-E (in Lucid, manrae) and one on SIM-D (no group, demob): " + AgentReject() + " " + Last(demobOut, "reject"));
            if (em == null || ed == null) return;
            Corrupt(SdFile, "# made-up\n# test\nstandDown\tsample-build-1\n");
            // the restart: every start is Shadow, and Shadow's backstop cancels every entry by design, so each agent is put back in Auto
            // (with its hello) before the one pass, which then shows the broken-file rule alone
            Restart(); Mode("manrae", "auto"); demob(); Last2();
            Tick();
            Check(em.OrderState == OrderState.Cancelled && sime.Calls.Any(c => c == "cancel " + em.Name), "round 7: one pass: the in-group entry (SIM-E) is cancelled by the backstop");
            Check(IsLive(ed) && !simd.Calls.Any(c => c == "cancel " + ed.Name), "round 7: one pass: the no-group entry (SIM-D) keeps working");
            Settle(sime); Settle(simd);
            try { Gone(Path.Combine(Dir, "agent-demob-account.txt")); } catch (Exception) { }
            NoStandDowns();
            WriteGroup("SIM-A", "SIM-B", "SIM-C");
            Restart(); Mode("manrae", "auto");
        });

        Part("0.6.2 a file that cannot be written", () =>
        {
            NoStandDowns();
            GroupFresh();
            ChartBridgeAgents.StandDownWriteFault = () => "disk full (made up)";
            int s0 = N(page);
            A(SD("g1"));
            Check(!File.Exists(SdFile) && Any(page, s0, "agent-standdowns.txt could not be saved (disk full (made up))") && ChartBridgeAgents.StandDownsOf("sample-build-1").Count == 1,
                  "0.6.2: a raise that cannot be written holds in memory, with an error to the pages");
            P(Clear("sample-build-1", "g1", "w1"));
            Check(Rejected("w1") && PageReject().Contains("the stand-down stays") && ChartBridgeAgents.StandDownsOf("sample-build-1").Count == 1, "0.6.2: a clear that cannot be written: refused, the stand-down stays");
            ChartBridgeAgents.StandDownWriteFault = null;
            P(Clear("sample-build-1", "g1", "w2"));
            Check(!Rejected("w2") && ChartBridgeAgents.StandDownsOf(null).Count == 0, "0.6.2: written again: cleared");
        });

        Part("0.6.2 league seats", () =>
        {
            NoStandDowns();
            Fresh();   // manrae on SIM-E, auto
            Account simu = Account.All.FirstOrDefault(x => x.Name == "SIM-U") ?? NewAccount("SIM-U", Provider.Unknown);
            P("{\"type\":\"agentAccount\",\"cid\":\"l1\",\"agent\":\"manrae\",\"account\":\"EVAL-A\",\"league\":true,\"keepMode\":\"auto\"}");
            Check(Rejected("l1") && PageReject().Contains("agent manrae is a league seat: Sim accounts only") && M.Account == "SIM-E", "0.6.2: league on a LIVE account: refused at agentAccount: " + PageReject());
            P("{\"type\":\"agentAccount\",\"cid\":\"l2\",\"agent\":\"manrae\",\"account\":\"SIM-U\",\"league\":true,\"keepMode\":\"auto\"}");
            Check(Rejected("l2") && PageReject().Contains("agent manrae is a league seat: Sim accounts only"), "0.6.2: league on an account whose provider is unknown: refused: " + PageReject());
            P("{\"type\":\"agentAccount\",\"cid\":\"l3\",\"agent\":\"manrae\",\"group\":\"g1\",\"league\":true}");
            Check(Rejected("l3") && PageReject().Contains("a league seat is one Sim account, never a group"), "0.6.2: league on a group: refused");
            P("{\"type\":\"agentAccount\",\"cid\":\"l4\",\"agent\":\"manrae\",\"account\":null,\"league\":true}");
            Check(Rejected("l4") && PageReject().Contains("a league seat needs its Sim account"), "0.6.2: league on None: refused");
            P("{\"type\":\"agentAccount\",\"cid\":\"l5\",\"agent\":\"manrae\",\"account\":\"SIM-D\",\"league\":\"yes\"}");
            Check(Rejected("l5") && PageReject().Contains("league must be true or false"), "0.6.2: league is a bool");
            P("{\"type\":\"agentAccount\",\"cid\":\"l6\",\"agent\":\"manrae\",\"account\":\"SIM-D\",\"league\":true,\"keepMode\":\"auto\"}");
            Check(!Rejected("l6") && M.League && M.Account == "SIM-D" && FileText("agent-manrae-account.txt").EndsWith("league\tSIM-D\n") && Last(agentOut, "welcome").Contains("\"league\":true") &&
                  M.StripJson().Contains("\"league\":true"), "0.6.2: league on a Sim account: saved as league<TAB>SIM-D, welcome and agent carry league: " + PageReject());
            Check(OldReader(FileText("agent-manrae-account.txt")) == "stands down" && OldReader("# x\n# y\naccount\tSIM-D\n") == "reads SIM-D", "0.6.2: a ChartBridge before 0.6.2 reading the league line stands the agent down");
            Order e = PlacedOn(simd, Good(NewId()));
            Check(e != null, "0.6.2: a league seat places on its Sim account: " + AgentReject());
            Settle(simd);
            // check 2: the provider read fresh
            simd.Provider = Provider.Rithmic;
            int c0 = simd.Calls.Count;
            A(Good(NewId()));
            Check(AgentReject().Contains("agent manrae is a league seat: Sim accounts only") && simd.Calls.Count == c0, "0.6.2: the account no longer Sim: refused at check 2: " + AgentReject());
            simd.Provider = Provider.Simulator;
            // per placement under PlaceLock: Sim at check 2, not Sim when the order path asks (the provider changed in between)
            string at = null;
            simd.ProviderRead = pv => { string tr = Environment.StackTrace; if (tr.Contains("PlacingProblem")) { at = at ?? tr; return Provider.Rithmic; } return pv; };
            c0 = simd.Calls.Count;
            A(Good(NewId()));
            simd.ProviderRead = null;
            Check(at != null && AgentReject().Contains("agent manrae is a league seat: Sim accounts only") && simd.Calls.Count == c0, "0.6.2: not Sim when placed (PlacingProblem, under PlaceLock): refused, nothing sent: " + AgentReject());
            Check((ChartBridgeAgents.PlacingProblem("manrae", "SIM-D", "limit", true, 24999, 0, 0.25)) == null, "0.6.2: Sim again: the gate passes");
            // every start is shadow; the league line survives a restart
            Restart();
            Check(M.League && Last(agentOut, "welcome").Contains("\"mode\":\"shadow\",\"account\":\"SIM-D\",\"sim\":true,\"league\":true"), "0.6.2: a league seat starts in Shadow like every agent: " + Last(agentOut, "welcome"));
            Check(ChartBridgeAgents.DiagJson().Contains("\"manrae\":{") && M.DiagJson().EndsWith(",\"league\":true}") && !M.DiagJson().Contains("SIM-D"), "/diag: a league seat: league true (no account name): " + M.DiagJson());
            // the same account without league: an ordinary seat again
            Mode("manrae", "auto");
            P("{\"type\":\"agentAccount\",\"cid\":\"l7\",\"agent\":\"manrae\",\"account\":\"SIM-D\",\"keepMode\":\"auto\"}");
            Check(!Rejected("l7") && !M.League && FileText("agent-manrae-account.txt").EndsWith("account\tSIM-D\n"), "0.6.2: the same account without league: no longer a league seat");
            Check(M.DiagJson().EndsWith(",\"league\":false}"), "/diag: changed while running: one account, league false");
            P("{\"type\":\"agentAccount\",\"cid\":\"l9\",\"agent\":\"manrae\",\"account\":null}");
            Check(!Rejected("l9") && M.DiagJson().EndsWith(",\"league\":false}"), "/diag: None: league false");
            P("{\"type\":\"agentAccount\",\"cid\":\"l8\",\"agent\":\"manrae\",\"account\":\"SIM-D\",\"league\":true,\"keepMode\":\"auto\"}");
            Check(!Rejected("l8") && M.DiagJson().EndsWith(",\"league\":true}"), "/diag: changed while running: None to a league seat, league true");
            // the 17:00 reset puts a league seat on None like every agent
            Func<DateTime> was = ChartBridgeBranches.ClockUtc;
            ChartBridgeBranches.Forget();
            try { Gone(Path.Combine(Dir, "daily-reset.txt")); } catch (Exception) { }
            ChartBridgeBranches.ClockUtc = () => new DateTime(2026, 10, 9, 21, 5, 0, DateTimeKind.Utc);   // 17:05 EDT
            try
            {
                SteadyAll(); ChartBridgeBranches.Check();
                Check(M.Account == "-" && !M.League && FileText("agent-manrae-account.txt").Contains("account\t-"), "0.6.2: the 17:00 reset puts the league seat on None (league off)");
            }
            finally { ChartBridgeBranches.ClockUtc = was; ChartBridgeBranches.Forget(); }
            File.WriteAllLines(Path.Combine(Dir, "agent-manrae-account.txt"), new[] { "# made-up", "# test", "account\tSIM-E" });
            Restart();
        });

        Part("0.6.2 the group's Type for the runner", () =>
        {
            NoStandDowns();
            GroupFresh();   // groups.txt from WriteGroup: no Type field (not set)
            Check(Last(agentOut, "welcome").Contains("\"group\":{\"id\":\"g1\",\"name\":\"Lucid\",\"accountType\":null},\"seats\":") && Last(agentOut, "agentState").Contains("\"groupType\":null"),
                  "Type: not set: welcome.group.accountType null, agentState.groupType null: " + Last(agentOut, "welcome"));
            int n = Count(agentOut, "agentState");
            OnClient(pc, "{\"type\":\"groupSave\",\"cid\":\"gt1\",\"group\":\"g1\",\"name\":\"Lucid\",\"noHedge\":true,\"dailyLoss\":1000,\"drawdown\":2000,\"drawdownType\":\"intraday\",\"target\":3000,\"size\":50000,\"lockAt\":0,\"accountType\":\"eval\"}");
            Tick();
            Check(!Rejected("gt1") && Count(agentOut, "agentState") > n && Last(agentOut, "agentState").Contains("\"groupType\":\"eval\""), "Type: changed in Settings while connected: agentState.groupType eval, no reconnect: " + PageReject());
            Restart();
            Check(Last(agentOut, "welcome").Contains("\"group\":{\"id\":\"g1\",\"name\":\"Lucid\",\"accountType\":\"eval\"}") && Last(agentOut, "agentState").Contains("\"groupType\":\"eval\""), "Type: set: welcome.group.accountType eval");
            OnClient(pc, "{\"type\":\"groupSave\",\"cid\":\"gt2\",\"group\":\"g1\",\"name\":\"Lucid\",\"noHedge\":true,\"dailyLoss\":1000,\"drawdown\":2000,\"drawdownType\":\"intraday\",\"target\":3000,\"size\":50000,\"lockAt\":0,\"accountType\":\"funded\"}");
            Tick();
            Check(Last(agentOut, "agentState").Contains("\"groupType\":\"funded\""), "Type: eval to funded while connected: groupType funded");
            OnClient(pc, "{\"type\":\"groupSave\",\"cid\":\"gt3\",\"group\":\"g1\",\"name\":\"Lucid\",\"noHedge\":true,\"dailyLoss\":1000,\"drawdown\":2000,\"drawdownType\":\"intraday\",\"target\":3000,\"size\":50000,\"lockAt\":0,\"accountType\":\"-\"}");
            Tick();
            Check(Last(agentOut, "agentState").Contains("\"groupType\":null"), "Type: cleared (-) while connected: groupType null");
            Fresh();   // one account: no group
            Check(Last(agentOut, "welcome").Contains("\"group\":null") && Last(agentOut, "agentState").Contains("\"groupType\":null"), "Type: one account: group null, groupType null");
            WriteGroup("SIM-A", "SIM-B", "SIM-C");
        });

        Part("0.6.2 fix round 1: the hello's build", () =>
        {
            NoStandDowns();
            GroupFresh();
            ChartBridgeAgents.Stop(); ChartBridgeAgents.Start(false);
            ac = new ChartBridgeClient(null, -100);
            ac.Tap = x => { lock (agentOut) agentOut.Add(x); };
            M.Attach(ac);
            string cut = ("sample-build-" + new string('x', 26) + " aaaaaaaaaaaa").Substring(0, 40);   // a 39-character name, then the space before its stamp
            int w0 = Count(agentOut, "welcome");
            A("{\"type\":\"agentHello\",\"name\":\"Manrae\",\"build\":\"" + cut + "\"}");
            Check(cut.Length == 40 && cut.EndsWith(" ") && AgentReject().Contains("agentHello needs a build of 1 to 40 characters with no space at either end") && Count(agentOut, "welcome") == w0 && M.Build == null &&
                  Logged("hello refused: agentHello needs a build"), "fix 1: a 39-character build cut on the space before its stamp is refused at hello (no welcome), logged: " + AgentReject());
            A("{\"type\":\"agentHello\",\"name\":\"Manrae\",\"build\":\"sample-build-1\"}");
            Check(Count(agentOut, "welcome") == w0 + 1 && M.Build == "sample-build-1", "fix 1: a valid hello is welcomed");
            A("{\"type\":\"agentHello\",\"name\":\"Manrae\",\"build\":\"sample-build-2\"}");
            Check(AgentReject().Contains("agentHello cannot change the build on this connection (it said build sample-build-1)") && M.Build == "sample-build-1" && Count(agentOut, "welcome") == w0 + 1 &&
                  Logged("hello refused: agentHello cannot change the build"), "fix 1: a build change mid-connection is refused and logged; the first build stays: " + AgentReject());
            A("{\"type\":\"agentHello\",\"name\":\"Manrae\",\"build\":\"sample-build-1\"}");
            Check(Count(agentOut, "welcome") == w0 + 2, "fix 1: a second hello with the same build is welcomed again (as before)");
            Mode("manrae", "auto");
            A(SD("g1"));
            A(GPlan(NewId(), "1,1,1", Rev()));
            Check(FileText("agent-standdowns.txt").Contains("standDown\tsample-build-1\tg1\t") && AgentReject().Contains(SdWords), "fix 1: a valid hero is stood down normally: " + AgentReject());
        });

        Part("0.6.2 fix round 1: a missing groups.txt keeps every stand-down", () =>
        {
            string groupsWas = File.ReadAllText(GroupsFile);
            try
            {
                Gone(GroupsFile);
                ChartBridgeGroups.StartNow();
                string text = "# made-up\n# test\nstandDown\tsample-build-1\tg1\t1791467200000\tedge watch\tmade-up: kept\n";
                Corrupt(SdFile, text);
                Restart();
                Check(FileText("agent-standdowns.txt") == text && ChartBridgeAgents.StandDownsOf(null).Count == 1 && !Logged("dropped: the group is gone (made-up: kept)"),
                      "fix 2: no groups.txt: the line is kept and the file is not rewritten");
            }
            finally { File.WriteAllText(GroupsFile, groupsWas); ChartBridgeGroups.StartNow(); NoStandDowns(); Restart(); }
        });

        Part("0.6.2 fix round 1: at most 200; a repeat logged once", () =>
        {
            NoStandDowns();
            GroupFresh();
            int r0 = LogLines("it stands down already (kept as first raised)");
            A(SD("g1")); A(SD("g1", "blow streak", "made-up: again")); A(SD("g1", "tier drop", "made-up: and again"));
            Check(LogLines("it stands down already (kept as first raised)") == r0 + 1, "fix 3: a repeat raise is logged once per build and group");
            List<string> lines = new List<string> { "# made-up", "# test" };
            for (int i = 0; i < 200; i++) lines.Add("standDown\tcap-" + i + "\tg1\t1791467200000\tedge watch\tmade-up: filler");
            File.WriteAllLines(SdFile, lines.ToArray());
            Restart(); Mode("manrae", "auto");
            A(SD("g1"));
            Check(ChartBridgeAgents.StandDownsOf("sample-build-1").Count == 1 && ChartBridgeAgents.StandDownsOf(null).Count == 201 && !Logged("201 stand-downs") && !AgentReject().Contains("stand-downs are in force already"),
                  "fix round 2: with 200 in force, a raise for a group in groups.txt is always taken (the cap never refuses a real stand-down)");
            // the cap holds only for a group ChartBridge cannot find (groups.txt unreadable); refused, alarmed once per build and group
            string groupsWas = File.ReadAllText(GroupsFile);
            try
            {
                Corrupt(GroupsFile, "no header\n");
                ChartBridgeGroups.StartNow();
                Restart();
                int s0 = N(page);
                string alarm = "ALERT: agent manrae: the stand-down of build sample-build-1 on group g5 (a group ChartBridge cannot find: groups.txt cannot be read) was refused: 200";
                int a0 = LogLines(alarm);
                A(SD("g5"));
                Check(AgentReject().Contains("was refused: 200 stand-downs are in force already") && ChartBridgeAgents.StandDownsOf(null).Count == 201 && LogLines(alarm) == a0 + 1 &&
                      Any(page, s0, "200 stand-downs are in force already"), "fix 3: an unknown group past the cap: refused, logged and alarmed: " + AgentReject());
                A(SD("g5", "blow streak", "made-up: again"));
                Check(AgentReject().Contains("was refused: 200") && LogLines(alarm) == a0 + 1, "fix round 2: the alarm once per build and group");
            }
            finally { File.WriteAllText(GroupsFile, groupsWas); ChartBridgeGroups.StartNow(); NoStandDowns(); Restart(); }
        });
    }

    // ------------------------------------------------------------ 0.6.18: entry rules per trader (market entry, no target)
    static string RulesWith(string extra) { string r = Rules("NQ,MNQ", ",\"maxQtyNQ\":2,\"maxQtyMNQ\":20", "09:45", "15:00", "15:55", 1800, 0, 0); return r.Substring(0, r.Length - 1) + extra + "}"; }
    // ------------------------------------------------------------ 0.6.19: the day's profit stop
    static string WithDayStop(string plan, string dollars) { return plan.Substring(0, plan.Length - 1) + ",\"dayStopDollars\":" + dollars + "}"; }
    static int dayStopFlats;   // manrae's flat closes on SIM-E before the case (earlier parts left theirs in the list)
    static int FlatCloses(Account a) { lock (a.Orders) return a.Orders.Count(o => Regex.IsMatch(o.Name ?? "", "^CB#[0-9a-f]{8} ag:manrae flat$")); }
    static Order FlatClose(Account a) { if (FlatCloses(a) <= dayStopFlats) return null; lock (a.Orders) return a.Orders.LastOrDefault(o => Regex.IsMatch(o.Name ?? "", "^CB#[0-9a-f]{8} ag:manrae flat$")); }
    static void DayStopFresh() { Fresh(); sime.Items.Remove(AccountItem.UnrealizedProfitLoss); dayStopFlats = FlatCloses(sime); }
    // An entry of manrae on SIM-E, filled, its legs working. Null when it was not placed.
    static Order DayStopEntry(string plan)
    {
        Order e = PlacedOn(sime, plan);
        if (e == null) return null;
        Fill(e, 1, 24999);
        Advance(500);
        return e;
    }
    // The flatten runs to its end: the legs confirmed cancelled, then the market close. Returns that close (null: none).
    static Order DayStopFlatten(Order e)
    {
        Advance(500);
        foreach (Order o in Legs(sime, e)) if (IsLive(o)) { o.OrderState = OrderState.Cancelled; Update(o); }
        Advance(1000);
        return FlatClose(sime);
    }
    // 0.6.21 (build answers 7 part D2): the pick, and accountState's profitToday. Made-up roster files.
    static void Pick()
    {
        string rf = Path.Combine(home, "made-up-botlab-pick", "roster");
        Part("pick: a roster file is picked on the page, saved, and sent to the runner and the pages", () =>
        {
            Fresh();
            Mode("manrae", "shadow");
            Last2();
            try { Gone(Path.Combine(Dir, "agent-manrae-pick.txt")); } catch (Exception) { }
            Restart();
            Check(!Last(agentOut, "welcome").Contains("\"pick\"") && !ChartBridgeAgents.Get("manrae").StripJson().Contains("\"pick\""), "pick: none picked: welcome and the pages' agent message carry no pick key, as in 0.6.20");
            ChartBridgeRoster.FolderSetting = "";
            P("{\"type\":\"agentPick\",\"cid\":\"pk0\",\"agent\":\"manrae\",\"file\":\"alpha.json\"}");
            Check(PageReject().Contains("alpha.json cannot be picked: no roster folder is set on this PC"), "pick: with no roster folder set nothing can be picked: " + PageReject());
            Directory.CreateDirectory(rf);
            ChartBridgeRoster.FolderSetting = rf;
            File.WriteAllText(Path.Combine(rf, "alpha.json"), "{\"format\":\"specrunner.roster/1\",\"bot\":\"alpha\"}");
            File.WriteAllText(Path.Combine(rf, "pair.json"), "{\"format\":\"specrunner.lineup/1\",\"lineup\":\"pair\"}");
            File.WriteAllText(Path.Combine(rf, "broken.json"), "{\"format\":");
            foreach (string bad in new[] { "\"missing.json\"", "\"broken.json\"", "\"../alpha.json\"", "\"alpha\"", "\"\"", "7", "true", "\"a b.json\"" })
            {
                int w0 = Count(agentOut, "welcome");
                P("{\"type\":\"agentPick\",\"cid\":\"pk1\",\"agent\":\"manrae\",\"file\":" + bad + "}");
                Check(PageReject().Contains("\"cid\":\"pk1\"") && ChartBridgeAgents.Get("manrae").PickNow() == null && !File.Exists(Path.Combine(Dir, "agent-manrae-pick.txt")) && Count(agentOut, "welcome") == w0,
                      "pick: " + bad + " is refused, nothing saved, nothing sent: " + PageReject());
            }
            P("{\"type\":\"agentPick\",\"cid\":\"pk2\",\"agent\":\"manrae\"}");
            Check(PageReject().Contains("agentPick needs file"), "pick: a message with no file key is refused: " + PageReject());
            P("{\"type\":\"agentPick\",\"cid\":\"pk2\",\"agent\":\"manrae\",\"file\":\"alpha.json\",\"sha256\":\"x\"}");
            Check(PageReject().Contains("unknown key \\\"sha256\\\""), "pick: no other key is taken: " + PageReject());
            P("{\"type\":\"agentPick\",\"cid\":\"pk2\",\"agent\":\"nobody\",\"file\":\"alpha.json\"}");
            Check(PageReject().Contains("there is no agent nobody"), "pick: an agent that is not there: " + PageReject());
            int rj = Count(page, "reject"), wl = Count(agentOut, "welcome");
            P("{\"type\":\"agentPick\",\"cid\":\"pk3\",\"agent\":\"manrae\",\"file\":\"alpha.json\"}");
            string saved = FileText("agent-manrae-pick.txt");
            Check(Count(page, "reject") == rj && ChartBridgeAgents.Get("manrae").PickNow() == "alpha.json" && saved.Contains("pick\talpha.json") && saved.StartsWith("#") && !saved.Contains(rf),
                  "pick: a served file is picked and saved as one line, the folder's path never in it: " + saved.Replace("\n", " | "));
            Check(Count(agentOut, "welcome") == wl + 1 && Last(agentOut, "welcome").Contains("\"pick\":\"alpha.json\"") && ChartBridgeAgents.Get("manrae").StripJson().Contains("\"pick\":\"alpha.json\""),
                  "pick: the runner gets a fresh welcome with the pick, and the pages' agent message carries it");
            wl = Count(agentOut, "welcome");
            P("{\"type\":\"agentPick\",\"cid\":\"pk3\",\"agent\":\"manrae\",\"file\":\"alpha.json\"}");
            Check(Count(page, "reject") == rj && Count(agentOut, "welcome") == wl, "pick: the same pick again changes nothing and sends nothing");
            P("{\"type\":\"agentPick\",\"cid\":\"pk4\",\"agent\":\"manrae\",\"file\":\"pair.json\"}");
            Check(ChartBridgeAgents.Get("manrae").PickNow() == "pair.json" && FileText("agent-manrae-pick.txt").Contains("pick\tpair.json") && !FileText("agent-manrae-pick.txt").Contains("alpha"), "pick: a lineup's file replaces it");
        });
        Part("pick: it survives a restart and the 17:00 reset, and never changes under a trader that is trading", () =>
        {
            Restart();
            Check(ChartBridgeAgents.Get("manrae").PickNow() == "pair.json" && Last(agentOut, "welcome").Contains("\"pick\":\"pair.json\""), "pick: kept through a restart of ChartBridge");
            // Auto: refused; the pick as it was (Auto names the pick and its sha256: the review of 93, FIX 2)
            ModeAuto("manrae", "pair.json", ShaOf(Path.Combine(ChartBridgeRoster.FolderSetting, "pair.json")));
            P("{\"type\":\"agentPick\",\"cid\":\"pk5\",\"agent\":\"manrae\",\"file\":\"alpha.json\"}");
            Check(PageReject().Contains("agent manrae is in Auto: the pick changes only while it is not") && ChartBridgeAgents.Get("manrae").PickNow() == "pair.json", "pick: refused while the trader is in Auto: " + PageReject());
            P("{\"type\":\"agentPick\",\"cid\":\"pk5\",\"agent\":\"manrae\",\"file\":null}");
            Check(PageReject().Contains("is in Auto") && ChartBridgeAgents.Get("manrae").PickNow() == "pair.json", "pick: and clearing it is refused in Auto too");
            // a position (in Auto, then back to Shadow with the position still open): refused until flat
            Order en = PlacedOn(sime, Plan(NewId(), "MNQ", "buy", "limit", "24999", 1, 8, 16, 600));
            Check(en != null, "pick: (an entry placed for the next check)");
            Mode("manrae", "copilot");
            Fill(en, 1, 24999);
            P("{\"type\":\"agentPick\",\"cid\":\"pk6\",\"agent\":\"manrae\",\"file\":\"alpha.json\"}");
            Check(PageReject().Contains("has a position, a working entry or a proposal: the pick changes when it is flat") && ChartBridgeAgents.Get("manrae").PickNow() == "pair.json", "pick: refused while the trader holds a position: " + PageReject());
            // the trader itself can never send it
            A("{\"type\":\"agentPick\",\"agent\":\"manrae\",\"file\":\"alpha.json\"}");
            Check(AgentReject().Contains("unknown agent message type agentPick") && ChartBridgeAgents.Get("manrae").PickNow() == "pair.json", "pick: the agent channel has no agentPick message: " + AgentReject());
            A("{\"type\":\"agentHello\",\"name\":\"manrae\",\"build\":\"b1\",\"pick\":\"alpha.json\"}");
            Check(AgentReject().Contains("pick") && ChartBridgeAgents.Get("manrae").PickNow() == "pair.json", "pick: a hello carrying a pick is refused whole: " + AgentReject());
        });
        Part("pick: cleared with null; a pick file that cannot be understood is no pick, and said", () =>
        {
            Fresh();
            Mode("manrae", "shadow");
            Check(ChartBridgeAgents.Get("manrae").PickNow() == "pair.json", "pick: (still the lineup after a fresh day)");
            P("{\"type\":\"agentPick\",\"cid\":\"pk7\",\"agent\":\"manrae\",\"file\":null}");
            Check(ChartBridgeAgents.Get("manrae").PickNow() == null && !File.Exists(Path.Combine(Dir, "agent-manrae-pick.txt")) && !Last(agentOut, "welcome").Contains("\"pick\""), "pick: null clears it: the file is gone and the welcome carries no pick");
            foreach (string junk in new[] { "pick\t../../config.txt", "pick\talpha.json\npick\tpair.json", "alpha.json", "pick alpha.json", "pick\t" })
            {
                File.WriteAllText(Path.Combine(Dir, "agent-manrae-pick.txt"), "# made-up\n" + junk + "\n");
                Restart();
                Check(ChartBridgeAgents.Get("manrae").PickNow() == null && ChartBridgeAgents.Get("manrae").StripJson().Contains("\"pickProblem\":\"agent-manrae-pick.txt is not one pick line"),
                      "pick: a file holding [" + junk.Replace("\n", " | ").Replace("\t", "<TAB>") + "] is no pick, and the pages are told");
            }
            File.WriteAllText(Path.Combine(Dir, "agent-manrae-pick.txt"), "# made-up\n\npick\talpha.json\n");
            Restart();
            Check(ChartBridgeAgents.Get("manrae").PickNow() == "alpha.json" && !ChartBridgeAgents.Get("manrae").StripJson().Contains("pickProblem"), "pick: a good file is read (comment and empty lines passed over)");
            // a picked file that is later gone from the folder stays the pick's NAME (ChartBridge keeps a name, never a file): the runner's own reader refuses it
            File.Delete(Path.Combine(rf, "alpha.json"));
            Restart();
            Check(ChartBridgeAgents.Get("manrae").PickNow() == "alpha.json", "pick: the name is kept when the file leaves the folder (the runner's own reader then refuses to start)");
            P("{\"type\":\"agentPick\",\"cid\":\"pk8\",\"agent\":\"manrae\",\"file\":null}");
            ChartBridgeRoster.FolderSetting = "";
            try { Directory.Delete(Path.Combine(home, "made-up-botlab-pick"), true); } catch (Exception) { }
        });
        Part("accountState: the day's profit side (profitToday), beside the loss side", () =>
        {
            Fresh();
            string st = Last(agentOut, "accountState");
            Check(Regex.IsMatch(st, "\"targetLeft\":[^,]+,\"profitToday\":(-?[0-9.]+|null),\"profitWhy\":(null|\"[^\"]*\"),\"src\":"), "accountState: profitToday and profitWhy follow the eight numbers: " + st.Substring(0, Math.Min(400, st.Length)));
            ChartBridgeGroups.Numbers n = ChartBridgeGroups.Read("SIM-E", sime, false);
            string want = n.ProfitPnl.HasValue ? "\"profitToday\":" + CbJson.Num(Math.Round(n.ProfitPnl.Value, 2)) : "\"profitToday\":null";
            Check(st.Contains(want.Replace(".00", "")) || st.Contains(want), "accountState: profitToday is the number the day's profit stop reads (ChartBridgeGroups.Read's ProfitPnl): " + want);
            string none = ChartBridgeGroups.AccountStateJson(null, out want);
            Check(none.Contains("\"profitToday\":null,\"profitWhy\":\"the agent's account is None\""), "accountState on None: profitToday null with why");
        });
    }

    static string WithDayLoss(string plan, string dollars) { return plan.Substring(0, plan.Length - 1) + ",\"dayLossDollars\":" + dollars + "}"; }
    // 0.6.22 (answers 31): the day's LOSS stop, the mirror of the profit stop: the plan's value only, on the loss side of the day
    // 0.6.22 (answers 30): the voice calls. A stand-in player records what would play; nothing here touches an order.
    static void Voice()
    {
        Part("0.6.22 voice calls: each event its call, one call per decision, off by default, a missing file silent, a stuck player dropped", () =>
        {
            ChartBridgeVoice.Reset();
            List<string> heard = new List<string>();
            Func<string, bool> rec = path => { lock (heard) heard.Add(Path.GetFileNameWithoutExtension(path)); return true; };
            Func<int, bool> waitFor = n => { for (int i = 0; i < 200; i++) { lock (heard) if (heard.Count >= n) return true; System.Threading.Thread.Sleep(10); } lock (heard) return heard.Count >= n; };
            // the mapping
            Check(ChartBridgeVoice.CallFor("CB#1a2b3c4d s8 t16", true) == "LongFilled" && ChartBridgeVoice.CallFor("CB#1a2b3c4d atm s8 t16", false) == "ShortFilled" &&
                  ChartBridgeVoice.CallFor("CB#1a2b3c4d ag:manrae s8 t16", true) == "LongFilled", "0.6.22 voice: an entry fill: Long filled or Short filled, by side");
            Check(ChartBridgeVoice.CallFor("CB#1a2b3c4d stop f1 q1 p24990.25", false) == "StopFilled" && ChartBridgeVoice.CallFor("CB#1a2b3c4d target f1 q1 p24990.25", false) == "TargetFilled" &&
                  ChartBridgeVoice.CallFor("CB#1a2b3c4d target f1 q1 p24990.25 k1", false) == "TargetOneFilled" && ChartBridgeVoice.CallFor("CB#1a2b3c4d target f1 q1 p24990.25 k2", false) == "TargetTwoFilled" &&
                  ChartBridgeVoice.CallFor("CB#1a2b3c4d exit f1 q1 p24990.25", false) == "PositionClosed" && ChartBridgeVoice.CallFor("CB#1a2b3c4d ag:manrae flat", false) == "PositionClosed",
                  "0.6.22 voice: stop, target, T1 and T2, a market exit and an agent's flatten close");
            Check(ChartBridgeVoice.CallFor("Close", false) == null && ChartBridgeVoice.CallFor("Entry", true) == null && ChartBridgeVoice.CallFor(null, true) == null,
                  "0.6.22 voice: an order ChartBridge did not place says nothing (NinjaTrader's own sounds are his)");
            Account va = NewAccount("VOICE-A", Provider.Simulator), vb = NewAccount("VOICE-B", Provider.Simulator);
            Order entryA = new Order { Name = "CB#0a0a0a0a s8 t16", Account = va, Instrument = mnq }, entryB = new Order { Name = "CB#0b0b0b0b s8 t16", Account = vb, Instrument = mnq };
            // off by default: nothing plays
            ChartBridgeVoice.Player = rec;
            ChartBridgeVoice.OnFill(va, entryA, MarketPosition.Long);
            System.Threading.Thread.Sleep(100);
            lock (heard) Check(heard.Count == 0 && !ChartBridgeVoice.On, "0.6.22 voice: off by default (config.txt voice = on turns it on): nothing plays");
            Check(ChartBridgeVoice.ReadConfig("voice", "on") && ChartBridgeVoice.On && ChartBridgeVoice.ReadConfig("voiceFolder", "C:\\made-up\\sounds") && ChartBridgeVoice.Folder == "C:\\made-up\\sounds",
                  "0.6.22 voice: voice = on and voiceFolder read from config.txt");
            ChartBridgeVoice.Player = rec;
            // one call per decision: a group entry's two member orders share one decision id
            string dec = ChartBridgeDecisions.NewId();
            ChartBridgeDecisions.Begin(dec, "VOICE-A"); ChartBridgeDecisions.NoteCreated(va, entryA); ChartBridgeDecisions.End();
            ChartBridgeDecisions.Begin(dec, "VOICE-B"); ChartBridgeDecisions.NoteCreated(vb, entryB); ChartBridgeDecisions.End();
            ChartBridgeVoice.OnFill(va, entryA, MarketPosition.Long);
            ChartBridgeVoice.OnFill(vb, entryB, MarketPosition.Long);
            ChartBridgeVoice.OnFill(va, entryA, MarketPosition.Long);   // a second fill increment of the same entry
            Check(waitFor(1), "0.6.22 voice: the call plays");
            System.Threading.Thread.Sleep(150);
            lock (heard) Check(heard.Count == 1 && heard[0] == "LongFilled", "0.6.22 voice: a group entry copied to two accounts (one decision) says Long filled once: " + string.Join(",", heard));
            Order stopA = new Order { Name = "CB#0a0a0a0a stop f1 q1 p25000", Account = va, Instrument = mnq };
            ChartBridgeVoice.OnFill(va, stopA, MarketPosition.Short);
            Check(waitFor(2), "0.6.22 voice: the stop's call plays");
            lock (heard) Check(heard[1] == "StopFilled", "0.6.22 voice: then Stop filled");
            // break even: a ChartBridge stop moved to its own fill price, once; a trailing move (any other price) says nothing
            ChartBridgeVoice.OnStopMoved(new Order { Name = "CB#0c0c0c0c stop f1 q1 p25000", Account = va, Instrument = mnq }, 24998);
            ChartBridgeVoice.OnStopMoved(new Order { Name = "CB#0c0c0c0c stop f1 q1 p25000", Account = va, Instrument = mnq }, 25000);
            ChartBridgeVoice.OnStopMoved(new Order { Name = "CB#0c0c0c0c stop f1 q1 p25000", Account = va, Instrument = mnq }, 25000);
            Check(waitFor(3), "0.6.22 voice: the break even call plays");
            System.Threading.Thread.Sleep(150);
            lock (heard) Check(heard.Count == 3 && heard[2] == "BreakEvenSet", "0.6.22 voice: the stop moved to its fill price: Break even set, once; a trailing move says nothing: " + string.Join(",", heard));
            // ChartBridge's Flatten: the close NinjaTrader sends (its own name) says Position closed, within 30 s, once
            ChartBridgeVoice.NoteFlatten(va, mnq);
            ChartBridgeVoice.OnFill(va, new Order { Name = "Close", Account = va, Instrument = mnq }, MarketPosition.Short);
            ChartBridgeVoice.OnFill(va, new Order { Name = "Close", Account = va, Instrument = mnq }, MarketPosition.Short);
            Check(waitFor(4), "0.6.22 voice: the flatten's close plays");
            System.Threading.Thread.Sleep(150);
            lock (heard) Check(heard.Count == 4 && heard[3] == "PositionClosed", "0.6.22 voice: ChartBridge's Flatten: Position closed, once: " + string.Join(",", heard));
            // a missing file: silent, said once in the Output window
            ChartBridgeVoice.Player = null;
            ChartBridgeVoice.Folder = Path.Combine(Dir, "no-such-voice-folder");
            ChartBridgeVoice.PlayOne("TargetFilled"); ChartBridgeVoice.PlayOne("TargetFilled");
            Check(NinjaTrader.Code.Output.Lines.Count(x => x.Contains("voice: TargetFilled.wav is not in")) == 1, "0.6.22 voice: a missing file is silent and said once");
            // a stuck player: the call is dropped after its limit, and the queue goes on; the order path never waits
            System.Threading.ManualResetEvent stuck = new System.Threading.ManualResetEvent(false);
            ChartBridgeVoice.PlayTimeoutMs = 200;
            ChartBridgeVoice.Player = path => { stuck.WaitOne(3000); return true; };
            long d0 = ChartBridgeVoice.Dropped;
            DateTime t0 = DateTime.UtcNow;
            for (int i = 0; i < 12; i++) ChartBridgeVoice.OnFill(va, new Order { Name = "CB#1" + i.ToString("x7") + " s8 t16", Account = va, Instrument = mnq }, MarketPosition.Long);
            double tookMs = (DateTime.UtcNow - t0).TotalMilliseconds;
            Check(tookMs < 100, "0.6.22 voice: twelve fills queued in " + tookMs.ToString("0") + " ms: the fill path never waits");
            System.Threading.Thread.Sleep(600);
            Check(ChartBridgeVoice.Dropped > d0, "0.6.22 voice: a stuck player and a full queue drop calls (" + (ChartBridgeVoice.Dropped - d0) + " dropped), never block");
            stuck.Set();
            ChartBridgeVoice.Reset();
            Check(!ChartBridgeVoice.On, "0.6.22 voice: (left off)");
        });
    }
    static void DayLoss()
    {
        Part("0.6.22 day loss stop: the plan's dollar value, reached on the loss side: flat, stood down, refused until 18:00", () =>
        {
            DayStopFresh();   // manrae on SIM-E, auto, 10:00
            int calls = sime.Calls.Count;
            foreach (string bad in new[] { "0", "-5", "\"300\"", "true", "1000001", "300.125" })
            {
                A(WithDayLoss(Good(NewId()), bad));
                Check((AgentReject().Contains("dayLossDollars must be dollars above 0") || AgentReject().Contains("dayLossDollars is not a plain value")) && sime.Calls.Count == calls, "0.6.22 day loss: dayLossDollars " + bad + " is refused, nothing sent: " + AgentReject());
            }
            Check(!Last(agentOut, "agentState").Contains("dayLoss") && !FileText("agent-manrae-day.txt").Contains("#dayloss"), "0.6.22 day loss: none yet: agentState and the day file as in 0.6.21");
            // a plan naming only the profit side carries no loss mark (and the other way round)
            Order p0 = PlacedOn(sime, WithDayStop(Good(NewId()), "600"));
            Check(p0 != null && !Last(agentOut, "agentState").Contains("dayLoss") && Last(agentOut, "agentState").Contains("\"dayStop\":600"), "0.6.22 day loss: a plan naming only dayStopDollars: no loss mark");
            if (p0 != null) { p0.OrderState = OrderState.Cancelled; Update(p0); Advance(500); }
            Order e = DayStopEntry(WithDayLoss(Good(NewId()), "300"));
            Check(e != null, "0.6.22 day loss: a plan with dayLossDollars 300 is placed: " + AgentReject());
            if (e == null) return;
            Check(Last(agentOut, "agentState").Contains("\"dayLoss\":300") && !Last(agentOut, "agentState").Contains("\"dayStop\""), "0.6.22 day loss: agentState carries it (and the last plan named no profit stop): " + Last(agentOut, "agentState"));
            Check(Regex.IsMatch(FileText("agent-manrae-day.txt"), "#dayloss\t300(\r|\n)"), "0.6.22 day loss: saved in the day file");
            Check(ChartBridgeAgents.Get("manrae").StripJson().Contains(",\"dayLoss\":300"), "0.6.22 day loss: and the page's agent message");
            sime.Items[AccountItem.UnrealizedProfitLoss] = -299.99;
            Advance(2000);
            Check(Legs(sime, e).Count(IsLive) == 2 && FlatClose(sime) == null && !Last(agentOut, "agentState").Contains("loss stop"), "0.6.22 day loss: one cent short of the mark: nothing happens");
            Restart(); Mode("manrae", "auto");
            Advance(2000);
            Check(Last(agentOut, "agentState").Contains("\"dayLoss\":300") && FlatClose(sime) == null, "0.6.22 day loss: kept through a restart (the day file)");
            sime.Items[AccountItem.UnrealizedProfitLoss] = -300;
            Order close = DayStopFlatten(e);
            Check(close != null && close.OrderType == OrderType.Market && close.OrderAction == OrderAction.Sell && close.Quantity == 1 && !Legs(sime, e).Any(IsLive),
                  "0.6.22 day loss: at minus the mark (realized plus open): its legs cancelled and the position closed at market");
            string st = Last(agentOut, "agentState");
            Check(st.Contains("\"standDown\":\"the day's loss stop is reached on SIM-E ($300, the plan's day loss stop; the day is at -$300, realized plus open): flat"), "0.6.22 day loss: the trader stands down for the session, and says why: " + st);
            Settle(sime);
            sime.Items[AccountItem.UnrealizedProfitLoss] = 0;   // the day back over the mark: still refused (the latch)
            calls = sime.Calls.Count;
            A(WithDayLoss(Good(NewId()), "5000"));
            Check(AgentReject().Contains("the day's loss stop is reached") && sime.Calls.Count == calls, "0.6.22 day loss: a new plan the same session is refused, whatever it names: " + AgentReject());
            Restart(); Mode("manrae", "auto");
            A(Good(NewId()));
            Check(AgentReject().Contains("the day's loss stop is reached") && sime.Calls.Count == calls, "0.6.22 day loss: and after a restart: " + AgentReject());
            Check(FileText("agent-manrae-day.txt").Contains("#daylossreached\tSIM-E\t300"), "0.6.22 day loss: the account's latch is in the day file");
            sime.Items.Remove(AccountItem.UnrealizedProfitLoss);
            // the 18:00 roll clears it
            et = new DateTime(2026, 10, 9, 18, 0, 30);
            Advance(1500);
            st = Last(agentOut, "agentState");
            Check(!st.Contains("loss stop") && !st.Contains("dayLoss") && !FileText("agent-manrae-day.txt").Contains("#dayloss"), "0.6.22 day loss: after the roll: no stand-down, no dayLoss: " + st);
            ChartBridgeAgents.ForgetDayReachedForCheck();
        });
        Part("0.6.22 day loss stop: a plan already past its own mark is refused; not known is said once, never latched", () =>
        {
            DayStopFresh();
            sime.Items[AccountItem.UnrealizedProfitLoss] = -400;   // the account is already down 400 (other trading)
            int calls = sime.Calls.Count;
            A(WithDayLoss(Good(NewId()), "300"));
            Check(AgentReject().Contains("the day's loss stop is reached on SIM-E this session ($300") && sime.Calls.Count == calls, "0.6.22 day loss: a plan whose own loss mark is already passed is refused, nothing sent: " + AgentReject());
            ChartBridgeAgents.ForgetDayReachedForCheck();
            DayStopFresh();
            Order e = PlacedOn(sime, WithDayLoss(Good(NewId()), "300"));
            if (e != null) Fill(e, 1, 24999);
            sime.Items[AccountItem.UnrealizedProfitLoss] = double.NaN;   // the day's number not known
            int s0 = N(page);
            Advance(6000);
            Check(e != null && page.Skip(s0).Count(x => x.Contains("the day's loss stop ($300) is NOT checked on SIM-E")) == 1 && FlatClose(sime) == null, "0.6.22 day loss: not known: said once, nothing closed");
            sime.Items.Remove(AccountItem.UnrealizedProfitLoss);
            Settle(sime);
            ChartBridgeAgents.ForgetDayReachedForCheck();
        });
    }
    static void DayStop()
    {
        string groups = Path.Combine(Dir, "groups.txt");
        Part("day stop: the plan's dollar value", () =>
        {
            DayStopFresh();   // manrae on SIM-E, auto, 10:00
            int calls = sime.Calls.Count;
            foreach (string bad in new[] { "0", "-5", "\"600\"", "true", "1000001" })
            {
                A(WithDayStop(Good(NewId()), bad));
                Check((AgentReject().Contains("dayStopDollars must be dollars above 0") || AgentReject().Contains("dayStopDollars is not a plain value")) && sime.Calls.Count == calls, "day stop: dayStopDollars " + bad + " is refused, nothing sent: " + AgentReject());
            }
            Check(!Last(agentOut, "agentState").Contains("dayStop") && !FileText("agent-manrae-day.txt").Contains("#daystop"), "day stop: none yet: agentState and the day file as in 0.6.18");
            Order e = DayStopEntry(WithDayStop(Good(NewId()), "600"));
            Check(e != null, "day stop: a plan with dayStopDollars 600 is placed: " + AgentReject());
            if (e == null) return;
            Check(FileText("agent-manrae-day.txt").Contains("#daystop\t600\n") || FileText("agent-manrae-day.txt").Contains("#daystop\t600\r"), "day stop: saved in the day file: " + FileText("agent-manrae-day.txt").Replace("\n", " | "));
            Check(Last(agentOut, "agentState").Contains(",\"dayStop\":600}"), "day stop: agentState carries it: " + Last(agentOut, "agentState"));
            Check(Regex.IsMatch(ChartBridgeAgents.Get("manrae").StripJson(), ",\"lastPlan\":(null|\\{.*\\}),\"dayStop\":600"), "day stop: and the page's agent message: " + ChartBridgeAgents.Get("manrae").StripJson());
            Check(Legs(sime, e).Count(IsLive) == 2, "day stop: the position has its stop and target");
            sime.Items[AccountItem.UnrealizedProfitLoss] = 599.99;
            Advance(2000);
            Check(Legs(sime, e).Count(IsLive) == 2 && FlatClose(sime) == null && !Last(agentOut, "agentState").Contains("profit stop"), "day stop: one cent under the mark: nothing happens");
            Restart(); Mode("manrae", "auto");
            Advance(2000);
            Check(Last(agentOut, "agentState").Contains(",\"dayStop\":600}") && Legs(sime, e).Count(IsLive) == 2 && FlatClose(sime) == null, "day stop: kept through a restart (the day file): " + Last(agentOut, "agentState"));
            sime.Items[AccountItem.UnrealizedProfitLoss] = 600;
            Order close = DayStopFlatten(e);
            Check(close != null && close.OrderType == OrderType.Market && close.OrderAction == OrderAction.Sell && close.Quantity == 1 && !Legs(sime, e).Any(IsLive),
                  "day stop: at the mark (realized plus open): its legs cancelled and the position closed at market");
            string st = Last(agentOut, "agentState");
            Check(st.Contains("\"standDown\":\"the day's profit stop is reached on SIM-E ($600, the plan's day stop; the day is at $600, realized plus open): flat (its position on that account closed whole, a contract added by hand included), and no new entries for agent manrae until 18:00 ET\""), "day stop: the trader stands down for the session, and says why: " + st);
            Check(FileText("agent-manrae-day.txt").Contains("standDown\tthe day's profit stop is reached") && Logged("the day's profit stop is reached on SIM-E"), "day stop: the stand-down is saved and logged");
            Settle(sime);
            sime.Items.Remove(AccountItem.UnrealizedProfitLoss);
            calls = sime.Calls.Count;
            A(Good(NewId()));
            Check(AgentReject().Contains("the day's profit stop is reached") && sime.Calls.Count == calls, "day stop: a new plan the same session is refused: " + AgentReject());
            Restart(); Mode("manrae", "auto");
            A(Good(NewId()));
            Check(AgentReject().Contains("the day's profit stop is reached") && sime.Calls.Count == calls, "day stop: and after a restart: " + AgentReject());
            // the 18:00 roll: a new session starts with no stand-down and no day stop
            et = new DateTime(2026, 10, 9, 18, 0, 30);
            Advance(1500);
            st = Last(agentOut, "agentState");
            Check(!ChartBridgeAgents.Get("manrae").StripJson().Contains("dayStop"), "day stop: after the roll the page's agent message has no dayStop");
            Check(!st.Contains("profit stop") && !st.Contains("dayStop") && !FileText("agent-manrae-day.txt").Contains("#daystop"), "day stop: after the roll: no profit stand-down, no dayStop in agentState or the day file: " + st);
        });
        Part("day stop: a plan with no value clears the one before it, and nothing is checked while it holds nothing", () =>
        {
            DayStopFresh();
            Order e = PlacedOn(sime, WithDayStop(Good(NewId()), "600"));
            Check(e != null && Last(agentOut, "agentState").Contains(",\"dayStop\":600}"), "day stop: placed with 600");
            if (e == null) return;
            e.OrderState = OrderState.Cancelled; Update(e); Advance(500);
            Order e2 = PlacedOn(sime, Good(NewId()));
            Check(e2 != null && !Last(agentOut, "agentState").Contains("dayStop") && !FileText("agent-manrae-day.txt").Contains("#daystop"), "day stop: the next placed plan names none: the value is cleared: " + Last(agentOut, "agentState"));
            if (e2 != null) { e2.OrderState = OrderState.Cancelled; Update(e2); Advance(500); }
            // the review of 88 (F5): over the mark while it holds nothing: no flatten and no stand-down, but the mark is remembered:
            // a later plan for that account is refused for the rest of the session, whatever value it names
            e2 = PlacedOn(sime, WithDayStop(Good(NewId()), "600"));
            if (e2 != null) { e2.OrderState = OrderState.Cancelled; Update(e2); Advance(500); }
            sime.Items[AccountItem.UnrealizedProfitLoss] = 5000;   // the account is far over the mark (other trading), and manrae holds nothing
            Advance(2000);
            Check(e2 != null && FlatClose(sime) == null && !Last(agentOut, "agentState").Contains("profit stop"), "day stop: it holds nothing: no flatten, no stand-down: " + Last(agentOut, "agentState"));
            sime.Items[AccountItem.UnrealizedProfitLoss] = 0;   // a later loss takes the day back under
            int c5 = sime.Calls.Count;
            A(WithDayStop(Good(NewId()), "50000"));
            Check(AgentReject().Contains("the day's profit stop is reached on SIM-E this session ($600") && sime.Calls.Count == c5, "F5: reached while flat is remembered: a later plan naming a higher mark is refused, the day under it again: " + AgentReject());
            sime.Items.Remove(AccountItem.UnrealizedProfitLoss);
            ChartBridgeAgents.ForgetDayReachedForCheck();   // the next check is a new session's (made up here)
            Restart(); Mode("manrae", "auto");
            try { Gone(Path.Combine(Dir, "agent-manrae-day.txt")); } catch (Exception) { }
            Restart(); Mode("manrae", "auto");
            // a working entry counts as holding something: over the mark, it is cancelled and the day ends
            Order e3 = PlacedOn(sime, WithDayStop(Good(NewId()), "300"));
            Check(e3 != null, "day stop: a third plan, with 300: " + AgentReject());
            if (e3 == null) return;
            sime.Items[AccountItem.UnrealizedProfitLoss] = 300;
            Advance(1500);
            Check(sime.Calls.Any(c => c.StartsWith("Cancel") && c.Contains(e3.Name)) || e3.OrderState == OrderState.CancelPending || e3.OrderState == OrderState.Cancelled, "day stop: over the mark with only a working entry: the entry is cancelled: " + string.Join(" | ", sime.Calls.Skip(Math.Max(0, sime.Calls.Count - 3))));
            Check(Last(agentOut, "agentState").Contains("the day's profit stop is reached on SIM-E ($300, the plan's day stop"), "day stop: and the day is over: " + Last(agentOut, "agentState"));
            sime.Items.Remove(AccountItem.UnrealizedProfitLoss);
            Settle(sime);
        });
        Part("day stop: the consistency mark on an account that is not funded", () =>
        {
            try
            {
                DayStopFresh();
                // a group with a 3,000 target and 50% consistency, Type eval: one day may make at most 1,500
                File.WriteAllText(groups, ChartBridgeGroups.Header + "\n#\ngroup\tg1\tLucid\ton\t-\t2000\teod\t3000\t50000\t-\t50\teval\t-\t-\nmember\tSIM-E\tg1\n");
                ChartBridgeGroups.StartNow();
                Tick();
                Check(Last(agentOut, "accountState").Contains("\"accountType\":\"eval\"") && Last(agentOut, "accountState").Contains("\"consistency\":50"), "day stop: SIM-E in an eval group with 50% consistency: " + Last(agentOut, "accountState"));
                Order e = DayStopEntry(Good(NewId()));   // the plan names no day stop
                Check(e != null, "day stop: eval: a plan with no dayStopDollars is placed: " + AgentReject());
                if (e == null) return;
                sime.Items[AccountItem.UnrealizedProfitLoss] = 1499;
                Advance(2000);
                Check(Legs(sime, e).Count(IsLive) == 2 && FlatClose(sime) == null, "day stop: eval: under 50% of the target: nothing happens");
                sime.Items[AccountItem.UnrealizedProfitLoss] = 1500;
                Order close = DayStopFlatten(e);
                Check(close != null && close.OrderType == OrderType.Market, "day stop: eval: at 50% of the 3,000 target the position is closed at market");
                Check(Last(agentOut, "agentState").Contains("the day's profit stop is reached on SIM-E ($1500, 50% of the profit target (the consistency rule); the day is at $1500"), "day stop: eval: and it says which mark: " + Last(agentOut, "agentState"));
                Settle(sime); sime.Items.Remove(AccountItem.UnrealizedProfitLoss);
                // the smaller of the two: a plan's 2,000 does not lift the consistency mark; a plan's 900 is under it
                DayStopFresh();
                File.WriteAllText(groups, ChartBridgeGroups.Header + "\n#\ngroup\tg1\tLucid\ton\t-\t2000\teod\t3000\t50000\t-\t50\teval\t-\t-\nmember\tSIM-E\tg1\n");
                ChartBridgeGroups.StartNow(); Tick();
                e = DayStopEntry(WithDayStop(Good(NewId()), "2000"));
                if (e == null) { Check(false, "day stop: eval: a plan with 2000 is placed: " + AgentReject()); return; }
                sime.Items[AccountItem.UnrealizedProfitLoss] = 1500;
                close = DayStopFlatten(e);
                Check(close != null && Last(agentOut, "agentState").Contains("($1500, 50% of the profit target"), "day stop: eval: the plan's 2,000 does not lift the consistency mark: " + Last(agentOut, "agentState"));
                Settle(sime); sime.Items.Remove(AccountItem.UnrealizedProfitLoss);
                DayStopFresh();
                File.WriteAllText(groups, ChartBridgeGroups.Header + "\n#\ngroup\tg1\tLucid\ton\t-\t2000\teod\t3000\t50000\t-\t50\teval\t-\t-\nmember\tSIM-E\tg1\n");
                ChartBridgeGroups.StartNow(); Tick();
                e = DayStopEntry(WithDayStop(Good(NewId()), "900"));
                if (e == null) { Check(false, "day stop: eval: a plan with 900 is placed: " + AgentReject()); return; }
                sime.Items[AccountItem.UnrealizedProfitLoss] = 900;
                close = DayStopFlatten(e);
                Check(close != null && Last(agentOut, "agentState").Contains("($900, the plan's day stop"), "day stop: eval: the plan's 900 is under the consistency mark and is the one kept: " + Last(agentOut, "agentState"));
                Settle(sime); sime.Items.Remove(AccountItem.UnrealizedProfitLoss);
                // funded: the plan's value or none; the consistency rule sets no mark
                DayStopFresh();
                File.WriteAllText(groups, ChartBridgeGroups.Header + "\n#\ngroup\tg1\tLucid\ton\t-\t2000\teod\t3000\t50000\t-\t50\tfunded\t-\t-\nmember\tSIM-E\tg1\n");
                ChartBridgeGroups.StartNow(); Tick();
                e = DayStopEntry(Good(NewId()));
                if (e == null) { Check(false, "day stop: funded: a plan with no value is placed: " + AgentReject()); return; }
                sime.Items[AccountItem.UnrealizedProfitLoss] = 2600;
                Advance(2000);
                Check(Legs(sime, e).Count(IsLive) == 2 && FlatClose(sime) == null && !Last(agentOut, "agentState").Contains("profit stop"), "day stop: funded, no plan value: no mark at all: " + Last(agentOut, "agentState"));
                Settle(sime); sime.Items.Remove(AccountItem.UnrealizedProfitLoss);
                DayStopFresh();
                File.WriteAllText(groups, ChartBridgeGroups.Header + "\n#\ngroup\tg1\tLucid\ton\t-\t2000\teod\t3000\t50000\t-\t50\tfunded\t-\t-\nmember\tSIM-E\tg1\n");
                ChartBridgeGroups.StartNow(); Tick();
                e = DayStopEntry(WithDayStop(Good(NewId()), "2000"));
                if (e == null) { Check(false, "day stop: funded: a plan with 2000 is placed: " + AgentReject()); return; }
                sime.Items[AccountItem.UnrealizedProfitLoss] = 1999;
                Advance(2000);
                Check(Legs(sime, e).Count(IsLive) == 2 && FlatClose(sime) == null, "day stop: funded: under the plan's 2,000 (and over the consistency figure): nothing happens");
                sime.Items[AccountItem.UnrealizedProfitLoss] = 2000;
                close = DayStopFlatten(e);
                Check(close != null && Last(agentOut, "agentState").Contains("($2000, the plan's day stop"), "day stop: funded: at the plan's 2,000 it is closed: " + Last(agentOut, "agentState"));
                Settle(sime); sime.Items.Remove(AccountItem.UnrealizedProfitLoss);
            }
            finally
            {
                sime.Items.Remove(AccountItem.UnrealizedProfitLoss);
                try { File.Delete(groups); } catch (Exception) { }
                ChartBridgeGroups.StartNow();
            }
        });
    }

    // 0.7.0: the spec runner's plan fields (Bot-Lab law 9.2, the live pieces 3): a stop entry, managed exits (the split, thirds,
    // break-even alone), a time stop, and each fill to the agent with its plan id and commission. Every check refuses in plain words,
    // the order path refuses what the plan checks would, and nothing about sizing or Kill all changes.
    static string MxPlan(string id, int qty, int stop, int target, string extra, string kind = "limit", string price = "24999") { return Plan(id, "MNQ", "buy", kind, price, qty, stop, target, 600, extra); }
    static List<Order> Working(Account a, Order e) { return Legs(a, e).Where(IsLive).ToList(); }
    static Order LegOf(Account a, Order e, string role, int k) { return Legs(a, e).FirstOrDefault(o => IsLive(o) && Regex.IsMatch(o.Name ?? "", " " + role + " .* k" + k + "$")); }
    static void PlanFields028()
    {
        ChartBridgeSwitches.Note("strategies", "on");   // managed exits are agent Order Strategy entries
        try { PlanFields028Parts(); }
        finally { ChartBridgeSwitches.Note("strategies", "off"); }
        // strategies off: a managed plan is refused plainly, nothing sent
        Fresh();
        Last2();
        int n = sime.Calls.Count;
        A(MxPlan(NewId(), 2, 8, 16, ",\"firstTicks\":8,\"firstQty\":1"));
        Check(AgentReject().Contains("managed exits need Order Strategies on (strategies = on in config.txt)") && sime.Calls.Count == n, "managed: with Order Strategies off a managed plan is refused: " + AgentReject());
        A(MxPlan(NewId(), 1, 8, 16, ",\"timeStopSec\":600"));
        Check(Entry(sime) != null && sime.Calls.Count > n, "managed: a time stop alone needs no Order Strategy: " + AgentReject());
        Settle(sime);
    }
    // 0.7.0, the live pieces 4 (Anthony 2026-12-03, "Exact, but keep 500 ms"): ChartBridge builds the engine's own Range 40 bars, the
    // session's 1 and 5 minute bars with their ATR(14) and the session's own levels from the trades it sees, trails the stop by the
    // engine's rule and picks the first target at its fill. check/engine-cases.txt holds made-up cases written by Bot-Lab's model of
    // this C# (tests/chartbridge_model.py), which Bot-Lab proves against its engine trade for trade (tests/test_specrunner_live_pieces_5.py,
    // the same sha256 pinned there): every bar, ATR, level and pick here, and each trail's stop moves through the real order path.
    static Action piecesFourRestart, piecesFourRestartSplit, piecesFourRestartBest;
    static Func<bool, bool, Action<string, double, double, Action<List<double[]>, string>>> historyOf;
    const string EngineCasesSha = "4ae267288ad81906974be02d3ce59ef2401b7d85ca46ae9b4bc07254ef57c7cd";
    static void PiecesFour()
    {
        ChartBridgeSwitches.Note("strategies", "on");
        Func<DateTime> clockWas = ChartBridgeServer.ClockForHarness;
        TimeZoneInfo zoneWas = NinjaTrader.Core.GeneralOptionsClass.Zone;
        Action<string, Order> onCallWas = sime != null ? sime.OnCall : null;
        try { PiecesFourParts(); }
        finally
        {
            ChartBridgeSwitches.Note("strategies", "off");
            ChartBridgeOrders.StrategyClock = null;
            ChartBridgeOrders.StrategyInline = false;
            ChartBridgeOrders.EngHistory = null;
            ChartBridgeOrders.RunStartEtForHarness = null;
            ChartBridgeServer.ClockForHarness = clockWas;
            NinjaTrader.Core.GeneralOptionsClass.Zone = zoneWas;
            if (sime != null) sime.OnCall = onCallWas;
            typeof(ChartBridgeOrders).GetMethod("ClearStrategies", PS).Invoke(null, null);
            Fresh();
        }
    }
    static string CasesPath() { foreach (string p in new[] { Path.Combine("check", "engine-cases.txt"), Path.Combine("nt8", "check", "engine-cases.txt") }) if (File.Exists(p)) return p; return null; }
    static long B36(string t) { long n = 0; foreach (char ch in t) n = n * 36 + (ch <= '9' ? ch - '0' : ch - 'a' + 10); return n; }
    static double Dn(string t) { return double.Parse(t, CultureInfo.InvariantCulture); }
    static bool Near(double a, double b) { return Math.Abs(a - b) <= 1e-9 * Math.Max(1, Math.Abs(b)); }
    static void PiecesFourParts()
    {
        string path = CasesPath();
        Check(path != null && ShaOf(path) == EngineCasesSha, "pieces 4: the engine cases are Bot-Lab's, pinned by sha256: " + (path == null ? "missing" : ShaOf(path)));
        if (path == null) return;
        List<string[]> rows = File.ReadAllLines(path).Where(l => l.Length > 0).Select(l => l.Split(' ')).ToList();
        Func<string, string[]> one = k => rows.First(r => r[0] == k);
        string[] tp = one("tape"), dts = one("dt")[1].Split('.');
        string dp = one("dp")[1], vs = one("vol")[1];
        int n = vs.Length;
        long[] wall = new long[n]; double[] px = new double[n]; long[] vol = new long[n];
        wall[0] = long.Parse(tp[1], CultureInfo.InvariantCulture); px[0] = Dn(tp[2]);
        int dpAt = 0;   // dp: a step a letter (a -1, b 0, c +1), or [+n] for a jump of n ticks
        for (int j = 0; j < n; j++)
        {
            if (j > 0)
            {
                wall[j] = wall[j - 1] + B36(dts[j - 1]);
                int step;
                if (dp[dpAt] == '[') { int close = dp.IndexOf(']', dpAt); step = int.Parse(dp.Substring(dpAt + 1, close - dpAt - 1), NumberStyles.AllowLeadingSign, CultureInfo.InvariantCulture); dpAt = close + 1; }
                else { step = dp[dpAt] - 'b'; dpAt++; }
                px[j] = px[j - 1] + step * 0.25;
            }
            vol[j] = vs[j] - '0';
        }
        string[] pr = one("prior");
        double[] prior = pr.Length > 1 && pr[1].Length > 0 ? pr[1].Split(';').Select(Dn).ToArray() : new double[0];
        Part("0.7.0 pieces 4: the engine's own Range 40 bars, 1 and 5 minute ATR(14), the session's levels and the nearest level, as Bot-Lab's engine", () =>
        {
            ChartBridgeOrders.EngBars b = new ChartBridgeOrders.EngBars();
            b.SessionOpen(1);
            List<string> gotR = new List<string>(), gotA = new List<string>();
            HashSet<int> kAt = new HashSet<int>(rows.Where(r => r[0] == "k" || r[0] == "pick").Select(r => int.Parse(r[1], CultureInfo.InvariantCulture)));
            Dictionary<int, List<double>> known = new Dictionary<int, List<double>>();
            int atrBad = 0, atrN = 0;
            List<string[]> a1 = rows.Where(r => r[0] == "a1").ToList(), a5 = rows.Where(r => r[0] == "a5").ToList();
            int i1 = 0, i5 = 0;
            for (int j = 0; j < n; j++)
            {
                List<long[]> fin = b.Range40.Trade(1, (long)Math.Floor(px[j] / 0.25 + 0.5));
                if (fin != null) foreach (long[] x in fin) gotR.Add("r " + j + " " + string.Join(" ", x.Select(v => v.ToString(CultureInfo.InvariantCulture))));
                foreach (KeyValuePair<ChartBridgeOrders.EngAtr, List<string[]>> pa in new[] { new KeyValuePair<ChartBridgeOrders.EngAtr, List<string[]>>(b.Atr1, a1), new KeyValuePair<ChartBridgeOrders.EngAtr, List<string[]>>(b.Atr5, a5) })
                {
                    if (!pa.Key.Trade(1, wall[j], px[j])) continue;
                    int at = pa.Key == b.Atr1 ? i1++ : i5++;
                    atrN++;
                    string[] w = at < pa.Value.Count ? pa.Value[at] : null;
                    bool ok = w != null && int.Parse(w[1], CultureInfo.InvariantCulture) == j && long.Parse(w[2], CultureInfo.InvariantCulture) == pa.Key.DoneEnd && Near(pa.Key.DoneClose, Dn(w[4])) &&
                              (w[3] == "none" ? double.IsNaN(pa.Key.DoneAtr) : Near(pa.Key.DoneAtr, Dn(w[3])));
                    if (!ok) atrBad++;
                }
                b.Profile.Trade(wall[j] / 1000.0, px[j], vol[j], 0.25);
                if (kAt.Contains(j)) known[j] = b.Profile.Known(wall[j] / 1000.0, prior, 0.25);
            }
            List<string> wantR = rows.Where(r => r[0] == "r").Select(r => string.Join(" ", r)).ToList();
            Check(gotR.SequenceEqual(wantR) && wantR.Count > 0, "pieces 4: every Range 40 bar at the trade that finishes it, its drawn open, high, low and close (" + gotR.Count + " of " + wantR.Count + ")");
            Check(atrBad == 0 && i1 == a1.Count && i5 == a5.Count && atrN > 100, "pieces 4: every 1 and 5 minute bar's ATR(14) and close at the trade that completes it (" + atrBad + " wrong of " + atrN + ")");
            int kBad = 0;
            foreach (string[] r in rows.Where(r => r[0] == "k"))
            {
                double[] want = r.Length > 2 && r[2].Length > 0 ? r[2].Split(';').Select(Dn).ToArray() : new double[0];
                double[] got = known[int.Parse(r[1], CultureInfo.InvariantCulture)].OrderBy(x => x).ToArray();
                if (got.Length != want.Length || got.Where((x, q) => !Near(x, want[q])).Any()) kBad++;
            }
            Check(kBad == 0 && rows.Count(r => r[0] == "k") > 20, "pieces 4: the levels known at sample trades (the prior day's, the overnight from 09:30, the VWAP, the developing POC): " + kBad + " wrong");
            int pBad = 0;
            foreach (string[] r in rows.Where(r => r[0] == "pick"))
            {
                int j = int.Parse(r[1], CultureInfo.InvariantCulture);
                double got = ChartBridgeOrders.PickFirst(px[j], r[2] == "1", Dn(r[3]), known[j], Dn(r[4]), Dn(r[5]), 0.25);
                if (!Near(got, Dn(r[6]))) pBad++;
            }
            Check(pBad == 0 && rows.Count(r => r[0] == "pick") > 10, "pieces 4: the first target at the nearest level at each sample fill: " + pBad + " wrong");
        });
        Part("0.7.0 pieces 4: every plan refusal in plain words, the bars not held refused by name", () =>
        {
            Fresh();
            typeof(ChartBridgeOrders).GetMethod("ClearStrategies", PS).Invoke(null, null);   // no trade seen: no engine bars held
            ChartBridgeSwitches.Note("strategies", "on");
            Last2();
            int calls = sime.Calls.Count;
            Action<int, string, string, string> refused = (q, extra, has, what) => { A(MxPlan(NewId(), q, 8, 16, extra)); Check(AgentReject().Contains(has) && sime.Calls.Count == calls, "pieces 4: " + what + ": " + AgentReject()); };
            refused(1, ",\"rangeTicks\":40", "rangeTicks and rangeBehind go together", "the Range trail without its behind");
            refused(1, ",\"rangeTicks\":30,\"rangeBehind\":1,\"beTicks\":8", "rangeTicks must be 40", "another Range size");
            refused(1, ",\"rangeTicks\":40,\"rangeBehind\":1", "a Range trail needs its arm", "the Range trail without its arm");
            refused(1, ",\"rangeTicks\":40,\"rangeBehind\":1,\"beTicks\":8", "the Range 40 trail needs ChartBridge's own Range 40 bars for MNQ", "the Range bars not held");
            refused(1, ",\"atrBarMinutes\":3,\"atrMult\":2", "atrBarMinutes must be 1 or 5", "another ATR bar size");
            refused(2, ",\"atrBarMinutes\":1,\"atrMult\":2,\"firstTicks\":8,\"firstQty\":1", "the ATR trail goes alone", "the ATR trail on a split");
            refused(1, ",\"atrBarMinutes\":5,\"atrMult\":2", "ChartBridge did not see this session open", "the session's bars not held");
            refused(1, ",\"atrBarMinutes\":1,\"atrMult\":0", "atrMult must be a number above 0", "an ATR multiple of 0");
            double tickWas = mnq.MasterInstrument.TickSize;   // the review, N2: a root whose tick is not 0.25
            mnq.MasterInstrument.TickSize = 0.5;
            try { refused(1, ",\"atrBarMinutes\":1,\"atrMult\":2", "go on a root with a 0.25 tick only", "a tick that is not 0.25"); }
            finally { mnq.MasterInstrument.TickSize = tickWas; }
            refused(2, ",\"firstTicks\":8,\"firstQty\":1,\"firstMinR\":0.5,\"firstCapR\":1.5", "firstLevels, firstMinR and firstCapR go together", "the nearest level without its levels");
            refused(1, ",\"firstLevels\":\"25010\",\"firstMinR\":0.5,\"firstCapR\":1.5", "goes on a split", "the nearest level without a split");
            refused(2, ",\"firstTicks\":8,\"firstQty\":1,\"firstLevels\":\"25010;x\",\"firstMinR\":0.5,\"firstCapR\":1.5", "firstLevels must be up to ten prices", "a level that is not a price");
            refused(2, ",\"firstTicks\":8,\"firstQty\":1,\"firstLevels\":\"25010\",\"firstMinR\":1.5,\"firstCapR\":1.5", "firstCapR must be beyond firstMinR", "the cap not beyond the least");
            refused(2, ",\"firstTicks\":8,\"firstQty\":1,\"firstLevels\":\"25010\",\"firstMinR\":0.5,\"firstCapR\":1.5", "needs the session's own levels for MNQ", "the session's levels not held");
            Order none;
            string why = ChartBridgeOrders.PlaceAgentEntry("manrae", "{\"type\":\"order\",\"account\":\"SIM-E\",\"root\":\"MNQ\",\"side\":\"buy\",\"kind\":\"limit\",\"qty\":1,\"price\":24999,\"strategy\":{\"name\":\"x\",\"stop\":8,\"t1\":16,\"t1Share\":100,\"rangeTrail\":20,\"rangeBehind\":1,\"beAfter\":4,\"bePlus\":0}}", out none);
            Check(why != null && why.Contains("rangeTrail must be 40") && none == null && sime.Calls.Count == calls, "pieces 4: the order path refuses another Range size by itself: " + why);
            why = ChartBridgeOrders.PlaceAgentEntry("manrae", "{\"type\":\"order\",\"account\":\"SIM-E\",\"root\":\"MNQ\",\"side\":\"buy\",\"kind\":\"limit\",\"qty\":2,\"price\":24999,\"strategy\":{\"name\":\"x\",\"stop\":8,\"t1\":8,\"t1Qty\":1,\"firstBe\":true,\"restBare\":true}}", out none);
            Check(why != null && why.Contains("restBare needs t1Qty, firstBe and rangeTrail") && none == null, "pieces 4: a bare rest needs the Range trail: " + why);
        });
        // One run through the real order path from the session's open (the session before seen first), as ChartBridge sees it: the
        // trades fed with their own clock; a strategy placed on SIM-E at the fill and filled; every stop change of pair k recorded with
        // the trade it came at; each NinjaTrader change of those stops confirmed. before(j) runs before trade j (false: not seen),
        // after(j) after it.
        long pcAhead = 0;
        Func<int, int, string, int, double, Func<int, bool>, Action<int, Order>, int, List<string>> run = (fill, end, strat, qty, price, before, after, pairK) =>
        {
            List<string> got = new List<string>();
            long now = 0;
            NinjaTrader.Core.GeneralOptionsClass.Zone = ChartBridgeTime.Eastern;
            ChartBridgeServer.ClockForHarness = () => new DateTime(1970, 1, 1).AddMilliseconds(now + pcAhead);   // the PC's clock (pcAhead: wrong by that much)
            ChartBridgeOrders.StrategyClock = () => now;
            ChartBridgeOrders.StrategyInline = true;
            now = wall[0] - 7200000;
            ChartBridgeOrders.NoteLast("MNQ", px[0], now / 1000.0, 1);   // the session before: this one is seen from its open
            for (int j = 0; j <= fill; j++) { now = wall[j]; ChartBridgeOrders.NoteLast("MNQ", px[j], wall[j] / 1000.0, vol[j]); }
            bool buy = strat.StartsWith("buy");
            Order e;
            string why = ChartBridgeOrders.PlaceAgentEntry("manrae", "{\"type\":\"order\",\"account\":\"SIM-E\",\"root\":\"MNQ\",\"side\":\"" + (buy ? "buy" : "sell") + "\",\"kind\":\"limit\",\"qty\":" + qty + ",\"price\":" +
                                                           px[fill].ToString("0.##", CultureInfo.InvariantCulture) + ",\"strategy\":{" + strat.Substring(strat.IndexOf(' ') + 1) + "}}", out e);
            if (e == null) { got.Add("not placed: " + why); return got; }
            Fill(e, qty, price);
            Order sl = LegOf(sime, e, "stop", pairK);
            if (sl == null) { got.Add("no stop leg"); return got; }
            Action<string, Order> prev = sime.OnCall;
            sime.OnCall = (kind, o) => { if (kind == "change" && o.Name != null && o.Name.Contains(" stop ")) { o.StopPrice = o.StopPriceChanged; o.OrderState = OrderState.Working; Update(o); } else if (prev != null) prev(kind, o); };
            try
            {
                for (int j = fill + 1; j < end; j++)
                {
                    now = wall[j];
                    if (before != null && !before(j)) continue;
                    int k0 = sime.Calls.Count;
                    ChartBridgeOrders.NoteLast("MNQ", px[j], wall[j] / 1000.0, vol[j]);
                    if (after != null) after(j, e);
                    foreach (string call in sime.Calls.Skip(k0))
                    {
                        Match mm = Regex.Match(call, "^change " + Regex.Escape(sl.Name) + " L[^ ]* S([0-9.]+) ");
                        if (mm.Success) got.Add(j + ":" + Dn(mm.Groups[1].Value).ToString("0.##", CultureInfo.InvariantCulture));
                    }
                }
            }
            finally { sime.OnCall = prev; }
            return got;
        };
        Func<string, string> moves = t => t == "-" ? "" : string.Join(";", t.Split(';').Select(x => x.Split(':')[0] + ":" + Dn(x.Split(':')[1]).ToString("0.##", CultureInfo.InvariantCulture)));
        Func<string, string, string, string, string> trailStrat = (side, priceT, stopT, more) =>
        {
            int ticks = (int)Math.Ceiling(Math.Abs(Dn(priceT) - Dn(stopT)) / 0.25 - 1e-9);
            return side + " \"name\":\"agent manrae\",\"stop\":" + ticks + ",\"stopAt\":" + stopT + more.Replace("TICKS", ticks.ToString(CultureInfo.InvariantCulture));
        };
        Action fresh = () =>
        {
            Fresh();
            typeof(ChartBridgeOrders).GetMethod("ClearStrategies", PS).Invoke(null, null);
            ChartBridgeSwitches.Note("strategies", "on");
            ChartBridgeOrders.EngHistory = null;
            ChartBridgeOrders.RunStartEtForHarness = () => double.PositiveInfinity;
        };
        // NinjaTrader's history for the backfill: the tape to the time asked, or (bad) one trade of its last minute a tick off
        // jitter (the review, R1): the history's times run -4 to +106 ms against the live feed's ((37 j) mod 111, less 4)
        Func<bool, Action<string, double, double, Action<List<double[]>, string>>> history = bad => historyOf(bad, false);
        historyOf = (bad, jitter) => (root, from, to, answer) =>
        {
            long upto = (long)Math.Round(to * 1000);
            List<double[]> h = new List<double[]>();
            for (int j = 0; j < n; j++)
            {
                long hw = wall[j] + (jitter ? (37L * j) % 111 - 4 : 0);
                if (hw <= upto && hw >= Math.Round(from * 1000)) h.Add(new[] { hw / 1000.0, px[j], (double)vol[j] });
            }
            if (bad && h.Count > 0)
            {
                // 0.7.1: the first trade of every minute a tick off (0.7.1 checks the overlap's first 120 s, so a history that differs
                // at every ask differs in every minute; 0.7.0's case changed one trade a minute before the end)
                long minute = long.MinValue;
                for (int idx = 0; idx < h.Count; idx++)
                {
                    long mm = (long)Math.Floor(h[idx][0] / 60);
                    if (mm == minute) continue;
                    minute = mm;
                    h[idx] = new[] { h[idx][0], h[idx][1] + 0.25, h[idx][2] };
                }
            }
            answer(h, null);
        };
        Part("0.7.0 pieces 4: the Range and ATR trails through the order path, each stop move at the engine's trade and price (500 ms between moves)", () =>
        {
            bool s1Done = false;
            foreach (string[] c in rows.Where(r => r[0] == "trail"))
            {
                fresh();
                int fill = int.Parse(c[2], CultureInfo.InvariantCulture), end = int.Parse(c[6], CultureInfo.InvariantCulture);
                string more = ",\"t1\":300,\"t1Share\":100" + (c[7] != "none" ? ",\"beAfter\":TICKS,\"bePlus\":0,\"beR\":" + c[7] + ",\"rangeTrail\":40,\"rangeBehind\":1" : ",\"atrTrail\":" + c[8] + ",\"atrMult\":" + c[9]);
                string strat = trailStrat(c[3] == "1" ? "buy" : "sell", c[4], c[5], more);
                List<string> got = run(fill, end, strat, 1, Dn(c[4]), null, null, 1);
                Check(string.Join(";", got) == moves(c[10]), "pieces 4: " + c[1] + ": the stop moves at the engine's trades and prices: got " + string.Join(";", got) + ", want " + moves(c[10]));
                Settle(sime);
                if (s1Done || c[8] == "none") continue;
                // the review, S1: a move let go (here the position not open at that moment) is tried again at the first trade 500 ms
                // later, never lost until the next bar
                s1Done = true;
                fresh();
                string[] mv = moves(c[10]).Split(';');
                int j1 = int.Parse(mv[0].Split(':')[0], CultureInfo.InvariantCulture), again = j1 + 1;
                while (again < n && wall[again] < wall[j1] + 500) again++;
                List<string> want = new List<string> { again + ":" + mv[0].Split(':')[1] };   // let go at j1 (never sent), sent at the first trade 500 ms later
                want.AddRange(mv.Skip(1));
                got = run(fill, end, strat, 1, Dn(c[4]), j => { if (j == j1) SetPos(sime, mnq, 0); return true; }, (j, e) => { if (j == j1) SetPos(sime, mnq, c[3] == "1" ? 1 : -1); }, 1);
                Check(string.Join(";", got) == string.Join(";", want), "pieces 4 (the review, S1): a move let go is sent again 500 ms later: got " + string.Join(";", got) + ", want " + string.Join(";", want));
                Settle(sime);
                // the review, N1: the PC's clock 70 s ahead of the market's: the fill's time is the market's, the moves the engine's
                fresh();
                pcAhead = 70000;
                try { got = run(fill, end, strat, 1, Dn(c[4]), null, null, 1); }
                finally { pcAhead = 0; }
                Check(string.Join(";", got) == moves(c[10]), "pieces 4 (the review, N1): the PC's clock 70 s off: the stop moves still at the engine's trades and prices: got " + string.Join(";", got) + ", want " + moves(c[10]));
                Settle(sime);
            }
            ChartBridgeOrders.StrategyInline = false;
        });
        Part("0.7.0 pieces 4: a split's runner on its Range trail, the rest with no target, its first target reported on time and late (the review, S2)", () =>
        {
            foreach (string[] c in rows.Where(r => r[0] == "split"))
            foreach (bool late in new[] { false, true })
            {
                fresh();
                int fill = int.Parse(c[2], CultureInfo.InvariantCulture), end = int.Parse(c[6], CultureInfo.InvariantCulture), fa = int.Parse(c[7], CultureInfo.InvariantCulture), rep = late ? int.Parse(c[9], CultureInfo.InvariantCulture) : fa;
                bool buy = c[3] == "1";
                double fillP = Dn(c[4]), risk = Math.Max(Math.Abs(fillP - Dn(c[5])), 0.25);
                int t1 = (int)Math.Ceiling(Dn(c[8]) * risk / 0.25 - 1e-9);
                string strat = trailStrat(buy ? "buy" : "sell", c[4], c[5], ",\"t1\":" + t1 + ",\"t1Qty\":1,\"t1R\":" + c[8] + ",\"firstBe\":true,\"restBare\":true,\"rangeTrail\":40,\"rangeBehind\":1");
                bool legsOk = false;
                List<string> got = run(fill, end, strat, 2, fillP, null, (j, e) =>
                {
                    if (j == fill + 1)
                    {
                        Order k1t = LegOf(sime, e, "target", 1), k2t = LegOf(sime, e, "target", 2), k2s = LegOf(sime, e, "stop", 2);
                        legsOk = k1t != null && Math.Abs(k1t.LimitPrice - (fillP + (buy ? 1 : -1) * t1 * 0.25)) < 1e-9 && k2t == null && k2s != null;
                    }
                    if (j != rep) return;
                    Order tg = LegOf(sime, e, "target", 1), sp = LegOf(sime, e, "stop", 1);
                    if (tg == null) return;
                    tg.OrderId = "T1" + c[2];
                    typeof(ChartBridgeServer).GetMethod("Deliver", PS).Invoke(null, new object[] { "SIM-E", mnq, buy ? MarketPosition.Short : MarketPosition.Long, 1, tg.LimitPrice, new DateTime(1970, 1, 1).AddMilliseconds(wall[fa]), "x" + Guid.NewGuid().ToString("N"), tg.OrderId, null });
                    tg.Filled = 1; tg.AverageFillPrice = tg.LimitPrice; tg.OrderState = OrderState.Filled; Update(tg);
                    if (sp != null && IsLive(sp)) { sp.OrderState = OrderState.Cancelled; Update(sp); }
                    SetPos(sime, mnq, buy ? 1 : -1);
                }, 2);
                Check(legsOk, "pieces 4 (the review, T1): " + c[1] + ": the split's legs: the first's target at its R from the fill, the rest a stop only (restBare)");
                string want = moves(late ? c[11] : c[10]);
                Check(string.Join(";", got) == want, "pieces 4 (the review, S2): " + c[1] + (late ? ", reported late" : "") + ": the runner's stop moves (break-even, then the bars finished at or after the first's own trade): got " + string.Join(";", got) + ", want " + want);
                Settle(sime);
            }
            ChartBridgeOrders.StrategyInline = false;
        });
        // run right after PiecesFour (Run above), every account's state seeded again after it: a restart of the order code forgets
        // every other part's orders
        piecesFourRestart = () => { piecesFourRestartSplit(); piecesFourRestartBest(); if (piecesFiveRestart != null) piecesFiveRestart(); };   // 0.9.2: and the three new exits
        piecesFourRestartBest = () => Part("0.7.0 pieces 4 (the reviewer's last check): after a restart the catch-up's arm reads managed.txt's best only, never this run's trades before the legs were read back", () =>
        {
            string[] c = rows.First(r => r[0] == "trail" && r[7] != "none");
            fresh();
            int fill = int.Parse(c[2], CultureInfo.InvariantCulture);
            bool buy = c[3] == "1";
            run(fill, fill + 3, trailStrat(buy ? "buy" : "sell", c[4], c[5], ",\"t1\":300,\"t1Share\":100,\"beAfter\":TICKS,\"bePlus\":0,\"beR\":" + c[7] + ",\"rangeTrail\":40,\"rangeBehind\":1"), 1, Dn(c[4]), null, null, 1);
            string tag = Tag(sime.Orders.Last(o => ChartBridgeAgents.IsEntryName(o.Name)));
            Dictionary<Account, double> since = new Dictionary<Account, double>((Dictionary<Account, double>)typeof(ChartBridgeOrders).GetField("ConnectedSince", PS).GetValue(null));
            ChartBridgeOrders.Clear();
            foreach (KeyValuePair<Account, double> kv in since) ((Dictionary<Account, double>)typeof(ChartBridgeOrders).GetField("ConnectedSince", PS).GetValue(null))[kv.Key] = kv.Value;
            double far = Dn(c[4]) + (buy ? 1 : -1) * 290 * 0.25;   // this run's trade before the legs are read back, far in the trade's favour
            ChartBridgeOrders.NoteLast("MNQ", far, wall[fill + 3] / 1000.0, 1);
            ChartBridgeOrders.LoadPlansNow();
            ChartBridgeOrders.CheckLegs(wall[fill + 3]);
            object m = typeof(ChartBridgeOrders).GetMethod("ManagedOf", PS).Invoke(null, new object[] { tag });
            System.Collections.IList pairs = m == null ? null : (System.Collections.IList)m.GetType().GetField("Pairs").GetValue(m);
            object p1 = pairs == null ? null : pairs.Cast<object>().FirstOrDefault();
            double savedBest = p1 == null ? double.NaN : (double)p1.GetType().GetField("SavedBest").GetValue(p1), best = p1 == null ? double.NaN : (double)p1.GetType().GetField("Best").GetValue(p1);
            Check(p1 != null && !double.IsNaN(savedBest) && Math.Abs(savedBest - far) > 1 && Math.Abs(best - far) < 1e-9,
                "pieces 4 (the reviewer's last check): read back after a restart, the replay's arm reads managed.txt's best (" + savedBest + "), not this run's trade before the legs were read back (" + far + "; the pair's best " + best + ")" + (m == null ? "; not read back: " + FileText("managed.txt") : ""));
            ChartBridgeOrders.StrategyInline = false;
        });
        piecesFourRestartSplit = () => Part("0.7.0 pieces 4: a restBare split survives a restart: the rest's stop, no target, resumed", () =>
        {
            string[] c = rows.First(r => r[0] == "split");
            fresh();
            int fill = int.Parse(c[2], CultureInfo.InvariantCulture);
            bool buy = c[3] == "1";
            double fillP = Dn(c[4]), risk = Math.Max(Math.Abs(fillP - Dn(c[5])), 0.25);
            int t1 = (int)Math.Ceiling(Dn(c[8]) * risk / 0.25 - 1e-9);
            run(fill, fill + 3, trailStrat(buy ? "buy" : "sell", c[4], c[5], ",\"t1\":" + t1 + ",\"t1Qty\":1,\"t1R\":" + c[8] + ",\"firstBe\":true,\"restBare\":true,\"rangeTrail\":40,\"rangeBehind\":1"), 2, fillP, null, null, 2);
            string tag = Tag(sime.Orders.Last(o => ChartBridgeAgents.IsEntryName(o.Name)));
            Dictionary<Account, double> since = new Dictionary<Account, double>((Dictionary<Account, double>)typeof(ChartBridgeOrders).GetField("ConnectedSince", PS).GetValue(null));
            ChartBridgeOrders.Clear();
            foreach (KeyValuePair<Account, double> kv in since) ((Dictionary<Account, double>)typeof(ChartBridgeOrders).GetField("ConnectedSince", PS).GetValue(null))[kv.Key] = kv.Value;   // the restart is the order code's only
            ChartBridgeOrders.LoadPlansNow();
            ChartBridgeOrders.NoteLast("MNQ", px[fill + 3], wall[fill + 3] / 1000.0, vol[fill + 3]);
            ChartBridgeOrders.CheckLegs(wall[fill + 3]);
            object m = typeof(ChartBridgeOrders).GetMethod("ManagedOf", PS).Invoke(null, new object[] { tag });
            System.Collections.IList pairs = m == null ? null : (System.Collections.IList)m.GetType().GetField("Pairs").GetValue(m);
            bool noMoves = m != null && (bool)m.GetType().GetField("NoMoves").GetValue(m);
            object k2 = pairs == null ? null : pairs.Cast<object>().FirstOrDefault(x => (int)x.GetType().GetField("K").GetValue(x) == 2);
            Check(m != null && !noMoves && pairs.Count == 2 && k2 != null && k2.GetType().GetField("Target").GetValue(k2) == null && k2.GetType().GetField("Stop").GetValue(k2) != null &&
                  !Logged("CB#" + tag + ": NO STOP") && !Logged("CB#" + tag + " has no target"), "pieces 4 (the review, T1): a restBare split read back after a restart: its two pairs, the rest a stop and no target, moves resumed");
            ChartBridgeOrders.StrategyInline = false;
        });
        Part("0.7.0 pieces 4: a feed drop mid-trail: the stop kept, the bars rebuilt from NinjaTrader's history and checked, the moves it missed, then the engine's; a history that differs: refused with a warning and asked again", () =>
        {
            foreach (string[] c in rows.Where(r => r[0] == "drop"))
            {
                fresh();
                int fill = int.Parse(c[2], CultureInfo.InvariantCulture), end = int.Parse(c[6], CultureInfo.InvariantCulture), a = int.Parse(c[10], CultureInfo.InvariantCulture), b = int.Parse(c[11], CultureInfo.InvariantCulture);
                bool bad = c[12] == "1";
                ChartBridgeOrders.EngHistory = history(bad);
                string more = ",\"t1\":300,\"t1Share\":100" + (c[7] != "none" ? ",\"beAfter\":TICKS,\"bePlus\":0,\"beR\":" + c[7] + ",\"rangeTrail\":40,\"rangeBehind\":1" : ",\"atrTrail\":" + c[8] + ",\"atrMult\":" + c[9]);
                List<string> got = run(fill, end, trailStrat(c[3] == "1" ? "buy" : "sell", c[4], c[5], more), 1, Dn(c[4]), j =>
                {
                    if (j == a) ChartBridgeOrders.BarTrailFeedDropped("MNQ");
                    return j < a || j >= b;
                }, null, 1);
                Check(string.Join(";", got) == moves(c[13]), "pieces 4: drop " + c[1] + (bad ? " (a history that differs)" : "") + ": got " + string.Join(";", got) + ", want " + moves(c[13]));
                Check(Logged("the bars its " + (c[7] != "none" ? "Range 40" : "ATR") + " trail reads are lost"), "pieces 4 (the review, N3): the trail's lost bars said");
                if (bad) Check(Logged("did not match the live trades") && !ChartBridgeOrders.EngSessionProven("MNQ", 1), "pieces 4: a history that differs: a warning, asked again with a fresh overlap, the session's bars not held");
                Settle(sime);
            }
            ChartBridgeOrders.StrategyInline = false;
            ChartBridgeOrders.EngHistory = null;
        });
        Part("0.7.0 pieces 4 (the review, B1): after a feed drop the Range trail arms only from its own trades: a bar finished before the arm never moves the stop", () =>
        {
            // Bot-Lab's b1_day, made up: a long filled at F, its stop 100 ticks under (1R 100 ticks); up to F+85, back to F+20 (a
            // Range 40 bar finishes up there with its low above the fill), up to F+100 (the arm), held; the drop 120 trades after the
            // arm, 30 trades long; then up to F+150 and back to F+120. A trade a second, the session's open seen.
            long[] wallWas = wall; double[] pxWas = px; long[] volWas = vol; int nWas = n;
            try
            {
                List<int> walk = new List<int>();
                for (int q = 0; q < 300; q++) { walk.Add(0); walk.Add(1); }
                walk.Add(0);
                int iFill = walk.Count - 1;
                for (int q = 1; q <= 85; q++) walk.Add(q);
                for (int q = 84; q >= 20; q--) walk.Add(q);
                for (int q = 21; q <= 100; q++) walk.Add(q);
                for (int q = 0; q < 375; q++) { walk.Add(100); walk.Add(101); }
                for (int q = 102; q <= 150; q++) walk.Add(q);
                for (int q = 149; q >= 120; q--) walk.Add(q);
                const double F = 19800;
                long w0 = wallWas[0];
                n = walk.Count; wall = new long[n]; px = new double[n]; vol = new long[n];
                for (int j = 0; j < n; j++) { wall[j] = w0 + 1000L * j; px[j] = F + walk[j] * 0.25; vol[j] = 1; }
                int arm = walk.IndexOf(100), a = arm + 120, b = a + 30, end = n - 1;
                string strat = trailStrat("buy", "19800", "19775", ",\"t1\":300,\"t1Share\":100,\"beAfter\":TICKS,\"bePlus\":0,\"beR\":1,\"rangeTrail\":40,\"rangeBehind\":1");
                fresh();
                List<string> want = run(iFill, end, strat, 1, F, null, null, 1);
                Settle(sime);
                fresh();
                ChartBridgeOrders.EngHistory = history(false);
                List<string> got = run(iFill, end, strat, 1, F, j =>
                {
                    if (j == a) ChartBridgeOrders.BarTrailFeedDropped("MNQ");
                    return j < a || j >= b;
                }, null, 1);
                bool rebuilt = ChartBridgeOrders.EngRangeProven("MNQ");
                Settle(sime);
                Func<List<string>, string> after = xs => string.Join(";", xs.Where(x => int.Parse(x.Split(':')[0], CultureInfo.InvariantCulture) >= a));
                Check(want.Count > 1 && want[0].EndsWith(":19800"), "pieces 4 (the review, B1): with no drop the first move is break-even at the arm: " + string.Join(";", want));
                Check(after(got) == after(want) && after(want).Length > 0, "pieces 4 (the review, B1): after the drop the stop moves are the ones with no drop: got " + after(got) + ", want " + after(want));
                Check(!got.Any(x => x.EndsWith(":19804.75") || x.EndsWith(":19810")), "pieces 4 (the review, B1): the bars finished up before the arm (their lows at F+41 and F+20) never move the stop: " + string.Join(";", got));
                Check(rebuilt, "pieces 4 (the review, B1): the Range bars rebuilt from NinjaTrader's history after the drop");
            }
            finally { wall = wallWas; px = pxWas; vol = volWas; n = nWas; ChartBridgeOrders.StrategyInline = false; ChartBridgeOrders.EngHistory = null; }
        });
        Part("0.7.0 pieces 4 (the review, R3): a split's first target's fill reads the bars finished after its execution, and those within 0.2 s of it whose finishing trade is at or through its target", () =>
        {
            ChartBridgeOrders.EngBars b = new ChartBridgeOrders.EngBars();
            b.SessionOpen(1);
            double et0 = wall[0] / 1000.0, fet = double.NaN, fpx = double.NaN;
            for (int j = 0; j < 200 && double.IsNaN(fet); j++)
            {
                bool d1, d5;
                List<long[]> fin = b.Trade(1, et0 + j * 0.05, 20000 + j * 0.25, 1, out d1, out d5);
                if (fin != null && fin.Count > 0) { fet = et0 + j * 0.05; fpx = 20000 + j * 0.25; }
            }
            Check(!double.IsNaN(fet), "R3: a Range 40 bar finished");
            Check(b.FinSince(fet + 0.1, fpx + 0.25, true).Count == 0, "R3: a bar finished 0.1 s before the first's execution by a trade short of its target is not read");
            Check(b.FinSince(fet + 0.1, fpx, true).Count == 1, "R3: a bar finished 0.1 s before the first's execution by a trade at its target is read");
            Check(b.FinSince(fet - 0.3, fpx + 10, true).Count == 1, "R3: a bar finished 0.3 s after the first's execution is read whatever its price");
            Check(b.FinSince(fet + 0.3, fpx, true).Count == 0, "R3: a bar finished 0.3 s before the first's execution is not read");
            Check(b.FinSince(fet + 0.1, fpx - 0.25, false).Count == 0 && b.FinSince(fet + 0.1, fpx + 0.25, false).Count == 1, "R3: the same for a sell (its target under)");
            // the reviewer's last check: the catch-up's split arm reads the same rule (AfterFirst, TrailDue's replay)
            Check(!ChartBridgeOrders.AfterFirst(1000.1, 20009.75, 1000, 20010, true) && ChartBridgeOrders.AfterFirst(999.9, 20010, 1000, 20010, true) &&
                  ChartBridgeOrders.AfterFirst(1000.3, 20009.75, 1000, 20010, true) && !ChartBridgeOrders.AfterFirst(999.7, 20010, 1000, 20010, true) &&
                  !ChartBridgeOrders.AfterFirst(1000.1, 20010.25, 1000, 20010, false) && ChartBridgeOrders.AfterFirst(1000.1, 20009.75, 1000, 20010, false),
                  "R3: the catch-up arms a split's runner by the same rule: a trade 0.1 s after the first's execution short of its target does not arm it, one at its target 0.1 s before does, one 0.3 s after does, one 0.3 s before does not");
        });
        Part("0.7.0 pieces 4: a start part way into the session: held once NinjaTrader's history matches the live trades, never with one that differs", () =>
        {
            foreach (string[] c in rows.Where(r => r[0] == "fill"))
            {
                fresh();
                int start = int.Parse(c[1], CultureInfo.InvariantCulture);
                bool bad = c[2] == "1", jitter = c[2] == "2", missed = c[2] == "3";   // 3: the live feed misses the start's tenth trade after it
                int warns0 = LogLines("did not match the live trades"), alarms0 = LogLines("could not be rebuilt from NinjaTrader's history"), banners0 = Banners("did not match the live trades");
                long now = 0;
                NinjaTrader.Core.GeneralOptionsClass.Zone = ChartBridgeTime.Eastern;
                ChartBridgeServer.ClockForHarness = () => new DateTime(1970, 1, 1).AddMilliseconds(now);
                ChartBridgeOrders.StrategyClock = () => now;
                ChartBridgeOrders.RunStartEtForHarness = () => wall[start] / 1000.0 - 1;
                ChartBridgeOrders.EngHistory = historyOf(bad, jitter);
                int held = -1;
                for (int j = start; j < n && held < 0; j++)
                {
                    now = wall[j];
                    if (missed && j == start + 10) continue;
                    ChartBridgeOrders.NoteLast("MNQ", px[j], wall[j] / 1000.0, vol[j]);
                    if (ChartBridgeOrders.EngSessionProven("MNQ", 1) && ChartBridgeOrders.EngSessionProven("MNQ", 5)) held = j;
                }
                // 0.7.1: a live trade missed is a history trade with no live twin (1 of the overlap's, under 5 percent): held at the first
                // ask, as with none missed (the cases' row, from Bot-Lab's model of 0.7.0's in-order check, says 13335 after a warning)
                string wantHeld = missed ? rows.First(r => r[0] == "fill" && r[1] == c[1] && r[2] == "0")[3] : c[3];
                Check((bad ? "failed" : held.ToString(CultureInfo.InvariantCulture)) == wantHeld && (held >= 0) == !bad, "pieces 4: a start at trade " + start + (bad ? " with a history that differs" : jitter ? " with the history's times -4 to +106 ms off the live feed's (the review, R1)" : missed ? " with a live trade missed in the first overlap" : "") + ": held from trade " + held + ", want " + wantHeld);
                int warns = LogLines("did not match the live trades") - warns0, alarms = LogLines("could not be rebuilt from NinjaTrader's history") - alarms0;
                if (missed) Check(warns == 0 && alarms == 0, "pieces 4 (0.7.1): a live trade missed in the first overlap: held at the first ask with no warning (" + warns + ") and no alarm (" + alarms + ")");
                // the first ask is a wait (the history no longer than the live trades), the last the alarm: a warning in between
                // 0.7.1: each failed check a quiet note (no banner); the asks back off, so the tape ends before the 15th (the alarm:
                // "15 failed checks, then the alarm" below)
                if (bad) Check(warns >= 4 && alarms == 0 && Banners("did not match the live trades") == banners0, "pieces 4: a history that differs at every ask: a quiet note each time (" + warns + ", banners " + (Banners("did not match the live trades") - banners0) + "), no alarm before 15 checks have failed (" + alarms + ")");
                if (!bad)
                {
                    // from then on the very bars the cases list (the engine's)
                    ChartBridgeOrders.EngBars eb = (ChartBridgeOrders.EngBars)((System.Collections.IDictionary)typeof(ChartBridgeOrders).GetField("EngByRoot", PS).GetValue(null))["MNQ"];
                    List<string> got = new List<string>();
                    for (int j = held + 1; j < n; j++)
                    {
                        bool d1, d5;
                        eb.Trade(1, wall[j] / 1000.0, px[j], vol[j], out d1, out d5);
                        if (d1) got.Add("a1 " + j + " " + eb.Atr1.DoneEnd);
                    }
                    List<string> want = rows.Where(r => r[0] == "a1" && int.Parse(r[1], CultureInfo.InvariantCulture) > held).Select(r => "a1 " + r[1] + " " + r[2]).ToList();
                    Check(got.SequenceEqual(want) && want.Count > 10, "pieces 4: after a start part way, the 1 minute bars are the engine's (" + got.Count + " of " + want.Count + ")");
                }
            }
            ChartBridgeOrders.EngHistory = null;
        });
        // 0.7.1 (a trading PC, 2026-12-04, around the 08:30 jobs report: ES at 08:31:28 "history 7393.5 x 1, live 7393.25 x 1", ask 4 of
        // 15; MNQ at 08:30:49 "history 27301.5 x 1, live 27299.75 x 1", ask 5 of 15): the rebuild's check pairs each live trade with a
        // history trade of its price and volume within 1 s, in any order; history trades the live feed missed are allowed up to 5
        // percent of the overlap; a trade a tick off, another contract month or a price off the tick is refused.
        Part("0.7.1: the rebuild's check pairs the trades in any order within 1 s (a fast market's same second), never a history that differs", () =>
        {
            double t0 = 1000 * 86400.0 + 30000;   // 08:20:00 New York
            // a tape: 50 trades before the gap (every 0.5 s), then 200 after it from t0 + 25 s; the live feed sees those 200, 50 ms late
            Func<double, List<double[]>[]> tape = b =>
            {
                List<double[]> hh = new List<double[]>(), ll = new List<double[]>();
                for (int i = 0; i < 50; i++) hh.Add(new[] { t0 + i * 0.5, b + (i % 5) * 0.25, 1.0 + i % 3 });
                for (int i = 0; i < 200; i++) hh.Add(new[] { t0 + 25 + i * 0.5, b + ((i * 7) % 11) * 0.25, 1.0 + i % 4 });
                hh[49] = new[] { hh[49][0], hh[50][1], hh[50][2] };   // the last trade before the gap the same as the first after it, 0.5 s earlier
                for (int i = 50; i < 250; i++) ll.Add(new[] { hh[i][0] + 0.05, hh[i][1], hh[i][2] });
                return new[] { hh, ll };
            };
            Func<List<double[]>, List<double[]>, string> verdict = (hh, ll) => { int k; string v = ChartBridgeOrders.EngMatch(hh, ll, out k); return v == null ? "held " + k : v; };
            List<double[]>[] p = tape(20000);
            Check(verdict(p[0], p[1]) == "held 50", "0.7.1: the same trades in the same order: held, the tape to the gap the history's first 50 (" + verdict(p[0], p[1]) + ")");
            // a burst: 20 trades in one second, the live feed has them in the reverse order, each stamped in its own order
            p = tape(20000);
            for (int m = 0; m < 20; m++) p[0][150 + m] = new[] { t0 + 75 + m * 0.01, 20000 + (m % 9) * 0.25, 1.0 + m % 2 };
            for (int m = 0; m < 20; m++) p[1][100 + m] = new[] { t0 + 75 + m * 0.01 + 0.05, p[0][169 - m][1], p[0][169 - m][2] };
            Check(verdict(p[0], p[1]) == "held 50", "0.7.1: a burst whose 20 trades in one second come in the reverse order live: held (" + verdict(p[0], p[1]) + ")");
            // the two shapes seen live, each in a tape at its own price
            foreach (double[] shape in new[] { new[] { 7390, 7393.5, 7393.25 }, new[] { 27295, 27301.5, 27299.75 } })
            {
                p = tape(shape[0]);
                p[0][170] = new[] { p[0][170][0], shape[1], 1.0 }; p[0][171] = new[] { p[0][170][0] + 0.2, shape[2], 1.0 };
                p[1][120] = new[] { p[0][170][0] + 0.05, shape[2], 1.0 }; p[1][121] = new[] { p[0][170][0] + 0.25, shape[1], 1.0 };
                Check(verdict(p[0], p[1]) == "held 50", "0.7.1: history " + shape[1] + " x 1 then " + shape[2] + " x 1 in one second, live the other way round: held (" + verdict(p[0], p[1]) + ")");
            }
            // a trade the live feed missed (one of 200): held; 15 of 200 missed (7.5 percent): refused
            p = tape(20000); p[1].RemoveAt(60);
            Check(verdict(p[0], p[1]) == "held 50", "0.7.1: one history trade the live feed missed: held (" + verdict(p[0], p[1]) + ")");
            p = tape(20000); for (int m = 0; m < 15; m++) p[1].RemoveAt(20 + m * 8);
            Check(verdict(p[0], p[1]).StartsWith("failed: ") && verdict(p[0], p[1]).Contains("have no live twin"), "0.7.1: 15 of 200 history trades with no live twin: refused (" + verdict(p[0], p[1]) + ")");
            // a history one trade a tick off, with no live twin: refused
            p = tape(20000); p[0][150] = new[] { p[0][150][0], p[0][150][1] + 0.25, p[0][150][2] };
            Check(verdict(p[0], p[1]).StartsWith("failed: ") && verdict(p[0], p[1]).Contains("has no trade of that price and volume"), "0.7.1: a history one trade a tick off: refused (" + verdict(p[0], p[1]) + ")");
            // a history from another contract month (every price 87.5 points off): refused
            p = tape(20000); for (int q = 0; q < p[0].Count; q++) p[0][q] = new[] { p[0][q][0], p[0][q][1] + 87.5, p[0][q][2] };
            Check(verdict(p[0], p[1]).StartsWith("failed: "), "0.7.1: a history of another contract month: refused (" + verdict(p[0], p[1]) + ")");
            // a price off the 0.25 tick, in the history or live: refused
            p = tape(20000); p[0][120] = new[] { p[0][120][0], p[0][120][1] + 0.1, p[0][120][2] };
            Check(verdict(p[0], p[1]).StartsWith("failed: ") && verdict(p[0], p[1]).Contains("off the 0.25 tick"), "0.7.1: a history price off the tick: refused (" + verdict(p[0], p[1]) + ")");
            p = tape(20000); p[1][70] = new[] { p[1][70][0], p[1][70][1] + 0.1, p[1][70][2] };
            Check(verdict(p[0], p[1]).StartsWith("failed: ") && verdict(p[0], p[1]).Contains("off the 0.25 tick"), "0.7.1: a live price off the tick: refused (" + verdict(p[0], p[1]) + ")");
            // a twin more than 1 s away does not pair; under 60 s of history past the first live trade still waits
            p = tape(20000); p[1][90] = new[] { p[1][90][0] + 1.2, p[1][90][1], p[1][90][2] };
            Check(verdict(p[0], p[1]).StartsWith("failed: "), "0.7.1: a live trade 1.2 s from its history twin: refused (" + verdict(p[0], p[1]) + ")");
            p = tape(20000); p[0].RemoveRange(160, 90);
            Check(verdict(p[0], p[1]).StartsWith("NinjaTrader's history does not reach"), "0.7.1: under 60 s of history past the gap: waits (" + verdict(p[0], p[1]) + ")");
            // NQ in the rush (2026-12-04, ask 8: "history 27303 x 2 at 08:31:31, live 27255.25 x 1" at 08:32:06): NinjaTrader's history
            // 35 s short of the live trades, or with a 35 s hole where the live feed traded: not caught up, a wait, never a failed check
            p = tape(20000); p[1].RemoveRange(160, 40); p[0].RemoveAll(x => x[0] > p[1][p[1].Count - 1][0] - 35);
            Check(!verdict(p[0], p[1]).StartsWith("failed") && verdict(p[0], p[1]) != "held 50", "0.7.1: a history 35 s short of the live trades waits (" + verdict(p[0], p[1]) + ")");
            p = tape(20000); p[0].RemoveAll(x => x[0] > t0 + 25 + 20 && x[0] < t0 + 25 + 55);
            Check(verdict(p[0], p[1]).StartsWith("NinjaTrader's history has not caught up"), "0.7.1: a 35 s hole in the history where the live feed traded waits (" + verdict(p[0], p[1]) + ")");
            // the review of 1aba5f6: at most 1 percent of the history's trades with no live twin: 3 of 200 is refused
            p = tape(20000); for (int m = 0; m < 3; m++) p[1].RemoveAt(30 + m * 40);
            Check(verdict(p[0], p[1]).StartsWith("failed: ") && verdict(p[0], p[1]).Contains("have no live twin, over 1 percent"), "0.7.1: 3 of 200 history trades with no live twin (1.5 percent): refused (" + verdict(p[0], p[1]) + ")");
            // S2: a 35 s hole that the history still has 10 minutes on will never fill (a busted or filtered print the live feed had):
            // a failed check, so the next ask has a fresh overlap; 5 minutes on it still waits
            foreach (double later in new[] { 300.0, 700.0 })
            {
                p = tape(20000); p[0].RemoveAll(x => x[0] > t0 + 25 + 20 && x[0] < t0 + 25 + 55);
                double last = p[0][p[0].Count - 1][0];
                for (double tt = last + 0.5; tt <= t0 + 25 + 55 + later; tt += 0.5) p[0].Add(new[] { tt, 20000.0, 1.0 });
                string v = verdict(p[0], p[1]);
                Check(later > 600 ? v.StartsWith("failed: ") && v.Contains("still has none") : v.StartsWith("NinjaTrader's history has not caught up"), "0.7.1 (S2): a 35 s hole, the history " + later + " s past it: " + (later > 600 ? "a failed check" : "waits") + " (" + v + ")");
            }
            // the review of 55fc527, S2: the live feed 50 ms late with each trade's own jitter of up to 50 ms either way, at 200 and
            // 500 trades a second: held, and the engine's tape exactly the history's trades before the gap; and still refused: the
            // live feed 0.9 s off, another tape, another month (a single trade a tick off is refused in the sparse tape above; in a
            // stream this dense it reads as one trade the live feed missed and one the history did, under the 1 percent)
            foreach (int rate in new[] { 200, 500 })
            {
                List<double[]> hh = new List<double[]>(), ll = new List<double[]>();
                double px0 = 20000;
                int gapAt = 60 * rate;
                for (int i = 0; i < 240 * rate; i++)
                {
                    px0 += ((i * 7919) % 3 - 1) * 0.25;
                    double tt = t0 + (double)i / rate;
                    double v0 = i % 97 == 0 ? 40 + (i / 97) % 60 : 1.0 + (i * 31) % 3;
                    hh.Add(new[] { tt, px0, v0 });
                    if (i >= gapAt) ll.Add(new[] { tt + 0.05 + (((i * 7349) % 101) - 50) / 1000.0, px0, v0 });
                }
                ll.Sort((x, y) => x[0].CompareTo(y[0]));   // the live feed's own order
                int kq; List<int> tapeQ;
                string v = ChartBridgeOrders.EngMatch(hh, ll, out kq, out tapeQ);
                bool exact = v == null && tapeQ.Count == gapAt && tapeQ.Select((q, j) => q == j).All(x => x);
                Check(exact, "0.7.1 (S2): " + rate + " trades a second, the live feed 50 ms late with each trade +-50 ms: held, the tape the history's " + gapAt + " trades before the gap (" + (v ?? "held, k " + kq + ", tape " + tapeQ.Count + (tapeQ.Count > 0 ? " up to " + tapeQ[tapeQ.Count - 1] : "")) + ")");
                if (rate != 500) continue;
                List<double[]> off = ll.Select(x => new[] { x[0] + 0.85, x[1], x[2] }).ToList();
                Check(ChartBridgeOrders.EngMatch(hh, off, out kq).StartsWith("failed: "), "0.7.1 (S2): the live feed 0.9 s off the history: refused");
                List<double[]> other = hh.Select((x, i) => new[] { x[0], 20000 + ((i * 13) % 17) * 0.25, x[2] }).ToList();
                Check(ChartBridgeOrders.EngMatch(other, ll, out kq).StartsWith("failed: "), "0.7.1 (S2): another tape at the same times: refused");
                List<double[]> month = hh.Select(x => new[] { x[0], x[1] + 87.5, x[2] }).ToList();
                Check(ChartBridgeOrders.EngMatch(month, ll, out kq).StartsWith("failed: "), "0.7.1 (S2): another contract month: refused");
            }
            // B1: 500 trades a second, 5 minutes of history after the gap, the live feed 50 ms late: well under a second's work (the
            // bound is generous for a loaded machine; 1aba5f6 took 155 s here)
            {
                List<double[]> hh = new List<double[]>(), ll = new List<double[]>();
                double px0 = 20000;
                for (int i = 0; i < 360 * 500; i++)
                {
                    px0 += ((i * 7919) % 3 - 1) * 0.25;
                    double tt = t0 + i * 0.002;
                    double v0 = i % 97 == 0 ? 40 + (i / 97) % 60 : 1.0 + (i * 31) % 3;   // about 1 in 100 a larger print
                    hh.Add(new[] { tt, px0, v0 });
                    if (i >= 60 * 500) ll.Add(new[] { tt + 0.05, px0, v0 });
                }
                System.Diagnostics.Stopwatch sw = System.Diagnostics.Stopwatch.StartNew();
                int kq; string v = ChartBridgeOrders.EngMatch(hh, ll, out kq);
                sw.Stop();
                Check(v == null && kq == 60 * 500 && sw.ElapsedMilliseconds < 10000, "0.7.1 (B1): 500 trades a second, 150,000 live: held at the gap (" + (v ?? "held " + kq) + ") in " + sw.ElapsedMilliseconds + " ms (under 10 s; 1aba5f6 took 155 s)");
            }
            // a history covering 85 s of the 100 s the live feed saw (35 s short of it at the end... here 15 s): the covered part is checked
            p = tape(20000); p[0].RemoveAll(x => x[0] > t0 + 25 + 85);
            Check(verdict(p[0], p[1]) == "held 50", "0.7.1: the live trades past the history's end are not asked to pair: held (" + verdict(p[0], p[1]) + ")");
        });
        // the review of 55fc527, S1: a first pull wrong before the gap (every price 10 ticks off) that fails its check (a trade a tick
        // off in the overlap), then right pulls: the history of the failed check is never kept, the next ask pulls the whole session
        // again, and the held bars are the engine's own from the session's open
        Part("0.7.1: history from a failed check is never kept: the held bars are the whole session's own", () =>
        {
            int start = int.Parse(rows.First(r => r[0] == "fill")[1], CultureInfo.InvariantCulture);
            fresh();
            long now = 0;
            NinjaTrader.Core.GeneralOptionsClass.Zone = ChartBridgeTime.Eastern;
            ChartBridgeServer.ClockForHarness = () => new DateTime(1970, 1, 1).AddMilliseconds(now);
            ChartBridgeOrders.StrategyClock = () => now;
            ChartBridgeOrders.RunStartEtForHarness = () => wall[start] / 1000.0 - 1;
            double tr0 = wall[start] / 1000.0;
            int asks = 0, held = -1;
            Action<string, double, double, Action<List<double[]>, string>> full = historyOf(false, false);
            ChartBridgeOrders.EngHistory = (root, f, t, answer) =>
            {
                asks++;
                if (asks == 1) { answer(null, "the gate is busy"); return; }
                if (asks != 2) { full(root, f, t, answer); return; }
                full(root, f, t, (hh, why) =>
                {
                    List<double[]> bad = hh.Select(x => x[0] < tr0 - 60 ? new[] { x[0], x[1] + 2.5, x[2] } : x).ToList();
                    int i = bad.FindIndex(x => x[0] >= tr0 + 30);
                    bad[i] = new[] { bad[i][0], bad[i][1] + 0.25, bad[i][2] };
                    answer(bad, why);
                });
            };
            for (int j = start; j < n && held < 0; j++)
            {
                now = wall[j];
                ChartBridgeOrders.NoteLast("MNQ", px[j], wall[j] / 1000.0, vol[j]);
                if (ChartBridgeOrders.EngSessionProven("MNQ", 1) && ChartBridgeOrders.EngSessionProven("MNQ", 5)) held = j;
            }
            ChartBridgeOrders.EngHistory = null;
            Check(held > 0 && asks == 3, "S1: the failed check at ask 2, held at ask 3 (asks " + asks + ", trade " + held + ")");
            if (held <= 0) return;
            ChartBridgeOrders.EngBars eb = (ChartBridgeOrders.EngBars)((System.Collections.IDictionary)typeof(ChartBridgeOrders).GetField("EngByRoot", PS).GetValue(null))["MNQ"];
            ChartBridgeOrders.EngBars rb = new ChartBridgeOrders.EngBars();
            rb.SessionOpen(1);
            bool d1, d5;
            for (int j = 0; j <= held; j++) rb.Trade(1, wall[j] / 1000.0, px[j], vol[j], out d1, out d5);
            Func<ChartBridgeOrders.EngBars, string> sig = b => b.Atr1.DoneEnd + " " + b.Atr1.DoneAtr.ToString("R", CultureInfo.InvariantCulture) + " " + b.Atr5.DoneEnd + " " + b.Atr5.DoneAtr.ToString("R", CultureInfo.InvariantCulture) + " " +
                string.Join(";", b.Profile.Known(wall[held] / 1000.0, new double[0], 0.25).Select(x => x.ToString("R", CultureInfo.InvariantCulture)));
            Check(sig(eb) == sig(rb), "S1: the held bars and levels are the whole session's own: " + sig(eb) + ", the session's " + sig(rb));
        });
        // 0.7.1: a history that differs at every ask, over four hours of trades (the asks back off: 2, 4, 8, then 15 minutes): 14
        // quiet notes, then the alarm at the 15th failed check, the one banner
        Part("0.7.1: 15 failed checks, then the alarm: a quiet note for each before it, one banner", () =>
        {
            fresh();
            double T0 = wall[0] / 1000.0 + 16 * 3600;   // 10:00 New York, the tape's session
            long now = 0;
            NinjaTrader.Core.GeneralOptionsClass.Zone = ChartBridgeTime.Eastern;
            ChartBridgeServer.ClockForHarness = () => new DateTime(1970, 1, 1).AddMilliseconds(now);
            ChartBridgeOrders.StrategyClock = () => now;
            ChartBridgeOrders.RunStartEtForHarness = () => T0 - 1;
            Func<int, double[]> trade = i => new[] { T0 + i * 0.5, 20000 + ((i * 7) % 11) * 0.25, 1.0 + i % 4 };
            ChartBridgeOrders.EngHistory = (root, f, t, answer) =>
            {
                List<double[]> hh = new List<double[]>();
                for (int i = Math.Max(0, (int)Math.Ceiling((f - T0) / 0.5)); T0 + i * 0.5 <= t; i++) { double[] x = trade(i); if (x[0] >= f) hh.Add(x); }
                long minute = long.MinValue;   // the first trade of every minute a tick off
                for (int q = 0; q < hh.Count; q++) { long mm = (long)Math.Floor(hh[q][0] / 60); if (mm != minute) { minute = mm; hh[q] = new[] { hh[q][0], hh[q][1] + 0.25, hh[q][2] }; } }
                answer(hh, null);
            };
            int notes0 = LogLines("did not match the live trades"), alarms0 = LogLines("could not be rebuilt from NinjaTrader's history"), nb0 = Banners("did not match the live trades"), ab0 = Banners("could not be rebuilt from NinjaTrader's history");
            for (int i = 0; i < 4 * 7200; i++) { double[] x = trade(i); now = (long)Math.Round(x[0] * 1000); ChartBridgeOrders.NoteLast("MNQ", x[1], x[0], (long)x[2]); }
            ChartBridgeOrders.EngHistory = null;
            int notes = LogLines("did not match the live trades") - notes0, alarms = LogLines("could not be rebuilt from NinjaTrader's history") - alarms0;
            Check(notes == ChartBridgeOrders.EngAsksMax - 1 && alarms == 1 && LogLines("not proven in " + ChartBridgeOrders.EngAsksMax + " checks") >= 1 && Banners("did not match the live trades") == nb0 && Banners("could not be rebuilt from NinjaTrader's history") == ab0 + 1 && !ChartBridgeOrders.EngSessionProven("MNQ", 1),
                  "0.7.1: a history that differs at every ask: " + notes + " quiet notes (want 14), the alarm at the 15th failed check (" + alarms + "), banners: notes " + (Banners("did not match the live trades") - nb0) + ", the alarm " + (Banners("could not be rebuilt from NinjaTrader's history") - ab0));
        });
        // 0.7.1: NinjaTrader's history with a 35 s hole at two asks in a row (the rush), then whole: quiet notes, no banner, no failed
        // check, held at the fourth ask; a failed check is a quiet note too, and only the session's alarm is a banner
        Part("0.7.1: a history not caught up waits quietly and is asked again, then holds; it never uses up the 15 checks", () =>
        {
            int start = int.Parse(rows.First(r => r[0] == "fill")[1], CultureInfo.InvariantCulture);
            fresh();
            long now = 0;
            NinjaTrader.Core.GeneralOptionsClass.Zone = ChartBridgeTime.Eastern;
            ChartBridgeServer.ClockForHarness = () => new DateTime(1970, 1, 1).AddMilliseconds(now);
            ChartBridgeOrders.StrategyClock = () => now;
            ChartBridgeOrders.RunStartEtForHarness = () => wall[start] / 1000.0 - 1;
            int asks = 0, heldAt = -1, held = -1;
            List<double[]> asked = new List<double[]>();   // each ask: {from, to, the clock}
            Action<string, double, double, Action<List<double[]>, string>> full = historyOf(false, false);
            ChartBridgeOrders.EngHistory = (root, f, t, answer) =>
            {
                asks++;
                asked.Add(new[] { f, t, now / 1000.0 });
                if (asks != 2 && asks != 3) { full(root, f, t, answer); return; }
                // a 35 s hole in the overlap's first 120 s (the ask pulls from a minute before the gap)
                full(root, f, t, (hh, why) => { if (hh != null) hh.RemoveAll(x => x[0] > f + 90 && x[0] < f + 125); answer(hh, why); });
            };
            int notes0 = LogLines("wait for NinjaTrader's history"), fails0 = LogLines("did not match the live trades"), b0 = Banners("NinjaTrader's history");
            for (int j = start; j < n && held < 0; j++)
            {
                now = wall[j];
                ChartBridgeOrders.NoteLast("MNQ", px[j], wall[j] / 1000.0, vol[j]);
                if (ChartBridgeOrders.EngSessionProven("MNQ", 1) && ChartBridgeOrders.EngSessionProven("MNQ", 5)) { held = j; heldAt = asks; }
            }
            ChartBridgeOrders.EngHistory = null;
            int notes = LogLines("wait for NinjaTrader's history") - notes0, fails = LogLines("did not match the live trades") - fails0, banners = Banners("NinjaTrader's history") - b0;
            Check(held >= 0 && heldAt == 4 && notes == 3 && fails == 0 && banners == 0,
                  "0.7.1: a 35 s hole at asks 2 and 3: held at ask " + heldAt + " (want 4, trade " + held + "), " + notes + " quiet notes (want 3: the first ask's short history and the two holes), " + fails + " failed checks, " + banners + " banners");
            // the review of 1aba5f6, S1: backed off (2, 4, then 8 minutes) and, after the first pull, from a minute before the gap only
            double open = Math.Floor((wall[start] / 1000.0 + 21600) / 86400) * 86400 - 21600, tr = wall[start] / 1000.0;
            Check(asked.Count == 4 && asked[0][0] <= open + 1e-6 && asked.Skip(1).All(a => Math.Abs(a[0] - (tr - 60)) < 1e-6),
                  "S1: the first ask pulls the session from its open, every later one from a minute before the gap: " + string.Join(", ", asked.Select(a => (a[0] - tr).ToString("0.#", CultureInfo.InvariantCulture))));
            Check(asked.Count == 4 && asked[1][2] - asked[0][2] >= 120 && asked[2][2] - asked[1][2] >= 240 && asked[3][2] - asked[2][2] >= 480,
                  "S1: the asks back off, 2, 4 and 8 minutes apart: " + string.Join(", ", asked.Skip(1).Select((a, i) => (a[2] - asked[i][2]).ToString("0", CultureInfo.InvariantCulture))));
        });
        // 0.7.1 (a trading PC, 2026-12-04 08:36 New York, a banner: "ZB: the engine's own bars from NinjaTrader's history did not match
        // the live trades (... history 105.84375 x 1 at 08:31:24, live 105.9375 x 5); asked again in 120 s ... (ask 3 of 15)"): the
        // engine's own bars and their rebuild are kept for NQ, MNQ, ES and MES only. A root outside them (ZB, YM) builds none: no ask
        // of NinjaTrader's history, no rebuild, no warning, no alarm, no welcome change, and NQ's bars are the same as with NQ alone.
        Part("0.7.1: the engine's own bars and their rebuild for NQ, MNQ, ES and MES only: ZB and YM ask NinjaTrader nothing, warn nothing and leave NQ's bars as they were", () =>
        {
            int start = int.Parse(rows.First(r => r[0] == "fill")[1], CultureInfo.InvariantCulture);
            Dictionary<string, Instrument> named = Named();
            Instrument zbWas, ymWas;
            named.TryGetValue("ZB", out zbWas); named.TryGetValue("YM", out ymWas);
            named["ZB"] = new Instrument { FullName = "ZB 03-27", MasterInstrument = new MasterInstrument { Name = "ZB", TickSize = 0.03125, PointValue = 1000 } };
            named["YM"] = new Instrument { FullName = "YM 12-26", MasterInstrument = new MasterInstrument { Name = "YM", TickSize = 1, PointValue = 5 } };
            Func<string, int> said = root => { lock (NinjaTrader.Code.Output.Lines) return NinjaTrader.Code.Output.Lines.Count(x => x.Contains(root + ": the engine's own bars")); };
            try
            {
                // one run from a start part way into the session: NQ alone, or NQ with ZB and YM trading beside it (the banner's prices)
                Func<bool, Dictionary<string, int>> runOf = others =>
                {
                    fresh();
                    long now = 0;
                    NinjaTrader.Core.GeneralOptionsClass.Zone = ChartBridgeTime.Eastern;
                    ChartBridgeServer.ClockForHarness = () => new DateTime(1970, 1, 1).AddMilliseconds(now);
                    ChartBridgeOrders.StrategyClock = () => now;
                    ChartBridgeOrders.RunStartEtForHarness = () => wall[start] / 1000.0 - 1;
                    Dictionary<string, int> asks = new Dictionary<string, int> { { "NQ", 0 }, { "ZB", 0 }, { "YM", 0 }, { "held", -1 } };
                    Action<string, double, double, Action<List<double[]>, string>> h = historyOf(false, false);
                    ChartBridgeOrders.EngHistory = (root, f, t, answer) =>
                    {
                        int k; asks.TryGetValue(root, out k); asks[root] = k + 1;
                        if (root == "NQ") { h(root, f, t, answer); return; }
                        // what the PC saw: NinjaTrader's history differs from the live trades (a ZB ask then warns, the 15th the alarm)
                        answer(new List<double[]> { new[] { f + 60, root == "ZB" ? 105.84375 : 47000, 1.0 } }, null);
                    };
                    for (int j = start; j < n; j++)
                    {
                        now = wall[j];
                        ChartBridgeOrders.NoteLast("NQ", px[j], wall[j] / 1000.0, vol[j]);
                        if (asks["held"] < 0 && ChartBridgeOrders.EngSessionProven("NQ", 1) && ChartBridgeOrders.EngSessionProven("NQ", 5)) asks["held"] = j;
                        if (!others) continue;
                        ChartBridgeOrders.NoteLast("ZB", 105.84375 + (j % 4) * 0.03125, wall[j] / 1000.0, 1 + j % 5);
                        ChartBridgeOrders.NoteLast("YM", 47000 + j % 7, wall[j] / 1000.0, 1 + j % 3);
                    }
                    ChartBridgeOrders.EngHistory = null;
                    return asks;
                };
                Func<string> nqBars = () =>
                {
                    ChartBridgeOrders.EngBars eb = (ChartBridgeOrders.EngBars)((System.Collections.IDictionary)typeof(ChartBridgeOrders).GetField("EngByRoot", PS).GetValue(null))["NQ"];
                    if (eb == null) return "none";
                    return eb.Range40.Proven + " " + eb.Atr1.Proven + " " + eb.Atr1.DoneEnd + " " + eb.Atr1.DoneAtr.ToString("R", CultureInfo.InvariantCulture) + " " + eb.Atr5.DoneEnd + " " + eb.Atr5.DoneAtr.ToString("R", CultureInfo.InvariantCulture) + " " +
                           string.Join(";", eb.Profile.Known(wall[n - 1] / 1000.0, new double[0], 0.25).Select(x => x.ToString("R", CultureInfo.InvariantCulture)));
                };
                Dictionary<string, int> alone = runOf(false);
                string aloneBars = nqBars();
                int zb0 = said("ZB"), ym0 = said("YM"), alarms0 = LogLines("could not be rebuilt from NinjaTrader's history");
                Dictionary<string, int> beside = runOf(true);
                string besideBars = nqBars();
                System.Collections.IDictionary engBy = (System.Collections.IDictionary)typeof(ChartBridgeOrders).GetField("EngByRoot", PS).GetValue(null);
                System.Collections.IDictionary fills = (System.Collections.IDictionary)typeof(ChartBridgeOrders).GetField("EngFills", PS).GetValue(null);
                Check(beside["ZB"] == 0 && beside["YM"] == 0, "0.7.1: ZB and YM never ask NinjaTrader for their session's history (asks: ZB " + beside["ZB"] + ", YM " + beside["YM"] + ")");
                Check(!engBy.Contains("ZB") && !engBy.Contains("YM") && !fills.Contains("ZB") && !fills.Contains("YM") && ChartBridgeOrders.EngFillState("ZB") == null && ChartBridgeOrders.EngFillState("YM") == null,
                      "0.7.1: no engine bars and no rebuild kept for ZB or YM (bars " + engBy.Contains("ZB") + "/" + engBy.Contains("YM") + ", rebuild " + ChartBridgeOrders.EngFillState("ZB") + "/" + ChartBridgeOrders.EngFillState("YM") + ")");
                Check(said("ZB") == zb0 && said("YM") == ym0 && LogLines("could not be rebuilt from NinjaTrader's history") == alarms0,
                      "0.7.1: no warning and no alarm for ZB or YM (warnings ZB " + (said("ZB") - zb0) + ", YM " + (said("YM") - ym0) + ", alarms " + (LogLines("could not be rebuilt from NinjaTrader's history") - alarms0) + ")");
                Check(!ChartBridgeOrders.EngRangeProven("ZB") && !ChartBridgeOrders.EngSessionProven("ZB", 1) && !ChartBridgeOrders.EngWelcome("ZB", false) && !ChartBridgeOrders.EngWelcome("YM", true), "0.7.1: ZB and YM never hold the engine's bars (the pieces refused by name)");
                Check(alone["NQ"] >= 1 && beside["NQ"] == alone["NQ"] && alone["held"] >= 0 && beside["held"] == alone["held"],
                      "0.7.1: NQ asks and is held as before, with ZB and YM beside it or not (asks " + alone["NQ"] + " and " + beside["NQ"] + ", held from trade " + alone["held"] + " and " + beside["held"] + ")");
                Check(aloneBars != "none" && besideBars == aloneBars, "0.7.1: NQ's bars and levels are the same with ZB and YM beside it: " + besideBars + ", alone " + aloneBars);
                // the welcome in the 17:00 to 18:00 break, before any trade: NQ holds from the session's first trade, ZB never
                fresh();
                long shut = wall[0] - 600000;
                ChartBridgeServer.ClockForHarness = () => new DateTime(1970, 1, 1).AddMilliseconds(shut);
                Check(ChartBridgeOrders.EngWelcome("NQ", false) && ChartBridgeOrders.EngWelcome("NQ", true) && !ChartBridgeOrders.EngWelcome("ZB", false) && !ChartBridgeOrders.EngWelcome("ZB", true),
                      "0.7.1: in the break NQ's welcome says its bars come with the first trade; ZB's never says so");
                // belt and braces: a root of the four whose instrument's tick is not 0.25 builds none either
                fresh();
                long now2 = 0;
                ChartBridgeServer.ClockForHarness = () => new DateTime(1970, 1, 1).AddMilliseconds(now2);
                ChartBridgeOrders.StrategyClock = () => now2;
                ChartBridgeOrders.RunStartEtForHarness = () => wall[start] / 1000.0 - 1;
                int mnqAsks = 0;
                ChartBridgeOrders.EngHistory = (root, f, t, answer) => { if (root == "MNQ") mnqAsks++; answer(null, "not asked here"); };
                double tickWas = mnq.MasterInstrument.TickSize;
                mnq.MasterInstrument.TickSize = 0.5;
                try { for (int j = start; j < n && j < start + 4000; j++) { now2 = wall[j]; ChartBridgeOrders.NoteLast("MNQ", px[j], wall[j] / 1000.0, vol[j]); } }
                finally { mnq.MasterInstrument.TickSize = tickWas; ChartBridgeOrders.EngHistory = null; }
                Check(mnqAsks == 0 && !engBy.Contains("MNQ"), "0.7.1: MNQ with a 0.5 tick builds no engine bars and asks nothing (asks " + mnqAsks + ")");
            }
            finally
            {
                named.Remove("ZB"); named.Remove("YM");
                if (zbWas != null) named["ZB"] = zbWas;
                if (ymWas != null) named["YM"] = ymWas;
                ChartBridgeOrders.EngHistory = null;
            }
        });
        Part("0.7.0 pieces 4 (the reviewer's last check): no second ask of NinjaTrader's history while an answer is being dealt with off the lock", () =>
        {
            int start = int.Parse(rows.First(r => r[0] == "fill")[1], CultureInfo.InvariantCulture);
            fresh();
            long now = 0;
            NinjaTrader.Core.GeneralOptionsClass.Zone = ChartBridgeTime.Eastern;
            ChartBridgeServer.ClockForHarness = () => new DateTime(1970, 1, 1).AddMilliseconds(now);
            ChartBridgeOrders.StrategyClock = () => now;
            ChartBridgeOrders.RunStartEtForHarness = () => wall[start] / 1000.0 - 1;
            int asks = 0, asksDuring = -1;
            Action<string, double, double, Action<List<double[]>, string>> h = historyOf(false, false);
            ChartBridgeOrders.EngHistory = (root, f, t, answer) => { asks++; h(root, f, t, answer); };
            int later = start; while (later < n && wall[later] < wall[start] + 130000) later++;
            ChartBridgeOrders.EngBuildingForHarness = root =>
            {
                if (asksDuring >= 0 || later >= n) return;
                int a0 = asks;
                now = wall[later];   // a live trade over 2 minutes later comes while this answer is built off the lock
                ChartBridgeOrders.NoteLast("MNQ", px[later], wall[later] / 1000.0, vol[later]);
                asksDuring = asks - a0;
            };
            try
            {
                now = wall[start];
                ChartBridgeOrders.NoteLast("MNQ", px[start], wall[start] / 1000.0, vol[start]);
            }
            finally { ChartBridgeOrders.EngBuildingForHarness = null; ChartBridgeOrders.EngHistory = null; }
            Check(asks == 1 && asksDuring == 0, "pieces 4 (the reviewer's last check): a live trade due to ask again while an answer is built off the lock asks nothing (asks " + asks + ", during the build " + asksDuring + ")");
        });
        Part("0.7.0 pieces 4 (the review, S3): ChartBridge started before 18:00 holds the session's bars from its first trade, and says so in a new welcome", () =>
        {
            fresh();
            long now = wall[0];
            NinjaTrader.Core.GeneralOptionsClass.Zone = ChartBridgeTime.Eastern;
            ChartBridgeServer.ClockForHarness = () => new DateTime(1970, 1, 1).AddMilliseconds(now);
            ChartBridgeOrders.StrategyClock = () => now;
            ChartBridgeOrders.RunStartEtForHarness = () => wall[0] / 1000.0 - 600;
            ChartBridgeOrders.EngHistory = (root, f, t, answer) => answer(null, "not asked here");
            int w0;
            lock (agentOut) w0 = agentOut.Count(x => x.StartsWith("{\"type\":\"welcome\""));
            ChartBridgeOrders.NoteLast("MNQ", px[0], wall[0] / 1000.0, vol[0]);
            List<string> after;
            lock (agentOut) after = agentOut.Where(x => x.StartsWith("{\"type\":\"welcome\"")).Skip(w0).ToList();
            Check(ChartBridgeOrders.EngSessionProven("MNQ", 1) && ChartBridgeOrders.EngRangeProven("MNQ"), "S3: started before 18:00, no drop: the first trade opens the session's bars");
            Check(after.Count >= 1 && after.Last().Contains("{\"root\":\"MNQ\",\"name\":\"MNQ 12-26\",\"tick\":0.25,\"pointValue\":2,\"rangeBars\":true,\"sessionBars\":true}"), "S3: a new welcome says rangeBars and sessionBars true: " + (after.Count > 0 ? after.Last() : "none"));
            // the review, R2: a feed drop since the run began (here before any trade of the root) and the first trade is no open
            fresh();
            ChartBridgeOrders.RunStartEtForHarness = () => wall[0] / 1000.0 - 600;
            ChartBridgeOrders.EngHistory = (root, f, t, answer) => answer(null, "not asked here");
            ChartBridgeOrders.BarTrailFeedDropped(null);
            ChartBridgeOrders.NoteLast("MNQ", px[0], wall[0] / 1000.0, vol[0]);
            Check(!ChartBridgeOrders.EngSessionProven("MNQ", 1), "R2: a feed drop since the run began: the first trade does not open the session's bars");
            fresh();
            ChartBridgeOrders.RunStartEtForHarness = () => wall[0] / 1000.0 - 600;
            ChartBridgeOrders.EngHistory = (root, f, t, answer) => answer(null, "not asked here");
            int late = 0; while (late < n && wall[late] < wall[0] + 10000) late++;
            now = wall[late];
            ChartBridgeOrders.NoteLast("MNQ", px[late], wall[late] / 1000.0, vol[late]);
            Check(!ChartBridgeOrders.EngSessionProven("MNQ", 1), "R2: a first trade 10 s after 18:00 is no open (5 s at most)");
            ChartBridgeOrders.EngHistory = null;
        });
        Part("0.7.0 pieces 4: the first target at the nearest level placed at a fill (the review, T1)", () =>
        {
            foreach (string[] c in rows.Where(r => r[0] == "pickfill"))
            {
                fresh();
                int fill = int.Parse(c[2], CultureInfo.InvariantCulture);
                bool buy = c[3] == "1", thirds = c[1].StartsWith("thirds");
                double fillP = Dn(c[4]), risk = Math.Max(Math.Abs(fillP - Dn(c[5])), 0.25);
                Func<double, int> rt = r => (int)Math.Ceiling(r * risk / 0.25 - 1e-9);
                string more = ",\"t1\":" + rt(1.5) + ",\"t1Qty\":1,\"t1MinR\":0.5,\"t1CapR\":1.5,\"t1Prior\":\"" + string.Join(";", prior.Select(x => x.ToString("R", CultureInfo.InvariantCulture))) + "\",\"firstBe\":true" +
                              (thirds ? ",\"t2\":" + rt(2) + ",\"t2Qty\":1,\"t2R\":2,\"t3\":" + rt(3) + ",\"t3R\":3" : ",\"t2\":" + rt(2) + ",\"t2R\":2");
                double placed = double.NaN;
                run(fill, fill + 2, trailStrat(buy ? "buy" : "sell", c[4], c[5], more), thirds ? 3 : 2, fillP, null, (j, e) => { Order k1 = LegOf(sime, e, "target", 1); if (k1 != null) placed = k1.LimitPrice; }, 1);
                Check(Near(placed, Dn(c[7])), "pieces 4: " + c[1] + ": the first target placed at the nearest level the engine picks: " + placed + ", want " + c[7]);
                Settle(sime);
            }
            ChartBridgeOrders.StrategyInline = false;
        });
        PiecesFive(wall, px, vol, n, prior, run, fresh);   // 0.9.2: three more of the engine's exits, on the same tape
    }

    // 0.9.2 (Anthony 2026-12-18, "Teach ChartBridge exits"): three more of the engine's exits run by ChartBridge, the whole target at
    // the nearest level (targetLevels, targetSession, targetMinR, targetCapR), the middle band target (bandMidMinutes) and the EMA
    // trail (emaTrailMinutes, emaTrailLength). The engine's rules are ported here a second time, on their own, from Bot-Lab's
    // teststudio (barindicators.py: the session's time bars, chart-engine's EMA and Bollinger middle, read at the last bar ended by
    // a trade; leveltarget.py _pick; engine.py _tick_away, _trail_first, _trail and _target_price's band_mid), and ChartBridge's
    // answers are checked against them on the engine cases' tape and on a made-up session, through the real order path.
    static Action piecesFiveRestart;
    sealed class RefBarsT { public List<long> Ends = new List<long>(); public List<double> Closes = new List<double>(); public int[] BarOf; }
    // teststudio/germanicus.py bars: a bar per clock span of the given minutes holding trades (start inclusive), stamped with its end,
    // its close the last trade in it
    static RefBarsT RefBars(long[] wall, double[] px, int n, int minutes)
    {
        long span = minutes * 60000L, kPrev = long.MinValue;
        RefBarsT r = new RefBarsT { BarOf = new int[n] };
        for (int j = 0; j < n; j++)
        {
            long k = wall[j] / span;
            if (k != kPrev) { r.Ends.Add((k + 1) * span); r.Closes.Add(px[j]); kPrev = k; }
            else r.Closes[r.Closes.Count - 1] = px[j];
            r.BarOf[j] = r.Ends.Count - 1;
        }
        return r;
    }
    // teststudio/movinglevels.py _ema_series (NaN for None)
    static double[] RefEma(List<double> c, int len)
    {
        double[] o = new double[c.Count];
        double prev = double.NaN;
        for (int i = 0; i < c.Count; i++)
        {
            double v;
            if (i < len - 1) v = double.NaN;
            else if (i == len - 1 || double.IsNaN(prev)) { double s = 0; for (int j = i - len + 1; j <= i; j++) s += c[j]; v = s / len; }
            else v = prev + (c[i] - prev) * (2.0 / (len + 1));
            o[i] = v; prev = v;
        }
        return o;
    }
    // teststudio/barindicators.py _bands_series, the middle of 20 (NaN before bar 19)
    static double RefMid(List<double> c, int i) { if (i < 19) return double.NaN; double s = 0; for (int j = i - 19; j <= i; j++) s += c[j]; return s / 20; }
    // _last_ended: the last bar whose end stamp is at or before w (-1: none)
    static int RefLast(List<long> ends, long w) { int lo = 0, hi = ends.Count; while (lo < hi) { int m = (lo + hi) / 2; if (ends[m] <= w) lo = m + 1; else hi = m; } return lo - 1; }
    static double RefAway(double x, int sg) { double q = x / 0.25; return (sg > 0 ? Math.Floor(q + 1e-9) : Math.Ceiling(q - 1e-9)) * 0.25; }
    static double RefRoundTo(double p) { return Math.Floor(p / 0.25 + 0.5) * 0.25; }
    // engine.py _trail_first
    static double RefTrailFirst(double entry, int sg, double ema) { double least = entry - sg * 8 * 0.25; if (double.IsNaN(ema)) return least; double at = RefAway(ema, sg); return sg > 0 ? Math.Min(at, least) : Math.Max(at, least); }
    // engine.py _target_price, band_mid, on the band level rounded a half up (barindicators.band_series)
    static double RefBand(double entry, int sg, double mid) { if (double.IsNaN(mid)) return double.NaN; double m = RefRoundTo(mid); return sg * (m - entry) >= 0.25 - 1e-9 ? m : double.NaN; }
    // leveltarget.py _pick; the cap the tick beyond (ChartBridge's targetR rule, which a trade reaches exactly when it reaches the cap)
    static double RefPick(double entry, int sg, double r, IEnumerable<double> known, double minR, double capR)
    {
        const double eps = 1e-9;
        double cap = entry + sg * capR * r, bestLv = double.NaN, bestLt = double.NaN;
        foreach (double lv in known)
        {
            double lt;
            if (sg > 0) { if (!(lv > entry + eps)) continue; lt = Math.Floor((lv - 0.5) / 0.25 + eps) * 0.25; if (!(lt > entry + 0.25 + eps) || lt - entry < minR * r - eps) continue; }
            else { if (!(lv < entry - eps)) continue; lt = Math.Ceiling((lv + 0.5) / 0.25 - eps) * 0.25; if (!(lt < entry - 0.25 - eps) || entry - lt < minR * r - eps) continue; }
            if (double.IsNaN(bestLv) || sg * (lv - bestLv) < 0) { bestLv = lv; bestLt = lt; }
        }
        if (!double.IsNaN(bestLt) && sg * (bestLt - cap) < -eps) return bestLt;
        return entry + sg * Math.Max(1, Math.Ceiling(capR * r / 0.25 - 1e-9)) * 0.25;
    }
    // ChartBridge's EMA trail as it runs it live (the engine's _trail at each bar's completion, then ChartBridge's own send rules:
    // 500 ms between moves, never at or through the last trade): "j:price" per stop move; loose and close count the bars whose EMA
    // was not the trade's way from the stop, and those whose EMA was but not strictly on the stop's side of the bar's close.
    static List<string> ModelEma(long[] wall, double[] px, int fill, int end, int sg, RefBarsT b, double[] ema, double first, out int loose, out int close, int sendFrom = 0)   // sendFrom: no move before that trade (the review: legs placed late)
    {
        List<string> got = new List<string>();
        double stop = first, want = 0;
        long lastMove = 0;
        loose = close = 0;
        for (int j = fill + 1; j < end; j++)
        {
            int k = b.BarOf[j - 1];
            if (b.BarOf[j] != k && b.Ends[k] > wall[fill] && !double.IsNaN(ema[k]))
            {
                double at = RefAway(ema[k], sg);
                bool tighter = sg * (at - stop) > 1e-9, beyond = sg * (b.Closes[k] - at) > 1e-9;
                if (!tighter) loose++; else if (!beyond) close++;
                if (tighter && beyond && (want == 0 || sg * (at - want) > 1e-9)) want = at;
            }
            if (j >= sendFrom && want != 0 && sg * (want - stop) > 1e-9 && wall[j] - lastMove >= 500 && (sg > 0 ? want < px[j] - 1e-9 : want > px[j] + 1e-9))
            {
                got.Add(j + ":" + want.ToString("0.##", CultureInfo.InvariantCulture));
                stop = want; lastMove = wall[j];
            }
        }
        return got;
    }

    static void PiecesFive(long[] wall, double[] px, long[] vol, int n, double[] prior, Func<int, int, string, int, double, Func<int, bool>, Action<int, Order>, int, List<string>> run, Action freshPlain)
    {
        Action fresh = () => { freshPlain(); P(RulesWith(",\"noTarget\":true")); };   // an EMA trail has no target: the trader's No target rule on
        RefBarsT b1 = RefBars(wall, px, n, 1), b5 = RefBars(wall, px, n, 5);
        Part("0.9.2: the session's 1 and 5 minute closes, each EMA and the middle band at the last bar ended by a trade, as Bot-Lab's engine", () =>
        {
            ChartBridgeOrders.EngBars b = new ChartBridgeOrders.EngBars();
            b.SessionOpen(1);
            int bad = 0, seen = 0, known = 0;
            int[] lens = { 2, 9, 20, 50, 200 };
            Dictionary<int, double[]> e1 = lens.ToDictionary(x => x, x => RefEma(b1.Closes, x)), e5 = lens.ToDictionary(x => x, x => RefEma(b5.Closes, x));
            for (int j = 0; j < n; j++)
            {
                bool sample = j % 37 == 5;
                // before the trade goes in (the bar still forming here may have ended: ChartBridgeOrders.EngAtr.ClosesEndedBy) and after it
                for (int pass = 0; pass < 2; pass++)
                {
                    if (pass == 1) { bool d1, d5; b.Trade(1, wall[j] / 1000.0, px[j], vol[j], out d1, out d5); if (d1 || d5) foreach (int L in lens) foreach (bool five in new[] { false, true }) {
                        if (five ? !d5 : !d1) continue;
                        ChartBridgeOrders.EngAtr a = five ? b.Atr5 : b.Atr1;
                        RefBarsT rb = five ? b5 : b1;
                        int k = rb.BarOf[j] - 1;
                        double want = (five ? e5 : e1)[L][k], got = a.DoneEma(L);
                        seen++;
                        if (!(double.IsNaN(want) ? double.IsNaN(got) : Near(got, want) && got == want)) bad++;
                    } }
                    if (!sample) continue;
                    foreach (bool five in new[] { false, true })
                    {
                        RefBarsT rb = five ? b5 : b1;
                        List<double> cl = (five ? b.Atr5 : b.Atr1).ClosesEndedBy(wall[j]);
                        int k = RefLast(rb.Ends, wall[j]);
                        if (cl.Count != k + 1) { bad++; continue; }
                        double mid = ChartBridgeOrders.EngAtr.MidOf(cl, 20), wm = k < 0 ? double.NaN : RefMid(rb.Closes, k);
                        seen++;
                        if (!(double.IsNaN(wm) ? double.IsNaN(mid) : mid == wm)) bad++;
                        foreach (int L in lens)
                        {
                            double got = ChartBridgeOrders.EngAtr.EmaOf(cl, cl.Count, L), want = k < 0 ? double.NaN : (five ? e5 : e1)[L][k];
                            seen++;
                            if (!double.IsNaN(want)) known++;
                            if (!(double.IsNaN(want) ? double.IsNaN(got) : got == want)) bad++;
                        }
                    }
                }
            }
            Check(bad == 0 && seen > 5000 && known > 1000, "0.9.2: every EMA (2, 9, 20, 50, 200) and middle band of the session's 1 and 5 minute bars, at each completed bar and at sample trades before and after the trade goes in, is the engine's to the last bit: " + bad + " wrong of " + seen);
            ChartBridgeOrders.EngAtr c = b.Atr1.Clone();
            bool d1x, d5x;
            int cnt = c.ClosesEndedBy(long.MaxValue).Count;
            b.Trade(1, (wall[n - 1] + 120000) / 1000.0, px[n - 1], 1, out d1x, out d5x);
            Check(c.ClosesEndedBy(long.MaxValue).Count == cnt && b.Atr1.ClosesEndedBy(long.MaxValue).Count == cnt + 1, "0.9.2: a copy of the bars (the rebuild's catch-up) keeps its own closes");
            b.SessionOpen(2);
            Check(b.Atr1.ClosesEndedBy(long.MaxValue).Count == 0 && double.IsNaN(b.Atr1.DoneEma(2)), "0.9.2: the session's open starts every EMA afresh (the engine holds one session)");
        });
        Part("0.9.2: the EMA trail's first stop, the middle band target and the whole target at the nearest level, case by case", () =>
        {
            Func<double, double, bool> same = (a, x) => double.IsNaN(a) ? double.IsNaN(x) : !double.IsNaN(x) && Math.Abs(a - x) < 1e-9;
            // the EMA trail's first stop (engine.py _trail_first)
            Check(same(ChartBridgeOrders.EmaFirstStop(20000, true, 19990.1, 0.25), 19990), "EMA trail: a long's EMA 39 ticks under: the stop at the EMA, to the tick under it");
            Check(same(ChartBridgeOrders.EmaFirstStop(20000, false, 20010.1, 0.25), 20010.25), "EMA trail: a short's EMA over: the stop at the EMA, to the tick over it");
            Check(same(ChartBridgeOrders.EmaFirstStop(20000, true, 19999, 0.25), 19998) && same(ChartBridgeOrders.EmaFirstStop(20000, false, 20001, 0.25), 20002), "EMA trail: the 8 tick floor: an EMA nearer than 8 ticks gives the stop 8 ticks from the fill");
            Check(same(ChartBridgeOrders.EmaFirstStop(20000, true, 19998.1, 0.25), 19998) && same(ChartBridgeOrders.EmaFirstStop(20000, true, 19997.9, 0.25), 19997.75), "EMA trail: an EMA just inside the floor rounds to it; just beyond, the EMA's own tick");
            Check(same(ChartBridgeOrders.EmaFirstStop(20000, true, 20003, 0.25), 19998) && same(ChartBridgeOrders.EmaFirstStop(20000, false, 19997, 0.25), 20002), "EMA trail: an EMA on the wrong side gives exactly 8 ticks");
            Check(same(ChartBridgeOrders.EmaFirstStop(20000, true, double.NaN, 0.25), 19998) && same(ChartBridgeOrders.EmaFirstStop(20000, false, double.NaN, 0.25), 20002), "EMA trail: an EMA not known yet gives exactly 8 ticks");
            Check(same(ChartBridgeOrders.TickAway(19990.25 - 1e-12, true, 0.25), 19990.25) && same(ChartBridgeOrders.TickAway(19990.25 + 1e-12, false, 0.25), 19990.25), "EMA trail: a hair off a tick is that tick (engine.py's EPS)");
            // the middle band target (engine.py _target_price, band_mid)
            Check(same(ChartBridgeOrders.BandTarget(20000, true, 20000.2, 0.25), 20000.25), "band: a long's middle a tick over the fill (20000.2 a half up to 20000.25): the target there");
            Check(same(ChartBridgeOrders.BandTarget(20000, true, 20000.1, 0.25), double.NaN), "band: a long's middle not a tick over the fill (20000.1 to 20000): no target");
            Check(same(ChartBridgeOrders.BandTarget(20000, true, 20000.125, 0.25), 20000.25), "band: half a tick rounds up (botlab/levels.py round_to)");
            Check(same(ChartBridgeOrders.BandTarget(20000, false, 19999.75, 0.25), 19999.75) && same(ChartBridgeOrders.BandTarget(20000, false, 19999.875, 0.25), double.NaN), "band: a short's middle a tick under: the target; 19999.875 rounds up to 20000: no target");
            Check(same(ChartBridgeOrders.BandTarget(20000, true, 19990, 0.25), double.NaN) && same(ChartBridgeOrders.BandTarget(20000, false, 20010, 0.25), double.NaN), "band: the middle on the wrong side: no target");
            Check(same(ChartBridgeOrders.BandTarget(20000, true, double.NaN, 0.25), double.NaN), "band: the middle not known yet (fewer than 20 bars): no target");
            // the whole target at the nearest level (leveltarget.py _pick); R 2 points (8 ticks)
            Func<double[], double, double, bool, double> pick = (lv, minR, capR, buy) => ChartBridgeOrders.PickFirst(20000, buy, 2, lv, minR, capR, 0.25);
            Check(pick(new double[0], 0, 2, true) == 20004 && pick(new double[0], 0, 1.3, true) == 20002.75, "level target: no level known: the cap (2R; 1.3R to the tick beyond)");
            Check(pick(new[] { 19990.0, 19995 }, 0, 2, true) == 20004, "level target: levels on the wrong side are not candidates: the cap");
            Check(pick(new[] { 20003.0, 20002.0 }, 0, 2, true) == 20001.5 && pick(new[] { 19997.0, 19998.0 }, 0, 2, false) == 19998.5, "level target: two levels: the nearest wins, 2 ticks in front of it");
            Check(pick(new[] { 20002.0, 20003.5 }, 1, 2, true) == 20003 && pick(new[] { 20002.0, 20003.5 }, 0.5, 2, true) == 20001.5, "level target: min R not met (the nearer one's target 1.5 points out, under 1R of 2 points): the next one; at 0.5R the nearer");
            Check(pick(new[] { 20000.75 }, 0, 2, true) == 20004, "level target: a level whose target is not more than 1 tick beyond the fill: the cap");
            Check(pick(new[] { 20005.0 }, 0, 2, true) == 20004, "level target: a level beyond the cap: the cap");
            Check(RefPick(20000, 1, 2, new[] { 20003.0, 20002.0 }, 0, 2) == 20001.5 && RefPick(20000, 1, 2, new double[0], 0, 1.3) == 20002.75, "level target: the port of the engine's pick agrees");
            ChartBridgeOrders.EngProfile pf = new ChartBridgeOrders.EngProfile();
            pf.SessionOpen();
            double t0 = 1772388000;
            pf.Trade(t0 + 3600, 20010, 1, 0.25); pf.Trade(t0 + 7200, 19990, 1, 0.25);   // the overnight: 20010 and 19990
            pf.Trade(t0 + 56000, 20000, 3, 0.25);                                          // 09:33: regular hours
            double rth = t0 + 56000 + 10;
            Func<ICollection<string>, string> kn = only => string.Join(";", pf.Known(rth, new[] { 20020.0 }, 0.25, only).OrderBy(x => x).Select(x => x.ToString("0.##", CultureInfo.InvariantCulture)));
            Check(kn(null) == "19990;20000;20000;20010;20020" && kn(new string[0]) == "20020" && kn(new[] { "ONH" }) == "20010;20020" && kn(new[] { "ONL", "dPOC" }) == "19990;20000;20020",
                  "level target: targetSession: left out all six (here ONH, ONL, the VWAP and the developing POC), \"\" none, or the named ones only: " + kn(null) + " | " + kn(new string[0]) + " | " + kn(new[] { "ONH" }) + " | " + kn(new[] { "ONL", "dPOC" }));
        });
        long w0 = wall[0];
        Func<double, string> P2 = x => x.ToString("0.##", CultureInfo.InvariantCulture);
        Part("0.9.2: the EMA trail through the order path: its first stop at the fill, then each bar's EMA, never loosened, never through the bar's close, 500 ms between moves", () =>
        {
            // fills: the ATR trail's own cases, and three found on the tape: the EMA nearer than 8 ticks, on the wrong side, not known yet
            List<int[]> cases = new List<int[]>();   // {fill, sg, minutes, length, end}
            foreach (int f in new[] { 3904, 13592, 19331 }) foreach (int sg in new[] { 1, -1 }) cases.Add(new[] { f, sg, 1, 9, Math.Min(n, f + 2500) });
            cases.Add(new[] { 13592, 1, 5, 9, Math.Min(n, 13592 + 6000) }); cases.Add(new[] { 3904, -1, 5, 20, Math.Min(n, 3904 + 6000) }); cases.Add(new[] { 19331, 1, 1, 50, Math.Min(n, 19331 + 4000) });
            double[] e19 = RefEma(b1.Closes, 9);
            int floorAt = -1, wrongAt = -1;
            for (int j = 2000; j < n - 600 && (floorAt < 0 || wrongAt < 0); j += 7)
            {
                int k = RefLast(b1.Ends, wall[j]);
                if (k < 0 || double.IsNaN(e19[k])) continue;
                double d = px[j] - RefAway(e19[k], 1);
                if (floorAt < 0 && d > 0 && d < 2) floorAt = j;          // a long's EMA under the fill, nearer than 8 ticks
                if (wrongAt < 0 && d < -0.5) wrongAt = j;               // a long's EMA over the fill
            }
            Check(floorAt > 0 && wrongAt > 0, "EMA trail: the tape has a fill with the EMA inside 8 ticks (" + floorAt + ") and one with it on the wrong side (" + wrongAt + ")");
            if (floorAt > 0) cases.Add(new[] { floorAt, 1, 1, 9, floorAt + 600 });
            if (wrongAt > 0) cases.Add(new[] { wrongAt, 1, 1, 9, wrongAt + 600 });
            cases.Add(new[] { 300, 1, 5, 200, 2000 });   // the 200 EMA of 5 minute bars is not known until the session's 200th bar
            int loose = 0, close = 0, movesAll = 0;
            foreach (int[] c in cases)
            {
                fresh();
                int fill = c[0], sg = c[1], mins = c[2], len = c[3], end = c[4];
                RefBarsT rb = mins == 5 ? b5 : b1;
                double[] ema = RefEma(rb.Closes, len);
                int k0 = RefLast(rb.Ends, wall[fill]);
                double eAt = k0 < 0 ? double.NaN : ema[k0], first = RefTrailFirst(px[fill], sg, eAt);
                int lo, cl;
                List<string> want = ModelEma(wall, px, fill, end, sg, rb, ema, first, out lo, out cl);
                loose += lo; close += cl; movesAll += want.Count;
                double placedStop = double.NaN;
                string strat = (sg > 0 ? "buy" : "sell") + " \"name\":\"agent manrae\",\"stop\":8,\"emaTrail\":" + mins + ",\"emaLength\":" + len;
                List<string> got = run(fill, end, strat, 1, px[fill], j =>
                {
                    if (j == fill + 1) { Order e = sime.Orders.Last(o => ChartBridgeAgents.IsEntryName(o.Name)); Order s = LegOf(sime, e, "stop", 1); if (s != null) placedStop = s.StopPrice; Check(LegOf(sime, e, "target", 1) == null, "EMA trail: no target leg"); }
                    return true;
                }, null, 1);
                string what = "EMA trail " + (sg > 0 ? "long" : "short") + " at trade " + fill + " (" + len + " EMA of " + mins + " minute bars)";
                Check(Math.Abs(placedStop - first) < 1e-9, what + ": the first stop at the fill is the engine's (" + P2(first) + (double.IsNaN(eAt) ? ", the EMA not known yet" : ", the EMA " + eAt.ToString("0.####", CultureInfo.InvariantCulture)) + "): " + P2(placedStop));
                Check(string.Join(";", got) == string.Join(";", want), what + ": every stop move at the bar's completion and the engine's price: got " + string.Join(";", got) + ", want " + string.Join(";", want));
                if (fill == floorAt) Check(Math.Abs(first - (px[fill] - 2)) < 1e-9, "EMA trail: the 8 tick floor: the EMA inside 8 ticks of a long's fill gives the stop 8 ticks under it");
                if (fill == wrongAt) Check(Math.Abs(first - (px[fill] - 2)) < 1e-9, "EMA trail: an EMA over a long's fill (the wrong side) gives the stop 8 ticks under it");
                if (len == 200) Check(double.IsNaN(eAt) && Math.Abs(first - (px[fill] - 2)) < 1e-9 && got.Count == 0, "EMA trail: the EMA not known yet: the stop 8 ticks from the fill, and no move while it is not known");
                Settle(sime);
            }
            Check(movesAll > 20 && loose > 20 && close > 0, "EMA trail: the cases move the stop (" + movesAll + " moves), meet bars whose EMA would loosen it (" + loose + ", never sent) and bars whose EMA is not strictly on the stop's side of their close (" + close + ", never sent)");
            ChartBridgeOrders.StrategyInline = false;
        });
        Part("0.9.2: the middle band target through the order path: at the fill, the middle of the last bar ended by its trade a half up; none when not a tick beyond or not known, said once", () =>
        {
            // a fill with the middle more than a tick beyond, one with it less than a tick beyond, one before 20 bars, each side, 1 and 5 minutes
            List<int[]> cases = new List<int[]>();   // {fill, sg, minutes}
            foreach (int mins in new[] { 1, 5 })
            {
                RefBarsT rb = mins == 5 ? b5 : b1;
                int beyond = -1, near = -1;
                for (int j = 3000; j < n - 50 && (beyond < 0 || near < 0); j += 11)
                {
                    int k = RefLast(rb.Ends, wall[j]);
                    double mid = k < 0 ? double.NaN : RefMid(rb.Closes, k);
                    if (double.IsNaN(mid)) continue;
                    double t = RefBand(px[j], 1, mid);
                    if (beyond < 0 && !double.IsNaN(t) && t - px[j] >= 1) beyond = j;
                    if (near < 0 && double.IsNaN(t) && RefRoundTo(mid) > px[j] - 1e-9) near = j;   // over the fill, but not a tick
                }
                Check(beyond > 0 && near > 0, "band " + mins + ": the tape has both kinds of fill (" + beyond + ", " + near + ")");
                cases.Add(new[] { beyond, 1, mins }); cases.Add(new[] { beyond, -1, mins }); cases.Add(new[] { near, 1, mins }); cases.Add(new[] { 40, 1, mins });
            }
            foreach (int[] c in cases)
            {
                fresh();
                int fill = c[0], sg = c[1], mins = c[2];
                RefBarsT rb = mins == 5 ? b5 : b1;
                int k = RefLast(rb.Ends, wall[fill]);
                double mid = k < 0 ? double.NaN : RefMid(rb.Closes, k), want = RefBand(px[fill], sg, mid);
                double got = double.NaN; bool stopLeg = false;
                int said0 = LogLines("with no target");
                string strat = (sg > 0 ? "buy" : "sell") + " \"name\":\"agent manrae\",\"stop\":20,\"t1\":40,\"t1Share\":100,\"t1Band\":" + mins;
                run(fill, fill + 2, strat, 1, px[fill], null, (j, e) => { if (j != fill + 1) return; Order t = LegOf(sime, e, "target", 1); if (t != null) got = t.LimitPrice; stopLeg = LegOf(sime, e, "stop", 1) != null; }, 1);
                string what = "band " + mins + " minute " + (sg > 0 ? "long" : "short") + " at trade " + fill + " (the middle " + (double.IsNaN(mid) ? "not known" : mid.ToString("0.####", CultureInfo.InvariantCulture)) + ")";
                Check(stopLeg && (double.IsNaN(want) ? double.IsNaN(got) : Math.Abs(got - want) < 1e-9), what + ": the target the engine places (" + (double.IsNaN(want) ? "none" : P2(want)) + "): " + (double.IsNaN(got) ? "none" : P2(got)) + ", its stop placed");
                Check(double.IsNaN(want) == (LogLines("with no target") == said0 + 1), what + ": a fill with no target is said once in the Output window, else nothing");
                Settle(sime);
            }
            ChartBridgeOrders.StrategyInline = false;
        });
        Part("0.9.2: the whole target at the nearest level through the order path: the prior day's levels, the session's own as targetSession names them, the cap", () =>
        {
            // the session's own levels at a fill after 10:30 (the overnight and the initial balance known), worked out here from the
            // tape (botlab/levels.py known_at)
            Func<int, Dictionary<string, double>> levelsAt = upto => {
            double onH = double.MinValue, onL = double.MaxValue, ibH = double.MinValue, ibL = double.MaxValue, pv = 0, vv = 0;
            Dictionary<long, long> rows = new Dictionary<long, long>();
            for (int j = 0; j <= upto; j++)
            {
                long tod = (wall[j] / 1000) % 86400;
                pv += px[j] * vol[j]; vv += vol[j];
                if (tod >= 64800 || tod < 34200) { onH = Math.Max(onH, px[j]); onL = Math.Min(onL, px[j]); }
                else if (tod < 37800) { ibH = Math.Max(ibH, px[j]); ibL = Math.Min(ibL, px[j]); }
                if (vol[j] > 0 && tod >= 34200 && tod < 57600) { long r = (long)Math.Floor(px[j] / 0.25 + 0.5), x; rows.TryGetValue(r, out x); rows[r] = x + vol[j]; }
            }
            long rlo = rows.Keys.Min(), rhi = rows.Keys.Max(), mx = rows.Values.Max();
            double poc = rows.Where(x => x.Value == mx).Select(x => x.Key).OrderBy(q => Math.Abs(2 * q - (rlo + rhi))).ThenBy(q => q).First() * 0.25;
            return new Dictionary<string, double> { { "ONH", onH }, { "ONL", onL }, { "IBH", ibH }, { "IBL", ibL }, { "VWAP", pv / vv }, { "dPOC", poc } }; };
            string priorT = string.Join(";", prior.Select(x => x.ToString("R", CultureInfo.InvariantCulture)));
            // {fill, side, the prior day's levels, targetSession (null: left out), minR, capR}; R 6 points (24 ticks). Every level is
            // over the price there (the session fell after 10:30): a short's are all on the wrong side
            string p0 = prior[0].ToString("R", CultureInfo.InvariantCulture), p1 = prior[1].ToString("R", CultureInfo.InvariantCulture);
            object[][] cases = {
                new object[] { 30001, 1, priorT, null, 0.0, 8.0 }, new object[] { 30001, 1, priorT, null, 5.0, 10.0 }, new object[] { 30001, -1, priorT, null, 0.0, 2.0 }, new object[] { 28000, 1, priorT, null, 0.0, 3.0 },
                new object[] { 28000, 1, priorT, null, 1.0, 3.0 }, new object[] { 28000, 1, priorT, null, 1.0, 2.0 },
                new object[] { 30001, 1, "", "ONH", 0.0, 20.0 }, new object[] { 30001, 1, "", "IBH", 0.0, 20.0 }, new object[] { 30001, -1, "", "ONL", 0.0, 2.0 }, new object[] { 30001, 1, "", "IBL", 0.0, 20.0 },
                new object[] { 30001, 1, p0, "", 0.0, 20.0 }, new object[] { 30001, 1, p1, "", 0.0, 3.0 }, new object[] { 30001, 1, "", "", 0.0, 1.3 }, new object[] { 30001, 1, "", "VWAP;dPOC", 0.0, 20.0 },
            };
            int capped = 0, levelled = 0;
            foreach (object[] c in cases)
            {
                fresh();
                int fill = (int)c[0], sg = (int)c[1];
                string lv = (string)c[2], ses = (string)c[3];
                double minR = (double)c[4], capR = (double)c[5], stopTicks = 24, r = stopTicks * 0.25;
                Dictionary<string, double> sess = levelsAt(fill);
                List<double> known = lv.Length == 0 ? new List<double>() : lv.Split(';').Select(Dn).ToList();
                foreach (KeyValuePair<string, double> s in sess) if (ses == null || ses.Split(';').Contains(s.Key)) known.Add(s.Value);
                double want = RefPick(px[fill], sg, r, known, minR, capR), got = double.NaN;
                if (Math.Abs(want - (px[fill] + sg * Math.Ceiling(capR * r / 0.25 - 1e-9) * 0.25)) < 1e-9) capped++; else levelled++;
                string strat = (sg > 0 ? "buy" : "sell") + " \"name\":\"agent manrae\",\"stop\":24,\"t1\":40,\"t1Share\":100,\"t1MinR\":" + minR.ToString("R", CultureInfo.InvariantCulture) + ",\"t1CapR\":" + capR.ToString("R", CultureInfo.InvariantCulture) +
                               ",\"t1Prior\":\"" + lv + "\"" + (ses == null ? "" : ",\"t1Session\":\"" + ses + "\"");
                run(fill, fill + 2, strat, 1, px[fill], null, (j, e) => { if (j != fill + 1) return; Order t = LegOf(sime, e, "target", 1); if (t != null) got = t.LimitPrice; }, 1);
                Check(Math.Abs(got - want) < 1e-9, "level target " + (sg > 0 ? "long" : "short") + " (prior \"" + lv + "\", targetSession " + (ses == null ? "left out" : "\"" + ses + "\"") + ", min " + minR + "R, cap " + capR + "R): the engine's target " + P2(want) + ": " + P2(got));
                Settle(sime);
            }
            Check(capped >= 4 && levelled >= 6, "level target: the cases meet the cap (" + capped + ") and a level (" + levelled + ")");
            ChartBridgeOrders.StrategyInline = false;
        });
        Part("0.9.2: the order path refuses each new field wrong by itself, in one plain sentence", () =>
        {
            fresh();
            int calls = sime.Calls.Count;
            Action<string, string, string> refused = (strat, has, what) =>
            {
                Order none;
                string why = ChartBridgeOrders.PlaceAgentEntry("manrae", "{\"type\":\"order\",\"account\":\"SIM-E\",\"root\":\"MNQ\",\"side\":\"buy\",\"kind\":\"limit\",\"qty\":1,\"price\":24999,\"strategy\":{\"name\":\"x\",\"stop\":8" + strat + "}}", out none);
                Check(why != null && why.Contains(has) && none == null && sime.Calls.Count == calls, "0.9.2 order path: " + what + ": " + why);
            };
            refused(",\"t1\":16,\"t1Share\":100,\"t1Session\":\"ONH\"", "t1Session needs t1MinR, t1CapR and t1Prior", "t1Session alone");
            refused(",\"t1\":16,\"t1Share\":100,\"t1MinR\":0,\"t1CapR\":2,\"t1Prior\":\"\",\"t1Session\":\"ONX\"", "t1Session must be names joined by ;", "a session level not named right");
            refused(",\"t1\":16,\"t1Share\":100,\"t1MinR\":0,\"t1CapR\":2,\"t1Prior\":\"\",\"t1R\":1,\"stopAt\":24990", "t1R and t1MinR are refused together", "the nearest level with t1R");
            refused(",\"t1\":16,\"t1Share\":50,\"t2\":20,\"t2Share\":50,\"t1MinR\":0,\"t1CapR\":2,\"t1Prior\":\"\"", "t1MinR and t1CapR need t1Prior, and firstBe", "the nearest level on two targets by share");
            refused(",\"t1\":16,\"t1Share\":100,\"t1Band\":2", "t1Band must be 1 or 5", "a band of 2 minute bars");
            refused(",\"t1\":16,\"t1Share\":50,\"t2\":20,\"t2Share\":50,\"t1Band\":1", "t1Band goes on one target alone", "the band on two targets");
            refused(",\"t1Band\":1", "t1Band goes on one target alone", "the band with no target");
            refused(",\"t1\":16,\"t1Share\":100,\"t1Band\":1,\"t1MinR\":0,\"t1CapR\":2,\"t1Prior\":\"\"", "t1Band is refused with t1R and t1MinR", "the band with the nearest level");
            refused(",\"emaTrail\":1", "emaTrail and emaLength go together", "the EMA trail without its length");
            refused(",\"emaTrail\":3,\"emaLength\":9", "emaTrail must be 1 or 5", "an EMA trail on 3 minute bars");
            refused(",\"emaTrail\":1,\"emaLength\":201", "emaLength must be a whole number of bars from 2 to 200", "an EMA of 201");
            refused(",\"emaTrail\":1,\"emaLength\":1", "emaLength must be a whole number of bars from 2 to 200", "an EMA of 1");
            refused(",\"emaTrail\":1,\"emaLength\":9,\"t1\":16,\"t1Share\":100", "emaTrail goes alone", "the EMA trail with a target");
            refused(",\"emaTrail\":1,\"emaLength\":9,\"beAfter\":8,\"bePlus\":0", "emaTrail goes alone", "the EMA trail with break-even");
            refused(",\"emaTrail\":1,\"emaLength\":9,\"stopAt\":24990", "emaTrail goes alone", "the EMA trail with a stop at a price");
            refused(",\"emaTrail\":1,\"emaLength\":9,\"atrTrail\":1,\"atrMult\":2", "emaTrail goes alone", "the EMA trail with the ATR trail");
            refused(",\"emaTrail\":1,\"emaLength\":9,\"barTrail\":2,\"barTrailOffset\":1", "emaTrail is refused with trailAfter or barTrail", "the EMA trail with the bar trail");
        });
        // a made-up session of 2026-10-09 (the agent harness's day), a trade every 15 s from 18:00 the evening before to 09:59:45, about
        // 25000: ChartBridge sees it from its open, so the session's bars and levels are its own; then plans through the agent channel
        DateTime ep = new DateTime(1970, 1, 1);
        double s0 = (new DateTime(2026, 10, 8, 18, 0, 0) - ep).TotalSeconds;
        int sn = (int)((new DateTime(2026, 10, 9, 9, 59, 45) - new DateTime(2026, 10, 8, 18, 0, 0)).TotalSeconds / 15) + 1;
        long[] sw = new long[sn]; double[] sp = new double[sn]; long[] sv = new long[sn];
        for (int i = 0; i < sn; i++)
        {
            sw[i] = (long)Math.Round((s0 + 0.5 + 15 * i) * 1000);
            sp[i] = 25000 + 0.25 * Math.Round(40 * Math.Sin(i / 37.0) + 12 * Math.Sin(i / 5.0) + (i > sn - 40 ? 0 : 0));
            sv[i] = 1 + i % 3;
        }
        sp[sn - 1] = 25000;
        Action session = () =>
        {
            Fresh();
            typeof(ChartBridgeOrders).GetMethod("ClearStrategies", PS).Invoke(null, null);
            ChartBridgeSwitches.Note("strategies", "on");
            ChartBridgeOrders.RunStartEtForHarness = () => double.PositiveInfinity;
            ChartBridgeOrders.NoteLast("MNQ", 25000, s0 - 7200, 1);   // the session before
            for (int i = 0; i < sn; i++) ChartBridgeOrders.NoteLast("MNQ", sp[i], sw[i] / 1000.0, sv[i]);
            Last2();
        };
        RefBarsT q1 = RefBars(sw, sp, sn, 1), q5 = RefBars(sw, sp, sn, 5);
        long lastW = sw[sn - 1];
        Part("0.9.2: the agent channel: each plan field placed as the strategy the order path runs, the legs at the fill the engine's", () =>
        {
            session();
            Check(ChartBridgeOrders.EngSessionProven("MNQ", 1) && ChartBridgeOrders.EngSessionProven("MNQ", 5), "0.9.2: the made-up session's bars and levels are ChartBridge's own");
            Func<string, int, Order> place = (extra, target) =>
            {
                session();
                if (target == 0) P(RulesWith(",\"noTarget\":true"));
                Order e = PlacedOn(sime, MxPlan(NewId(), 1, 8, target, extra));
                Check(e != null && Regex.IsMatch(e.Name ?? "", " mx$"), "0.9.2: placed as an agent Order Strategy entry: " + AgentReject() + (e != null ? " " + e.Name : ""));
                return e;
            };
            Func<Order, string> json = e =>
            {
                object m = typeof(ChartBridgeOrders).GetMethod("ManagedOf", PS).Invoke(null, new object[] { Tag(e) });
                object s = m == null ? null : m.GetType().GetField("S").GetValue(m);
                return s == null ? "" : (string)s.GetType().GetField("Json").GetValue(s);
            };
            // the whole target at the nearest level, E6: the prior day's five, every session level (left out); IB not known before 10:30
            double vw = 0, vv = 0, onH = double.MinValue, onL = double.MaxValue;
            for (int i = 0; i < sn; i++) { vw += sp[i] * sv[i]; vv += sv[i]; if ((sw[i] / 1000) % 86400 < 34200 || (sw[i] / 1000) % 86400 >= 64800) { onH = Math.Max(onH, sp[i]); onL = Math.Min(onL, sp[i]); } }
            Dictionary<long, long> rws = new Dictionary<long, long>();
            for (int i = 0; i < sn; i++) { long tod = (sw[i] / 1000) % 86400; if (tod >= 34200 && tod < 57600) { long r = (long)Math.Floor(sp[i] / 0.25 + 0.5), x; rws.TryGetValue(r, out x); rws[r] = x + sv[i]; } }
            long mxv = rws.Values.Max(), rlo = rws.Keys.Min(), rhi = rws.Keys.Max();
            double poc = rws.Where(x => x.Value == mxv).Select(x => x.Key).OrderBy(q => Math.Abs(2 * q - (rlo + rhi))).ThenBy(q => q).First() * 0.25;
            double[] pri = { 25003.5, 24990, 25012, 25001, 24996 };
            Order e1 = place(",\"targetLevels\":\"" + string.Join(";", pri.Select(x => x.ToString("R", CultureInfo.InvariantCulture))) + "\",\"targetMinR\":0,\"targetCapR\":2", 16);
            if (e1 != null)
            {
                Check(json(e1).Contains("\"t1\":16,\"t1Share\":100,\"t1MinR\":0,\"t1CapR\":2,\"t1Prior\":\"25003.5;24990;25012;25001;24996\"") && !json(e1).Contains("t1Session"), "E6: the strategy: one target with the nearest level, every session level: " + json(e1));
                Fill(e1, 1, 24999);
                Order t = LegOf(sime, e1, "target", 1);
                double want = RefPick(24999, 1, 2, pri.Concat(new[] { onH, onL, vw / vv, poc }), 0, 2);
                Check(t != null && Math.Abs(t.LimitPrice - want) < 1e-9, "E6: the target at the fill the engine's (" + P2(want) + "): " + (t != null ? P2(t.LimitPrice) : "none"));
                Settle(sime);
            }
            // a named level: a prior day's (targetSession ""), a session's (targetLevels "")
            Order e2 = place(",\"targetLevels\":\"25012\",\"targetSession\":\"\",\"targetMinR\":0,\"targetCapR\":3", 16);
            if (e2 != null)
            {
                Check(json(e2).Contains("\"t1Prior\":\"25012\",\"t1Session\":\"\""), "named: the prior day's level alone: " + json(e2));
                Fill(e2, 1, 24999);
                Order t = LegOf(sime, e2, "target", 1);
                Check(t != null && Math.Abs(t.LimitPrice - RefPick(24999, 1, 2, new[] { 25012.0 }, 0, 3)) < 1e-9, "named: the prior day's level: " + (t != null ? P2(t.LimitPrice) : "none"));
                Settle(sime);
            }
            Order e3 = place(",\"targetLevels\":\"\",\"targetSession\":\"ONH\",\"targetMinR\":0,\"targetCapR\":4", 16);
            if (e3 != null)
            {
                Fill(e3, 1, 24999);
                Order t = LegOf(sime, e3, "target", 1);
                Check(t != null && Math.Abs(t.LimitPrice - RefPick(24999, 1, 2, new[] { onH }, 0, 4)) < 1e-9, "named: the overnight high alone (" + P2(onH) + "): " + (t != null ? P2(t.LimitPrice) : "none"));
                Settle(sime);
            }
            // the middle band of 5 minute bars at the fill
            Order e4 = place(",\"bandMidMinutes\":5", 16);
            if (e4 != null)
            {
                Check(json(e4).Contains("\"t1\":16,\"t1Share\":100,\"t1Band\":5"), "band: the strategy: " + json(e4));
                Fill(e4, 1, 24999);
                int k = RefLast(q5.Ends, lastW);
                double want = RefBand(24999, 1, RefMid(q5.Closes, k));
                Order t = LegOf(sime, e4, "target", 1);
                Check(double.IsNaN(want) ? t == null : t != null && Math.Abs(t.LimitPrice - want) < 1e-9, "band: the target at the fill the engine's (" + (double.IsNaN(want) ? "none" : P2(want)) + "): " + (t != null ? P2(t.LimitPrice) : "none"));
                Settle(sime);
            }
            // the EMA trail, no target (the trader's No target rule on)
            Order e5 = place(",\"emaTrailMinutes\":5,\"emaTrailLength\":9", 0);
            if (e5 != null)
            {
                Check(json(e5).Contains("\"emaTrail\":5,\"emaLength\":9") && !json(e5).Contains("\"t1\""), "EMA trail: the strategy: " + json(e5));
                Fill(e5, 1, 24999);
                int k = RefLast(q5.Ends, lastW);
                double want = RefTrailFirst(24999, 1, RefEma(q5.Closes, 9)[k]);
                Order s = LegOf(sime, e5, "stop", 1);
                Check(s != null && Math.Abs(s.StopPrice - want) < 1e-9 && LegOf(sime, e5, "target", 1) == null, "EMA trail: the first stop at the fill the engine's (" + P2(want) + "), no target: " + (s != null ? P2(s.StopPrice) : "none"));
                Check(Last(page, "agentPlan").Contains("\"emaTrailMinutes\":5,\"emaTrailLength\":9") && FileText("agent-manrae.log").Contains("EMA trail 9 EMA of 5 minute bars"), "EMA trail: the plan's fields said back to the page and in the agent's log: " + Last(page, "agentPlan"));
                Settle(sime);
            }
            // with the session's bars held: the conflicts the bars' own refusals do not reach first
            session();
            P(RulesWith(",\"noTarget\":true"));
            int calls = sime.Calls.Count;
            Action<int, int, string, string> no = (q, target, extra, has) => { A(MxPlan(NewId(), q, 8, target, extra)); Check(AgentReject().Contains(has) && sime.Calls.Count == calls, "0.9.2 (bars held): " + has + ": " + AgentReject()); };
            no(1, 0, ",\"emaTrailMinutes\":1,\"emaTrailLength\":9,\"atrBarMinutes\":1,\"atrMult\":2", "the EMA trail goes alone");
            no(1, 0, ",\"emaTrailMinutes\":1,\"emaTrailLength\":9,\"beTicks\":8", "the EMA trail goes alone");
            no(1, 0, ",\"emaTrailMinutes\":1,\"emaTrailLength\":9,\"rangeTicks\":40,\"rangeBehind\":1,\"beTicks\":8", "the EMA trail goes alone");
            no(1, 16, ",\"emaTrailMinutes\":1,\"emaTrailLength\":9", "the EMA trail has no target");
            no(1, 0, ",\"emaTrailMinutes\":1,\"emaTrailLength\":9,\"stopPrice\":24990", "stopPrice and the EMA trail are refused together");
            no(1, 0, ",\"emaTrailMinutes\":1,\"emaTrailLength\":9,\"bandMidMinutes\":1", "the middle band target needs targetTicks");
            no(1, 0, ",\"targetLevels\":\"\",\"targetMinR\":0,\"targetCapR\":2", "the whole target at the nearest level needs targetTicks");
            no(1, 0, ",\"bandMidMinutes\":1", "the middle band target needs targetTicks");
            no(1, 16, ",\"bandMidMinutes\":1,\"targetLevels\":\"\",\"targetMinR\":0,\"targetCapR\":2", "bandMidMinutes and targetLevels are refused together");
            no(1, 16, ",\"targetLevels\":\"\",\"targetMinR\":0,\"targetCapR\":2,\"stopPrice\":24990,\"targetR\":2", "targetR and the whole target at the nearest level are refused together");
            no(1, 16, ",\"bandMidMinutes\":1,\"stopPrice\":24990,\"targetR\":2", "targetR and the middle band target are refused together");
            no(2, 16, ",\"firstTicks\":8,\"firstQty\":1,\"bandMidMinutes\":1", "the middle band target goes on a plan without a split");
            no(2, 16, ",\"firstTicks\":8,\"firstQty\":1,\"targetLevels\":\"\",\"targetMinR\":0,\"targetCapR\":2", "the whole target at the nearest level goes on a plan without a split");
            no(2, 16, ",\"firstTicks\":8,\"firstQty\":1,\"firstLevels\":\"25010\",\"firstMinR\":0.5,\"firstCapR\":1.5,\"targetLevels\":\"\",\"targetMinR\":0,\"targetCapR\":2", "the whole target at the nearest level goes on a plan without a split");
            no(1, 16, ",\"firstLevels\":\"25010\",\"firstMinR\":0.5,\"firstCapR\":1.5,\"targetLevels\":\"\",\"targetMinR\":0,\"targetCapR\":2", "goes on a split");
            P(RulesWith(""));
        });
        Part("0.9.2: every plan refusal in plain words; the bars not held refused by name; a stop-limit and Order Strategies off", () =>
        {
            Fresh();
            typeof(ChartBridgeOrders).GetMethod("ClearStrategies", PS).Invoke(null, null);   // no trade seen: no engine bars held
            ChartBridgeSwitches.Note("strategies", "on");
            Last2();
            int calls = sime.Calls.Count;
            Action<int, int, string, string, string> refused = (q, target, extra, has, what) => { A(MxPlan(NewId(), q, 8, target, extra)); Check(AgentReject().Contains(has) && sime.Calls.Count == calls, "0.9.2: " + what + ": " + AgentReject()); };
            refused(1, 16, ",\"targetMinR\":0,\"targetCapR\":2", "targetLevels, targetMinR and targetCapR go together", "the nearest level without its levels");
            refused(1, 16, ",\"targetSession\":\"ONH\"", "targetLevels, targetMinR and targetCapR go together", "targetSession alone");
            refused(1, 16, ",\"targetLevels\":\"25010;x\",\"targetMinR\":0,\"targetCapR\":2", "targetLevels must be up to ten prices joined by ;", "a level that is not a price");
            refused(1, 16, ",\"targetLevels\":\"\",\"targetSession\":\"ONH;PDH\",\"targetMinR\":0,\"targetCapR\":2", "targetSession must be names joined by ; from ONH, ONL, IBH, IBL, VWAP and dPOC", "a session level not one of the six");
            refused(1, 16, ",\"targetLevels\":\"\",\"targetMinR\":101,\"targetCapR\":2", "targetMinR must be a number from 0 to 100 (R)", "a least over 100");
            refused(1, 16, ",\"targetLevels\":\"\",\"targetMinR\":0,\"targetCapR\":0", "targetCapR must be a number above 0 and at most 100 (R)", "a cap of 0");
            refused(1, 16, ",\"targetLevels\":\"25010\",\"targetMinR\":0,\"targetCapR\":2", "needs the session's own levels for MNQ (VWAP, the developing POC, the overnight and the initial balance)", "every session level, not held");
            refused(1, 16, ",\"targetLevels\":\"\",\"targetSession\":\"IBH\",\"targetMinR\":0,\"targetCapR\":2", "needs the session's own levels for MNQ (IBH)", "a named session level, not held");
            refused(1, 16, ",\"bandMidMinutes\":3", "bandMidMinutes must be 1 or 5", "a band of 3 minute bars");
            refused(1, 16, ",\"bandMidMinutes\":0", "bandMidMinutes must be a whole number of 1 or more", "a band of 0");
            refused(1, 16, ",\"bandMidMinutes\":1", "the middle band target needs the session's own 1 minute bars for MNQ", "the band's bars not held");
            refused(1, 16, ",\"bandMidMinutes\":5", "the middle band target needs the session's own 5 minute bars for MNQ", "the band's 5 minute bars not held");
            refused(1, 0, ",\"emaTrailMinutes\":1", "an entry with no target is not allowed", "the EMA trail with no target while the rules say no");
            P(RulesWith(",\"noTarget\":true"));
            refused(1, 0, ",\"emaTrailMinutes\":1", "emaTrailMinutes and emaTrailLength go together", "the EMA trail without its length");
            refused(1, 0, ",\"emaTrailLength\":9", "emaTrailMinutes and emaTrailLength go together", "the EMA length alone");
            refused(1, 0, ",\"emaTrailMinutes\":2,\"emaTrailLength\":9", "emaTrailMinutes must be 1 or 5", "an EMA trail on 2 minute bars");
            refused(1, 0, ",\"emaTrailMinutes\":1,\"emaTrailLength\":1", "emaTrailLength must be a whole number of bars from 2 to 200", "an EMA of 1");
            refused(1, 0, ",\"emaTrailMinutes\":1,\"emaTrailLength\":250", "emaTrailLength must be a whole number of bars from 2 to 200", "an EMA of 250");
            refused(1, 0, ",\"emaTrailMinutes\":1,\"emaTrailLength\":9.5", "emaTrailLength must be a whole number of 1 or more", "an EMA length that is not whole");
            refused(2, 0, ",\"emaTrailMinutes\":1,\"emaTrailLength\":9,\"firstTicks\":8,\"firstQty\":1", "split", "the EMA trail on a split");
            refused(1, 0, ",\"emaTrailMinutes\":5,\"emaTrailLength\":9", "the EMA trail needs the session's own 5 minute bars for MNQ", "the EMA trail's bars not held");
            P(RulesWith(""));
            A(MxPlan(NewId(), 1, 8, 16, ",\"limitPrice\":25002,\"targetLevels\":\"\",\"targetSession\":\"\",\"targetMinR\":0,\"targetCapR\":2", "stopLimit", "25001"));
            Check(AgentReject().Contains("stop-limit") && sime.Calls.Count == calls, "0.9.2: a stop-limit plan with the nearest level: " + AgentReject());
            ChartBridgeSwitches.Note("strategies", "off");
            refused(1, 16, ",\"targetLevels\":\"\",\"targetSession\":\"\",\"targetMinR\":0,\"targetCapR\":2", "managed exits need Order Strategies on", "Order Strategies off");
            ChartBridgeSwitches.Note("strategies", "on");
            double tickWas = mnq.MasterInstrument.TickSize;
            mnq.MasterInstrument.TickSize = 0.5;
            try { refused(1, 16, ",\"bandMidMinutes\":1", "go on a root with a 0.25 tick only", "a tick that is not 0.25"); }
            finally { mnq.MasterInstrument.TickSize = tickWas; }
        });
        // the review of 0.9.2: the trade that finishes the fill's own bar comes before the execution reaches ChartBridge (the legs
        // are placed after it). As run, but trade fill + 1 (it finishes the fill's bar) is seen between the entry and its fill, the
        // execution's own time the fill's trade's; the stop moves recorded from trade fill + 2.
        Func<int, int, string, double, List<string>> runLate = (fill, end, strat, price) =>
        {
            List<string> got = new List<string>();
            long now = 0;
            NinjaTrader.Core.GeneralOptionsClass.Zone = ChartBridgeTime.Eastern;
            ChartBridgeServer.ClockForHarness = () => new DateTime(1970, 1, 1).AddMilliseconds(now);
            ChartBridgeOrders.StrategyClock = () => now;
            ChartBridgeOrders.StrategyInline = true;
            now = wall[0] - 7200000;
            ChartBridgeOrders.NoteLast("MNQ", px[0], now / 1000.0, 1);
            for (int j = 0; j <= fill; j++) { now = wall[j]; ChartBridgeOrders.NoteLast("MNQ", px[j], wall[j] / 1000.0, vol[j]); }
            bool buy = strat.StartsWith("buy");
            Order e;
            string why = ChartBridgeOrders.PlaceAgentEntry("manrae", "{\"type\":\"order\",\"account\":\"SIM-E\",\"root\":\"MNQ\",\"side\":\"" + (buy ? "buy" : "sell") + "\",\"kind\":\"limit\",\"qty\":1,\"price\":" +
                                                           px[fill].ToString("0.##", CultureInfo.InvariantCulture) + ",\"strategy\":{" + strat.Substring(strat.IndexOf(' ') + 1) + "}}", out e);
            if (e == null) { got.Add("not placed: " + why); return got; }
            now = wall[fill + 1];
            ChartBridgeOrders.NoteLast("MNQ", px[fill + 1], wall[fill + 1] / 1000.0, vol[fill + 1]);   // finishes the fill's bar, before the execution
            FieldInfo fu = typeof(ChartBridgeServer).GetField("execUtcMs", PS), fs = typeof(ChartBridgeServer).GetField("execUtcSet", PS);
            DateTime utc = TimeZoneInfo.ConvertTimeToUtc(new DateTime(1970, 1, 1).AddMilliseconds(wall[fill]), ChartBridgeTime.Eastern);
            fu.SetValue(null, (utc - new DateTime(1970, 1, 1)).TotalMilliseconds); fs.SetValue(null, true);
            try { Fill(e, 1, price); } finally { fs.SetValue(null, false); }
            Order sl = LegOf(sime, e, "stop", 1);
            if (sl == null) { got.Add("no stop leg"); return got; }
            Action<string, Order> prev = sime.OnCall;
            sime.OnCall = (kind, o) => { if (kind == "change" && o.Name != null && o.Name.Contains(" stop ")) { o.StopPrice = o.StopPriceChanged; o.OrderState = OrderState.Working; Update(o); } else if (prev != null) prev(kind, o); };
            try
            {
                for (int j = fill + 2; j < end; j++)
                {
                    now = wall[j];
                    int k0 = sime.Calls.Count;
                    ChartBridgeOrders.NoteLast("MNQ", px[j], wall[j] / 1000.0, vol[j]);
                    foreach (string call in sime.Calls.Skip(k0))
                    {
                        Match mm = Regex.Match(call, "^change " + Regex.Escape(sl.Name) + " L[^ ]* S([0-9.]+) ");
                        if (mm.Success) got.Add(j + ":" + Dn(mm.Groups[1].Value).ToString("0.##", CultureInfo.InvariantCulture));
                    }
                }
            }
            finally { sime.OnCall = prev; }
            return got;
        };
        Part("0.9.2 (the review): the fill's own bar finished before its execution came: the EMA and ATR trails still take that bar's move, by the same rules", () =>
        {
            Func<int, bool> barEnds = j => b1.BarOf[j + 1] != b1.BarOf[j] && b1.BarOf[j + 2] == b1.BarOf[j + 1];   // trade j + 1 finishes j's bar, j + 2 finishes none
            double[] e9 = RefEma(b1.Closes, 9);
            int emaDone = 0, atrDone = 0;
            foreach (int sg in new[] { 1, -1 })
            {
                // the EMA trail: the model's first move at fill + 1 (the fill's bar), late it goes at fill + 2, then the same
                for (int j = 3000; j < n - 900 && emaDone < (sg > 0 ? 2 : 3); j++)
                {
                    if (!barEnds(j)) continue;
                    int k0 = RefLast(b1.Ends, wall[j]), lo, cl;
                    double first = RefTrailFirst(px[j], sg, k0 < 0 ? double.NaN : e9[k0]);
                    List<string> normal = ModelEma(wall, px, j, j + 800, sg, b1, e9, first, out lo, out cl);
                    if (normal.Count < 2 || normal[0].Split(':')[0] != (j + 1).ToString(CultureInfo.InvariantCulture)) continue;
                    List<string> want = ModelEma(wall, px, j, j + 800, sg, b1, e9, first, out lo, out cl, j + 2);
                    if (want.Count == 0 || want[0].Split(':')[0] != (j + 2).ToString(CultureInfo.InvariantCulture)) continue;
                    fresh();
                    List<string> got = runLate(j, j + 800, (sg > 0 ? "buy" : "sell") + " \"name\":\"agent manrae\",\"stop\":8,\"emaTrail\":1,\"emaLength\":9", px[j]);
                    Check(string.Join(";", got) == string.Join(";", want), "EMA trail " + (sg > 0 ? "long" : "short") + " at trade " + j + ", the fill's bar finished by trade " + (j + 1) + " before the execution: that bar's move (" + normal[0] + ") goes at the next trade, then the same: got " + string.Join(";", got) + ", want " + string.Join(";", want));
                    Settle(sime);
                    emaDone++;
                }
                // the ATR trail (1 minute, x 2, its stop 20 points away): ChartBridge's own moves with the bar seen first, then late
                for (int j = 3001; j < n - 900 && atrDone < (sg > 0 ? 2 : 3); j += 1)
                {
                    if (!barEnds(j)) continue;
                    string stopAt = (px[j] - sg * 20).ToString("0.##", CultureInfo.InvariantCulture);
                    string strat = (sg > 0 ? "buy" : "sell") + " \"name\":\"agent manrae\",\"stop\":80,\"stopAt\":" + stopAt + ",\"t1\":300,\"t1Share\":100,\"atrTrail\":1,\"atrMult\":2";
                    fresh();
                    List<string> normal = run(j, j + 800, strat, 1, px[j], null, null, 1);
                    Settle(sime);
                    if (normal.Count < 2 || normal[0].Split(':')[0] != (j + 1).ToString(CultureInfo.InvariantCulture) || wall[int.Parse(normal[1].Split(':')[0], CultureInfo.InvariantCulture)] - wall[j + 2] < 1000) { j += 200; continue; }
                    string price0 = normal[0].Split(':')[1];
                    if (sg > 0 ? !(Dn(price0) < px[j + 2]) : !(Dn(price0) > px[j + 2])) { j += 200; continue; }
                    List<string> want = new List<string> { (j + 2) + ":" + price0 };
                    want.AddRange(normal.Skip(1));
                    fresh();
                    List<string> got = runLate(j, j + 800, strat, px[j]);
                    Check(string.Join(";", got) == string.Join(";", want), "ATR trail " + (sg > 0 ? "long" : "short") + " at trade " + j + ", the fill's bar finished by trade " + (j + 1) + " before the execution: that bar's move (" + normal[0] + ") goes at the next trade, then the same: got " + string.Join(";", got) + ", want " + string.Join(";", want));
                    Settle(sime);
                    atrDone++;
                }
            }
            Check(emaDone == 3 && atrDone == 3, "the review: the cases ran: EMA " + emaDone + " of 3, ATR " + atrDone + " of 3");
            ChartBridgeOrders.StrategyInline = false;
        });
        Part("0.9.2: the EMA trail through a feed drop: its stop kept, the bars rebuilt from NinjaTrader's history and checked, the bars it missed caught up, then the same moves", () =>
        {
            int fill = 13592, end = 16500, a = 14100, bb = 14600;   // a short whose moves at 14148 and 14549 fall in the drop
            string strat = "sell \"name\":\"agent manrae\",\"stop\":8,\"emaTrail\":1,\"emaLength\":9";
            fresh();
            List<string> want = run(fill, end, strat, 1, px[fill], null, null, 1);
            Settle(sime);
            fresh();
            ChartBridgeOrders.EngHistory = historyOf(false, false);
            List<string> got = run(fill, end, strat, 1, px[fill], j => { if (j == a) ChartBridgeOrders.BarTrailFeedDropped("MNQ"); return j < a || j >= bb; }, null, 1);
            bool rebuilt = ChartBridgeOrders.EngSessionProven("MNQ", 1);
            Settle(sime);
            Func<List<string>, int, List<string>> from = (xs, j0) => xs.Where(x => int.Parse(x.Split(':')[0], CultureInfo.InvariantCulture) >= j0).ToList();
            List<string> gotAfter = from(got, bb);
            Check(rebuilt && Logged("the bars its EMA trail reads are lost"), "EMA trail: the lost bars said, then rebuilt from NinjaTrader's history");
            // the rebuild holds once NinjaTrader's history reaches 60 s past the first live trade after the drop: its catch-up then
            // replays every bar missed until then (some after the feed came back) and sends one move, to the stop the last of them put
            int r = gotAfter.Count == 0 ? int.MaxValue : int.Parse(gotAfter[0].Split(':')[0], CultureInfo.InvariantCulture);
            Func<string, int> at = x => int.Parse(x.Split(':')[0], CultureInfo.InvariantCulture);
            List<string> missed = want.Where(x => at(x) >= a && at(x) <= r).ToList();
            string caught = missed.Count == 0 ? null : missed.Last().Split(':')[1];
            Check(missed.Count >= 2 && gotAfter.Count > 0 && gotAfter[0].Split(':')[1] == caught && string.Join(";", got.Where(x => at(x) > r)) == string.Join(";", want.Where(x => at(x) > r)) &&
                  got.Where(x => at(x) < a).SequenceEqual(want.Where(x => at(x) < a)) && !got.Any(x => at(x) >= a && at(x) < r),
                  "EMA trail: the same moves before the drop, none while the bars are lost; once rebuilt, the catch-up's one move to where the " + missed.Count + " bars it missed put the stop (" + caught + "), then the same moves (got " + string.Join(";", got) + ", want " + string.Join(";", want) + ")");
            ChartBridgeOrders.StrategyInline = false;
            ChartBridgeOrders.EngHistory = null;
        });
        piecesFiveRestart = () => Part("0.9.2: after a restart: the EMA trail, the middle band and the whole target at the nearest level read back from managed.txt and resumed", () =>
        {
            foreach (string strat in new[] { "buy \"name\":\"agent manrae\",\"stop\":8,\"emaTrail\":1,\"emaLength\":9", "buy \"name\":\"agent manrae\",\"stop\":20,\"t1\":40,\"t1Share\":100,\"t1Band\":1",
                                             "sell \"name\":\"agent manrae\",\"stop\":24,\"t1\":40,\"t1Share\":100,\"t1MinR\":0,\"t1CapR\":2,\"t1Prior\":\"19872;19838\",\"t1Session\":\"ONL;VWAP\"" })
            {
                fresh();
                int fill = 30001;
                run(fill, fill + 3, strat, 1, px[fill], null, null, 1);
                Order e = sime.Orders.Last(o => ChartBridgeAgents.IsEntryName(o.Name));
                string tag = Tag(e);
                bool hadTarget = LegOf(sime, e, "target", 1) != null;
                Dictionary<Account, double> since = new Dictionary<Account, double>((Dictionary<Account, double>)typeof(ChartBridgeOrders).GetField("ConnectedSince", PS).GetValue(null));
                ChartBridgeOrders.Clear();
                foreach (KeyValuePair<Account, double> kv in since) ((Dictionary<Account, double>)typeof(ChartBridgeOrders).GetField("ConnectedSince", PS).GetValue(null))[kv.Key] = kv.Value;
                ChartBridgeOrders.LoadPlansNow();
                ChartBridgeOrders.NoteLast("MNQ", px[fill + 3], wall[fill + 3] / 1000.0, vol[fill + 3]);
                ChartBridgeOrders.CheckLegs(wall[fill + 3]);
                object m = typeof(ChartBridgeOrders).GetMethod("ManagedOf", PS).Invoke(null, new object[] { tag });
                object s = m == null ? null : m.GetType().GetField("S").GetValue(m);
                bool noMoves = m != null && (bool)m.GetType().GetField("NoMoves").GetValue(m);
                string j = s == null ? "" : (string)s.GetType().GetField("Json").GetValue(s);
                string key = strat.Contains("emaTrail") ? "\"emaTrail\":1,\"emaLength\":9" : strat.Contains("t1Band") ? "\"t1Band\":1" : "\"t1Session\":\"ONL;VWAP\"";
                Check(m != null && !noMoves && j.Contains(key) && (strat.Contains("emaTrail") || hadTarget), "0.9.2: " + key + " read back after a restart, resumed (its target leg matched, never a mismatch): " + j + (m == null ? " (not read back)" : ""));
                Settle(sime);
            }
            ChartBridgeOrders.StrategyInline = false;
        });
    }

    static void PlanFields028Parts()
    {
        Part("0.7.0 stop entry: off by default; set on the page; told to the trader; kept through a restart", () =>
        {
            Fresh();
            int calls = sime.Calls.Count;
            A(MxPlan(NewId(), 1, 8, 16, null, "stop", "25001"));
            Check(AgentReject().Contains("a stop entry is not allowed by agent manrae's rules") && sime.Calls.Count == calls, "stop entry: by default a stop plan is refused, nothing sent: " + AgentReject());
            Order none;
            string why = ChartBridgeOrders.PlaceAgentEntry("manrae", "{\"type\":\"order\",\"account\":\"SIM-E\",\"root\":\"MNQ\",\"side\":\"buy\",\"kind\":\"stop\",\"qty\":1,\"price\":25001,\"bracket\":{\"stop\":8,\"target\":16}}", out none);
            Check(why != null && none == null && sime.Calls.Count == calls, "stop entry: the order path refuses an agent's stop order by itself while its rules say no: " + why);
            Check(!Last(agentOut, "welcome").Contains("stopEntry") && !FileText("agent-manrae-rules.txt").Contains("stopEntry"), "stop entry: off: the welcome and the rules file carry no key, as in 0.6.27");
            P(RulesWith(",\"stopEntry\":true"));
            Check(FileText("agent-manrae-rules.txt").Contains("stopEntry\ton") && Last(agentOut, "welcome").Contains("\"stopEntry\":true") && Logged("stop entry allowed"), "stop entry: set on the page: saved, welcome again, logged: " + PageReject());
            Restart(); Mode("manrae", "auto");
            Check(Last(agentOut, "welcome").Contains("\"stopEntry\":true"), "stop entry: kept through a restart (the rules file)");
            P(RulesWith(",\"stopEntry\":1"));
            Check(PageReject().Contains("stopEntry must be true or false"), "stop entry: only true or false: " + PageReject());
            P(RulesWith(""));
            Check(!Last(agentOut, "welcome").Contains("stopEntry") && !FileText("agent-manrae-rules.txt").Contains("stopEntry"), "stop entry: a page that does not send it (an older page) turns it off");
        });
        Part("0.7.0 stop entry: a stop market at the price, legs from its fill; refused when the market is already through it", () =>
        {
            Fresh();
            P(RulesWith(",\"stopEntry\":true"));
            Last2();
            int calls = sime.Calls.Count;
            A(MxPlan(NewId(), 1, 8, 16, null, "stop", "25000"));
            Check(AgentReject().Contains("a buy stop must be above the last price 25000") && sime.Calls.Count == calls, "stop entry: a buy stop at the last trade (the market at or through it) is refused, nothing sent: " + AgentReject());
            A(Plan(NewId(), "MNQ", "sell", "stop", "25000.25", 1, 8, 16, 600));
            Check(AgentReject().Contains("a sell stop must be below the last price 25000") && sime.Calls.Count == calls, "stop entry: a sell stop above the last trade is refused too: " + AgentReject());
            A(MxPlan(NewId(), 1, 8, 16, ",\"limitPrice\":25002", "stop", "25001"));
            Check(AgentReject().Contains("limitPrice goes on a stopLimit plan only"), "stop entry: a stop plan takes no limitPrice: " + AgentReject());
            Order e = PlacedOn(sime, MxPlan(NewId(), 1, 8, 16, null, "stop", "25001"));
            Check(e != null && e.OrderType == OrderType.StopMarket && Math.Abs(e.StopPrice - 25001) < 1e-9 && e.OrderAction == OrderAction.Buy && Regex.IsMatch(e.Name ?? "", "^CB#[0-9a-f]{8} ag:manrae s8 t16$") && e.TimeInForce == TimeInForce.Day,
                  "stop entry: a buy stop market at 25001, named as every agent entry: " + AgentReject() + " " + (e != null ? e.Name + " " + e.OrderType : ""));
            if (e == null) return;
            Fill(e, 1, 25001.5);
            Advance(500);
            List<Order> legs = Working(sime, e);
            Check(legs.Count == 2 && legs.Any(o => o.OrderType == OrderType.StopMarket && Math.Abs(o.StopPrice - 24999.5) < 1e-9) && legs.Any(o => o.OrderType == OrderType.Limit && Math.Abs(o.LimitPrice - 25005.5) < 1e-9),
                  "stop entry: filled at 25001.5: its stop 8 ticks under and its target 16 ticks over that fill: " + string.Join(" | ", legs.Select(o => o.Name)));
            Settle(sime);
        });
        Part("0.7.0 managed exits: every refusal, in plain words, before anything is sent", () =>
        {
            Fresh();
            Last2();
            int calls = sime.Calls.Count;
            Action<string, string, string> refused = (extra, has, what) => { A(MxPlan(NewId(), 2, 8, 16, extra)); Check(AgentReject().Contains(has) && sime.Calls.Count == calls, "managed: " + what + ": " + AgentReject()); };
            refused(",\"firstTicks\":8", "firstTicks and firstQty go together", "firstTicks without firstQty");
            refused(",\"firstQty\":1", "firstTicks and firstQty go together", "firstQty without firstTicks");
            refused(",\"firstTicks\":16,\"firstQty\":1", "targetTicks must be beyond firstTicks", "the first target not nearer than the rest's");
            refused(",\"firstTicks\":8,\"firstQty\":2", "a split needs more contracts than its first targets take", "no contract left for the rest");
            refused(",\"firstTicks\":8,\"firstQty\":1,\"secondTicks\":12", "secondTicks and secondQty go together", "secondTicks alone");
            refused(",\"secondTicks\":12,\"secondQty\":1", "need firstTicks and firstQty", "thirds without a first");
            refused(",\"firstTicks\":8,\"firstQty\":1,\"secondTicks\":6,\"secondQty\":1", "secondTicks must be beyond firstTicks", "the second inside the first");
            refused(",\"firstTicks\":8,\"firstQty\":1,\"beTicks\":4", "beTicks goes on a plan without a split", "break-even with a split");
            refused(",\"firstTicks\":0,\"firstQty\":1", "firstTicks must be a whole number of 1 or more", "0 is not a field");
            refused(",\"firstTicks\":8.5,\"firstQty\":1", "firstTicks must be a whole number", "a fraction");
            refused(",\"timeStopSec\":59", "timeStopSec must be from 60 to 82800 seconds", "a time stop under a minute");
            refused(",\"timeStopSec\":82801", "timeStopSec must be from 60 to 82800 seconds", "a time stop over 23 hours");
            A(Plan(NewId(), "MNQ", "buy", "stopLimit", "25001", 2, 8, 16, 600, ",\"limitPrice\":25002,\"beTicks\":4"));
            Check(AgentReject().Contains("managed exits and a time stop go on a limit, stop or market plan (not a stop-limit)") && sime.Calls.Count == calls, "managed: never on a stop-limit: " + AgentReject());
            A(MxPlan(NewId(), 1, 8, 0, ",\"beTicks\":4"));
            Check(AgentReject().Contains("every agent entry needs a stop and a target") && sime.Calls.Count == calls, "managed: the target rule of the trader still holds: " + AgentReject());
            string plan = MxPlan(NewId(), 2, 8, 16, ",\"firstTicks\":8,\"firstQty\":1");
            A(plan.Substring(0, plan.Length - 1) + ",\"thirdTicks\":20}");
            Check(AgentReject().Contains("thirdTicks") && sime.Calls.Count == calls, "managed: an unknown key is refused whole (the strict parser): " + AgentReject());
            // the page can never send the agent's counts or firstBe in its own Order Strategy
            Order none;
            string why = ChartBridgeOrders.PlaceAgentEntry("manrae", "{\"type\":\"order\",\"account\":\"SIM-E\",\"root\":\"MNQ\",\"side\":\"buy\",\"kind\":\"limit\",\"qty\":2,\"price\":24999,\"strategy\":{\"name\":\"x\",\"stop\":8,\"t1\":8,\"t1Qty\":1,\"t2\":16},\"bracket\":{\"stop\":8,\"target\":16}}", out none);
            Check(why != null && why.Contains("bracket and strategy on one order are refused") && none == null && sime.Calls.Count == calls, "managed: a bracket and a strategy together are refused: " + why);
            why = ChartBridgeOrders.PlaceAgentEntry("manrae", "{\"type\":\"order\",\"account\":\"SIM-E\",\"root\":\"MNQ\",\"side\":\"buy\",\"kind\":\"limit\",\"qty\":2,\"price\":24999,\"strategy\":{\"name\":\"x\",\"stop\":8,\"t1\":8,\"t1Qty\":1,\"t2\":16,\"trailAfter\":4,\"trailBy\":2,\"trailStep\":1}}", out none);
            Check(why != null && why.Contains("the split, thirds and break-even only") && none == null && sime.Calls.Count == calls, "managed: never a trail on an agent's entry: " + why);
        });
        Part("0.7.0 the split: the first contract's target at firstTicks, the rest at targetTicks; the first fills: the other stop to its fill", () =>
        {
            Fresh();
            Last2();
            ChartBridgeOrders.StrategyInline = true;
            try
            {
                Order e = PlacedOn(sime, MxPlan(NewId(), 2, 8, 16, ",\"firstTicks\":8,\"firstQty\":1"));
                Check(e != null && e.OrderType == OrderType.Limit && e.Quantity == 2 && Regex.IsMatch(e.Name ?? "", "^CB#[0-9a-f]{8} ag:manrae s8 t16 mx$"), "split: a limit for 2, named with mx: " + AgentReject() + " " + (e != null ? e.Name : ""));
                if (e == null) return;
                Check(FileText("managed.txt").Contains("\"t1\":8,\"t1Qty\":1,\"t2\":16,\"firstBe\":true"), "split: its record in managed.txt (the restart reads it): " + FileText("managed.txt"));
                Fill(e, 2, 24999);
                Advance(500);
                Order s1 = LegOf(sime, e, "stop", 1), t1 = LegOf(sime, e, "target", 1), s2 = LegOf(sime, e, "stop", 2), t2 = LegOf(sime, e, "target", 2);
                Check(s1 != null && t1 != null && s2 != null && t2 != null && s1.Quantity == 1 && s2.Quantity == 1 && Math.Abs(s1.StopPrice - 24997) < 1e-9 && Math.Abs(s2.StopPrice - 24997) < 1e-9 &&
                      Math.Abs(t1.LimitPrice - 25001) < 1e-9 && Math.Abs(t2.LimitPrice - 25003) < 1e-9 && t1.Oco == s1.Oco && t2.Oco == s2.Oco && t1.Oco != t2.Oco,
                      "split: filled 2 at 24999: one contract's target 8 ticks over (25001), the other's 16 (25003), each its own stop 8 under (OCO per contract): " + string.Join(" | ", Working(sime, e).Select(o => o.Name + " L" + o.LimitPrice + " S" + o.StopPrice)));
                if (s1 == null || t1 == null || s2 == null) return;
                Check(Last(agentOut, "order").Contains("\"orderName\":") && !agentOut.Any(x => x.Contains("\"by\":\"strategy\"")), "split: the agent's order messages carry no strategy \"by\" (the agent's own)");
                int calls = sime.Calls.Count;
                ChartBridgeOrders.NoteLast("MNQ", 25001.25);
                Check(!sime.Calls.Skip(calls).Any(c => c.StartsWith("change ")), "split: a trade through the first target moves nothing by itself (the target's fill does)");
                LegFill(sime, t1, s1, 25001, "T1" + Guid.NewGuid().ToString("N").Substring(0, 6));
                Check(sime.Calls.Skip(calls).Any(c => c.StartsWith("change " + s2.Name) && c.EndsWith(" S24999 Q0")) && !sime.Calls.Skip(calls).Any(c => c.StartsWith("change " + s1.Name)),
                      "split: the first target filled: the other contract's stop moves to its fill (24999), at once: " + string.Join(" | ", sime.Calls.Skip(calls)));
                Settle(sime);
            }
            finally { ChartBridgeOrders.StrategyInline = false; }
        });
        Part("0.7.0 thirds: first 1 at firstTicks, second 1 at secondTicks, the rest at targetTicks; a part fill counts in fill order", () =>
        {
            Fresh();
            Last2();
            ChartBridgeOrders.StrategyInline = true;
            try
            {
                Order e = PlacedOn(sime, MxPlan(NewId(), 3, 8, 24, ",\"firstTicks\":8,\"firstQty\":1,\"secondTicks\":16,\"secondQty\":1"));
                Check(e != null && e.Quantity == 3, "thirds: a limit for 3: " + AgentReject());
                if (e == null) return;
                Fill(e, 1, 24999);
                Advance(500);
                Check(LegOf(sime, e, "target", 1) != null && LegOf(sime, e, "target", 2) == null && LegOf(sime, e, "target", 3) == null, "thirds: a part fill of 1: the first contract filled goes to the first target");
                Fill(e, 3, 24999);
                Advance(500);
                Order t1 = LegOf(sime, e, "target", 1), t2 = LegOf(sime, e, "target", 2), t3 = LegOf(sime, e, "target", 3);
                Check(t1 != null && t2 != null && t3 != null && t1.Quantity == 1 && t2.Quantity == 1 && t3.Quantity == 1 && Math.Abs(t2.LimitPrice - 25003) < 1e-9 && Math.Abs(t3.LimitPrice - 25005) < 1e-9,
                      "thirds: the rest (2): one to the second target (25003), one to the last (25005): " + string.Join(" | ", Working(sime, e).Select(o => o.Name + " L" + o.LimitPrice)));
                if (t1 == null || t2 == null || t3 == null) return;
                int calls = sime.Calls.Count;
                LegFill(sime, t1, LegOf(sime, e, "stop", 1), 25001, "T1" + Guid.NewGuid().ToString("N").Substring(0, 6));
                Check(sime.Calls.Skip(calls).Count(c => c.StartsWith("change ") && c.Contains(" stop ") && c.EndsWith(" S24999 Q0")) == 2, "thirds: the first filled: both other stops to their fill: " + string.Join(" | ", sime.Calls.Skip(calls)));
                Settle(sime);
            }
            finally { ChartBridgeOrders.StrategyInline = false; }
        });
        Part("0.7.0 break-even alone: the stop to its fill once a trade is beTicks in the trade's favour, never through the last trade", () =>
        {
            Fresh();
            Last2();
            ChartBridgeOrders.StrategyInline = true;
            try
            {
                Order e = PlacedOn(sime, MxPlan(NewId(), 1, 8, 16, ",\"beTicks\":4"));
                Check(e != null && Regex.IsMatch(e.Name ?? "", " s8 t16 mx$"), "break-even: placed as a managed entry: " + AgentReject());
                if (e == null) return;
                Fill(e, 1, 24999);
                Advance(500);
                Order st = LegOf(sime, e, "stop", 1);
                Check(st != null && Math.Abs(st.StopPrice - 24997) < 1e-9 && LegOf(sime, e, "target", 1) != null, "break-even: filled: its stop 8 under, its target 16 over");
                if (st == null) return;
                int calls = sime.Calls.Count;
                ChartBridgeOrders.NoteLast("MNQ", 24999.75);
                Check(!sime.Calls.Skip(calls).Any(c => c.StartsWith("change ")), "break-even: 3 ticks in favour: nothing");
                ChartBridgeOrders.NoteLast("MNQ", 25000);
                Check(sime.Calls.Skip(calls).Any(c => c.StartsWith("change " + st.Name) && c.EndsWith(" S24999 Q0")), "break-even: a trade 4 ticks in favour: the stop to its fill (24999): " + string.Join(" | ", sime.Calls.Skip(calls)));
                Settle(sime);
            }
            finally { ChartBridgeOrders.StrategyInline = false; }
        });
        Part("0.7.0 the stop at a price: every refusal in plain words; the stop at its price and the target in R from each fill", () =>
        {
            // Anthony 2026-12-03, "At the backtest's prices": the stop stays exactly beyond the level, the target at the build's price
            Fresh();
            Last2();
            ChartBridgeOrders.StrategyInline = true;
            try
            {
                int calls = sime.Calls.Count;
                Action<string, string, string> refused = (extra, has, what) => { A(MxPlan(NewId(), 1, 9, 15, extra)); Check(AgentReject().Contains(has) && sime.Calls.Count == calls, "price stop: " + what + ": " + AgentReject()); };
                refused(",\"targetR\":1.5", "go with stopPrice", "an R level without the stop's price");
                refused(",\"stopPrice\":24999.5", "stopPrice must be below the plan's price", "a buy's stop above its price");
                refused(",\"stopPrice\":0", "stopPrice must be a price above 0", "a stop price of 0");
                refused(",\"stopPrice\":24996.6,\"targetR\":101", "must be a number above 0 and at most 100", "an R over 100");
                refused(",\"stopPrice\":24996.6,\"beR\":0.5", "beR needs beTicks", "beR without its planned ticks");
                refused(",\"stopPrice\":24996.6,\"targetR\":\"1.5\"", "targetR must be a number above 0", "an R that is not a number");
                Order none;
                string why = ChartBridgeOrders.PlaceAgentEntry("manrae", "{\"type\":\"order\",\"account\":\"SIM-E\",\"root\":\"MNQ\",\"side\":\"buy\",\"kind\":\"limit\",\"qty\":1,\"price\":24999,\"strategy\":{\"name\":\"x\",\"stop\":9,\"stopAt\":24996.6,\"t1\":15,\"t1Share\":100,\"t1R\":1.5,\"bracket\":1}}", out none);
                Check(why != null && none == null && sime.Calls.Count == calls, "price stop: the order path refuses a bad strategy by itself: " + why);
                // a buy limit at 24999, the stop's price 24996.6 (a level's price, between two ticks), the target 1.5R; it fills at 24998.5
                Order e = PlacedOn(sime, MxPlan(NewId(), 1, 9, 15, ",\"stopPrice\":24996.6,\"targetR\":1.5"));
                Check(e != null && Regex.IsMatch(e.Name ?? "", "^CB#[0-9a-f]{8} ag:manrae s9 t15 mx$"), "price stop: placed as a managed entry, named with its planned ticks: " + AgentReject() + " " + (e != null ? e.Name : ""));
                if (e == null) return;
                Check(FileText("managed.txt").Contains("\"stopAt\":24996.6") && FileText("managed.txt").Contains("\"t1R\":1.5"), "price stop: its record in managed.txt (the restart reads it): " + FileText("managed.txt"));
                Fill(e, 1, 24998.5);
                Advance(500);
                Order st = LegOf(sime, e, "stop", 1), tg = LegOf(sime, e, "target", 1);
                // R = 24998.5 - 24996.6 = 1.9 points; 1.5R = 2.85 points = 11.4 ticks, to the tick beyond: 12 ticks, 25001.5
                Check(st != null && tg != null && Math.Abs(st.StopPrice - 24996.5) < 1e-9 && Math.Abs(tg.LimitPrice - 25001.5) < 1e-9,
                      "price stop: filled 2 ticks better: the stop at its own price's tick (24996.5, a trade reaches it when it reaches 24996.6) and the target 1.5R from this fill to the tick beyond (25001.5): " +
                      string.Join(" | ", Working(sime, e).Select(o => o.Name + " L" + o.LimitPrice + " S" + o.StopPrice)));
                Settle(sime);
                // a sell: the stop above, on the tick above its price
                Fresh();
                Last2();
                Order s2 = PlacedOn(sime, Plan(NewId(), "MNQ", "sell", "limit", "25001", 1, 9, 15, 600, ",\"stopPrice\":25003.4,\"targetR\":1.5"));
                if (s2 == null) { Check(false, "price stop: a sell not placed: " + AgentReject()); return; }
                Fill(s2, 1, 25001);
                Advance(500);
                Order ss = LegOf(sime, s2, "stop", 1), st2 = LegOf(sime, s2, "target", 1);
                // R = 2.4 points, 1.5R = 3.6 points = 14.4 ticks: 15 ticks under, 24997.25
                Check(ss != null && st2 != null && Math.Abs(ss.StopPrice - 25003.5) < 1e-9 && Math.Abs(st2.LimitPrice - 24997.25) < 1e-9,
                      "price stop: a sell's stop on the tick above its price (25003.5) and its target 1.5R under the fill (24997.25): " + string.Join(" | ", Working(sime, s2).Select(o => o.Name + " L" + o.LimitPrice + " S" + o.StopPrice)));
                Settle(sime);
            }
            finally { ChartBridgeOrders.StrategyInline = false; }
        });
        Part("0.7.0 the stop at a price: break-even and the split in R from each fill; a fill through the stop's price goes out at market", () =>
        {
            Fresh();
            Last2();
            ChartBridgeOrders.StrategyInline = true;
            try
            {
                Order e = PlacedOn(sime, MxPlan(NewId(), 1, 8, 16, ",\"stopPrice\":24997,\"targetR\":2,\"beTicks\":4,\"beR\":0.5"));
                if (e == null) { Check(false, "price stop: break-even not placed: " + AgentReject()); return; }
                Fill(e, 1, 24998.5);
                Advance(500);
                Order st = LegOf(sime, e, "stop", 1), tg = LegOf(sime, e, "target", 1);
                // R = 1.5 points (6 ticks): the target 2R = 12 ticks over (25001.5), break-even at 0.5R = 3 ticks
                Check(st != null && tg != null && Math.Abs(st.StopPrice - 24997) < 1e-9 && Math.Abs(tg.LimitPrice - 25001.5) < 1e-9, "price stop: break-even's entry: the stop at 24997, the target 2R from the fill (25001.5)");
                if (st == null) return;
                int calls = sime.Calls.Count;
                ChartBridgeOrders.NoteLast("MNQ", 24999);
                Check(!sime.Calls.Skip(calls).Any(c => c.StartsWith("change ")), "price stop: 2 ticks in favour: nothing (0.5R is 3 ticks from this fill, not the planned 4)");
                ChartBridgeOrders.NoteLast("MNQ", 24999.25);
                Check(sime.Calls.Skip(calls).Any(c => c.StartsWith("change " + st.Name) && c.EndsWith(" S24998.5 Q0")), "price stop: 3 ticks in favour (0.5R from this fill): the stop to its fill: " + string.Join(" | ", sime.Calls.Skip(calls)));
                Settle(sime);
                // the split: the first contract at 1R, the rest at 2R, both from the fill and the stop's price
                Fresh();
                Last2();
                Order sp = PlacedOn(sime, MxPlan(NewId(), 2, 8, 16, ",\"firstTicks\":8,\"firstQty\":1,\"stopPrice\":24997,\"firstR\":1,\"targetR\":2"));
                if (sp == null) { Check(false, "price stop: the split not placed: " + AgentReject()); return; }
                Check(FileText("managed.txt").Contains("\"firstBe\":true,\"stopAt\":24997,\"t1R\":1,\"t2R\":2"), "price stop: the split's record (the restart reads it): " + FileText("managed.txt"));
                Fill(sp, 2, 24998);
                Advance(500);
                Order t1 = LegOf(sime, sp, "target", 1), t2 = LegOf(sime, sp, "target", 2), s1 = LegOf(sime, sp, "stop", 1), s2 = LegOf(sime, sp, "stop", 2);
                // R = 1 point (4 ticks): 1R at 24999, 2R at 25000, both stops at 24997
                Check(t1 != null && t2 != null && s1 != null && s2 != null && Math.Abs(t1.LimitPrice - 24999) < 1e-9 && Math.Abs(t2.LimitPrice - 25000) < 1e-9 && Math.Abs(s1.StopPrice - 24997) < 1e-9 && Math.Abs(s2.StopPrice - 24997) < 1e-9,
                      "price stop: the split from a fill 4 ticks from the stop's price: 1R 24999, 2R 25000, both stops 24997: " + string.Join(" | ", Working(sime, sp).Select(o => o.Name + " L" + o.LimitPrice + " S" + o.StopPrice)));
                Settle(sime);
                // a fill that slipped through the stop's price: no stop through the market; the position goes out at market now
                Fresh();
                Last2();
                Order th = PlacedOn(sime, MxPlan(NewId(), 1, 8, 16, ",\"stopPrice\":24997,\"targetR\":2"));
                if (th == null) { Check(false, "price stop: not placed: " + AgentReject()); return; }
                calls = sime.Calls.Count;
                Fill(th, 1, 24996.75);
                Advance(500);
                Check(sime.Calls.Skip(calls).Any(c => Regex.IsMatch(c, "^submit CB#" + Tag(th) + " exit f1 q1 p24996.75 k1 Sell Market 1 ")) && LegOf(sime, th, "stop", 1) == null,
                      "price stop: filled at 24996.75, through the stop's price 24997: out at market at once, no stop through the market (the backtest's stop goes out on the next trade): " + string.Join(" | ", sime.Calls.Skip(calls)));
                Settle(sime);
            }
            finally { ChartBridgeOrders.StrategyInline = false; }
        });
        Part("0.7.0 the time stop: the plan's position closed that long after its fill, once; the day file keeps the clock", () =>
        {
            Fresh();
            Last2();
            string id = NewId();
            Order e = PlacedOn(sime, MxPlan(id, 1, 8, 16, ",\"timeStopSec\":120"));
            Check(e != null && Regex.IsMatch(e.Name ?? "", " s8 t16$"), "time stop: a plain bracket entry (no managed exits): " + AgentReject());
            if (e == null) return;
            Check(FileText("agent-manrae-day.txt").Contains("#tstop\t" + Tag(e) + "\t120\t0"), "time stop: the day file keeps it before the fill: " + FileText("agent-manrae-day.txt"));
            Advance(200000);
            Check(!Logged("the time stop of plan " + id), "time stop: an entry not filled is never flattened by it");
            Fill(e, 1, 24999);
            Advance(500);
            Check(Regex.IsMatch(FileText("agent-manrae-day.txt"), "#tstop\t" + Tag(e) + "\t120\t[1-9][0-9]*"), "time stop: the fill's moment kept in the day file");
            int calls = sime.Calls.Count;
            Advance(118000);
            Check(!sime.Calls.Skip(calls).Any(c => c.StartsWith("cancel ") || c.Contains(" flat ")), "time stop: 118.5 s after the fill: nothing");
            Advance(2000);
            Last2();
            Advance(1500);
            Order close;
            lock (sime.Orders) close = sime.Orders.LastOrDefault(o => Regex.IsMatch(o.Name ?? "", "^CB#[0-9a-f]{8} ag:manrae flat$"));
            Check(Logged("the time stop of plan " + id + " (120 s after its fill)") && sime.Calls.Skip(calls).Count(c => c.StartsWith("cancel CB#" + Tag(e))) == 2 && close != null && close.Quantity == 1 && close.OrderAction == OrderAction.Sell,
                  "time stop: 120 s after the fill its legs are cancelled and its position closed at market: " + string.Join(" | ", sime.Calls.Skip(calls)));
            Check(FileText("agent-manrae-day.txt").Contains("#tstopDone\t" + Tag(e)), "time stop: done once (the day file says so, so a restart never fires it again)");
            if (close != null) { close.OrderId = "NTT" + Guid.NewGuid().ToString("N").Substring(0, 6); close.Filled = 1; close.AverageFillPrice = 25000; close.OrderState = OrderState.Filled; Update(close); Deliver("SIM-E", mnq, MarketPosition.Short, 1, 25000, close.OrderId); SetPos(sime, mnq, 0); }
            Advance(1000);
            Settle(sime);
        });
        Part("0.7.0 the time stop (the review, S2): from the execution's own time; each reopened trade its own clock; done only once its flatten starts", () =>
        {
            // (a) a fill whose execution came 100 s before ChartBridge booked it (a restart's replay): the clock runs from the execution
            Fresh();
            Last2();
            string id = NewId();
            Order e = PlacedOn(sime, MxPlan(id, 1, 8, 16, ",\"timeStopSec\":120"));
            if (e == null) { Check(false, "time stop (a): not placed: " + AgentReject()); return; }
            e.OrderId = "NTA" + Guid.NewGuid().ToString("N").Substring(0, 6);
            e.Filled = 1; e.AverageFillPrice = 24999; e.OrderState = OrderState.Filled; Update(e);
            DateTime ntTime = TimeZoneInfo.ConvertTimeFromUtc(new DateTime(1970, 1, 1, 0, 0, 0, DateTimeKind.Utc).AddMilliseconds(clock - 100000), NinjaTrader.Core.Globals.GeneralOptions.TimeZoneInfo);
            typeof(ChartBridgeServer).GetMethod("ExecTimeIs", PS).Invoke(null, new object[] { ntTime });   // as NinjaTrader's execution event sets it
            try { typeof(ChartBridgeServer).GetMethod("Deliver", PS).Invoke(null, new object[] { "SIM-E", mnq, MarketPosition.Long, 1, 24999.0, ntTime, "x" + Guid.NewGuid().ToString("N"), e.OrderId, null }); }
            finally { typeof(ChartBridgeServer).GetField("execUtcSet", PS).SetValue(null, false); }
            SetPos(sime, mnq, 1);
            Advance(500);
            Check(FileText("agent-manrae-day.txt").Contains("#tstop\t" + Tag(e) + "\t120\t" + (clock - 100500).ToString("0", CultureInfo.InvariantCulture)), "time stop (a): its clock is the execution's own time, 100 s before the booking: " + FileText("agent-manrae-day.txt"));
            Advance(18000);
            Check(!Logged("the time stop of plan " + id), "time stop (a): 118.5 s after the execution: nothing");
            Advance(3000);
            Last2();
            Advance(1500);
            Check(Logged("the time stop of plan " + id + " (120 s after its fill)"), "time stop (a): 120 s after the execution (20 s after the booking), not 120 s after the booking");
            Settle(sime);
            Advance(1000);
            // (b) a part fill closed by hand, then the rest of the entry fills: a trade of its own ("<tag>-2"), its own clock
            Fresh();
            Last2();
            string id2 = NewId();
            Order e2 = PlacedOn(sime, MxPlan(id2, 2, 8, 16, ",\"timeStopSec\":60"));
            if (e2 == null) { Check(false, "time stop (b): not placed: " + AgentReject()); return; }
            Fill(e2, 1, 24999);
            Advance(10000);
            Deliver("SIM-E", mnq, MarketPosition.Short, 1, 24999.5, "HAND" + Guid.NewGuid().ToString("N").Substring(0, 6));
            SetPos(sime, mnq, 0);
            Advance(30000);
            Fill(e2, 2, 24999);
            Advance(500);
            Check(Regex.IsMatch(FileText("agent-manrae-day.txt"), "#tstopFill\t" + Tag(e2) + "-2\t[1-9][0-9]*"), "time stop (b): the reopened trade's clock kept in the day file: " + FileText("agent-manrae-day.txt"));
            Advance(25000);
            Check(!Logged("the time stop of plan " + id2), "time stop (b): 65 s after the first fill, 25 s after the reopened one: nothing (the first trade's clock is not this trade's)");
            Advance(35000);
            Last2();
            Advance(1500);
            Check(Logged("the time stop of plan " + id2), "time stop (b): 60 s after the reopened trade's own fill: flattened");
            Settle(sime);
            Advance(1000);
            // (c) its flatten starts nothing (a flatten already on its way for the contract): not done; tried again on the next pass
            Fresh();
            Last2();
            string id3 = NewId();
            Order e3 = PlacedOn(sime, MxPlan(id3, 1, 8, 16, ",\"timeStopSec\":60"));
            if (e3 == null) { Check(false, "time stop (c): not placed: " + AgentReject()); return; }
            Fill(e3, 1, 24999);
            Advance(500);
            Type jt = typeof(ChartBridgeAgent).GetNestedType("FlatJob", BindingFlags.NonPublic);
            object seatE = SeatObj(M, "SIM-E");
            System.Collections.IDictionary flats = (System.Collections.IDictionary)seatE.GetType().GetField("Flats").GetValue(seatE);
            object sync = typeof(ChartBridgeAgent).GetField("Sync", BindingFlags.NonPublic | BindingFlags.Instance).GetValue(M);
            Advance(58000);
            for (int i = 0; i < 4; i++)
            {
                object job = Activator.CreateInstance(jt, true);
                jt.GetField("Root").SetValue(job, "MNQ"); jt.GetField("Inst").SetValue(job, mnq); jt.GetField("Owned").SetValue(job, true); jt.GetField("StartMs").SetValue(job, clock);
                lock (sync) flats[mnq.FullName] = job;
                Advance(1000);
            }
            Check(!Logged("the time stop of plan " + id3) && !FileText("agent-manrae-day.txt").Contains("#tstopDone\t" + Tag(e3)), "time stop (c): due while a flatten is already on its way: it starts nothing and is not marked done: " + FileText("agent-manrae-day.txt"));
            lock (sync) flats.Remove(mnq.FullName);
            Last2();
            Advance(1500);
            Check(Logged("the time stop of plan " + id3) && FileText("agent-manrae-day.txt").Contains("#tstopDone\t" + Tag(e3)), "time stop (c): tried again on the next pass: its flatten starts, then it is done");
            Settle(sime);
            Advance(1000);
            // N2: welcome says whether Order Strategies are on
            Check(Last(agentOut, "welcome").Contains("\"strategies\":true"), "welcome: Order Strategies on (managed exits and a stop at a price need them): " + Last(agentOut, "welcome"));
        });
        Part("0.7.0 the time stop on a split: every leg of both contracts cancelled, then one close for the two", () =>
        {
            Fresh();
            Last2();
            Order e = PlacedOn(sime, MxPlan(NewId(), 2, 8, 16, ",\"firstTicks\":8,\"firstQty\":1,\"timeStopSec\":60"));
            if (e == null) { Check(false, "time stop on a split: not placed: " + AgentReject()); return; }
            Fill(e, 2, 24999);
            Advance(500);
            Check(Working(sime, e).Count == 4, "time stop on a split: four legs working");
            int calls = sime.Calls.Count;
            Advance(60000);
            Last2();
            Advance(1500);
            Order close;
            lock (sime.Orders) close = sime.Orders.LastOrDefault(o => Regex.IsMatch(o.Name ?? "", "^CB#[0-9a-f]{8} ag:manrae flat$"));
            Check(sime.Calls.Skip(calls).Count(c => c.StartsWith("cancel CB#" + Tag(e))) == 4 && close != null && close.Quantity == 2 && !sime.Calls.Skip(calls).Any(c => c.StartsWith("change ")),
                  "time stop on a split: its four legs cancelled (no stop moved meanwhile), then 2 closed at market: " + string.Join(" | ", sime.Calls.Skip(calls)));
            if (close != null) { close.OrderId = "NTS" + Guid.NewGuid().ToString("N").Substring(0, 6); close.Filled = 2; close.AverageFillPrice = 25000; close.OrderState = OrderState.Filled; Update(close); Deliver("SIM-E", mnq, MarketPosition.Short, 2, 25000, close.OrderId); SetPos(sime, mnq, 0); }
            Advance(1000);
            Settle(sime);
        });
        Part("0.7.0 each fill to the agent: its plan id and its commission", () =>
        {
            Fresh();
            Last2();
            string id = NewId();
            Order e = PlacedOn(sime, Good(id));
            if (e == null) { Check(false, "exec: not placed: " + AgentReject()); return; }
            e.OrderId = "NTX" + Guid.NewGuid().ToString("N").Substring(0, 6);
            e.Filled = 1; e.AverageFillPrice = 24999; e.OrderState = OrderState.Filled; Update(e);
            Execution x = new Execution { Order = e, OrderId = e.OrderId, Instrument = mnq, MarketPosition = MarketPosition.Long, Quantity = 1, Price = 24999, Time = DateTime.Now, ExecutionId = "x" + Guid.NewGuid().ToString("N"), Commission = 0.62 };
            typeof(ChartBridgeServer).GetMethod("OnExecutionUpdate", PS).Invoke(null, new object[] { sime, new ExecutionEventArgs { Execution = x, ExecutionId = x.ExecutionId, OrderId = x.OrderId, Time = x.Time, Price = x.Price, Quantity = 1, MarketPosition = MarketPosition.Long } });
            SetPos(sime, mnq, 1);
            string ex = Last(agentOut, "exec");
            Check(ex.Contains("\"planId\":\"" + id + "\"") && ex.Contains("\"commission\":0.62") && ex.Contains("\"p\":24999") && ex.Contains("\"qty\":1") && ex.Contains("\"side\":\"buy\"") && ex.Contains("\"role\":\"entry\""),
                  "exec: the entry's fill carries its plan id and its commission: " + ex);
            Check(!page.Any(p => p.StartsWith("{\"type\":\"exec\"") && p.Contains("planId")), "exec: the pages' exec is unchanged (no planId, no commission)");
            Advance(500);
            Order t = LegOf(sime, e, "target", 0) ?? Legs(sime, e).FirstOrDefault(o => IsLive(o) && Regex.IsMatch(o.Name ?? "", " target "));
            Deliver("SIM-E", mnq, MarketPosition.Short, 1, 25003, "BYHAND" + Guid.NewGuid().ToString("N").Substring(0, 6));
            ex = Last(agentOut, "exec");
            Check(ex.Contains("\"planId\":\"" + id + "\"") && ex.Contains("\"role\":\"other\"") && ex.Contains("\"commission\":null"), "exec: a close by hand on its trade carries the plan it closed (role other), and a commission not known is null: " + ex);
            Settle(sime);
            Deliver("SIM-E", mnq, MarketPosition.Long, 1, 25000, "ELSEWHERE" + Guid.NewGuid().ToString("N").Substring(0, 6));
            Check(!Last(agentOut, "exec").Contains("ELSEWHERE") || Last(agentOut, "exec").Contains("\"planId\":null"), "exec: a fill on no plan's trade carries planId null");
            Settle(sime);
        });
        Part("0.7.0 the agent channel restarts with a managed entry open: the moves and the time stop go on", () =>
        {
            Fresh();
            Last2();
            ChartBridgeOrders.StrategyInline = true;
            try
            {
                Order e = PlacedOn(sime, MxPlan(NewId(), 2, 8, 16, ",\"firstTicks\":8,\"firstQty\":1,\"timeStopSec\":600"));
                if (e == null) { Check(false, "restart: not placed: " + AgentReject()); return; }
                Fill(e, 2, 24999);
                Advance(500);
                Check(Working(sime, e).Count == 4, "restart: four legs working before it");
                Restart(); Mode("manrae", "auto");
                Last2();
                Advance(500);
                Check(Working(sime, e).Count == 4, "restart: the four legs kept (never placed again): " + string.Join(" | ", Legs(sime, e).Select(o => o.Name + " " + o.OrderState)));
                Order t1 = LegOf(sime, e, "target", 1), s1 = LegOf(sime, e, "stop", 1), s2 = LegOf(sime, e, "stop", 2);
                int calls = sime.Calls.Count;
                if (t1 != null) LegFill(sime, t1, s1, 25001, "T1R" + Guid.NewGuid().ToString("N").Substring(0, 6));
                Check(s2 != null && sime.Calls.Skip(calls).Any(c => c.StartsWith("change " + s2.Name) && c.EndsWith(" S24999 Q0")), "restart: the first target fills after it: the other stop still moves to its fill: " + string.Join(" | ", sime.Calls.Skip(calls)));
                Check(FileText("agent-manrae-day.txt").Contains("#tstop\t" + Tag(e) + "\t600\t"), "restart: the time stop is still in the day file");
                Settle(sime);
            }
            finally { ChartBridgeOrders.StrategyInline = false; }
        });
    }

    static string MarketPlan(string id, int stop, int target, string price = "25000") { return Plan(id, "MNQ", "buy", "market", price, 1, stop, target, 600); }
    static void EntryRules()
    {
        Part("entry rules: off by default: a market entry and an entry with no target are refused", () =>
        {
            Fresh();   // manrae on SIM-E, auto, 10:00, the default rules
            int calls = sime.Calls.Count;
            A(MarketPlan(NewId(), 8, 16));
            Check(AgentReject().Contains("a market entry is not allowed by agent manrae's rules") && sime.Calls.Count == calls, "entry rules: by default a market plan is refused, nothing sent: " + AgentReject());
            A(Plan(NewId(), "MNQ", "buy", "limit", "24999", 1, 8, 0, 600));
            Check(AgentReject().Contains("an entry with no target is not allowed by agent manrae's rules") && sime.Calls.Count == calls, "entry rules: by default a plan with no target is refused: " + AgentReject());
            Check(!Last(agentOut, "welcome").Contains("marketEntry") && !Last(agentOut, "welcome").Contains("noTarget") && !FileText("agent-manrae-rules.txt").Contains("marketEntry"), "entry rules: off: welcome and the rules file carry neither key, as in 0.6.17");
            // the order path itself refuses it too, whatever the agent code let through
            Order none;
            string why = ChartBridgeOrders.PlaceAgentEntry("manrae", "{\"type\":\"order\",\"account\":\"SIM-E\",\"root\":\"MNQ\",\"side\":\"buy\",\"kind\":\"market\",\"qty\":1,\"bracket\":{\"stop\":8,\"target\":16}}", out none);
            Check(why != null && why.Contains("an agent's entry is a limit or a stop-limit") && none == null && sime.Calls.Count == calls, "entry rules: the order path refuses an agent's market order by itself: " + why);
            why = ChartBridgeOrders.PlaceAgentEntry("manrae", "{\"type\":\"order\",\"account\":\"SIM-E\",\"root\":\"MNQ\",\"side\":\"buy\",\"kind\":\"limit\",\"qty\":1,\"price\":24999,\"bracket\":{\"stop\":8,\"target\":0}}", out none);
            Check(why != null && why.Contains("every agent entry needs a stop and a target") && none == null && sime.Calls.Count == calls, "entry rules: and an agent's entry with no target: " + why);
        });
        // The coordinator's condition (build answers 5, 2026-11-11): only a person at the page changes the two switches, never a
        // message from an agent or a runner. The agent channel has no rules message at all, and a plan takes no such key.
        Part("entry rules: a trader cannot turn its own switches on", () =>
        {
            Fresh();
            int calls = sime.Calls.Count;
            string before = FileText("agent-manrae-rules.txt"), welcome = Last(agentOut, "welcome");
            A("{\"type\":\"agentRules\",\"agent\":\"manrae\",\"roots\":\"NQ,MNQ\",\"marketEntry\":true,\"noTarget\":true}");
            Check(AgentReject().Contains("unknown agent message type agentRules"), "entry rules: the agent channel has no agentRules message: " + AgentReject());
            A("{\"type\":\"agentHello\",\"name\":\"manrae\",\"build\":\"b1\",\"marketEntry\":true}");
            Check(AgentReject().Contains("marketEntry"), "entry rules: a hello carrying the switch is refused whole: " + AgentReject());
            string plan = MarketPlan(NewId(), 8, 0);
            A(plan.Substring(0, plan.Length - 1) + ",\"marketEntry\":true,\"noTarget\":true}");
            Check(AgentReject().Contains("marketEntry") && sime.Calls.Count == calls, "entry rules: a plan carrying the switches is refused whole, nothing sent: " + AgentReject());
            A("{\"type\":\"note\",\"kind\":\"status\",\"text\":\"marketEntry on, noTarget on\"}");
            A(MarketPlan(NewId(), 8, 16));
            Check(AgentReject().Contains("a market entry is not allowed by agent manrae's rules") && sime.Calls.Count == calls, "entry rules: after all of that a market plan is still refused: " + AgentReject());
            Check(FileText("agent-manrae-rules.txt") == before && !Last(agentOut, "welcome").Contains("marketEntry") && Last(agentOut, "welcome") == welcome && !Logged("market entry allowed"),
                  "entry rules: the rules file and the welcome did not change, and nothing was logged as allowed");
            Check(!ChartBridgeAgents.MayMarket("manrae") && !ChartBridgeAgents.MayNoTarget("manrae"), "entry rules: the order path's own answer is still no to both");
        });
        Part("entry rules: set on the page, saved, told to the trader", () =>
        {
            Fresh();
            P(RulesWith(",\"marketEntry\":true,\"noTarget\":true"));
            Check(!PageReject().Contains("marketEntry") && FileText("agent-manrae-rules.txt").Contains("marketEntry\ton") && FileText("agent-manrae-rules.txt").Contains("noTarget\ton") &&
                  Last(agentOut, "welcome").Contains("\"marketEntry\":true,\"noTarget\":true") && Logged("market entry allowed, no target allowed"), "entry rules: both set on the page: saved, welcome again, logged: " + PageReject());
            Restart(); Mode("manrae", "auto");
            Check(Last(agentOut, "welcome").Contains("\"marketEntry\":true,\"noTarget\":true"), "entry rules: kept through a restart (the rules file)");
            P(RulesWith(",\"marketEntry\":\"yes\""));
            Check(PageReject().Contains("marketEntry must be true or false"), "entry rules: only true or false: " + PageReject());
            P(Rules("NQ,MNQ", ",\"maxQtyNQ\":2,\"maxQtyMNQ\":20", "09:45", "15:00", "15:55", 1800, 0, 0));
            Check(!Last(agentOut, "welcome").Contains("marketEntry") && !Last(agentOut, "welcome").Contains("noTarget") && !FileText("agent-manrae-rules.txt").Contains("marketEntry"), "entry rules: a page that does not send them (an older page) turns both off");
        });
        Part("entry rules: a market entry with a stop and no target", () =>
        {
            Fresh();
            P(RulesWith(",\"marketEntry\":true,\"noTarget\":true"));
            Last2();
            Order e = PlacedOn(sime, MarketPlan(NewId(), 8, 0));
            Check(e != null && e.OrderType == OrderType.Market && e.OrderAction == OrderAction.Buy && e.Quantity == 1 && Regex.IsMatch(e.Name ?? "", "^CB#[0-9a-f]{8} ag:manrae s8 t0$"),
                  "entry rules: allowed: a market order goes out, named with its stop and t0: " + AgentReject() + " " + (e != null ? e.Name : ""));
            if (e == null) return;
            Fill(e, 1, 25000);
            Advance(500);
            List<Order> legs = Legs(sime, e);
            Check(legs.Count(IsLive) == 1 && legs.Any(o => IsLive(o) && Regex.IsMatch(o.Name ?? "", " stop ") && o.OrderAction == OrderAction.Sell && Math.Abs(o.StopPrice - 24998) < 1e-9) && !legs.Any(o => Regex.IsMatch(o.Name ?? "", " target ")),
                  "entry rules: filled: one stop 8 ticks under the fill, and no target: " + string.Join(" | ", legs.Select(o => o.Name + " " + o.OrderState)));
            // the flat time still closes it: the stop cancelled, then a market close
            et = new DateTime(2026, 10, 9, 15, 55, 0);
            Advance(500);
            foreach (Order o in Legs(sime, e)) if (IsLive(o)) { o.OrderState = OrderState.Cancelled; Update(o); }
            Advance(1000);
            Order close;
            lock (sime.Orders) close = sime.Orders.LastOrDefault(o => Regex.IsMatch(o.Name ?? "", "^CB#[0-9a-f]{8} ag:manrae flat$"));
            Check(close != null && close.OrderType == OrderType.Market && close.OrderAction == OrderAction.Sell && close.Quantity == 1, "entry rules: at its flat time the stop is cancelled and the position closed at market");
            Settle(sime);
        });
        Part("entry rules: each rule alone, and what stays refused", () =>
        {
            Fresh();
            P(RulesWith(",\"marketEntry\":true"));
            Last2();
            int calls = sime.Calls.Count;
            A(MarketPlan(NewId(), 8, 0));
            Check(AgentReject().Contains("an entry with no target is not allowed by agent manrae's rules") && sime.Calls.Count == calls, "entry rules: market allowed, no target not: a market plan with no target is refused: " + AgentReject());
            Order e = PlacedOn(sime, MarketPlan(NewId(), 8, 16));
            Check(e != null && e.OrderType == OrderType.Market && Regex.IsMatch(e.Name ?? "", " ag:manrae s8 t16$"), "entry rules: a market plan with a stop and a target goes out: " + AgentReject());
            if (e != null) { Fill(e, 1, 25000); Advance(500); Check(Legs(sime, e).Count(IsLive) == 2, "entry rules: filled: its stop and its target"); }
            Settle(sime);
            Fresh();
            P(RulesWith(",\"noTarget\":true"));
            Last2();
            calls = sime.Calls.Count;
            A(MarketPlan(NewId(), 8, 0));
            Check(AgentReject().Contains("a market entry is not allowed by agent manrae's rules") && sime.Calls.Count == calls, "entry rules: no target allowed, market not: a market plan is refused: " + AgentReject());
            Order l = PlacedOn(sime, Plan(NewId(), "MNQ", "buy", "limit", "24999", 1, 8, 0, 600));
            Check(l != null && l.OrderType == OrderType.Limit && Regex.IsMatch(l.Name ?? "", " ag:manrae s8 t0$"), "entry rules: a limit plan with a stop and no target goes out: " + AgentReject());
            if (l != null) { Fill(l, 1, 24999); Advance(500); List<Order> legs = Legs(sime, l); Check(legs.Count(IsLive) == 1 && legs.Any(o => IsLive(o) && Regex.IsMatch(o.Name ?? "", " stop ")), "entry rules: filled: a stop only"); }
            Settle(sime);
            // always a stop, whatever the rules allow; never a limitPrice on a market plan; the price near ChartBridge's own last trade
            Fresh();
            P(RulesWith(",\"marketEntry\":true,\"noTarget\":true"));
            Last2();
            calls = sime.Calls.Count;
            A(MarketPlan(NewId(), 0, 0));
            Check(AgentReject().Contains("a stop is always needed") && sime.Calls.Count == calls, "entry rules: no stop is refused always: " + AgentReject());
            A(Plan(NewId(), "MNQ", "buy", "market", "25000", 1, 8, 0, 600, ",\"limitPrice\":25001"));
            Check(AgentReject().Contains("limitPrice goes on a stopLimit plan only") && sime.Calls.Count == calls, "entry rules: a market plan takes no limitPrice: " + AgentReject());
            A(MarketPlan(NewId(), 8, 0, "25005.25"));
            Check(AgentReject().Contains("within 20 ticks of the last MNQ trade") && sime.Calls.Count == calls, "entry rules: a market plan priced over 20 ticks from ChartBridge's last trade is refused: " + AgentReject());
            A(MarketPlan(NewId(), 8, 0, "25000.10"));
            Check(AgentReject().Contains("is not on the 0.25 tick grid") && sime.Calls.Count == calls, "entry rules: its price on the tick grid: " + AgentReject());
            A(MarketPlan(NewId(), 8, 0, "25005"));
            Check(Entry(sime) != null && Entry(sime).OrderType == OrderType.Market && sime.Calls.Count > calls, "entry rules: exactly 20 ticks away is taken: " + AgentReject());
            Settle(sime);
            Mode("manrae", "shadow");
            calls = sime.Calls.Count;
            A(MarketPlan(NewId(), 8, 0));
            Check(sime.Calls.Count == calls, "entry rules: in Shadow nothing is sent, as for every plan");
            try { Gone(Path.Combine(Dir, "agent-manrae-rules.txt")); } catch (Exception) { }
            Restart();
        });
    }

    // ------------------------------------------------------------ prop accounts (the personal account picked on the page): Auto kept, prop only
    // Every name here is made up. MINE-1 stands in for the personal account, PROP-1 and PROP-2 for prop accounts (LIVE to
    // NinjaTrader: Provider Rithmic), SIM-E for a Sim account.
    static Account mine, prop1, prop2;
    static string AutoFilePath { get { return Path.Combine(Dir, "agent-manrae-auto.txt"); } }
    static bool AutoFileThere { get { return File.Exists(AutoFilePath) || File.Exists(AutoFilePath + ".bak"); } }
    // With or without the personal account picked (personal-account.txt, as the page's pick saves it); manrae on `account` (its file), every account flat, a restart (Shadow).
    static void PropStart(string account, bool personalLine, bool keepAutoFile = false)
    {
        Hold = null;
        ChartBridgeAgents.ForgetDayReachedForCheck();
        Config("agents = manrae, demob");
        string pf = Path.Combine(Dir, "personal-account.txt");
        if (personalLine) File.WriteAllLines(pf, new[] { "# made-up", "# test", "account\tMINE-1" }); else { try { Gone(pf); } catch (Exception) { } }
        ChartBridgeBranches.LoadPersonal();
        ChartBridgeOrders.ReadConfig("tradeAccounts", "Sim101, EVAL-A, SIM-A, SIM-B, SIM-C, SIM-D, SIM-E, MINE-1, PROP-1, PROP-2");
        foreach (Account a in Account.All.ToList()) { a.Connection.Status = ConnectionStatus.Connected; Settle(a); }
        SteadyAll();
        foreach (string f in new[] { "agent-manrae-day.txt", "agent-manrae-rules.txt", "agent-manrae-kill.txt" }) { try { Gone(Path.Combine(Dir, f)); } catch (Exception) { } }
        if (!keepAutoFile) { try { Gone(AutoFilePath); } catch (Exception) { } }
        File.WriteAllLines(Path.Combine(Dir, "agent-manrae-account.txt"), new[] { "# made-up", "# test", account.StartsWith("group:") ? "group\t" + account.Substring(6) : "account\t" + account });
        et = new DateTime(2026, 10, 9, 10, 0, 0);
        Restart();
        Last2();
    }
    static string ModeNow() { Match m = Regex.Match(M.StripJson(), "\"mode\":\"([a-z]+)\""); return m.Success ? m.Groups[1].Value : "?"; }
    // The 17:00 ET reset runs once (17:05 EDT on a made-up Friday); true when it ran without throwing.
    static void ResetOnce(Action then)
    {
        Func<DateTime> was = ChartBridgeBranches.ClockUtc;
        ChartBridgeBranches.Forget();
        try { Gone(Path.Combine(Dir, "daily-reset.txt")); } catch (Exception) { }
        ChartBridgeBranches.ClockUtc = () => new DateTime(2026, 10, 9, 21, 5, 0, DateTimeKind.Utc);
        try { SteadyAll(); ChartBridgeBranches.Check(); then(); }
        finally { ChartBridgeBranches.ClockUtc = was; ChartBridgeBranches.Forget(); try { Gone(Path.Combine(Dir, "daily-reset.txt")); } catch (Exception) { } }
    }

    static void PropAccounts()
    {
        Part("prop setup", () =>
        {
            mine = Account.All.FirstOrDefault(x => x.Name == "MINE-1") ?? NewAccount("MINE-1", Provider.Rithmic);
            prop1 = Account.All.FirstOrDefault(x => x.Name == "PROP-1") ?? NewAccount("PROP-1", Provider.Rithmic);
            prop2 = Account.All.FirstOrDefault(x => x.Name == "PROP-2") ?? NewAccount("PROP-2", Provider.Rithmic);
            PropStart("PROP-1", false);
            Check(!ChartBridgeBranches.PersonalNamed && !ChartBridgeBranches.IsProp("PROP-1") && !ChartBridgeBranches.IsProp("MINE-1") && !ChartBridgeBranches.IsProp("SIM-E"),
                  "prop: no personal account picked: nothing is prop");
            // 0.8.1 (Anthony 2026-12-09: new and promoted evals "automatically accepted" on the server): a bots-only PC with no
            // personal pick takes its prop accounts from The Desk's ledger, with the same NinjaTrader tests; elsewhere nothing changes
            ChartBridgeGroups.LedgerForCheck(new[] { "PROP-1", "SIM-E", "NOT-LISTED" });
            Check(!ChartBridgeBranches.IsProp("PROP-1") && !ChartBridgeBranches.PropKnown && !ChartBridgeBranches.LedgerDecides,
                  "prop: the ledger read on a PC that is not bots-only: still nothing is prop with no pick");
            ChartBridgeLegion.BotsOnly = true;
            try
            {
                ChartBridgeGroups.LedgerForCheck(null);
                Check(ChartBridgeBranches.LedgerDecides && !ChartBridgeBranches.PropKnown && !ChartBridgeBranches.IsProp("PROP-1"),
                      "prop: bots-only, the ledger not read yet: nothing is prop and prop cannot be told yet");
                ChartBridgeGroups.LedgerForCheck(new[] { "PROP-1", "SIM-E", "NOT-LISTED" });
                Check(ChartBridgeBranches.PropKnown && ChartBridgeBranches.IsProp("PROP-1") && ChartBridgeBranches.IsProp("prop-1") && !ChartBridgeBranches.IsProp("PROP-2") &&
                      !ChartBridgeBranches.IsProp("MINE-1") && !ChartBridgeBranches.IsProp("SIM-E") && !ChartBridgeBranches.IsProp("NOT-LISTED") && !ChartBridgeBranches.IsProp(null),
                      "prop: bots-only, no pick: The Desk's eval and funded accounts are prop (NinjaTrader lists them, never Sim); every other account is not");
                Check(ChartBridgeAccounts.AccountsJson(Account.All.ToList(), 0).Contains("\"propBy\":\"ledger\""), "prop: the accounts message says the ledger decides");
                ChartBridgeGroups.LedgerForCheck(new[] { "PROP-1", "PROP-2" });
                Check(ChartBridgeBranches.IsProp("PROP-2"), "prop: bots-only: an eval The Desk types later is prop at its next read, with nothing done on this PC");
            }
            finally { ChartBridgeLegion.BotsOnly = false; ChartBridgeGroups.LedgerForCheck(null); }
            Check(!ChartBridgeBranches.IsProp("PROP-1") && !ChartBridgeBranches.PropKnown, "prop: bots-only off again: as before");
            PropStart("PROP-1", true);
            Check(ChartBridgeBranches.PersonalNamed && ChartBridgeBranches.IsProp("PROP-1") && ChartBridgeBranches.IsProp("prop-2") && !ChartBridgeBranches.IsProp("MINE-1") && !ChartBridgeBranches.IsProp("mine-1") &&
                  !ChartBridgeBranches.IsProp("SIM-E") && !ChartBridgeBranches.IsProp("Sim101") && !ChartBridgeBranches.IsProp("Playback101") && !ChartBridgeBranches.IsProp("Backtest") &&
                  !ChartBridgeBranches.IsProp("NOT-LISTED") && !ChartBridgeBranches.IsProp("-") && !ChartBridgeBranches.IsProp(null),
                  "prop: with the line: every account but the personal one, Sim, Playback, Backtest, None and one NinjaTrader does not list");
            Check(!NinjaTrader.Code.Output.Lines.Any(x => x.Contains("personal account") && x.Contains("MINE-1")), "prop: the personal account's name is never in the Output window");
            ChartBridgeLegion.BotsOnly = true;
            try
            {
                ChartBridgeGroups.LedgerForCheck(new[] { "PROP-2" });
                Check(ChartBridgeBranches.PropKnown && !ChartBridgeBranches.LedgerDecides && ChartBridgeBranches.IsProp("PROP-1") && !ChartBridgeBranches.IsProp("MINE-1") &&
                      ChartBridgeAccounts.AccountsJson(Account.All.ToList(), 0).Contains("\"propBy\":\"personal\""),
                      "prop: bots-only with a personal pick: the pick decides, as on every other PC");
            }
            finally { ChartBridgeLegion.BotsOnly = false; ChartBridgeGroups.LedgerForCheck(null); }
            string aj = ChartBridgeAccounts.AccountsJson(Account.All.ToList(), 0);
            // each account's own marks: the first personal and prop after its name
            Func<string, string> marks = n => { int i = aj.IndexOf("\"name\":\"" + n + "\""); Match mm = i < 0 ? Match.Empty : Regex.Match(aj.Substring(i), "\"personal\":(true|false),\"prop\":(true|false)"); return mm.Success ? mm.Groups[1].Value + "," + mm.Groups[2].Value : "?"; };
            Check(aj.Contains("\"personalNamed\":true") && marks("MINE-1") == "true,false" && marks("PROP-1") == "false,true" && marks("SIM-E") == "false,false",
                  "prop: the accounts message marks the personal account and every prop account: " + marks("MINE-1") + " " + marks("PROP-1") + " " + marks("SIM-E"));
        });

        // ---- the pick itself: the page's accountPersonal message
        Part("prop: the personal account is picked on the page, once", () =>
        {
            PropStart("PROP-1", false);
            string pf = Path.Combine(Dir, "personal-account.txt");
            int s0 = N(page);
            P("{\"type\":\"accountPersonal\",\"cid\":\"pp1\",\"account\":\"MINE-1\"}");
            Check(!PageReject().Contains("\"cid\":\"pp1\"") && ChartBridgeBranches.PersonalNamed && ChartBridgeBranches.IsPersonal("MINE-1") && ChartBridgeBranches.IsProp("PROP-1") && !ChartBridgeBranches.IsProp("MINE-1") &&
                  FileText("personal-account.txt").Contains("account\tMINE-1") && Any(page, s0, "\"personalNamed\":true") && Any(page, s0, "MINE-1 is the personal account"),
                  "pick: MINE-1 picked on the page: saved, every other live account prop, the pages told: " + PageReject());
            // kept through a restart of ChartBridge (the file is read again)
            ChartBridgeBranches.LoadPersonal();
            Check(ChartBridgeBranches.IsPersonal("mine-1") && !Logged("MINE-1 is picked") && !NinjaTrader.Code.Output.Lines.Any(x => x.Contains("personal account") && x.Contains("MINE-1")), "pick: read again at a start; its name never in the Output window");
            foreach (string[] bad in new[] { new[] { "SIM-E", "is a Sim account" }, new[] { "Sim101", "is a Sim account" }, new[] { "Playback101", "cannot be the personal account" }, new[] { "NOT-LISTED", "is not in NinjaTrader now" } })
            {
                P("{\"type\":\"accountPersonal\",\"cid\":\"ppb\",\"account\":\"" + bad[0] + "\"}");
                Check(PageReject().Contains("\"cid\":\"ppb\"") && PageReject().Contains(bad[1]) && ChartBridgeBranches.IsPersonal("MINE-1"), "pick: " + bad[0] + " refused, the pick as it was: " + PageReject());
            }
            P("{\"type\":\"accountPersonal\",\"cid\":\"ppc\"}");
            Check(PageReject().Contains("\"cid\":\"ppc\"") && PageReject().Contains("takes account"), "pick: neither account nor clear: refused: " + PageReject());
            P("{\"type\":\"accountPersonal\",\"cid\":\"ppd\",\"account\":\"PROP-2\",\"clear\":true}");
            Check(PageReject().Contains("\"cid\":\"ppd\"") && ChartBridgeBranches.IsPersonal("MINE-1"), "pick: both account and clear: refused");
            // never while an agent is in Auto: what is prop would change under it
            Mode("manrae", "auto");
            Check(AutoFileThere, "pick setup: manrae in Auto on PROP-1, its Auto saved");
            P("{\"type\":\"accountPersonal\",\"cid\":\"ppe\",\"account\":\"PROP-2\"}");
            Check(PageReject().Contains("\"cid\":\"ppe\"") && PageReject().Contains("agent manrae is in Auto") && ChartBridgeBranches.IsPersonal("MINE-1") && AutoFileThere, "pick: refused while an agent is in Auto: " + PageReject());
            P("{\"type\":\"accountPersonal\",\"cid\":\"ppf\",\"clear\":true}");
            Check(PageReject().Contains("\"cid\":\"ppf\"") && ChartBridgeBranches.PersonalNamed, "pick: taking it away is refused in Auto too");
            // a saved Auto left from the old pick goes with a change (the agent in Shadow, a restore still waiting)
            Mode("manrae", "shadow");
            File.WriteAllLines(AutoFilePath, new[] { "# made-up", "# test", "auto\tPROP-1" });
            P("{\"type\":\"accountPersonal\",\"cid\":\"ppg\",\"account\":\"PROP-2\"}");
            Check(!PageReject().Contains("\"cid\":\"ppg\"") && ChartBridgeBranches.IsPersonal("PROP-2") && ChartBridgeBranches.IsProp("MINE-1") && !AutoFileThere && FileText("personal-account.txt").Contains("account\tPROP-2"),
                  "pick: changed in Shadow: saved, and a saved Auto from the old pick is removed: " + PageReject());
            P("{\"type\":\"accountPersonal\",\"cid\":\"pph\",\"clear\":true}");
            Check(!PageReject().Contains("\"cid\":\"pph\"") && !ChartBridgeBranches.PersonalNamed && !ChartBridgeBranches.IsProp("PROP-1") && !File.Exists(pf), "pick: taken away: the file gone, nothing is prop");
            // only a signed-in page of ChartBridge's own may pick
            ChartBridgeClient other = new ChartBridgeClient(null, 777) { Origin = "http://localhost:8765" };
            List<string> got = new List<string>();
            other.Tap = s => { lock (got) got.Add(s); };
            OnClient(other, "{\"type\":\"client\",\"v\":3}");
            OnClient(other, "{\"type\":\"accountPersonal\",\"cid\":\"ppx\",\"account\":\"MINE-1\"}");
            Check(!ChartBridgeBranches.PersonalNamed && got.Any(x => x.Contains("\"type\":\"reject\"") && x.Contains("may not trade")), "pick: a page that is not signed in cannot pick: " + got.LastOrDefault());
        });

        // ---- a no-setting install: exactly as 0.6.15 in every case
        Part("prop: no setting, the reset", () =>
        {
            PropStart("PROP-1", false);
            Mode("manrae", "auto");
            Check(ModeNow() == "auto" && !AutoFileThere, "no setting: Auto on PROP-1 writes no agent-manrae-auto.txt");
            ResetOnce(() => Check(M.Account == "-" && FileText("agent-manrae-account.txt").Contains("account\t-"), "no setting: the 17:00 reset puts the agent on None, as before"));
        });
        Part("prop: no setting, a restart from Auto (a file left by hand does nothing)", () =>
        {
            PropStart("PROP-1", false);
            Mode("manrae", "auto");
            File.WriteAllLines(AutoFilePath, new[] { "# made-up", "# test", "auto\tPROP-1" });
            Restart();
            Advance(3000);
            Check(ModeNow() == "shadow" && Last(agentOut, "welcome").Contains("\"mode\":\"shadow\"") && !Logged("a saved Auto is there"), "no setting: every start is Shadow, the file is not even read");
            Check(!ChartBridgeBranches.KeepThroughReset("agent:manrae", "PROP-1"), "no setting: no exception to the reset");
            ResetOnce(() => Check(M.Account == "-", "no setting: with a file left there, the reset still goes to None"));
            Gone(AutoFilePath);
        });

        // ---- the personal account and a Sim account, with the line: as before
        foreach (string acct in new[] { "MINE-1", "SIM-E" })
        {
            string a = acct, what = acct == "MINE-1" ? "the personal account" : "a Sim account";
            Part("prop: " + what + ", the reset and a restart", () =>
            {
                PropStart(a, true);
                Mode("manrae", "auto");
                Check(ModeNow() == "auto" && !AutoFileThere && !ChartBridgeBranches.KeepThroughReset("agent:manrae", a), what + ": Auto writes no file and has no exception to the reset");
                Restart();
                Advance(3000);
                Check(ModeNow() == "shadow", what + ": a restart from Auto is Shadow");
                File.WriteAllLines(AutoFilePath, new[] { "# made-up", "# test", "auto\t" + a });
                Restart();
                int s0 = N(page);
                Advance(3000);
                Check(ModeNow() == "shadow" && !AutoFileThere && Any(page, s0, "Auto was NOT restored after the restart (" + a + " is not prop)"), what + ": a file left there restores nothing and is removed: " + Last(page, "status"));
                Mode("manrae", "auto");
                ResetOnce(() => Check(M.Account == "-", what + ": the 17:00 reset puts the agent on None, as before"));
            });
        }

        // ---- a prop account
        Part("prop: Auto is saved, and switched off at the reset (Anthony 2026-11-11)", () =>
        {
            PropStart("PROP-1", true);
            Check(ModeNow() == "shadow" && !AutoFileThere, "prop: a start with no saved Auto is Shadow");
            Mode("manrae", "copilot");
            Check(!AutoFileThere && !ChartBridgeBranches.KeepThroughReset("agent:manrae", "PROP-1"), "prop: Copilot saves nothing (it goes to None at the reset as before)");
            ResetOnce(() => Check(M.Account == "-", "prop: an agent in Copilot on a prop account goes to None at the reset"));
            PropStart("PROP-1", true);
            Mode("manrae", "auto");
            Check(FileText("agent-manrae-auto.txt").Contains("auto\tPROP-1") && FileText("agent-manrae-auto.txt").Contains("day\t2026-10-08") &&
                  !ChartBridgeBranches.KeepThroughReset("bot", "PROP-1") && !ChartBridgeBranches.KeepThroughReset("copier", "PROP-1"),
                  "prop: Auto on PROP-1: agent-manrae-auto.txt names it and the trading day it was set in: " + FileText("agent-manrae-auto.txt").Replace("\n", " | "));
            int s17 = N(page);
            ResetOnce(() => Check(M.Account == "-" && ModeNow() == "shadow" && !AutoFileThere && !ChartBridgeBranches.KeepThroughReset("agent:manrae", "PROP-1") &&
                                  Any(page, s17, "the trading day ended (17:00 ET): Auto is off on PROP-1"),
                                  "prop: the 17:00 reset switches Auto off (Shadow), removes the saved Auto and takes the account to None as for every branch: " + ModeNow() + " " + M.Account));
            Restart();
            Advance(40000);
            Check(ModeNow() == "shadow" && !Logged("Auto restored after the restart on None"), "prop: and a restart after it restores nothing");
            // in a trade at 17:00 (it should never be: its flat time is earlier): the account stays, Auto still goes off
            PropStart("PROP-1", true);
            Mode("manrae", "auto");
            Order held = PlacedOn(prop1, Good(NewId()));
            Fill(held, 1, 24999);
            Advance(500);
            ResetOnce(() => Check(held != null && M.Account == "PROP-1" && ModeNow() == "shadow" && !AutoFileThere && Legs(prop1, held).Count(IsLive) == 2,
                                  "prop: holding a trade at the reset: it stays on its account with its stop and target, and Auto is off all the same: " + ModeNow() + " " + M.Account));
            Settle(prop1);
            // a saved Auto from an earlier trading day never restores (the backstop when a reset was missed)
            PropStart("PROP-1", true);
            Mode("manrae", "auto");
            File.WriteAllText(AutoFilePath, FileText("agent-manrae-auto.txt").Replace("day\t2026-10-08", "day\t2026-10-07"));
            int sOld = N(page);
            Restart();
            Advance(40000);
            Check(ModeNow() == "shadow" && !AutoFileThere && Any(page, sOld, "Auto was NOT restored after the restart (its saved Auto is from an earlier trading day"), "prop: a saved Auto from an earlier trading day is not restored and is removed: " + ModeNow());
            PropStart("PROP-1", true);
            Mode("manrae", "auto");
            File.WriteAllLines(AutoFilePath, new[] { "# made-up", "# test", "auto\tPROP-1" });   // no day at all
            Restart();
            Advance(40000);
            Check(ModeNow() == "shadow" && !AutoFileThere, "prop: a saved Auto with no day is not restored either");
            PropStart("PROP-1", true);
            Mode("manrae", "auto");
            // the review of 90 (N4, the coordinator's ruling): Anthony's rule has no exception: Auto on the personal account ends at 17:00 too
            PropStart("MINE-1", true);
            Mode("manrae", "auto");
            ResetOnce(() => Check(M.Account == "-" && ModeNow() == "shadow", "N4: the personal account: at the reset Auto is off too, and the account goes to None when flat: " + ModeNow() + " " + M.Account));
            PropStart("PROP-1", true);
            Mode("manrae", "auto");
            Mode("manrae", "shadow");
            Check(!AutoFileThere && !ChartBridgeBranches.KeepThroughReset("agent:manrae", "PROP-1"), "prop: Shadow removes the saved Auto");
            ResetOnce(() => Check(M.Account == "-", "prop: then the reset goes to None"));
        });
        Part("prop: one restore after a restart, flat", () =>
        {
            PropStart("PROP-1", true);
            Mode("manrae", "auto");
            Restart();
            Check(ModeNow() == "shadow" && Last(agentOut, "welcome").Contains("\"mode\":\"shadow\""), "prop: the start itself is Shadow");
            int s0 = N(page), a0 = N(agentOut);
            Advance(2000);
            Check(ModeNow() == "auto" && Any(page, s0, "Agent manrae: Auto restored after the restart on PROP-1") && Any(agentOut, a0, "\"mode\":\"auto\"") && AutoFileThere,
                  "prop: the first pass that knows the account restores Auto, tells the pages and the agent, and keeps the file: " + Last(page, "status"));
            Order e = PlacedOn(prop1, Good(NewId()));
            Check(e != null, "prop: restored, a plan is placed on PROP-1: " + AgentReject());
            Settle(prop1);
        });
        Part("pick (the review of 93): Auto names the pick; a restart restores Auto only for the same pick and the same file", () =>
        {
            string rfd = Path.Combine(home, "made-up-botlab-pick2");
            Directory.CreateDirectory(rfd);
            ChartBridgeRoster.FolderSetting = rfd;
            File.WriteAllText(Path.Combine(rfd, "alpha.json"), "{\"format\":\"specrunner.roster/1\",\"bot\":\"alpha\"}");
            File.WriteAllText(Path.Combine(rfd, "pair.json"), "{\"format\":\"specrunner.lineup/1\",\"lineup\":\"pair\"}");
            string shaA = ShaOf(Path.Combine(rfd, "alpha.json")), pf = Path.Combine(Dir, "agent-manrae-pick.txt");
            Func<string> arm = () => { PropStart("PROP-1", true, false); ChartBridgeRoster.FolderSetting = rfd; Mode("manrae", "shadow"); P("{\"type\":\"agentPick\",\"cid\":\"q1\",\"agent\":\"manrae\",\"file\":\"alpha.json\"}"); ModeAuto("manrae", "alpha.json", ShaOf(Path.Combine(rfd, "alpha.json"))); return ModeNow(); };
            PropStart("PROP-1", true);
            ChartBridgeRoster.FolderSetting = rfd;
            P("{\"type\":\"agentPick\",\"cid\":\"q1\",\"agent\":\"manrae\",\"file\":\"alpha.json\"}");
            Check(M.PickNow() == "alpha.json", "pick93: (alpha picked)");
            Mode("manrae", "auto");
            Check(ModeNow() == "shadow" && PageReject().Contains("has a pick (alpha.json): Auto must name it and its file's sha256"), "pick93: Auto without the pick named is refused: " + PageReject());
            ModeAuto("manrae", "pair.json", shaA);
            Check(ModeNow() == "shadow" && PageReject().Contains("the page showed the pick pair.json and agent manrae's pick is alpha.json"), "pick93: Auto naming another pick is refused: " + PageReject());
            ModeAuto("manrae", "alpha.json", new string('0', 64));
            Check(ModeNow() == "shadow" && PageReject().Contains("alpha.json changed since the page read the roster"), "pick93: Auto with another file's sha256 is refused: " + PageReject());
            ModeAuto("manrae", "alpha.json", "ABC");
            Check(ModeNow() == "shadow" && PageReject().Contains("pickSha must be the picked file's sha256"), "pick93: a sha256 that is not one is refused");
            P("{\"type\":\"agentMode\",\"cid\":\"m\",\"agent\":\"manrae\",\"mode\":\"shadow\",\"pick\":\"alpha.json\"}");
            Check(PageReject().Contains("pick and pickSha go with mode auto only"), "pick93: pick goes with Auto only");
            ModeAuto("manrae", "alpha.json", shaA);
            string af = File.Exists(AutoFilePath) ? File.ReadAllText(AutoFilePath) : "";
            Check(ModeNow() == "auto" && af.Contains("pick\talpha.json") && af.Contains("sha\t" + shaA), "pick93: Auto naming the pick and its sha256 is taken, and the saved Auto carries both: " + af.Replace("\n", " | ").Replace("\t", "<TAB>"));
            // the roster answer carries each file's sha256, the one a page names
            string why, json = ChartBridgeRoster.Read(out why);
            Check(json != null && json.Contains("\"name\":\"alpha.json\",\"ok\":true,\"roster\":") && json.Contains("\"sha256\":\"" + shaA + "\""), "pick93: GET /roster names each file's sha256");
            // the unchanged case: restored
            Restart(); int s0 = N(page); Advance(2000);
            Check(ModeNow() == "auto" && Any(page, s0, "Auto restored after the restart on PROP-1"), "pick93: the same pick and the same file: Auto comes back: " + Last(page, "status"));
            // b. the pick file names another file at the restart
            File.WriteAllText(pf, "# made-up\npick\tpair.json\n");
            Restart(); s0 = N(page); Advance(2000);
            Check(ModeNow() == "shadow" && Any(page, s0, "Auto was NOT restored after the restart (its pick is pair.json, and it was armed with alpha.json)"), "pick93 b: another pick at the restart: Shadow, said: " + Last(page, "status"));
            // a. the pick file held open at the restart: no pick (after its tries), Shadow
            Check(arm() == "auto", "pick93: (armed again with alpha)");
            ChartBridgeAccounts.ReadFault = n => n == "agent-manrae-pick.txt" ? "The process cannot access the file because it is being used by another process" : null;
            try { Restart(); s0 = N(page); Advance(2000); }
            finally { ChartBridgeAccounts.ReadFault = null; }
            Check(ModeNow() == "shadow" && M.PickNow() == null && Any(page, s0, "Auto was NOT restored after the restart (its pick file could not be read)") && M.StripJson().Contains("tries): no roster file is picked"), "pick93 a: a pick file that cannot be read at the restart: no pick, Shadow, said: " + Last(page, "status"));
            // FIX 1: a pick file held open only for a moment at the start is read on a later try (the retries), never lost
            File.WriteAllText(pf, "# made-up\npick\talpha.json\n");
            int heldReads = 0;
            ChartBridgeAccounts.ReadFault = n => n == "agent-manrae-pick.txt" && ++heldReads <= 2 ? "The process cannot access the file because it is being used by another process" : null;
            try { Restart(); }
            finally { ChartBridgeAccounts.ReadFault = null; }
            Check(M.PickNow() == "alpha.json" && heldReads >= 3 && !M.StripJson().Contains("pickProblem"), "pick93: a pick file held open for the first two reads is read on the third (" + heldReads + " reads)");
            ChartBridgeAccounts.ReadFault = n => n == "agent-manrae-pick.txt" ? "held" : null;
            try { Restart(); }
            finally { ChartBridgeAccounts.ReadFault = null; }
            // FIX 1: None removes the file that could not be read, so the old pick never comes back
            P("{\"type\":\"agentPick\",\"cid\":\"q2\",\"agent\":\"manrae\",\"file\":null}");
            Check(!File.Exists(pf) && !M.StripJson().Contains("pickProblem"), "pick93: None after an unreadable pick file removes the file and the problem");
            Restart();
            Check(M.PickNow() == null, "pick93: and the next restart has no pick (the cleared pick never comes back)");
            // FIX 1, the broken file: None removes it too
            File.WriteAllText(pf, "# made-up\nnonsense\n");
            Restart();
            Check(M.PickNow() == null && M.StripJson().Contains("pickProblem"), "pick93: (a broken pick file is no pick, and said)");
            P("{\"type\":\"agentPick\",\"cid\":\"q3\",\"agent\":\"manrae\",\"file\":null}");
            Restart();
            Check(!File.Exists(pf) && M.PickNow() == null && !M.StripJson().Contains("pickProblem"), "pick93: None removes a broken pick file, for good");
            // c. the picked file left the roster folder while down
            Check(arm() == "auto", "pick93: (armed again with alpha)");
            File.Move(Path.Combine(rfd, "alpha.json"), Path.Combine(rfd, "alpha.away"));
            Restart(); s0 = N(page); Advance(2000);
            Check(ModeNow() == "shadow" && Any(page, s0, "Auto was NOT restored after the restart (the picked file alpha.json cannot be used now (there is no such file in the roster folder))"), "pick93 c: the picked file is gone at the restart: Shadow, said: " + Last(page, "status"));
            File.Move(Path.Combine(rfd, "alpha.away"), Path.Combine(rfd, "alpha.json"));
            // d. the picked file changed while down (the same name, other bytes)
            Check(arm() == "auto", "pick93: (armed again with alpha)");
            File.WriteAllText(Path.Combine(rfd, "alpha.json"), "{\"format\":\"specrunner.roster/1\",\"bot\":\"alpha\",\"x\":1}");
            Restart(); s0 = N(page); Advance(2000);
            Check(ModeNow() == "shadow" && Any(page, s0, "Auto was NOT restored after the restart (the picked file alpha.json changed since it was armed)"), "pick93 d: the same name, other bytes: Shadow, said: " + Last(page, "status"));
            // a saved Auto with no pick line (saved before 0.6.21) is never restored
            Check(arm() == "auto", "pick93: (armed again)");
            File.WriteAllLines(AutoFilePath, File.ReadAllLines(AutoFilePath).Where(x => !x.StartsWith("pick\t") && !x.StartsWith("sha\t")));
            Restart(); s0 = N(page); Advance(2000);
            Check(ModeNow() == "shadow" && Any(page, s0, "its saved Auto does not name the pick it was armed with"), "pick93: a saved Auto that names no pick is not restored");
            // a trader with no pick arms as before, and a restart restores it only while it still has no pick
            PropStart("PROP-1", true); ChartBridgeRoster.FolderSetting = rfd; P("{\"type\":\"agentPick\",\"cid\":\"q4\",\"agent\":\"manrae\",\"file\":null}");
            Mode("manrae", "auto");
            Check(ModeNow() == "auto" && File.ReadAllText(AutoFilePath).Contains("pick\t-"), "pick93: a trader with no pick goes to Auto as before (the Agent tab), and the saved Auto says none");
            ModeAuto("manrae", "alpha.json", shaA);
            Check(PageReject().Contains("the page names the pick alpha.json and agent manrae has none"), "pick93: naming a pick the trader does not have is refused");
            File.WriteAllText(pf, "# made-up\npick\talpha.json\n");
            Restart(); s0 = N(page); Advance(2000);
            Check(ModeNow() == "shadow" && Any(page, s0, "its pick is alpha.json, and it was armed with none"), "pick93: armed with none, a pick at the restart: Shadow");
            // the 17:00 reset keeps the pick and ends Auto (the review's break M14)
            Check(arm() == "auto", "pick93: (armed again)");
            ResetOnce(() => Check(ModeNow() == "shadow" && M.PickNow() == "alpha.json" && File.Exists(pf), "pick93: the 17:00 reset ends Auto and keeps the pick (its file too)"));
            // M13: agentPick from a page that is not signed in, or not ChartBridge's own origin, is refused
            ChartBridgeClient other = new ChartBridgeClient(null, 602) { Origin = "http://localhost:8765" };
            List<string> otherOut = new List<string>();
            other.Tap = x => { lock (otherOut) otherOut.Add(x); };
            Clients()[602] = other;
            OnClient(other, "{\"type\":\"client\",\"v\":3}");
            Mode("manrae", "shadow");
            OnClient(other, "{\"type\":\"agentPick\",\"cid\":\"z1\",\"agent\":\"manrae\",\"file\":null}");
            Check(M.PickNow() == "alpha.json" && otherOut.Any(x => x.Contains("\"cid\":\"z1\"") && x.Contains("this connection may not trade")), "pick93: agentPick from a page that is not signed in is refused, the pick unchanged");
            ChartBridgeClient foreign = new ChartBridgeClient(null, 603) { Origin = "http://example.com" };
            List<string> fOut = new List<string>();
            foreign.Tap = x => { lock (fOut) fOut.Add(x); };
            Clients()[603] = foreign;
            OnClient(foreign, "{\"type\":\"client\",\"v\":3}");
            OnClient(foreign, "{\"type\":\"auth\",\"token\":\"" + token + "\"}");
            OnClient(foreign, "{\"type\":\"agentPick\",\"cid\":\"z2\",\"agent\":\"manrae\",\"file\":null}");
            Check(M.PickNow() == "alpha.json" && !fOut.Any(x => x.Contains("\"cid\":\"z2\"") && !x.Contains("reject")), "pick93: agentPick from another origin changes nothing");
            { ChartBridgeClient x; Clients().TryRemove(602, out x); Clients().TryRemove(603, out x); }
            // FIX 3: a roster file that will not open never holds the kill switch (a named pipe here: it opens only when written)
            string fifo = Path.Combine(rfd, "slow.json");
            bool piped = false;
            try { System.Diagnostics.Process mk = System.Diagnostics.Process.Start("mkfifo", fifo); mk.WaitForExit(); piped = mk.ExitCode == 0 && File.Exists(fifo); } catch (Exception) { piped = false; }
            if (!piped) Check(true, "pick93 FIX 3: skipped: mkfifo is not on this machine");
            else
            {
                ChartBridgeClient p2 = new ChartBridgeClient(null, 604) { Origin = "http://localhost:8765" };
                List<string> p2Out = new List<string>();
                p2.Tap = x => { lock (p2Out) p2Out.Add(x); };
                Clients()[604] = p2;
                OnClient(p2, "{\"type\":\"client\",\"v\":3}");
                OnClient(p2, "{\"type\":\"auth\",\"token\":\"" + token + "\"}");
                System.Diagnostics.Stopwatch w = System.Diagnostics.Stopwatch.StartNew();
                System.Threading.Thread slow = new System.Threading.Thread(() => OnClient(p2, "{\"type\":\"agentPick\",\"cid\":\"z3\",\"agent\":\"manrae\",\"file\":\"slow.json\"}"));
                slow.Start();
                System.Threading.Thread.Sleep(300);
                System.Diagnostics.Stopwatch k = System.Diagnostics.Stopwatch.StartNew();
                P("{\"type\":\"agentKill\",\"cid\":\"k1\",\"agent\":\"manrae\",\"on\":true}");
                long killMs = k.ElapsedMilliseconds;
                Check(M.Killed && killMs < 1000, "pick93 FIX 3: the kill switch answers while agentPick waits on a roster file that will not open (" + killMs + " ms)");
                slow.Join(5000);
                Check(!slow.IsAlive && w.ElapsedMilliseconds < 4000 && p2Out.Any(x => x.Contains("\"cid\":\"z3\"") && x.Contains("did not answer in 2 s")) && M.PickNow() == "alpha.json",
                      "pick93 FIX 3: and agentPick itself gives up after 2 s, the pick unchanged (" + w.ElapsedMilliseconds + " ms)");
                // open the pipe for writing once so the waiting read ends, then remove it
                try { using (FileStream fw = new FileStream(fifo, FileMode.Open, FileAccess.Write)) { } } catch (Exception) { }
                try { File.Delete(fifo); } catch (Exception) { }
                { ChartBridgeClient x; Clients().TryRemove(604, out x); }
                P("{\"type\":\"agentKill\",\"cid\":\"k2\",\"agent\":\"manrae\",\"on\":false}");
            }
            P("{\"type\":\"agentPick\",\"cid\":\"q9\",\"agent\":\"manrae\",\"file\":null}");
            ChartBridgeRoster.FolderSetting = "";
            try { Directory.Delete(rfd, true); } catch (Exception) { }
        });
        Part("prop: not flat at the start: no restore, ever", () =>
        {
            PropStart("PROP-1", true);
            Mode("manrae", "auto");
            SetPos(prop1, mnq, 1);
            Restart();
            int s0 = N(page);
            Advance(2000);
            Check(ModeNow() == "shadow" && !AutoFileThere && Any(page, s0, "Auto was NOT restored after the restart (PROP-1 has a position or a working order)"), "prop: a position at the start: Shadow, the file removed, the pages told: " + Last(page, "status"));
            Settle(prop1);
            Advance(5000);
            Check(ModeNow() == "shadow", "prop: flat later: still Shadow (Auto is one click on the page)");
            ResetOnce(() => Check(M.Account == "-", "prop: and the reset goes to None"));
        });
        Part("prop: the account not known yet: the restore waits, then decides once", () =>
        {
            PropStart("PROP-1", true);
            Mode("manrae", "auto");
            prop1.Connection.Status = ConnectionStatus.Disconnected;
            Restart();
            Advance(6000);
            Check(ModeNow() == "shadow" && AutoFileThere, "prop: PROP-1 not Connected: no decision yet, the file stays");
            prop1.Connection.Status = ConnectionStatus.Connected;
            SteadyAll();
            Advance(2000);
            Check(ModeNow() == "auto", "prop: Connected and steady, flat: Auto restored");
            // and the same wait ending with a position: no
            prop1.Connection.Status = ConnectionStatus.Disconnected;
            Restart();
            Advance(2000);
            SetPos(prop1, mnq, -1);
            prop1.Connection.Status = ConnectionStatus.Connected;
            SteadyAll();
            Advance(2000);
            Check(ModeNow() == "shadow" && !AutoFileThere, "prop: known with a position: not restored, the file removed");
            Settle(prop1);
        });
        Part("prop: the kill switch", () =>
        {
            PropStart("PROP-1", true);
            Mode("manrae", "auto");
            P("{\"type\":\"agentKill\",\"cid\":\"k\",\"agent\":\"manrae\",\"on\":true}");
            Check(M.Killed && !AutoFileThere && !ChartBridgeBranches.KeepThroughReset("agent:manrae", "PROP-1"), "prop: the kill switch on removes the saved Auto");
            Restart();
            Advance(3000);
            Check(M.Killed && ModeNow() == "shadow", "prop: a restart with the kill switch on: Shadow");
            P("{\"type\":\"agentKill\",\"cid\":\"k\",\"agent\":\"manrae\",\"on\":false}");
            Advance(3000);
            Check(!M.Killed && ModeNow() == "shadow" && !AutoFileThere, "prop: released after that restart: still Shadow, nothing saved");
            // a kill file and a saved Auto both there at a start (the file written by hand): the kill switch wins
            File.WriteAllLines(AutoFilePath, new[] { "# made-up", "# test", "auto\tPROP-1" });
            File.WriteAllLines(Path.Combine(Dir, "agent-manrae-kill.txt"), new[] { "# made-up", "# test", "killed\t1791467200000" });
            Restart();
            int s0 = N(page);
            Advance(3000);
            Check(M.Killed && ModeNow() == "shadow" && !AutoFileThere && Any(page, s0, "Auto was NOT restored after the restart (the kill switch is on)"), "prop: both files at a start: not restored, the saved Auto removed");
            P("{\"type\":\"agentKill\",\"cid\":\"k\",\"agent\":\"manrae\",\"on\":false}");
            // released without a restart while still in Auto: Auto is on again, so it is saved again
            Mode("manrae", "auto");
            P("{\"type\":\"agentKill\",\"cid\":\"k\",\"agent\":\"manrae\",\"on\":true}");
            Check(!AutoFileThere, "prop: on again: removed");
            P("{\"type\":\"agentKill\",\"cid\":\"k\",\"agent\":\"manrae\",\"on\":false}");
            Check(ModeNow() == "auto" && FileText("agent-manrae-auto.txt").Contains("auto\tPROP-1"), "prop: released with no restart, still in Auto: saved again");
        });
        Part("prop: an account change", () =>
        {
            PropStart("PROP-1", true);
            Mode("manrae", "auto");
            P("{\"type\":\"agentAccount\",\"cid\":\"pa\",\"agent\":\"manrae\",\"account\":\"PROP-2\",\"keepMode\":\"auto\"}");
            Check(M.Account == "PROP-2" && ModeNow() == "auto" && FileText("agent-manrae-auto.txt").Contains("auto\tPROP-2") && !ChartBridgeBranches.KeepThroughReset("agent:manrae", "PROP-1"),
                  "prop: to another prop account keeping Auto: the saved Auto names the new one: " + PageReject());
            P("{\"type\":\"agentAccount\",\"cid\":\"pa\",\"agent\":\"manrae\",\"account\":\"PROP-1\"}");
            Check(M.Account == "PROP-1" && ModeNow() == "shadow" && !AutoFileThere, "prop: a change that does not keep Auto: removed");
            Mode("manrae", "auto");
            P("{\"type\":\"agentAccount\",\"cid\":\"pa\",\"agent\":\"manrae\",\"account\":\"MINE-1\",\"keepMode\":\"auto\"}");
            Check(M.Account == "MINE-1" && ModeNow() == "auto" && !AutoFileThere, "prop: to the personal account keeping Auto: removed (nothing is kept there)");
            P("{\"type\":\"agentAccount\",\"cid\":\"pa\",\"agent\":\"manrae\",\"account\":\"PROP-1\",\"keepMode\":\"auto\"}");
            Check(AutoFileThere, "prop: back on a prop account keeping Auto: saved");
            P("{\"type\":\"agentAccount\",\"cid\":\"pa\",\"agent\":\"manrae\",\"account\":null,\"keepMode\":\"auto\"}");
            Check(M.Account == "-" && !AutoFileThere, "prop: None: removed");
            // the saved Auto names another account than the one at the start: no restore
            File.WriteAllLines(Path.Combine(Dir, "agent-manrae-account.txt"), new[] { "# made-up", "# test", "account\tPROP-2" });
            File.WriteAllLines(AutoFilePath, new[] { "# made-up", "# test", "auto\tPROP-1" });
            Restart();
            Advance(3000);
            Check(ModeNow() == "shadow" && !AutoFileThere, "prop: a saved Auto for another account restores nothing");
            // a file that names nothing readable: never Auto from it
            File.WriteAllText(AutoFilePath, "garbage\n");
            Restart();
            Advance(3000);
            Check(ModeNow() == "shadow" && !AutoFileThere, "prop: a file that cannot be understood restores nothing");
        });
        Part("prop: a group is prop only when every member is", () =>
        {
            string groupsWas = File.Exists(GroupsFile) ? File.ReadAllText(GroupsFile) : null;
            try
            {
                WriteGroup("PROP-1", "PROP-2");
                PropStart("group:g1", true);
                Mode("manrae", "auto");
                Check(ModeNow() == "auto" && FileText("agent-manrae-auto.txt").Contains("auto\tgroup:g1"), "prop group: Auto saved for the group: " + PageReject());
                ResetOnce(() => Check(M.GroupId == null && ModeNow() == "shadow" && !AutoFileThere, "prop group: the reset switches Auto off and removes the saved Auto: " + ModeNow()));
                PropStart("group:g1", true);
                Mode("manrae", "auto");
                Restart();
                Advance(2000);
                Check(ModeNow() == "auto", "prop group: restored after a restart, every seat flat");
                SetPos(prop2, mnq, 1);
                Restart();
                Advance(2000);
                Check(ModeNow() == "shadow" && !AutoFileThere, "prop group: one seat with a position: not restored");
                Settle(prop2);
                WriteGroup("PROP-1", "SIM-E");
                PropStart("group:g1", true);
                Mode("manrae", "auto");
                Check(ModeNow() == "auto" && !AutoFileThere && !ChartBridgeBranches.KeepThroughReset("agent:manrae", "group:g1"), "prop group: a Sim member: nothing saved, no exception");
            }
            finally { if (groupsWas != null) File.WriteAllText(GroupsFile, groupsWas); else Gone(GroupsFile); ChartBridgeGroups.StartNow(); }
        });
        // ---- 0.6.17: Kill all for the prop accounts
        Part("kill all: no setting: refused, nothing touched", () =>
        {
            PropStart("PROP-1", false);
            Mode("manrae", "auto");
            Order e = PlacedOn(prop1, Good(NewId()));
            Fill(e, 1, 24999);
            Check(e != null && PosOf(prop1, mnq) == 1 && Legs(prop1, e).Count(IsLive) == 2, "kill all setup: manrae long 1 MNQ on PROP-1 with its stop and target: " + AgentReject());
            int calls = prop1.Calls.Count;
            P("{\"type\":\"agentKillAllProp\",\"cid\":\"ka0\"}");
            Advance(2000);
            Check(PageReject().Contains("\"cid\":\"ka0\"") && PageReject().Contains("no personal account is picked") && !M.Killed && ModeNow() == "auto" && prop1.Calls.Count == calls && PosOf(prop1, mnq) == 1,
                  "kill all, no personal account picked: refused, the agent, its position and its orders exactly as they were: " + PageReject());
            Settle(prop1);
        });
        Part("kill all: an agent on prop accounts is flattened, killed and put in Shadow; others are not touched", () =>
        {
            PropStart("PROP-1", true);
            // demob on a Sim account, in Auto, with an open trade of its own
            dc = new ChartBridgeClient(null, -101);
            dc.Tap = s => { lock (demobOut) demobOut.Add(s); };
            D.Attach(dc);
            B("{\"type\":\"agentHello\",\"name\":\"Demob\",\"build\":\"sample-build-2\"}");
            P("{\"type\":\"agentAccount\",\"cid\":\"kd\",\"agent\":\"demob\",\"account\":\"SIM-B\"}");
            Mode("demob", "auto");
            Mode("manrae", "auto");
            Order e = PlacedOn(prop1, Good(NewId()));
            Fill(e, 1, 24999);
            Check(e != null && PosOf(prop1, mnq) == 1 && Legs(prop1, e).Count(IsLive) == 2 && AutoFileThere, "kill all setup: manrae long 1 MNQ on PROP-1 in Auto, its Auto saved: " + AgentReject());
            // a manual order and a position that are not the agent's, on the personal account and on another prop account
            SetPos(mine, mnq, 2);
            SetPos(prop2, mnq, 1);
            int mineCalls = mine.Calls.Count, prop2Calls = prop2.Calls.Count, simbCalls = simb.Calls.Count, calls = prop1.Calls.Count, s0 = N(page), a0 = N(agentOut);
            bool demobKilled = D.Killed;
            string demobMode = Regex.Match(D.StripJson(), "\"mode\":\"([a-z]+)\"").Groups[1].Value;
            P("{\"type\":\"agentKillAllProp\",\"cid\":\"ka1\"}");
            Check(!PageReject().Contains("\"cid\":\"ka1\"") && M.Killed && ModeNow() == "shadow" && !AutoFileThere && File.Exists(Path.Combine(Dir, "agent-manrae-kill.txt")),
                  "kill all: manrae: the kill switch on (saved), mode Shadow, its saved Auto removed: " + PageReject());
            Check(Any(page, s0, "Kill all (prop accounts): agent manrae on PROP-1: flattening what it owns, the kill switch on, mode shadow") && Any(page, s0, "Not touched (not on prop accounts): demob") &&
                  Any(agentOut, a0, "\"mode\":\"shadow\""), "kill all: one status names who was killed and who was not; the agent is told its mode");
            foreach (Order o in Legs(prop1, e)) if (IsLive(o)) { o.OrderState = OrderState.Cancelled; Update(o); }
            Advance(1500);
            Order close;
            lock (prop1.Orders) close = prop1.Orders.LastOrDefault(o => Regex.IsMatch(o.Name ?? "", "^CB#[0-9a-f]{8} ag:manrae flat$"));
            Check(close != null && close.OrderType == OrderType.Market && close.OrderAction == OrderAction.Sell && close.Quantity == 1,
                  "kill all: its stop and target cancelled, then its position closed at market by its own flatten, with the kill switch on and in Shadow: " + string.Join(" | ", prop1.Calls.Skip(calls)));
            Check(mine.Calls.Count == mineCalls && PosOf(mine, mnq) == 2 && prop2.Calls.Count == prop2Calls && PosOf(prop2, mnq) == 1,
                  "kill all: the personal account and a prop account the agent does not trade: no order, no cancel, positions as they were");
            Check(D.Killed == demobKilled && Regex.Match(D.StripJson(), "\"mode\":\"([a-z]+)\"").Groups[1].Value == demobMode && demobMode == "auto" && simb.Calls.Count == simbCalls,
                  "kill all: an agent on a Sim account is not touched (mode, kill switch, orders)");
            if (close != null)
            {
                close.OrderId = "NTK" + Guid.NewGuid().ToString("N").Substring(0, 6);
                close.Filled = 1; close.AverageFillPrice = 25001; close.OrderState = OrderState.Filled;
                Update(close);
                Deliver("PROP-1", mnq, MarketPosition.Short, 1, 25001, close.OrderId);
                SetPos(prop1, mnq, 0);
                ClearMoves();
                Advance(1000);
            }
            Check(PosOf(prop1, mnq) == 0, "kill all: flat");
            // after a release Auto stays off; a restart keeps the kill switch and restores nothing
            Restart();
            Advance(3000);
            Check(M.Killed && ModeNow() == "shadow", "kill all: a restart keeps the kill switch on and Shadow");
            P("{\"type\":\"agentKill\",\"cid\":\"k\",\"agent\":\"manrae\",\"on\":false}");
            Advance(3000);
            Check(!M.Killed && ModeNow() == "shadow" && !AutoFileThere, "kill all: released: Auto stays off until it is set on the page");
            // a second Kill all with nothing open: still kills, nothing to flatten
            Mode("manrae", "auto");
            int s1 = N(page), c1 = prop1.Calls.Count;
            P("{\"type\":\"agentKillAllProp\",\"cid\":\"ka2\"}");
            Advance(1500);
            Check(M.Killed && ModeNow() == "shadow" && !AutoFileThere && prop1.Calls.Count == c1 && Any(page, s1, "nothing of its own to flatten"), "kill all with nothing open: the kill switch on, Shadow, no order sent");
            P("{\"type\":\"agentKill\",\"cid\":\"k\",\"agent\":\"manrae\",\"on\":false}");
            SetPos(mine, mnq, 0); SetPos(prop2, mnq, 0);
            Mode("demob", "shadow");
        });
        Part("kill all: the personal account and a group with a member that is not prop are never touched", () =>
        {
            PropStart("MINE-1", true);
            Mode("manrae", "auto");
            Order e = PlacedOn(mine, Good(NewId()));
            Fill(e, 1, 24999);
            int calls = mine.Calls.Count, s0 = N(page);
            P("{\"type\":\"agentKillAllProp\",\"cid\":\"ka3\"}");
            Advance(2000);
            Check(e != null && !M.Killed && ModeNow() == "auto" && mine.Calls.Count == calls && PosOf(mine, mnq) == 1 && Any(page, s0, "no agent is on prop accounts: nothing was done"),
                  "kill all: an agent on the personal account: not killed, not flattened, still in Auto: " + AgentReject());
            Settle(mine);
            string groupsWas = File.Exists(GroupsFile) ? File.ReadAllText(GroupsFile) : null;
            try
            {
                WriteGroup("PROP-1", "SIM-E");
                PropStart("group:g1", true);
                Mode("manrae", "auto");
                P("{\"type\":\"agentKillAllProp\",\"cid\":\"ka4\"}");
                // the coordinator's ruling (the review of 88's second look, B1): a group holding ANY prop account is stopped
                Check(M.Killed && ModeNow() == "shadow" && Any(page, 0, "Kill all (prop accounts): agent manrae on group"), "kill all: a group of a prop and a Sim account is stopped too (the coordinator's ruling): " + ModeNow());
                P("{\"type\":\"agentKill\",\"cid\":\"k\",\"agent\":\"manrae\",\"on\":false}");
                P("{\"type\":\"agentKillAllProp\",\"cid\":\"ka5\",\"agent\":\"manrae\"}");
                Check(PageReject().Contains("unknown key \\\"agent\\\" in agentKillAllProp"), "kill all takes no agent: " + PageReject());
            }
            finally { if (groupsWas != null) File.WriteAllText(GroupsFile, groupsWas); else Gone(GroupsFile); ChartBridgeGroups.StartNow(); }
        });
        // ---- plan step 3.2: Stop all automation (Legion's header), with the prop accounts found by the account ledger too
        Part("stop all: no pick and no ledger: refused, nothing touched; its keys are type and cid only", () =>
        {
            PropStart("PROP-1", false);
            ChartBridgeGroups.LedgerForCheck(null);
            Mode("manrae", "auto");
            Order e = PlacedOn(prop1, Good(NewId()));
            Fill(e, 1, 24999);
            int calls = prop1.Calls.Count;
            P("{\"type\":\"agentStopAll\",\"cid\":\"sa0\"}");
            Advance(1500);
            Check(PageReject().Contains("\"cid\":\"sa0\"") && PageReject().Contains("no personal account is picked") && PageReject().Contains("account ledger has not been read") && !M.Killed && ModeNow() == "auto" && prop1.Calls.Count == calls && PosOf(prop1, mnq) == 1,
                  "stop all, no pick and no ledger: refused, the agent, its position and its orders exactly as they were: " + PageReject());
            P("{\"type\":\"agentStopAll\",\"cid\":\"sa1\",\"agent\":\"manrae\"}");
            Check(PageReject().Contains("unknown key \\\"agent\\\" in agentStopAll"), "stop all takes no agent: " + PageReject());
            Settle(prop1);
        });
        Part("stop all: no pick, the ledger read: a ledger account is stopped, one off the ledger is not", () =>
        {
            PropStart("PROP-1", false);
            ChartBridgeGroups.LedgerForCheck(new[] { "PROP-1" });
            Mode("manrae", "auto");
            int s0 = N(page);
            P("{\"type\":\"agentStopAll\",\"cid\":\"sa2\"}");
            Advance(1500);
            Check(!PageReject().Contains("\"cid\":\"sa2\"") && M.Killed && ModeNow() == "shadow" && Any(page, s0, "Stop all automation: agent manrae on PROP-1"),
                  "stop all with no pick: the ledger's PROP-1 is prop: the kill switch on, Shadow: " + PageReject());
            P("{\"type\":\"agentKill\",\"cid\":\"k\",\"agent\":\"manrae\",\"on\":false}");
            ChartBridgeGroups.LedgerForCheck(new[] { "PROP-2" });
            Mode("manrae", "auto");
            int s1 = N(page);
            P("{\"type\":\"agentStopAll\",\"cid\":\"sa3\"}");
            Advance(1500);
            Check(!M.Killed && ModeNow() == "auto" && Any(page, s1, "Stop all automation: no bot or agent is on a prop account: nothing was done") && Any(page, s1, "Not touched (not on prop accounts): manrae, demob"),
                  "stop all with no pick: an account the ledger does not type is not touched (nothing else is known to be prop)");
            Mode("manrae", "shadow");
            ChartBridgeGroups.LedgerForCheck(null);
        });
        Part("stop all: an account NinjaTrader lists as Sim that the ledger types is stopped (item 113); Kill all leaves it", () =>
        {
            PropStart("SIM-C", true);
            ChartBridgeGroups.LedgerForCheck(null);
            Mode("manrae", "auto");
            Order e = PlacedOn(simc, Good(NewId()));
            Fill(e, 1, 24999);
            Check(e != null && PosOf(simc, mnq) == 1, "stop all setup: manrae long 1 MNQ on SIM-C (a Sim account by NinjaTrader's listing): " + AgentReject());
            P("{\"type\":\"agentKillAllProp\",\"cid\":\"sk0\"}");
            Advance(1000);
            Check(!M.Killed && ModeNow() == "auto", "kill all (ChartBridge's own rule) leaves an agent on a Sim-listed account, as before");
            int s0 = N(page);
            P("{\"type\":\"agentStopAll\",\"cid\":\"sk1\"}");
            Advance(1000);
            Check(!M.Killed && ModeNow() == "auto" && Any(page, s0, "account ledger has not been read") && Any(page, s0, "Not touched (not on prop accounts): manrae"),
                  "stop all with no ledger read: ChartBridge's own rule only, and the line says so");
            ChartBridgeGroups.LedgerForCheck(new[] { "SIM-C" });
            int calls = simc.Calls.Count, s1 = N(page);
            P("{\"type\":\"agentStopAll\",\"cid\":\"sk2\"}");
            Check(M.Killed && ModeNow() == "shadow" && !AutoFileThere && Any(page, s1, "Stop all automation: agent manrae on SIM-C: flattening what it owns"),
                  "stop all with the ledger: SIM-C is typed by the ledger: the kill switch on, Shadow, its own flatten: " + PageReject());
            foreach (Order o in Legs(simc, e)) if (IsLive(o)) { o.OrderState = OrderState.Cancelled; Update(o); }
            Advance(1500);
            Order close;
            lock (simc.Orders) close = simc.Orders.LastOrDefault(o => Regex.IsMatch(o.Name ?? "", "^CB#[0-9a-f]{8} ag:manrae flat$"));
            Check(close != null && close.OrderType == OrderType.Market && close.OrderAction == OrderAction.Sell && close.Quantity == 1, "stop all: its position on SIM-C closed by its own flatten: " + string.Join(" | ", simc.Calls.Skip(calls)));
            P("{\"type\":\"agentKill\",\"cid\":\"k\",\"agent\":\"manrae\",\"on\":false}");
            ChartBridgeGroups.LedgerForCheck(null);
            Settle(simc);
        });
        Part("stop all: a trader on the personal account and a prop account loses the prop seat only (item 113)", () =>
        {
            string groupsWas = File.Exists(GroupsFile) ? File.ReadAllText(GroupsFile) : null;
            try
            {
                WriteGroup("MINE-1", "PROP-1");
                PropStart("group:g1", true);
                ChartBridgeGroups.LedgerForCheck(new[] { "PROP-1" });
                Mode("manrae", "copilot");
                string before = ModeNow();
                int mineCalls = mine.Calls.Count, s0 = N(page);
                SetPos(mine, mnq, 2);
                P("{\"type\":\"agentStopAll\",\"cid\":\"sm1\"}");
                Advance(1000);
                string today = (et.Hour >= 18 ? et.Date.AddDays(1) : et.Date).ToString("yyyy-MM-dd", System.Globalization.CultureInfo.InvariantCulture);
                Check(!M.Killed && ModeNow() == before && Any(page, s0, "its prop seats PROP-1 taken off until 18:00 ET") && Any(page, s0, "(your personal account not touched)"),
                      "stop all, mixed: not killed, its mode as it was (" + before + "), the line names the prop seat taken off: " + PageReject());
                Check(ChartBridgeAgents.DayReachedWords(today, ChartBridgeAgents.StopKey("PROP-1")) != null && ChartBridgeAgents.DayReachedWords(today, ChartBridgeAgents.StopKey("MINE-1")) == null,
                      "stop all, mixed: PROP-1 is latched for the session, MINE-1 is not");
                Check(mine.Calls.Count == mineCalls && PosOf(mine, mnq) == 2, "stop all, mixed: the personal account: no order, no cancel, its position as it was");
                Mode("manrae", "shadow");
                SetPos(mine, mnq, 0);
            }
            finally { if (groupsWas != null) File.WriteAllText(GroupsFile, groupsWas); else Gone(GroupsFile); ChartBridgeGroups.StartNow(); ChartBridgeGroups.LedgerForCheck(null); }
            // the latch holds for any trader on that account this session: a one-account plan there is refused
            PropStart("PROP-1", true);
            string day = (et.Hour >= 18 ? et.Date.AddDays(1) : et.Date).ToString("yyyy-MM-dd", System.Globalization.CultureInfo.InvariantCulture);
            ChartBridgeAgents.NoteDayReached(day, ChartBridgeAgents.StopKey("PROP-1"), "Stop all automation took PROP-1 from the traders this session: no new entry there until 18:00 ET");
            Mode("manrae", "auto");
            int c0 = prop1.Calls.Count;
            Order x = PlacedOn(prop1, Good(NewId()));
            Check(x == null && prop1.Calls.Count == c0 && AgentReject().Contains("Stop all automation took PROP-1"), "stop all: a one-account plan on a seat it took is refused until 18:00 ET: " + AgentReject());
            Mode("manrae", "shadow");
            ChartBridgeAgents.ForgetDayReachedForCheck();
        });
        // ---- plan step 3.2: "Flatten and turn him off" as one ChartBridge command
        Part("flatten and turn off: Shadow, its saved Auto removed, its own flatten; Auto refused until its program ends", () =>
        {
            PropStart("PROP-1", true);
            Mode("manrae", "auto");
            Order e = PlacedOn(prop1, Good(NewId()));
            Fill(e, 1, 24999);
            Check(e != null && PosOf(prop1, mnq) == 1 && AutoFileThere, "flatten and turn off setup: manrae long 1 MNQ on PROP-1 in Auto, its Auto saved: " + AgentReject());
            int calls = prop1.Calls.Count, s0 = N(page), mineCalls = mine.Calls.Count;
            P("{\"type\":\"agentFlattenOff\",\"cid\":\"fo1\",\"agent\":\"manrae\"}");
            Check(!PageReject().Contains("\"cid\":\"fo1\"") && ModeNow() == "shadow" && !AutoFileThere && !M.Killed && M.StripJson().Contains("\"offAsked\":true") &&
                  Any(page, s0, "Agent manrae: Flatten and turn off: mode shadow (was auto)") && Any(page, s0, "Copilot and Auto are refused until its program ends"),
                  "flatten and turn off: Shadow at once, its saved Auto removed, the kill switch untouched, offAsked in its agent message: " + PageReject());
            foreach (Order o in Legs(prop1, e)) if (IsLive(o)) { o.OrderState = OrderState.Cancelled; Update(o); }
            Advance(1500);
            Order close;
            lock (prop1.Orders) close = prop1.Orders.LastOrDefault(o => Regex.IsMatch(o.Name ?? "", "^CB#[0-9a-f]{8} ag:manrae flat$"));
            Check(close != null && close.OrderType == OrderType.Market && close.OrderAction == OrderAction.Sell && close.Quantity == 1 && mine.Calls.Count == mineCalls,
                  "flatten and turn off: ChartBridge closes its position by its own flatten, with no page involved; no other account touched: " + string.Join(" | ", prop1.Calls.Skip(calls)));
            Mode("manrae", "auto");
            Check(PageReject().Contains("auto refused: Flatten and turn off was asked for agent manrae") && ModeNow() == "shadow", "flatten and turn off: Auto refused until its program ends: " + PageReject());
            Mode("manrae", "copilot");
            Check(PageReject().Contains("copilot refused: Flatten and turn off was asked") && ModeNow() == "shadow", "flatten and turn off: Copilot refused too");
            P("{\"type\":\"agentFlattenOff\",\"cid\":\"fo2\",\"agent\":\"manrae\",\"account\":\"PROP-1\"}");
            Check(PageReject().Contains("unknown key \\\"account\\\" in agentFlattenOff"), "flatten and turn off takes type, cid and agent only: " + PageReject());
            P("{\"type\":\"agentFlattenOff\",\"cid\":\"fo3\",\"agent\":\"nobody\"}");
            Check(PageReject().Contains("there is no agent nobody"), "flatten and turn off for an agent that is not configured: refused");
            if (close != null)
            {
                close.OrderId = "NTF" + Guid.NewGuid().ToString("N").Substring(0, 6);
                close.Filled = 1; close.AverageFillPrice = 25001; close.OrderState = OrderState.Filled;
                Update(close);
                Deliver("PROP-1", mnq, MarketPosition.Short, 1, 25001, close.OrderId);
                SetPos(prop1, mnq, 0);
                ClearMoves();
                Advance(1000);
            }
            // its program ends and starts again (the helper's Off and On): a new start, Auto may be set again
            Restart();
            Advance(2000);
            Check(!M.StripJson().Contains("\"offAsked\"") && ModeNow() == "shadow", "flatten and turn off: a new start of its program clears it; Shadow until set on the page");
            Mode("manrae", "auto");
            Check(ModeNow() == "auto", "flatten and turn off: after its program started again, Auto can be set: " + PageReject());
            Mode("manrae", "shadow");
        });
        // ---- the review of 86 (REVIEW_2026-11-11_chartengine_85_86_87.md): F2, F1 (its scenarios A, B, C), N1, N2
        Part("kill all: an order placed by hand on the same account and contract stays (F2)", () =>
        {
            PropStart("PROP-1", true);
            Mode("manrae", "auto");
            Order e = PlacedOn(prop1, Good(NewId()));
            Fill(e, 1, 24999);
            Advance(500);
            // a sell limit named Exit, placed in NinjaTrader itself on the pair the agent holds its trade on
            Order hand = prop1.CreateOrder(mnq, OrderAction.Sell, OrderType.Limit, OrderEntry.Manual, TimeInForce.Day, 1, 25050, 0, "", "Exit", NinjaTrader.Core.Globals.MaxDate, null);
            hand.OrderState = OrderState.Working; lock (prop1.Orders) prop1.Orders.Add(hand);
            Check(e != null && PosOf(prop1, mnq) == 1 && Legs(prop1, e).Count(IsLive) == 2, "kill all F2 setup: manrae long 1 MNQ on PROP-1 with its stop and target, and a hand order Exit resting there: " + AgentReject());
            int calls = prop1.Calls.Count, s0 = N(page);
            P("{\"type\":\"agentKillAllProp\",\"cid\":\"kf2\"}");
            Advance(500);
            foreach (Order o in Legs(prop1, e)) if (IsLive(o)) { o.OrderState = OrderState.Cancelled; Update(o); }
            Advance(1500);
            List<string> since = prop1.Calls.Skip(calls).ToList();
            Check(since.Any(c => c.StartsWith("cancel") && c.Contains(" stop ")) && since.Any(c => c.StartsWith("cancel") && c.Contains(" target ")), "kill all F2: the agent's own stop and target are cancelled: " + string.Join(" | ", since));
            Check(!since.Any(c => c.Contains("Exit")) && hand.OrderState == OrderState.Working, "kill all F2: the hand order is not cancelled and still works: " + string.Join(" | ", since));
            // the review's S1: counted from the calls made inside THIS part (the last close in the whole list is an earlier part's)
            List<string> closes = since.Where(c => c.Contains(" ag:manrae flat ")).ToList();
            Check(closes.Count == 1 && closes[0].Contains(" ag:manrae flat Sell Market 1 ") && hand.OrderState == OrderState.Working,
                  "kill all S1: the agent's own 1 contract is closed at market, once, with the hand order still resting: " + string.Join(" | ", since));
            { Order cl = FlatOn(prop1); if (cl != null) Fill(cl, 1, 25001); }       // the stand-in broker fills nothing by itself
            Advance(2000);
            Check(PosOf(prop1, mnq) == 0 && prop1.Calls.Skip(calls).Count(c => c.Contains(" ag:manrae flat ")) == 1 && hand.OrderState == OrderState.Working && !prop1.Calls.Skip(calls).Any(c => c.Contains("Exit")),
                  "kill all S1: then it is flat, one close only, the hand order never touched: position " + PosOf(prop1, mnq));
            Check(Any(page, s0, "Only the traders' own orders were cancelled: an order placed by hand, the bot's or the copier's stays and can still fill") && M.Killed && ModeNow() == "shadow",
                  "kill all F2: the status line says a hand order stays and can still fill; the kill switch is on, Shadow");
            lock (prop1.Orders) prop1.Orders.Remove(hand);
            Settle(prop1);
            P("{\"type\":\"agentKill\",\"cid\":\"k\",\"agent\":\"manrae\",\"on\":false}");
        });
        Part("kill all: a hand order that fills during the flatten (S1)", () =>
        {
            // the hand order takes the position flat before the close can go: no close is sent, nothing is sold short
            PropStart("PROP-1", true);
            Mode("manrae", "auto");
            Order e = PlacedOn(prop1, Good(NewId()));
            Fill(e, 1, 24999);
            Advance(500);
            Order hand = prop1.CreateOrder(mnq, OrderAction.Sell, OrderType.Limit, OrderEntry.Manual, TimeInForce.Day, 1, 25050, 0, "", "Exit", NinjaTrader.Core.Globals.MaxDate, null);
            hand.OrderState = OrderState.Working; lock (prop1.Orders) prop1.Orders.Add(hand);
            int calls = prop1.Calls.Count;
            P("{\"type\":\"agentKillAllProp\",\"cid\":\"ks1\"}");
            Advance(500);
            Fill(hand, 1, 25050);                                   // the hand order fills while the agent's legs are being cancelled
            foreach (Order o in Legs(prop1, e)) if (IsLive(o)) { o.OrderState = OrderState.Cancelled; Update(o); }
            Advance(4000);
            List<string> since = prop1.Calls.Skip(calls).ToList();
            Check(e != null && PosOf(prop1, mnq) == 0 && !since.Any(c => c.Contains(" ag:manrae flat ")) && M.Killed && ModeNow() == "shadow",
                  "kill all S1: the hand order filled first: flat by it, no close sent, never short: position " + PosOf(prop1, mnq) + ": " + string.Join(" | ", since));
            Settle(prop1);
            P("{\"type\":\"agentKill\",\"cid\":\"k\",\"agent\":\"manrae\",\"on\":false}");
        });
        Part("kill all: a hand order that fills after the close was sent (S1)", () =>
        {
            // the agent's close goes with the hand order resting; the hand order fills later, as the status line said it can
            PropStart("PROP-1", true);
            Mode("manrae", "auto");
            Order e = PlacedOn(prop1, Good(NewId()));
            Fill(e, 1, 24999);
            Advance(500);
            Order hand = prop1.CreateOrder(mnq, OrderAction.Sell, OrderType.Limit, OrderEntry.Manual, TimeInForce.Day, 1, 25050, 0, "", "Exit", NinjaTrader.Core.Globals.MaxDate, null);
            hand.OrderState = OrderState.Working; lock (prop1.Orders) prop1.Orders.Add(hand);
            int calls = prop1.Calls.Count;
            P("{\"type\":\"agentKillAllProp\",\"cid\":\"ks2\"}");
            Advance(500);
            foreach (Order o in Legs(prop1, e)) if (IsLive(o)) { o.OrderState = OrderState.Cancelled; Update(o); }
            Advance(1500);
            { Order cl = FlatOn(prop1); if (cl != null) Fill(cl, 1, 25001); }       // the stand-in broker fills nothing by itself
            Advance(2000);
            Check(e != null && PosOf(prop1, mnq) == 0 && prop1.Calls.Skip(calls).Count(c => c.Contains(" ag:manrae flat Sell Market 1 ")) == 1, "kill all S1: closed, once, with the hand order resting: position " + PosOf(prop1, mnq));
            int after = prop1.Calls.Count;
            Fill(hand, 1, 25050);                                   // the hand order's own fill: the account is short 1 by Anthony's order
            Advance(6000);
            Check(PosOf(prop1, mnq) == -1 && !prop1.Calls.Skip(after).Any(c => c.Contains(" ag:manrae ")), "kill all S1: a hand order that fills afterwards is the hand's own position: ChartBridge sends nothing for it: position " + PosOf(prop1, mnq) + ": " + string.Join(" | ", prop1.Calls.Skip(after)));
            Deliver(prop1.Name, mnq, MarketPosition.Long, 1, 25000, "HANDBACK" + Guid.NewGuid().ToString("N").Substring(0, 6));   // Anthony buys his 1 back
            SetPos(prop1, mnq, 0);
            Settle(prop1);
            P("{\"type\":\"agentKill\",\"cid\":\"k\",\"agent\":\"manrae\",\"on\":false}");
        });
        Part("kill all: the day's profit stop cancels only its own orders too (F2)", () =>
        {
            PropStart("PROP-1", true);
            Mode("manrae", "auto");
            Order e = PlacedOn(prop1, WithDayStop(Good(NewId()), "400"));
            Fill(e, 1, 24999);
            Advance(500);
            Order hand = prop1.CreateOrder(mnq, OrderAction.Sell, OrderType.Limit, OrderEntry.Manual, TimeInForce.Day, 1, 25050, 0, "", "Exit", NinjaTrader.Core.Globals.MaxDate, null);
            hand.OrderState = OrderState.Working; lock (prop1.Orders) prop1.Orders.Add(hand);
            int calls = prop1.Calls.Count;
            prop1.Items[AccountItem.UnrealizedProfitLoss] = 400;
            Advance(1500);
            foreach (Order o in Legs(prop1, e)) if (IsLive(o)) { o.OrderState = OrderState.Cancelled; Update(o); }
            Advance(4000);
            List<string> since = prop1.Calls.Skip(calls).ToList();
            Check(e != null && since.Any(c => c.StartsWith("cancel") && c.Contains(" stop ")) && !since.Any(c => c.Contains("Exit")) && hand.OrderState == OrderState.Working,
                  "day stop F2: reached: its own legs cancelled, the hand order left alone: " + string.Join(" | ", since));
            List<string> closes = since.Where(c => c.Contains(" ag:manrae flat ")).ToList();
            Check(closes.Count == 1 && closes[0].Contains(" ag:manrae flat Sell Market 1 "), "day stop S1: and its 1 contract is closed at market, once, with the hand order still resting: " + string.Join(" | ", since));
            { Order cl = FlatOn(prop1); if (cl != null) Fill(cl, 1, 25001); }       // the stand-in broker fills nothing by itself
            Advance(2000);
            Check(PosOf(prop1, mnq) == 0 && prop1.Calls.Skip(calls).Count(c => c.Contains(" ag:manrae flat ")) == 1 && hand.OrderState == OrderState.Working,
                  "day stop S1: then it is flat, one close only, the hand order still works: position " + PosOf(prop1, mnq));
            prop1.Items.Remove(AccountItem.UnrealizedProfitLoss);
            lock (prop1.Orders) prop1.Orders.Remove(hand);
            Settle(prop1);
        });
        Part("the agent's own flatten cancels only its own orders (0.9.4, Legion amendment 002)", () =>
        {
            PropStart("PROP-1", true);
            Mode("manrae", "auto");
            Order e = PlacedOn(prop1, Good(NewId()));
            Fill(e, 1, 24999);
            Advance(500);
            Order hand = prop1.CreateOrder(mnq, OrderAction.Sell, OrderType.Limit, OrderEntry.Manual, TimeInForce.Day, 1, 25050, 0, "", "Exit", NinjaTrader.Core.Globals.MaxDate, null);
            hand.OrderState = OrderState.Working; lock (prop1.Orders) prop1.Orders.Add(hand);
            int calls = prop1.Calls.Count;
            A("{\"type\":\"flatten\"}");
            Advance(500);
            foreach (Order o in Legs(prop1, e)) if (IsLive(o)) { o.OrderState = OrderState.Cancelled; Update(o); }
            Advance(4000);
            List<string> since = prop1.Calls.Skip(calls).ToList();
            Check(e != null && since.Any(c => c.StartsWith("cancel") && c.Contains(" stop ")) && !since.Any(c => c.Contains("Exit")) && hand.OrderState == OrderState.Working,
                  "own flatten: its own legs cancelled, the hand order left alone: " + string.Join(" | ", since));
            List<string> closes = since.Where(c => c.Contains(" ag:manrae flat ")).ToList();
            Check(closes.Count == 1 && closes[0].Contains(" ag:manrae flat Sell Market 1 "), "own flatten: its 1 contract is closed at market, once, with the hand order still resting: " + string.Join(" | ", since));
            { Order cl = FlatOn(prop1); if (cl != null) Fill(cl, 1, 25001); }       // the stand-in broker fills nothing by itself
            Advance(2000);
            Check(PosOf(prop1, mnq) == 0 && prop1.Calls.Skip(calls).Count(c => c.Contains(" ag:manrae flat ")) == 1 && hand.OrderState == OrderState.Working,
                  "own flatten: then it is flat, one close only, the hand order still works: position " + PosOf(prop1, mnq));
            lock (prop1.Orders) prop1.Orders.Remove(hand);
            Settle(prop1);
        });
        foreach (string by in new[] { "own flatten", "kill all" })
        Part("0.9.4 review, 1: a market close by hand on its way when the flatten steps: " + by, () =>
        {
            PropStart("PROP-1", true);
            Mode("manrae", "auto");
            Order e = PlacedOn(prop1, Good(NewId()));
            Fill(e, 1, 24999);
            Advance(500);
            Order hand = prop1.CreateOrder(mnq, OrderAction.Sell, OrderType.Market, OrderEntry.Manual, TimeInForce.Day, 1, 0, 0, "", "Close", NinjaTrader.Core.Globals.MaxDate, null);
            hand.OrderState = OrderState.Submitted; lock (prop1.Orders) prop1.Orders.Add(hand);
            Hold = (k, o) => k == "cancel" && o == hand;   // too late to cancel: a new market order
            int calls = prop1.Calls.Count;
            if (by == "own flatten") A("{\"type\":\"flatten\"}"); else P("{\"type\":\"agentKillAllProp\",\"cid\":\"kh\"}");
            Advance(500);
            foreach (Order o in Legs(prop1, e)) if (IsLive(o)) { o.OrderState = OrderState.Cancelled; Update(o); }
            Advance(500); Advance(500); Advance(500);
            Check(FlatOn(prop1) == null && !prop1.Calls.Skip(calls).Any(c => c.Contains("Close")), by + ": no close beside the hand's market close, which is not cancelled: " + string.Join(" | ", prop1.Calls.Skip(calls)));
            Fill(hand, 1, 25000);
            Advance(6000);
            Check(PosOf(prop1, mnq) == 0 && FlatOn(prop1) == null, by + ": the hand's close fills: flat, nothing more sent, never short: position " + PosOf(prop1, mnq));
            Hold = null; Settle(prop1);
            P("{\"type\":\"agentKill\",\"cid\":\"k\",\"agent\":\"manrae\",\"on\":false}");
        });
        Part("0.9.4 review, 1: a market close by hand that hangs holds the agent's close back 3 s, no longer", () =>
        {
            PropStart("PROP-1", true);
            Mode("manrae", "auto");
            Order e = PlacedOn(prop1, Good(NewId()));
            Fill(e, 1, 24999);
            Advance(500);
            Order hand = prop1.CreateOrder(mnq, OrderAction.Sell, OrderType.Market, OrderEntry.Manual, TimeInForce.Day, 1, 0, 0, "", "Close", NinjaTrader.Core.Globals.MaxDate, null);
            hand.OrderState = OrderState.Submitted; lock (prop1.Orders) prop1.Orders.Add(hand);
            A("{\"type\":\"flatten\"}");
            Advance(500);
            foreach (Order o in Legs(prop1, e)) if (IsLive(o)) { o.OrderState = OrderState.Cancelled; Update(o); }
            Advance(1000); Advance(1000);
            Check(FlatOn(prop1) == null, "own flatten: the close waits while the hand's market close is on its way");
            for (int i = 0; i < 6; i++) { Last2(); Advance(500); }
            Order cl = FlatOn(prop1);
            Check(cl != null && cl.Quantity == 1, "own flatten: past 3 s the agent's close goes: a hanging order never keeps the position open");
            if (cl != null) Fill(cl, 1, 25000);
            Settle(prop1);
        });
        Part("0.9.4 review, 2: the flat time and the agent's own flatten at the same minute, a hand stop resting", () =>
        {
            foreach (bool own in new[] { true, false })
            {
                PropStart("PROP-1", true);
                Mode("manrae", "auto");
                Order e = PlacedOn(prop1, Good(NewId()));
                Fill(e, 1, 24999);
                Advance(500);
                Order hand = prop1.CreateOrder(mnq, OrderAction.Sell, OrderType.StopMarket, OrderEntry.Manual, TimeInForce.Day, 1, 0, 24990, "", "Stop hand", NinjaTrader.Core.Globals.MaxDate, null);
                hand.OrderState = OrderState.Working; lock (prop1.Orders) prop1.Orders.Add(hand);
                int s0 = N(page);
                et = new DateTime(2026, 10, 9, 15, 55, 0);
                if (own) A("{\"type\":\"flatten\"}");   // else ChartBridge's own pass at its flat time comes first
                Advance(500); Advance(500);
                Order cl = FlatOn(prop1); if (cl != null) Fill(cl, 1, 25000);
                Advance(5000);
                if (own) Check(PosOf(prop1, mnq) == 0 && hand.OrderState == OrderState.Working && Any(page, s0, "Agent manrae flattens itself; orders that are not its own stay and can still fill: 1 on MNQ PROP-1"),
                               "the agent flattened first: the hand stop stays, and the pages are told: " + hand.OrderState);
                else Check(PosOf(prop1, mnq) == 0 && hand.OrderState == OrderState.Cancelled, "the flat time first: every order there is cancelled, the hand's too, as before: " + hand.OrderState);
                Settle(prop1);
                et = new DateTime(2026, 10, 9, 10, 0, 0);
            }
        });
        Part("day stop: an account already at its mark takes no new entry (several traders share one account's day)", () =>
        {
            PropStart("PROP-1", true);
            Mode("manrae", "auto");
            // the account's day is at 400 from someone else's trading (another trader on it earlier, or a hand trade); manrae is flat
            prop1.Items[AccountItem.UnrealizedProfitLoss] = 400;
            int calls = prop1.Calls.Count;
            A(WithDayStop(Good(NewId()), "400"));
            Check(AgentReject().Contains("the day's profit stop is reached on PROP-1 this session ($400, the plan's day stop; the day was at $400, realized plus open): no new entry there until 18:00 ET") && prop1.Calls.Count == calls,
                  "day stop: a plan whose own day stop the account has already reached is refused, nothing sent: " + AgentReject());
            Check(!M.StripJson().Contains("\"standDown\":\"the day's profit stop"), "day stop: a refusal is not a stand-down: the trader may trade another account, or this one once it is under the mark");
            // the review of 88 (F5): reached once this session is reached for the rest of it: the day falling back under the mark (a
            // later loss, a fee, a slipped close) or a plan naming a higher mark changes nothing
            prop1.Items[AccountItem.UnrealizedProfitLoss] = 399.99;
            calls = prop1.Calls.Count;
            A(WithDayStop(Good(NewId()), "400"));
            Check(AgentReject().Contains("the day's profit stop is reached on PROP-1 this session") && prop1.Calls.Count == calls, "F5: the day back under the mark: the same plan is still refused: " + AgentReject());
            A(WithDayStop(Good(NewId()), "5000"));
            Check(AgentReject().Contains("the day's profit stop is reached on PROP-1 this session") && prop1.Calls.Count == calls, "F5: a plan naming a higher mark is refused too: " + AgentReject());
            Check(FileText("agent-manrae-day.txt").Contains("#dayreached\tPROP-1\t400"), "F5: saved in the day file: " + FileText("agent-manrae-day.txt").Replace("\n", " | "));
            Restart(); Mode("manrae", "auto");
            A(WithDayStop(Good(NewId()), "400"));
            Check(AgentReject().Contains("the day's profit stop is reached on PROP-1 this session") && prop1.Calls.Count == calls, "F5: and after a restart (read from the day file): " + AgentReject());
            ChartBridgeAgents.ForgetDayReachedForCheck();
            try { Gone(Path.Combine(Dir, "agent-manrae-day.txt")); } catch (Exception) { }
            Restart(); Mode("manrae", "auto");
            Order e = PlacedOn(prop1, WithDayStop(Good(NewId()), "400"));
            Check(e != null, "day stop: a fresh session one cent under the mark: the plan is placed: " + AgentReject());
            if (e != null) { e.OrderState = OrderState.Cancelled; Update(e); Advance(500); }
            // the session's value, set by that placed plan, also refuses a later plan that names none
            prop1.Items[AccountItem.UnrealizedProfitLoss] = 400;
            calls = prop1.Calls.Count;
            A(Good(NewId()));
            Check(AgentReject().Contains("the day's profit stop is reached on PROP-1 this session ($400, the plan's day stop") && prop1.Calls.Count == calls, "day stop: the session's value refuses a later plan that names none, nothing sent: " + AgentReject());
            prop1.Items.Remove(AccountItem.UnrealizedProfitLoss);
            Settle(prop1);
        });
        Part("kill all: a prop account NinjaTrader does not list right now is still in scope (F1)", () =>
        {
            // scenario A: in Auto on PROP-1; PROP-1 leaves the list; Kill all
            PropStart("PROP-1", true);
            Mode("manrae", "auto");
            Check(AutoFileThere && ModeNow() == "auto", "kill all F1 A setup: Auto on PROP-1, saved");
            lock (Account.All) Account.All.Remove(prop1);
            int s0 = N(page);
            P("{\"type\":\"agentKillAllProp\",\"cid\":\"kf1a\"}");
            Check(M.Killed && ModeNow() == "shadow" && !AutoFileThere && Any(page, s0, "agent manrae on PROP-1") && !Any(page, s0, "no agent is on prop accounts"),
                  "kill all F1 A: the account is not listed: the kill switch is on, Shadow, the saved Auto removed: " + string.Join(" | ", page.Skip(s0)));
            lock (Account.All) Account.All.Add(prop1);
            Advance(40000);
            Check(M.Killed && ModeNow() == "shadow" && !AutoFileThere, "kill all F1 A: the account is back: still killed, still Shadow");
            P("{\"type\":\"agentKill\",\"cid\":\"k\",\"agent\":\"manrae\",\"on\":false}");
            // scenario B: ChartBridge restarts, PROP-1 not listed yet, Kill all, the account arrives flat: no Auto, no plan placed
            PropStart("PROP-1", true);
            Mode("manrae", "auto");
            lock (Account.All) Account.All.Remove(prop1);
            Restart();
            Check(AutoFileThere && ModeNow() != "auto", "kill all F1 B setup: after the restart the saved Auto waits for the account");
            s0 = N(page);
            P("{\"type\":\"agentKillAllProp\",\"cid\":\"kf1b\"}");
            Check(M.Killed && ModeNow() == "shadow" && !AutoFileThere && !Any(page, s0, "no agent is on prop accounts"), "kill all F1 B: before the account is listed: killed, the saved Auto removed: " + string.Join(" | ", page.Skip(s0)));
            lock (Account.All) Account.All.Add(prop1);
            Last2();
            Advance(40000);
            int calls = prop1.Calls.Count;
            Check(M.Killed && ModeNow() == "shadow" && !NinjaTrader.Code.Output.Lines.Skip(Math.Max(0, NinjaTrader.Code.Output.Lines.Count - 40)).Any(x => x.Contains("Auto restored")), "kill all F1 B: the account arrives flat: Auto is not restored");
            Last2();
            A(Good(NewId()));
            Check(prop1.Calls.Count == calls && AgentReject().Contains("kill switch"), "kill all F1 B: and a plan is refused, nothing placed on PROP-1: " + AgentReject());
            P("{\"type\":\"agentKill\",\"cid\":\"k\",\"agent\":\"manrae\",\"on\":false}");
            // scenario C: a group whose third member is no longer listed; and N1, a group with the personal account in it
            string groupsWas = File.Exists(GroupsFile) ? File.ReadAllText(GroupsFile) : null;
            try
            {
                WriteGroup("PROP-1", "PROP-2", "PROP-GONE");
                PropStart("group:g1", true);
                Mode("manrae", "auto");
                s0 = N(page);
                P("{\"type\":\"agentKillAllProp\",\"cid\":\"kf1c\"}");
                Check(M.Killed && ModeNow() == "shadow" && !Any(page, s0, "no agent is on prop accounts"), "kill all F1 C: a group with a member NinjaTrader no longer lists: killed, Shadow: " + string.Join(" | ", page.Skip(s0)));
                P("{\"type\":\"agentKill\",\"cid\":\"k\",\"agent\":\"manrae\",\"on\":false}");
                WriteGroup("MINE-1", "PROP-1");
                PropStart("group:g1", true);
                Mode("manrae", "auto");
                s0 = N(page);
                int mineCalls = mine.Calls.Count;
                P("{\"type\":\"agentKillAllProp\",\"cid\":\"kn1\"}");
                Check(!M.Killed && mine.Calls.Count == mineCalls && Any(page, s0, "NOT STOPPED, still trading its prop accounts (it trades the personal account too; stop it on the Agent tab): manrae"),
                      "kill all N1: a group with the personal account in it is not touched, and the status line says so loudly: " + string.Join(" | ", page.Skip(s0)));
            }
            finally { if (groupsWas != null) File.WriteAllText(GroupsFile, groupsWas); else Gone(GroupsFile); ChartBridgeGroups.StartNow(); }
            Check(!ChartBridgeAgent.KillScope("MINE-1") && !ChartBridgeAgent.KillScope("SIM-E") && !ChartBridgeAgent.KillScope("Playback101") && !ChartBridgeAgent.KillScope("Backtest") && !ChartBridgeAgent.KillScope("") &&
                  ChartBridgeAgent.KillScope("PROP-1") && ChartBridgeAgent.KillScope("NOT-LISTED-9"), "kill all F1: in scope unless the personal account, a listed Sim account, Backtest, Playback or none");
        });
        Part("kill all: a saved Auto waiting with no seats is stopped too (F3)", () =>
        {
            string groupsWas = File.Exists(GroupsFile) ? File.ReadAllText(GroupsFile) : null;
            FileStream held = null;
            try
            {
                WriteGroup("PROP-1", "PROP-2");
                PropStart("group:g1", true);
                Mode("manrae", "auto");
                Check(AutoFileThere && ModeNow() == "auto", "kill all F3 setup: Auto on group Lucid (PROP-1, PROP-2), saved");
                string good = File.ReadAllText(GroupsFile);
                File.WriteAllText(GroupsFile, "broken\n");   // groups.txt cannot be read at the restart
                File.WriteAllText(GroupsFile + ".bak", "not a groups file");
                string goodCopy = File.Exists(GroupsFile + ".good") ? File.ReadAllText(GroupsFile + ".good") : null;
                try { Gone(GroupsFile + ".good"); } catch (Exception) { }   // no last good copy either: the machines wait
                ChartBridgeGroups.StartNow();
                Restart();
                Check(AutoFileThere && ModeNow() == "shadow" && M.StripJson().Contains("\"seats\":[]"), "kill all F3 setup: after the restart the saved Auto waits, no seats while groups.txt cannot be read: " + M.StripJson());
                int s0 = N(page);
                P("{\"type\":\"agentKillAllProp\",\"cid\":\"kf3\"}");
                Check(M.Killed && ModeNow() == "shadow" && !AutoFileThere && !Any(page, s0, "no agent is on prop accounts") && Any(page, s0, "its saved Auto was waiting"),
                      "kill all F3: with no seats and a saved Auto waiting: the kill switch is on and the saved Auto removed: " + string.Join(" | ", page.Skip(s0)));
                File.WriteAllText(GroupsFile, good);
                if (goodCopy != null) File.WriteAllText(GroupsFile + ".good", goodCopy);
                ChartBridgeGroups.StartNow();
                Last2();
                Advance(40000);
                int calls = prop1.Calls.Count + prop2.Calls.Count;
                Check(M.Killed && ModeNow() == "shadow" && !NinjaTrader.Code.Output.Lines.Skip(Math.Max(0, NinjaTrader.Code.Output.Lines.Count - 60)).Any(x => x.Contains("Auto restored")), "kill all F3: groups.txt readable again: Auto is not restored");
                A(GPlan(NewId(), "1,1", Rev()));
                Check(prop1.Calls.Count + prop2.Calls.Count == calls && AgentReject().Contains("kill switch"), "kill all F3: and a plan is refused, nothing placed: " + AgentReject());
            }
            finally
            {
                if (held != null) held.Dispose();
                try { Gone(GroupsFile + ".bak"); } catch (Exception) { }
                if (groupsWas != null) File.WriteAllText(GroupsFile, groupsWas); else Gone(GroupsFile);
                ChartBridgeGroups.StartNow();
                P("{\"type\":\"agentKill\",\"cid\":\"k\",\"agent\":\"manrae\",\"on\":false}");
            }
        });
        // ---- the review of 88's second look (REVIEW_2026-11-11_chartengine_88_delta.md): D1, D2, D3, A1, and the breaks no check caught
        Part("day stop: the reached latch survives a restart (a new process), is per session, and the roll clears it (D1)", () =>
        {
            PropStart("PROP-1", true);
            Mode("manrae", "auto");
            prop1.Items[AccountItem.UnrealizedProfitLoss] = 400;
            A(WithDayStop(Good(NewId()), "400"));                              // refused at the plan check: latched there
            Check(AgentReject().Contains("is reached on PROP-1 this session"), "D1 setup: reached at a refusal: " + AgentReject());
            prop1.Items[AccountItem.UnrealizedProfitLoss] = 0;                 // the day falls back under the mark
            int calls = prop1.Calls.Count;
            Restart(); Mode("manrae", "auto");                                 // a new process: the shared latch starts empty
            A(WithDayStop(Good(NewId()), "5000"));
            Check(AgentReject().Contains("is reached on PROP-1 this session") && AgentReject().Contains("read back from the day file") && prop1.Calls.Count == calls,
                  "D1: after a restart, read back from the day file: a plan naming a higher mark is refused, nothing sent: " + AgentReject());
            // the 18:00 roll: a new session; the latch was the old session's
            et = new DateTime(2026, 10, 11, 18, 0, 30);                        // Sunday's open: the next session (Monday's)
            Advance(2000);
            Mode("manrae", "auto");                                            // Auto ended with Friday's trading day (F4)
            Check(!FileText("agent-manrae-day.txt").Contains("#dayreached"), "D1: the roll clears the saved latch: " + FileText("agent-manrae-day.txt").Replace("\n", " | "));
            et = new DateTime(2026, 10, 12, 10, 0, 0);                         // Monday 10:00, inside the entry window
            Advance(1000);
            Mode("manrae", "auto");
            Order e = PlacedOn(prop1, WithDayStop(Good(NewId()), "400"));
            Check(e != null, "D1: the latch is per session: the new session places a plan on PROP-1: " + AgentReject());
            Restart(); Mode("manrae", "auto");
            Check(e != null && ChartBridgeAgents.DayReachedWords("2026-10-12", "PROP-1") == null, "D1: and a restart in the new session reads no old latch back");
            Settle(prop1);
            prop1.Items.Remove(AccountItem.UnrealizedProfitLoss);
        });
        Part("day stop: a plan naming a higher mark before the next pass is refused by the session's mark (D3)", () =>
        {
            PropStart("PROP-1", true);
            Mode("manrae", "auto");
            Order e = PlacedOn(prop1, WithDayStop(Good(NewId()), "600"));
            if (e != null) { e.OrderState = OrderState.Cancelled; Update(e); }
            int calls = prop1.Calls.Count;
            prop1.Items[AccountItem.UnrealizedProfitLoss] = 700;               // no pass in between
            A(WithDayStop(Good(NewId()), "5000"));
            Check(e != null && AgentReject().Contains("is reached on PROP-1 this session ($600") && prop1.Calls.Count == calls && Last(agentOut, "agentState").Contains(",\"dayStop\":600}"),
                  "D3: refused by the session's 600, nothing sent, and the session's mark is still 600: " + AgentReject() + " " + Last(agentOut, "agentState"));
            prop1.Items.Remove(AccountItem.UnrealizedProfitLoss);
            Settle(prop1);
        });
        Part("kill all: a hand order and the agent's close both fill: the line says the account is short (A1)", () =>
        {
            PropStart("PROP-1", true);
            Mode("manrae", "auto");
            Order e = PlacedOn(prop1, Good(NewId()));
            Fill(e, 1, 24999);
            Advance(500);
            Order hand = prop1.CreateOrder(mnq, OrderAction.Sell, OrderType.Limit, OrderEntry.Manual, TimeInForce.Day, 1, 25050, 0, "", "Exit", NinjaTrader.Core.Globals.MaxDate, null);
            hand.OrderState = OrderState.Working; lock (prop1.Orders) prop1.Orders.Add(hand);
            int s0 = N(page);
            P("{\"type\":\"agentKillAllProp\",\"cid\":\"ka1\"}");
            Advance(500);
            foreach (Order o in Legs(prop1, e)) if (IsLive(o)) { o.OrderState = OrderState.Cancelled; Update(o); }
            Advance(1500);
            Order cl = FlatOn(prop1);
            Check(e != null && cl != null, "A1 setup: the agent's close is out with the hand order resting");
            if (cl == null) return;
            Fill(hand, 1, 25050);                                              // the hand order fills first ...
            Fill(cl, 1, 25049);                                                // ... and the close too: short 1
            Advance(3000);
            Check(PosOf(prop1, mnq) == -1 && Any(page, s0, "PROP-1 MNQ is now SHORT 1: agent manrae's close and an order placed by hand both filled. ChartBridge sends nothing for it; act in NinjaTrader now"),
                  "A1: the line says plainly the account is short 1 and why: " + string.Join(" | ", page.Skip(s0).Where(x => x.Contains("PROP-1 MNQ"))));
            Check(Any(page, s0, "On the account and contract a trader holds, its position is closed whole, a contract added by hand included (an account a bot trades is the bot's for the day)"),
                  "F7 (Anthony 2026-11-11): Kill all's line says the trader's position is closed whole, a contract added by hand included");
            Deliver(prop1.Name, mnq, MarketPosition.Long, 1, 25000, "HANDBACK" + Guid.NewGuid().ToString("N").Substring(0, 6));
            SetPos(prop1, mnq, 0);
            Settle(prop1);
            P("{\"type\":\"agentKill\",\"cid\":\"k\",\"agent\":\"manrae\",\"on\":false}");
        });
        Part("Auto ends at 17:00:00 exactly, and setting Auto again while in Auto does not renew its day (F4)", () =>
        {
            PropStart("PROP-1", true);
            Mode("manrae", "auto");
            et = new DateTime(2026, 10, 9, 16, 59, 59);
            Advance(500);
            Check(ModeNow() == "auto", "F4: 16:59:59: still Auto");
            et = new DateTime(2026, 10, 9, 17, 0, 0);
            Advance(500);
            Check(ModeNow() == "shadow", "F4: 17:00:00: Auto is off");
            PropStart("PROP-1", true);
            Mode("manrae", "auto");
            et = new DateTime(2026, 10, 12, 10, 0, 0);                         // the next trading day, no pass yet
            P("{\"type\":\"agentMode\",\"cid\":\"m\",\"agent\":\"manrae\",\"mode\":\"auto\"}");   // Auto again while in Auto
            int calls = prop1.Calls.Count;
            A(Good(NewId()));
            Check(prop1.Calls.Count == calls && AgentReject().Contains("the trading day ended (17:00 ET)"), "F4: Auto set again while in Auto keeps its first day: the plan is refused: " + AgentReject());
        });
        Part("kill all: an agent on the personal account with a saved Auto file is never killed (F3)", () =>
        {
            PropStart("MINE-1", true);
            Mode("manrae", "auto");
            File.WriteAllLines(AutoFilePath, new[] { "# made-up", "# test", "auto\tMINE-1" });   // left by hand
            P("{\"type\":\"agentKillAllProp\",\"cid\":\"kp\"}");
            Check(!M.Killed && ModeNow() == "auto", "F3: the personal account is never touched, a saved Auto file or not");
            try { Gone(AutoFilePath); } catch (Exception) { }
        });
        Part("kill all: the kill switch and Shadow go on before the flatten (N1)", () =>
        {
            PropStart("PROP-1", true);
            Mode("manrae", "auto");
            Order e = PlacedOn(prop1, Good(NewId()));
            Fill(e, 1, 24999);
            Advance(500);
            int s0 = N(page);
            try
            {
                ChartBridgeAgent.FlattenFaultForCheck = "manrae";
                P("{\"type\":\"agentKillAllProp\",\"cid\":\"kn1b\"}");
            }
            finally { ChartBridgeAgent.FlattenFaultForCheck = null; }
            Check(e != null && M.Killed && ModeNow() == "shadow" && !AutoFileThere && Any(page, s0, "its flatten could NOT be started (a fault made by the harness): act in NinjaTrader now"),
                  "kill all N1: the flatten throws: the agent is still killed, Shadow, its saved Auto removed, and the line says act now: " + string.Join(" | ", page.Skip(s0)));
            Settle(prop1);
            P("{\"type\":\"agentKill\",\"cid\":\"k\",\"agent\":\"manrae\",\"on\":false}");
        });
        Part("Auto ends with its trading day at the plan check too (F4)", () =>
        {
            PropStart("PROP-1", true);
            Mode("manrae", "auto");
            Check(ModeNow() == "auto", "F4 setup: Auto on PROP-1 at 10:00");
            et = new DateTime(2026, 10, 12, 10, 0, 0);   // the PC slept from Friday to Monday: no pass has run since it woke
            Last2();
            int calls = prop1.Calls.Count;
            A(Good(NewId()));
            Check(prop1.Calls.Count == calls && AgentReject().Contains("the trading day ended (17:00 ET): Auto is off for agent manrae") && ModeNow() == "shadow" && !AutoFileThere,
                  "F4: a plan in the moment after a wake, before any pass: refused, Auto off, the saved Auto removed: " + AgentReject());
            Mode("manrae", "auto");
            Order e = PlacedOn(prop1, Good(NewId()));
            Check(e != null, "F4: Auto set again on the new trading day: placed: " + AgentReject());
            Settle(prop1);
        });
        Part("day stop: the day's number not known is said once (F6)", () =>
        {
            PropStart("PROP-1", true);
            Mode("manrae", "auto");
            Order e = PlacedOn(prop1, WithDayStop(Good(NewId()), "400"));
            Fill(e, 1, 24999);
            prop1.Items[AccountItem.UnrealizedProfitLoss] = double.NaN;   // NinjaTrader gives no open P&L: the day's number is not known
            int s0 = N(page);
            Advance(6000);
            Check(e != null && page.Skip(s0).Count(x => x.Contains("the day's profit stop ($400) is NOT checked on PROP-1: the day's number is not known")) == 1 && FlatClose(prop1) == null,
                  "F6/N7: the day's number not known: said once to the pages, nothing closed: " + string.Join(" | ", page.Skip(s0).Where(x => x.Contains("NOT checked"))));
            prop1.Items.Remove(AccountItem.UnrealizedProfitLoss);
            Settle(prop1);
        });
        Part("kill all is never refused for the action rate (N2)", () =>
        {
            PropStart("PROP-1", true);
            Mode("manrae", "auto");
            for (int i = 0; i < 12; i++) OnClient(pc, "{\"type\":\"agentKill\",\"cid\":\"r" + i + "\",\"agent\":\"manrae\",\"on\":false}");
            Check(PageReject().Contains("too many order actions"), "kill all N2 setup: an ordinary message is refused as too many: " + PageReject());
            int s0 = N(page);
            OnClient(pc, "{\"type\":\"agentKillAllProp\",\"cid\":\"kn2\"}");
            Check(M.Killed && ModeNow() == "shadow" && Any(page, s0, "Kill all (prop accounts): agent manrae on PROP-1"), "kill all N2: sent right after, it is carried out: " + string.Join(" | ", page.Skip(s0)));
            clock += 2000;
            P("{\"type\":\"agentKill\",\"cid\":\"k\",\"agent\":\"manrae\",\"on\":false}");
        });
        // ---- 0.6.22: the lanes run themselves (the lane rule), against a made-up answer of The Desk's GET /api/lane-accounts
        Part("0.6.22 the lane rule: a typed prop account joins its lane benched; a passed, blown or retyped one leaves once flat", () =>
        {
            ChartBridgeGroups.LaneHarnessManual = true;
            ChartBridgeGroups.LaneForget();
            string groupsWas = File.Exists(GroupsFile) ? File.ReadAllText(GroupsFile) : null;
            PropStart("-", true);   // the personal account picked (MINE-1); manrae on None
            Action<string> lanes = extra =>
            {
                File.WriteAllText(GroupsFile, ChartBridgeGroups.Header + "\n#\n" +
                    "group\tg1\tEvals\ton\t-\t-\t-\t-\t-\t-\t-\teval\t-\n" +
                    "group\tg2\tFunded\ton\t-\t-\t-\t-\t-\t-\t-\tfunded\t-\n" + extra);
                ChartBridgeGroups.StartNow();
            };
            Func<string, string, string, bool, string> row = (acct, kind, outcome, archived) =>
                "{\"account\":\"" + acct + "\",\"kind\":" + (kind == null ? "null" : "\"" + kind + "\"") + ",\"outcome\":" + (outcome == null ? "null" : "\"" + outcome + "\"") +
                ",\"archived\":" + (archived ? "true" : "false") + ",\"hasRules\":true,\"why\":null,\"size\":50000.0,\"dailyLoss\":1000.0,\"drawdown\":2000.0,\"drawdownType\":\"eod\"," +
                "\"lockAt\":0.0,\"target\":3000.0,\"consistency\":0.0,\"maxMinis\":4,\"maxMicros\":40,\"typeId\":\"made-up-50k\"}";
            Func<string[], int> apply = rs =>
            {
                string why;
                List<ChartBridgeGroups.LaneRow> rows = ChartBridgeGroups.LaneRows("{\"v\":1,\"accounts\":[" + string.Join(",", rs) + "],\"asOf\":\"2026-11-13T00:00:00Z\"}", out why);
                Check(rows != null, "0.6.22 lane rule: the made-up answer reads: " + why);
                return ChartBridgeGroups.LaneApply(rows);
            };
            try
            {
                lanes("");
                // JOIN: PROP-1 (eval) and PROP-2 (funded) join their lanes, benched; the personal account and a Sim account never
                int n = apply(new[] { row("PROP-1", "eval", null, false), row("PROP-2", "funded", null, false), row("MINE-1", "eval", null, false), row("SIM-E", "eval", null, false), row("NOT-LISTED", "eval", null, false) });
                Check(n == 2 && ChartBridgeGroups.GroupOf("PROP-1") == "g1" && ChartBridgeGroups.GroupOf("PROP-2") == "g2", "0.6.22 lane rule: each typed prop account joins the one lane of its kind: " + n);
                Check(ChartBridgeGroups.BenchedOf("g1").Contains("PROP-1") && ChartBridgeGroups.BenchedOf("g2").Contains("PROP-2"), "0.6.22 lane rule: it joins ON the bench (disarmed until Anthony takes it off)");
                Check(ChartBridgeGroups.GroupOf("MINE-1") == null && ChartBridgeGroups.GroupOf("SIM-E") == null && ChartBridgeGroups.GroupOf("NOT-LISTED") == null,
                      "0.6.22 lane rule: never the personal account, never a Sim account, never one NinjaTrader does not list");
                string gj = ChartBridgeGroups.GroupsJson();
                Check(gj.Contains("\"laneLog\":[{\"at\":") && gj.Contains("added: 1 eval account, PROP-1, on the bench (rule)") && gj.Contains("added: 1 funded account, PROP-2, on the bench (rule)"),
                      "0.6.22 lane rule: each move is a line on its lane (the groups message's laneLog)");
                Check(Logged("lane rule: added: 1 eval account, PROP-1"), "0.6.22 lane rule: and in the Output window");
                Check(apply(new[] { row("PROP-1", "eval", null, false), row("PROP-2", "funded", null, false) }) == 0, "0.6.22 lane rule: the next minute nothing moves again");
                // LEAVE once flat: PROP-1 passes (promoted) while it holds a position: it stays and says why; flat: it leaves
                Position held = new Position { Instrument = mnq, MarketPosition = MarketPosition.Long, Quantity = 1, AveragePrice = 25000 };
                prop1.Positions.Add(held);   // NinjaTrader's list only (no position event: nothing for ChartBridge to remember after this part)
                Check(apply(new[] { row("PROP-1", "eval", "promoted", false) }) == 0 && ChartBridgeGroups.GroupOf("PROP-1") == "g1" && ChartBridgeGroups.GroupsJson().Contains("PROP-1 is passed (promoted) on The Desk: it leaves Evals once flat"),
                      "0.6.22 lane rule: a passed eval holding a position stays until flat, and says so");
                prop1.Positions.Remove(held);
                Check(apply(new[] { row("PROP-1", "eval", "promoted", false) }) == 1 && ChartBridgeGroups.GroupOf("PROP-1") == null && ChartBridgeGroups.GroupsJson().Contains("removed: PROP-1 (passed (promoted) on The Desk) (rule)"),
                      "0.6.22 lane rule: flat, the passed eval leaves the eval lane");
                Check(apply(new[] { row("PROP-1", "eval", "promoted", false) }) == 0 && ChartBridgeGroups.GroupOf("PROP-1") == null, "0.6.22 lane rule: an account with an outcome never joins again");
                // the same account retyped funded on The Desk (one firm style): it leaves the eval lane, then joins the funded lane, benched
                apply(new[] { row("PROP-1", "eval", null, false) });
                Check(ChartBridgeGroups.GroupOf("PROP-1") == "g1", "0.6.22 lane rule: (setup) PROP-1 on the eval lane again");
                Check(apply(new[] { row("PROP-1", "funded", null, false) }) == 1 && ChartBridgeGroups.GroupOf("PROP-1") == null, "0.6.22 lane rule: retyped funded: it leaves the eval lane first");
                Check(apply(new[] { row("PROP-1", "funded", null, false) }) == 1 && ChartBridgeGroups.GroupOf("PROP-1") == "g2" && ChartBridgeGroups.BenchedOf("g2").Contains("PROP-1"),
                      "0.6.22 lane rule: then joins the funded lane, benched");
                // blown and archived leave; a type taken away (kind null) leaves it where it is
                Check(apply(new[] { row("PROP-2", null, null, false) }) == 0 && ChartBridgeGroups.GroupOf("PROP-2") == "g2", "0.6.22 lane rule: no type now: left where it is (never a guess)");
                Check(apply(new[] { row("PROP-2", "funded", "blown", false) }) == 1 && ChartBridgeGroups.GroupOf("PROP-2") == null, "0.6.22 lane rule: blown: it leaves");
                Check(apply(new[] { row("PROP-1", "funded", null, true) }) == 1 && ChartBridgeGroups.GroupOf("PROP-1") == null, "0.6.22 lane rule: archived on The Desk: it leaves");
                // 0.6.23 (Anthony 2026-11-13: "If I make a move, that's the move"): a hand removal from a lane sticks; a hand add clears it
                string handFile = Path.Combine(Dir, "lane-hand.txt");
                try { Gone(handFile); } catch (Exception) { }
                ChartBridgeGroups.LaneForget();
                lanes("");
                Check(apply(new[] { row("PROP-1", "eval", null, false) }) == 1 && ChartBridgeGroups.GroupOf("PROP-1") == "g1", "0.6.23 hand: (setup) PROP-1 joins the eval lane by the rule");
                Check(!File.Exists(handFile), "0.6.23 hand: a move by the rule never writes the hand list");
                P("{\"type\":\"accountGroup\",\"cid\":\"hout\",\"account\":\"PROP-1\",\"group\":null}");
                Check(ChartBridgeGroups.GroupOf("PROP-1") == null && File.Exists(handFile) && File.ReadAllText(handFile).StartsWith(ChartBridgeGroups.HandHeader, StringComparison.Ordinal) &&
                      File.ReadAllText(handFile).Contains("out\tPROP-1\t") && File.ReadAllText(handFile).Contains("\tEvals\teval"),
                      "0.6.23 hand: Remove on the page takes it out and keeps it in lane-hand.txt: " + (File.Exists(handFile) ? File.ReadAllText(handFile) : "(no file)"));
                Check(apply(new[] { row("PROP-1", "eval", null, false) }) == 0 && ChartBridgeGroups.GroupOf("PROP-1") == null, "0.6.23 hand: the rule leaves it out");
                string hj = ChartBridgeGroups.GroupsJson();
                Check(hj.Contains("PROP-1 was taken out by hand: the rule leaves it out (put it in a group by hand to undo)") &&
                      hj.Contains("\"laneRule\":{\"state\":") && hj.Contains("\"handOut\":[{\"account\":\"PROP-1\",\"from\":\"Evals\",\"type\":\"eval\",\"at\":"),
                      "0.6.23 hand: said on the lane, and the groups message lists it under laneRule.handOut: " + hj.Substring(Math.Max(0, hj.IndexOf("\"laneRule\""))));
                ChartBridgeGroups.LaneForget();   // as after a restart: the list comes back from its file
                Check(apply(new[] { row("PROP-1", "eval", null, false) }) == 0 && ChartBridgeGroups.GroupOf("PROP-1") == null, "0.6.23 hand: a restart keeps it out (read from lane-hand.txt)");
                P("{\"type\":\"accountGroup\",\"cid\":\"hin\",\"account\":\"PROP-1\",\"group\":\"g1\",\"size\":50000,\"dailyLoss\":1000,\"drawdown\":2000,\"drawdownType\":\"eod\",\"lockAt\":0,\"target\":3000,\"consistency\":0,\"maxMinis\":4,\"maxMicros\":40,\"typeId\":\"made-up-50k\"}");
                Check(ChartBridgeGroups.GroupOf("PROP-1") == "g1" && !File.ReadAllText(handFile).Contains("PROP-1") && !ChartBridgeGroups.GroupsJson().Contains("\"handOut\":[{\"account\":\"PROP-1\""),
                      "0.6.23 hand: putting it in a group by hand clears it: " + ChartBridgeGroups.GroupOf("PROP-1") + " " + AgentReject());
                Check(apply(new[] { row("PROP-1", "eval", "promoted", false) }) == 1 && ChartBridgeGroups.GroupOf("PROP-1") == null && !File.ReadAllText(handFile).Contains("PROP-1"),
                      "0.6.23 hand: the rule still takes a passed account out once flat, and that is not a hand removal");
                // the review of 111: a hand move that lands between the rule's first read and its join is never undone
                ChartBridgeGroups.LaneRaceHook = who => { P("{\"type\":\"accountGroup\",\"cid\":\"race1\",\"account\":\"" + who + "\",\"group\":\"g1\",\"size\":50000,\"dailyLoss\":1000,\"drawdown\":2000,\"drawdownType\":\"eod\",\"lockAt\":0,\"target\":3000,\"consistency\":0,\"maxMinis\":4,\"maxMicros\":40,\"typeId\":\"made-up-50k\"}"); P("{\"type\":\"accountGroup\",\"cid\":\"race2\",\"account\":\"" + who + "\",\"group\":null}"); };
                Check(apply(new[] { row("PROP-1", "eval", null, false) }) == 0 && ChartBridgeGroups.GroupOf("PROP-1") == null && File.ReadAllText(handFile).Contains("out\tPROP-1\t"),
                      "0.6.23 (the review of 111): a hand Remove that finished after the rule's first read: the rule reads again under ChangeGate and does not join it back");
                ChartBridgeGroups.LaneRaceHook = who => P("{\"type\":\"accountGroup\",\"cid\":\"race3\",\"account\":\"" + who + "\",\"group\":\"g2\",\"size\":50000,\"dailyLoss\":1000,\"drawdown\":2000,\"drawdownType\":\"eod\",\"lockAt\":0,\"target\":3000,\"consistency\":0,\"maxMinis\":4,\"maxMicros\":40,\"typeId\":\"made-up-50k\"}");
                Check(ChartBridgeGroups.GroupOf("PROP-2") == null && apply(new[] { row("PROP-2", "eval", null, false) }) == 0 && ChartBridgeGroups.GroupOf("PROP-2") == "g2",
                      "0.6.23 (the review of 111): moved by hand into another group meanwhile: left where he put it: " + ChartBridgeGroups.GroupOf("PROP-2"));
                ChartBridgeGroups.LaneRaceHook = null;
                // the review of 111, point 2: lane-hand.txt that cannot be saved is an error on every lane card, not only a log line
                Directory.CreateDirectory(handFile + ".tmp");   // the save's temp file cannot be made
                try
                {
                    P("{\"type\":\"accountGroup\",\"cid\":\"hsin\",\"account\":\"PROP-1\",\"group\":\"g1\",\"size\":50000,\"dailyLoss\":1000,\"drawdown\":2000,\"drawdownType\":\"eod\",\"lockAt\":0,\"target\":3000,\"consistency\":0,\"maxMinis\":4,\"maxMicros\":40,\"typeId\":\"made-up-50k\"}");
                    P("{\"type\":\"accountGroup\",\"cid\":\"hsave\",\"account\":\"PROP-1\",\"group\":null}");
                    string sj = ChartBridgeGroups.GroupsJson();
                    Check(ChartBridgeGroups.GroupOf("PROP-1") == null && sj.Contains("\"laneRule\":{\"state\":\"error\",\"why\":\"lane-hand.txt could not be saved (") && sj.Contains("a restart would forget the accounts taken out by hand"),
                          "0.6.23 (the review of 111): a save that fails reads state error with why: " + sj.Substring(Math.Max(0, sj.IndexOf("\"laneRule\""))));
                    Check(apply(new[] { row("PROP-1", "eval", null, false) }) == 0 && ChartBridgeGroups.GroupOf("PROP-1") == null, "0.6.23: and the list still holds in memory this run");
                }
                finally { Directory.Delete(handFile + ".tmp"); }
                P("{\"type\":\"accountGroup\",\"cid\":\"hback\",\"account\":\"PROP-1\",\"group\":\"g1\",\"size\":50000,\"dailyLoss\":1000,\"drawdown\":2000,\"drawdownType\":\"eod\",\"lockAt\":0,\"target\":3000,\"consistency\":0,\"maxMinis\":4,\"maxMicros\":40,\"typeId\":\"made-up-50k\"}");
                P("{\"type\":\"accountGroup\",\"cid\":\"hout2\",\"account\":\"PROP-1\",\"group\":null}");
                Check(ChartBridgeGroups.GroupsJson().Contains("\"laneRule\":{\"state\":") && !ChartBridgeGroups.GroupsJson().Contains("could not be saved"), "0.6.23: the next save that works clears the error");
                P("{\"type\":\"accountGroup\",\"cid\":\"p2out\",\"account\":\"PROP-2\",\"group\":null}");   // PROP-2 out of g2 again for the checks below
                try { Gone(handFile); } catch (Exception) { }
                ChartBridgeGroups.LaneForget();                                                                  // a clean hand list for them
                // 0.6.23 (Anthony 2026-11-13, the board 16:05Z and 16:10Z): "I was more referring to me moving an eval onto my group trader
                // or copier", and "stay out until I add it". A group of his own (no Type) stands in for his Copier here.
                lanes("group\tg3\tCopier\ton\t-\t-\t-\t-\t-\t-\t-\t-\t-\n");
                Check(ChartBridgeGroups.GroupsJson().Contains("\"outside\":null"), "0.6.23 outside: null until The Desk's rows are read (not known, never an empty list)");
                Check(apply(new[] { row("PROP-1", "eval", null, false) }) == 1 && ChartBridgeGroups.GroupOf("PROP-1") == "g1", "0.6.23 own group: (setup) the eval PROP-1 is in the eval lane");
                P("{\"type\":\"accountGroup\",\"cid\":\"own1\",\"account\":\"PROP-1\",\"group\":\"g3\",\"size\":50000,\"dailyLoss\":1000,\"drawdown\":2000,\"drawdownType\":\"eod\",\"lockAt\":0,\"target\":3000,\"consistency\":0,\"maxMinis\":4,\"maxMicros\":40,\"typeId\":\"made-up-50k\"}");
                Check(ChartBridgeGroups.GroupOf("PROP-1") == "g3", "0.6.23 own group: a hand move puts it into his Copier group: " + ChartBridgeGroups.GroupOf("PROP-1") + " " + PageReject());
                Check(apply(new[] { row("PROP-1", "eval", null, false) }) == 0 && apply(new[] { row("PROP-1", "eval", null, false) }) == 0 && ChartBridgeGroups.GroupOf("PROP-1") == "g3",
                      "0.6.23 own group: rule passes run and it is still in his Copier group (never moved out, never back to a lane)");
                string oj = ChartBridgeGroups.GroupsJson();
                Check(oj.Contains("\"outside\":[{\"account\":\"PROP-1\",\"kind\":\"eval\",\"group\":\"Copier\",\"copier\":null,\"byHand\":false}]"),
                      "0.6.23 outside: the Unassigned row lists it, marked with the group it is in: " + oj.Substring(Math.Max(0, oj.IndexOf("\"laneRule\""))));
                P("{\"type\":\"accountGroup\",\"cid\":\"own2\",\"account\":\"PROP-1\",\"group\":null}");
                Check(ChartBridgeGroups.GroupOf("PROP-1") == null && File.Exists(handFile) && File.ReadAllText(handFile).Contains("out\tPROP-1\t") && File.ReadAllText(handFile).Contains("\tCopier\t-"),
                      "0.6.23 own group: a hand remove from his Copier group goes on the hand list too: " + (File.Exists(handFile) ? File.ReadAllText(handFile) : "(no file)"));
                Check(apply(new[] { row("PROP-1", "eval", null, false) }) == 0 && apply(new[] { row("PROP-1", "eval", null, false) }) == 0 && ChartBridgeGroups.GroupOf("PROP-1") == null,
                      "0.6.23 own group: rule passes run and it is in no group (kept out until he adds it)");
                oj = ChartBridgeGroups.GroupsJson();
                Check(oj.Contains("\"handOut\":[{\"account\":\"PROP-1\",\"from\":\"Copier\",\"type\":null,\"at\":") &&
                      oj.Contains("\"outside\":[{\"account\":\"PROP-1\",\"kind\":\"eval\",\"group\":null,\"copier\":null,\"byHand\":true}]"),
                      "0.6.23 own group: handOut says the group it left (no Type: type null), and outside marks it kept out by hand: " + oj.Substring(Math.Max(0, oj.IndexOf("\"laneRule\""))));
                ChartBridgeGroups.LaneForget();   // a restart: the "-" line reads back
                Check(apply(new[] { row("PROP-1", "eval", null, false) }) == 0 && ChartBridgeGroups.GroupOf("PROP-1") == null && !ChartBridgeGroups.GroupsJson().Contains("lane-hand.txt does not read"),
                      "0.6.23 own group: a restart keeps it out (the line of a group with no Type reads back)");
                ChartBridgeSwitches.Note("copier", "on"); ChartBridgeCopier.HarnessManual = true; ChartBridgeCopier.Start();
                P("{\"type\":\"copierFollower\",\"cid\":\"lcf1\",\"account\":\"PROP-1\",\"on\":false,\"qty\":1,\"size\":\"micro\",\"lossLimit\":null}");
                apply(new[] { row("PROP-1", "eval", null, false) });
                oj = ChartBridgeGroups.GroupsJson();
                Check(oj.Contains("\"outside\":[{\"account\":\"PROP-1\",\"kind\":\"eval\",\"group\":null,\"copier\":\"follower\",\"byHand\":true}]") && ChartBridgeGroups.GroupOf("PROP-1") == null,
                      "0.6.23 outside: a copier follower (off here) is marked with the copier, and the rule leaves it out: " + PageReject() + " " + oj.Substring(Math.Max(0, oj.IndexOf("\"outside\""))));
                P("{\"type\":\"copierFollowerRemove\",\"cid\":\"lcf2\",\"account\":\"PROP-1\"}");
                Check(!PageReject().Contains("lcf2"), "0.6.23 outside: (cleanup) the follower row removed: " + PageReject());
                ChartBridgeCopier.Stop(); ChartBridgeCopier.HarnessManual = false; ChartBridgeSwitches.Note("copier", "off");
                P("{\"type\":\"accountGroup\",\"cid\":\"own3\",\"account\":\"PROP-1\",\"group\":\"g1\",\"size\":50000,\"dailyLoss\":1000,\"drawdown\":2000,\"drawdownType\":\"eod\",\"lockAt\":0,\"target\":3000,\"consistency\":0,\"maxMinis\":4,\"maxMicros\":40,\"typeId\":\"made-up-50k\"}");
                apply(new[] { row("PROP-1", "eval", null, false) });
                oj = ChartBridgeGroups.GroupsJson();
                Check(ChartBridgeGroups.GroupOf("PROP-1") == "g1" && !File.ReadAllText(handFile).Contains("PROP-1") && oj.Contains("\"outside\":[]"),
                      "0.6.23 own group: his own add to the lane clears it, and it leaves the Unassigned row: " + oj.Substring(Math.Max(0, oj.IndexOf("\"laneRule\""))));
                // the re-check of 111: deleting his Copier group is a hand removal of each member
                P("{\"type\":\"accountGroup\",\"cid\":\"own4\",\"account\":\"PROP-1\",\"group\":\"g3\",\"size\":50000,\"dailyLoss\":1000,\"drawdown\":2000,\"drawdownType\":\"eod\",\"lockAt\":0,\"target\":3000,\"consistency\":0,\"maxMinis\":4,\"maxMicros\":40,\"typeId\":\"made-up-50k\"}");
                Check(ChartBridgeGroups.GroupOf("PROP-1") == "g3", "0.6.23 group delete: (setup) PROP-1 moved by hand into his Copier group: " + PageReject());
                P("{\"type\":\"groupDelete\",\"cid\":\"own5\",\"group\":\"g3\"}");
                Check(ChartBridgeGroups.GroupOf("PROP-1") == null && File.ReadAllText(handFile).Contains("out\tPROP-1\t") && File.ReadAllText(handFile).Contains("\tCopier\t-"),
                      "0.6.23 group delete: his Copier group deleted: its eval member goes on the hand list: " + File.ReadAllText(handFile));
                Check(apply(new[] { row("PROP-1", "eval", null, false) }) == 0 && ChartBridgeGroups.GroupOf("PROP-1") == null, "0.6.23 group delete: a rule pass leaves it in no group");
                ChartBridgeGroups.LaneForget();
                Check(apply(new[] { row("PROP-1", "eval", null, false) }) == 0 && ChartBridgeGroups.GroupOf("PROP-1") == null, "0.6.23 group delete: and across a restart");
                // Q-H1 (Anthony 2026-11-13, "also removed"): a blown, passed or archived account leaves his own group once flat, as the lifecycle rule
                lanes("group\tg3\tCopier\ton\t-\t-\t-\t-\t-\t-\t-\t-\t-\n");
                P("{\"type\":\"accountGroup\",\"cid\":\"own6\",\"account\":\"PROP-1\",\"group\":\"g3\",\"size\":50000,\"dailyLoss\":1000,\"drawdown\":2000,\"drawdownType\":\"eod\",\"lockAt\":0,\"target\":3000,\"consistency\":0,\"maxMinis\":4,\"maxMicros\":40,\"typeId\":\"made-up-50k\"}");
                Check(ChartBridgeGroups.GroupOf("PROP-1") == "g3" && !File.ReadAllText(handFile).Contains("PROP-1"), "0.6.23 lifecycle: (setup) PROP-1 in his Copier group by hand, off the hand list");
                Check(apply(new[] { row("PROP-1", "funded", null, false) }) == 0 && ChartBridgeGroups.GroupOf("PROP-1") == "g3", "0.6.23 lifecycle: retyped on The Desk, it stays in his own group (only a lane follows the type)");
                Position held2 = new Position { Instrument = mnq, MarketPosition = MarketPosition.Long, Quantity = 1, AveragePrice = 25000 };
                prop1.Positions.Add(held2);
                Check(apply(new[] { row("PROP-1", "eval", "blown", false) }) == 0 && ChartBridgeGroups.GroupOf("PROP-1") == "g3" && ChartBridgeGroups.GroupsJson().Contains("PROP-1 is blown on The Desk: it leaves Copier once flat"),
                      "0.6.23 lifecycle: blown while it holds a position: it stays in his group until flat, and says so");
                prop1.Positions.Remove(held2);
                Check(apply(new[] { row("PROP-1", "eval", "blown", false) }) == 1 && ChartBridgeGroups.GroupOf("PROP-1") == null && !File.ReadAllText(handFile).Contains("PROP-1") && ChartBridgeGroups.GroupsJson().Contains("removed: PROP-1 (blown on The Desk) (rule)"),
                      "0.6.23 lifecycle: flat, the blown account leaves his Copier group, as the lifecycle rule (not a hand move: the hand list is untouched)");
                P("{\"type\":\"accountGroup\",\"cid\":\"own7\",\"account\":\"PROP-1\",\"group\":\"g3\",\"size\":50000,\"dailyLoss\":1000,\"drawdown\":2000,\"drawdownType\":\"eod\",\"lockAt\":0,\"target\":3000,\"consistency\":0,\"maxMinis\":4,\"maxMicros\":40,\"typeId\":\"made-up-50k\"}");
                Check(apply(new[] { row("PROP-1", "eval", null, true) }) == 1 && ChartBridgeGroups.GroupOf("PROP-1") == null, "0.6.23 lifecycle: archived on The Desk: it leaves his group too");
                // the re-check of 111: an account the copier has is placed (never joined); let go by hand, it goes on the hand list
                ChartBridgeSwitches.Note("copier", "on"); ChartBridgeCopier.HarnessManual = true; ChartBridgeCopier.Start();
                P("{\"type\":\"copierFollower\",\"cid\":\"lcf3\",\"account\":\"PROP-1\",\"on\":true,\"qty\":1,\"size\":\"micro\",\"lossLimit\":null}");
                Check(!File.ReadAllText(handFile).Contains("PROP-1") && apply(new[] { row("PROP-1", "eval", null, false) }) == 0 && ChartBridgeGroups.GroupOf("PROP-1") == null &&
                      ChartBridgeGroups.GroupsJson().Contains("PROP-1 is a copier follower: the rule leaves it out"),
                      "0.6.23 copier: a copier follower in no group (not on the hand list) is placed: the rule never joins it, and says so: " + PageReject());
                P("{\"type\":\"copierFollower\",\"cid\":\"lcf3b\",\"account\":\"PROP-1\",\"on\":false,\"qty\":1,\"size\":\"micro\",\"lossLimit\":null}");   // off first, as the copier asks
                Check(!File.ReadAllText(handFile).Contains("PROP-1") && apply(new[] { row("PROP-1", "eval", null, false) }) == 0 && ChartBridgeGroups.GroupOf("PROP-1") == null, "0.6.23 copier: a follower turned off is still the copier's: not joined, and not a hand removal yet");
                P("{\"type\":\"copierFollowerRemove\",\"cid\":\"lcf4\",\"account\":\"PROP-1\"}");
                Check(File.ReadAllText(handFile).Contains("out\tPROP-1\t") && File.ReadAllText(handFile).Contains("\tthe copier\t-") && apply(new[] { row("PROP-1", "eval", null, false) }) == 0 && ChartBridgeGroups.GroupOf("PROP-1") == null,
                      "0.6.23 copier: its follower row removed by hand: on the hand list, and the rule leaves it out: " + PageReject() + " " + File.ReadAllText(handFile));
                // the re-check of 111, fix 1: every copier message waits for ChangeGate (copierFollower too), so a rule join and the
                // copier taking the same account never interleave. The hook holds the gate while another thread sends copierFollower.
                try { Gone(handFile); } catch (Exception) { }
                ChartBridgeGroups.LaneForget();
                P("{\"type\":\"copierFollowerRemove\",\"cid\":\"lcf5\",\"account\":\"PROP-2\"}");
                bool sentEarly = true; System.Threading.Tasks.Task cfTask = null;
                ChartBridgeGroups.LaneRaceHook = who =>
                {
                    cfTask = System.Threading.Tasks.Task.Run(() => OnClient(pc, "{\"type\":\"copierFollower\",\"cid\":\"lcf6\",\"account\":\"" + who + "\",\"on\":false,\"qty\":1,\"size\":\"micro\",\"lossLimit\":null}"));
                    sentEarly = cfTask.Wait(400);
                };
                apply(new[] { row("PROP-2", "eval", null, false) });
                ChartBridgeGroups.LaneRaceHook = null;
                bool cfDone = cfTask != null && cfTask.Wait(5000);
                Check(cfTask != null && !sentEarly && cfDone, "0.6.23 copier (the re-check, fix 1): copierFollower waits for ChangeGate while the lane rule holds it, then runs (sent early: " + sentEarly + ", done: " + cfDone + ")");
                OnClient(pc, "{\"type\":\"copierFollower\",\"cid\":\"lcf7\",\"account\":\"PROP-2\",\"on\":false,\"qty\":1,\"size\":\"micro\",\"lossLimit\":null}");
                OnClient(pc, "{\"type\":\"copierFollowerRemove\",\"cid\":\"lcf8\",\"account\":\"PROP-2\"}");
                if (ChartBridgeGroups.GroupOf("PROP-2") != null) P("{\"type\":\"accountGroup\",\"cid\":\"lcf9\",\"account\":\"PROP-2\",\"group\":null}");
                ChartBridgeCopier.Stop(); ChartBridgeCopier.HarnessManual = false; ChartBridgeSwitches.Note("copier", "off");
                try { Gone(handFile); } catch (Exception) { }
                ChartBridgeGroups.LaneForget();
                // the re-check of 111, fix 2: the lifecycle leave's flat check is decided again inside AccountGroup, under the entry locks
                lanes("group\tg3\tCopier\ton\t-\t-\t-\t-\t-\t-\t-\t-\t-\n");
                P("{\"type\":\"accountGroup\",\"cid\":\"fx1\",\"account\":\"PROP-1\",\"group\":\"g3\",\"size\":50000,\"dailyLoss\":1000,\"drawdown\":2000,\"drawdownType\":\"eod\",\"lockAt\":0,\"target\":3000,\"consistency\":0,\"maxMinis\":4,\"maxMicros\":40,\"typeId\":\"made-up-50k\"}");
                Position late = new Position { Instrument = mnq, MarketPosition = MarketPosition.Long, Quantity = 1, AveragePrice = 25000 };
                ChartBridgeGroups.LaneLeaveHook = who => prop1.Positions.Add(late);   // an entry that went in after the early check
                Check(ChartBridgeGroups.GroupOf("PROP-1") == "g3" && apply(new[] { row("PROP-1", "eval", "blown", false) }) == 0 && ChartBridgeGroups.GroupOf("PROP-1") == "g3",
                      "0.6.23 lifecycle (the re-check, fix 2): a position taken after the early flat check: AccountGroup's own check (under GroupEntryLock and PlaceLock) keeps it in his group");
                ChartBridgeGroups.LaneLeaveHook = null;
                prop1.Positions.Remove(late);
                Check(apply(new[] { row("PROP-1", "eval", "blown", false) }) == 1 && ChartBridgeGroups.GroupOf("PROP-1") == null, "0.6.23 lifecycle: once flat, it leaves");
                // Anthony 2026-11-13 (21:35Z, point 1): Move from his group into a lane only when flat; the bridge refuses it too
                try { Gone(handFile); } catch (Exception) { }
                ChartBridgeGroups.LaneForget();
                P("{\"type\":\"accountGroup\",\"cid\":\"mv1\",\"account\":\"PROP-1\",\"group\":\"g3\",\"size\":50000,\"dailyLoss\":1000,\"drawdown\":2000,\"drawdownType\":\"eod\",\"lockAt\":0,\"target\":3000,\"consistency\":0,\"maxMinis\":4,\"maxMicros\":40,\"typeId\":\"made-up-50k\"}");
                Position held3 = new Position { Instrument = mnq, MarketPosition = MarketPosition.Long, Quantity = 1, AveragePrice = 25000 };
                prop1.Positions.Add(held3);
                P("{\"type\":\"accountGroup\",\"cid\":\"mv2\",\"account\":\"PROP-1\",\"group\":\"g1\",\"size\":50000,\"dailyLoss\":1000,\"drawdown\":2000,\"drawdownType\":\"eod\",\"lockAt\":0,\"target\":3000,\"consistency\":0,\"maxMinis\":4,\"maxMicros\":40,\"typeId\":\"made-up-50k\"}");
                Check(ChartBridgeGroups.GroupOf("PROP-1") == "g3" && PageReject().Contains("it moves from Copier into Evals once flat"),
                      "0.6.23 Move: a member of his Copier group that holds a position is not moved into the lane, and says why: " + PageReject());
                prop1.Positions.Remove(held3);
                P("{\"type\":\"accountGroup\",\"cid\":\"mv3\",\"account\":\"PROP-1\",\"group\":\"g1\",\"size\":50000,\"dailyLoss\":1000,\"drawdown\":2000,\"drawdownType\":\"eod\",\"lockAt\":0,\"target\":3000,\"consistency\":0,\"maxMinis\":4,\"maxMicros\":40,\"typeId\":\"made-up-50k\"}");
                Check(ChartBridgeGroups.GroupOf("PROP-1") == "g1", "0.6.23 Move: once flat, it moves from his Copier group into the lane: " + PageReject());
                P("{\"type\":\"accountGroup\",\"cid\":\"mv4\",\"account\":\"PROP-1\",\"group\":null}");
                try { Gone(handFile); } catch (Exception) { }
                ChartBridgeGroups.LaneForget();
                lanes("");                                                                                       // g1 and g2 only, nobody in them, for the checks below
                // the review of 108, item 1: ANY outcome leaves
                Check(apply(new[] { row("PROP-2", "eval", null, false) }) == 1 && ChartBridgeGroups.GroupOf("PROP-2") == "g1", "0.6.23: (setup) PROP-2 joins the eval lane");
                Check(apply(new[] { row("PROP-2", "eval", "passed", false) }) == 1 && ChartBridgeGroups.GroupOf("PROP-2") == null && ChartBridgeGroups.GroupsJson().Contains("removed: PROP-2 (its outcome on The Desk is passed) (rule)"),
                      "0.6.23 (the review of 108, item 1): an outcome other than blown or promoted leaves too");
                // a hand list that does not read: the rule adds nobody (it cannot tell who was taken out), and says so
                File.WriteAllText(handFile, "not ChartBridge's\n");
                ChartBridgeGroups.LaneForget();
                Check(apply(new[] { row("PROP-2", "eval", null, false) }) == 0 && ChartBridgeGroups.GroupOf("PROP-2") == null && ChartBridgeGroups.GroupsJson().Contains("\"laneRule\":{\"state\":\"error\",\"why\":\"lane-hand.txt does not read"),
                      "0.6.23 hand: lane-hand.txt that does not read: nobody is added, and the lane rule reads error with why");
                Check(Logged("lane-hand.txt does not read (the first line is not ChartBridge's): the rule adds no account until it does"), "0.6.23 hand: and the Output window says it");
                try { Gone(handFile); } catch (Exception) { }
                ChartBridgeGroups.LaneForget();
                // an account in another group is never taken from it; two groups of one Type: nobody joins, said once
                File.WriteAllText(GroupsFile, ChartBridgeGroups.Header + "\n#\n" +
                    "group\tg1\tEvals\ton\t-\t-\t-\t-\t-\t-\t-\teval\t-\n" + "group\tg2\tEvals two\ton\t-\t-\t-\t-\t-\t-\t-\teval\t-\n" + "group\tg3\tOther\ton\t-\t-\t-\t-\t-\t-\t-\t-\t-\n" + "member\tPROP-2\tg3\n");
                ChartBridgeGroups.StartNow();
                Check(apply(new[] { row("PROP-1", "eval", null, false), row("PROP-2", "eval", null, false) }) == 0 && ChartBridgeGroups.GroupOf("PROP-1") == null && ChartBridgeGroups.GroupOf("PROP-2") == "g3",
                      "0.6.22 lane rule: two eval lanes: nobody is added (which one is not known); an account in another group stays there");
                Check(Logged("2 groups have Type eval: PROP-1 is not added"), "0.6.22 lane rule: and it says why");
                // a bad answer moves nothing
                string bad;
                Check(ChartBridgeGroups.LaneRows("{\"v\":2,\"accounts\":[]}", out bad) == null && ChartBridgeGroups.LaneRows("{\"v\":1,\"accounts\":[{\"account\":{\"x\":1}}]}", out bad) == null &&
                      ChartBridgeGroups.LaneRows("{\"v\":1,\"accounts\":[{\"account\":\"PROP-1\"}", out bad) == null && ChartBridgeGroups.LaneRows("", out bad) == null,
                      "0.6.22 lane rule: an answer that does not read strictly (another version, a nested value, cut off, empty) moves nothing");
            }
            finally
            {
                if (groupsWas != null) File.WriteAllText(GroupsFile, groupsWas); else { try { Gone(GroupsFile); } catch (Exception) { } }
                try { Gone(Path.Combine(Dir, "lane-hand.txt")); } catch (Exception) { }
                ChartBridgeGroups.StartNow();
                ChartBridgeGroups.LaneForget();
            }
        });

        Part("prop: the harness is left as it was", () =>
        {
            try { Gone(AutoFilePath); } catch (Exception) { }
            File.WriteAllLines(Path.Combine(Dir, "agent-manrae-account.txt"), new[] { "# made-up", "# test", "account\tSIM-E" });
            Config("agents = manrae, demob");
            try { Gone(Path.Combine(Dir, "personal-account.txt")); } catch (Exception) { }
            ChartBridgeBranches.LoadPersonal();
            ChartBridgeOrders.ReadConfig("tradeAccounts", "Sim101, EVAL-A, SIM-A, SIM-B, SIM-C, SIM-D, SIM-E");
            Restart();
            Check(!ChartBridgeBranches.PersonalNamed, "prop: the pick gone: nothing is prop again");
        });
    }

    // ================================================================== plan step 3.5 (ChartBridge 0.6.25): the go-live guards
    // Law 9.2 and 9.3: one direction per firm (NQ, MNQ, ES and MES one market; every prop account of the firm on this PC, grouped or
    // not; the new entry refused, nothing closed), one PC per firm at the pick, Auto, its restore and every trader entry, and the GO
    // size a roster file carries. Every firm, account and PC name here is made up.
    const string Lucid = "Made-up Lucid", Other = "Made-up Other";
    static double UtcMsNow() { return (DateTime.UtcNow - new DateTime(1970, 1, 1, 0, 0, 0, DateTimeKind.Utc)).TotalMilliseconds; }
    // PROP-1 and PROP-2 of one firm (or each its own), EVAL-A of another; each firm on `pc` (null: not set); read `ageMs` ago
    static void Firms(bool samefirm, string pc, double ageMs, bool prop2Known = true)
    {
        Dictionary<string, string> f = new Dictionary<string, string> { { "PROP-1", Lucid }, { "EVAL-A", Other } };
        if (prop2Known) f["PROP-2"] = samefirm ? "made-up  lucid" : "Made-up Third";   // folded: one firm whatever its case and spaces
        Dictionary<string, string> p = new Dictionary<string, string> { { Lucid, pc }, { Other, pc }, { "Made-up Third", pc } };
        ChartBridgeGroups.FirmsForCheck(f, p, UtcMsNow() - ageMs);
    }
    static string Here { get { return ChartBridgeGroups.FirmHere(); } }
    static string Sell(string id, string root) { return Plan(id, root, "sell", "limit", "25001", 1, 8, 16, 600); }
    static string Gate(string source, Account a, string root, bool buy) { return ChartBridgeGroups.EntryCheck(source, a, root, buy, 1, true, false); }

    static void GoLive35()
    {
        Part("firms: The Desk's GET /api/legion/cohorts read strictly", () =>
        {
            string head = "{\"v\":1,\"version\":3,\"note\":\"made up\",\"cohorts\":[{\"id\":\"c1\",\"accounts\":[{\"account\":\"PROP-1\",\"firm\":\"X\"}]}],\"firms\":[{\"firm\":\"Made-up Lucid\",\"pc\":\"WORK-X\",\"cohorts\":[\"c1\"]}],\"by_pc\":{},";
            string rows = "\"prop_accounts\":[{\"account\":\"PROP-1\",\"firm\":\"Made-up  Lucid\",\"stage\":\"eval\",\"cohort\":\"c1\",\"pc\":\"WORK-X\"},{\"account\":\"PROP-2\",\"firm\":\"made-up lucid\",\"stage\":null,\"cohort\":null,\"pc\":\"WORK-X\"},{\"account\":\"NOFIRM-1\",\"firm\":null,\"stage\":null,\"cohort\":null,\"pc\":null},{\"account\":\"EVAL-A\",\"firm\":\"Made-up Other\",\"stage\":\"funded\",\"cohort\":null,\"pc\":null}]";
            string tail = ",\"bought_for\":{},\"pick_history\":{},\"problems\":[]}";
            string why;
            ChartBridgeGroups.FirmReading r = ChartBridgeGroups.FirmsFrom(head + rows + tail, 5, out why);
            Check(r != null && why == null && r.FirmOf["prop-1"] == "Made-up Lucid" && ChartBridgeGroups.FoldFirm(r.FirmOf["PROP-2"]) == "made-up lucid" && !r.FirmOf.ContainsKey("NOFIRM-1") &&
                  r.PcOf["made-up lucid"] == "WORK-X" && r.PcOf["made-up other"] == null && r.At == 5,
                  "firms: each account's firm (folded: case and spaces), each firm's PC, a row with no firm left out: " + why);
            foreach (string[] bad in new[] {
                new[] { "{\"v\":2," + head.Substring(7) + rows + tail, "not version 1" },
                new[] { head + "\"accounts\":[]" + tail, "has no prop_accounts" },
                new[] { head + "\"prop_accounts\":[{\"account\":\"PROP-1\",\"firm\":\"A\",\"pc\":null},{\"account\":\"prop-1\",\"firm\":\"B\",\"pc\":null}]" + tail, "gives prop-1 two firms" },
                new[] { head + "\"prop_accounts\":[{\"account\":\"PROP-1\",\"firm\":\"A\",\"pc\":\"P1\"},{\"account\":\"PROP-2\",\"firm\":\"a\",\"pc\":\"P2\"}]" + tail, "two PCs" },
                new[] { head + "\"prop_accounts\":[{\"account\":\"PROP-1\",\"firm\":{\"n\":\"A\"},\"pc\":null}]" + tail, "not one flat object" },
                new[] { head + "\"prop_accounts\":[{\"account\":\"PROP-1\",\"firm\":\"A\\\"B\",\"pc\":null}]" + tail, "does not read" },
                new[] { head + "\"prop_accounts\":[{\"account\":\"PROP-1\",\"firm\":\"A\"}]" + tail, "has no pc field" },
                new[] { head + "\"prop_accounts\":[{\"account\":\"PROP-1\",\"firm\":\"A\",\"pc\":null}", "not valid JSON" },
                new[] { head + rows + tail + "}", "not valid JSON" },   // R12 review nit 2: JSON checked whole first
                new[] { head + rows + ",\"x\":[1,}" + tail, "not valid JSON" } })
            {
                ChartBridgeGroups.FirmReading x = ChartBridgeGroups.FirmsFrom(bad[0], 5, out why);
                Check(x == null && why != null && why.Contains(bad[1]), "firms: refused whole (" + bad[1] + "): " + why);
            }
            Check(ChartBridgeGroups.FirmMarket("NQ") == ChartBridgeGroups.FirmMarket("mes") && ChartBridgeGroups.FirmMarket("ES") == ChartBridgeGroups.FirmMarket("MNQ") && ChartBridgeGroups.FirmMarket("CL") == "CL",
                  "firms: NQ, MNQ, ES and MES are one market; any other root its own");
        });

        Part("one direction per firm: a new entry against the firm refused, ungrouped, its open position untouched", () =>
        {
            PropStart("PROP-2", true);
            Firms(true, Here, 0);
            SetPos(prop1, nq, 1);   // PROP-1 long 1 NQ, by hand, in no group
            Mode("manrae", "auto");
            int c1 = prop1.Calls.Count, c2 = prop2.Calls.Count;
            Order s = PlacedOn(prop2, Sell(NewId(), "MNQ"));
            Check(s == null && prop2.Calls.Count == c2 && AgentReject().Contains("Firm " + Lucid + " is long on NQ, MNQ, ES and MES (PROP-1 +1 NQ): a sell on PROP-2 would go against it") && AgentReject().Contains("nothing is closed"),
                  "direction: a trader's short MNQ on PROP-2 while PROP-1 (same firm, no group) is long NQ: refused, nothing sent: " + AgentReject());
            Check(prop1.Calls.Count == c1 && PosOf(prop1, nq) == 1, "direction: PROP-1's open position is not touched (no order, no cancel)");
            Check(FileText("agent-manrae.log").Contains("refused: Firm " + Lucid + " is long"), "direction: the refusal is logged (the trader's own log: its plan check refuses it before the order path)");
            Order b = PlacedOn(prop2, Good(NewId()));
            Check(b != null, "direction: a buy on PROP-2 (with the firm) is placed: " + AgentReject());
            Settle(prop2);
            Mode("manrae", "shadow");
            // every source, the correlated markets, the personal account, another firm, another market, an exit
            foreach (string src in new[] { "page", "copier", "bot", "agent:demob" })
                foreach (string root in new[] { "ES", "MES", "MNQ", "NQ" })
                    Check((Gate(src, prop2, root, false) ?? "").Contains("Firm " + Lucid + " is long on NQ, MNQ, ES and MES"), "direction: " + src + " selling " + root + " on PROP-2 is refused (correlated markets as one)");
            Check(Gate("page", prop2, "CL", false) == null, "direction: another market (CL) is its own");
            Check(Gate("page", mine, "MNQ", false) == null && Gate("copier", mine, "NQ", false) == null, "direction: the personal account may go against the firm");
            Check(Gate("page", eval, "MNQ", false) == null, "direction: another firm's account (EVAL-A) is not bound by this firm");
            Check(ChartBridgeGroups.EntryCheck("page", prop1, "NQ", false, 1, false, false) == null, "direction: PROP-1 selling its own long NQ (an exit) always goes");
            SetPos(prop2, mnq, -1);   // the firm now long and short (typed into NinjaTrader)
            Check((Gate("page", prop1, "MNQ", true) ?? "").Contains("is long and short") && (Gate("page", prop1, "MNQ", false) ?? "").Contains("is long and short"),
                  "direction: a firm long and short refuses a new entry on either side until it is one direction");
            Check(PosOf(prop1, nq) == 1 && PosOf(prop2, mnq) == -1, "direction: and closes nothing");
            Firms(false, Here, 0);   // PROP-2 of another firm now: no clash
            Check(Gate("page", prop1, "MNQ", true) == null && Gate("page", prop2, "MNQ", false) == null, "direction: accounts of two firms each go their own way");
            Settle(prop1); Settle(prop2);
        });

        Part("one direction per firm: grouped and ungrouped accounts of the firm together", () =>
        {
            string groupsWas = File.Exists(GroupsFile) ? File.ReadAllText(GroupsFile) : null;
            try
            {
                WriteGroup("PROP-1");   // PROP-1 in group Lucid (No hedging on); PROP-2 in no group
                PropStart("PROP-2", true);
                Firms(true, Here, 0);
                SetPos(prop1, mnq, 2);
                Check((Gate("page", prop2, "NQ", false) ?? "").Contains("Firm " + Lucid + " is long"), "grouped: PROP-1 (in a group) long: a sell on PROP-2 (in no group) is refused by the firm");
                Settle(prop1);
                SetPos(prop2, mnq, -1);
                Check((Gate("page", prop1, "ES", true) ?? "").Contains("Firm " + Lucid + " is short") && PosOf(prop2, mnq) == -1, "grouped: PROP-2 (no group) short: a buy on PROP-1 (in a group) is refused, PROP-2 untouched");
                Mode("manrae", "auto");
                Order b = PlacedOn(prop2, Good(NewId()));
                Check(b == null, "grouped: (a trader's buy on PROP-2 itself short: its own owner rules or the firm refuse it)");
                Mode("manrae", "shadow");
                Settle(prop2);
            }
            finally { if (groupsWas != null) File.WriteAllText(GroupsFile, groupsWas); else Gone(GroupsFile); ChartBridgeGroups.StartNow(); }
        });

        Part("firms not known: a trader refused, Anthony's ticket and his copier go", () =>
        {
            PropStart("PROP-2", true);
            Firms(true, Here, 0, false);   // PROP-2 has no account type on The Desk
            Mode("manrae", "auto");
            Check(PageReject().Contains("auto refused: PROP-2 has no firm in The Desk's account ledger") && ModeNow() == "shadow", "unknown: Auto refused for a seat with no firm: " + PageReject());
            Check((Gate("agent:manrae", prop2, "MNQ", true) ?? "").Contains("PROP-2 has no firm in The Desk's account ledger") && (Gate("bot", prop2, "MNQ", true) ?? "").Contains("no firm"),
                  "unknown: a trader's and the bot's entry on it is refused");
            Check(Gate("page", prop2, "MNQ", true) == null && Gate("copier", prop2, "MNQ", false) == null, "unknown: his own ticket and the copier go (the 0.6.6 ruling's side)");
            ChartBridgeGroups.FirmsForCheck(null, null, 0);
            Check((Gate("agent:manrae", prop1, "MNQ", true) ?? "").Contains("has not been read") && Gate("page", prop1, "MNQ", true) == null, "unknown: nothing read at all: a trader refused, his ticket goes");
            ChartBridgeGroups.FirmErrorForCheck("made-up: The Desk did not answer");
            Check(ChartBridgeGroups.SeatsFirmWhy(new[] { "PROP-1" }).Contains("made-up: The Desk did not answer"), "unknown: the read's failure is named");
            // 0.9.1 (Anthony's rule 2, 2026-12-16): a PC that cannot confirm it still owns the firm takes no new entries: two missed reads
            // of the once a minute poll (2 minutes) is stale; 0.9.0 waited 10 minutes. His own ticket uses the last reading whatever its age.
            Check(ChartBridgeGroups.FirmFreshMs == 150 * 1000, "0.9.1 rule 2: the firm reading is fresh for 150 s (two missed reads of a poll timed from its start): " + ChartBridgeGroups.FirmFreshMs);
            Firms(true, Here, 140000);
            Check(!(Gate("agent:demob", prop2, "MNQ", true) ?? "").Contains("was last read"), "the review of c5068d7: a reading 140 s old (one read missed, the next answer slow) is still fresh: " + Gate("agent:demob", prop2, "MNQ", true));
            Firms(true, Here, 3 * 60000);
            Check((Gate("agent:demob", prop2, "MNQ", true) ?? "").Contains("was last read 3 minutes ago") && Gate("page", prop2, "MNQ", true) == null,
                  "0.9.1 rule 2: a 3 minute old reading (two missed reads): a trader takes no new entry; his own ticket goes: " + Gate("agent:demob", prop2, "MNQ", true));
            Mode("manrae", "auto");
            Check(PageReject().Contains("auto refused: The Desk's account ledger (each prop account's firm and its PC) was last read 3 minutes ago") && ModeNow() == "shadow", "0.9.1 rule 2: Auto refused on a 3 minute old reading: " + PageReject());
            Firms(true, Here, 90000);
            Check(!(Gate("agent:demob", prop2, "MNQ", true) ?? "").Contains("was last read"), "0.9.1 rule 2: a reading 90 s old (one read missed at most) is still fresh: " + Gate("agent:demob", prop2, "MNQ", true));
            // a stale reading: a trader refused; his own ticket still uses it for the direction
            Firms(true, Here, ChartBridgeGroups.FirmFreshMs + 60000);
            SetPos(prop1, mnq, 1);
            Mode("manrae", "auto");
            Check(PageReject().Contains("auto refused: The Desk's account ledger (each prop account's firm and its PC) was last read 3 minutes ago") && ModeNow() == "shadow", "stale: Auto refused on a 3 minute old reading (the fresh time and a minute): " + PageReject());
            Check((Gate("agent:demob", prop2, "MNQ", true) ?? "").Contains("was last read") && (Gate("page", prop2, "MNQ", false) ?? "").Contains("Firm " + Lucid + " is long"),
                  "stale: a trader refused; his ticket's sell on PROP-2 still meets the firm's direction");
            Check(ChartBridgeGroups.SeatsFirmWhy(new[] { "MINE-1", "SIM-E", "Sim101", "-" }) == null, "unknown: a trader with no prop seat (personal, Sim, None) is not bound");
            Settle(prop1);
        });

        string rf = Path.Combine(home, "made-up-botlab-golive", "roster");
        Part("one PC per firm: the pick, Auto and a trader's entry", () =>
        {
            Directory.CreateDirectory(rf);
            ChartBridgeRoster.FolderSetting = rf;
            File.WriteAllText(Path.Combine(rf, "alpha.json"), "{\"format\":\"specrunner.roster/1\",\"bot\":\"alpha\"}");
            PropStart("PROP-2", true);
            ChartBridgeRoster.FolderSetting = rf;
            try { Gone(Path.Combine(Dir, "agent-manrae-pick.txt")); } catch (Exception) { }
            Restart();
            Firms(true, "OTHER-PC", 0);
            P("{\"type\":\"agentPick\",\"cid\":\"fp1\",\"agent\":\"manrae\",\"file\":\"alpha.json\"}");
            Check(PageReject().Contains("alpha.json cannot be picked for agent manrae on this PC: firm " + Lucid + " runs on OTHER-PC, not on this PC (" + Here + "): one PC per firm") && M.PickNow() == null,
                  "one PC: the pick refused while the firm runs on another PC: " + PageReject());
            Mode("manrae", "auto");
            Check(PageReject().Contains("auto refused: firm " + Lucid + " runs on OTHER-PC") && ModeNow() == "shadow", "one PC: Auto refused: " + PageReject());
            Firms(true, null, 0);
            Mode("manrae", "auto");
            Check(PageReject().Contains("auto refused: firm " + Lucid + " has no trading PC set (Legion's Cohorts)") && ModeNow() == "shadow", "one PC: a firm with no PC set: Auto refused: " + PageReject());
            Firms(true, Here.ToLowerInvariant(), 0);   // the PC's name in any case
            P("{\"type\":\"agentPick\",\"cid\":\"fp2\",\"agent\":\"manrae\",\"file\":\"alpha.json\"}");
            Check(M.PickNow() == "alpha.json", "one PC: the firm on this PC: the pick is taken: " + PageReject());
            ModeAuto("manrae", "alpha.json", ShaOf(Path.Combine(rf, "alpha.json")));
            Check(ModeNow() == "auto", "one PC: and Auto: " + PageReject());
            // the firm moved to another PC while in Auto: its next entry is refused; Anthony's own ticket is not bound to a PC
            Firms(true, "OTHER-PC", 0);
            int c2 = prop2.Calls.Count;
            Order x = PlacedOn(prop2, Good(NewId()));
            Check(x == null && prop2.Calls.Count == c2 && AgentReject().Contains("No new entry on PROP-2: firm " + Lucid + " runs on OTHER-PC"), "one PC: a trader's entry refused once the firm runs elsewhere: " + AgentReject());
            Check(Gate("page", prop2, "MNQ", true) == null, "one PC: his own ticket on PROP-2 is not bound to a PC");
            // its saved Auto is not restored after a restart while the firm runs elsewhere
            Firms(true, Here, 0);
            Check(AutoFileThere, "one PC: (its Auto saved)");
            Firms(true, "OTHER-PC", 0);
            Restart();
            int s0 = N(page);
            Advance(40000);
            Check(ModeNow() == "shadow" && !AutoFileThere && Any(page, s0, "Auto was NOT restored after the restart (firm " + Lucid + " runs on OTHER-PC"), "one PC: the saved Auto is not restored: " + Last(page, "status"));
            Firms(true, Here, 0);
            P("{\"type\":\"agentPick\",\"cid\":\"fp3\",\"agent\":\"manrae\",\"file\":null}");
        });

        Part("one PC per firm: a trader whose seats are of two firms is refused at the pick and at Auto", () =>
        {
            string groupsWas = File.Exists(GroupsFile) ? File.ReadAllText(GroupsFile) : null;
            try
            {
                WriteGroup("PROP-1", "PROP-2");
                PropStart("group:g1", true);
                ChartBridgeRoster.FolderSetting = rf;
                try { Gone(Path.Combine(Dir, "agent-manrae-pick.txt")); } catch (Exception) { }
                Restart();
                Firms(false, Here, 0);   // PROP-1 Made-up Lucid, PROP-2 Made-up Third, both firms on this PC
                P("{\"type\":\"agentPick\",\"cid\":\"fp4\",\"agent\":\"manrae\",\"file\":\"alpha.json\"}");
                Check(PageReject().Contains("its prop accounts are of more than one firm (") && PageReject().Contains("a cohort trades one firm") && M.PickNow() == null, "two firms: the pick refused: " + PageReject());
                Mode("manrae", "auto");
                Check(PageReject().Contains("auto refused: its prop accounts are of more than one firm") && ModeNow() == "shadow", "two firms: Auto refused: " + PageReject());
                Firms(true, Here, 0);
                Mode("manrae", "auto");
                Check(ModeNow() == "auto", "two firms: the same seats of one firm on this PC: Auto is taken: " + PageReject());
                Mode("manrae", "shadow");
            }
            finally { if (groupsWas != null) File.WriteAllText(GroupsFile, groupsWas); else Gone(GroupsFile); ChartBridgeGroups.StartNow(); }
            // two firms each on this PC, a trader on each one's account: both may run here (one PC may run several firms)
            PropStart("EVAL-A", true);
            Firms(true, Here, 0);
            Mode("manrae", "auto");
            Check(ModeNow() == "auto" && ChartBridgeGroups.SeatsFirmWhy(new[] { "PROP-1" }) == null, "two firms on this PC: a trader on each firm's account may run");
            Mode("manrae", "shadow");
        });

        Part("the GO size is the file's: a roster file whose GO size is not its playbook's is not served", () =>
        {
            Directory.CreateDirectory(rf);
            ChartBridgeRoster.FolderSetting = rf;
            string pb = "\"playbook\":{\"eval\":{\"risk_dollars\":250,\"daily_loss_stop\":500},\"funded\":{\"risk_dollars\":150}}";
            string spec = ",\"spec\":{\"file\":\"x.json\",\"sha256\":\"" + new string('a', 64) + "\"}";
            File.WriteAllText(Path.Combine(rf, "gook.json"), "{\"format\":\"specrunner.roster/1\",\"bot\":\"gook\"" + spec + "," + pb + ",\"live\":{\"bot\":\"gook\",\"stage\":\"eval\",\"go\":\"2026-11-01 GO GOOK\",\"risk_dollars\":250.0,\"half_size\":true}}");
            File.WriteAllText(Path.Combine(rf, "gofund.json"), "{\"format\":\"specrunner.roster/1\",\"bot\":\"gofund\"," + pb + ",\"live\":{\"stage\":\"funded\",\"risk_dollars\":150}}");
            File.WriteAllText(Path.Combine(rf, "gonone.json"), "{\"format\":\"specrunner.roster/1\",\"bot\":\"gonone\"," + pb + ",\"live\":null}");
            File.WriteAllText(Path.Combine(rf, "gobad.json"), "{\"format\":\"specrunner.roster/1\",\"bot\":\"gobad\"," + pb + ",\"live\":{\"stage\":\"eval\",\"risk_dollars\":300}}");
            File.WriteAllText(Path.Combine(rf, "gostage.json"), "{\"format\":\"specrunner.roster/1\",\"bot\":\"gostage\"," + pb + ",\"live\":{\"stage\":\"funded\",\"risk_dollars\":250}}");
            File.WriteAllText(Path.Combine(rf, "gonostage.json"), "{\"format\":\"specrunner.roster/1\",\"bot\":\"gonostage\"," + pb + ",\"live\":{\"stage\":\"sim\",\"risk_dollars\":250}}");
            File.WriteAllText(Path.Combine(rf, "gotrick.json"), "{\"format\":\"specrunner.roster/1\",\"bot\":\"gotrick\",\"playbook\":{\"eval\":{\"risk_dollars\":300,\"note\":{\"risk_dollars\":250}}},\"live\":{\"stage\":\"eval\",\"risk_dollars\":250,\"why\":\"\\\"risk_dollars\\\":300\"}}");
            File.WriteAllText(Path.Combine(rf, "goline.json"), "{\"format\":\"specrunner.lineup/1\",\"lineup\":\"goline\"," + pb + ",\"bots\":[{\"bot\":\"a\",\"live\":{\"stage\":\"eval\",\"risk_dollars\":250}},{\"bot\":\"b\",\"live\":null},{\"bot\":\"c\",\"live\":{\"stage\":\"funded\",\"risk_dollars\":100}}]}");
            File.WriteAllText(Path.Combine(rf, "golineok.json"), "{\"format\":\"specrunner.lineup/1\",\"lineup\":\"golineok\"," + pb + ",\"bots\":[{\"bot\":\"a\",\"live\":{\"stage\":\"eval\",\"risk_dollars\":250}},{\"bot\":\"c\"}]}");
            string sha;
            foreach (string ok in new[] { "gook.json", "gofund.json", "gonone.json", "golineok.json", "alpha.json" })
                Check(ChartBridgeRoster.PickCheck(ok, out sha) == null && sha != null, "GO size: " + ok + " is served (its GO size is its playbook's, or it has no GO)");
            foreach (string[] bad in new[] { new[] { "gobad.json", "its GO size (live.risk_dollars 300) is not its playbook's for eval (250)" }, new[] { "gostage.json", "is not its playbook's for funded (150)" },
                                             new[] { "gonostage.json", "names no stage" }, new[] { "gotrick.json", "its GO size (live.risk_dollars 250) is not its playbook's for eval (300)" },
                                             new[] { "goline.json", "bots[2]: its GO size (live.risk_dollars 100) is not its playbook's for funded (150)" } })
            {
                string w = ChartBridgeRoster.PickCheck(bad[0], out sha);
                Check(w != null && w.Contains(bad[1]) && w.Contains("Not served") || w != null && w.Contains(bad[1]) && w.Contains("not served"), "GO size: " + bad[0] + " is not served: " + w);
            }
            string why, all = ChartBridgeRoster.Read(out why);
            Check(all != null && all.Contains("{\"name\":\"gobad.json\",\"ok\":false,\"why\":") && all.Contains("{\"name\":\"gook.json\",\"ok\":true"), "GO size: GET /roster lists it with why, and serves the rest");
            PropStart("PROP-2", true);
            ChartBridgeRoster.FolderSetting = rf;
            Firms(true, Here, 0);
            P("{\"type\":\"agentPick\",\"cid\":\"go1\",\"agent\":\"manrae\",\"file\":\"gobad.json\"}");
            Check(PageReject().Contains("gobad.json cannot be picked: its GO size") && M.PickNow() == null, "GO size: it cannot be picked: " + PageReject());
            P("{\"type\":\"agentPick\",\"cid\":\"go2\",\"agent\":\"manrae\",\"file\":\"gook.json\"}");
            Check(M.PickNow() == "gook.json", "GO size: a file whose GO size is its playbook's is picked: " + PageReject());
            File.WriteAllText(Path.Combine(rf, "gook.json"), File.ReadAllText(Path.Combine(rf, "gook.json")).Replace("\"risk_dollars\":250.0", "\"risk_dollars\":275"));
            ModeAuto("manrae", "gook.json", ShaOf(Path.Combine(rf, "gook.json")));
            Check(PageReject().Contains("auto refused: the picked file gook.json cannot be read now: its GO size (live.risk_dollars 275)") && ModeNow() == "shadow", "GO size: changed under the pick: Auto refused: " + PageReject());
            P("{\"type\":\"agentPick\",\"cid\":\"go3\",\"agent\":\"manrae\",\"file\":null}");
            ChartBridgeRoster.FolderSetting = "";
        });

        // ---- the R12 review of 2f1ddb3 (round 2)
        Part("R12 B1: a prop account with no firm in the ledger counts against a trader's entry, not Anthony's ticket", () =>
        {
            PropStart("PROP-1", true);
            Firms(true, Here, 0, false);   // PROP-2 is a prop account with no account type on The Desk
            SetPos(prop2, mnq, -1);        // short 1 MNQ there, from Anthony's ticket
            Mode("manrae", "auto");
            int c1 = prop1.Calls.Count, c2 = prop2.Calls.Count;
            Order b = PlacedOn(prop1, Plan(NewId(), "NQ", "buy", "limit", "24999", 1, 8, 16, 600));
            Check(b == null && prop1.Calls.Count == c1 && AgentReject().Contains("PROP-2 is a prop account with no firm in The Desk's account ledger and holds short on NQ, MNQ, ES and MES: one direction per firm cannot be checked. Exits and flattens still work."),
                  "B1: a trader's buy NQ on PROP-1 (typed) against PROP-2 (untyped, short MNQ) is refused: " + AgentReject());
            Check(prop2.Calls.Count == c2 && PosOf(prop2, mnq) == -1, "B1: PROP-2's position untouched");
            Check(Gate("page", prop1, "NQ", true) == null && Gate("copier", prop1, "MES", true) == null, "B1: Anthony's own ticket and his copier are not refused by an account whose firm is not known");
            Check((Gate("bot", prop1, "ES", true) ?? "").Contains("PROP-2 is a prop account with no firm") && Gate("agent:demob", prop1, "MNQ", false) == null && Gate("agent:demob", prop1, "CL", true) == null,
                  "B1: the bot refused too; a sell (with PROP-2's side) and another market go");
            SetPos(prop2, mnq, 0);
            Order ok = PlacedOn(prop1, Good(NewId()));
            Check(ok != null, "B1: PROP-2 flat: the buy is placed: " + AgentReject());
            Mode("manrae", "shadow");
            Settle(prop1); Settle(prop2);
        });
        Part("R12 nit 3: the advisory plan check (10b) logs no refusal; a real order attempt does", () =>
        {
            PropStart("PROP-2", true);
            Firms(true, Here, 0);
            SetPos(prop1, nq, 1);
            Func<int> logged = () => { lock (NinjaTrader.Code.Output.Lines) return NinjaTrader.Code.Output.Lines.Count(x => x.Contains("firms: refused")); };
            Mode("manrae", "shadow");
            int n0 = logged();
            A(Sell(NewId(), "MNQ"));
            Check(logged() == n0, "nit 3: a plan checked in Shadow (check 10b, advisory) writes no firms line");
            Mode("manrae", "auto");
            int n1 = logged();
            Order s = PlacedOn(prop2, Sell(NewId(), "MNQ"));
            Check(s == null && logged() == n1 && FileText("agent-manrae.log").Contains("refused: Firm " + Lucid + " is long"), "nit 3: in Auto the plan check refuses it first: logged in the trader's own log, no Output line");
            Check(Gate("page", prop2, "MNQ", false) != null && logged() == n1 + 1 && Logged("firms: refused, page: Firm " + Lucid + " is long"), "nit 3: an order the order path refuses (his ticket) is logged once");
            Mode("manrae", "shadow");
            Settle(prop1); Settle(prop2);
        });
        Part("R12 nit 1: a GO key written twice or with an escape is refused", () =>
        {
            string d = Path.Combine(home, "made-up-botlab-golive-r2", "roster");
            Directory.CreateDirectory(d);
            ChartBridgeRoster.FolderSetting = d;
            string pb = "\"playbook\":{\"eval\":{\"risk_dollars\":250},\"funded\":{\"risk_dollars\":150}}";
            string bad = "{\"stage\":\"eval\",\"risk_dollars\":300}", good = "{\"stage\":\"eval\",\"risk_dollars\":250}";
            string[][] cases = {
                new[] { "dup-live.json", "{\"format\":\"specrunner.roster/1\",\"bot\":\"d\"," + pb + ",\"live\":" + good + ",\"live\":" + bad + "}", "live is there twice" },
                new[] { "dup-pb.json", "{\"format\":\"specrunner.roster/1\",\"bot\":\"d\"," + pb + ",\"live\":" + good + ",\"playbook\":{\"eval\":{\"risk_dollars\":300}}}", "playbook is there twice" },
                new[] { "esc-live.json", "{\"format\":\"specrunner.roster/1\",\"bot\":\"d\"," + pb + ",\"li\\u0076e\":" + bad + "}", "live is written with an escape" },
                new[] { "dup-risk.json", "{\"format\":\"specrunner.roster/1\",\"bot\":\"d\"," + pb + ",\"live\":{\"stage\":\"eval\",\"risk_dollars\":250,\"risk_dollars\":300}}", "live.risk_dollars is there twice" },
                new[] { "dup-stage.json", "{\"format\":\"specrunner.roster/1\",\"bot\":\"d\",\"playbook\":{\"eval\":{\"risk_dollars\":250,\"risk_dollars\":300}},\"live\":" + good + "}", "playbook.eval.risk_dollars is there twice" },
                new[] { "dup-eval.json", "{\"format\":\"specrunner.roster/1\",\"bot\":\"d\",\"playbook\":{\"eval\":{\"risk_dollars\":250},\"eval\":{\"risk_dollars\":300}},\"live\":" + good + "}", "playbook.eval is there twice" },
                new[] { "dup-bot.json", "{\"format\":\"specrunner.lineup/1\",\"lineup\":\"l\"," + pb + ",\"bots\":[{\"bot\":\"a\",\"live\":" + good + ",\"live\":" + bad + "}]}", "bots[0].live is there twice" } };
            string sha;
            foreach (string[] c in cases)
            {
                File.WriteAllText(Path.Combine(d, c[0]), c[1]);
                string w = ChartBridgeRoster.PickCheck(c[0], out sha);
                Check(w != null && w.Contains(c[2]) && w.Contains("not served"), "nit 1: " + c[0] + " is not served (" + c[2] + "): " + w);
            }
            File.WriteAllText(Path.Combine(d, "plain.json"), "{\"format\":\"specrunner.roster/1\",\"bot\":\"d\",\"n\\u0061me\":1," + pb + ",\"live\":" + good + "}");
            Check(ChartBridgeRoster.PickCheck("plain.json", out sha) == null, "nit 1: an escape in another key and one live and one playbook: served");
            ChartBridgeRoster.FolderSetting = "";
        });

        Part("Legion review: Stop all and Kill all echo the press's cid on their status line", () =>
        {
            PropStart("PROP-1", true);
            DefaultFirms();
            Mode("manrae", "shadow");
            int s0 = N(page);
            P("{\"type\":\"agentStopAll\",\"cid\":\"sa-echo\"}");
            string st = Last(page, "status");
            Check(N(page) > s0 && st.StartsWith("{\"type\":\"status\",\"level\":\"warn\",\"text\":\"Stop all automation: ") && st.EndsWith(",\"cid\":\"sa-echo\"}"), "cid: Stop all's status line keeps its opening words and carries the press's cid: " + st);
            P("{\"type\":\"agentKill\",\"cid\":\"k\",\"agent\":\"manrae\",\"on\":false}");
            P("{\"type\":\"agentKillAllProp\",\"cid\":\"ka-echo\"}");
            st = Last(page, "status");
            Check(st.StartsWith("{\"type\":\"status\",\"level\":\"warn\",\"text\":\"Kill all (prop accounts): ") && st.EndsWith(",\"cid\":\"ka-echo\"}"), "cid: Kill all's status line too: " + st);
            P("{\"type\":\"agentKill\",\"cid\":\"k\",\"agent\":\"manrae\",\"on\":false}");
            P("{\"type\":\"agentStopAll\"}");
            st = Last(page, "status");
            Check(st.StartsWith("{\"type\":\"status\",\"level\":\"warn\",\"text\":\"Stop all automation: ") && !st.Contains("\"cid\""), "cid: a press with no cid gets the line as before: " + st);
            P("{\"type\":\"agentKill\",\"cid\":\"k\",\"agent\":\"manrae\",\"on\":false}");
        });
        Part("Legion review: Flatten and turn off is never refused for the action rate", () =>
        {
            PropStart("PROP-1", true);
            DefaultFirms();
            lock (pc.Actions) pc.Actions.Clear();
            for (int i = 0; i < 12; i++) OnClient(pc, "{\"type\":\"agentMode\",\"cid\":\"r" + i + "\",\"agent\":\"manrae\",\"mode\":\"shadow\"}");   // no clock step: one second
            Check(PageReject().Contains("too many order actions"), "rate: the 11th action inside a second is refused (the page's rate): " + PageReject());
            int s0 = N(page);
            OnClient(pc, "{\"type\":\"agentFlattenOff\",\"cid\":\"fo-rate\",\"agent\":\"manrae\"}");   // the same second, the queue full
            Check(!PageReject().Contains("\"cid\":\"fo-rate\"") && Any(page, s0, "Agent manrae: Flatten and turn off: mode shadow"), "rate: Flatten and turn off still goes: " + PageReject());
            Restart();
        });
        Part("Legion review: Flatten and turn off failing after Shadow says so in a status line, never a bare reject", () =>
        {
            PropStart("PROP-1", true);
            DefaultFirms();
            Mode("manrae", "auto");
            Order e = PlacedOn(prop1, Good(NewId()));
            Fill(e, 1, 24999);
            Check(e != null && PosOf(prop1, mnq) == 1, "fail: (manrae long 1 MNQ on PROP-1 in Auto)");
            ChartBridgeAgent.FlattenOffFaultForCheck = "manrae";
            int s0 = N(page);
            try { P("{\"type\":\"agentFlattenOff\",\"cid\":\"fo-fail\",\"agent\":\"manrae\"}"); }
            finally { ChartBridgeAgent.FlattenOffFaultForCheck = null; }
            Check(!PageReject().Contains("\"cid\":\"fo-fail\"") && ModeNow() == "shadow" &&
                  Any(page, s0, "Agent manrae: Flatten and turn off: mode shadow (was auto), then ChartBridge failed (a fault made by the harness): 0 unfilled entries cancelled; its flatten was NOT started on PROP-1: check NinjaTrader and act there now") &&
                  Last(page, "status").Contains("\"level\":\"error\""),
                  "fail: in Shadow, and the status line says what was and was not done (no ChartBridge error reject): " + Last(page, "status") + " " + PageReject());
            Check(PosOf(prop1, mnq) == 1, "fail: (its position as it was: the flatten did not start)");
            Restart();
            Settle(prop1);
        });
        Part("R12 nit: Flatten and turn off failing before its saved Auto is removed says to delete the file", () =>
        {
            PropStart("PROP-1", true);
            DefaultFirms();
            Mode("manrae", "auto");
            Check(AutoFileThere, "early fail: (manrae in Auto on PROP-1, its Auto saved)");
            ChartBridgeAgent.FlattenOffEarlyFaultForCheck = "manrae";
            int s0 = N(page);
            try { P("{\"type\":\"agentFlattenOff\",\"cid\":\"fo-early\",\"agent\":\"manrae\"}"); }
            finally { ChartBridgeAgent.FlattenOffEarlyFaultForCheck = null; }
            Check(!PageReject().Contains("\"cid\":\"fo-early\"") && ModeNow() == "shadow" &&
                  Any(page, s0, "Agent manrae: Flatten and turn off: mode shadow (was auto), then ChartBridge failed (a fault made by the harness): its saved Auto may NOT be removed (delete agent-manrae-auto.txt); its unfilled entries may NOT be cancelled; its flatten was NOT started on PROP-1: check NinjaTrader and act there now"),
                  "early fail: the line says the saved Auto may not be removed and names the file: " + Last(page, "status"));
            Check(AutoFileThere, "early fail: (the file is still there, as the line says)");
            Restart();
            try { Gone(AutoFilePath); } catch (Exception) { }
        });
        Part("firms: the groups message's firmGuard", () =>
        {
            PropStart("PROP-2", true);
            Firms(true, Here, 0);
            SetPos(prop1, nq, 1);
            string g = ChartBridgeGroups.GroupsJson();
            Check(g.Contains(",\"firmGuard\":{\"state\":\"on\",\"why\":null,\"pc\":" + CbJson.Str(Here)) && g.Contains("{\"firm\":\"Made-up Lucid\",\"pc\":" + CbJson.Str(Here) + ",\"here\":true,\"accounts\":[\"PROP-1\",\"PROP-2\"],\"sides\":[{\"market\":\"NQ, MNQ, ES and MES\",\"side\":\"long\"}]}"),
                  "firmGuard: each firm, its PC, here or not, its accounts and its direction: " + g.Substring(Math.Max(0, g.IndexOf("firmGuard"))));
            ChartBridgeGroups.FirmsForCheck(null, null, 0);
            g = ChartBridgeGroups.GroupsJson();
            Check(g.Contains(",\"firmGuard\":{\"state\":\"error\",\"why\":\"The Desk's account ledger (each prop account's firm and its PC) has not been read"), "firmGuard: not read: said");
            Settle(prop1);
            DefaultFirms();
            Mode("manrae", "shadow");
        });
    }
}
