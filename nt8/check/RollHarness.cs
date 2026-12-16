// ChartBridge 0.8.3 on Mono (inside check:orders): the calendar roll (nt8/ChartBridgeRoll.cs). December 2026 (12-26 expires Friday
// 2026-12-18): the roll is due from 17:00 on Friday 2026-12-11 and made in that weekend break, so the session of Monday 2026-12-14
// (opening Sunday 18:00) is on 03-27, NQ with MNQ and ES with MES, once and never back; a position, a working order or a trader in
// Auto holds it with the reason on the page, retried at every break, loud from 30 minutes before the open and when a session runs on
// the old contract; a PC off through the roll starts on 03-27 and says loudly what is left in 12-26; contract.<ROOT> pins a root and
// a pin the calendar has rolled past is said; a 0.8.1 file reads; two "PCs" pick the same; the contract per session for the bars and
// the tick file; the server's own switch; /diag and Legion's roll block. Made-up accounts only.
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Threading;
using NinjaTrader.Cbi;
using NinjaTrader.Data;
using NinjaTrader.NinjaScript.AddOns;

public static class RollHarness
{
    const BindingFlags PS = BindingFlags.NonPublic | BindingFlags.Static;
    static Action<bool, string> check;
    static DateTime now;
    static readonly Dictionary<string, Instrument> Made = new Dictionary<string, Instrument>();
    static readonly HashSet<string> NotThere = new HashSet<string>();
    static readonly List<Dictionary<string, Instrument>> AllSwaps = new List<Dictionary<string, Instrument>>();
    static List<Dictionary<string, Instrument>> Swaps { get { return AllSwaps.Where(m => m.ContainsKey("NQ") || m.ContainsKey("MNQ")).ToList(); } }   // NQ's pair (ES's has its own backstop)
    static readonly List<string> Pages = new List<string>();
    static readonly List<string> Autos = new List<string>();

    static DateTime Et(int y, int mo, int d, int h, int mi) { return new DateTime(y, mo, d, h, mi, 0); }
    static DateTime D(int y, int mo, int d) { return new DateTime(y, mo, d); }
    static Instrument Inst(string name)
    {
        if (NotThere.Contains(name)) return null;
        Instrument i;
        if (!Made.TryGetValue(name, out i)) { i = new Instrument { FullName = name, MasterInstrument = new MasterInstrument { Name = name.Split(' ')[0], TickSize = 0.25, PointValue = 20 } }; Made[name] = i; }
        return i;
    }
    static int OutputCount(string part) { lock (NinjaTrader.Code.Output.Lines) return NinjaTrader.Code.Output.Lines.Count(l => l.Contains(part)); }
    static string Live(string root) { return ChartBridgeRoll.LiveContract(root); }

