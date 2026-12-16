// ChartBridge 0.8.3: the calendar roll of the CME equity index futures (NQ with MNQ, ES with MES). Part of the ChartBridge add-on;
// install it with the other files. See nt8/PROTOCOL.md, "The calendar roll (0.8.3)".
//
// Why (2026-12-15): the 0.8.1 liquidity roll moved neither trading PC from 12-26 to 03-27 in December's expiry week (WORK starts
// NinjaTrader after the 18:00 open, so it never watched a whole session; the server was down for its one backstop break), and
// Anthony pinned both by hand. His ruling: the pair rolls in the weekend break before expiry week, due from Friday's 17:00 close of
// the week before ("thats exactly what my suggestion was going to be. Friday once the session closes"), so the Sunday 18:00 open
// trades the new contract on every PC, as his NinjaTrader charts do; no volume watch; a blocked roll alerts and retries, and never
// touches an order.
//
// The rule, for the pairs NQ (MNQ follows it) and ES (MES follows it); every other root keeps its own roll (ChartBridgeMarkets):
//   1. The date: the roll of a contract is due from RollAt, 17:00 New York on the Friday a week before its expiry (the third Friday
//      of its month); its first session on the new contract is RollSession, the first session after that Friday (the Monday of
//      expiry week, opening Sunday 18:00). The same on every PC: the CME calendar (ChartBridgeCme) and the clock only.
//   2. Switch only at a safe moment: with the market closed (the weekend, a 17:00 to 18:00 break, an early halt), no position and no
//      order that may still fill in either root of the pair on any account, every account that may trade connected (one that is not
//      lists nothing, so it is never read as flat), and no trader in Auto (any agent in Auto, or the personal bot out of Shadow on a
//      root of the pair). Tried every 15 s while the market is closed, never in the last minute before the open, and the clock is
//      read again after the accounts. The switch is live: no F5.
//   3. Held: said at once on the page and in the Output window, with the reason, and sent to Legion (the feed's roll block); from 30
//      minutes before the next open it is an error (loud), and a session that runs on the old contract past RollSession says so
//      loudly once. It retries at every break until done. It never cancels, closes or disarms anything.
//   4. A PC that was off at the roll (its record says the old contract, the roll is past due and was never latched) starts on the old
//      contract and makes the roll at its first look where rule 2's safety holds, with the market open too (recorded for its
//      RollSession, why "calendar at start"); until then it is held and loud. A roll that was latched and held stays held through a
//      restart (the review of 0.8.3). After every roll, a position or a working order left in the old contract is said loudly (the
//      order and the position stay as they are).
//   5. The old contract's last session over: the roll is made at the break after it whatever holds it, and said loudly (0.8.1).
//   6. contract.<ROOT> in config.txt wins over all of it for that root (never rolled, never swapped); a pin that names a contract
//      the calendar has rolled past is said (a warning on the page, in /diag and in Legion's feed) once a session.
//   7. The decision is kept in contract-roll.txt (written whole, ChartBridgeFiles.WriteLines): the contract in use, a due roll, the
//      rolls made. A 0.8.1 file reads: its volume fields are ignored, a due "liquidity" or "backstop" counts as due.
//   8. Bars and the tick file pick per session (SessionMonth): from a roll's first session the new contract, before it the old; with
//      no roll recorded, the contract in use within its life, else the date rule (DateMonth).
//   9. Nothing here touches an order: it only reads positions, orders and modes, and a swap happens only when none is open.
//
// Written in C# 5 syntax (NinjaTrader 8 compiles NinjaScript as C# 5).
#region Using declarations
using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Text;
using System.Threading;
using NinjaTrader.Cbi;
using NinjaTrader.Data;
#endregion

namespace NinjaTrader.NinjaScript.AddOns
{
    // One roll made: from one contract month to the next, the first session on the new one, when and why ("calendar", or "calendar at
    // start" when ChartBridge was off at the roll; a 0.8.1 file may still hold "liquidity" or "backstop").
    public class ChartBridgeRollRecord
    {
        public string From, To, Why;
        public DateTime Session, AtEt;
    }

    // What the decision says at a moment (ChartBridgeRollPair.Evaluate).
    public class ChartBridgeRollState
    {
        public string Current, Next, Due;
        public bool Closed, Window;
        public DateTime Session;
    }

    // One pair's decision (NQ with MNQ, or ES with MES): plain code fed the New York clock and, when a roll is due at a safe moment, a
    // safety answer. No NinjaTrader object here, so the harness runs two of them side by side (two PCs).
    public class ChartBridgeRollPair
    {
        public const int LoudMinutes = 30;           // a held roll is an error from this long before the next open
        private static readonly CultureInfo Inv = CultureInfo.InvariantCulture;
        public readonly string Lead, Micro;
        public readonly object Sync = new object();

        // the decision (persisted)
        private string current;                      // "12-26": the contract month in use
        private string due;                          // null or "calendar"
        private DateTime dueSession;
        private readonly List<ChartBridgeRollRecord> rolls = new List<ChartBridgeRollRecord>();
        // not persisted
        private string heldWhy;
        public bool Dirty;                           // something persisted changed since the last save
        public volatile bool StartPending;           // rule 4: a start found a roll it missed (nothing latched); the tick makes it when safe
        public DateTime SavedEt;

        public ChartBridgeRollPair(string lead) { Lead = lead; Micro = ChartBridgeRoll.MicroOf(lead); }

