// ChartBridge 0.5.8 prop groups and real account state on Mono (inside check:orders): groups.txt and account-marks.txt, the
// migration (no file: 0.5.7 exactly), an unreadable file, groupSave, groupDelete, accountGroup (highClose), accountLimits,
// the one-direction check (positions by either reading, working entries, ChartBridge's own just sent, legs and exits that are
// no entries, the exit of an account's own position, a mixed group, No hedging off, every market), two entries on opposite
// sides at once, and the numbers (floor, room, daily room, target left) for eod, intraday, static and personal, with the highs
// and the day start. Made-up accounts (SIM-A to SIM-D) and made-up money; nothing here is real.
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Text.RegularExpressions;
using System.Threading;
using NinjaTrader.Cbi;
using NinjaTrader.NinjaScript.AddOns;

public static class GroupsHarness
{
    static Action<bool, string> Check;
    // 0.6.3 (audit C3): a file broken on purpose, with no last good copy (.bak) to fall back to (the backup cases are their own)
    // 0.6.3 (review MED 5): a file gone means no copy beside it either (a .bak or .tmp left would be used, or stand the agent down)
    static void Gone(string path) { File.Delete(path); File.Delete(path + ".bak"); File.Delete(path + ".tmp"); }
    static void Corrupt(string path, string text) { try { Gone(path + ".bak"); File.Delete(path + ".good"); } catch (Exception) { } File.WriteAllText(path, text); }   // no clean copy left (2026-10-21: .good)
    const BindingFlags PS = BindingFlags.NonPublic | BindingFlags.Static;
    static readonly List<string> sent = new List<string>();
    static ChartBridgeClient page;
    static Instrument mnq, nq;
    static Account simA, simB, simC, simD;
    static string folder, token;

    static System.Collections.Concurrent.ConcurrentDictionary<int, ChartBridgeClient> Clients() { return (System.Collections.Concurrent.ConcurrentDictionary<int, ChartBridgeClient>)typeof(ChartBridgeServer).GetField("Clients", PS).GetValue(null); }
    static Dictionary<string, Instrument> Named() { return (Dictionary<string, Instrument>)typeof(ChartBridgeServer).GetField("Instruments", PS).GetValue(null); }
    static string Last(string type) { lock (sent) return sent.LastOrDefault(m => m.StartsWith("{\"type\":\"" + type + "\"")) ?? ""; }
    static bool Any(string has) { lock (sent) return sent.Any(m => m.Contains(has)); }
    static string Rejection() { lock (sent) return sent.LastOrDefault(m => m.StartsWith("{\"type\":\"reject\"")) ?? ""; }
    static void Clear() { lock (sent) sent.Clear(); }
    static void G(string type, string json) { lock (page.Actions) page.Actions.Clear(); ChartBridgeGroups.OnMessage(page, type, json); }
    static void O(string json) { lock (page.Actions) page.Actions.Clear(); ChartBridgeOrders.OnMessage(page, "order", json); }
    static string Order(string account, string root, string rest) { return "{\"type\":\"order\",\"cid\":\"g\",\"account\":\"" + account + "\",\"root\":\"" + root + "\"," + rest + "}"; }
    static string Save(string extra, string name, string noHedge, string dl, string dd, string type, string tg, string size, string lockAt)
    {
        return "{\"type\":\"groupSave\",\"cid\":\"s\"" + extra + ",\"name\":\"" + name + "\",\"noHedge\":" + noHedge + ",\"dailyLoss\":" + dl + ",\"drawdown\":" + dd + ",\"drawdownType\":\"" + type +
               "\",\"target\":" + tg + ",\"size\":" + size + ",\"lockAt\":" + lockAt + "}";
    }
    static string Join(string account, string group, string high) { return "{\"type\":\"accountGroup\",\"cid\":\"j\",\"account\":\"" + account + "\",\"group\":" + group + (high != null ? ",\"highClose\":" + high : "") + "}"; }
    static string FileText() { string p = Path.Combine(folder, "groups.txt"); return File.Exists(p) ? File.ReadAllText(p) : ""; }
    static string MarksText() { string p = Path.Combine(folder, "account-marks.txt"); return File.Exists(p) ? File.ReadAllText(p) : ""; }
    static int Submits(Account a) { return a.Calls.Count(c => c.StartsWith("submit ")); }
    static string Entry(string accountsJson, string name) { Match m = Regex.Match(accountsJson, "\\{\"name\":\"" + Regex.Escape(name) + "\".*?\"why\":\\{[^}]*\\}"); return m.Success ? m.Value : ""; }
    static string AccountsNow() { return ChartBridgeAccounts.AccountsJson(Account.All.ToList(), ChartBridgeTime.NowUtcMs()); }

    static Account NewAccount(string name)
    {
        Account a = new Account { Name = name, Connection = new Connection { Status = ConnectionStatus.Connected }, Provider = Provider.Simulator };
        Account.All.Add(a);
        ((Dictionary<Account, double>)typeof(ChartBridgeOrders).GetField("ConnectedSince", PS).GetValue(null))[a] = 0;
        ChartBridgeAccounts.SeenConnected(a);
        return a;
    }
    static void Pos(Account a, Instrument inst, int signed)
    {
        a.Positions.RemoveAll(p => p.Instrument == inst);
        if (signed != 0) a.Positions.Add(new Position { Instrument = inst, MarketPosition = signed > 0 ? MarketPosition.Long : MarketPosition.Short, Quantity = Math.Abs(signed), AveragePrice = 25000 });
    }
    static Order Manual(Account a, Instrument inst, OrderAction act, OrderType type, int qty, string oco, string name)
    {
        Order o = new Order { Account = a, Instrument = inst, OrderAction = act, OrderType = type, Quantity = qty, LimitPrice = 24990, StopPrice = 24980, Oco = oco, Name = name, OrderState = OrderState.Working };
        a.Orders.Add(o);
        return o;
    }
    static void Flat()
    {
        foreach (Account a in new[] { simA, simB, simC, simD })
        {
            foreach (Order o in a.Orders) if (o.OrderState != OrderState.Filled) o.OrderState = OrderState.Cancelled;
            a.Positions.Clear();
        }
        ((System.Collections.IDictionary)typeof(ChartBridgeOrders).GetField("Moves", PS).GetValue(null)).Clear();
        ((HashSet<Order>)typeof(ChartBridgeOrders).GetField("Ours", PS).GetValue(null)).Clear();
    }
    static void Money(Account a, double bal, double un, double real)
    {
        a.Items[AccountItem.CashValue] = bal; a.Items[AccountItem.UnrealizedProfitLoss] = un; a.Items[AccountItem.RealizedProfitLoss] = real;
    }
    static void Tick() { List<Account> all = Account.All.ToList(); foreach (Account a in all) ChartBridgeAccounts.SeenConnected(a); ChartBridgeGroups.Tick(all, ChartBridgeTime.NowUtcMs()); }
    static void ClockEt(int y, int mo, int d, int h, int mi)
    {
        DateTime et = new DateTime(y, mo, d, h, mi, 0, DateTimeKind.Unspecified);
        DateTime utc = TimeZoneInfo.ConvertTimeToUtc(et, ChartBridgeTime.Eastern);
        ChartBridgeGroups.ClockUtc = () => utc;
        ChartBridgeBranches.ClockUtc = () => utc;
    }
    static string State(string account) { string key; return ChartBridgeGroups.AccountStateJson(account, out key); }

    // 0.6.3 (audit C2): the PC off at the close, or asleep while a position was open
    static void Restart() { ChartBridgeAccounts.StartNow(ChartBridgeTime.NowUtcMs()); foreach (Account a in Account.All) ChartBridgeAccounts.SeenConnected(a); }
    static void MissedCloses()
    {
        Flat();
        ChartBridgeGroups.GapMs = 1e12;   // the harness clock jumps: watched unless a case says otherwise (a restart is always a gap)
        Clear(); G("groupSave", Save(",\"group\":\"g1\"", "Lucid Flex", "true", "1000", "2000", "eod", "3000", "50000", "0"));
        ClockEt(2026, 10, 20, 9, 0);
        Money(simC, 51000, 0, 0);
        Clear(); G("accountGroup", Join("SIM-C", "\"g1\"", "51000"));
        Check(Rejection() == "" && ChartBridgeGroups.GroupOf("SIM-C") == "g1", "C2 setup: SIM-C in an EOD group, highest close 51000");
        ClockEt(2026, 10, 20, 16, 30); Money(simC, 51200, 0, 0); Tick();
        Check(MarksText().Contains("mark\tSIM-C\t51000\t51200\t") && MarksText().Contains("\t2026-10-19\t51200\tflat\t-\t-\n"), "0.6.3 C2: the last close seen, the last balance and flat are saved (account-marks.txt): " + MarksText().Replace("\t", "<TAB>"));
        // the laptop off from 16:30 to 19:00, nothing traded: the balance is that close
        ClockEt(2026, 10, 20, 19, 0); Restart(); Tick();
        string e = Entry(AccountsNow(), "SIM-C");
        Check(e.Contains("\"floor\":49200,") && MarksText().Contains("mark\tSIM-C\t51200\t") && MarksText().Contains("\t2026-10-20\t51200\tflat\t-\t-\n"),
              "0.6.3 C2: off over the close, nothing traded: the first reading (51200) is taken as the close, floor 49200: " + e);
        // off over the close and the account traded (a target filled at the broker): floor and room null with the reason, never a guess
        ClockEt(2026, 10, 21, 16, 30); Tick();
        ClockEt(2026, 10, 21, 19, 0); Restart(); Money(simC, 51800, 0, 0); Clear(); Tick();
        e = Entry(AccountsNow(), "SIM-C");
        Check(e.Contains("\"floor\":null,\"roomFloor\":null,") && e.Contains("ChartBridge was not running at the close of 2026-10-21: give the minimum balance from the firm's dashboard (the account's settings), or put it in Lucid Flex again and give the highest close") &&
              Any("SIM-C: ChartBridge was not running at the close of 2026-10-21"), "0.6.3 C2: off over the close and it traded: floor and roomFloor null with the reason, the pages told: " + e);
        Check(State("SIM-C").Contains("\"roomFloor\":null") && State("SIM-C").Contains("not running at the close of 2026-10-21"), "0.6.3 C2: the agents' accountState too: " + State("SIM-C"));
        Check(!Any("its intraday high may have been missed"), "0.6.3 LOW 8: an EOD group's account never gets the intraday-high warning");
        simC.Items[AccountItem.TrailingMaxDrawdown] = 700;   // NinjaTrader reports the firm's own trailing room
        e = Entry(AccountsNow(), "SIM-C");
        Check(e.Contains("\"floor\":null,\"roomFloor\":700,") && e.Contains("\"roomFloor\":\"ninjatrader\""), "0.6.3 LOW 8: the floor not known, but NinjaTrader's own trailing room (700) is given, src ninjatrader: " + e);
        simC.Items.Remove(AccountItem.TrailingMaxDrawdown);
        Restart(); Tick();
        Check(Entry(AccountsNow(), "SIM-C").Contains("\"floor\":null,") && MarksText().Contains("\tflat\t2026-10-21\t2026-10-21\n"), "0.6.3 C2: the missed close survives a restart (account-marks.txt)");
        G("accountGroup", Join("SIM-C", "null", null)); Clear(); G("accountGroup", Join("SIM-C", "\"g1\"", "52000"));
        Check(Entry(AccountsNow(), "SIM-C").Contains("\"floor\":50000,") && MarksText().Contains("\t51800\tflat\t-\t-\n"), "0.6.3 C2: put in the group again with the highest close (52000): floor 50000, the missed close cleared");
        // a weekend off with nothing traded: every close missed was that balance
        ClockEt(2026, 10, 23, 16, 30); Tick();
        ClockEt(2026, 10, 26, 8, 0); Restart(); Tick();
        Check(Entry(AccountsNow(), "SIM-C").Contains("\"floor\":50000,") && MarksText().Contains("\t2026-10-23\t51800\tflat\t-\t-\n"), "0.6.3 C2: Friday 16:30 to Monday 08:00, nothing traded: no close missed, floor stays 50000");
        // asleep over the close with a position open (no restart: a gap in the 1 s readings), the same balance: not known
        ChartBridgeGroups.GapMs = 10000;
        Pos(simC, mnq, 1);
        ClockEt(2026, 10, 26, 16, 30); Money(simC, 51800, 150, 0); Tick();
        ClockEt(2026, 10, 26, 19, 0); Clear(); Tick();
        e = Entry(AccountsNow(), "SIM-C");
        Check(e.Contains("\"floor\":null,\"roomFloor\":null,") && e.Contains("not running at the close of 2026-10-26"), "0.6.3 C2: asleep over the close holding a position: floor and room null: " + e);
        Pos(simC, mnq, 0); Money(simC, 51800, 0, 0);
        G("accountGroup", Join("SIM-C", "null", null)); Clear(); G("accountGroup", Join("SIM-C", "\"g1\"", "52000"));
        ChartBridgeGroups.GapMs = 1e12;
        // started in the break after a missed close the day before: this reading is today's close, the one before is missed
        ClockEt(2026, 10, 27, 16, 0); Tick();
        ClockEt(2026, 10, 27, 17, 20); Restart(); Money(simC, 52300, 0, 0); Tick();
        e = Entry(AccountsNow(), "SIM-C");
        Check(e.Contains("\"floor\":50300,") && MarksText().Contains("mark\tSIM-C\t52300\t"), "0.6.3 C2: restarted at 17:20 ET: the reading is the day's close (52300), nothing before it missed: floor 50300: " + e);
        // intraday: off while a position was open
        Clear(); G("groupSave", Save(",\"group\":\"g1\"", "Lucid Flex", "true", "1000", "2000", "intraday", "3000", "50000", "0"));
        G("accountGroup", Join("SIM-C", "null", null)); Clear(); G("accountGroup", Join("SIM-C", "\"g1\"", "52300"));
        ChartBridgeGroups.GapMs = 10000;
        ClockEt(2026, 10, 28, 10, 0); Tick();
        Check(Entry(AccountsNow(), "SIM-C").Contains("\"floor\":50300,"), "0.6.3 C2 intraday: floor 50300 while watched");
        ClockEt(2026, 10, 28, 10, 30); Tick();
        Check(Entry(AccountsNow(), "SIM-C").Contains("\"floor\":50300,"), "0.6.3 C2 intraday: a gap while flat with nothing traded misses no high");
        Pos(simC, mnq, 1); Money(simC, 52300, 40, 0); Tick();
        ClockEt(2026, 10, 28, 11, 0); Money(simC, 52300, -20, 0); Clear(); Tick();
        e = Entry(AccountsNow(), "SIM-C");
        Check(e.Contains("\"floor\":null,\"roomFloor\":null,") && e.Contains("its intraday high may be missed: give the minimum balance from the firm's dashboard (the account's settings), or put it in Lucid Flex again and give the highest balance") && Any("its intraday high may have been missed"),
              "0.6.3 C2 intraday: 30 minutes unwatched holding a position: floor and room null with the reason: " + e);
        Pos(simC, mnq, 0); Money(simC, 52300, 0, 0);
        G("accountGroup", Join("SIM-C", "null", null)); Clear(); G("accountGroup", Join("SIM-C", "\"g1\"", "52500"));
        Check(Entry(AccountsNow(), "SIM-C").Contains("\"floor\":50500,"), "0.6.3 C2 intraday: put in the group again with its highest balance: known again");
        // a 0.6.2 file (7 fields): read as before, no gap check at its first reading
        string mp = Path.Combine(folder, "account-marks.txt");
        File.WriteAllText(mp, ChartBridgeGroups.MarksHeader + "\n" + "# old\n" + "mark\tSIM-C\t52500\t52500\t52300\t2026-10-28\t-\n");
        ClockEt(2026, 10, 28, 19, 0); Restart(); Money(simC, 52900, 0, 0); Tick();
        Check(Entry(AccountsNow(), "SIM-C").Contains("\"floor\":50900,") && MarksText().Contains("mark\tSIM-C\t52500\t52900\t52900\t2026-10-29\t") && MarksText().Contains("\t2026-10-28\t52900\tflat\t-\t-\n"),
              "0.6.3 C2: a 0.6.2 account-marks.txt (7 fields) reads as 0.6.2 did and is written with the new fields: " + MarksText().Replace("\t", "<TAB>"));
        Clear(); G("accountGroup", Join("SIM-C", "null", null));
        Clear(); G("groupSave", Save(",\"group\":\"g1\"", "Lucid Flex", "true", "1000", "2000", "eod", "3000", "50000", "0"));
        ChartBridgeGroups.GapMs = 10000;
        Flat();
    }

    static void Backups()
    {
        string p = Path.Combine(folder, "groups.txt"), mp = Path.Combine(folder, "account-marks.txt");
        string was = File.ReadAllText(p), mwas = File.ReadAllText(mp);
        Clear(); G("groupSave", Save(",\"group\":\"g1\"", "Lucid Flex", "true", "1000", "2000", "eod", "3000", "50000", "0"));   // a save: the copy before it is groups.txt.bak
        Check(File.Exists(p + ".bak") && File.Exists(mp + ".bak"), "0.6.3 C3: groups.txt and account-marks.txt keep the copy each save replaces (.bak)");
        File.WriteAllText(p, new string('\0', 48));
        File.WriteAllText(mp, "mark\thalf");
        Clear(); ChartBridgeAccounts.StartNow(ChartBridgeTime.NowUtcMs());
        foreach (Account a in Account.All) ChartBridgeAccounts.SeenConnected(a);
        string gj = ChartBridgeGroups.GroupsJson();
        Check(gj.Contains("\"error\":\"groups.txt could not be read") && Any("its last good copy, groups.txt.bak, holds ") && Any("to go back to it, copy groups.txt.bak over groups.txt"),
              "0.6.3 MED 3: a groups.txt of zeros: unreadable as in 0.6.2 (every entry refused), never the .bak on its own; the alarm says what the copy holds and how to go back: " + gj);
        Check(Any("account-marks.txt could not be read (the first line is not ChartBridge's): ChartBridge uses its last good copy (account-marks.txt.bak)") && !Entry(AccountsNow(), "SIM-A").Contains("account-marks.txt could not be read"),
              "0.6.3 C3: a torn account-marks.txt: its last good copy is read (kept automatic)");
        List<string> late = new List<string>();
        ChartBridgeClient lc = new ChartBridgeClient(null, 777) { Origin = "http://localhost:8765" };
        lc.Tap = x => { lock (late) late.Add(x); };
        ChartBridgeAccounts.SignedIn(lc);
        Check(late.Any(x => x.Contains("account-marks.txt could not be read") && x.Contains("last good copy")) && late.Any(x => x.Contains("groups.txt could not be read")), "0.6.3 C3: a page that signs in later gets the notes too");
        // 0.6.3 (review MED 5): the files missing after a cut-off replace, a copy beside each
        File.WriteAllText(p + ".bak", was); File.Delete(p);
        File.WriteAllText(mp + ".bak", mwas); File.Delete(mp);
        Clear(); ChartBridgeAccounts.StartNow(ChartBridgeTime.NowUtcMs());
        foreach (Account a in Account.All) ChartBridgeAccounts.SeenConnected(a);
        gj = ChartBridgeGroups.GroupsJson();
        Check(gj.Contains("\"error\":\"groups.txt could not be read") && gj.Contains("(groups.txt is missing (a save cut off?) but groups.txt.bak is there and holds ") && !File.Exists(p),
              "0.6.3 MED 5: groups.txt missing with its .bak: unreadable with the alarm (never no groups on its own), not written: " + gj);
        Check(Any("account-marks.txt is missing (a save cut off?): ChartBridge uses account-marks.txt.bak and writes the file again"), "0.6.3 MED 5: account-marks.txt missing: its .bak used automatically");
        File.WriteAllText(p, was); File.WriteAllText(mp, mwas);
        Clear(); ChartBridgeAccounts.StartNow(ChartBridgeTime.NowUtcMs());
        foreach (Account a in Account.All) ChartBridgeAccounts.SeenConnected(a);
        ChartBridgeFiles.ClearNotes();
    }

    public static void Run(Action<bool, string> check)
    {
        Check = check;
        string dirWas = NinjaTrader.Core.Globals.UserDataDir;
        List<Account> allWas = Account.All.ToList();
        Dictionary<string, Instrument> namedWas = new Dictionary<string, Instrument>(Named());
        Dictionary<int, ChartBridgeClient> clientsWas = Clients().ToDictionary(kv => kv.Key, kv => kv.Value);
        try
        {
            Setup();
            Migration();
            Saving();
            Joining();
            OneDirection();
            Exits();
            Entries();
            Mixed();
            NoHedgeOff();
            Race();
            Limits();
            Numbers();
            Highs();
            AgentState();
            Deleting();
            Unreadable();
            ReviewFixes();   // the order-path review of #48, items 1 to 6
            LeftoverExits(); // Q-EXIT (b), Anthony 2026-10-15: an exit left behind when a position goes flat is cancelled
            Consistency();   // CON (a), Anthony 2026-10-15: the group's consistency percent, informational
            TypeAndHero();   // 0.6.1 (SPEC CE-1): each group's Type and default hero, shapes only
            AccountTypeInState();   // 0.6.2: accountState.accountType
            StandDowns();    // 0.6.2 (SPEC CE-2): a deleted group's stand-downs go with it; agent-standdowns.txt gates agent entries only
            MissedCloses();  // 0.6.3 (audit C2): a close or an intraday high ChartBridge did not see never overstates the room
            Backups();       // 0.6.3 (audit C3): groups.txt and account-marks.txt fall back to their last good copy
            MemberRules();   // 0.6.5 (Anthony 2026-10-19, PRIORITY): each member's own rules, the old file, the risk percent
            GroupEntries();  // 0.6.5 (Anthony 2026-10-19): trade the group from the ticket, each member sized from the risk percent
            DecisionIds();   // 0.6.9 (Anthony 2026-10-24): one decision id on a group entry's orders and fills; the orders sent unchanged
            Bench();         // 0.6.7 (Anthony 2026-10-22): the bench, no hedging always on, a group with no rules of its own, the risk percent while flat
            FirmLimits();    // 0.6.6 (Anthony 2026-10-20): his own entries: the firm's max only; the machines': a known breach only; the daily loss alert
            FirmFloor();     // 0.6.6 (Anthony 2026-10-20): the firm's rules on an account in no group, the computed floor first, firmMinimum
            Lifecycle();     // 0.6.10 (Anthony 2026-10-30, the account lifecycle): remove-only for an account NinjaTrader no longer lists, Hide leaves the group, the preview as placed
            FloorHighs();    // unreleased (Anthony 2026-11-18, the floor fix): every prop account's end-of-day high kept at every close, in a group or not
        }
        catch (Exception ex) { Check(false, "groups harness threw: " + ex); }
        finally
        {
            try { ChartBridgeAgents.Stop(); ChartBridgeAgents.ResetConfig(); } catch (Exception) { }
            ChartBridgeGroups.ClockUtc = null; ChartBridgeBranches.ClockUtc = null; ChartBridgeAccounts.ReadFault = null; ChartBridgeGroups.MarksWriteMs = 5000; ChartBridgeGroups.LeftSettleMs = 150;
            OrdersHarness.AllOffLines();
            ChartBridgeAccounts.Clear();
            ChartBridgeOrders.ResetConfig();
            Flat();
            Account.All.Clear(); Account.All.AddRange(allWas);
            Named().Clear(); foreach (KeyValuePair<string, Instrument> kv in namedWas) Named()[kv.Key] = kv.Value;
            Clients().Clear(); foreach (KeyValuePair<int, ChartBridgeClient> kv in clientsWas) Clients()[kv.Key] = kv.Value;
            NinjaTrader.Core.Globals.UserDataDir = dirWas;
        }
    }

    static void Setup()
    {
        string home = Path.Combine(Path.GetTempPath(), "cb-groups-" + Guid.NewGuid().ToString("N"));
        folder = Path.Combine(home, "ChartBridge");
        Directory.CreateDirectory(folder);
        NinjaTrader.Core.Globals.UserDataDir = home;
        FieldInfo etf = typeof(ChartBridgeTime).GetField("et", PS);   // Linux names New York's zone differently from Windows (as PinHarness)
        if (etf.GetValue(null) == null) etf.SetValue(null, TimeZoneInfo.FindSystemTimeZoneById("America/New_York"));
        ChartBridgeGroups.MarksWriteMs = 0;   // every change written at once here
        ChartBridgeGroups.LeftSettleMs = 0;   // flat counts as settled at once here (the settle has a check of its own)
        OrdersHarness.AllOffLines();   // accountChecks off: tradeAccounts is gate 2 (the check is the same either way)
        Account.All.Clear();
        ChartBridgeAccounts.StartNow(ChartBridgeTime.NowUtcMs());
        ClockEt(2026, 10, 14, 10, 0);
        simA = NewAccount("SIM-A"); simB = NewAccount("SIM-B"); simC = NewAccount("SIM-C"); simD = NewAccount("SIM-D");
        mnq = new Instrument { FullName = "MNQ 12-26", MasterInstrument = new MasterInstrument { Name = "MNQ", TickSize = 0.25, PointValue = 2 } };
        nq = new Instrument { FullName = "NQ 12-26", MasterInstrument = new MasterInstrument { Name = "NQ", TickSize = 0.25, PointValue = 20 } };
        Named().Clear(); Named()["MNQ"] = mnq; Named()["NQ"] = nq;
        ChartBridgeOrders.ResetConfig();
        ChartBridgeOrders.ReadConfig("trading", "true");
        ChartBridgeOrders.ReadConfig("tradeAccounts", "SIM-A, SIM-B, SIM-C, SIM-D");
        ChartBridgeOrders.ReadConfig("maxQty.MNQ", "9");
        ChartBridgeOrders.ReadConfig("maxQty.NQ", "9");
        ChartBridgeOrders.NoteLast("MNQ", 25000); ChartBridgeOrders.NoteLast("NQ", 25000);
        ChartBridgeOrders.NewToken();
        token = ChartBridgeOrders.SessionJson().Split('"')[3];
        Clients().Clear();
        page = new ChartBridgeClient(null, 61); page.Origin = "http://localhost:8765"; page.Tap = s => { lock (sent) sent.Add(s); };
        Clients()[61] = page;
        ChartBridgeOrders.OnMessage(page, "auth", "{\"type\":\"auth\",\"token\":\"" + token + "\"}");
        ChartBridgeAccounts.OnMessage(page, "client", "{\"type\":\"client\",\"v\":3}");
        Check(page.Trader && ChartBridgeV3.IsV3(page), "groups: a signed-in v3 page");
    }

    // ------------------------------------------------------------ no groups.txt: no groups, every account personal, 0.5.7 exactly
    static void Migration()
    {
        Check(!File.Exists(Path.Combine(folder, "groups.txt")) && Last("groups").StartsWith("{\"type\":\"groups\",\"list\":[],\"error\":null,\"laneRule\":{\"state\":\"on\",\"why\":null,\"handOut\":[],\"outside\":null},\"firmGuard\":{", StringComparison.Ordinal), "no groups.txt: the page gets an empty list and no error (0.6.23: and the lane rule's state) (" + Last("groups") + ")");
        Check(ChartBridgeGroups.EntryCheck("page", simA, "MNQ", false, 1, false, false) == null, "no groups: nothing is checked");
        Pos(simA, mnq, 2);
        int b = Submits(simB);
        O(Order("SIM-B", "MNQ", "\"side\":\"sell\",\"kind\":\"market\",\"qty\":1"));
        Check(Submits(simB) == b + 1, "no groups: a sell on one account while another is long goes, as in 0.5.7");
        string e = Entry(AccountsNow(), "SIM-A");
        Check(e.Contains("\"group\":null,\"myFloor\":null,\"myDailyLoss\":null,\"myLimitsSet\":false,\"floor\":null") && e.Contains("\"why\":{\"floor\":\"no group and no floor of its own (the Accounts tab)\""), "accounts: group null, personal, no floor, with why: " + e);
        Check(!File.Exists(Path.Combine(folder, "groups.txt")), "nothing is written while nothing changes");
        Flat();
    }

    // ------------------------------------------------------------ groupSave: every refusal, then two groups
    static void Saving()
    {
        string[][] bad = {
            new[] { Save("", "", "true", "1000", "2000", "eod", "3000", "50000", "0"), "1 to 30 characters" },
            new[] { Save("", "A123456789012345678901234567890", "true", "1000", "2000", "eod", "3000", "50000", "0"), "1 to 30 characters" },
            new[] { Save("", " Lucid", "true", "1000", "2000", "eod", "3000", "50000", "0"), "no space at either end" },
            new[] { Save("", "Lucid", "1", "1000", "2000", "eod", "3000", "50000", "0"), "noHedge must be true or false" },
            new[] { Save("", "Lucid", "true", "1000", "2000", "daily", "3000", "50000", "0"), "drawdownType must be eod, intraday or static" },
            new[] { Save("", "Lucid", "true", "1000", "0", "eod", "3000", "50000", "0"), "drawdown must be more than 0" },
            new[] { Save("", "Lucid", "true", "1000", "50000", "eod", "3000", "50000", "0"), "less than the account size" },
            new[] { Save("", "Lucid", "true", "1000.555", "2000", "eod", "3000", "50000", "0"), "at most 2 decimals" },
            new[] { Save("", "Lucid", "true", "-5", "2000", "eod", "3000", "50000", "0"), "at most 2 decimals" },
            new[] { Save("", "Lucid", "true", "1000", "2000", "static", "3000", "50000", "50100"), "trailing drawdown only" },
            new[] { Save("", "Lucid", "true", "1000", "2000", "eod", "3000", "50000", "48000"), "above the starting floor (48000)" },
            new[] { Save(",\"group\":\"g9\"", "Lucid", "true", "1000", "2000", "eod", "3000", "50000", "0"), "no group g9" },
            new[] { "{\"type\":\"groupSave\",\"cid\":\"s\",\"name\":\"Lucid\",\"noHedge\":true,\"drawdown\":2000,\"drawdownType\":\"eod\",\"target\":0,\"size\":50000,\"lockAt\":0}", "dailyLoss is needed" },
            new[] { Save(",\"color\":\"red\"", "Lucid", "true", "1000", "2000", "eod", "3000", "50000", "0"), "unknown key \\\"color\\\"" },
        };
        foreach (string[] x in bad)
        {
            Clear(); G("groupSave", x[0]);
            Check(Rejection().Contains(x[1]) && (x[1].StartsWith("unknown key") || Rejection().Contains("\"cid\":\"s\"")) && !File.Exists(Path.Combine(folder, "groups.txt")), "groupSave refused: " + x[1] + " (" + Rejection() + ")");
        }
        Clear(); G("groupSave", Save("", "Lucid", "true", "1000", "2000", "eod", "3000", "50000", "50100"));
        Check(Rejection() == "" && Last("groups").Contains("{\"id\":\"g1\",\"name\":\"Lucid\",\"noHedge\":true,\"dailyLoss\":1000,\"drawdown\":2000,\"drawdownType\":\"eod\",\"target\":3000,\"size\":50000,\"lockAt\":50100,\"consistency\":null,\"accountType\":null,\"hero\":null,\"members\":[],\"side\":null,\"holders\":[],\"riskPct\":null,\"ownRules\":[],\"tradeOut\":[],\"benched\":[]}"),
              "groupSave: g1 made, the page told at once: " + Last("groups"));
        string[] lines = FileText().Split('\n');
        Check(lines[0] == ChartBridgeGroups.Header && lines[1].StartsWith("# ") && lines[2] == "group\tg1\tLucid\ton\t1000\t2000\teod\t3000\t50000\t50100\t-\t-\t-",   // 0.6.1: then type and hero, - for not set and none
              "groups.txt: two # lines, then the group line: " + FileText().Replace("\t", "<TAB>"));
        Clear(); G("groupSave", Save("", "LUCID", "true", "0", "2500", "intraday", "0", "50000", "0"));
        Check(Rejection().Contains("a group named LUCID is there already"), "a name twice (any case): refused");
        Clear(); G("groupSave", Save("", "Apex", "true", "0", "2500", "static", "0", "50000", "0"));
        Check(Rejection() == "" && FileText().Contains("group\tg2\tApex\ton\t-\t2500\tstatic\t-\t50000\t-\t-"), "g2 made, none written as -: " + FileText().Replace("\t", "<TAB>"));
        Check(Logged("groups: group g2 made: Apex"), "the Output window says what changed");
    }

    static bool Logged(string has) { lock (NinjaTrader.Code.Output.Lines) return NinjaTrader.Code.Output.Lines.Any(x => x.Contains(has)); }

    // ------------------------------------------------------------ accountGroup and the highest close (G2 b)
    static void Joining()
    {
        Money(simA, 50800, 0, 0); Money(simB, 49500, 0, 0); Money(simC, 50200, 0, 0);
        Clear(); G("accountGroup", Join("SIM-A", "\"g1\"", "51000"));
        Check(Rejection() == "" && ChartBridgeGroups.GroupOf("SIM-A") == "g1" && FileText().Contains("member\tSIM-A\tg1"), "SIM-A joins Lucid (g1)");
        Check(MarksText().Contains("mark\tSIM-A\t51000\t51000\t"), "its highs start at the highest close given: " + MarksText().Replace("\t", "<TAB>"));
        Check(Entry(Last("accounts"), "SIM-A").Contains("\"group\":\"g1\""), "the accounts message at once: SIM-A in g1");
        Clear(); G("accountGroup", Join("SIM-B", "\"g1\"", null));
        Check(MarksText().Contains("mark\tSIM-B\t50000\t50000\t"), "SIM-B joins without a highest close: the larger of the size (50000) and its balance (49500)");
        Clear(); G("accountGroup", Join("SIM-C", "\"g1\"", null));
        Check(MarksText().Contains("mark\tSIM-C\t50200\t50200\t"), "SIM-C: its balance (50200) is larger than the size");
        Clear(); G("accountGroup", Join("SIM-C", "\"g1\"", "52000"));
        Check(Rejection().Contains("SIM-C is in Lucid already"), "joining the group it is in: refused");
        Clear(); G("accountGroup", Join("SIM-D", "null", "52000"));
        Check(Rejection().Contains("highClose goes with joining a group only"), "highClose with None: refused");
        Clear(); G("accountGroup", Join("SIM-D", "\"g7\"", null));
        Check(Rejection().Contains("no group g7"), "an unknown group: refused");
        Clear(); G("accountGroup", Join("NOBODY", "\"g1\"", null));
        Check(Rejection().Contains("no account NOBODY"), "an unknown account: refused");
        Clear(); G("accountGroup", Join("Playback101", "\"g1\"", null));
        Check(Rejection().Contains("Backtest and Playback"), "Playback: never in a group");
        Clear(); G("groupSave", Save(",\"group\":\"g1\"", "Lucid Flex", "true", "1000", "2000", "eod", "3000", "50000", "50100"));
        Check(Rejection() == "" && FileText().Contains("group\tg1\tLucid Flex\t") && FileText().Contains("member\tSIM-A\tg1") && FileText().Contains("member\tSIM-C\tg1"), "rename: the id stays, every member stays");
    }

