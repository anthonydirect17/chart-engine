// ChartBridge 0.8.1: the liquidity roll of the CME equity index futures (NQ with MNQ, ES with MES). Part of the ChartBridge add-on;
// install it with the other files. See nt8/PROTOCOL.md, "The liquidity roll (0.8.1)".
//
// Why (2026-12-10): a trading PC restarted and rolled NQ, MNQ, ES and MES to 03-27 by the old date rule (8 days before expiry) while
// the 12-26 contracts still held the liquidity; 03-27 barely traded on that feed and every chart was choppy. Anthony's ruling: "We
// should not be auto rolling this early as a rule of thumb, usually 3 days before or so is where I will roll." and "Its not always a
// firm day here or there, I follow the liquidity."
//
// The rule, for the pairs NQ (MNQ follows it) and ES (MES follows it); every other root keeps its own roll (ChartBridgeMarkets):
//   1. Watch both contracts: from 14 calendar days before the current contract's expiry (the session dated that day on), ChartBridge
//      also subscribes quietly to the full-size root's current and next quarterly contracts (their own MarketData objects, from its
//      own timer, never NinjaTrader's event thread) only to read their daily volume (MarketDataType.DailyVolume, the events and the
//      snapshot) and, for /diag only, open interest.
//   2. Roll when liquidity has moved: once a minute the two daily volumes are compared (a minute counts only when both are known for
//      the session and together reach MinVoteVolume). A session holds when every counted minute had the next contract above the
//      current one, ChartBridge looked within its first hour and within its last hour (looks in between may be missing: a restart),
//      and at least one minute counted. A session that holds makes the roll due; one minute not above makes that session not hold
//      (one odd hour never flips it). The micro follows its full-size root: a pair never splits.
//   3. Switch only at a safe moment: with the market closed (the 17:00 to 18:00 New York break, an early halt, the weekend), no
//      position and no order that may still fill in either root of the pair on any account, and no trader in Auto (any agent in Auto,
//      or the personal bot out of Shadow on a root of the pair). Otherwise the roll waits and says why (the page, the Output window,
//      /diag), and is tried again every 15 s while the market is closed.
//   4. Backstop: a roll is due at the latest at the break before the session dated BackstopTradingDays trading days before expiry,
//      even if the volume never crosses; still only when safe. Held past it, it is said loudly (an error on the page) every time.
//   5. contract.<ROOT> in config.txt wins over all of it for that root (never rolled, never swapped); with every served root of a
//      pair pinned, the pair is not watched at all.
//   6. A roll is one line on the page and in the Output window ("Rolled NQ and MNQ to 03-27: daily volume 03-27 412k vs 12-26 388k");
//      /diag "roll" has both contracts' volumes, the crossover time, and what is pending or held and why.
//   7. The rule reads only the feed's numbers and the CME calendar (ChartBridgeCme), so two PCs on the same data pick the same.
//   8. The decision is kept in contract-roll.txt in ChartBridge's folder (written whole, ChartBridgeFiles.WriteLines): the contract
//      in use, the session being looked at, a due roll, and the rolls made. A restart keeps the contract it had; a restart before
//      the crossover never rolls (the date rule ChartBridge falls back to when it has no record moves only at the backstop); an entry
//      whose contract has expired is cleared when the file is read.
//   9. Bars and the tick file pick per session (SessionMonth): a session before a roll's first session uses the old contract, from
//      it on the new one; with no roll recorded, the contract in use, or the date rule for a session outside its life. The tick file
//      keys every session by the contract its live trades came on, so the final pull for the session that closed before a roll at
//      the break uses the old contract by itself.
//  10. Nothing here touches an order: it only reads positions, orders and modes, and a swap happens only when none is open.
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
    // One roll made: from one contract month to the next, the first session on the new one, when and why ("liquidity" or "backstop").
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

    // One pair's decision (NQ with MNQ, or ES with MES): plain code fed the two daily volumes, the New York clock and, when a roll is
    // due at a safe moment, a safety answer. No NinjaTrader object here, so the harness runs two of them side by side (two PCs).
    public class ChartBridgeRollPair
    {
        public const int WatchDays = 14, BackstopTradingDays = 2, EdgeMinutes = 60;
        public const long MinVoteVolume = 1000;
        private static readonly CultureInfo Inv = CultureInfo.InvariantCulture;
        public readonly string Lead, Micro;
        public readonly object Sync = new object();

        // the decision (persisted)
        private string current;                      // "12-26": the contract month in use
        private string due;                          // null, "liquidity" or "backstop"
        private DateTime dueSession;
        private DateTime? crossEt;                   // the first counted minute of the streak with the next contract above
        private DateTime sess, firstEt, lastEt;      // the session being looked at, the first and the last look in it
        private int votes, below;                    // counted minutes in it: next above, next not above
        private readonly List<ChartBridgeRollRecord> rolls = new List<ChartBridgeRollRecord>();
        // not persisted
        private string heldWhy;
        private DateTime lastCheckMinute;
        private class Vol { public long Daily = -1, Oi = -1; public DateTime DailyEt, DailySession, OiEt; }
        private readonly Dictionary<string, Vol> vols = new Dictionary<string, Vol>();
        public bool Dirty;                           // something persisted changed since the last save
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
        // The session dated BackstopTradingDays trading days (days with a Globex session, ChartBridgeCme) before expiry: from this
        // session on the next contract is used whatever the volume says (the roll is due at the break before it).
        public static DateTime BackstopSession(string month)
        {
            DateTime x = Expiry(month);
            if (x == DateTime.MaxValue.Date) return x;
            for (int i = 0; i < BackstopTradingDays; ) { x = x.AddDays(-1); if (ChartBridgeCme.SessionDay(x)) i++; }
            return x;
        }
        // The first session dated on or after this is watched (both daily volumes read and compared).
        public static DateTime WatchFrom(string month) { DateTime x = Expiry(month); return x == DateTime.MaxValue.Date ? x : x.AddDays(-WatchDays); }
        // The contract by the date alone (no volume, no record): the first quarterly contract whose backstop session has not come by
        // session s. What ChartBridge uses with no record (a first start, a cleared entry) and for a session no record speaks for.
        public static string DateMonth(DateTime s)
        {
            s = s.Date;
            for (int y = s.Year - 1; y <= s.Year + 2; y++)
                foreach (int m in new[] { 3, 6, 9, 12 })
                {
                    string mo = MonthOf(y, m);
                    if (s < BackstopSession(mo)) return mo;
                }
            return MonthOf(s.Year + 3, 3);
        }
        public static DateTime NextSessionDay(DateTime d) { DateTime n = d.Date.AddDays(1); for (int i = 0; i < 30 && !ChartBridgeCme.SessionDay(n); i++) n = n.AddDays(1); return n; }
        // The session the contract in use is for at New York time et: the one running, or with the market closed the next one.
        public static DateTime LiveSession(DateTime et) { DateTime c = ChartBridgeCme.CurrentSession(et); return ChartBridgeCme.Closed(et) ? NextSessionDay(c) : c; }
        public static DateTime OpenOf(DateTime s) { return s.Date.AddDays(-1).AddHours(18); }
        public static DateTime CloseOf(DateTime s) { return s.Date.Add(ChartBridgeCme.SessionClose(s.Date)); }

        // ---------------------------------------------------------- reads
        public string Current { get { lock (Sync) return current; } }
        public string Due { get { lock (Sync) return due; } }
        public string HeldWhy { get { lock (Sync) return heldWhy; } }
        public DateTime? CrossEt { get { lock (Sync) return crossEt; } }
        public List<ChartBridgeRollRecord> Rolls { get { lock (Sync) return rolls.ToList(); } }
        public ChartBridgeRollRecord LastRoll { get { lock (Sync) return rolls.Count > 0 ? rolls[rolls.Count - 1] : null; } }

        // The contract month in use: from the record, else (a first start, or an entry cleared) by the date rule for the session that
        // runs or comes next. Never moved here by the clock: only a roll (Decide) changes it while ChartBridge runs.
        public string LiveMonth(DateTime et)
        {
            lock (Sync)
            {
                if (current == null) current = DateMonth(LiveSession(et));
                return current;
            }
        }
        // Whether the contract in use is watched now (from the session dated WatchFrom on).
        public bool InWindow(DateTime et) { lock (Sync) return current != null && ChartBridgeCme.CurrentSession(et) >= WatchFrom(current); }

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

        // ---------------------------------------------------------- the feed's numbers
        // A daily volume of the contract month, seen at New York time et (an event's arrival, or a changed snapshot): it is the
        // volume of the session running then (the break and the weekend belong to the session that ended).
        public void NoteVolume(string month, long daily, DateTime et) { NoteVolume(month, daily, et, ChartBridgeCme.CurrentSession(et)); }
        public void NoteVolume(string month, long daily, DateTime et, DateTime session)
        {
            if (month == null || daily < 0) return;
            lock (Sync)
            {
                Vol v;
                if (!vols.TryGetValue(month, out v)) { v = new Vol(); vols[month] = v; }
                v.Daily = daily; v.DailyEt = et; v.DailySession = session.Date;
            }
        }
        // A snapshot read: taken only when it differs from what is known (an unchanged snapshot after the open is the last session's).
        public void NoteSnapshot(string month, long daily, DateTime et)
        {
            if (month == null || daily < 0) return;
            lock (Sync)
            {
                Vol v;
                if (vols.TryGetValue(month, out v) && v.Daily == daily) return;
            }
            NoteVolume(month, daily, et);
        }
        public void NoteOpenInterest(string month, long oi, DateTime et)
        {
            if (month == null || oi < 0) return;
            lock (Sync)
            {
                Vol v;
                if (!vols.TryGetValue(month, out v)) { v = new Vol(); vols[month] = v; }
                v.Oi = oi; v.OiEt = et;
            }
        }
        // The daily volume known for the month (-1 when none).
        public long DailyOf(string month) { lock (Sync) { Vol v; return vols.TryGetValue(month ?? "", out v) ? v.Daily : -1; } }

        // ---------------------------------------------------------- the look, once a minute
        // One look at New York time et (the caller makes it once a minute while the contract is watched; a second look in the same
        // minute does nothing). Counts the minute when both volumes are known for the session and together reach MinVoteVolume.
        public void Check(DateTime et)
        {
            lock (Sync)
            {
                if (current == null) return;
                DateTime minute = new DateTime(et.Year, et.Month, et.Day, et.Hour, et.Minute, 0);
                if (minute <= lastCheckMinute) return;
                lastCheckMinute = minute;
                DateTime s = ChartBridgeCme.CurrentSession(et);
                if (s < WatchFrom(current)) return;
                if (sess != s)
                {
                    // the session looked at before has ended: one that held makes the roll due (its break may have been missed)
                    if (sess != default(DateTime) && due == null && HeldLocked()) { due = "liquidity"; dueSession = sess; }
                    sess = s; firstEt = et; votes = 0; below = 0; Dirty = true;
                }
                if ((et - SavedEt).TotalMinutes >= 10) Dirty = true;   // the last look is kept at least every 10 minutes
                lastEt = et;
                string next = NextMonth(current);
                Vol c, n;
                if (!vols.TryGetValue(current, out c) || !vols.TryGetValue(next, out n) || c.Daily < 0 || n.Daily < 0 || c.DailySession != s || n.DailySession != s) return;
                if (c.Daily + n.Daily < MinVoteVolume) return;
                if (n.Daily > c.Daily) { votes++; if (!crossEt.HasValue) { crossEt = et; Dirty = true; } if (votes == 1) Dirty = true; }
                else { below++; if (below == 1 || crossEt.HasValue) Dirty = true; crossEt = null; }
            }
        }

        // Whether the session looked at held: at least one counted minute, every one with the next contract above, a look within its
        // first hour and one within its last hour (or after its close).
        public bool Held() { lock (Sync) return HeldLocked(); }
        private bool HeldLocked()
        {
            if (sess == default(DateTime)) return false;
            return votes > 0 && below == 0 && firstEt <= OpenOf(sess).AddMinutes(EdgeMinutes) && lastEt >= CloseOf(sess).AddMinutes(-EdgeMinutes);
        }

        // ---------------------------------------------------------- the decision
        // Latches a due roll (the session just ended held, or the backstop) and says what is due now. Nothing is switched here.
        public ChartBridgeRollState Evaluate(DateTime et)
        {
            lock (Sync)
            {
                ChartBridgeRollState st = new ChartBridgeRollState();
                if (current == null) current = DateMonth(LiveSession(et));
                st.Current = current; st.Next = NextMonth(current);
                st.Closed = ChartBridgeCme.Closed(et);
                st.Session = ChartBridgeCme.CurrentSession(et);
                st.Window = st.Session >= WatchFrom(current);
                if (due == null && st.Window)
                {
                    if (st.Closed && sess == st.Session && HeldLocked()) { due = "liquidity"; dueSession = st.Session; Dirty = true; }
                    else if (sess != default(DateTime) && sess < st.Session && HeldLocked()) { due = "liquidity"; dueSession = sess; Dirty = true; }
                    else if (st.Closed && NextSessionDay(st.Session) >= BackstopSession(current)) { due = "backstop"; dueSession = st.Session; Dirty = true; }
                }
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
                due = null; dueSession = default(DateTime); crossEt = null; heldWhy = null;
                sess = default(DateTime); firstEt = default(DateTime); lastEt = default(DateTime); votes = 0; below = 0;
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

        // "Rolled NQ and MNQ to 03-27: daily volume 03-27 412k vs 12-26 388k" (roots: what was switched, in words).
        public string RollLine(ChartBridgeRollRecord r, string roots)
        {
            long vn = DailyOf(r.To), vc = DailyOf(r.From);
            string vols = "daily volume " + r.To + " " + Short(vn) + " vs " + r.From + " " + Short(vc);
            if (r.Why == "backstop")
                return "Rolled " + roots + " to " + r.To + " at the backstop (" + BackstopTradingDays + " trading days before " + r.From + " expires on " + Day(Expiry(r.From)) + "; the volume had not moved): " + vols;
            return "Rolled " + roots + " to " + r.To + ": " + vols;
        }
        public static string Short(long v)
        {
            if (v < 0) return "not known";
            if (v < 1000) return v.ToString(Inv);
            if (v < 1000000) return Math.Round(v / 1000.0).ToString("0", Inv) + "k";
            return (v / 1000000.0).ToString("0.00", Inv) + "M";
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
                    l.Add("pair\t" + Lead + "\tcurrent=" + current + "\tdue=" + (due ?? "") + "\tdueSession=" + (due != null ? Day(dueSession) : "") +
                          "\tcross=" + (crossEt.HasValue ? EtText(crossEt.Value) : "") + "\tsess=" + (sess != default(DateTime) ? Day(sess) : "") +
                          "\tfirst=" + (sess != default(DateTime) ? EtText(firstEt) : "") + "\tlast=" + (sess != default(DateTime) ? EtText(lastEt) : "") +
                          "\tvotes=" + votes.ToString(Inv) + "\tbelow=" + below.ToString(Inv));
                foreach (ChartBridgeRollRecord r in rolls)
                    l.Add("roll\t" + Lead + "\tfrom=" + r.From + "\tto=" + r.To + "\tsession=" + Day(r.Session) + "\tat=" + EtText(r.AtEt) + "\twhy=" + (r.Why ?? ""));
                return l;
            }
        }

        // One line of the file for this pair, read at New York time et. Returns what was cleared or not read (null: taken as it is).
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
                if (d == "liquidity" || d == "backstop") { due = d; if (!TryDay(get("dueSession"), out dueSession)) dueSession = today; }
                DateTime c;
                if (TryEt(get("cross"), out c)) crossEt = c;
                DateTime s;
                if (TryDay(get("sess"), out s))
                {
                    sess = s; TryEt(get("first"), out firstEt); TryEt(get("last"), out lastEt);
                    int.TryParse(get("votes"), NumberStyles.None, Inv, out votes);
                    int.TryParse(get("below"), NumberStyles.None, Inv, out below);
                }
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
                    b.Append(",\"expiry\":").Append(CbJson.Str(Day(Expiry(cur)))).Append(",\"watchFrom\":").Append(CbJson.Str(Day(WatchFrom(cur))))
                     .Append(",\"backstopSession\":").Append(CbJson.Str(Day(BackstopSession(cur))));
                b.Append(",\"volume\":{");
                bool first = true;
                foreach (string mo in new[] { cur, next })
                {
                    if (mo == null) continue;
                    Vol v;
                    vols.TryGetValue(mo, out v);
                    if (!first) b.Append(','); first = false;
                    b.Append(CbJson.Str(mo)).Append(":{\"daily\":").Append(v != null && v.Daily >= 0 ? v.Daily.ToString(Inv) : "null")
                     .Append(",\"dailyEt\":").Append(CbJson.Str(v != null && v.Daily >= 0 ? EtText(v.DailyEt) : null))
                     .Append(",\"dailySession\":").Append(CbJson.Str(v != null && v.Daily >= 0 ? Day(v.DailySession) : null))
                     .Append(",\"openInterest\":").Append(v != null && v.Oi >= 0 ? v.Oi.ToString(Inv) : "null").Append('}');
                }
                b.Append("},\"crossoverEt\":").Append(CbJson.Str(crossEt.HasValue ? EtText(crossEt.Value) : null));
                b.Append(",\"session\":");
                if (sess == default(DateTime)) b.Append("null");
                else b.Append("{\"date\":").Append(CbJson.Str(Day(sess))).Append(",\"firstEt\":").Append(CbJson.Str(EtText(firstEt))).Append(",\"lastEt\":").Append(CbJson.Str(EtText(lastEt)))
                      .Append(",\"above\":").Append(votes.ToString(Inv)).Append(",\"notAbove\":").Append(below.ToString(Inv)).Append(",\"holds\":").Append(HeldLocked() ? "true" : "false").Append('}');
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

    // The live side: the pairs, the quiet subscriptions, the safety check, the file, the notices, the swap and /diag. From
    // ChartBridgeServer.Start (Start: the file read before the contracts are resolved) and Stop; its own timer every TickMs.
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
            if (last != null && last.To == cur) return "the liquidity roll (" + cur + " since the session of " + ChartBridgeRollPair.Day(last.Session) + ", " + last.Why + ")";
            return "the liquidity roll (" + cur + "; watched from " + ChartBridgeRollPair.Day(ChartBridgeRollPair.WatchFrom(cur)) + ", at the latest from the session of " + ChartBridgeRollPair.Day(ChartBridgeRollPair.BackstopSession(cur)) + " on " + ChartBridgeRollPair.NextMonth(cur) + ")";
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
            foreach (string lead in Leads) Unwatch(lead);
            SaveIfDirty(NowEt());
        }
        // The harness: forget every pair, watch and notice (as a new run).
        public static void Reset()
        {
            running = false;
            Timer t = Interlocked.Exchange(ref timer, null);
            try { if (t != null) t.Dispose(); } catch (Exception) { }
            foreach (string lead in Leads) Unwatch(lead);
            lock (PairsLock) Pairs.Clear();
            lock (Said) { HeldDiag.Clear(); RollLines.Clear(); }
            lock (Notices) Notices.Clear();
            lock (Said) Said.Clear();
        }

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
                else if (lines == null) { lines = ChartBridgeFiles.ReadBackup(path); ChartBridgeServer.Log("contract roll: " + FileName + " does not read" + (lines != null ? "; its last good copy is read" : "; the date rule decides until a roll is due")); }
            }
            catch (Exception ex) { ChartBridgeServer.Log("contract roll: " + FileName + " not read: " + ex.Message); }
            if (lines == null) return;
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
        }

        private static void SaveIfDirty(DateTime et)
        {
            List<ChartBridgeRollPair> all;
            lock (PairsLock) all = Pairs.Values.ToList();
            if (!all.Any(p => p.Dirty)) return;
            Save(et);
        }
        public static void Save(DateTime et)
        {
            List<ChartBridgeRollPair> all;
            lock (PairsLock) all = Leads.Where(l => Pairs.ContainsKey(l)).Select(l => Pairs[l]).ToList();
            List<string> lines = new List<string>
            {
                "# ChartBridge contract roll (0.8.1): the contract each pair uses (NQ with MNQ, ES with MES), the session being looked at, a due roll, and the rolls made.",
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

        // ---------------------------------------------------------- the quiet subscriptions
        private class Watch { public string Lead, Month; public MarketData Md; public Instrument Inst; }
        private static readonly object WatchLock = new object();
        private static readonly Dictionary<string, Watch[]> Watches = new Dictionary<string, Watch[]>();
        private static readonly ConcurrentDictionary<object, Watch> BySender = new ConcurrentDictionary<object, Watch>();
        private static readonly Dictionary<string, string> Missing = new Dictionary<string, string>();   // WatchLock: lead -> what was not found

        private static void EnsureWatch(string lead, string cur, string next)
        {
            List<string> opened = new List<string>();
            lock (WatchLock)
            {
                if (!running) return;
                Watch[] w;
                if (Watches.TryGetValue(lead, out w) && w[0].Month == cur && w[1].Month == next && w[0].Md != null && w[1].Md != null) return;
                UnwatchLocked(lead);
                Watch[] made = new Watch[2];
                List<string> missing = new List<string>();
                string[] months = { cur, next };
                for (int i = 0; i < 2; i++)
                {
                    Watch x = new Watch { Lead = lead, Month = months[i] };
                    x.Inst = Get(lead + " " + months[i]);
                    if (x.Inst == null) missing.Add(lead + " " + months[i]);
                    else
                    {
                        try { x.Md = new MarketData(x.Inst); BySender[x.Md] = x; x.Md.Update += OnWatchData; opened.Add(x.Inst.FullName); }
                        catch (Exception ex) { x.Md = null; missing.Add(lead + " " + months[i] + " (" + ex.Message + ")"); }
                    }
                    made[i] = x;
                }
                Watches[lead] = made;
                if (missing.Count > 0) Missing[lead] = string.Join(", ", missing); else Missing.Remove(lead);
                if (missing.Count > 0) ChartBridgeServer.Log("contract roll: " + string.Join(", ", missing) + " not found in NinjaTrader: " + lead + "'s daily volume cannot be compared (the backstop still rolls it)");
            }
            if (opened.Count > 0) ChartBridgeServer.Log("contract roll: watching the daily volume of " + string.Join(" and ", opened) + " (read only, for the roll)");
        }
        private static void Unwatch(string lead) { lock (WatchLock) UnwatchLocked(lead); }
        private static void UnwatchLocked(string lead)
        {
            Watch[] w;
            if (!Watches.TryGetValue(lead, out w)) return;
            foreach (Watch x in w)
            {
                if (x == null || x.Md == null) continue;
                try { x.Md.Update -= OnWatchData; } catch (Exception) { }
                Watch gone; BySender.TryRemove(x.Md, out gone);
            }
            Watches.Remove(lead);
            Missing.Remove(lead);
        }
        public static bool Watching(string lead) { lock (WatchLock) { Watch[] w; return Watches.TryGetValue(lead, out w) && w.All(x => x.Md != null); } }
        public static List<MarketData> WatchFeeds(string lead) { lock (WatchLock) { Watch[] w; return Watches.TryGetValue(lead, out w) ? w.Where(x => x.Md != null).Select(x => x.Md).ToList() : new List<MarketData>(); } }

        // NinjaTrader's event thread: a daily volume or open interest of a watched contract is kept, nothing else (one lookup, one lock).
        private static void OnWatchData(object sender, MarketDataEventArgs e)
        {
            try
            {
                if (e == null || e.IsReset) return;
                MarketDataType t = e.MarketDataType;
                if (t != MarketDataType.DailyVolume && t != MarketDataType.OpenInterest) return;
                Watch w;
                if (sender == null || !BySender.TryGetValue(sender, out w)) return;
                long v = e.Volume > 0 ? e.Volume : (e.Price > 0 ? (long)Math.Round(e.Price) : 0);
                ChartBridgeRollPair p = PairOf(w.Lead);
                if (t == MarketDataType.DailyVolume) p.NoteVolume(w.Month, v, NowEt());
                else p.NoteOpenInterest(w.Month, v, NowEt());
            }
            catch (Exception ex) { CbLogLimit.Error("contract roll data error", ex); }
        }

        // The snapshot NinjaTrader keeps of each (MarketData.DailyVolume and OpenInterest, read by name so a NinjaTrader without them
        // compiles): read at every tick, taken when it changed.
        private static void PollSnapshots(string lead, ChartBridgeRollPair p, DateTime et)
        {
            Watch[] w;
            lock (WatchLock) { if (!Watches.TryGetValue(lead, out w)) return; w = w.ToArray(); }
            foreach (Watch x in w)
            {
                if (x == null || x.Md == null) continue;
                long v;
                if (Snapshot(x.Md, "DailyVolume", out v)) p.NoteSnapshot(x.Month, v, et);
                if (Snapshot(x.Md, "OpenInterest", out v)) p.NoteOpenInterest(x.Month, v, et);
            }
        }
        private static bool Snapshot(MarketData md, string name, out long v)
        {
            v = -1;
            try
            {
                PropertyInfo pi = md.GetType().GetProperty(name);
                MarketDataEventArgs e = pi != null ? pi.GetValue(md, null) as MarketDataEventArgs : null;
                if (e == null) return false;
                v = e.Volume > 0 ? e.Volume : (e.Price > 0 ? (long)Math.Round(e.Price) : -1);
                return v >= 0;
            }
            catch (Exception) { return false; }
        }

        // ---------------------------------------------------------- the safe moment
        // Why a pair may not switch now (null: it may): a position or an order that may still fill in either root of the pair on any
        // account NinjaTrader lists (a row it lists as null counts: not readable), any agent in Auto, the personal bot out of Shadow
        // on a root of the pair. Read only. diag: the same without an account name (counts). `next`: the contract the pair rolls to;
        // a position or an order in it never holds the roll (the review of 0.8.1: the switch leaves nothing of it behind; before,
        // a position in the new contract held the roll at every break).
        public static string Safety(string lead, out string diag) { return Safety(lead, null, out diag); }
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
            string[] sw = Switched(lead);
            if (sw.Length == 0) { Unwatch(lead); return; }   // every served root of the pair pinned (or none served): not watched
            string cur = p.LiveMonth(et), next = ChartBridgeRollPair.NextMonth(cur);
            if (!p.InWindow(et)) { Unwatch(lead); return; }
            EnsureWatch(lead, cur, next);
            PollSnapshots(lead, p, et);
            p.Check(et);
            ChartBridgeRollState st = p.Evaluate(et);
            string roots = string.Join(" and ", sw);
            if (!st.Closed)
            {
                // past the backstop on the old contract (held at the break, or ChartBridge was off then): said loudly once a session
                if (st.Session >= ChartBridgeRollPair.BackstopSession(st.Current))
                    Say(lead, "open " + ChartBridgeRollPair.Day(st.Session), "error", roots + " stay on " + st.Current + " for the session of " + ChartBridgeRollPair.Day(st.Session) +
                        ": the backstop roll to " + st.Next + " (" + ChartBridgeRollPair.BackstopTradingDays + " trading days before " + st.Current + " expires on " + ChartBridgeRollPair.Day(ChartBridgeRollPair.Expiry(st.Current)) +
                        ") has not run" + (p.HeldWhy != null ? " (held: " + p.HeldWhy + ")" : "") + ". It rolls at the next session break with no position, no working order and no trader in Auto in " + lead + " or " + MicroOf(lead) + ".", false);
                return;
            }
            if (st.Due == null) return;
            string diag;
            string why = Safety(lead, st.Next, out diag);
            // the old contract's last session has ended (the review of 0.8.1): nothing can still trade in it, so the next session must
            // not be served on it; the roll is made at this break whatever holds it, and said loudly
            string forced = null;
            if (why != null && st.Session >= ChartBridgeRollPair.Expiry(st.Current)) { forced = why; why = null; diag = null; }
            Dictionary<string, Instrument> map = new Dictionary<string, Instrument>();
            if (why == null)
            {
                List<string> notFound = new List<string>();
                foreach (string r in sw) { Instrument inst = Get(r + " " + st.Next); if (inst == null) notFound.Add(r + " " + st.Next); else map[r] = inst; }
                if (notFound.Count > 0) { why = string.Join(" and ", notFound) + " not found in NinjaTrader"; diag = why; }
            }
            lock (Said) HeldDiag[lead] = why != null ? diag : null;
            ChartBridgeRollRecord made = p.Decide(et, st.Current, why);
            if (made == null)
            {
                if (why == null) return;
                bool backstop = st.Due == "backstop";
                string text = roots + " roll to " + st.Next + " is due (" + (backstop ? "the backstop: " + ChartBridgeRollPair.BackstopTradingDays + " trading days before " + st.Current + " expires on " + ChartBridgeRollPair.Day(ChartBridgeRollPair.Expiry(st.Current))
                    : st.Next + "'s daily volume stayed above " + st.Current + "'s through the session of " + ChartBridgeRollPair.Day(st.Session)) + ") but held: " + why +
                    ". ChartBridge rolls at the first session break with no position, no working order and no trader in Auto in " + lead + " or " + MicroOf(lead) + (backstop ? ". IT IS PAST THE BACKSTOP." : ".");
                Say(lead, "held " + ChartBridgeRollPair.Day(st.Session) + " " + why, backstop ? "error" : "warn", text, false);
                return;
            }
            // rolled: the line first (kept for the pages that come back after the swap closes them), then the swap
            string line = p.RollLine(made, roots) + (forced != null ? " (" + st.Current + " has expired, so it rolled though it was held: " + forced + ")" : "");
            lock (Said) RollLines[lead] = line;
            Say(lead, "rolled " + made.To, forced != null ? "error" : "warn", line, true);
            Unwatch(lead);
            string err;
            try { Func<Dictionary<string, Instrument>, string> h = SwapHook; err = h != null ? h(map) : ChartBridgeServer.SwapContracts(map); }
            catch (Exception ex) { err = ex.Message; }
            if (err != null) ChartBridgeServer.Log("contract roll: the switch to " + made.To + " is recorded, but the live switch did not run: " + err + " (the next start serves " + made.To + ")");
            Save(et);
        }

        // ---------------------------------------------------------- the notices
        // A line for Anthony: the Output window, and the pages as a status message (warn, or error when loud). Said once per key per
        // pair. The latest per pair is also given to each page that connects before the next session opens (Greet): a roll's pages
        // are closed by the swap and come back. quiet: not sent to the pages now (the swap closes them; Greet gives it).
        private class Notice { public string Json, Text; public DateTime UntilEt; }
        private static readonly Dictionary<string, Notice> Notices = new Dictionary<string, Notice>();
        private static readonly Dictionary<string, string> Said = new Dictionary<string, string>();       // lead -> the last key said
        private static readonly Dictionary<string, string> HeldDiag = new Dictionary<string, string>();   // Said lock: lead -> the hold, counts only
        private static readonly Dictionary<string, string> RollLines = new Dictionary<string, string>();  // Said lock: lead -> the last roll's line (no account in it)
        public static Action<string> PagesHook;   // the harness: sees each status message sent to the pages
        private static void Say(string lead, string key, string level, string text, bool quiet)
        {
            lock (Said) { string was; if (Said.TryGetValue(lead, out was) && was == key) return; Said[lead] = key; }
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
                string missing; bool watching = Watching(lead);
                lock (WatchLock) Missing.TryGetValue(lead, out missing);
                b.Append(",\"watching\":").Append(watching ? "true" : "false").Append(",\"notFound\":").Append(CbJson.Str(missing));
                string held; lock (Said) HeldDiag.TryGetValue(lead, out held);
                string due = p.Due;
                string pending = sw.Length == 0 ? "every served root is pinned by contract.<ROOT> in config.txt (or none is served): not watched"
                    : due == null ? null : !ChartBridgeCme.Closed(et) ? "due (" + due + "): waiting for the session break" : held != null ? "held: " + held : "due (" + due + "): rolls at the next look";
                b.Append(",\"pending\":").Append(CbJson.Str(pending)).Append(",\"held\":").Append(CbJson.Str(due != null ? held : null));
                p.LiveMonth(et);
                b.Append(',').Append(p.DiagJson(et));
                string rl; lock (Said) RollLines.TryGetValue(lead, out rl);
                b.Append(",\"lastRollLine\":").Append(CbJson.Str(rl));   // the page's hold lines name accounts: /diag gives counts only (held)
                b.Append('}');
            }
            return b.Append('}').ToString();
        }
    }
}