        // ---------------------------------------------------------- the calendar of a quarterly contract ("MM-yy")
        public static bool ParseMonth(string month, out int y, out int m)
        {
            y = 0; m = 0;
            DateTime d;
            if (month == null || !DateTime.TryParseExact(month.Trim(), "MM-yy", Inv, DateTimeStyles.None, out d)) return false;
            if (d.Month % 3 != 0) return false;
            y = d.Year; m = d.Month;
            return true;
        }
        public static string MonthOf(int y, int m) { return new DateTime(y, m, 1).ToString("MM-yy", Inv); }
        public static string NextMonth(string month) { int y, m; if (!ParseMonth(month, out y, out m)) return null; DateTime d = new DateTime(y, m, 1).AddMonths(3); return MonthOf(d.Year, d.Month); }
        public static string PrevMonth(string month) { int y, m; if (!ParseMonth(month, out y, out m)) return null; DateTime d = new DateTime(y, m, 1).AddMonths(-3); return MonthOf(d.Year, d.Month); }
        // The third Friday of the contract month: the last trading day (the final settlement is that morning's open).
        public static DateTime Expiry(string month)
        {
            int y, m;
            if (!ParseMonth(month, out y, out m)) return DateTime.MaxValue.Date;
            DateTime d = new DateTime(y, m, 1);
            while (d.DayOfWeek != DayOfWeek.Friday) d = d.AddDays(1);
            return d.AddDays(14);
        }
        // The roll is due from 17:00 New York on the Friday a week before expiry (the close of the week before expiry week).
        public static DateTime RollAt(string month)
        {
            DateTime x = Expiry(month);
            return x == DateTime.MaxValue.Date ? DateTime.MaxValue : x.AddDays(-7).AddHours(17);
        }
        // The first session on the next contract: the first session dated after that Friday (the Monday of expiry week, opening Sunday
        // 18:00; the Tuesday when that Monday has no session).
        public static DateTime RollSession(string month)
        {
            DateTime x = Expiry(month);
            return x == DateTime.MaxValue.Date ? x : NextSessionDay(x.AddDays(-7));
        }
        // The contract by the date alone (no record): the first quarterly contract whose RollSession has not come by session s. What
        // ChartBridge uses with no record (a first start, a cleared entry), at a start past a roll it missed, and for a session no
        // record speaks for.
        public static string DateMonth(DateTime s)
        {
            s = s.Date;
            for (int y = s.Year - 1; y <= s.Year + 2; y++)
                foreach (int m in new[] { 3, 6, 9, 12 })
                {
                    string mo = MonthOf(y, m);
                    if (s < RollSession(mo)) return mo;
                }
            return MonthOf(s.Year + 3, 3);
        }
        public static DateTime NextSessionDay(DateTime d) { DateTime n = d.Date.AddDays(1); for (int i = 0; i < 30 && !ChartBridgeCme.SessionDay(n); i++) n = n.AddDays(1); return n; }
        // The session the contract in use is for at New York time et: the one running, or with the market closed the next one.
        public static DateTime LiveSession(DateTime et) { DateTime c = ChartBridgeCme.CurrentSession(et); return ChartBridgeCme.Closed(et) ? NextSessionDay(c) : c; }
        public static DateTime OpenOf(DateTime s) { return s.Date.AddDays(-1).AddHours(18); }
        public static DateTime CloseOf(DateTime s) { return s.Date.Add(ChartBridgeCme.SessionClose(s.Date)); }
        // Loud: within LoudMinutes of the next open with the roll still not made, or the market open past the roll session.
        public static bool Loud(DateTime et, string month)
        {
            if (!ChartBridgeCme.Closed(et)) return ChartBridgeCme.CurrentSession(et) >= RollSession(month);
            return et >= OpenOf(NextSessionDay(ChartBridgeCme.CurrentSession(et))).AddMinutes(-LoudMinutes);
        }

        // ---------------------------------------------------------- reads
        public string Current { get { lock (Sync) return current; } }
        public string Due { get { lock (Sync) return due; } }
        public string HeldWhy { get { lock (Sync) return heldWhy; } }
        public List<ChartBridgeRollRecord> Rolls { get { lock (Sync) return rolls.ToList(); } }
        public ChartBridgeRollRecord LastRoll { get { lock (Sync) return rolls.Count > 0 ? rolls[rolls.Count - 1] : null; } }

        // The contract month in use: from the record, else (a first start, or an entry cleared) by the date rule for the session that
        // runs or comes next. Never moved here by the clock: only a roll (Decide, CatchUp) changes it while ChartBridge runs.
        public string LiveMonth(DateTime et)
        {
            lock (Sync)
            {
                if (current == null) { current = DateMonth(LiveSession(et)); Dirty = true; }   // saved, so a start after a missed roll catches up (rule 4)
                return current;
            }
        }

        // The contract month a session's bars and tick file use: a roll's first session on, its new contract; before it, its old one;
        // with no roll that speaks for the session, the contract in use within its life, else the date rule.
        public string SessionMonth(DateTime s)
        {
            s = s.Date;
            lock (Sync)
            {
                for (int i = rolls.Count - 1; i >= 0; i--)
                {
                    ChartBridgeRollRecord r = rolls[i];
                    if (s >= r.Session && s <= Expiry(r.To)) return r.To;
                }
                foreach (ChartBridgeRollRecord r in rolls)
                    if (s < r.Session && s <= Expiry(r.From) && s > Expiry(PrevMonth(r.From))) return r.From;
                if (current != null && s <= Expiry(current) && s > Expiry(PrevMonth(current))) return current;
            }
            return DateMonth(s);
        }

        // Rule 4 at a start: the record's contract is past its roll and no roll was latched (the PC was off from RollAt on). A roll
        // that was latched and held is not this: it stays held (the review of 0.8.3: a restart never skips a hold).
        public bool MissedRoll(DateTime et)
        {
            lock (Sync) return current != null && due == null && current != DateMonth(LiveSession(et)) && et >= RollAt(current);
        }
        // A hold said while the market is open (the start's catch-up), so the loud line names it.
        public void Hold(string why) { lock (Sync) heldWhy = why; }

        // ---------------------------------------------------------- a start past a roll it missed (rule 4)
        // At a start: when the record's contract is past its roll (the PC was off from RollAt through the break), the pair starts on
        // the calendar's contract and each missed roll is recorded for its own RollSession. Returns the rolls made (empty: none).
        public List<ChartBridgeRollRecord> CatchUp(DateTime et)
        {
            List<ChartBridgeRollRecord> made = new List<ChartBridgeRollRecord>();
            lock (Sync)
            {
                if (current == null) return made;
                string want = DateMonth(LiveSession(et));
                for (int i = 0; i < 8 && current != want && et >= RollAt(current); i++)
                {
                    ChartBridgeRollRecord r = new ChartBridgeRollRecord { From = current, To = NextMonth(current), Session = RollSession(current), AtEt = et, Why = "calendar at start" };
                    rolls.Add(r); made.Add(r);
                    while (rolls.Count > 8) rolls.RemoveAt(0);
                    current = r.To;
                }
                if (made.Count > 0) { due = null; dueSession = default(DateTime); heldWhy = null; Dirty = true; }
                return made;
            }
        }

        // ---------------------------------------------------------- the decision
        // Latches a due roll (the clock past RollAt) and says what is due now. Nothing is switched here.
        public ChartBridgeRollState Evaluate(DateTime et)
        {
            lock (Sync)
            {
                ChartBridgeRollState st = new ChartBridgeRollState();
                if (current == null) { current = DateMonth(LiveSession(et)); Dirty = true; }
                st.Current = current; st.Next = NextMonth(current);
                st.Closed = ChartBridgeCme.Closed(et);
                st.Session = ChartBridgeCme.CurrentSession(et);
                st.Window = et >= RollAt(current);
                if (due == null && st.Window) { due = "calendar"; dueSession = st.Session; Dirty = true; }
                st.Due = due;
                return st;
            }
        }