    // ------------------------------------------------------------ one direction for the whole group, every market (G3 a)
    static void OneDirection()
    {
        Flat();
        Pos(simA, mnq, 2);   // Lucid Flex is long
        int c = Submits(simC);
        Clear(); O(Order("SIM-C", "MNQ", "\"side\":\"sell\",\"kind\":\"market\",\"qty\":1"));
        string r = Rejection();
        Check(Submits(simC) == c && r.Contains("Group Lucid Flex is long (SIM-A +2 MNQ): a sell on SIM-C would hedge the group; prop firms ban hedged accounts. Exits and flattens still work."), "the ticket's sell on another member while the group is long: refused, naming the group and the holder: " + r);
        Clear(); O(Order("SIM-B", "NQ", "\"side\":\"sell\",\"kind\":\"limit\",\"qty\":1,\"price\":25010"));
        Check(Rejection().Contains("is long (SIM-A +2 MNQ): a sell on SIM-B"), "every market: a sell on NQ is refused too");
        int b = Submits(simB);
        Clear(); O(Order("SIM-B", "NQ", "\"side\":\"buy\",\"kind\":\"limit\",\"qty\":1,\"price\":24990,\"bracket\":{\"stop\":8,\"target\":16}"));
        Check(Submits(simB) == b + 1 && Rejection() == "", "the same side passes (a buy on NQ)");
        int d = Submits(simD);
        Clear(); O(Order("SIM-D", "MNQ", "\"side\":\"sell\",\"kind\":\"market\",\"qty\":1"));
        Check(Submits(simD) == d + 1, "an account in no group is never checked");
        Clear(); O(Order("SIM-C", "MNQ", "\"side\":\"sell\",\"kind\":\"market\",\"qty\":1"));
        Check(Rejection().Contains("SIM-A +2 MNQ; SIM-B buy limit 1 NQ working"), "the refusal names the working entry too: " + Rejection());
        // fills not yet in the position count (either reading)
        Flat();
        ((Dictionary<string, List<double[]>>)typeof(ChartBridgeOrders).GetField("Moves", PS).GetValue(null))["SIM-B|MNQ 12-26"] = new List<double[]> { new double[] { -1, ChartBridgeTime.NowUtcMs() } };
        Check((ChartBridgeGroups.EntryCheck("page", simA, "MNQ", true, 1, true, false) ?? "").Contains("is short (SIM-B -1 MNQ)"), "a fill not yet in the position counts (the other reading)");
        Flat();
        // ChartBridge's own just sent, before NinjaTrader lists it
        Order o = new Order { Account = simB, Instrument = mnq, OrderAction = OrderAction.SellShort, OrderType = OrderType.Limit, Quantity = 2, LimitPrice = 25010, Name = "CB#0badf00d atm s8 t16", OrderState = OrderState.Initialized };
        ((HashSet<Order>)typeof(ChartBridgeOrders).GetField("Ours", PS).GetValue(null)).Add(o);
        Check((ChartBridgeGroups.EntryCheck("page", simA, "MNQ", true, 1, true, false) ?? "").Contains("SIM-B sell limit 2 MNQ working"), "an entry just sent (Ours, not listed yet) counts");
        Flat();
        Check(ChartBridgeGroups.EntryCheck("page", simA, "MNQ", false, 1, true, false) == null, "flat group: both sides are free");
    }

    // ------------------------------------------------------------ exits never blocked
    static void Exits()
    {
        Flat();
        Pos(simA, mnq, 2);
        int a = Submits(simA);
        Clear(); O(Order("SIM-A", "MNQ", "\"side\":\"sell\",\"kind\":\"market\",\"qty\":1"));
        Check(Submits(simA) == a + 1 && Rejection() == "", "the long account's own sell of 1 of 2: an exit, it goes");
        Order working = simA.Orders.Last();
        working.OrderState = OrderState.Working;   // still working (no fill yet)
        Clear(); O(Order("SIM-A", "MNQ", "\"side\":\"sell\",\"kind\":\"limit\",\"qty\":1,\"price\":25010"));
        Check(Submits(simA) == a + 2 && Rejection() == "", "a resting exit for the rest (1 working, 1 more = the position): it goes");
        Clear(); O(Order("SIM-A", "MNQ", "\"side\":\"sell\",\"kind\":\"limit\",\"qty\":1,\"price\":25010"));
        Check(Submits(simA) == a + 2 && Rejection().Contains("is long"), "a third sell would flip the account short past the exits working: refused");
        Flat();
        Pos(simA, mnq, 2);
        Clear(); O(Order("SIM-A", "MNQ", "\"side\":\"sell\",\"kind\":\"market\",\"qty\":3"));
        Check(Rejection().Contains("is long (SIM-A +2 MNQ): a sell on SIM-A"), "selling 3 of a long 2 (a flip): refused");
        Check((ChartBridgeGroups.EntryCheck("page", simA, "MNQ", false, 1, true, false) ?? "").Contains("is long"), "a sell asking for a stop and a target is an entry, not an exit");
        Check(ChartBridgeGroups.EntryCheck("page", simA, "MNQ", false, 2, false, false) == null, "the whole position: an exit");
        // Flatten, cancel and a stop's move never pass the check
        Clear(); ChartBridgeOrders.OnMessage(page, "flatten", "{\"type\":\"flatten\",\"cid\":\"f\",\"account\":\"SIM-A\",\"root\":\"MNQ\"}");
        Check(simA.Calls.Any(x => x.StartsWith("flatten MNQ")) && Rejection() == "", "Flatten on the group's account: it goes");
        Flat();
    }

    // ------------------------------------------------------------ working orders that are no entries
    static void Entries()
    {
        Flat();
        Pos(simA, mnq, 2);
        Manual(simA, mnq, OrderAction.Sell, OrderType.StopMarket, 2, "oco1", "CB#1a2b3c4d stop f1 q2 p24980");
        Manual(simA, mnq, OrderAction.Sell, OrderType.Limit, 2, "oco1", "CB#1a2b3c4d target f1 q2 p25040");
        Manual(simA, mnq, OrderAction.Sell, OrderType.Limit, 1, "", "Close");   // NinjaTrader's own exit, at most the position
        string g = ChartBridgeGroups.GroupsJson();
        Check(g.Contains("\"side\":\"long\",\"holders\":[{\"account\":\"SIM-A\",\"root\":\"MNQ\",\"side\":\"long\",\"what\":\"position\",\"qty\":2}]"), "legs, OCO parts and an exit of the position are no entries: only the long counts: " + g);
        Manual(simB, nq, OrderAction.Sell, OrderType.Limit, 1, "", "CB#22222222 ag:manrae flat");
        Manual(simB, nq, OrderAction.Sell, OrderType.StopMarket, 1, "", "CB#22222222 mstop q1 p24900");
        Check(!Regex.IsMatch(ChartBridgeGroups.GroupsJson(), "\"holders\":\\[[^\\]]*\"account\":\"SIM-B\""), "an agent's flat close and a merged stop are no entries either (0.6.5: tradeOut may name SIM-B, not holders)");
        Manual(simB, nq, OrderAction.Sell, OrderType.Limit, 1, "", "typed in NinjaTrader");
        Check(ChartBridgeGroups.GroupsJson().Contains("\"side\":\"mixed\""), "a plain sell limit with no position is an entry: the group is mixed");
        Flat();
    }

    // ------------------------------------------------------------ a mixed group (orders typed into NinjaTrader cannot be refused)
    static void Mixed()
    {
        Flat();
        Tick();
        Pos(simA, mnq, 1); Pos(simB, nq, -1);
        Clear(); Tick();
        Check(Any("\"level\":\"error\"") && Any("Group Lucid Flex is now long and short (SIM-A +1 MNQ; SIM-B -1 NQ): no new entries on either side"), "turning mixed: one status error to the pages");
        Check(Last("groups").Contains("\"side\":\"mixed\""), "the groups message says mixed");
        Clear(); Tick();
        Check(!Any("is now long and short"), "said once, not every second");
        Check((ChartBridgeGroups.EntryCheck("page", simC, "MNQ", true, 1, true, false) ?? "").Contains("is long and short") && (ChartBridgeGroups.EntryCheck("page", simC, "MNQ", false, 1, true, false) ?? "").Contains("no new entry on either side"), "mixed: both sides refused");
        Check(ChartBridgeGroups.EntryCheck("page", simB, "NQ", true, 1, false, false) == null, "mixed: an exit still goes");
        Pos(simB, nq, 0);
        Clear(); Tick();
        Check(Any("Group Lucid Flex is one direction again (long)"), "one direction again: one info");
        Flat();
    }

    // ------------------------------------------------------------ No hedging off: not checked
    static void NoHedgeOff()
    {
        Flat();
        Pos(simA, mnq, 2);
        // 0.6.7 (Anthony 2026-10-22, "Always on, no switch"): no hedging cannot be turned off
        Clear(); G("groupSave", Save(",\"group\":\"g1\"", "Lucid Flex", "false", "1000", "2000", "eod", "3000", "50000", "50100"));
        Check(Rejection().Contains("No hedging is always on for every group") && FileText().Contains("group\tg1\tLucid Flex\ton\t"), "0.6.7: the switch off is refused; still on");
        Check(ChartBridgeGroups.EntryCheck("page", simC, "MNQ", false, 1, true, false) != null, "0.6.7: so a sell while the group is long is still refused");
        Clear(); G("groupSave", Save(",\"group\":\"g1\"", "Lucid Flex", "true", "1000", "2000", "eod", "3000", "50000", "50100"));
        Check(Rejection() == "" && ChartBridgeGroups.EntryCheck("page", simC, "MNQ", false, 1, true, false) != null, "noHedge true is taken (an older page sends it)");
        Flat();
    }

    // ------------------------------------------------------------ two entries on opposite sides at the same moment: exactly one
    static void Race()
    {
        int ok = 0, both = 0, none = 0;
        for (int run = 0; run < 25; run++)
        {
            Flat();
            int a0 = Submits(simA), b0 = Submits(simB);
            Barrier bar = new Barrier(2);
            ChartBridgeClient p2 = new ChartBridgeClient(null, 62); p2.Origin = "http://localhost:8765"; p2.Tap = s => { };
            Clients()[62] = p2;
            ChartBridgeOrders.OnMessage(p2, "auth", "{\"type\":\"auth\",\"token\":\"" + token + "\"}");
            Thread t1 = new Thread(() => { bar.SignalAndWait(); ChartBridgeOrders.OnMessage(page, "order", Order("SIM-A", "MNQ", "\"side\":\"buy\",\"kind\":\"limit\",\"qty\":1,\"price\":24990")); });
            Thread t2 = new Thread(() => { bar.SignalAndWait(); ChartBridgeOrders.OnMessage(p2, "order", Order("SIM-B", "NQ", "\"side\":\"sell\",\"kind\":\"limit\",\"qty\":1,\"price\":25010")); });
            lock (page.Actions) page.Actions.Clear();
            t1.Start(); t2.Start(); t1.Join(); t2.Join();
            int n = (Submits(simA) - a0) + (Submits(simB) - b0);
            if (n == 1) ok++; else if (n == 2) both++; else none++;
            Clients().TryRemove(62, out p2);
        }
        Check(ok == 25 && both == 0 && none == 0, "two pages enter opposite sides at the same moment, 25 times: exactly one passes each time (" + ok + " one, " + both + " both, " + none + " none)");
        Flat();
    }

    // ------------------------------------------------------------ accountLimits, and accountGroup refused when it would mix
    static void Limits()
    {
        Flat();
        Clear(); G("accountLimits", "{\"type\":\"accountLimits\",\"cid\":\"l\",\"account\":\"SIM-A\",\"floor\":45000,\"dailyLoss\":500}");
        Check(Rejection().Contains("SIM-A is in group Lucid Flex: its group's rules apply"), "accountLimits for a group's account: refused");
        Clear(); G("accountLimits", "{\"type\":\"accountLimits\",\"cid\":\"l\",\"account\":\"SIM-D\",\"floor\":45000,\"dailyLoss\":500.5}");
        Check(Rejection() == "" && FileText().Contains("personal\tSIM-D\t45000\t500.5"), "a personal account's own floor and daily limit: saved");
        Check(Entry(Last("accounts"), "SIM-D").Contains("\"myFloor\":45000,\"myDailyLoss\":500.5"), "and sent at once");
        Clear(); G("accountLimits", "{\"type\":\"accountLimits\",\"cid\":\"l\",\"account\":\"SIM-D\",\"floor\":0,\"dailyLoss\":0}");
        Check(FileText().Contains("personal\tSIM-D\t-\t-"), "both 0: the line stays as none and none (set by Anthony, not never set)");
        Check(State("SIM-D").Contains("\"kind\":\"personal\",\"group\":null,\"groupId\":null,\"groupSide\":null,\"noHedge\":null,\"accountType\":null,\"rules\":{\"floor\":0,\"dailyLoss\":0}"), "set to none: rules {floor 0, dailyLoss 0}");
        Account simE = NewAccount("SIM-E");   // in no group, no limits ever set
        try
        {
            Check(State("SIM-E").Contains("\"kind\":\"personal\",\"group\":null,\"groupId\":null,\"groupSide\":null,\"noHedge\":null,\"accountType\":null,\"rules\":null,") && Entry(AccountsNow(), "SIM-E").Contains("\"myLimitsSet\":false"), "never set: rules null (the agent keeps its model numbers); the accounts entry says not set");
            Check(Entry(AccountsNow(), "SIM-D").Contains("\"myLimitsSet\":true"), "set to none: myLimitsSet true");
            simE.Items[AccountItem.TrailingMaxDrawdown] = 812.5;
            Check(State("SIM-E").Contains("\"roomFloor\":812.5,") && State("SIM-E").Contains("\"roomFloor\":\"ninjatrader\""), "never set: NinjaTrader's trailing drawdown is still sent as roomFloor (src ninjatrader)");
        }
        finally { Account.All.Remove(simE); }
        Clear(); G("accountLimits", "{\"type\":\"accountLimits\",\"cid\":\"l\",\"account\":\"SIM-D\",\"floor\":45000,\"dailyLoss\":500}");
        // joining would mix
        Pos(simA, mnq, 1); Pos(simD, nq, -1);
        Clear(); G("accountGroup", Join("SIM-D", "\"g1\"", null));
        Check(Rejection().Contains("SIM-D is short (SIM-D -1 NQ) and Lucid Flex is long (SIM-A +1 MNQ): joining would hedge the group") && ChartBridgeGroups.GroupOf("SIM-D") == null, "accountGroup refused when the move would mix the group");
        Clear(); G("accountGroup", Join("SIM-D", "\"g2\"", null));
        Check(Rejection() == "" && ChartBridgeGroups.GroupOf("SIM-D") == "g2", "into Apex (flat): it goes");
        Clear(); G("accountGroup", Join("SIM-D", "null", null));
        Check(Rejection() == "" && ChartBridgeGroups.GroupOf("SIM-D") == null && FileText().Contains("personal\tSIM-D\t45000\t500"), "back to None: its own limits are still there");
        Flat();
    }

    // ------------------------------------------------------------ the numbers: static, eod with the lock, intraday, personal
    static void Numbers()
    {
        Flat();
        // static (Apex, g2): size 50000, drawdown 2500, no daily, no target
        Clear(); G("groupSave", Save(",\"group\":\"g2\"", "Apex", "true", "1000", "2500", "static", "3000", "50000", "0"));
        Clear(); G("accountGroup", Join("SIM-D", "\"g2\"", null));
        ClockEt(2026, 10, 13, 18, 1);
        Money(simD, 49000, 0, 0); Tick();   // the day starts at 49000, read at 18:01 ET (on time: the computed P&L counts)
        ClockEt(2026, 10, 14, 10, 0);
        Money(simD, 48500, -100, -999);    // lost 500 since, 100 open
        string e = Entry(AccountsNow(), "SIM-D");
        Check(e.Contains("\"group\":\"g2\"") && e.Contains("\"floor\":47500,\"roomFloor\":900,\"roomDaily\":400,\"targetLeft\":4500") && e.Contains("\"src\":{\"floor\":\"computed\",\"roomFloor\":\"computed\",\"roomDaily\":\"computed\",\"targetLeft\":\"computed\"}"),
              "static: floor 50000-2500, room 48400-47500, daily 1000-600 (open P&L counted), target 53000-48500: " + e);
        Check(e.Contains("\"pnlToday\":-999") || e.Contains("\"pnlToday\":-1099"), "the accounts message keeps pnlToday as NinjaTrader's (1.25 pages)");
        string st = State("SIM-D");
        Check(st.Contains("\"realizedToday\":-500,\"unrealized\":-100") && st.Contains("\"pnlToday\":-600") && st.Contains("\"realizedToday\":\"computed\""), "accountState: realized from the day start (not NinjaTrader's -999), pnlToday with the open P&L: " + st);
        // eod (g1) with the lock: SIM-A, highest close 51000 -> floor 49000
        Money(simA, 50500, 200, 0);
        e = Entry(AccountsNow(), "SIM-A");
        Check(e.Contains("\"floor\":49000,\"roomFloor\":1700,\"roomDaily\":") && e.Contains("\"targetLeft\":2500"), "eod: floor 51000-2000, room 50700-49000: " + e);
        Clear(); G("accountGroup", Join("SIM-A", "null", null));
        Clear(); G("accountGroup", Join("SIM-A", "\"g1\"", "53000"));
        e = Entry(AccountsNow(), "SIM-A");
        Check(e.Contains("\"floor\":50100,"), "eod: 53000-2000 = 51000 stops at 50100 (floor stops at): " + e);
        // intraday
        Clear(); G("groupSave", Save(",\"group\":\"g1\"", "Lucid Flex", "true", "1000", "2000", "intraday", "3000", "50000", "0"));
        Clear(); G("accountGroup", Join("SIM-B", "null", null));
        Clear(); G("accountGroup", Join("SIM-B", "\"g1\"", "50000"));
        Money(simB, 50000, 800, 0); Tick();
        Check(Entry(AccountsNow(), "SIM-B").Contains("\"floor\":48800,\"roomFloor\":2000,"), "intraday: the high follows equity (50800), floor 48800");
        Money(simB, 50000, -300, 0); Tick();
        Check(Entry(AccountsNow(), "SIM-B").Contains("\"floor\":48800,\"roomFloor\":900,"), "intraday: equity down, the floor stays (room 49700-48800)");
        // 0.6.6: the computed room is the room; NinjaTrader's own figure only beside it (roomFloorNt), never in place of it
        simB.Items[AccountItem.TrailingMaxDrawdown] = 1234.5;
        e = Entry(AccountsNow(), "SIM-B");
        Check(e.Contains("\"roomFloor\":900,") && e.Contains("\"roomFloor\":\"computed\"") && e.Contains("\"roomFloorNt\":1234.5,"), "0.6.6: NinjaTrader's 1234.50 and the computed 900 both known: the computed, NinjaTrader's beside it: " + e);
        simB.Items[AccountItem.TrailingMaxDrawdown] = 700;
        e = Entry(AccountsNow(), "SIM-B");
        Check(e.Contains("\"roomFloor\":900,") && e.Contains("\"roomFloor\":\"computed\"") && e.Contains("\"roomFloorNt\":700,"), "0.6.6 (was review item 4): NinjaTrader's 700 is smaller but never replaces the computed 900 (its broker figure does not lock): " + e);
        simB.Items.Remove(AccountItem.TrailingMaxDrawdown);
        // personal: SIM-C leaves the group, its own floor
        Clear(); G("accountGroup", Join("SIM-C", "null", null));
        Clear(); G("accountLimits", "{\"type\":\"accountLimits\",\"cid\":\"l\",\"account\":\"SIM-C\",\"floor\":48000,\"dailyLoss\":0}");
        Money(simC, 50200, 0, 0);
        e = Entry(AccountsNow(), "SIM-C");
        Check(e.Contains("\"floor\":48000,\"roomFloor\":2200,\"roomDaily\":null,\"targetLeft\":null") && e.Contains("\"floor\":\"settings\"") && e.Contains("\"roomDaily\":\"no group and no daily limit of its own (the Accounts tab)\"") && e.Contains("\"targetLeft\":\"a personal account has no profit target\""),
              "personal: my floor (settings), no daily limit, no target, each with why: " + e);
        simC.Connection.Status = ConnectionStatus.Disconnected;
        e = Entry(AccountsNow(), "SIM-C");
        Check(e.Contains("\"roomFloor\":null") && e.Contains("\"roomFloor\":\"the account is not connected\""), "not connected: the room is null with why");
        simC.Connection.Status = ConnectionStatus.Connected;
    }

    // ------------------------------------------------------------ the highs and the day start (account-marks.txt)
    static void Highs()
    {
        // SIM-A in g1 (intraday now, highs 53000 from the join); back to eod for the end-of-day high
        Clear(); G("groupSave", Save(",\"group\":\"g1\"", "Lucid Flex", "true", "1000", "2000", "eod", "3000", "50000", "0"));
        ClockEt(2026, 10, 14, 17, 10);
        Money(simA, 53400, 100, 0);
        ChartBridgeGroups.EodMark();   // what ChartBridgeBranches.Check runs every 2 s in the break (nt8-source.test.js checks the call)
        Check(MarksText().Contains("mark\tSIM-A\t53500\t"), "17:10 ET: the end-of-day high rises to the close (53500): " + MarksText().Replace("\t", "<TAB>"));
        Check(Entry(AccountsNow(), "SIM-A").Contains("\"floor\":51500,"), "eod floor from the new high");
        ClockEt(2026, 10, 14, 18, 1);   // the next session
        Money(simA, 53600, 0, 0);
        Tick();
        Check(MarksText().Contains("mark\tSIM-A\t53600\t") && MarksText().Contains("\t53600\t2026-10-15"), "18:01 ET: the session's first reading is its day start and raises the end-of-day high: " + MarksText().Replace("\t", "<TAB>"));
        Money(simA, 53300, -50, 0);
        Check(State("SIM-A").Contains("\"realizedToday\":-300,\"unrealized\":-50") && State("SIM-A").Contains("\"session\":\"2026-10-15\""), "the new session's P&L from its own start");
        // a restart keeps the marks
        ChartBridgeAccounts.StartNow(ChartBridgeTime.NowUtcMs());
        foreach (Account a in Account.All) ChartBridgeAccounts.SeenConnected(a);
        Check(Entry(AccountsNow(), "SIM-A").Contains("\"floor\":51600,") && State("SIM-A").Contains("\"realizedToday\":-300"), "after a restart: the same highs and day start (account-marks.txt)");
        // an unreadable marks file: trailing floors null with why, a static one still works
        string mp = Path.Combine(folder, "account-marks.txt"), was = File.ReadAllText(mp);
        Corrupt(mp, "not ours\n");
        ChartBridgeAccounts.StartNow(ChartBridgeTime.NowUtcMs());
        foreach (Account a in Account.All) ChartBridgeAccounts.SeenConnected(a);
        Tick();
        string e = Entry(AccountsNow(), "SIM-A");
        Check(e.Contains("\"floor\":null") && e.Contains("account-marks.txt could not be read"), "marks unreadable: the eod floor is null with why: " + e);
        Check(Entry(AccountsNow(), "SIM-D").Contains("\"floor\":47500,"), "a static floor still works");
        Check(File.ReadAllText(mp) == "not ours\n", "an unreadable account-marks.txt is never rewritten that run");
        File.WriteAllText(mp, was);
        ChartBridgeAccounts.StartNow(ChartBridgeTime.NowUtcMs());
        foreach (Account a in Account.All) ChartBridgeAccounts.SeenConnected(a);
        ClockEt(2026, 10, 14, 10, 0);
    }

    // ------------------------------------------------------------ accountState (the agent's view)
    static void AgentState()
    {
        string none = State(ChartBridgeBranches.None);
        Check(none.StartsWith("{\"type\":\"accountState\",\"account\":null,\"sim\":false,\"kind\":\"none\",\"group\":null,\"groupId\":null,\"groupSide\":null,\"noHedge\":null,\"accountType\":null,\"rules\":null,\"balance\":null,") &&
              none.Contains("\"src\":{},\"why\":{\"balance\":\"the agent's account is None\"") && Regex.IsMatch(none, ",\"session\":\"[0-9-]{10}\",\"at\":[0-9]+\\}$"), "None: kind none, every number null with why: " + none);
        Flat();
        Pos(simA, mnq, 1);
        string st = State("SIM-A"), key;
        ChartBridgeGroups.AccountStateJson("SIM-A", out key);
        Check(st.Contains("\"account\":\"SIM-A\",\"sim\":true,\"kind\":\"prop\",\"group\":\"Lucid Flex\",\"groupId\":\"g1\",\"groupSide\":\"long\",\"noHedge\":true,\"accountType\":null,\"rules\":{\"dailyLoss\":1000,\"drawdown\":2000,\"drawdownType\":\"eod\",\"target\":3000,\"size\":50000,\"lockAt\":0,\"consistency\":0,\"maxMinis\":0,\"maxMicros\":0}"),
              "prop: the group, its side and its rules (size and lockAt; 0 for none): " + st);
        Check(!key.Contains("\"at\":") && st.StartsWith(key.Substring(0, key.Length - 1)), "the key is the same text without at");
        string p = State("SIM-C");
        Check(p.Contains("\"kind\":\"personal\",\"group\":null,\"groupId\":null,\"groupSide\":null,\"noHedge\":null,\"accountType\":null,\"rules\":{\"floor\":48000,\"dailyLoss\":0}"), "personal: its own floor, no daily limit (0: none, said explicitly): " + p);
        Flat();
    }

    static string ListPart(string groupsMsg) { int i = groupsMsg == null ? -1 : groupsMsg.IndexOf(",\"laneRule\":", StringComparison.Ordinal); return i < 0 ? groupsMsg ?? "" : groupsMsg.Substring(0, i); }

    // ------------------------------------------------------------ groupDelete: its members go to None
    static void Deleting()
    {
        Clear(); G("groupDelete", "{\"type\":\"groupDelete\",\"cid\":\"d\",\"group\":\"g9\"}");
        Check(Rejection().Contains("no group g9"), "deleting a group that is not there: refused");
        Clear(); G("groupDelete", "{\"type\":\"groupDelete\",\"cid\":\"d\",\"group\":\"g1\"}");
        Check(Rejection() == "" && ChartBridgeGroups.GroupOf("SIM-A") == null && !FileText().Contains("\tg1\t") && !FileText().Contains("member\tSIM-A"), "Lucid Flex deleted: its members are in no group");
        /* 0.6.23: the hand list (laneRule.handOut) may name the group an account was taken out of by hand; the groups are the list */
        Check(!ListPart(Last("groups")).Contains("Lucid Flex") && Entry(Last("accounts"), "SIM-A").Contains("\"group\":null"), "the pages told at once");
        Clear(); G("groupSave", Save("", "Topstep", "true", "0", "2000", "eod", "0", "50000", "0"));
        Check(FileText().Contains("group\tg3\tTopstep"), "a new group takes the next id (g3)");
    }

    // ------------------------------------------------------------ the order-path review of #48 (each check fails on a889b8f)
    static void ReviewFixes()
    {
        Flat();
        ChartBridgeGroups.ClockUtc = null; ClockEt(2026, 10, 14, 10, 0);
        Clear(); G("groupSave", Save("", "Review", "true", "0", "2000", "eod", "0", "50000", "0"));
        Money(simA, 50000, 0, 0); Money(simC, 50000, 0, 0);
        G("accountGroup", Join("SIM-A", "\"g1\"", null)); G("accountGroup", Join("SIM-C", "\"g1\"", null));
        Check(ChartBridgeGroups.GroupOf("SIM-A") == "g1" && ChartBridgeGroups.GroupOf("SIM-C") == "g1", "review: SIM-A and SIM-C in Review");
        // item 1: with agents on, a page market sell of 2 on a long 2 is pageReduces; a second while the first works would flip SIM-A short
        ChartBridgeAgents.ReadConfig("agents", "rv");
        ChartBridgeAgents.Start(false);
        try
        {
            Check(ChartBridgeAgents.Enabled, "review item 1: the agent channel is on (pageReduces in play)");
            Pos(simA, mnq, 2); Pos(simC, mnq, 1);
            int a0 = Submits(simA);
            Clear(); O(Order("SIM-A", "MNQ", "\"side\":\"sell\",\"kind\":\"market\",\"qty\":2"));
            Check(Submits(simA) == a0 + 1 && Rejection() == "", "review item 1: the first market sell of the whole long 2: a true exit, it goes");
            Clear(); O(Order("SIM-A", "MNQ", "\"side\":\"sell\",\"kind\":\"market\",\"qty\":2"));
            Check(Submits(simA) == a0 + 1 && Rejection().Contains("Group Review is long") && Rejection().Contains("could take SIM-A past flat: use Flatten"),
                  "review item 1: a second sell of 2 while the first works (it would leave SIM-A short 2 beside SIM-C long): refused, saying to use Flatten: " + Rejection());
            simA.Orders.Last().OrderState = OrderState.Cancelled;
            Clear(); O(Order("SIM-A", "MNQ", "\"side\":\"sell\",\"kind\":\"market\",\"qty\":2"));
            Check(Submits(simA) == a0 + 2 && Rejection() == "", "review item 1: once the first is cancelled, the exit goes again (a true exit is never refused)");
        }
        finally { ChartBridgeAgents.Stop(); ChartBridgeAgents.ResetConfig(); }
        Flat();
        // re-review: protective orders never make a true exit look too big
        Pos(simA, mnq, 2); Pos(simC, mnq, 1);
        Manual(simA, mnq, OrderAction.Sell, OrderType.StopMarket, 2, "", "CB#1a2b3c4d stop f2 q2 p24980");   // a bracket with a stop and no target: no OCO id
        int e0 = Submits(simA);
        Clear(); O(Order("SIM-A", "MNQ", "\"side\":\"sell\",\"kind\":\"market\",\"qty\":1"));
        Check(Submits(simA) == e0 + 1 && Rejection() == "", "re-review: long 2 with a lone ChartBridge stop leg: Sell Mkt 1 goes: " + Rejection());
        simA.Orders.Last().OrderState = OrderState.Filled;
        Clear(); O(Order("SIM-A", "MNQ", "\"side\":\"sell\",\"kind\":\"market\",\"qty\":2"));
        Check(Submits(simA) == e0 + 2 && Rejection() == "", "re-review: long 2 with a lone ChartBridge stop leg: Sell Mkt 2 goes: " + Rejection());
        Flat();
        Pos(simA, mnq, 2); Pos(simC, mnq, 1);
        Manual(simA, mnq, OrderAction.Sell, OrderType.StopMarket, 2, "", "typed stop");                       // typed into NinjaTrader, no OCO id
        Manual(simA, mnq, OrderAction.Sell, OrderType.Limit, 2, "atm1", "Target1");                          // an ATM's target (OCO)
        e0 = Submits(simA);
        Clear(); O(Order("SIM-A", "MNQ", "\"side\":\"sell\",\"kind\":\"market\",\"qty\":2"));
        Check(Submits(simA) == e0 + 1 && Rejection() == "", "re-review: long 2 with a typed stop (no OCO) and an ATM target: Sell Mkt 2 goes: " + Rejection());
        Clear(); O(Order("SIM-A", "MNQ", "\"side\":\"sell\",\"kind\":\"market\",\"qty\":2"));
        Check(Submits(simA) == e0 + 1 && Rejection().Contains("use Flatten"), "re-review: the double Sell Mkt 2 is still refused");
        simA.Orders.Last().OrderState = OrderState.Cancelled;
        Clear(); O(Order("SIM-A", "MNQ", "\"side\":\"sell\",\"kind\":\"market\",\"qty\":3"));
        Check(Submits(simA) == e0 + 1 && Rejection().Contains("Group Review is long"), "re-review: a reversal Sell Mkt 3 is still refused");
        Clear(); ChartBridgeOrders.OnMessage(page, "flatten", "{\"type\":\"flatten\",\"cid\":\"f\",\"account\":\"SIM-A\",\"root\":\"MNQ\"}");
        Check(Rejection() == "" && simA.Calls.Skip(0).Any(x => x.StartsWith("flatten MNQ")), "re-review: Flatten goes");
        // a typed stop left behind once the position is flat counts as an entry for the group (fix 5)
        Pos(simA, mnq, 0);
        Check(ChartBridgeGroups.GroupsJson().Contains("{\"account\":\"SIM-A\",\"root\":\"MNQ\",\"side\":\"short\",\"what\":\"entry\",\"qty\":2}"), "re-review: a typed stop left after flat is a sell entry of 2 for the group (it could open a short)");
        Flat();
        // item 5: two sells of 2 on a long 2: the second is an entry of 2 (the group is long and short)
        Pos(simA, mnq, 2);
        Manual(simA, mnq, OrderAction.Sell, OrderType.Limit, 2, "", "typed 1");
        Manual(simA, mnq, OrderAction.Sell, OrderType.Limit, 2, "", "typed 2");
        string gj = ChartBridgeGroups.GroupsJson();
        Check(gj.Contains("\"side\":\"mixed\"") && gj.Contains("{\"account\":\"SIM-A\",\"root\":\"MNQ\",\"side\":\"short\",\"what\":\"entry\",\"qty\":2}"), "review item 5: opposite orders summed: past the position they are an entry (mixed): " + gj);
        Flat();
        Pos(simA, mnq, 2);
        Manual(simA, mnq, OrderAction.Sell, OrderType.Limit, 1, "", "typed 1");
        Manual(simA, mnq, OrderAction.Sell, OrderType.Limit, 2, "", "typed 2");
        gj = ChartBridgeGroups.GroupsJson();
        Check(gj.Contains("\"side\":\"short\",\"what\":\"entry\",\"qty\":1}"), "review item 5: 1 + 2 sells on a long 2: 1 contract past it counts");
        Flat();
        // item 2: an unreadable groups.txt refuses entries but never an exit
        string file = Path.Combine(folder, "groups.txt"), was = File.ReadAllText(file);
        Corrupt(file, "broken\n");
        ChartBridgeAccounts.StartNow(ChartBridgeTime.NowUtcMs());
        foreach (Account a in Account.All) ChartBridgeAccounts.SeenConnected(a);
        Pos(simD, mnq, 1);
        int d0 = Submits(simD);
        Clear(); O(Order("SIM-D", "MNQ", "\"side\":\"sell\",\"kind\":\"market\",\"qty\":1"));
        Check(Submits(simD) == d0 + 1 && Rejection() == "", "review item 2: groups.txt unreadable: the sell of SIM-D's long 1 (an exit) goes");
        Clear(); O(Order("SIM-D", "MNQ", "\"side\":\"buy\",\"kind\":\"market\",\"qty\":1"));
        Check(Submits(simD) == d0 + 2 && Rejection() == "" && ChartBridgeGroups.EntryCheck("bot", simD, "MNQ", true, 1, true, false) == ChartBridgeGroups.ReadFailedText + ChartBridgeGroups.MachinesWaitText,
              "review item 2 (0.6.6, Anthony's ruling: his single orders go): his entry goes; the bot's is still refused: " + Rejection());
        File.WriteAllText(file, was);
        ChartBridgeAccounts.StartNow(ChartBridgeTime.NowUtcMs());
        foreach (Account a in Account.All) ChartBridgeAccounts.SeenConnected(a);
        Flat();
        // item 6: a late first reading (10:00 ET) never raises the end-of-day high; item 3: a late day start takes the smaller P&L
        Clear(); G("accountGroup", Join("SIM-B", "\"g1\"", "50000"));
        Money(simB, 52000, 0, -400);
        ClockEt(2026, 10, 16, 10, 0); Tick();
        Check(MarksText().Contains("mark\tSIM-B\t50000\t"), "review item 6: a first reading at 10:00 ET (52000) does not raise the end-of-day high (50000): " + MarksText().Replace("\t", "<TAB>"));
        Money(simB, 51900, -50, -400);
        string st = State("SIM-B");
        Check(st.Contains("\"pnlToday\":-450,\"realizedToday\":-400,") && st.Contains("\"realizedToday\":\"ninjatrader\"") && st.Contains("\"pnlToday\":\"ninjatrader\""),
              "review item 3: a day start read mid-session: the smaller of the computed (-100) and NinjaTrader's (-400): " + st);
        ChartBridgeGroups.Numbers pn = ChartBridgeGroups.Read("SIM-B", simB, false);
        Check(pn.Realized == -400 && pn.ProfitPnl == -150 && pn.ProfitWhy == null,
              "0.6.19 (the review of 88, F6): for a PROFIT stop the larger of the two (-100), plus open (-50): " + pn.ProfitPnl + "; the loss side keeps the smaller: " + pn.Realized);
        Check(st.Contains("\"pnlToday\":-450,") && st.Contains("\"profitToday\":-150,\"profitWhy\":null"),
              "0.6.21: accountState carries the profit side (-150) beside the loss side (-450), never the same number after a late start: " + st);
        simB.Items[AccountItem.RealizedProfitLoss] = double.NaN;
        pn = ChartBridgeGroups.Read("SIM-B", simB, false);
        Check(!pn.ProfitPnl.HasValue && (pn.ProfitWhy ?? "").Contains("started mid-session"), "F6: no NinjaTrader realized after a late start: the profit side is not known, with why: " + pn.ProfitWhy);
        st = State("SIM-B");
        Check(st.Contains("\"pnlToday\":null") && st.Contains("\"roomDaily\":null") && st.Contains("started mid-session"), "review item 3: no NinjaTrader realized to compare: today's P&L and the daily room null, with why: " + st);
        simB.Items[AccountItem.RealizedProfitLoss] = 0;
        // D2 (the review of 88's second look): 18:00:00, before the tick rolls the day start: NinjaTrader's realized may still be
        // yesterday's, so the profit side is not known (and never latched); the loss side reads as before
        simB.Items[AccountItem.RealizedProfitLoss] = 700;
        ClockEt(2026, 10, 16, 18, 0);
        pn = ChartBridgeGroups.Read("SIM-B", simB, false);
        Check(!pn.ProfitPnl.HasValue && pn.ProfitWhy == ChartBridgeGroups.Numbers.RollPendingWhy && pn.Realized == 700,
              "D2: in the second after 18:00 before the day start rolls: no profit figure (" + pn.ProfitWhy + "); the loss side as before: " + pn.Realized);
        simB.Items[AccountItem.RealizedProfitLoss] = 0;
        ClockEt(2026, 10, 16, 18, 1); Money(simB, 52000, 0, 0); Tick();
        Money(simB, 51900, 0, -999);
        st = State("SIM-B");
        Check(st.Contains("\"realizedToday\":-100,") && st.Contains("\"realizedToday\":\"computed\"") && MarksText().Contains("mark\tSIM-B\t52000\t"), "review items 3 and 6: read at 18:01 ET: on time, the computed P&L, and the close raises the end-of-day high: " + st);
        ClockEt(2026, 10, 14, 10, 0);
        Flat();
    }