    public static void Run(Action<bool, string> c)
    {
        check = c;
        FieldInfo etf = typeof(ChartBridgeTime).GetField("et", PS);   // Linux names New York's zone differently from Windows (as PinHarness)
        if (etf.GetValue(null) == null) etf.SetValue(null, TimeZoneInfo.FindSystemTimeZoneById("America/New_York"));
        string dirWas = NinjaTrader.Core.Globals.UserDataDir;
        string[] rootsWas = ChartBridgeConfig.Roots, quoteWas = ChartBridgeConfig.QuoteRoots;
        Dictionary<string, string> pinsWas = new Dictionary<string, string>(ChartBridgeConfig.ContractOverride);
        List<Account> accountsWas = Account.All.ToList();
        TimeZoneInfo zoneWas = NinjaTrader.Core.GeneralOptionsClass.Zone;
        Func<DateTime> clockWas = ChartBridgeServer.ClockForHarness;
        string home = Path.Combine(Path.GetTempPath(), "cb-roll-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(Path.Combine(home, "ChartBridge"));
        NinjaTrader.Core.Globals.UserDataDir = home;
        NinjaTrader.Core.GeneralOptionsClass.Zone = ChartBridgeTime.Eastern;
        ChartBridgeServer.ClockForHarness = () => now;
        ChartBridgeConfig.Roots = new[] { "MNQ", "NQ", "MES", "ES" };
        ChartBridgeConfig.QuoteRoots = ChartBridgeMarkets.DefaultQuoteRoots();
        ChartBridgeRoll.ClockEt = () => now;
        ChartBridgeRoll.GetInstrumentHook = Inst;
        ChartBridgeRoll.AutoHook = roots => Autos.ToList();
        ChartBridgeRoll.SwapHook = map => { AllSwaps.Add(new Dictionary<string, Instrument>(map)); return null; };
        ChartBridgeRoll.PagesHook = j => { lock (Pages) Pages.Add(j); };
        try
        {
            Calendar();
            Weekend();
            Holds();
            HeldThroughTheWeekend();
            Disconnected();
            NearTheOpen();
            Pins();
            Restarts();
            OldFile();
            TwoPcs();
            PerSession();
            NotFound();
            Server();
            Diag();
            Expired();
        }
        finally
        {
            ChartBridgeRoll.Reset();
            ChartBridgeRoll.ClockEt = null; ChartBridgeRoll.GetInstrumentHook = null; ChartBridgeRoll.AutoHook = null; ChartBridgeRoll.SwapHook = null; ChartBridgeRoll.PagesHook = null;
            ChartBridgeConfig.Roots = rootsWas; ChartBridgeConfig.QuoteRoots = quoteWas;
            ChartBridgeConfig.ContractOverride.Clear(); foreach (KeyValuePair<string, string> kv in pinsWas) ChartBridgeConfig.ContractOverride[kv.Key] = kv.Value;
            Account.All.Clear(); Account.All.AddRange(accountsWas);
            NinjaTrader.Core.GeneralOptionsClass.Zone = zoneWas;
            ChartBridgeServer.ClockForHarness = clockWas;
            NinjaTrader.Core.Globals.UserDataDir = dirWas;
            try { Directory.Delete(home, true); } catch (Exception) { }
        }
    }

    // A fresh run: no file, no pair, no hook state.
    static void Fresh()
    {
        ChartBridgeRoll.Reset();
        string f = ChartBridgeRoll.FilePath;
        foreach (string x in new[] { f, f + ".bak", f + ".tmp" }) if (File.Exists(x)) File.Delete(x);
        AllSwaps.Clear(); lock (Pages) Pages.Clear(); Autos.Clear(); NotThere.Clear();
        ChartBridgeConfig.ContractOverride.Clear();
        Account.All.Clear();
        ChartBridgeRoll.StartForHarness();
    }

    // Minute by minute from..to through the live side (at: what happens at a minute first, e.g. a position opened).
    static void Drive(DateTime from, DateTime to, Action<DateTime> at)
    {
        for (DateTime t = from; t <= to; t = t.AddMinutes(1))
        {
            now = t;
            if (at != null) at(t);
            ChartBridgeRoll.Tick(t);
        }
    }
    static Account Acct(string name) { Account a = new Account { Name = name }; Account.All.Add(a); return a; }

    // ---------------------------------------------------------- the calendar
    static void Calendar()
    {
        Fresh();
        check(ChartBridgeRollPair.Expiry("12-26") == D(2026, 12, 18) && ChartBridgeRollPair.Expiry("03-27") == D(2027, 3, 19), "expiry: the third Friday (12-26: 2026-12-18, 03-27: 2027-03-19)");
        check(ChartBridgeRollPair.RollAt("12-26") == Et(2026, 12, 11, 17, 0) && ChartBridgeRollPair.RollSession("12-26") == D(2026, 12, 14),
              "the roll: due from 17:00 on Friday 2026-12-11 (a week before expiry), 03-27 from the session of Monday 2026-12-14");
        check(ChartBridgeRollPair.RollAt("03-27") == Et(2027, 3, 12, 17, 0) && ChartBridgeRollPair.RollSession("03-27") == D(2027, 3, 15), "March 2027: due from 2027-03-12 17:00, 06-27 from 2027-03-15");
        check(ChartBridgeRollPair.RollAt("06-27") == Et(2027, 6, 11, 17, 0) && ChartBridgeRollPair.RollSession("06-27") == D(2027, 6, 14), "June 2027 (expiry 2027-06-18): due from 2027-06-11 17:00");
        check(ChartBridgeRollPair.NextMonth("12-26") == "03-27" && ChartBridgeRollPair.PrevMonth("03-27") == "12-26" && ChartBridgeRollPair.NextMonth("09-26") == "12-26", "the quarterly months follow each other");
        check(ChartBridgeRollPair.DateMonth(D(2026, 12, 11)) == "12-26" && ChartBridgeRollPair.DateMonth(D(2026, 12, 14)) == "03-27" && ChartBridgeRollPair.DateMonth(D(2026, 12, 18)) == "03-27",
              "the date rule (no record): 12-26 through the session of 2026-12-11, 03-27 from 2026-12-14");
        check(ChartBridgeRollPair.LiveSession(Et(2026, 12, 11, 17, 30)) == D(2026, 12, 14) && ChartBridgeRollPair.LiveSession(Et(2026, 12, 12, 11, 0)) == D(2026, 12, 14) &&
              ChartBridgeRollPair.LiveSession(Et(2026, 12, 15, 10, 0)) == D(2026, 12, 15), "the live session: the one running, or with the market closed the next one");
        now = Et(2026, 12, 10, 11, 0);
        check(Live("NQ") == "NQ 12-26" && Live("MNQ") == "MNQ 12-26" && Live("ES") == "ES 12-26" && Live("MES") == "MES 12-26", "a first start on 2026-12-10 serves 12-26 for NQ, MNQ, ES and MES");
        Fresh();
        now = Et(2026, 12, 12, 11, 0);
        check(Live("NQ") == "NQ 03-27" && Live("MES") == "MES 03-27", "a first start on Saturday 2026-12-12 (the roll weekend) serves 03-27");
        check(!ChartBridgeRoll.Handles("YM") && !ChartBridgeRoll.Handles("CL") && ChartBridgeRoll.Handles("mnq"), "only NQ, MNQ, ES and MES follow the calendar roll; YM and the others keep their own roll");
        check(ChartBridgeMarkets.FrontMonth("YM", D(2026, 12, 10)) == "03-27", "YM keeps the index date rule (8 days before expiry), unchanged");
    }

    // ---------------------------------------------------------- the weekend roll
    static void Weekend()
    {
        Fresh();
        string at1659 = null, atSunday = null;
        Drive(Et(2026, 12, 10, 12, 0), Et(2026, 12, 14, 10, 0), t =>
        {
            if (t == Et(2026, 12, 11, 16, 59)) at1659 = Live("NQ");
            if (t == Et(2026, 12, 13, 18, 30)) atSunday = Live("NQ");
        });
        check(at1659 == "NQ 12-26", "Friday 16:59, the session still open: 12-26");
        ChartBridgeRollRecord r = ChartBridgeRoll.PairOf("NQ").LastRoll;
        check(r != null && r.From == "12-26" && r.To == "03-27" && r.Session == D(2026, 12, 14) && r.Why == "calendar" && r.AtEt == Et(2026, 12, 11, 17, 0),
              "the roll: at 17:00 Friday 2026-12-11, 03-27 from the session of 2026-12-14 (" + (r != null ? r.AtEt.ToString("s") : "none") + ")");
        check(atSunday == "NQ 03-27" && Live("MNQ") == "MNQ 03-27" && Live("ES") == "ES 03-27" && Live("MES") == "MES 03-27", "the Sunday 18:00 open trades 03-27, NQ, MNQ, ES and MES");
        check(AllSwaps.Count == 2 && Swaps.Count == 1 && Swaps[0].Count == 2 && Swaps[0]["NQ"].FullName == "NQ 03-27" && Swaps[0]["MNQ"].FullName == "MNQ 03-27",
              "one live switch for NQ with MNQ, one for ES with MES (no F5)");
        check(ChartBridgeRoll.LastText("NQ") == "Rolled NQ and MNQ to 03-27 for the session of 2026-12-14 (the calendar roll): 12-26 expires on 2026-12-18", "the line: " + ChartBridgeRoll.LastText("NQ"));
        check(ChartBridgeRoll.SessionContract("NQ", D(2026, 12, 11)) == "NQ 12-26" && ChartBridgeRoll.SessionContract("NQ", D(2026, 12, 14)) == "NQ 03-27" &&
              ChartBridgeBars.FrontContract("MNQ", D(2026, 12, 15)) == "MNQ 03-27", "per session: Friday's session keeps 12-26, Monday's on 03-27 (the bars ask the same)");
        string file = File.Exists(ChartBridgeRoll.FilePath) ? File.ReadAllText(ChartBridgeRoll.FilePath) : "";
        check(file.Contains("pair\tNQ\tcurrent=03-27") && file.Contains("roll\tNQ\tfrom=12-26\tto=03-27\tsession=2026-12-14\tat=2026-12-11T17:00:00\twhy=calendar") && !File.Exists(ChartBridgeRoll.FilePath + ".tmp"),
              "contract-roll.txt keeps the decision, written whole");
        // a page that comes back in the weekend is told the roll
        lock (Pages) Pages.Clear();
        now = Et(2026, 12, 12, 10, 0);
        ChartBridgeRoll.Greet(new ChartBridgeClient(null, 9901));
        bool greeted; lock (Pages) greeted = Pages.Any(j => j.Contains("Rolled NQ and MNQ to 03-27") && j.Contains("\"level\":\"warn\""));
        check(greeted, "a page that comes back in the weekend is told the roll");
    }

    // ---------------------------------------------------------- held in the break, then rolled
    static void Holds()
    {
        Fresh();
        Account a = Acct("SIM-ROLL-1");
        Position pos = new Position { Instrument = Inst("NQ 12-26"), MarketPosition = MarketPosition.Long, Quantity = 1 };
        Order work = new Order { Instrument = Inst("MNQ 12-26"), OrderState = OrderState.Working, Quantity = 1, Name = "made-up" };
        string why1705 = null, live1725 = null;
        Drive(Et(2026, 12, 11, 16, 0), Et(2026, 12, 11, 18, 30), t =>
        {
            if (t == Et(2026, 12, 11, 16, 30)) a.Positions.Add(pos);
            if (t == Et(2026, 12, 11, 17, 6)) why1705 = ChartBridgeRoll.PairOf("NQ").HeldWhy;
            if (t == Et(2026, 12, 11, 17, 10)) { pos.MarketPosition = MarketPosition.Flat; pos.Quantity = 0; a.Orders.Add(work); }
            if (t == Et(2026, 12, 11, 17, 20)) { work.OrderState = OrderState.Cancelled; Autos.Add("agent lane-a is in Auto"); }
            if (t == Et(2026, 12, 11, 17, 25)) live1725 = Live("NQ");
            if (t == Et(2026, 12, 11, 17, 40)) Autos.Clear();
        });
        check(why1705 == "a position in NQ 12-26 on SIM-ROLL-1", "a position holds the roll, with why: " + why1705);
        List<string> pages; lock (Pages) pages = Pages.ToList();
        check(pages.Any(j => j.Contains("\"level\":\"warn\"") && j.Contains("NQ and MNQ roll to 03-27 is due (the calendar roll: from the close on 2026-12-11, 12-26 expires on 2026-12-18) but held: a position in NQ 12-26 on SIM-ROLL-1")),
              "the page is told why, at once (a warn status: the open is far off)");
        check(pages.Any(j => j.Contains("held: a working order in MNQ 12-26 on SIM-ROLL-1")) && pages.Any(j => j.Contains("held: agent lane-a is in Auto")) && live1725 == "NQ 12-26",
              "then a working order in the micro, then a trader in Auto, each said");
        ChartBridgeRollRecord r = ChartBridgeRoll.PairOf("NQ").LastRoll;
        check(Live("NQ") == "NQ 03-27" && r != null && r.AtEt == Et(2026, 12, 11, 17, 40) && r.Session == D(2026, 12, 14), "clear at 17:40: it rolls then, in the weekend break");
        check(a.Calls.Count == 0, "the roll never asked the account anything (no submit, change, cancel or flatten)");
    }

    // ---------------------------------------------------------- held all weekend: loud, the session on the old contract, then rolled
    static void HeldThroughTheWeekend()
    {
        Fresh();
        Account a = Acct("SIM-ROLL-2");
        a.Orders.Add(new Order { Instrument = Inst("NQ 12-26"), OrderState = OrderState.Accepted, Quantity = 1, Name = "made-up good till cancelled" });
        string legion1700 = null, legion1735 = null, sundayLive = null;
        Drive(Et(2026, 12, 11, 16, 0), Et(2026, 12, 14, 17, 5), t =>
        {
            if (t == Et(2026, 12, 13, 17, 0)) legion1700 = ChartBridgeRoll.LegionJson();
            if (t == Et(2026, 12, 13, 17, 35)) legion1735 = ChartBridgeRoll.LegionJson();
            if (t == Et(2026, 12, 14, 10, 0)) sundayLive = Live("NQ");
            if (t == Et(2026, 12, 14, 12, 0)) a.Orders.Clear();
        });
        List<string> pages; lock (Pages) pages = Pages.ToList();
        check(legion1700 != null && legion1700.Contains("\"NQ\":{\"current\":\"12-26\",\"rollAt\":\"2026-12-11T17:00:00\",\"due\":true,\"held\":\"1 working order(s) in NQ or MNQ\",\"loud\":false"),
              "Legion's roll block, Sunday 17:00: due, held (counts only), not loud yet: " + legion1700);
        check(legion1735 != null && legion1735.Contains("\"loud\":true") && !legion1735.Contains("SIM-"), "from 17:30 Sunday it is loud in Legion's block, still no account name: " + legion1735);
        check(pages.Any(j => j.Contains("\"level\":\"error\"") && j.Contains("held: a working order in NQ 12-26 on SIM-ROLL-2") && j.Contains("THE NEXT SESSION OPENS SOON ON 12-26")),
              "and an error on the page from 17:30 Sunday, with why");
        check(sundayLive == "NQ 12-26" && pages.Any(j => j.Contains("\"level\":\"error\"") && j.Contains("NQ and MNQ stay on 12-26 for the session of 2026-12-14")),
              "the session of 2026-12-14 runs on 12-26 (no switch while open) and says so loudly");
        ChartBridgeRollRecord r = ChartBridgeRoll.PairOf("NQ").LastRoll;
        check(r != null && r.AtEt == Et(2026, 12, 14, 17, 0) && r.Session == D(2026, 12, 15) && Live("NQ") == "NQ 03-27", "cleared by hand at noon: it rolls at the next break (17:00 Monday)");
        check(a.Calls.Count == 0, "it never touched the order");
    }

    // ---------------------------------------------------------- an account that may trade but is not connected (the review of 0.8.3)
    static void Disconnected()
    {
        bool enabledWas = ChartBridgeOrders.Enabled, checksWas = ChartBridgeV3.AccountChecks;
        List<string> tradeWas = ChartBridgeOrders.TradeAccounts.ToList();
        try
        {
            Fresh();
            ChartBridgeOrders.Enabled = true; ChartBridgeSwitches.Note("accountChecks", "off");
            ChartBridgeOrders.TradeAccounts.Clear(); ChartBridgeOrders.TradeAccounts.Add("SIM-ROLL-C");
            Account a = Acct("SIM-ROLL-C");   // lists nothing: its connection is down
            Acct("SIM-ROLL-U");                // not tradable here: its connection does not matter
            Drive(Et(2026, 12, 11, 16, 58), Et(2026, 12, 11, 17, 3), null);
            check(Live("NQ") == "NQ 12-26" && ChartBridgeRoll.PairOf("NQ").HeldWhy == "SIM-ROLL-C is not connected (its positions and orders cannot be read)",
                  "a tradable account with no connection lists nothing, so it holds the roll (never read as flat): " + ChartBridgeRoll.PairOf("NQ").HeldWhy);
            a.Connection = new Connection { Status = ConnectionStatus.Connected };
            Drive(Et(2026, 12, 11, 17, 4), Et(2026, 12, 11, 17, 5), null);
            check(Live("NQ") == "NQ 03-27", "connected and flat: it rolls");
        }
        finally
        {
            ChartBridgeOrders.Enabled = enabledWas; ChartBridgeSwitches.Note("accountChecks", checksWas ? "on" : "off");
            ChartBridgeOrders.TradeAccounts.Clear(); ChartBridgeOrders.TradeAccounts.AddRange(tradeWas);
        }
    }

    // ---------------------------------------------------------- the last minute before the open (the review of 0.8.3)
    static void NearTheOpen()
    {
        Fresh();
        Account a = Acct("SIM-ROLL-N");
        Position pos = new Position { Instrument = Inst("NQ 12-26"), MarketPosition = MarketPosition.Long, Quantity = 1 };
        a.Positions.Add(pos);
        Drive(Et(2026, 12, 11, 16, 58), Et(2026, 12, 13, 17, 58), null);
        pos.MarketPosition = MarketPosition.Flat; pos.Quantity = 0;
        Drive(Et(2026, 12, 13, 17, 59), Et(2026, 12, 13, 18, 5), null);
        check(Live("NQ") == "NQ 12-26" && ChartBridgeRoll.PairOf("NQ").LastRoll == null, "flat at 17:59 Sunday: no roll in the last minute before the open, nor while open: " + (ChartBridgeRoll.PairOf("NQ").LastRoll == null ? "none" : ChartBridgeRoll.PairOf("NQ").LastRoll.AtEt.ToString("s")) + " " + Live("NQ"));
    }

    // ---------------------------------------------------------- the old contract expired while held (rule 5)
    static void Expired()
    {
        Fresh();
        Account a = Acct("SIM-ROLL-5");
        a.Positions.Add(new Position { Instrument = Inst("NQ 03-27"), MarketPosition = MarketPosition.Long, Quantity = 1 });
        a.Orders.Add(new Order { Instrument = Inst("MNQ 03-27"), OrderState = OrderState.Working, Quantity = 1, Name = "made-up" });
        Drive(Et(2026, 12, 11, 16, 0), Et(2026, 12, 11, 17, 5), null);
        check(Live("NQ") == "NQ 03-27", "a position and a working order in the new contract (03-27) do not hold the roll");
        Fresh();
        a = Acct("SIM-ROLL-4");
        a.Positions.Add(new Position { Instrument = Inst("NQ 12-26"), MarketPosition = MarketPosition.Long, Quantity = 1 });
        Drive(Et(2026, 12, 11, 16, 0), Et(2026, 12, 18, 17, 5), null);
        ChartBridgeRollRecord r = ChartBridgeRoll.PairOf("NQ").LastRoll;
        check(Live("NQ") == "NQ 03-27" && r != null && r.AtEt == Et(2026, 12, 18, 17, 0) && r.Session == D(2026, 12, 21), "12-26 has expired: at the break after its last session it rolls though held");
        check(OutputCount("12-26 has expired, so it rolled though it was held: a position in NQ 12-26 on SIM-ROLL-4") == 1, "said loudly, with what held it");
        string dx = ChartBridgeRoll.DiagJson();
        check(!dx.Contains("SIM-ROLL-4") && dx.Contains("rolled though it was held: 1 position(s) in NQ or MNQ"), "/diag's lastRollLine after a forced roll: counts, never the account's name (the review of 0.8.3): " + dx);
        check(a.Calls.Count == 0, "the forced roll asked the account nothing");
    }

    // ---------------------------------------------------------- contract.<ROOT>
    static void Pins()
    {
        Fresh();
        ChartBridgeConfig.ContractOverride["NQ"] = "NQ 12-26";
        Drive(Et(2026, 12, 11, 16, 0), Et(2026, 12, 11, 17, 5), null);
        check(Swaps.Count == 1 && Swaps[0].Count == 1 && Swaps[0]["MNQ"].FullName == "MNQ 03-27", "contract.NQ pins NQ: the roll switches MNQ only");
        check(ChartBridgeBars.FrontContract("NQ", D(2026, 12, 16)) == "NQ 12-26", "the pinned NQ's bars keep the pin");
        string d = ChartBridgeRoll.DiagJson(), lg = ChartBridgeRoll.LegionJson();
        check(d.Contains("\"pinWarning\":\"contract.NQ pins 12-26, but the calendar roll is on 03-27: remove the line from config.txt and press F5 in a session break\"") && lg.Contains("\"pinned\":true") && lg.Contains("\"pinWarning\":\"contract.NQ pins 12-26"),
              "a pin the calendar has rolled past is said (/diag and Legion): " + d);
        Fresh();
        ChartBridgeConfig.ContractOverride["NQ"] = "NQ 03-27"; ChartBridgeConfig.ContractOverride["MNQ"] = "MNQ 03-27";
        Drive(Et(2026, 12, 15, 21, 0), Et(2026, 12, 15, 21, 5), null);
        string d2 = ChartBridgeRoll.DiagJson();
        check(Swaps.Count == 0 && d2.Contains("\"pinWarning\":null") && d2.Contains("never rolled"), "pins on 03-27 tonight (both PCs, 2026-12-15): no warning, the pair never rolls while pinned");
        Drive(Et(2027, 3, 12, 16, 50), Et(2027, 3, 12, 17, 5), null);
        check(ChartBridgeRoll.DiagJson().Contains("\"pinWarning\":\"contract.NQ pins 03-27 and contract.MNQ pins 03-27, but the calendar roll is on 06-27"), "a pin left in place is said at the next roll (March 2027)");
    }

    // ---------------------------------------------------------- restarts, and a PC off through the roll (rule 4)
    static void Restart(DateTime at)
    {
        ChartBridgeRoll.Stop();      // saves
        ChartBridgeRoll.Reset();     // as a new run: nothing in memory
        now = at;
        ChartBridgeRoll.Load(at);
        ChartBridgeRoll.StartForHarness();
    }
    static void Restarts()
    {
        Fresh();
        Drive(Et(2026, 12, 10, 12, 0), Et(2026, 12, 10, 12, 5), null);
        Restart(Et(2026, 12, 11, 10, 0));
        check(Live("NQ") == "NQ 12-26", "a restart before the roll keeps 12-26");

        // off from Thursday through the weekend: the start on Monday afternoon (market open) serves 12-26 for a moment; the first
        // look with nothing held makes the roll live, recorded for the session of 2026-12-14
        Fresh();
        Drive(Et(2026, 12, 10, 12, 0), Et(2026, 12, 10, 12, 5), null);
        Restart(Et(2026, 12, 14, 14, 0));
        string atStart = Live("NQ");
        Drive(Et(2026, 12, 14, 14, 0), Et(2026, 12, 14, 14, 1), null);
        ChartBridgeRollRecord r = ChartBridgeRoll.PairOf("NQ").LastRoll;
        check(atStart == "NQ 12-26" && Live("NQ") == "NQ 03-27" && Live("MES") == "MES 03-27" && r != null && r.Why == "calendar at start" && r.Session == D(2026, 12, 14),
              "a PC off through the roll (WORK's case) rolls at its first look once nothing holds it, recorded for the session of 2026-12-14");
        check(AllSwaps.Count == 2 && ChartBridgeRoll.LastText("NQ") != null && ChartBridgeRoll.LastText("NQ").StartsWith("Rolled NQ and MNQ to 03-27 for the session of 2026-12-14 at the start (ChartBridge was off at the roll"),
              "a live switch per pair, and it says so: " + ChartBridgeRoll.LastText("NQ"));

        // the same start with a working order left in 12-26: held (the order stays manageable), loud, never touched; then rolled
        Fresh();
        Drive(Et(2026, 12, 10, 12, 0), Et(2026, 12, 10, 12, 5), null);
        Account a = Acct("SIM-ROLL-6");
        Order left = new Order { Instrument = Inst("NQ 12-26"), OrderState = OrderState.Working, Quantity = 1, Name = "made-up" };
        a.Orders.Add(left);
        Restart(Et(2026, 12, 14, 14, 0));
        Drive(Et(2026, 12, 14, 14, 0), Et(2026, 12, 14, 14, 3), null);
        List<string> pages; lock (Pages) pages = Pages.ToList();
        check(Live("NQ") == "NQ 12-26" && Live("ES") == "ES 03-27" && pages.Any(j => j.Contains("\"level\":\"error\"") && j.Contains("NQ and MNQ stay on 12-26 for the session of 2026-12-14") && j.Contains("held: a working order in NQ 12-26 on SIM-ROLL-6")) &&
              ChartBridgeRoll.LegionJson().Contains("\"held\":\"1 working order(s) in NQ or MNQ\",\"loud\":true") && a.Calls.Count == 0,
              "a start with a working order left in 12-26 does not switch NQ (ES, clear, does): loud on the page and in Legion, the order untouched");
        left.OrderState = OrderState.Cancelled;
        Drive(Et(2026, 12, 14, 14, 4), Et(2026, 12, 14, 14, 5), null);
        check(Live("NQ") == "NQ 03-27" && ChartBridgeRoll.PairOf("NQ").LastRoll.Why == "calendar at start", "cancelled by hand: the next look rolls it");

        // the review of 0.8.3, case A: a roll held at the Friday break, then a restart on Saturday: still held, never skipped
        Fresh();
        a = Acct("SIM-ROLL-7");
        a.Positions.Add(new Position { Instrument = Inst("NQ 12-26"), MarketPosition = MarketPosition.Long, Quantity = 1 });
        Drive(Et(2026, 12, 11, 16, 50), Et(2026, 12, 11, 17, 5), null);
        Restart(Et(2026, 12, 12, 10, 0));
        Drive(Et(2026, 12, 12, 10, 0), Et(2026, 12, 12, 10, 5), null);
        check(Live("NQ") == "NQ 12-26" && ChartBridgeRoll.PairOf("NQ").HeldWhy == "a position in NQ 12-26 on SIM-ROLL-7", "case A: held Friday, restart Saturday: still 12-26 and held");
        // case B: the hold carried into the Monday session, a restart at 10:30 with the market open: no switch mid-session
        Restart(Et(2026, 12, 14, 10, 30));
        Drive(Et(2026, 12, 14, 10, 30), Et(2026, 12, 14, 10, 40), null);
        check(Live("NQ") == "NQ 12-26" && ChartBridgeRoll.PairOf("NQ").LastRoll == null, "case B: held into Monday, restart with the market open: still 12-26, no switch");
        // case D: stopped at 16:55 Friday (nothing latched yet), started at 17:05 with the position: held, not switched
        Fresh();
        a = Acct("SIM-ROLL-8");
        a.Positions.Add(new Position { Instrument = Inst("NQ 12-26"), MarketPosition = MarketPosition.Long, Quantity = 1 });
        Drive(Et(2026, 12, 11, 16, 50), Et(2026, 12, 11, 16, 55), null);
        Restart(Et(2026, 12, 11, 17, 5));
        Drive(Et(2026, 12, 11, 17, 5), Et(2026, 12, 11, 17, 10), null);
        check(Live("NQ") == "NQ 12-26" && ChartBridgeRoll.PairOf("NQ").LastRoll == null && ChartBridgeRoll.PairOf("NQ").HeldWhy == "a position in NQ 12-26 on SIM-ROLL-8",
              "case D: off 16:55 to 17:05 Friday with a position: held, not switched");

        // after the roll: a restart keeps 03-27; past 12-26's expiry the decision stands
        Fresh();
        Drive(Et(2026, 12, 11, 16, 0), Et(2026, 12, 11, 17, 5), null);
        Restart(Et(2026, 12, 15, 9, 0));
        check(Live("NQ") == "NQ 03-27" && ChartBridgeRoll.SessionContract("NQ", D(2026, 12, 11)) == "NQ 12-26", "a restart after the roll keeps 03-27 and the per-session contracts");
        Restart(Et(2026, 12, 21, 9, 0));
        check(Live("NQ") == "NQ 03-27" && ChartBridgeRoll.PairOf("NQ").Current == "03-27", "after 12-26's expiry: 03-27 still in force");
    }

    // ---------------------------------------------------------- a 0.8.1 file reads
    static void OldFile()
    {
        Fresh();
        File.WriteAllText(ChartBridgeRoll.FilePath, "# ChartBridge contract roll (0.8.1)\npair\tNQ\tcurrent=12-26\tdue=backstop\tdueSession=2026-12-10\tcross=\tsess=2026-12-10\tfirst=2026-12-09T18:00:00\tlast=2026-12-10T16:59:00\tvotes=0\tbelow=900\n");
        Restart(Et(2026, 12, 10, 18, 30));
        ChartBridgeRollPair p = ChartBridgeRoll.PairOf("NQ");
        check(p.Current == "12-26" && p.Due == "calendar", "a 0.8.1 line reads (its volume fields ignored, a due backstop counts as due)");
        Drive(Et(2026, 12, 11, 16, 58), Et(2026, 12, 11, 17, 2), null);
        check(Live("NQ") == "NQ 03-27", "and rolls at the next break with nothing held");
    }

    // ---------------------------------------------------------- two PCs
    static void TwoPcs()
    {
        ChartBridgeRollPair a = new ChartBridgeRollPair("NQ"), b = new ChartBridgeRollPair("NQ");
        DateTime start = Et(2026, 12, 3, 17, 0);
        a.LiveMonth(start); b.LiveMonth(start.AddHours(30));
        ChartBridgeRollRecord ra = null, rb = null;
        for (DateTime t = start; t <= Et(2026, 12, 18, 16, 0); t = t.AddMinutes(1))
        {
            ChartBridgeRollRecord x = a.Step(t, () => null), y = b.Step(t.AddSeconds(25), () => null);
            if (x != null) ra = x; if (y != null) rb = y;
        }
        check(ra != null && rb != null && ra.To == rb.To && ra.Session == rb.Session && a.Current == b.Current && ra.Session == D(2026, 12, 14),
              "two PCs (started a day apart, one looking 25 s later each minute) roll to the same contract for the same session (" + (ra != null ? ra.Session.ToString("yyyy-MM-dd") : "none") + ")");
    }

    // ---------------------------------------------------------- per session (bars, the tick file)
    static void PerSession()
    {
        ChartBridgeRollPair p = new ChartBridgeRollPair("ES");
        p.LiveMonth(Et(2026, 12, 9, 12, 0));
        check(p.SessionMonth(D(2026, 12, 9)) == "12-26" && p.SessionMonth(D(2026, 9, 10)) == "09-26", "no roll recorded: the contract in use within its life, the date rule before it");
        string note = p.Take("roll\tES\tfrom=12-26\tto=03-27\tsession=2026-12-14\tat=2026-12-11T17:00:00\twhy=calendar", Et(2026, 12, 14, 10, 0));
        check(note == null && p.SessionMonth(D(2026, 12, 11)) == "12-26" && p.SessionMonth(D(2026, 12, 14)) == "03-27" && p.SessionMonth(D(2027, 1, 5)) == "03-27",
              "a roll recorded: before its first session the old contract, from it on the new one");
        check(p.Take("roll\tES\tfrom=12-26\tto=06-27\tsession=2026-12-14", Et(2026, 12, 14, 10, 0)) != null, "a roll line that skips a quarter is not read");
    }

    // ---------------------------------------------------------- the next contract not in NinjaTrader
    static void NotFound()
    {
        Fresh();
        NotThere.Add("MNQ 03-27");
        Drive(Et(2026, 12, 11, 16, 58), Et(2026, 12, 11, 17, 3), null);
        check(Swaps.Count == 0 && Live("NQ") == "NQ 12-26" && ChartBridgeRoll.PairOf("NQ").HeldWhy == "MNQ 03-27 not found in NinjaTrader", "MNQ 03-27 not found: no half switch, the pair waits and says why");
        NotThere.Clear();
        Drive(Et(2026, 12, 11, 17, 4), Et(2026, 12, 11, 17, 5), null);
        check(Swaps.Count == 1 && Live("MNQ") == "MNQ 03-27", "found again: both switch together");
    }

    // ---------------------------------------------------------- the server's switch
    static void Server()
    {
        Fresh();
        FieldInfo instF = typeof(ChartBridgeServer).GetField("Instruments", PS), ctsF = typeof(ChartBridgeServer).GetField("cts", PS);
        List<MarketData> feeds = (List<MarketData>)typeof(ChartBridgeServer).GetField("Feeds", PS).GetValue(null);
        Dictionary<string, MarketData> feedOf = (Dictionary<string, MarketData>)typeof(ChartBridgeServer).GetField("FeedOf", PS).GetValue(null);
        object instWas = instF.GetValue(null);
        List<MarketData> feedsWas = feeds.ToList();
        Dictionary<string, MarketData> feedOfWas = new Dictionary<string, MarketData>(feedOf);
        now = Et(2026, 12, 14, 17, 10);
        try
        {
            Dictionary<string, Instrument> served = new Dictionary<string, Instrument> { { "NQ", Inst("NQ 12-26") }, { "MNQ", Inst("MNQ 12-26") }, { "ES", Inst("ES 12-26") } };
            instF.SetValue(null, served);
            feeds.Clear(); feedOf.Clear();
            ChartBridgeServer.ResetBooks(DateTime.MinValue);
            typeof(ChartBridgeServer).GetMethod("SubscribeMarketData", PS).Invoke(null, null);
            MarketData oldNq = feedOf["NQ"], oldEs = feedOf["ES"];
            check(ChartBridgeServer.SwapContracts(new Dictionary<string, Instrument> { { "NQ", Inst("NQ 03-27") } }) == "ChartBridge is not running (its next start serves the new contract)", "not running: no switch, said why");
            ctsF.SetValue(null, new CancellationTokenSource());
            string err = ChartBridgeServer.SwapContracts(new Dictionary<string, Instrument> { { "NQ", Inst("NQ 03-27") }, { "MNQ", Inst("MNQ 03-27") } });
            check(err == null, "the switch runs: " + err);
            check(ChartBridgeServer.InstrumentFor("NQ") == Inst("NQ 03-27") && ChartBridgeServer.InstrumentFor("MNQ") == Inst("MNQ 03-27") && ChartBridgeServer.InstrumentFor("ES") == Inst("ES 12-26"),
                  "NQ and MNQ serve 03-27 now, ES as it was");
            check(ChartBridgeServer.RootFor(Inst("NQ 12-26")) == null && ChartBridgeServer.RootFor(Inst("NQ 03-27")) == "NQ", "the old contract is no longer served (its orders and positions are not the chart's)");
            check(!object.ReferenceEquals(instF.GetValue(null), served) && served["NQ"] == Inst("NQ 12-26"), "the contracts' table is replaced whole (a reader walking the old one never sees it change)");
            check(oldNq.Listeners == 0 && oldEs.Listeners == 1 && feedOf["NQ"] != oldNq && feedOf["NQ"].Listeners == 1 && feeds.Contains(feedOf["MNQ"]) && !feeds.Contains(oldNq) && feeds.Count == 3,
                  "the old NQ subscription is let go, the new one listens, ES's is untouched");
        }
        finally
        {
            ctsF.SetValue(null, null);
            instF.SetValue(null, instWas);
            feeds.Clear(); feeds.AddRange(feedsWas);
            feedOf.Clear(); foreach (KeyValuePair<string, MarketData> kv in feedOfWas) feedOf[kv.Key] = kv.Value;
            ChartBridgeServer.ResetBooks(DateTime.MinValue);
        }
    }

    // ---------------------------------------------------------- /diag
    static void Diag()
    {
        Fresh();
        now = Et(2026, 12, 10, 12, 0);
        string before = ChartBridgeRoll.DiagJson();
        check(before.Contains("\"NQ\":{\"roots\":[\"NQ\",\"MNQ\"],\"switched\":[\"NQ\",\"MNQ\"],\"pinned\":{}") &&
              before.Contains("\"current\":\"12-26\",\"next\":\"03-27\",\"expiry\":\"2026-12-18\",\"rollAt\":\"2026-12-11T17:00:00\",\"rollSession\":\"2026-12-14\""),
              "/diag roll: the pair, its roots, the contract and the roll's dates: " + before);
        Acct("SIM-ROLL-9").Positions.Add(new Position { Instrument = Inst("NQ 12-26"), MarketPosition = MarketPosition.Long, Quantity = 3 });
        Drive(Et(2026, 12, 11, 16, 58), Et(2026, 12, 11, 17, 2), null);
        string held = ChartBridgeRoll.DiagJson();
        check(held.Contains("\"held\":\"1 position(s) in NQ or MNQ\"") && !held.Contains("SIM-ROLL-9"), "/diag's held reason: counts, never the account's name: " + held);
    }
}