        // With a roll due and the market closed: why (null: it is safe now) decides. Held: kept, said by the caller. Safe: the roll is
        // made (the new contract from the next session on) and returned; null otherwise.
        public ChartBridgeRollRecord Decide(DateTime et, string current0, string why)
        {
            lock (Sync)
            {
                if (due == null || current != current0 || !ChartBridgeCme.Closed(et)) return null;
                if (why != null) { heldWhy = why; return null; }
                DateTime s = ChartBridgeCme.CurrentSession(et);
                ChartBridgeRollRecord r = new ChartBridgeRollRecord { From = current, To = NextMonth(current), Session = NextSessionDay(s), AtEt = et, Why = due };
                rolls.Add(r);
                while (rolls.Count > 8) rolls.RemoveAt(0);
                current = r.To;
                due = null; dueSession = default(DateTime); heldWhy = null;
                Dirty = true;
                return r;
            }
        }

        // Evaluate, the safety answer, Decide: one step (the harness; ChartBridgeRoll asks the accounts between the two, off the lock).
        public ChartBridgeRollRecord Step(DateTime et, Func<string> safety)
        {
            ChartBridgeRollState st = Evaluate(et);
            if (st.Due == null || !st.Closed) return null;
            return Decide(et, st.Current, safety != null ? safety() : null);
        }

        // "Rolled NQ and MNQ to 03-27 for the session of 2026-12-14 (the calendar roll: 12-26 expires on 2026-12-18)".
        public string RollLine(ChartBridgeRollRecord r, string roots)
        {
            string when = r.Why == "calendar at start" ? "at the start (ChartBridge was off at the roll; the calendar roll was due from " + EtText(RollAt(r.From)).Replace('T', ' ') + " New York)" : "(the calendar roll)";
            return "Rolled " + roots + " to " + r.To + " for the session of " + Day(r.Session) + " " + when + ": " + r.From + " expires on " + Day(Expiry(r.From));
        }
        public static string Day(DateTime d) { return d.ToString("yyyy-MM-dd", Inv); }
        private static string EtText(DateTime d) { return d.ToString("yyyy-MM-ddTHH:mm:ss", Inv); }

        // ---------------------------------------------------------- the file's lines
        public List<string> Lines()
        {
            lock (Sync)
            {
                List<string> l = new List<string>();
                if (current != null)
                    l.Add("pair\t" + Lead + "\tcurrent=" + current + "\tdue=" + (due ?? "") + "\tdueSession=" + (due != null ? Day(dueSession) : ""));
                foreach (ChartBridgeRollRecord r in rolls)
                    l.Add("roll\t" + Lead + "\tfrom=" + r.From + "\tto=" + r.To + "\tsession=" + Day(r.Session) + "\tat=" + EtText(r.AtEt) + "\twhy=" + (r.Why ?? ""));
                return l;
            }
        }

        // One line of the file for this pair, read at New York time et. Returns what was cleared or not read (null: taken as it is).
        // A 0.8.1 line reads: its volume fields are ignored, a due "liquidity" or "backstop" counts as due.
        public string Take(string line, DateTime et)
        {
            string[] f = (line ?? "").Split('\t');
            if (f.Length < 2 || f[1] != Lead) return null;
            Dictionary<string, string> kv = new Dictionary<string, string>();
            for (int i = 2; i < f.Length; i++) { int eq = f[i].IndexOf('='); if (eq > 0) kv[f[i].Substring(0, eq)] = f[i].Substring(eq + 1); }
            Func<string, string> get = k => { string v; return kv.TryGetValue(k, out v) ? v : ""; };
            DateTime today = ChartBridgeCme.CurrentSession(et);
            lock (Sync)
            {
                if (f[0] == "roll")
                {
                    ChartBridgeRollRecord r = new ChartBridgeRollRecord { From = get("from"), To = get("to"), Why = get("why") };
                    int y, m;
                    if (!ParseMonth(r.From, out y, out m) || !ParseMonth(r.To, out y, out m) || NextMonth(r.From) != r.To || !TryDay(get("session"), out r.Session)) return "a roll line that does not read: " + line;
                    TryEt(get("at"), out r.AtEt);
                    if (today > Expiry(r.To)) return "the roll to " + r.To + " is cleared: " + r.To + " has expired";
                    rolls.Add(r);
                    rolls.Sort((a, b) => a.Session.CompareTo(b.Session));
                    return null;
                }
                if (f[0] != "pair") return "a line that does not read: " + line;
                string cur = get("current");
                int yy, mm;
                if (!ParseMonth(cur, out yy, out mm)) return "a pair line that does not read: " + line;
                if (today > Expiry(cur)) return Lead + "'s decision for " + cur + " is cleared: " + cur + " has expired";
                current = cur;
                string d = get("due");
                if (d == "calendar" || d == "liquidity" || d == "backstop") { due = "calendar"; if (!TryDay(get("dueSession"), out dueSession)) dueSession = today; }
                return null;
            }
        }
        private static bool TryDay(string s, out DateTime d) { return DateTime.TryParseExact(s ?? "", "yyyy-MM-dd", Inv, DateTimeStyles.None, out d); }

        private static bool TryEt(string s, out DateTime d) { return DateTime.TryParseExact(s ?? "", "yyyy-MM-ddTHH:mm:ss", Inv, DateTimeStyles.None, out d); }

        // ---------------------------------------------------------- /diag
        public string DiagJson(DateTime et)
        {
            lock (Sync)
            {
                StringBuilder b = new StringBuilder();
                string cur = current, next = NextMonth(current);
                b.Append("\"current\":").Append(CbJson.Str(cur)).Append(",\"next\":").Append(CbJson.Str(next));
                if (cur != null)
                    b.Append(",\"expiry\":").Append(CbJson.Str(Day(Expiry(cur)))).Append(",\"rollAt\":").Append(CbJson.Str(EtText(RollAt(cur))))
                     .Append(",\"rollSession\":").Append(CbJson.Str(Day(RollSession(cur))));
                b.Append(",\"due\":").Append(CbJson.Str(due)).Append(",\"dueSession\":").Append(CbJson.Str(due != null ? Day(dueSession) : null));
                b.Append(",\"rolls\":[");
                for (int i = 0; i < rolls.Count; i++)
                {
                    ChartBridgeRollRecord r = rolls[i];
                    if (i > 0) b.Append(',');
                    b.Append("{\"from\":").Append(CbJson.Str(r.From)).Append(",\"to\":").Append(CbJson.Str(r.To)).Append(",\"session\":").Append(CbJson.Str(Day(r.Session)))
                     .Append(",\"atEt\":").Append(CbJson.Str(EtText(r.AtEt))).Append(",\"why\":").Append(CbJson.Str(r.Why)).Append('}');
                }
                b.Append(']');
                return b.ToString();
            }
        }
    }