    // ------------------------------------------------------------ Q-EXIT (b) (Anthony 2026-10-15): exits left behind are cancelled when flat
    static bool Cancelled(Account a, Order o) { return a.Calls.Contains("cancel " + o.Name); }
    static void LeftoverExits()
    {
        Flat(); Tick();   // the first pass since the start ran with nothing to look at
        Check(ChartBridgeGroups.GroupOf("SIM-A") == "g1" && ChartBridgeGroups.GroupOf("SIM-C") == "g1", "Q-EXIT: SIM-A and SIM-C in Review (No hedging on)");
        // the reviewer's repro: long 2, a lone stop leg 2, a resting Sell Lmt 2 accepted; the stop fills
        Pos(simA, mnq, 2); Pos(simC, mnq, 1);
        Order leg = Manual(simA, mnq, OrderAction.Sell, OrderType.StopMarket, 2, "", "CB#1a2b3c4d stop f2 q2 p24980");
        int a0 = Submits(simA);
        Clear(); O(Order("SIM-A", "MNQ", "\"side\":\"sell\",\"kind\":\"limit\",\"qty\":2,\"price\":25010"));
        Order lim = simA.Orders.Last();
        Check(Submits(simA) == a0 + 1 && Rejection() == "", "Q-EXIT: the resting Sell Lmt 2 beside the stop is accepted (exits are never blocked)");
        Tick();
        Check(!Cancelled(simA, lim), "Q-EXIT: while SIM-A is long, nothing is cancelled");
        leg.OrderState = OrderState.Filled; Pos(simA, mnq, 0);
        Clear(); Tick();
        Check(Cancelled(simA, lim) && !Cancelled(simA, leg) && Any("SIM-A went flat on MNQ: cancelled the sell limit 2 left from the long, so it cannot open a short"), "Q-EXIT: the stop fills, SIM-A is flat: the sell limit 2 left behind is cancelled, the pages told");
        Clear(); Tick();
        Check(!Any("went flat"), "Q-EXIT: once");
        // an exit typed into NinjaTrader, likewise
        Flat(); Pos(simA, mnq, 2); Pos(simC, mnq, 1);
        Order typed = Manual(simA, mnq, OrderAction.Sell, OrderType.Limit, 2, "", "typed exit");
        Tick();
        Pos(simA, mnq, 0); Clear(); Tick();
        Check(Cancelled(simA, typed) && Any("cancelled the sell limit 2 left from the long"), "Q-EXIT: a limit exit typed into NinjaTrader, left after flat: cancelled");
        // partial fills: a part filled while the position is still held stays; the rest goes once flat
        Flat(); Pos(simA, mnq, 2); Pos(simC, mnq, 1);
        Order part = Manual(simA, mnq, OrderAction.Sell, OrderType.Limit, 2, "", "typed part");
        Tick();
        part.Filled = 1; part.OrderState = OrderState.PartFilled; Pos(simA, mnq, 1); Tick();
        Check(!Cancelled(simA, part), "Q-EXIT: part filled, SIM-A still long 1: nothing cancelled");
        Pos(simA, mnq, 0); Clear(); Tick();
        Check(Cancelled(simA, part) && Any("cancelled the sell limit 1 left from the long"), "Q-EXIT: flat by its stop: the rest (1) is cancelled");
        // an entry placed on a flat account afterwards is not this rule's: the group check judges it
        Flat(); Pos(simC, mnq, 1); Tick();
        Order later = Manual(simA, mnq, OrderAction.Sell, OrderType.Limit, 1, "", "typed later");
        Clear(); Tick();
        Check(!Cancelled(simA, later) && ChartBridgeGroups.GroupsJson().Contains("\"side\":\"mixed\""), "Q-EXIT: a sell limit placed on the flat account later is not cancelled by this (the group shows mixed)");
        Clear(); O(Order("SIM-A", "MNQ", "\"side\":\"sell\",\"kind\":\"limit\",\"qty\":1,\"price\":25010"));
        Check(Rejection().Contains("Group Review is long and short"), "Q-EXIT: a new sell entry on the flat account is judged by the group check");
        // an account in no group, and No hedging off: untouched
        Flat(); Pos(simD, mnq, 2);
        Order nog = Manual(simD, mnq, OrderAction.Sell, OrderType.Limit, 2, "", "typed d");
        Tick(); Pos(simD, mnq, 0); Tick();
        Check(!Cancelled(simD, nog), "Q-EXIT: an account in no group: untouched");
        Flat();   // 0.6.7: no hedging is always on (the "No hedging off: untouched" case is gone with the switch)
        // after a start: an order on a flat account against its group's side is cancelled once, the same way
        Flat(); Pos(simC, mnq, 1);
        Order before = Manual(simA, mnq, OrderAction.Sell, OrderType.Limit, 1, "", "typed before");
        ChartBridgeAccounts.StartNow(ChartBridgeTime.NowUtcMs());
        foreach (Account a in Account.All) ChartBridgeAccounts.SeenConnected(a);
        Clear(); Tick();
        Check(Cancelled(simA, before) && Any("SIM-A is flat on MNQ: cancelled the sell limit 1 left from before ChartBridge started (Review is long), so it cannot open a short"), "Q-EXIT: after a start, the leftover against the group's side: cancelled once, with the note");
        Order after = Manual(simA, mnq, OrderAction.Sell, OrderType.Limit, 1, "", "typed after");
        Clear(); Tick();
        Check(!Cancelled(simA, after), "Q-EXIT: only on the first look after the start");
        Flat();
        // re-review 2, item 1: a typed OCO pair (sell stop 2 and sell limit 2, not ChartBridge's) left after flat: counted once, cancelled
        Pos(simA, mnq, 2); Pos(simC, mnq, 1);
        Order ocoStop = Manual(simA, mnq, OrderAction.Sell, OrderType.StopMarket, 2, "pair1", "typed oco stop");
        Order ocoLim = Manual(simA, mnq, OrderAction.Sell, OrderType.Limit, 2, "pair1", "typed oco limit");
        Tick();
        Check(ChartBridgeGroups.GroupsJson().Contains("\"side\":\"long\""), "re-review 2: while SIM-A is long, its OCO pair is protective (not counted)");
        Pos(simA, mnq, 0);
        string gj2 = ChartBridgeGroups.GroupsJson();
        Check(gj2.Contains("\"side\":\"mixed\"") && gj2.Contains("{\"account\":\"SIM-A\",\"root\":\"MNQ\",\"side\":\"short\",\"what\":\"entry\",\"qty\":2}") && !gj2.Contains("\"qty\":4"), "re-review 2: flat: the OCO pair counts once, at its largest (a sell entry of 2): " + gj2);
        Clear(); Tick();
        Check(Cancelled(simA, ocoStop) && Cancelled(simA, ocoLim), "re-review 2: and both legs of the typed OCO pair are cancelled");
        Flat();
        // item 2: a position update to flat runs the pass at once (no 1 s check)
        ChartBridgeGroups.LeftoversInline = true;
        try
        {
            Pos(simA, mnq, 2); Pos(simC, mnq, 1);
            Order ev = Manual(simA, mnq, OrderAction.Sell, OrderType.Limit, 2, "", "typed ev");
            Tick();
            Pos(simA, mnq, 0);
            ChartBridgeOrders.OnPositionUpdate(simA, new PositionEventArgs { Position = new Position { Instrument = mnq }, MarketPosition = MarketPosition.Flat, Quantity = 0, AveragePrice = 0 });
            Check(Cancelled(simA, ev), "re-review 2: the position update to flat cancels it at once");
        }
        finally { ChartBridgeGroups.LeftoversInline = false; }
        Flat();
        // item 4: a marked exit that became an add to a short is named from the short just closed and its own side
        Pos(simA, mnq, 2); Pos(simC, mnq, 1);
        Order flip = Manual(simA, mnq, OrderAction.Sell, OrderType.Limit, 1, "", "typed flip");
        Tick();
        Pos(simA, mnq, -1); Tick();
        Pos(simA, mnq, 0); Clear(); Tick();
        Check(Cancelled(simA, flip) && Any("SIM-A went flat on MNQ: cancelled the sell limit 1 left from the short, so it cannot open a short"), "re-review 2: the note names the short just closed and the order's own side");
        Flat();
        // re-review 3: a resting reversal typed into NinjaTrader that fills through flat keeps its rest when alone
        Pos(simA, mnq, 2);
        Order rev = Manual(simA, mnq, OrderAction.Sell, OrderType.Limit, 4, "", "typed reversal");
        Tick();
        rev.Filled = 2; rev.OrderState = OrderState.PartFilled; Pos(simA, mnq, 0);
        Clear(); Tick();
        Check(!Cancelled(simA, rev), "re-review 3: SIM-A the only holder: the reversal's rest (2) is not cut at flat");
        Flat();
        Pos(simA, mnq, 2); Pos(simC, mnq, 1);
        Order rev2 = Manual(simA, mnq, OrderAction.Sell, OrderType.Limit, 4, "", "typed reversal 2");
        Tick();
        rev2.Filled = 2; rev2.OrderState = OrderState.PartFilled; Pos(simA, mnq, 0);
        Clear(); Tick();
        Check(Cancelled(simA, rev2) && Any("SIM-A went through flat on MNQ: cancelled the rest of the sell limit 2 (Review is long), so it cannot open a short"), "re-review 3: with SIM-C long 1 the reversal's rest would hedge: cancelled, with the note");
        Flat();
        // re-review 3: the settle: flat but not yet steady, nothing is cancelled
        ChartBridgeGroups.LeftSettleMs = 150;
        try
        {
            Pos(simA, mnq, 2); Pos(simC, mnq, 1);
            Order zero = Manual(simA, mnq, OrderAction.Sell, OrderType.StopMarket, 2, "", "typed stop below");
            Order st = Manual(simA, mnq, OrderAction.Sell, OrderType.Limit, 4, "", "typed settle");
            ClockEt(2026, 10, 14, 10, 0); Tick();
            st.Filled = 2; st.OrderState = OrderState.PartFilled; Pos(simA, mnq, 0); Tick();
            Check(Cancelled(simA, zero), "re-review 4: a leftover with no fill of its own is cancelled at once, no settle");
            Check(!Cancelled(simA, st), "re-review 3: a reversal's rest waits for the settle (150 ms): nothing cancelled yet");
            DateTime steadyAt = ChartBridgeGroups.ClockUtc().AddMilliseconds(400);
            ChartBridgeGroups.ClockUtc = () => steadyAt;
            Tick();
            Check(Cancelled(simA, st), "re-review 3: flat and steady, SIM-C long: the reversal's rest is cancelled");
        }
        finally { ChartBridgeGroups.LeftSettleMs = 0; ClockEt(2026, 10, 14, 10, 0); }
        Flat();
        // item 3: after a start, an account not connected at the first pass is looked at once it connects
        Pos(simC, mnq, 1);
        Order late = Manual(simA, mnq, OrderAction.Sell, OrderType.Limit, 1, "", "typed late");
        simA.Connection.Status = ConnectionStatus.Disconnected;
        ChartBridgeAccounts.StartNow(ChartBridgeTime.NowUtcMs());
        foreach (Account a in Account.All) ChartBridgeAccounts.SeenConnected(a);
        Tick();
        Check(!Cancelled(simA, late), "re-review 2: SIM-A not connected at the first pass: nothing yet");
        simA.Connection.Status = ConnectionStatus.Connected;
        Clear(); Tick();
        Check(Cancelled(simA, late) && Any("left from before ChartBridge started"), "re-review 2: once it connects, its after-start look runs");
        Flat();
    }

    // ------------------------------------------------------------ CON (a) (Anthony 2026-10-15): the consistency percent, informational
    static void Consistency()
    {
        Clear(); G("groupSave", Save(",\"group\":\"g1\"", "Review", "true", "0", "2000", "eod", "0", "50000", "0").Replace("}", ",\"consistency\":101}"));
        Check(Rejection().Contains("consistency must be a percent from 0 (none) to 100"), "CON: 101 percent refused");
        Clear(); G("groupSave", Save(",\"group\":\"g1\"", "Review", "true", "0", "2000", "eod", "0", "50000", "0").Replace("}", ",\"consistency\":40}"));
        Check(Rejection() == "" && FileText().Contains("group\tg1\tReview\ton\t-\t2000\teod\t-\t50000\t-\t40\t-\t-\n"), "CON: saved as the 11th field: " + FileText().Replace("\t", "<TAB>"));
        Check(Last("groups").Contains("\"lockAt\":null,\"consistency\":40,"), "CON: in the groups message");
        Check(State("SIM-A").Contains("\"lockAt\":0,\"consistency\":40,\"maxMinis\":0,\"maxMicros\":0}"), "CON: in accountState.rules (0 none): " + State("SIM-A"));
        G("accountLimits", "{\"type\":\"accountLimits\",\"cid\":\"l\",\"account\":\"SIM-D\",\"floor\":45000,\"dailyLoss\":0}");
        Check(State("SIM-D").Contains("\"rules\":{\"floor\":45000,\"dailyLoss\":0}") && !State("SIM-D").Contains("consistency"), "CON: personal rules never have it: " + State("SIM-D"));
        // a 0.5.8 group line written before consistency (10 fields) reads as none
        string p = Path.Combine(folder, "groups.txt");
        File.WriteAllText(p, ChartBridgeGroups.Header + "\n#\ngroup\tg1\tOld\ton\t-\t2000\teod\t-\t50000\t-\nmember\tSIM-A\tg1\n");
        ChartBridgeAccounts.StartNow(ChartBridgeTime.NowUtcMs());
        Check(ChartBridgeGroups.GroupsJson().Contains("\"name\":\"Old\"") && ChartBridgeGroups.GroupsJson().Contains("\"consistency\":null"), "CON: a group line with 10 fields reads, consistency none");
        Clear(); G("groupSave", Save(",\"group\":\"g1\"", "Old", "true", "0", "2000", "eod", "0", "50000", "0"));
        Check(FileText().Contains("group\tg1\tOld\ton\t-\t2000\teod\t-\t50000\t-\t-\t-\t-\n"), "CON: groupSave without it: none (0.6.1: then type and hero, not set and none)");
    }

    // ------------------------------------------------------------ 0.6.1 (SPEC CE-1, Anthony 2026-10-15): a group's Type and default hero
    // Shown on the page only: ChartBridge checks the shapes (eval, funded or -; a build name of 1 to 64 safe characters or -) and
    // saves them as the 12th and 13th fields; it never knows which hero trades a group. Absent in a groupSave: kept as they are.
    static void TypeAndHero()
    {
        string p = Path.Combine(folder, "groups.txt");
        File.WriteAllText(p, ChartBridgeGroups.Header + "\n#\ngroup\tg1\tLucid\ton\t1000\t2000\teod\t3000\t50000\t-\t-\nmember\tSIM-A\tg1\n");   // 11 fields: written by 0.6.0
        ChartBridgeAccounts.StartNow(ChartBridgeTime.NowUtcMs());
        string j0 = ChartBridgeGroups.GroupsJson();
        Check(j0.Contains("\"consistency\":null,\"accountType\":null,\"hero\":null,\"members\":[\"SIM-A\"]"), "TH: a 0.6.0 line (11 fields) reads as type not set and no hero: " + j0);
        string save = Save(",\"group\":\"g1\"", "Lucid", "true", "1000", "2000", "eod", "3000", "50000", "0");
        Clear(); G("groupSave", save.Replace("}", ",\"accountType\":\"funded\",\"hero\":\"sample-build-1\"}"));
        Check(Rejection() == "" && FileText().Contains("group\tg1\tLucid\ton\t1000\t2000\teod\t3000\t50000\t-\t-\tfunded\tsample-build-1\n"), "TH: saved as the 12th and 13th fields: " + FileText().Replace("\t", "<TAB>"));
        Check(Last("groups").Contains("\"consistency\":null,\"accountType\":\"funded\",\"hero\":\"sample-build-1\",\"members\":[\"SIM-A\"]"), "TH: in the groups message: " + Last("groups"));
        Check(Logged("type funded, hero sample-build-1"), "TH: the Output window says them");
        ChartBridgeAccounts.StartNow(ChartBridgeTime.NowUtcMs());
        Check(ChartBridgeGroups.GroupsJson().Contains("\"accountType\":\"funded\",\"hero\":\"sample-build-1\""), "TH: round trip: read back after a start");
        Clear(); G("groupSave", save);
        Check(Rejection() == "" && FileText().Contains("\t-\t-\tfunded\tsample-build-1\n"), "TH: a save without them (an older page's, the No hedging switch) keeps them");
        Clear(); G("groupSave", save.Replace("}", ",\"accountType\":\"eval\"}"));
        Check(Rejection() == "" && FileText().Contains("\teval\tsample-build-1\n"), "TH: the type alone changes, the hero stays");
        string[][] bad = {
            new[] { ",\"accountType\":\"evals\"", "accountType must be eval, funded, live or - (not set)" },
            new[] { ",\"accountType\":1", "accountType must be eval, funded, live or - (not set)" },
            new[] { ",\"accountType\":null", "accountType must be eval, funded, live or - (not set)" },
            new[] { ",\"hero\":\"\"", "hero must be a build name" },
            new[] { ",\"hero\":\"two words\"", "hero must be a build name" },
            new[] { ",\"hero\":\"-lead\"", "hero must be a build name" },
            new[] { ",\"hero\":\"" + new string('a', 65) + "\"", "hero must be a build name" },
            new[] { ",\"hero\":\"a/b\"", "hero must be a build name" },
            new[] { ",\"hero\":7", "hero must be a build name" },
        };
        string before = FileText();
        foreach (string[] x in bad)
        {
            Clear(); G("groupSave", save.Replace("}", x[0] + "}"));
            Check(Rejection().Contains(x[1]) && Rejection().Contains("\"cid\":\"s\"") && FileText() == before, "TH: refused (" + x[0].Substring(1) + "): " + x[1] + ", nothing saved");
        }
        Clear(); G("groupSave", save.Replace("}", ",\"hero\":\"" + new string('b', 64) + "\"}"));
        Check(Rejection() == "" && FileText().Contains("\t" + new string('b', 64) + "\n"), "TH: a build name of 64 characters is taken");
        Clear(); G("groupSave", save.Replace("}", ",\"accountType\":\"-\",\"hero\":\"-\"}"));
        Check(Rejection() == "" && FileText().Contains("\t50000\t-\t-\t-\t-\n") && Last("groups").Contains("\"accountType\":null,\"hero\":null"), "TH: - and - clear them: not set and none");
        Clear(); G("groupSave", Save("", "Apex", "true", "0", "2500", "static", "0", "50000", "0").Replace("}", ",\"accountType\":\"eval\",\"hero\":\"sample.build_2\"}"));
        Check(Rejection() == "" && FileText().Contains("group\tg2\tApex\ton\t-\t2500\tstatic\t-\t50000\t-\t-\teval\tsample.build_2\n"), "TH: a new group with both: " + FileText().Replace("\t", "<TAB>"));
        Clear(); G("groupSave", Save("", "Topstep", "true", "0", "2000", "eod", "0", "50000", "0"));
        Check(Rejection() == "" && FileText().Contains("group\tg3\tTopstep\ton\t-\t2000\teod\t-\t50000\t-\t-\t-\t-\n"), "TH: a new group without them: not set and none");
        // a later ChartBridge's fields after the risk percent (0.6.5: the 14th field) are kept as read
        File.WriteAllText(p, ChartBridgeGroups.Header + "\n#\ngroup\tg1\tLucid\ton\t1000\t2000\teod\t3000\t50000\t-\t-\tfunded\tsample-build-1\t-\tlater\tmore\nmember\tSIM-A\tg1\n");
        ChartBridgeAccounts.StartNow(ChartBridgeTime.NowUtcMs());
        Clear(); G("groupSave", save);
        Check(Rejection() == "" && FileText().Contains("\tfunded\tsample-build-1\t-\tlater\tmore\n"), "TH: fields after the risk percent (a later ChartBridge's) are kept: " + FileText().Replace("\t", "<TAB>"));
        // a type or hero ChartBridge cannot read makes the file unreadable (never rewritten), as every other field
        foreach (string broken in new[] { "\tfunded\tsample-build-1", "\tpersonal\t-", "\teval\ttwo words" })   // 0.8.0: live is a Type now; personal is not
        {
            string text = ChartBridgeGroups.Header + "\n#\ngroup\tg1\tLucid\ton\t1000\t2000\teod\t3000\t50000\t-\t-" + (broken == "\tfunded\tsample-build-1" ? "\tfunded\tsample build" : broken) + "\n";
            Corrupt(p, text);
            Clear(); ChartBridgeAccounts.StartNow(ChartBridgeTime.NowUtcMs());
            Check(ChartBridgeGroups.GroupsJson().Contains("\"list\":[],\"error\":\"groups.txt could not be read") && ChartBridgeGroups.GroupsJson().Contains("is not a group line ("), "TH: a bad type or hero (" + text.Split('\n')[2].Replace("\t", " ") + "): unreadable, with why: " + ChartBridgeGroups.GroupsJson());
            Clear(); G("groupSave", save);
            Check(File.ReadAllText(p) == text, "TH: unreadable: never rewritten");
        }
        File.WriteAllText(p, ChartBridgeGroups.Header + "\n#\ngroup\tg1\tLucid\ton\t1000\t2000\teod\t3000\t50000\t-\t-\tfunded\tsample-build-1\nmember\tSIM-A\tg1\n");
        ChartBridgeAccounts.StartNow(ChartBridgeTime.NowUtcMs());
        Flat();
        Check(ChartBridgeGroups.EntryCheck("page", simA, "MNQ", true, 1, true, false) == null && ChartBridgeGroups.GroupOf("SIM-A") == "g1", "TH: a type and a hero change nothing in the order path (an entry on a member passes as before)");
    }

    // ------------------------------------------------------------ an unreadable groups.txt: every entry refused, never rewritten
    static void Unreadable()
    {
        string p = Path.Combine(folder, "groups.txt"), was = File.ReadAllText(p);
        string[] broken = { "no header\n", ChartBridgeGroups.Header + "\n#\nmember\tSIM-A\tg5\n", ChartBridgeGroups.Header + "\n#\ngroup\tg1\tA\ton\t-\t2000\teod\t-\t50000\t-\ngroup\tg1\tB\ton\t-\t2000\teod\t-\t50000\t-\n", ChartBridgeGroups.Header + "\n#\nhero\tg1\n" };
        foreach (string text in broken)
        {
            Corrupt(p, text);
            Clear();
            ChartBridgeAccounts.StartNow(ChartBridgeTime.NowUtcMs());
            foreach (Account a in Account.All) ChartBridgeAccounts.SeenConnected(a);
            Check(Any(ChartBridgeGroups.ReadFailedText), "unreadable (" + text.Split('\n').Last(l => l.Length > 0).Replace("\t", " ") + "): the pages get the alarm");
            int d = Submits(simD);
            Clear(); O(Order("SIM-D", "MNQ", "\"side\":\"buy\",\"kind\":\"market\",\"qty\":1"));
            Check(Submits(simD) == d + 1 && Rejection() == "", "unreadable (0.6.6, Anthony's ruling: \"My single orders go\"): his single-account entry goes: " + Rejection());
            Check(ChartBridgeGroups.EntryCheck("bot", simD, "MNQ", true, 1, true, false) == ChartBridgeGroups.ReadFailedText + ChartBridgeGroups.MachinesWaitText && ChartBridgeGroups.EntryCheck("agent:x", simD, "MNQ", true, 1, true, false) == ChartBridgeGroups.ReadFailedText + ChartBridgeGroups.MachinesWaitText &&
                  ChartBridgeGroups.EntryCheck("copier", simD, "MNQ", true, 1, true, false) == ChartBridgeGroups.ReadFailedText + ChartBridgeGroups.MachinesWaitText, "unreadable, no clean copy (Anthony 2026-10-21: nothing to run on): the bot's, an agent's and the copier's entries wait");
            Clear(); GP("groupPreview", "{\"type\":\"groupPreview\",\"cid\":\"ge\",\"group\":\"g1\",\"root\":\"NQ\",\"side\":\"buy\",\"kind\":\"market\",\"bracket\":{\"stop\":20,\"target\":40}}");
            Check(Rejection().Contains(ChartBridgeGroups.ReadFailedText), "unreadable: a group entry is refused, with why: " + Rejection());
            Flat();
            Clear(); G("groupSave", Save("", "New", "true", "0", "2000", "eod", "0", "50000", "0"));
            Check(Rejection().Contains("groups.txt could not be read") && File.ReadAllText(p) == text, "unreadable: changes refused, the file never rewritten");
            Check(ChartBridgeGroups.GroupsJson().Contains("\"list\":[],\"error\":\"groups.txt could not be read"), "the groups message says why");
            Pos(simD, mnq, 1);
            Clear(); ChartBridgeOrders.OnMessage(page, "flatten", "{\"type\":\"flatten\",\"cid\":\"f\",\"account\":\"SIM-D\",\"root\":\"MNQ\"}");
            Check(Rejection() == "" && simD.Calls.Any(x => x.StartsWith("flatten MNQ")), "unreadable: Flatten still works");
            Flat();
        }
        File.WriteAllText(p, was);
        ChartBridgeAccounts.ReadFault = f => f == "groups.txt" ? "locked by another program" : null;
        ChartBridgeAccounts.StartNow(ChartBridgeTime.NowUtcMs());
        Check(ChartBridgeGroups.EntryCheck("bot", simD, "MNQ", true, 1, true, false) == ChartBridgeGroups.ReadFailedText + ChartBridgeGroups.MachinesWaitText && ChartBridgeGroups.EntryCheck("page", simD, "MNQ", true, 1, true, false) == null, "a file that cannot be opened (three tries): the machines' entries refused, his single orders go");
        ChartBridgeAccounts.ReadFault = null;
        LastGoodCopy(p, was);
        ChartBridgeAccounts.StartNow(ChartBridgeTime.NowUtcMs());
        Check(ChartBridgeGroups.EntryCheck("page", simD, "MNQ", true, 1, true, false) == null && ChartBridgeGroups.GroupOf("SIM-B") == null && FileText() == was, "readable again after a start: as saved");
        Gone(p); Gone(Path.Combine(folder, "account-marks.txt"));
        Gone(Path.Combine(folder, "lane-hand.txt"));   // 0.6.23: the hand removals made earlier in this harness
        ChartBridgeGroups.LaneForget();
        ChartBridgeAccounts.StartNow(ChartBridgeTime.NowUtcMs());
        Check(ChartBridgeGroups.GroupsJson().StartsWith("{\"type\":\"groups\",\"list\":[],\"error\":null,\"laneRule\":{", StringComparison.Ordinal) && ChartBridgeGroups.GroupsJson().Contains(",\"handOut\":[],\"outside\":null},\"firmGuard\":{"), "both files gone: no groups (0.5.7's behaviour)");
    }

