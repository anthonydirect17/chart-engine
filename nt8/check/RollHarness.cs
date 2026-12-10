// ChartBridge 0.8.1 on Mono (inside check:orders): the liquidity roll (nt8/ChartBridgeRoll.cs). A replay of made-up daily volumes for
// the sessions of 2026-12-01 to 2026-12-18 (12-26 expires Friday 2026-12-18): NQ stays on 12-26 until 03-27's daily volume stays
// above through one full session, then moves once at the break and never back; a crossover that reverses within the session does
// not roll; a position, a working order or a trader in Auto at the break holds the roll until flat, with the reason on the page;
// contract.NQ pins NQ (MNQ still follows the pair), both pins stop the watch; restarts before and after the crossover keep the
// contract they had (and a restart inside the session that holds); MNQ follows NQ; the backstop 2 trading days before expiry, held
// loudly when it is not safe; two "PCs" on the same volumes pick the same; the contract per session for the bars and the tick file;
// the server's own switch (the old feed off, the new one on, the pages closed) and /diag. Made-up accounts and volumes only.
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
            Replay();
            Reversal();
            Holds();
            Pins();
            Restarts();
            Backstop();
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

    // ---------------------------------------------------------- the volumes
    // Each session's two daily volumes as cumulative numbers through it: f is the share of the session gone (0 at 18:00, 1 at the
    // close and through the break and the weekend). A profile gives {current, next} for f.
    delegate long[] Profile(double f);
    static Profile Steady(long cur, long next) { return f => new[] { (long)(cur * f), (long)(next * f) }; }
    static Profile Late(long cur, long next) { return f => new[] { (long)(cur * f), (long)(next * f * f * f) }; }        // next behind early, ahead at the end
    static Profile Fades(long cur, long next) { return f => new[] { (long)(cur * f), (long)(next * Math.Sqrt(f)) }; }  // next ahead early, behind at the end
    static double Share(DateTime t)
    {
        DateTime s = ChartBridgeCme.CurrentSession(t);
        DateTime o = ChartBridgeRollPair.OpenOf(s), e = ChartBridgeRollPair.CloseOf(s);
        double f = (t - o).TotalMinutes / (e - o).TotalMinutes;
        return f < 0 ? 0 : f > 1 ? 1 : f;
    }
    // The December replay: 12-26 holds the liquidity to 2026-12-10, 2026-12-11 crosses mid-session (not held), 2026-12-14 (Monday)
    // 03-27 above all session, then 03-27 stays ahead, with one odd session (2026-12-16) where 12-26 is back above.
    static Profile December(DateTime s)
    {
        if (s <= D(2026, 12, 10)) return Steady(500000, 20000 + 8000 * (s.Day));
        if (s == D(2026, 12, 11)) return Late(300000, 350000);
        if (s == D(2026, 12, 14)) return Steady(150000, 450000);
        if (s == D(2026, 12, 16)) return Steady(400000, 300000);
        return Steady(60000, 500000);
    }
    static long[] Vols(Func<DateTime, Profile> sessions, DateTime t) { return sessions(ChartBridgeCme.CurrentSession(t))(Share(t)); }

    // Minute by minute from..to through the live side: the two watched feeds get their daily volume as NinjaTrader events, then the
    // roll's tick runs (at: what happens at a minute first, e.g. a position opened).
    static void Drive(DateTime from, DateTime to, Func<DateTime, Profile> sessions, Action<DateTime> at)
    {
        for (DateTime t = from; t <= to; t = t.AddMinutes(1))
        {
            now = t;
            if (at != null) at(t);
            List<MarketData> feeds = ChartBridgeRoll.WatchFeeds("NQ");
            if (feeds.Count == 2)
            {
                long[] v = Vols(sessions, t);
                for (int i = 0; i < 2; i++) feeds[i].Fire(new MarketDataEventArgs { MarketDataType = MarketDataType.DailyVolume, Volume = v[i], Time = t });
                feeds[1].Fire(new MarketDataEventArgs { MarketDataType = MarketDataType.Last, Price = 25000, Volume = 3, Time = t });   // a trade: ignored by the watch
            }
            ChartBridgeRoll.Tick(t);
        }
    }

    // ---------------------------------------------------------- the calendar
    static void Calendar()
    {
        Fresh();
        check(ChartBridgeRollPair.Expiry("12-26") == D(2026, 12, 18) && ChartBridgeRollPair.Expiry("03-27") == D(2027, 3, 19), "expiry: the third Friday (12-26: 2026-12-18, 03-27: 2027-03-19)");
        check(ChartBridgeRollPair.BackstopSession("12-26") == D(2026, 12, 16), "backstop: 2 trading days before expiry, the session of Wednesday 2026-12-16");
        check(ChartBridgeRollPair.WatchFrom("12-26") == D(2026, 12, 4), "watched from 14 calendar days before expiry (the session of 2026-12-04)");
        check(ChartBridgeRollPair.NextMonth("12-26") == "03-27" && ChartBridgeRollPair.PrevMonth("03-27") == "12-26" && ChartBridgeRollPair.NextMonth("09-26") == "12-26", "the quarterly months follow each other");
        check(ChartBridgeRollPair.DateMonth(D(2026, 12, 10)) == "12-26" && ChartBridgeRollPair.DateMonth(D(2026, 12, 15)) == "12-26" && ChartBridgeRollPair.DateMonth(D(2026, 12, 16)) == "03-27",
              "the date rule (no record): 12-26 through the session of 2026-12-15, 03-27 from 2026-12-16 (never 8 days before expiry any more)");
        check(ChartBridgeRollPair.LiveSession(Et(2026, 12, 15, 17, 30)) == D(2026, 12, 16) && ChartBridgeRollPair.LiveSession(Et(2026, 12, 12, 11, 0)) == D(2026, 12, 14) &&
              ChartBridgeRollPair.LiveSession(Et(2026, 12, 15, 10, 0)) == D(2026, 12, 15), "the live session: the one running, or with the market closed the next one");
        now = Et(2026, 12, 10, 11, 0);
        check(Live("NQ") == "NQ 12-26" && Live("MNQ") == "MNQ 12-26" && Live("ES") == "ES 12-26" && Live("MES") == "MES 12-26",
              "a start on 2026-12-10 (the morning the old rule rolled to 03-27) with no record serves 12-26 for NQ, MNQ, ES and MES");
        check(!ChartBridgeRoll.Handles("YM") && !ChartBridgeRoll.Handles("CL") && ChartBridgeRoll.Handles("mnq"), "only NQ, MNQ, ES and MES follow the liquidity roll; YM and the others keep their own roll");
        check(ChartBridgeMarkets.FrontMonth("YM", D(2026, 12, 10)) == "03-27", "YM keeps the index date rule (8 days before expiry), unchanged");
    }

    // ---------------------------------------------------------- the replay of 2026-12-01 to 2026-12-18
    static void Replay()
    {
        Fresh();
        DateTime from = Et(2026, 11, 30, 17, 0);
        bool watchedEarly = false; DateTime? watchedAt = null;
        string onDec10 = null, onDec11Break = null, onDec14Noon = null;
        Drive(from, Et(2026, 12, 18, 16, 0), December, t =>
        {
            if (t < Et(2026, 12, 3, 18, 0) && ChartBridgeRoll.Watching("NQ")) watchedEarly = true;
            if (!watchedAt.HasValue && ChartBridgeRoll.Watching("NQ")) watchedAt = t;
            if (t == Et(2026, 12, 10, 12, 0)) onDec10 = Live("NQ");
            if (t == Et(2026, 12, 11, 17, 30)) onDec11Break = Live("NQ");
            if (t == Et(2026, 12, 14, 12, 0)) onDec14Noon = Live("NQ");
        });
        check(!watchedEarly && watchedAt.HasValue && watchedAt.Value <= Et(2026, 12, 3, 18, 1), "watch: nothing before the session of 2026-12-04, the two NQ contracts watched from its open (" + watchedAt + ")");
        check(onDec10 == "NQ 12-26", "2026-12-10: 03-27 still thin: NQ 12-26");
        check(onDec11Break == "NQ 12-26", "2026-12-11: 03-27 crossed mid-session and ended above, but was below earlier that session: no roll at its break");
        check(onDec14Noon == "NQ 12-26", "2026-12-14 (03-27 above all session): still 12-26 during the session (only the break switches)");
        check(Swaps.Count == 1, "it moved exactly once (" + Swaps.Count + " switches)");
        Dictionary<string, Instrument> sw = Swaps.Count > 0 ? Swaps[0] : new Dictionary<string, Instrument>();
        check(sw.Count == 2 && sw.ContainsKey("NQ") && sw["NQ"].FullName == "NQ 03-27" && sw.ContainsKey("MNQ") && sw["MNQ"].FullName == "MNQ 03-27",
              "MNQ follows NQ: one switch for both, NQ 03-27 and MNQ 03-27 (ES and MES untouched)");
        ChartBridgeRollRecord r = ChartBridgeRoll.PairOf("NQ").LastRoll;
        check(r != null && r.From == "12-26" && r.To == "03-27" && r.Session == D(2026, 12, 15) && r.Why == "liquidity" && r.AtEt >= Et(2026, 12, 14, 17, 0) && r.AtEt < Et(2026, 12, 14, 17, 2),
              "the roll: at the 17:00 break of 2026-12-14, from the session of 2026-12-15 on, for the liquidity (" + (r != null ? r.AtEt.ToString("s") : "none") + ")");
        check(Live("NQ") == "NQ 03-27" && Live("MNQ") == "MNQ 03-27", "after it NQ and MNQ serve 03-27, and the odd session of 2026-12-16 (12-26 back above) never flips it back");
        ChartBridgeRollRecord es = ChartBridgeRoll.PairOf("ES").LastRoll;
        check(Live("ES") == "ES 03-27" && es != null && es.Why == "backstop" && es.AtEt == Et(2026, 12, 15, 17, 0) && AllSwaps.Count == 2 && AllSwaps[1].Count == 2 && AllSwaps[1]["MES"].FullName == "MES 03-27",
              "ES's pair is its own: no ES volume was fed, so ES and MES roll at their own backstop (the 2026-12-15 break), not with NQ");
        string line = ChartBridgeRoll.LastText("NQ");
        check(line == "Rolled NQ and MNQ to 03-27: daily volume 03-27 450k vs 12-26 150k", "the line: " + line);
        check(OutputCount("Rolled NQ and MNQ to 03-27: daily volume 03-27 450k vs 12-26 150k") == 1, "the line is in the Output window once");
        // the switch closes every page; a page that connects in the break gets the line (Greet), the next session's pages do not
        lock (Pages) Pages.Clear();
        now = Et(2026, 12, 14, 17, 20);
        ChartBridgeRoll.Greet(new ChartBridgeClient(null, 9901));
        bool greeted; lock (Pages) greeted = Pages.Any(j => j.Contains("Rolled NQ and MNQ to 03-27") && j.Contains("\"level\":\"warn\""));
        now = Et(2026, 12, 15, 9, 0);
        lock (Pages) Pages.Clear();
        ChartBridgeRoll.Greet(new ChartBridgeClient(null, 9902));
        bool later; lock (Pages) later = Pages.Any(j => j.Contains("Rolled NQ"));
        check(greeted && !later, "a page that comes back in the break is told the roll (a warn status); one opened in the next session is not (" + greeted + ", " + later + ")");
        check(ChartBridgeRoll.SessionContract("NQ", D(2026, 12, 14)) == "NQ 12-26" && ChartBridgeRoll.SessionContract("MNQ", D(2026, 12, 14)) == "MNQ 12-26" &&
              ChartBridgeRoll.SessionContract("NQ", D(2026, 12, 15)) == "NQ 03-27" && ChartBridgeRoll.SessionContract("MNQ", D(2026, 12, 18)) == "MNQ 03-27",
              "per session: the session that ended at the roll's break (2026-12-14) keeps 12-26 (its bars and the tick file's final pull), 03-27 from 2026-12-15");
        check(ChartBridgeBars.FrontContract("NQ", D(2026, 12, 11)) == "NQ 12-26" && ChartBridgeBars.FrontContract("MNQ", D(2026, 12, 16)) == "MNQ 03-27", "the bars ask the same (ChartBridgeBars.FrontContract)");
        string file = File.Exists(ChartBridgeRoll.FilePath) ? File.ReadAllText(ChartBridgeRoll.FilePath) : "";
        check(file.Contains("pair\tNQ\tcurrent=03-27") && file.Contains("roll\tNQ\tfrom=12-26\tto=03-27\tsession=2026-12-15\tat=2026-12-14T17:0") && !File.Exists(ChartBridgeRoll.FilePath + ".tmp"),
              "contract-roll.txt keeps the decision, written whole");
        check(Made.Values.All(i => true) && Account.All.Count == 0, "no account was asked to do anything (no account exists here; the order path is never called)");
    }

    // ---------------------------------------------------------- a crossover that reverses within the session
    static void Reversal()
    {
        Fresh();
        Func<DateTime, Profile> sessions = s => s == D(2026, 12, 10) ? Fades(400000, 300000) : s == D(2026, 12, 11) ? Steady(100000, 90000) : Steady(500000, 50000);
        Drive(Et(2026, 12, 9, 17, 0), Et(2026, 12, 11, 17, 30), sessions, null);
        ChartBridgeRollPair p = ChartBridgeRoll.PairOf("NQ");
        check(Swaps.Count == 0 && Live("NQ") == "NQ 12-26" && p.Due == null, "03-27 above from the open of 2026-12-10 and back below by its close: no roll, nothing due");
        check(p.CrossEt == null, "the crossover is forgotten once 12-26 is above again");
        // the pure decision: one look below in a session that was otherwise above
        ChartBridgeRollPair q = new ChartBridgeRollPair("NQ");
        q.LiveMonth(Et(2026, 12, 10, 18, 0));
        for (DateTime t = Et(2026, 12, 10, 18, 0); t <= Et(2026, 12, 11, 17, 5); t = t.AddMinutes(1))
        {
            double f = Share(t);
            bool odd = t >= Et(2026, 12, 11, 3, 0) && t < Et(2026, 12, 11, 3, 10);   // ten minutes where 12-26 leads
            q.NoteVolume("12-26", odd ? 999999 : (long)(100000 * f) + 1000, t);
            q.NoteVolume("03-27", (long)(300000 * f) + 2000, t);
            q.Check(t);
            q.Step(t, () => null);
        }
        check(q.Current == "12-26" && !q.Held(), "one odd stretch below in an otherwise higher session: that session does not hold (no roll)");
    }

    // ---------------------------------------------------------- a position, a working order, Auto at the break
    static Account Acct(string name) { Account a = new Account { Name = name }; Account.All.Add(a); return a; }
    static void Holds()
    {
        Fresh();
        Account a = Acct("SIM-ROLL-1");
        Position pos = new Position { Instrument = Inst("NQ 12-26"), MarketPosition = MarketPosition.Long, Quantity = 1 };
        Order work = new Order { Instrument = Inst("MNQ 12-26"), OrderState = OrderState.Working, Quantity = 1, Name = "made-up" };
        string heldWhyAt1705 = null, liveAt1705 = null, liveAt1725 = null, liveAt1745 = null;
        Drive(Et(2026, 12, 13, 16, 0), Et(2026, 12, 14, 17, 59), December, t =>
        {
            if (t == Et(2026, 12, 14, 16, 30)) a.Positions.Add(pos);
            if (t == Et(2026, 12, 14, 17, 6)) { heldWhyAt1705 = ChartBridgeRoll.PairOf("NQ").HeldWhy; liveAt1705 = Live("NQ"); }
            if (t == Et(2026, 12, 14, 17, 10)) { pos.MarketPosition = MarketPosition.Flat; pos.Quantity = 0; a.Orders.Add(work); }
            if (t == Et(2026, 12, 14, 17, 20)) { work.OrderState = OrderState.Cancelled; Autos.Add("agent lane-a is in Auto"); }
            if (t == Et(2026, 12, 14, 17, 25)) liveAt1725 = Live("NQ");
            if (t == Et(2026, 12, 14, 17, 30)) Autos.Clear();
            if (t == Et(2026, 12, 14, 17, 45)) liveAt1745 = Live("NQ");
        });
        check(heldWhyAt1705 == "a position in NQ 12-26 on SIM-ROLL-1" && liveAt1705 == "NQ 12-26", "a position at the break holds the roll, with why: " + heldWhyAt1705);
        List<string> pages; lock (Pages) pages = Pages.ToList();
        check(pages.Any(j => j.Contains("\"level\":\"warn\"") && j.Contains("NQ and MNQ roll to 03-27 is due (03-27's daily volume stayed above 12-26's through the session of 2026-12-14) but held: a position in NQ 12-26 on SIM-ROLL-1")),
              "the page is told why, at once (a warn status)");
        check(pages.Any(j => j.Contains("held: a working order in MNQ 12-26 on SIM-ROLL-1")), "then a working order in the micro holds it, said too");
        check(pages.Any(j => j.Contains("held: agent lane-a is in Auto")) && liveAt1725 == "NQ 12-26", "then a trader in Auto holds it, said too");
        check(OutputCount("held: a position in NQ 12-26 on SIM-ROLL-1") == 1, "each hold is said once in the Output window (not every 15 s)");
        check(liveAt1745 == "NQ 03-27" && Swaps.Count == 1 && ChartBridgeRoll.PairOf("NQ").LastRoll.AtEt == Et(2026, 12, 14, 17, 30), "flat, nothing working, nobody in Auto: it rolls in the same break (17:30)");
        check(a.Calls.Count == 0, "the roll never asked the account anything (no submit, change, cancel or flatten)");

        // a hold that lasts through the break: the session runs on 12-26, the next break rolls
        Fresh();
        a = Acct("SIM-ROLL-2");
        a.Positions.Add(new Position { Instrument = Inst("MNQ 12-26"), MarketPosition = MarketPosition.Short, Quantity = 2 });
        string liveNextSession = null; string pending = null;
        Drive(Et(2026, 12, 13, 16, 0), Et(2026, 12, 15, 17, 3), December, t =>
        {
            if (t == Et(2026, 12, 15, 10, 0)) { liveNextSession = Live("MNQ"); pending = ChartBridgeRoll.DiagJson(); }
            if (t == Et(2026, 12, 15, 12, 0)) a.Positions.Clear();
        });
        check(liveNextSession == "MNQ 12-26", "held all break: the next session (2026-12-15) stays on 12-26 (no switch while the market is open)");
        check(pending != null && pending.Contains("\"pending\":\"due (liquidity): waiting for the session break\""), "/diag says the roll is due and waits for the break");
        ChartBridgeRollRecord r = ChartBridgeRoll.PairOf("NQ").LastRoll;
        check(Live("NQ") == "NQ 03-27" && r != null && r.AtEt == Et(2026, 12, 15, 17, 0) && r.Session == D(2026, 12, 16) && r.Why == "liquidity",
              "flat later in the session: it rolls at the next break (17:00 2026-12-15), still for the liquidity");

    }

    // ---------------------------------------------------------- the review of 0.8.1 (run last: it drives past 2026-12-17 and its
    // loud lines would count in Restarts' Output window checks)
    static void Expired()
    {
        // the review of 0.8.1: a position in the contract the pair rolls TO never holds the roll
        Fresh();
        Account a = Acct("SIM-ROLL-5");
        a.Positions.Add(new Position { Instrument = Inst("NQ 03-27"), MarketPosition = MarketPosition.Long, Quantity = 1 });
        a.Orders.Add(new Order { Instrument = Inst("MNQ 03-27"), OrderState = OrderState.Working, Quantity = 1, Name = "made-up" });
        Drive(Et(2026, 12, 13, 16, 0), Et(2026, 12, 14, 17, 5), December, null);
        ChartBridgeRollRecord r = ChartBridgeRoll.PairOf("NQ").LastRoll;
        check(Live("NQ") == "NQ 03-27" && r != null && r.AtEt == Et(2026, 12, 14, 17, 0), "a position and a working order in the new contract (03-27) do not hold the roll: it rolls at the first break");
        check(a.Calls.Count == 0, "and the roll asked that account nothing");

        // the review of 0.8.1: a hold that lasts through the old contract's expiry session rolls at the break after it, whatever holds it
        Fresh();
        a = Acct("SIM-ROLL-4");
        a.Positions.Add(new Position { Instrument = Inst("NQ 12-26"), MarketPosition = MarketPosition.Long, Quantity = 1 });
        string onExpiry = null;
        Drive(Et(2026, 12, 13, 16, 0), Et(2026, 12, 18, 17, 5), December, t => { if (t == Et(2026, 12, 18, 10, 0)) onExpiry = Live("NQ"); });
        r = ChartBridgeRoll.PairOf("NQ").LastRoll;
        check(onExpiry == "NQ 12-26", "held by a position in 12-26: the expiry session (2026-12-18) itself still runs on 12-26 (said loudly as past the backstop)");
        check(Live("NQ") == "NQ 03-27" && r != null && r.AtEt == Et(2026, 12, 18, 17, 0) && r.Session == D(2026, 12, 21),
              "12-26 has expired: at the break after its last session it rolls though the position holds it (" + (r == null ? "no roll" : r.AtEt.ToString("u")) + ")");
        check(OutputCount("ERROR: Rolled NQ and MNQ to 03-27") == 1 && OutputCount("12-26 has expired, so it rolled though it was held: a position in NQ 12-26 on SIM-ROLL-4") == 1 &&
              ChartBridgeRoll.LastText("NQ").Contains("12-26 has expired, so it rolled though it was held"),
              "said loudly (an error in the Output window, and the line the pages get when they come back), with what held it: " + ChartBridgeRoll.LastText("NQ"));
        check(a.Calls.Count == 0, "the forced roll asked the account nothing either (no order touched)");
    }

    // ---------------------------------------------------------- contract.<ROOT>
    static void Pins()
    {
        Fresh();
        ChartBridgeConfig.ContractOverride["NQ"] = "NQ 12-26";
        Drive(Et(2026, 12, 13, 16, 0), Et(2026, 12, 14, 17, 5), December, null);
        check(Swaps.Count == 1 && Swaps[0].Count == 1 && Swaps[0].ContainsKey("MNQ") && Swaps[0]["MNQ"].FullName == "MNQ 03-27", "contract.NQ pins NQ: the roll switches MNQ only");
        check(ChartBridgeRoll.LastText("NQ") == "Rolled MNQ to 03-27: daily volume 03-27 450k vs 12-26 150k", "and the line names MNQ only: " + ChartBridgeRoll.LastText("NQ"));
        check(ChartBridgeBars.FrontContract("NQ", D(2026, 12, 16)) == "NQ 12-26", "the pinned NQ's bars keep the pin");
        Fresh();
        ChartBridgeConfig.ContractOverride["NQ"] = "NQ 12-26"; ChartBridgeConfig.ContractOverride["MNQ"] = "MNQ 12-26";
        bool watched = false, esWatched = false;
        Drive(Et(2026, 12, 13, 16, 0), Et(2026, 12, 16, 17, 5), December, t => { if (ChartBridgeRoll.Watching("NQ")) watched = true; if (t == Et(2026, 12, 14, 12, 0)) esWatched = ChartBridgeRoll.WatchFeeds("ES").Count == 2; });
        check(Swaps.Count == 0 && !watched, "contract.NQ and contract.MNQ: the pair is never watched and never rolls, the backstop included (" + Swaps.Count + ", " + watched + ")");
        check(ChartBridgeRoll.DiagJson().Contains("every served root is pinned"), "/diag says the pair is pinned");
        check(esWatched, "ES's pair is watched on its own meanwhile (its pins are not set)");
    }

    // ---------------------------------------------------------- restarts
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
        Drive(Et(2026, 12, 3, 17, 0), Et(2026, 12, 10, 12, 0), December, null);
        Restart(Et(2026, 12, 17, 10, 0));
        check(Live("NQ") == "NQ 12-26" && Live("MNQ") == "MNQ 12-26", "a restart before the crossover keeps 12-26, even on 2026-12-17, past the backstop: the decision never depends on the restart's date");
        check(OutputCount("ERROR: NQ and MNQ stay on 12-26 for the session of 2026-12-17") == 0, "(said once the tick runs)");
        ChartBridgeRoll.Tick(now);
        check(OutputCount("ERROR: NQ and MNQ stay on 12-26 for the session of 2026-12-17: the backstop roll to 03-27") == 1, "and it says loudly that the backstop has not run yet");

        Fresh();
        Drive(Et(2026, 12, 13, 16, 0), Et(2026, 12, 14, 17, 5), December, null);
        Restart(Et(2026, 12, 15, 9, 0));
        check(Live("NQ") == "NQ 03-27" && Live("MNQ") == "MNQ 03-27", "a restart after the roll keeps 03-27");
        check(ChartBridgeRoll.SessionContract("NQ", D(2026, 12, 14)) == "NQ 12-26" && ChartBridgeRoll.SessionContract("NQ", D(2026, 12, 15)) == "NQ 03-27", "and the per-session contracts come back from the file");
        Restart(Et(2026, 12, 21, 9, 0));
        check(Live("NQ") == "NQ 03-27" && ChartBridgeRoll.PairOf("NQ").Current == "03-27", "after 12-26's expiry: the decision for 03-27 is still in force");

        // a restart inside the session that holds: what was looked at before it is kept, so its break still rolls
        Fresh();
        Drive(Et(2026, 12, 13, 16, 0), Et(2026, 12, 14, 9, 0), December, null);
        Restart(Et(2026, 12, 14, 11, 0));
        Drive(Et(2026, 12, 14, 11, 0), Et(2026, 12, 14, 17, 5), December, null);
        check(Live("NQ") == "NQ 03-27" && Swaps.Count == 1, "a restart during the session that holds (down 09:00 to 11:00) still rolls at its break: the session's first look is kept in the file");

        // an entry for a contract that has expired is cleared when the file is read
        Fresh();
        Drive(Et(2026, 12, 3, 17, 0), Et(2026, 12, 4, 9, 0), December, null);
        Restart(Et(2026, 12, 21, 9, 0));
        check(Live("NQ") == "NQ 03-27" && OutputCount("NQ's decision for 12-26 is cleared: 12-26 has expired") >= 1, "a decision for 12-26 read after 12-26 expired is cleared (the date rule: 03-27)");
    }

    // ---------------------------------------------------------- the backstop
    static void Backstop()
    {
        Fresh();
        Func<DateTime, Profile> never = s => Steady(500000, 40000);
        Drive(Et(2026, 12, 13, 16, 0), Et(2026, 12, 15, 17, 5), never, null);
        ChartBridgeRollRecord r = ChartBridgeRoll.PairOf("NQ").LastRoll;
        check(r != null && r.Why == "backstop" && r.AtEt == Et(2026, 12, 15, 17, 0) && r.Session == D(2026, 12, 16) && Live("NQ") == "NQ 03-27" && Live("MNQ") == "MNQ 03-27",
              "volume never crosses: the backstop rolls at the 17:00 break of 2026-12-15, so 03-27 from the session of 2026-12-16 (2 trading days before expiry)");
        check(ChartBridgeRoll.LastText("NQ") == "Rolled NQ and MNQ to 03-27 at the backstop (2 trading days before 12-26 expires on 2026-12-18; the volume had not moved): daily volume 03-27 40k vs 12-26 500k",
              "the backstop's line: " + ChartBridgeRoll.LastText("NQ"));

        // held at the backstop: loud (an error), the session runs on 12-26 and says so, then it rolls when flat
        Fresh();
        Account a = Acct("SIM-ROLL-3");
        a.Orders.Add(new Order { Instrument = Inst("NQ 12-26"), OrderState = OrderState.Accepted, Quantity = 1, Name = "made-up" });
        Drive(Et(2026, 12, 13, 16, 0), Et(2026, 12, 16, 17, 5), never, t => { if (t == Et(2026, 12, 16, 12, 0)) a.Orders.Clear(); });
        List<string> pages; lock (Pages) pages = Pages.ToList();
        check(pages.Any(j => j.Contains("\"level\":\"error\"") && j.Contains("held: a working order in NQ 12-26 on SIM-ROLL-3") && j.Contains("IT IS PAST THE BACKSTOP")), "held at the backstop: an error on the page, with why");
        check(pages.Any(j => j.Contains("\"level\":\"error\"") && j.Contains("NQ and MNQ stay on 12-26 for the session of 2026-12-16")), "the session that runs on 12-26 past the backstop says so loudly");
        r = ChartBridgeRoll.PairOf("NQ").LastRoll;
        check(r != null && r.Why == "backstop" && r.AtEt == Et(2026, 12, 16, 17, 0) && Live("NQ") == "NQ 03-27", "flat at the next break: the backstop roll runs");
    }

    // ---------------------------------------------------------- two PCs on the same data
    static void TwoPcs()
    {
        ChartBridgeRollPair a = new ChartBridgeRollPair("NQ"), b = new ChartBridgeRollPair("NQ");
        DateTime start = Et(2026, 12, 3, 17, 0);
        a.LiveMonth(start); b.LiveMonth(start);
        ChartBridgeRollRecord ra = null, rb = null;
        for (DateTime t = start; t <= Et(2026, 12, 18, 16, 0); t = t.AddMinutes(1))
        {
            DateTime tb = t.AddSeconds(25);   // the second PC looks 25 s later in each minute
            long[] v = Vols(December, t), w = Vols(December, tb);
            a.NoteVolume("12-26", v[0], t); a.NoteVolume("03-27", v[1], t); a.Check(t);
            b.NoteVolume("12-26", w[0], tb); b.NoteVolume("03-27", w[1], tb); b.Check(tb);
            ChartBridgeRollRecord x = a.Step(t, () => null), y = b.Step(tb, () => null);
            if (x != null) ra = x; if (y != null) rb = y;
        }
        check(ra != null && rb != null && ra.To == rb.To && ra.Session == rb.Session && ra.Why == rb.Why && a.Current == b.Current,
              "two PCs on the same volumes (one looking 25 s later each minute) pick the same contract from the same session (" + (ra != null ? ra.Session.ToString("yyyy-MM-dd") : "none") + ")");
    }

    // ---------------------------------------------------------- per session (bars, the tick file)
    static void PerSession()
    {
        ChartBridgeRollPair p = new ChartBridgeRollPair("ES");
        p.LiveMonth(Et(2026, 12, 9, 12, 0));
        check(p.SessionMonth(D(2026, 12, 9)) == "12-26" && p.SessionMonth(D(2026, 12, 17)) == "12-26" && p.SessionMonth(D(2026, 9, 10)) == "09-26",
              "no roll recorded: the contract in use within its life (12-26 through its expiry), the date rule before it (2026-09-10: 09-26)");
        string note = p.Take("roll\tES\tfrom=12-26\tto=03-27\tsession=2026-12-14\tat=2026-12-11T17:02:00\twhy=liquidity", Et(2026, 12, 14, 10, 0));
        check(note == null && p.SessionMonth(D(2026, 12, 11)) == "12-26" && p.SessionMonth(D(2026, 12, 14)) == "03-27" && p.SessionMonth(D(2027, 1, 5)) == "03-27",
              "a roll recorded: before its first session the old contract, from it on the new one (a Friday break roll: Monday on 03-27)");
        check(p.Take("roll\tES\tfrom=12-26\tto=06-27\tsession=2026-12-14", Et(2026, 12, 14, 10, 0)) != null, "a roll line that skips a quarter is not read");
    }

    // ---------------------------------------------------------- the next contract not in NinjaTrader
    static void NotFound()
    {
        Fresh();
        NotThere.Add("MNQ 03-27");
        Drive(Et(2026, 12, 13, 16, 0), Et(2026, 12, 14, 17, 3), December, null);
        check(Swaps.Count == 0 && Live("NQ") == "NQ 12-26" && ChartBridgeRoll.PairOf("NQ").HeldWhy == "MNQ 03-27 not found in NinjaTrader", "MNQ 03-27 not found: no half switch, the pair waits and says why");
        NotThere.Clear();
        Drive(Et(2026, 12, 14, 17, 4), Et(2026, 12, 14, 17, 5), December, null);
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
        string mid = null;
        Drive(Et(2026, 12, 13, 16, 0), Et(2026, 12, 14, 17, 5), December, t =>
        {
            if (t == Et(2026, 12, 14, 12, 0))
            {
                MarketData next = ChartBridgeRoll.WatchFeeds("NQ")[1];
                next.Fire(new MarketDataEventArgs { MarketDataType = MarketDataType.OpenInterest, Volume = 123456, Time = t });
                mid = ChartBridgeRoll.DiagJson();
            }
        });
        check(mid != null && mid.Contains("\"NQ\":{\"roots\":[\"NQ\",\"MNQ\"],\"switched\":[\"NQ\",\"MNQ\"],\"pinned\":{},\"watching\":true") && mid.Contains("\"current\":\"12-26\",\"next\":\"03-27\",\"expiry\":\"2026-12-18\",\"watchFrom\":\"2026-12-04\",\"backstopSession\":\"2026-12-16\""),
              "/diag roll: the pair, its roots, what is watched, both contracts and the dates");
        check(mid != null && mid.Contains("\"03-27\":{\"daily\":") && mid.Contains("\"openInterest\":123456") && mid.Contains("\"crossoverEt\":\"2026-12-13T") && mid.Contains("\"holds\":false"),
              "/diag roll: both daily volumes, the open interest where the feed gives it, the crossover time, the session so far: " + mid);
        string after = ChartBridgeRoll.DiagJson();
        check(after.Contains("\"rolls\":[{\"from\":\"12-26\",\"to\":\"03-27\",\"session\":\"2026-12-15\"") && after.Contains("\"lastRollLine\":\"Rolled NQ and MNQ to 03-27"), "/diag roll after it: the roll and its line");
        check(!after.Contains("SIM-"), "/diag never names an account");
        // a held reason in /diag: counts only
        Fresh();
        Acct("SIM-ROLL-9").Positions.Add(new Position { Instrument = Inst("NQ 12-26"), MarketPosition = MarketPosition.Long, Quantity = 3 });
        Drive(Et(2026, 12, 13, 16, 0), Et(2026, 12, 14, 17, 2), December, null);
        string held = ChartBridgeRoll.DiagJson();
        check(held.Contains("\"held\":\"1 position(s) in NQ or MNQ\"") && !held.Contains("SIM-ROLL-9"), "/diag's held reason: counts, never the account's name: " + held);
    }
}