    // The live side: the pairs, the safety check, the file, the notices, the swap, /diag and Legion's roll block. From
    // ChartBridgeServer.Start (Load: the file read, and a missed roll caught up, before the contracts are resolved) and Stop; its own
    // timer every TickMs.
    public static class ChartBridgeRoll
    {
        public static readonly string[] Leads = { "NQ", "ES" };
        public const int TickMs = 15000, FirstTickMs = 3000, ReasonsShown = 3;
        public const string FileName = "contract-roll.txt";
        public static string MicroOf(string lead) { return lead == "NQ" ? "MNQ" : lead == "ES" ? "MES" : null; }
        public static string LeadOf(string root)
        {
            string r = (root ?? "").Trim().ToUpperInvariant();
            return r == "NQ" || r == "MNQ" ? "NQ" : r == "ES" || r == "MES" ? "ES" : null;
        }
        public static bool Handles(string root) { return LeadOf(root) != null; }

        // harness hooks (null in NinjaTrader)
        public static Func<DateTime> ClockEt;
        public static Func<string, Instrument> GetInstrumentHook;
        public static Func<string[], List<string>> AutoHook;                    // who is in Auto on these roots (agents, the bot)
        public static Func<Dictionary<string, Instrument>, string> SwapHook;     // in place of ChartBridgeServer.SwapContracts
        public static DateTime NowEt() { Func<DateTime> f = ClockEt; return f != null ? f() : ChartBridgeTime.NowEastern(); }
        private static Instrument Get(string name)
        {
            Func<string, Instrument> h = GetInstrumentHook;
            try { return h != null ? h(name) : Instrument.GetInstrument(name); }
            catch (Exception) { return null; }
        }
        public static string FilePath { get { return Path.Combine(ChartBridgeConfig.Folder, FileName); } }

        private static readonly object PairsLock = new object();
        private static readonly Dictionary<string, ChartBridgeRollPair> Pairs = new Dictionary<string, ChartBridgeRollPair>();
        public static ChartBridgeRollPair PairOf(string lead)
        {
            lead = LeadOf(lead);
            if (lead == null) return null;
            lock (PairsLock)
            {
                ChartBridgeRollPair p;
                if (!Pairs.TryGetValue(lead, out p)) { p = new ChartBridgeRollPair(lead); Pairs[lead] = p; }
                return p;
            }
        }

        // The roots of the pair this ChartBridge serves (in roots, not quote only), and of those the ones a roll switches (not pinned).
        public static string[] Served(string lead) { return new[] { lead, MicroOf(lead) }.Where(r => ChartBridgeConfig.Roots.Contains(r) && !ChartBridgeConfig.QuoteOnly(r)).ToArray(); }
        public static string[] Switched(string lead) { return Served(lead).Where(r => !ChartBridgeConfig.ContractOverride.ContainsKey(r)).ToArray(); }

        // ---------------------------------------------------------- what the rest of ChartBridge asks
        // The contract a root serves now (contract.<ROOT> is asked first by the caller).
        public static string LiveContract(string root) { ChartBridgeRollPair p = PairOf(root); return root + " " + p.LiveMonth(NowEt()); }
        // The contract of a session's bars (ChartBridgeBars.FrontContract; contract.<ROOT> is asked first there).
        public static string SessionContract(string root, DateTime session) { ChartBridgeRollPair p = PairOf(root); return root + " " + p.SessionMonth(session); }
        // How the root was resolved, for /diag markets and the Output window.
        public static string How(string root)
        {
            ChartBridgeRollPair p = PairOf(root);
            string cur = p.LiveMonth(NowEt());
            ChartBridgeRollRecord last = p.LastRoll;
            if (last != null && last.To == cur) return "the calendar roll (" + cur + " since the session of " + ChartBridgeRollPair.Day(last.Session) + ", " + last.Why + ")";
            return "the calendar roll (" + cur + "; " + ChartBridgeRollPair.NextMonth(cur) + " from the session of " + ChartBridgeRollPair.Day(ChartBridgeRollPair.RollSession(cur)) + ", due from the close on " + ChartBridgeRollPair.Day(ChartBridgeRollPair.RollAt(cur).Date) + ")";
        }

        // ---------------------------------------------------------- start, stop, the file
        private static Timer timer;
        private static volatile bool running;
        private static int ticking;
        // ChartBridgeServer.Start reads the file (Load) before it resolves the contracts, then starts the timer here.
        public static void Start()
        {
            running = true;
            Timer t = new Timer(delegate { try { Tick(); } catch (Exception ex) { CbLogLimit.Error("contract roll error", ex); } }, null, FirstTickMs, TickMs);
            Interlocked.Exchange(ref timer, t);
        }
        // The harness: running, with no timer (it calls Tick itself on its own clock).
        public static void StartForHarness() { running = true; }
        public static void Stop()
        {
            running = false;
            Timer t = Interlocked.Exchange(ref timer, null);
            try { if (t != null) t.Dispose(); } catch (Exception) { }
            SaveIfDirty(NowEt());
        }
        // The harness: forget every pair and notice (as a new run).
        public static void Reset()
        {
            running = false;
            Timer t = Interlocked.Exchange(ref timer, null);
            try { if (t != null) t.Dispose(); } catch (Exception) { }
            lock (PairsLock) Pairs.Clear();
            lock (Said) { HeldDiag.Clear(); RollLines.Clear(); Leftover.Clear(); Said.Clear(); PinSaid.Clear(); }
            lock (Notices) Notices.Clear();
        }

        // The file read and, for a pair whose record is past a roll it missed, the calendar's contract (rule 4): before the contracts
        // are resolved, so the pages and the feeds start on it.
        public static void Load(DateTime et)
        {
            lock (PairsLock) Pairs.Clear();
            string path = FilePath;
            string[] lines = null;
            try
            {
                lines = ChartBridgeFiles.ReadAny(path);
                if (lines == null && !File.Exists(path))
                {
                    lines = ChartBridgeFiles.ReadBackup(path);
                    if (lines != null) ChartBridgeServer.Log("contract roll: " + FileName + " was missing; its last good copy is read");
                }
                else if (lines == null) { lines = ChartBridgeFiles.ReadBackup(path); ChartBridgeServer.Log("contract roll: " + FileName + " does not read" + (lines != null ? "; its last good copy is read" : "; the date rule decides")); }
            }
            catch (Exception ex) { ChartBridgeServer.Log("contract roll: " + FileName + " not read: " + ex.Message); }
            if (lines != null)
                foreach (string raw in lines)
                {
                    string l = (raw ?? "").Trim();
                    if (l.Length == 0 || l.StartsWith("#")) continue;
                    string[] f = l.Split('\t');
                    ChartBridgeRollPair p = f.Length >= 2 ? PairOf(f[1]) : null;
                    if (p == null || p.Lead != f[1]) { ChartBridgeServer.Log("contract roll: a line of " + FileName + " is not read: " + l); continue; }
                    string note = p.Take(l, et);
                    if (note != null) { ChartBridgeServer.Log("contract roll: " + note); p.Dirty = true; }
                }
            // Rule 4: a roll missed while ChartBridge was off is only marked here; the tick makes it once the accounts read clear (the
            // review of 0.8.3: a start that switched at once could leave a position, or a held roll, behind in the old contract).
            foreach (string lead in Leads)
            {
                if (Switched(lead).Length == 0) continue;
                ChartBridgeRollPair p = PairOf(lead);
                p.StartPending = p.MissedRoll(et);
            }
            SaveIfDirty(et);
        }