    // Anthony's ruling of 2026-10-21: an unreadable groups.txt never blocks the bot, the agents or the copier. They run on the last
    // groups that read cleanly (groups.txt.bak, or the copy beside a missing file); his single orders go; group entries from the page
    // and every change stay refused, the file is never rewritten, and the pages get the alarm (a banner with a sound on the page).
    static void LastGoodCopy(string p, string was)
    {
        string good = ChartBridgeGroups.Header + "\n#\ngroup\tg1\tLucid\ton\t1000\t2000\teod\t3000\t50000\t-\t-\t-\t-\nmember\tSIM-A\tg1\nmember\tSIM-B\tg1\n";
        // the copy is written after every clean read and every save, and is exactly the file
        File.WriteAllText(p, good); File.Delete(p + ".good");
        Clear(); ChartBridgeAccounts.StartNow(ChartBridgeTime.NowUtcMs());
        Check(File.Exists(p + ".good") && File.ReadAllText(p + ".good") == ChartBridgeGroups.SealGood(good) && ChartBridgeGroups.SealGood(good).EndsWith("# end 5\n"),
              "2026-10-21 (review of b4bc612): a clean read writes groups.txt.good, the file as read and its end line (the second review, D)");
        Clear(); G("groupSave", Save("", "New", "true", "0", "2000", "eod", "0", "50000", "0"));
        Check(Rejection() == "" && File.ReadAllText(p + ".good") == ChartBridgeGroups.SealGood(File.ReadAllText(p)) && File.ReadAllText(p + ".good").Contains("\tNew\t"), "2026-10-21: a save writes groups.txt.good too (the latest save, never one change behind)");
        // the second review of 4406fcb (D): a cut copy (its end line missing, or a line short) is no clean copy: the machines wait
        foreach (string cut in new[] { good, ChartBridgeGroups.SealGood(good).Replace("member\tSIM-B\tg1\n", ""), ChartBridgeGroups.SealGood(good).Replace("# end 5", "# end 9") })
        {
            Corrupt(p, "no header\n");
            File.WriteAllText(p + ".good", cut);
            Clear(); ChartBridgeAccounts.StartNow(ChartBridgeTime.NowUtcMs());
            Check(ChartBridgeGroups.Unreadable() && ChartBridgeGroups.EntryCheck("bot", simD, "MNQ", true, 1, true, false) == ChartBridgeGroups.ReadFailedText + ChartBridgeGroups.MachinesWaitText,
                  "2026-10-21 (second review, D): a groups.txt.good that is cut (" + cut.Split('\n').Length + " lines) is no clean copy: the machines wait");
        }
        // a .bak (the copy before the latest save) is never the machines' copy: with no .good they wait
        Corrupt(p, "no header\n");
        File.WriteAllText(p + ".bak", good);
        Clear(); ChartBridgeAccounts.StartNow(ChartBridgeTime.NowUtcMs());
        Check(ChartBridgeGroups.EntryCheck("bot", simD, "MNQ", true, 1, true, false) == ChartBridgeGroups.ReadFailedText + ChartBridgeGroups.MachinesWaitText && ChartBridgeGroups.Unreadable(),
              "2026-10-21 (review of b4bc612): only groups.txt.good is the machines' copy: a .bak alone, and they wait");
        foreach (bool missing in new[] { false, true })
        {
            Corrupt(p, "no header\n");
            File.WriteAllText(p + ".good", ChartBridgeGroups.SealGood(good));
            File.SetLastWriteTimeUtc(p + ".good", new DateTime(2026, 10, 21, 12, 14, 0, DateTimeKind.Utc));   // 08:14 ET
            if (missing) { File.WriteAllText(p + ".bak", good.Replace("SIM-B", "SIM-C")); File.Delete(p); }   // a cut-off save: the .bak beside is not the copy
            Clear(); ChartBridgeAccounts.StartNow(ChartBridgeTime.NowUtcMs());
            foreach (Account a in Account.All) ChartBridgeAccounts.SeenConnected(a);
            string tag = missing ? "groups.txt missing, a .bak beside it, a good .good" : "groups.txt unreadable, a good .good";
            string gj = ChartBridgeGroups.GroupsJson();
            Check(Any("groups.txt could not be read") && Any("the bot, the agents and the copier run on its last good copy (groups.txt.good, from the copy of 2026-10-21 08:14 ET)") &&
                  gj.Contains("from the copy of 2026-10-21 08:14 ET") && gj.Contains("\"name\":\"Lucid\""), "2026-10-21 (" + tag + "): the alarm says the machines run on the copy and of when; the groups message lists it: " + gj);
            Check(ChartBridgeGroups.EntryCheck("bot", simD, "MNQ", true, 1, true, false) == null && ChartBridgeGroups.EntryCheck("agent:x", simD, "MNQ", true, 1, true, false) == null &&
                  ChartBridgeGroups.EntryCheck("copier", simD, "MNQ", true, 1, true, false) == null && ChartBridgeGroups.EntryCheck("page", simD, "MNQ", true, 1, true, false) == null,
                  "2026-10-21 (" + tag + "): the bot's, an agent's and the copier's entries are not blocked; his single orders go");
            Check(!ChartBridgeGroups.Unreadable() && ChartBridgeGroups.FileUnreadable() && ChartBridgeGroups.GroupOf("SIM-B") == "g1" && ChartBridgeGroups.GroupOf("SIM-C") == null &&
                  string.Join(",", ChartBridgeGroups.MembersOf("g1") ?? new List<string>()) == "SIM-A,SIM-B", "2026-10-21 (" + tag + "): the agents see the copy's groups and seats (never the .bak's)");
            Check(Entry(AccountsNow(), "SIM-A").Contains("\"fromCopy\":\"from the copy of 2026-10-21 08:14 ET\""),
                  "2026-10-21 (review of b4bc612): floors and rooms worked out from the copy say so: " + Entry(AccountsNow(), "SIM-A"));
            Pos(simA, mnq, 1);
            string held = ChartBridgeGroups.EntryCheck("bot", simB, "MNQ", false, 1, true, false);
            Check(held != null && held.Contains("Group Lucid is long"), "2026-10-21 (" + tag + "): the copy's rules hold the machines (one direction): " + held);
            Flat();
            Clear(); GP("groupPreview", "{\"type\":\"groupPreview\",\"cid\":\"ge\",\"group\":\"g1\",\"root\":\"NQ\",\"side\":\"buy\",\"kind\":\"market\",\"bracket\":{\"stop\":20,\"target\":40}}");
            Check(Rejection().Contains(ChartBridgeGroups.ReadFailedText), "2026-10-21 (" + tag + "): his group entry from the page is still refused: " + Rejection());
            Clear(); G("groupSave", Save("", "New", "true", "0", "2000", "eod", "0", "50000", "0"));
            Check(Rejection().Contains("groups.txt could not be read") && (missing ? !File.Exists(p) : File.ReadAllText(p) == "no header\n") && File.ReadAllText(p + ".good") == ChartBridgeGroups.SealGood(good),
                  "2026-10-21 (" + tag + "): changes refused, neither groups.txt nor its copy rewritten");
            List<string> late = new List<string>();
            ChartBridgeClient lc = new ChartBridgeClient(null, 778) { Origin = "http://localhost:8765" };
            lc.Tap = x => { lock (late) late.Add(x); };
            ChartBridgeAccounts.SignedIn(lc);
            Check(late.Any(x => x.Contains("\"level\":\"error\"") && x.Contains("from the copy of 2026-10-21 08:14 ET")), "2026-10-21 (" + tag + "): a page that signs in gets the alarm (the page's banner and sound)");
        }
        Gone(p + ".bak"); File.Delete(p + ".good");
        File.WriteAllText(p, was);
    }

    // ------------------------------------------------------------ 0.6.2: accountState.accountType (the group's Type, for a hero on one account)
    static void AccountTypeInState()
    {
        Flat();
        Clear(); G("groupSave", Save("", "Type Group", "true", "1000", "2000", "eod", "0", "50000", "0"));
        Match gm = Regex.Match(FileText(), "group\t(g[0-9]+)\tType Group\t");
        Check(gm.Success, "AT: a made-up group");
        if (!gm.Success) return;
        string gid = gm.Groups[1].Value;
        try
        {
            Clear(); G("accountGroup", Join("SIM-D", "\"" + gid + "\"", "50000"));
            Check(Rejection() == "" && State("SIM-D").Contains("\"kind\":\"prop\",\"group\":\"Type Group\",\"groupId\":\"" + gid + "\",\"groupSide\":null,\"noHedge\":true,\"accountType\":null,\"rules\":{"),
                  "AT: a prop account whose group has no Type: accountType null: " + State("SIM-D"));
            Func<string, string> typed = t => Save(",\"group\":\"" + gid + "\"", "Type Group", "true", "1000", "2000", "eod", "0", "50000", "0").TrimEnd('}') + ",\"accountType\":\"" + t + "\"}";
            Clear(); G("groupSave", typed("eval"));
            Check(Rejection() == "" && State("SIM-D").Contains("\"noHedge\":true,\"accountType\":\"eval\",\"rules\":{"), "AT: a prop account in an eval group: accountType eval");
            Clear(); G("groupSave", typed("funded"));
            Check(State("SIM-D").Contains("\"accountType\":\"funded\""), "AT: funded");
            Clear(); G("groupSave", typed("-"));
            Check(State("SIM-D").Contains("\"noHedge\":true,\"accountType\":null,\"rules\":{"), "AT: the Type cleared: null");
            Clear(); G("accountGroup", Join("SIM-D", "null", null));
            Check(State("SIM-D").Contains("\"kind\":\"personal\",\"group\":null,\"groupId\":null,\"groupSide\":null,\"noHedge\":null,\"accountType\":null,"), "AT: a personal account: accountType null (always present)");
            Check(State(ChartBridgeBranches.None).Contains("\"noHedge\":null,\"accountType\":null,\"rules\":null"), "AT: None: accountType null");
        }
        finally { Clear(); G("groupDelete", "{\"type\":\"groupDelete\",\"cid\":\"d\",\"group\":\"" + gid + "\"}"); }
    }

    // ------------------------------------------------------------ 0.6.2: stand-downs and groups (agent-standdowns.txt)
    static void StandDowns()
    {
        string sd = Path.Combine(folder, "agent-standdowns.txt");
        Clear(); G("groupSave", Save("", "Stand Group", "true", "0", "2000", "eod", "0", "50000", "0"));
        Match gm = Regex.Match(FileText(), "group\t(g[0-9]+)\tStand Group\t");
        Check(gm.Success, "SD: a made-up group to stand a hero down on");
        if (!gm.Success) return;
        string gid = gm.Groups[1].Value;
        try
        {
            File.WriteAllText(sd, "# made-up\n# test\nstandDown\tsample-build-1\t" + gid + "\t1791467200000\tedge watch\tmade-up: below the exam mean\nstandDown\tsample-build-2\t" + gid + "\t1791467200001\tblow streak\tmade-up: three blows\n");
            ChartBridgeAgents.ReadConfig("agents", "sdx");
            ChartBridgeAgents.Start(false);
            Check(ChartBridgeAgents.StandDownsOf(null).Count == 2 && (ChartBridgeAgents.StandDownRefusal("sample-build-1", gid) ?? "").Contains("build sample-build-1 stands down on group Stand Group (edge watch: made-up: below the exam mean)") &&
                  ChartBridgeAgents.StandDownRefusal("sample-build-1", null) == null && ChartBridgeAgents.StandDownRefusal("sample-build-3", gid) == null, "SD: read at the start; only that build on that group is refused");
            int d = Submits(simD);
            Clear(); O(Order("SIM-D", "MNQ", "\"side\":\"buy\",\"kind\":\"market\",\"qty\":1"));
            Check(Submits(simD) == d + 1, "SD: a page order is never gated by a stand-down (agent entries only): " + Rejection());
            Flat();
            Clear(); G("groupDelete", "{\"type\":\"groupDelete\",\"cid\":\"d\",\"group\":\"" + gid + "\"}");
            Check(Rejection() == "" && ChartBridgeAgents.StandDownsOf(null).Count == 0 && !File.ReadAllText(sd).Contains("standDown\t") && Any("{\"type\":\"agentStandDowns\",\"list\":[],\"error\":null}"),
                  "SD: the group deleted: both its stand-downs dropped at once (memory, the file, the pages)");
            // unreadable: every agent entry refused (any group or none); the page's own orders and exits are not touched
            Corrupt(sd, "# made-up\n# test\nstandDown\tbad line\n");
            ChartBridgeAgents.Start(false);
            string why = ChartBridgeAgents.StandDownsBroken();
            Check(why != null && why.Contains("agent-standdowns.txt has a line ChartBridge does not understand: every new agent entry on an account in a prop group is refused") && ChartBridgeAgents.BrokenRefusal("SIM-D") == null,
                  "SD: unreadable: an account in no group is not refused by it (Anthony 2026-10-16): " + why);
            d = Submits(simD);
            Clear(); O(Order("SIM-D", "MNQ", "\"side\":\"buy\",\"kind\":\"market\",\"qty\":1"));
            Check(Submits(simD) == d + 1, "SD: unreadable: a page order still goes (the file gates agent entries only)");
            Flat();
            // 0.6.3 (review MED 3): with a good .bak it is still unreadable (never the copy on its own); the alarm says what the copy holds
            File.WriteAllText(sd + ".bak", "# made-up\n# test\nstandDown\tsample-build-1\t" + gid + "\t1791467200000\tedge watch\tmade-up: below the exam mean\n");
            ChartBridgeAgents.Start(false);
            why = ChartBridgeAgents.StandDownsBroken();
            Check(why != null && why.Contains("(its last good copy, agent-standdowns.txt.bak, holds 1 stand-down (build sample-build-1 on group ") && why.Contains("to use it, copy agent-standdowns.txt.bak over agent-standdowns.txt and restart ChartBridge)") &&
                  ChartBridgeAgents.StandDownsOf(null).Count == 0, "0.6.3 MED 3: agent-standdowns.txt unreadable with a good .bak: refused as unreadable, the alarm names the copy: " + why);
            try { Gone(sd + ".bak"); } catch (Exception) { }
        }
        finally
        {
            ChartBridgeAgents.Stop(); ChartBridgeAgents.ResetConfig();
            try { Gone(sd); } catch (Exception) { }
            Clear(); G("groupDelete", "{\"type\":\"groupDelete\",\"cid\":\"d\",\"group\":\"" + gid + "\"}");
        }
    }
    // ------------------------------------------------------------ 0.6.5 (Anthony 2026-10-19, PRIORITY): mixed accounts in one group
    static string JoinRules(string account, string group, string high, string rules) { return "{\"type\":\"accountGroup\",\"cid\":\"j\",\"account\":\"" + account + "\",\"group\":" + group + (high != null ? ",\"highClose\":" + high : "") + rules + "}"; }
    static string R(string size, string dl, string dd, string type, string lk, string tg, string extra) { return ",\"size\":" + size + ",\"dailyLoss\":" + dl + ",\"drawdown\":" + dd + ",\"drawdownType\":\"" + type + "\",\"lockAt\":" + lk + ",\"target\":" + tg + extra; }
    static string MR(string account, string rules) { return "{\"type\":\"memberRules\",\"cid\":\"r\",\"account\":\"" + account + "\"" + rules + "}"; }
    // ------------------------------------------------------------ 0.6.6 (Anthony 2026-10-20: "the floor and thus the % used for
    // certain accounts is still wrong, how do we square this, so it stops being an issue?"): an eval in no group, NinjaTrader's
    // broker figure trailing past the lock (the firm's minimum 50,100 against NinjaTrader's 50,226.75)
    static string FM(string account, string min) { return "{\"type\":\"firmMinimum\",\"cid\":\"f\",\"account\":\"" + account + "\",\"minBalance\":" + min + "}"; }
    static void FirmFloor()
    {
        Flat();
        ChartBridgeGroups.GapMs = 1e12;
        ClockEt(2026, 10, 20, 10, 0);
        string p = Path.Combine(folder, "groups.txt"), mp = Path.Combine(folder, "account-marks.txt");
        Gone(p); Gone(mp);
        Restart();
        Money(simD, 52112.25, 0, 0);
        simD.Items[AccountItem.TrailingMaxDrawdown] = 1885.5;
        string e = Entry(AccountsNow(), "SIM-D");
        Check(e.Contains("\"group\":null") && e.Contains("\"roomFloor\":1885.5,") && e.Contains("\"roomFloor\":\"ninjatrader\"") && e.Contains("\"roomFloorNt\":1885.5,"),
              "0.6.6: no rules at all: NinjaTrader's figure is all there is (src ninjatrader): " + e);
        Clear(); G("firmMinimum", FM("SIM-D", "50100"));
        Check(Rejection().Contains("SIM-D has no firm rules yet"), "0.6.6: firmMinimum before the account has rules: refused: " + Rejection());
        Clear(); G("memberRules", MR("SIM-D", R("50000", "1200", "2000", "eod", "50100", "3000", ",\"typeId\":\"lucidflex-50k-eval\"")));
        e = Entry(AccountsNow(), "SIM-D");
        Check(Rejection() == "" && ChartBridgeGroups.GroupOf("SIM-D") == null && FileText().Contains("rules\tSIM-D\t50000\t1200\t2000\teod\t50100\t3000"),
              "0.6.6: memberRules on an account in no group: saved as its own rules, still in no group: " + FileText().Replace("\t", "<TAB>"));
        Check(e.Contains("\"floor\":null,") && e.Contains("\"roomFloor\":1885.5,") && e.Contains("give the minimum balance from the firm's dashboard") && AccountsNow().Contains("\"lockAt\":50100,\"target\":3000,\"consistency\":null,\"maxMinis\":null,\"maxMicros\":null,\"typeId\":\"lucidflex-50k-eval\",\"own\":true}"),
              "0.6.6: rules but no high yet: no floor (asks for the firm's minimum), NinjaTrader's room meanwhile: " + e);
        foreach (string[] x in new[] { new[] { "47000", "below the starting floor (48000.00)" }, new[] { "50200", "above where the floor stops (50100.00)" }, new[] { "0", "minBalance must be more than 0" } })
        {
            Clear(); G("firmMinimum", FM("SIM-D", x[0]));
            Check(Rejection().Contains(x[1]), "0.6.6: firmMinimum " + x[0] + " refused (" + x[1] + "): " + Rejection());
        }
        Clear(); G("firmMinimum", FM("SIM-X", "50100"));
        Check(Rejection().Contains("no account SIM-X"), "0.6.6: firmMinimum for an unknown account: refused");
        Clear(); G("firmMinimum", FM("SIM-D", "50100"));
        e = Entry(AccountsNow(), "SIM-D");
        Check(Rejection() == "" && e.Contains("\"floor\":50100,\"roomFloor\":2012.25,") && e.Contains("\"roomFloorNt\":1885.5,") && e.Contains("\"roomFloor\":\"computed\""),
              "0.6.6: the firm's minimum 50100 (locked): floor 50100, room 2012.25 computed, NinjaTrader's 1885.50 only beside it: " + e);
        Check(MarksText().Contains("mark\tSIM-D\t52100\t52100\t"), "0.6.6: the firm's minimum seeds both highs at minimum + drawdown (52100): " + MarksText().Replace("\t", "<TAB>"));
        // a higher close never lifts a locked floor
        ClockEt(2026, 10, 20, 17, 10); Money(simD, 53000, 0, 0); ChartBridgeGroups.EodMark();
        ClockEt(2026, 10, 21, 10, 0); Tick();
        Check(Entry(AccountsNow(), "SIM-D").Contains("\"floor\":50100,"), "0.6.6: a higher close never lifts a locked floor");
        // still trailing: the firm's 49500 seeds the high at 51500; a close at 52000 then trails it to 50000
        Clear(); G("firmMinimum", FM("SIM-D", "49500"));
        Money(simD, 51000, 0, 0);
        Check(Entry(AccountsNow(), "SIM-D").Contains("\"floor\":49500,\"roomFloor\":1500,"), "0.6.6: a trailing floor from the firm's minimum: 49500, room 1500");
        ClockEt(2026, 10, 21, 17, 10); Money(simD, 52000, 0, 0); ChartBridgeGroups.EodMark();
        ClockEt(2026, 10, 22, 10, 0); Tick();
        Check(Entry(AccountsNow(), "SIM-D").Contains("\"floor\":50000,"), "0.6.6: it trails from there as the firm's does (close 52000: floor 50000): " + Entry(AccountsNow(), "SIM-D"));
        simD.Items.Remove(AccountItem.TrailingMaxDrawdown);
        Clear(); G("accountGroup", Join("SIM-D", "null", null));
    }

    static void MemberRules()
    {
        Flat();
        ChartBridgeGroups.GapMs = 1e12;
        ClockEt(2026, 10, 20, 10, 0);
        string p = Path.Combine(folder, "groups.txt"), mp = Path.Combine(folder, "account-marks.txt");
        Gone(p); Gone(mp);
        // migration: a file as 0.6.4 wrote it (13 fields, no rules lines) loads and behaves exactly as before
        string old = ChartBridgeGroups.Header + "\n# group...\ngroup\tg1\tLucid\ton\t1000\t2000\teod\t3000\t50000\t50100\t-\teval\t-\nmember\tSIM-A\tg1\nmember\tSIM-B\tg1\n";
        File.WriteAllText(p, old);
        Restart();
        Money(simA, 50500, 0, 0); Money(simB, 50000, 0, 0);
        Clear(); G("accountGroup", Join("SIM-A", "null", null)); G("accountGroup", Join("SIM-A", "\"g1\"", "51000"));
        string e = Entry(AccountsNow(), "SIM-A"), full = AccountsNow();
        Check(e.Contains("\"floor\":49000,\"roomFloor\":1500,") && full.Contains("\"rules\":{\"size\":50000,\"dailyLoss\":1000,\"drawdown\":2000,\"drawdownType\":\"eod\",\"lockAt\":50100,\"target\":3000,\"consistency\":null,\"maxMinis\":null,\"maxMicros\":null,\"typeId\":null,\"own\":false}"),
              "0.6.5 migration: a 0.6.4 file's member inherits the group's rules (floor 51000-2000, rules own false): " + e);
        Check(FileText() == old.Replace("# group...", ChartBridgeGroups.Header2) || FileText().Replace(ChartBridgeGroups.Header2, "# group...") == old, "0.6.5 migration: saved again, the file is byte for byte what 0.6.4 writes (no rules line, 13 fields): " + FileText().Replace("\t", "<TAB>"));
        Check(State("SIM-A").Contains("\"rules\":{\"dailyLoss\":1000,\"drawdown\":2000,\"drawdownType\":\"eod\",\"target\":3000,\"size\":50000,\"lockAt\":50100,\"consistency\":0,\"maxMinis\":0,\"maxMicros\":0}"), "0.6.5 migration: accountState's rules as before: " + State("SIM-A"));
        Check(ChartBridgeGroups.GroupsJson().Contains("\"riskPct\":null,\"ownRules\":[],\"tradeOut\":[],\"benched\":[]}"), "0.6.5 migration: risk off, no member with rules of its own");
        // the refusals: all or none, with joining only, the same checks as groupSave's
        string[][] bad = {
            new[] { JoinRules("SIM-C", "\"g1\"", null, ",\"size\":150000"), "dailyLoss is needed" },
            new[] { JoinRules("SIM-C", "\"g1\"", null, ",\"size\":150000,\"dailyLoss\":0,\"drawdown\":4500,\"lockAt\":0,\"target\":0"), "drawdownType is needed" },
            new[] { JoinRules("SIM-C", "\"g1\"", null, R("150000", "0", "150000", "eod", "0", "0", "")), "less than the account size" },
            new[] { JoinRules("SIM-C", "\"g1\"", null, R("150000", "0", "4500", "static", "150100", "0", "")), "trailing drawdown only" },
            new[] { JoinRules("SIM-C", "\"g1\"", null, R("150000", "0", "4500", "eod", "145000", "0", "")), "above the starting floor (145500)" },
            new[] { JoinRules("SIM-C", "\"g1\"", null, R("150000", "0", "4500", "daily", "0", "0", "")), "drawdownType must be eod, intraday or static" },
            new[] { JoinRules("SIM-C", "\"g1\"", null, R("150000", "0", "4500", "eod", "0", "0", ",\"maxMinis\":1001")), "maxMinis must be a whole number of contracts from 0 (none) to 1000" },
            new[] { JoinRules("SIM-C", "\"g1\"", null, R("150000", "0", "4500", "eod", "0", "0", ",\"maxMicros\":2.5")), "maxMicros must be a whole number" },
            new[] { JoinRules("SIM-C", "\"g1\"", null, R("150000", "0", "4500", "eod", "0", "0", ",\"typeId\":\"two words\"")), "typeId must be The Desk's account type id" },
            new[] { JoinRules("SIM-C", "\"g1\"", null, R("150000", "0", "4500", "eod", "0", "0", ",\"consistency\":101")), "consistency must be a percent" },
            new[] { JoinRules("SIM-C", "null", null, R("150000", "0", "4500", "eod", "0", "0", "")), "rules go with joining a group only" },
            new[] { MR("SIM-A", ""), "size is needed" },
            new[] { MR("SIM-A", R("150000", "0", "4500", "eod", "0", "0", ",\"color\":1")), "unknown key" },
        };
        string before = FileText();
        foreach (string[] x in bad)
        {
            Clear(); G(x[0].Contains("memberRules") ? "memberRules" : "accountGroup", x[0]);
            Check(Rejection().Contains(x[1]) && FileText() == before && ChartBridgeGroups.GroupOf("SIM-C") == null, "0.6.5 refused (" + x[1] + "), nothing saved: " + Rejection());
        }
        // Anthony's three Lucid accounts in one group: a 150K Flex eval, a 50K Flex eval, a 25K Daily intraday eval (made-up money)
        Money(simA, 150500, 0, 0); Money(simB, 50500, 0, 0); Money(simC, 25000, 0, 0);
        Clear(); G("accountGroup", Join("SIM-A", "null", null)); G("accountGroup", Join("SIM-B", "null", null));
        Clear(); G("accountGroup", JoinRules("SIM-A", "\"g1\"", "151000", R("150000", "0", "4500", "eod", "150100", "9000", ",\"consistency\":50,\"maxMinis\":10,\"maxMicros\":100,\"typeId\":\"lucid-flex-150k-eval\"")));
        Clear(); G("accountGroup", JoinRules("SIM-B", "\"g1\"", "51000", R("50000", "0", "2000", "eod", "50100", "3000", ",\"consistency\":50,\"maxMinis\":4,\"maxMicros\":40,\"typeId\":\"lucid-flex-50k-eval\"")));
        Clear(); G("accountGroup", JoinRules("SIM-C", "\"g1\"", null, R("25000", "500", "1000", "intraday", "25100", "1250", ",\"maxMinis\":2,\"maxMicros\":20,\"typeId\":\"lucid-daily-25k-eval\"")));
        Check(Rejection() == "" && ChartBridgeGroups.GroupOf("SIM-C") == "g1" && Logged("SIM-C joined Lucid with its own rules (size $25,000, daily loss $500, drawdown $1,000 intraday (floor stops at $25,100), target $1,250, consistency none, max 2 minis / 20 micros, type lucid-daily-25k-eval)"),
              "0.6.5: three accounts of three types join one group, each with its own rules, logged");
        Check(FileText().Contains("rules\tSIM-A\t150000\t-\t4500\teod\t150100\t9000\t50\t10\t100\tlucid-flex-150k-eval\n") && FileText().Contains("rules\tSIM-B\t50000\t-\t2000\teod\t50100\t3000\t50\t4\t40\tlucid-flex-50k-eval\n") &&
              FileText().Contains("rules\tSIM-C\t25000\t500\t1000\tintraday\t25100\t1250\t-\t2\t20\tlucid-daily-25k-eval\n"), "0.6.5: one rules line per member in groups.txt: " + FileText().Replace("\t", "<TAB>"));
        Check(MarksText().Contains("mark\tSIM-C\t25000\t25000\t"), "0.6.5: no highest close given: the larger of its OWN size (25000) and its balance, not the group's 50000: " + MarksText().Replace("\t", "<TAB>"));
        string a = Entry(AccountsNow(), "SIM-A"), b = Entry(AccountsNow(), "SIM-B"), c = Entry(AccountsNow(), "SIM-C");
        Check(a.Contains("\"floor\":146500,\"roomFloor\":4000,\"roomDaily\":null,\"targetLeft\":8500"), "0.6.5 mixed: SIM-A (150K, eod 4500): floor 151000-4500 = 146500, room 4000, no daily loss, target 159000-150500: " + a);
        Check(a.Contains("\"roomDaily\":\"SIM-A's rules in Lucid have no daily loss limit\""), "0.6.5 mixed: the why names the member's own rules: " + a);
        Check(b.Contains("\"floor\":49000,\"roomFloor\":1500,\"roomDaily\":null,\"targetLeft\":2500"), "0.6.5 mixed: SIM-B (50K, eod 2000): floor 49000, its own target: " + b);
        Check(c.Contains("\"floor\":24000,\"roomFloor\":1000,\"roomDaily\":500,\"targetLeft\":1250"), "0.6.5 mixed: SIM-C (25K, intraday 1000, daily 500): floor 24000, daily room 500: " + c);
        Check(AccountsNow().Contains("\"rules\":{\"size\":25000,\"dailyLoss\":500,\"drawdown\":1000,\"drawdownType\":\"intraday\",\"lockAt\":25100,\"target\":1250,\"consistency\":null,\"maxMinis\":2,\"maxMicros\":20,\"typeId\":\"lucid-daily-25k-eval\",\"own\":true}"), "0.6.5: the accounts message carries each member's rules (own true)");
        Check(ChartBridgeGroups.GroupsJson().Contains("\"riskPct\":null,\"ownRules\":[\"SIM-A\",\"SIM-B\",\"SIM-C\"],\"tradeOut\":[],\"benched\":[]}"), "0.6.5: the groups message names the members with rules of their own");
        Check(State("SIM-A").Contains("\"rules\":{\"dailyLoss\":0,\"drawdown\":4500,\"drawdownType\":\"eod\",\"target\":9000,\"size\":150000,\"lockAt\":150100,\"consistency\":50,\"maxMinis\":10,\"maxMicros\":100}") &&
              State("SIM-C").Contains("\"rules\":{\"dailyLoss\":500,\"drawdown\":1000,\"drawdownType\":\"intraday\",\"target\":1250,\"size\":25000,\"lockAt\":25100,\"consistency\":0,\"maxMinis\":2,\"maxMicros\":20}"), "0.6.5: each agent's accountState carries its member's own rules (the same seven keys): " + State("SIM-A"));
        // each floor trails from its own high and stops at its own lock
        Money(simC, 25000, 700, 200); Tick();
        Check(Entry(AccountsNow(), "SIM-C").Contains("\"floor\":24700,"), "0.6.5 intraday: SIM-C's high follows its equity (25700): floor 24700");
        Money(simC, 25000, 1200, 200); Tick();
        Check(Entry(AccountsNow(), "SIM-C").Contains("\"floor\":25100,"), "0.6.5 intraday: 26200-1000 = 25200 stops at its own lock 25100");
        Money(simC, 25000, -300, 200); Tick();
        e = Entry(AccountsNow(), "SIM-C");
        Check(e.Contains("\"floor\":25100,\"roomFloor\":-400,") , "0.6.5 intraday: equity down, the floor stays at its lock (room 24700-25100): " + e);
        Check(Entry(AccountsNow(), "SIM-A").Contains("\"floor\":146500,") && Entry(AccountsNow(), "SIM-B").Contains("\"floor\":49000,"), "0.6.5: SIM-C's intraday high moves only SIM-C's floor (the eod members do not trail intraday)");
        ClockEt(2026, 10, 20, 17, 10);
        Money(simA, 156000, 0, 0); Money(simB, 52000, 0, 0);
        ChartBridgeGroups.EodMark();
        a = Entry(AccountsNow(), "SIM-A"); b = Entry(AccountsNow(), "SIM-B");
        Check(a.Contains("\"floor\":150100,") && b.Contains("\"floor\":50000,"), "0.6.5 eod: at the close SIM-A 156000-4500 = 151500 stops at its lock 150100; SIM-B 52000-2000 = 50000 (below its lock 50100): " + a + " | " + b);
        Money(simB, 53000, 0, 0); ChartBridgeGroups.EodMark();
        Check(Entry(AccountsNow(), "SIM-B").Contains("\"floor\":50100,"), "0.6.5 eod: SIM-B 53000-2000 = 51000 stops at its own lock 50100");
        ClockEt(2026, 10, 21, 10, 0);
        // a restart reads the rules lines back
        string f1 = FileText();
        Restart(); Tick();
        Check(Entry(AccountsNow(), "SIM-A").Contains("\"floor\":150100,") && Entry(AccountsNow(), "SIM-C").Contains("\"floor\":25100,") && AccountsNow().Contains("\"typeId\":\"lucid-flex-150k-eval\",\"own\":true"), "0.6.5: after a restart, every member's own rules and floor as before");
        Clear(); G("groupSave", Save(",\"group\":\"g1\"", "Lucid", "true", "1000", "2000", "eod", "3000", "50000", "50100").Replace("}", ",\"accountType\":\"eval\"}"));
        Check(FileText() == f1, "0.6.5: a group save with the same values writes the same file (the members' rules untouched)");
        // a member's rules edited later: its highs stay, the new rules apply from now
        Clear(); G("memberRules", MR("SIM-B", R("50000", "1000", "2500", "eod", "0", "3000", ",\"maxMinis\":4,\"maxMicros\":40")));
        b = Entry(AccountsNow(), "SIM-B");
        Check(Rejection() == "" && b.Contains("\"floor\":50500,") && FileText().Contains("rules\tSIM-B\t50000\t1000\t2500\teod\t-\t3000\t-\t4\t40\t-\n") && MarksText().Contains("mark\tSIM-B\t53000\t"),
              "0.6.5 memberRules: SIM-B's drawdown 2500 and no lock: floor 53000-2500 = 50500, its high kept: " + b);
        Check(Logged("SIM-B's own rules in Lucid: size $50,000, daily loss $1,000, drawdown $2,500 eod"), "0.6.5 memberRules: logged");
        Check(Entry(AccountsNow(), "SIM-A").Contains("\"floor\":150100,"), "0.6.5 memberRules: the other members unchanged");
        // the group's rules change: a member with its own keeps them
        Clear(); G("groupSave", Save(",\"group\":\"g1\"", "Lucid", "true", "500", "3000", "static", "0", "60000", "0"));
        Check(Entry(AccountsNow(), "SIM-A").Contains("\"floor\":150100,") && Entry(AccountsNow(), "SIM-C").Contains("\"floor\":25100,"), "0.6.5: the group's own rules changed: members with their own keep them");
        // leaving drops its rules; joining again without rules (a page before 1.33.0): the group's rules, as 0.6.4
        Clear(); G("accountGroup", Join("SIM-C", "null", null));
        Check(!FileText().Contains("rules\tSIM-C") && AccountsNow().Contains("\"rules\":null"), "0.6.5: leaving the group drops its rules line");
        Clear(); G("accountGroup", Join("SIM-C", "\"g1\"", null));
        c = Entry(AccountsNow(), "SIM-C");
        Check(!FileText().Contains("rules\tSIM-C") && c.Contains("\"floor\":57000,") && Logged("SIM-C joined Lucid with the group's rules"), "0.6.5: joined with no rules: the group's (static 60000-3000): " + c);
        Clear(); G("accountGroup", Join("SIM-A", "\"g1\"", null));
        Check(Rejection().Contains("SIM-A is in Lucid already") && FileText().Contains("rules\tSIM-A\t"), "0.6.5: joining the group it is in again: refused, its rules kept");
        // the risk percent: stored and shown, nothing in the order path reads it
        Clear(); G("groupSave", Save(",\"group\":\"g1\"", "Lucid", "true", "500", "3000", "static", "0", "60000", "0").Replace("}", ",\"riskPct\":101}"));
        Check(Rejection().Contains("riskPct must be a percent of each member's max loss from 0 (off) to 100"), "0.6.5 risk: above 100 refused");
        Clear(); G("groupSave", Save(",\"group\":\"g1\"", "Lucid", "true", "500", "3000", "static", "0", "60000", "0").Replace("}", ",\"riskPct\":10}"));
        Check(Rejection() == "" && FileText().Contains("\teval\t-\t10\n") && ChartBridgeGroups.GroupsJson().Contains("\"riskPct\":10,\"ownRules\":[\"SIM-A\",\"SIM-B\"],\"tradeOut\":[],\"benched\":[]}") && Logged("risk 10% of each member's max loss"), "0.6.5 risk: 10 saved as the 14th field, in the groups message: " + FileText().Replace("\t", "<TAB>"));
        Clear(); G("groupSave", Save(",\"group\":\"g1\"", "Lucid", "true", "500", "3000", "static", "0", "60000", "0"));
        Check(FileText().Contains("\teval\t-\t10\n"), "0.6.5 risk: a save without it (a page before 1.33.0) keeps it");
        Flat();
        Check(ChartBridgeGroups.EntryCheck("page", simA, "MNQ", true, 1, true, false) == null, "0.6.5 risk: nothing in the order path reads it (an entry on a member passes as before)");
        Clear(); G("groupSave", Save(",\"group\":\"g1\"", "Lucid", "true", "500", "3000", "static", "0", "60000", "0").Replace("}", ",\"riskPct\":0}"));
        Check(FileText().Contains("\teval\t-\n") && ChartBridgeGroups.GroupsJson().Contains("\"riskPct\":null"), "0.6.5 risk: 0 is off, and the line is 13 fields again (as 0.6.4 writes it)");
        // 0.6.6: a rules line for an account in no group (the firm's rules, memberRules there) is read at the next start; 0.6.5 to the
        // first 0.6.6 build refused that very file (every entry refused after a restart)
        string withOwn = ChartBridgeGroups.Header + "\n#\ngroup\tg1\tLucid\ton\t1000\t2000\teod\t3000\t50000\t-\t-\t-\t-\nmember\tSIM-A\tg1\nrules\tSIM-D\t50000\t-\t2000\teod\t-\t-\t-\t4\t40\t-\n";
        Corrupt(p, withOwn);
        Clear(); Restart();
        Check(!ChartBridgeGroups.GroupsJson().Contains("\"error\":\"groups.txt could not be read") && ChartBridgeGroups.EntryCheck("page", simA, "MNQ", true, 1, true, false) == null &&
              ChartBridgeGroups.GroupOf("SIM-D") == null && AccountsNow().Contains("\"maxMinis\":4,\"maxMicros\":40,\"typeId\":null,\"own\":true}"),
              "0.6.6: rules for an account in no group: read at the start (its own rules, still in no group): " + ChartBridgeGroups.GroupsJson());
        // a rules line ChartBridge cannot read: the whole file unreadable, never rewritten
        foreach (string[] broken in new[] {
            new[] { "rules\tSIM-A\t50000\t-\t50000\teod\t-\t-\t-\t-\t-\t-\n", "is not a rules line" },
            new[] { "rules\tSIM-A\t50000\t-\t2000\tdaily\t-\t-\t-\t-\t-\t-\n", "is not a rules line" },
            new[] { "rules\tSIM-A\t50000\t-\t2000\teod\t-\t-\t-\t-\t-\n", "is not a rules line" },
            new[] { "rules\tSIM-A\t50000\t-\t2000\teod\t-\t-\t-\t-\t-\t-\nrules\tSIM-A\t50000\t-\t2000\teod\t-\t-\t-\t-\t-\t-\n", "gives an account rules twice" } })
        {
            string text = ChartBridgeGroups.Header + "\n#\ngroup\tg1\tLucid\ton\t1000\t2000\teod\t3000\t50000\t-\t-\t-\t-\nmember\tSIM-A\tg1\n" + broken[0];
            Corrupt(p, text);
            Clear(); Restart();
            Check(ChartBridgeGroups.GroupsJson().Contains("\"list\":[],\"error\":\"groups.txt could not be read") && ChartBridgeGroups.GroupsJson().Contains(broken[1]) &&
                  ChartBridgeGroups.EntryCheck("bot", simA, "MNQ", true, 1, true, false) == ChartBridgeGroups.ReadFailedText + ChartBridgeGroups.MachinesWaitText && Entry(AccountsNow(), "SIM-A").Contains("\"floor\":null,"), "0.6.5: " + broken[1] + ": unreadable, the machines' entries refused (0.6.6: his own go), no floor: " + ChartBridgeGroups.GroupsJson());
            Clear(); G("memberRules", MR("SIM-A", R("50000", "0", "2000", "eod", "0", "0", "")));
            Check(File.ReadAllText(p) == text, "0.6.5: unreadable: never rewritten");
        }
        // a ChartBridge before 0.6.5 never misreads the new file: it knows group, member and personal lines only, so a rules line makes
        // it read the whole file as unreadable (every entry refused, an alarm, never rewritten): the same as any line it does not know
        Corrupt(p, ChartBridgeGroups.Header + "\n#\ngroup\tg1\tLucid\ton\t1000\t2000\teod\t3000\t50000\t-\t-\t-\t-\nmember\tSIM-A\tg1\nweird\tline\n");
        Restart();
        Check(ChartBridgeGroups.GroupsJson().Contains("is not a group, member, rules or personal line"), "0.6.5: a line ChartBridge does not know: unreadable, as in every version");
        // deleting the group drops its members' rules
        File.WriteAllText(p, f1); Restart();
        Clear(); G("groupDelete", "{\"type\":\"groupDelete\",\"cid\":\"d\",\"group\":\"g1\"}");
        Check(Rejection() == "" && !FileText().Contains("rules\t"), "0.6.5: groupDelete drops its members' rules lines");
        ChartBridgeGroups.GapMs = 10000;
        ClockEt(2026, 10, 14, 10, 0);
    }

    // ------------------------------------------------------------ 0.6.5 (Anthony 2026-10-19): trade the group from the ticket
    static void GP(string type, string json) { lock (page.Actions) page.Actions.Clear(); ChartBridgeOrders.OnMessage(page, type, json); }
    static string GE(string type, string side, string kind, string bracket, string extra) { return "{\"type\":\"" + type + "\",\"cid\":\"ge\",\"group\":\"g1\",\"root\":\"NQ\",\"side\":\"" + side + "\",\"kind\":\"" + kind + "\"" + (bracket != null ? ",\"bracket\":" + bracket : "") + extra + "}"; }
    static string Seat(string json, string account) { Match m = Regex.Match(json, "\\{\"account\":\"" + Regex.Escape(account) + "\",\"size\":[0-9]+,\"risk\":[0-9.]+,\"budget\":[0-9.]+,\"out\":(?:null|\"[^\"]*\")(?:,\"note\":\"[^\"]*\")?\\}"); return m.Success ? m.Value : "(none) " + json; }
    // a ChartBridge-named stop (as a bracket's leg) at 24980 on NQ, sell 1, listed and ours
    static Order PlaceStop(Account a)
    {
        Order o = new Order { Account = a, Instrument = nq, OrderAction = OrderAction.Sell, OrderType = OrderType.StopMarket, Quantity = 1, StopPrice = 24980, Name = "CB#0abc1234 stop f1 q1 p25000", OrderState = OrderState.Working };
        a.Orders.Add(o);
        lock ((object)typeof(ChartBridgeOrders).GetField("Sync", PS).GetValue(null)) ((HashSet<Order>)typeof(ChartBridgeOrders).GetField("Ours", PS).GetValue(null)).Add(o);
        return o;
    }
    // ------------------------------------------------------------ 0.6.9 (Anthony 2026-10-24): the decision id of a group entry
    // One group entry to 3 made-up accounts (SIM-A, SIM-B, SIM-C): every member's entry, its legs and their fills carry the same id; the
    // orders sent are byte for byte the same as without the id (0.6.8's path: ChartBridgeDecisions off); a single-account entry has none.
    static string Norm(IEnumerable<string> lines)
    {
        Dictionary<string, string> tags = new Dictionary<string, string>();
        Func<string, string> one = x =>
        {
            x = Regex.Replace(x, "CB#([0-9a-f]{8})", m => { string t; if (!tags.TryGetValue(m.Groups[1].Value, out t)) { t = "T" + (tags.Count + 1); tags[m.Groups[1].Value] = t; } return "CB#" + t; });
            return Regex.Replace(x, "\"id\":\"o[0-9]+\"", "\"id\":\"o?\"");
        };
        return string.Join("\n", lines.Select(one).ToArray());
    }
    static void DecisionIds()
    {
        Flat();
        ChartBridgeGroups.GapMs = 1e12;
        string p = Path.Combine(folder, "groups.txt"), mp = Path.Combine(folder, "account-marks.txt");
        Gone(p); Gone(mp);
        File.WriteAllText(p, ChartBridgeGroups.Header + "\n#\ngroup\tg1\tLucid\ton\t-\t2000\teod\t3000\t50000\t-\t-\teval\t-\t10\n");
        ClockEt(2026, 10, 20, 9, 0); Restart();
        foreach (Account a in new[] { simA, simB, simC, simD }) a.Connection.Status = ConnectionStatus.Connected;
        ClockEt(2026, 10, 19, 18, 1);
        Money(simA, 150500, 0, 0); Money(simB, 50500, 0, 0); Money(simC, 25000, 0, 0);
        Clear(); G("accountGroup", JoinRules("SIM-A", "\"g1\"", "151000", R("150000", "0", "4500", "eod", "150100", "9000", ",\"maxMinis\":10,\"maxMicros\":100")));
        G("accountGroup", JoinRules("SIM-B", "\"g1\"", "51000", R("50000", "0", "2000", "eod", "50100", "3000", ",\"maxMinis\":4,\"maxMicros\":40")));
        G("accountGroup", JoinRules("SIM-C", "\"g1\"", null, R("25000", "500", "1000", "intraday", "25100", "1250", ",\"maxMinis\":2,\"maxMicros\":20")));
        Tick();
        ClockEt(2026, 10, 20, 10, 0); Tick();
        Check(Rejection() == "" && ChartBridgeGroups.GroupOf("SIM-C") == "g1" && ChartBridgeGroups.GroupOf("SIM-D") == null, "DECISION setup: Lucid (risk 10%) with 3 made-up accounts, SIM-A, SIM-B and SIM-C");
        string entry = GE("groupOrder", "buy", "market", "{\"stop\":20,\"target\":40}", ",\"sizes\":\"SIM-A:4,SIM-B:2,SIM-C:1\"");
        Account[] three = { simA, simB, simC };
        // the same entry twice, the decision ids off (0.6.8's path) and on: the orders sent and the page's messages the same, byte for byte
        Func<bool, string[]> run = withIds =>
        {
            Flat();
            foreach (Account a in three) a.Calls.Clear();
            ChartBridgeDecisions.Enabled = withIds;
            Clear(); GP("groupOrder", entry);
            List<string> msgs; lock (sent) msgs = sent.ToList();
            ChartBridgeDecisions.Enabled = true;
            return new[] { Norm(three.SelectMany(a => a.Calls.Select(c => a.Name + " " + c))), Norm(msgs) };
        };
        string[] off = run(false);
        List<Order> offEntries = three.Select(a => a.Orders.Last()).ToList();
        string[] on = run(true);
        List<Order> entries = three.Select(a => a.Orders.Last()).ToList();
        Check(off[0].Length > 0 && off[0] == on[0] && off[0].Split('\n').Length == 3 && off[0].Contains("SIM-A submit CB#T1 s20 t40 Buy Market 4 L0 S0 oco:"),
              "DECISION: the orders sent to the 3 accounts are byte for byte the same with the decision id as without it (0.6.8's path), only the random tags named in order:\n" + on[0]);
        Check(off[1].Length > 0 && off[1] == on[1] && on[1].Contains("{\"type\":\"groupPlaced\""), "DECISION: and every message to the page the same (the groupPlaced answer and the order messages)");
        Check(offEntries.All(o => ChartBridgeDecisions.Of(o) == null), "DECISION: with it off nothing was noted (0.6.8's path)");
        string d = ChartBridgeDecisions.Of(entries[0]);
        Check(d != null && Regex.IsMatch(d, "^d[0-9a-f]{12}$") && entries.All(o => ChartBridgeDecisions.Of(o) == d) && Logged("(decision " + d + ")"),
              "DECISION: the 3 members' entries carry one decision id (" + d + "), also in the Output window's group entry line");
        // its legs share the entry's CB# tag: the same decision
        string tag = ChartBridgeDecisions.TagOf(entries[1].Name);
        Order leg = new Order { Account = simB, Instrument = nq, OrderAction = OrderAction.Sell, OrderType = OrderType.StopMarket, Quantity = 2, StopPrice = 24995, Name = "CB#" + tag + " stop f2 q2 p25000", OrderState = OrderState.Working, OrderId = "nt-leg-1" };
        simB.Orders.Add(leg);
        Check(ChartBridgeDecisions.Of(leg) == d, "DECISION: a member's stop (a leg of its entry, the same tag) carries the decision too");
        // a second group entry: a new decision
        Flat(); Clear(); GP("groupOrder", entry);
        string d2 = ChartBridgeDecisions.Of(simA.Orders.Last());
        Check(d2 != null && d2 != d && three.All(a => ChartBridgeDecisions.Of(a.Orders.Last()) == d2), "DECISION: the next group entry has its own id (" + d2 + ")");
        // the fills to The Desk: decision_id on a member's fill (the execution's order, or found by its id), none on a single-account entry
        MethodInfo fill = typeof(ChartBridgeServer).GetMethods(PS).First(m => m.Name == "DeskFillJson" && m.GetParameters().Length == 9);
        Func<string, Order, string, string> Fill = (acct, o, oid) => (string)fill.Invoke(null, new object[] { acct, nq, MarketPosition.Short, 2, 24995.0, new DateTime(2026, 10, 20, 9, 31, 0), "x-" + oid, oid, o });
        string legFill = Fill("SIM-B", leg, "nt-leg-1"), byIdFill = Fill("SIM-B", null, "nt-leg-1");
        Check(legFill.EndsWith(",\"order_id\":\"nt-leg-1\",\"decision_id\":\"" + d + "\"}") && byIdFill == legFill, "DECISION: the leg's fill to The Desk carries decision_id (from the execution's order, or the order found by its id): " + legFill);
        Flat(); Clear(); O(Order("SIM-A", "NQ", "\"side\":\"buy\",\"kind\":\"market\",\"qty\":1,\"bracket\":{\"stop\":20,\"target\":40}"));
        Order single = simA.Orders.Last();
        string singleFill = Fill("SIM-A", single, "nt-single-1");
        Check(Rejection() == "" && ChartBridgeDecisions.Of(single) == null && !singleFill.Contains("decision") && singleFill.EndsWith(",\"order_id\":\"nt-single-1\",\"by\":\"page\"}"),
              "DECISION: a single-account entry has none: its fill has no decision_id key (and, since 0.7.2, by page: the page placed it): " + singleFill);
        // only the member being placed on this thread: another account's order meanwhile (the copier's follower, say) is not noted
        ChartBridgeDecisions.Begin("d000000000001", "SIM-A");
        Order follower = new Order { Account = simC, Instrument = nq, Name = "CB#0f0f0f0f copy s20 t40" };
        ChartBridgeDecisions.NoteCreated(simC, follower);
        ChartBridgeDecisions.End();
        ChartBridgeDecisions.NoteCreated(simA, new Order { Account = simA, Instrument = nq, Name = "CB#1e1e1e1e s20 t40" });
        Check(ChartBridgeDecisions.Of(follower) == null && ChartBridgeDecisions.Of(new Order { Name = "CB#1e1e1e1e s20 t40" }) == null, "DECISION: another account's order during a member's placing, or an order after it, gets no decision");
        // the order record carries it
        bool fillsWas = ChartBridgeConfig.PostFills;
        ChartBridgeOrderRecord.ResetConfig(); ChartBridgeOrderRecord.ReadConfig("postOrders", "true"); ChartBridgeOrderRecord.Clear();
        try { File.Delete(Path.Combine(folder, "pending_orders.jsonl")); } catch (Exception) { }
        ChartBridgeOrderRecord.Load();
        ChartBridgeOrderRecord.Observe(simB, new OrderEventArgs { Order = leg, OrderState = OrderState.Working, StopPrice = 24995, Quantity = 2 });
        ChartBridgeOrderRecord.Observe(simA, new OrderEventArgs { Order = single, OrderState = OrderState.Working, Quantity = 1 });
        ChartBridgeOrderRecord.SaveNow();
        string[] rec = File.ReadAllLines(Path.Combine(folder, "pending_orders.jsonl"));
        Check(rec.Length == 2 && rec[0].Contains(",\"role\":\"stop\",\"by\":null,\"decision_id\":\"" + d + "\",") && rec[1].Contains(",\"decision_id\":null,"),
              "DECISION: in the order record: the member's stop with the decision, the single entry with null: " + string.Join(" | ", rec.Select(x => Regex.Match(x, "\"decision_id\":[^,]*").Value)));
        ChartBridgeOrderRecord.ResetConfig(); ChartBridgeOrderRecord.Clear();
        try { File.Delete(Path.Combine(folder, "pending_orders.jsonl")); } catch (Exception) { }
        ChartBridgeConfig.PostFills = fillsWas;
        // decisions.txt: kept across a restart (a trade's exits after an NT8 restart still carry it), 5 days
        ChartBridgeDecisions.SaveIfDirty();
        ChartBridgeDecisions.Clear();
        ChartBridgeDecisions.Load();
        Check(ChartBridgeDecisions.Of(leg) == d && File.ReadAllText(Path.Combine(folder, "decisions.txt")).Contains(tag + "\t" + d + "\t"), "DECISION: decisions.txt keeps the tag and its decision across a restart");
        Flat();
    }
    // ------------------------------------------------------------ 0.6.7 (Anthony 2026-10-22): the Multi-Account panel's bench
    static string Bench(string account, string benched) { return "{\"type\":\"memberBench\",\"cid\":\"bn\",\"account\":\"" + account + "\",\"benched\":" + benched + "}"; }
    static void Bench()
    {
        Flat();
        ChartBridgeGroups.GapMs = 1e12;
        Func<int> All = () => Submits(simA) + Submits(simB) + Submits(simC) + Submits(simD);
        string p = Path.Combine(folder, "groups.txt"), mp = Path.Combine(folder, "account-marks.txt");
        Gone(p); Gone(mp); File.Delete(p + ".good");
        File.WriteAllText(p, ChartBridgeGroups.Header + "\n#\ngroup\tg1\tLucid\toff\t-\t2000\teod\t3000\t50000\t-\t-\teval\t-\t10\n");
        ClockEt(2026, 10, 20, 9, 0); Restart();
        foreach (Account a in new[] { simA, simB, simC, simD }) a.Connection.Status = ConnectionStatus.Connected;
        ClockEt(2026, 10, 19, 18, 1);
        Money(simA, 150500, 0, 0); Money(simB, 50500, 0, 0); Money(simC, 25000, 0, 0); Money(simD, 50000, 0, 0);
        Clear(); G("accountGroup", JoinRules("SIM-A", "\"g1\"", "151000", R("150000", "0", "4500", "eod", "150100", "9000", ",\"maxMinis\":10,\"maxMicros\":100,\"typeId\":\"made-up-150k\"")));
        G("accountGroup", JoinRules("SIM-B", "\"g1\"", "51000", R("50000", "0", "2000", "eod", "50100", "3000", ",\"maxMinis\":4,\"maxMicros\":40,\"typeId\":\"made-up-50k\"")));
        G("accountGroup", JoinRules("SIM-C", "\"g1\"", null, R("25000", "500", "1000", "intraday", "25100", "1250", ",\"maxMinis\":2,\"maxMicros\":20,\"typeId\":\"made-up-25k\"")));
        G("accountGroup", Join("SIM-D", "\"g1\"", null));   // joined by an older page: no rules of its own (the group's line has some)
        Tick();
        ClockEt(2026, 10, 20, 10, 0); Tick();
        Check(Rejection() == "" && ChartBridgeGroups.GroupOf("SIM-D") == "g1", "BENCH setup: Lucid (risk 10%) with SIM-A, SIM-B, SIM-C (each its own rules) and SIM-D (none of its own)");
        // no hedging always on: a line saved "off" reads as on (and is saved "on" from then), a save with noHedge false is refused
        Check(ChartBridgeGroups.GroupsJson().Contains("\"name\":\"Lucid\",\"noHedge\":true,") && FileText().Contains("group\tg1\tLucid\ton\t"), "0.6.7: no hedging always on: a line saved off reads as on, written on: " + FileText().Replace("\t", "<TAB>"));
        Pos(simA, mnq, 2);
        Check(ChartBridgeGroups.EntryCheck("page", simC, "MNQ", false, 1, true, false) != null, "0.6.7: so a sell while the group is long is refused (it was allowed with off)");
        Pos(simA, mnq, 0);
        Clear(); G("groupSave", Save(",\"group\":\"g1\"", "Lucid", "false", "0", "2000", "eod", "3000", "50000", "0"));
        Check(Rejection().Contains("No hedging is always on for every group (ChartBridge 0.6.7): noHedge false is refused"), "0.6.7: groupSave with noHedge false refused: " + Rejection());

        // the bench: SIM-B flat with nothing working goes to the bench; a member still, its flag in groups.txt and the sealed copy
        Clear(); G("memberBench", Bench("SIM-B", "true"));
        Check(Rejection() == "" && ChartBridgeGroups.GroupOf("SIM-B") == "g1" && FileText().Contains("member\tSIM-B\tg1\tbenched\n") && FileText().Contains("member\tSIM-A\tg1\n") &&
              File.ReadAllText(p + ".good").Contains("member\tSIM-B\tg1\tbenched\n"), "BENCH: SIM-B to the bench: still in g1, \"benched\" on its member line, in groups.txt.good too: " + FileText().Replace("\t", "<TAB>"));
        Check(ChartBridgeGroups.GroupsJson().Contains("\"members\":[\"SIM-A\",\"SIM-B\",\"SIM-C\",\"SIM-D\"]") && ChartBridgeGroups.GroupsJson().Contains("\"benched\":[\"SIM-B\"]"), "BENCH: the groups message: every member, SIM-B on the bench: " + ChartBridgeGroups.GroupsJson());
        Check(Logged("groups: SIM-B is on Lucid's bench: it sits out new entries and keeps its rules (by the page)"), "BENCH: the Output window says so");
        Check(Entry(AccountsNow(), "SIM-B").Contains("\"floor\":49000,") && AccountsNow().Contains("\"typeId\":\"made-up-50k\",\"own\":true"), "BENCH: a benched member keeps its rules and its floor: " + Entry(AccountsNow(), "SIM-B"));
        // a group entry: SIM-B size 0, "benched"; SIM-D (no rules of its own) sits out too, and says to set its type
        int s0 = All(), b0 = Submits(simB);
        Clear(); GP("groupPreview", GE("groupPreview", "buy", "market", "{\"stop\":20,\"target\":40}", ""));
        string pv = Last("groupPreview");
        Check(Seat(pv, "SIM-B") == "{\"account\":\"SIM-B\",\"size\":0,\"risk\":0,\"budget\":0,\"out\":\"" + ChartBridgeOrders.BenchedOut + "\"}" && Seat(pv, "SIM-A").Contains("\"size\":4,") && Seat(pv, "SIM-C").Contains("\"size\":1,"),
              "BENCH: the preview: SIM-B 0, benched; SIM-A 4 and SIM-C 1 as before: " + pv);
        Check(Seat(pv, "SIM-D") == "{\"account\":\"SIM-D\",\"size\":0,\"risk\":0,\"budget\":0,\"out\":\"" + ChartBridgeOrders.NoTypeOut + "\"}", "0.6.7: SIM-D, no rules of its own: sits out, set its type (the group's own rules size no member now): " + Seat(pv, "SIM-D"));
        Clear(); GP("groupOrder", GE("groupOrder", "buy", "market", "{\"stop\":20,\"target\":40}", ",\"sizes\":\"SIM-A:4,SIM-B:2,SIM-C:1,SIM-D:0\""));
        Check(Rejection().Contains("the sizes changed since the preview (SIM-B 2 confirmed, 0 now)") && All() == s0, "BENCH: a size for a benched member is refused whole, nothing sent: " + Rejection());
        Clear(); GP("groupOrder", GE("groupOrder", "buy", "market", "{\"stop\":20,\"target\":40}", ",\"sizes\":\"SIM-A:4,SIM-B:0,SIM-C:1,SIM-D:0\""));
        Check(Rejection() == "" && Last("groupPlaced").Contains("\"placed\":2,") && Submits(simB) == b0 && All() == s0 + 2, "BENCH: the entry goes to SIM-A and SIM-C only, nothing to SIM-B: " + Last("groupPlaced"));
        // moves only while flat with no working orders: SIM-A now holds the entry's working order
        Clear(); G("memberBench", Bench("SIM-A", "true"));
        Check(Rejection().Contains("SIM-A has ") && Rejection().Contains("working order") && Rejection().Contains("it moves once it is flat with no working orders") && !FileText().Contains("member\tSIM-A\tg1\tbenched"),
              "BENCH: refused while SIM-A has a working order, with the reason the chip shows: " + Rejection());
        Flat();
        // a benched member that holds a position anyway (typed into NinjaTrader): its exits, stop, cancel and flatten all go
        Pos(simB, nq, 2);
        Clear(); G("memberBench", Bench("SIM-B", "false"));
        Check(Rejection().Contains("SIM-B is in a trade (+2 NQ): it moves once it is flat with no working orders") && FileText().Contains("member\tSIM-B\tg1\tbenched"), "BENCH: back from the bench refused while SIM-B is in a trade: " + Rejection());
        ChartBridgeOrders.NoteLast("NQ", 25000);
        Clear(); O(Order("SIM-B", "NQ", "\"side\":\"sell\",\"kind\":\"stop\",\"qty\":2,\"price\":24950"));
        Check(Rejection() == "" && simB.Orders.Any(o => o.OrderType == OrderType.StopMarket && o.OrderState == OrderState.Working), "BENCH: a stop for the benched member's position goes: " + Rejection());
        Order stopB = simB.Orders.Last(o => o.OrderType == OrderType.StopMarket);
        Clear(); ChartBridgeOrders.OnMessage(page, "change", "{\"type\":\"change\",\"cid\":\"c\",\"id\":\"" + (string)typeof(ChartBridgeOrders).GetMethod("IdFor", BindingFlags.NonPublic | BindingFlags.Static).Invoke(null, new object[] { stopB }) + "\",\"price\":24960}");
        Check(Rejection() == "", "BENCH: the stop is moved (change): " + Rejection());
        Clear(); ChartBridgeOrders.OnMessage(page, "cancel", "{\"type\":\"cancel\",\"cid\":\"x\",\"id\":\"" + (string)typeof(ChartBridgeOrders).GetMethod("IdFor", BindingFlags.NonPublic | BindingFlags.Static).Invoke(null, new object[] { stopB }) + "\"}");
        Check(Rejection() == "", "BENCH: the stop is cancelled: " + Rejection());
        Clear(); O(Order("SIM-B", "NQ", "\"side\":\"sell\",\"kind\":\"market\",\"qty\":1"));
        Check(Rejection() == "" && Submits(simB) > b0, "BENCH: an exit (sell 1 of the long 2) goes: " + Rejection());
        Clear(); ChartBridgeOrders.OnMessage(page, "flatten", "{\"type\":\"flatten\",\"cid\":\"f\",\"account\":\"SIM-B\",\"root\":\"NQ\"}");
        Check(Rejection() == "" && simB.Calls.Any(c => c.StartsWith("flatten") || c.StartsWith("submit ")), "BENCH: Flatten on the benched member goes: " + Rejection());
        Flat();
        // back from the bench once flat: the line exactly as 0.6.6 writes it
        Clear(); G("memberBench", Bench("SIM-B", "false"));
        Check(Rejection() == "" && FileText().Contains("member\tSIM-B\tg1\n") && !FileText().Contains("\tbenched") && ChartBridgeGroups.GroupsJson().Contains("\"benched\":[]"), "BENCH: back from the bench when flat: the 0.6.6 line again, no one benched: " + FileText().Replace("\t", "<TAB>"));
        // the bench survives a restart; leaving the group clears it
        G("memberBench", Bench("SIM-C", "true"));
        Restart();
        Check(ChartBridgeGroups.BenchedOf("g1").Contains("SIM-C") && !ChartBridgeGroups.FileUnreadable(), "BENCH: after a restart SIM-C is still on the bench");
        G("accountGroup", Join("SIM-C", "null", null));
        Check(Rejection() == "" && !FileText().Contains("SIM-C\tg1"), "BENCH: SIM-C leaves the group: its bench goes with it");
        // refusals
        foreach (string[] x in new[] {
            new[] { Bench("SIM-C", "true"), "SIM-C is in no group: only a group's member goes to the bench" },
            new[] { Bench("SIM-A", "\"yes\""), "benched must be true (to the bench) or false" },
            new[] { "{\"type\":\"memberBench\",\"cid\":\"bn\",\"benched\":true}", "memberBench needs account" } })
        {
            Clear(); G("memberBench", x[0]);
            Check(Rejection().Contains(x[1]), "BENCH refused: " + x[1] + " (" + Rejection() + ")");
        }
        simA.Connection.Status = ConnectionStatus.Disconnected;
        Clear(); G("memberBench", Bench("SIM-A", "true"));
        Check(Rejection().Contains("SIM-A is not connected: ChartBridge cannot see that it is flat"), "BENCH: not connected: it stays where it is: " + Rejection());
        simA.Connection.Status = ConnectionStatus.Connected;
        // the risk percent changes only while the group is flat
        Pos(simA, nq, 1);
        Clear(); G("groupSave", "{\"type\":\"groupSave\",\"cid\":\"s\",\"group\":\"g1\",\"name\":\"Lucid\",\"riskPct\":5}");
        Check(Rejection().Contains("the risk percent changes only while group Lucid is flat: it holds SIM-A +1 NQ; nothing was changed") && ChartBridgeGroups.GroupsJson().Contains("\"riskPct\":10,"), "0.6.7: the risk percent refused while the group holds a position: " + Rejection());
        Flat();
        Clear(); G("groupSave", "{\"type\":\"groupSave\",\"cid\":\"s\",\"group\":\"g1\",\"name\":\"Lucid\",\"riskPct\":5}");
        Check(Rejection() == "" && ChartBridgeGroups.GroupsJson().Contains("\"riskPct\":5,") && FileText().Contains("group\tg1\tLucid\ton\t-\t2000\teod\t3000\t50000\t-\t-\teval\t-\t5\n"),
              "0.6.7: flat: the risk percent changes, the group's other fields kept (a save with no rules keeps the line's): " + FileText().Replace("\t", "<TAB>"));
        // reviews LOW 1, L1, L2: the bench move, the risk save and accountGroup write groups.txt after letting PlaceLock go (GroupEntryLock
        // held through the write), one groups change at a time (the change gate, taken first): a page market exit placed while the write
        // is slow and a second change is waiting goes at once; a failed write puts memory back when nothing was placed on the change, and
        // keeps it (with the alarm) when something was
        Pos(simB, nq, 2);
        ManualResetEvent inWrite = new ManualResetEvent(false), letWrite = new ManualResetEvent(false);
        ChartBridgeGroups.WriteForHarness = () => { inWrite.Set(); letWrite.WaitOne(5000); };
        Clear();
        Thread mover = new Thread(() => ChartBridgeGroups.OnMessage(page, "memberBench", Bench("SIM-A", "true")));
        mover.Start();
        bool wrote = inWrite.WaitOne(5000);
        ChartBridgeGroups.WriteForHarness = null;   // the second change writes at once when its turn comes
        bool benchedMeanwhile = ChartBridgeGroups.BenchedOf("g1").Contains("SIM-A");
        Thread second = new Thread(() => ChartBridgeGroups.OnMessage(page, "accountGroup", Join("SIM-C", "\"g1\"", null)));
        second.Start();
        Thread.Sleep(300);   // the second change has arrived and waits at the gate
        object gelW = typeof(ChartBridgeOrders).GetField("GroupEntryLock", PS).GetValue(null), plW = ChartBridgeOrders.GroupPlaceLock;
        bool entryFree = Monitor.TryEnter(gelW, 0); if (entryFree) Monitor.Exit(gelW);
        bool placeFree = Monitor.TryEnter(plW, 0); if (placeFree) Monitor.Exit(plW);
        int bw = Submits(simB);
        DateTime tw = DateTime.UtcNow;
        O(Order("SIM-B", "NQ", "\"side\":\"sell\",\"kind\":\"market\",\"qty\":1"));
        double waitedW = (DateTime.UtcNow - tw).TotalMilliseconds;
        string exitRej = Rejection();
        bool secondWaited = second.IsAlive && ChartBridgeGroups.GroupOf("SIM-C") == null;
        letWrite.Set(); mover.Join(); second.Join();
        Check(wrote && benchedMeanwhile && Submits(simB) == bw + 1 && waitedW < 1000 && exitRej == "" && secondWaited,
              "0.6.7 reviews LOW 1, L1: a market exit went at once while the bench move wrote groups.txt and accountGroup waited for its turn (" + waitedW.ToString("0") + " ms; the move already in memory: " + benchedMeanwhile + "; the second change waiting: " + secondWaited + "; " + exitRej + ")");
        Check(!entryFree && placeFree, "0.6.7 review L2: during the write GroupEntryLock is held (no page group entry uses the unsaved move) and PlaceLock is free (exits go): entry free " + entryFree + ", place free " + placeFree);
        Check(Rejection() == "" && FileText().Contains("member\tSIM-A\tg1\tbenched\n") && File.ReadAllText(p + ".good").Contains("member\tSIM-A\tg1\tbenched\n") && FileText().Contains("member\tSIM-C\tg1\n") && ChartBridgeGroups.GroupOf("SIM-C") == "g1",
              "0.6.7 reviews LOW 1, L1: then both are in groups.txt and the sealed copy (SIM-A benched, SIM-C joined after it): " + FileText().Replace("\t", "<TAB>"));
        Clear(); G("accountGroup", Join("SIM-C", "null", null));
        Check(Rejection() == "" && ChartBridgeGroups.GroupOf("SIM-C") == null, "0.6.7: SIM-C leaves again");
        Flat();
        string beforeFail = FileText();
        ChartBridgeGroups.WriteForHarness = () => { throw new IOException("the disk is full (made up)"); };
        Clear(); G("memberBench", Bench("SIM-A", "false"));
        Check(Rejection().Contains("groups.txt could not be saved (the disk is full (made up)); nothing was changed") && ChartBridgeGroups.BenchedOf("g1").Contains("SIM-A") && FileText() == beforeFail && Last("groups") != "",
              "0.6.7 review L2: a failed write with nothing placed on the change: memory back to the file (SIM-A still on the bench), the pages told, said: " + Rejection());
        Clear(); G("groupSave", "{\"type\":\"groupSave\",\"cid\":\"s\",\"group\":\"g1\",\"name\":\"Lucid\",\"riskPct\":6}");
        Check(Rejection().Contains("groups.txt could not be saved (the disk is full (made up)); nothing was changed") && ChartBridgeGroups.GroupsJson().Contains("\"riskPct\":5,") && FileText() == beforeFail,
              "0.6.7 review L2: a failed risk save, the group still flat: the percent stays 5 in memory and in the file: " + Rejection());
        // something placed on the change while it was being written (an agent's entry takes PlaceLock alone): it stays, with the alarm
        ChartBridgeGroups.WriteForHarness = () => { Pos(simA, nq, 1); throw new IOException("the disk is full (made up)"); };
        Clear(); G("memberBench", Bench("SIM-A", "false"));
        Check(Rejection().Contains("changed, but groups.txt could not be saved (the disk is full (made up)): SIM-A is in a trade (+1 NQ) since the change, so it stays in effect; it will be saved with the next change") &&
              !ChartBridgeGroups.BenchedOf("g1").Contains("SIM-A") && FileText() == beforeFail && Logged("ALERT: groups: changed, but groups.txt could not be saved") && Last("groups").Contains("\"benched\":[]"),
              "0.6.7 review L2: a failed write after SIM-A traded on the move: the move stays in memory, the alarm, the file one change behind: " + Rejection());
        Flat();
        ChartBridgeGroups.WriteForHarness = () => { Pos(simA, nq, 1); throw new IOException("the disk is full (made up)"); };
        Clear(); G("groupSave", "{\"type\":\"groupSave\",\"cid\":\"s\",\"group\":\"g1\",\"name\":\"Lucid\",\"riskPct\":6}");
        Check(Rejection().Contains("changed, but groups.txt could not be saved (the disk is full (made up)): group Lucid holds SIM-A +1 NQ since the change, so it stays in effect") && ChartBridgeGroups.GroupsJson().Contains("\"riskPct\":6,") && FileText() == beforeFail,
              "0.6.7 review L2: a failed risk save after the group traded on it: 6 stays in memory: " + Rejection());
        Flat();
        // review N3: the kept change is written again on the groups' tick: not while the disk still fails, then with no other change
        ChartBridgeGroups.WriteForHarness = () => { throw new IOException("the disk is full (made up)"); };
        Tick();
        Check(FileText() == beforeFail && !Logged("groups.txt saved: the change kept in memory"), "0.6.7 review N3: a tick while the disk still fails: the file stays as it was, quiet");
        ChartBridgeGroups.WriteForHarness = null;
        Clear(); Tick();
        Check(!FileText().Contains("\tbenched") && FileText().Contains("group\tg1\tLucid\ton\t-\t2000\teod\t3000\t50000\t-\t-\teval\t-\t6\n") && File.ReadAllText(p + ".good").Contains("group\tg1\tLucid\ton\t-\t2000\teod\t3000\t50000\t-\t-\teval\t-\t6\n") && !File.ReadAllText(p + ".good").Contains("\tbenched") &&
              Logged("NOTE: groups: groups.txt saved: the change kept in memory after the failed write is in the file now"),
              "0.6.7 review N3: the disk back: the next tick writes the kept changes with no other change (SIM-A off the bench, risk 6), the all-clear sent: " + FileText().Replace("\t", "<TAB>"));
        string afterTick = FileText();
        Func<int> savedNotes = () => { lock (NinjaTrader.Code.Output.Lines) return NinjaTrader.Code.Output.Lines.Count(x => x.Contains("groups.txt saved: the change kept in memory")); };
        int notes0 = savedNotes();
        DateTime written = File.GetLastWriteTimeUtc(p);   // the tick must not touch groups.txt again
        Clear(); Tick();
        Check(FileText() == afterTick && File.GetLastWriteTimeUtc(p) == written && savedNotes() == notes0 && notes0 == 1, "0.6.7 review N3: once saved, the tick writes nothing more and says nothing (" + notes0 + " all-clear)");
        Clear(); G("groupSave", "{\"type\":\"groupSave\",\"cid\":\"s\",\"group\":\"g1\",\"name\":\"Lucid\",\"riskPct\":5}");
        Check(Rejection() == "" && !FileText().Contains("\tbenched") && FileText().Contains("group\tg1\tLucid\ton\t-\t2000\teod\t3000\t50000\t-\t-\teval\t-\t5\n") && ChartBridgeGroups.GroupsJson().Contains("\"riskPct\":5,"),
              "0.6.7: risk back to 5 for the checks below: " + FileText().Replace("\t", "<TAB>"));
        // a group made on the panel: a name and a Type, no rules of its own
        Clear(); G("groupSave", "{\"type\":\"groupSave\",\"cid\":\"s\",\"name\":\"Apex\",\"accountType\":\"funded\",\"riskPct\":4}");
        Check(Rejection() == "" && FileText().Contains("group\tg2\tApex\ton\t-\t-\t-\t-\t-\t-\t-\tfunded\t-\t4\n"), "0.6.7: a new group with no rules: size, drawdown and type \"-\": " + FileText().Replace("\t", "<TAB>"));
        Check(ChartBridgeGroups.GroupsJson().Contains("\"name\":\"Apex\",\"noHedge\":true,\"dailyLoss\":null,\"drawdown\":null,\"drawdownType\":null,"), "0.6.7: the groups message: its rules null");
        Clear(); G("accountGroup", Join("SIM-C", "\"g2\"", null));
        Check(Rejection().Contains("SIM-C has no account type: set its type on The Desk first") && ChartBridgeGroups.GroupOf("SIM-C") == null, "0.6.7: an account with no rules cannot join a group with none: " + Rejection());
        Clear(); G("accountGroup", JoinRules("SIM-C", "\"g2\"", null, R("25000", "500", "1000", "intraday", "25100", "1250", ",\"typeId\":\"made-up-25k\"")));
        Check(Rejection() == "" && ChartBridgeGroups.GroupOf("SIM-C") == "g2" && Entry(AccountsNow(), "SIM-C").Contains("\"group\":\"g2\""), "0.6.7: with its rules from its type it joins: " + Rejection());
        Restart();
        Check(!ChartBridgeGroups.FileUnreadable() && ChartBridgeGroups.GroupOf("SIM-C") == "g2", "0.6.7: a group with no rules reads back after a restart");
        Clear(); G("groupDelete", "{\"type\":\"groupDelete\",\"cid\":\"d\",\"group\":\"g2\"}");
        Check(Rejection() == "" && ChartBridgeGroups.GroupOf("SIM-C") == null, "0.6.7: Delete group");
        Flat();
    }