        private static void SaveIfDirty(DateTime et)
        {
            List<ChartBridgeRollPair> all;
            lock (PairsLock) all = Pairs.Values.ToList();
            if (!all.Any(p => p.Dirty)) return;
            Save(et);
        }
        private static readonly object SaveLock = new object();   // the timer's tick and Stop never write the file at once (the review of 0.8.3)
        public static void Save(DateTime et)
        {
            lock (SaveLock) SaveLocked(et);
        }
        private static void SaveLocked(DateTime et)
        {
            List<ChartBridgeRollPair> all;
            lock (PairsLock) all = Leads.Where(l => Pairs.ContainsKey(l)).Select(l => Pairs[l]).ToList();
            List<string> lines = new List<string>
            {
                "# ChartBridge contract roll (0.8.3): the contract each pair uses (NQ with MNQ, ES with MES), a due roll, and the rolls made.",
                "# Written only by ChartBridge; do not edit. To hold a root on one contract, set contract.<ROOT> in config.txt instead (it wins over this file).",
            };
            foreach (ChartBridgeRollPair p in all) lines.AddRange(p.Lines());
            try
            {
                ChartBridgeFiles.WriteLines(FilePath, lines);
                foreach (ChartBridgeRollPair p in all) { p.Dirty = false; p.SavedEt = et; }
            }
            catch (Exception ex) { CbLogLimit.Note("contract roll save", "contract roll: " + FileName + " not saved: " + ex.Message); }
        }
        // ---------------------------------------------------------- the safe moment
        // Why a pair may not switch now (null: it may): a position or an order that may still fill in either root of the pair on any
        // account NinjaTrader lists (a row it lists as null counts: not readable), any agent in Auto, the personal bot out of Shadow
        // on a root of the pair. Read only. diag: the same without an account name (counts). `next`: the contract the pair rolls to;
        // a position or an order in it never holds the roll (the review of 0.8.1: the switch leaves nothing of it behind; before,
        // a position in the new contract held the roll at every break).
        public static string Safety(string lead, out string diag) { return Safety(lead, null, out diag); }
        // Rule 4: what remains in the old contract `from` only (positions and orders that may still fill there), the same words.
        public static string SafetyIn(string lead, string from, out string diag)
        {
            string[] roots = { lead, MicroOf(lead) };
            HashSet<string> old = new HashSet<string>(roots.Select(r => r + " " + from), StringComparer.OrdinalIgnoreCase);
            List<string> why = new List<string>();
            int positions = 0, working = 0;
            try
            {
                List<Account> all;
                lock (Account.All) all = Account.All.ToList();
                foreach (Account a in all)
                {
                    if (a == null || string.IsNullOrEmpty(a.Name) || ChartBridgeOrders.IsNeverTradable(a.Name)) continue;
                    lock (a.Positions)
                        foreach (Position p in a.Positions)
                        {
                            if (p == null || p.Instrument == null || !old.Contains(p.Instrument.FullName ?? "")) continue;
                            if (p.MarketPosition == MarketPosition.Flat && p.Quantity == 0) continue;
                            positions++; why.Add("a position in " + p.Instrument.FullName + " on " + Who(a.Name));
                        }
                    lock (a.Orders)
                        foreach (Order o in a.Orders)
                        {
                            if (o == null || o.Instrument == null || !old.Contains(o.Instrument.FullName ?? "") || !ChartBridgeOrders.AgentMayFillState(o.OrderState)) continue;
                            working++; why.Add("a working order in " + o.Instrument.FullName + " on " + Who(a.Name));
                        }
                }
            }
            catch (Exception) { diag = null; return null; }
            if (why.Count == 0) { diag = null; return null; }
            List<string> d = new List<string>();
            if (positions > 0) d.Add(positions + " position(s)");
            if (working > 0) d.Add(working + " working order(s)");
            diag = string.Join(", ", d) + " in " + from;
            return string.Join("; ", why.Take(ReasonsShown)) + (why.Count > ReasonsShown ? " (and " + (why.Count - ReasonsShown) + " more)" : "");
        }
        public static string Safety(string lead, string next, out string diag)
        {
            string[] roots = { lead, MicroOf(lead) };
            HashSet<string> into = new HashSet<string>(next == null ? new string[0] : roots.Select(r => r + " " + next), StringComparer.OrdinalIgnoreCase);
            List<string> why = new List<string>();
            int positions = 0, working = 0, unread = 0;
            try
            {
                List<Account> all;
                lock (Account.All) all = Account.All.ToList();
                foreach (Account a in all)
                {
                    if (a == null || string.IsNullOrEmpty(a.Name) || ChartBridgeOrders.IsNeverTradable(a.Name)) continue;
                    // the review of 0.8.3: an account that may trade but is not connected lists nothing, so it cannot be read as flat
                    if (ChartBridgeOrders.AccountTradable(a.Name) && (a.Connection == null || a.Connection.Status != ConnectionStatus.Connected))
                    { unread++; why.Add(Who(a.Name) + " is not connected (its positions and orders cannot be read)"); continue; }
                    lock (a.Positions)
                        foreach (Position p in a.Positions)
                        {
                            if (p == null || p.Instrument == null || p.Instrument.MasterInstrument == null) { unread++; why.Add("a position on " + Who(a.Name) + " that cannot be read"); continue; }
                            if (!roots.Contains(p.Instrument.MasterInstrument.Name) || into.Contains(p.Instrument.FullName ?? "")) continue;
                            if (p.MarketPosition == MarketPosition.Flat && p.Quantity == 0) continue;
                            positions++; why.Add("a position in " + p.Instrument.FullName + " on " + Who(a.Name));
                        }
                    lock (a.Orders)
                        foreach (Order o in a.Orders)
                        {
                            if (o == null || o.Instrument == null || o.Instrument.MasterInstrument == null) { if (o == null || ChartBridgeOrders.AgentMayFillState(o.OrderState)) { unread++; why.Add("an order on " + Who(a.Name) + " that cannot be read"); } continue; }
                            if (!roots.Contains(o.Instrument.MasterInstrument.Name) || into.Contains(o.Instrument.FullName ?? "") || !ChartBridgeOrders.AgentMayFillState(o.OrderState)) continue;
                            working++; why.Add("a working order in " + o.Instrument.FullName + " on " + Who(a.Name));
                        }
                }
            }
            catch (Exception ex) { unread++; why.Add("the accounts could not be read (" + ex.Message + ")"); }
            List<string> auto;
            try { Func<string[], List<string>> h = AutoHook; auto = h != null ? h(roots) : AutoNow(roots); }
            catch (Exception ex) { auto = new List<string> { "who is in Auto could not be read (" + ex.Message + ")" }; }
            why.AddRange(auto);
            if (why.Count == 0) { diag = null; return null; }
            List<string> d = new List<string>();
            if (positions > 0) d.Add(positions + " position(s)");
            if (working > 0) d.Add(working + " working order(s)");
            if (unread > 0) d.Add(unread + " row(s) not readable");
            if (auto.Count > 0) d.Add(auto.Count + " trader(s) in Auto");
            diag = string.Join(", ", d) + " in " + string.Join(" or ", roots);
            return string.Join("; ", why.Take(ReasonsShown)) + (why.Count > ReasonsShown ? " (and " + (why.Count - ReasonsShown) + " more)" : "");
        }
        // An account as a hold names it: the personal account never by its name (PROTOCOL: its name never goes to the Output window).
        private static string Who(string name) { return ChartBridgeBranches.IsPersonal(name) ? "the personal account" : name; }
        private static List<string> AutoNow(string[] roots)
        {
            List<string> l = new List<string>();
            foreach (string id in ChartBridgeAgents.InAuto()) l.Add("agent " + id + " is in Auto");
            string botRoot = ChartBridgeBot.EffectiveRoot();
            if (ChartBridgeBot.ArmedForCopy() && roots.Contains(botRoot)) l.Add("the personal bot is out of Shadow on " + botRoot);
            return l;
        }