    static void GroupEntries()
    {
        Flat();
        ChartBridgeGroups.GapMs = 1e12;
        Func<int> All = () => Submits(simA) + Submits(simB) + Submits(simC) + Submits(simD);
        int s0 = All(), a0 = Submits(simA), b0 = Submits(simB), c0 = Submits(simC), d0 = Submits(simD);
        string p = Path.Combine(folder, "groups.txt"), mp = Path.Combine(folder, "account-marks.txt");
        Gone(p); Gone(mp);
        File.WriteAllText(p, ChartBridgeGroups.Header + "\n#\ngroup\tg1\tLucid\ton\t-\t2000\teod\t3000\t50000\t-\t-\teval\t-\t10\n");
        ClockEt(2026, 10, 20, 9, 0); Restart();
        foreach (Account a in new[] { simA, simB, simC, simD }) a.Connection.Status = ConnectionStatus.Connected;
        ClockEt(2026, 10, 19, 18, 1);
        Money(simA, 150500, 0, 0); Money(simB, 50500, 0, 0); Money(simC, 25000, 0, 0); Money(simD, 50000, 0, 0);
        Clear(); G("accountGroup", JoinRules("SIM-A", "\"g1\"", "151000", R("150000", "0", "4500", "eod", "150100", "9000", ",\"maxMinis\":10,\"maxMicros\":100")));
        G("accountGroup", JoinRules("SIM-B", "\"g1\"", "51000", R("50000", "0", "2000", "eod", "50100", "3000", ",\"maxMinis\":4,\"maxMicros\":40")));
        G("accountGroup", JoinRules("SIM-C", "\"g1\"", null, R("25000", "500", "1000", "intraday", "25100", "1250", ",\"maxMinis\":2,\"maxMicros\":20")));
        G("accountGroup", JoinRules("SIM-D", "\"g1\"", null, R("50000", "0", "2000", "eod", "0", "3000", "")));   // 0.6.7: a group's own rules size no member, so SIM-D has its own (the group's numbers)
        Tick();   // the session's day start at 18:01 ET (on time: the computed P&L counts)
        ClockEt(2026, 10, 20, 10, 0); Tick();
        Check(Rejection() == "" && ChartBridgeGroups.GroupOf("SIM-D") == "g1", "GE setup: Lucid (risk 10%) with SIM-A 150K, SIM-B 50K, SIM-C 25K intraday (each its own rules) and SIM-D (the group's rules)");
        // the preview: NQ, a 20 tick stop: $100 a contract
        Clear(); GP("groupPreview", GE("groupPreview", "buy", "market", "{\"stop\":20,\"target\":40}", ""));
        string pv = Last("groupPreview");
        Check(pv.StartsWith("{\"type\":\"groupPreview\",\"cid\":\"ge\",\"group\":\"g1\",\"name\":\"Lucid\",\"root\":\"NQ\",\"side\":\"buy\",\"kind\":\"market\",\"stopTicks\":20,\"riskPct\":10,\"members\":["), "GE preview: the group, the stop and the risk: " + pv);
        Check(Seat(pv, "SIM-A") == "{\"account\":\"SIM-A\",\"size\":4,\"risk\":400,\"budget\":450,\"out\":null}" && Seat(pv, "SIM-B") == "{\"account\":\"SIM-B\",\"size\":2,\"risk\":200,\"budget\":200,\"out\":null}" &&
              Seat(pv, "SIM-C") == "{\"account\":\"SIM-C\",\"size\":1,\"risk\":100,\"budget\":100,\"out\":null}" && Seat(pv, "SIM-D") == "{\"account\":\"SIM-D\",\"size\":2,\"risk\":200,\"budget\":200,\"out\":null}",
              "GE sizes: 10% of each max loss ($450, $200, $100, $200) / $100 a contract = 4, 2, 1, 2 (SIM-D on the group's $2,000): " + pv);
        Check(All() == s0, "GE preview: nothing is placed");
        // the guards: the cap (maxQty.NQ 9) and the max size (SIM-C 2 minis) at a 4 tick stop ($20 a contract)
        Clear(); GP("groupPreview", GE("groupPreview", "buy", "market", "{\"stop\":4,\"target\":8}", ""));
        pv = Last("groupPreview");
        Check(Seat(pv, "SIM-A").Contains("\"size\":9,\"risk\":180,") && Seat(pv, "SIM-C").Contains("\"size\":2,\"risk\":40,") && Seat(pv, "SIM-B").Contains("\"size\":4,"),
              "GE guards: SIM-A 450/20 = 22, its max 10 minis, then the cap of 9 (maxQty.NQ, the hard ceiling); SIM-C 5, its max 2 minis; SIM-B 10, its max 4: " + pv);
        // rounds to 0: a 50 tick stop ($250 a contract) is more than SIM-B's $200
        Clear(); GP("groupPreview", GE("groupPreview", "buy", "market", "{\"stop\":50,\"target\":0}", ""));
        pv = Last("groupPreview");
        Check(Seat(pv, "SIM-B") == "{\"account\":\"SIM-B\",\"size\":0,\"risk\":0,\"budget\":200,\"out\":\"its risk $200 (10% of its max loss $2,000) is less than one contract's stop ($250 at 50 ticks)\"}" && Seat(pv, "SIM-A").Contains("\"size\":1,"),
              "GE rounds to 0: SIM-B sits out and says why; SIM-A 450/250 = 1: " + pv);
        // the room caps: SIM-B's room to its floor 150 (equity 49150, floor 49000), SIM-C's daily room 80 (lost 420 of 500)
        Money(simB, 49150, 0, 0); Money(simC, 24580, 0, 0); Tick();
        Clear(); GP("groupPreview", GE("groupPreview", "buy", "market", "{\"stop\":20,\"target\":40}", ""));
        pv = Last("groupPreview");
        Check(Seat(pv, "SIM-B").Contains("\"size\":1,\"risk\":100,") , "GE room cap: SIM-B $200 would be 2, its room to the floor $150 holds it to 1: " + Seat(pv, "SIM-B"));
        Check(Seat(pv, "SIM-C").Contains("\"size\":0,") && Seat(pv, "SIM-C").Contains("its daily room $80 is less than one contract's stop ($100)"), "GE daily room: SIM-C sits out, its daily room $80: " + Seat(pv, "SIM-C"));
        // a room not known: SIM-D not connected
        simD.Connection.Status = ConnectionStatus.Disconnected;
        Clear(); GP("groupPreview", GE("groupPreview", "buy", "market", "{\"stop\":20,\"target\":40}", ""));
        pv = Last("groupPreview");
        Check(Seat(pv, "SIM-D").Contains("\"size\":0,") && Seat(pv, "SIM-D").Contains("\"out\":\"it is not connected\""), "GE 0.6.6: SIM-D not connected sits out and says so (no longer as a room not known): " + Seat(pv, "SIM-D"));
        // 0.6.6 (Anthony's ruling on the review, "size it anyway"): a room not known (the pure sizing): sized by its risk and its max
        // only, with a note; never 0 for that
        { double bg; string why, note; int sz = ChartBridgeOrders.GroupSize(10, 2000, 20, 5, -1, "", 9, "cap", 0, null, "made up: no high known", false, null, null, 0, null, out bg, out why, out note);
          Check(sz == 2 && why == null && note == "room unknown: sized by risk only (its room to the floor: made up: no high known)", "GE 0.6.6: room to the floor not known: sized by risk (2), a quiet note: " + sz + " " + note);
          sz = ChartBridgeOrders.GroupSize(10, 2000, 20, 5, 1, "1 minis", 9, "cap", 0, 1500, null, true, null, "made up", 0, null, out bg, out why, out note);
          Check(sz == 1 && note != null && note.StartsWith("room unknown: sized by risk only (its daily room"), "GE 0.6.6: daily room not known: sized by risk, the firm max still caps (1): " + sz + " " + note);
          sz = ChartBridgeOrders.GroupSize(10, 2000, 20, 5, -1, "", 9, "cap", 0, 150, null, false, null, null, null, "made up", out bg, out why, out note);
          Check(sz == 1 && note != null && note.StartsWith("open stop risk unknown"), "GE 0.6.6: open risk not known, room 150 known: its own stop still capped by the room (1): " + sz + " " + note); }
        simD.Connection.Status = ConnectionStatus.Connected;
        Money(simB, 50500, 0, 0); Money(simC, 25000, 0, 0); Tick();
        // refusals: no stop, no bracket, risk off, a bad sizes list
        foreach (string[] x in new[] {
            new[] { GE("groupPreview", "buy", "market", "{\"stop\":0,\"target\":40}", ""), "a group entry needs a stop: each member is sized from its stop loss (set the bracket's stop)" },
            new[] { GE("groupPreview", "buy", "market", null, ""), "a group entry needs a stop" },
            new[] { GE("groupOrder", "buy", "market", null, ",\"sizes\":\"SIM-A:4,SIM-B:2,SIM-C:1,SIM-D:2\""), "a group entry needs a stop" },
            new[] { GE("groupPreview", "buy", "market", "{\"stop\":20,\"target\":40}", ",\"qty\":3"), "unknown key \\\"qty\\\"" },
            new[] { GE("groupOrder", "buy", "market", "{\"stop\":20,\"target\":40}", ",\"sizes\":\"SIM-A:4,SIM-B:2\""), "the group's accounts changed since the preview (SIM-A, SIM-B, SIM-C, SIM-D now, SIM-A, SIM-B confirmed)" },
            new[] { GE("groupOrder", "buy", "market", "{\"stop\":20,\"target\":40}", ",\"sizes\":\"SIM-A:5,SIM-B:2,SIM-C:1,SIM-D:2\""), "the sizes changed since the preview (SIM-A 5 confirmed, 4 now): nothing was sent" },
            new[] { GE("groupOrder", "buy", "market", "{\"stop\":20,\"target\":40}", ",\"sizes\":\"four\""), "sizes must be the sizes confirmed" } })
        {
            Clear(); GP(x[0].Contains("groupOrder") ? "groupOrder" : "groupPreview", x[0]);
            Check(Rejection().Contains(x[1]) && All() == s0, "GE refused, nothing placed: " + x[1] + " (" + Rejection() + ")");
        }
        // the entry: the sizes confirmed, one entry with its bracket on each member
        Clear(); GP("groupOrder", GE("groupOrder", "buy", "market", "{\"stop\":20,\"target\":40}", ",\"sizes\":\"SIM-A:4,SIM-B:2,SIM-C:1,SIM-D:2\""));
        string gp = Last("groupPlaced");
        Func<Account, Order> last = a => a.Orders.LastOrDefault();
        Check(Rejection() == "" && gp.Contains("\"placed\":4,") && Submits(simA) == a0 + 1 && Submits(simB) == b0 + 1 && Submits(simC) == c0 + 1 && Submits(simD) == d0 + 1 &&
              last(simA).Quantity == 4 && last(simB).Quantity == 2 && last(simC).Quantity == 1 && last(simD).Quantity == 2 && last(simA).Name.EndsWith(" s20 t40") && last(simA).OrderType == OrderType.Market && last(simA).Instrument == nq,
              "GE placed: NQ market 4, 2, 1, 2, each with its own bracket (s20 t40): " + gp);
        Check(Logged("group entry on Lucid: buy NQ market, stop 20 ticks, risk 10%: SIM-A 4 ($400); SIM-B 2 ($200); SIM-C 1 ($100); SIM-D 2 ($200)"), "GE: the Output window says each member's size and risk");
        s0 = All();
        // an add: sized the same way from the add's own stop, what each holds counted against its max size and the cap
        Flat();
        ChartBridgeOrders.NoteLast("NQ", 25000);
        Pos(simA, nq, 4); Pos(simB, nq, 2);
        Clear(); GP("groupPreview", GE("groupPreview", "buy", "limit", "{\"stop\":4,\"target\":8}", ",\"price\":24990"));
        Check(Seat(Last("groupPreview"), "SIM-A").Contains("\"size\":5,") && Seat(Last("groupPreview"), "SIM-A").Contains("\"note\":\"open stop risk unknown: its room caps this entry's own stop only (it holds 4 NQ with no working stop for 4 of them)\""), "GE 0.6.6: a position with no working stop: its open stop risk is not known, sized anyway with a note: " + Seat(Last("groupPreview"), "SIM-A"));
        Manual(simA, nq, OrderAction.Sell, OrderType.StopMarket, 4, null, "typed stop A"); Manual(simB, nq, OrderAction.Sell, OrderType.StopMarket, 2, null, "typed stop B");
        Clear(); GP("groupPreview", GE("groupPreview", "buy", "limit", "{\"stop\":4,\"target\":8}", ",\"price\":24990"));
        pv = Last("groupPreview");
        Check(Seat(pv, "SIM-A").Contains("\"size\":5,") && Seat(pv, "SIM-B").Contains("\"size\":2,"), "GE add: SIM-A long 4: its max 10 less 4 = 6, the cap 9 less 4 = 5; SIM-B long 2: its max 4 less 2 = 2: " + pv);
        Pos(simB, nq, 4); simB.Orders.Last().Quantity = 4;
        Clear(); GP("groupPreview", GE("groupPreview", "buy", "limit", "{\"stop\":4,\"target\":8}", ",\"price\":24990"));
        Check(Seat(Last("groupPreview"), "SIM-B").Contains("it is at its max size (4 minis / 40 micros; it holds or has working 4 in mini equivalents, every instrument)"), "GE add: SIM-B at its max size sits out: " + Seat(Last("groupPreview"), "SIM-B"));
        // answer 4: the room cap counts ALL the open stop risk on that side: SIM-B room 650 (equity 49650, floor 49000), long 1 NQ with its
        // stop 25 points under the last price ($500): (650 - 500) / $100 = 1, where the room alone would give 2
        Flat();
        Money(simB, 49650, 0, 0); Tick();
        Clear(); GP("groupPreview", GE("groupPreview", "buy", "market", "{\"stop\":20,\"target\":40}", ""));
        Check(Seat(Last("groupPreview"), "SIM-B").Contains("\"size\":2,"), "GE answer 4: flat, room 650: 2 (its risk $200): " + Seat(Last("groupPreview"), "SIM-B"));
        Pos(simB, nq, 1); Order bs = Manual(simB, nq, OrderAction.Sell, OrderType.StopMarket, 1, null, "typed stop B"); bs.StopPrice = 24975;
        Clear(); GP("groupPreview", GE("groupPreview", "buy", "market", "{\"stop\":20,\"target\":40}", ""));
        Check(Seat(Last("groupPreview"), "SIM-B").Contains("\"size\":1,\"risk\":100,"), "GE answer 4: long 1 at a stop $500 away: (650 - 500) / 100 = 1: " + Seat(Last("groupPreview"), "SIM-B"));
        bs.StopPrice = 24965;
        Clear(); GP("groupPreview", GE("groupPreview", "buy", "market", "{\"stop\":20,\"target\":40}", ""));
        Check(Seat(Last("groupPreview"), "SIM-B").Contains("its room to the floor $650 less its open stop risk $700 is less than one contract's stop ($100)"), "GE answer 4: a stop $700 away leaves no room: it sits out and says why: " + Seat(Last("groupPreview"), "SIM-B"));
        bs.StopPrice = 25010;
        Clear(); GP("groupPreview", GE("groupPreview", "buy", "market", "{\"stop\":20,\"target\":40}", ""));
        Check(Seat(Last("groupPreview"), "SIM-B").Contains("\"size\":2,"), "GE answer 4: a stop past the price in profit risks nothing: 2: " + Seat(Last("groupPreview"), "SIM-B"));
        Flat();
        Money(simB, 50500, 0, 0); Tick();
        // answer 2: an Order Strategy with a group entry: its stop (20 ticks) sizes each member as a bracket stop of 20 does
        ChartBridgeOrders.LoadPlansNow();
        ChartBridgeSwitches.Note("strategies", "On");
        string strat = ",\"strategy\":{\"name\":\"Scalp\",\"stop\":20,\"t1\":40,\"t1Share\":100}";
        Clear(); GP("groupPreview", GE("groupPreview", "buy", "market", null, strat));
        pv = Last("groupPreview");
        Check(Rejection() == "" && pv.Contains("\"stopTicks\":20,") && Seat(pv, "SIM-A").Contains("\"size\":4,") && Seat(pv, "SIM-B").Contains("\"size\":2,") && Seat(pv, "SIM-C").Contains("\"size\":1,") && Seat(pv, "SIM-D").Contains("\"size\":2,"),
              "GE answer 2: a strategy's stop of 20 ticks sizes each member (4, 2, 1, 2): " + pv + Rejection());
        Clear(); GP("groupPreview", GE("groupPreview", "buy", "market", "{\"stop\":20,\"target\":40}", strat));
        Check(Rejection().Contains("bracket and strategy on one order are refused"), "GE: a bracket and a strategy together: refused: " + Rejection());
        int sa = Submits(simA);
        Clear(); GP("groupOrder", GE("groupOrder", "buy", "market", null, strat + ",\"sizes\":\"SIM-A:4,SIM-B:2,SIM-C:1,SIM-D:2\""));
        Check(Rejection() == "" && Last("groupPlaced").Contains("\"placed\":4,") && Submits(simA) == sa + 1 && simA.Orders.Last().Quantity == 4 && simA.Orders.Last().Name.Contains(" sg s20"),
              "GE answer 2: placed with the strategy on every member (its own managed entry, \"sg s20\"): " + Last("groupPlaced") + " " + simA.Orders.Last().Name);
        ChartBridgeSwitches.Note("strategies", "off");
        // answer 1 (the page moves a group stop by one change per member, to the same price): each change is the single path's. Three
        // members' stops at 24980; SIM-C's has already traded (filled): its change is refused as on one account, the others move
        Flat();
        Pos(simA, nq, 1); Pos(simB, nq, 1); Pos(simC, nq, 1);
        Order oa = PlaceStop(simA), ob = PlaceStop(simB), oc = PlaceStop(simC);
        oc.OrderState = OrderState.Filled; Pos(simC, nq, 0);
        string[] ids = new[] { oa, ob, oc }.Select(o => (string)typeof(ChartBridgeOrders).GetMethod("IdFor", PS).Invoke(null, new object[] { o })).ToArray();
        List<string> res = new List<string>();
        foreach (string id in ids) { Clear(); lock (page.Actions) page.Actions.Clear(); ChartBridgeOrders.OnMessage(page, "change", "{\"type\":\"change\",\"cid\":\"m\",\"id\":\"" + id + "\",\"price\":24985}"); res.Add(Rejection()); }
        Check(res[0] == "" && res[1] == "" && oa.StopPriceChanged == 24985 && ob.StopPriceChanged == 24985 && res[2].Contains("that order is no longer working") && oc.StopPriceChanged != 24985,
              "GE answer 1: the group's stops to one price: SIM-A and SIM-B moved to 24985, SIM-C's stop already traded is refused as on one account (" + string.Join(" | ", res) + ")");
        // review 2: the names go with the sizes: the same sizes in another order is refused whole
        Flat();
        s0 = All();
        Clear(); GP("groupOrder", GE("groupOrder", "buy", "market", "{\"stop\":20,\"target\":40}", ",\"sizes\":\"SIM-B:2,SIM-A:4,SIM-C:1,SIM-D:2\""));
        Check(Rejection().Contains("the group's accounts changed since the preview (SIM-A, SIM-B, SIM-C, SIM-D now, SIM-B, SIM-A, SIM-C, SIM-D confirmed)") && All() == s0, "GE review 2: names and sizes compared; another order refused whole: " + Rejection());
        // review 1a: a working entry counts at its own stop: SIM-B (room 650) with a resting buy limit 1 NQ, bracket stop 100 ticks ($500)
        Money(simB, 49650, 0, 0); Tick();
        Clear(); O(Order("SIM-B", "NQ", "\"side\":\"buy\",\"kind\":\"limit\",\"qty\":1,\"price\":24900,\"bracket\":{\"stop\":100,\"target\":0}"));
        Check(Rejection() == "", "GE review 1a setup: a resting buy limit 1 NQ on SIM-B with a 100 tick stop: " + Rejection());
        Clear(); GP("groupPreview", GE("groupPreview", "buy", "market", "{\"stop\":20,\"target\":40}", ""));
        Check(Seat(Last("groupPreview"), "SIM-B").Contains("\"size\":1,"), "GE review 1a: the working entry's $500 stop risk counts: (650 - 500) / 100 = 1: " + Seat(Last("groupPreview"), "SIM-B"));
        Flat();
        Manual(simB, nq, OrderAction.Buy, OrderType.Limit, 2, null, "typed entry");
        Clear(); GP("groupPreview", GE("groupPreview", "buy", "market", "{\"stop\":20,\"target\":40}", ""));
        Check(Seat(Last("groupPreview"), "SIM-B").Contains("\"size\":2,") && Seat(Last("groupPreview"), "SIM-B").Contains("(a working buy limit 2 NQ has no stop ChartBridge knows)"), "GE review 1a (0.6.6): an entry with no stop ChartBridge knows: sized anyway, the note says why: " + Seat(Last("groupPreview"), "SIM-B"));
        Flat();
        // review 5: both sides: SIM-B short 1 NQ with its buy stop 25 points above ($500) counts for a buy entry too
        Pos(simB, nq, -1); Order ss = Manual(simB, nq, OrderAction.Buy, OrderType.StopMarket, 1, null, "typed stop"); ss.StopPrice = 25025;
        Clear(); GP("groupPreview", GE("groupPreview", "buy", "market", "{\"stop\":20,\"target\":40}", ""));
        Check(Seat(Last("groupPreview"), "SIM-B").Contains("\"size\":1,"), "GE review 5: a short's stop risk ($500) counts for a buy entry: 1: " + Seat(Last("groupPreview"), "SIM-B"));
        Flat();
        // review 5: another contract month is measured from its own price: none known, it sits out
        Instrument nqSep = new Instrument { FullName = "NQ 09-26", MasterInstrument = new MasterInstrument { Name = "NQ", TickSize = 0.25, PointValue = 20 } };
        Pos(simB, nqSep, 1); Manual(simB, nqSep, OrderAction.Sell, OrderType.StopMarket, 1, null, "typed stop");
        Clear(); GP("groupPreview", GE("groupPreview", "buy", "market", "{\"stop\":20,\"target\":40}", ""));
        Check(Seat(Last("groupPreview"), "SIM-B").Contains("\"size\":2,") && Seat(Last("groupPreview"), "SIM-B").Contains("(no recent price for NQ 09-26 to measure its stops from)"), "GE review 5 (0.6.6): another contract month with no price: sized anyway with the note: " + Seat(Last("groupPreview"), "SIM-B"));
        simB.Positions.Clear(); Flat();
        Money(simB, 50500, 0, 0); Tick();
        // review 3: the max size counts every instrument in mini equivalents: SIM-B (4 minis) holds 30 MNQ (3 minis) with a stop: NQ 1 left
        ChartBridgeOrders.NoteLast("MNQ", 25000);
        Pos(simB, mnq, 30); Manual(simB, mnq, OrderAction.Sell, OrderType.StopMarket, 30, null, "typed stop").StopPrice = 24995;
        Clear(); GP("groupPreview", GE("groupPreview", "buy", "market", "{\"stop\":20,\"target\":40}", ""));
        Check(Seat(Last("groupPreview"), "SIM-B").Contains("\"size\":1,"), "GE review 3: 30 MNQ held is 3 of its 4 minis: 1 NQ left: " + Seat(Last("groupPreview"), "SIM-B"));

        Pos(simB, mnq, 40); simB.Orders.Last().Quantity = 40;
        Clear(); GP("groupPreview", GE("groupPreview", "buy", "market", "{\"stop\":20,\"target\":40}", ""));
        Check(Seat(Last("groupPreview"), "SIM-B").Contains("it is at its max size (4 minis / 40 micros; it holds or has working 4 in mini equivalents, every instrument)"), "GE review 3: 40 MNQ is its 4 minis: no NQ: " + Seat(Last("groupPreview"), "SIM-B"));
        Flat();
        // review 6: a strategy's stop-limit ticks size too (20 + 4 = 24 ticks)
        ChartBridgeSwitches.Note("strategies", "On");
        Clear(); GP("groupPreview", GE("groupPreview", "buy", "market", null, ",\"strategy\":{\"name\":\"Scalp\",\"stop\":20,\"stopLimit\":4,\"t1\":40,\"t1Share\":100}"));
        Check(Last("groupPreview").Contains("\"stopTicks\":24,") && Seat(Last("groupPreview"), "SIM-A").Contains("\"size\":3,"), "GE review 6: a stop-limit strategy sizes from 24 ticks: SIM-A 450 / 120 = 3: " + Last("groupPreview") + Rejection());
        ChartBridgeSwitches.Note("strategies", "off");
        // review 7: the bracket's cap (maxBracketTicks) refuses a preview PlaceOrder would refuse
        ChartBridgeOrders.ReadConfig("maxBracketTicks", "50");
        Clear(); GP("groupPreview", GE("groupPreview", "buy", "market", "{\"stop\":60,\"target\":0}", ""));
        Check(Rejection().Contains("bracket ticks must be from 0 to 50 (maxBracketTicks in config.txt)"), "GE review 7: a stop over maxBracketTicks: refused at the preview: " + Rejection());
        ChartBridgeOrders.ReadConfig("maxBracketTicks", "0");
        // review 4: the bot's account sits out, and the groups message names it (tradeOut) for the page
        FieldInfo botAcct = typeof(ChartBridgeBot).GetField("account", PS);
        object botWas = botAcct.GetValue(null);
        ChartBridgeSwitches.Note("bot", "On"); botAcct.SetValue(null, "SIM-D");
        Clear(); GP("groupPreview", GE("groupPreview", "buy", "market", "{\"stop\":20,\"target\":40}", ""));
        Check(Seat(Last("groupPreview"), "SIM-D").Contains("SIM-D is the bot's account") && ChartBridgeGroups.GroupsJson().Contains("\"tradeOut\":[{\"account\":\"SIM-D\",\"why\":\"SIM-D is the bot's account\"}]"),
              "GE review 4: the bot's account sits out, named in the groups message's tradeOut: " + Seat(Last("groupPreview"), "SIM-D"));
        botAcct.SetValue(null, botWas); ChartBridgeSwitches.Note("bot", "off");
        // re-review 1: an OCO order on the ADDING side counts (a typed buy limit pair while long 1, no stop known: it sits out); a closing
        // side OCO set (a typed stop and target on the long) is one exit, so the long alone counts
        Flat();
        Pos(simB, nq, 1);
        Manual(simB, nq, OrderAction.Sell, OrderType.StopMarket, 1, "x1", "typed stop").StopPrice = 24990;
        Manual(simB, nq, OrderAction.Sell, OrderType.Limit, 1, "x1", "typed target").LimitPrice = 25040;
        Clear(); GP("groupPreview", GE("groupPreview", "buy", "market", "{\"stop\":20,\"target\":40}", ""));
        Check(Seat(Last("groupPreview"), "SIM-B").Contains("\"size\":2,"), "GE re-review 1: a closing side OCO stop and target are one exit (the long's $200 stop risk, room 1500): 2: " + Seat(Last("groupPreview"), "SIM-B"));
        Manual(simB, nq, OrderAction.Buy, OrderType.Limit, 1, "y1", "typed entry a"); Manual(simB, nq, OrderAction.Buy, OrderType.StopMarket, 1, "y1", "typed entry b").StopPrice = 25050;
        Clear(); GP("groupPreview", GE("groupPreview", "buy", "market", "{\"stop\":20,\"target\":40}", ""));
        Check(Seat(Last("groupPreview"), "SIM-B").Contains("\"size\":1,") && Seat(Last("groupPreview"), "SIM-B").Contains("(a working buy limit 1 NQ has no stop ChartBridge knows)"), "GE re-review 1 (0.6.6): an adding side OCO entry counts, no stop known: sized anyway (1) with the note: " + Seat(Last("groupPreview"), "SIM-B"));
        Flat();
        // 0.6.6 (Anthony's ruling on the review, "10 micros = 1 mini"): one combined rule whatever the entry's instrument: after the
        // order the total in mini equivalents (held and working, every instrument) at most maxMinis, and in micro equivalents at most
        // maxMicros. 4 minis / 20 micros, holding 2 NQ (20 micro equivalents): neither an NQ nor an MNQ entry has room
        G("memberRules", MR("SIM-B", R("50000", "0", "2000", "eod", "50100", "3000", ",\"maxMinis\":4,\"maxMicros\":20")));
        Pos(simB, nq, 2); Manual(simB, nq, OrderAction.Sell, OrderType.StopMarket, 2, null, "typed stop").StopPrice = 24995;
        Clear(); GP("groupPreview", GE("groupPreview", "buy", "market", "{\"stop\":20,\"target\":40}", ""));
        Check(Seat(Last("groupPreview"), "SIM-B").Contains("it is at its max size (4 minis / 20 micros; it holds or has working 2 in mini equivalents, every instrument)"), "GE 0.6.6: 4 minis / 20 micros holding 2 NQ: an NQ entry is over the 20 micro equivalents: it sits out: " + Seat(Last("groupPreview"), "SIM-B"));
        Clear(); GP("groupPreview", GE("groupPreview", "buy", "market", "{\"stop\":20,\"target\":40}", "").Replace("\"root\":\"NQ\"", "\"root\":\"MNQ\""));
        Check(Seat(Last("groupPreview"), "SIM-B").Contains("it is at its max size (4 minis / 20 micros;"), "GE 0.6.6: and an MNQ entry too: " + Seat(Last("groupPreview"), "SIM-B"));
        Flat();
        // the reviewer's case, 2 minis / 40 micros: holding 15 MNQ, an NQ entry has none left (1.5 + 1 is over 2 minis); holding 1 NQ,
        // an MNQ entry has 10 (1 + 15 x 0.1 would be over 2 minis as well): the same answer whichever came first
        G("memberRules", MR("SIM-B", R("50000", "0", "2000", "eod", "50100", "3000", ",\"maxMinis\":2,\"maxMicros\":40")));
        ChartBridgeOrders.ReadConfig("maxQty.MNQ", "99");
        string mnqGe = GE("groupPreview", "buy", "market", "{\"stop\":4,\"target\":8}", "").Replace("\"root\":\"NQ\"", "\"root\":\"MNQ\"");
        Clear(); GP("groupPreview", mnqGe);
        Check(Seat(Last("groupPreview"), "SIM-B").Contains("\"size\":20,"), "GE 0.6.6: 2 minis / 40 micros, flat: an MNQ entry takes 20 (2 minis is 20 micro equivalents): " + Seat(Last("groupPreview"), "SIM-B") + Rejection());
        Clear(); GP("groupPreview", GE("groupPreview", "buy", "market", "{\"stop\":4,\"target\":8}", ""));
        Check(Seat(Last("groupPreview"), "SIM-B").Contains("\"size\":2,"), "GE 0.6.6: 2 minis / 40 micros, flat: an NQ entry takes its 2 minis: " + Seat(Last("groupPreview"), "SIM-B"));
        Pos(simB, mnq, 15); Manual(simB, mnq, OrderAction.Sell, OrderType.StopMarket, 15, null, "typed stop").StopPrice = 24999;
        Clear(); GP("groupPreview", GE("groupPreview", "buy", "market", "{\"stop\":4,\"target\":8}", ""));
        Check(Seat(Last("groupPreview"), "SIM-B").Contains("it is at its max size (2 minis / 40 micros; it holds or has working 1.5 in mini equivalents, every instrument)"), "GE 0.6.6 review: holding 15 MNQ, an NQ entry would make 2.5 minis: it sits out: " + Seat(Last("groupPreview"), "SIM-B"));
        Flat(); simB.Positions.Clear();
        Pos(simB, nq, 1); Manual(simB, nq, OrderAction.Sell, OrderType.StopMarket, 1, null, "typed stop").StopPrice = 24999;
        Clear(); GP("groupPreview", mnqGe);
        Check(Seat(Last("groupPreview"), "SIM-B").Contains("\"size\":10,"), "GE 0.6.6 review: holding 1 NQ, an MNQ entry has 10 (15 would make 2.5 minis too): the same rule either way: " + Seat(Last("groupPreview"), "SIM-B"));
        Flat(); simB.Positions.Clear();
        // only micros set (40): an NQ entry converts (4 minis), holding nothing
        G("memberRules", MR("SIM-B", R("50000", "0", "2000", "eod", "50100", "3000", ",\"maxMicros\":40")));
        Clear(); GP("groupPreview", GE("groupPreview", "buy", "market", "{\"stop\":4,\"target\":8}", ""));
        Check(Seat(Last("groupPreview"), "SIM-B").Contains("\"size\":4,"), "GE 0.6.6: only 40 micros set: an NQ entry may take 4 (10 micros to a mini): " + Seat(Last("groupPreview"), "SIM-B"));
        ChartBridgeOrders.ReadConfig("maxQty.MNQ", "9");
        G("memberRules", MR("SIM-B", R("50000", "0", "2000", "eod", "50100", "3000", ",\"maxMinis\":4,\"maxMicros\":40")));
        Pos(simB, nq, 2); Manual(simB, nq, OrderAction.Sell, OrderType.StopMarket, 2, null, "typed stop").StopPrice = 24995;   // long 2 NQ again, for the exit below
        // re-review 3: a page market exit never waits on the group entry lock (an entry does)
        object gel = typeof(ChartBridgeOrders).GetField("GroupEntryLock", PS).GetValue(null);
        ManualResetEvent held = new ManualResetEvent(false), release = new ManualResetEvent(false);
        Thread holder = new Thread(() => { lock (gel) { held.Set(); release.WaitOne(3000); } });
        holder.Start(); held.WaitOne();
        int bx = Submits(simB);
        DateTime t0 = DateTime.UtcNow;
        Clear(); O(Order("SIM-B", "NQ", "\"side\":\"sell\",\"kind\":\"market\",\"qty\":1"));
        double waited = (DateTime.UtcNow - t0).TotalMilliseconds;
        release.Set(); holder.Join();
        Check(Submits(simB) == bx + 1 && waited < 1000, "GE re-review 3: a market exit went at once while a group entry held its lock (" + waited.ToString("0") + " ms; " + Rejection() + ")");
        Flat();
        // review 1b: two group entries at once (two windows): one lock from the sizing to the last order; SIM-B's room 250 takes 2 at
        // $100, so the second sees the first's working entries ($200 stop risk) and its sizes changed: refused whole
        Money(simB, 49250, 0, 0); Tick();
        s0 = All();
        string both = GE("groupOrder", "buy", "market", "{\"stop\":20,\"target\":40}", ",\"sizes\":\"SIM-A:4,SIM-B:2,SIM-C:1,SIM-D:2\"");
        Clear();
        Thread t1 = new Thread(() => ChartBridgeOrders.OnMessage(page, "groupOrder", both)), t2 = new Thread(() => ChartBridgeOrders.OnMessage(page, "groupOrder", both));
        lock (page.Actions) page.Actions.Clear();
        t1.Start(); t2.Start(); t1.Join(); t2.Join();
        int placedMsgs; string rej;
        lock (sent) { placedMsgs = sent.Count(m => m.StartsWith("{\"type\":\"groupPlaced\"")); rej = sent.LastOrDefault(m => m.StartsWith("{\"type\":\"reject\"")) ?? ""; }
        Check(placedMsgs == 1 && rej.Contains("the sizes changed since the preview (SIM-B 2 confirmed, 0 now)") && All() == s0 + 4, "GE review 1b: two at once: one placed, the other refused whole (" + rej + ")");
        Money(simB, 50500, 0, 0); Tick();
        // a member another lane trades sits out: the copier's leader
        Flat();
        // the group's risk off: refused whole
        Clear(); G("groupSave", Save(",\"group\":\"g1\"", "Lucid", "true", "0", "2000", "eod", "3000", "50000", "0").Replace("}", ",\"riskPct\":0}"));
        Clear(); GP("groupPreview", GE("groupPreview", "buy", "market", "{\"stop\":20,\"target\":40}", ""));
        Check(Rejection().Contains("group Lucid has no risk percent: set Risk % of max loss in Settings, Account groups"), "GE: risk off, refused: " + Rejection());
        // the one-direction check holds per member: SIM-A long, a sell group entry is refused on every member
        Clear(); G("groupSave", Save(",\"group\":\"g1\"", "Lucid", "true", "0", "2000", "eod", "3000", "50000", "0").Replace("}", ",\"riskPct\":10}"));
        Pos(simA, nq, 1);
        s0 = All();
        Clear(); GP("groupPreview", GE("groupPreview", "sell", "market", "{\"stop\":20,\"target\":40}", ""));
        string sizes = string.Join(",", new[] { "SIM-A", "SIM-B", "SIM-C", "SIM-D" }.Select(n => n + ":" + Regex.Match(Seat(Last("groupPreview"), n), "\"size\":([0-9]+)").Groups[1].Value));
        Clear(); GP("groupOrder", GE("groupOrder", "sell", "market", "{\"stop\":20,\"target\":40}", ",\"sizes\":\"" + sizes + "\""));
        gp = Last("groupPlaced");
        Check(All() == s0 && gp.Contains("refused: Group Lucid is long") , "GE: a sell while the group is long: every member refused by the one-direction check, said per member: " + gp);
        Flat();
        ChartBridgeGroups.GapMs = 10000;
        ClockEt(2026, 10, 14, 10, 0);
    }


    // ------------------------------------------------------------ 0.6.6 (Anthony 2026-10-20): the firm's limits on entries
    // "Only absolutely critical things should stop an account from trading." The page's entries: the firm's max contracts only (no
    // max typed: no check; never a room); the bot's, an agent's or a follower's: held only on a KNOWN breach (the max, the stop risk
    // plus the open stop risk past a known room, the daily loss reached today), with one riskAlert; not known lets it go.
    static string RiskAlerts() { lock (sent) return string.Join("\n", sent.Where(m => m.StartsWith("{\"type\":\"riskAlert\""))); }
    static int RiskAlertCount() { lock (sent) return sent.Count(m => m.StartsWith("{\"type\":\"riskAlert\"")); }
    static void FirmLimits()
    {
        Flat();
        ChartBridgeGroups.GapMs = 1e12;
        string p = Path.Combine(folder, "groups.txt"), mp = Path.Combine(folder, "account-marks.txt");
        Gone(p); Gone(mp);
        File.WriteAllText(p, ChartBridgeGroups.Header + "\n#\ngroup\tg1\tLucid\toff\t-\t2000\teod\t3000\t50000\t-\t-\teval\t-\t10\n");   // No hedging off: a flip is his to make
        ClockEt(2026, 10, 20, 9, 0); Restart();
        foreach (Account a in new[] { simA, simB, simC, simD }) a.Connection.Status = ConnectionStatus.Connected;
        ClockEt(2026, 10, 19, 18, 1);
        Money(simA, 150500, 0, 0); Money(simB, 50500, 0, 0); Money(simC, 25000, 0, 0); Money(simD, 50000, 0, 0);
        Clear(); G("accountGroup", JoinRules("SIM-B", "\"g1\"", "51000", R("50000", "0", "2000", "eod", "50100", "3000", ",\"maxMinis\":4,\"maxMicros\":40")));
        G("accountGroup", JoinRules("SIM-C", "\"g1\"", null, R("25000", "500", "1000", "intraday", "25100", "1250", ",\"maxMinis\":2,\"maxMicros\":20")));
        G("accountGroup", Join("SIM-D", "\"g1\"", null));
        Tick();
        ClockEt(2026, 10, 20, 10, 0); Tick();
        Check(Rejection() == "" && ChartBridgeGroups.GroupOf("SIM-B") == "g1", "LIM setup: SIM-B 50K (4 minis / 40 micros, room 1500), SIM-C 25K intraday (daily 500, 2 / 20), SIM-D on the group's rules (no max)");
        int b0 = Submits(simB);
        // the page: the firm's max contracts only
        Clear(); O(Order("SIM-B", "NQ", "\"side\":\"buy\",\"kind\":\"market\",\"qty\":5"));
        Check(Rejection().Contains("over SIM-B's max of 4 minis: this entry of 5 NQ would take it to 5 minis (it holds or has working 0, every instrument). Nothing was sent; 4 NQ at most") && Submits(simB) == b0,
              "LIM page: 5 NQ over the firm's 4 minis: refused with a short why, nothing sent: " + Rejection());
        Check(RiskAlertCount() == 0, "LIM page: his own refusal is the ticket's note, no alert");
        Clear(); O(Order("SIM-B", "NQ", "\"side\":\"buy\",\"kind\":\"market\",\"qty\":4"));
        Check(Rejection() == "" && Submits(simB) == b0 + 1, "LIM page: 4 NQ (the max) goes: " + Rejection());
        Flat(); Pos(simB, nq, 4);
        Clear(); O(Order("SIM-B", "NQ", "\"side\":\"buy\",\"kind\":\"limit\",\"qty\":1,\"price\":24990"));
        Check(Rejection().Contains("this entry of 1 NQ would take it to 5 minis (it holds or has working 4, every instrument). Nothing was sent\""), "LIM page: holding 4 NQ, an add of 1 is refused: " + Rejection());
        Clear(); O(Order("SIM-B", "MNQ", "\"side\":\"buy\",\"kind\":\"market\",\"qty\":1"));
        Check(Rejection().Contains("over SIM-B's max of 40 micros: this entry of 1 MNQ would take it to 41 micros (it holds or has working 40, every instrument)"), "LIM page: holding 4 NQ (40 micros), 1 MNQ against maxMicros: refused: " + Rejection());
        b0 = Submits(simB);
        Clear(); O(Order("SIM-B", "NQ", "\"side\":\"sell\",\"kind\":\"market\",\"qty\":4"));
        Check(Rejection() == "" && Submits(simB) == b0 + 1, "LIM page: an exit is never checked (sell 4 of the 4): " + Rejection());
        // 0.6.7: no hedging is always on, so a flip in a group is its one-direction check's; the firm's max on a flip is shown on SIM-A,
        // in no group with the same firm's rules (0.6.6: an account in no group may hold them)
        Flat(); Pos(simA, nq, 4);
        Clear(); G("memberRules", MR("SIM-A", R("50000", "0", "2000", "eod", "50100", "3000", ",\"maxMinis\":4,\"maxMicros\":40")));
        int a0 = Submits(simA);
        Clear(); O(Order("SIM-A", "NQ", "\"side\":\"sell\",\"kind\":\"market\",\"qty\":6"));
        Check(Rejection() == "" && Submits(simA) == a0 + 1, "LIM page: a flip counts only what it opens (sell 6 on long 4: short 2 of 4): " + Rejection());
        Flat(); Pos(simA, nq, 4);
        Clear(); O(Order("SIM-A", "NQ", "\"side\":\"sell\",\"kind\":\"market\",\"qty\":9"));
        Check(Rejection().Contains("this entry of 5 NQ would take it to 5 minis (it holds or has working 0, every instrument)") && Submits(simA) == a0 + 1, "LIM page: sell 9 on long 4 opens 5: refused: " + Rejection());
        Flat(); Pos(simB, nq, 4);
        Clear(); O(Order("SIM-B", "NQ", "\"side\":\"sell\",\"kind\":\"market\",\"qty\":6"));
        Check(Rejection().Contains("Group Lucid is long (SIM-B +4 NQ): a sell on SIM-B would hedge the group"), "0.6.7: the same flip on SIM-B in Lucid is refused by no hedging, always on: " + Rejection());
        Flat();
        int d0 = Submits(simD);
        Clear(); O(Order("SIM-D", "NQ", "\"side\":\"buy\",\"kind\":\"market\",\"qty\":9"));
        Check(Rejection() == "" && Submits(simD) == d0 + 1, "LIM page: no max typed (SIM-D): no check (9 NQ, the config cap): " + Rejection());
        Flat();
        // the review: the two readings disagree (NinjaTrader lists long 4 NQ, a sell fill of 4 not in its list yet: 0): a sell of 4
        // reduces by one reading, so it is never checked
        a0 = Submits(simA);   // 0.6.7: on SIM-A in no group (with the firm's rules), as the flips above
        Pos(simA, nq, 4);
        Dictionary<string, List<double[]>> moves = (Dictionary<string, List<double[]>>)typeof(ChartBridgeOrders).GetField("Moves", PS).GetValue(null);
        lock (moves) moves["SIM-A|" + nq.FullName] = new List<double[]> { new double[] { -4, ChartBridgeTime.NowUtcMs() } };
        Clear(); O(Order("SIM-A", "NQ", "\"side\":\"sell\",\"kind\":\"market\",\"qty\":4"));
        Check(Rejection() == "" && Submits(simA) == a0 + 1, "LIM page (the review): listed long 4, the other reading 0: Sell 4 is not refused: " + Rejection());
        Flat();
        // the reviewer's case on Anthony's own orders, 2 minis / 40 micros: holding 15 MNQ, a buy of 1 NQ; holding 1 NQ, a buy of 15
        // MNQ: both refused (2.5 minis), the same rule whichever came first
        G("memberRules", MR("SIM-B", R("50000", "0", "2000", "eod", "50100", "3000", ",\"maxMinis\":2,\"maxMicros\":40")));
        ChartBridgeOrders.ReadConfig("maxQty.MNQ", "99");
        Pos(simB, mnq, 15);
        Clear(); O(Order("SIM-B", "NQ", "\"side\":\"buy\",\"kind\":\"market\",\"qty\":1"));
        string r1 = Rejection();
        Flat(); Pos(simB, nq, 1);
        Clear(); O(Order("SIM-B", "MNQ", "\"side\":\"buy\",\"kind\":\"market\",\"qty\":15"));
        string r2 = Rejection();
        Check(r1.Contains("over SIM-B's max of 2 minis: this entry of 1 NQ would take it to 2.5 minis") && r2.Contains("over SIM-B's max of 2 minis: this entry of 15 MNQ would take it to 2.5 minis") && r2.Contains("10 MNQ at most"),
              "LIM page (Anthony's ruling, 10 micros = 1 mini): 15 MNQ then 1 NQ, and 1 NQ then 15 MNQ, both refused: " + r1 + " | " + r2);
        Flat();
        ChartBridgeOrders.ReadConfig("maxQty.MNQ", "9");
        G("memberRules", MR("SIM-B", R("50000", "0", "2000", "eod", "50100", "3000", ",\"maxMinis\":4,\"maxMicros\":40")));
        // the daily loss reached: one alert, then no machine entry for the rest of that trading day; his own orders still go
        Money(simC, 24400, 0, 0);
        Clear(); ChartBridgeLegion.Clear(); Tick(); Tick();
        // 0.8.0 (item 12, widened): the daily loss hit is on Legion's held list once, its own word (dailyLossHit), no root or size
        Check(Regex.IsMatch(ChartBridgeLegion.HeldJson(ChartBridgeLegion.NowMs()), "^\\[\\{\"at\":[0-9]+,\"last\":[0-9]+,\"n\":1,\"who\":\"the account\",\"account\":\"SIM-C\",\"root\":\"\",\"qty\":0,\"limit\":\"dailyLossHit\",\"why\":\"SIM-C reached its daily loss limit of \\$500.00 \\(daily room -\\$100.00\\)"),
              "LIM held (0.8.0): the daily loss hit on Legion's held list once (two ticks): " + ChartBridgeLegion.HeldJson(ChartBridgeLegion.NowMs()));
        Check(RiskAlertCount() == 1 && RiskAlerts().Contains("{\"type\":\"riskAlert\",\"kind\":\"dailyLoss\",\"account\":\"SIM-C\",\"text\":\"SIM-C reached its daily loss limit of $500.00 (daily room -$100.00): the bot, the agents and the copier send no new entry on it until the next trading day (18:00 ET). Your own orders are not held, and nothing was flattened.\"}"),
              "LIM daily: the room at -100: one riskAlert (two ticks): " + RiskAlerts());
        Check(simC.Calls.All(c => !c.StartsWith("flatten")) && simC.Orders.Count(o => o.OrderState == OrderState.Working) == 0, "LIM daily: nothing flattens or places anything on its own");
        int c0 = Submits(simC);
        Clear(); O(Order("SIM-C", "NQ", "\"side\":\"buy\",\"kind\":\"market\",\"qty\":1"));
        Check(Rejection() == "" && Submits(simC) == c0 + 1 && RiskAlertCount() == 0, "LIM daily: Anthony's own entry still goes (no daily room check on his orders): " + Rejection());
        Flat();
        Clear();
        ChartBridgeLegion.Clear();   // 0.8.0 (item 12): the held list from here
        string held = ChartBridgeOrders.MachineHold("the bot", "held", simC, "NQ", 1, 0, 100);
        Check(held == "SIM-C reached its daily loss today: no new entry from the bot, an agent or the copier until the next trading day (18:00 ET)" &&
              RiskAlerts().Contains("\"kind\":\"held\",\"account\":\"SIM-C\",\"text\":\"Held: the bot's entry on SIM-C: SIM-C reached its daily loss today"), "LIM machine: held after the daily loss, one alert: " + held + " " + RiskAlerts());
        Money(simC, 25000, 0, 0); Tick();
        Check(ChartBridgeOrders.MachineHold("agent manrae", "held", simC, "NQ", 1, 0, 100) != null, "LIM machine: still held when the room comes back that day (the open loss recovered)");
        ClockEt(2026, 10, 20, 18, 1); Tick();
        Clear();
        Check(ChartBridgeOrders.MachineHold("the bot", "held", simC, "NQ", 1, 0, 100) == null && RiskAlertCount() == 0, "LIM machine: the next trading day (18:01 ET) it trades again: " + Rejection());
        ClockEt(2026, 10, 21, 10, 0); Tick();
        // a known room: the stop risk plus the open stop risk past it holds the entry; not known lets it go
        Clear();
        held = ChartBridgeOrders.MachineHold("the bot", "held", simB, "NQ", 1, 0, 2000);
        Check(held == "its stop risk $2,000 is more than SIM-B's room to the floor $1,500" && RiskAlertCount() == 1, "LIM machine: a stop risk past the known room to the floor: held, one alert: " + held);
        Check(ChartBridgeOrders.MachineHold("the bot", "held", simB, "NQ", 1, 0, 1000) == null, "LIM machine: within the room: it goes");
        Check(ChartBridgeOrders.MachineHold("the bot", "held", simB, "NQ", 1, 0, null) == null, "LIM machine: its stop risk not known: it goes");
        Pos(simB, nq, 1); Manual(simB, nq, OrderAction.Sell, OrderType.StopMarket, 1, null, "typed stop").StopPrice = 24975;
        held = ChartBridgeOrders.MachineHold("the bot", "held", simB, "NQ", 1, 0, 1100);
        Check(held == "its stop risk $1,100 plus the open stop risk $500 is more than SIM-B's room to the floor $1,500", "LIM machine: the open stop risk counts (500 + 1100 past 1500): " + held);
        Check(ChartBridgeOrders.MachineHold("the bot", "held", simB, "NQ", 1, 0, 900) == null, "LIM machine: 500 + 900 within 1500: it goes");
        Flat(); Pos(simB, nq, 1);
        Check(ChartBridgeOrders.MachineHold("the bot", "held", simB, "NQ", 1, 0, 1400) == null, "LIM machine: a position with no stop (open risk not known): its own $1,400 within the room 1500 goes");
        held = ChartBridgeOrders.MachineHold("the bot", "held", simB, "NQ", 1, 0, 2000);
        Check(held == "its stop risk $2,000 alone (the open stop risk not known) is more than SIM-B's room to the floor $1,500", "LIM machine (the review): open risk not known, but its own $2,000 alone is past the known room: held: " + held);
        Flat();
        Money(simC, 24700, 0, 0); Tick();
        held = ChartBridgeOrders.MachineHold("the copier", "skipped", simC, "NQ", 1, 0, 400);
        Check(held == "its stop risk $400 is more than SIM-C's daily room $200" && RiskAlerts().Contains("\"kind\":\"skipped\",\"account\":\"SIM-C\",\"text\":\"Copier: SIM-C skipped this copy: its stop risk $400"), "LIM machine: past the known daily room: a follower skips this copy, one alert: " + held);
        Money(simC, 25000, 0, 0); Tick();
        held = ChartBridgeOrders.MachineHold("the bot", "held", simB, "NQ", 5, 0, null);
        Check(held != null && held.StartsWith("over SIM-B's max of 4 minis"), "LIM machine: the firm's max holds the machines too: " + held);
        Check(ChartBridgeOrders.MachineHold("the bot", "held", simD, "NQ", 9, 0, 100) == null, "LIM machine: no max and room enough: it goes");
        // 0.8.0 (Bot-Lab reset build item 12): every hold above is on Legion's held list with the limit that held it; an entry that goes is not
        string hl = ChartBridgeLegion.HeldJson(ChartBridgeLegion.NowMs());
        Check(hl.Contains("\"who\":\"the bot\",\"account\":\"SIM-C\",\"root\":\"NQ\",\"qty\":1,\"limit\":\"dailyLoss\",\"why\":\"SIM-C reached its daily loss today") &&
              hl.Contains("\"who\":\"agent manrae\",\"account\":\"SIM-C\",\"root\":\"NQ\",\"qty\":1,\"limit\":\"dailyLoss\"") &&
              hl.Contains("\"limit\":\"floor\",\"why\":\"its stop risk $2,000 is more than SIM-B's room to the floor $1,500\"") &&
              hl.Contains("\"who\":\"the copier\",\"account\":\"SIM-C\",\"root\":\"NQ\",\"qty\":1,\"limit\":\"daily\",\"why\":\"its stop risk $400 is more than SIM-C's daily room $200\"") &&
              hl.Contains("\"qty\":5,\"limit\":\"max\",\"why\":\"over SIM-B's max of 4 minis"), "LIM held (0.8.0): each hold on Legion's held list with its limit (dailyLoss, floor, daily, max): " + hl);
        Check(Regex.Matches(hl, "\"who\"").Count == 7, "LIM held (0.8.0): the seven holds, an entry that went is not there: " + Regex.Matches(hl, "\"who\"").Count);
        // through the order path: the bot's entry (PlaceBotEntry) with a 400 tick stop ($2,000) past SIM-B's room is refused, nothing sent
        b0 = Submits(simB);
        Order bo;
        Clear();
        FieldInfo botSize = typeof(ChartBridgeBot).GetField("size", PS);
        object botSizeWas = botSize.GetValue(null);
        botSize.SetValue(null, 1);   // release 1 (1.6b): the bot's size is the Bot tab's (no default: fail closed); 1 here, as Anthony would set it
        string bw = ChartBridgeOrders.PlaceBotEntry("{\"type\":\"order\",\"account\":\"SIM-B\",\"root\":\"NQ\",\"side\":\"buy\",\"kind\":\"market\",\"qty\":1,\"bracket\":{\"stop\":400,\"target\":0}}", out bo);
        Check(bw == "its stop risk $2,000 is more than SIM-B's room to the floor $1,500" && bo == null && Submits(simB) == b0 && RiskAlerts().Contains("Held: the bot's entry on SIM-B"), "LIM bot: the order path holds it, nothing sent, one alert: " + bw);
        Check(ChartBridgeLegion.HeldJson(ChartBridgeLegion.NowMs()).Contains("\"who\":\"the bot\",\"account\":\"SIM-B\",\"root\":\"NQ\",\"qty\":1,\"limit\":\"floor\",\"why\":\"its stop risk $2,000 is more than SIM-B's room to the floor $1,500\"") &&
              Regex.IsMatch(ChartBridgeLegion.HeldJson(ChartBridgeLegion.NowMs()), "\"n\":2,\"who\":\"the bot\",\"account\":\"SIM-B\",\"root\":\"NQ\",\"qty\":1,\"limit\":\"floor\""), "LIM held (0.8.0): through the order path the same hold folds into its row (n 2)");
        ChartBridgeLegion.Clear();
        bw = ChartBridgeOrders.PlaceBotEntry("{\"type\":\"order\",\"account\":\"SIM-B\",\"root\":\"NQ\",\"side\":\"buy\",\"kind\":\"market\",\"qty\":1,\"bracket\":{\"stop\":20,\"target\":40}}", out bo);
        Check(bw == null && bo != null && Submits(simB) == b0 + 1, "LIM bot: within the room it goes: " + bw);
        botSize.SetValue(null, botSizeWas);
        Flat();
        ChartBridgeGroups.GapMs = 10000;
        ClockEt(2026, 10, 14, 10, 0);
    }

    // 0.6.10 (Anthony 2026-10-30, D2: Blown or Promoted takes the account out of its group): a member NinjaTrader no longer lists can
    // leave its group (never join); Hide takes a member out of its group and its bench place in the same step; a group preview sizes
    // only the members gate 2 lets trade (as the placement asks it). Made-up accounts (SIM-A to SIM-D) and made-up money.
    static string HideMsg(string account) { return "{\"type\":\"accountArchive\",\"cid\":\"h\",\"account\":\"" + account + "\",\"confirm\":true}"; }
    static void Acc(string type, string json) { lock (page.Actions) page.Actions.Clear(); ChartBridgeAccounts.OnMessage(page, type, json); }
    static void Lifecycle()
    {
        Flat();
        ChartBridgeGroups.GapMs = 1e12;
        string p = Path.Combine(folder, "groups.txt"), mp = Path.Combine(folder, "account-marks.txt");
        Gone(p); Gone(mp); File.Delete(p + ".good");
        File.WriteAllText(p, ChartBridgeGroups.Header + "\n#\ngroup\tg1\tLucid\ton\t-\t2000\teod\t3000\t50000\t-\t-\teval\t-\t10\n");
        ClockEt(2026, 10, 30, 9, 0); Restart();
        foreach (Account a in new[] { simA, simB, simC, simD }) a.Connection.Status = ConnectionStatus.Connected;
        foreach (Account a in new[] { simA, simB, simC }) Money(a, 50500, 0, 0);
        Clear();
        foreach (string n in new[] { "SIM-A", "SIM-B", "SIM-C" }) G("accountGroup", JoinRules(n, "\"g1\"", "51000", R("50000", "0", "2000", "eod", "50100", "3000", ",\"typeId\":\"made-up-50k\"")));
        G("memberBench", Bench("SIM-B", "true"));
        Check(Rejection() == "" && ChartBridgeGroups.GroupOf("SIM-A") == "g1" && ChartBridgeGroups.GroupOf("SIM-C") == "g1" && FileText().Contains("member\tSIM-B\tg1\tbenched"), "LIFE setup: Lucid holds SIM-A, SIM-C and SIM-B on the bench: " + Rejection());

        // audit 1: SIM-B gone from NinjaTrader, and a new NinjaTrader session: it is not listed
        Account.All.Remove(simB);
        try
        {
            ChartBridgeAccounts.StartNow(ChartBridgeTime.NowUtcMs()); ChartBridgeAccounts.SessionStartMs = ChartBridgeTime.NowUtcMs() + 1; ChartBridgeAccounts.SessionId = "harness-life";
            foreach (Account a in Account.All) ChartBridgeAccounts.SeenConnected(a);
            Check(!ChartBridgeAccounts.Listed("SIM-B") && ChartBridgeAccounts.Listed("SIM-A") && ChartBridgeGroups.GroupOf("SIM-B") == "g1", "LIFE: SIM-B is not in NinjaTrader and not listed, still a member of Lucid");
            Clear(); G("accountGroup", Join("sim-b", "null", null));
            Check(Rejection() == "" && ChartBridgeGroups.GroupOf("SIM-B") == null && !FileText().Contains("SIM-B") && !ChartBridgeGroups.BenchedOf("g1").Contains("SIM-B") && NinjaTrader.Code.Output.Lines.Any(x => x.Contains("SIM-B is in no group now, left Lucid")),
                  "0.6.10 audit 1: a member NinjaTrader no longer lists leaves its group (named in any case), its bench place and its own rules with it: " + Rejection() + " " + FileText().Replace("\t", "<TAB>"));
            Clear(); G("accountGroup", JoinRules("SIM-B", "\"g1\"", null, R("50000", "0", "2000", "eod", "50100", "3000", "")));
            Check(Rejection().Contains("no account SIM-B") && ChartBridgeGroups.GroupOf("SIM-B") == null, "0.6.10 audit 1: joining still needs it listed: " + Rejection());
            Clear(); G("accountGroup", Join("NOBODY-2", "null", null));
            Check(Rejection().Contains("no account NOBODY-2"), "0.6.10 audit 1: leaving needs a member (an unknown account in no group: refused as before)");
        }
        finally { Account.All.Add(simB); ChartBridgeAccounts.SeenConnected(simB); }

        // audit 7 and audit 4 need the checkmarks (accountChecks on)
        ChartBridgeSwitches.Note("accountChecks", "on");
        try
        {
            Restart();
            Tick();
            List<ChartBridgeOrders.GroupSeat> seats;
            string gn, err;
            double rp;
            Clear(); Acc("accountTrade", "{\"type\":\"accountTrade\",\"cid\":\"t\",\"account\":\"SIM-A\",\"on\":false}");
            seats = ChartBridgeOrders.GroupPlan("g1", "MNQ", true, 40, out gn, out rp, out err);
            ChartBridgeOrders.GroupSeat sa = seats == null ? null : seats.FirstOrDefault(x => x.Account == "SIM-A");
            Check(sa != null && sa.Size == 0 && sa.Out != null && sa.Out.Contains("SIM-A is not checked for trading"), "0.6.10 audit 7: an unchecked member sits out the preview, as the placement refuses it: " + (sa == null ? err : sa.Out));
            Clear(); Acc("accountTrade", "{\"type\":\"accountTrade\",\"cid\":\"t\",\"account\":\"SIM-A\",\"on\":true}");
            seats = ChartBridgeOrders.GroupPlan("g1", "MNQ", true, 40, out gn, out rp, out err);
            sa = seats == null ? null : seats.FirstOrDefault(x => x.Account == "SIM-A");
            Check(Rejection() == "" && sa != null && (sa.Out == null || !sa.Out.Contains("not checked")), "0.6.10 audit 7: checked: no longer out for that: " + Rejection() + (sa == null ? err : sa.Out + " " + sa.Size));

            // audit 4: Hide takes a member out of its group, in the same step; refused while it holds anything (it stays in its group)
            Pos(simA, mnq, 1);
            Clear(); Acc("accountArchive", HideMsg("SIM-A"));
            Check(Rejection().Contains("SIM-A has a position or working orders: only a flat account can be hidden") && ChartBridgeGroups.GroupOf("SIM-A") == "g1" && FileText().Contains("member\tSIM-A\tg1"),
                  "0.6.10 audit 4: Hide of a member in a trade: refused, still in Lucid: " + Rejection());
            Pos(simA, mnq, 0);
            Clear(); Acc("accountArchive", HideMsg("SIM-A"));
            string acc = AccountsNow();
            Check(Rejection() == "" && ChartBridgeGroups.GroupOf("SIM-A") == null && !FileText().Contains("SIM-A") && acc.Contains("{\"name\":\"SIM-A\",\"at\":") && Entry(acc, "SIM-A") == "",
                  "0.6.10 audit 4: Hide of a flat member: hidden and out of Lucid in one step (groups.txt, the accounts list): " + Rejection() + " " + FileText().Replace("\t", "<TAB>"));
            Clear(); G("memberBench", Bench("SIM-C", "true"));
            Clear(); Acc("accountArchive", HideMsg("SIM-C"));
            Check(Rejection() == "" && ChartBridgeGroups.GroupOf("SIM-C") == null && !ChartBridgeGroups.BenchedOf("g1").Contains("SIM-C") && !FileText().Contains("SIM-C"), "0.6.10 audit 4: a member on the bench leaves the bench with it: " + Rejection());
            Clear(); Acc("accountArchive", HideMsg("SIM-D"));
            Check(Rejection() == "" && AccountsNow().Contains("{\"name\":\"SIM-D\",\"at\":"), "0.6.10 audit 4: Hide of an account in no group: as before: " + Rejection());
            foreach (string n in new[] { "SIM-A", "SIM-C", "SIM-D" }) Acc("accountUnarchive", "{\"type\":\"accountUnarchive\",\"cid\":\"u\",\"account\":\"" + n + "\"}");
            Check(!AccountsNow().Contains("{\"name\":\"SIM-A\",\"at\":"), "LIFE: shown again");

            // 0.6.10 (review): Hide of a member NinjaTrader does not list (a == null in HideAndLeave): no stale hold, it leaves its group
            // (its bench place and own rules with it) and is hidden in the same step
            Clear(); G("accountGroup", JoinRules("SIM-B", "\"g1\"", "51000", R("50000", "0", "2000", "eod", "50100", "3000", ",\"typeId\":\"made-up-50k\"")));
            G("memberBench", Bench("SIM-B", "true"));
            Check(Rejection() == "" && ChartBridgeGroups.GroupOf("SIM-B") == "g1" && FileText().Contains("member\tSIM-B\tg1\tbenched"), "LIFE (review) setup: SIM-B back in Lucid, on the bench: " + Rejection());
            Account.All.Remove(simB);
            try
            {
                Clear(); Acc("accountArchive", HideMsg("SIM-B"));
                string accB = AccountsNow();
                Check(Rejection() == "" && ChartBridgeGroups.GroupOf("SIM-B") == null && !ChartBridgeGroups.BenchedOf("g1").Contains("SIM-B") && !FileText().Contains("SIM-B") &&
                      accB.Contains("{\"name\":\"SIM-B\",\"at\":") && NinjaTrader.Code.Output.Lines.Any(x => x.Contains("SIM-B left Lucid as it was hidden")),
                      "0.6.10 (review): Hide of a member NinjaTrader does not list: out of Lucid (and its bench place) and hidden in one step: " + Rejection() + " " + FileText().Replace("\t", "<TAB>"));
            }
            finally { Account.All.Add(simB); ChartBridgeAccounts.SeenConnected(simB); }
            Acc("accountUnarchive", "{\"type\":\"accountUnarchive\",\"cid\":\"u\",\"account\":\"SIM-B\"}");

            // 0.6.10 (review): groups.txt cannot be written inside HideAndLeave. Nothing placed meanwhile: ChangeAndSave puts memory back,
            // HideAndLeave returns its "nothing was changed" before archive runs: still in Lucid (memory and file), not hidden. Nothing half done.
            Clear(); G("accountGroup", JoinRules("SIM-A", "\"g1\"", "51000", R("50000", "0", "2000", "eod", "50100", "3000", ",\"typeId\":\"made-up-50k\"")));
            Check(Rejection() == "" && ChartBridgeGroups.GroupOf("SIM-A") == "g1", "LIFE (review) setup: SIM-A back in Lucid: " + Rejection());
            string beforeHide = FileText();
            try
            {
                ChartBridgeGroups.WriteForHarness = () => { throw new IOException("the disk is full (made up)"); };
                Clear(); Acc("accountArchive", HideMsg("SIM-A"));
                string accA = AccountsNow();
                Check(Rejection().Contains("groups.txt could not be saved (the disk is full (made up)); nothing was changed") && ChartBridgeGroups.GroupOf("SIM-A") == "g1" && FileText() == beforeHide &&
                      !accA.Contains("{\"name\":\"SIM-A\",\"at\":") && Entry(accA, "SIM-A") != "",
                      "0.6.10 (review): Hide when groups.txt cannot be written: refused with the write's reason, still in Lucid (memory and file), not hidden: " + Rejection());
                // something placed on SIM-A during the write (a fill): the change stays in memory (the alarm, saved with the next change);
                // asked again, SIM-A is in a trade now, so it is not hidden (Hide waits until it is flat), and the reply says so
                ChartBridgeGroups.WriteForHarness = () => { Pos(simA, mnq, 1); throw new IOException("the disk is full (made up)"); };
                Clear(); Acc("accountArchive", HideMsg("SIM-A"));
                string accK = AccountsNow();
                Check(Rejection().Contains("SIM-A left its group; not hidden: it is in a trade now; Hide it once flat (changed, but groups.txt could not be saved (the disk is full (made up)): SIM-A is in a trade (+1 MNQ) since the change, so it stays in effect") &&
                      ChartBridgeGroups.GroupOf("SIM-A") == null && FileText() == beforeHide && !accK.Contains("{\"name\":\"SIM-A\",\"at\":") && Entry(accK, "SIM-A") != "",
                      "0.6.10 (review): a failed write after SIM-A traded during it: out of Lucid in memory (the file one change behind), not hidden while in a trade, said: " + Rejection());
                ChartBridgeGroups.WriteForHarness = null;
                Pos(simA, mnq, 0);
                Clear(); Acc("accountArchive", HideMsg("SIM-A"));
                Check(Rejection() == "" && AccountsNow().Contains("{\"name\":\"SIM-A\",\"at\":"), "0.6.10 (review): flat again, Hide hides it: " + Rejection());
            }
            finally { ChartBridgeGroups.WriteForHarness = null; Pos(simA, mnq, 0); }
            Clear(); G("accountGroup", JoinRules("SIM-D", "\"g1\"", "51000", R("50000", "0", "2000", "eod", "50100", "3000", ",\"typeId\":\"made-up-50k\"")));   // a change: groups.txt saved again
            Check(!FileText().Contains("SIM-A") && FileText().Contains("member\tSIM-D\tg1"), "0.6.10 (review): the next change saves it: SIM-A not in groups.txt: " + Rejection());
            Acc("accountUnarchive", "{\"type\":\"accountUnarchive\",\"cid\":\"u\",\"account\":\"SIM-A\"}");
        }
        finally
        {
            ChartBridgeSwitches.Note("accountChecks", "off");
            Restart();
            Flat();
            ChartBridgeGroups.GapMs = 10000;
            ClockEt(2026, 10, 14, 10, 0);
        }
    }