        // ---------------------------------------------------------- the tick
        public static void Tick() { if (running) Tick(NowEt()); }
        public static void Tick(DateTime et)
        {
            if (Interlocked.Exchange(ref ticking, 1) != 0) return;
            try
            {
                foreach (string lead in Leads)
                {
                    try { TickPair(lead, et); }
                    catch (Exception ex) { CbLogLimit.Error("contract roll error", ex); }
                }
                SaveIfDirty(et);
            }
            finally { Interlocked.Exchange(ref ticking, 0); }
        }

        private static void TickPair(string lead, DateTime et)
        {
            ChartBridgeRollPair p = PairOf(lead);
            PinCheck(lead, et);
            string[] sw = Switched(lead);
            if (sw.Length == 0) return;   // every served root of the pair pinned (or none served): never rolled
            LeftoverCheck(lead, et);
            ChartBridgeRollState st = p.Evaluate(et);
            string roots = string.Join(" and ", sw);
            if (!st.Closed)
            {
                // rule 4: a roll missed while ChartBridge was off, made live once nothing in the pair holds it
                if (p.StartPending && st.Due != null && st.Session >= ChartBridgeRollPair.RollSession(st.Current) && StartCatchUp(lead, p, st, sw, roots, et)) return;
                // past the roll session on the old contract (held at every break, or ChartBridge was off then): loud once a session
                if (st.Due != null && st.Session >= ChartBridgeRollPair.RollSession(st.Current))
                    Say(lead, "open " + ChartBridgeRollPair.Day(st.Session), "error", roots + " stay on " + st.Current + " for the session of " + ChartBridgeRollPair.Day(st.Session) +
                        ": the calendar roll to " + st.Next + " (due from the close on " + ChartBridgeRollPair.Day(ChartBridgeRollPair.RollAt(st.Current).Date) + "; " + st.Current + " expires on " +
                        ChartBridgeRollPair.Day(ChartBridgeRollPair.Expiry(st.Current)) + ") has not run" + (p.HeldWhy != null ? " (held: " + p.HeldWhy + ")" : "") +
                        ". It rolls at the next session break with no position, no working order and no trader in Auto in " + lead + " or " + MicroOf(lead) + ".", false);
                return;
            }
            if (st.Due == null) return;
            // the review of 0.8.3: no decision in the last minute before the open, and the clock read again after the accounts
            if (ChartBridgeRollPair.OpenOf(ChartBridgeRollPair.NextSessionDay(st.Session)) - et <= TimeSpan.FromMinutes(1)) return;
            string diag;
            string why = Safety(lead, st.Next, out diag);
            // the old contract's last session has ended (0.8.1's review): nothing can still trade in it, so the next session must
            // not be served on it; the roll is made at this break whatever holds it, and said loudly
            string forced = null;
            string forcedDiag = null;
            if (why != null && st.Session >= ChartBridgeRollPair.Expiry(st.Current)) { forced = why; forcedDiag = diag; why = null; diag = null; }
            Dictionary<string, Instrument> map = new Dictionary<string, Instrument>();
            if (why == null)
            {
                List<string> notFound = new List<string>();
                foreach (string r in sw) { Instrument inst = Get(r + " " + st.Next); if (inst == null) notFound.Add(r + " " + st.Next); else map[r] = inst; }
                if (notFound.Count > 0) { why = string.Join(" and ", notFound) + " not found in NinjaTrader"; diag = why; }
            }
            bool loud = ChartBridgeRollPair.Loud(et, st.Current);
            lock (Said) { HeldDiag[lead] = why != null ? diag : null; HeldLoud[lead] = why != null && loud; }
            if (why == null && !ChartBridgeCme.Closed(NowEt())) return;   // the market opened while the accounts were read: the next break
            ChartBridgeRollRecord made = p.Decide(et, st.Current, why);
            if (made == null)
            {
                if (why == null) return;
                string text = roots + " roll to " + st.Next + " is due (the calendar roll: from the close on " + ChartBridgeRollPair.Day(ChartBridgeRollPair.RollAt(st.Current).Date) +
                    ", " + st.Current + " expires on " + ChartBridgeRollPair.Day(ChartBridgeRollPair.Expiry(st.Current)) + ") but held: " + why +
                    ". ChartBridge rolls at the first moment in a session break with no position, no working order and no trader in Auto in " + lead + " or " + MicroOf(lead) +
                    "; it never cancels, closes or disarms anything" + (loud ? ". THE NEXT SESSION OPENS SOON ON " + st.Current + "." : ".");
                Say(lead, "held " + (loud ? "loud " : "") + ChartBridgeRollPair.Day(st.Session) + " " + why, loud ? "error" : "warn", text, false);
                return;
            }
            // rolled: the line first (kept for the pages that come back after the swap closes them), then the swap
            string line = p.RollLine(made, roots) + (forced != null ? " (" + st.Current + " has expired, so it rolled though it was held: " + forced + ")" : "");
            // /diag gets the counts, never an account's name (the review of 0.8.3); the page and the Output window get the line
            string diagLine = p.RollLine(made, roots) + (forced != null ? " (" + st.Current + " has expired, so it rolled though it was held: " + forcedDiag + ")" : "");
            lock (Said) { RollLines[lead] = diagLine; HeldLoud[lead] = false; Leftover[lead] = made.From; }   // anything that got into the old contract is said
            p.StartPending = false;
            Say(lead, "rolled " + made.To, forced != null ? "error" : "warn", line, true);
            Swap(map, made.To);
            Save(et);
        }