    // ------------------------------------------------------------ unreleased (Anthony 2026-11-18): the floor fix
    // ChartBridge showed a made-up 50K account's floor at 48,000 where the firm showed 48,200: a join with no highest close
    // started the highs at the larger of the size and the balance, and leaving a group forgot them. Now every prop account's
    // end-of-day high is kept at every close, in a group or not, through a leave, a deleted group, Hide and a restart; a join with
    // no highest close starts from the larger of the kept high, the size and the balance; the lane rule's join carries The Desk's
    // highest close (raised to the kept high when that is higher). Made-up accounts and money only.
    static string HighEod(string name)
    {
        Match m = Regex.Match(AccountsNow(), "\\{\"name\":\"" + Regex.Escape(name) + "\".*?\"highEod\":(null|[0-9.]+)");
        return m.Success ? m.Groups[1].Value : "(no entry)";
    }
    static string LaneRowJson(string acct, string high)
    {
        return "{\"account\":\"" + acct + "\",\"kind\":\"eval\",\"outcome\":null,\"archived\":false,\"hasRules\":true,\"why\":null,\"size\":50000.0,\"dailyLoss\":1000.0,\"drawdown\":2000.0,\"drawdownType\":\"eod\"," +
               "\"lockAt\":0.0,\"target\":3000.0,\"consistency\":0.0,\"maxMinis\":4,\"maxMicros\":40,\"typeId\":\"made-up-50k\"" + (high == "absent" ? "" : ",\"highClose\":" + high) + "}";
    }
    static int LaneApplyRows(params string[] rows)
    {
        string why;
        List<ChartBridgeGroups.LaneRow> rs = ChartBridgeGroups.LaneRows("{\"v\":1,\"accounts\":[" + string.Join(",", rows) + "],\"asOf\":\"2026-11-18T00:00:00Z\"}", out why);
        Check(rs != null, "FH lane rule: the made-up answer reads: " + why);
        return rs == null ? 0 : ChartBridgeGroups.LaneApply(rs);
    }
    static void FloorHighs()
    {
        Flat();
        ChartBridgeGroups.GapMs = 1e12;
        string p = Path.Combine(folder, "groups.txt"), mp = Path.Combine(folder, "account-marks.txt"), pf = Path.Combine(folder, "personal-account.txt"), hand = Path.Combine(folder, "lane-hand.txt");
        Gone(p); Gone(mp); File.Delete(p + ".good"); Gone(hand);
        File.WriteAllText(p, ChartBridgeGroups.Header + "\n#\ngroup\tg1\tLucid 50K\ton\t-\t2000\teod\t3000\t50000\t-\t-\teval\t-\n");
        File.WriteAllLines(pf, new[] { "# made-up", "# test", "account\tMINE-9" });
        ChartBridgeBranches.LoadPersonal();
        List<Account> made = new List<Account>();
        Func<string, Account> prop = n => { Account a = NewAccount(n); a.Provider = Provider.Rithmic; made.Add(a); return a; };
        Account lucid = prop("LUCID-1"), mine = prop("MINE-9"), l2 = prop("LUCID-2"), l3 = prop("LUCID-3"), l4 = prop("LUCID-4"), l5 = prop("LUCID-5"), l6 = prop("LUCID-6"), l7 = prop("LUCID-7"), l8 = prop("LUCID-8");
        bool laneWas = ChartBridgeGroups.LaneHarnessManual;
        ClockEt(2026, 10, 20, 9, 0); Restart();
        try
        {
            Check(ChartBridgeBranches.IsProp("LUCID-1") && !ChartBridgeBranches.IsProp("MINE-9") && !ChartBridgeBranches.IsProp("SIM-A") && ChartBridgeGroups.GroupOf("LUCID-1") == null,
                  "FH setup: LUCID-1 is prop (a personal account is picked), MINE-9 is the personal account, SIM-A is Sim; LUCID-1 in no group");
            Money(lucid, 50000, 0, 0); Money(simA, 50000, 0, 0); Money(mine, 20000, 0, 0);
            foreach (Account a in new[] { l2, l3, l4, l5 }) Money(a, 0, 0, 0);   // no balance yet (NinjaTrader gives none): no mark until the lane part
            // the R12 review's probe (BLOCKER 1): LUCID-6 in no group with the firm's rules applied (a copier follower, say),
            // balance 49,900, NinjaTrader's own room 1,700
            Money(l6, 49900, 0, 0); l6.Items[AccountItem.TrailingMaxDrawdown] = 1700;
            Tick();
            Check(HighEod("LUCID-1") == "null", "FH: no close seen yet: no end-of-day high kept (highEod null)");
            Clear(); G("memberRules", MR("LUCID-6", R("50000", "0", "2000", "eod", "0", "3000", "")));
            string e6 = Entry(AccountsNow(), "LUCID-6");
            Check(Rejection() == "" && ChartBridgeGroups.GroupOf("LUCID-6") == null && e6.Contains("\"floor\":null,\"roomFloor\":1700,") && ChartBridgeOrders.MachineHold("the bot", "held", l6, "NQ", 1, 0, 1800) != null,
                  "FH R12 BLOCKER 1 (before any close): in no group with the firm's rules: floor null, NinjaTrader's room 1700, a 1800 stop held: " + e6 + " " + Rejection());
            // the close of 10-20: the 17:00 mark keeps the prop account's high, in no group
            ClockEt(2026, 10, 20, 17, 10); Money(lucid, 50200, 0, 0); Money(mine, 20500, 0, 0); Money(simA, 50700, 0, 0);
            ChartBridgeGroups.EodMark();
            Check(HighEod("LUCID-1") == "50200" && MarksText().Contains("mark\tLUCID-1\t50200\t") && Logged("LUCID-1's end-of-day high is kept from this close: 50200.00"),
                  "FH: the 17:00 mark keeps a prop account's end-of-day high (50200) while it is in no group, in account-marks.txt: " + MarksText().Replace("\t", "<TAB>"));
            Check(HighEod("MINE-9") == "null" && HighEod("SIM-A") == "null", "FH: the personal account and a Sim account in no group keep none (as before)");
            // BLOCKER 1 after the first close: the high started at 49,900 has not seen the closes before it, so the floor stays
            // null (eodMissed = that close's day) and NinjaTrader's tighter room still holds the entry
            e6 = Entry(AccountsNow(), "LUCID-6");
            Check(HighEod("LUCID-6") == "49900" && Regex.IsMatch(MarksText(), "mark\tLUCID-6\t49900\t[^\n]*\t2026-10-20\t-\n") &&
                  e6.Contains("\"floor\":null,\"roomFloor\":1700,") && e6.Contains("no end-of-day high is known from before 2026-10-20: give the minimum balance from the firm's dashboard") &&
                  ChartBridgeOrders.MachineHold("the bot", "held", l6, "NQ", 1, 0, 1800) != null,
                  "FH R12 BLOCKER 1 (after one 17:00 close at 49900): the kept high marks the closes before it not known: floor null, room 1700, the 1800 stop still held: " + e6 + " " + MarksText().Replace("\t", "<TAB>"));
            ClockEt(2026, 10, 21, 9, 30); Tick();
            Check(Entry(AccountsNow(), "LUCID-6").Contains("\"floor\":null,\"roomFloor\":1700,"), "FH R12 BLOCKER 1: the next morning still floor null and NinjaTrader's room");
            // the delta re-review's P5: a prop account (balance 49,900, NinjaTrader's room 1,700) joins with no highest close and
            // nothing kept (its highs start at the size: floor 48,000, as before), then leaves; given the firm's rules in no group it
            // must keep NinjaTrader's room until its minimum is given (Anthony 2026-11-18: "Keep both"), never 48,000 and a room of 1,900
            Money(l7, 49900, 0, 0); l7.Items[AccountItem.TrailingMaxDrawdown] = 1700; Tick();
            Clear(); G("accountGroup", Join("LUCID-7", "\"g1\"", null));
            Check(Rejection() == "" && Entry(AccountsNow(), "LUCID-7").Contains("\"floor\":48000,"), "FH P5 setup: joined with no highest close and nothing kept: floor 48000 (as before)");
            Clear(); G("accountGroup", Join("LUCID-7", "null", null));
            Clear(); G("memberRules", MR("LUCID-7", R("50000", "0", "2000", "eod", "0", "3000", "")));
            string e7 = Entry(AccountsNow(), "LUCID-7");
            Check(Rejection() == "" && HighEod("LUCID-7") == "50000" && e7.Contains("\"floor\":null,\"roomFloor\":1700,") && e7.Contains("no end-of-day high is known from before 2026-10-20: give the minimum balance from the firm's dashboard") &&
                  ChartBridgeOrders.MachineHold("the bot", "held", l7, "NQ", 1, 0, 1800) != null,
                  "FH P5: after the leave, the firm's rules in no group: floor null, NinjaTrader's room 1700, a 1800 entry held (the kept 50000 still counts in a join): " + e7 + " " + Rejection());
            Clear(); G("accountGroup", Join("LUCID-7", "\"g1\"", null));
            Check(Entry(AccountsNow(), "LUCID-7").Contains("\"floor\":48000,") && Regex.IsMatch(MarksText(), "mark\tLUCID-7\t50000\t[^\n]*\t-\t-\n"), "FH P5: a join clears the marks again: " + MarksText().Replace("\t", "<TAB>"));
            Clear(); G("accountGroup", Join("LUCID-7", "null", null));
            // THE SCENARIO: the next day it is down to 49,900 and joins with no highest close: floor 48,200 (it was 48,000)
            ClockEt(2026, 10, 21, 10, 0); Money(lucid, 49900, 0, 0); Tick();
            Clear(); G("accountGroup", Join("LUCID-1", "\"g1\"", null));
            string e = Entry(AccountsNow(), "LUCID-1");
            Check(Rejection() == "" && ChartBridgeGroups.GroupOf("LUCID-1") == "g1" && e.Contains("\"floor\":48200,") && MarksText().Contains("mark\tLUCID-1\t50200\t50200\t"),
                  "FH THE SCENARIO: a 50200 close, then a join at a balance of 49900 with no highest close: floor 48200, not 48000: " + e);
            Check(Logged("LUCID-1 joined Lucid 50K with the group's rules (its highs start at 50200.00, no highest close given: its kept end-of-day high)"), "FH: the Output window says where the highs started");
            // the same at a balance of exactly 50,000 (the account size): still 48,200
            Clear(); G("accountGroup", Join("LUCID-1", "null", null));
            Money(lucid, 50000, 0, 0); Tick();
            Clear(); G("accountGroup", Join("LUCID-1", "\"g1\"", null));
            Check(Rejection() == "" && Entry(AccountsNow(), "LUCID-1").Contains("\"floor\":48200,"), "FH THE SCENARIO at a balance of 50000 (the size): floor 48200, not 48000: " + Entry(AccountsNow(), "LUCID-1"));
            // a highest close typed on the page is his word, as before (also below the kept high: the correction path)
            Clear(); G("accountGroup", Join("LUCID-1", "null", null));
            Clear(); G("accountGroup", Join("LUCID-1", "\"g1\"", "50100"));
            Check(Rejection() == "" && Entry(AccountsNow(), "LUCID-1").Contains("\"floor\":48100,"), "FH: a highest close given on the page is taken as given (50100: floor 48100)");
            Clear(); G("accountGroup", Join("LUCID-1", "null", null));
            Clear(); G("accountGroup", Join("LUCID-1", "\"g1\"", "50200"));

            // a leave and a rejoin: the high stays in no group, rises at a close while out, and the rejoin starts from it
            Clear(); G("accountGroup", Join("LUCID-1", "null", null));
            Check(Rejection() == "" && ChartBridgeGroups.GroupOf("LUCID-1") == null && HighEod("LUCID-1") == "50200" && MarksText().Contains("mark\tLUCID-1\t50200\t"),
                  "FH leave: a prop account that leaves its group keeps its end-of-day high (was forgotten): " + MarksText().Replace("\t", "<TAB>"));
            ClockEt(2026, 10, 21, 17, 10); Money(lucid, 50300, 0, 0); ChartBridgeGroups.EodMark();
            Check(HighEod("LUCID-1") == "50300", "FH leave: in no group, the close of 10-21 (50300) raises it: " + HighEod("LUCID-1"));
            ClockEt(2026, 10, 22, 10, 0); Money(lucid, 50000, 0, 0); Tick();
            Clear(); G("accountGroup", Join("LUCID-1", "\"g1\"", null));
            Check(Rejection() == "" && Entry(AccountsNow(), "LUCID-1").Contains("\"floor\":48300,"), "FH rejoin: no highest close given at a balance of 50000: floor 48300 from the kept high: " + Entry(AccountsNow(), "LUCID-1"));
            // a restart: read back from account-marks.txt
            ClockEt(2026, 10, 22, 10, 5); Restart(); Tick();
            Check(Entry(AccountsNow(), "LUCID-1").Contains("\"floor\":48300,") && HighEod("LUCID-1") == "50300", "FH restart: the kept high and the floor read back (48300)");
            Clear(); G("accountGroup", Join("LUCID-1", "null", null));
            ClockEt(2026, 10, 22, 10, 10); Restart(); Tick();
            Check(ChartBridgeGroups.GroupOf("LUCID-1") == null && HighEod("LUCID-1") == "50300", "FH restart: in no group, the kept high reads back too");
            Clear(); G("accountGroup", Join("LUCID-1", "\"g1\"", null));
            Check(Entry(AccountsNow(), "LUCID-1").Contains("\"floor\":48300,"), "FH restart: and a join after it starts from it (48300)");
            // a deleted group keeps it
            Clear(); G("groupDelete", "{\"type\":\"groupDelete\",\"cid\":\"d\",\"group\":\"g1\"}");
            Check(Rejection() == "" && ChartBridgeGroups.GroupOf("LUCID-1") == null && HighEod("LUCID-1") == "50300", "FH: deleting its group keeps the prop account's high (was forgotten)");
            File.WriteAllText(p, ChartBridgeGroups.Header + "\n#\ngroup\tg1\tLucid 50K\ton\t-\t2000\teod\t3000\t50000\t-\t-\teval\t-\n");
            Gone(hand); ChartBridgeGroups.LaneForget(); Restart(); Tick();
            // Hide keeps it (Hide needs the checkmarks: accountChecks on)
            ChartBridgeSwitches.Note("accountChecks", "on");
            try
            {
                Restart(); Tick();
                Clear(); G("accountGroup", Join("LUCID-1", "\"g1\"", null));
                Clear(); Acc("accountArchive", HideMsg("LUCID-1"));
                Check(Rejection() == "" && ChartBridgeGroups.GroupOf("LUCID-1") == null && MarksText().Contains("mark\tLUCID-1\t50300\t"), "FH: Hide takes it out of its group and keeps its high (was forgotten): " + Rejection());
                Acc("accountUnarchive", "{\"type\":\"accountUnarchive\",\"cid\":\"u\",\"account\":\"LUCID-1\"}");
            }
            finally { ChartBridgeSwitches.Note("accountChecks", "off"); }
            Gone(hand); ChartBridgeGroups.LaneForget(); Restart(); Tick();
            Check(HighEod("LUCID-1") == "50300", "FH: shown again, the high is still there: " + HighEod("LUCID-1"));
            // a Sim member still forgets its highs when it leaves (as before: only prop accounts keep theirs)
            Clear(); G("accountGroup", Join("SIM-A", "\"g1\"", "51000"));
            Check(HighEod("SIM-A") == "null" && MarksText().Contains("mark\tSIM-A\t51000\t51000\t"), "FH: a Sim member has its highs while in the group (account-marks.txt; highEod is sent for prop accounts only, the R12 review)");
            Clear(); G("accountGroup", Join("SIM-A", "null", null));
            Check(HighEod("SIM-A") == "null" && !MarksText().Contains("mark\tSIM-A\t51000\t"), "FH: a Sim account that leaves forgets them (as before)");

            // a missed close: ChartBridge off over the close of 10-22 while LUCID-1 (in no group) traded: the kept high stays (a lower
            // bound), the missed close is kept with it; a join with no highest close starts from the larger of it and the balance
            ClockEt(2026, 10, 22, 16, 30); Tick();
            ClockEt(2026, 10, 23, 9, 0); Restart(); Money(lucid, 50450, 0, 0); Tick();
            Check(HighEod("LUCID-1") == "50300" && MarksText().Contains("mark\tLUCID-1\t50300\t") && Regex.IsMatch(MarksText(), "mark\tLUCID-1\t[^\n]*\t50450\tflat\t2026-10-22\t"),
                  "FH missed close: off over a close while it traded: the kept high stays and the missed close is kept: " + MarksText().Replace("\t", "<TAB>"));
            Clear(); G("accountGroup", Join("LUCID-1", "\"g1\"", null));
            Check(Rejection() == "" && Entry(AccountsNow(), "LUCID-1").Contains("\"floor\":48450,") && Regex.IsMatch(MarksText(), "mark\tLUCID-1\t50450\t50450\t[^\n]*\tflat\t-\t-\n"),
                  "FH missed close: a join with no highest close starts from the larger of the kept high and the balance (50450: floor 48450), the missed close cleared: " + MarksText().Replace("\t", "<TAB>"));
            Clear(); G("accountGroup", Join("LUCID-1", "null", null));
            // off over a close with nothing traded: the balance is that close, and it raises the kept high (as for a member)
            ClockEt(2026, 10, 23, 16, 30); Tick();
            ClockEt(2026, 10, 26, 9, 0); Restart(); Tick();
            // nothing missed over the weekend (the high is not raised and no new missed close); the mark the leave of 10-23 set
            // stays (its latest close then, 10-22: the delta re-review, in no group the earlier closes are not known)
            Check(HighEod("LUCID-1") == "50450" && Regex.IsMatch(MarksText(), "mark\tLUCID-1\t50450\t[^\n]*\tflat\t2026-10-22\t"), "FH missed close: off over the weekend with nothing traded: nothing missed: " + MarksText().Replace("\t", "<TAB>"));

            // the lane rule adds: The Desk's highest close when it gives one, raised to the kept high when that is higher; with neither
            // the size, and its line on the lane says to check the firm's dashboard
            ClockEt(2026, 10, 26, 17, 10); Money(l3, 50200, 0, 0); Money(l4, 50200, 0, 0); Tick(); ChartBridgeGroups.EodMark();
            ClockEt(2026, 10, 27, 10, 0); foreach (Account a in new[] { l2, l3, l4 }) Money(a, 49900, 0, 0); Money(lucid, 50000, 0, 0); Money(l5, 51000, 0, 0); Tick();
            Check(HighEod("LUCID-2") == "null" && HighEod("LUCID-3") == "50200" && HighEod("LUCID-4") == "50200", "FH lane (setup): LUCID-3 and LUCID-4 have a kept close of 50200, LUCID-2 none");
            Gone(hand); ChartBridgeGroups.LaneForget(); ChartBridgeGroups.LaneHarnessManual = true;
            // 0.8.1 (Anthony 2026-12-10, "You fill the lanes (Recommended)"): laneRule = leave joins nothing; the read (the ledger) still happens
            ChartBridgeConfig.LaneJoin = false;
            try
            {
                int none = LaneApplyRows(LaneRowJson("LUCID-1", "50600.0"), LaneRowJson("LUCID-2", "null"));
                Check(none == 0 && ChartBridgeGroups.GroupOf("LUCID-1") == null && ChartBridgeGroups.GroupOf("LUCID-2") == null && ChartBridgeGroups.InLedger("LUCID-1") &&
                      ChartBridgeGroups.LaneStatus.StartsWith("leave only"), "FH lane: laneRule = leave adds no account, and The Desk's list is still read (the ledger)");
                string lj = ChartBridgeGroups.GroupsJson();
                Check(lj.Contains("\"laneRule\":{\"state\":\"on\",\"why\":\"leave only (config.txt laneRule = leave)"), "FH lane: with laneRule = leave the groups message's laneRule stays on (The Desk is read) and its why says leave only");
            }
            finally { ChartBridgeConfig.LaneJoin = true; ChartBridgeGroups.LaneForget(); }
            int moved = LaneApplyRows(LaneRowJson("LUCID-1", "50600.0"), LaneRowJson("LUCID-2", "null"), LaneRowJson("LUCID-3", "absent"), LaneRowJson("LUCID-4", "50100.0"), LaneRowJson("LUCID-5", "50100.0"));
            string acc = AccountsNow(), gj = ChartBridgeGroups.GroupsJson();
            Check(moved == 5 && new[] { "LUCID-1", "LUCID-2", "LUCID-3", "LUCID-4", "LUCID-5" }.All(n => ChartBridgeGroups.GroupOf(n) == "g1"), "FH lane: the rule adds all five to the eval lane: " + moved + " " + gj);
            Check(Entry(acc, "LUCID-5").Contains("\"floor\":49000,") && gj.Contains("LUCID-5, on the bench (rule); its end-of-day high starts at 51000.00 (its balance now, above The Desk's highest close 50100.00)"),
                  "FH R12 SHOULD 1: balance 51000, nothing kept, The Desk gives 50100: the lane join never starts below the balance (floor 49000): " + Entry(acc, "LUCID-5"));
            Check(Entry(acc, "LUCID-1").Contains("\"floor\":48600,") && gj.Contains("added: 1 eval account, LUCID-1, on the bench (rule); its end-of-day high starts at 50600.00 (The Desk's highest close)"),
                  "FH lane: The Desk's highest close (50600, above the kept 50450) is used: floor 48600: " + Entry(acc, "LUCID-1"));
            Check(Entry(acc, "LUCID-3").Contains("\"floor\":48200,") && gj.Contains("LUCID-3, on the bench (rule); its end-of-day high starts at 50200.00 (ChartBridge's kept close or its balance now; The Desk gave no highest close)"),
                  "FH lane: The Desk gives none (a Desk before this change): the kept close, floor 48200, not 48000: " + Entry(acc, "LUCID-3"));
            Check(Entry(acc, "LUCID-4").Contains("\"floor\":48200,") && gj.Contains("LUCID-4, on the bench (rule); its end-of-day high starts at 50200.00 (ChartBridge's kept close, above The Desk's highest close 50100.00)"),
                  "FH lane: The Desk's highest close below the kept close (a close it has not counted yet): the kept one, floor 48200: " + Entry(acc, "LUCID-4"));
            Check(Entry(acc, "LUCID-2").Contains("\"floor\":48000,") && gj.Contains("LUCID-2, on the bench (rule); its end-of-day high starts at the account size 50000.00: no higher close is known (none from The Desk, none kept by ChartBridge), so check the firm's dashboard"),
                  "FH lane: no highest close anywhere: the size (48000), said once on the lane: " + Entry(acc, "LUCID-2"));
            Check(ChartBridgeGroups.BenchedOf("g1").Contains("LUCID-1") && ChartBridgeGroups.BenchedOf("g1").Contains("LUCID-2"), "FH lane: still on the bench, as every rule join");
            // the delta re-review's P4a: LUCID-2 joined by the rule at the size (nothing kept, nothing from The Desk), then leaves:
            // with the firm's rules in no group, NinjaTrader's room 1,700 holds a 1,800 entry
            l2.Items[AccountItem.TrailingMaxDrawdown] = 1700;
            Clear(); G("accountGroup", Join("LUCID-2", "null", null));
            Clear(); G("memberRules", MR("LUCID-2", R("50000", "0", "2000", "eod", "0", "3000", "")));
            string e2 = Entry(AccountsNow(), "LUCID-2");
            Check(Rejection() == "" && ChartBridgeGroups.GroupOf("LUCID-2") == null && e2.Contains("\"floor\":null,\"roomFloor\":1700,") && ChartBridgeOrders.MachineHold("the bot", "held", l2, "NQ", 1, 0, 1800) != null,
                  "FH P4a: a lane join at the size, then a leave: in no group with the firm's rules, NinjaTrader's room 1700 holds a 1800 entry: " + e2 + " " + Rejection());
            // the delta re-review's nit: a group member with no high (its line gone from account-marks.txt) gets no high started at
            // the close, so its words stay "no end-of-day high is known for this account", never "not running at the close"
            Money(l8, 50200, 0, 0); Tick();
            Clear(); G("accountGroup", Join("LUCID-8", "\"g1\"", "50200"));
            File.WriteAllText(mp, string.Join("\n", File.ReadAllText(mp).Split('\n').Where(x => !x.StartsWith("mark\tLUCID-8\t", StringComparison.Ordinal))));
            Restart(); Tick();
            ClockEt(2026, 10, 27, 17, 5); Tick(); ChartBridgeGroups.EodMark();
            string e8 = Entry(AccountsNow(), "LUCID-8");
            Check(ChartBridgeGroups.GroupOf("LUCID-8") == "g1" && HighEod("LUCID-8") == "null" && e8.Contains("\"floor\":null,") && e8.Contains("no end-of-day high is known for this account: give the minimum balance") && !e8.Contains("not running at the close"),
                  "FH nit: a member with no high: none started at the close, the words of a high not known: " + e8);
            Clear(); G("accountGroup", Join("LUCID-8", "null", null));
            // The Desk's highest close at the size (its card made from the type, no seed, no fill) and nothing kept: said plainly too
            Clear(); G("accountGroup", Join("LUCID-2", "null", null));
            Gone(hand); ChartBridgeGroups.LaneForget();
            Check(LaneApplyRows(LaneRowJson("LUCID-2", "50000.0")) == 1 && Entry(AccountsNow(), "LUCID-2").Contains("\"floor\":48000,") &&
                  ChartBridgeGroups.GroupsJson().Contains("LUCID-2, on the bench (rule); its end-of-day high starts at the account size 50000.00: no higher close is known (The Desk's highest close is 50000.00, none kept by ChartBridge), so check the firm's dashboard"),
                  "FH lane: The Desk's highest close at the size: 48000, and said to check the firm's dashboard: " + ChartBridgeGroups.GroupsJson());
            // a highClose The Desk sends that is not a plain number: the join is refused with accountGroup's words (never a guess)
            Clear(); G("accountGroup", Join("LUCID-2", "null", null));
            Gone(hand); ChartBridgeGroups.LaneForget();
            Check(LaneApplyRows(LaneRowJson("LUCID-2", "\"lots\"")) == 0 && ChartBridgeGroups.GroupOf("LUCID-2") == null && ChartBridgeGroups.GroupsJson().Contains("LUCID-2 is not added to Lucid 50K: highClose must be a plain number of dollars"),
                  "FH lane: a highClose that is not a number: not added, said on the lane");

            // R12 review (SHOULD 2): with no personal account picked nothing is prop, and nothing changes: no high is started at a
            // close, highEod is never sent, a Sim (or any) account moved to another group with no highest close starts at the
            // larger of the size and the balance (the old rule), and leaving forgets
            Gone(pf); ChartBridgeBranches.LoadPersonal();
            Check(!ChartBridgeBranches.IsProp("LUCID-1") && HighEod("LUCID-1") == "null" && HighEod("LUCID-3") == "null", "FH SHOULD 2: no personal pick: nothing is prop, highEod null for every account");
            Clear(); G("groupSave", Save("", "Other 50K", "true", "0", "2000", "eod", "0", "50000", "0"));
            string g2 = Regex.Match(FileText(), "group\t(g[0-9]+)\tOther 50K\t").Groups[1].Value;
            Money(simA, 50000, 0, 0); Tick();
            Clear(); G("accountGroup", Join("SIM-A", "\"g1\"", "52000"));
            Clear(); G("accountGroup", Join("SIM-A", "\"" + g2 + "\"", null));
            string ea = Entry(AccountsNow(), "SIM-A");
            Check(g2 != "" && Rejection() == "" && ChartBridgeGroups.GroupOf("SIM-A") == g2 && ea.Contains("\"floor\":48000,") && MarksText().Contains("mark\tSIM-A\t50000\t50000\t"),
                  "FH SHOULD 2 (the reviewer's probe): no pick, a Sim account with a high of 52000 moved to another group with no highest close: the size (floor 48000), never the old high (50000, room 0): " + ea);
            Clear(); G("accountGroup", Join("LUCID-5", "null", null));
            Check(HighEod("LUCID-5") == "null" && !MarksText().Contains("mark\tLUCID-5\t51000\t"), "FH SHOULD 2: no pick: leaving forgets its highs (as before)");
            ClockEt(2026, 10, 27, 17, 10); ChartBridgeGroups.EodMark();
            Check(!Regex.IsMatch(MarksText(), "mark\tLUCID-5\t[1-9]"), "FH SHOULD 2: no pick: the 17:00 mark starts no high for an account with none: " + MarksText().Replace("\t", "<TAB>"));
            Clear(); G("accountGroup", Join("SIM-A", "null", null));
        }
        finally
        {
            ChartBridgeGroups.LaneHarnessManual = laneWas; ChartBridgeGroups.LaneForget();
            try { Gone(pf); Gone(hand); } catch (Exception) { }
            ChartBridgeBranches.LoadPersonal();
            foreach (Account a in made) Account.All.Remove(a);
            Restart();
            Flat();
            ChartBridgeGroups.GapMs = 10000;
            ClockEt(2026, 10, 14, 10, 0);
        }
    }
}