        private static void Swap(Dictionary<string, Instrument> map, string to)
        {
            string err;
            try { Func<Dictionary<string, Instrument>, string> h = SwapHook; err = h != null ? h(map) : ChartBridgeServer.SwapContracts(map); }
            catch (Exception ex) { err = ex.Message; }
            if (err != null) ChartBridgeServer.Log("contract roll: the switch to " + to + " is recorded, but the live switch did not run: " + err + " (the next start serves " + to + ")");
        }

        // Rule 4 with the market open: ChartBridge was off at the roll and started on the old contract. The roll is made live at the
        // first look where nothing holds it (the same safety as at a break: no position or order in the old contract, every account
        // that may trade connected, no trader in Auto); otherwise it is held and said loudly, and looked at again every 15 s.
        private static bool StartCatchUp(string lead, ChartBridgeRollPair p, ChartBridgeRollState st, string[] sw, string roots, DateTime et)
        {
            string want = ChartBridgeRollPair.DateMonth(ChartBridgeRollPair.LiveSession(et));
            string diag;
            string why = Safety(lead, st.Next, out diag);
            Dictionary<string, Instrument> map = new Dictionary<string, Instrument>();
            if (why == null)
            {
                List<string> notFound = new List<string>();
                foreach (string r in sw) { Instrument inst = Get(r + " " + want); if (inst == null) notFound.Add(r + " " + want); else map[r] = inst; }
                if (notFound.Count > 0) { why = string.Join(" and ", notFound) + " not found in NinjaTrader"; diag = why; }
            }
            if (why != null)
            {
                p.Hold(why);
                lock (Said) { HeldDiag[lead] = diag; HeldLoud[lead] = true; }
                return false;
            }
            List<ChartBridgeRollRecord> made = p.CatchUp(et);
            p.StartPending = false;
            if (made.Count == 0) return false;
            string line = p.RollLine(made[made.Count - 1], roots);
            lock (Said) { RollLines[lead] = line; HeldDiag[lead] = null; HeldLoud[lead] = false; Leftover[lead] = made[0].From; }
            Say(lead, "rolled " + made[made.Count - 1].To, "warn", line, true);
            Swap(map, want);
            Save(et);
            return true;
        }

        // After every roll (the review of 0.8.3: a start's catch-up, a roll at a break, a forced roll at expiry): a position or a working
        // order left in the old contract is said loudly once a session (it stays as it is: nothing here touches it).
        private static void LeftoverCheck(string lead, DateTime et)
        {
            string from;
            lock (Said) if (!Leftover.TryGetValue(lead, out from)) return;
            ChartBridgePairOld(lead, from, et);
        }
        private static void ChartBridgePairOld(string lead, string from, DateTime et)
        {
            string ignored;
            string why = SafetyIn(lead, from, out ignored);
            if (why == null) { lock (Said) LeftoverWhy.Remove(lead); return; }
            lock (Said) LeftoverWhy[lead] = ignored;
            Say(lead, "leftover " + ChartBridgeRollPair.Day(ChartBridgeCme.CurrentSession(et)) + " " + why, "error",
                lead + " and " + MicroOf(lead) + " serve " + ChartBridgeRollPair.NextMonth(from) + " since the roll, but " + why +
                " remains in " + from + ". ChartBridge leaves it as it is: close or cancel it by hand.", false);
        }

        // Rule 6: a pin that names a contract the calendar has rolled past, said once a session (page, Output, /diag, Legion).
        private static void PinCheck(string lead, DateTime et)
        {
            string want = ChartBridgeRollPair.DateMonth(ChartBridgeRollPair.LiveSession(et));
            List<string> stale = new List<string>();
            foreach (string r in Served(lead))
            {
                string pin;
                if (!ChartBridgeConfig.ContractOverride.TryGetValue(r, out pin)) continue;
                string[] parts = (pin ?? "").Trim().Split(' ');
                string mo = parts.Length > 1 ? parts[parts.Length - 1] : "";
                int y, m;
                if (!ChartBridgeRollPair.ParseMonth(mo, out y, out m) || ChartBridgeRollPair.Expiry(mo) < ChartBridgeRollPair.Expiry(want)) stale.Add("contract." + r + " pins " + mo);
            }
            string text = stale.Count == 0 ? null : string.Join(" and ", stale) + ", but the calendar roll is on " + want + ": remove the line from config.txt and press F5 in a session break";
            lock (Said) { if (text == null) { PinSaid.Remove(lead); return; } PinSaid[lead] = text; }
            Say(lead, "pin " + ChartBridgeRollPair.Day(ChartBridgeCme.CurrentSession(et)) + " " + text, "warn", text, false);
        }

        // ---------------------------------------------------------- the notices
        // A line for Anthony: the Output window, and the pages as a status message (warn, or error when loud). Said once per key per
        // pair. The latest per pair is also given to each page that connects before the next session opens (Greet): a roll's pages
        // are closed by the swap and come back. quiet: not sent to the pages now (the swap closes them; Greet gives it).
        private class Notice { public string Json, Text; public DateTime UntilEt; }
        private static readonly Dictionary<string, Notice> Notices = new Dictionary<string, Notice>();
        private static readonly Dictionary<string, string> Said = new Dictionary<string, string>();          // lead -> the last key said
        private static readonly Dictionary<string, string> HeldDiag = new Dictionary<string, string>();      // Said lock: lead -> the hold, counts only
        private static readonly Dictionary<string, bool> HeldLoud = new Dictionary<string, bool>();          // Said lock: lead -> held within the loud time
        private static readonly Dictionary<string, string> RollLines = new Dictionary<string, string>();     // Said lock: lead -> the last roll's line (no account in it)
        private static readonly Dictionary<string, string> Leftover = new Dictionary<string, string>();      // Said lock: lead -> the old month after a start's catch-up
        private static readonly Dictionary<string, string> LeftoverWhy = new Dictionary<string, string>();   // Said lock: lead -> what remains there, counts only
        private static readonly Dictionary<string, string> PinSaid = new Dictionary<string, string>();       // Said lock: lead -> a stale pin's words
        public static Action<string> PagesHook;   // the harness: sees each status message sent to the pages
        private static void Say(string lead, string key, string level, string text, bool quiet)
        {
            lock (Said) { string was; if (Said.TryGetValue(lead + "|" + key.Split(' ')[0], out was) && was == key) return; Said[lead + "|" + key.Split(' ')[0]] = key; }
            string json = "{\"type\":\"status\",\"level\":" + CbJson.Str(level) + ",\"text\":" + CbJson.Str(text) + "}";
            DateTime et = NowEt();
            DateTime until = ChartBridgeRollPair.OpenOf(ChartBridgeRollPair.NextSessionDay(ChartBridgeCme.CurrentSession(et)));
            lock (Notices) Notices[lead] = new Notice { Json = json, Text = text, UntilEt = until };
            ChartBridgeServer.Log((level == "error" ? "ERROR: " : "") + text);
            if (!quiet) ToPages(json);
        }
        private static void ToPages(string json)
        {
            Action<string> h = PagesHook;
            if (h != null) h(json);
            try { ChartBridgeServer.ToEveryPage(json); } catch (Exception) { }
        }
        // A page that connects: the latest line of each pair, until the next session opens.
        public static void Greet(ChartBridgeClient c)
        {
            DateTime et = NowEt();
            List<Notice> l;
            lock (Notices) l = Notices.Values.Where(n => et < n.UntilEt).ToList();
            foreach (Notice n in l) { try { c.Send(n.Json); } catch (Exception) { } Action<string> h = PagesHook; if (h != null) h(n.Json); }
        }
        public static string LastText(string lead) { lock (Notices) { Notice n; return Notices.TryGetValue(lead, out n) ? n.Text : null; } }

        // ---------------------------------------------------------- /diag "roll"
        public static string DiagJson()
        {
            try { return DiagJsonOf(NowEt()); }
            catch (Exception ex) { return "{\"error\":" + CbJson.Str(ex.Message) + "}"; }   // /diag is always served
        }
        private static string DiagJsonOf(DateTime et)
        {
            StringBuilder b = new StringBuilder("{");
            bool first = true;
            foreach (string lead in Leads)
            {
                ChartBridgeRollPair p = PairOf(lead);
                string[] served = Served(lead), sw = Switched(lead);
                if (!first) b.Append(','); first = false;
                b.Append(CbJson.Str(lead)).Append(":{\"roots\":[").Append(string.Join(",", new[] { lead, MicroOf(lead) }.Select(CbJson.Str).ToArray())).Append(']');
                b.Append(",\"switched\":[").Append(string.Join(",", sw.Select(CbJson.Str).ToArray())).Append(']');
                b.Append(",\"pinned\":{").Append(string.Join(",", served.Where(r => ChartBridgeConfig.ContractOverride.ContainsKey(r)).Select(r => CbJson.Str(r) + ":" + CbJson.Str(ChartBridgeConfig.ContractOverride[r])).ToArray())).Append('}');
                string held, pin, left, rl; bool loud;
                lock (Said) { HeldDiag.TryGetValue(lead, out held); PinSaid.TryGetValue(lead, out pin); LeftoverWhy.TryGetValue(lead, out left); RollLines.TryGetValue(lead, out rl); HeldLoud.TryGetValue(lead, out loud); }
                string due = p.Due;
                string pending = sw.Length == 0 ? "every served root is pinned by contract.<ROOT> in config.txt (or none is served): never rolled"
                    : due == null ? null : !ChartBridgeCme.Closed(et) ? "due (" + due + "): waiting for the session break" : held != null ? "held: " + held : "due (" + due + "): rolls at the next look";
                b.Append(",\"pending\":").Append(CbJson.Str(pending)).Append(",\"held\":").Append(CbJson.Str(due != null ? held : null)).Append(",\"loud\":").Append(due != null && held != null && loud ? "true" : "false");
                b.Append(",\"pinWarning\":").Append(CbJson.Str(pin)).Append(",\"leftover\":").Append(CbJson.Str(left));
                p.LiveMonth(et);
                b.Append(',').Append(p.DiagJson(et));
                b.Append(",\"lastRollLine\":").Append(CbJson.Str(rl));   // the page's hold lines name accounts: /diag gives counts only (held)
                b.Append('}');
            }
            return b.Append('}').ToString();
        }

        // ---------------------------------------------------------- Legion's roll block (the feed, ChartBridgeLegion)
        // Per pair: the contract in use, when the next roll is due, whether it is due now, held (counts only, never an account's name),
        // loud, a stale pin's words and a leftover in the old contract (counts). Legion raises its alert from held, loud, pin, leftover.
        public static string LegionJson()
        {
            try
            {
                DateTime et = NowEt();
                StringBuilder b = new StringBuilder("{");
                bool first = true;
                foreach (string lead in Leads)
                {
                    if (Served(lead).Length == 0) continue;
                    ChartBridgeRollPair p = PairOf(lead);
                    string cur = p.LiveMonth(et);
                    string held, pin, left; bool loud;
                    lock (Said) { HeldDiag.TryGetValue(lead, out held); PinSaid.TryGetValue(lead, out pin); LeftoverWhy.TryGetValue(lead, out left); HeldLoud.TryGetValue(lead, out loud); }
                    string due = p.Due;
                    if (!first) b.Append(','); first = false;
                    b.Append(CbJson.Str(lead)).Append(":{\"current\":").Append(CbJson.Str(cur))
                     .Append(",\"rollAt\":").Append(CbJson.Str(ChartBridgeRollPair.RollAt(cur).ToString("yyyy-MM-ddTHH:mm:ss", CultureInfo.InvariantCulture)))
                     .Append(",\"due\":").Append(due != null ? "true" : "false")
                     .Append(",\"held\":").Append(CbJson.Str(due != null ? held : null))
                     .Append(",\"loud\":").Append(due != null && held != null && loud ? "true" : "false")
                     .Append(",\"pinned\":").Append(Switched(lead).Length < Served(lead).Length ? "true" : "false")
                     .Append(",\"pinWarning\":").Append(CbJson.Str(pin))
                     .Append(",\"leftover\":").Append(CbJson.Str(left)).Append('}');
                }
                return b.Append('}').ToString();
            }
            catch (Exception ex) { return "{\"error\":" + CbJson.Str(ex.Message) + "}"; }
        }
    }
}
